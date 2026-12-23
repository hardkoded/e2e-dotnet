// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;

namespace E2E;

/// <summary>
/// What a run scheduled for a target and what its prepare allows: the runtime slots it may use and its limit. Upstream's <c>TargetAllocation</c>
/// (<c>run/resources.ts</c>).
/// </summary>
/// <param name="Workers">The runtime slots the target's scheduled work may use.</param>
/// <param name="Limit">The most runtimes the target runs at once; null when its prepare set none.</param>
/// <param name="Resources">The first <paramref name="Workers"/> entries the prepare returned; null when it returned none.</param>
internal sealed record TargetAllocation(int Workers, int? Limit, IReadOnlyList<object?>? Resources = null);

/// <summary>The runner's allocation step for a target. Upstream's <c>run/resources.ts</c>.</summary>
internal static class Resources
{
    /// <summary>
    /// Prepares <paramref name="engine"/> for <c>MaxWorkers</c> runtime slots and returns what the target may use: the demand is the slots
    /// capped by the prepare's <c>Limit</c>, and the entries are cut to it. A limit of zero for a demand of slots is a non-retryable
    /// <c>ENGINE_FAILURE</c>. Upstream's <c>provisionResources</c>; it reuses <see cref="PreparedEngines.PrepareWorkersAsync{TWorkerData}"/>
    /// (upstream's <c>EngineResources.provision</c>), which cuts the entries and says so.
    /// </summary>
    public static async Task<TargetAllocation> ProvisionResourcesAsync<TWorkerData>(
        PreparedEngines engines,
        Engine<TWorkerData> engine,
        EnginePrepareOptions options,
        Action<string, NoticeLevel>? notice = null
    )
    {
        ArgumentNullException.ThrowIfNull(engines);
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(options);
        var prepared = await engines.PrepareWorkersAsync(engine, options, notice).ConfigureAwait(false);
        // An engine without a prepare hook, or a hook that returns nothing, records no allocation: the run keeps its own slots.
        var allocation = engines.AllocationOf(options.TargetName)
            ?? new TargetAllocation(Math.Max(options.MaxWorkers, 0), null);
        RefuseNoCapacity(engine.Name, options.TargetName, options.MaxWorkers, allocation.Limit);
        var workers = prepared.Workers;
        return new TargetAllocation(
            allocation.Workers,
            allocation.Limit,
            workers is null ? null : [.. workers.Select(worker => (object?)worker)]
        );
    }

    /// <summary>
    /// A target whose prepare allows no runtime at all cannot run what the run planned for it.
    /// Upstream's <c>limit === 0 &amp;&amp; slots &gt; 0</c> refusal in <c>provisionResources</c>.
    /// </summary>
    internal static void RefuseNoCapacity(string engineName, string targetName, int slots, int? limit)
    {
        if (limit is 0 && slots > 0)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"no capacity available for this target. Release a resource or select a different target while preparing engine {engineName} for target \"{targetName}\""
            );
        }
    }
}
