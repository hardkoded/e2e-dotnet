// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Tests.TraceReplay.TestHost;

namespace E2E.Tests.TraceReplay;

/// <summary>
/// <c>describe('verifyEndState')</c> of <c>trace-replay.test.ts</c>, against <c>Replay.VerifyEndState</c> and a <see cref="TestHost"/>
/// on a clock that sleeps at once (<see cref="AutoAdvanceClock"/>, upstream's fake timers).
/// </summary>
public sealed class VerifyEndStateTests
{
    private static readonly SemanticNode Saved = new SemanticNode(
        new NodeRef("m", ""),
        Role: "status",
        Name: "Marker",
        Text: "saved"
    );

    private static ScreenHold HoldsSaved(PreparedObservation screen) =>
        screen.Nodes.Values.Any(node => node.Text == "saved") ? ScreenHold.Holds : ScreenHold.Wait;

    private static Task<bool> VerifySaved(
        TestHost host,
        int timeoutMs = 5000,
        bool settle = false,
        bool strict = false
    ) => Replay.VerifyEndState(host, HoldsSaved, timeoutMs, settle, strict);

    /// <summary>A host with <paramref name="remainingMs"/> on the step clock whose screen shows the saved marker from <paramref name="after"/> on.</summary>
    private static TestHost SavedAfter(TimeSpan after, int remainingMs)
    {
        var host = MakeHost();
        host.Time = new AutoAdvanceClock();
        host.ReplayTimeout = TimeSpan.FromSeconds(15);
        host.Remaining = remainingMs;
        var from = after == TimeSpan.MaxValue ? DateTimeOffset.MaxValue : host.Time.GetUtcNow() + after;
        host.Capture = () => Screen(host.Time.GetUtcNow() >= from ? [Upgrade, Saved] : [Upgrade]);
        return host;
    }

    private static TestHost Fast(IReadOnlyList<SemanticNode>? nodes = null, int? remainingMs = null)
    {
        var host = MakeHost(nodes);
        host.Time = new AutoAdvanceClock();
        host.ReplayTimeout = TimeSpan.FromSeconds(15);
        host.Remaining = remainingMs ?? host.Remaining;
        return host;
    }

    [Fact]
    public async Task Passes_immediately_when_the_marker_appears_and_fails_when_the_budget_leaves_no_room_to_retry()
    {
        Assert.True(await VerifySaved(Fast([Upgrade, Saved])));

        Assert.False(await VerifySaved(Fast([Upgrade, Email], remainingMs: 50)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Rejects_a_late_verification_capture(bool settle)
    {
        var host = Fast();
        host.Capture = () =>
        {
            if (!settle || host.Looks[^1] == SettleMode.HeldStill)
            {
                ((AutoAdvanceClock)host.Time).AdvanceBy(TimeSpan.FromMilliseconds(120));
            }

            return Screen([Saved]);
        };

        Assert.False(await Replay.VerifyEndState(host, _ => ScreenHold.Holds, 100, settle));
    }

    [Fact]
    public async Task Keeps_polling_after_a_provisional_match_disappears_while_settling()
    {
        var host = Fast();
        host.Capture = () => Screen(host.Looks.Count == 2 ? [] : [Saved]);

        Assert.True(await Replay.VerifyEndState(host, HoldsSaved, 1000, settle: true));
        Assert.Equal([SettleMode.Raw, SettleMode.HeldStill, SettleMode.Raw, SettleMode.HeldStill], host.Looks);
    }

    [Fact]
    public async Task Returns_false_on_observation_errors_and_rethrows_runtime_hard_stops()
    {
        var failing = Fast();
        failing.Capture = () => throw new EngineException(EngineErrorCodes.InvalidState, "no surface to observe");
        Assert.False(await VerifySaved(failing));

        var timedOut = Fast();
        timedOut.Capture = () => throw new AgentException("STEP_TIMEOUT", "out of time");

        var error = await Assert.ThrowsAsync<AgentException>(() => VerifySaved(timedOut));
        Assert.Equal("STEP_TIMEOUT", error.Code);
    }

    [Fact]
    public async Task Waits_out_a_slow_effect_before_giving_up()
    {
        var host = Fast();
        var shown = false;
        host.Capture = () =>
        {
            host.Observations++;
            // Present from the third look on: the effect landed after the last action.
            shown = host.Observations >= 3;
            return Screen(shown ? [Upgrade, Saved] : [Upgrade]);
        };

        Assert.True(await VerifySaved(host));
        Assert.True(shown);
    }

    [Fact]
    public async Task Waits_past_the_settling_backoff_for_an_effect_the_recording_waited_longer_for_within_the_remaining_step_budget()
    {
        var late = SavedAfter(TimeSpan.FromSeconds(20), 120_000);
        var started = late.Time.GetUtcNow();
        Assert.True(await VerifySaved(late, 30_000));
        Assert.Equal(TimeSpan.FromSeconds(20), late.Time.GetUtcNow() - started);

        var handoff = SavedAfter(TimeSpan.FromSeconds(20), 18_000);
        var handoffStarted = handoff.Time.GetUtcNow();
        Assert.False(await VerifySaved(handoff, 30_000));
        Assert.True(handoff.Time.GetUtcNow() - handoffStarted < TimeSpan.FromSeconds(18));
    }

    /// <summary>Partial: the port's capture is always semantic, so the surface turning to pixels, which ends the wait at once, is not checked.</summary>
    [Fact]
    public async Task Partial_gives_up_the_long_end_wait_when_it_runs_out()
    {
        var host = SavedAfter(TimeSpan.MaxValue, 120_000);
        var started = host.Time.GetUtcNow();

        Assert.False(await VerifySaved(host, 30_000));
        Assert.Equal(TimeSpan.FromSeconds(30), host.Time.GetUtcNow() - started);
    }

    [Fact]
    public async Task Surfaces_a_cancelled_wait_as_a_cancellation_never_as_a_mismatch()
    {
        using var cancel = new CancellationTokenSource();
        var host = SavedAfter(TimeSpan.MaxValue, 120_000);
        host.Signal = cancel.Token;
        host.Capture = () =>
        {
            cancel.Cancel();
            return Screen([Upgrade]);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => VerifySaved(host, 30_000));
    }
}
