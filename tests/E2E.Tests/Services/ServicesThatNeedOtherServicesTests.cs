// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using System.Text.Json;
using E2E.Reports;
using E2E.Tests.ManagedProcess;

namespace E2E.Tests.Services;

/// <summary>
/// Upstream's <c>describe('services that need other services')</c> in <c>services.test.ts</c> (e2e-inc/e2e#3227), without its <c>e2e mcp</c>
/// <c>describe</c>: the port holds a config's services as one set, not per service and per session (COMPATIBILITY.md). The port runs a test in the
/// process that started the services, so a test's <c>services</c> fixture is computed for each target in the body, as <c>E2EFixture</c> does, and a
/// service value is the object itself, not a copy. It joins the shared-secrets collection like <see cref="ServicesTests"/>.
/// </summary>
[Collection(E2E.Tests.SessionSecrecy.SharedSecretsCollection.Name)]
public sealed class ServicesThatNeedOtherServicesTests
{
    private static readonly DiscoveredTest Passes = new(
        "E2E.Tests.Services.a",
        "E2E.Tests.Services",
        "a",
        "sees the services",
        []
    );

    [Fact]
    public async Task Scrubs_query_parameters_from_readyPath_in_APP_ALREADY_RUNNING_and_reuseExisting_notices()
    {
        using var listening = ServerHelpers.Listening(out var port);
        Service App(bool reuse) =>
            Define.Server(
                new ServerOptions
                {
                    Executable = AppProgram.Executable,
                    Args = ["serve", ServerHelpers.Port(port)],
                    Port = port,
                    ReadyPath = "/health?token=secret-query-token",
                    ReuseExisting = reuse,
                    EnvFunction = (_, _) => ServerHelpers.Variables(("PORT", ServerHelpers.Port(port))),
                }
            );

        var alreadyRunning = await ServerHelpers.RunInProcess(ServerHelpers.ServerConfig(("app", App(false))));

        var (code, message) = Assert.Single(ServerHelpers.RunErrors(alreadyRunning));
        Assert.Equal("APP_ALREADY_RUNNING", code);
        Assert.DoesNotContain("secret-query-token", message, StringComparison.Ordinal);

        var notices = new List<string>();
        using var subscription = ServerHelpers.Notices(notices);
        var reused = await ServerHelpers.RunInProcess(ServerHelpers.ServerConfig(("app", App(true))));

        Assert.Empty(ServerHelpers.RunErrors(reused));
        Assert.Contains(notices, notice =>
            notice.Contains($"http://127.0.0.1:{port}/health", StringComparison.Ordinal)
        );
        Assert.DoesNotContain("secret-query-token", string.Join('\n', notices), StringComparison.Ordinal);
    }

    private sealed record User(string Name, int Id);

    private sealed record Backend(
        string Url,
        List<string> Users,
        Func<string, Task<User>> CreateUser,
        Func<string, Task> Record
    );

    private sealed record Url(string Value);

    // Upstream's `seeingProject` and `chain`: the events of one run, in order, and a lock for the services that log from other threads.
    private sealed class Events
    {
        private readonly List<string> _lines = [];

        public void Add(string line)
        {
            lock (_lines)
            {
                _lines.Add(line);
            }
        }

        public List<string> Lines
        {
            get
            {
                lock (_lines)
                {
                    return [.. _lines];
                }
            }
        }
    }

    // A config with a target for each of `targets`, each listing its `needs` by name, and the services in key order.
    private static E2EConfig ConfigOf(
        (string Name, string[] Needs)[] targets,
        params (string Name, Service Service)[] services
    )
    {
        var entries = string.Join(
            ", ",
            targets.Select(target =>
                "{ \"name\": \""
                + target.Name
                + "\", \"needs\": { "
                + string.Join(", ", target.Needs.Select(need => "\"" + need + "\": true"))
                + " } }"
            )
        );
        var config = E2EConfig.Parse(
            "{ \"targets\": [" + entries + "] }",
            Directory.CreateTempSubdirectory("e2e-services-").FullName,
            // The run is on the first target; the body looks at every target, as a test on each would.
            name => name == "E2E_TARGET" ? targets[0].Name : null
        );
        foreach (var (name, service) in services)
        {
            config = config.WithService(name, service);
        }

        return config;
    }

    // Upstream's `seeingTests`: one test on each target that logs the services the target sees.
    private static Task<RunOutcome> RunSeeing(E2EConfig config, Events events, CancellationToken interrupt = default) =>
        Runner.RunDiscoveredAsync(
            config,
            [Passes],
            _ =>
            {
                foreach (var target in config.Targets)
                {
                    var seen = TargetServiceValues.Of(E2E.RunApps.ServicesOf(config), config.ServiceEntries, target);
                    events.Add(target.Name + " sees " + string.Join(",", seen.Keys));
                }

                return Task.CompletedTask;
            },
            interrupt
        );

    private static IReadOnlyList<(string Code, string Message)> RunErrors(RunOutcome outcome) =>
        [.. outcome.Report.Run.Errors.Select(error => (error.Code, error.Message))];

    // Upstream's `yielding`: a service that logs its start and stop and yields `value`.
    private static Service Yielding(Events events, string name, object value, bool? autoStart = null) =>
        Define.DefineService(_ => YieldingRun(events, name, value), autoStart: autoStart);

    private static async IAsyncEnumerable<object> YieldingRun(Events events, string name, object value)
    {
        events.Add("start " + name);
        await Task.Yield();
        yield return value;
        events.Add("stop " + name);
    }

    // Upstream's `chain`: three services with `autoStart: false`, each needing the one before it. `backend` yields a URL, `users` and functions,
    // `seed` adds a user to the `users` it received and creates one with `backend`, and `report` reads `seed`. Each logs its start, what it
    // received, and its stop, and `seed` calls `backend` in its stop code.
    private static (List<string> Users, Service Backend, Service Seed, Service Report) Chain(Events events)
    {
        var users = new List<string> { "ada" };
        var backend = Define.DefineService(_ => BackendRun(events, users), autoStart: false);
        var seed = Define.DefineService(
            context => SeedRun(events, context),
            autoStart: false,
            needs: new Dictionary<string, Service> { ["backend"] = backend }
        );
        var report = Define.DefineService(
            context => ReportRun(events, context),
            autoStart: false,
            needs: new Dictionary<string, Service> { ["seed"] = seed }
        );
        return (users, backend, seed, report);
    }

    private static async IAsyncEnumerable<Backend> BackendRun(Events events, List<string> users)
    {
        events.Add("start backend");
        await Task.Yield();
        yield return new Backend(
            "http://backend.test",
            users,
            name => Task.FromResult(new User(name, name.Length)),
            what =>
            {
                events.Add("backend record " + what);
                return Task.CompletedTask;
            }
        );
        events.Add("stop backend");
    }

    private static async IAsyncEnumerable<object> SeedRun(Events events, ServiceStartContext context)
    {
        var backend = context.Services.Get<Backend>("backend");
        var pending = backend.CreateUser("ada");
        backend.Users.Add("grace");
        events.Add(
            "start seed with "
                + string.Join(",", context.Services.Keys)
                + " at "
                + backend.Url
                + " for "
                + string.Join(",", backend.Users)
                + ", async "
                + (pending is Task).ToString().ToLowerInvariant()
        );
        yield return new { User = await pending };
        await backend.Record("from seed cleanup");
        events.Add("stop seed");
    }

    private static async IAsyncEnumerable<object> ReportRun(Events events, ServiceStartContext context)
    {
        events.Add(
            "start report with "
                + JsonSerializer.Serialize(context.Services, new JsonSerializerOptions(JsonSerializerDefaults.Web))
        );
        await Task.Yield();
        yield return new { Users = 1 };
        events.Add("stop report");
    }

    [Fact]
    public async Task Starts_each_service_after_the_services_it_needs_gives_it_copies_of_their_values_and_stops_them_in_reverse()
    {
        var events = new Events();
        var (users, backend, seed, report) = Chain(events);
        // Listed after the services that need them, to show they still start first.
        var config = ConfigOf(
            [("web", ["report"]), ("ios", ["backend"])],
            ("report", report),
            ("seed", seed),
            ("backend", backend),
            ("mailbox", Yielding(events, "mailbox", new object()))
        );

        var outcome = await RunSeeing(config, events);

        Assert.Empty(RunErrors(outcome));
        var lines = events.Lines;
        Assert.Equal(
            [
                "start backend",
                "start mailbox",
                "start seed with backend at http://backend.test for ada,grace, async true",
                "start report with {\"seed\":{\"user\":{\"name\":\"ada\",\"id\":3}}}",
            ],
            lines.Take(4)
        );
        // A target sees the services it lists and the ones that start on their own, not the ones they need.
        Assert.Equal(
            ["ios sees backend,mailbox", "web sees report,mailbox"],
            lines.Skip(4).Take(2).Order(StringComparer.Ordinal)
        );
        Assert.Equal(
            ["stop report", "backend record from seed cleanup", "stop seed", "stop mailbox", "stop backend"],
            lines.Skip(6)
        );
        // Not checked: `users` stays `["ada"]` upstream because a service gets a copy of the values it needs. The port is in-process and gives the object
        // itself (COMPATIBILITY.md).
        Assert.NotNull(users);
    }

    // Upstream's `gated`: logs its start, waits for `until`, yields, and logs its stop.
    private static Service Gated(
        Events events,
        string name,
        Task? until = null,
        params (string Name, Service Service)[] needs
    ) =>
        Define.DefineService(
            _ => GatedRun(events, name, until ?? Task.CompletedTask),
            needs: needs.ToDictionary(need => need.Name, need => need.Service)
        );

    private static async IAsyncEnumerable<object> GatedRun(Events events, string name, Task until)
    {
        events.Add("start " + name);
        await until.WaitAsync(TimeSpan.FromSeconds(30));
        yield return new object();
        events.Add("stop " + name);
    }

    private static TaskCompletionSource Gate() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    // Upstream's `onEvent` run option, for the setup events of services.
    private static IDisposable OnServiceSetup(Action<string, SetupState> handler) =>
        E2E.RunEvents.Subscribe(new RunEventSubscriber("setup", runEvent =>
            {
                if (runEvent.Fact is SetupEvent { Step: ServiceSetupStep service } setup)
                {
                    handler(service.Name, setup.State);
                }
            }));

    [Fact]
    public async Task Starts_unrelated_services_at_once_and_a_service_as_soon_as_all_it_needs_are_ready_and_stops_them_in_reverse_of_the_order_they_started()
    {
        var events = new Events();
        var steps = new List<string>();
        var unrelatedReady = Gate();
        var backendReady = Gate();
        var database = Gated(events, "database", unrelatedReady.Task);
        var cache = Yielding(events, "cache", new object());
        var backend = Define.DefineService(
            context => BackendWithKeysRun(events, context),
            needs: new Dictionary<string, Service> { ["cache"] = cache, ["database"] = database }
        );
        var config = ConfigOf(
            [("web", [])],
            ("database", database),
            ("cache", cache),
            ("backend", backend),
            ("queue", Yielding(events, "queue", new object())),
            ("mailbox", Gated(events, "mailbox", backendReady.Task))
        );
        using var subscription = OnServiceSetup(
            (name, state) =>
            {
                lock (steps)
                {
                    steps.Add(name + " " + (state == SetupState.Started ? "started" : "finished"));
                    if (steps.Contains("cache finished") && steps.Contains("queue finished"))
                    {
                        unrelatedReady.TrySetResult();
                    }

                    if (steps.Contains("backend finished"))
                    {
                        backendReady.TrySetResult();
                    }
                }
            }
        );

        var outcome = await RunSeeing(config, events);

        Assert.Empty(RunErrors(outcome));
        Assert.Equal(["database started", "cache started", "queue started", "mailbox started"], steps.Take(4));
        Assert.Equal(["cache finished", "queue finished"], steps.Skip(4).Take(2).Order(StringComparer.Ordinal));
        Assert.Equal(["database finished", "backend started", "backend finished", "mailbox finished"], steps.Skip(6));
        Assert.Equal(
            [
                "start database",
                "start cache",
                "start queue",
                "start mailbox",
                "start backend with database,cache",
                "web sees database,cache,backend,queue,mailbox",
                "stop backend",
                "stop mailbox",
                "stop queue",
                "stop cache",
                "stop database",
            ],
            events.Lines
        );
    }

    private static async IAsyncEnumerable<object> BackendWithKeysRun(Events events, ServiceStartContext context)
    {
        events.Add("start backend with " + string.Join(",", context.Services.Keys));
        await Task.Yield();
        yield return new object();
        events.Add("stop backend");
    }

    [Fact]
    public async Task Starts_services_that_one_service_held_up_in_key_order_however_many_others_each_needs()
    {
        var events = new Events();
        var cacheReady = Gate();
        var database = Gated(events, "db", cacheReady.Task);
        var cache = Gated(events, "cache");
        var config = ConfigOf(
            [("web", [])],
            ("db", database),
            ("api", Gated(events, "api", null, ("db", database), ("cache", cache))),
            ("worker", Gated(events, "worker", null, ("db", database))),
            ("cache", cache)
        );
        using var subscription = OnServiceSetup(
            (name, state) =>
            {
                if (name == "cache" && state == SetupState.Finished)
                {
                    cacheReady.TrySetResult();
                }
            }
        );

        var outcome = await RunSeeing(config, events);

        Assert.Empty(RunErrors(outcome));
        Assert.Equal(
            [
                "start db",
                "start cache",
                "start api",
                "start worker",
                "stop worker",
                "stop api",
                "stop cache",
                "stop db",
            ],
            events.Lines.Where(line => !line.StartsWith("web sees", StringComparison.Ordinal))
        );
    }

    [Fact]
    public async Task Leaves_the_time_a_service_waits_for_the_services_it_needs_out_of_its_start_limit()
    {
        var events = new Events();
        // Longer than the backend's start limit, where upstream advances fake timers.
        var database = Define.DefineService(_ => SlowRun(events, "database", TimeSpan.FromSeconds(3)));
        var backend = Define.DefineService(
            _ => SlowRun(events, "backend", TimeSpan.Zero),
            startupTimeout: TimeSpan.FromSeconds(2),
            needs: new Dictionary<string, Service> { ["database"] = database }
        );
        var config = ConfigOf([("web", [])], ("database", database), ("backend", backend));

        var outcome = await RunSeeing(config, events);

        Assert.Empty(RunErrors(outcome));
        Assert.Equal(
            ["start database", "start backend", "stop backend", "stop database"],
            events.Lines.Where(line => !line.StartsWith("web sees", StringComparison.Ordinal))
        );
    }

    private static async IAsyncEnumerable<object> SlowRun(Events events, string name, TimeSpan startup)
    {
        events.Add("start " + name);
        await Task.Delay(startup);
        yield return new object();
        events.Add("stop " + name);
    }

    [Fact]
    public async Task Stops_the_services_that_are_slow_to_react_to_a_failed_start_all_at_once_then_the_ready_ones_in_reverse_even_when_one_never_reacts()
    {
        var events = new Events();
        var failing = Gate();
        var leftStopping = Gate();
        var rightStopping = Gate();
        var config = ConfigOf(
            [("web", [])],
            ("first", Gated(events, "first")),
            (
                "left",
                Define.DefineService(context =>
                    SlowToCancel(events, "left", leftStopping, rightStopping, context.Signal)
                )
            ),
            (
                "right",
                Define.DefineService(context =>
                    SlowToCancel(events, "right", rightStopping, leftStopping, context.Signal)
                )
            ),
            ("stuck", Define.DefineService(_ => NeverYields(events), shutdownTimeout: TimeSpan.FromSeconds(1))),
            ("second", Gated(events, "second")),
            ("broken", Define.DefineService(_ => FailsWhen(events, failing.Task)))
        );
        using var subscription = OnServiceSetup(
            (name, state) =>
            {
                if (name == "second" && state == SetupState.Finished)
                {
                    failing.TrySetResult();
                }
            }
        );

        var outcome = await RunSeeing(config, events);

        Assert.Equal(
            [("SERVICE_START_FAILED", "service \"broken\" failed to start: port 4010 is taken")],
            RunErrors(outcome)
        );
        var lines = events.Lines;
        Assert.Equal(
            ["start first", "start left", "start right", "start stuck", "start second", "start broken"],
            lines.Take(6)
        );
        Assert.Equal(["stop left", "stop right"], lines.Skip(6).Take(2).Order(StringComparer.Ordinal));
        Assert.Equal(["stop second", "stop first"], lines.Skip(8));
    }

    // Yields a turn after its signal is cancelled, and its stop code waits for the other's to run.
    private static async IAsyncEnumerable<object> SlowToCancel(
        Events events,
        string name,
        TaskCompletionSource own,
        TaskCompletionSource other,
        [EnumeratorCancellation] CancellationToken signal
    )
    {
        var aborted = Gate();
        using var registration = signal.Register(() => aborted.TrySetResult());
        events.Add("start " + name);
        await aborted.Task;
        await Task.Yield();
        yield return new object();
        own.TrySetResult();
        await other.Task.WaitAsync(TimeSpan.FromSeconds(30));
        events.Add("stop " + name);
    }

    private static async IAsyncEnumerable<object> NeverYields(Events events)
    {
        events.Add("start stuck");
        await Gate().Task;
        yield break;
    }

    private static async IAsyncEnumerable<object> FailsWhen(Events events, Task when)
    {
        events.Add("start broken");
        await when.WaitAsync(TimeSpan.FromSeconds(30));
        throw new InvalidOperationException("port 4010 is taken");
#pragma warning disable CS0162
        yield break;
#pragma warning restore CS0162
    }

    [Fact]
    public async Task Starts_a_service_with_autoStart_false_that_a_started_service_needs_and_none_that_only_an_unstarted_service_needs()
    {
        var events = new Events();
        var backend = Define.DefineService(_ => UrlRun(events, "backend", null), autoStart: false);
        var payments = Define.DefineService(_ => UrlRun(events, "payments", null), autoStart: false);
        var seed = Define.DefineService(
            context => UrlRun(events, "seed", context.Services.Get<Url>("backend").Value),
            needs: new Dictionary<string, Service> { ["backend"] = backend }
        );
        var checkout = Define.DefineService(
            _ => CheckoutRun(events),
            autoStart: false,
            needs: new Dictionary<string, Service> { ["payments"] = payments }
        );
        var config = ConfigOf(
            [("web", [])],
            ("backend", backend),
            ("seed", seed),
            ("payments", payments),
            ("checkout", checkout)
        );

        var outcome = await RunSeeing(config, events);

        Assert.Empty(RunErrors(outcome));
        Assert.Equal(
            ["start backend", "start seed with http://backend.test", "web sees seed", "stop seed", "stop backend"],
            events.Lines
        );
    }

    // `backend` and `payments` yield a URL; `seed` logs the URL it got from `backend` and yields it.
    private static async IAsyncEnumerable<Url> UrlRun(Events events, string name, string? from)
    {
        events.Add(from is null ? "start " + name : "start " + name + " with " + from);
        await Task.Yield();
        yield return new Url(from ?? "http://" + name + ".test");
        events.Add("stop " + name);
    }

    private static async IAsyncEnumerable<object> CheckoutRun(Events events)
    {
        events.Add("start checkout");
        await Task.Yield();
        yield return new object();
    }

    [Fact]
    public async Task Reads_a_service_left_out_of_needs_as_undefined_in_start_even_when_it_is_named_like_an_Object_member()
    {
        var events = new Events();
        var backend = Define.DefineService(_ => UrlRun(events, "backend", null));
        var constructor = Yielding(events, "constructor", new Url("http://constructor.test"), false);
        var seed = Define.DefineService(
            context => SeedWithConstructorRun(events, context),
            needs: new Dictionary<string, Service> { ["backend"] = backend }
        );
        var config = ConfigOf([("web", [])], ("backend", backend), ("constructor", constructor), ("seed", seed));

        var outcome = await RunSeeing(config, events);

        Assert.Empty(RunErrors(outcome));
        Assert.Equal(
            [
                "start backend",
                "start seed with constructor undefined, backend http://backend.test",
                "web sees backend,seed",
                "stop backend",
            ],
            events.Lines
        );
    }

    private static async IAsyncEnumerable<object> SeedWithConstructorRun(Events events, ServiceStartContext context)
    {
        events.Add(
            "start seed with constructor "
                + (context.Services.ContainsKey("constructor") ? "defined" : "undefined")
                + ", backend "
                + context.Services.Get<Url>("backend").Value
        );
        await Task.Yield();
        yield return new object();
    }

    [Fact]
    public async Task Stops_the_services_a_failed_service_needs_after_it_fails_to_start()
    {
        var events = new Events();
        var backend = Yielding(events, "backend", new object());
        var seed = Define.DefineService(
            _ => FailingSeed(events),
            needs: new Dictionary<string, Service> { ["backend"] = backend }
        );
        var config = ConfigOf([("web", [])], ("seed", seed), ("backend", backend));

        var outcome = await RunSeeing(config, events);

        Assert.Equal([("SERVICE_START_FAILED", "service \"seed\" failed to start: no seed data")], RunErrors(outcome));
        Assert.Equal(["start backend", "start seed", "stop backend"], events.Lines);
    }

    private static async IAsyncEnumerable<object> FailingSeed(Events events)
    {
        events.Add("start seed");
        await Task.Yield();
        throw new InvalidOperationException("no seed data");
#pragma warning disable CS0162
        yield break;
#pragma warning restore CS0162
    }

    [Fact]
    public async Task Stops_the_services_of_a_chain_in_reverse_when_the_run_is_interrupted_while_the_last_one_starts()
    {
        using var interrupt = new CancellationTokenSource();
        var events = new Events();
        var backend = Yielding(events, "backend", new object(), false);
        var seed = Define.DefineService(
            _ => SeedUntilStopped(events),
            autoStart: false,
            needs: new Dictionary<string, Service> { ["backend"] = backend }
        );
        var report = Define.DefineService(
            context => InterruptedReport(events, interrupt, context),
            needs: new Dictionary<string, Service> { ["seed"] = seed }
        );
        var config = ConfigOf([("web", ["report"])], ("report", report), ("seed", seed), ("backend", backend));

        var outcome = await RunSeeing(config, events, interrupt.Token);

        Assert.Equal(RunStatus.Interrupted, outcome.Status);
        Assert.Empty(RunErrors(outcome));
        Assert.Equal(
            ["start backend", "start seed", "start report", "report aborted", "stop seed", "stop backend"],
            events.Lines
        );
    }

    private static async IAsyncEnumerable<object> SeedUntilStopped(Events events)
    {
        events.Add("start seed");
        await Task.Yield();
        yield return new object();
        events.Add("stop seed");
    }

    // The run is interrupted before this service yields, which is what the test checks.
    private static async IAsyncEnumerable<object> InterruptedReport(
        Events events,
        CancellationTokenSource interrupt,
        ServiceStartContext context
    )
    {
        events.Add("start report");
        var aborted = new TaskCompletionSource();
        using var registration = context.Signal.Register(() => aborted.TrySetResult());
        await interrupt.CancelAsync();
        await aborted.Task;
        events.Add("report aborted");
        yield break;
    }

    [Fact]
    public async Task Fails_the_run_with_INVALID_CONFIG_before_any_service_starts_when_services_need_each_other_in_a_cycle()
    {
        var events = new Events();
        var backendNeeds = new Dictionary<string, Service>();
        var backend = Define.DefineService(_ => YieldingRun(events, "backend", new object()), needs: backendNeeds);
        var seed = Define.DefineService(
            _ => YieldingRun(events, "seed", new object()),
            needs: new Dictionary<string, Service> { ["backend"] = backend }
        );
        // The service `needs` object is the one the config reads, so adding to it later closes the cycle, as upstream's `Object.assign` does.
        backendNeeds["seed"] = seed;
        var config = ConfigOf(
            [("web", [])],
            ("mailbox", Yielding(events, "mailbox", new object())),
            ("backend", backend),
            ("seed", seed)
        );

        var outcome = await RunSeeing(config, events);

        Assert.Equal(
            [
                (
                    "INVALID_CONFIG",
                    "services need each other in a cycle: backend -> seed -> backend. Remove one of these needs"
                ),
            ],
            RunErrors(outcome)
        );
        Assert.Equal(2, outcome.ExitCode);
        Assert.Empty(events.Lines);
    }
}
