// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Acp.Tests.Executor;
using static E2E.Acp.Tests.Executor.AcpHarness;

namespace E2E.Acp.Tests.Presets;

/// <summary>Ports <c>describe('the environment an agent starts with')</c> of tester-army/e2e <c>packages/acp/tests/presets.test.ts</c>.</summary>
[Collection(WorkingDirectoryCollection.Name)]
public sealed class TheEnvironmentAnAgentStartsWithTests : PresetsTestBase
{
    /// <summary>What the agent of one step logged at startup, <paramref name="env"/> its config's variables.</summary>
    private async Task<JsonObject> StartupAsync(Dictionary<string, string>? env = null)
    {
        var directory = Project();
        var agent = Scripted(directory, new[] { Pass }, env: env);
        var entries = await RunStepAsync(agent.Executor, agent);
        var first = entries.FirstOrDefault(entry => entry.ContainsKey("nodeDebug"));
        Assert.NotNull(first);
        return first;
    }

    [Fact]
    public async Task Starts_the_agent_without_NODE_DEBUG_which_would_make_Node_print_every_environment_the_agent_hands_its_children()
    {
        Stub("NODE_DEBUG", "child_process");

        Assert.Equal("unset", (await StartupAsync())["nodeDebug"]!.GetValue<string>());
    }

    [Fact]
    public async Task Drops_NODE_DEBUG_from_the_config_too_and_keeps_the_other_variables()
    {
        Stub("NODE_DEBUG", null);

        var entry = await StartupAsync(new() { ["NODE_DEBUG"] = "net,child_process", ["E2E_PROBE_KEPT"] = "kept" });

        Assert.Equal("unset", entry["nodeDebug"]!.GetValue<string>());
        Assert.Contains("E2E_PROBE_KEPT", entry["env"]!.AsArray().Select(name => name!.GetValue<string>()));
    }

    [Fact]
    public async Task Starts_the_agent_as_before_without_NODE_DEBUG_anywhere()
    {
        Stub("NODE_DEBUG", null);

        Assert.Equal("unset", (await StartupAsync())["nodeDebug"]!.GetValue<string>());
    }
}
