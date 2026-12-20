// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Internal;

namespace E2E;

/// <summary>What keys the attempt's recordings: the arguments of <see cref="CacheContexts.CreateAgentCacheContext"/> but for the context's name. Upstream's <c>AttemptCacheIdentity</c> (<c>run/context-recordings.ts</c>).</summary>
internal sealed record AttemptCacheIdentity(
    CacheConfig Cache,
    string ProjectRoot,
    int AttemptIndex,
    string TestId,
    CacheTargetIdentity Target,
    string ProjectId = ""
);

/// <summary>
/// The agent recordings of the contexts a test made with <see cref="Context.CreateAsync"/>, for one attempt: a replay cache per context, keyed by the
/// context's key beside what keys the test's own, so two contexts given the same instruction record and replay apart. They settle with the test's own
/// recordings, by the test's record, where every context's steps stand in the order they began: a check that passed on any context confirms what another
/// did before it. Upstream's <c>ContextRecordings</c> (<c>run/context-recordings.ts</c>).
/// </summary>
internal sealed class ContextRecordings(AttemptCacheIdentity identity)
{
    private readonly List<(AgentCacheContext Cache, Func<int, int?> Placed)> _held = [];

    /// <summary>
    /// The replay cache of a context the test just made, whose key is <paramref name="key"/> (<see cref="MadeContexts"/>): its name, told apart from a
    /// context that had the name before it, which counted its own calls. <paramref name="destination"/> is the target another configured target opened it on,
    /// null for the test's own target: as upstream's <c>ContextRecordings.cache</c>, the parent stays in the cache key. Null when caching is off.
    /// </summary>
    public AgentCacheContext? Cache(string key, Func<int, int?> placed, CacheTargetIdentity? destination = null)
    {
        var parent = identity.Target;
        var target = destination is { } resolved
            ? resolved.TargetId == parent.TargetId
                ? resolved
                : resolved with
                {
                    AppIdentity = Ids.CanonicalDigest(
                        new System.Text.Json.Nodes.JsonObject
                        {
                            ["parent"] = new System.Text.Json.Nodes.JsonObject
                            {
                                ["targetId"] = parent.TargetId,
                                ["appIdentity"] = parent.AppIdentity,
                            },
                            ["destination"] = resolved.AppIdentity,
                        }
                    ),
                }
            : parent;
        var cache = CacheContexts.CreateAgentCacheContext(
            identity.Cache,
            identity.ProjectRoot,
            identity.AttemptIndex,
            identity.ProjectId,
            identity.TestId,
            target,
            key
        );
        if (cache is not null)
        {
            lock (_held)
            {
                _held.Add((cache, placed));
            }
        }

        return cache;
    }

    /// <summary>
    /// Settles what every context's agent steps recorded, by how the attempt ended. Returns what became of each recording, by its step's index in the
    /// test's record. Call it once the contexts are closed; <paramref name="settlement"/> is null for an interrupted attempt.
    /// </summary>
    public IReadOnlyDictionary<int, CacheWrite> Settle(AttemptSettlement? settlement)
    {
        var writes = new Dictionary<int, CacheWrite>();
        (AgentCacheContext Cache, Func<int, int?> Placed)[] held;
        lock (_held)
        {
            held = [.. _held];
        }

        foreach (var (cache, placed) in held)
        {
            foreach (var (index, write) in CacheContexts.SettleStagedTraces(cache, settlement, placed))
            {
                writes[index] = write;
            }
        }

        return writes;
    }
}
