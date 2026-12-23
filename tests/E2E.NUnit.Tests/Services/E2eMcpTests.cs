// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Cli.Mcp;
using E2E.Cli.Session;
using E2E.NUnit.Tests.McpTestRun;

namespace E2E.NUnit.Tests.Services;

/// <summary>
/// The <c>it</c> of <c>describe('e2e mcp')</c> in <c>services.test.ts</c> that runs a test through <c>open_session {test}</c>; the other <c>it</c>s
/// are <c>E2E.Cli.Tests.Services.E2eMcpTests</c> (xunit, which cannot run an NUnit test).
/// </summary>
public sealed class E2eMcpTests
{
    [Test]
    [NonParallelizable]
    public async Task Hands_the_services_to_an_env_function_and_to_a_test_that_open_session_runs()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-services-test-").FullName;
        var log = Path.Combine(dir, "events.log");
        var port = FreePort();
        using var sessions = Host(dir, port, log);
        try
        {
            var opened = await sessions.OpenAsync(
                new E2E.Cli.Session.OpenSessionOptions
                {
                    Test = typeof(ServicesFixture).FullName + "." + nameof(ServicesFixture.Reads_a_service),
                }
            );

            Assert.That(opened.Text, Does.StartWith("Test \"").And.Contain("ended without failing"));

            await sessions.CloseAllAsync("done");

            Assert.That(
                File.ReadAllLines(log),
                Is.EqualTo(
                    new[]
                    {
                        "start alpha",
                        "start beta",
                        "env",
                        $"app start {port} http://alpha.test",
                        "alpha record from the test",
                        "app stop",
                        "stop beta",
                        "stop alpha",
                    }
                )
            );
        }
        finally
        {
            await sessions.CloseAllAsync("done");
            Directory.Delete(dir, recursive: true);
        }
    }

    private static int FreePort()
    {
        var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            return ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        }
        finally
        {
            listener.Stop();
        }
    }

    private static SessionHost Host(string dir, int port, string log)
    {
        ServicesFixture.Log = log;
        var executable = Path.Combine(
            AppContext.BaseDirectory,
            "E2E.Tests.App" + (OperatingSystem.IsWindows() ? ".exe" : "")
        );
        var alpha = ServicesFixture.Logged("alpha");
        var app = Define.Server(
            new ServerOptions
            {
                Executable = executable,
                Args = ["serve-events", port.ToString(System.Globalization.CultureInfo.InvariantCulture), log],
                Port = port,
                Needs = new Dictionary<string, Service> { ["alpha"] = alpha },
                ShutdownTimeout = TimeSpan.FromSeconds(2),
                InheritEnv = ["DOTNET_ROOT"],
                EnvFunction = (context, _) =>
                {
                    File.AppendAllText(log, "env\n");
                    return Task.FromResult<IReadOnlyDictionary<string, string?>>(
                        new Dictionary<string, string?>
                        {
                            ["PORT"] = context.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                            ["ALPHA_URL"] = context
                                .Services.Get<Tuple<string, Func<string, Task<string>>>>("alpha")
                                .Item1,
                        }
                    );
                },
            }
        );
        var config = E2EConfig
            .Parse(
                $$"""
                { "testAssembly": {{JsonSerializer.Serialize(typeof(E2eMcpTests).Assembly.Location)}},
                  "targets": [{ "name": "kiosk", "platform": "web", "app": { "service": "app" } }] }
                """,
                dir,
                _ => null
            )
            .WithService("alpha", alpha)
            .WithService("beta", ServicesFixture.Logged("beta"))
            .WithService("app", app);
        return new SessionHost(
            new SessionHostOptions
            {
                LocateConfig = _ => Path.Combine(dir, "e2e.config.json"),
                LoadConfig = _ => Task.FromResult(config),
                Log = (_, _) => { },
            }
        );
    }
}

/// <summary>The test <see cref="E2eMcpTests"/> has <c>open_session</c> run: upstream's <c>tests/reads.e2e.ts</c>.</summary>
[Explicit("Run by E2eMcpTests")]
public sealed class ServicesFixture : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" } }""",
        AppContext.BaseDirectory,
        _ => null
    );

    internal static string Log { get; set; } = "";

    protected override E2EConfig Config => FixtureConfig;

    // A BCL type: the test assembly loads in a context of its own, so a type declared here is not the host's.
    internal static Service Logged(string name) => Define.DefineService(_ => Run(name));

    private static async IAsyncEnumerable<Tuple<string, Func<string, Task<string>>>> Run(string name)
    {
        File.AppendAllText(Log, "start " + name + "\n");
        await Task.Yield();
        yield return Tuple.Create<string, Func<string, Task<string>>>("http://" + name + ".test", what =>
        {
            File.AppendAllText(Log, name + " record " + what + "\n");
            return Task.FromResult(13.ToString(System.Globalization.CultureInfo.InvariantCulture));
        });
        File.AppendAllText(Log, "stop " + name + "\n");
    }

    [Test]
    public async Task Reads_a_service()
    {
        var alpha = Context.Services.Get<Tuple<string, Func<string, Task<string>>>>("alpha");
        if (alpha.Item1 != "http://alpha.test")
        {
            throw new InvalidOperationException("alpha.url is " + alpha.Item1);
        }

        await alpha.Item2("from the test");
    }
}
