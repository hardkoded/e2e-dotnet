// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using E2E.Engine;
using E2E.Reports;

namespace E2E;

/// <summary>What <see cref="PreparedEngines.PrepareAsync(IEngine, string, int, PrepareScope, CancellationToken, bool)"/> is given: the run it provisions for. Upstream's <c>PrepareScope</c> (<c>run/provision.ts</c>).</summary>
internal sealed record PrepareScope
{
    /// <summary><see cref="EnginePrepareOptions.LeasesPerAttempt"/>.</summary>
    public bool LeasesPerAttempt { get; init; }

    public required string RunId { get; init; }

    /// <summary>The <c>launch()</c> host preparing its target; the target is held by one host.</summary>
    public string? HostId { get; init; }

    /// <summary>The config's directory, where an engine resolves a relative option.</summary>
    public required string ProjectRoot { get; init; }

    /// <summary>The same environment the workers are started with: what prepare provisions must be where a launch will look for it.</summary>
    public required IReadOnlyDictionary<string, string?> Env { get; init; }

    /// <summary>Where a prepare hook's lines go, under the target they concern. The caller redacts the line. Upstream's <c>notice</c> of <c>ProvisionScope</c>.</summary>
    public required Action<string, string, NoticeLevel> Notice { get; init; }

    /// <summary>
    /// Where the lines of a worker's engine go once it starts, upstream's <c>worker</c> notices. .NET-only here: upstream's workers report
    /// to the scheduler, while the port starts them from this scope. Null leaves them to <see cref="Notice"/>.
    /// </summary>
    public Action<string, string>? WorkerNotice { get; init; }

    /// <summary>.NET-only: where the lines of a v2 engine's release go, which are no part of its prepare. Null leaves them to <see cref="Notice"/>.</summary>
    public Action<string, string>? FinishNotice { get; init; }

    /// <summary>Whether the run would show the surface. Upstream's <c>headed</c> of <c>ProvisionScope</c>.</summary>
    public bool Headed { get; init; }

    /// <summary>The run's signal: a shared prepare's hook is cancelled when it fires, as well as at the run's end. Upstream's <c>signal</c> of <c>ProvisionScope</c>.</summary>
    public CancellationToken Signal { get; init; }

    /// <summary>Resource ids the caller already holds on an engine, such as a guest runtime started beside a run. Upstream's <c>reservedResources</c> of <c>ProvisionScope</c>.</summary>
    public IReadOnlyList<string>? ReservedResources { get; init; }

    /// <summary>The engine-specific settings of the client being prepared, as upstream's <c>ProvisionScope.overrides</c>.</summary>
    public object? Overrides { get; init; }

    /// <summary>.NET-only: hears the late dispose failure of a worker start that outlived its launch budget. See <see cref="EngineSessionsOptions.OnLateCleanupFailure"/>.</summary>
    public Action<Exception>? OnCleanupFailure { get; init; }

    /// <summary>
    /// Where a worker's start reads the resource ids reserved for its engine, as upstream's <c>EngineHost</c> passes its <c>reserveHost</c>. Null
    /// starts workers with no reservations reader.
    /// </summary>
    public ReserveHost? ReserveHost { get; init; }

    /// <summary>
    /// .NET-only: called with the prepare hook's task as it starts, so a host can keep its reservation blocked until a prepare it stopped waiting
    /// for settles.
    /// </summary>
    public Action<Task>? Track { get; init; }
}

/// <summary>What <see cref="PreparedEngines.DisposeAsync"/> is given. Upstream's <c>PreparedDisposeScope</c> (<c>run/provision.ts</c>).</summary>
internal sealed record PreparedDisposeScope
{
    /// <summary>The cleanup budget every prepared target shares.</summary>
    public required TimeSpan Timeout { get; init; }

    /// <summary>Takes every failure; none skips another target's release.</summary>
    public required Action<Exception> OnFailure { get; init; }
}

/// <summary>What <see cref="PreparedEngines.FinishAsync"/> is given. Upstream's <c>FinishScope</c> (<c>run/provision.ts</c>).</summary>
internal sealed record FinishScope
{
    public required string RunId { get; init; }

    public string? HostId { get; init; }

    public required IReadOnlyDictionary<string, string?> Env { get; init; }

    /// <summary>The cleanup budget every prepared target shares.</summary>
    public required TimeSpan CleanupTimeout { get; init; }

    /// <summary>Where a hook's progress lines go, under the target they concern. The caller redacts the line.</summary>
    public required Action<string, string> Notice { get; init; }

    /// <summary>Takes every failure; none skips another target's release.</summary>
    public required Action<Exception> OnFailure { get; init; }

    /// <summary>
    /// Whether another live host shares the engine instance, so the worker shutdown (<see cref="IDisposableEngine"/>) is left to the last of them. .NET-only:
    /// upstream's workers are scopes of their own, while an <see cref="IEngine"/> holds its worker's browser or process in the instance.
    /// </summary>
    public bool SharesWorker { get; init; }

    /// <summary>
    /// .NET-only: called with a finish or dispose task that outlived its budget, so a host can keep its reservation blocked until it settles, as
    /// upstream's <c>EngineResources.close</c> tracks its work.
    /// </summary>
    public Action<Task>? Track { get; init; }
}

/// <summary>
/// The hosts that drive one <see cref="IEngine"/> instance at once (<c>launch</c> hosts may share an instance). .NET-only: an engine instance holds
/// the one worker it started, so the hosts that share it shut it down together, when the last of them closes.
/// </summary>
internal static class SharedEngines
{
    private static readonly Lock Gate = new();
    private static readonly Dictionary<IEngine, Shared> Hosts = new(ReferenceEqualityComparer.Instance);

    private sealed class Shared
    {
        public int Count { get; set; }

        /// <summary>The shutdown of the worker the last host started and has not finished: a host that joins waits for it.</summary>
        public Task? Closing { get; set; }
    }

    /// <summary>Counts a live host on <paramref name="engine"/>, once the shutdown the last host before it began has ended.</summary>
    public static async Task JoinAsync(IEngine engine)
    {
        while (true)
        {
            Task? closing;
            lock (Gate)
            {
                var shared = Hosts.GetValueOrDefault(engine);
                closing = shared?.Closing;
                if (closing is null)
                {
                    shared ??= Hosts[engine] = new Shared();
                    shared.Count++;
                    return;
                }
            }

            await closing.ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Counts a host off <paramref name="engine"/>. True when another live host still shares it. False for the last host, which then owes the
    /// shutdown: it passes <paramref name="closed"/>, completed when the shutdown ends, and a host that joins meanwhile waits for it.
    /// </summary>
    public static bool Leave(IEngine engine, Task closed)
    {
        lock (Gate)
        {
            var shared = Hosts.GetValueOrDefault(engine);
            if (shared is null)
            {
                return false;
            }

            if (--shared.Count > 0)
            {
                return true;
            }

            shared.Closing = closed;
            _ = closed.ContinueWith(
                ended =>
                {
                    // A shutdown that failed or timed out may still be running: the instance stays refused, and a host that tries it gets the failure.
                    if (!ended.IsCompletedSuccessfully)
                    {
                        return;
                    }

                    lock (Gate)
                    {
                        if (Hosts.GetValueOrDefault(engine) is { Count: <= 0 })
                        {
                            Hosts.Remove(engine);
                        }
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
            return false;
        }
    }
}

/// <summary>
/// The prepare and finish pairing of a run or a standalone attempt, in one place: every engine whose <c>prepare</c> hook was called gets its
/// <c>finish</c>, whatever happened in between, so what a hook acquired before it failed is still released. Upstream's class of that name
/// in <c>run/provision.ts</c>.
/// </summary>
internal sealed class PreparedEngines
{
    /// <summary>
    /// The run's models, shared by every attempt (upstream's <c>WorkerModels</c> of <c>execute.ts</c>). The runner replaces it with one that aborts the
    /// run on a model failure; the default remembers nothing, as a program's does.
    /// </summary>
    public WorkerModels Models { get; set; } = new();

    /// <summary>What <see cref="PrepareWorkersAsync{TWorkerData}"/> provisioned: the entry of each worker, and what releases it.</summary>
    /// <param name="Workers">The entry of each worker, at most the slots asked for; null when the engine hands over none (the worker count is the run's own).</param>
    /// <param name="Dispose">Called after the last worker is gone, on every exit path; null when the engine declares none.</param>
    public sealed record PreparedWorkers<TWorkerData>(
        IReadOnlyList<TWorkerData>? Workers,
        Func<EngineDisposeOptions, Task>? Dispose
    );

    /// <summary>
    /// Runs one engine's <c>Prepare</c> for at most <c>MaxWorkers</c> workers, streaming its progress lines as notices, and returns the
    /// entry of each worker it can serve, at most <c>MaxWorkers</c> of them. An engine without <c>Prepare</c>, or one that hands over no
    /// entries, leaves the worker count to the run. A result with an empty list is <c>ENGINE_FAILURE</c>; more entries than slots are cut
    /// to the first slots, with a notice. Anything the hook throws that is not an <see cref="E2EException"/> is a non-retryable
    /// <c>ENGINE_FAILURE</c>. Upstream's <c>PreparedEngines.prepare</c> (<c>run/provision.ts</c>). The entries stay in-process here, so
    /// upstream's JSON-safety check of an entry, which guards the crossing to a worker process, does not apply.
    /// </summary>
    public async Task<PreparedWorkers<TWorkerData>> PrepareWorkersAsync<TWorkerData>(
        Engine<TWorkerData> engine,
        EnginePrepareOptions options,
        Action<string, NoticeLevel>? notice = null
    )
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(options);
        if (engine.Prepare is null)
        {
            return new PreparedWorkers<TWorkerData>(null, null);
        }

        var label = $" while preparing engine {engine.Name} for target \"{options.TargetName}\"";
        EnginePrepareResult<TWorkerData>? result;
        try
        {
            result = await engine
                .Prepare(
                    options with
                    {
                        ReservedResources = ReservedResourcesOf(engine.Name, options.ReservedResources),
                    }
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not OperationCanceledException and not E2EException)
        {
            throw new EngineException(EngineErrorCodes.EngineFailure, $"prepare failed{label}: {cause.Message}", cause);
        }

        if (result is null)
        {
            return new PreparedWorkers<TWorkerData>(null, null);
        }

        // Registered before any problem is thrown: what the hook provisioned is released by DisposeAsync, whatever else is wrong with the result.
        if (result.Dispose is { } release)
        {
            lock (_preparedWorkers)
            {
                _preparedWorkers.Add((engine.Name, options.TargetName, release));
            }
        }

        ValidateLimit(result.Limit);
        RecordReserved(engine.Name, options.TargetName, options.ReservedResources, result.ReservedResources);
        if (result.Workers is null)
        {
            RecordAllocation(options.TargetName, options.MaxWorkers, result.Limit, null);
            return new PreparedWorkers<TWorkerData>(null, result.Dispose);
        }

        if (result.Workers.Count == 0)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"prepare() returned no worker entry: the run has nothing to start a worker with{label}"
            );
        }

        var slots = Math.Max(1, options.MaxWorkers);
        var demand = Demand(slots, result.Limit);
        if (result.Workers.Count > demand && demand > 0)
        {
            (notice ?? ((line, _) => options.OnEvent(new EngineEvent.Notice(line))))(
                $"engine {engine.Name} provisioned {result.Workers.Count} resources for a demand of {demand}. Using the first {demand}",
                NoticeLevel.Warning
            );
        }

        RecordAllocation(options.TargetName, options.MaxWorkers, result.Limit, result.Workers.Count);
        return new PreparedWorkers<TWorkerData>(
            [.. result.Workers.Take(Math.Min(demand, result.Workers.Count))],
            result.Dispose
        );
    }

    /// <summary>
    /// Disposes what every engine prepared through <see cref="PrepareWorkersAsync{TWorkerData}"/> provisioned, all at once under one cleanup deadline:
    /// releases are independent, and a run should not wait one budget per target. Each is never cancelled by an interrupt; its signal is cancelled at
    /// the deadline, and one that ignores it is abandoned with <c>CLEANUP_TIMEOUT</c> shortly after. Upstream's <c>PreparedEngines.dispose</c>
    /// (<c>run/provision.ts</c>).
    /// </summary>
    public async Task DisposeAsync(PreparedDisposeScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        (string Engine, string TargetName, Func<EngineDisposeOptions, Task> Dispose)[] prepared;
        lock (_preparedWorkers)
        {
            prepared = [.. _preparedWorkers];
            _preparedWorkers.Clear();
        }

        lock (_reservedByEngine)
        {
            _reservedByEngine.Clear();
        }

        lock (_allocationsByTarget)
        {
            _allocationsByTarget.Clear();
        }

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var bounded = scope.Timeout > TimeSpan.Zero && scope.Timeout != Timeout.InfiniteTimeSpan;
        await Task.WhenAll(
                prepared.Select(async entry =>
                {
                    var label = $"releasing what engine {entry.Engine} prepared for target \"{entry.TargetName}\"";
                    try
                    {
                        var timeout = bounded
                            ? TimeSpan.FromTicks(
                                Math.Max((scope.Timeout - clock.Elapsed).Ticks, TimeSpan.TicksPerMillisecond)
                            )
                            : Timeout.InfiniteTimeSpan;
                        await DisposeWithinAsync(timeout, label, signal =>
                                entry.Dispose(new EngineDisposeOptions { Signal = signal, Timeout = timeout })
                            )
                            .ConfigureAwait(false);
                    }
                    catch (Exception cause)
                    {
                        scope.OnFailure(
                            ErrorSerializer.TranslateProvisioningError(cause, $" while {label}", CancellationToken.None)
                        );
                    }
                })
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Runs <paramref name="run"/> with a signal that is cancelled after <paramref name="timeout"/>, or as soon as <paramref name="run"/> fails so work
    /// it started beside the failure stops. A <paramref name="run"/> that settles on the cancel reports its own failure (the leases still pending, say),
    /// and one that rethrows the cancellation is <c>CLEANUP_TIMEOUT</c>; one that ignores it is abandoned with <c>CLEANUP_TIMEOUT</c> once
    /// <see cref="DisposeGrace"/> more has passed. Upstream's <c>disposeWithin</c> (<c>run/provision.ts</c>).
    /// </summary>
    private static async Task DisposeWithinAsync(TimeSpan timeout, string label, Func<CancellationToken, Task> run)
    {
        using var budget = new CancellationTokenSource();
        // Task.Run, so a run that throws before its first await is a failure like any other.
        var running = Task.Run(() => run(budget.Token), CancellationToken.None);
        try
        {
            if (timeout == Timeout.InfiniteTimeSpan)
            {
                await running.ConfigureAwait(false);
                return;
            }

            if (await Task.WhenAny(running, Task.Delay(timeout)).ConfigureAwait(false) == running)
            {
                await running.ConfigureAwait(false);
                return;
            }

            await budget.CancelAsync().ConfigureAwait(false);
            if (await Task.WhenAny(running, Task.Delay(DisposeGrace)).ConfigureAwait(false) != running)
            {
                // Abandoned: its late failure is nobody's to report.
                Observe(running);
                throw new EngineException("CLEANUP_TIMEOUT", $"{label} timed out");
            }

            try
            {
                await running.ConfigureAwait(false);
            }
            catch (OperationCanceledException cause)
            {
                // The reason a cooperative run rethrows, so it reports the timeout too.
                throw new EngineException("CLEANUP_TIMEOUT", $"{label} timed out", cause);
            }
        }
        catch (Exception) when (!budget.IsCancellationRequested)
        {
            // A run that rejected: the work it started beside the failure stops.
            await budget.CancelAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>How long a dispose whose signal was cancelled at the deadline gets to settle with its own failure. Upstream's <c>DISPOSE_GRACE_MS</c>.</summary>
    internal static readonly TimeSpan DisposeGrace = TimeSpan.FromMilliseconds(100);

    // The resource ids each engine's prepares reserved, until FinishAsync or DisposeAsync clears them. Upstream's `idsByEngine`.
    private readonly Dictionary<string, List<string>> _reservedByEngine = new(StringComparer.Ordinal);

    /// <summary>Resource ids prepared here across all targets that use this engine. Upstream's <c>PreparedEngines.reservedResources</c>.</summary>
    public IReadOnlyList<string> ReservedResources(string engineName)
    {
        lock (_reservedByEngine)
        {
            return _reservedByEngine.TryGetValue(engineName, out var ids) ? [.. ids] : [];
        }
    }

    // The ids a prepare is told: the caller's own plus what earlier prepares of the engine reserved.
    private IReadOnlyList<string> ReservedResourcesOf(string engineName, IReadOnlyList<string>? held) =>
        [.. (held ?? []).Concat(ReservedResources(engineName)).Distinct(StringComparer.Ordinal)];

    // What each target's prepare scheduled and allows, until FinishAsync or DisposeAsync clears it. Upstream's runner `allocations`
    // (run/runner.ts), whose TargetAllocation comes from resources.ts.
    private readonly Dictionary<string, TargetAllocation> _allocationsByTarget = new(StringComparer.Ordinal);

    /// <summary>
    /// What the prepare of <paramref name="targetName"/> scheduled and allows, as the runner's fixed reservations callback reports it; null when
    /// nothing prepared the target here. Upstream's <c>allocations.get(target)</c> of <c>run/runner.ts</c>.
    /// </summary>
    public TargetAllocation? AllocationOf(string targetName)
    {
        lock (_allocationsByTarget)
        {
            return _allocationsByTarget.TryGetValue(targetName, out var allocation) ? allocation : null;
        }
    }

    // Upstream's `limit` check of EngineResources.provision: negative is an engine failure; zero is allowed here and refused by a host with no
    // free slots.
    private static void ValidateLimit(int? limit)
    {
        if (limit < 0)
        {
            throw new EngineException(EngineErrorCodes.EngineFailure, "prepare() limit must be a non-negative integer");
        }
    }

    // Upstream's provisionResources demand (run/resources.ts): the slots, capped by the prepare's limit.
    private static int Demand(int slots, int? limit) => Math.Min(slots, limit ?? slots);

    // Upstream's provisionResources (run/resources.ts): the limit caps the demand, and more entries than the demand use the first demand ones.
    private void RecordAllocation(string targetName, int slots, int? limit, int? entries)
    {
        var demand = Demand(Math.Max(slots, 0), limit);
        var workers = entries is { } count ? Math.Min(demand, count) : demand;
        lock (_allocationsByTarget)
        {
            _allocationsByTarget[targetName] = new TargetAllocation(workers, limit);
        }
    }

    // Validates what a prepare reserved and keeps it for the engine's next prepare. A reservation the engine already holds is a configuration error.
    private void RecordReserved(
        string engineName,
        string targetName,
        IReadOnlyList<string>? held,
        IReadOnlyList<string>? reserved
    )
    {
        if (reserved is null)
        {
            return;
        }

        if (reserved.Any(string.IsNullOrEmpty))
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                "prepare() reservedResources must be an array of non-empty strings"
            );
        }

        lock (_reservedByEngine)
        {
            var prior = _reservedByEngine.TryGetValue(engineName, out var ids) ? ids : [];
            if (reserved.Any(id => prior.Contains(id) || held?.Contains(id) == true))
            {
                throw new E2EException(
                    "UNSUPPORTED_CAPABILITY",
                    $"target \"{targetName}\" requested a resource that is already reserved by engine {engineName}"
                );
            }

            _reservedByEngine[engineName] = [.. prior, .. reserved];
        }
    }

    // What each PrepareWorkersAsync provisioned, until DisposeAsync releases it. Upstream's `prepared`.
    private readonly List<(
        string Engine,
        string TargetName,
        Func<EngineDisposeOptions, Task> Dispose
    )> _preparedWorkers = [];

    // An engine as one target prepares it: upstream's provisionEngines provisions once per planned target, so two targets on one engine object
    // (an IEngine, an EngineHandle or a v2 engine, told apart by identity) each have their own prepare, finish and worker.
    private readonly record struct TargetKey(object Engine, string TargetName)
    {
        public bool Equals(TargetKey other) =>
            ReferenceEquals(Engine, other.Engine)
            && string.Equals(TargetName, other.TargetName, StringComparison.Ordinal);

        public override int GetHashCode() => HashCode.Combine(RuntimeHelpers.GetHashCode(Engine), TargetName);
    }

    private readonly List<TargetKey> _targets = [];

    // The targets that already said their engine records no video (upstream's videoSkipNoticed): once per target and run.
    private readonly HashSet<string> _videoSkipNoticed = new(StringComparer.Ordinal);

    // What releases each prepared engine: its prepare result's Dispose, called by FinishAsync after the last worker is gone (upstream's `finish`, v2 folds it there).
    private readonly Dictionary<TargetKey, Func<EngineDisposeOptions, Task>?> _finishers = [];

    private readonly Dictionary<TargetKey, Lazy<Task<EnginePrepareResult<object>?>>> _prepared = [];

    // The handles or v2 engines whose worker init ran or is running, so an engine serves one worker per target (upstream's startWorkerOnce).
    private readonly Dictionary<TargetKey, EngineSessions> _workers = [];

    // What stops each worker's start while it is still pending: the target's own shutdown, or the run's end.
    private readonly Dictionary<TargetKey, CancellationTokenSource> _workerStops = [];

    // The targets whose worker DisposeWorkersAsync already ended, so FinishAsync only finishes them.
    private readonly HashSet<TargetKey> _disposedWorkers = [];

    // Cancels the shared prepares still running when the run ends. Upstream's prepare is cancelled by an interrupt of the run, which is the one caller there is.
    private readonly CancellationTokenSource _runEnd = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, IEngineDefinition> _platformEngines =
        new(StringComparer.Ordinal);
    private readonly HashSet<TargetKey> _abandoned = [];
    private readonly List<CancellationTokenSource> _sharedStops = [];

    /// <summary>True the first time it is asked for <paramref name="targetName"/>: whether to say its engine records no video.</summary>
    public bool FirstVideoSkip(string targetName)
    {
        lock (_videoSkipNoticed)
        {
            return _videoSkipNoticed.Add(targetName);
        }
    }

    /// <summary>
    /// The worker <see cref="EngineSessions"/> an engine handle's init or a v2 engine's start created for <paramref name="targetName"/>, so a caller that
    /// holds the worker-scoped instance (an <c>E2ESession</c> that launches attempts on it) can find it; null when the target has no worker yet.
    /// </summary>
    public EngineSessions? Worker(object engine, string targetName)
    {
        lock (_targets)
        {
            return _workers.GetValueOrDefault(new TargetKey(engine, targetName));
        }
    }

    /// <summary>
    /// The engine of a config target that declares none, built once per target, so the run's attempts share its worker as they share a
    /// declared engine's. .NET-only: upstream's target holds its engine.
    /// </summary>
    public IEngineDefinition PlatformEngine(TargetConfig target) =>
        _platformEngines.GetOrAdd(target.Name, static (_, declared) => TargetEngines.Create(declared, null), target);

    /// <summary>
    /// Runs one target's <c>prepare</c> hook for <paramref name="slots"/> worker slots, once per engine and target: a later call for the same two waits for the
    /// first call's result, so a process that starts many attempts on one target's engine prepares it once (upstream's once per run and target).
    /// Null when the engine declares no hook. The engine is registered before the hook runs, so a <c>prepare</c> that throws part-way still gets its
    /// <c>finish</c>. A failed prepare is not kept: the next call runs the hook again. A caller who cancels stops waiting, and does not wait for a hook
    /// that ignores the token: what that hook grants later is released by <see cref="FinishAsync"/> where it lands. A <paramref name="shared"/> prepare,
    /// one for the whole process, is cancelled by the run's end, not by any one caller.
    /// </summary>
    public Task<EnginePrepareResult<object>?> PrepareAsync(
        IEngine engine,
        string targetName,
        int slots,
        PrepareScope scope,
        CancellationToken cancellationToken,
        bool shared = false
    )
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(scope);
        if (engine is WebEngineAdapter web)
        {
            // The run disposes it at the end, so its attempts share one browser until then.
            web.DisposeOwned = true;
        }

        if (engine is not IPreparableEngine preparable)
        {
            // An engine with only a dispose hook has nothing to prepare, but its worker shutdown is still owed at the end of the run.
            if (engine is IDisposableEngine)
            {
                lock (_targets)
                {
                    Register(new TargetKey(engine, targetName));
                }
            }

            return Task.FromResult<EnginePrepareResult<object>?>(null);
        }

        var key = new TargetKey(engine, targetName);
        return PrepareCoreAsync(
            key,
            engine.Platform,
            token =>
                PrepareStepAsync(targetName, engine.Name, token, () =>
                    PrepareOneAsync(key, engine.Name, null, preparable, slots, scope, null, token)
                ),
            shared,
            cancellationToken,
            scope
        );
    }

    /// <summary>
    /// <see cref="PrepareAsync(IEngine, string, int, PrepareScope, CancellationToken, bool)"/> for an engine handle: its <c>prepare</c> hook, once per
    /// handle and target, and the registration that owes it its <c>dispose</c> and <c>finish</c>. Null when the handle declares no hook. <paramref name="app"/> is
    /// what the hook is told about the target's app. Upstream's <c>prepareEngine</c> (<c>run/provision.ts</c>).
    /// </summary>
    public Task<EnginePrepareResult<object>?> PrepareAsync(
        EngineHandle engine,
        string targetName,
        int slots,
        PrepareScope scope,
        EngineAppInfo? app,
        CancellationToken cancellationToken,
        bool shared = false
    )
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(scope);
        if (engine.Prepare is null)
        {
            // A handle with only a finish or dispose hook has nothing to prepare, but its release is still owed at the end of the run.
            if (engine.Finish is not null || engine.Dispose is not null)
            {
                lock (_targets)
                {
                    var key = new TargetKey(engine, targetName);
                    if (Register(key))
                    {
                        _finishers[key] = EngineHandleBridge.FinishOf(
                            engine,
                            null,
                            new BridgeStart(scope.RunId, targetName) { HostId = scope.HostId, Env = scope.Env },
                            FinishLog(scope, targetName)
                        );
                    }
                }
            }

            return Task.FromResult<EnginePrepareResult<object>?>(null);
        }

        var prepareKey = new TargetKey(engine, targetName);
        return PrepareCoreAsync(
            prepareKey,
            engine.Platform,
            token =>
                PrepareStepAsync(targetName, engine.Name, token, () =>
                    PrepareOneAsync(prepareKey, engine.Name, engine, null, slots, scope, app, token)
                ),
            shared,
            cancellationToken,
            scope
        );
    }

    /// <summary>
    /// <see cref="PrepareAsync(EngineHandle, string, int, PrepareScope, EngineAppInfo?, CancellationToken, bool)"/> for a v2 engine: its
    /// <see cref="Engine{TWorkerData}.Prepare"/> hook, once per engine and target, and the registration that owes the worker it starts its end. The engine is
    /// registered even when it declares no hook, so the worker its <see cref="Engine{TWorkerData}.Start"/> started is disposed at the run's end.
    /// Upstream's <c>PreparedEngines.prepare</c> (<c>run/provision.ts</c>).
    /// </summary>
    public Task<EnginePrepareResult<object>?> PrepareAsync(
        Engine<object> engine,
        string targetName,
        int slots,
        PrepareScope scope,
        EngineAppInfo? app,
        CancellationToken cancellationToken,
        bool shared = false
    )
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(scope);
        var key = new TargetKey(engine, targetName);
        lock (_targets)
        {
            Register(key);
        }

        if (engine.Prepare is null)
        {
            return Task.FromResult<EnginePrepareResult<object>?>(null);
        }

        return PrepareCoreAsync(
            key,
            engine.Platform,
            token =>
                PrepareStepAsync(targetName, engine.Name, token, () =>
                    PrepareDefinitionAsync(engine, targetName, slots, scope, app, token)
                ),
            shared,
            cancellationToken,
            scope
        );
    }

    /// <summary>
    /// Initializes the worker of an engine handle once, with the environment prepare left it: the handle's <see cref="EngineSessions"/> runs the
    /// hook, and a later call waits for the first call's result, failure included. A caller who cancels stops waiting. Upstream's
    /// <c>startWorkerOnce</c> (<c>run/engine-sessions.ts</c>), called through <see cref="EngineSessions.StartWorkerOnceAsync"/>.
    /// </summary>
    public Task StartWorkerOnceAsync(
        EngineHandle engine,
        string targetName,
        PrepareScope scope,
        IReadOnlyDictionary<string, string?> env,
        EngineAppInfo? app,
        TimeSpan launchTimeout,
        TimeSpan cleanupTimeout,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(env);
        if (engine.Init is null)
        {
            // .NET-only: a handle with nothing to start is not shared, so each attempt opens its own (the in-tree handle runs one attempt at a time).
            return Task.CompletedTask;
        }

        EngineSessions worker;
        lock (_targets)
        {
            var key = new TargetKey(engine, targetName);
            if (!_workers.TryGetValue(key, out worker!))
            {
                // A handle with only an init is in no prepare's list, and its worker still ends with its target.
                Register(key);
                _disposedWorkers.Remove(key);
                var stop = CancellationTokenSource.CreateLinkedTokenSource(_runEnd.Token);
                _workerStops[key] = stop;
                worker = new EngineSessions(
                    new EngineSessionsOptions
                    {
                        Handle = engine,
                        TargetName = targetName,
                        RunId = scope.RunId,
                        LaunchTimeout = launchTimeout,
                        CleanupTimeout = cleanupTimeout,
                        HostId = scope.HostId,
                        Headed = scope.Headed,
                        Env = env,
                        App = app,
                        ProjectRoot = scope.ProjectRoot,
                        InterruptSignal = stop.Token,
                        OnLateCleanupFailure = scope.OnCleanupFailure,
                        OnNotice = line => WorkerLog(scope, targetName, line),
                        Overrides = scope.Overrides,
                        ReserveHost = scope.ReserveHost,
                        Start = new EngineStartOptions
                        {
                            TargetName = targetName,
                            RunId = scope.RunId,
                            Overrides = scope.Overrides,
                        },
                    }
                );
                _workers[key] = worker;
            }
        }

        return worker.StartWorkerOnceAsync().WaitAsync(cancellationToken);
    }

    /// <summary>
    /// Starts the worker of a v2 engine once, as <see cref="StartWorkerOnceAsync(EngineHandle, string, PrepareScope, IReadOnlyDictionary{string, string}, EngineAppInfo, TimeSpan, TimeSpan, CancellationToken)"/>
    /// does for a handle: its <see cref="EngineSessions"/> runs the engine's <c>Start</c> with <paramref name="workerData"/>, this worker's entry of
    /// what <c>Prepare</c> returned, and a later call waits for the first call's result, failure included. Upstream's <c>startWorkerOnce</c>.
    /// </summary>
    public Task StartWorkerOnceAsync(
        Engine<object> engine,
        string targetName,
        PrepareScope scope,
        IReadOnlyDictionary<string, string?> env,
        EngineAppInfo? app,
        object? workerData,
        TimeSpan launchTimeout,
        TimeSpan cleanupTimeout,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(env);
        EngineSessions worker;
        lock (_targets)
        {
            var key = new TargetKey(engine, targetName);
            if (!_workers.TryGetValue(key, out worker!))
            {
                Register(key);
                _disposedWorkers.Remove(key);

                var stop = CancellationTokenSource.CreateLinkedTokenSource(_runEnd.Token);
                _workerStops[key] = stop;
                worker = new EngineSessions(
                    new EngineSessionsOptions
                    {
                        Definition = engine,
                        WorkerData = workerData,
                        TargetName = targetName,
                        RunId = scope.RunId,
                        LaunchTimeout = launchTimeout,
                        CleanupTimeout = cleanupTimeout,
                        HostId = scope.HostId,
                        Headed = scope.Headed,
                        Env = env,
                        App = app,
                        ProjectRoot = scope.ProjectRoot,
                        InterruptSignal = stop.Token,
                        OnLateCleanupFailure = scope.OnCleanupFailure,
                        OnNotice = line => WorkerLog(scope, targetName, line),
                        Overrides = scope.Overrides,
                        ReserveHost = scope.ReserveHost,
                        Start = new EngineStartOptions
                        {
                            TargetName = targetName,
                            RunId = scope.RunId,
                            Overrides = scope.Overrides,
                        },
                    }
                );
                _workers[key] = worker;
            }
        }

        return worker.StartWorkerOnceAsync().WaitAsync(cancellationToken);
    }

    // Lists a target whose release is owed, once; true when this call added it. Called under the lock of _targets.
    private bool Register(TargetKey key)
    {
        if (_targets.Contains(key))
        {
            return false;
        }

        _targets.Add(key);
        return true;
    }

    private Task<EnginePrepareResult<object>?> PrepareCoreAsync(
        TargetKey key,
        string platform,
        Func<CancellationToken, Task<EnginePrepareResult<object>?>> run,
        bool shared,
        CancellationToken cancellationToken,
        PrepareScope scope
    )
    {
        var track = scope.Track;
        Lazy<Task<EnginePrepareResult<object>?>>? joined = null;
        Lazy<Task<EnginePrepareResult<object>?>>? started = null;
        lock (_targets)
        {
            if (_prepared.TryGetValue(key, out var existing) && !IsFailed(existing))
            {
                joined = existing;
            }
            else
            {
                Register(key);

                // The hook starts when its value is first read, which is after the lock is released: a hook that does work before its first await does not hold the lock.
                started = new Lazy<Task<EnginePrepareResult<object>?>>(
                    () => shared ? RunSharedAsync(run, scope.Signal) : run(cancellationToken),
                    LazyThreadSafetyMode.ExecutionAndPublication
                );
                _prepared[key] = started;
            }
        }

        if (joined is not null)
        {
            track?.Invoke(joined.Value);
            return AwaitAsync(joined.Value, platform, key.TargetName, cancellationToken);
        }

        var preparing = started!.Value;
        track?.Invoke(preparing);

        // A failed prepare is forgotten, so the next caller runs the hook again. Its finish is still owed: the engine stays in _targets.
        _ = preparing.ContinueWith(
            failed =>
            {
                _ = failed.Exception;
                lock (_targets)
                {
                    // Only this prepare's own entry: a finish may have cleared it and a newer prepare taken its place.
                    if (_prepared.TryGetValue(key, out var current) && ReferenceEquals(current, started))
                    {
                        _prepared.Remove(key);
                    }
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.NotOnRanToCompletion | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
        return AwaitAsync(preparing, platform, key.TargetName, cancellationToken);
    }

    // A shared prepare's hook is cancelled by the run's end and by the run's signal (upstream's `ProvisionScope.signal`), not by any one caller.
    private async Task<EnginePrepareResult<object>?> RunSharedAsync(
        Func<CancellationToken, Task<EnginePrepareResult<object>?>> run,
        CancellationToken signal
    )
    {
        // Kept until FinishAsync: an engine may hold its prepare's signal for as long as the run.
        var stop = CancellationTokenSource.CreateLinkedTokenSource(_runEnd.Token, signal);
        lock (_targets)
        {
            _sharedStops.Add(stop);
        }

        return await run(stop.Token).ConfigureAwait(false);
    }

    /// <summary>
    /// Remembers every target whose prepare still runs, for <see cref="ReleaseLateAsync"/>: a run that stopped waiting for a prepare releases
    /// what it prepares late, as upstream's runner closes its engines again once provisioning settles.
    /// </summary>
    public void AbandonPreparing()
    {
        lock (_targets)
        {
            _abandoned.UnionWith(
                _prepared
                    .Where(entry => !entry.Value.IsValueCreated || !entry.Value.Value.IsCompleted)
                    .Select(entry => entry.Key)
            );
        }
    }

    /// <summary>
    /// <see cref="FinishAsync"/> again, once the prepares <see cref="AbandonPreparing"/> remembered have settled. A target an earlier finish
    /// already dropped is finished once more, for what its prepare granted since; its engine's worker shutdown is not repeated.
    /// </summary>
    public Task ReleaseLateAsync(FinishScope scope)
    {
        lock (_targets)
        {
            foreach (var key in _abandoned)
            {
                if (Register(key))
                {
                    _disposedWorkers.Add(key);
                }
            }

            _abandoned.Clear();
        }

        return FinishAsync(scope);
    }

    /// <summary>A memoized prepare that has already faulted or been cancelled: a caller starts the hook again rather than share the failure.</summary>
    private static bool IsFailed(Lazy<Task<EnginePrepareResult<object>?>> prepared) =>
        prepared.IsValueCreated && (prepared.Value.IsFaulted || prepared.Value.IsCanceled);

    /// <summary>
    /// Waits for a prepare on one caller's token. This is the one place a prepare's failure is translated, so the message names the engine and target once,
    /// and a cancel stays a cancel.
    /// </summary>
    private static async Task<EnginePrepareResult<object>?> AwaitAsync(
        Task<EnginePrepareResult<object>?> preparing,
        string platform,
        string targetName,
        CancellationToken cancellationToken
    )
    {
        try
        {
            return await preparing.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            var translated = ErrorSerializer.TranslateProvisioningError(
                cause,
                $" while preparing engine {platform} for target \"{targetName}\"",
                cancellationToken
            );
            if (ReferenceEquals(translated, cause))
            {
                throw;
            }

            throw translated;
        }
    }

    // The `prepare` setup step around one hook (upstream's `provisionEngines`), once per engine and target, wherever it runs: the
    // in-memory run prepares up front, and a test framework's run when the first session needs the engine. A step that fails or is cut
    // short emits no `finished`.
    private static async Task<EnginePrepareResult<object>?> PrepareStepAsync(
        string targetName,
        string engine,
        CancellationToken hookToken,
        Func<Task<EnginePrepareResult<object>?>> prepare
    )
    {
        var step = new PrepareSetupStep(targetName, engine);
        RunEvents.Emit(new SetupEvent(step, SetupState.Started));
        var started = Stopwatch.GetTimestamp();
        var result = await prepare().ConfigureAwait(false);
        if (!hookToken.IsCancellationRequested)
        {
            RunEvents.Emit(
                new SetupEvent(step, SetupState.Finished, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds)
            );
        }

        return result;
    }

    // Runs the engine's Engine<T>.Prepare (an in-tree engine expressed by EngineHandleBridge.ToPrepare). What releases it is registered before the hook
    // runs, so a prepare that throws part-way still gets its finish.
    private async Task<EnginePrepareResult<object>?> PrepareOneAsync(
        TargetKey key,
        string platform,
        EngineHandle? handle,
        IPreparableEngine? preparable,
        int slots,
        PrepareScope scope,
        EngineAppInfo? app,
        CancellationToken hookToken
    )
    {
        var targetName = key.TargetName;
        var engine = preparable as IEngine;
        var start = new BridgeStart(scope.RunId, targetName) { HostId = scope.HostId, Env = scope.Env };
        Action<string> log = line => scope.Notice(targetName, line, NoticeLevel.Info);
        lock (_targets)
        {
            _finishers[key] = EngineHandleBridge.FinishOf(handle, engine, start, FinishLog(scope, targetName));
        }

        var prepare = EngineHandleBridge.ToPrepare(handle, engine, start)!;
        var result = await prepare(
                new EnginePrepareOptions
                {
                    RunId = scope.RunId,
                    TargetName = targetName,
                    ProjectRoot = scope.ProjectRoot,
                    MaxWorkers = slots,
                    App = app,
                    Headed = scope.Headed,
                    OnEvent = notice => log(notice.Message),
                    Signal = hookToken,
                    ReservedResources = ReservedResourcesOf(platform, scope.ReservedResources),
                    Overrides = scope.Overrides,
                }
            )
            .ConfigureAwait(false);
        lock (_targets)
        {
            // The bridge's Dispose logs where the prepare did; a release's lines are no part of the prepare.
            _finishers[key] = EngineHandleBridge.FinishOf(handle, engine, start, FinishLog(scope, targetName));
        }

        ValidateLimit(result.Limit);
        RecordReserved(platform, targetName, scope.ReservedResources, result.ReservedResources);
        RecordAllocation(targetName, slots, result.Limit, result.Workers?.Count);
        return result;
    }

    private static void WorkerLog(PrepareScope scope, string targetName, string line)
    {
        if (scope.WorkerNotice is { } worker)
        {
            worker(targetName, line);
        }
        else
        {
            scope.Notice(targetName, line, NoticeLevel.Info);
        }
    }

    private static Action<string> FinishLog(PrepareScope scope, string targetName) =>
        line =>
        {
            if (scope.FinishNotice is { } finish)
            {
                finish(targetName, line);
            }
            else
            {
                scope.Notice(targetName, line, NoticeLevel.Info);
            }
        };

    // Runs a v2 engine's Engine<TWorkerData>.Prepare. What releases it is registered once the hook returns, since the hook cleans up after itself
    // when it throws part-way, as its contract says. Its worker entries are checked and capped to the slots asked, as PreparedEngines.prepare does.
    private async Task<EnginePrepareResult<object>?> PrepareDefinitionAsync(
        Engine<object> engine,
        string targetName,
        int slots,
        PrepareScope scope,
        EngineAppInfo? app,
        CancellationToken hookToken
    )
    {
        Action<string> log = line => scope.Notice(targetName, line, NoticeLevel.Info);
        var label = $" while preparing engine {engine.Name} for target \"{targetName}\"";
        EnginePrepareResult<object> result;
        try
        {
            result = await engine
                .Prepare!(
                    new EnginePrepareOptions
                    {
                        RunId = scope.RunId,
                        TargetName = targetName,
                        Env = scope.Env,
                        ProjectRoot = scope.ProjectRoot,
                        MaxWorkers = slots,
                        App = app,
                        Headed = scope.Headed,
                        OnEvent = notice => log(notice.Message),
                        Signal = hookToken,
                        LeasesPerAttempt = scope.LeasesPerAttempt,
                        ReservedResources = ReservedResourcesOf(engine.Name, scope.ReservedResources),
                        Overrides = scope.Overrides,
                    }
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not OperationCanceledException and not E2EException)
        {
            throw new EngineException(EngineErrorCodes.EngineFailure, $"prepare failed{label}: {cause.Message}", cause);
        }

        lock (_targets)
        {
            _finishers[new TargetKey(engine, targetName)] = result.Dispose;
        }

        ValidateLimit(result.Limit);
        RecordReserved(engine.Name, targetName, scope.ReservedResources, result.ReservedResources);
        if (result.Workers is null)
        {
            RecordAllocation(targetName, slots, result.Limit, null);
            return result;
        }

        if (result.Workers.Count == 0)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"prepare() returned no worker entry: the run has nothing to start a worker with{label}"
            );
        }

        var demand = Demand(Math.Max(1, slots), result.Limit);
        RecordAllocation(targetName, slots, result.Limit, result.Workers.Count);
        if (result.Workers.Count <= demand)
        {
            return result;
        }

        if (demand > 0)
        {
            scope.Notice(
                targetName,
                $"engine {engine.Name} provisioned {result.Workers.Count} resources for a demand of {demand}. Using the first {demand}",
                NoticeLevel.Warning
            );
        }

        return result with
        {
            Workers = [.. result.Workers.Take(demand)],
        };
    }

    /// <summary>
    /// Ends the worker of one target and keeps what was prepared for it until <see cref="FinishAsync"/>: a run of several targets calls this after
    /// each target's tests, so the next target on the same engine object starts its own worker. Upstream disposes an engine when its target's worker
    /// shuts down (<c>run/worker/session.ts</c>) and releases what was provisioned after the last one (<c>EngineResources.close</c>).
    /// </summary>
    public async Task DisposeWorkersAsync(string targetName, FinishScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var ending = new List<(TargetKey Key, EngineSessions? Worker, CancellationTokenSource? Stop)>();
        lock (_targets)
        {
            foreach (var key in _targets)
            {
                if (!string.Equals(key.TargetName, targetName, StringComparison.Ordinal) || !_disposedWorkers.Add(key))
                {
                    continue;
                }

                _workers.Remove(key, out var worker);
                _workerStops.Remove(key, out var stop);
                ending.Add((key, worker, stop));
            }
        }

        var clock = Stopwatch.StartNew();
        await Task.WhenAll(
                ending.Select(async entry =>
                {
                    if (
                        entry.Stop is { } stop
                        && !await StopStartAsync(entry.Key, stop, scope, clock).ConfigureAwait(false)
                    )
                    {
                        // The start may never settle, and the dispose would wait for it.
                        return;
                    }

                    await DisposeWorkerAsync(entry.Key, scope, clock, entry.Worker).ConfigureAwait(false);
                })
            )
            .ConfigureAwait(false);
    }

    // Cancels a start still pending (the run was cancelled during it) within the cleanup budget, since the engine's cancellation callbacks run
    // here; false when they outlived it.
    private static async Task<bool> StopStartAsync(
        TargetKey key,
        CancellationTokenSource stop,
        FinishScope scope,
        Stopwatch clock
    )
    {
        var label = $"cancelling the start of engine {PlatformOf(key.Engine)} for target \"{key.TargetName}\"";
        var cancelling = stop.CancelAsync();
        try
        {
            await cancelling.WaitAsync(CleanupLeft(scope, clock)).ConfigureAwait(false);
        }
        catch (TimeoutException cause)
        {
            Observe(cancelling);
            scope.OnFailure(new EngineException("CLEANUP_TIMEOUT", $"{label} timed out", cause));
            return false;
        }
#pragma warning disable CA1031 // A callback that threw is reported, and the worker is still disposed.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            scope.OnFailure(
                ErrorSerializer.TranslateProvisioningError(cause, $" while {label}", CancellationToken.None)
            );
        }

        stop.Dispose();
        return true;
    }

    /// <summary>
    /// Runs the <c>finish</c> hook of every prepared target, all at once under one cleanup deadline: releases are independent, and a run
    /// should not wait one budget per target. Each target's worker shutdown (its <see cref="IDisposableEngine"/> dispose, with no reuse grant) runs
    /// first, within half of that deadline, and a dispose that fails or hangs is reported without skipping the finish. A hook that fails, or outlives
    /// the deadline (it is abandoned there with <c>CLEANUP_TIMEOUT</c>, whether or not it honors its token), is reported to <see cref="FinishScope.OnFailure"/>.
    /// A shared prepare still running is cancelled first, since the run is over.
    /// </summary>
    public async Task FinishAsync(FinishScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        // The workers are captured before the targets are dropped, so the finish disposes them (upstream's EngineSessions.dispose).
        var targets =
            new List<(
                TargetKey Key,
                EngineSessions? Worker,
                bool Disposed,
                Func<EngineDisposeOptions, Task>? Finish
            )>();
        lock (_targets)
        {
            foreach (var key in _targets)
            {
                _prepared.Remove(key);
                _finishers.Remove(key, out var finisher);
                _workers.Remove(key, out var worker);
                targets.Add((key, worker, _disposedWorkers.Remove(key), finisher));
            }
            _targets.Clear();
        }

        _runEnd.Cancel();
        lock (_targets)
        {
            // Cancelled by the run's end above, so the hooks that kept their signal have heard it.
            foreach (var stop in _sharedStops)
            {
                stop.Dispose();
            }

            _sharedStops.Clear();
            // Cancelled by the run's end above, so only their registrations are left to drop.
            foreach (var stop in _workerStops.Values)
            {
                stop.Dispose();
            }

            _workerStops.Clear();
        }
        var clock = Stopwatch.StartNew();
        // An engine with no worker of its own is disposed once, however many targets share its object, and each of their finishes waits for it.
        var engineDisposals = new Dictionary<object, Task>(ReferenceEqualityComparer.Instance);
        // An engine DisposeWorkersAsync already shut down for one target is not shut down again for a target that never ran.
        foreach (var target in targets.Where(target => target.Disposed))
        {
            engineDisposals[target.Key.Engine] = Task.CompletedTask;
        }

        var disposals = targets.ConvertAll(target =>
        {
            if (target.Disposed)
            {
                return Task.CompletedTask;
            }

            if (target.Worker is not null)
            {
                return DisposeWorkerAsync(target.Key, scope, clock, target.Worker);
            }

            if (!engineDisposals.TryGetValue(target.Key.Engine, out var disposal))
            {
                disposal = DisposeWorkerAsync(target.Key, scope, clock, null);
                engineDisposals[target.Key.Engine] = disposal;
            }

            return disposal;
        });
        await Task.WhenAll(
                targets.Select(
                    async (target, index) =>
                    {
                        await disposals[index].ConfigureAwait(false);
                        await FinishOneAsync(target.Key, scope, clock, target.Finish).ConfigureAwait(false);
                    }
                )
            )
            .ConfigureAwait(false);
        lock (_reservedByEngine)
        {
            _reservedByEngine.Clear();
        }

        lock (_allocationsByTarget)
        {
            _allocationsByTarget.Clear();
        }
    }

    /// <summary>
    /// The environment a worker starts with after prepare: <paramref name="prepared"/> on top of <paramref name="run"/>, where the run's own variables win a clash
    /// (upstream's <c>EnginePrepareResult.env</c> merged under the run's environment).
    /// </summary>
    public static IReadOnlyDictionary<string, string?> MergeWorkerEnv(
        IReadOnlyDictionary<string, string?> run,
        IReadOnlyDictionary<string, string> prepared
    )
    {
        var merged = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (name, value) in prepared)
        {
            merged[name] = value;
        }

        foreach (var (name, value) in run)
        {
            merged[name] = value;
        }

        return merged;
    }

    /// <summary><see cref="MergeWorkerEnv(IReadOnlyDictionary{string, string?}, IReadOnlyDictionary{string, string})"/> for what <see cref="PrepareAsync(IEngine, string, int, PrepareScope, CancellationToken, bool)"/> returned.</summary>
    public static IReadOnlyDictionary<string, string?> MergeWorkerEnv(
        IReadOnlyDictionary<string, string?> run,
        EnginePrepareResult<object> prepared
    ) => MergeWorkerEnv(run, EngineHandleBridge.EnvOf(prepared));

    /// <summary>The environment of this process, where a provider reads its token from when no one passes another.</summary>
    public static IReadOnlyDictionary<string, string?> ProcessEnvironment()
    {
        var env = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            env[(string)entry.Key] = entry.Value as string;
        }

        return env;
    }

    private static string PlatformOf(object engine) =>
        engine switch
        {
            EngineHandle handle => handle.Platform,
            IEngineDefinition definition => definition.Platform,
            _ => ((IEngine)engine).Platform,
        };

    private static TimeSpan CleanupLeft(FinishScope scope, Stopwatch clock) =>
        scope.CleanupTimeout > TimeSpan.Zero && scope.CleanupTimeout != Timeout.InfiniteTimeSpan
            ? TimeSpan.FromTicks(Math.Max((scope.CleanupTimeout - clock.Elapsed).Ticks, TimeSpan.TicksPerMillisecond))
            : Timeout.InfiniteTimeSpan;

    // The worker shutdown of one target's engine (upstream's EngineSessions.dispose).
    private static async Task DisposeWorkerAsync(
        TargetKey key,
        FinishScope scope,
        Stopwatch clock,
        EngineSessions? worker
    )
    {
        var (engine, targetName) = key;
        var platform = PlatformOf(engine);
        // Half the remaining budget, so the finish keeps the other half whatever the dispose does.
        var left = CleanupLeft(scope, clock);
        var disposeBudget = left == Timeout.InfiniteTimeSpan ? left : TimeSpan.FromTicks(left.Ticks / 2);
        if (engine is EngineHandle { Dispose: not null } disposable)
        {
            // The dispose is the worker-scoped instance's (upstream's EngineSessions.dispose), when the worker exists.
            if (worker is not null)
            {
                await worker.DisposeAsync(onFailure: scope.OnFailure).ConfigureAwait(false);
            }
            else
            {
                await new EngineSessions(
                    new EngineSessionsOptions
                    {
                        Handle = disposable,
                        TargetName = targetName,
                        RunId = scope.RunId,
                        CleanupTimeout = disposeBudget,
                        Start = new EngineStartOptions { TargetName = targetName, RunId = scope.RunId },
                    }
                ).DisposeUnstartedAsync(onFailure: scope.OnFailure).ConfigureAwait(false);
            }
        }
        else if (engine is Engine<object> && worker is not null)
        {
            // A v2 engine's worker is disposed with the run's own cleanup budget; what prepare provisioned is released by its finish.
            await worker.DisposeAsync(onFailure: scope.OnFailure).ConfigureAwait(false);
        }
        else if (engine is IDisposableEngine disposableEngine && !scope.SharesWorker)
        {
            await DisposeOneAsync(disposableEngine.DisposeAsync, platform, targetName, scope, disposeBudget)
                .ConfigureAwait(false);
        }
    }

    private static async Task FinishOneAsync(
        TargetKey key,
        FinishScope scope,
        Stopwatch clock,
        Func<EngineDisposeOptions, Task>? finish
    )
    {
        var (engine, targetName) = key;
        var label = $"finishing engine {PlatformOf(engine)} for target \"{targetName}\"";
        var bounded = scope.CleanupTimeout > TimeSpan.Zero && scope.CleanupTimeout != Timeout.InfiniteTimeSpan;
        TimeSpan Left() => CleanupLeft(scope, clock);

        // What the hosts that share an engine instance prepared is released by the last of them, whose finish sees every lease.
        // Upstream's v2 folds finish into the prepare result's dispose.
        if (scope.SharesWorker && engine is IEngine)
        {
            finish = null;
        }

        if (finish is null)
        {
            return;
        }

        var remaining = Left();
        using var budget = new CancellationTokenSource(remaining);
        Task? finishing = null;
        try
        {
            finishing = finish(
                new EngineDisposeOptions { Signal = budget.Token, Timeout = bounded ? remaining : scope.CleanupTimeout }
            );
            await finishing.WaitAsync(Left()).ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is TimeoutException || budget.IsCancellationRequested)
        {
            if (finishing is not null)
            {
                scope.Track?.Invoke(finishing);
                Observe(finishing);
            }

            // A hook that gave up on its token is a timeout too: the budget ended it, and what it held may still bill.
            scope.OnFailure(
                new EngineException(
                    "CLEANUP_TIMEOUT",
                    $"{label} timed out; what it held may stay billed until its own time limit",
                    cause
                )
            );
        }
        catch (Exception cause)
        {
            scope.OnFailure(
                ErrorSerializer.TranslateProvisioningError(cause, $" while {label}", CancellationToken.None)
            );
        }
    }

    /// <summary>
    /// The worker shutdown of one engine, with no reuse permission (upstream's <c>dispose</c> at worker shutdown). A failure or an overrun is reported
    /// to <see cref="FinishScope.OnFailure"/>, and the caller goes on to the finish either way.
    /// </summary>
    private static async Task DisposeOneAsync(
        Func<EngineDisposeContext, CancellationToken, Task> dispose,
        string platform,
        string targetName,
        FinishScope scope,
        TimeSpan budget
    )
    {
        var label = $"disposing engine {platform} for target \"{targetName}\"";
        using var cancel = new CancellationTokenSource(budget);
        Task? disposing = null;
        try
        {
            disposing = dispose(
                new EngineDisposeContext
                {
                    CleanupTimeout = budget,
                    Signal = cancel.Token,
                    ReuseSignal = null,
                },
                cancel.Token
            );
            await disposing.WaitAsync(budget).ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is TimeoutException || cancel.IsCancellationRequested)
        {
            if (disposing is not null)
            {
                scope.Track?.Invoke(disposing);
                Observe(disposing);
            }

            scope.OnFailure(
                new EngineException(
                    "CLEANUP_TIMEOUT",
                    $"{label} timed out; what its workers held may stay billed until its own time limit",
                    cause
                )
            );
        }
        catch (Exception cause)
        {
            // Upstream's engine-host lifecycle: a dispose failure is translated as an engine error, whose suffix names the wait only for the
            // engine codes that carry it (a plain error keeps its own message).
            scope.OnFailure(ErrorSerializer.TranslateEngineError(cause, $" while {label}"));
        }
    }

    /// <summary>A hook nobody awaits any more must not leave an unobserved fault behind.</summary>
    private static void Observe(Task task) =>
        _ = task.ContinueWith(
            static finished => finished.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
}
