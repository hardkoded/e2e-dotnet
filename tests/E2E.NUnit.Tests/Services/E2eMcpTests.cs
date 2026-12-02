// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Cli.Mcp;
using E2E.NUnit.Tests.McpTestRun;

namespace E2E.NUnit.Tests.Services;

/// <summary>
/// The <c>it</c> of <c>describe('e2e mcp')</c> in <c>services.test.ts</c> that runs a test through <c>open_session {test}</c>; the other <c>it</c>s
/// are <c>E2E.Cli.Tests.Services.E2eMcpTests</c> (xunit, which cannot run an NUnit test). The test is <c>Partial_</c>: it checks the services
/// the host starts once, hands to the test, and stops at <c>CloseAllAsync</c>, but not the app command lines (<c>env</c>, <c>app start</c>,
/// <c>app stop</c>): the test's fixture reads its own app from its own config, so the host does not start the target's app for it (follow-up #2648).
/// </summary>
public sealed class E2eMcpTests
{
    [Test]
    [NonParallelizable]
    public async Task Partial_Hands_the_services_to_an_env_function_and_to_a_test_that_open_session_runs()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-services-test-").FullName;
        ServicesFixture.Log = Path.Combine(dir, "events.log");
        using var sessions = Host(dir);
        try
        {
            var opened = await sessions.OpenAsync(
                new E2E.Cli.Mcp.OpenSessionOptions { Test = typeof(ServicesFixture).FullName + "." + nameof(ServicesFixture.Reads_a_service) }
            );

            Assert.That(opened, Does.StartWith("Test \"").And.Contain("ended without failing"));

            await sessions.CloseAllAsync("done");

            Assert.That(
                File.ReadAllLines(ServicesFixture.Log),
                Is.EqualTo(
                    new[]
                    {
                        "start alpha",
                        "start beta",
                        "alpha record from the test",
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

    private static SessionHost Host(string dir)
    {
        var config = E2EConfig
            .Parse(
                """{ "testAssembly": """
                    + JsonSerializer.Serialize(typeof(E2eMcpTests).Assembly.Location)
                    + """, "targets": [{ "name": "web", "platform": "web", "app": { "url": """
                    + JsonSerializer.Serialize(E2E.Playground.Testbed.Url)
                    + """ } }] }""",
                dir,
                _ => null
            )
            .WithService("alpha", ServicesFixture.Logged("alpha"))
            .WithService("beta", ServicesFixture.Logged("beta"));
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

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    // A BCL type: the test assembly loads in a context of its own, so a type declared here is not the host's.
    internal static Service Logged(string name) => Define.DefineService(_ => Run(name));

    private static async IAsyncEnumerable<Func<string, Task<string>>> Run(string name)
    {
        File.AppendAllText(Log, "start " + name + "\n");
        await Task.Yield();
        yield return what =>
        {
            File.AppendAllText(Log, name + " record " + what + "\n");
            return Task.FromResult("http://" + name + ".test");
        };
        File.AppendAllText(Log, "stop " + name + "\n");
    }

    [Test]
    public async Task Reads_a_service()
    {
        var alpha = Context.Services.Get<Func<string, Task<string>>>("alpha");
        var url = await alpha("from the test");
        if (url != "http://alpha.test")
        {
            throw new InvalidOperationException("alpha.url is " + url);
        }
    }
}
