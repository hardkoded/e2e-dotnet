// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// Upstream's <c>strict</c> object of <c>AgentCacheContext</c> (<c>cache/context.ts</c>): a step the cache does not replay whole fails instead
/// of reaching the executor. <c>REPLAY_STALE</c> carries <see cref="Advice"/> on how to re-record a recording that no longer replays;
/// <c>REPLAY_MISSING</c> carries <see cref="RecordAdvice"/> on how to record a step that has none. Upstream's <c>recordings</c> (the listing that finds a rekeyed
/// recording) has no counterpart: the step session lists the cache directory itself.
/// </summary>
internal sealed record AgentCacheStrict(string Advice, string RecordAdvice);

/// <summary>
/// Upstream's <c>AgentCacheContext</c> (<c>cache/context.ts</c>), as far as the port has it: the resolved store, whether the attempt
/// may replay, and, for a context a program created, the <c>claimKey</c> that names its recordings and the
/// <c>staged</c> acts it settles. A test's attempt keeps both on <c>AttemptScope</c>, which builds its context per act.
/// </summary>
internal sealed record AgentCacheContext(
    CacheMode Mode,
    IStepCache Store,
    bool ReplayEligible,
    AgentCacheStrict? Strict
)
{
    /// <summary>The test id its keys and entries carry: the test's title, or <c>core:&lt;cacheKey&gt;</c> for a program's agent.</summary>
    public string TestId { get; init; } = "";

    /// <summary>Upstream's <c>claimKey</c>: claims one act's or assertion's key, advancing its occurrence count.</summary>
    public Func<
        string,
        string,
        IReadOnlyDictionary<string, object?>?,
        CacheAgentIdentity,
        ClaimedTraceKey
    > ClaimKey { get; init; } =
        static (_, _, _, _) => throw new InvalidOperationException("the context claims no keys");

    /// <summary>Upstream's <c>staged</c>: the acts this context's agent ran, which settle when the context's session ends. Null when the attempt settles them.</summary>
    public List<PendingAct>? Staged { get; init; }

    /// <summary>Upstream's <c>settledAlerts</c>: the alerts on screen when the step's replay passed, so a replay's own alert does not stop the next step.</summary>
    public IReadOnlyList<SemanticNode>? SettledAlerts { get; set; }
}

/// <summary>What <see cref="AgentCacheContext.ClaimKey"/> claimed: the key's hash, the zero-based repeat of its signature, and the parts of the key outside the step.</summary>
internal sealed record ClaimedTraceKey(string Key, int CallIndex, TraceKeyContext Context);

/// <summary>How an attempt ended, as the settlement of its staged entries reads it. Upstream's <c>AttemptSettlement</c> (<c>cache/context.ts</c>).</summary>
/// <param name="LastVerifiedStepIndex">The latest boundary a passing check reached. Only steps completed before it qualify.</param>
/// <param name="ImplicatesUnconfirmed">
/// Whether the attempt implicates the entries it did not confirm. False when its failure is that no model answered, a verdict on the provider and
/// never on the app: unconfirmed entries are then left exactly as they are, neither written nor evicted.
/// </param>
/// <param name="Survived">
/// Failures the attempt went on after, which only a program without a test around it does: each settles the entries it found unconfirmed as that
/// failure does, whatever passed later. Steps completed after it are judged by the checks that follow them.
/// </param>
/// <param name="Passed">
/// Whether the attempt itself passed: then every completed step is confirmed, even when no check ran after it (upstream's <c>passed</c>).
/// </param>
internal sealed record AttemptSettlement(
    int LastVerifiedStepIndex,
    bool ImplicatesUnconfirmed,
    IReadOnlyList<SurvivedFailure> Survived,
    bool Passed = false
);

/// <summary>One failed step an attempt went on after, and the staged entries it found unconfirmed. Upstream's <c>SurvivedFailure</c> (<c>cache/context.ts</c>).</summary>
/// <param name="LastVerifiedStepIndex">The latest verification boundary when the step failed.</param>
/// <param name="CompletedAgents">Number of agent steps that had passed when the failure landed.</param>
/// <param name="FailedStepIndex">The failed step's own recording is also subject to its failure.</param>
/// <param name="Implicates">Whether the failure implicates those entries; see <see cref="AttemptSettlement.ImplicatesUnconfirmed"/>.</param>
internal sealed record SurvivedFailure(
    int LastVerifiedStepIndex,
    int CompletedAgents,
    int FailedStepIndex,
    bool Implicates
);

/// <summary>
/// A step a staged recording outlives, shared with the recorder until the step passes. Upstream's <c>TraceStep</c> (<c>cache/context.ts</c>).
/// </summary>
internal sealed class TraceStep
{
    /// <summary>Report index assigned when the step starts.</summary>
    public required int Index { get; init; }

    /// <summary>Next report index when the step passes, or <see cref="int.MaxValue"/> (upstream's <c>Infinity</c>) until then.</summary>
    public int FirstCheck { get; set; } = int.MaxValue;

    /// <summary>Order among completed agent steps, or <see cref="int.MaxValue"/> until the step passes.</summary>
    public int CompletionOrder { get; set; } = int.MaxValue;

    /// <summary>Upstream's <c>reportWriteFailure</c>: reports why the settlement could not write the step's recording.</summary>
    public Action<string>? ReportWriteFailure { get; init; }
}

/// <summary>Upstream's <c>cache/context.ts</c>: the per-attempt cache context. .NET-only name: <c>Context</c> would collide with <c>E2ESession.Context</c>.</summary>
internal static class CacheContexts
{
    /// <summary>
    /// Upstream's <c>createAgentCacheContext</c>: one attempt's cache context, or null when the cache is off. A configured custom store
    /// replaces the file store wholesale. Replay is eligible only on a first attempt (<paramref name="attemptIndex"/> 0) unless
    /// <c>cache.strict</c> is on, where every attempt replays, nothing is written or evicted, and the mode is <see cref="CacheMode.ReadOnly"/>.
    /// The port has no <c>projectId</c>, <c>testId</c>, or <c>target</c> parameter: <c>AttemptScope</c> claims the keys.
    /// </summary>
    public static AgentCacheContext? CreateAgentCacheContext(
        CacheConfig cache,
        string projectRoot,
        int attemptIndex,
        string projectId = "",
        string testId = "",
        CacheTargetIdentity? target = null,
        string? actor = null
    )
    {
        ArgumentNullException.ThrowIfNull(cache);
        if (cache.Mode == CacheMode.Off)
        {
            return null;
        }

        var strict = cache.Strict;
        var mode =
            strict || cache.Store is { Writable: false } ? CacheMode.ReadOnly : cache.Mode ?? CacheMode.ReadWrite;
        var store = cache.Store
            ?? new FileStepCache(cache.Directory, FileStepCache.MaxCacheWireBytes, mode == CacheMode.ReadWrite);
        return new AgentCacheContext(
            mode,
            store,
            strict || attemptIndex == 0,
            strict
                ? new AgentCacheStrict(
                    RecordingAdvice(
                        cache,
                        cache.StrictSource ?? new CacheStrictSource(true, false),
                        projectRoot,
                        stale: true
                    ),
                    RecordingAdvice(
                        cache,
                        cache.StrictSource ?? new CacheStrictSource(true, false),
                        projectRoot,
                        stale: false
                    )
                )
                : null
        )
        {
            TestId = testId,
            ClaimKey = target is null
                ? static (_, _, _, _) => throw new InvalidOperationException("the context claims no keys")
                : KeyClaimer(projectId, testId, target, actor),
            Staged = target is null ? null : [],
        };
    }

    /// <summary>
    /// Upstream's <c>claimKey</c> of <c>createAgentCacheContext</c>: one occurrence count per agent (the agent is part of the key, so another
    /// agent's call of the same instruction must not renumber this one's), and the hash of the trace cache key the call claims. Only an
    /// <c>act</c> chains into the next key; an <c>assert</c> includes the previous act's key without becoming it.
    /// </summary>
    internal static Func<
        string,
        string,
        IReadOnlyDictionary<string, object?>?,
        CacheAgentIdentity,
        ClaimedTraceKey
    > KeyClaimer(string projectId, string testId, CacheTargetIdentity target, string? actor = null)
    {
        var project = Identity.ProjectIdentity(projectId);
        var indexers = new Dictionary<string, Func<TraceCallSignature, int>>(StringComparer.Ordinal);
        var gate = new Lock();
        string? previousKey = null;
        return (kind, instruction, parameters, agent) =>
        {
            var signature = Identity.TraceCallSignature(kind, instruction, CacheKeys.Project(parameters));
            lock (gate)
            {
                // Folded like the key folds it: no context is the empty one.
                var agentKey = Ids.CanonicalJson(new System.Text.Json.Nodes.JsonArray(agent.Name, agent.Context ?? ""));
                if (!indexers.TryGetValue(agentKey, out var indexer))
                {
                    indexers[agentKey] = indexer = Identity.CreateCallIndexer();
                }

                var callIndex = indexer(signature);
                var key = Identity.BuildTraceCacheKey(
                    new TraceCacheKeyParts(
                        project,
                        testId,
                        target,
                        signature,
                        callIndex,
                        agent,
                        CacheKeys.ReplayPolicyVersion,
                        actor
                    ),
                    previousKey
                );
                var keyHash = Identity.TraceCacheKeyHash(key);
                if (kind == Identity.ActKind)
                {
                    previousKey = keyHash;
                }

                return new ClaimedTraceKey(keyHash, callIndex, Identity.KeyContext(key));
            }
        };
    }

    /// <summary>
    /// Upstream's <c>settleStagedTraces</c>, for a context a program created: writes the acts the context staged that a check confirmed, and
    /// evicts the ones a failure found unconfirmed. An act is confirmed when it ran before the last verification and no surviving failure covers
    /// it. An unconfirmed one is evicted only when the failure covering it implicates the recording, or the settlement does; otherwise it is left
    /// exactly as it was. Nothing settles in a read-only context, or without a settlement. For a context a test made, <paramref name="placed"/> says where
    /// each of the context's steps stands in the test's record, which the settlement and the returned writes are read by: the writes' keys are the test's step
    /// indexes.
    /// </summary>
    public static IReadOnlyDictionary<int, CacheWrite> SettleStagedTraces(
        AgentCacheContext context,
        AttemptSettlement? settlement,
        Func<int, int?>? placed = null
    )
    {
        var staged = context.Staged;
        if (staged is null)
        {
            return new Dictionary<int, CacheWrite>();
        }

        List<PendingAct> acts;
        lock (staged)
        {
            acts = [.. staged];
            staged.Clear();
        }

        if (settlement is null || context.Mode != CacheMode.ReadWrite)
        {
            return new Dictionary<int, CacheWrite>();
        }

        // Where an act stands in the record the settlement reads: its own session's, or the test's for a made context.
        int? Stands(PendingAct act) =>
            act.StepIndex is { } own
                ? placed is null
                    ? own
                    : placed(own)
                : null;

        var covers = new Dictionary<PendingAct, SurvivedFailure?>();
        foreach (var act in acts)
        {
            var failure = act.Completion is { } step ? RecordingFailure(step, settlement.Survived) : null;
            covers[act] = failure;
            act.Verified =
                failure is null
                && act.Completion is { } completed
                && Stands(act) is not null
                && completed.FirstCheck != int.MaxValue
                && (settlement.Passed || completed.FirstCheck <= settlement.LastVerifiedStepIndex);
        }

        var writes = E2ESession.Flush(context.Store, acts, act =>
            !(covers[act]?.Implicates ?? settlement.ImplicatesUnconfirmed)
        );
        if (placed is null)
        {
            return writes;
        }

        var placedWrites = new Dictionary<int, CacheWrite>();
        foreach (var (own, write) in writes)
        {
            if (placed(own) is { } index)
            {
                placedWrites[index] = write;
            }
        }

        return placedWrites;
    }

    /// <summary>Upstream's <c>recordingFailure</c>: an outage withholds writes, but any failure implicating this recording still evicts it.</summary>
    private static SurvivedFailure? RecordingFailure(TraceStep step, IReadOnlyList<SurvivedFailure> failures)
    {
        SurvivedFailure? outage = null;
        foreach (var failure in failures)
        {
            var unconfirmed =
                step.CompletionOrder <= failure.CompletedAgents && step.FirstCheck > failure.LastVerifiedStepIndex;
            if (step.Index != failure.FailedStepIndex && !unconfirmed)
            {
                continue;
            }

            if (failure.Implicates)
            {
                return failure;
            }

            outage = failure;
        }

        return outage;
    }

    /// <summary>
    /// Upstream's <c>recordingAdvice</c>: how to record the step <c>cache.strict</c> failed on, whose recording went stale or is missing: a
    /// read-write run with every knob that turned strict on turned off, and where the entry lands, as the project names it.
    /// </summary>
    private static string RecordingAdvice(CacheConfig cache, CacheStrictSource source, string projectRoot, bool stale)
    {
        var off = string.Join(
            " and ",
            new[]
            {
                source.Flag ? "without --strict-cache" : null,
                source.Config ? "with cache.strict set to false" : null,
            }.OfType<string>()
        );
        var run = (stale ? "re-record" : "record") + " it with a read-write run " + off;
        if (cache.Store is not null)
        {
            return run + "; the run writes the new entry to the configured cache.store";
        }

        var where = Paths.DisplayPath(projectRoot, cache.Directory);
        return Paths.InsideProjectRoot(projectRoot, cache.Directory)
            ? run + " and commit the " + (stale ? "changed" : "new") + " entry under " + where
            : run + "; the run writes the new entry under " + where;
    }
}
