// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Cli.Mcp;
using E2E.Cli.Session;
using E2E.Cli.Tests.Helpers;

namespace E2E.Cli.Tests.Services;

/// <summary>
/// Upstream's <c>describe('e2e mcp')</c> inside <c>describe('services that need other services')</c> in <c>services.test.ts</c>
/// (e2e-inc/e2e#3227). The port has no <c>run_code</c> tool, so a test that reads the services a session sees through it reads the
/// session's opening text instead, and one that reads a value through it calls an agent tool, and both are marked <c>Partial_</c>.
/// </summary>
public sealed partial class E2eMcpTests
{
    private sealed record Backend(string Url, List<string> Users, Func<string, User> CreateUser, Action<string> Record);

    private sealed record User(string Name, int Id);

    private sealed record Seeded(User User);

    // Upstream's `logged`: a service that logs its start and stop, needs `needs`, and starts on its own when `autoStart` is set. With `fails`,
    // it waits for `fails` to finish and then fails to start.
    private Service Needing(
        string name,
        IReadOnlyDictionary<string, Service>? needs = null,
        bool autoStart = false,
        Task? fails = null
    ) =>
        Define.DefineService(
            _ => NeedingRun(name, fails),
            autoStart: autoStart,
            needs: needs is null ? new Dictionary<string, Service>() : new Dictionary<string, Service>(needs)
        );

    private async IAsyncEnumerable<object> NeedingRun(string name, Task? fails)
    {
        Log($"start {name}");
        if (fails is not null)
        {
            await fails;
            throw new InvalidOperationException($"{name} is down");
        }

        await Task.Yield();
        yield return new object();
        Log($"stop {name}");
    }

    [Fact]
    public async Task Stops_the_services_a_server_needs_after_the_server_when_the_last_session_using_it_closes()
    {
        var port = FreePort();
        var loads = 0;
        var host = Host(_ =>
        {
            var load = loads++;
            var x = Needing("x", autoStart: true);
            var y = Needing("y", autoStart: true);
            var app = EventsServer(
                port,
                "x",
                needs: load == 0 ? new Dictionary<string, Service> { ["x"] = x } : null,
                autoStart: true
            );
            return load == 0
                ? ServerConfig([("web", [])], ("x", x), ("app", app))
                : ServerConfig([("web", [])], ("y", y), ("app", app));
        });
        var first = SessionId(await host.OpenAsync(Target("web")));
        var second = SessionId(await host.OpenAsync(Target("web")));

        await host.CloseAsync("done", first);

        Assert.Equal(["start x", $"app start {port} x", "start y"], EventLines());

        await host.CloseAsync("done", second);

        Assert.Equal(["stop y", "app stop", "stop x"], EventLines().Skip(3));
    }

    [Fact]
    public async Task Keeps_a_server_and_the_services_it_needs_with_the_ones_they_need_until_the_server_stops_after_an_edited_config_drops_them()
    {
        var port = FreePort();
        var loads = 0;
        var host = Host(_ =>
        {
            var load = loads++;
            var backend = Needing("backend");
            var seed = Needing("seed", new Dictionary<string, Service> { ["backend"] = backend });
            var app = EventsServer(
                port,
                "seeded",
                needs: load == 0 ? new Dictionary<string, Service> { ["seed"] = seed } : null,
                autoStart: true
            );
            return load == 0
                ? ServerConfig([("web", [])], ("backend", backend), ("seed", seed), ("app", app))
                : ServerConfig([("web", [])], ("app", app));
        });
        var first = SessionId(await host.OpenAsync(Target("web")));
        var second = SessionId(await host.OpenAsync(Target("web")));

        await host.CloseAsync("done", first);

        Assert.Equal(["start backend", "start seed", $"app start {port} seeded"], EventLines());

        await host.CloseAsync("done", second);

        Assert.Equal(["app stop", "stop seed", "stop backend"], EventLines().Skip(3));
    }

    [Fact]
    public async Task Stops_and_starts_again_the_services_of_one_session_while_a_server_of_another_session_stops_slowly()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var port = FreePort();
        var host = Host(_ =>
        {
            var y = Needing("y");
            var app = EventsServer(
                port,
                "none",
                mode: "serve-events-hold",
                shutdownTimeout: TimeSpan.FromSeconds(10),
                autoStart: false
            );
            return ServerConfig([("shop", ["app"]), ("web", ["y"])], ("y", y), ("app", app));
        });
        var release = Path.Combine(_dir, "release-stop");
        try
        {
            var shop = SessionId(await host.OpenAsync(Target("shop")));
            var web = SessionId(await host.OpenAsync(Target("web")));
            var shopClosing = host.CloseAsync("done", shop);

            await WaitForAsync(() => EventLines().Contains("app stopping"));
            await host.CloseAsync("done", web);

            Assert.Contains("stop y", EventLines());

            await host.OpenAsync(Target("web"));

            Assert.Equal(2, EventLines().Count(line => line == "start y"));
            Assert.DoesNotContain("app stop", EventLines());

            File.WriteAllText(release, "");
            await shopClosing;
        }
        finally
        {
            File.WriteAllText(release, "");
        }
    }

    [Fact]
    public async Task Evicts_dependent_services_transitively_when_a_backend_server_exits_unexpectedly_so_the_next_session_starts_a_fresh_pair()
    {
        var warnings = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var backends = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var host = Host(
            _ =>
            {
                var backend = Define.Server(
                    new ServerOptions
                    {
                        Executable = TestApp(),
                        InheritEnv = ["DOTNET_ROOT"],
                        ShutdownTimeout = TimeSpan.FromSeconds(2),
                        ArgsFunction = (context, _) =>
                            Task.FromResult<IReadOnlyList<string>>([
                                "serve-events-exit",
                                Text(context.Port),
                                EventsPath(),
                            ]),
                    }
                );
                var frontend = Define.Server(
                    new ServerOptions
                    {
                        Executable = TestApp(),
                        InheritEnv = ["DOTNET_ROOT"],
                        ShutdownTimeout = TimeSpan.FromSeconds(2),
                        Needs = new Dictionary<string, Service> { ["backend"] = backend },
                        ArgsFunction = (context, _) =>
                        {
                            backends.Enqueue(context.Services.Get<ServerValue>("backend").Url);
                            return Task.FromResult<IReadOnlyList<string>>([
                                "serve-events",
                                Text(context.Port),
                                EventsPath(),
                            ]);
                        },
                    }
                );
                return ServerConfig([("web", ["backend", "frontend"])], ("backend", backend), ("frontend", frontend));
            },
            warnings.Enqueue
        );
        var first = SessionId(await host.OpenAsync(Target("web")));
        await ExitAsync(new Uri(backends.First()).Port);
        await WaitForAsync(() => !warnings.IsEmpty);

        var second = SessionId(await host.OpenAsync(Target("web")));

        Assert.Equal(2, backends.Count);
        Assert.NotEqual(backends.First(), backends.Last());
        await host.CloseAsync("done", first);
        await host.CloseAsync("done", second);
    }

    // Upstream's `chain`: three services with `autoStart: false`, each needing the one before it.
    private (Service Backend, Service Seed, Service Report) NeedsChain()
    {
        var users = new List<string> { "ada" };
        var backend = Define.DefineService(_ => NeedsBackendRun(users), autoStart: false);
        var seed = Define.DefineService(
            context => NeedsSeedRun(context),
            autoStart: false,
            needs: new Dictionary<string, Service> { ["backend"] = backend }
        );
        var report = Define.DefineService(
            _ => NeedsLoggedRun("report"),
            autoStart: false,
            needs: new Dictionary<string, Service> { ["seed"] = seed }
        );
        return (backend, seed, report);
    }

    private async IAsyncEnumerable<object> NeedsLoggedRun(string name)
    {
        Log($"start {name}");
        await Task.Yield();
        yield return new object();
        Log($"stop {name}");
    }

    private async IAsyncEnumerable<object> NeedsBackendRun(List<string> users)
    {
        Log("start backend");
        await Task.Yield();
        yield return new Backend(
            "http://backend.test",
            users,
            name => new User(name, name.Length),
            what => Log($"backend record {what}")
        );
        Log("stop backend");
    }

    private async IAsyncEnumerable<object> NeedsSeedRun(ServiceStartContext context)
    {
        var backend = context.Services.Get<Backend>("backend");
        var created = backend.CreateUser("ada");
        backend.Users.Add("grace");
        Log(
            $"start seed with {string.Join(",", context.Services.Keys)} at {backend.Url} for {string.Join(",", backend.Users)}, async true"
        );
        await Task.Yield();
        yield return new Seeded(created);
        backend.Record("from seed cleanup");
        Log("stop seed");
    }

    private static readonly IReadOnlyDictionary<string, Service> NoNeeds = new Dictionary<string, Service>();

    private static IReadOnlyDictionary<string, Service> Needs(params (string Name, Service Service)[] needs) =>
        needs.ToDictionary(need => need.Name, need => need.Service);

    // Upstream's `chainConfig`: the chain of services, with a `shop` target that needs `backend` and a `phone` target that needs `seed`.
    private E2EConfig NeedsChainConfig()
    {
        var (backend, seed, report) = NeedsChain();
        return ConfigFor(
            [("shop", ["backend"], null), ("phone", ["seed"], null)],
            ("backend", backend),
            ("seed", seed),
            ("report", report)
        );
    }

    private static AgentTool SeedUserTool(ServiceValues services)
    {
        var seed = services.Get<Seeded>("seed");
        return new AgentTool(
            "Reads the user the seed service created.",
            new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject(),
                ["additionalProperties"] = false,
            },
            false,
            (_, _) => Task.FromResult("seed " + seed.User.Name)
        );
    }

    [Fact]
    public async Task Partial_Starts_the_services_a_session_needs_before_the_services_that_need_them_and_hides_the_ones_the_target_does_not_list()
    {
        var host = HostWithLog(
            _ =>
                NeedsChainConfig()
                    .WithToolFactories(new Dictionary<string, AgentToolFactory> { ["seed_user"] = SeedUserTool }),
            (_, _) => { }
        );
        try
        {
            var opening = await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "phone" });
            var phone = SessionId(opening);

            Assert.Equal(
                ["start backend", "start seed with backend at http://backend.test for ada,grace, async true"],
                EventLines()
            );
            Assert.Contains("Services: seed.", opening, StringComparison.Ordinal);
            var result = await host.CallAsync(phone, "seed_user", Json("{}"), CancellationToken.None);
            Assert.NotEqual(true, result.IsError);

            await host.CloseAsync("done", phone);

            Assert.Equal(["backend record from seed cleanup", "stop seed", "stop backend"], EventLines()[2..]);
        }
        finally
        {
            await host.CloseAllAsync("done");
        }
    }

    [Fact]
    public async Task Keeps_a_service_running_until_the_last_service_that_needs_it_has_stopped_after_the_session_that_started_it_closes()
    {
        var host = HostWithLog(_ => NeedsChainConfig(), (_, _) => { });
        try
        {
            var shop = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "shop" }));
            var phone = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "phone" }));

            await host.CloseAsync("done", shop);

            Assert.Equal(
                ["start backend", "start seed with backend at http://backend.test for ada,grace, async true"],
                EventLines()
            );

            await host.CloseAsync("done", phone);

            Assert.Equal(["backend record from seed cleanup", "stop seed", "stop backend"], EventLines()[2..]);
        }
        finally
        {
            await host.CloseAllAsync("done");
        }
    }

    [Fact]
    public async Task Partial_Starts_the_services_a_session_sees_and_the_ones_they_need_in_the_order_a_run_starts_them_and_shows_it_only_the_ones_it_sees()
    {
        var host = HostWithLog(
            _ =>
            {
                var a = Needing("a");
                return ConfigFor(
                    [("web", [], null)],
                    ("a", a),
                    ("b", Needing("b", autoStart: true)),
                    ("c", Needing("c", Needs(("a", a)), autoStart: true))
                );
            },
            (_, _) => { }
        );
        try
        {
            var opening = await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" });
            var web = SessionId(opening);

            Assert.Equal(["start a", "start b", "start c"], EventLines());
            Assert.Contains("Services: b, c.", opening, StringComparison.Ordinal);

            await host.CloseAsync("done", web);

            Assert.Equal(["stop c", "stop b", "stop a"], EventLines()[3..]);
        }
        finally
        {
            await host.CloseAllAsync("done");
        }
    }

    [Fact]
    public async Task Starts_the_services_an_edited_config_adds_to_the_needs_of_a_service_another_session_started()
    {
        var load = 0;
        var host = HostWithLog(
            _ =>
            {
                var a = Needing("a");
                var current = load++;
                return ConfigFor(
                    [("web", [], null)],
                    ("a", a),
                    ("c", Needing("c", current == 0 ? NoNeeds : Needs(("a", a)), autoStart: true))
                );
            },
            (_, _) => { }
        );
        try
        {
            var first = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }));
            var second = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }));

            Assert.Equal(["start c", "start a"], EventLines());

            await host.CloseAsync("done", first);

            Assert.Equal(["start c", "start a"], EventLines());

            await host.CloseAsync("done", second);

            Assert.Equal(["stop a", "stop c"], EventLines()[2..]);
        }
        finally
        {
            await host.CloseAllAsync("done");
        }
    }

    [Fact]
    public async Task Stops_the_services_that_sessions_share_in_reverse_of_the_order_they_started_whichever_session_started_each()
    {
        var load = 0;
        var host = HostWithLog(
            _ =>
                load++ == 0
                    ? ConfigFor([("web", [], null)], ("b", Needing("b", autoStart: true)))
                    : ConfigFor(
                        [("web", [], null)],
                        ("a", Needing("a", autoStart: true)),
                        ("b", Needing("b", autoStart: true))
                    ),
            (_, _) => { }
        );
        try
        {
            var first = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }));
            var second = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }));

            Assert.Equal(["start b", "start a"], EventLines());

            await host.CloseAsync("done", first);
            await host.CloseAsync("done", second);

            Assert.Equal(["stop a", "stop b"], EventLines()[2..]);
        }
        finally
        {
            await host.CloseAllAsync("done");
        }
    }

    [Fact]
    public async Task Stops_the_services_a_failed_open_holds_in_reverse_of_the_order_they_started_whichever_session_started_each()
    {
        var failing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var load = 0;
        var host = HostWithLog(
            _ =>
                load++ == 0
                    ? ConfigFor([("web", [], null)], ("b", Needing("b", autoStart: true)))
                    : ConfigFor(
                        [("web", [], null)],
                        ("a", Needing("a", autoStart: true)),
                        ("b", Needing("b", autoStart: true)),
                        ("x", Needing("x", autoStart: true, fails: failing.Task))
                    ),
            (_, _) => { }
        );
        try
        {
            var first = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }));
            var opening = host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" });

            await WaitForAsync(() => EventLines().SequenceEqual(["start b", "start a", "start x"]));
            await host.CloseAsync("done", first);
            failing.SetResult();

            var failure = await Assert.ThrowsAnyAsync<E2EException>(() => opening);
            Assert.Equal("SERVICE_START_FAILED", failure.Code);
            Assert.Equal("service \"x\" failed to start: x is down", failure.Message);
            Assert.Equal(["stop a", "stop b"], EventLines()[3..]);
        }
        finally
        {
            failing.TrySetResult();
            await host.CloseAllAsync("done");
        }
    }

    [Fact]
    public async Task Opens_two_sessions_whose_configs_need_the_same_services_in_opposite_orders_while_one_of_them_starts()
    {
        var delayed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var load = 0;
        var host = HostWithLog(
            _ =>
            {
                if (load++ == 0)
                {
                    var delay = Define.DefineService(_ => DelayedRun(delayed.Task), autoStart: false);
                    var b = Needing("b");
                    return ConfigFor(
                        [("web", [], null)],
                        ("delay", delay),
                        ("b", b),
                        ("a", Needing("a", Needs(("delay", delay), ("b", b)), autoStart: true))
                    );
                }

                var first = Needing("a");
                return ConfigFor(
                    [("web", [], null)],
                    ("a", first),
                    ("b", Needing("b", Needs(("a", first)), autoStart: true))
                );
            },
            (_, _) => { }
        );
        try
        {
            var opening = host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" });

            await WaitForAsync(() => EventLines().SequenceEqual(["start delay"]));

            var reopening = host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" });

            await WaitForAsync(() => EventLines().SequenceEqual(["start delay", "start a", "start b"]));

            var second = SessionId(await reopening);

            delayed.SetResult();

            var first = SessionId(await opening);

            await host.CloseAsync("done", first);

            Assert.Equal(["stop delay"], EventLines()[3..]);

            await host.CloseAsync("done", second);

            Assert.Equal(["stop b", "stop a"], EventLines()[4..]);
        }
        finally
        {
            delayed.TrySetResult();
            await host.CloseAllAsync("done");
        }
    }

    private async IAsyncEnumerable<object> DelayedRun(Task proceed, string name = "delay")
    {
        Log($"start {name}");
        await proceed;
        yield return new object();
        Log($"stop {name}");
    }

    [Fact]
    public async Task Stops_a_service_a_failed_dependent_needs_unless_another_session_holds_it()
    {
        var host = HostWithLog(
            _ =>
            {
                var a = Needing("a");
                var c = Needing("c", Needs(("a", a)), fails: Task.CompletedTask);
                return ConfigFor([("web", ["c"], null), ("shop", ["a"], null)], ("a", a), ("c", c));
            },
            (_, _) => { }
        );
        try
        {
            var failure = await Assert.ThrowsAnyAsync<E2EException>(() =>
                host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" })
            );
            Assert.Equal("SERVICE_START_FAILED", failure.Code);
            Assert.Equal("service \"c\" failed to start: c is down", failure.Message);
            Assert.Equal(["start a", "start c", "stop a"], EventLines());

            var shop = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "shop" }));

            var second = await Assert.ThrowsAnyAsync<E2EException>(() =>
                host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" })
            );
            Assert.Equal("SERVICE_START_FAILED", second.Code);
            Assert.Equal(["start a", "start c"], EventLines()[3..]);

            await host.CloseAsync("done", shop);

            Assert.Equal(["stop a"], EventLines()[5..]);
        }
        finally
        {
            await host.CloseAllAsync("done");
        }
    }

    [Fact]
    public async Task Partial_Starts_a_service_two_needed_services_need_once_and_stops_it_after_both_have_stopped()
    {
        var host = HostWithLog(
            _ =>
            {
                var a = Needing("a");
                var b = Needing("b", Needs(("a", a)));
                var c = Needing("c", Needs(("a", a)));
                var d = Needing("d", Needs(("b", b), ("c", c)));
                return ConfigFor([("shop", ["b"], null), ("web", ["d"], null)], ("a", a), ("b", b), ("c", c), ("d", d));
            },
            (_, _) => { }
        );
        try
        {
            var shop = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "shop" }));
            var opening = await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" });
            var web = SessionId(opening);

            Assert.Equal(["start a", "start b", "start c", "start d"], EventLines());
            Assert.Contains("Services: d.", opening, StringComparison.Ordinal);

            await host.CloseAsync("done", shop);

            Assert.Equal(4, EventLines().Length);

            await host.CloseAsync("done", web);

            Assert.Equal(["stop d", "stop c", "stop b", "stop a"], EventLines()[4..]);
        }
        finally
        {
            await host.CloseAllAsync("done");
        }
    }

    [Fact]
    public async Task Keeps_a_service_a_running_service_needs_after_an_edited_config_drops_that_need_and_the_session_that_started_both_closes()
    {
        var load = 0;
        var host = HostWithLog(
            _ =>
            {
                var a = Needing("a");
                return ConfigFor(
                    [("web", [], null)],
                    ("a", a),
                    ("c", Needing("c", load++ == 0 ? Needs(("a", a)) : NoNeeds, autoStart: true))
                );
            },
            (_, _) => { }
        );
        try
        {
            var first = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }));
            var second = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }));

            Assert.Equal(["start a", "start c"], EventLines());

            await host.CloseAsync("done", first);

            Assert.Equal(["start a", "start c"], EventLines());

            await host.CloseAsync("done", second);

            Assert.Equal(["stop c", "stop a"], EventLines()[2..]);
        }
        finally
        {
            await host.CloseAllAsync("done");
        }
    }

    [Fact]
    public async Task Stops_a_service_a_stopping_service_frees_after_that_service_when_a_session_closes()
    {
        var load = 0;
        var host = HostWithLog(
            _ =>
            {
                var a = Needing("a");
                return ConfigFor(
                    [("web", [], null)],
                    ("a", a),
                    ("b", Needing("b", autoStart: true)),
                    ("c", Needing("c", load++ == 0 ? Needs(("a", a)) : NoNeeds, autoStart: true))
                );
            },
            (_, _) => { }
        );
        try
        {
            var first = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }));
            var second = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }));

            await host.CloseAsync("done", first);

            Assert.Equal(["start a", "start b", "start c"], EventLines());

            await host.CloseAsync("done", second);

            // c frees a as it stops, and a stops then, before b, the next service the session holds.
            Assert.Equal(["stop c", "stop a", "stop b"], EventLines()[3..]);
        }
        finally
        {
            await host.CloseAllAsync("done");
        }
    }

    [Fact]
    public async Task Stops_the_services_of_every_session_when_the_server_shuts_down()
    {
        var load = 0;
        var host = HostWithLog(
            _ =>
                load++ == 0
                    ? ConfigFor([("web", [], null)], ("a", Needing("a", autoStart: true)))
                    : ConfigFor([("web", [], null)], ("b", Needing("b", autoStart: true))),
            (_, _) => { }
        );
        await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" });
        await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" });
        await host.CloseAllAsync("done");

        Assert.Equal(["stop a", "stop b"], EventLines()[2..].Order(StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public async Task Stops_the_services_of_a_session_in_reverse_start_order_when_another_session_starts_a_service_they_need_at_the_same_time()
    {
        var host = HostWithLog(
            _ =>
            {
                var x = Needing("x");
                var b = Needing("b");
                var a = Needing("a", Needs(("x", x)));
                return ConfigFor([("shop", ["a"], null), ("web", ["x", "b", "a"], null)], ("x", x), ("b", b), ("a", a));
            },
            (_, _) => { }
        );
        try
        {
            var openings = await Task.WhenAll(
                host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "shop" }),
                host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" })
            );
            var shop = SessionId(openings[0]);
            var web = SessionId(openings[1]);
            var starts = EventLines();

            await host.CloseAsync("done", shop);
            await host.CloseAsync("done", web);

            Assert.Equal(
                starts.Reverse().Select(line => line.Replace("start", "stop", StringComparison.Ordinal)),
                EventLines()[3..]
            );
        }
        finally
        {
            await host.CloseAllAsync("done");
        }
    }

    // Upstream's `failingStop`: a service that fails to stop with `<name> failed to stop`.
    private static Service FailingStop(string name, bool autoStart = false) =>
        Define.DefineService(_ => FailingStopRun(name), autoStart: autoStart);

    private static async IAsyncEnumerable<object> FailingStopRun(string name)
    {
        await Task.Yield();
        yield return new object();
        throw new InvalidOperationException($"{name} failed to stop");
    }

    [Fact]
    public async Task Reports_each_service_that_fails_to_stop_to_the_close_that_stopped_it_when_sessions_close_at_once()
    {
        var host = HostWithLog(
            _ =>
                ConfigFor(
                    [("shop", ["a"], null), ("web", ["b"], null)],
                    ("a", FailingStop("a")),
                    ("b", FailingStop("b"))
                ),
            (_, _) => { }
        );
        try
        {
            var shop = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "shop" }));
            var web = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }));
            var closed = await Task.WhenAll(host.CloseAsync("done", shop), host.CloseAsync("done", web));

            Assert.Contains("a failed to stop", closed[0], StringComparison.Ordinal);
            Assert.DoesNotContain("b failed to stop", closed[0], StringComparison.Ordinal);
            Assert.Contains("b failed to stop", closed[1], StringComparison.Ordinal);
            Assert.DoesNotContain("a failed to stop", closed[1], StringComparison.Ordinal);
        }
        finally
        {
            await host.CloseAllAsync("done");
        }
    }

    [Fact]
    public async Task Reports_a_service_that_fails_to_stop_in_the_summary_of_a_server_shutdown()
    {
        var host = HostWithLog(
            _ => ConfigFor([("web", [], null)], ("a", FailingStop("a", autoStart: true))),
            (_, _) => { }
        );
        await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" });

        Assert.Contains("a failed to stop", await host.CloseAllAsync("done"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stops_a_service_that_started_first_last_even_when_it_was_ready_after_a_service_another_session_started()
    {
        var proceed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var load = 0;
        var host = HostWithLog(
            _ =>
            {
                var a = Define.DefineService(_ => DelayedRun(proceed.Task, "a"));
                return load++ == 0
                    ? ConfigFor([("web", [], null)], ("a", a))
                    : ConfigFor([("web", [], null)], ("b", Needing("b", autoStart: true)), ("a", a));
            },
            (_, _) => { }
        );
        try
        {
            var opening = host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" });

            await WaitForAsync(() => EventLines().SequenceEqual(["start a"]));

            var reopening = host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" });

            await WaitForAsync(() => EventLines().SequenceEqual(["start a", "start b"]));
            proceed.SetResult();

            var first = SessionId(await opening);
            var second = SessionId(await reopening);

            await host.CloseAsync("done", first);
            await host.CloseAsync("done", second);

            Assert.Equal(["stop b", "stop a"], EventLines()[2..]);
        }
        finally
        {
            proceed.TrySetResult();
            await host.CloseAllAsync("done");
        }
    }

    [Fact]
    public async Task Stops_the_services_an_app_command_read_after_the_command_when_the_last_session_using_it_closes()
    {
        var port = FreePort();
        var load = 0;
        CommandEnv firstEnv = (services, _) =>
            Task.FromResult<IReadOnlyDictionary<string, string?>>(
                new Dictionary<string, string?>
                {
                    ["PORT"] = port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["ALPHA_URL"] = services.ContainsKey("x") ? "x" : "none",
                }
            );
        // The edited config returns the same variables without reading x, so its session shares the command the first one started.
        CommandEnv editedEnv = (_, _) =>
            Task.FromResult<IReadOnlyDictionary<string, string?>>(
                new Dictionary<string, string?>
                {
                    ["PORT"] = port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["ALPHA_URL"] = "x",
                }
            );
        var host = HostWithLog(
            _ =>
                load++ == 0
                    ? ConfigFor([("web", [], AppProperty(port))], ("x", Needing("x", autoStart: true)))
                        .WithCommandEnv("web", firstEnv)
                    : ConfigFor([("web", [], AppProperty(port))], ("y", Needing("y", autoStart: true)))
                        .WithCommandEnv("web", editedEnv),
            (_, _) => { }
        );
        try
        {
            var first = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }));
            var second = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }));

            await host.CloseAsync("done", first);

            Assert.Equal(["start x", $"app start {port} x", "start y"], EventLines());

            await host.CloseAsync("done", second);

            Assert.Equal(["app stop", "stop x", "stop y"], EventLines()[3..]);
        }
        finally
        {
            await host.CloseAllAsync("done");
        }
    }

    [Fact]
    public async Task Keeps_an_app_command_and_the_services_it_read_with_the_ones_they_need_until_the_command_stops_after_an_edited_config_drops_them()
    {
        var port = FreePort();
        var load = 0;
        var host = HostWithLog(
            _ =>
            {
                var first = load++ == 0;
                var backend = Needing("backend");
                var seed = Needing("seed", Needs(("backend", backend)));
                CommandEnv env = (services, _) =>
                    Task.FromResult<IReadOnlyDictionary<string, string?>>(
                        new Dictionary<string, string?>
                        {
                            ["PORT"] = port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                            ["ALPHA_URL"] = !first || services.ContainsKey("seed") ? "seeded" : "none",
                        }
                    );
                var config = first
                    ? ConfigFor([("web", ["seed"], AppProperty(port))], ("backend", backend), ("seed", seed))
                    : ConfigFor([("web", [], AppProperty(port))]);
                return config.WithCommandEnv("web", env);
            },
            (_, _) => { }
        );
        try
        {
            var first = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }));
            var second = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }));

            await host.CloseAsync("done", first);

            Assert.Equal(["start backend", "start seed", $"app start {port} seeded"], EventLines());

            await host.CloseAsync("done", second);

            Assert.Equal(["app stop", "stop seed", "stop backend"], EventLines()[3..]);
        }
        finally
        {
            await host.CloseAllAsync("done");
        }
    }

    [Fact]
    public async Task Stops_the_services_of_every_session_when_a_session_fails_to_close_as_the_server_shuts_down_and_reports_that_failure()
    {
        var ends = 0;
        var engineClosing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var load = 0;
        var host = HostWithLog(
            _ =>
                load++ == 0
                    ? ConfigFor([("web", [], null)], ("a", Needing("a", autoStart: true)))
                    : ConfigFor([("web", [], null)], ("b", Needing("b", autoStart: true))),
            (_, _) => { },
            onSessionEnd: () =>
            {
                if (Interlocked.Increment(ref ends) == 1)
                {
                    throw new InvalidOperationException("session end failed");
                }
            },
            // The second session's engine closes only once engineClosing is set, before the session releases b.
            engineOf: index => index == 0 ? new FakeEngine() : new FakeEngine { OnDispose = () => engineClosing.Task }
        );
        try
        {
            await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" });
            await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" });

            var closing = host.CloseAllAsync("done");

            await WaitForAsync(() => Volatile.Read(ref ends) == 1);
            await Task.Delay(50);

            // The first session's close has failed, and the shutdown waits for the second session to stop b.
            Assert.Equal(["stop a"], EventLines()[2..]);
            Assert.False(closing.IsCompleted);

            engineClosing.SetResult();

            Assert.Contains(
                "did not close cleanly (done): session end failed",
                await closing,
                StringComparison.Ordinal
            );
            Assert.Equal(["stop a", "stop b"], EventLines()[2..]);
        }
        finally
        {
            engineClosing.TrySetResult();
            await host.CloseAllAsync("done");
        }
    }

    // Upstream's `gated`: a service that logs its start, waits for `starting`, yields, then logs `stopping`, waits for `stopped`, and logs its stop.
    private async IAsyncEnumerable<object> GatedRun(string name, Task starting, Task? stopped)
    {
        Log($"start {name}");
        await starting;
        yield return new object();
        Log($"stopping {name}");
        if (stopped is not null)
        {
            await stopped;
        }

        Log($"stop {name}");
    }

    [Fact]
    public async Task Stops_the_services_of_two_cancelled_opens_when_the_server_shuts_down_while_one_of_them_stops()
    {
        var starting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopping = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var host = HostWithLog(
            _ =>
            {
                var a = Define.DefineService(_ => GatedRun("a", starting.Task, null), autoStart: false);
                var b = Define.DefineService(_ => GatedRun("b", starting.Task, stopping.Task), autoStart: false);
                return ConfigFor([("shop", ["a"], null), ("web", ["b"], null)], ("a", a), ("b", b));
            },
            (_, _) => { }
        );
        using var shopOpen = new CancellationTokenSource();
        using var webOpen = new CancellationTokenSource();
        try
        {
            var shop = host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "shop" }, shopOpen.Token);

            await WaitForAsync(() => EventLines().SequenceEqual(["start a"]));

            var web = host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }, webOpen.Token);

            await WaitForAsync(() => EventLines().SequenceEqual(["start a", "start b"]));
            await shopOpen.CancelAsync();
            await webOpen.CancelAsync();

            starting.SetResult();
            await WaitForAsync(() => EventLines().Contains("stopping b"));

            var closing = host.CloseAllAsync("done");

            await WaitForAsync(() => EventLines().Contains("stop a"));
            await Task.Delay(50);

            Assert.False(closing.IsCompleted);

            stopping.SetResult();
            Assert.Equal(
                EngineErrorCodes.Cancelled,
                (await Assert.ThrowsAsync<InfrastructureException>(() => shop)).Code
            );
            Assert.Equal(
                EngineErrorCodes.Cancelled,
                (await Assert.ThrowsAsync<InfrastructureException>(() => web)).Code
            );
            await closing;

            Assert.Equal(
                ["stop a", "stop b", "stopping a", "stopping b"],
                EventLines()[2..].Order(StringComparer.Ordinal).ToArray()
            );
        }
        finally
        {
            starting.TrySetResult();
            stopping.TrySetResult();
            await host.CloseAllAsync("done");
        }
    }

    [Fact]
    public async Task Starts_a_service_again_for_an_open_that_comes_while_it_stops_and_not_for_an_open_cancelled_while_it_waits()
    {
        var stopping = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // Each open loads the config, so a load says the open that follows it has begun.
        var loaded = Enumerable
            .Range(0, 3)
            .Select(_ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously))
            .ToArray();
        var load = 0;
        var host = HostWithLog(
            _ =>
            {
                var index = load++;
                if (index < loaded.Length)
                {
                    loaded[index].TrySetResult();
                }

                return ConfigFor(
                    [("web", [], null)],
                    ("a", Define.DefineService(_ => GatedRun("a", Task.CompletedTask, stopping.Task)))
                );
            },
            (_, _) => { }
        );
        using var cancelled = new CancellationTokenSource();
        try
        {
            var first = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }));
            var closing = host.CloseAsync("done", first);

            await WaitForAsync(() => EventLines().SequenceEqual(["start a", "stopping a"]));

            var abandoned = host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }, cancelled.Token);

            await loaded[1].Task.WaitAsync(Patience);
            await Task.Delay(50);
            await cancelled.CancelAsync();

            Assert.Equal(
                EngineErrorCodes.Cancelled,
                (await Assert.ThrowsAsync<InfrastructureException>(() => abandoned)).Code
            );

            var reopening = host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" });

            await loaded[2].Task.WaitAsync(Patience);
            await Task.Delay(50);

            Assert.Equal(["start a", "stopping a"], EventLines());

            stopping.SetResult();
            await closing;
            await reopening;

            Assert.Equal(["start a", "stopping a", "stop a", "start a"], EventLines());
        }
        finally
        {
            stopping.TrySetResult();
            await host.CloseAllAsync("done");
        }
    }

    [Fact]
    public async Task Stops_and_starts_again_the_services_of_one_session_while_an_app_command_of_another_session_stops_slowly()
    {
        var port = FreePort();
        var host = HostWithLog(
            _ =>
            {
                var y = Needing("y");
                return ConfigFor(
                    [
                        (
                            "shop",
                            [],
                            AppProperty(
                                port,
                                "serve-events-hold",
                                new Dictionary<string, string>
                                {
                                    ["PORT"] = port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                                },
                                shutdownTimeout: 10_000
                            )
                        ),
                        ("web", ["y"], null),
                    ],
                    ("y", y)
                );
            },
            (_, _) => { },
            maxSessions: 3
        );
        try
        {
            var shop = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "shop" }));
            var web = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }));
            var shopClosing = host.CloseAsync("done", shop);

            await WaitForAsync(() => EventLines().Contains("app stopping"));
            await host.CloseAsync("done", web);

            Assert.Contains("stop y", EventLines());

            await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" });

            Assert.Equal(2, EventLines().Count(line => line == "start y"));
            Assert.DoesNotContain("app stop", EventLines());

            Release();
            await shopClosing;
        }
        finally
        {
            Release();
            await host.CloseAllAsync("done");
        }
    }
}
