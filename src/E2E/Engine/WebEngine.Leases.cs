// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>
/// The lease half of the engine (upstream <c>surface.ts</c> <c>prepare</c>, <c>finish</c>, and <c>init</c>): the hooks a
/// runner calls around a run so a <see cref="WebEngineOptions.Browser"/> provider's browsers are leased once, handed to the
/// workers, and released on every exit path. The port has no runner, so an engine started without them leases for the one
/// attempt it starts, as upstream's standalone run does.
/// </summary>
public sealed partial class WebEngineAdapter : IAsyncDisposable, IDisposableEngine
{
    private readonly LeasedBrowsers? _leases;
    private readonly object _sharedGate = new();
    private Task<(IPlaywright Playwright, BrowserConnection Connection)>? _shared;

    /// <summary>Whether a browser provider leases this engine's browsers.</summary>
    internal bool LeasesBrowsers => _leases is not null;

    /// <summary>.NET-only: marks the target whose per-attempt workers lease for themselves, so finish sweeps what a release it could not make left open.</summary>
    internal void TrackPerAttemptLeases(string targetName) => _leases?.TrackPerAttemptLeases(targetName);

    /// <summary>
    /// The declared lease of each slot <see cref="PrepareAsync"/> leased for <paramref name="targetName"/>, in slot order;
    /// empty in <see cref="BrowserProviderScope.Attempt"/> scope or when no provider leases.
    /// </summary>
    internal IReadOnlyList<BrowserLease> PreparedLeases(string targetName) => _leases?.DeclaredLeases(targetName) ?? [];

    /// <summary>This engine's settings with a client's <paramref name="overrides"/>, checked.</summary>
    internal WebEngineOptions ContextSettings(object? overrides) => ContextSettings(_options, overrides);

    /// <summary>
    /// The checks and installs upstream's <c>prepareWeb</c> makes before a worker starts: the init scripts are read, so a missing file fails the
    /// run once, a local launch this host cannot run is refused with <c>UNSUPPORTED_CAPABILITY</c>, and a browser the engine launches itself is
    /// installed.
    /// </summary>
    internal async Task ProvisionAsync(string? projectRoot, bool headed, CancellationToken cancellationToken)
    {
        _ = await ReadInitScriptsAsync(projectRoot, cancellationToken).ConfigureAwait(false);
        if (_leases is null && _options.Connect is null)
        {
            var launchingHeaded = headed || !_headless;
            if (LaunchSupportProblem(_options.BrowserName, launchingHeaded, HostPlatform, HostUid) is { } problem)
            {
                throw new ConfigurationException(EngineErrorCodes.UnsupportedCapability, problem);
            }

            _ = ProjectEnv(
                projectRoot,
                new Dictionary<string, string?>
                {
                    [BrowsersPathVariable] = Environment.GetEnvironmentVariable(BrowsersPathVariable),
                }
            );
            await EnsureBrowser(_options.BrowserName, launchingHeaded, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Leases one browser per worker slot the run will use from the provider, once per run and target, before any worker
    /// starts. The result's environment is what the workers read in <see cref="Init(EngineInitInfo)"/>. An engine with no provider has
    /// nothing to prepare.
    /// </summary>
    public Task<EnginePrepareResult> PrepareAsync(EnginePrepareInfo info, CancellationToken cancellationToken) =>
        PrepareCoreAsync(info, cancellationToken, handOff: true);

    /// <summary>
    /// Leases one browser per worker slot for the contract-v2 web engine, whose workers read the slot's lease from
    /// <see cref="WebResource.Lease"/> instead of a hand-off in the environment. An engine with no provider has nothing to prepare.
    /// </summary>
    internal Task<EnginePrepareResult> PrepareForDefinitionAsync(
        EnginePrepareInfo info,
        CancellationToken cancellationToken
    ) => PrepareCoreAsync(info, cancellationToken, handOff: false);

    private Task<EnginePrepareResult> PrepareCoreAsync(
        EnginePrepareInfo info,
        CancellationToken cancellationToken,
        bool handOff
    )
    {
        ArgumentNullException.ThrowIfNull(info);
        try
        {
            ContextSettings(_options, info.Overrides);
        }
        catch (TestException refused)
        {
            return Task.FromException<EnginePrepareResult>(refused);
        }

        return _leases is null
            ? Task.FromResult(new EnginePrepareResult())
            : _leases.PrepareAsync(info, cancellationToken, handOff);
    }

    /// <summary>
    /// Releases the browsers <see cref="PrepareAsync"/> leased, once per run and target, then has the provider sweep up the
    /// leases a worker that died left open. Call it after every worker ended, on every exit path, with a cleanup budget in
    /// <paramref name="cancellationToken"/>.
    /// </summary>
    public Task FinishAsync(EngineFinishInfo info, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(info);
        return _leases is null ? Task.CompletedTask : _leases.FinishAsync(info, cancellationToken);
    }

    /// <summary>
    /// Starts the worker of one slot: records the run it serves and, in <see cref="BrowserProviderScope.Worker"/> scope, the
    /// lease its slot was handed in the environment. Every <see cref="StartAsync"/> after it rides that lease, or a replacement once its browser
    /// dropped. It can be called again on a disposed engine.
    /// </summary>
    public void Init(EngineInitInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        _leases?.Init(info);
    }

    /// <summary>
    /// Starts the worker of one slot from the <see cref="WebResource"/> its prepare handed it: the run, target, slot, and in
    /// <see cref="BrowserProviderScope.Worker"/> scope the declared lease it carries. Upstream's <c>ChromiumWorker.start</c> over
    /// <c>resource.lease</c>.
    /// </summary>
    internal void Init(EngineInitInfo info, WebResource resource)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(resource);
        _leases?.Init(info, resource);
    }

    /// <summary>The failure for a worker start with no <see cref="WebResource"/> while a provider leases.</summary>
    internal EngineException PreparedNothingForWorker() => _leases!.PreparedNothingForWorker();

    /// <summary>
    /// Worker shutdown (upstream's <c>dispose</c>): closes the sessions still open, then the browser the engine's connection holds and stops its driver, then releases the
    /// replacement lease the worker acquired for itself, within the cleanup timeout. What prepare leased is the runner's to release. The engine can start
    /// again afterwards.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        using var budget = new CancellationTokenSource(E2EDefaults.CleanupTimeout);
        await DisposeWorkerAsync(budget.Token).ConfigureAwait(false);
    }

    /// <inheritdoc />
    Task IDisposableEngine.DisposeAsync(EngineDisposeContext context, CancellationToken cancellationToken)
    {
        // The host is done with this engine: an attempt a caller starts on it later closes what it starts, until a host prepares it again.
        DisposeOwned = false;
        return DisposeWorkerAsync(cancellationToken);
    }

    /// <summary>
    /// The driver and the connection every attempt of this engine shares (upstream's surface owns one <c>BrowserConnection</c> for the worker). Started on the
    /// first attempt that needs a browser. A start that failed is not kept, so the next attempt starts it again; a caller that cancels stops waiting and the
    /// start goes on for the next one.
    /// </summary>
    private Task<(IPlaywright Playwright, BrowserConnection Connection)> SharedConnectionAsync(
        CancellationToken cancellationToken
    )
    {
        Task<(IPlaywright, BrowserConnection)> starting;
        lock (_sharedGate)
        {
            if (_shared is null || _shared.IsFaulted || _shared.IsCanceled)
            {
                _shared = StartSharedAsync();
            }

            starting = _shared;
        }

        return starting.WaitAsync(cancellationToken);
    }

    private async Task<(IPlaywright Playwright, BrowserConnection Connection)> StartSharedAsync()
    {
        var playwright = await CreatePlaywright().ConfigureAwait(false);
        return (playwright, new BrowserConnection(playwright, LaunchLocal));
    }

    /// <summary>
    /// Whether a host (<c>PreparedEngines</c>) owns this engine's dispose. .NET-only: upstream's runner always calls <c>dispose</c>, but an engine that a caller
    /// starts on its own (<c>new WebEngineAdapter().StartAsync</c>) has no one to call it, so it closes the shared browser and driver when its attempt ends.
    /// </summary>
    internal bool DisposeOwned { get; set; }

    private async Task CloseSharedAsync(CancellationToken cancellationToken = default)
    {
        Task<(IPlaywright Playwright, BrowserConnection Connection)>? shared;
        lock (_sharedGate)
        {
            shared = _shared;
            _shared = null;
        }

        if (shared is null)
        {
            return;
        }

        try
        {
            await shared.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The budget is spent: stop the driver when a start still in flight lands, and let the caller go on to release its leases.
            _ = shared.ContinueWith(
                static done => done.Result.Playwright.Dispose(),
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnRanToCompletion,
                TaskScheduler.Default
            );
            throw;
        }
        catch (Exception)
#pragma warning disable CA1031 // A start that failed produced no driver, so there is nothing to close.
        {
            return;
        }
#pragma warning restore CA1031

        if (shared.IsCompletedSuccessfully)
        {
            var (playwright, connection) = shared.Result;
            try
            {
                await connection.DisposeAsync().ConfigureAwait(false);
            }
            finally
            {
                playwright.Dispose();
            }
        }
    }

    private async Task DisposeWorkerAsync(CancellationToken cancellationToken)
    {
        List<WebSession> handles;
        lock (_attemptGate)
        {
            _disposals++;
            handles = [.. _handles];
            _handles.Clear();
        }

        // As upstream's `dispose` of the web worker: the handles still open, each giving back its own lease, then the
        // connection, then the worker's lease. Every step runs whatever the earlier ones did.
        List<Func<Task>> tasks =
        [
            .. handles.Select(handle =>
                (Func<Task>)(() => handle.DisposeAsync().AsTask().WaitAsync(cancellationToken))
            ),
            () => CloseSharedAsync(cancellationToken),
            () => _leases?.DisposeAsync(cancellationToken) ?? Task.CompletedTask,
        ];
        Exception? failure = null;
        foreach (var task in tasks)
        {
            try
            {
                await task().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                failure ??= ex;
            }
        }

        if (failure is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    /// <summary>
    /// Opens the lease an attempt rides. An engine that <see cref="Init(EngineInitInfo)"/> started a worker for uses the worker's; an engine
    /// started on its own prepares one slot of a run of its own first, and gives everything back when the attempt ends.
    /// </summary>
    private async Task<LeaseScope> OpenLeaseAsync(EngineStartOptions options, CancellationToken cancellationToken)
    {
        var leases = _leases!;
        var attemptId = options.AttemptId ?? Guid.NewGuid().ToString("n");
        EngineFinishInfo? standalone = null;
        if (!leases.IsInitialized)
        {
            leases = new LeasedBrowsers(_options.Browser!);
            standalone = await PrepareAloneAsync(leases, options, cancellationToken).ConfigureAwait(false);
        }

        var scope = new LeaseScope(leases, standalone, options.Log, sweepOnClose: !options.LeasesPerAttempt)
        {
            AttemptId = attemptId,
        };
        try
        {
            if (leases.Scope == BrowserProviderScope.Attempt)
            {
                var lease = await leases.LeaseForAsync(attemptId, cancellationToken, options.Log).ConfigureAwait(false);
                return scope.Persistent(lease);
            }

            return scope.Shared();
        }
        catch
        {
            await scope.CloseAsync(connected: false).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            throw;
        }
    }

    /// <summary>
    /// Prepares and starts the one worker of a run that has only this attempt; returns what finishing that run needs. The attempt takes the run's
    /// own target name and run id when it has them, as upstream's prepare does, and the run's slots, reserved resources and environment.
    /// </summary>
    private async Task<EngineFinishInfo> PrepareAloneAsync(
        LeasedBrowsers leases,
        EngineStartOptions options,
        CancellationToken cancellationToken
    )
    {
        var target = string.IsNullOrWhiteSpace(options.TargetName) ? "web" : options.TargetName!;
        var runId = string.IsNullOrWhiteSpace(options.RunId) ? Guid.NewGuid().ToString("n") : options.RunId!;
        var demand = Math.Max(1, options.Slots);
        var env = options.Env ?? ProcessEnvironment();
        // A run without a reporter has nowhere to put a progress line.
        void Log(string line) => options.Log?.Invoke(line);

        var finish = new EngineFinishInfo
        {
            RunId = runId,
            TargetName = target,
            HostId = options.HostId,
            Env = env,
            Log = Log,
        };
        try
        {
            var prepared = await leases
                .PrepareAsync(
                    new EnginePrepareInfo
                    {
                        RunId = runId,
                        TargetName = target,
                        HostId = options.HostId,
                        ProjectRoot = options.ProjectRoot,
                        Slots = demand,
                        Env = env,
                        Headed = options.Headed,
                        Overrides = options.Overrides,
                        Log = Log,
                        Signal = cancellationToken,
                        ReservedResources = options.ReservedResources,
                    },
                    cancellationToken,
                    handOff: false
                )
                .ConfigureAwait(false);
            var slots = prepared.Limit is { } limit ? Math.Min(limit, demand) : demand;
            var declared = leases.DeclaredLeases(target);
            if (slots < 1 || (leases.Scope == BrowserProviderScope.Worker && declared.Count < slots))
            {
                throw new EngineException(
                    EngineErrorCodes.EngineFailure,
                    $"prepare() returned no worker entry: the run has nothing to start a worker with while preparing engine {((IEngine)this).Name} for target \"{target}\"",
                    retryable: false
                );
            }

            var workerEnv = new Dictionary<string, string?>(env);
            foreach (var (name, value) in prepared.Env)
            {
                workerEnv[name] = value;
            }

            leases.Init(
                new EngineInitInfo
                {
                    RunId = runId,
                    TargetName = target,
                    HostId = options.HostId,
                    WorkerSlot = 0,
                    Env = workerEnv,
                    Headed = options.Headed,
                    ProjectRoot = options.ProjectRoot,
                    Log = Log,
                },
                new WebResource(runId, target, 0, demand)
                {
                    HostId = options.HostId ?? "",
                    LeasesPerAttempt = options.LeasesPerAttempt,
                    Lease = declared.Count > 0 ? declared[0] : null,
                }
            );
        }
        catch
        {
            // What prepare leased before it failed is still owed back. A per-attempt worker leaves the sweep to the run's finish.
            using var budget = new CancellationTokenSource(E2EDefaults.CleanupTimeout);
            await leases
                .FinishAsync(finish, budget.Token, sweep: !options.LeasesPerAttempt)
                .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            throw;
        }

        return finish;
    }

    internal static Dictionary<string, string?> ProcessEnvironment()
    {
        var env = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            env[(string)entry.Key] = entry.Value as string;
        }

        return env;
    }

    /// <summary>
    /// The browser lease one attempt rides, and how it is given back: the connection it attaches through, and the close
    /// that follows the session's own. Closing is idempotent, so a failed start and the session it half-built both may.
    /// </summary>
    private sealed class LeaseScope(
        LeasedBrowsers leases,
        EngineFinishInfo? standalone,
        Action<string>? log,
        bool sweepOnClose
    )
    {
        /// <summary>The browser leased for this handle alone, in attempt scope. Upstream's <c>lease</c> of a surface.</summary>
        private BrowserLease? _lease;

        private int _closed;
        private bool _attached;
        private BrowserProtocol _protocol;

        /// <summary>The attempt the lease serves, for naming a recording of its browser.</summary>
        public string? AttemptId { get; init; }

        /// <summary>Starts the provider's recording of the attempt's browser; the provider may answer with none, and the attempt then records the screencast.</summary>
        public Func<CancellationToken, Task<LeaseRecording?>> Recorder() =>
            leases.Recorder(AttemptId ?? "", LeaseInUse);

        /// <summary>The downloads of the leased browser, read through its provider, when the provider serves them; null leaves Playwright to save them as usual (upstream's <c>remoteDownloads</c>).</summary>
        public LeaseDownloads? Downloads() => leases.Downloads(LeaseInUse);

        /// <summary>The browser this handle rides: its own lease, or the worker's shared one. Upstream's <c>leaseInUse</c>.</summary>
        private BrowserLease? LeaseInUse() => _lease ?? leases.SharedLease();

        /// <summary>Why a download from a leased browser may never reach the runner, when its provider serves none (upstream's <c>unservedDownloads</c>).</summary>
        public string? UnservedDownloads() =>
            leases.Downloads(LeaseInUse) is null
                ? $"browser provider \"{leases.Name}\" serves no downloads, so a browser on another machine keeps the file on its own disk (BrowserProvider.Downloads)"
                : null;

        public WebConnectOptions? Connect { get; private set; }

        /// <summary>Whether the attempt's browser belongs to the worker's shared connection: Worker scope, on the worker's own lease rather than a run of the attempt's own.</summary>
        public bool SharesConnection => standalone is null && leases.Scope == BrowserProviderScope.Worker;

        /// <summary>Records that the attempt rides the worker's browser, so <see cref="CloseAsync"/> tells the lease whether it dropped.</summary>
        public void Attached() => _attached = true;

        /// <summary>What the endpoint <see cref="Connect"/> last resolved speaks.</summary>
        public BrowserProtocol Protocol => _protocol;

        /// <summary>A leased browser is fresh by the provider's contract, so no earlier attempt's context is checked against it.</summary>
        public HashSet<string> UsedContexts { get; } = new(StringComparer.Ordinal);

        /// <summary>Worker scope: the worker's shared browser, attached to through the endpoint of the lease it holds.</summary>
        public LeaseScope Shared()
        {
            Connect = new WebConnectOptions
            {
                CdpEndpoint = async cancellationToken =>
                {
                    var lease = await leases.EndpointAsync(cancellationToken).ConfigureAwait(false);
                    CdpTarget target =
                        lease.Protocol == BrowserProtocol.Cdp
                            ? await leases.CdpTargetAsync(lease, cancellationToken).ConfigureAwait(false)
                            : lease.CdpEndpoint;
                    _attached = true;
                    _protocol = lease.Protocol;
                    return target;
                },
            };
            return this;
        }

        /// <summary>Attempt scope: the browser leased for this attempt, reconnected through the lease's own endpoint.</summary>
        public LeaseScope Persistent(BrowserLease lease)
        {
            _lease = lease;
            if (lease.Protocol != BrowserProtocol.Cdp)
            {
                throw new EngineException(
                    EngineErrorCodes.EngineFailure,
                    $"browser lease {lease.Id} speaks the {lease.Protocol} protocol, which cannot be reattached after a drop; lease it in Worker scope",
                    retryable: false
                );
            }

            Connect = new WebConnectOptions
            {
                CdpEndpoint = cancellationToken =>
                    leases.CdpTargetAsync(lease, cancellationToken, log: log, attemptId: AttemptId),
                ReconnectEndpoint = cancellationToken =>
                    leases.CdpTargetAsync(
                        lease,
                        cancellationToken,
                        lease.ReconnectEndpoint ?? lease.CdpEndpoint,
                        log,
                        AttemptId
                    ),
            };
            return this;
        }

        /// <summary>
        /// Gives the attempt's lease back, after its connection closed. <paramref name="connected"/> is whether the browser
        /// still held at that point: one the attempt attached to and found dropped is replaced for the worker's next attempt. A run of its own ends with
        /// the attempt: its worker is disposed and its lease released. Every step runs whatever the earlier ones did, and
        /// the first failure is reported.
        /// </summary>
        public async Task CloseAsync(bool connected)
        {
            if (Interlocked.Exchange(ref _closed, 1) == 1)
            {
                return;
            }

            if (_attached)
            {
                leases.ConnectionEnded(connected);
            }

            Exception? failure = null;
            var steps = new List<Func<CancellationToken, Task>>();
            if (_lease is { } held)
            {
                steps.Add(token => leases.ReleaseLeaseAsync(held, token, log));
            }

            if (standalone is not null)
            {
                steps.Add(leases.DisposeAsync);
                steps.Add(token => leases.FinishAsync(standalone, token, sweep: sweepOnClose));
            }

            foreach (var step in steps)
            {
                // Each step has the cleanup budget to itself: a slow release must not cancel the ones after it.
                using var budget = new CancellationTokenSource(E2EDefaults.CleanupTimeout);
                try
                {
                    await step(budget.Token).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    failure ??= ex;
                }
            }

            if (failure is not null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }
    }
}
