// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using E2E.Tests.AgentAct;

namespace E2E.Tests.RunErrorSecrets;

/// <summary>
/// Upstream's <c>describe('a run-level error')</c> in <c>run-error-secrets.test.ts</c>: a run-level error is redacted with the
/// config's static secrets even when no session ever learned them. The factory row runs through
/// <see cref="Runner.RunDiscoveredAsync"/>; the beforeAll row through a suite hook of an in-memory run. The port has no
/// collector, so its collection row stands in with the nearest pre-session failure, fixture planning, as a Partial_ test.
/// </summary>
public sealed class ARunLevelErrorTests
{
    private const string Secret = "run-error-secret-Qx7W2p";

    [Fact]
    public async Task Redacts_the_config_secrets_from_an_agent_tool_factory_failure()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-run-error-secrets-").FullName;
        var config = E2EConfig
            .Parse(
                $$"""{ "targets": [{ "name": "fake", "app": { "url": "http://127.0.0.1:9/" } }], "secrets": { "probe": "{{Secret}}" } }""",
                dir,
                _ => null
            )
            .WithToolFactories(
                new Dictionary<string, AgentToolFactory>
                {
                    ["lookup"] = _ => throw new InvalidOperationException($"the app echoed {Secret}"),
                }
            );
        var passes = new DiscoveredTest("E2E.Tests.RunErrorSecrets.a", "E2E.Tests.RunErrorSecrets", "a", "passes", []);

        var outcome = await Runner.RunDiscoveredAsync(config, [passes], _ => Task.CompletedTask);

        var messages = string.Join('\n', outcome.Report.Run.Errors.Select(error => error.Message));
        Assert.Contains("<secret:probe>", messages, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, JsonSerializer.Serialize(outcome.Report), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Redacts_the_config_secrets_from_a_beforeAll_failure()
    {
        var outcome = await RunWithHook(
            SecretHook(_ => throw new InvalidOperationException($"the app echoed {Secret}"))
        );
        Assert.Contains(
            "<secret:probe>",
            string.Join('\n', outcome.Report.Run.Errors.Select(error => error.Message)),
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(Secret, JsonSerializer.Serialize(outcome.Report), StringComparison.Ordinal);
    }

    // Upstream's collection failure is a test file that throws while it is collected; the port has no collector (a test
    // framework discovers compiled tests), so the nearest failure before any session — naming a fixture the target does
    // not have, refused while the scope's fixtures are planned — stands in for it.
    [Fact]
    public async Task Partial_Redacts_the_config_secrets_from_a_collection_failure()
    {
        var outcome = await RunWithHook(SecretHook(null));
        var messages = string.Join('\n', outcome.Report.Run.Errors.Select(error => error.Message));
        Assert.Contains("<secret:probe>", messages, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, JsonSerializer.Serialize(outcome.Report), StringComparison.Ordinal);
    }

    private static SuiteHook SecretHook(TestBody? fn) =>
        new()
        {
            Kind = "beforeAll",
            Names = fn is null ? [Secret] : [],
            Fixtures = [],
            Fn = fn ?? (_ => Task.CompletedTask),
        };

    private static async Task<RunOutcome> RunWithHook(SuiteHook hook)
    {
        var project = RunProject.CreateProject();
        var scope = new InMemoryScope([hook], []);
        try
        {
            return await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(new DocumentEngine(CounterPage.World())),
                    Tests = [new InMemoryTest("never runs", _ => Task.CompletedTask) { Scopes = [scope] }],
                    Config = $$"""{ "secrets": { "probe": "{{Secret}}" } }""",
                }
            );
        }
        finally
        {
            project.Cleanup();
        }
    }
}
