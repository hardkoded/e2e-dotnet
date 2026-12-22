// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Cli.Mcp;
using E2E.Cli.Session;
using E2E.Cli.Tests.Helpers;
using E2E.Engine;

namespace E2E.Cli.Tests.Services;

/// <summary>
/// Upstream's <c>describe('e2e mcp')</c> in <c>services.test.ts</c>, on the in-process session host. The port has no <c>run_code</c> tool, so
/// the test that reads a service through it is partial and the test that runs a test through <c>open_session</c> is <c>E2E.NUnit.Tests.Services.E2eMcpTests</c> (xunit cannot run an NUnit test); the first held-app test runs on the host; the other two held-app tests and the two stdin-close
/// tests run <c>E2E.Tests.App mcp-services</c>, the CLI's own server over a code config (the config file cannot hold a service).
/// </summary>
[Collection(E2eMcpTests.Name)]
public sealed partial class E2eMcpTests : IAsyncLifetime
{
    // The secret registry is process-wide (the newest hold wins), so a service reading credentials while it stops must not run beside tests
    // that hold their own registry.
    public const string Name = "service secret registry";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-services-mcp-").FullName;
    private readonly List<SessionHost> _hosts = [];
    private readonly object _logGate = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        try
        {
            await Task.WhenAll(_hosts.Select(host => host.CloseAllAsync("test over"))).WaitAsync(Patience);
        }
        finally
        {
            foreach (var host in _hosts)
            {
                host.Dispose();
            }

            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public async Task Starts_services_with_the_first_session_on_a_config_file_shares_them_with_the_next_and_stops_them_after_the_last_one_closes()
    {
        var port = FreePort();
        var host = Host(port);

        var first = await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
        var appStart = $"app start {port} http://alpha.test";

        Assert.Equal(["start alpha", "start beta", "env", appStart], EventLines());
        Assert.Contains("Services: alpha, beta.", first, StringComparison.Ordinal);

        var second = await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());

        Assert.Equal(["start alpha", "start beta", "env", appStart, "env"], EventLines());

        await host.CloseAsync("done", SessionId(first));

        Assert.Equal(["start alpha", "start beta", "env", appStart, "env"], EventLines());

        await host.CloseAsync("done", SessionId(second));

        Assert.Equal(
            ["start alpha", "start beta", "env", appStart, "env", "app stop", "stop beta", "stop alpha"],
            EventLines()
        );
    }

    [Fact]
    public async Task Lets_a_service_read_credentials_and_secrets_while_it_starts_and_while_it_stops()
    {
        var reads = new List<string>();
        var config = E2EConfig
            .Parse(
                """{ "targets": [{ "name": "fake", "platform": "web", "app": { "url": "http://127.0.0.1:4173/" } }] }""",
                _dir,
                _ => null
            )
            .WithTarget("fake", new FakeEngine().Handle)
            .WithCredential("admin", "ada", _ => Task.FromResult("admin-password-1"))
            .WithSecretProvider("apiKey", _ => Task.FromResult("api-key-value-1"))
            .WithService("inbox", Define.DefineService(_ => Reading(reads)));
        var host = Host(_ => config);

        await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());

        // Upstream's `host.close()` closes every session and waits for the pools to drain, so the stop code has run when it returns.
        var closed = await host.CloseAllAsync("done");
        Assert.DoesNotContain("Cleanup:", closed);

        Assert.Equal(["start ada apiKey", "stop ada apiKey"], reads);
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

    private async IAsyncEnumerable<object> SlowStop(string name)
    {
        Log($"start {name}");
        await Task.Yield();
        yield return new object();
        await Task.Delay(300);
        Log($"stop {name}");
    }

    private static E2E.Cli.Session.OpenSessionOptions Target(string name) => new() { Target = name };

    private static string Text(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string TestApp() =>
        Path.Combine(AppContext.BaseDirectory, "E2E.Tests.App" + (OperatingSystem.IsWindows() ? ".exe" : ""));

    private string EventsPath() => Path.Combine(_dir, "events.log");

    private static Task<IReadOnlyDictionary<string, string?>> Variables(params (string Name, string Value)[] values) =>
        Task.FromResult<IReadOnlyDictionary<string, string?>>(
            values.ToDictionary(entry => entry.Name, entry => (string?)entry.Value, StringComparer.Ordinal)
        );

    // Upstream's `server.cjs`: logs "app start <PORT> <ALPHA_URL>" and "app stop" to the events file.
    private Service EventsServer(
        int port,
        string? alphaUrl,
        ServerEnvFunction? env = null,
        IReadOnlyDictionary<string, Service>? needs = null,
        bool autoStart = true,
        string mode = "serve-events",
        TimeSpan? shutdownTimeout = null
    ) =>
        Define.Server(
            new ServerOptions
            {
                Executable = TestApp(),
                Args = [mode, Text(port), EventsPath()],
                Port = port,
                InheritEnv = ["DOTNET_ROOT"],
                ShutdownTimeout = shutdownTimeout ?? TimeSpan.FromSeconds(2),
                Env = env is null
                    ? new Dictionary<string, string?> { ["PORT"] = Text(port), ["ALPHA_URL"] = alphaUrl }
                    : null,
                EnvFunction = env,
                Needs = needs,
                AutoStart = autoStart,
            }
        );

    // Upstream's `exiting.cjs`: exits on its own when /exit is requested.
    private Service ExitingServer(int port, IReadOnlyDictionary<string, Service>? needs, bool autoStart) =>
        EventsServer(port, null, needs: needs, autoStart: autoStart, mode: "serve-events-exit");

    private static async Task ExitAsync(int port)
    {
        using var client = new HttpClient();
        try
        {
            using var response = await client.GetAsync($"http://127.0.0.1:{Text(port)}/exit");
        }
        catch (HttpRequestException)
        {
            // The server exits while it answers.
        }
    }

    private E2EConfig ServerConfig(
        (string Name, string[] Needs)[] targets,
        params (string Name, Service Service)[] services
    )
    {
        var json = new JsonObject
        {
            ["targets"] = new JsonArray([
                .. targets.Select(target =>
                    (JsonNode)
                        new JsonObject
                        {
                            ["name"] = target.Name,
                            ["platform"] = "web",
                            ["app"] = new JsonObject { ["url"] = "http://127.0.0.1:4173" },
                            ["needs"] = new JsonObject(
                                target.Needs.Select(need => KeyValuePair.Create(need, (JsonNode?)true))
                            ),
                        }
                ),
            ]),
        };
        var config = E2EConfig.Parse(json.ToJsonString(), _dir, _ => null);
        foreach (var target in targets)
        {
            config = config.WithTarget(target.Name, new FakeEngine().Handle);
        }

        foreach (var (name, service) in services)
        {
            config = config.WithService(name, service);
        }

        return config;
    }

    private static string ApiKeyName() => global::E2E.Secrets.Current.Get("apiKey").Name;

    private static async IAsyncEnumerable<object> Reading(List<string> reads)
    {
        var admin = Credentials.User("admin");
        reads.Add($"start {admin.Username} {ApiKeyName()}");
        await Task.Yield();
        yield return new object();
        admin = Credentials.User("admin");
        reads.Add($"stop {admin.Username} {ApiKeyName()}");
    }

    [Fact]
    public async Task Partial_Starts_the_services_again_for_a_session_that_opens_after_the_last_one_closed()
    {
        var port = FreePort();
        var host = Host(port);

        await host.CloseAsync("done", SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions())));
        await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
        await host.CloseAllAsync("done");

        var appStart = $"app start {port} http://alpha.test";
        Assert.Equal(
            [
                "start alpha",
                "start beta",
                "env",
                appStart,
                "app stop",
                "stop beta",
                "stop alpha",
                "start alpha",
                "start beta",
                "env",
                appStart,
                "app stop",
                "stop beta",
                "stop alpha",
            ],
            EventLines()
        );
    }

    [Fact]
    public async Task Lists_an_agent_tool_built_from_the_services_and_calls_the_services_through_it()
    {
        var port = FreePort();
        var host = Host(_ =>
            LoggingConfig(port, null)
                .WithToolFactories(new Dictionary<string, AgentToolFactory> { ["record"] = RecordTool })
        );
        try
        {
            var opening = await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions());
            var id = SessionId(opening);

            Assert.Contains("Records a line through the alpha service.", opening, StringComparison.Ordinal);
            Assert.Contains(
                "Records a line through the alpha service.",
                host.Catalog(id, "record"),
                StringComparison.Ordinal
            );
            Assert.Equal(
                "http://alpha.test 8",
                Text(await host.CallAsync(id, "record", Json("""{"what":"from mcp"}"""), CancellationToken.None))
            );
        }
        finally
        {
            await host.CloseAllAsync("done");
        }

        Assert.Contains("alpha record from mcp", EventLines());
    }

    [Fact]
    public async Task Stops_the_services_it_started_when_a_tool_factory_throws()
    {
        var port = FreePort();
        var host = Host(_ =>
            LoggingConfig(port, null)
                .WithToolFactories(
                    new Dictionary<string, AgentToolFactory>
                    {
                        ["record"] = _ => throw new InvalidOperationException("alpha is not ready"),
                    }
                )
        );

        var failure = await Assert.ThrowsAnyAsync<E2EException>(() =>
            host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions())
        );

        Assert.Equal("INVALID_CONFIG", failure.Code);
        Assert.Contains("alpha is not ready", failure.Message, StringComparison.Ordinal);
        Assert.Equal(["start alpha", "start beta", "stop beta", "stop alpha"], EventLines());
    }

    [Fact]
    public async Task Keeps_the_services_and_the_tools_of_an_open_session_when_a_later_sessions_tool_factory_throws()
    {
        var port = FreePort();
        var loads = 0;
        var host = Host(_ =>
        {
            var load = loads++;
            return LoggingConfig(port, null)
                .WithToolFactories(
                    new Dictionary<string, AgentToolFactory>
                    {
                        ["record"] =
                            load == 0 ? RecordTool : _ => throw new InvalidOperationException("alpha is not ready"),
                    }
                );
        });
        try
        {
            var id = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions()));

            var failure = await Assert.ThrowsAnyAsync<E2EException>(() =>
                host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions())
            );

            Assert.Equal("INVALID_CONFIG", failure.Code);
            Assert.Contains("alpha is not ready", failure.Message, StringComparison.Ordinal);
            Assert.Equal(
                "http://alpha.test 5",
                Text(await host.CallAsync(id, "record", Json("""{"what":"after"}"""), CancellationToken.None))
            );
            Assert.DoesNotContain("stop alpha", EventLines());
        }
        finally
        {
            await host.CloseAllAsync("done");
        }

        Assert.Equal(["stop beta", "stop alpha"], EventLines()[^2..]);
    }

    [Fact]
    public async Task Fails_open_session_with_SERVICE_START_FAILED_when_a_service_fails_to_start_and_leaves_nothing_running()
    {
        var host = Host(FreePort(), failing: "beta");

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions())
        );

        Assert.Equal("SERVICE_START_FAILED", failure.Code);
        Assert.Equal("service \"beta\" failed to start: beta is down", failure.Message);
        Assert.Equal(["start alpha", "start beta", "stop alpha"], EventLines());
        Assert.False(host.IsOpen);
    }

    [Fact]
    public async Task Frees_an_unrelated_session_slot_while_another_app_is_still_stopping()
    {
        var host = Host(FreePort(), held: true);
        var slow = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "fake" }));
        var other = SessionId(await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "independent" }));
        var closing = host.CloseAsync("done", slow);
        try
        {
            await WaitForAsync(() => EventLines().Contains("app stopping"));
            var closed = await host.CloseAsync("done", other).WaitAsync(Patience);
            Assert.Contains($"Session {other} closed", closed, StringComparison.Ordinal);
            var next = SessionId(
                await host.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Target = "independent" })
            );
            Assert.NotEmpty(next);
            Assert.DoesNotContain("app stop", EventLines());
            Assert.DoesNotContain("stop alpha", EventLines());
        }
        finally
        {
            Release();
            await closing.WaitAsync(Patience);
        }
    }

    [Fact]
    public async Task Stops_a_cancelled_app_start_before_releasing_its_services_on_server_shutdown()
    {
        var port = FreePort();
        File.WriteAllText(Path.Combine(_dir, "e2e.config.json"), "{}");
        using var server = RawServer.Start(_dir, ServicesHost(port, "held-unready"), readStdout: true);
        await server.InitializeAsync();
        try
        {
            await SendOpenSessionAsync(server, 2, "fake");
            await WaitForAsync(() => IsServing(port));
            server.CloseStdin();
            await WaitForAsync(() => EventLines().Contains("app stopping"));
        }
        finally
        {
            Release();
            server.CloseStdin();
        }

        Assert.True(await server.ExitWithinAsync(TimeSpan.FromSeconds(30)) == 0, server.Stderr);
        Assert.Equal(
            [
                "start alpha",
                "start beta",
                "env",
                $"app start {port} http://alpha.test",
                "app stopping",
                "app stop",
                "stop beta",
                "stop alpha",
            ],
            EventLines()
        );
    }

    [Fact]
    public async Task Frees_the_slot_when_a_queued_reopen_of_a_stopping_target_is_cancelled()
    {
        var port = FreePort();
        File.WriteAllText(Path.Combine(_dir, "e2e.config.json"), "{}");
        using var server = RawServer.Start(_dir, ServicesHost(port, "held"), readStdout: true);
        await server.InitializeAsync();
        try
        {
            await SendOpenSessionAsync(server, 2, "fake");
            var slow = SessionId(RawServer.ResultText(await server.ResponseAsync(2)));
            await server.SendAsync(CallTool(3, "close_session", new { session = slow }));
            try
            {
                await WaitForAsync(() => EventLines().Contains("app stopping"));
                await SendOpenSessionAsync(server, 4, "fake");
                await WaitForAsync(() => EventLines().Count(line => line == "env") == 2);
                await Task.Delay(100);
                await server.SendAsync(
                    new
                    {
                        jsonrpc = "2.0",
                        method = "notifications/cancelled",
                        @params = new { requestId = 4, reason = "give up waiting on slow stop" },
                    }
                );
                var other = "";
                var id = 10;
                var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(2);
                while (other.Length == 0)
                {
                    Assert.True(
                        DateTime.UtcNow < deadline,
                        "the slot was not freed; events: " + string.Join(", ", EventLines())
                    );
                    id++;
                    await SendOpenSessionAsync(server, id, "independent");
                    var reply = await server.ResponseAsync(id);
                    if (!(reply.GetProperty("result").TryGetProperty("isError", out var error) && error.GetBoolean()))
                    {
                        other = SessionId(RawServer.ResultText(reply));
                    }
                }

                Assert.DoesNotContain("app stop", EventLines());
                Assert.DoesNotContain("stop alpha", EventLines());
                await server.SendAsync(CallTool(99, "close_session", new { session = other }));
                Assert.False(
                    (await server.ResponseAsync(99)).GetProperty("result").TryGetProperty("isError", out var closeError)
                        && closeError.GetBoolean()
                );
            }
            finally
            {
                Release();
                await server.ResponseAsync(3);
            }
        }
        finally
        {
            server.CloseStdin();
        }

        Assert.True(await server.ExitWithinAsync(TimeSpan.FromSeconds(30)) == 0, server.Stderr);
        Assert.Equal(
            [
                "start alpha",
                "start beta",
                "env",
                $"app start {port} http://alpha.test",
                "app stopping",
                "env",
                "app stop",
                "stop beta",
                "stop alpha",
            ],
            EventLines()
        );
    }

    private static object CallTool(int id, string name, object arguments) =>
        new
        {
            jsonrpc = "2.0",
            id,
            method = "tools/call",
            @params = new { name, arguments },
        };

    private static Task SendOpenSessionAsync(RawServer server, int id, string target) =>
        server.SendAsync(CallTool(id, "open_session", new { target }));

    /// <summary>
    /// Partial: upstream's test also calls <c>run_code</c> to read <c>services.alpha</c> and expects <c>alpha record over stdio</c> in the events; the port has no
    /// <c>run_code</c> (COMPATIBILITY.md), so that call and its event are left out. The server is the CLI's own over a code config (<c>McpServicesHost</c>).
    /// </summary>
    [Fact]
    public async Task Partial_Stops_the_app_and_then_the_services_when_the_client_closes_stdin_with_sessions_open_and_leaves_no_process_behind()
    {
        var port = FreePort();
        File.WriteAllText(Path.Combine(_dir, "e2e.config.json"), "{}");
        using var server = RawServer.Start(_dir, ServicesHost(port, "logged"), readStdout: true);
        await server.InitializeAsync();

        await OpenSessionAsync(server, 2);
        await OpenSessionAsync(server, 3);

        server.CloseStdin();

        Assert.True(await server.ExitWithinAsync(TimeSpan.FromSeconds(20)) == 0, server.Stderr);
        var appStart = $"app start {port} http://alpha.test";
        Assert.Equal(
            ["start alpha", "start beta", "env", appStart, "env", "app stop", "stop beta", "stop alpha"],
            EventLines()
        );
        Assert.False(IsServing(port));
    }

    [Fact]
    public async Task Finishes_stopping_the_services_that_started_before_it_exits_when_the_client_closes_stdin_while_a_service_is_still_starting()
    {
        File.WriteAllText(Path.Combine(_dir, "e2e.config.json"), "{}");
        using var server = RawServer.Start(_dir, ServicesHost(FreePort(), "slow"), readStdout: true);
        await server.InitializeAsync();

        await server.SendAsync(
            new
            {
                jsonrpc = "2.0",
                id = 2,
                method = "tools/call",
                @params = new { name = "open_session", arguments = new { } },
            }
        );

        await WaitForAsync(() => EventLines().SequenceEqual(["start alpha", "start beta"]), TimeSpan.FromSeconds(20));

        server.CloseStdin();

        Assert.True(await server.ExitWithinAsync(TimeSpan.FromSeconds(20)) == 0, server.Stderr);
        Assert.Equal(["start alpha", "start beta", "stop alpha"], EventLines());
    }

    private string[] ServicesHost(int port, string mode) =>
        [
            Path.Combine(AppContext.BaseDirectory, "E2E.Tests.App.dll"),
            "mcp-services",
            _dir,
            port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            mode,
        ];

    private static async Task OpenSessionAsync(RawServer server, int id)
    {
        await server.SendAsync(
            new
            {
                jsonrpc = "2.0",
                id,
                method = "tools/call",
                @params = new { name = "open_session", arguments = new { } },
            }
        );
        var opened = await server.ResponseAsync(id);
        Assert.False(
            opened.GetProperty("result").TryGetProperty("isError", out var error) && error.GetBoolean(),
            RawServer.ResultText(opened)
        );
    }

    /// <summary>Lets the held app finish stopping.</summary>
    private void Release() => File.WriteAllText(Path.Combine(_dir, "release-stop"), "");

    private static bool IsServing(int port)
    {
        try
        {
            using var client = new TcpClient();
            client.Connect(IPAddress.Loopback, port);
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    private async Task WaitForAsync(Func<bool> condition, TimeSpan? limit = null)
    {
        var deadline = DateTime.UtcNow + (limit ?? TimeSpan.FromSeconds(10));
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "timed out; events: " + string.Join(", ", EventLines()));
            await Task.Delay(20);
        }
    }

    /// <summary>The id an opening text names.</summary>
    private static string SessionId(string opening) => SessionIdPattern().Match(opening).Groups[1].Value;

    [GeneratedRegex(@"^Session (\S+) open")]
    private static partial Regex SessionIdPattern();

    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
        finally
        {
            listener.Stop();
        }
    }

    private string[] EventLines()
    {
        try
        {
            using var stream = new FileStream(
                Path.Combine(_dir, "events.log"),
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete
            );
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd().Trim().Split('\n');
        }
        catch (FileNotFoundException)
        {
            return [];
        }
    }

    // Services on different threads log at the same moment, so the append is serialized.
    private void Log(string line)
    {
        lock (_logGate)
        {
            File.AppendAllText(Path.Combine(_dir, "events.log"), line + "\n");
        }
    }

    private sealed record Alpha(string Url, Func<string, int> Record);

    // Upstream's `recordTool`: a factory tool that reads the alpha service's URL and records through it.
    private static AgentTool RecordTool(ServiceValues services)
    {
        var alpha = services.Get<Alpha>("alpha");
        return new AgentTool(
            "Records a line through the alpha service.",
            new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject { ["what"] = new JsonObject { ["type"] = "string" } },
                ["required"] = new JsonArray("what"),
                ["additionalProperties"] = false,
            },
            false,
            (input, _) => Task.FromResult($"{alpha.Url} {alpha.Record(input["what"]!.GetValue<string>())}")
        );
    }

    private static JsonElement Json(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static string Text(ModelContextProtocol.Protocol.CallToolResult result) =>
        string.Join(
            '\n',
            result.Content.OfType<ModelContextProtocol.Protocol.TextContentBlock>().Select(part => part.Text)
        );

    /// <summary>
    /// Upstream's <c>loggingConfig</c>: <c>alpha</c> and <c>beta</c> services and an app command that log to <c>events.log</c> in the project.
    /// <paramref name="failing"/> names a service that throws as it starts.
    /// </summary>
    private E2EConfig LoggingConfig(int port, string? failing, bool held = false, bool ready = true)
    {
        var executable = Path.Combine(
            AppContext.BaseDirectory,
            "E2E.Tests.App" + (OperatingSystem.IsWindows() ? ".exe" : "")
        );
        var config = E2EConfig.Parse(
            $$"""
            { "targets": [{ "name": "{{(held ? "fake" : "kiosk")}}", "platform": "web", "app": { "url": "http://127.0.0.1:{{port}}",{{(ready ? "" : " \"readyUrl\": \"http://127.0.0.1:1/\",")}}
              "command": { "executable": {{JsonSerializer.Serialize(executable)}},
                "args": {{JsonSerializer.Serialize(
                new[]
                {
                    held ? "serve-events-hold" : "serve-events",
                    port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    Path.Combine(_dir, "events.log"),
                }
            )}},
                {{(held ? "\"startupTimeout\": 60000, \"shutdownTimeout\": 15000" : "\"shutdownTimeout\": 2000")}}, "inheritEnv": ["DOTNET_ROOT"] } } }] }
            """,
            _dir,
            _ => null
        );
        if (held)
        {
            config = config.WithTarget("independent", new FakeEngine().Handle);
        }

        return config
            .WithService("alpha", Logged("alpha", failing))
            .WithService("beta", Logged("beta", failing))
            .WithCommandEnv(held ? "fake" : "kiosk", (services, _) =>
            {
                Log("env");
                return Task.FromResult<IReadOnlyDictionary<string, string?>>(
                    new Dictionary<string, string?>
                    {
                        ["PORT"] = port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        ["ALPHA_URL"] = services.Get<Alpha>("alpha").Url,
                    }
                );
            });
    }

    private Service Logged(string name, string? failing) => Define.DefineService(_ => Run(name, failing));

    private async IAsyncEnumerable<Alpha> Run(string name, string? failing)
    {
        Log($"start {name}");
        await Task.Yield();
        if (name == failing)
        {
            throw new InvalidOperationException($"{name} is down");
        }

        yield return new Alpha($"http://{name}.test", what =>
        {
            Log($"{name} record {what}");
            return what.Length;
        });
        Log($"stop {name}");
    }

    /// <summary>A session host whose sessions load <see cref="LoggingConfig"/> fresh, as a config file loads.</summary>
    private SessionHost Host(int port, string? failing = null, bool held = false, bool ready = true) =>
        Host(_ => LoggingConfig(port, failing, held, ready));

    private SessionHost Host(Func<string, E2EConfig> load, Action<string>? warned = null)
    {
        var fake = new FakeEngine();
        var host = new SessionHost(
            new SessionHostOptions
            {
                LocateConfig = requested => Path.Combine(_dir, requested ?? "e2e.config.json"),
                LoadConfig = path => Task.FromResult(load(path)),
                LoadEngineConfig = _ => throw new InvalidOperationException("no engine sessions here"),
                CreateEngineHandle = (_, _) => fake.Handle,
                Headed = false,
                MaxSessions = 2,
                Idle = SessionHost.SessionIdle,
                Ttl = SessionHost.SessionTtl,
                Log = (level, message) =>
                {
                    if (level == "warning")
                    {
                        warned?.Invoke(message);
                    }
                },
            }
        );
        _hosts.Add(host);
        return host;
    }
}

[CollectionDefinition(E2eMcpTests.Name, DisableParallelization = true)]
public sealed class ServiceSecretRegistryCollection;
