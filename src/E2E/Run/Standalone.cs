// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.ExceptionServices;
using E2E.Engine;

namespace E2E;

/// <summary>What <see cref="Standalone.OpenWorkerAsync"/> is given. Upstream's <c>StandaloneHostOptions</c> (<c>run/standalone.ts</c>).</summary>
internal sealed record StandaloneHostOptions
{
    /// <summary>
    /// Told what closing after a failed prepare found, which then leaves the failure as it was; without it the two are joined. Upstream's
    /// <c>onStartupCleanup</c>.
    /// </summary>
    public Action<Exception>? OnStartupCleanup { get; init; }

    /// <summary>The target's engine; set this, <see cref="EngineHandle"/> or <see cref="Definition"/>.</summary>
    public IEngine? Engine { get; init; }

    /// <summary>The target's engine when it is an engine handle (upstream's <c>target.engine</c>).</summary>
    public EngineHandle? EngineHandle { get; init; }

    /// <summary>The target's engine when it is an <see cref="Engine{TWorkerData}"/> (contract v2, <see cref="EngineDefinitions.Of"/>): prepared and started as it is.</summary>
    public Engine<object>? Definition { get; init; }

    /// <summary>
    /// Another host whose engine worker this one opens its handles beside (upstream's <c>WorkerPolicy.borrows</c> of <c>run/standalone.ts</c>, as a context
    /// <c>context.create()</c> makes): nothing is prepared, initialized, or finished for this host, and its close leaves the engine to its owner.
    /// </summary>
    public StandaloneHost? Borrows { get; init; }

    /// <summary>
    /// The engine worker of a test's own attempt, whose handles a context <c>context.create()</c> makes opens beside the test's: <see cref="Borrows"/> for a
    /// worker an attempt holds without a host. .NET-only: the port's tests hold their worker as <see cref="EngineSessions"/>, not as a host.
    /// </summary>
    public EngineSessions? BorrowsWorker { get; init; }

    /// <summary>Whether the host opens attempts beside each other, as a <c>launch()</c> worker does, instead of one at a time. Upstream's <c>hostOn</c> always does.</summary>
    public bool Concurrent { get; init; }

    public required string TargetName { get; init; }

    /// <summary>The budget of a handle's worker init. Upstream's <c>config.launchTimeout</c>.</summary>
    public TimeSpan LaunchTimeout { get; init; } = Timeout.InfiniteTimeSpan;

    /// <summary>What a handle's hooks are told about the target's app. Upstream's <c>engineAppInfo(target.app)</c>.</summary>
    public EngineAppInfo? App { get; init; }

    /// <summary>
    /// <see cref="App"/> for the worker's start, when it is known only once the target's services run: prepare does not wait for it.
    /// .NET-only.
    /// </summary>
    public Func<Task<EngineAppInfo?>>? StartApp { get; init; }

    public required string ProjectRoot { get; init; }

    /// <summary>Set by a <c>launch()</c> host, for its engine; the target is held by one host.</summary>
    public string? HostId { get; init; }

    /// <summary>The run's environment: where an engine's prepare reads a token from, and what the worker reads. Null is the process environment.</summary>
    public IReadOnlyDictionary<string, string?>? Env { get; init; }

    /// <summary>The budget of the engine's finish.</summary>
    public TimeSpan CleanupTimeout { get; init; } = E2EDefaults.CleanupTimeout;

    /// <summary>Ends the host: an opening attempt is cancelled and the engine is finished. Upstream's <c>signal</c>.</summary>
    public CancellationToken CancellationToken { get; init; }

    /// <summary>Progress outside steps: provisioning and leases. Upstream's <c>notice</c>. Null drops it.</summary>
    public Action<string, string>? Notice { get; init; }

    /// <summary>The run's id, when the host belongs to a hosted run. Null mints one.</summary>
    public string? RunId { get; init; }

    /// <summary>Whether the engine shows its surface, a browser window; <c>--headed</c>. Upstream's <c>headed</c>.</summary>
    public bool Headed { get; init; }

    /// <summary>
    /// Where the host reserves its place on the target's engine, so a host beside it sees the ids it reserved until it closes. Upstream's
    /// <c>reserveHost</c>; null uses the process's (<see cref="Standalone.DefaultReservations"/>).
    /// </summary>
    public ReserveHost? ReserveHost { get; init; }

    /// <summary>
    /// The engine-specific settings of the client this host opens, as upstream's <c>StandaloneHostOptions.overrides</c>.
    /// </summary>
    public object? Overrides { get; init; }
}

/// <summary>
/// What one kind of attempt adds to the shared lifecycle of <see cref="Standalone.OpenWorkerAsync"/>. Upstream's <c>AttemptPolicy</c>
/// (<c>run/standalone-attempt.ts</c>), of which the port has the <c>launched</c> hook.
/// </summary>
internal sealed record AttemptPolicy
{
    /// <summary>Runs once the attempt's session is open; a throw ends the session and fails the launch. Upstream's <c>launched</c>.</summary>
    public Action<E2ESession>? Launched { get; init; }
}

/// <summary>One attempt on a standalone host. Upstream's <c>StandaloneAttempt</c> (<c>run/standalone-attempt.ts</c>), over the port's session.</summary>
internal sealed class StandaloneAttempt(E2ESession session, Func<Task<IReadOnlyList<Exception>>> close)
    : IAsyncDisposable
{
    private int _reported;

    public E2ESession Session { get; } = session;

    /// <summary>The videos the attempt recorded, files and hosted links, once it is closed. Upstream's <c>videos()</c>.</summary>
    public IReadOnlyList<SessionVideo> Videos() => Session.SessionVideos();

    /// <summary>Ends the attempt, once, and returns what went wrong. A one-shot attempt (<see cref="Standalone.OpenAttemptAsync"/>) also finishes the engine.</summary>
    public Task<IReadOnlyList<Exception>> CloseAsync() => close();

    /// <summary>Closes the attempt and throws what <see cref="CloseAsync"/> found: the one failure as it is, several as an <see cref="AggregateException"/>.</summary>
    public async ValueTask DisposeAsync()
    {
        var errors = await close().ConfigureAwait(false);

        // The failures are told once: a second dispose, as `await using` after an explicit one, finds them told.
        if (Interlocked.Exchange(ref _reported, 1) == 1)
        {
            return;
        }

        switch (errors.Count)
        {
            case 0:
                return;
            case 1:
                ExceptionDispatchInfo.Throw(errors[0]);
                return;
            default:
                throw new AggregateException(errors);
        }
    }
}

/// <summary>
/// The worker that <c>e2e explore</c> and <c>e2e mcp</c> keep alive for their one attempt (upstream <c>run/standalone.ts</c>): it prepares the
/// engine for one slot of a run of its own, starts the attempt on what prepare left, and finishes that run when the attempt closes, on every
/// path. The upstream hosted kind, which publishes the attempt for another test runner, has no counterpart: the port's tests run in their own.
/// </summary>
internal static class Standalone
{
    /// <summary>
    /// The process's live hosts, for a host that names no <see cref="StandaloneHostOptions.ReserveHost"/>. Upstream's module-level
    /// <c>standalone</c> (<c>run/standalone.ts</c>); .NET-only name, as C# has no module const.
    /// </summary>
    internal static HostReservations DefaultReservations { get; } = new();

    /// <summary>
    /// One attempt on a worker of its own, closed together. Upstream's <c>openStandaloneAttempt</c>. Disposing the attempt disposes the
    /// session and finishes the engine, so a hosted device the engine leased goes back whichever way the attempt ends.
    /// </summary>
    public static async Task<StandaloneAttempt> OpenAttemptAsync(
        E2ESessionOptions options,
        CancellationToken cancellationToken = default,
        Action<Exception>? onStartupCleanup = null
    )
    {
        ArgumentNullException.ThrowIfNull(options);
        options.CheckEngine();
        var target = string.IsNullOrWhiteSpace(options.TargetName) ? options.EnginePlatform : options.TargetName;
        var host = await OpenWorkerAsync(
                new StandaloneHostOptions
                {
                    Engine = options.Engine,
                    EngineHandle = options.EngineHandle,
                    Definition = options.Definition,
                    App = options.HookApp,
                    TargetName = target,
                    ProjectRoot = Path.GetFullPath(
                        string.IsNullOrEmpty(options.ProjectRoot)
                            ? Directory.GetCurrentDirectory()
                            : options.ProjectRoot
                    ),
                    CleanupTimeout = options.CleanupTimeout,
                    LaunchTimeout = options.LaunchTimeout,
                    Overrides = options.Overrides,
                    Notice = options.OnNotice is { } onNotice ? (_, line) => onNotice(line) : null,
                    CancellationToken = cancellationToken,
                    OnStartupCleanup = onStartupCleanup,
                }
            )
            .ConfigureAwait(false);
        return await OpenAttemptOnAsync(host, options, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Opens the attempt on the prepared <paramref name="host"/>, which closes with it, and closes it when the open fails.</summary>
    internal static async Task<StandaloneAttempt> OpenAttemptOnAsync(
        StandaloneHost host,
        E2ESessionOptions options,
        CancellationToken cancellationToken
    )
    {
        try
        {
            var attempt = await host.OpenAttemptAsync(options, cancellationToken).ConfigureAwait(false);
            return new StandaloneAttempt(attempt.Session, host.CloseAsync);
        }
        catch (Exception cause)
        {
            var cleanup = await host.CloseAsync().ConfigureAwait(false);
            if (cleanup.Count == 0)
            {
                throw;
            }

            throw StandaloneHost.Combine(cause, cleanup);
        }
    }

    /// <summary>Prepares the engine and returns the worker that opens attempts on it. Upstream's <c>openWorker</c>.</summary>
    internal static async Task<StandaloneHost> OpenWorkerAsync(
        StandaloneHostOptions options,
        AttemptPolicy? policy = null
    )
    {
        ArgumentNullException.ThrowIfNull(options);
        if (
            new object?[] { options.Engine, options.EngineHandle, options.Definition }.Count(set => set is not null)
            != 1
        )
        {
            throw new ArgumentException("Set exactly one of Engine, EngineHandle and Definition.", nameof(options));
        }

        var host = new StandaloneHost(options, policy);
        try
        {
            await host.PrepareAsync().ConfigureAwait(false);
            return host;
        }
        catch (Exception cause)
        {
            // What prepare acquired before it failed is still owed back; the failure of prepare is the one to report.
            var cleanup = await host.CloseAsync().ConfigureAwait(false);
            if (options.OnStartupCleanup is { } collect)
            {
                foreach (var error in cleanup)
                {
                    collect(error);
                }

                throw;
            }

            if (cleanup.Count == 0)
            {
                throw;
            }

            throw StandaloneHost.Combine(cause, cleanup);
        }
    }
}

/// <summary>The prepared worker: one attempt at a time, the next once the previous closed. Upstream's <c>StandaloneHost</c>.</summary>
internal sealed class StandaloneHost
{
    /// <summary>How much longer than the cleanup budget the end of the process waits for the release, to let a hook that ignores its token be abandoned.</summary>
    private static readonly TimeSpan ExitGrace = TimeSpan.FromSeconds(2);

    private readonly StandaloneHostOptions _options;
    private readonly AttemptPolicy? _policy;
    private readonly string _runId;
    private readonly IReadOnlyDictionary<string, string?> _env;
    private readonly PreparedEngines _engines = new();
    private readonly CancellationTokenSource _hostEnd;
    private readonly CancellationToken _signal;
    private readonly List<Exception> _errors = [];
    private readonly Lazy<Task<IReadOnlyList<Exception>>> _closing;
    private readonly Lazy<Task> _tearingDown;
    private readonly EventHandler _exit;
    private readonly object _gate = new();
    private IReadOnlyDictionary<string, string?>? _workerEnv;
    private EngineSessions? _workerSessions;
    private bool _joined;
    private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly HashSet<Task<StandaloneAttempt>> _openings = [];
    private readonly HashSet<StandaloneAttempt> _lives = [];
    private readonly HashSet<Task> _pending = [];
    private HostReservation? _reservation;
    private HostAllocation? _allocation;
    private bool _abandoned;
    private Task? _unsettled;
    private bool _closed;
    private bool _unsafeToReuse;

    /// <summary>Whether an open was cut off while the engine still ran it (upstream's <c>needsReplacement</c>).</summary>
    private bool _retired;
    private readonly bool _concurrent;

    internal StandaloneHost(StandaloneHostOptions options, AttemptPolicy? policy = null)
    {
        _options = options;
        _policy = policy;
        _runId = options.RunId ?? Guid.NewGuid().ToString("n");
        _env = options.Env ?? PreparedEngines.ProcessEnvironment();
        _workerEnv = options.Env;
        _concurrent = options.Concurrent;
        _hostEnd = CancellationTokenSource.CreateLinkedTokenSource(options.CancellationToken);
        _signal = _hostEnd.Token;
        _closing = new Lazy<Task<IReadOnlyList<Exception>>>(CloseOnceAsync);
        _tearingDown = new Lazy<Task>(TearDownAsync);
        _exit = (_, _) => ReleaseAtExit();
    }

    public string RunId => _runId;

    /// <summary>The engine's worker this host opens its attempts on, for a host that borrows it (<see cref="StandaloneHostOptions.Borrows"/>); null for an engine with no handle.</summary>
    internal EngineSessions? Worker => _workerSessions;

    /// <summary>This host's entry of what its v2 engine's <c>Prepare</c> returned, handed to the sessions it opens (upstream's <c>EngineStartOptions.worker</c>); null when there is none.</summary>
    internal object? WorkerData { get; private set; }

    /// <summary>
    /// Opens the attempt, one at a time. The slot is taken before any engine work runs. A launch that fails has ended what it opened, and the
    /// host stays usable for the next attempt, unless an attempt's cleanup failed: what it left may be unclean, so the host refuses another.
    /// A <paramref name="hosted"/> attempt is upstream's standalone attempt (a launched or made context): its session closes through <see cref="E2ESession.CloseAsync"/> and is disposed by its owner.
    /// </summary>
    public Task<StandaloneAttempt> OpenAttemptAsync(
        E2ESessionOptions session,
        CancellationToken cancellationToken = default,
        bool hosted = false
    )
    {
        ArgumentNullException.ThrowIfNull(session);
        var result = new TaskCompletionSource<StandaloneAttempt>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            if (_closed)
            {
                return Task.FromException<StandaloneAttempt>(
                    new EngineException("WORKER_PROTOCOL", "the e2e host is closed")
                );
            }

            // A close that failed, or an open abandoned while the engine still ran it, leaves isolation uncertain. Upstream's `checkAvailable`.
            if (_unsafeToReuse || _retired)
            {
                return Task.FromException<StandaloneAttempt>(
                    new EngineException(
                        EngineErrorCodes.EngineFailure,
                        "cannot open another context on this runtime after an unfinished launch or failed cleanup"
                    )
                );
            }

            // Upstream's `hostOn` opens attempts beside each other, until one whose cleanup failed retires the worker.
            if (_openings.Count > 0 || _lives.Count > 0)
            {
                if (!_concurrent)
                {
                    return Task.FromException<StandaloneAttempt>(
                        new EngineException("WORKER_PROTOCOL", "the e2e host already has an opening or live session")
                    );
                }
            }

            _openings.Add(result.Task);
        }

        _ = LaunchAsync(session, cancellationToken, result, hosted);
        return result.Task;
    }

    /// <summary>
    /// Cancels an opening attempt before awaiting it, ends the live one, then finishes the engine, once. A second call waits for the first and
    /// returns what it returned. The errors are the attempt's and the engine's cleanup failures; none stops the next step.
    /// </summary>
    public Task<IReadOnlyList<Exception>> CloseAsync()
    {
        lock (_gate)
        {
            _closed = true;
        }

        return _closing.Value;
    }

    /// <summary>The error a failed open reports when closing the host failed too: the open's own failure leads, with the cleanup failure added.</summary>
    internal static EngineException Combine(Exception cause, IReadOnlyList<Exception> cleanup)
    {
        var code = cause switch
        {
            E2EException coded => coded.Code,
            OperationCanceledException => EngineErrorCodes.Cancelled,
            _ => EngineErrorCodes.EngineFailure,
        };
        return new EngineException(
            code,
            $"{cause.Message}; closing the standalone host also failed: {cleanup[0].Message}",
            cause
        );
    }

    internal async Task PrepareAsync()
    {
        if (_options.Borrows is not null || _options.BorrowsWorker is not null)
        {
            // The engine's worker is the borrowed one's to start and to finish: this host only opens a handle on it.
            _workerSessions = _options.Borrows?.Worker ?? _options.BorrowsWorker;
            return;
        }

        if (_signal.IsCancellationRequested)
        {
            throw HostCancelled();
        }

        if (_options.Engine is { } shared)
        {
            await SharedEngines.JoinAsync(shared).ConfigureAwait(false);
            _joined = true;
        }

        // A prepare that outlives the process holds a hosted resource nothing else will give back.
        if (
            _options.Engine is IPreparableEngine or IDisposableEngine
            || _options.EngineHandle is { Prepare: not null } or { Finish: not null } or { Dispose: not null }
            || _options.Definition is not null
        )
        {
            AppDomain.CurrentDomain.ProcessExit += _exit;
        }

        var engineName = _options.Definition?.Name ?? _options.EngineHandle?.Name ?? _options.Engine!.Name;
        var reserve = _options.ReserveHost ?? Standalone.DefaultReservations.Reserve;
        _reservation = reserve(engineName, _options.TargetName);
        var held = await HostReservations.AvailabilityAsync(_reservation, engineName, _signal).ConfigureAwait(false);
        void CheckCapacity(int? limit)
        {
            if (limit is { } max && held.Occupied >= max)
            {
                var message = $"target \"{_options.TargetName}\" has no free runtime slots (limit {max})";
                if (held.Fixed < max)
                {
                    throw HostReservations.ResourceBusy(message);
                }

                throw new ConfigurationException(EngineErrorCodes.UnsupportedCapability, message);
            }
        }

        CheckCapacity(held.Limit);
        var scope = new PrepareScope
        {
            RunId = _runId,
            HostId = _options.HostId,
            ProjectRoot = _options.ProjectRoot,
            Env = _env,
            Notice = (target, line, _) => Notice(target, line),
            Headed = _options.Headed,
            ReservedResources = held.ReservedResources,
            Overrides = _options.Overrides,
            OnCleanupFailure = failure => Add([failure]),
            ReserveHost = reserve,
            Track = Track,
        };
        var provisioning =
            _options.Definition is { } definition
                ? _engines.PrepareAsync(definition, _options.TargetName, 1, scope, _options.App, _signal)
            : _options.EngineHandle is { } handle
                ? _engines.PrepareAsync(handle, _options.TargetName, 1, scope, _options.App, _signal)
            : _engines.PrepareAsync(_options.Engine!, _options.TargetName, 1, scope, _signal);
        EnginePrepareResult<object>? prepared;
        try
        {
            prepared = await provisioning.ConfigureAwait(false);
        }
        catch when (_signal.IsCancellationRequested)
        {
            await SettleProvisioningAsync().ConfigureAwait(false);
            throw;
        }

        CheckCapacity(prepared?.Limit);
        if (prepared is not null)
        {
            // What prepare left is the worker's environment; the run's own variables are never overwritten.
            _workerEnv = PreparedEngines.MergeWorkerEnv(_env, prepared);
        }

        // The engine's later hosts see what this one's prepare reserved and its target's limit until this host closes.
        CommitAllocation(new HostAllocation(_engines.ReservedResources(engineName), prepared?.Limit));

        var startApp = _options.StartApp is { } resolve ? await resolve().ConfigureAwait(false) : _options.App;
        if (_options.Definition is { } started)
        {
            WorkerData = prepared?.Workers?[0];
            await _engines
                .StartWorkerOnceAsync(
                    started,
                    _options.TargetName,
                    scope,
                    _workerEnv ?? _env,
                    startApp,
                    WorkerData,
                    _options.LaunchTimeout,
                    _options.CleanupTimeout,
                    _signal
                )
                .ConfigureAwait(false);
            _workerSessions = _engines.Worker(started, _options.TargetName);
        }
        else if (_options.EngineHandle is { } initialized)
        {
            await _engines
                .StartWorkerOnceAsync(
                    initialized,
                    _options.TargetName,
                    scope,
                    _workerEnv ?? _env,
                    startApp,
                    _options.LaunchTimeout,
                    _options.CleanupTimeout,
                    _signal
                )
                .ConfigureAwait(false);
            _workerSessions = _engines.Worker(initialized, _options.TargetName);
        }

        if (_signal.IsCancellationRequested)
        {
            throw HostCancelled();
        }
    }

    /// <summary>
    /// Waits, within the cleanup budget, for the prepare a cancel left running, so the next host finds the engine free once the cancel is
    /// reported. One still running then marks the engine blocked, and the host is torn down when it settles. Upstream's <c>startHost</c>
    /// (<c>run/standalone.ts</c>).
    /// </summary>
    private async Task SettleProvisioningAsync()
    {
        Task[] work;
        lock (_pending)
        {
            work = [.. _pending];
        }

        var settled = Task.WhenAll(work);
        var budget = _options.CleanupTimeout > TimeSpan.Zero ? _options.CleanupTimeout : Timeout.InfiniteTimeSpan;
        await settled.WaitAsync(budget).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (settled.IsCompleted)
        {
            return;
        }

        CommitAbandoned();
        Add([
            new EngineException(
                "CLEANUP_TIMEOUT",
                $"provisioning target \"{_options.TargetName}\" did not stop after cancellation"
            ),
        ]);
        _unsettled = settled;
    }

    private EngineException HostCancelled() =>
        new(EngineErrorCodes.Cancelled, $"opening a host on target \"{_options.TargetName}\" was cancelled");

    private async Task LaunchAsync(
        E2ESessionOptions session,
        CancellationToken cancellationToken,
        TaskCompletionSource<StandaloneAttempt> result,
        bool hosted
    )
    {
        // The attempt's own scope outlives the open: it ends the session when the host or its caller does.
        var scope = CancellationTokenSource.CreateLinkedTokenSource(_signal, cancellationToken);
        E2ESession? started = null;
        // A launch whose ending of what it opened failed leaves isolation uncertain: the host retires as one whose session close failed does.
        var launchErrors = new List<Exception>();
        void OnCleanupFailure(Exception failure)
        {
            lock (launchErrors)
            {
                launchErrors.Add(failure);
            }
        }

        try
        {
            started = await E2ESession
                .LaunchAsync(
                    session,
                    _workerEnv,
                    scope.Token,
                    OnCleanupFailure,
                    _workerSessions,
                    // A borrowed worker is the run's: upstream's runner replaces it, which is not this host's to refuse.
                    _options.Borrows
                        is null
                    && _options.BorrowsWorker is null
                        ? () =>
                        {
                            lock (_gate)
                            {
                                _retired = true;
                            }
                        }
                        : null
                )
                .ConfigureAwait(false);
            if (scope.IsCancellationRequested)
            {
                // An engine that ignored the cancel must not hand back a session nobody wants.
                var cancelled = new EngineException(
                    EngineErrorCodes.Cancelled,
                    "opening the e2e session was cancelled"
                );
                await EndOpenedAsync(started, cancelled, scope.Token, OnCleanupFailure).ConfigureAwait(false);

                throw cancelled;
            }

            try
            {
                _policy?.Launched?.Invoke(started);
            }
            catch (Exception failed)
            {
                // The attempt's fixtures failed: what the launch opened ends, and a failed ending retires the host.
                await EndOpenedAsync(started, failed, scope.Token, OnCleanupFailure).ConfigureAwait(false);
                throw;
            }

            var attempt = Wrap(started, scope, hosted);
            lock (_gate)
            {
                _lives.Add(attempt);
                _openings.Remove(result.Task);
            }

            result.SetResult(attempt);
        }
        catch (Exception cause)
        {
            scope.Dispose();
            if (
                cause is OperationCanceledException
                && !cancellationToken.IsCancellationRequested
                && _signal.IsCancellationRequested
            )
            {
                cause = new EngineException(EngineErrorCodes.Cancelled, "opening the e2e session was cancelled", cause);
            }

            await RetireAsync(launchErrors).ConfigureAwait(false);
            lock (_gate)
            {
                _openings.Remove(result.Task);
            }

            result.SetException(cause);
        }
    }

    private static async Task EndOpenedAsync(
        E2ESession started,
        Exception cause,
        CancellationToken token,
        Action<Exception> onCleanupFailure
    )
    {
        started.Complete(cause, token);
        try
        {
            await started.DisposeAsync().ConfigureAwait(false);
        }
#pragma warning disable CA1031 // The launch's own error stays; ending what it opened failing is reported by the host.
        catch (Exception cleanupFailure)
#pragma warning restore CA1031
        {
            onCleanupFailure(cleanupFailure);
        }
    }

    /// <summary>
    /// Upstream's <c>openWorker</c> retirement of a failed launch whose cleanup failed: the failures are recorded, the host refuses another
    /// session, and the engine finishes. The launch stays opening until it is done, so <see cref="CloseAsync"/> waits for it.
    /// </summary>
    private async Task RetireAsync(List<Exception> launchErrors)
    {
        Exception[] failures;
        lock (launchErrors)
        {
            failures = [.. launchErrors];
        }

        if (failures.Length == 0)
        {
            return;
        }

        // Recorded before teardown counts its own failures.
        int others;
        lock (_gate)
        {
            _errors.AddRange(failures);
            _unsafeToReuse = true;
            // The others open on the worker keep it until they close; with none, it is disposed of now.
            others = _lives.Count + _openings.Count - 1;
        }

        if (others > 0)
        {
            return;
        }

        await _hostEnd.CancelAsync().ConfigureAwait(false);
        await _tearingDown.Value.ConfigureAwait(false);
    }

    private StandaloneAttempt Wrap(E2ESession session, CancellationTokenSource scope, bool hosted)
    {
        StandaloneAttempt? attempt = null;
        var ending = new Lazy<Task<IReadOnlyList<Exception>>>(async () =>
        {
            var errors = new List<Exception>();
            try
            {
                if (hosted)
                {
                    errors.AddRange(await session.EndAsync().ConfigureAwait(false));
                }
                else
                {
                    await session.DisposeAsync().ConfigureAwait(false);
                }
            }
#pragma warning disable CA1031 // The attempt's failures are reported together, whichever step they came from.
            catch (Exception cause)
#pragma warning restore CA1031
            {
                errors.Add(cause);
            }
            finally
            {
                scope.Dispose();
                lock (_gate)
                {
                    if (attempt is not null)
                    {
                        _lives.Remove(attempt);
                    }
                }
            }

            // Only a standalone session reports its failures as a list, and it also holds test outcomes (a soft failure, a step nobody awaited), which leave the worker clean.
            if (hosted && session.CleanupFailed)
            {
                lock (_gate)
                {
                    _unsafeToReuse = true;
                }
            }

            // A worker retired while others were open is disposed of once the last of them closes.
            bool retireNow;
            lock (_gate)
            {
                retireNow = _concurrent && _unsafeToReuse && _lives.Count == 0 && _openings.Count == 0;
            }

            if (retireNow)
            {
                await _hostEnd.CancelAsync().ConfigureAwait(false);
                await _tearingDown.Value.ConfigureAwait(false);
            }

            return errors;
        });
        session.Scope.Steps.Owner = "the session";
        attempt = new StandaloneAttempt(session, () => ending.Value);
        if (hosted)
        {
            session.Host(attempt.CloseAsync);
        }

        return attempt;
    }

    private async Task<IReadOnlyList<Exception>> CloseOnceAsync()
    {
        // Cancel a launch before awaiting it, then end the attempt before finishing the engine it ran on. A live attempt closes before the
        // host's token ends, so its own cleanup does not run under a cancelled session.
        Task<StandaloneAttempt>[] opening;
        lock (_gate)
        {
            opening = [.. _openings];
        }

        if (opening.Length > 0)
        {
            await _hostEnd.CancelAsync().ConfigureAwait(false);
            foreach (var pending in opening)
            {
                await ((Task)pending).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }

        StandaloneAttempt[] live;
        lock (_gate)
        {
            live = [.. _lives];
        }

        foreach (var closed in await Task.WhenAll(live.Select(attempt => attempt.CloseAsync())).ConfigureAwait(false))
        {
            Add(closed);
        }

        await _hostEnd.CancelAsync().ConfigureAwait(false);
        if (_unsettled is { } unsettled)
        {
            _ = TearDownOnceSettledAsync(unsettled);
        }
        else
        {
            await _tearingDown.Value.ConfigureAwait(false);
        }

        _hostEnd.Dispose();
        lock (_gate)
        {
            return [.. _errors];
        }
    }

    private async Task TearDownOnceSettledAsync(Task unsettled)
    {
        await unsettled.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        // The command's exit waits for this release of what was prepared late (upstream's `trackStop` in `runner.ts`).
        var release = _tearingDown.Value;
        ManagedProcess.TrackStop(release);
        await release.ConfigureAwait(false);
    }

    /// <summary>Releases what prepare acquired, once, whichever of the host's close and the end of the process gets there first.</summary>
    private async Task TearDownAsync()
    {
        // Counted off before the finish, so the last host of a shared engine instance is the one that shuts its worker down.
        var shares =
            _joined && _options.Engine is { } sharedEngine && SharedEngines.Leave(sharedEngine, _released.Task);
        var unclean = false;
        try
        {
            await _engines
                .FinishAsync(
                    new FinishScope
                    {
                        RunId = _runId,
                        HostId = _options.HostId,
                        Env = _env,
                        CleanupTimeout = _options.CleanupTimeout,
                        Notice = Notice,
                        OnFailure = failure =>
                        {
                            unclean = true;
                            Add([failure]);
                        },
                        SharesWorker = shares,
                        Track = Track,
                    }
                )
                .ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Whatever finish threw is a cleanup failure to report, and the host is closed either way.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            unclean = true;
            Add([cause]);
        }
        finally
        {
            // A host that joins the engine instance meanwhile was waiting for this shutdown. One whose shutdown failed or timed out may still be
            // running, so the host that waited is refused rather than started on a worker that may be disposed under it.
            if (unclean)
            {
                _released.TrySetException(
                    new EngineException(
                        EngineErrorCodes.EngineFailure,
                        "the engine instance's last shutdown did not finish cleanly, so a host cannot start on it; use a new engine instance"
                    )
                );
                _ = _released.Task.Exception;
            }
            else
            {
                _released.TrySetResult();
            }

            AppDomain.CurrentDomain.ProcessExit -= _exit;
            EndReservation();
        }
    }

    /// <summary>
    /// Gives up the reservation once no work it started still runs: a prepare that outlived its caller or an abandoned finish marks the engine
    /// blocked until it settles, as upstream's <c>teardown</c> does with its pending work.
    /// </summary>
    private void EndReservation()
    {
        Task[] pending;
        lock (_pending)
        {
            pending = [.. _pending];
        }

        if (pending.Length == 0)
        {
            _reservation?.Release();
            return;
        }

        bool committed;
        lock (_gate)
        {
            committed = _allocation is not null || _abandoned;
        }

        if (!committed)
        {
            CommitAbandoned();
        }

        _ = WaitThenReleaseAsync(pending);

        async Task WaitThenReleaseAsync(Task[] work)
        {
            await Task.WhenAll(work).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            _reservation?.Release();
        }
    }

    private void Track(Task work)
    {
        lock (_pending)
        {
            _pending.Add(work);
        }

        _ = work.ContinueWith(
            finished =>
            {
                lock (_pending)
                {
                    _pending.Remove(finished);
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
    }

    private void CommitAllocation(HostAllocation allocation)
    {
        lock (_gate)
        {
            _allocation = allocation;
        }

        _reservation?.Commit(allocation);
    }

    private void CommitAbandoned()
    {
        lock (_gate)
        {
            _abandoned = true;
        }

        _reservation?.CommitAbandoned();
    }

    /// <summary>The release for a process that ends while the host is open (an unhandled exit), which no close will reach. It waits, because nothing runs after it.</summary>
    internal void ReleaseAtExit()
    {
        var bounded = _options.CleanupTimeout > TimeSpan.Zero && _options.CleanupTimeout != Timeout.InfiniteTimeSpan;
        try
        {
            _tearingDown.Value.Wait(bounded ? _options.CleanupTimeout + ExitGrace : Timeout.InfiniteTimeSpan);
        }
#pragma warning disable CA1031 // The process is going away; there is no log left to report to, and the provider's own time limit ends the lease.
        catch (Exception)
#pragma warning restore CA1031
        { }
    }

    private void Add(IEnumerable<Exception> errors)
    {
        lock (_gate)
        {
            _errors.AddRange(errors);
        }
    }

    // A host with no reporter has nowhere to send a progress line, and a lease id or session URL in it would only be one more thing to redact.
    // One that has an owner hands each line over, and what the owner's callback throws never stops provisioning.
    private void Notice(string target, string line)
    {
        try
        {
            _options.Notice?.Invoke(Secrecy.Redact(target), Secrecy.Redact(line));
        }
#pragma warning disable CA1031 // The callback must not throw; a throwing one is not a failure of the host.
        catch (Exception)
#pragma warning restore CA1031
        { }
    }
}
