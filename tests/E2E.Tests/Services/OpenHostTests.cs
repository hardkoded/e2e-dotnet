// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Tests.ManagedProcess;
using E2E.Tests.OpenSession;
using E2E.Tests.ToolLoopToolChoice;

namespace E2E.Tests.Services;

/// <summary>
/// Upstream's <c>describe('openHost')</c> in <c>services.test.ts</c>, through <see cref="E2EHost"/>. The config is a value
/// (<see cref="OpenHostOptions.Config"/>) on <c>web</c>, with the test engine from <see cref="OpenHostOptions.EngineFactory"/> and
/// <c>E2E.Tests.App</c>'s <c>serve-events</c> as upstream's <c>SERVER</c>.
/// </summary>
public sealed class OpenHostTests : IDisposable
{
    private static readonly IReadOnlyDictionary<string, string?> NoEnv = new Dictionary<string, string?>();

    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-open-host-").FullName;
    private readonly List<E2EHost> _hosts = [];

    public void Dispose()
    {
        foreach (var host in _hosts)
        {
            host.CloseAsync().GetAwaiter().GetResult();
        }

        Directory.Delete(_dir, recursive: true);
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Starts_services_before_the_app_server_hands_them_to_a_session_and_stops_the_app_and_then_the_services_at_close()
    {
        var port = AppProgram.FreePort();
        var host = await OpenAsync(LoggingConfig(port));
        var appStart = $"app start {port} http://alpha.test";
        Assert.Equal(["start alpha", "start beta", "env", appStart], EventLines());

        var session = await host.OpenSessionAsync(new OpenSessionOptions { Name = "reads a service" });
        var alpha = session.Fixtures.Services.Get<Alpha>("alpha");
        Assert.Equal("http://alpha.test", alpha.Url);
        Assert.Equal("from the session".Length, alpha.Record("from the session"));
        Assert.Empty(await session.CloseAsync());

        Assert.Empty(await host.CloseAsync());
        Assert.Equal(
            [
                "start alpha",
                "start beta",
                "env",
                appStart,
                "alpha record from the session",
                "app stop",
                "stop beta",
                "stop alpha",
            ],
            EventLines()
        );
    }

    [Fact]
    public async Task Lets_a_service_read_credentials_and_secrets_while_it_starts_and_while_it_stops()
    {
        var reads = new List<string>();
        var config = Config()
            .WithCredential("admin", "ada", _ => Task.FromResult("admin-password-1"))
            .WithSecretProvider("apiKey", _ => Task.FromResult("api-key-value-1"))
            .WithService("inbox", Define.DefineService(_ => Reading(reads)));
        var host = await OpenAsync(config);

        Assert.Empty(await host.CloseAsync());
        Assert.Equal(["start ada apiKey", "stop ada apiKey"], reads);
    }

    [Fact]
    public async Task Returns_the_same_result_when_close_is_called_twice_and_stops_each_service_once()
    {
        var stops = new List<string>();
        var host = await OpenAsync(Config().WithService("inbox", Define.DefineService(_ => StopThrows(stops))));

        var first = await host.CloseAsync();
        var second = await host.CloseAsync();

        var failure = Assert.IsType<EngineException>(Assert.Single(first));
        Assert.Equal("SERVICE_STOP_FAILED", failure.Code);
        Assert.Equal("service \"inbox\" failed to stop: could not flush the inbox", failure.Message);
        Assert.Same(first, second);
        Assert.Equal(["stop inbox"], stops);
    }

    [Fact]
    public async Task Builds_an_agent_tool_from_the_hosts_services()
    {
        var port = AppProgram.FreePort();
        var model = new FakeLoopModel(call =>
            call.ToolResults is { Count: 0 }
                ? ModelResponses.Call("record", new { what = "from the host" })
                : ModelResponses.Done(
                    call.LastToolResult == "http://alpha.test 13" ? "passed" : "failed",
                    call.LastToolResult ?? "nothing read"
                )
        );
        var config = LoggingConfig(port)
            .WithModel(model.Model)
            .WithToolFactories(new Dictionary<string, AgentToolFactory> { ["record"] = RecordTool });
        var host = await OpenAsync(config);
        var session = await host.OpenSessionAsync(new OpenSessionOptions { Name = "records through the agent" });

        var result = await session.Agent.ActAsync("record from the host");
        Assert.Equal("http://alpha.test 13", result.Summary);
        Assert.Empty(await session.CloseAsync());
        Assert.Empty(await host.CloseAsync());
        Assert.Contains("alpha record from the host", EventLines());
    }

    [Fact]
    public async Task Stops_the_services_it_started_when_a_tool_factory_throws()
    {
        var port = AppProgram.FreePort();
        var config = LoggingConfig(port)
            .WithToolFactories(
                new Dictionary<string, AgentToolFactory>
                {
                    ["record"] = _ => throw new InvalidOperationException("alpha is not ready"),
                }
            );

        var failure = await Assert.ThrowsAnyAsync<E2EException>(() => OpenAsync(config));

        Assert.Equal("INVALID_CONFIG", failure.Code);
        Assert.Contains(
            "agents.default.tools.record threw while it built its tool: alpha is not ready",
            failure.Message,
            StringComparison.Ordinal
        );
        Assert.Equal(
            [
                "start alpha",
                "start beta",
                "env",
                $"app start {port} http://alpha.test",
                "app stop",
                "stop beta",
                "stop alpha",
            ],
            EventLines()
        );
    }

    [Theory]
    [InlineData(
        "beta",
        "SERVICE_START_FAILED",
        "service \"beta\" failed to start: beta is down",
        "start alpha|start beta|stop alpha"
    )]
    [InlineData(
        "env",
        "INVALID_CONFIG",
        "service \"app\": server() env threw: env is down",
        "start alpha|start beta|env|stop beta|stop alpha"
    )]
    public async Task Stops_the_services_that_started_when_the_host_fails_to_open_because(
        string failing,
        string code,
        string message,
        string events
    )
    {
        var port = AppProgram.FreePort();
        var failure = await Assert.ThrowsAnyAsync<E2EException>(() => OpenAsync(LoggingConfig(port, failing)));
        Assert.Equal(code, failure.Code);
        Assert.Equal(message, failure.Message);
        Assert.Equal(events.Split('|'), EventLines());

        var reopened = await OpenAsync(Config());
        Assert.Empty(await reopened.CloseAsync());
    }

    private string Log => Path.Combine(_dir, "events.log");

    private string[] EventLines() => File.ReadAllText(Log).Trim().Split('\n');

    private async Task<E2EHost> OpenAsync(E2EConfig config)
    {
        var host = await E2EHost.OpenAsync(
            new OpenHostOptions
            {
                Cwd = _dir,
                Env = NoEnv,
                Config = config,
                EngineFactory = _ => new HostFakeEngine(),
            }
        );
        _hosts.Add(host);
        return host;
    }

    /// <summary>A <c>kiosk</c> target on <c>web</c> with an app at a URL nothing serves, as the harness's <c>config</c> is.</summary>
    private E2EConfig Config(string app = """{ "url": "http://127.0.0.1:4173/" }""") =>
        E2EConfig.Parse($$"""{ "targets": [{ "name": "kiosk", "platform": "web", "app": {{app}} }] }""", _dir, _ =>
            null
        );

    /// <summary>
    /// A config whose <c>alpha</c> and <c>beta</c> services and <c>server()</c> app log to <c>events.log</c>, as upstream's
    /// <c>loggingConfig</c> does. The app runs <c>serve-events</c> on <paramref name="port"/> and needs <c>alpha</c>.
    /// <paramref name="failing"/> names a service that throws as it starts, or <c>env</c> for an env function that throws.
    /// </summary>
    private E2EConfig LoggingConfig(int port, string? failing = null)
    {
        var alpha = Define.DefineService(_ => Logged("alpha", failing));
        var beta = Define.DefineService(_ => Logged("beta", failing));
        var app = Define.Server(
            new ServerOptions
            {
                Executable = AppProgram.Executable,
                Args = ["serve-events", port.ToString(System.Globalization.CultureInfo.InvariantCulture), Log],
                Port = port,
                Needs = new Dictionary<string, Service> { ["alpha"] = alpha, ["beta"] = beta },
                ShutdownTimeout = TimeSpan.FromSeconds(2),
                InheritEnv = ["DOTNET_ROOT"],
                EnvFunction = (context, _) =>
                {
                    File.AppendAllText(Log, "env\n");
                    if (failing == "env")
                    {
                        throw new InvalidOperationException("env is down");
                    }

                    return Task.FromResult<IReadOnlyDictionary<string, string?>>(
                        new Dictionary<string, string?>
                        {
                            ["PORT"] = context.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                            ["ALPHA_URL"] = context.Services.Get<Alpha>("alpha").Url,
                        }
                    );
                },
            }
        );
        return Config("""{ "service": "app" }""")
            .WithService("alpha", alpha)
            .WithService("beta", beta)
            .WithService("app", app);
    }

    private async IAsyncEnumerable<object> Logged(string name, string? failing)
    {
        File.AppendAllText(Log, $"start {name}\n");
        await Task.Yield();
        if (name == failing)
        {
            throw new InvalidOperationException($"{name} is down");
        }

        yield return new Alpha($"http://{name}.test", what =>
        {
            File.AppendAllText(Log, $"{name} record {what}\n");
            return what.Length;
        });
        File.AppendAllText(Log, $"stop {name}\n");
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

    private static async IAsyncEnumerable<object> StopThrows(List<string> stops)
    {
        await Task.Yield();
        yield return new object();
        stops.Add("stop inbox");
        throw new InvalidOperationException("could not flush the inbox");
    }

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

    private sealed record Alpha(string Url, Func<string, int> Record);
}
