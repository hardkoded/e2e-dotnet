// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using System.Text.Json;
using E2E.Engine;
using E2E.Reports;
using E2E.Tests.Core;
using E2E.Tests.ManagedProcess;

namespace E2E.Tests.Services;

/// <summary>
/// Upstream's <c>describe('services')</c> in <c>services.test.ts</c>. The port runs a test in the process that started the services, so the
/// worker-process, copy, and wire-protocol <c>it</c>s have nothing to port (named in the PR report), and the runner's report and exit code
/// are read from <c>Runner.RunDiscoveredAsync</c>, which starts the services and the app commands before the tests and stops them after.
/// </summary>
public sealed class ServicesTests
{
    private static readonly IReadOnlyDictionary<string, string?> NoEnv = new Dictionary<string, string?>();

    [Fact]
    public async Task Partial_Calls_an_env_function_once_after_the_services_start_with_port_expanded()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-services-").FullName;
        var log = Path.Combine(dir, "events.log");
        var seen = new List<ServiceValues>();
        var calls = 0;
        var config = CommandConfig(
                dir,
                ["serve-env", "{port}", log, "ALPHA_URL"],
                new Dictionary<string, Service?> { ["alpha"] = Yielding(new Alpha("http://alpha.test")) }
            )
            .WithCommandEnv("fake", (services, _) =>
            {
                Interlocked.Increment(ref calls);
                seen.Add(services);
                return Task.FromResult<IReadOnlyDictionary<string, string?>>(
                    new Dictionary<string, string?>
                    {
                        ["PORT"] = "{port}",
                        ["ALPHA_URL"] = services.Get<Alpha>("alpha").Url,
                    }
                );
            });
        var notices = new List<string>();
        var (target, hold) = await E2E.RunApps.AcquireAsync(config, config.Target, notices.Add, CancellationToken.None);
        try
        {
            Assert.True(await AppProgram.IsReachable(target.App.Url!));
            Assert.Equal(1, calls);
            Assert.Equal("http://alpha.test", seen.Single().Get<Alpha>("alpha").Url);
            Assert.Equal(["ALPHA_URL=http://alpha.test"], File.ReadAllLines(log));

            // The runner started the app itself, so it got the variables and there is nothing to warn about.
            Assert.DoesNotContain(notices, notice =>
                notice.Contains("didn't get the variables", StringComparison.Ordinal)
            );
        }
        finally
        {
            await hold.StopAsync(_ => { });
        }
    }

    // Upstream's it.each has four rows: a number, a string, and a Map are not expressible (an env function returns a dictionary of strings), so only the
    // throwing row is ported.
    [Fact]
    public async Task Partial_Fails_the_run_before_spawning_when_an_env_function_returns_target_fake_app_command_env_threw_no_port_today()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-services-").FullName;
        var log = Path.Combine(dir, "events.log");
        var config = CommandConfig(dir, ["serve-env", "{port}", log], new Dictionary<string, Service?>())
            .WithCommandEnv("fake", (_, _) => throw new InvalidOperationException("no port today"));
        var failure = await Assert.ThrowsAsync<ConfigurationException>(() =>
            E2E.RunApps.AcquireAsync(config, config.Target, null, CancellationToken.None)
        );
        Assert.Equal("INVALID_CONFIG", failure.Code);
        Assert.Contains(
            "target \"fake\" app.command.env threw: no port today",
            failure.Message,
            StringComparison.Ordinal
        );
        Assert.False(File.Exists(log));
    }

    [Fact]
    public async Task Keeps_the_code_of_an_error_an_env_function_throws_with_one()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-services-").FullName;
        var config = CommandConfig(dir, ["serve", "{port}"], new Dictionary<string, Service?>())
            .WithCommandEnv("fake", (_, _) => throw new EngineException("APP_UNREACHABLE", "the database is down"));
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            E2E.RunApps.AcquireAsync(config, config.Target, null, CancellationToken.None)
        );
        Assert.Equal("APP_UNREACHABLE", failure.Code);
        Assert.Equal("the database is down", failure.Message);
    }

    [Fact]
    public async Task Calls_an_env_function_that_two_targets_share_once_and_starts_one_process_when_it_returns_the_same_variables()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-services-").FullName;
        var log = Path.Combine(dir, "events.log");
        var port = AppProgram.FreePort();
        var target = (string name) =>
            $$"""
                { "name": "{{name}}", "app": { "url": "http://127.0.0.1:{{port}}",
                  "command": { "executable": {{JsonSerializer.Serialize(AppProgram.Executable)}},
                    "args": {{JsonSerializer.Serialize(
                    new[]
                    {
                        "serve-env",
                        port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        log,
                        "ALPHA_URL",
                    }
                )}},
                    "startupTimeout": 20000, "shutdownTimeout": 2000,
                    "inheritEnv": ["DOTNET_ROOT"] } } }
                """;
        var calls = 0;
        CommandEnv shared = (_, _) =>
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult<IReadOnlyDictionary<string, string?>>(
                new Dictionary<string, string?> { ["ALPHA_URL"] = "shared" }
            );
        };
        var config = E2EConfig
            .Parse("{ \"targets\": [" + target("a") + "," + target("b") + "] }", dir, _ => null)
            .WithCommandEnv("a", shared)
            .WithCommandEnv("b", shared);
        var (first, firstHold) = await E2E.RunApps.AcquireAsync(
            config,
            config.Targets[0],
            null,
            CancellationToken.None
        );
        try
        {
            var (second, secondHold) = await E2E.RunApps.AcquireAsync(
                config,
                config.Targets[1],
                null,
                CancellationToken.None
            );
            try
            {
                Assert.True(await AppProgram.IsReachable(first.App.Url!));
                Assert.True(await AppProgram.IsReachable(second.App.Url!));
                Assert.Equal(1, calls);
                Assert.Equal(["ALPHA_URL=shared"], File.ReadAllLines(log));
            }
            finally
            {
                await secondHold.StopAsync(_ => { });
            }
        }
        finally
        {
            await firstHold.StopAsync(_ => { });
        }
    }

    [Fact]
    public async Task Drops_an_undefined_value_an_env_function_returns_so_the_app_keeps_the_variable_it_inherits()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-services-").FullName;
        var log = Path.Combine(dir, "events.log");
        var config = CommandConfig(
                dir,
                ["serve-env", "{port}", log, "E2E_SERVICES_TEST_ALPHA"],
                new Dictionary<string, Service?>(),
                ["E2E_SERVICES_TEST_ALPHA"]
            )
            .WithCommandEnv("fake", (_, _) =>
                Task.FromResult<IReadOnlyDictionary<string, string?>>(
                    new Dictionary<string, string?> { ["E2E_SERVICES_TEST_ALPHA"] = null }
                )
            );
        Environment.SetEnvironmentVariable("E2E_SERVICES_TEST_ALPHA", "inherited");
        try
        {
            var (target, hold) = await E2E.RunApps.AcquireAsync(config, config.Target, null, CancellationToken.None);
            try
            {
                Assert.True(await AppProgram.IsReachable(target.App.Url!));
                Assert.Equal(["E2E_SERVICES_TEST_ALPHA=inherited"], File.ReadAllLines(log));
            }
            finally
            {
                await hold.StopAsync(_ => { });
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("E2E_SERVICES_TEST_ALPHA", null);
        }
    }

    [Fact]
    public async Task Fails_with_APP_UNREACHABLE_when_an_env_function_does_not_return_within_startupTimeout_and_stops_the_services()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-services-").FullName;
        var events = new List<string>();
        var config = CommandConfig(
                dir,
                ["serve", "{port}"],
                new Dictionary<string, Service?> { ["alpha"] = Define.DefineService(_ => StopLogged(events, "alpha")) },
                startupTimeout: 200
            )
            .WithCommandEnv("fake", (_, token) =>
                Task.Delay(Timeout.Infinite, token).ContinueWith(_ => NoEnv, TaskScheduler.Default)
            );
        var outcome = await RunInProcess(config);
        Assert.Equal(
            [("APP_UNREACHABLE", "target \"fake\" app.command.env didn't return within 200 ms")],
            RunErrors(outcome)
        );
        Assert.Equal(["stop alpha"], events);
        Assert.DoesNotContain(outcome.Report.Run.Results, result => result.Status == E2E.Reports.ResultStatus.Passed);
    }

    [Fact]
    public async Task Stops_the_services_that_started_when_a_later_one_fails_to_start_and_starts_no_app_command()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-services-").FullName;
        var log = Path.Combine(dir, "events.log");
        var events = new List<string>();
        var config = CommandConfig(
            dir,
            ["serve-env", "{port}", log, "PORT"],
            new Dictionary<string, Service?>
            {
                ["first"] = Define.DefineService(context => Recording(events, "first", context)),
                ["broken"] = Define.DefineService(context => Failing(events, "broken", "port 4010 is taken")),
                ["never"] = Define.DefineService(context => Recording(events, "never", context)),
            }
        );
        var outcome = await RunInProcess(config);
        Assert.Equal(["start first", "start broken", "stop first"], events);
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
        var config = CommandConfig(
            Directory.CreateTempSubdirectory("e2e-services-").FullName,
            ["serve", "{port}"],
            new Dictionary<string, Service?>
            {
                ["first"] = Define.DefineService(_ => StopThrows("could not flush the inbox")),
                ["broken"] = Define.DefineService(_ => Failing([], "broken", "port 4010 is taken", false)),
            }
        );
        var outcome = await RunInProcess(config);
        Assert.Equal(
            [
                (
                    "SERVICE_STOP_FAILED",
                    "service \"first\" failed to stop: could not flush the inbox",
                    ErrorPhase.Cleanup
                ),
                ("SERVICE_START_FAILED", "service \"broken\" failed to start: port 4010 is taken", (ErrorPhase?)null),
            ],
            RunErrorsWithPhase(outcome)
        );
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

    [Fact]
    public async Task Starts_no_service_code_when_a_handler_of_the_starting_event_cancels_the_run()
    {
        using var interrupt = new CancellationTokenSource();
        var entered = false;
        // Upstream's `onEvent` run option: a sink of the run's events that aborts the interrupt signal on a service's `started` setup.
        using var subscription = E2E.RunEvents.Subscribe(new RunEventSubscriber("interrupt", runEvent =>
            {
                if (runEvent.Fact is SetupEvent { State: SetupState.Started, Step: ServiceSetupStep })
                {
                    interrupt.Cancel();
                }
            }));
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(new CoreFakeEngine()),
                    Tests = [new InMemoryTest("passes", _ => Task.CompletedTask)],
                    Services = new Dictionary<string, Service>
                    {
                        ["inbox"] = Define.DefineService(_ => Entered(() => entered = true)),
                    },
                    InterruptSignal = interrupt.Token,
                }
            );
            Assert.Equal(RunStatus.Interrupted, outcome.Status);
            Assert.Equal(130, outcome.ExitCode);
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
        var config = CommandConfig(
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
    public void Keeps_the_config_digest_and_with_it_the_replay_cache_when_services_or_an_env_function_are_added()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-services-").FullName;
        var plain = CommandConfig(dir, ["serve", "{port}"], new Dictionary<string, Service?>());
        var service = Define.DefineService(_ => Entered(() => { }));
        var withService = plain.WithService("service", service);
        var withEnv = plain.WithCommandEnv("fake", (_, _) => Task.FromResult(NoEnv));
        Assert.Equal(ResolvedConfig.ComputeConfigDigest(plain), ResolvedConfig.ComputeConfigDigest(withService));
        Assert.Equal(ResolvedConfig.ComputeConfigDigest(plain), ResolvedConfig.ComputeConfigDigest(withEnv));
    }

    private static readonly DiscoveredTest Passes = new(
        "E2E.Tests.Services.a",
        "E2E.Tests.Services",
        "a",
        "passes",
        []
    );

    // Upstream's `commandTarget(() => { interrupt.abort(); return {}; })` over the given services: the first Ctrl+C lands while the app command starts.
    private static E2EConfig InterruptingConfig(
        CancellationTokenSource interrupt,
        params (string Name, Service Service)[] services
    ) =>
        CommandConfig(
                Directory.CreateTempSubdirectory("e2e-services-").FullName,
                ["serve", "{port}"],
                services.ToDictionary(entry => entry.Name, entry => (Service?)entry.Service)
            )
            .WithCommandEnv("fake", (_, _) =>
            {
                interrupt.Cancel();
                return Task.FromResult<IReadOnlyDictionary<string, string?>>(
                    new Dictionary<string, string?> { ["PORT"] = "{port}" }
                );
            });

    // Upstream's `runInProcess`: the run the config describes, one passing test, and the report it ends with. The port's run is
    // `Runner.RunDiscoveredAsync`, which starts the services and the app commands before the tests and stops them after.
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
        CommandConfig(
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

    private static E2EConfig CommandConfig(
        string dir,
        string[] args,
        IReadOnlyDictionary<string, Service?> services,
        string[]? inheritEnv = null,
        int startupTimeout = 20000
    )
    {
        var config = E2EConfig.Parse(
            $$"""
            { "targets": [{ "name": "fake", "app": { "url": "http://127.0.0.1:0",
              "command": { "executable": {{JsonSerializer.Serialize(
                AppProgram.Executable
            )}}, "args": {{JsonSerializer.Serialize(args)}},
                "startupTimeout": {{startupTimeout}}, "shutdownTimeout": 2000,
                "inheritEnv": {{JsonSerializer.Serialize(new[] { "DOTNET_ROOT" }.Concat(inheritEnv ?? []))}} } } }] }
            """,
            dir,
            _ => null
        );
        foreach (var (name, service) in services)
        {
            config = config.WithService(name, service);
        }

        return config;
    }

    [Fact]
    public void Refuses_an_engine_fixture_named_services()
    {
        var refused = Assert.ThrowsAny<Exception>(() =>
            EngineManifest.DefineEngine(
                new EngineSpec
                {
                    Name = "shadow",
                    Version = "1.0.0",
                    SpiVersion = 1,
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

    private sealed record Alpha(string Url);
}
