// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// What a worker's engine sessions need: the engine, its target, and the worker's place in the run. Upstream's <c>EngineSessionsOptions</c>
/// (<c>run/engine-sessions.ts</c>). The port has no resolved config or target, so the budgets and the target's name come as values, and
/// <see cref="Start"/> is the app and environment the port's engines take on the attempt's start (upstream hands them to <c>init</c>).
/// </summary>
internal sealed record EngineSessionsOptions
{
    /// <summary>The target's engine. Upstream's <c>target.engine</c>.</summary>
    public IEngine? Engine { get; init; }

    /// <summary>
    /// The target's engine when it is an <see cref="EngineHandle"/>. Set this or <see cref="Engine"/>. Upstream's
    /// <c>target.engine</c>, which is always a handle.
    /// </summary>
    public EngineHandle? Handle { get; init; }

    /// <summary>
    /// The target's engine when it is an <see cref="Engine{TWorkerData}"/> (contract v2), which core starts and opens as it is, with no bridge.
    /// Set this, <see cref="Engine"/> or <see cref="Handle"/>. .NET-only name: upstream's <c>target.engine</c> is always this one.
    /// </summary>
    public Engine<object>? Definition { get; init; }

    /// <summary>
    /// This worker's entry of <see cref="EnginePrepareResult{TWorkerData}.Workers"/> for a <see cref="Definition"/>, handed to its start as
    /// <see cref="EngineStartOptions{TWorkerData}.Worker"/>. Null when <c>Prepare</c> returned none.
    /// </summary>
    public object? WorkerData { get; init; }

    /// <summary>The target's name. Upstream's <c>target.name</c>.</summary>
    public required string TargetName { get; init; }

    /// <summary>The id of the run. Upstream's <c>runId</c>.</summary>
    public required string RunId { get; init; }

    /// <summary>The budget of the engine's start and of restoring a session. Upstream's <c>config.launchTimeout</c>.</summary>
    public TimeSpan LaunchTimeout { get; init; } = Timeout.InfiniteTimeSpan;

    /// <summary>The budget of every cleanup call. Upstream's <c>config.cleanupTimeout</c>.</summary>
    public TimeSpan CleanupTimeout { get; init; } = Timeout.InfiniteTimeSpan;

    /// <summary>
    /// .NET-only: hears the failure of disposing a worker whose start outlived its launch budget, which happens after the start's own error was
    /// thrown. Upstream drops that failure, and has no channel for it. The failure is also kept in <see cref="EngineSessions.CollectedRunErrors"/>.
    /// </summary>
    public Action<Exception>? OnLateCleanupFailure { get; init; }

    /// <summary>
    /// .NET-only (#2341): the target's app, the project root, the worker's environment and whether it shows its surface, as
    /// <see cref="IEngine.StartAsync"/> takes them. Upstream's engines read them from <c>engineAppInfo(target.app)</c> and <c>init</c>.
    /// </summary>
    public required EngineStartOptions Start { get; init; }

    /// <summary>The <c>launch()</c> host this worker belongs to; see <see cref="EngineInitInfo.HostId"/>. Upstream's <c>hostId</c>.</summary>
    public string? HostId { get; init; }

    /// <summary>Whether the run asked for a visible surface. Upstream's <c>headed</c>.</summary>
    public bool Headed { get; init; }

    /// <summary>This worker's slot among the target's workers; see <see cref="EngineInitInfo.WorkerSlot"/>. Upstream's <c>workerSlot</c>.</summary>
    public int WorkerSlot { get; init; }

    /// <summary>This worker's environment, what prepare left in it included; see <see cref="EngineInitInfo.Env"/>. Upstream's <c>env</c>.</summary>
    public IReadOnlyDictionary<string, string?>? Env { get; init; }

    /// <summary>What the engine's <c>init</c> is told about the target's app. Upstream's <c>engineAppInfo(target.app)</c>.</summary>
    public EngineAppInfo? App { get; init; }

    /// <summary>The directory relative paths in the config resolve against. Upstream's <c>config.projectRoot</c>.</summary>
    public string? ProjectRoot { get; init; }

    /// <summary>Aborts the worker's engine init when the run is interrupted. Upstream's <c>interruptSignal</c>.</summary>
    public CancellationToken InterruptSignal { get; init; }

    /// <summary>Takes a progress line an engine hook logs. Upstream's <c>events.onNotice</c>, which gets the target and worker in front of the line; the port's notice sink names the target itself.</summary>
    public Action<string>? OnNotice { get; init; }

    /// <summary>Redacts a message before a run error keeps it. Upstream's run-wide redaction of <c>serializeError</c>.</summary>
    public Func<string, string>? Redact { get; init; }

    /// <summary>Opt-in phase timing collection for the worker's engine init, session launch and close. Upstream's <c>debug</c>.</summary>
    public DebugTrace? Debug { get; init; }

    /// <summary>The values of the config's services. Upstream's <c>services</c>.</summary>
    public ServiceValues? Services { get; init; }

    /// <summary>
    /// The engine-specific settings of the client this worker opens for, as upstream's <c>EngineStartOptions.overrides</c>.
    /// </summary>
    public object? Overrides { get; init; }

    /// <summary>
    /// Where the host reserves its place on the target's engine, so a worker's start sees the resource ids the run and its other live hosts reserved
    /// (upstream's <c>reserveHost</c> of <c>EngineHost</c>). Null starts a worker with no reservations reader.
    /// </summary>
    public ReserveHost? ReserveHost { get; init; }
}

/// <summary>
/// What one attempt's session opens with: the saved session to restore, and what the attempt captures: the video it records, and whether it
/// keeps a trace, which decides whether screens are taken at all. Upstream's <c>SessionPlan</c> (<c>run/engine-sessions.ts</c>), whose
/// <c>session</c> is a name in the run's store or a state a session holds, and whose <c>recordings</c> are <see cref="Video"/> and <see cref="Traced"/>.
/// </summary>
internal sealed record SessionPlan
{
    /// <summary>Hears why a run-wide video is skipped on a handle that records none. Upstream's <c>onVideoUnavailable</c>.</summary>
    public Action<string>? OnVideoUnavailable { get; init; }

    /// <summary>The name of a saved session in <see cref="Store"/>. Upstream's <c>session</c> as a string.</summary>
    public string? Session { get; init; }

    /// <summary>A state a session holds, handed back to a launch. Upstream's <c>session</c> as a <c>RestoredState</c>.</summary>
    public SavedSession? State { get; init; }

    /// <summary>The run's store, which <see cref="Session"/> names a session of. Upstream's <c>options.sessionStore</c>.</summary>
    public SessionStore? Store { get; init; }

    /// <summary>The identity a stored session is bound to. Upstream's <c>sessionIdentity</c>.</summary>
    public SessionIdentity? Identity { get; init; }

    /// <summary>The video the attempt records, or null for none. Upstream's <c>recordings.video</c>.</summary>
    public VideoRecording? Video { get; init; }

    /// <summary>Whether the attempt keeps a trace. Upstream's <c>recordings.trace !== undefined</c>.</summary>
    public bool Traced { get; init; }

    /// <summary>
    /// .NET-only: the attempt's start options as the session built them, for a worker that was started before the attempt (its own
    /// <see cref="EngineSessionsOptions.Start"/> only names the target and the run). Null: the worker's.
    /// </summary>
    public EngineStartOptions? Start { get; init; }

    /// <summary>
    /// The engine-specific settings for this client alone, as upstream's <c>SessionPlan.overrides</c>.
    /// </summary>
    public object? Overrides { get; init; }
}

/// <summary>What closing an attempt's session needs besides its verdict: the video it started. Upstream's <c>SessionClose</c>.</summary>
internal sealed record SessionClose(string AttemptId, ExecuteVideo? Video);

/// <summary>The slice of an attempt's record a session close reads and writes. Upstream's <c>ClosingRecord</c>.</summary>
internal sealed class ClosingRecord
{
    /// <summary>The verdict the caller has already reached.</summary>
    public required AttemptStatus Status { get; init; }

    /// <summary>Whether a cleanup the close ran failed.</summary>
    public bool CleanupFailed { get; set; }
}

/// <summary>
/// .NET-only (#2341): where the engine and the attempt report what they learn while the engine starts, before the attempt's scope exists.
/// Upstream's <c>launchSession</c> pushes to the session's own <c>appLog</c>, <c>screens</c>, <c>environment</c> and secrets ledger.
/// </summary>
internal sealed record EngineAttemptSinks
{
    public required Action<AppLogEntry> AppLog { get; init; }

    public required Action<string> Navigation { get; init; }

    /// <summary>
    /// Takes a request the engine reported, with whether the attempt is traced. Null: it becomes an app log line. Upstream's <c>network</c>
    /// case of <c>route</c> in <c>HandleSession</c>.
    /// </summary>
    public Action<EngineEvent.Network, bool>? Network { get; init; }

    public required Action<IReadOnlyDictionary<string, string>> Environment { get; init; }

    /// <summary>Keeps a download the app finished in the report; null until the attempt's scope exists.</summary>
    public Func<EngineDownload, Task>? Download { get; init; }

    /// <summary>Takes the screen an action left for the attempt's trace; used when the plan is traced.</summary>
    public Action<Observation>? Screen { get; init; }

    /// <summary>Takes a line of progress the engine reports after it started (<c>notice</c>); a program's <c>OnEvent</c> hears it. Null hears nothing.</summary>
    public Action<string>? Notice { get; init; }

    /// <summary>Hears a failure on a path no call awaited (<c>error</c>), after <see cref="Pending"/> took it; a program's <c>OnEvent</c> hears it. Null hears nothing.</summary>
    public Action<Exception>? Failure { get; init; }

    /// <summary>
    /// Takes a download that could not be kept; the attempt fails with it when it settles, apart from <see cref="Pending"/>. Upstream's
    /// <c>unkeptDownloads</c>.
    /// </summary>
    public Action<Exception>? UnkeptDownload { get; init; }

    /// <summary>
    /// The failures the engine reported as <c>error</c> events that nothing threw yet: a step throws each, and the settle what no step took.
    /// .NET-only placement: upstream's <c>HandleSession</c> owns it, where the port opens the handle before it builds the session.
    /// </summary>
    public PendingErrors Pending { get; init; } = new();

    /// <summary>The secret values the engine registers while it starts, with the ones a restored session learned.</summary>
    public required List<(string Name, string Value)> Ledger { get; init; }
}

/// <summary>
/// What <see cref="EngineSessions.LaunchSessionAsync"/> opens. <see cref="Target"/> is upstream's <c>TargetSession</c>; <see cref="Handle"/> is the
/// <see cref="EngineSessionHandle"/> the target drives (upstream's <c>HandleSession</c> holds it), which declares the engine's pointer actions,
/// keyboard dismissal and <see cref="EngineSessionHandle.Extend"/>. <see cref="Starter"/> and <see cref="Engine"/> are .NET-only (#2341) and null for
/// an <see cref="Engine{TWorkerData}"/>: the in-tree handle whose <c>StartAttempt</c>, <c>SettleAttempt</c>, <c>EndAttempt</c>, <c>Members</c> and
/// <c>Fixtures</c> own the attempt, and the engine session the port's harness still drives beside the target.
/// </summary>
internal sealed record LaunchedSession(
    EngineHandle? Starter,
    ITargetSession Target,
    IEngineSession? Engine,
    EngineSessionHandle Handle,
    SessionRecordings Recordings,
    ExecuteVideo? Video,
    PendingErrors Pending
)
{
    /// <summary>
    /// Where the engine's app log lines go while the session is in use: the session that launched it routes them to its own recorder, and a serial
    /// group's member routes them to its own while it runs (upstream's <c>session.appLog.route</c> of <c>runAttempt</c>).
    /// </summary>
    internal AppLogRoute? AppLog { get; set; }
}

/// <summary>
/// The engine side of one worker: the engine's init and dispose, and each attempt's session from launch to close. Upstream's <c>EngineSessions</c>
/// (<c>run/engine-sessions.ts</c>). The harness's runner and the <c>launch()</c> host drive it directly. The engine's <c>init</c> and <c>dispose</c> are
/// those of its <see cref="EngineHandle"/>; an in-tree <see cref="IEngine"/> has neither here (it goes with <c>IEngine</c>).
/// </summary>
internal sealed class EngineSessions
{
    private readonly EngineSessionsOptions _options;
    private readonly List<ReportError> _runErrors = [];
    private readonly object _initGate = new();
    private readonly DebugTrace _debug;
    private readonly ServiceValues? _services;

    // Memoized for the worker's lifetime, failure included.
    private Task<EngineWorker>? _worker;
    private bool _workerFailed;
    private Engine<object>? _engine;

    // A start or an open its budget or a cancel abandoned, until what it returns is disposed of: the worker's end waits for them. Upstream's `acquisition`.
    private Task? _acquisition;
    private readonly System.Collections.Concurrent.ConcurrentBag<Task> _lateHandles = [];
    private bool _needsReplacement;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, AttemptOpening> _openings = new();

    public EngineSessions(EngineSessionsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
        _debug = options.Debug ?? DebugTrace.Off;
        _services = options.Services;
    }

    /// <summary>The target's name. Upstream's <c>target.name</c>.</summary>
    public string TargetName => _options.TargetName;

    /// <summary>Run-level errors recorded so far, in order. Upstream's <c>collectedRunErrors</c>.</summary>
    public IReadOnlyList<ReportError> CollectedRunErrors()
    {
        lock (_runErrors)
        {
            return [.. _runErrors];
        }
    }

    /// <summary>
    /// Whether another attempt on this worker can end differently. False once the engine failed to boot: the failure is memoized, so a retry would
    /// only record it again. Upstream's <c>canRetry</c>.
    /// </summary>
    public bool CanRetry => !Volatile.Read(ref _workerFailed);

    /// <summary>
    /// Whether an open was abandoned while the engine still ran it, so the worker's isolation is uncertain and a standalone host opens no other
    /// context on it. Upstream's <c>needsReplacement</c>.
    /// </summary>
    public bool NeedsReplacement => Volatile.Read(ref _needsReplacement);

    /// <summary>
    /// Starts the engine's worker scope once per worker, before the first session. Boot work is bounded by the launch timeout but never charged
    /// against a step budget. Memoized for the worker's lifetime, failure included: an engine that could not boot fails every attempt on this worker
    /// with the same cause. The scope outlives any single attempt, so it aborts on <see cref="EngineSessionsOptions.InterruptSignal"/>, not on one
    /// test's deadline. Upstream's <c>startWorkerOnce</c>.
    /// </summary>
    public Task<EngineWorker> StartWorkerOnceAsync()
    {
        lock (_initGate)
        {
            if (_worker is null)
            {
                var engine = _engine ??= _options.Definition ?? Bridge();
                _worker = StartAsync(engine);
                _ = _worker.ContinueWith(
                    _ => Volatile.Write(ref _workerFailed, true),
                    CancellationToken.None,
                    TaskContinuationOptions.NotOnRanToCompletion | TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );
            }

            return _worker;
        }
    }

    private string EngineName => _options.Definition?.Name ?? _options.Engine?.Name ?? _options.Handle!.Name;

    // .NET-only, temporary: the in-tree engine as the Engine<object> core starts (see EngineHandleBridge.ToEngine).
    private Engine<object> Bridge() =>
        EngineHandleBridge.ToEngine(
            _options.Engine?.Name ?? _options.Handle!.Name,
            _options.Engine?.Version ?? _options.Handle!.Version,
            _options.Engine?.Platform ?? _options.Handle!.Platform,
            _options.Handle,
            _options.Engine,
            new BridgeStart(_options.RunId, _options.TargetName)
            {
                HostId = _options.HostId,
                WorkerSlot = _options.WorkerSlot,
                Env = _options.Env,
            },
            attemptId => _openings[attemptId]
        );

    private async Task<EngineWorker> StartAsync(Engine<object> engine)
    {
        // Who owns the started worker is decided once: the lifecycle's caller takes it (Transferred), or whoever finds it abandoned disposes it.
        var ownership = new StartOwnership();
        try
        {
            var worker = await _debug
                .Time("engine.start", () =>
                    Lifecycle(
                        "starting engine " + engine.Name,
                        _options.LaunchTimeout,
                        "launch",
                        _options.InterruptSignal,
                        signal =>
                        {
                            var acquisition = AcquireAsync(signal);
                            _acquisition = acquisition;
                            return acquisition;
                        }
                    )
                )
                .ConfigureAwait(false);
            // Only the catch below abandons a start, so the transfer of a start that returned cannot lose.
            ownership.TryTransfer();
            return worker;

            async Task<EngineWorker> AcquireAsync(CancellationToken signal)
            {
                var started = await EngineManifest
                    .StartAsync(
                        engine,
                        new EngineStartOptions<object>
                        {
                            App = _options.App,
                            Env = _options.Env ?? _options.Start.Env,
                            ProjectRoot = _options.ProjectRoot,
                            Worker = _options.WorkerData,
                            Headed = _options.Headed,
                            Overrides = _options.Overrides,
                            GetReservedResources = _options.ReserveHost is { } reserveHost
                                ? async signal =>
                                {
                                    var reservation = reserveHost(engine.Name, _options.TargetName);
                                    try
                                    {
                                        return (
                                            await HostReservations
                                                .AvailabilityAsync(reservation, engine.Name, signal)
                                                .ConfigureAwait(false)
                                        ).ReservedResources;
                                    }
                                    finally
                                    {
                                        reservation.Release();
                                    }
                                }
                                : null,
                            Signal = signal,
                            OnEvent = notice => _options.OnNotice?.Invoke(notice.Message),
                        }
                    )
                    .ConfigureAwait(false);
                ownership.Retain(started);

                // A start that outlived its budget or an interrupt: the lifecycle already failed, and no one else disposes it.
                if (signal.IsCancellationRequested || ownership.Abandoned)
                {
                    await DisposeAbandonedAsync(ownership).ConfigureAwait(false);
                    signal.ThrowIfCancellationRequested();
                }

                return started;
            }
        }
        catch
        {
            // The lifecycle failed (its budget ran out, or a caller cancelled) while the start may have completed: a retained worker nobody took is
            // disposed here, once. One that is still starting is disposed by its own continuation, which sees the abandonment.
            ownership.Abandon();
            await DisposeAbandonedAsync(ownership).ConfigureAwait(false);
            throw;
        }
    }

    private async Task DisposeAbandonedAsync(StartOwnership ownership)
    {
        if (ownership.TakeForDispose() is { } worker)
        {
            await DisposeStartedAsync(worker).ConfigureAwait(false);
        }
    }

    /// <summary>.NET-only: the exactly-once decision of who owns a started worker, the caller that takes it or the one that disposes it.</summary>
    private sealed class StartOwnership
    {
        // 0: undecided, 1: transferred to the caller, 2: abandoned.
        private int _state;
        private int _disposed;
        private EngineWorker? _worker;

        public bool Abandoned => Volatile.Read(ref _state) == 2;

        public void Retain(EngineWorker worker) => Volatile.Write(ref _worker, worker);

        public bool TryTransfer() => Interlocked.CompareExchange(ref _state, 1, 0) == 0;

        public void Abandon() => Interlocked.CompareExchange(ref _state, 2, 0);

        /// <summary>The retained worker, once and only when the caller did not take it.</summary>
        public EngineWorker? TakeForDispose()
        {
            if (Volatile.Read(ref _state) == 1 || Volatile.Read(ref _worker) is not { } worker)
            {
                return null;
            }

            return Interlocked.Exchange(ref _disposed, 1) == 0 ? worker : null;
        }
    }

    private async Task DisposeStartedAsync(EngineWorker worker)
    {
        using var cleanup = new CancellationTokenSource();
        if (Bounded(_options.CleanupTimeout))
        {
            cleanup.CancelAfter(_options.CleanupTimeout);
        }

        try
        {
            await worker
                .Dispose(new EngineDisposeOptions { Signal = cleanup.Token, Timeout = _options.CleanupTimeout })
                .ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Nobody else disposes it, and the start's own failure is the one thrown.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            lock (_runErrors)
            {
                _runErrors.Add(
                    ReportError.Of(ErrorSerializer.Serialize(cause, _options.ProjectRoot, _options.Redact), "cleanup")
                );
            }

            // The host hears this failure because the start's own error, if any, was thrown already; a host's callback never changes the outcome.
            try
            {
                _options.OnLateCleanupFailure?.Invoke(cause);
            }
#pragma warning disable CA1031 // A host callback that throws must not replace the start's outcome.
            catch (Exception callbackFailure)
#pragma warning restore CA1031
            {
                lock (_runErrors)
                {
                    _runErrors.Add(
                        ReportError.Of(
                            ErrorSerializer.Serialize(callbackFailure, _options.ProjectRoot, _options.Redact),
                            "cleanup"
                        )
                    );
                }
            }
        }
    }

    /// <summary>
    /// Disposes the worker scope at worker end of life, bounded by the cleanup budget. A worker that never started, or failed to, holds nothing.
    /// A failure is a run error, and <paramref name="onFailure"/> (.NET-only) hears it too. Upstream's <c>dispose</c>.
    /// </summary>
    public async Task DisposeAsync(CancellationToken? reuseSignal = null, Action<Exception>? onFailure = null)
    {
        if (_worker is not { } started)
        {
            return;
        }

        EngineWorker worker;
        try
        {
            worker = await started.ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A worker that failed to start holds nothing, once a start still running has disposed of what it returned.
        catch (Exception)
#pragma warning restore CA1031
        {
            if (_acquisition is { } acquisition)
            {
                await WaitForAbandonedAsync(acquisition, onFailure).ConfigureAwait(false);
            }

            return;
        }

        if (!_lateHandles.IsEmpty)
        {
            await WaitForAbandonedAsync(Task.WhenAll(_lateHandles), onFailure).ConfigureAwait(false);
        }

        await DisposeWithinBudgetAsync(worker.Dispose, "disposing the engine worker", reuseSignal, onFailure)
            .ConfigureAwait(false);
    }

    /// <summary>Waits, within the cleanup budget, for an abandoned start or open to end; one still running then is a cleanup failure.</summary>
    private Task WaitForAbandonedAsync(Task abandoned, Action<Exception>? onFailure) =>
        DisposeWithinBudgetAsync(
            async options =>
            {
                await abandoned.WaitAsync(options.Signal).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                // Its own failure was the launch's; only running out of budget is one here.
                options.Signal.ThrowIfCancellationRequested();
            },
            "waiting for what the engine still opens",
            null,
            onFailure
        );

    /// <summary>Disposes the handle an abandoned open returns after all, so it does not stay open. Upstream's <c>createHandleSession</c> close.</summary>
    private async Task DisposeLateHandleAsync(Task<EngineSessionHandle> opening)
    {
        EngineSessionHandle handle;
        try
        {
            handle = await opening.ConfigureAwait(false);
        }
#pragma warning disable CA1031 // An open that failed holds nothing, and the launch already failed.
        catch (Exception)
#pragma warning restore CA1031
        {
            return;
        }

        if (handle?.Dispose is { } dispose)
        {
            await DisposeWithinBudgetAsync(dispose, "disposing the handle", null, _options.OnLateCleanupFailure)
                .ConfigureAwait(false);
        }
    }

    /// <summary>
    /// .NET-only: disposes the engine handle of a worker nobody started (the run's prepare failed first), as the in-tree handle's own dispose, within
    /// the cleanup budget. Starting a worker would run the handle's <c>Init</c> during teardown, with no budget of its own.
    /// </summary>
    public Task DisposeUnstartedAsync(Action<Exception>? onFailure = null)
    {
        if (_worker is not null || _options.Handle?.Dispose is not { } dispose)
        {
            return Task.CompletedTask;
        }

        return DisposeWithinBudgetAsync(
            options =>
                dispose(
                    new EngineDisposeContext
                    {
                        CleanupTimeout = _options.CleanupTimeout,
                        Signal = options.Signal,
                        ReuseSignal = options.ReuseSignal,
                    }
                ),
            "disposing the engine",
            null,
            onFailure
        );
    }

    private async Task DisposeWithinBudgetAsync(
        Func<EngineDisposeOptions, Task> dispose,
        string label,
        CancellationToken? reuseSignal,
        Action<Exception>? onFailure
    )
    {
        try
        {
            await Lifecycle(label, _options.CleanupTimeout, "cleanup", CancellationToken.None, signal => dispose(
                        new EngineDisposeOptions
                        {
                            Timeout = _options.CleanupTimeout,
                            Signal = signal,
                            ReuseSignal = reuseSignal,
                        }
                    ))
                .ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A failed dispose is a run error; the worker's end goes on.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            lock (_runErrors)
            {
                _runErrors.Add(
                    ReportError.Of(ErrorSerializer.Serialize(cause, _options.ProjectRoot, _options.Redact), "cleanup")
                );
            }

            onFailure?.Invoke(cause);
        }
    }

    /// <summary>
    /// Starts one attempt on the engine, restores the planned session, and starts the planned video. A launch that fails ends what it opened;
    /// <paramref name="onCleanupFailure"/> hears when that fails too, and the launch's own error is still the one thrown. Upstream's
    /// <c>launchSession</c>.
    /// </summary>
    public async Task<LaunchedSession> LaunchSessionAsync(
        SessionPlan plan,
        string attemptId,
        string artifactsDir,
        EngineAttemptSinks sinks,
        CancellationToken signal,
        Action<Exception>? onCleanupFailure = null
    )
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(sinks);
        var engine = _options.Engine;
        var handle = _options.Handle;
        var definition = _options.Definition;
        if (new object?[] { engine, handle, definition }.Count(set => set is not null) != 1)
        {
            throw new ArgumentException("Set exactly one of Engine, Handle and Definition.", nameof(_options));
        }

        var restoring = plan.State is not null || plan.Session is not null;
        var engineName = EngineName;
        // The handle's own members are the source when there is no in-tree engine; an engine of contract v2 declares them on the session handle it
        // opens, read once it is open.
        var hasState = engine?.Capabilities.HasFlag(EngineCapabilities.State) ?? handle?.State is not null;
        var hasVideo = engine?.Capabilities.HasFlag(EngineCapabilities.Video)
            ?? handle?.Artifacts?.StartVideo is not null;

        // The target's app.basicAuth, resolved before the engine starts: a password provider is user code, bounded like the
        // start it feeds by the launch budget, and its plaintext and base64 forms are registered for redaction under their
        // secret's name before the engine sees them. Upstream's resolveBasicAuth in worker-engine.ts.
        var start = plan.Start ?? _options.Start;
        if (start.BasicAuth is not null)
        {
            start = await Launch("resolving app.basicAuth", signal, token =>
                    ResolveBasicAuthAsync(start, sinks.Ledger, token)
                )
                .ConfigureAwait(false);
        }

        // The attempt's start, as the engine reads it while it opens: the sinks it reports to, and where its screens go once the target exists.
        var opening = new AttemptOpening
        {
            AttemptId = attemptId,
            ArtifactsDir = artifactsDir,
            Start = start,
            Sinks = sinks,
            Traced = plan.Traced,
            OnTiming = _debug.Enabled ? _debug.Record : null,
            ResolveSecret = (secret, options, token) => ResolveEngineSecretAsync(secret, options, sinks.Ledger, token),
        };
        _openings[attemptId] = opening;
        ITargetSession? target = null;
        EngineSessionHandle? sessionHandle = null;
        Task<EngineSessionHandle>? pending = null;
        var openSignal = CancellationToken.None;
        opening.Screen = snapshot => target?.Screens.Push(snapshot);
        try
        {
            var worker = await StartWorkerOnceAsync().ConfigureAwait(false);
            sessionHandle = await Launch("opening a session on engine " + engineName, signal, launchSignal => pending =
                        worker.Open(
                            new EngineOpenOptions
                            {
                                AttemptId = attemptId,
                                BasicAuth = start.BasicAuth,
                                Overrides = plan.Overrides,
                                ActionTimeout = start.ActionTimeout,
                                Traced = plan.Traced,
                                OnTiming = opening.OnTiming,
                                OnEvent = Route(sinks, opening, plan.Traced),
                                Signal = openSignal = launchSignal,
                            }
                        ))
                .ConfigureAwait(false);
            var started = opening.Started;
            if (definition is not null)
            {
                hasState = sessionHandle.Storage is { Get: not null, Set: not null };
                hasVideo = sessionHandle.Artifacts?.StartVideo is not null;
            }
            target = await EngineSessionFactory
                .OpenEngineSessionAsync(
                    new EngineSessionOptions
                    {
                        Engine = sessionHandle,
                        EngineName = engineName,
                        TargetName = TargetName,
                        Traced = plan.Traced,
                        ArtifactsDir = artifactsDir,
                        Redact = text => Redactor.For(sinks.Ledger.ToArray()).Redact(text),
                        Pending = sinks.Pending,
                        OnEnvironment = sinks.Environment,
                    },
                    TimeProvider.System,
                    signal
                )
                .ConfigureAwait(false);
            if (restoring)
            {
                // Session restore rides the storage the handle declared; the handle is open by now, so the catch below ends it.
                if (!hasState)
                {
                    throw new ConfigurationException(
                        "UNSUPPORTED_CAPABILITY",
                        $"target \"{TargetName}\" has no engine storage capability for session restore: the handle engine {engineName} opened declares no storage"
                    );
                }

                var saved = plan.State
                    ?? await Launch("loading the session", signal, launchSignal =>
                            plan.Store!.LoadAsync(plan.Session!, plan.Identity!, launchSignal)
                        )
                        .ConfigureAwait(false);

                // Checked again immediately before the engine restores it: a Blob that expired while the engine prepared is refused here.
                saved.Check?.Invoke();

                // The values the saving session learned come back with its state, so a stored value the app echoes is redacted here too.
                sinks.Ledger.AddRange(saved.Secrets.Where(secret => !sinks.Ledger.Contains(secret)));
                // The process ledger learns them too, so a restore failure quoting one is sanitized at the launch boundary, as a resolved secret's is.
                foreach (var (secretName, secretValue) in saved.Secrets)
                {
                    Secrecy.Learned(secretName, secretValue);
                }
                await LaunchStep("restoring the session", signal, launchSignal =>
                        target.RestoreState!(
                            saved.State,
                            OperationContext.DiagnosticCall(Operation(attemptId, launchSignal))
                        )
                    )
                    .ConfigureAwait(false);
            }

            // A video a target or a test set needs a handle that records one; a run-wide or default mode skips a handle that does not.
            var planned = ExecuteVideo.Supported(plan.Video, hasVideo, TargetName, engineName, plan.OnVideoUnavailable);
            // A required video's failure fails the launch; a default one's is swallowed.
            var recordings = Recordings.SessionRecordings(target, TargetName);
            var video = await ExecuteVideo
                .StartAsync(planned, recordings, artifactsDir, _options.LaunchTimeout, signal)
                .ConfigureAwait(false);
            return new LaunchedSession(
                opening.Starter,
                target,
                started,
                sessionHandle,
                recordings,
                video,
                sinks.Pending
            );
        }
        catch
        {
            // An open the launch's budget or a cancel cut off (not one that failed by itself) may still hold its slot.
            if (sessionHandle is null && pending is not null && openSignal.IsCancellationRequested)
            {
                // A caller's cancel waits for the open to end, as upstream's lifecycle does, so one that stops when told retires nothing.
                if (signal.IsCancellationRequested && Bounded(_options.CleanupTimeout))
                {
                    await ((Task)pending.WaitAsync(_options.CleanupTimeout)).ConfigureAwait(
                        ConfigureAwaitOptions.SuppressThrowing
                    );
                }

                if (!pending.IsCompleted)
                {
                    Volatile.Write(ref _needsReplacement, true);
                }

                // The in-tree bridge's starter ends its own attempt below.
                if (opening.Starter is null)
                {
                    _lateHandles.Add(DisposeLateHandleAsync(pending));
                }
            }

            // The attempt's isolation is open, or a timed-out start may still open it: end it within the cleanup budget, or the retry opens a
            // second one.
            try
            {
                if (opening.Starter is not null || sessionHandle is not null)
                {
                    await EndAttemptAsync(opening.Starter, target, attemptId, sessionHandle).ConfigureAwait(false);
                }
            }
#pragma warning disable CA1031 // Reported to the host, which retires itself; the launch's own error is the one thrown.
            catch (Exception cleanupFailure)
#pragma warning restore CA1031
            {
                onCleanupFailure?.Invoke(CleanupError(cleanupFailure));
            }

            throw;
        }
        finally
        {
            _openings.TryRemove(attemptId, out _);
        }
    }

    /// <summary>
    /// Collects a failure the engine holds from a path no step awaited, within the cleanup budget. The error is the test's, thrown as it was so
    /// its code is kept. The flush is skipped while a failure waits, and the first failure reported comes before one the flush threw
    /// (<see cref="ITargetSession.SettleAsync"/>). Upstream's <c>settleAttempt</c>.
    /// </summary>
    public async Task SettleAttemptAsync(LaunchedSession launched, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(launched);
        // A settle the budget cut off stops, so it never drains a failure the attempt's close still reads.
        using var cut = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var settling = SettleCoreAsync(launched, cut.Token);
        try
        {
            await (
                Bounded(_options.CleanupTimeout)
                    ? settling.WaitAsync(_options.CleanupTimeout, cancellationToken)
                    : settling
            ).ConfigureAwait(false);
        }
        catch (TimeoutException ex) when (!settling.IsCompleted)
        {
            // Only the wait timing out: a TimeoutException a handler threw (a Playwright timeout) is the engine-to-session adapter's ENGINE_FAILURE, not this.
            await cut.CancelAsync().ConfigureAwait(false);
            throw new EngineException("CLEANUP_TIMEOUT", "settling the attempt timed out", ex);
        }
    }

    private async Task SettleCoreAsync(LaunchedSession launched, CancellationToken cancellationToken)
    {
        Exception? flushed = null;
        // The target's own handle flushes when it carries the settle; the starter's does when the handle is bound to the started session.
        if (launched.Handle.Flush is null && launched.Starter?.SettleAttempt is { } settle && !launched.Pending.Waiting)
        {
            try
            {
                await settle(new EngineCleanupContext(cancellationToken, CleanupBudget())).ConfigureAwait(false);
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                flushed = cause;
            }
        }

        await launched
            .Target.SettleAsync(OperationContext.Test with { Signal = cancellationToken, Timeout = BoundedOrNull() })
            .ConfigureAwait(false);
        if (flushed is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(flushed).Throw();
        }
    }

    private TimeSpan? BoundedOrNull() => Bounded(_options.CleanupTimeout) ? _options.CleanupTimeout : null;

    /// <summary>
    /// Ends one attempt's isolation within the cleanup budget; the session's secrets are its own again from here. A close that outlives the
    /// budget fails with <c>ENVIRONMENT_UNAVAILABLE</c>. Upstream's <c>endAttempt</c>.
    /// </summary>
    public Task EndAttemptAsync(LaunchedSession launched, string attemptId)
    {
        ArgumentNullException.ThrowIfNull(launched);
        return EndAttemptAsync(launched.Starter, launched.Target, attemptId, launched.Handle);
    }

    private async Task EndAttemptAsync(
        EngineHandle? starter,
        ITargetSession? session,
        string attemptId,
        EngineSessionHandle? opened = null
    )
    {
        // The engine's end runs whatever the target's close did, so one throw never leaves the engine running.
        Exception? failure = null;
        try
        {
            if (session is not null)
            {
                await session
                    .CloseAsync(Operation(attemptId, CancellationToken.None, _options.CleanupTimeout))
                    .ConfigureAwait(false);
            }
        }
#pragma warning disable CA1031 // Rethrown once the engine has ended.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            failure = ex;
        }

        try
        {
            // The target session's close ends its own engine once; the worker ends only what that close did not.
            if (starter is null)
            {
                // An engine of contract v2 has no starter: a handle no target session closed is disposed here, once.
                if (session is null && opened?.Dispose is { } disposeHandle)
                {
                    using var cleanup = new CancellationTokenSource();
                    if (Bounded(_options.CleanupTimeout))
                    {
                        cleanup.CancelAfter(_options.CleanupTimeout);
                    }

                    await disposeHandle(new EngineDisposeOptions { Signal = cleanup.Token, Timeout = BoundedOrNull() })
                        .ConfigureAwait(false);
                }
            }
            else if (!EngineSessionFactory.ClosingEnds(session, starter) && starter.EndAttempt is { } end)
            {
                await end(new EngineCleanupContext(CancellationToken.None, CleanupBudget()) { AttemptId = attemptId })
                    .ConfigureAwait(false);
            }
        }
#pragma warning disable CA1031 // Normalized as the session adapter normalizes an attempt end, and reported once the target's close has had its say.
        catch (Exception ex) when (ex is not (OperationCanceledException or E2EException))
#pragma warning restore CA1031
        {
            failure ??= new EngineException(
                EngineErrorCodes.EngineFailure,
                $"attempt end failed: {ex.Message}",
                retryable: false,
                ex
            );
        }
#pragma warning disable CA1031 // The target's own failure, when there is one, is the first to report.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            failure ??= ex;
        }

        if (failure is null)
        {
            return;
        }

        // The engine's own failure is thrown as it was; a close that outlives the budget is the one the port names.
        if (failure is TimeoutException or EngineException { Code: "CLEANUP_TIMEOUT" })
        {
            throw new EngineException(
                "ENVIRONMENT_UNAVAILABLE",
                "The engine did not shut down within the cleanup timeout ("
                    + Milliseconds(_options.CleanupTimeout)
                    + " ms).",
                failure
            );
        }

        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
    }

    /// <summary>
    /// Finalizes the video, then ends the attempt with a fresh cleanup budget. The caller has classified the attempt by now:
    /// <see cref="ClosingRecord.Status"/> decides whether an <c>on-failure</c> recording is kept. A recording the test left running is stopped
    /// and kept first, and a failure in any step is a cleanup failure pushed to <paramref name="secondaryErrors"/>. The video's own failure is
    /// returned. <paramref name="beforeEnd"/> is .NET-only: it settles what the test opened beside its own attempt (upstream does so in
    /// <c>guest-steps</c>), before the engine goes. Upstream's <c>closeSession</c>.
    /// </summary>
    public async Task<Exception?> CloseSessionAsync(
        LaunchedSession launched,
        SessionClose close,
        ClosingRecord record,
        IArtifactSink? artifactSink,
        List<Exception> secondaryErrors,
        Func<Task>? beforeEnd = null
    )
    {
        ArgumentNullException.ThrowIfNull(launched);
        ArgumentNullException.ThrowIfNull(close);
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(secondaryErrors);
        Exception? videoFailure = null;
        await StopRunningRecordingAsync(launched.Recordings, close.AttemptId, record, artifactSink, secondaryErrors)
            .ConfigureAwait(false);
        if (close.Video is { } video)
        {
            try
            {
                await video.StopAsync(record.Status, _options.CleanupTimeout, artifactSink).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // The engine is released first, then this is rethrown.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                videoFailure = ex;
                record.CleanupFailed = true;
                secondaryErrors.Add(
                    ErrorSerializer.TranslateProvisioningError(ex, " while stopping the video", CancellationToken.None)
                );
            }
        }

        if (beforeEnd is not null)
        {
            await beforeEnd().ConfigureAwait(false);
        }

        try
        {
            await EndAttemptAsync(launched, close.AttemptId).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Recorded for the report, then rethrown.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            record.CleanupFailed = true;
            secondaryErrors.Add(CleanupError(ex));
            throw;
        }

        return videoFailure;
    }

    /// <summary>
    /// Stops a recording the test started with <c>Screen.StartRecordingAsync</c> and left running, within the cleanup budget, and keeps it as the
    /// attempt's artifact. One that cannot be finalized is a cleanup failure. Upstream's <c>stopRunningRecording</c>.
    /// </summary>
    private async Task StopRunningRecordingAsync(
        SessionRecordings recordings,
        string attemptId,
        ClosingRecord record,
        IArtifactSink? artifactSink,
        List<Exception> secondaryErrors
    )
    {
        if (!recordings.SpanRunning || artifactSink is null)
        {
            return;
        }

        try
        {
            using var cleanup = new CancellationTokenSource();
            if (Bounded(_options.CleanupTimeout))
            {
                cleanup.CancelAfter(_options.CleanupTimeout);
            }

            // Like the attempt's video, the recording belongs to the attempt: no step links it.
            await recordings
                .StopSpanAsync(
                    artifactSink,
                    Operation(
                        attemptId,
                        cleanup.Token,
                        Bounded(_options.CleanupTimeout) ? _options.CleanupTimeout : null
                    ),
                    cleanup.Token
                )
                .ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A recording that cannot be finalized is a cleanup failure, and the rest of the teardown goes on.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            record.CleanupFailed = true;
            secondaryErrors.Add(
                ErrorSerializer.TranslateProvisioningError(ex, " while stopping the recording", CancellationToken.None)
            );
        }
    }

    /// <summary>
    /// The target's <c>app.basicAuth</c> with its password's plaintext, registered for the session's redaction before the engine
    /// sees it, with the base64 <c>username:password</c> an <c>Authorization</c> header carries (padded and unpadded) under the same
    /// name. A plain password registers as <c>&lt;target&gt;.basicAuth.password</c>; a handle under the name it holds. Upstream's
    /// <c>resolveBasicAuth</c> in <c>run/worker-engine.ts</c>.
    /// </summary>
    private async Task<EngineStartOptions> ResolveBasicAuthAsync(
        EngineStartOptions start,
        List<(string Name, string Value)> ledger,
        CancellationToken cancellationToken
    )
    {
        var declared = start.BasicAuth!;
        string name;
        string plaintext;
        if (declared.Password is Secret secret)
        {
            name = secret.Name;
            plaintext = await Secrecy.ResolveSecretValueAsync(secret, ledger, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            name = TargetApps.BasicAuthSecretName(TargetName);
            plaintext = (string)declared.Password;
            Secrecy.RegisterDerivedSecrets(name, [plaintext], ledger);
        }

        Secrecy.RegisterDerivedSecrets(name, WebDefinition.AuthRedactions(declared.Username, plaintext), ledger);
        return start.WithBasicAuth(new EngineBasicAuth(declared.Username, plaintext));
    }

    /// <summary>
    /// The plaintext of a secret the target's engine declared, for an option it hands the app. Registered for the
    /// session's redaction with every value the engine derives from it under the same name. Upstream's <c>resolveEngineSecret</c>.
    /// </summary>
    private async Task<string> ResolveEngineSecretAsync(
        Secret? secret,
        ResolveSecretOptions? options,
        List<(string Name, string Value)> ledger,
        CancellationToken cancellationToken
    )
    {
        var engineName = EngineName;
        IReadOnlyList<Secret> declaredSecrets = _options.Definition?.Secrets
            ?? _options.Engine?.Secrets
            ?? _options.Handle?.Secrets
            ?? [];
        if (
            secret is null
            || !declaredSecrets.Any(declared => string.Equals(declared.Name, secret.Name, StringComparison.Ordinal))
        )
        {
            var asked = secret is null ? "a value that is not a Secrets.Get handle" : "\"" + secret.Name + "\"";
            throw new ConfigurationException(
                "SECRET_UNAVAILABLE",
                "engine " + engineName + " asked for secret " + asked + ", which it did not declare in its secrets"
            );
        }

        var plaintext = await Secrecy.ResolveSecretValueAsync(secret, ledger, cancellationToken).ConfigureAwait(false);
        Secrecy.RegisterDerivedSecrets(
            secret.Name,
            await Secrecy.DeriveAsync(options, plaintext).ConfigureAwait(false),
            ledger
        );
        return plaintext;
    }

    /// <summary>
    /// Runs one launch call within the launch budget. The signal handed to <paramref name="run"/> follows <paramref name="parent"/>. A budget that
    /// runs out fails with <c>ENVIRONMENT_UNAVAILABLE</c>, a caller's cancel stays a cancel, and whatever the engine threw outside its contract is
    /// an infrastructure <c>ENGINE_FAILURE</c>. Upstream's <c>lifecycle</c> (<c>LAUNCH_TIMEOUT</c>).
    /// </summary>
    private Task<T> Launch<T>(string label, CancellationToken parent, Func<CancellationToken, Task<T>> run) =>
        Lifecycle(label, _options.LaunchTimeout, "launch", parent, run);

    /// <summary>
    /// <see cref="Launch{T}"/> for any budget: <paramref name="kind"/> is <c>launch</c> or <c>cleanup</c>, upstream's <c>LAUNCH_TIMEOUT</c> and
    /// <c>CLEANUP_TIMEOUT</c>. The signal handed to <paramref name="run"/> is canceled the moment the call fails, so a hook that outlived its budget is
    /// told to stop. Upstream's <c>lifecycle</c>.
    /// </summary>
    private async Task<T> Lifecycle<T>(
        string label,
        TimeSpan timeout,
        string kind,
        CancellationToken parent,
        Func<CancellationToken, Task<T>> run
    )
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(parent);
        if (Bounded(timeout))
        {
            budget.CancelAfter(timeout);
        }

        Task<T>? running = null;
        try
        {
            running = run(budget.Token);

            // A hook that ignores its token is abandoned when the budget ends; a late fault is observed so it cannot go unobserved.
            return await running.WaitAsync(budget.Token).ConfigureAwait(false);
        }
        catch (Exception ex)
            when ((ex is OperationCanceledException || ex is EngineException { Code: EngineErrorCodes.Cancelled })
                && budget.IsCancellationRequested
                && !parent.IsCancellationRequested
            )
        {
            if (running is { IsCompleted: false })
            {
                _ = running.ContinueWith(
                    static done => done.Exception,
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );
            }

            if (kind == "cleanup")
            {
                throw new EngineException(
                    "CLEANUP_TIMEOUT",
                    label + " timed out; what its workers held may stay billed until its own time limit",
                    ex
                );
            }

            throw new EngineException(
                "ENVIRONMENT_UNAVAILABLE",
                "The engine did not finish "
                    + label
                    + " within the "
                    + kind
                    + " timeout ("
                    + Milliseconds(timeout)
                    + " ms).",
                ex
            );
        }
        catch (Exception cause) when (cause is not (E2EException or OperationCanceledException))
        {
            // Whatever the engine threw outside its contract is an infrastructure ENGINE_FAILURE (upstream's lifecycle, translateEngineError).
            throw ErrorSerializer.TranslateEngineError(cause);
        }
    }

    private Task Lifecycle(
        string label,
        TimeSpan timeout,
        string kind,
        CancellationToken parent,
        Func<CancellationToken, Task> run
    ) => Lifecycle<bool>(label, timeout, kind, parent, async token =>
        {
            await run(token).ConfigureAwait(false);
            return true;
        });

    private Task LaunchStep(string label, CancellationToken parent, Func<CancellationToken, Task> run) =>
        Launch<bool>(label, parent, async token =>
        {
            await run(token).ConfigureAwait(false);
            return true;
        });

    /// <summary>Builds one engine operation context. Upstream's <c>op</c>.</summary>
    private OperationContext Operation(string attemptId, CancellationToken signal, TimeSpan? timeout = null) =>
        OperationContext.Test with
        {
            RunId = _options.RunId,
            AttemptId = attemptId,
            Signal = signal,
            Timeout = timeout is { } bounded && Bounded(bounded) ? bounded : null,
        };

    /// <summary>
    /// What a failed <see cref="EndAttemptAsync(LaunchedSession, string)"/> is reported as: the port's own error stays, and an
    /// <c>ENGINE_FAILURE</c> the attempt end already named (the session adapter's <c>attempt end failed: ...</c>) stays as it is; anything
    /// else is an engine failure "while ending the attempt".
    /// </summary>
    internal static Exception CleanupError(Exception cause) =>
        cause is EngineException { Code: EngineErrorCodes.EngineFailure or "ENVIRONMENT_UNAVAILABLE" }
            ? cause
            : ErrorSerializer.TranslateProvisioningError(cause, " while ending the attempt", CancellationToken.None);

    private TimeSpan CleanupBudget() => Bounded(_options.CleanupTimeout) ? _options.CleanupTimeout : Time.Unbounded;

    /// <summary>
    /// Routes one event a handle reports to the attempt's sinks, and tells the program what it hears of it; a malformed one is dropped and a sink
    /// that throws never fails what reported. An <c>error</c> is kept, never thrown here: the attempt fails with it when it settles. Upstream's
    /// <c>route</c> in <c>HandleSession</c> (<c>engine/session.ts</c>).
    /// </summary>
    internal static Action<EngineEvent> Route(EngineAttemptSinks sinks, AttemptOpening opening, bool traced) =>
        engineEvent =>
        {
            if (engineEvent is null)
            {
                return;
            }

            try
            {
                switch (engineEvent)
                {
                    case EngineEvent.Notice notice:
                        sinks.Notice?.Invoke(notice.Message);
                        break;
                    case EngineEvent.Failure error:
                        // Never thrown here: the step that runs, the next one, or the settle fails with it.
                        sinks.Pending.Report(error.Cause);
                        sinks.Failure?.Invoke(error.Cause);
                        break;
                    case EngineEvent.Console console:
                        // A malformed one is dropped whole.
                        if (AppLogRoute.ConsoleEntryOf(console) is { } consoleEntry)
                        {
                            sinks.AppLog(consoleEntry);
                        }

                        break;
                    case EngineEvent.PageError pageError:
                        if (AppLogRoute.PageErrorEntryOf(pageError) is { } errorEntry)
                        {
                            sinks.AppLog(errorEntry);
                        }

                        break;
                    case EngineEvent.Network network:
                        // A body is kept only of a traced error response.
                        var safe = traced && network.Status >= 400 ? network : network with { ResponseBody = null };
                        if (sinks.Network is { } keepRequest)
                        {
                            keepRequest(safe, traced);
                        }
                        else
                        {
                            sinks.AppLog(AppLogRoute.AppLogEntryOf(safe));
                        }

                        break;
                    case EngineEvent.System system:
                        sinks.AppLog(new AppLogEntry(AppLogSource.System, system.Level, system.Text));
                        break;
                    case EngineEvent.Navigation navigation:
                        sinks.Navigation(navigation.Line);
                        break;
                    case EngineEvent.Download download when sinks.Download is { } keep:
                        _ = KeepDownloadAsync(keep, download, sinks.UnkeptDownload);
                        break;
                    case EngineEvent.Snapshot snapshot when traced:
                        opening.Screen?.Invoke(snapshot.Screen);
                        break;
                }
            }
#pragma warning disable CA1031 // A sink that throws never fails what reported.
            catch (Exception cause)
#pragma warning restore CA1031
            {
                // Only the type is traced: the message may quote what the app printed.
                System.Diagnostics.Trace.TraceWarning("e2e: an engine event sink threw " + cause.GetType().Name);
            }
        };

    // The sink takes a file on disk (the port's shape of upstream's Blob download): a blob over a file the engine keeps is handed over as it is,
    // any other is spooled to a file of its own, removed once the sink is done with it.
    private static async Task KeepDownloadAsync(
        Func<EngineDownload, Task> keep,
        EngineEvent.Download download,
        Action<Exception>? fail
    )
    {
        var suggested = download.SuggestedFilename ?? "";
        var kept = download.Data.SourceFile;
        var path = kept ?? Path.Combine(Path.GetTempPath(), "e2e-download-" + Guid.NewGuid().ToString("N"));
        try
        {
            if (kept is null)
            {
                var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                await using (stream.ConfigureAwait(false))
                {
                    using var source = download.Data.OpenRead();
                    await source.CopyToAsync(stream).ConfigureAwait(false);
                }
            }

            await keep(new EngineDownload(path, suggested)).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Nothing awaits this write: a failure is the attempt's, kept for its close.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            fail?.Invoke(cause);
        }
        finally
        {
            if (kept is null)
            {
                try
                {
                    File.Delete(path);
                }
                catch (IOException cause)
                {
                    // The temporary file stays for the system to clean.
                    System.Diagnostics.Trace.TraceWarning(
                        "e2e: a spooled download was not removed: " + cause.GetType().Name
                    );
                }
            }
        }
    }

    private static bool Bounded(TimeSpan timeout) => timeout > TimeSpan.Zero && timeout != Timeout.InfiniteTimeSpan;

    private static string Milliseconds(TimeSpan timeout) =>
        timeout.TotalMilliseconds.ToString(CultureInfo.InvariantCulture);
}
