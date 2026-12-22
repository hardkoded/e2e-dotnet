// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Cli.Mcp;
using E2E.Cli.Session;
using E2E.Cli.Tests.Helpers;
using E2E.Engine;

namespace E2E.Cli.Tests.Services;

/// <summary>
/// Upstream's <c>describe('e2e mcp')</c> inside <c>describe('services with autoStart: false and the targets that need them')</c> in
/// <c>services.test.ts</c> (e2e-inc/e2e#3223). The port has no <c>run_code</c> tool, so the tests that read services through it read the
/// session's opening text or call the service through an agent tool instead, and are marked <c>Partial_</c>.
/// </summary>
public sealed partial class E2eMcpTests
{
    private Service Logging(string name, bool? autoStart = null, bool failing = false, bool slowStop = false) =>
        Define.DefineService(_ => LoggingRun(name, failing, slowStop), autoStart: autoStart);

    private async IAsyncEnumerable<object> LoggingRun(string name, bool failing, bool slowStop)
    {
        Log($"start {name}");
        await Task.Yield();
        if (failing)
        {
            throw new InvalidOperationException($"{name} is down");
        }

        yield return new Alpha($"http://{name}.test", what =>
        {
            Log($"{name} record {what}");
            return what.Length;
        });
        if (slowStop)
        {
            await Task.Delay(300);
        }

        Log($"stop {name}");
    }

    private string AppProperty(
        int port,
        string mode = "serve-events",
        IReadOnlyDictionary<string, string>? env = null,
        int shutdownTimeout = 2000
    )
    {
        var executable = Path.Combine(
            AppContext.BaseDirectory,
            "E2E.Tests.App" + (OperatingSystem.IsWindows() ? ".exe" : "")
        );
        var events = Path.Combine(_dir, "events.log");
        return "\"app\": { \"url\": \"http://127.0.0.1:"
            + port.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + "\", \"command\": { \"executable\": "
            + JsonSerializer.Serialize(executable)
            + ", \"args\": "
            + JsonSerializer.Serialize(
                new[] { mode, port.ToString(System.Globalization.CultureInfo.InvariantCulture), events }
            )
            + ", \"shutdownTimeout\": "
            + shutdownTimeout.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + (env is null ? "" : ", \"env\": " + JsonSerializer.Serialize(env))
            + ", \"inheritEnv\": [\"DOTNET_ROOT\"] } }";
    }

    private E2EConfig ConfigFor(
        (string Name, string[] Needs, string? App)[] targets,
        params (string Name, Service? Service)[] services
    )
    {
        var entries = string.Join(
            ", ",
            targets.Select(target =>
                "{ \"name\": \""
                + target.Name
                + "\", \"needs\": { "
                + string.Join(", ", target.Needs.Select(need => "\"" + need + "\": true"))
                + " }"
                + (target.App is null ? "" : ", " + target.App)
                + " }"
            )
        );
        var config = E2EConfig.Parse("{ \"targets\": [" + entries + "] }", _dir, _ => null);
        foreach (var (name, service) in services)
        {
            config = config.WithService(name, service);
        }

        return config;
    }

    private SessionHost HostWithLog(
        Func<string, E2EConfig> load,
        Action<string, string> log,
        int maxSessions = 2,
        Action? onSessionEnd = null,
        Func<int, FakeEngine>? engineOf = null
    )
    {
        var fake = new FakeEngine();
        var created = 0;
        var host = new SessionHost(
            new SessionHostOptions
            {
                LocateConfig = requested => Path.Combine(_dir, requested ?? "e2e.config.json"),
                LoadConfig = path => Task.FromResult(load(path)),
                LoadEngineConfig = _ => throw new InvalidOperationException("no engine sessions here"),
                CreateEngineHandle = (_, _) =>
                    engineOf is null ? fake.Handle : engineOf(Interlocked.Increment(ref created) - 1).Handle,
                OnSessionEnd = onSessionEnd,
                Headed = false,
                MaxSessions = maxSessions,
                Idle = SessionHost.SessionIdle,
                Ttl = SessionHost.SessionTtl,
                Log = log,
            }
        );
        _hosts.Add(host);
        return host;
    }

    [Fact]
    public async Task Partial_Starts_the_services_a_session_needs_shares_each_with_the_sessions_that_need_it_and_stops_each_after_the_last_one_closes()
    {
        var host = HostWithLog(
            _ =>
                ConfigFor(
                    [("web", ["beta"], null), ("ios", ["gamma"], null)],
                    ("alpha", Logging("alpha")),
                    ("beta", Logging("beta", false)),
                    ("gamma", Logging("gamma", false))
                ),
            (_, _) => { },
            maxSessions: 3
        );
        try
        {
            var ios = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "ios" }));

            Assert.Equal(["start alpha", "start gamma"], EventLines());

            var web = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }));

            Assert.Equal(["start alpha", "start gamma", "start beta"], EventLines());

            var secondWeb = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }));
            await host.CloseAsync("done", web);

            Assert.Equal(["start alpha", "start gamma", "start beta"], EventLines());

            await host.CloseAsync("done", secondWeb);

            Assert.Equal(["start alpha", "start gamma", "start beta", "stop beta"], EventLines());

            await host.CloseAsync("done", ios);

            Assert.Equal(
                ["start alpha", "start gamma", "start beta", "stop beta", "stop gamma", "stop alpha"],
                EventLines()
            );
        }
        finally
        {
            await host.CloseAllAsync("done");
        }
    }

    [Fact]
    public async Task Names_only_the_services_the_session_sees_in_its_opening_text()
    {
        var host = Host(_ =>
            ConfigFor(
                [("web", ["beta"], null), ("ios", ["gamma"], null)],
                ("alpha", Logging("alpha")),
                ("beta", Logging("beta", false)),
                ("gamma", Logging("gamma", false))
            )
        );
        try
        {
            var opening = await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" });

            Assert.Contains(
                "Services: alpha, beta. Every session open on this config file that uses one of them shares it.",
                opening,
                StringComparison.Ordinal
            );
            Assert.DoesNotContain("gamma", opening, StringComparison.Ordinal);
        }
        finally
        {
            await host.CloseAllAsync("done");
        }
    }

    [Fact]
    public async Task Partial_Calls_a_function_of_the_second_of_the_services_a_session_joins_one_at_a_time()
    {
        var host = Host(_ =>
            ConfigFor([("web", ["beta"], null)], ("alpha", Logging("alpha")), ("beta", Logging("beta", false)))
                .WithToolFactories(new Dictionary<string, AgentToolFactory> { ["record"] = RecordBetaTool })
        );
        try
        {
            var web = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }));
            var result = await host.CallAsync(web, "record", Json("""{"what":"from web"}"""), CancellationToken.None);

            Assert.NotEqual(true, result.IsError);
        }
        finally
        {
            await host.CloseAllAsync("done");
        }

        Assert.Equal(["start alpha", "start beta", "beta record from web", "stop beta", "stop alpha"], EventLines());
    }

    [Fact]
    public async Task Stops_the_services_a_failed_open_started_and_keeps_the_ones_another_session_holds()
    {
        var host = Host(_ =>
            ConfigFor(
                [("web", ["beta"], null), ("ios", [], null)],
                ("alpha", Logging("alpha")),
                ("beta", Logging("beta", false, failing: true))
            )
        );

        var failure = await Assert.ThrowsAnyAsync<E2EException>(() =>
            host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" })
        );
        Assert.Equal("SERVICE_START_FAILED", failure.Code);
        Assert.Equal("service \"beta\" failed to start: beta is down", failure.Message);
        Assert.Equal(["start alpha", "start beta", "stop alpha"], EventLines());

        var ios = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "ios" }));

        var second = await Assert.ThrowsAnyAsync<E2EException>(() =>
            host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" })
        );
        Assert.Equal("SERVICE_START_FAILED", second.Code);
        Assert.Equal(["start alpha", "start beta", "stop alpha", "start alpha", "start beta"], EventLines());

        await host.CloseAsync("done", ios);

        Assert.Equal(
            ["start alpha", "start beta", "stop alpha", "start alpha", "start beta", "stop alpha"],
            EventLines()
        );
    }

    [Fact]
    public async Task Stops_a_service_whose_start_an_open_gave_up_on_before_the_services_the_open_already_holds()
    {
        var host = Host(_ =>
        {
            var beta = Define.DefineService(context => SlowStartBeta(context.Signal), autoStart: false);
            return ConfigFor([("web", ["beta"], null)], ("alpha", Logging("alpha")), ("beta", beta));
        });

        using var request = new CancellationTokenSource();
        var opening = host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }, request.Token);

        await WaitForAsync(() => EventLines().Contains("start beta"));
        await request.CancelAsync();

        var failure = await Assert.ThrowsAnyAsync<E2EException>(() => opening);
        Assert.Equal("CANCELLED", failure.Code);
        Assert.Equal(["start alpha", "start beta", "stop beta", "stop alpha"], EventLines());
    }

    [Theory]
    [InlineData("a static env")]
    [InlineData("an env function that reads no service")]
    public async Task Shares_a_server_across_targets_that_need_different_optional_services_and_stops_the_optional_service_when_its_session_closes(
        string kind
    )
    {
        var port = FreePort();
        var host = Host(_ =>
        {
            var payments = Needing("payments");
            var app =
                kind == "a static env"
                    ? EventsServer(port, "none", autoStart: false)
                    : EventsServer(
                        port,
                        null,
                        env: (_, _) => Variables(("PORT", Text(port)), ("ALPHA_URL", "none")),
                        autoStart: false
                    );
            return ServerConfig(
                [("shop", ["payments", "app"]), ("blog", ["app"])],
                ("payments", payments),
                ("app", app)
            );
        });
        var appStart = $"app start {port} none";
        var shop = SessionId(await host.OpenAsync(Target("shop")));
        var blog = SessionId(await host.OpenAsync(Target("blog")));

        Assert.Equal(["start payments", appStart], EventLines());

        await host.CloseAsync("done", shop);

        Assert.Equal(["start payments", appStart, "stop payments"], EventLines());

        await host.CloseAsync("done", blog);

        Assert.Equal(["start payments", appStart, "stop payments", "app stop"], EventLines());
    }

    [Fact]
    public async Task Keeps_a_service_an_edited_config_drops_while_a_server_that_needs_it_runs_for_another_session_and_stops_one_it_never_needed()
    {
        var port = FreePort();
        var loads = 0;
        var host = Host(_ =>
        {
            var load = loads++;
            var alpha = Needing("alpha", autoStart: true);
            var beta = Needing("beta", autoStart: true);
            var payments = Needing("payments", autoStart: true);
            var app = EventsServer(
                port,
                "http://beta.test",
                needs: load == 0 ? new Dictionary<string, Service> { ["beta"] = beta } : null
            );
            return load == 0
                ? ServerConfig([("web", [])], ("alpha", alpha), ("beta", beta), ("payments", payments), ("app", app))
                : ServerConfig([("web", [])], ("alpha", alpha), ("app", app));
        });
        var appStart = $"app start {port} http://beta.test";
        var first = SessionId(await host.OpenAsync(Target("web")));
        var second = SessionId(await host.OpenAsync(Target("web")));

        Assert.Equal(["start alpha", "start beta", "start payments", appStart], EventLines());

        await host.CloseAsync("done", first);

        Assert.Equal(["start alpha", "start beta", "start payments", appStart, "stop payments"], EventLines());

        await host.CloseAsync("done", second);

        Assert.Equal(
            [
                "start alpha",
                "start beta",
                "start payments",
                appStart,
                "stop payments",
                "app stop",
                "stop beta",
                "stop alpha",
            ],
            EventLines()
        );
    }

    [Fact]
    public async Task Reuses_the_running_server_for_a_session_opened_after_its_args_were_edited_until_the_last_session_closes()
    {
        var loads = 0;
        var host = Host(_ =>
        {
            var load = loads++;
            var app = Define.Server(
                new ServerOptions
                {
                    Executable = TestApp(),
                    InheritEnv = ["DOTNET_ROOT"],
                    ShutdownTimeout = TimeSpan.FromSeconds(2),
                    ArgsFunction = (context, _) =>
                        Task.FromResult<IReadOnlyList<string>>([
                            "serve-events",
                            Text(context.Port),
                            EventsPath(),
                            "edit-" + Text(load),
                        ]),
                    EnvFunction = (context, _) => Variables(("PORT", Text(context.Port)), ("ALPHA_URL", "none")),
                }
            );
            return ServerConfig([("web", [])], ("app", app));
        });
        var first = SessionId(await host.OpenAsync(Target("web")));
        var second = SessionId(await host.OpenAsync(Target("web")));

        Assert.Matches(@"\Aapp start \d+ none\z", Assert.Single(EventLines()));

        await host.CloseAsync("done", first);

        Assert.DoesNotContain("app stop", EventLines());

        await host.CloseAsync("done", second);

        Assert.Single(EventLines(), line => line == "app stop");
    }

    [Fact]
    public async Task Keeps_a_service_another_session_needs_after_a_server_that_needed_it_exits_on_its_own_and_its_session_closes()
    {
        var port = FreePort();
        var warnings = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var host = Host(
            _ =>
            {
                var beta = Needing("beta");
                var app = ExitingServer(port, new Dictionary<string, Service> { ["beta"] = beta }, autoStart: false);
                return ServerConfig([("shop", ["beta", "app"]), ("blog", ["beta"])], ("beta", beta), ("app", app));
            },
            warnings.Enqueue
        );
        var shop = SessionId(await host.OpenAsync(Target("shop")));
        var blog = SessionId(await host.OpenAsync(Target("blog")));

        await ExitAsync(port);
        await WaitForAsync(() =>
            warnings.Any(warning => warning.StartsWith("service: service \"app\": ", StringComparison.Ordinal))
        );
        await host.CloseAsync("done", shop);

        Assert.Equal(["start beta", "app start", "app exit"], EventLines());

        await host.CloseAsync("done", blog);

        Assert.Equal(["start beta", "app start", "app exit", "stop beta"], EventLines());
    }

    [Fact]
    public async Task Waits_for_a_service_a_server_held_to_stop_when_the_server_exits_on_its_own_and_its_last_session_closes()
    {
        var port = FreePort();
        var warnings = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var loads = 0;
        var host = Host(
            _ =>
            {
                var load = loads++;
                var alpha = Needing("alpha", autoStart: true);
                var beta = Define.DefineService(_ => SlowStop("beta"));
                var app = ExitingServer(
                    port,
                    load == 0 ? new Dictionary<string, Service> { ["beta"] = beta } : null,
                    autoStart: true
                );
                return load == 0
                    ? ServerConfig([("web", [])], ("alpha", alpha), ("beta", beta), ("app", app))
                    : ServerConfig([("web", [])], ("alpha", alpha), ("app", app));
            },
            warnings.Enqueue
        );
        var first = SessionId(await host.OpenAsync(Target("web")));
        var second = SessionId(await host.OpenAsync(Target("web")));

        await host.CloseAsync("done", first);
        await ExitAsync(port);
        await WaitForAsync(() =>
            warnings.Any(warning => warning.StartsWith("service: service \"app\": ", StringComparison.Ordinal))
        );
        await host.CloseAsync("done", second);

        Assert.Equal(["start alpha", "start beta", "app start", "app exit", "stop beta", "stop alpha"], EventLines());
    }

    private async IAsyncEnumerable<object> SlowStartBeta([EnumeratorCancellation] CancellationToken signal)
    {
        File.AppendAllText(Path.Combine(_dir, "events.log"), "start beta\n");
        await WaitForAbortAsync(signal);
        await Task.Delay(100);
        File.AppendAllText(Path.Combine(_dir, "events.log"), "stop beta\n");
        yield return new object();
    }

    private static async Task WaitForAbortAsync(CancellationToken signal)
    {
        var aborted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = signal.Register(() => aborted.TrySetResult());
        await aborted.Task.ConfigureAwait(false);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Stops_a_service_when_the_last_session_that_needs_it_closes_while_an_app_command_runs_for_another_session(
        bool staticEnv
    )
    {
        var port = FreePort();
        var host = Host(_ =>
        {
            var app = staticEnv
                ? AppProperty(
                    port,
                    env: new Dictionary<string, string>
                    {
                        ["PORT"] = port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        ["ALPHA_URL"] = "none",
                    }
                )
                : AppProperty(port);
            var config = ConfigFor(
                [("shop", ["payments"], app), ("blog", [], app)],
                ("payments", Logging("payments", false))
            );
            if (staticEnv)
            {
                return config;
            }

            CommandEnv env = (_, _) =>
                Task.FromResult<IReadOnlyDictionary<string, string?>>(
                    new Dictionary<string, string?>
                    {
                        ["PORT"] = port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        ["ALPHA_URL"] = "none",
                    }
                );
            return config.WithCommandEnv("shop", env).WithCommandEnv("blog", env);
        });

        var appStart = $"app start {port} none";
        var shop = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "shop" }));
        var blog = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "blog" }));

        Assert.Equal(["start payments", appStart], EventLines());

        await host.CloseAsync("done", shop);

        Assert.Equal(["start payments", appStart, "stop payments"], EventLines());

        await host.CloseAsync("done", blog);

        Assert.Equal(["start payments", appStart, "stop payments", "app stop"], EventLines());
    }

    [Fact]
    public async Task Keeps_a_service_an_edited_config_drops_while_an_app_command_that_read_it_runs_for_another_session_and_not_one_it_never_read()
    {
        var port = FreePort();
        var loads = 0;
        var host = Host(_ =>
        {
            var load = loads++;
            var config =
                load == 0
                    ? ConfigFor(
                        [("web", [], AppProperty(port))],
                        ("alpha", Logging("alpha")),
                        ("beta", Logging("beta")),
                        ("payments", Logging("payments"))
                    )
                    : ConfigFor([("web", [], AppProperty(port))], ("alpha", Logging("alpha")));
            CommandEnv env =
                load == 0
                    ? (services, _) =>
                        Task.FromResult<IReadOnlyDictionary<string, string?>>(
                            new Dictionary<string, string?>
                            {
                                ["PORT"] = port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                                ["ALPHA_URL"] = services.Get<Alpha>("beta").Url,
                            }
                        )
                    : (_, _) =>
                        Task.FromResult<IReadOnlyDictionary<string, string?>>(
                            new Dictionary<string, string?>
                            {
                                ["PORT"] = port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                                ["ALPHA_URL"] = "http://beta.test",
                            }
                        );
            return config.WithCommandEnv("web", env);
        });

        var appStart = $"app start {port} http://beta.test";
        var first = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }));
        var second = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }));

        Assert.Equal(["start alpha", "start beta", "start payments", appStart], EventLines());

        await host.CloseAsync("done", first);

        Assert.Equal(["start alpha", "start beta", "start payments", appStart, "stop payments"], EventLines());

        await host.CloseAsync("done", second);

        Assert.Equal(
            [
                "start alpha",
                "start beta",
                "start payments",
                appStart,
                "stop payments",
                "app stop",
                "stop beta",
                "stop alpha",
            ],
            EventLines()
        );
    }

    [Fact]
    public async Task Keeps_a_service_another_session_needs_after_the_app_command_that_read_it_exits_on_its_own_and_its_session_closes()
    {
        var port = FreePort();
        var warnings = new List<string>();
        var host = HostWithLog(
            _ =>
            {
                var config = ConfigFor(
                    [("shop", ["beta"], AppProperty(port, "serve-events-exit")), ("blog", ["beta"], null)],
                    ("beta", Logging("beta", false))
                );
                return config.WithCommandEnv("shop", (_, _) =>
                    Task.FromResult<IReadOnlyDictionary<string, string?>>(
                        new Dictionary<string, string?>
                        {
                            ["PORT"] = port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        }
                    )
                );
            },
            (level, message) =>
            {
                if (level == "warning")
                {
                    warnings.Add(message);
                }
            }
        );

        try
        {
            var shop = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "shop" }));
            var blog = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "blog" }));

            await ExitAppAsync(port);
            await WaitForAsync(() => warnings.Any(warning => warning.StartsWith("app: ", StringComparison.Ordinal)));
            await host.CloseAsync("done", shop);

            Assert.Equal(["start beta", "app start", "app exit"], EventLines());

            await host.CloseAsync("done", blog);

            Assert.Equal(["start beta", "app start", "app exit", "stop beta"], EventLines());
        }
        finally
        {
            await host.CloseAllAsync("done");
        }
    }

    [Fact]
    public async Task Waits_for_a_service_the_app_command_held_to_stop_when_the_command_exits_on_its_own_and_its_last_session_closes()
    {
        var port = FreePort();
        var warnings = new List<string>();
        var loads = 0;
        var host = HostWithLog(
            _ =>
            {
                var load = loads++;
                var config =
                    load == 0
                        ? ConfigFor(
                            [("web", [], AppProperty(port, "serve-events-exit"))],
                            ("alpha", Logging("alpha")),
                            ("beta", Logging("beta", slowStop: true))
                        )
                        : ConfigFor([("web", [], AppProperty(port, "serve-events-exit"))], ("alpha", Logging("alpha")));
                CommandEnv env =
                    load == 0
                        ? (services, signal) =>
                        {
                            _ = services.ContainsKey("beta") ? "on" : "off";
                            return Task.FromResult<IReadOnlyDictionary<string, string?>>(
                                new Dictionary<string, string?>
                                {
                                    ["PORT"] = port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                                    ["BETA"] = "on",
                                }
                            );
                        }
                        : (_, _) =>
                            Task.FromResult<IReadOnlyDictionary<string, string?>>(
                                new Dictionary<string, string?>
                                {
                                    ["PORT"] = port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                                    ["BETA"] = "on",
                                }
                            );
                return config.WithCommandEnv("web", env);
            },
            (level, message) =>
            {
                if (level == "warning")
                {
                    warnings.Add(message);
                }
            }
        );

        try
        {
            var first = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }));
            // The edited config drops beta, so only the app command holds it once the first session closes.
            var second = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "web" }));

            await host.CloseAsync("done", first);
            await ExitAppAsync(port);
            await WaitForAsync(() => warnings.Any(warning => warning.StartsWith("app: ", StringComparison.Ordinal)));
            await host.CloseAsync("done", second);

            Assert.Equal(
                ["start alpha", "start beta", "app start", "app exit", "stop beta", "stop alpha"],
                EventLines()
            );
        }
        finally
        {
            await host.CloseAllAsync("done");
        }
    }

    [SlopwatchSuppress("SW003", "The app exits while answering, so the request may fail after the server is gone")]
    private static async Task ExitAppAsync(int port)
    {
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            await client.GetAsync($"http://127.0.0.1:{port}/exit").ConfigureAwait(false);
        }
        catch (Exception)
        {
            // The app exits while answering, so the request may fail after the server is gone.
        }
    }

    private static AgentTool RecordBetaTool(ServiceValues services)
    {
        var beta = services.Get<Alpha>("beta");
        return new AgentTool(
            "Records a line through the beta service.",
            new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject { ["what"] = new JsonObject { ["type"] = "string" } },
                ["required"] = new JsonArray("what"),
                ["additionalProperties"] = false,
            },
            false,
            (input, _) => Task.FromResult($"{beta.Url} {beta.Record(input["what"]!.GetValue<string>())}")
        );
    }
}
