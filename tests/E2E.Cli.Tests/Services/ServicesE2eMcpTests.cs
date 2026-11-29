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
/// the test that reads a service through it is partial and the test that runs a test through <c>open_session</c> is not ported; the stdin-close
/// tests need the host as a child process and the credentials test needs the secret registry held while service code runs (follow-up issues).
/// </summary>
public sealed partial class ServicesE2eMcpTests : IAsyncLifetime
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

    private string[] EventLines() => File.ReadAllText(Path.Combine(_dir, "events.log")).Trim().Split('\n');

    private void Log(string line) => File.AppendAllText(Path.Combine(_dir, "events.log"), line + "\n");

    private sealed record Alpha(string Url);

    /// <summary>
    /// Upstream's <c>loggingConfig</c>: <c>alpha</c> and <c>beta</c> services and an app command that log to <c>events.log</c> in the project.
    /// <paramref name="failing"/> names a service that throws as it starts.
    /// </summary>
    private E2EConfig LoggingConfig(int port, string? failing)
    {
        var executable = Path.Combine(
            AppContext.BaseDirectory,
            "E2E.Tests.App" + (OperatingSystem.IsWindows() ? ".exe" : "")
        );
        var config = E2EConfig.Parse(
            $$"""
            { "targets": [{ "name": "kiosk", "platform": "web", "app": { "url": "http://127.0.0.1:{{port}}",
              "command": { "executable": {{JsonSerializer.Serialize(executable)}},
                "args": {{JsonSerializer.Serialize(
                new[]
                {
                    "serve-events",
                    port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    Path.Combine(_dir, "events.log"),
                }
            )}},
                "shutdownTimeout": 2000, "inheritEnv": ["DOTNET_ROOT"] } } }] }
            """,
            _dir,
            _ => null
        );
        return config
            .WithService("alpha", Logged("alpha", failing))
            .WithService("beta", Logged("beta", failing))
            .WithCommandEnv("kiosk", (services, _) =>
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
    private SessionHost Host(int port, string? failing = null)
    {
        var fake = new FakeEngine();
        var host = new SessionHost(
            new SessionHostOptions
            {
                LocateConfig = requested => Path.Combine(_dir, requested ?? "e2e.config.json"),
                LoadConfig = path => Task.FromResult(LoggingConfig(port, failing)),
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
