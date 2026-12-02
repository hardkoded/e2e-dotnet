// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Cli.Mcp;
using E2E.Cli.Tests.Helpers;
using E2E.Engine;

namespace E2E.Cli.Tests.Services;

/// <summary>
/// Upstream's <c>describe('e2e mcp')</c> in <c>services.test.ts</c>, on the in-process session host. The port has no <c>run_code</c> tool, so
/// the test that reads a service through it is partial and the test that runs a test through <c>open_session</c> is <c>E2E.NUnit.Tests.Services.E2eMcpTests</c> (xunit cannot run an NUnit test); the three
/// held-app tests (<c>Partial_</c> or not) run on the host, not on a child process on stdio (follow-up #2508); the two stdin-close
/// tests run <c>E2E.Tests.App mcp-services</c>, the CLI's own server over a code config (the config file cannot hold a service).
/// </summary>
public sealed partial class E2eMcpTests : IAsyncLifetime
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-services-mcp-").FullName;
    private readonly List<SessionHost> _hosts = [];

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

        var first = await host.OpenAsync(new Mcp.OpenSessionOptions());
        var appStart = $"app start {port} http://alpha.test";

        Assert.Equal(["start alpha", "start beta", "env", appStart], EventLines());
        Assert.Contains("Services: alpha, beta.", first, StringComparison.Ordinal);

        var second = await host.OpenAsync(new Mcp.OpenSessionOptions());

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
            .WithTarget("fake", new FakeEngine())
            .WithCredential("admin", "ada", _ => Task.FromResult("admin-password-1"))
            .WithSecretProvider("apiKey", _ => Task.FromResult("api-key-value-1"))
            .WithService("inbox", Define.DefineService(_ => Reading(reads)));
        var host = Host(_ => config);

        await host.CloseAsync("done", SessionId(await host.OpenAsync(new Mcp.OpenSessionOptions())));

        Assert.Equal(["start ada apiKey", "stop ada apiKey"], reads);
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

        await host.CloseAsync("done", SessionId(await host.OpenAsync(new Mcp.OpenSessionOptions())));
        await host.OpenAsync(new Mcp.OpenSessionOptions());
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
    public async Task Fails_open_session_with_SERVICE_START_FAILED_when_a_service_fails_to_start_and_leaves_nothing_running()
    {
        var host = Host(FreePort(), failing: "beta");

        var failure = await Assert.ThrowsAsync<EngineException>(() => host.OpenAsync(new Mcp.OpenSessionOptions()));

        Assert.Equal("SERVICE_START_FAILED", failure.Code);
        Assert.Equal("service \"beta\" failed to start: beta is down", failure.Message);
        Assert.Equal(["start alpha", "start beta", "stop alpha"], EventLines());
        Assert.False(host.IsOpen);
    }

    [Fact]
    public async Task Frees_an_unrelated_session_slot_while_another_app_is_still_stopping()
    {
        var host = Host(FreePort(), held: true);
        var slow = SessionId(await host.OpenAsync(new Mcp.OpenSessionOptions { Target = "fake" }));
        var other = SessionId(await host.OpenAsync(new Mcp.OpenSessionOptions { Target = "independent" }));
        var closing = host.CloseAsync("done", slow);
        try
        {
            await WaitForAsync(() => EventLines().Contains("app stopping"));
            var closed = await host.CloseAsync("done", other).WaitAsync(Patience);
            Assert.Contains($"Session {other} closed", closed, StringComparison.Ordinal);
            var next = SessionId(await host.OpenAsync(new Mcp.OpenSessionOptions { Target = "independent" }));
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

    /// <summary>
    /// Partial: upstream's test runs <c>e2e mcp</c> as a child process and closes its stdin; this closes the in-process host, which is
    /// what a closed stdin does to it (<c>CloseAllAsync</c>; follow-up #2508).
    /// </summary>
    [Fact]
    public async Task Partial_Stops_a_cancelled_app_start_before_releasing_its_services_on_server_shutdown()
    {
        var port = FreePort();
        var host = Host(port, held: true, ready: false);
        var opening = host.OpenAsync(new Mcp.OpenSessionOptions { Target = "fake" });
        Task<string?>? closing = null;
        try
        {
            await WaitForAsync(() => IsServing(port));
            closing = host.CloseAllAsync("server shutdown");
            await WaitForAsync(() => EventLines().Contains("app stopping"));
        }
        finally
        {
            Release();
            if (closing is not null)
            {
                await closing.WaitAsync(Patience);
            }

            await Task.WhenAny(opening).WaitAsync(Patience);
        }

        var shutdown = await Assert.ThrowsAsync<E2EException>(() => opening);
        Assert.Equal(EngineErrorCodes.Cancelled, shutdown.Code);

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

    /// <summary>
    /// Partial: upstream's test sends <c>notifications/cancelled</c> to <c>e2e mcp</c> as a child process; this cancels the token of
    /// <c>OpenAsync</c>, which is what the server passes down for that notification (follow-up #2508).
    /// </summary>
    [Fact]
    public async Task Partial_Frees_the_slot_when_a_queued_reopen_of_a_stopping_target_is_cancelled()
    {
        var port = FreePort();
        var host = Host(port, held: true);
        var slow = SessionId(await host.OpenAsync(new Mcp.OpenSessionOptions { Target = "fake" }));
        var closing = host.CloseAsync("done", slow);
        try
        {
            await WaitForAsync(() => EventLines().Contains("app stopping"));
            using var cancel = new CancellationTokenSource();
            var queued = host.OpenAsync(new Mcp.OpenSessionOptions { Target = "fake" }, cancel.Token);
            await WaitForAsync(() => EventLines().Count(line => line == "env") == 2);
            await Task.Delay(100);
            await cancel.CancelAsync();
            var cancelled = await Assert.ThrowsAsync<E2EException>(() => queued);
            Assert.Equal(EngineErrorCodes.Cancelled, cancelled.Code);
            var other = SessionId(
                await host.OpenAsync(new Mcp.OpenSessionOptions { Target = "independent" }).WaitAsync(Patience)
            );
            Assert.NotEmpty(other);
            Assert.DoesNotContain("app stop", EventLines());
            Assert.DoesNotContain("stop alpha", EventLines());
            await host.CloseAsync("done", other);
        }
        finally
        {
            Release();
            await closing.WaitAsync(Patience);
        }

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

    private void Log(string line) => File.AppendAllText(Path.Combine(_dir, "events.log"), line + "\n");

    private sealed record Alpha(string Url);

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
            config = config.WithTarget("independent", new FakeEngine());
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

        yield return new Alpha($"http://{name}.test");
        Log($"stop {name}");
    }

    /// <summary>A session host whose sessions load <see cref="LoggingConfig"/> fresh, as a config file loads.</summary>
    private SessionHost Host(int port, string? failing = null, bool held = false, bool ready = true) =>
        Host(_ => LoggingConfig(port, failing, held, ready));

    private SessionHost Host(Func<string, E2EConfig> load)
    {
        var fake = new FakeEngine();
        var host = new SessionHost(
            new SessionHostOptions
            {
                LocateConfig = requested => Path.Combine(_dir, requested ?? "e2e.config.json"),
                LoadConfig = path => Task.FromResult(load(path)),
                LoadEngineConfig = _ => throw new InvalidOperationException("no engine sessions here"),
                CreateEngine = (_, _) => fake,
                Headed = false,
                MaxSessions = 2,
                Idle = SessionHost.SessionIdle,
                Ttl = SessionHost.SessionTtl,
                Log = (_, _) => { },
            }
        );
        _hosts.Add(host);
        return host;
    }
}
