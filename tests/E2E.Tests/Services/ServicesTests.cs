// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;
using E2E.Reports;
using E2E.Tests.AgentAct;
using E2E.Tests.Core;
using E2E.Tests.ManagedProcess;
using E2E.Tests.ToolLoopToolChoice;
using static E2E.Tests.Services.ServerHelpers;

namespace E2E.Tests.Services;

/// <summary>
/// Upstream's <c>describe('services')</c> in <c>services.test.ts</c>. The port runs a test in the process that started the services, so the
/// worker-process, copy, and wire-protocol <c>it</c>s have nothing to port (named in the PR report), and the runner's report and exit code
/// are read from <c>Runner.RunDiscoveredAsync</c>, which starts the services before the tests and stops them after.
/// It joins the shared-secrets collection: a test here reads <c>Secrets.Current</c>, the newest registry any session of the process holds, and a session
/// another test class holds beside it hides the secret this one registered (.NET-only: upstream runs a file's tests one at a time).
/// </summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class ServicesTests
{
    private static readonly IReadOnlyDictionary<string, string?> NoEnv = new Dictionary<string, string?>();

    [Fact]
    public async Task Stops_the_services_that_started_or_still_start_when_one_fails_to_start_reports_only_its_error_and_starts_none_that_wait()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-services-").FullName;
        var log = Path.Combine(dir, "events.log");
        var events = new List<string>();
        var ready = new List<string>();
        var hangingStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var broken = Define.DefineService(_ => FailsAfter(events, hangingStarted.Task, firstReady.Task));
        var hanging = Define.DefineService(context => YieldsOnceAborted(events, hangingStarted, context.Signal));
        var config = ServerAppConfig(
            dir,
            ["serve-events", "{port}", log],
            new Dictionary<string, Service?>
            {
                ["first"] = Define.DefineService(context => Recording(events, "first", context)),
                ["broken"] = broken,
                ["hanging"] = hanging,
                ["listening"] = NeverReady("listening", events),
                ["never"] = Define.DefineService(
                    context => Recording(events, "never", context),
                    needs: new Dictionary<string, Service> { ["hanging"] = hanging }
                ),
            },
            needs: new Dictionary<string, Service> { ["broken"] = broken }
        );
        using var subscription = E2E.RunEvents.Subscribe(new RunEventSubscriber("ready", runEvent =>
            {
                if (runEvent.Fact is SetupEvent { State: SetupState.Finished, Step: ServiceSetupStep service })
                {
                    lock (ready)
                    {
                        ready.Add(service.Name);
                    }

                    if (service.Name == "first")
                    {
                        firstReady.TrySetResult();
                    }
                }
            }));

        var outcome = await RunInProcess(config);

        Assert.Equal(["start first", "start broken", "start hanging", "start listening"], events.Take(4));
        Assert.Equal(["cancel listening", "stop hanging"], events.Skip(4).Take(2).Order(StringComparer.Ordinal));
        Assert.Equal(["stop first"], events.Skip(6));
        Assert.Equal(["first"], ready);
        Assert.Equal(
            [("SERVICE_START_FAILED", "service \"broken\" failed to start: port 4010 is taken")],
            RunErrors(outcome)
        );
        Assert.Equal(3, outcome.ExitCode);
        Assert.DoesNotContain(outcome.Report.Run.Results, result => result.Status == E2E.Reports.ResultStatus.Passed);
        Assert.False(File.Exists(log));
    }

    [Fact]
    public async Task Reports_a_cleanup_error_for_a_service_that_fails_to_stop_after_a_later_one_fails_to_start()
    {
        var first = Define.DefineService(_ => StopThrows("could not flush the inbox"));
        var config = ServerAppConfig(
            Directory.CreateTempSubdirectory("e2e-services-").FullName,
            ["serve", "{port}"],
            new Dictionary<string, Service?>
            {
                ["first"] = first,
                ["broken"] = Define.DefineService(
                    _ => Failing([], "broken", "port 4010 is taken", false),
                    needs: new Dictionary<string, Service> { ["first"] = first }
                ),
            }
        );
        var outcome = await RunInProcess(config);
        Assert.Equal(
            [
                ("SERVICE_START_FAILED", "service \"broken\" failed to start: port 4010 is taken", (ErrorPhase?)null),
                (
                    "SERVICE_STOP_FAILED",
                    "service \"first\" failed to stop: could not flush the inbox",
                    ErrorPhase.Cleanup
                ),
            ],
            RunErrorsWithPhase(outcome)
        );
    }

    [Fact]
    public async Task Cancels_every_service_still_starting_when_the_run_is_interrupted_and_starts_none_that_wait_for_one()
    {
        using var interrupt = new CancellationTokenSource();
        var events = new List<string>();
        var inbox = NeverReady("inbox", events);
        var config = ServerAppConfig(
            Directory.CreateTempSubdirectory("e2e-services-").FullName,
            ["serve", "{port}"],
            new Dictionary<string, Service?>
            {
                ["inbox"] = inbox,
                ["outbox"] = NeverReady("outbox", events),
                ["ready"] = Define.DefineService(_ => StopLogged(events, "ready")),
                ["waiting"] = Define.DefineService(
                    context => Recording(events, "waiting", context),
                    needs: new Dictionary<string, Service> { ["inbox"] = inbox }
                ),
            }
        );
        using var subscription = E2E.RunEvents.Subscribe(new RunEventSubscriber("interrupt", runEvent =>
            {
                if (runEvent.Fact is SetupEvent { State: SetupState.Finished, Step: ServiceSetupStep })
                {
                    interrupt.Cancel();
                }
            }));

        var outcome = await Runner.RunDiscoveredAsync(config, [Passes], _ => Task.CompletedTask, interrupt.Token);

        Assert.Equal(RunStatus.Interrupted, outcome.Status);
        Assert.Empty(RunErrors(outcome));
        Assert.Equal(["start inbox", "start outbox"], events.Take(2));
        Assert.Equal(["cancel inbox", "cancel outbox"], events.Skip(2).Take(2).Order(StringComparer.Ordinal));
        Assert.Equal(["stop ready"], events.Skip(4));
    }

    [Fact]
    public async Task Starts_server_services_that_do_not_need_each_other_at_once_each_on_a_port_of_its_own()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-peers-").FullName;
        Service Peer(string name, string other) =>
            Define.Server(
                new ServerOptions
                {
                    Executable = AppProgram.Executable,
                    ArgsFunction = (context, _) => Arguments("serve-peer", name, other, Port(context.Port)),
                    Cwd = dir,
                    InheritEnv = ["DOTNET_ROOT"],
                    StartupTimeout = TimeSpan.FromSeconds(20),
                    ShutdownTimeout = TimeSpan.FromSeconds(2),
                }
            );
        var config = ServerConfig(("web", Peer("web", "api")), ("api", Peer("api", "web")));
        var answers = new List<string>();
        using var http = new HttpClient();

        var outcome = await Runner.RunDiscoveredAsync(config, [Passes], async _ =>
        {
            var services = E2E.RunApps.ServicesOf(config);
            foreach (var name in new[] { "web", "api" })
            {
                var url = services.Get<ServerValue>(name).Url;
                answers.Add(name + " answers " + await http.GetStringAsync(new Uri(url)));
            }
        });

        Assert.Empty(RunErrors(outcome));
        Assert.Equal(["web answers web", "api answers api"], answers);
    }

    [Fact]
    public async Task Calls_no_args_or_env_function_of_a_server_that_is_still_picking_its_port_when_another_service_fails_to_start()
    {
        var called = new List<string>();
        var app = Define.Server(
            new ServerOptions
            {
                Executable = AppProgram.Executable,
                ArgsFunction = (context, _) =>
                {
                    called.Add("args");
                    return Arguments("serve", Port(context.Port));
                },
                EnvFunction = (context, _) =>
                {
                    called.Add("env");
                    return Variables(("PORT", Port(context.Port)));
                },
                InheritEnv = ["DOTNET_ROOT"],
            }
        );

        var outcome = await RunInProcess(
            ServerConfig(("app", app), ("broken", Define.DefineService(_ => FailsAtOnce("port 4010 is taken"))))
        );

        Assert.Equal(
            [("SERVICE_START_FAILED", "service \"broken\" failed to start: port 4010 is taken")],
            RunErrors(outcome)
        );
        Assert.Empty(called);
    }

    [Fact]
    public async Task Stops_the_process_of_a_server_that_still_starts_when_another_service_fails_to_start()
    {
        var events = EventsFile();
        var port = AppProgram.FreePort();
        var app = Define.Server(
            new ServerOptions
            {
                Executable = AppProgram.Executable,
                Args = ["serve-events", Port(port), events],
                EnvFunction = (_, _) => Variables(("PORT", Port(port))),
                Port = port,
                ReadyPath = "/never-ready",
                InheritEnv = ["DOTNET_ROOT"],
                ShutdownTimeout = TimeSpan.FromSeconds(2),
            }
        );
        var broken = Define.DefineService(_ => FailsOnceServed(port));

        var outcome = await RunInProcess(ServerConfig(("app", app), ("broken", broken)));

        Assert.Equal(
            [("SERVICE_START_FAILED", "service \"broken\" failed to start: port 4010 is taken")],
            RunErrors(outcome)
        );
        Assert.Equal([$"app start {Port(port)} ", "app stop"], Lines(events));
    }

    [Fact]
    public async Task Reports_service_inbox_finished_without_yielding_Yield_a_value_once_between_the_startup_code_and_the_stop_code()
    {
        var outcome = await RunInProcess(InboxConfig(Define.DefineService<object>(_ => Empty())));
        Assert.Equal(
            [
                (
                    "SERVICE_START_FAILED",
                    "service \"inbox\" finished without yielding. Yield a value once between the startup code and the stop code"
                ),
            ],
            RunErrors(outcome)
        );
    }

    [Fact]
    public async Task Reports_service_inbox_failed_to_start_no_inbox_today()
    {
        var outcome = await RunInProcess(
            InboxConfig(Define.DefineService<object>(_ => Failing([], "inbox", "no inbox today", false)))
        );
        Assert.Equal(
            [("SERVICE_START_FAILED", "service \"inbox\" failed to start: no inbox today")],
            RunErrors(outcome)
        );
    }

    [Fact]
    public async Task Reports_service_inbox_failed_to_stop_could_not_flush_the_inbox()
    {
        var outcome = await RunInProcess(
            InboxConfig(Define.DefineService(_ => StopThrows("could not flush the inbox")))
        );
        Assert.Equal(
            [("SERVICE_STOP_FAILED", "service \"inbox\" failed to stop: could not flush the inbox")],
            RunErrors(outcome)
        );
    }

    [Fact]
    public async Task Aborts_the_signal_and_fails_the_run_when_a_service_does_not_yield_within_the_start_limit()
    {
        var reason = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var slow = Define.DefineService<object>(
            context => WaitsForAbort(context.Signal, () => reason.TrySetResult(true)),
            startupTimeout: TimeSpan.FromMilliseconds(100)
        );
        var outcome = await RunInProcess(InboxConfig(slow, "slow"));
        Assert.Equal(
            [("SERVICE_START_FAILED", "service \"slow\" didn't yield within 0.1 seconds")],
            RunErrors(outcome)
        );
        Assert.True(await reason.Task.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Theory]
    [InlineData("first", new[] { "inbox" })]
    [InlineData("second", new[] { "inbox", "outbox" })]
    public async Task Starts_no_service_code_when_a_handler_of_the_starting_event_cancels_the_run(
        string cancelled,
        string[] starting
    )
    {
        _ = cancelled;
        var announced = new List<string>();
        using var interrupt = new CancellationTokenSource();
        var entered = false;
        // Upstream's `onEvent` run option: a sink of the run's events that aborts the interrupt signal on a service's `started` setup.
        using var subscription = E2E.RunEvents.Subscribe(new RunEventSubscriber("interrupt", runEvent =>
            {
                if (
                    runEvent.Fact is SetupEvent { State: SetupState.Started, Step: ServiceSetupStep service }
                    && service.Name is "inbox" or "outbox"
                )
                {
                    announced.Add(service.Name);
                    if (service.Name == starting[^1])
                    {
                        interrupt.Cancel();
                    }
                }
            }));
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineDefinition = new CoreFakeEngine().Engine,
                    Tests = [new InMemoryTest("passes", _ => Task.CompletedTask)],
                    Services = new Dictionary<string, Service>
                    {
                        ["inbox"] = Define.DefineService(_ => Entered(() => entered = true)),
                        ["outbox"] = Define.DefineService(_ => Entered(() => entered = true)),
                    },
                    InterruptSignal = interrupt.Token,
                }
            );
            Assert.Equal(RunStatus.Interrupted, outcome.Status);
            Assert.Equal(130, outcome.ExitCode);
            Assert.Equal(starting, announced);
            Assert.False(entered);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Aborts_the_signal_and_reports_a_cleanup_error_when_the_stop_code_does_not_finish_within_the_stop_limit()
    {
        var aborted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stuck = Define.DefineService(
            context => StopHangs(context.Signal, () => aborted.TrySetResult(true), []),
            shutdownTimeout: TimeSpan.FromMilliseconds(100)
        );
        var outcome = await RunInProcess(InboxConfig(stuck, "stuck"));
        Assert.Equal(
            [("SERVICE_STOP_FAILED", "service \"stuck\" didn't stop within 0.1 seconds", ErrorPhase.Cleanup)],
            RunErrorsWithPhase(outcome)
        );
        Assert.Equal([E2E.Reports.ResultStatus.Passed], outcome.Report.Run.Results.Select(result => result.Status));
        Assert.True(await aborted.Task.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task Aborts_the_signal_of_every_started_service_on_a_second_Ctrl_C_so_stop_code_can_wait_on_another_service()
    {
        using var interrupt = new CancellationTokenSource();
        using var force = new CancellationTokenSource();
        var firstAborted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var events = new List<string>();
        var config = InterruptingConfig(
            interrupt,
            ("first", Define.DefineService(context => AbortsWith(context.Signal, firstAborted, null, null))),
            (
                "second",
                Define.DefineService(
                    _ => ForcesThenWaits(force, firstAborted.Task, () => events.Add("stop second")),
                    shutdownTimeout: TimeSpan.FromMilliseconds(1000)
                )
            )
        );
        var outcome = await Runner.RunDiscoveredAsync(
            config,
            [Passes],
            _ => Task.CompletedTask,
            interrupt.Token,
            force.Token
        );
        Assert.Empty(RunErrors(outcome));
        Assert.Equal(["stop second"], events);
    }

    [Fact]
    public async Task Aborts_the_signal_of_the_stopping_service_and_of_the_ones_after_it_on_a_second_Ctrl_C()
    {
        using var interrupt = new CancellationTokenSource();
        using var force = new CancellationTokenSource();
        var events = new List<string>();
        var config = InterruptingConfig(
            interrupt,
            ("first", Define.DefineService(context => AbortsWith(context.Signal, null, events, "stop first"))),
            ("second", Define.DefineService(context => ForcesThenWaitsForSignal(force, context.Signal, events)))
        );
        var stopped = System.Diagnostics.Stopwatch.StartNew();
        var outcome = await Runner.RunDiscoveredAsync(
            config,
            [Passes],
            _ => Task.CompletedTask,
            interrupt.Token,
            force.Token
        );
        Assert.Equal(RunStatus.Interrupted, outcome.Status);
        Assert.Empty(RunErrors(outcome));
        Assert.Equal(["stop second", "stop first, aborted: True"], events);
        Assert.True(stopped.Elapsed < TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Stops_waiting_for_a_service_that_has_not_yielded_yet_on_a_second_Ctrl_C()
    {
        using var interrupt = new CancellationTokenSource();
        using var force = new CancellationTokenSource();
        var events = new List<string>();
        var late = Define.DefineService(context => LateYield(context.Signal, interrupt, force, events));
        var config = InboxConfig(late, "late");
        var stopped = System.Diagnostics.Stopwatch.StartNew();
        var outcome = await Runner.RunDiscoveredAsync(
            config,
            [Passes],
            _ => Task.CompletedTask,
            interrupt.Token,
            force.Token
        );
        Assert.Equal(RunStatus.Interrupted, outcome.Status);
        Assert.Empty(RunErrors(outcome));
        Assert.Empty(events);
        Assert.True(stopped.Elapsed < TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Ends_a_service_that_yields_a_second_time_and_runs_its_finally_block()
    {
        var finished = false;
        var outcome = await RunInProcess(
            InboxConfig(Define.DefineService(_ => YieldsTwice(() => finished = true)), "twice")
        );
        Assert.Equal(
            [
                (
                    "SERVICE_STOP_FAILED",
                    "service \"twice\" yielded a second time. Yield only once, and put stop code after the yield",
                    null
                ),
            ],
            RunErrorsWithPhase(outcome).Select(error => (error.Code, error.Message, (ErrorPhase?)null))
        );
        Assert.True(finished);
    }

    [Fact]
    public async Task Stops_the_services_before_one_that_fails_to_stop_whichever_way_it_fails()
    {
        var events = new List<string>();
        var stuckAborted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var config = ServerAppConfig(
            Directory.CreateTempSubdirectory("e2e-services-").FullName,
            ["serve", "{port}"],
            new Dictionary<string, Service?>
            {
                ["first"] = Define.DefineService(_ => StopLogged(events, "first")),
                ["throwing"] = Define.DefineService(_ => StopThrows("could not flush the inbox", events, "throwing")),
                ["twice"] = Define.DefineService(_ => YieldsTwiceLogged(events)),
                ["stuck"] = Define.DefineService(
                    context => StopHangs(context.Signal, () => stuckAborted.TrySetResult(true), events),
                    shutdownTimeout: TimeSpan.FromMilliseconds(100)
                ),
            }
        );
        var outcome = await RunInProcess(config);
        Assert.Equal(
            [
                ("SERVICE_STOP_FAILED", "service \"stuck\" didn't stop within 0.1 seconds", ErrorPhase.Cleanup),
                (
                    "SERVICE_STOP_FAILED",
                    "service \"twice\" yielded a second time. Yield only once, and put stop code after the yield",
                    ErrorPhase.Cleanup
                ),
                (
                    "SERVICE_STOP_FAILED",
                    "service \"throwing\" failed to stop: could not flush the inbox",
                    ErrorPhase.Cleanup
                ),
            ],
            RunErrorsWithPhase(outcome)
        );
        Assert.Equal(["stop stuck", "stop twice", "stop throwing", "stop first"], events);
        Assert.True(await stuckAborted.Task.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void Digests_services_by_name_and_autoStart()
    {
        var plain = ServerAppConfig(
            Directory.CreateTempSubdirectory("e2e-services-").FullName,
            ["serve", "{port}"],
            new Dictionary<string, Service?>()
        );
        var service = Define.DefineService(_ => Entered(() => { }));
        var onDemand = Define.DefineService(_ => Entered(() => { }), autoStart: false);
        var withService = ResolvedConfig.ComputeConfigDigest(plain.WithService("service", service));
        Assert.NotEqual(ResolvedConfig.ComputeConfigDigest(plain), withService);
        Assert.NotEqual(withService, ResolvedConfig.ComputeConfigDigest(plain.WithService("service", onDemand)));
    }

    // Upstream's it runs the agent tool in a worker process, over the wire; the port runs the test in the process that started the
    // services, so the tool reads the service's own object instead of a copy. The data and function assertions are the same.
    [Fact]
    public async Task Partial_Gives_an_agent_tool_built_from_the_services_the_services_data_and_functions_in_the_runner_process()
    {
        var project = RunProject.CreateProject();
        var events = new List<string>();
        var model = new FakeLoopModel(call =>
            call.ToolResults is { Count: 0 }
                ? ModelResponses.Call("record", new { what = "from the agent" })
                : ModelResponses.Done(
                    call.LastToolResult == "http://alpha.test 14" ? "passed" : "failed",
                    call.LastToolResult ?? "nothing read"
                )
        );
        string? summary = null;
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                FactoryRunOptions(model, [new InMemoryTest("records through the agent", async session =>
                        {
                            await session.Screen.NavigateAsync("/");
                            summary = (await session.Agent.ActAsync("record from the agent")).Summary;
                        })], AlphaLogged(events))
            );
            Assert.Empty(RunErrors(outcome));
            Assert.Equal([E2E.Reports.ResultStatus.Passed], outcome.Report.Run.Results.Select(result => result.Status));
            Assert.Equal("http://alpha.test 14", summary);
            Assert.Equal(["start alpha", "alpha record from the agent", "stop alpha"], events);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Theory]
    [InlineData("throws", "agents.default.tools.record threw while it built its tool: alpha is not ready")]
    [InlineData(
        "no-tool",
        "agents.default.tools.record was not created with defineTool; undeclared semantics are not trusted"
    )]
    [InlineData("buyer", "agents.buyer.tools.record threw while it built its tool: alpha is not ready")]
    public async Task Fails_the_run_before_the_app_command_starts_when_a_factory_fails_and_stops_the_services(
        string kind,
        string message
    )
    {
        // Upstream's it.each also has a promise row and a no-execute row. A promise cannot be written here (the delegate
        // returns its tool synchronously), and the no-execute row is the Partial_ test below: the tool's constructor refuses
        // a missing execute function inside the factory, so it reads as a throw.
        var dir = Directory.CreateTempSubdirectory("e2e-services-").FullName;
        var events = new List<string>();
        AgentToolFactory factory =
            kind == "no-tool" ? _ => null! : _ => throw new InvalidOperationException("alpha is not ready");
        var config = TargetsWithoutAnApp(
                dir,
                new Dictionary<string, Service?>
                {
                    ["alpha"] = Define.DefineService(context => Recording(events, "alpha", context)),
                },
                kind == "buyer" ? "\"buyer\": {}" : null
            )
            .WithToolFactories(
                new Dictionary<string, AgentToolFactory> { ["record"] = factory },
                kind == "buyer" ? "buyer" : null
            );
        var outcome = await RunInProcess(config);
        Assert.Equal([("INVALID_CONFIG", message)], RunErrors(outcome));
        Assert.Equal(2, outcome.ExitCode);
        Assert.Equal(["start alpha", "stop alpha"], events);
    }

    [Fact]
    public async Task Partial_Fails_the_run_before_the_app_command_starts_when_a_factory_returns_a_tool_with_no_execute_function()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-services-").FullName;
        var events = new List<string>();
        var config = TargetsWithoutAnApp(
                dir,
                new Dictionary<string, Service?>
                {
                    ["alpha"] = Define.DefineService(context => Recording(events, "alpha", context)),
                },
                null
            )
            .WithToolFactories(
                new Dictionary<string, AgentToolFactory>
                {
                    ["record"] = _ => new AgentTool(
                        "records",
                        ToolSchema(),
                        false,
                        (Func<JsonObject, CancellationToken, Task<string>>)null!
                    ),
                }
            );
        var outcome = await RunInProcess(config);
        var error = Assert.Single(RunErrors(outcome));
        Assert.Equal("INVALID_CONFIG", error.Code);
        Assert.Contains(
            "agents.default.tools.record threw while it built its tool:",
            error.Message,
            StringComparison.Ordinal
        );
        Assert.Equal(2, outcome.ExitCode);
        Assert.Equal(["start alpha", "stop alpha"], events);
    }

    // Upstream lists through `e2e list`; the port has no list command, so the selection that lists a run's tests stands in:
    // it resolves no factory and starts no service.
    [Fact]
    public async Task Partial_Lists_tests_without_calling_a_tool_factory()
    {
        var calls = 0;
        var config = ServerAppConfig(
                Directory.CreateTempSubdirectory("e2e-services-").FullName,
                ["serve", "{port}"],
                new Dictionary<string, Service?>()
            )
            .WithToolFactories(
                new Dictionary<string, AgentToolFactory>
                {
                    ["record"] = _ =>
                    {
                        calls++;
                        return ReadOnlyTool();
                    },
                }
            );
        var selection = await HostTestFilters.ExcludeAsync(
            config,
            [],
            null,
            [Passes],
            _ => { },
            CancellationToken.None
        );
        Assert.Equal(
            new[] { "passes" },
            new[] { Passes }.Where(test => !selection.Excluded.ContainsKey(test.Key)).Select(test => test.Title)
        );
        Assert.Equal(0, calls);
    }

    // Upstream's it.each runs through the in-process runner, where the factory failure is one run error, not a failure of
    // every attempt: `Runner.RunAsync` checks the merged run agents once, before the attempt loop.
    [Fact]
    public async Task Fails_an_in_memory_run_once_when_a_factory_throws_without_running_any_attempt()
    {
        var project = RunProject.CreateProject();
        var events = new List<string>();
        var calls = 0;
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineDefinition = CounterPage.Engine(CounterPage.World()),
                    Tests =
                    [
                        new InMemoryTest("passes", _ => Task.CompletedTask),
                        new InMemoryTest("passes again", _ => Task.CompletedTask),
                    ],
                    Services = new Dictionary<string, Service> { ["alpha"] = AlphaLogged(events) },
                    Agents = new Dictionary<string, AgentOptions>
                    {
                        ["default"] = new AgentOptions
                        {
                            ToolFactories = new Dictionary<string, AgentToolFactory>
                            {
                                ["record"] = _ =>
                                {
                                    calls++;
                                    throw new InvalidOperationException("alpha is not ready");
                                },
                            },
                        },
                    },
                }
            );
            Assert.Equal(1, calls);
            Assert.Equal(
                [("INVALID_CONFIG", "agents.default.tools.record threw while it built its tool: alpha is not ready")],
                RunErrors(outcome)
            );
            Assert.Equal(2, outcome.ExitCode);
            Assert.Equal(["start alpha", "stop alpha"], events);
            Assert.DoesNotContain(outcome.Report.Run.Results, result =>
                result.Status == E2E.Reports.ResultStatus.Passed
            );
        }
        finally
        {
            project.Cleanup();
        }
    }

    // Partial_: the port has no workers; its one in-process run is the worker here, and the factory still builds once for
    // every test of the run (asserted directly, where upstream reads it from the two steps' explanations).
    [Fact]
    public async Task Partial_Builds_a_tool_from_its_factory_once_per_worker_so_every_test_the_worker_runs_reads_the_same_tool()
    {
        var project = RunProject.CreateProject();
        var builds = 0;
        var summaries = new List<string>();
        var model = new FakeLoopModel(call =>
            call.ToolResults is { Count: 0 }
                ? ModelResponses.Call("read_build", new { })
                : ModelResponses.Done("passed", call.LastToolResult ?? "nothing read")
        );
        AgentToolFactory readBuild = _ =>
        {
            var build = Interlocked.Increment(ref builds);
            return new AgentTool("reads the build", ToolSchema(), false, (_, _) => Task.FromResult($"build {build}"));
        };
        InMemoryTest Reads(string title) => new(title, async session =>
            {
                await session.Screen.NavigateAsync("/");
                summaries.Add((await session.Agent.ActAsync("read the build")).Summary);
            });
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineDefinition = CounterPage.Engine(CounterPage.World()),
                    Tests = [Reads("reads the build first"), Reads("reads the build again")],
                    NoCache = true,
                    Agents = new Dictionary<string, AgentOptions>
                    {
                        ["default"] = new AgentOptions
                        {
                            Model = model.Model,
                            ToolFactories = new Dictionary<string, AgentToolFactory> { ["read_build"] = readBuild },
                        },
                    },
                }
            );
            Assert.Empty(RunErrors(outcome));
            Assert.Equal(2, summaries.Count);
            Assert.Matches(new System.Text.RegularExpressions.Regex("^build \\d+$"), summaries[0]);
            Assert.Equal(summaries[0], summaries[1]);
            Assert.Equal(1, builds);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Calls_no_tool_factory_when_the_run_has_no_test_to_run()
    {
        var calls = 0;
        var config = ServerAppConfig(
                Directory.CreateTempSubdirectory("e2e-services-").FullName,
                ["serve", "{port}"],
                new Dictionary<string, Service?>()
            )
            .WithToolFactories(
                new Dictionary<string, AgentToolFactory>
                {
                    ["record"] = _ =>
                    {
                        calls++;
                        return ReadOnlyTool();
                    },
                }
            );
        var outcome = await Runner.RunDiscoveredAsync(config, [], _ => Task.CompletedTask);
        Assert.Empty(RunErrors(outcome));
        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task Replays_a_step_whole_calling_again_the_tool_passed_to_the_call_in_place_of_a_configured_factory_tool_of_its_name()
    {
        var project = RunProject.CreateProject();
        var serviceReads = 0;
        var summaries = new List<string>();
        var model = new FakeLoopModel(call =>
        {
            var turn = call.ToolResults?.Count ?? 0;
            return turn switch
            {
                0 => ModelResponses.Tap("button", "Start"),
                1 => ModelResponses.Call("read_inbox", new { }),
                2 => ModelResponses.Tap("button", "Finish"),
                _ => ModelResponses.Call(
                    "complete_step",
                    new
                    {
                        status = "passed",
                        summary = call.ToolResults!.Any(result =>
                            result.Contains("from the call", StringComparison.Ordinal)
                        )
                            ? "from the call"
                            : "nothing read",
                        verify = new[]
                        {
                            new
                            {
                                role = "status",
                                name = "Progress",
                                check = "exact",
                                expected = "Done",
                            },
                        },
                    }
                ),
            };
        });
        AgentToolFactory factory = services =>
        {
            var inbox = services.Get<InboxService>("inbox");
            return new AgentTool("reads the inbox", ToolSchema(), false, (_, _) => Task.FromResult(inbox.Read()));
        };
        var readInbox = new AgentTool("reads the inbox", ToolSchema(), false, (_, _) =>
            Task.FromResult("from the call")
        );
        RunProjectOptions Options() =>
            new()
            {
                EngineDefinition = CounterPage.Engine(StartFinishWorld()),
                Tests = [new InMemoryTest("reads the inbox the call passes", async session =>
                    {
                        await session.Screen.NavigateAsync("/");
                        var result = await session.Agent.ActAsync(
                            "read the inbox",
                            new ActOptions { Tools = new Dictionary<string, AgentTool?> { ["read_inbox"] = readInbox } }
                        );
                        await Expect.That(session.Screen.GetByRole("status", "Progress")).ToHaveTextAsync("Done");
                        summaries.Add(result.Summary);
                    })],
                Config = """{ "cache": { "mode": "read-write" } }""",
                Services = new Dictionary<string, Service>
                {
                    ["inbox"] = Define.DefineService(_ =>
                        Once(
                            new InboxService(() =>
                            {
                                Interlocked.Increment(ref serviceReads);
                                return "from the service";
                            })
                        )
                    ),
                },
                Agents = new Dictionary<string, AgentOptions>
                {
                    ["default"] = new AgentOptions
                    {
                        Model = model.Model,
                        ToolFactories = new Dictionary<string, AgentToolFactory> { ["read_inbox"] = factory },
                    },
                },
            };
        try
        {
            var recorded = await RunProject.RunExistingAsync(project, Options());
            Assert.Equal("from the call", Assert.Single(summaries));
            var callsAfterRecord = model.Calls.Count;

            var replayed = await RunProject.RunExistingAsync(project, Options());
            var step = ActStep(replayed, "reads the inbox the call passes");
            Assert.Equal(E2E.Reports.CacheMode.SelfFinalized, step.Cache!.Mode);
            Assert.Equal(3, step.Cache.ReplayedActions);
            Assert.Equal(3, step.Cache.TotalActions);
            Assert.Equal(0, step.Metrics!.ModelCalls);
            Assert.Equal(callsAfterRecord, model.Calls.Count);
            Assert.Equal(0, serviceReads);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Replays_each_step_up_to_the_first_service_tool_whose_data_changed_since_the_recording()
    {
        var project = RunProject.CreateProject();
        var round = 0;
        int inboxReads = 0,
            profileReads = 0,
            noteReads = 0;
        var tools = new Dictionary<string, string>
        {
            ["inbox"] = "read_inbox",
            ["profile"] = "read_profile",
            ["note"] = "read_note",
        };
        var model = new FakeLoopModel(call =>
        {
            var replayed = call.PromptText.Contains("Cached replay already performed", StringComparison.Ordinal);
            var turn = (call.ToolResults?.Count ?? 0) + (replayed ? 1 : 0);
            var source = tools.Keys.FirstOrDefault(key =>
                call.PromptText.Contains("from the " + key, StringComparison.Ordinal)
            ) ?? "note";
            if (turn == 0)
            {
                return ModelResponses.Tap("button", "Start");
            }

            if (turn == 1)
            {
                return ModelResponses.Call(tools[source], new { });
            }

            if (turn == 2)
            {
                return ModelResponses.Tap("button", "Finish");
            }

            return ModelResponses.Call(
                "complete_step",
                new
                {
                    status = "passed",
                    summary = call.ToolResults?.FirstOrDefault(result =>
                        result.StartsWith("code", StringComparison.Ordinal)
                        || result.StartsWith("ada", StringComparison.Ordinal)
                        || result.StartsWith("note", StringComparison.Ordinal)
                    )
                        ?? "nothing read",
                    verify = new[]
                    {
                        new
                        {
                            role = "status",
                            name = "Progress",
                            check = "exact",
                            expected = "Done",
                        },
                    },
                }
            );
        });
        AgentToolFactory readInbox = services =>
        {
            var backend = services.Get<BackendService>("backend");
            return new AgentTool("reads the inbox", ToolSchema(), false, (_, _) => Task.FromResult(backend.Inbox()));
        };
        AgentToolFactory readProfile = services =>
        {
            var backend = services.Get<BackendService>("backend");
            return new AgentTool("reads the profile", ToolSchema(), false, (_, _) =>
                Task.FromResult(backend.Profile())
            );
        };
        var readNote = new AgentTool("reads a note", ToolSchema(), false, (_, _) =>
        {
            Interlocked.Increment(ref noteReads);
            return Task.FromResult("note");
        });
        InMemoryTest Uses(string source) => new($"uses what it reads from the {source}", async session =>
            {
                await session.Screen.NavigateAsync("/");
                await session.Agent.ActAsync($"use what you read from the {source}");
                await Expect.That(session.Screen.GetByRole("status", "Progress")).ToHaveTextAsync("Done");
            });
        RunProjectOptions Options() =>
            new()
            {
                EngineDefinition = CounterPage.Engine(StartFinishWorld()),
                Tests = [Uses("inbox"), Uses("profile"), Uses("note")],
                Config = """{ "cache": { "mode": "read-write" } }""",
                Services = new Dictionary<string, Service>
                {
                    ["backend"] = Define.DefineService(_ =>
                        Once(
                            new BackendService(
                                () =>
                                {
                                    Interlocked.Increment(ref inboxReads);
                                    return $"code {round}";
                                },
                                () =>
                                {
                                    Interlocked.Increment(ref profileReads);
                                    return "ada@test";
                                }
                            )
                        )
                    ),
                },
                Agents = new Dictionary<string, AgentOptions>
                {
                    ["default"] = new AgentOptions
                    {
                        Model = model.Model,
                        ToolFactories = new Dictionary<string, AgentToolFactory>
                        {
                            ["read_inbox"] = readInbox,
                            ["read_profile"] = readProfile,
                        },
                        Tools = new Dictionary<string, AgentTool> { ["read_note"] = readNote },
                    },
                },
            };
        try
        {
            round = 1;
            var recorded = await RunProject.RunExistingAsync(project, Options());
            Assert.Equal(
                [E2E.Reports.ResultStatus.Passed, E2E.Reports.ResultStatus.Passed, E2E.Reports.ResultStatus.Passed],
                recorded.Report.Run.Results.Select(result => result.Status)
            );

            round = 2;
            var replayed = await RunProject.RunExistingAsync(project, Options());
            Assert.Equal(
                [E2E.Reports.ResultStatus.Passed, E2E.Reports.ResultStatus.Passed, E2E.Reports.ResultStatus.Passed],
                replayed.Report.Run.Results.Select(result => result.Status)
            );
            var inboxStep = ActStep(replayed, "uses what it reads from the inbox");
            Assert.Equal(E2E.Reports.CacheMissReason.Gap, inboxStep.Cache!.Reason);
            Assert.Equal(2, inboxStep.Cache.ReplayedActions);
            Assert.Equal(3, inboxStep.Cache.TotalActions);
            Assert.Equal("code 2", inboxStep.Explanation);
            foreach (var source in new[] { "profile", "note" })
            {
                var step = ActStep(replayed, $"uses what it reads from the {source}");
                Assert.Equal(E2E.Reports.CacheMode.SelfFinalized, step.Cache!.Mode);
                Assert.Equal(3, step.Cache.ReplayedActions);
                Assert.Equal(3, step.Cache.TotalActions);
                Assert.Equal(0, step.Metrics!.ModelCalls);
                // The recorded verdict quoted what the tool returned, which a later run can differ from.
                Assert.Matches("recorded verdict: step passed\\z", step.Explanation);
            }

            // The replay runs every tool again; the model runs the inbox once more after the hand-off.
            Assert.Equal([3, 2, 2], [inboxReads, profileReads, noteReads]);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Records_a_sign_in_entry_again_each_run_the_emailed_code_changes()
    {
        var project = RunProject.CreateProject();
        var code = "481920";
        var submitted = new List<string>();
        var model = new FakeLoopModel(call =>
        {
            var screen = call.PromptText + "\n" + string.Join('\n', call.ToolResults ?? []);
            // After the hand-off the replay has tapped "Send code" and run read_code already.
            var turn =
                (call.ToolResults?.Count ?? 0)
                + (call.PromptText.Contains("Cached replay already performed", StringComparison.Ordinal) ? 2 : 0);
            // The code comes from the tool's result, or from the hand-off notice when the replay ran the tool.
            var read = System.Text.RegularExpressions.Regex.Match(screen, "\"code\":\\s*\"(\\d+)\"").Groups[1].Value;
            return turn switch
            {
                0 => ModelResponses.Tap("button", "Send code"),
                1 => ModelResponses.Call("read_code", new { address = "ada@test" }),
                2 => ModelResponses.Fill("textbox", "Code", read.Length == 0 ? "no code" : read),
                3 => ModelResponses.Tap("button", "Verify"),
                _ => ModelResponses.Call(
                    "complete_step",
                    new
                    {
                        status = "passed",
                        summary = $"signed in with {code}",
                        verify = new[]
                        {
                            new
                            {
                                role = "status",
                                name = "Status",
                                check = "exact",
                                expected = "Verified",
                            },
                        },
                    }
                ),
            };
        });
        AgentToolFactory readCode = services =>
        {
            var mail = services.Get<MailService>("mail");
            return new AgentTool(
                "reads the latest sign-in mail",
                new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = new JsonObject { ["address"] = new JsonObject { ["type"] = "string" } },
                    ["required"] = new JsonArray("address"),
                    ["additionalProperties"] = false,
                },
                false,
                (input, _, _) => Task.FromResult<JsonNode?>(mail.Latest((string)input["address"]!))
            );
        };
        DocumentWorld World() => new DocumentWorld().Map("/", page =>
            {
                var status = page.Status("Status");
                status.Text = "Waiting";
                page.Button("Send code", () => status.Text = "Sent");
                var field = page.Textbox("Code", "");
                page.Button("Verify", () =>
                {
                    submitted.Add(field.Value ?? "");
                    status.Text = field.Value == code ? "Verified" : "Rejected";
                });
            });
        RunProjectOptions Options() =>
            new()
            {
                EngineDefinition = CounterPage.Engine(World()),
                Tests = [new InMemoryTest("signs in with the emailed code", async session =>
                    {
                        await session.Screen.NavigateAsync("/");
                        await session.Agent.ActAsync("sign in as ada@test with the code from the inbox");
                        await Expect.That(session.Screen.GetByRole("status", "Status")).ToHaveTextAsync("Verified");
                    })],
                Config = """{ "cache": { "mode": "read-write" } }""",
                Services = new Dictionary<string, Service>
                {
                    ["mail"] = Define.DefineService(_ =>
                        Once(
                            new MailService(address => new JsonObject
                            {
                                ["to"] = address,
                                ["code"] = code,
                                ["subject"] = "Your sign-in code",
                            })
                        )
                    ),
                },
                Agents = new Dictionary<string, AgentOptions>
                {
                    ["default"] = new AgentOptions
                    {
                        Model = model.Model,
                        ToolFactories = new Dictionary<string, AgentToolFactory> { ["read_code"] = readCode },
                    },
                },
            };
        string Cached() =>
            string.Join(
                '\n',
                Directory
                    .EnumerateFiles(
                        Path.Combine(project.Dir, ".e2e", "cache"),
                        RecordingFiles.Pattern,
                        SearchOption.AllDirectories
                    )
                    .Order(StringComparer.Ordinal)
                    .Select(File.ReadAllText)
            );
        try
        {
            var recorded = await RunProject.RunExistingAsync(project, Options());
            Assert.Equal(E2E.Reports.CacheMode.Missed, ActStep(recorded, "signs in with the emailed code").Cache!.Mode);

            var previous = Cached();
            foreach (var next in new[] { "773311", "550142" })
            {
                code = next;
                var replayed = await RunProject.RunExistingAsync(project, Options());

                Assert.Equal(
                    E2E.Reports.ResultStatus.Passed,
                    RunProject.ResultByTitle(replayed, "signs in with the emailed code").Status
                );
                var step = ActStep(replayed, "signs in with the emailed code");
                Assert.Equal(E2E.Reports.CacheMode.AgentConcluded, step.Cache!.Mode);
                Assert.Equal(E2E.Reports.CacheMissReason.Gap, step.Cache.Reason);
                Assert.Equal(2, step.Cache.ReplayedActions);
                Assert.Equal(4, step.Cache.TotalActions);

                var stored = Cached();
                Assert.NotEqual(previous, stored);
                Assert.Contains(next, stored, StringComparison.Ordinal);
                previous = stored;
            }

            Assert.Equal(["481920", "773311", "550142"], submitted);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Theory]
    [InlineData("a tool output", false)]
    [InlineData("a replayed action summary", true)]
    public async Task Never_hands_the_model_a_tool_output_or_replayed_action_summary_that_holds_a_secret_the_cached_run_resolved_later(
        string label,
        bool typesNote
    )
    {
        Assert.NotEmpty(label);
        var project = RunProject.CreateProject();
        const string pin = "pin-4829107";
        var run = 1;
        var seen = new List<string>();
        var readPin = new AgentTool("reads the PIN", ToolSchema(), false, (_, _) => Task.FromResult(pin));
        var model = new FakeLoopModel(call =>
        {
            var screen = call.PromptText + "\n" + string.Join('\n', call.ToolResults ?? []);
            if (run == 2)
            {
                seen.Add(call.PromptText);
                seen.AddRange(call.ToolResults ?? []);
            }

            if (call.PromptText.Contains("Cached replay already performed", StringComparison.Ordinal))
            {
                return (call.ToolResults?.Count ?? 0) == 0
                    ? ModelResponses.Tap("button", "Continue")
                    : ModelResponses.Call(
                        "complete_step",
                        new
                        {
                            status = "passed",
                            summary = "done",
                            verify = new[]
                            {
                                new
                                {
                                    role = "status",
                                    name = "Progress",
                                    check = "exact",
                                    expected = "Done",
                                },
                            },
                        }
                    );
            }

            ModelResponse[] turns =
            [
                ModelResponses.Call("read_pin", new { }),
                .. typesNote ? [ModelResponses.Fill("textbox", "Note", pin)] : Array.Empty<ModelResponse>(),
                ModelResponses.Call(
                    "type_secret",
                    new
                    {
                        target = E2E.Tests.AgentActVerbs.GesturesSession.RefFor(screen, "textbox \"PIN\""),
                        name = "pin",
                    }
                ),
                ModelResponses.Tap("button", "Go"),
            ];
            var turn = call.ToolResults?.Count ?? 0;
            return turn < turns.Length
                ? turns[turn]
                : ModelResponses.Call(
                    "complete_step",
                    new
                    {
                        status = "passed",
                        summary = "done",
                        verify = new[]
                        {
                            new
                            {
                                role = "status",
                                name = "Progress",
                                check = "exact",
                                expected = "Done",
                            },
                        },
                    }
                );
        });
        // The second run renames the button, so the replayed tap misses and the step is handed off.
        DocumentWorld World() => new DocumentWorld().Map("/", page =>
            {
                var status = page.Status("Progress");
                status.Text = "Waiting";
                page.Textbox("Note", "");
                page.Textbox("PIN", "");
                page.Button(run == 1 ? "Go" : "Continue", () => status.Text = "Done");
            });
        RunProjectOptions Options() =>
            new()
            {
                EngineDefinition = CounterPage.Engine(World()),
                Tests = [new InMemoryTest("enters the PIN", async session =>
                    {
                        await session.Screen.NavigateAsync("/");
                        await session.Agent.ActAsync(
                            "read the PIN and enter it",
                            new ActOptions
                            {
                                Params = new Dictionary<string, object?> { ["pin"] = E2E.Secrets.Current.Get("pin") },
                            }
                        );
                        await Expect.That(session.Screen.GetByRole("status", "Progress")).ToHaveTextAsync("Done");
                    })],
                Config = """{ "cache": { "mode": "read-write" } }""",
                // Resolved only when the step fills it, after the tool returned it.
                SecretProviders = new Dictionary<string, SecretProvider>
                {
                    ["pin"] = _ => Task.FromResult(run == 1 && typesNote ? "initial-pin-000" : pin),
                },
                Agents = new Dictionary<string, AgentOptions>
                {
                    ["default"] = new AgentOptions
                    {
                        Model = model.Model,
                        Tools = new Dictionary<string, AgentTool> { ["read_pin"] = readPin },
                    },
                },
            };
        try
        {
            var recorded = RunProject.ResultByTitle(
                await RunProject.RunExistingAsync(project, Options()),
                "enters the PIN"
            );
            Assert.True(
                recorded.Status == E2E.Reports.ResultStatus.Passed,
                recorded.Attempts.FirstOrDefault()?.Error?.Message
            );

            run = 2;
            var replayed = await RunProject.RunExistingAsync(project, Options());

            var second = RunProject.ResultByTitle(replayed, "enters the PIN");
            Assert.True(
                second.Status == E2E.Reports.ResultStatus.Passed,
                second.Attempts.FirstOrDefault()?.Error?.Message
            );
            var step = ActStep(replayed, "enters the PIN");
            Assert.Equal(E2E.Reports.CacheMode.AgentConcluded, step.Cache!.Mode);
            Assert.Equal(typesNote ? 3 : 2, step.Cache.ReplayedActions);
            Assert.Contains("1. tool read_pin", string.Join('\n', seen), StringComparison.Ordinal);
            Assert.DoesNotContain(pin, string.Join('\n', seen), StringComparison.Ordinal);
        }
        finally
        {
            project.Cleanup();
        }
    }

    private static readonly DiscoveredTest Passes = new(
        "E2E.Tests.Services.a",
        "E2E.Tests.Services",
        "a",
        "passes",
        []
    );

    // Upstream's `commandTarget(() => { interrupt.abort(); return {}; })` over the given services: the first Ctrl+C lands while the app command starts.
    [Fact]
    public async Task Calls_args_and_env_functions_once_after_the_services_before_them_start()
    {
        var events = EventsFile();
        var port = AppProgram.FreePort();
        var seen = new List<(string From, int Port, string Alpha)>();
        var notices = new List<string>();
        var alpha = Yielding(new Alpha("http://alpha.test"));
        var app = Define.Server(
            new ServerOptions
            {
                Executable = AppProgram.Executable,
                Port = port,
                InheritEnv = ["DOTNET_ROOT"],
                ShutdownTimeout = TimeSpan.FromSeconds(2),
                Needs = new Dictionary<string, Service> { ["alpha"] = alpha },
                ArgsFunction = (context, _) =>
                {
                    seen.Add(("args", context.Port, context.Services.Get<Alpha>("alpha").Url));
                    return Arguments("serve-events", Port(context.Port), events);
                },
                EnvFunction = (context, _) =>
                {
                    var url = context.Services.Get<Alpha>("alpha").Url;
                    seen.Add(("env", context.Port, url));
                    return Variables(("PORT", Port(context.Port)), ("ALPHA_URL", url));
                },
            }
        );
        using var subscription = Notices(notices);

        var outcome = await RunInProcess(ServerConfig(("alpha", alpha), ("app", app)));

        Assert.Equal([("args", port, "http://alpha.test"), ("env", port, "http://alpha.test")], seen);
        Assert.Equal([$"app start {port} http://alpha.test", "app stop"], Lines(events));
        Assert.Empty(RunErrors(outcome));
        Assert.DoesNotContain(notices, notice => notice.Contains("didn't get the variables", StringComparison.Ordinal));
    }

    // Upstream's it.each has four rows: a number, a string, and a Map are not expressible (the function returns a dictionary of strings), so the
    // throwing row is ported here.
    [Fact]
    public async Task Partial_Fails_the_run_before_spawning_when_an_env_function_returns_service_app_server_env_threw_no_port_today()
    {
        var events = EventsFile();
        var outcome = await RunInProcess(
            ServerConfig(("app", AppServer(events, (_, _) => throw new InvalidOperationException("no port today"))))
        );

        Assert.Equal([("INVALID_CONFIG", "service \"app\": server() env threw: no port today")], RunErrors(outcome));
        Assert.False(File.Exists(events));
    }

    [Fact]
    public async Task Keeps_the_code_of_an_error_an_env_function_throws_with_one()
    {
        var outcome = await RunInProcess(
            ServerConfig(
                (
                    "app",
                    AppServer(EventsFile(), (_, _) =>
                        throw new EngineException("APP_UNREACHABLE", "the database is down")
                    )
                )
            )
        );

        Assert.Equal([("APP_UNREACHABLE", "service \"app\": the database is down")], RunErrors(outcome));
    }

    [Fact]
    public async Task Serves_the_targets_of_one_run_from_one_server_and_gives_every_run_its_own_port()
    {
        var events = EventsFile();
        var ports = new System.Collections.Concurrent.ConcurrentQueue<int>();
        async Task<RunOutcome> Run()
        {
            var project = RunProject.CreateProject();
            var server = Define.Server(
                new ServerOptions
                {
                    Executable = AppProgram.Executable,
                    // The app reads its port from the arguments, where upstream's reads PORT.
                    ArgsFunction = (context, _) => Arguments("serve-events", Port(context.Port), events),
                    EnvFunction = (context, _) =>
                    {
                        ports.Enqueue(context.Port);
                        return Variables(("PORT", Port(context.Port)), ("ALPHA_URL", "shared"));
                    },
                    InheritEnv = ["DOTNET_ROOT"],
                    ShutdownTimeout = TimeSpan.FromSeconds(2),
                }
            );
            return await Runner.RunAsync(
                new RunOptions
                {
                    Cwd = project.Dir,
                    RawConfig = """
                    { "cache": "off", "targets": [
                      { "name": "chromium", "platform": "web", "app": { "service": "frontend" } },
                      { "name": "firefox", "platform": "web", "app": { "service": "frontend" } }
                    ] }
                    """,
                    Tests = new InMemoryTests(RunProject.SuiteFile, [new("passes", _ => Task.CompletedTask)]),
                    Env = new Dictionary<string, string?> { ["CI"] = "" },
                    EngineDefinition = new CoreFakeEngine().Engine,
                    Services = new Dictionary<string, Service> { ["frontend"] = server },
                }
            );
        }

        var runs = await Task.WhenAll(Run(), Run());

        Assert.All(runs, outcome =>
        {
            Assert.Equal(0, outcome.ExitCode);
            Assert.Equal(
                2,
                outcome.Report.Run.Results.Count(result => result.Status == E2E.Reports.ResultStatus.Passed)
            );
        });
        Assert.Equal(2, ports.Count);
        Assert.Equal(2, ports.Distinct().Count());
        Assert.Equal(
            ports.Select(port => $"app start {Port(port)} shared").Order(StringComparer.Ordinal),
            Lines(events)
                .Where(line => line.StartsWith("app start", StringComparison.Ordinal))
                .Order(StringComparer.Ordinal)
        );
    }

    [Fact]
    public async Task Runs_a_server_as_a_plain_service_when_its_start_is_called_directly()
    {
        var events = EventsFile();
        var port = AppProgram.FreePort();
        var url = $"http://127.0.0.1:{port}";
        var notices = new List<string>();
        var failures = new List<Exception>();
        var app = Define.Server(
            new ServerOptions
            {
                Executable = AppProgram.Executable,
                Args = ["serve-events", Port(port), events],
                Port = port,
                Env = new Dictionary<string, string?> { ["PORT"] = Port(port) },
                InheritEnv = ["DOTNET_ROOT"],
            }
        );
        using var signal = new CancellationTokenSource();
        await using var running = app.Start(
                new ServiceStartContext(signal.Token)
                {
                    ProjectRoot = Path.GetDirectoryName(events)!,
                    Notice = notices.Add,
                    Fail = failures.Add,
                }
            )
            .GetAsyncEnumerator(signal.Token);

        Assert.True(await running.MoveNextAsync());
        Assert.Equal(new ServerValue(url, port), running.Current);
        Assert.True(await AppProgram.IsReachable(url));
        Assert.Equal([$"listening at {url}/"], notices);

        await running.DisposeAsync();

        Assert.False(await AppProgram.IsReachable(url));
        Assert.Equal([$"app start {port} ", "app stop"], Lines(events));
        Assert.Empty(failures);
    }

    // .NET-only: a model key is known to the process, not to the config's secrets.
    [Fact]
    public async Task Redacts_a_provider_key_from_the_run_error_of_a_failed_service()
    {
        const string key = "sk-server-failure-9f31c2a7";
        var before = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        Environment.SetEnvironmentVariable("OPENAI_API_KEY", key);
        try
        {
            Action? crash = null;
            var queue = Define.DefineService(context =>
            {
                crash = () => context.Fail(new InvalidOperationException("refused " + key));
                return Once(new object());
            });

            var outcome = await Runner.RunDiscoveredAsync(ServerConfig(("queue", queue)), [Passes], _ =>
            {
                crash!();
                return Task.CompletedTask;
            });

            var (_, message) = Assert.Single(RunErrors(outcome));
            Assert.DoesNotContain(key, message, StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", before);
        }
    }

    // .NET-only, as above: a failure to start is serialized on its own path.
    [Fact]
    public async Task Redacts_a_provider_key_from_the_run_error_of_a_server_that_fails_to_start()
    {
        const string key = "sk-server-startup-4b7e90d2";
        var before = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        Environment.SetEnvironmentVariable("OPENAI_API_KEY", key);
        try
        {
            var app = Define.Server(
                new ServerOptions
                {
                    Executable = AppProgram.Executable,
                    Port = 1,
                    ArgsFunction = (_, _) => throw new InvalidOperationException("refused " + key),
                }
            );

            var outcome = await RunInProcess(ServerConfig(("app", app)));

            var (code, message) = Assert.Single(RunErrors(outcome));
            Assert.Equal("INVALID_CONFIG", code);
            Assert.DoesNotContain(key, message, StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", before);
        }
    }

    // .NET-only: upstream's run owns its services, where a session of the same process can hold them here.
    [Fact]
    public async Task Fails_a_run_when_a_service_it_joined_reports_a_failure()
    {
        Action? crash = null;
        var queue = Define.DefineService(context =>
        {
            crash = () => context.Fail(new InvalidOperationException("the queue disconnected"));
            return Once(new object());
        });
        var config = ServerConfig(("queue", queue));
        var (_, processes) = await E2E.RunApps.AcquireAsync(config, config.Target, null, CancellationToken.None);
        try
        {
            var outcome = await Runner.RunDiscoveredAsync(config, [Passes], _ =>
            {
                crash!();
                return Task.CompletedTask;
            });

            Assert.Equal([("APP_UNREACHABLE", "service \"queue\" failed: the queue disconnected")], RunErrors(outcome));
        }
        finally
        {
            await processes.StopAsync(_ => { });
        }
    }

    // .NET-only: upstream's run owns its services, so it never leaves one running with its report still to come.
    [Fact]
    public async Task Fails_a_run_when_a_shared_service_that_exited_reports_after_the_run_is_done_with_it()
    {
        ServiceStartContext? started = null;
        var queue = Define.DefineService(context =>
        {
            started = context;
            return Once(new object());
        });
        var config = ServerConfig(("queue", queue));
        var (_, processes) = await E2E.RunApps.AcquireAsync(config, config.Target, null, CancellationToken.None);
        var report = Task.CompletedTask;
        try
        {
            var outcome = await Runner.RunDiscoveredAsync(config, [Passes], _ =>
            {
                // A server process reports its exit only once its output has drained.
                started!.Exiting();
                report = Task.Run(async () =>
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(500));
                    started.Fail(new InvalidOperationException("the queue exited"));
                });
                return Task.CompletedTask;
            });

            Assert.Equal([("APP_UNREACHABLE", "service \"queue\" failed: the queue exited")], RunErrors(outcome));
        }
        finally
        {
            await report;
            await processes.StopAsync(_ => { });
        }
    }

    // .NET-only: upstream's start takes no enumerator token.
    [Fact]
    public async Task Ends_the_start_as_cancelled_when_the_enumerator_token_is_cancelled_while_the_host_resolves()
    {
        var app = Define.Server(
            new ServerOptions
            {
                Executable = AppProgram.Executable,
                Host = "localhost",
                ArgsFunction = (_, _) => Arguments(),
            }
        );
        await using var running = app.Start(new ServiceStartContext(CancellationToken.None))
            .GetAsyncEnumerator(new CancellationToken(canceled: true));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await running.MoveNextAsync());
    }

    // .NET-only: the callback's token and the wait for its cancellation have no upstream counterpart.
    [Fact]
    public async Task Reports_the_startup_timeout_when_cancelling_the_function_blocks_and_throws()
    {
        using var release = new ManualResetEventSlim();
        var app = Define.Server(
            new ServerOptions
            {
                Executable = AppProgram.Executable,
                Port = 1,
                StartupTimeout = TimeSpan.FromMilliseconds(200),
                ArgsFunction = async (_, token) =>
                {
                    token.Register(() =>
                    {
                        release.Wait(TimeSpan.FromSeconds(30));
                        throw new InvalidOperationException("cancel failed");
                    });
                    await new TaskCompletionSource().Task;
                    return [];
                },
            }
        );

        try
        {
            var outcome = await RunInProcess(ServerConfig(("app", app)));

            Assert.Equal(
                [("APP_UNREACHABLE", "service \"app\": server() args didn't return within 200 ms")],
                RunErrors(outcome)
            );
        }
        finally
        {
            release.Set();
        }
    }

    [Fact]
    public async Task Calls_an_env_function_when_reuseExisting_uses_a_process_that_is_already_running()
    {
        var events = EventsFile();
        using var listening = Listening(out var port);
        var calls = 0;
        var notices = new List<string>();
        using var subscription = Notices(notices);
        var setups = new List<string>();
        using var finished = E2E.RunEvents.Subscribe(new RunEventSubscriber("setups", runEvent =>
            {
                if (runEvent.Fact is SetupEvent { State: SetupState.Finished, Step: ServiceSetupStep step })
                {
                    setups.Add($"{step.Name} {step.Label}");
                }
            }));

        var outcome = await RunInProcess(
            ServerConfig(
                (
                    "app",
                    AppServer(
                        events,
                        (_, _) =>
                        {
                            calls++;
                            return Variables(("PORT", Port(port)));
                        },
                        port,
                        reuseExisting: true
                    )
                )
            )
        );

        Assert.Equal([E2E.Reports.ResultStatus.Passed], outcome.Report.Run.Results.Select(result => result.Status));
        Assert.Equal(1, calls);
        Assert.False(File.Exists(events));
        Assert.Equal(["app service \"app\""], setups);
        Assert.Collection(
            notices,
            notice =>
                Assert.Equal(
                    $"service:service(app):Info: reusing the process already serving http://127.0.0.1:{port}/",
                    notice
                ),
            notice =>
                Assert.Matches(
                    @"\Aservice:service\(app\):Warning: the process at \S+ didn't get the variables from its env function",
                    notice
                )
        );
    }

    [Fact]
    public async Task Drops_an_undefined_value_a_server_env_function_returns_so_the_app_keeps_the_variable_it_inherits()
    {
        const string name = "E2E_SERVER_INHERITED_ALPHA";
        var events = EventsFile();
        var port = AppProgram.FreePort();
        Environment.SetEnvironmentVariable("ALPHA_URL", "inherited");
        try
        {
            var outcome = await RunInProcess(
                ServerConfig(
                    (
                        "app",
                        AppServer(
                            events,
                            (_, _) => Variables(("PORT", Port(port)), ("ALPHA_URL", null), (name, null)),
                            port,
                            inheritEnv: ["ALPHA_URL"]
                        )
                    )
                )
            );

            Assert.Empty(RunErrors(outcome));
            Assert.Equal([$"app start {port} inherited", "app stop"], Lines(events));
        }
        finally
        {
            Environment.SetEnvironmentVariable("ALPHA_URL", null);
        }
    }

    [Fact]
    public async Task Keeps_the_readiness_error_and_output_while_killing_a_server_that_ignores_SIGTERM()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var app = Define.Server(
            new ServerOptions
            {
                Executable = "/bin/sh",
                ArgsFunction = (_, _) =>
                    Arguments("-c", "trap '' TERM; echo waiting for database >&2; while true; do sleep 1; done"),
                Log = "app.log",
                StartupTimeout = TimeSpan.FromMilliseconds(500),
                ShutdownTimeout = TimeSpan.FromSeconds(6),
            }
        );

        var outcome = await RunInProcess(ServerConfig(("app", app)));

        var (code, message) = Assert.Single(RunErrors(outcome));
        Assert.Equal("APP_UNREACHABLE", code);
        Assert.Contains("waiting for database", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Waits_for_an_async_args_function_that_calls_a_service_it_needs()
    {
        var events = EventsFile();
        var port = AppProgram.FreePort();
        var alpha = Yielding(new Script(() => Task.FromResult("serve-events")));
        var app = Define.Server(
            new ServerOptions
            {
                Executable = AppProgram.Executable,
                Port = port,
                InheritEnv = ["DOTNET_ROOT"],
                ShutdownTimeout = TimeSpan.FromSeconds(2),
                Needs = new Dictionary<string, Service> { ["alpha"] = alpha },
                ArgsFunction = async (context, _) =>
                {
                    return [await context.Services.Get<Script>("alpha").Run(), Port(port), events];
                },
                Env = new Dictionary<string, string?> { ["PORT"] = Port(port) },
            }
        );

        var outcome = await RunInProcess(ServerConfig(("alpha", alpha), ("app", app)));

        Assert.Empty(RunErrors(outcome));
        Assert.Equal([$"app start {port} ", "app stop"], Lines(events));
    }

    [Theory]
    [InlineData(true, "INVALID_CONFIG", "service \"app\": server() args threw: no flags today")]
    [InlineData(false, "APP_UNREACHABLE", "service \"app\": server() args didn't return within 200 ms")]
    public async Task Fails_the_run_before_spawning_when_an_async_args_function_fails(
        bool throws,
        string code,
        string message
    )
    {
        var events = EventsFile();
        var app = Define.Server(
            new ServerOptions
            {
                Executable = AppProgram.Executable,
                Port = 1,
                StartupTimeout = TimeSpan.FromMilliseconds(200),
                ShutdownTimeout = TimeSpan.FromSeconds(2),
                ArgsFunction = async (_, _) =>
                {
                    await Task.Yield();
                    if (throws)
                    {
                        throw new InvalidOperationException("no flags today");
                    }

                    await Task.Delay(Timeout.Infinite, CancellationToken.None);
                    return [];
                },
            }
        );

        var outcome = await RunInProcess(ServerConfig(("app", app)));

        Assert.Equal([(code, message)], RunErrors(outcome));
        Assert.False(File.Exists(events));
    }

    [Fact]
    public async Task Fails_with_APP_UNREACHABLE_when_a_server_env_function_does_not_return_within_startupTimeout_and_stops_the_services()
    {
        var stopped = new List<string>();
        var passed = false;
        var app = AppServer(
            EventsFile(),
            (_, _) => new TaskCompletionSource<IReadOnlyDictionary<string, string?>>().Task,
            startupTimeout: TimeSpan.FromMilliseconds(200)
        );
        var config = ServerConfig(("alpha", Define.DefineService(_ => StopLogged(stopped, "alpha"))), ("app", app));

        var outcome = await Runner.RunDiscoveredAsync(config, [Passes], _ =>
        {
            passed = true;
            return Task.CompletedTask;
        });

        Assert.Equal(
            [("APP_UNREACHABLE", "service \"app\": server() env didn't return within 200 ms")],
            RunErrors(outcome)
        );
        Assert.Equal(["stop alpha"], stopped);
        Assert.False(passed);
    }

    [Fact]
    public async Task Stops_waiting_for_an_env_function_and_stops_the_services_when_the_run_is_interrupted()
    {
        using var interrupt = new CancellationTokenSource();
        var stopped = new List<string>();
        var app = AppServer(EventsFile(), (_, _) =>
        {
            interrupt.Cancel();
            return new TaskCompletionSource<IReadOnlyDictionary<string, string?>>().Task;
        });
        var config = ServerConfig(("alpha", Define.DefineService(_ => StopLogged(stopped, "alpha"))), ("app", app));

        var outcome = await Runner.RunDiscoveredAsync(config, [Passes], _ => Task.CompletedTask, interrupt.Token);

        Assert.Equal(RunStatus.Interrupted, outcome.Status);
        Assert.Empty(RunErrors(outcome));
        Assert.Equal(["stop alpha"], stopped);
    }

    private static E2EConfig InterruptingConfig(
        CancellationTokenSource interrupt,
        params (string Name, Service Service)[] services
    ) =>
        ServerAppConfig(
            Directory.CreateTempSubdirectory("e2e-services-").FullName,
            ["serve", "{port}"],
            services.ToDictionary(entry => entry.Name, entry => (Service?)entry.Service),
            env: (_, _) =>
            {
                interrupt.Cancel();
                return ServerHelpers.Variables();
            },
            needs: services.ToDictionary(entry => entry.Name, entry => entry.Service)
        );

    [Theory]
    [InlineData("service")]
    [InlineData("engine")]
    public async Task Releases_concurrent_startup_resources_when_the_service_or_engine_fails(string failure)
    {
        var provisioning = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var serving = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var released = false;
        async IAsyncEnumerable<object> App()
        {
            serving.SetResult();
            await provisioning.Task;
            if (failure == "service")
            {
                throw new InvalidOperationException("server failed");
            }

            yield return new object();
            released = true;
        }

        var outcome = await RunWithEngine(
            PreparingEngine(async options =>
            {
                var aborted = Aborted(options.Signal);
                provisioning.SetResult();
                await serving.Task;
                if (failure == "engine")
                {
                    throw new InvalidOperationException("lease failed");
                }

                await aborted;
                return new EnginePrepareResult<object>
                {
                    Dispose = _ =>
                    {
                        released = true;
                        return Task.CompletedTask;
                    },
                };
            }),
            new Dictionary<string, Service>
            {
                ["app"] = Define.DefineService(_ => App(), startupTimeout: TimeSpan.FromSeconds(2)),
            }
        );

        Assert.Equal(
            [failure == "service" ? "SERVICE_START_FAILED" : "ENGINE_FAILURE"],
            outcome.Report.Run.Errors.Select(error => error.Code)
        );
        Assert.True(released);
    }

    [Fact]
    public async Task Reports_a_failed_release_of_what_an_interrupted_engine_prepares_after_the_cleanup_budget()
    {
        AbandonedWork.Reset();
        Assert.False(AbandonedWork.LeftWorkBehind);
        using var interrupt = new CancellationTokenSource();
        var stopping = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reported = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var preparing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async IAsyncEnumerable<object> Queue()
        {
            // Upstream's one thread starts the prepare before the service is ready; here the service waits for it, so the interrupt
            // finds the engine preparing.
            await preparing.Task;
            yield return new object();
            stopping.SetResult();
            await reported.Task;
        }

        using var subscription = E2E.RunEvents.Subscribe(new RunEventSubscriber("release", runEvent =>
            {
                if (runEvent.Fact is SetupEvent { State: SetupState.Finished, Step: ServiceSetupStep })
                {
                    interrupt.Cancel();
                }

                if (
                    runEvent.Fact is RunErrorEvent error
                    && error.Error.Message.Contains("the lease is still held", StringComparison.Ordinal)
                )
                {
                    reported.TrySetResult();
                }
            }));

        var outcome = await RunWithEngine(
            PreparingEngine(async _ =>
            {
                preparing.SetResult();
                await stopping.Task;
                return new EnginePrepareResult<object>
                {
                    Dispose = _ => throw new InvalidOperationException("the lease is still held"),
                };
            }),
            new Dictionary<string, Service>
            {
                ["queue"] = Define.DefineService(_ => Queue(), shutdownTimeout: TimeSpan.FromSeconds(5)),
            },
            """{ "cleanupTimeout": 50 }""",
            interrupt.Token
        );

        Assert.Equal(["CLEANUP_TIMEOUT", "ENGINE_FAILURE"], outcome.Report.Run.Errors.Select(error => error.Code));
        Assert.True(AbandonedWork.LeftWorkBehind);
    }

    [Fact]
    public async Task Reports_why_a_service_failed_to_start_before_the_engine_still_preparing_when_the_cleanup_budget_ends_even_while_another_service_still_stops()
    {
        var provisioning = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var timedOut = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async IAsyncEnumerable<object> Slow()
        {
            await Task.Yield();
            yield return new object();
            await timedOut.Task;
        }

        async IAsyncEnumerable<object> Broken()
        {
            await provisioning.Task;
            if (provisioning.Task.IsCompleted)
            {
                throw new InvalidOperationException("port 4010 is taken");
            }

            yield return new object();
        }

        using var subscription = E2E.RunEvents.Subscribe(new RunEventSubscriber("timeout", runEvent =>
            {
                if (runEvent.Fact is RunErrorEvent { Error.Code: "CLEANUP_TIMEOUT" })
                {
                    timedOut.TrySetResult();
                }
            }));
        var slow = Define.DefineService(_ => Slow());

        var outcome = await RunWithEngine(
            PreparingEngine(_ =>
            {
                provisioning.SetResult();
                return new TaskCompletionSource<EnginePrepareResult<object>?>().Task;
            }),
            new Dictionary<string, Service>
            {
                ["slow"] = slow,
                ["broken"] = Define.DefineService(
                    _ => Broken(),
                    needs: new Dictionary<string, Service> { ["slow"] = slow }
                ),
            },
            """{ "cleanupTimeout": 50 }"""
        );

        Assert.Equal(
            ["SERVICE_START_FAILED", "CLEANUP_TIMEOUT"],
            outcome.Report.Run.Errors.Select(error => error.Code)
        );
    }

    [Fact]
    public async Task Waits_for_what_an_earlier_run_is_still_releasing_before_it_prepares_an_engine()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var events = new List<string>();
        async Task Released()
        {
            await release.Task;
            events.Add("released");
        }

        async IAsyncEnumerable<object> App()
        {
            release.SetResult();
            await Task.Yield();
            yield return new object();
        }

        E2E.ManagedProcess.TrackStop(Released());

        await RunWithEngine(
            engine: null,
            new Dictionary<string, Service> { ["app"] = Define.DefineService(_ => App()) },
            handle: new CoreFakeEngine { OnPrepare = _ => events.Add("prepared") }.Engine
        );

        Assert.Equal(["released", "prepared"], events);
    }

    // Upstream's inbox yields a value with a symbol key, which C# cannot express: null is the port's value no service may yield.
    [Fact]
    public async Task Partial_Cancels_the_engines_as_soon_as_a_service_fails_to_start_and_reports_only_its_error()
    {
        var provisioning = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var outboxStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var outboxCancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async IAsyncEnumerable<object> Inbox()
        {
            await Task.WhenAll(provisioning.Task, outboxStarted.Task);
            yield return null!;
            await cancelled.Task;
        }

        async IAsyncEnumerable<object> Outbox(ServiceStartContext context)
        {
            using var registration = context.Signal.Register(() => outboxCancelled.TrySetResult());
            outboxStarted.SetResult();
            await cancelled.Task;
            yield return new object();
        }

        var outcome = await RunWithEngine(
            PreparingEngine(async options =>
            {
                var aborted = Aborted(options.Signal);
                provisioning.SetResult();
                await Task.WhenAny(aborted, outboxCancelled.Task);
                cancelled.TrySetResult();
                throw new InvalidOperationException("lease failed");
            }),
            new Dictionary<string, Service>
            {
                ["inbox"] = Define.DefineService(_ => Inbox()),
                ["outbox"] = Define.DefineService(Outbox),
            }
        );

        var error = Assert.Single(outcome.Report.Run.Errors);
        Assert.Equal("INVALID_SERVICE_VALUE", error.Code);
        Assert.Contains("service \"inbox\" yielded null", error.Message, StringComparison.Ordinal);
    }

    private static Task Aborted(CancellationToken signal)
    {
        var aborted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        signal.Register(() => aborted.TrySetResult());
        return aborted.Task;
    }

    // Upstream's `{ ...createFakeEngine().engine, provision }`: an engine definition whose prepare the test writes.
    private static Engine<object> PreparingEngine(
        Func<EnginePrepareOptions, Task<EnginePrepareResult<object>?>> prepare
    ) =>
        new()
        {
            AppIdentity = (_, _) => "test-app",
            Name = "fake",
            Version = "1.0.0",
            Platform = "web",
            Prepare = prepare!,
        };

    private static async Task<RunOutcome> RunWithEngine(
        Engine<object>? engine,
        IReadOnlyDictionary<string, Service> services,
        string? config = null,
        CancellationToken interrupt = default,
        IEngineDefinition? handle = null
    )
    {
        var project = RunProject.CreateProject();
        try
        {
            return await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineDefinition = handle,
                    DeclaredEngines = engine is null
                        ? null
                        : new Dictionary<string, Engine<object>> { ["web"] = engine },
                    Tests = [new InMemoryTest("passes", _ => Task.CompletedTask)],
                    Services = services,
                    Config = config,
                    InterruptSignal = interrupt,
                }
            );
        }
        finally
        {
            project.Cleanup();
        }
    }

    // Upstream's `runInProcess`: the run the config describes, one passing test, and the report it ends with. The port's run is
    // `Runner.RunDiscoveredAsync`, which starts the services before the tests and stops them after.
    private static async Task<RunOutcome> RunInProcess(E2EConfig config)
    {
        var passes = new DiscoveredTest("E2E.Tests.Services.a", "E2E.Tests.Services", "a", "passes", []);
        return await Runner.RunDiscoveredAsync(config, [passes], _ => Task.CompletedTask);
    }

    // The run's errors as code, message, and phase (upstream's `runErrors`, with the phase the cleanup tests read).
    private static IReadOnlyList<(string Code, string Message)> RunErrors(RunOutcome outcome) =>
        [.. outcome.Report.Run.Errors.Select(error => (error.Code, error.Message))];

    private static IReadOnlyList<(string Code, string Message, ErrorPhase? Phase)> RunErrorsWithPhase(
        RunOutcome outcome
    ) => [.. outcome.Report.Run.Errors.Select(error => (error.Code, error.Message, error.Phase))];

    private static E2EConfig InboxConfig(Service service, string name = "inbox") =>
        ServerAppConfig(
            Directory.CreateTempSubdirectory("e2e-services-").FullName,
            ["serve", "{port}"],
            new Dictionary<string, Service?> { [name] = service }
        );

    private static async IAsyncEnumerable<object> StopLogged(List<string> events, string name)
    {
        await Task.Yield();
        yield return new object();
        events.Add("stop " + name);
    }

    // Upstream's `targets: [{ name: 'fake', engine }]`: a target with no app.
    private static E2EConfig TargetsWithoutAnApp(
        string dir,
        IReadOnlyDictionary<string, Service?> services,
        string? agents
    )
    {
        var agentsJson = agents is null ? "" : $"\"agents\": {{ {agents} }}, ";
        var config = E2EConfig.Parse($$"""{ {{agentsJson}}"targets": [{ "name": "fake" }] }""", dir, _ => null);
        foreach (var (name, service) in services)
        {
            config = config.WithService(name, service);
        }

        return config;
    }

    // A config whose one target opens the app of a `server()` service, registered after the test's own services so it starts after them.
    private static E2EConfig ServerAppConfig(
        string dir,
        string[] args,
        IReadOnlyDictionary<string, Service?> services,
        string[]? inheritEnv = null,
        string? agents = null,
        ServerEnvFunction? env = null,
        IReadOnlyDictionary<string, Service>? needs = null
    )
    {
        var agentsJson = agents is null ? "" : $"\"agents\": {{ {agents} }}, ";
        var config = E2EConfig.Parse(
            $$"""
            { {{agentsJson}}"targets": [{ "name": "fake", "app": { "service": "app" } }] }
            """,
            dir,
            _ => null
        );
        foreach (var (name, service) in services)
        {
            config = config.WithService(name, service);
        }

        var port = AppProgram.FreePort();
        return config.WithService(
            "app",
            Define.Server(
                new ServerOptions
                {
                    Executable = AppProgram.Executable,
                    Args = [.. args.Select(arg => arg == "{port}" ? ServerHelpers.Port(port) : arg)],
                    Port = port,
                    EnvFunction = env,
                    StartupTimeout = TimeSpan.FromSeconds(20),
                    ShutdownTimeout = TimeSpan.FromSeconds(2),
                    InheritEnv = ["DOTNET_ROOT", .. inheritEnv ?? []],
                    Needs = needs,
                }
            )
        );
    }

    [Fact]
    public void Refuses_an_engine_fixture_named_services()
    {
        var refused = Assert.ThrowsAny<Exception>(() =>
            EngineManifest.DefineEngine(
                new EngineSpec
                {
                    AppIdentity = (_, _) => "test-app",
                    Name = "shadow",
                    Version = "1.0.0",
                    Platform = "shadow",
                    Fixtures = new Dictionary<string, Delegate> { ["services"] = new Func<object>(() => new object()) },
                }
            )
        );
        Assert.Contains(
            "fixture name \"services\" shadows a universal fixture",
            refused.Message,
            StringComparison.Ordinal
        );
    }

    private sealed record Script(Func<Task<string>> Run);

    private static Service Yielding(object value) => Define.DefineService(_ => Once(value));

    private static async IAsyncEnumerable<object> Once(object value)
    {
        await Task.Yield();
        yield return value;
    }

    private static async IAsyncEnumerable<object> Empty()
    {
        await Task.Yield();
        yield break;
    }

    private static async IAsyncEnumerable<object> Entered(Action entered)
    {
        entered();
        await Task.Yield();
        yield return new object();
    }

    // Upstream's `neverReady`: logs its start, waits for its signal, and never yields.
    private static Service NeverReady(string name, List<string> events) =>
        Define.DefineService(context => NeverReadyRun(name, events, context.Signal));

    private static async IAsyncEnumerable<object> NeverReadyRun(
        string name,
        List<string> events,
        [EnumeratorCancellation] CancellationToken signal
    )
    {
        lock (events)
        {
            events.Add("start " + name);
        }

        try
        {
            await Task.Delay(Timeout.Infinite, signal).ConfigureAwait(false);
            yield return new object();
        }
        finally
        {
            lock (events)
            {
                events.Add("cancel " + name);
            }
        }
    }

    private static async IAsyncEnumerable<object> YieldsOnceAborted(
        List<string> events,
        TaskCompletionSource started,
        [EnumeratorCancellation] CancellationToken signal
    )
    {
        var aborted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = signal.Register(() => aborted.TrySetResult());
        events.Add("start hanging");
        started.TrySetResult();
        await aborted.Task;
        yield return new object();
        lock (events)
        {
            events.Add("stop hanging");
        }
    }

    private static async IAsyncEnumerable<object> FailsAfter(List<string> events, Task first, Task second)
    {
        events.Add("start broken");
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(30));
        throw new InvalidOperationException("port 4010 is taken");
#pragma warning disable CS0162
        yield break;
#pragma warning restore CS0162
    }

    private static async IAsyncEnumerable<object> FailsAtOnce(string message)
    {
        await Task.CompletedTask;
        throw new InvalidOperationException(message);
#pragma warning disable CS0162
        yield break;
#pragma warning restore CS0162
    }

    private static async IAsyncEnumerable<object> FailsOnceServed(int port)
    {
        using var http = new HttpClient();
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (true)
        {
            try
            {
                using var response = await http.GetAsync(new Uri($"http://127.0.0.1:{Port(port)}/"));
                break;
            }
            catch (HttpRequestException) when (DateTime.UtcNow < deadline)
            {
                await Task.Delay(50);
            }
        }

        throw new InvalidOperationException("port 4010 is taken");
#pragma warning disable CS0162
        yield break;
#pragma warning restore CS0162
    }

    private static async IAsyncEnumerable<object> Recording(
        List<string> events,
        string name,
        ServiceStartContext context
    )
    {
        _ = context;
        events.Add("start " + name);
        try
        {
            await Task.Yield();
            yield return new object();
        }
        finally
        {
            events.Add("stop " + name);
        }
    }

    private static async IAsyncEnumerable<object> Failing(
        List<string> events,
        string name,
        string message,
        bool log = true
    )
    {
        if (log)
        {
            events.Add("start " + name);
        }

        await Task.Yield();
        throw new InvalidOperationException(message);
#pragma warning disable CS0162
        yield break;
#pragma warning restore CS0162
    }

    private static async IAsyncEnumerable<object> StopThrows(
        string message,
        List<string>? events = null,
        string name = ""
    )
    {
        await Task.Yield();
        yield return new object();
        events?.Add("stop " + name);
        throw new InvalidOperationException(message);
    }

    private static async IAsyncEnumerable<object> WaitsForAbort(
        [EnumeratorCancellation] CancellationToken signal,
        Action aborted
    )
    {
        try
        {
            await Task.Delay(Timeout.Infinite, signal).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            aborted();
        }

        yield break;
    }

    private static async IAsyncEnumerable<object> AbortsWith(
        [EnumeratorCancellation] CancellationToken signal,
        TaskCompletionSource? aborted,
        List<string>? events,
        string? name
    )
    {
        signal.Register(() => aborted?.TrySetResult());
        await Task.Yield();
        yield return new object();
        if (events is not null)
        {
            events.Add(name + ", aborted: " + signal.IsCancellationRequested);
        }
    }

    private static async IAsyncEnumerable<object> ForcesThenWaits(
        CancellationTokenSource force,
        Task firstAborted,
        Action stopped
    )
    {
        await Task.Yield();
        yield return new object();
        await force.CancelAsync();
        await firstAborted.WaitAsync(TimeSpan.FromSeconds(10));
        stopped();
    }

    private static async IAsyncEnumerable<object> ForcesThenWaitsForSignal(
        CancellationTokenSource force,
        [EnumeratorCancellation] CancellationToken signal,
        List<string> events
    )
    {
        var aborted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        signal.Register(() => aborted.TrySetResult());
        await Task.Yield();
        yield return new object();
        await force.CancelAsync();
        await aborted.Task.WaitAsync(TimeSpan.FromSeconds(10));
        events.Add("stop second");
    }

    private static async IAsyncEnumerable<object> LateYield(
        [EnumeratorCancellation] CancellationToken signal,
        CancellationTokenSource interrupt,
        CancellationTokenSource force,
        List<string> events
    )
    {
        var aborted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        signal.Register(() => aborted.TrySetResult());
        await interrupt.CancelAsync();
        await aborted.Task;
        force.CancelAfter(100);
        await Task.Delay(8000);
        yield return new object();
        events.Add("stop late");
    }

    private static async IAsyncEnumerable<object> StopHangs(
        [EnumeratorCancellation] CancellationToken signal,
        Action aborted,
        List<string> events
    )
    {
        await Task.Yield();
        yield return new object();
        events.Add("stop stuck");
        try
        {
            await Task.Delay(Timeout.Infinite, signal).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            aborted();
        }
    }

    private static async IAsyncEnumerable<object> YieldsTwice(Action finished)
    {
        try
        {
            await Task.Yield();
            yield return new object();
            yield return new object();
        }
        finally
        {
            finished();
        }
    }

    private static async IAsyncEnumerable<object> YieldsTwiceLogged(List<string> events)
    {
        await Task.Yield();
        yield return new object();
        events.Add("stop twice");
        yield return new object();
    }

    // Upstream's `AGENT_TEST` run: a fake-engine run whose agent records through the `alpha` service a factory tool was built from.
    private static RunProjectOptions FactoryRunOptions(
        FakeLoopModel model,
        IReadOnlyList<InMemoryTest> tests,
        Service alpha
    ) =>
        new()
        {
            EngineDefinition = CounterPage.Engine(CounterPage.World()),
            Tests = tests,
            NoCache = true,
            Services = new Dictionary<string, Service> { ["alpha"] = alpha },
            Agents = new Dictionary<string, AgentOptions>
            {
                ["default"] = new AgentOptions
                {
                    Model = model.Model,
                    ToolFactories = new Dictionary<string, AgentToolFactory>
                    {
                        ["record"] = services =>
                        {
                            var logged = services.Get<AlphaService>("alpha");
                            return new AgentTool(
                                "Records a line through the alpha service.",
                                RecordSchema(),
                                false,
                                (input, _) =>
                                    Task.FromResult($"{logged.Url} {logged.Record(input["what"]!.GetValue<string>())}")
                            );
                        },
                    },
                },
            },
        };

    private static Service AlphaLogged(List<string> events) => Define.DefineService(_ => AlphaRun(events));

    private static async IAsyncEnumerable<object> AlphaRun(List<string> events)
    {
        events.Add("start alpha");
        await Task.Yield();
        yield return new AlphaService("http://alpha.test", what =>
        {
            events.Add("alpha record " + what);
            return what.Length;
        });
        events.Add("stop alpha");
    }

    // Upstream's Start/Finish scene: two buttons over a Progress status the second one sets to Done.
    private static DocumentWorld StartFinishWorld() => new DocumentWorld().Map("/", page =>
        {
            var status = page.Status("Progress");
            status.Text = "Waiting";
            page.Button("Start", () => status.Text = "Started");
            page.Button("Finish", () => status.Text = "Done");
        });

    private static E2E.Reports.ReportStep ActStep(RunOutcome outcome, string title)
    {
        var attempt = RunProject.ResultByTitle(outcome, title).Attempts[^1];
        return Assert.Single(attempt.Steps, step => step.Api == "agent.act");
    }

    private static JsonObject ToolSchema() =>
        new()
        {
            ["type"] = "object",
            ["properties"] = new JsonObject(),
            ["additionalProperties"] = false,
        };

    private static JsonObject RecordSchema() =>
        new()
        {
            ["type"] = "object",
            ["properties"] = new JsonObject { ["what"] = new JsonObject { ["type"] = "string" } },
            ["required"] = new JsonArray("what"),
            ["additionalProperties"] = false,
        };

    private static AgentTool ReadOnlyTool() => new("reads", ToolSchema(), false, (_, _) => Task.FromResult("read"));

    private sealed record Alpha(string Url);

    private sealed record AlphaService(string Url, Func<string, int> Record);

    private sealed record InboxService(Func<string> Read);

    private sealed record BackendService(Func<string> Inbox, Func<string> Profile);

    private sealed record MailService(Func<string, JsonNode> Latest);
}
