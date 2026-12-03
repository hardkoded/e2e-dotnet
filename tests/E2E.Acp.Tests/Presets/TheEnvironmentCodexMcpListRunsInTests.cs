// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Acp.Tests.Executor;

namespace E2E.Acp.Tests.Presets;

/// <summary>Ports <c>describe('the environment `codex mcp list` runs in')</c> of tester-army/e2e <c>packages/acp/tests/presets.test.ts</c>.</summary>
[Collection(WorkingDirectoryCollection.Name)]
public sealed class TheEnvironmentCodexMcpListRunsInTests : PresetsTestBase
{
    [Fact]
    public async Task Gets_the_configs_variables_and_the_runners_without_NODE_DEBUG()
    {
        var directory = Project("@agentclientprotocol/codex-acp");
        var log = Path.Combine(directory, "agent.jsonl");
        // Lists a server per variable it was given, so the session's config shows what it ran with.
        var codexBin = CodexStub(
            directory,
            "printf '[{\"name\":\"playwright\"}'\n"
                + "[ -n \"$E2E_PROBE_CONFIG\" ] && printf ',{\"name\":\"executor\"}'\n"
                + "[ -n \"$E2E_PROBE_RUNNER\" ] && printf ',{\"name\":\"other\"}'\n"
                + "[ -n \"$NODE_DEBUG\" ] && printf ',{\"name\":\"debug\"}'\n"
                + "echo ']'",
            "set out=[{\"name\":\"playwright\"}\r\n"
                + "if defined E2E_PROBE_CONFIG set out=%out%,{\"name\":\"executor\"}\r\n"
                + "if defined E2E_PROBE_RUNNER set out=%out%,{\"name\":\"other\"}\r\n"
                + "if defined NODE_DEBUG set out=%out%,{\"name\":\"debug\"}\r\n"
                + "echo %out%]"
        );
        Stub("E2E_PROBE_RUNNER", "1");
        Stub("NODE_DEBUG", "child_process");
        var variables = Script(log);
        variables["CODEX_PATH"] = codexBin;
        variables["E2E_PROBE_CONFIG"] = "1";
        var executor = InProject(directory, () => AcpExecutor.Codex(new AcpAgentOptions { Env = variables }));

        var entries = await RunStepAsync(executor, new ScriptedAgent(executor, log));

        var config = JsonNode.Parse(
            entries.First(entry => entry.ContainsKey("codexConfig"))["codexConfig"]!.GetValue<string>()
        )!;
        Assert.Equal(
            ["executor", "other", "playwright"],
            config["mcp_servers"]!.AsObject().Select(server => server.Key).Order(StringComparer.Ordinal)
        );
    }
}
