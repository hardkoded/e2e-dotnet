// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;

namespace E2E.Tests.RunErrorSecrets;

/// <summary>
/// Upstream's <c>describe('a run-level error')</c> in <c>run-error-secrets.test.ts</c>: a run-level error is redacted with the
/// config's static secrets even when no session ever learned them. The port runs the factory-failure row through
/// <see cref="Runner.RunDiscoveredAsync"/>, whose run errors are the report's <c>run.errors</c>; the collection-failure and
/// beforeAll rows have no counterpart here (the port has no collection and its hooks run in sessions).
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
}
