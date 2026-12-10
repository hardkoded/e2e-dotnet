// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Tests.StepCache.StepCacheHarness;

namespace E2E.Tests.StepCache;

/// <summary>Upstream's <c>describe('a replay whose first action may have committed')</c> of <c>step-cache.test.ts</c>.</summary>
public sealed class AReplayWhoseFirstActionMayHaveCommittedTests
{
    [Fact]
    public async Task Hands_the_step_over_with_no_completed_action_and_the_action_to_check_before_acting_again()
    {
        var go = Node("go", "button", "Go");
        var context = EntryContext(
            startPath: "/start",
            actions:
            [
                new RecordedAction
                {
                    Kind = "tap",
                    Summary = "tap button \"Go\"",
                    Role = "button",
                    Name = "Go",
                },
            ]
        );
        var host = MakeHost(
            ["/start"],
            [
                [go],
            ]
        );
        host.OnTap = () =>
            throw new EngineException(EngineErrorCodes.ActionMayHaveCommitted, "tap failed: lost the response");
        var session = MakeSession(context, host);

        await session.BeginAsync();

        Assert.Empty(session.ReplayedPrefix!.ReplayedActions);
        Assert.Equal(1, session.ReplayedPrefix.TotalActions);
        Assert.Equal(ReplayHandOffReason.ActionUncertain, session.ReplayedPrefix.StopReason);
        Assert.Equal("tap button \"Go\"", session.ReplayedPrefix.UncertainAction);
        Assert.Equal("agent-concluded", session.CacheInfo?.Mode);
        Assert.Equal("action-uncertain", session.CacheInfo?.Reason);
        Assert.Equal(0, session.CacheInfo?.ReplayedActions);
    }
}
