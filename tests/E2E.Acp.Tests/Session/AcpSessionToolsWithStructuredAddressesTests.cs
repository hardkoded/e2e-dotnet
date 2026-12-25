// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Acp.Tests.Session;

/// <summary>Ports <c>describe('ACP session tools with structured addresses')</c> of e2e-inc/e2e <c>packages/acp/tests/session.test.ts</c> (3d247e8).</summary>
public sealed class AcpSessionToolsWithStructuredAddressesTests : SessionTestBase
{
    private static Dictionary<string, object?> Address(params (string Field, object? Value)[] fields) => Move(fields);

    [Fact]
    public async Task Allows_an_offered_MCP_tool_that_is_reported_in_progress_before_its_permission_request()
    {
        var turn = await TurnAsync([
            Move(
                ("own", "Observe the screen"),
                ("kind", "other"),
                ("rawInput", Address(("server", "{server}"), ("tool", "observe"))),
                ("startsBeforePermission", true),
                ("status", "completed")
            ),
            Move(("call", "observe")),
        ]);

        Assert.Matches("^[a-zA-Z0-9-]+$", turn.Server);
        Assert.Equal(
            "{}",
            Assert.Single(turn.Log, entry => entry.ContainsKey("session"))["session"]!["toolMeta"]!.ToJsonString()
        );
        Assert.Contains(("Observe the screen", "yes"), Permissions(turn));
        Assert.Contains(turn.Log, entry =>
            entry["call"]?.GetValue<string>() == "observe"
            && entry["result"]!["content"]![0]!["text"]!.GetValue<string>() == "Current screen"
        );
        Assert.Empty(turn.Report.Ran);
        Assert.Empty(turn.Report.Rejected);
        Assert.Empty(turn.OwnTool);
    }

    [Fact]
    public async Task Denies_unknown_foreign_conflicting_title_only_and_built_in_tools()
    {
        var turn = await TurnAsync([
            Move(
                ("own", "Unknown tool"),
                ("kind", "other"),
                ("rawInput", Address(("server", "{server}"), ("tool", "unknown"))),
                ("status", "failed")
            ),
            Move(
                ("own", "Foreign server"),
                ("kind", "other"),
                ("rawInput", Address(("server", "foreign"), ("tool", "observe"))),
                ("status", "failed")
            ),
            Move(
                ("own", "Name without address"),
                ("name", "mcp_{server}_observe"),
                ("kind", "other"),
                ("rawInput", Address(("toolSummary", "Read"))),
                ("status", "failed")
            ),
            Move(
                ("own", "Conflicting server aliases"),
                ("kind", "execute"),
                ("rawInput", Address(("server", "{server}"), ("serverName", "foreign"), ("tool", "observe"))),
                ("meta", Address(("is_mcp_tool_call", true))),
                ("status", "failed")
            ),
            Move(
                ("own", "Conflicting tool aliases"),
                ("kind", "other"),
                ("rawInput", Address(("server", "{server}"), ("tool", "observe"), ("toolName", "unknown"))),
                ("status", "failed")
            ),
            Move(
                ("own", "Mixed foreign input"),
                ("name", "mcp_{server}_observe"),
                ("kind", "other"),
                ("rawInput", Address(("server", "foreign"), ("tool", "observe"), ("toolSummary", "Read"))),
                ("status", "failed")
            ),
            Move(("own", "Run mcp_{server}_observe"), ("kind", "other"), ("status", "failed")),
            Move(
                ("own", "Built-in read"),
                ("kind", "read"),
                ("rawInput", Address(("server", "{server}"), ("tool", "observe"))),
                ("status", "failed")
            ),
        ]);

        string[] rejected =
        [
            "Unknown tool",
            "Foreign server",
            "Name without address",
            "Conflicting server aliases",
            "Conflicting tool aliases",
            "Mixed foreign input",
            $"Run mcp_{turn.Server}_observe",
            "Built-in read",
        ];
        Assert.Equal(rejected.Select(title => (title, "no")), Permissions(turn));
        Assert.Equal(rejected, turn.Report.Rejected);
        Assert.Empty(turn.Report.Ran);
        Assert.Empty(turn.OwnTool);
    }
}
