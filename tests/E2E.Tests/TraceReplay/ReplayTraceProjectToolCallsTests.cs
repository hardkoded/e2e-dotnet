// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Cache;
using E2E.Internal;
using static E2E.Tests.TraceReplay.TestHost;

namespace E2E.Tests.TraceReplay;

/// <summary>
/// <c>describe('project tool calls')</c> of <c>describe('replayTrace')</c> in <c>trace-replay.test.ts</c>, against <c>Replay.ReplayTrace</c> and a <see cref="TestHost"/>.
/// </summary>
public sealed class ReplayTraceProjectToolCallsTests
{
    private static RecordedAction RecordedCall(string tool, JsonNode recorded) =>
        new()
        {
            Kind = "callTool",
            Summary = "tool " + tool,
            Tool = tool,
            Input = new JsonObject(),
            OutputDigest = global::E2E.Internal.Ids.CanonicalDigest(recorded),
        };

    private static JsonNode Ok(string key, bool value) => new JsonObject { [key] = value };

    [Fact]
    public async Task Finds_the_next_actions_target_on_the_screen_as_it_is_after_a_tool_ran()
    {
        var host = MakeHost([]);
        host.CallTool = _ => Task.FromResult(new ReplayToolResult(ReplayToolStatus.Ok, Ok("ok", true)));

        var outcome = await Replay.ReplayTrace(
            host,
            [RecordedCall("read_inbox", Ok("ok", true)), TapUpgrade],
            new ReplayOptions { Initial = Prepare(Screen([Upgrade]), Redactor.None) }
        );

        Assert.False(outcome.Completed);
        Assert.Equal(1, outcome.Executed);
        Assert.Equal(ReplayHandOffReason.TargetNotFound, outcome.StopReason);
    }

    [Fact]
    public async Task Hands_the_step_back_without_running_a_tool_when_the_screen_before_it_cannot_be_read()
    {
        var failing = MakeHost();
        failing.OnSettle = _ => throw new InvalidOperationException("no surface");
        failing.CallTool = _ => Task.FromResult(new ReplayToolResult(ReplayToolStatus.Ok, Ok("ok", true)));

        var failed = await Replay.ReplayTrace(failing, [TapUpgrade, RecordedCall("read_inbox", Ok("ok", true))]);

        Assert.Equal(1, failed.Executed);
        Assert.Equal(ReplayHandOffReason.ActionFailed, failed.StopReason);
        var calls = new List<string>();
        var losing = MakeHost();
        losing.OnSettle = _ =>
        {
            losing.TraceEligible = false;
            return Task.CompletedTask;
        };
        losing.CallTool = _ =>
        {
            calls.Add("read_inbox");
            return Task.FromResult(new ReplayToolResult(ReplayToolStatus.Ok, Ok("ok", true)));
        };

        var lost = await Replay.ReplayTrace(losing, [TapUpgrade, RecordedCall("read_inbox", Ok("ok", true))]);

        Assert.Equal(1, lost.Executed);
        Assert.Equal(ReplayHandOffReason.ActionFailed, lost.StopReason);
        Assert.Empty(calls);
    }

    [Fact]
    public async Task Runs_a_tool_only_once_the_screen_the_action_before_it_changed_has_settled()
    {
        TestHost? made = null;
        var looksAtTap = 0;
        // The mail the tap sends lands only once the screen is looked at again.
        var host = made = MakeHost(onAction: (name, _) => looksAtTap = name == "tap" ? made!.Looks.Count : looksAtTap);
        host.CallTool = _ =>
            Task.FromResult(new ReplayToolResult(ReplayToolStatus.Ok, Ok("mailed", host.Looks.Count > looksAtTap)));

        var outcome = await Replay.ReplayTrace(host, [TapUpgrade, RecordedCall("read_inbox", Ok("mailed", true))]);

        Assert.True(outcome.Completed);
        Assert.Equal(2, outcome.Executed);
    }
}
