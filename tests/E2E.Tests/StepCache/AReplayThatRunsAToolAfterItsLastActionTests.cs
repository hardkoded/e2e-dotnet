// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;
using static E2E.Tests.StepCache.StepCacheHarness;

namespace E2E.Tests.StepCache;

/// <summary>Upstream's <c>describe('a replay that runs a tool after its last action')</c> of <c>step-cache.test.ts</c>.</summary>
public sealed class AReplayThatRunsAToolAfterItsLastActionTests
{
    private static RecordedAction Call() =>
        new()
        {
            Kind = "callTool",
            Summary = "tool read_code",
            Tool = "read_code",
            Input = new JsonObject(),
            OutputDigest = global::E2E.Internal.Ids.CanonicalDigest(new JsonObject { ["ok"] = true }),
        };

    public static TheoryData<string, RecordedAction> Lasts =>
        new()
        {
            {
                "a navigate",
                new RecordedAction
                {
                    Kind = "navigate",
                    Summary = "navigate to \"/done\"",
                    Url = "/done",
                }
            },
            {
                "a tap",
                new RecordedAction
                {
                    Kind = "tap",
                    Summary = "tap button \"Go\"",
                    Role = "button",
                    Name = "Go",
                }
            },
        };

    [Theory]
    [MemberData(nameof(Lasts))]
    public async Task Finishes_the_step_with_no_model_call_when_a_navigate_or_a_tap_reached_the_end_screen_before_a_final_tool_call(
        string label,
        RecordedAction last
    )
    {
        Assert.True(label.Length > 0);
        var done = Node("done", "status", "Status", "Done");
        var go = Node("go", "button", "Go");
        var context = EntryContext(
            startPath: "/start",
            endPath: "/done",
            verify:
            [
                new ReplayCheck
                {
                    Role = "status",
                    Name = "Status",
                    Check = "exact",
                    Expected = "Done",
                },
            ],
            actions: [last, Call()]
        );
        var at = "/start";
        var host = MakeHost([]);
        host.Capture = _ => new Observation { Route = at, Roots = at == "/done" ? [done] : [go] };
        host.OnNavigate = _ => at = "/done";
        host.OnTap = () => at = "/done";
        host.CallTool = _ =>
            Task.FromResult(new ReplayToolResult(ReplayToolStatus.Ok, new JsonObject { ["ok"] = true }));
        var session = MakeSession(context, host);

        var verdict = await session.BeginAsync();

        Assert.Equal("self-finalized", session.CacheInfo?.Mode);
        Assert.Equal(2, session.CacheInfo?.ReplayedActions);
        Assert.Equal(StepVerdictStatus.Passed, verdict?.Status);
    }
}
