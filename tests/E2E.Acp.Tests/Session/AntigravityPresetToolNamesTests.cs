// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Acp.Tests.Session;

/// <summary>Ports <c>describe('Antigravity preset tool names')</c> of e2e-inc/e2e <c>packages/acp/tests/session.test.ts</c> (3d247e8).</summary>
public sealed class AntigravityPresetToolNamesTests : SessionTestBase
{
    [Theory]
    [InlineData("http")]
    [InlineData("stdio")]
    public async Task Advertises_eager_step_tools_and_keeps_permission_checks_over(string transport)
    {
        var turn = await TurnAsync(
            [
                Move(
                    ("own", "Observe"),
                    ("kind", "other"),
                    ("name", "mcp_{server}_observe"),
                    ("rawInput", Move(("toolSummary", "Read the screen"))),
                    ("startsBeforePermission", true),
                    ("status", "completed")
                ),
                Move(
                    ("own", "Different server"),
                    ("kind", "other"),
                    ("name", "mcp_foreign_observe"),
                    ("status", "failed")
                ),
                Move(
                    ("own", "Unknown tool"),
                    ("kind", "other"),
                    ("name", "mcp_{server}_unknown"),
                    ("status", "failed")
                ),
                Move(
                    ("own", "Contradicting address"),
                    ("kind", "other"),
                    ("name", "mcp_{server}_observe"),
                    ("rawInput", Move(("server", "foreign"), ("tool", "observe"), ("toolSummary", "Read"))),
                    ("status", "failed")
                ),
                Move(
                    ("own", "Conflicting aliases"),
                    ("kind", "other"),
                    ("name", "mcp_{server}_observe"),
                    ("rawInput", Move(("server", "{server}"), ("serverName", "foreign"), ("tool", "observe"))),
                    ("status", "failed")
                ),
                Move(
                    ("own", "Built-in read"),
                    ("kind", "read"),
                    ("name", "mcp_{server}_observe"),
                    ("status", "failed")
                ),
            ],
            launch: NativePresets.AntigravityLaunch(
                transport == "stdio"
                    ? new NativeAcpOptions { Env = new Dictionary<string, string> { ["ACP_STDIO_ONLY"] = "1" } }
                    : new NativeAcpOptions()
            )
        );

        var session = Assert.Single(turn.Log, entry => entry.ContainsKey("session"))["session"]!;
        Assert.Equal("""{"observe":{"antigravity/alwaysLoad":true}}""", session["toolMeta"]!.ToJsonString());

        Assert.Contains(("Observe", "yes"), Permissions(turn));
        Assert.Equal(
            ["Different server", "Unknown tool", "Contradicting address", "Conflicting aliases", "Built-in read"],
            turn.Report.Rejected
        );
        Assert.Empty(turn.OwnTool);
    }
}
