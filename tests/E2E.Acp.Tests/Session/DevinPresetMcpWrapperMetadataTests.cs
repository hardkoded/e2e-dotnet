// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Acp.Tests.Session;

/// <summary>Ports <c>describe('Devin preset MCP wrapper metadata')</c> of tester-army/e2e <c>packages/acp/tests/session.test.ts</c> (3d247e8).</summary>
public sealed class DevinPresetMcpWrapperMetadataTests : SessionTestBase
{
    private static AgentLaunch Devin() => NativePresets.DevinLaunch(new NativeAcpOptions());

    [Fact]
    public async Task Accepts_discovery_and_tool_calls_on_the_step_server()
    {
        var turn = await TurnAsync(
            [
                Move(("ran", "list servers"), ("meta", Meta("mcp_list_servers", new Dictionary<string, object?>()))),
                Move(
                    ("ran", "list tools"),
                    ("rawInput", Scope),
                    ("meta", new Dictionary<string, object?> { ["cognition.ai/inferenceToolName"] = "mcp_list_tools" }),
                    ("updateMeta", new Dictionary<string, object?> { ["cognition.ai/mcpResultMeta"] = new { } })
                ),
                Move(
                    ("ran", "read resource"),
                    (
                        "meta",
                        Meta(
                            "mcp_read_resource",
                            new Dictionary<string, object?>(Scope) { ["resource_uri"] = "mcp://status" }
                        )
                    )
                ),
                Move(
                    ("own", "approve observation"),
                    ("kind", "execute"),
                    ("requestMeta", Meta("mcp_call_tool", Observation)),
                    ("status", "completed")
                ),
                Move(
                    ("own", "approve a direct MCP tool"),
                    (
                        "meta",
                        new Dictionary<string, object?>(Meta("mcp__{server}__observe"))
                        {
                            ["cognition.ai/inferenceToolName"] = "mcp__{server}__observe",
                        }
                    ),
                    ("rawInput", new { }),
                    ("status", "completed")
                ),
                Move(
                    ("ran", "observe"),
                    ("kind", "execute"),
                    ("rawInput", Observation),
                    ("meta", Meta("mcp_call_tool"))
                ),
                Move(("call", "observe")),
            ],
            launch: Devin()
        );

        Assert.Contains(("approve observation", "yes"), Permissions(turn));
        Assert.Contains(("approve a direct MCP tool", "yes"), Permissions(turn));
        Assert.Contains(turn.Log, entry =>
            entry["call"]?.GetValue<string>() == "observe"
            && entry["result"]!["content"]![0]!["text"]!.GetValue<string>() == "Current screen"
        );
        Assert.Empty(turn.Report.Ran);
        Assert.Empty(turn.Report.Rejected);
        Assert.Empty(turn.OwnTool);
    }

    [Fact]
    public async Task Flags_unapproved_built_ins_text_claims_and_discovery_or_calls_with_the_wrong_scope()
    {
        string[] rejected =
        [
            "another server",
            "unknown tool",
            "list with an argument",
            "list without a server",
            "list another server",
            "read another server",
            "conflicting metadata",
            "conflicting names",
            "read",
            "grep",
            "exec",
            "edit",
            "unmarked call with the step server in raw input",
            "text input",
        ];
        var other = new Dictionary<string, object?> { ["server_name"] = "other" };
        var moves = new List<object>
        {
            Move(
                ("ran", "another server"),
                (
                    "meta",
                    Meta("mcp_call_tool", new Dictionary<string, object?>(Observation) { ["server_name"] = "other" })
                )
            ),
            Move(
                ("ran", "unknown tool"),
                (
                    "meta",
                    Meta("mcp_call_tool", new Dictionary<string, object?>(Observation) { ["tool_name"] = "unknown" })
                )
            ),
            Move(("ran", "list with an argument"), ("meta", Meta("mcp_list_servers", other))),
            Move(("ran", "list without a server"), ("meta", Meta("mcp_list_tools"))),
            Move(("ran", "list another server"), ("meta", Meta("mcp_list_tools", other))),
            Move(
                ("ran", "read another server"),
                (
                    "meta",
                    Meta(
                        "mcp_read_resource",
                        new Dictionary<string, object?>(other) { ["resource_uri"] = "mcp://status" }
                    )
                )
            ),
            Move(
                ("ran", "conflicting metadata"),
                ("rawInput", Observation),
                (
                    "meta",
                    Meta("mcp_call_tool", new Dictionary<string, object?>(Observation) { ["server_name"] = "other" })
                )
            ),
            Move(
                ("ran", "conflicting names"),
                ("rawInput", Observation),
                (
                    "meta",
                    new Dictionary<string, object?>(Meta("mcp_call_tool"))
                    {
                        ["cognition.ai/inferenceToolName"] = "exec",
                    }
                )
            ),
            Move(("ran", "read"), ("kind", "read"), ("rawInput", Observation), ("meta", Meta("read"))),
            Move(("ran", "grep"), ("kind", "search"), ("meta", Meta("grep"))),
            Move(("ran", "exec"), ("kind", "execute"), ("meta", Meta("exec")), ("status", "failed")),
            Move(("ran", "edit"), ("kind", "edit"), ("meta", Meta("edit"))),
            Move(("ran", "unmarked call with the step server in raw input"), ("rawInput", Observation)),
            Move(
                ("ran", "text input"),
                ("rawInput", System.Text.Json.JsonSerializer.Serialize(Observation)),
                ("meta", Meta("mcp_call_tool"))
            ),
        };

        var turn = await TurnAsync(moves, launch: Devin());

        Assert.Equal(rejected, turn.Report.Ran);
        Assert.Equal(rejected, turn.OwnTool);
    }

    [Fact]
    public async Task Rejects_permission_for_another_server_and_accepts_the_following_failed_update()
    {
        var turn = await TurnAsync(
            [
                Move(
                    ("own", "list another server"),
                    ("kind", "read"),
                    ("meta", Meta("mcp_list_tools")),
                    (
                        "requestMeta",
                        Meta("mcp_list_tools", new Dictionary<string, object?> { ["server_name"] = "other" })
                    ),
                    ("status", "failed")
                ),
            ],
            launch: Devin()
        );

        Assert.Contains(("list another server", "no"), Permissions(turn));
        Assert.Equal(["list another server"], turn.Report.Rejected);
        Assert.Empty(turn.Report.Ran);
        Assert.Empty(turn.OwnTool);
    }

    [Fact]
    public async Task Rejects_conflicting_or_unrecognized_MCP_wrapper_markers()
    {
        string[] rejected = ["wrong wrapper", "missing name", "different namespace"];
        var turn = await TurnAsync(
            [
                Move(("ran", "wrong wrapper"), ("kind", "other"), ("rawInput", Observation), ("meta", Meta("exec"))),
                Move(
                    ("ran", "missing name"),
                    ("kind", "other"),
                    ("rawInput", Observation),
                    ("meta", new Dictionary<string, object?> { ["cognition.ai/toolArgs"] = Observation })
                ),
                Move(
                    ("ran", "different namespace"),
                    (
                        "meta",
                        new Dictionary<string, object?>
                        {
                            ["foreign.ai/toolName"] = "mcp_list_tools",
                            ["foreign.ai/toolArgs"] = Scope,
                        }
                    )
                ),
            ],
            launch: Devin()
        );

        Assert.Equal(rejected, turn.Report.Ran);
    }

    [Fact]
    public async Task Keeps_judgment_sessions_tool_less()
    {
        var turn = await TurnAsync(
            [Move(("ran", "list servers"), ("meta", Meta("mcp_list_servers", new Dictionary<string, object?>())))],
            served: [],
            launch: Devin()
        );

        Assert.Equal(["list servers"], turn.Report.Ran);
    }
}
