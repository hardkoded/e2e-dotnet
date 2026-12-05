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
    public async Task Fails_a_step_whose_recording_diverged_instead_of_handing_it_off_and_keeps_the_cache_detail()
    {
        var context = Strict(EntryContext(endPath: "/customers", endAnchors: [SavedAnchor]));
        var session = MakeSession(context, MakeHost(["/pricing", "/customers"]));

        var error = await Assert.ThrowsAsync<AgentException>(session.BeginAsync);

        Assert.Equal("REPLAY_STALE", error.Code);
        Assert.Equal(
            ("missed", "end-mismatch", 1),
            (session.CacheInfo?.Mode, session.CacheInfo?.Reason, session.CacheInfo?.ReplayedActions)
        );
    }

    [Fact]
    public async Task Fails_an_entry_it_cannot_read_and_a_recording_made_on_another_screen()
    {
        var malformed = new CacheEntry { Schema = FileStepCache.SchemaVersion, Actions = [] };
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
    public async Task Fails_a_step_with_no_recording_saying_how_to_record_it()
    {
        var session = MakeSession(Strict(FakeContext(() => new CacheLookup { Reason = "no-entry" })), MakeHost(["/"]));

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
    public async Task Fails_a_recording_that_never_replays_whole_saying_to_rewrite_the_step_rather_than_record_it_again()
    {
        var truncated = MakeSession(
            Strict(
                EntryContext(
                    startPath: "/pricing",
                    actions: [.. Enumerable.Range(0, 50).Select(_ => Tap("button", "Upgrade"))],
                    truncated: true
                )
            ),
            MakeHost(["/pricing"])
        );
        var cut = await Assert.ThrowsAsync<AgentException>(truncated.BeginAsync);
        Assert.Equal("REPLAY_MISSING", cut.Code);
        Assert.Contains("split the step into smaller goals", cut.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("record it", cut.Message, StringComparison.Ordinal);

        var gap = MakeSession(
            Strict(
                EntryContext(
                    startPath: "/pricing",
                    actions: [new RecordedAction { Kind = "tool", Summary = "call create_invoice" }]
                )
            ),
            MakeHost(["/pricing"])
        );
        var stopped = await Assert.ThrowsAsync<AgentException>(gap.BeginAsync);
        Assert.Equal("REPLAY_MISSING", stopped.Code);
        Assert.Contains("reaches an action that never replays (gap)", stopped.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("record it", stopped.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reports_a_replay_that_stopped_partway_as_missed_with_how_far_it_got_since_no_agent_took_over()
    {
        var context = Strict(
            EntryContext(
                startPath: "/pricing",
                actions: [Navigate("/customers"), new RecordedAction { Kind = "tool", Summary = "call create_invoice" }]
            )
        );
        var session = MakeSession(context, MakeHost(["/pricing", "/customers"]));

        var error = await Assert.ThrowsAsync<AgentException>(session.BeginAsync);

        Assert.Equal("REPLAY_MISSING", error.Code);
        Assert.Equal(
            ("missed", "gap", 1, 2),
            (
                session.CacheInfo?.Mode,
                session.CacheInfo?.Reason,
                session.CacheInfo?.ReplayedActions,
                session.CacheInfo?.TotalActions
            )
        );
    }

    [Fact]
    public async Task Keeps_the_stale_entry_it_failed_on_so_the_next_strict_run_fails_on_it_too()
    {
        var context = Strict(EntryContext(endPath: "/customers", endAnchors: [SavedAnchor]));
        var session = MakeSession(context, MakeHost(["/pricing", "/customers"]));

        await Assert.ThrowsAsync<AgentException>(session.BeginAsync);
        await session.ConcludeAsync(StepOutcome.Failed);

        Assert.Empty(context.Deleted);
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
    public async Task Replays_a_recording_that_still_holds_as_it_always_does()
    {
        var context = Strict(EntryContext(endPath: "/customers", endAnchors: [SavedAnchor]));

        var verdict = await MakeSession(context, MakeHost(["/pricing", "/customers"], [SavedMarker])).BeginAsync();

        Assert.Equal(StepVerdictStatus.Passed, verdict?.Status);
    }
}
