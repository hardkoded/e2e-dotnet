// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.Tests.StepCache.StepCacheHarness;

namespace E2E.Tests.StepCache;

/// <summary>
/// Upstream's <c>describe('cache.strict')</c> at the session seam.
/// </summary>
public sealed class CacheStrictTests
{
    // A strict context is read-only whatever the configured mode.
    private static CacheContext Strict(CacheContext context) => context.Under(strict: true);

    [Fact]
    public async Task Fails_diverged_malformed_and_wrong_context_recordings_with_REPLAY_STALE_and_missed_cacheInfo()
    {
        var diverged = MakeSession(
            Strict(EntryContext(endPath: "/customers", verify: [SavedCheck])),
            MakeHost(["/pricing", "/customers"])
        );
        var error = await Assert.ThrowsAsync<AgentException>(diverged.BeginAsync);
        Assert.Equal("REPLAY_STALE", error.Code);
        Assert.Equal(
            ("missed", "end-mismatch", 1),
            (diverged.CacheInfo?.Mode, diverged.CacheInfo?.Reason, diverged.CacheInfo?.ReplayedActions)
        );

        var navigate = 0;
        var satisfiedHost = MakeHost(["/customers"], [SavedMarker]);
        satisfiedHost.OnNavigate = _ => navigate++;
        var satisfied = MakeSession(Strict(EntryContext(endPath: "/customers")), satisfiedHost);
        Assert.Equal("REPLAY_STALE", (await Assert.ThrowsAsync<AgentException>(satisfied.BeginAsync)).Code);
        Assert.Equal("end-mismatch", satisfied.CacheInfo?.Reason);
        Assert.Equal(0, satisfied.CacheInfo?.ReplayedActions);
        Assert.Equal(0, navigate);

        var malformed = new CacheEntry { Schema = 1, Actions = [] };
        var unreadable = MakeSession(Strict(FakeContext(() => new CacheLookup { Entry = malformed })), MakeHost(["/"]));
        Assert.Equal("REPLAY_STALE", (await Assert.ThrowsAsync<AgentException>(unreadable.BeginAsync)).Code);

        var elsewhere = MakeSession(
            Strict(EntryContext(startPath: "/pricing", actions: [Tap("button", "Upgrade")])),
            MakeHost(["/billing"])
        );
        Assert.Equal("REPLAY_STALE", (await Assert.ThrowsAsync<AgentException>(elsewhere.BeginAsync)).Code);
        Assert.Equal(("missed", "wrong-context"), (elsewhere.CacheInfo?.Mode, elsewhere.CacheInfo?.Reason));
    }

    [Fact]
    public async Task Fails_truncated_and_gap_recordings_with_REPLAY_MISSING_rewrite_advice_and_partial_progress()
    {
        var tapUpgrade = Tap("button", "Upgrade");
        var truncated = MakeSession(
            Strict(
                EntryContext(
                    startPath: "/pricing",
                    actions: [.. Enumerable.Range(0, 50).Select(_ => tapUpgrade)],
                    truncated: true
                )
            ),
            MakeHost(["/pricing"])
        );
        var cut = await Assert.ThrowsAsync<AgentException>(truncated.BeginAsync);
        Assert.Equal("REPLAY_MISSING", cut.Code);
        Assert.Contains("split the step into smaller goals", cut.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("record it", cut.Message, StringComparison.Ordinal);

        var gapSession = MakeSession(
            Strict(
                EntryContext(
                    startPath: "/pricing",
                    actions:
                    [
                        Navigate("/customers"),
                        new RecordedAction { Kind = "tool", Summary = "call create_invoice" },
                    ]
                )
            ),
            MakeHost(["/pricing", "/customers"])
        );
        var stopped = await Assert.ThrowsAsync<AgentException>(gapSession.BeginAsync);
        Assert.Equal("REPLAY_MISSING", stopped.Code);
        Assert.Contains("reaches an action that never replays (gap)", stopped.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("record it", stopped.Message, StringComparison.Ordinal);
        Assert.Equal(
            ("missed", "gap", 1, 2),
            (
                gapSession.CacheInfo?.Mode,
                gapSession.CacheInfo?.Reason,
                gapSession.CacheInfo?.ReplayedActions,
                gapSession.CacheInfo?.TotalActions
            )
        );
    }

    [Fact]
    public async Task Names_the_store_not_the_recording_when_the_store_read_rejects()
    {
        var session = MakeSession(
            Strict(FakeContext(() => throw new InvalidOperationException("redis is down"))),
            MakeHost(["/"])
        );

        var failure = await Assert.ThrowsAsync<AgentException>(session.BeginAsync);

        Assert.Equal("REPLAY_MISSING", failure.Code);
        Assert.Contains(
            "the cache store could not be read, and cache.strict hands no step to the agent; restore access to the store, then rerun",
            failure.Message,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("record it", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fails_a_step_with_no_recording_saying_how_to_record_it()
    {
        var session = MakeSession(Strict(NoEntry()), MakeHost(["/"]));

        var error = await Assert.ThrowsAsync<AgentException>(session.BeginAsync);

        Assert.Equal("REPLAY_MISSING", error.Code);
        Assert.Contains(
            "this step has no recording, and cache.strict hands no step to the agent; record it",
            error.Message,
            StringComparison.Ordinal
        );
        Assert.Equal(("missed", "no-entry"), (session.CacheInfo?.Mode, session.CacheInfo?.Reason));
    }

    [Fact]
    public async Task Keeps_the_stale_entry_it_failed_on_so_the_next_strict_run_fails_on_it_too()
    {
        var context = Strict(EntryContext(endPath: "/customers", verify: [SavedCheck]));
        var session = MakeSession(context, MakeHost(["/pricing", "/customers"]));

        await Assert.ThrowsAsync<AgentException>(session.BeginAsync);
        await session.ConcludeAsync(StepOutcome.Failed);

        Assert.Empty(context.Deleted);
    }

    [Fact]
    public async Task Replays_a_recording_that_still_holds_as_it_always_does()
    {
        var context = Strict(EntryContext(endPath: "/customers", verify: [SavedCheck]));

        var verdict = await MakeSession(context, MakeHost(["/pricing", "/customers"], [], [SavedMarker])).BeginAsync();

        Assert.Equal(StepVerdictStatus.Passed, verdict?.Status);
    }
}
