// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;
using E2E.Mobile.State;

namespace E2E.Mobile;

/// <summary>
/// One simulator or emulator session, driven through an <see cref="IDeviceClient"/>, exposed to the runner as the
/// contract's session. Its device and session come from the target's <see cref="DevicePool"/>, by worker slot. Every
/// observation projects the device's accessibility tree under one root of a stable id
/// (<see cref="SnapshotProjection.RootId"/>), and its node refs are valid for that observation only. It owns the id
/// space (one fresh generation per observation), the transition state, and every translation between the contract's
/// vocabulary and agent-device's commands. The actions themselves are <see cref="DeviceActions"/>.
/// </summary>
internal sealed partial class MobileSurface
{
    /// <summary>
    /// The Apple runner defers a full snapshot after slow accessibility work and returns a sparse one-node tree.
    /// Retrying device-side costs under a second. Returning the sparse tree costs the model a confused turn.
    /// </summary>
    private static readonly int[] SparseRetryBackoffMilliseconds = [0, 1_200, 3_000];

    private static readonly JsonSerializerOptions NodeJson = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Reads the snapshot's nodes as <see cref="RawNode"/>s; a node whose <c>checked</c> is the string <c>"mixed"</c> is read with <see cref="RawNode.CheckedIsMixed"/> set and no checked state.</summary>
    private static List<RawNode> ReadRawNodes(JsonArray array)
    {
        if (
            array.All(item =>
                item is not JsonObject { } node
                || node["checked"] is not JsonValue { } flag
                || !flag.TryGetValue<string>(out var text)
                || text != "mixed"
            )
        )
        {
            return array.Deserialize<List<RawNode>>(NodeJson) ?? [];
        }

        var copy = (JsonArray)array.DeepClone();
        var mixed = new HashSet<int>();
        for (var index = 0; index < copy.Count; index++)
        {
            if (
                copy[index] is JsonObject node
                && node["checked"] is JsonValue { } flag
                && flag.TryGetValue<string>(out var text)
                && text == "mixed"
            )
            {
                node.Remove("checked");
                mixed.Add(index);
            }
        }

        var nodes = copy.Deserialize<List<RawNode>>(NodeJson) ?? [];
        for (var index = 0; index < nodes.Count; index++)
        {
            if (mixed.Contains(index))
            {
                nodes[index] = nodes[index] with { CheckedIsMixed = true };
            }
        }

        return nodes;
    }

    /// <inheritdoc />
    public IReadOnlyCollection<string> ActionKinds => DeviceActions.NodeActionKinds;

    /// <inheritdoc />
    public IReadOnlyCollection<string> PointerActionKinds => DeviceActions.PointerActionKinds;

    /// <inheritdoc />
    public bool CanDismissKeyboard => true;

    private readonly MobileRuntime _runtime;
    private readonly string _name;
    private readonly string _where;
    private readonly SlotBinding? _binding;
    private readonly MobileAppDeclaration _app;
    private readonly string _projectRoot;
    private readonly string? _artifactsDir;
    private readonly Action<Observation>? _screenSink;
    private readonly Action<string, double>? _timing;
    private readonly InflightCommands _inflight;

    /// <summary>The device this attempt runs on: the client, the booted session and device, and the recording marked on it. The runtime keeps it across the attempts of its slot (upstream's surface fields).</summary>
    private readonly DeviceWorker _worker;
    private int _idCounter;

    /// <summary>Screenshots the attempt kept, which number their files (upstream's <c>attempt.screenshots</c>).</summary>
    private string? _appIdentity;

    /// <summary>Each name and id the driver reported maps to the same running app (upstream's <c>handle.launched</c>).</summary>
    private readonly Dictionary<string, string> _launchedIds = new(StringComparer.Ordinal);

    /// <summary>The id the pinned app's own launch resolved to. Another app sharing its display name moves the alias, not this (upstream's <c>handle.pinnedId</c>).</summary>
    private string? _pinnedId;

    /// <summary>True from a launch until a snapshot succeeds: an app iOS reports not running in between is still starting, not gone.</summary>
    private bool _launching;

    /// <summary>Whether an app is open on this attempt: set by a launch, cleared by a close or a storage clear (upstream's <c>handle.session</c>). A read or an input before one is <c>INVALID_STATE</c>.</summary>
    private bool _appSession;

    /// <summary>True after <see cref="CloseAppAsync"/> explicitly ended the session on this attempt, until a later launch opens one again (upstream's <c>handle.appClosed</c>).</summary>
    private bool _appClosed;

    /// <summary>True while <see cref="CloseAppAsync"/> is in flight, blocking new device-only recovery opens without committing <see cref="_appClosed"/> if close fails or aborts (upstream's <c>handle.closingApp</c>).</summary>
    private bool _closingApp;

    private ViewportSize? _knownViewport;

    /// <summary>Whether agent-device reported <see cref="_knownViewport"/>, rather than a capture reading it off its nodes.</summary>
    private bool _knownViewportReported;

    private readonly (string Target, string? HostId, int Slot) _slot;

    /// <summary>The id of the attempt this surface runs, the id a call made inside that attempt's flow names.</summary>
    private readonly string _attemptId;

    private MobileSurface(
        MobileRuntime runtime,
        MobileStartInfo info,
        SlotBinding? binding,
        string name,
        string where,
        DeviceWorker worker
    )
    {
        _runtime = runtime;
        _name = name;
        _app = runtime.Options.App;
        _projectRoot = info.ProjectRoot;
        _artifactsDir = info.ArtifactsDir;
        _screenSink = info.Screen;
        _timing = info.OnTiming;
        ActionTimeout = info.ActionTimeout;
        _binding = binding;
        _where = where;
        _worker = worker;
        _worker.ActiveSurface = this;
        _inflight = runtime.InflightOf(info.TargetName, info.WorkerSlot, binding);
        _slot = (info.TargetName, info.HostId, info.WorkerSlot);
        _attemptId = info.AttemptId;
        _runId = info.RunId;
        _targetName = info.TargetName;
        _receiptDir = info.ReceiptDir ?? runtime.ReceiptDirOf(info.TargetName, info.HostId);
        if (runtime.Pool.Recorder is { } provider && DeviceProviders.TravelledLease(binding) is { } lease)
        {
            _leaseRecorder = new LeaseRecorder(provider, lease, info.RunId, info.TargetName, info.AttemptId, info.Env);
        }
        InstalledApp = binding?.InstalledApp;
    }

    public string Route { get; private set; } = "";

    /// <summary>The id of the attempt this surface runs; the one the attempt's flow names.</summary>
    internal string AttemptId => _attemptId;

    /// <summary>Whether the session is one the user opened and this run attached to: nothing boots under it and nothing closes it. Upstream's <c>device.attached</c>.</summary>
    internal bool IsAttached => _binding?.Attached == true;

    /// <summary>
    /// The budget of one input (a tap or other node action, a point action, typing, a key, <c>back</c>): <c>actionTimeout</c>. Upstream passes
    /// each call its remaining budget, <c>operation.timeoutMs</c>: the handle sets it from the call of each action, for the inputs that take none.
    /// </summary>
    public TimeSpan ActionTimeout { get; internal set; }

    public MobileOptions Options => _runtime.Options;

    /// <summary>The device this worker drives: the pool's binding for its slot. Empty leaves the choice to agent-device.</summary>
    public DeviceSelection Selection => DevicePool.DeviceSelectionFor(Options.Platform, _binding);

    /// <summary>The app the build <c>appPath</c> installed, once a device provider (or the suite) has.</summary>
    public string? InstalledApp { get; set; }

    /// <summary>The app <c>app.open()</c> launches: the target's bundle id, else the app its build installed.</summary>
    public string? PinnedApp => DeviceBindings.PinnedApp(_app, InstalledApp);

    /// <summary>The build the target names, resolved against the project root.</summary>
    public string? BuildPath => _app.AppPath is null ? null : Path.GetFullPath(_app.AppPath, _projectRoot);

    /// <summary>The build the target's <c>appPath</c> names, as declared.</summary>
    public string? AppPath => _app.AppPath;

    /// <summary>
    /// Who acts through this session when a caller does not say: the members that take no <see cref="OperationContext"/> (the ones
    /// the engine session had before it). The default is the agent's.
    /// </summary>
    [Obsolete(
        "Every action now carries an OperationContext: call the overload that takes one. Removed in the next release."
    )]
    public ActionOrigin Origin
    {
        get => _origin == OperationOrigin.Test ? ActionOrigin.Test : ActionOrigin.Agent;
        set => _origin = value == ActionOrigin.Test ? OperationOrigin.Test : OperationOrigin.Agent;
    }

    private OperationOrigin _origin = OperationOrigin.Agent;

    internal OperationContext DefaultContext =>
        _origin == OperationOrigin.Test ? OperationContext.Test : OperationContext.Agent;

    /// <summary>The device members of this session, unrecorded: the fixture the legacy session tests read. A mobile context's members come from the handle's <see cref="MobileExtension"/>.</summary>
    internal Device Device => _device ??= new Device(this, Held);

    /// <summary>The revocable handle the attempt's scope drives this surface through, or null for a surface no scope started.</summary>
    internal RevocableHandle<MobileSurface>? Held { get; set; }

    private Device? _device;

    /// <summary>The agent-device client of the live session, or <c>INVALID_STATE</c> once it closed.</summary>
    internal IDeviceClient Client =>
        _worker.Tracked ??= _worker.Client switch
        {
            null => throw DeviceSupport.InvalidState("the agent-device engine is not initialized"),
            ICancellableDeviceClient cancellable => cancellable,
            var client => new TrackedClient(client, _inflight),
        };

    /// <summary>The agent-device session and the device it runs on; <c>INVALID_STATE</c> before the boot or after the session closed (upstream's <c>boundDevice</c>).</summary>
    internal BoundDevice BoundDevice =>
        _worker.Bound ?? throw DeviceSupport.InvalidState("the agent-device engine is not initialized");

    /// <summary>The agent-device session this worker drives its device under.</summary>
    internal string SessionName => _name;

    /// <summary>The session and device this worker drives, for the error messages whose recovery is per device.</summary>
    internal string Where => _where;

    /// <summary>The target, the host that prepared the worker, and the worker slot the attempt runs on.</summary>
    internal (string Target, string? HostId, int Slot) Slot => _slot;

    /// <summary>Whether the target pins an app for <c>app.open()</c>, <c>app.restart()</c>, and <c>context.storage.clear()</c> to launch.</summary>
    private bool ManagesApp => _app.BundleId is not null || _app.AppPath is not null;

    /// <summary>
    /// Upstream's <c>startAttempt</c> waits for the commands an earlier attempt abandoned before anything of this one goes out. The wait is
    /// bounded by the launch timeout, as the web engine's connects are, so a start given no token still ends.
    /// </summary>
    private static async Task SettleBeforeStartAsync(InflightCommands inflight, CancellationToken cancellationToken)
    {
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        bound.CancelAfter(E2EDefaults.LaunchTimeout);
        try
        {
            await inflight.SettleAsync(bound.Token).ConfigureAwait(false);
        }
        catch (EngineException ex)
            when (ex.Code == EngineErrorCodes.Cancelled && !cancellationToken.IsCancellationRequested)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"device commands an earlier attempt abandoned did not settle within {E2EDefaults.LaunchTimeout.TotalSeconds:0} s",
                retryable: false,
                ex
            );
        }
    }

    /// <summary>Whether a launch's device names the worker's device, case-insensitively, by name, id, or normalized id. Upstream's <c>matchesPrimary</c>.</summary>
    private static bool MatchesPrimary(MobilePlatform platform, SlotBinding binding, string device)
    {
        if (binding.Device is { } name && string.Equals(name, device, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (binding.DeviceId is not { } id)
        {
            return false;
        }

        return string.Equals(id, device, StringComparison.OrdinalIgnoreCase)
            || string.Equals(
                DeviceBindings.ReservationId(platform, id),
                DeviceBindings.ReservationId(platform, device),
                StringComparison.Ordinal
            );
    }

    /// <summary>
    /// Starts an attempt on the slot's worker. A worker the engine still holds keeps its client and booted device, so its attempt
    /// boots nothing again (upstream's <c>startAttempt</c> on a live surface); a retained recording is finished first, and a start that
    /// cannot finish it fails with the worker kept, so the next attempt tries again.
    /// </summary>
    internal static async Task<MobileSurface> StartAsync(
        MobileRuntime runtime,
        MobileStartInfo info,
        CancellationToken cancellationToken
    )
    {
        var device = runtime.Pool.LaunchDevice(info.Overrides);
        runtime.ClaimSlot(info.TargetName, info.HostId, info.WorkerSlot);
        MobileSurface started;
        DeviceWorker worker;
        Action? claim = null;
        try
        {
            var owner = new SessionOwner(info.TargetName, info.HostId, info.RunId);
            var binding = info.Another?.Binding
                ?? info.Binding
                ?? runtime.Pool.Binding(owner, info.WorkerSlot, info.Env);
            var session = info.Another?.Session
                ?? info.Session
                ?? (binding is { Attached: true, Session: { } driven } ? driven : null)
                ?? runtime.Pool.Session(owner, info.WorkerSlot);
            if (device is not null)
            {
                if (info.Another is null && binding is null)
                {
                    binding = new SlotBinding { Device = device };
                }
                else if (
                    info.Another is null
                    && binding is not null
                    && !MatchesPrimary(runtime.Options.Platform, binding, device)
                )
                {
                    // A launch naming another device opens one of its own beside the worker's device, as upstream's openAnother.
                    var contextSession = runtime.Pool.ContextSessionFor(session);
                    var skip = runtime.DrivenDevices();
                    if (info.ReadReservedDevices is { } readReserved)
                    {
                        skip.UnionWith(await readReserved(cancellationToken).ConfigureAwait(false));
                    }
                    var next = await runtime
                        .Pool.AcquireAsync(
                            owner,
                            info.Env,
                            contextSession,
                            skip,
                            new AcquireOptions { Device = device },
                            info.Log,
                            cancellationToken
                        )
                        .ConfigureAwait(false);
                    if (next is null)
                    {
                        throw new EngineException(
                            "UNSUPPORTED_CAPABILITY",
                            $"device {device} is already in use or reserved for another worker",
                            retryable: false
                        );
                    }

                    binding = next;
                    session = contextSession;
                }
            }

            // An attached session is the user's: this worker holds it in this process until it is disposed and its commands settle. The
            // run's own provision shares the owner, a second driver is refused. Upstream's `startWorker` with `claimAttached`.
            if (
                binding is { Attached: true, Session: { } attachedSession }
                && !runtime.HasWorker(info.TargetName, info.HostId, info.WorkerSlot)
            )
            {
                // A worker started without prepare's data is its own owner, as upstream's gets a run id of its own, so it never joins
                // provision's hold of the same run.
                claim = MobileAttach.ClaimAttached(
                    runtime,
                    attachedSession,
                    info.Another is not null ? $"{Guid.NewGuid()}\0unprepared" : $"{info.RunId}\0{info.TargetName}",
                    ClaimKind.Worker,
                    attachedSession
                );
            }

            await SettleBeforeStartAsync(
                    runtime.InflightOf(info.TargetName, info.WorkerSlot, binding),
                    cancellationToken
                )
                .ConfigureAwait(false);
            var label = DeviceBindings.DeviceLabel(binding);
            var where = $"session {session}{(label is null ? "" : $" on {label}")}";
            worker = runtime.WorkerOf(info.TargetName, info.HostId, info.WorkerSlot, binding);
            worker.ReleaseClaim ??= claim;
            claim = null;
            worker.Client ??= runtime.CreateClient(session, binding);
            started = new MobileSurface(runtime, info, binding, session, where, worker);
        }
        catch
        {
            // A claim no worker holds yet.
            claim?.Invoke();
            runtime.ReleaseSlot(info.TargetName, info.HostId, info.WorkerSlot);
            throw;
        }

        try
        {
            // A restore the last attempt's end could not make is made before this attempt runs: a failure here fails the launch, not a
            // test that never asked for another locale.
            // .NET-only bound: a caller's token may never cancel, and the restore request has no timeout of its own.
            using var restoreBudget = new CancellationTokenSource(E2EDefaults.LaunchTimeout);
            using var restoring = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken,
                restoreBudget.Token
            );
            await started.RestoreLocaleAsync(restoring.Token).ConfigureAwait(false);
            await started.ResetRetainedRecordingAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // The worker keeps its client and its recording: the next attempt finishes or resets them.
            runtime.ReleaseSlot(info.TargetName, info.HostId, info.WorkerSlot);
            throw;
        }

        if (worker.Bound is null)
        {
            try
            {
                await started.BootAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                // The boot may have opened the agent-device session. Close it without hiding why the boot failed. What the receipt names stays
                // for the next worker: a start that fails wipes nothing more (upstream's `dispose` of a surface that never bound).
                worker.Lifecycle?.Detach();
                worker.Lifecycle = null;
                await started
                    .CloseAsync(E2EDefaults.CleanupTimeout, CancellationToken.None)
                    .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                throw;
            }
        }
        else
        {
            // Upstream's `open`: what the last attempt left on the device is wiped before this one runs, and a failure keeps the worker.
            try
            {
                await started.DrainStateAsync(null, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                started.EndNow();
                if (ReferenceEquals(worker.ActiveSurface, started))
                {
                    worker.ActiveSurface = null;
                }

                runtime.ReleaseSlot(info.TargetName, info.HostId, info.WorkerSlot);
                throw;
            }
        }

        runtime.Register(started);
        started.TellEnvironment(info.Environment);
        return started;
    }

    /// <summary>
    /// Finishes what an earlier attempt left on the device before this one starts (upstream's <c>startAttempt</c>, first its
    /// <c>recording</c> checks). A provider's recording is stopped, and a native one is reset by closing its agent-device session;
    /// either that fails and the error goes to the caller.
    /// </summary>
    private async Task ResetRetainedRecordingAsync(CancellationToken cancellationToken)
    {
        switch (_worker.Recording)
        {
            case LeaseRecording lease:
                await StopLeaseRecordingAsync(_worker, lease, cancellationToken).ConfigureAwait(false);
                break;
            case ScreenRecording video:
                if (!IsAttached)
                {
                    await CommandAsync("reset video recording", DeviceMethods.SessionsClose, null, cancellationToken)
                        .ConfigureAwait(false);
                }
                else if (video.Confirmed)
                {
                    // Closing would end the user's session: stop the recording instead, and fail the launch when the device will not.
                    try
                    {
                        await StopScreenRecordingAsync(video, cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception cause) when (!cancellationToken.IsCancellationRequested)
                    {
                        throw new EngineException(
                            EngineErrorCodes.EngineFailure,
                            $"the last handle's video recording in agent-device session \"{_name}\" did not stop ({cause.Message}), and this run does not reset a session it attached to; stop the recording in that session, then run again",
                            retryable: false,
                            cause
                        );
                    }
                }

                ClearRecording(_worker, video);
                _worker.DeviceOnlySession = false;
                ScreenReplaced();
                break;
        }
    }

    /// <summary>Tells the trace what the attempt runs on. The trace is a reader of the attempt, so a hook that throws never fails it.</summary>
    private void TellEnvironment(Action<IReadOnlyDictionary<string, string>>? environment)
    {
        var facts = new Dictionary<string, string> { ["platform"] = Options.Platform.WireName() };
        if (DeviceBindings.DeviceLabel(_binding) is { } device)
        {
            facts["device"] = device;
        }

        try
        {
            environment?.Invoke(facts);
        }
        catch (Exception)
        {
            // The trace is a reader of the attempt, never a reason it fails.
        }
    }

    /// <summary>
    /// Runs one agent-device command under a cancellation token and translates its failure. Fixture methods route
    /// through here too, so none carries its own error mapping.
    /// </summary>
    public Task<T> CommandAsync<T>(
        string label,
        Func<IDeviceClient, CancellationToken, Task<T>> run,
        CancellationToken cancellationToken,
        CancellationToken timeoutSignal = default,
        Func<bool>? inputSent = null
    )
    {
        var client = Client;
        return DeviceErrors.RunCommandAsync(
            label,
            token => Track(run(client, token)),
            cancellationToken,
            _where,
            timeoutSignal,
            inputSent
        );
    }

    /// <summary>The budget one input runs under. Its device commands stay in flight until they settle. Upstream's <c>inputBudget</c>.</summary>
    internal InputBudget InputBudget(
        string label,
        CancellationToken signal,
        CancellationToken timeoutSignal = default
    ) => InputBudget(label, ActionTimeout, signal, timeoutSignal);

    /// <summary>The budget of one operation on <paramref name="timeout"/>, such as the <c>timeout</c> a locate gets. Upstream's <c>inputBudget(label, timeoutMs)</c>.</summary>
    internal InputBudget InputBudget(
        string label,
        TimeSpan timeout,
        CancellationToken signal,
        CancellationToken timeoutSignal = default
    ) =>
        new(
            label,
            timeout,
            pending => Track(pending),
            _runtime.Clock,
            signal,
            _timing,
            timeoutSignal,
            () => _unchangedCapture = null
        );

    /// <summary>
    /// Runs <paramref name="work"/> and reports how long it took under <c>mobile.{phase}</c>, whether it succeeds, fails or is cancelled. A
    /// listener that throws never fails the work it observes. Upstream's <c>timed</c>.
    /// </summary>
    internal async Task<T> TimedAsync<T>(string phase, Func<Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        if (_timing is null)
        {
            return await work().ConfigureAwait(false);
        }

        var started = _runtime.Clock.GetUtcNow();
        try
        {
            return await work().ConfigureAwait(false);
        }
        finally
        {
            DeviceSupport.ReportTiming(_timing, phase, (_runtime.Clock.GetUtcNow() - started).TotalMilliseconds);
        }
    }

    /// <summary><see cref="TimedAsync{T}(string, Func{Task{T}})"/> over work that returns nothing.</summary>
    internal async Task TimedAsync(string phase, Func<Task> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        await TimedAsync<object?>(phase, async () =>
            {
                await work().ConfigureAwait(false);
                return null;
            })
            .ConfigureAwait(false);
    }

    /// <summary>Registers one device command as in flight until it settles. Upstream's <c>track</c>.</summary>
    internal Task<T> Track<T>(Task<T> pending)
    {
        _inflight.Track(pending);
        return pending;
    }

    /// <summary>Registers one device command as in flight until it settles. Upstream's <c>track</c>.</summary>
    internal Task Track(Task pending)
    {
        _inflight.Track(pending);
        return pending;
    }

    /// <summary>Waits for every command an earlier attempt abandoned. Upstream's <c>settleInflight</c>.</summary>
    internal Task SettleInflightAsync(CancellationToken cancellationToken) => _inflight.SettleAsync(cancellationToken);

    /// <summary>Runs <paramref name="done"/> right away when no device command is still pending, else once every dispatched one has settled. Upstream's <c>whenSettled</c>.</summary>
    public void WhenSettled(Action done) => _inflight.WhenSettled(done);

    /// <summary>Sends an input under its operation's budget, or directly from a fixture call, which has none. Upstream's <c>sendInput</c>.</summary>
    internal static Task<T> SendInputAsync<T>(
        InputBudget? input,
        Func<Task<T>> dispatch,
        CancellationToken cancellationToken,
        TimeSpan? minimum = null,
        bool swipe = false
    ) =>
        input is null ? dispatch()
        : swipe ? input.SwipeAsync(_ => dispatch(), cancellationToken, minimum)
        : input.SendAsync(_ => dispatch(), cancellationToken, minimum);

    public Task<JsonNode?> CommandAsync(
        string label,
        string method,
        JsonObject? options,
        CancellationToken cancellationToken
    ) => CommandAsync(label, (client, token) => client.CallAsync(method, options, token), cancellationToken);

    /// <summary>
    /// Queries the foreground app of the active session. Fails with <c>INVALID_STATE</c> (<c>APP_NOT_OPEN</c>) when this handle recovered a
    /// device-only session without launching an app (on iOS, agent-device would otherwise fail with <c>COMMAND_FAILED</c> for an identity-free
    /// session). Upstream's <c>foregroundApp</c>.
    /// </summary>
    internal async Task<JsonNode?> ForegroundAppAsync(CancellationToken cancellationToken)
    {
        if (_worker.DeviceOnlySession && !_appSession)
        {
            throw DeviceSupport.InvalidState(
                "context.foregroundApp failed: no app is open in this session; call app.open() first"
            );
        }

        return await CommandAsync(
                "context.foregroundApp",
                DeviceMethods.CommandAppState,
                new JsonObject(),
                cancellationToken
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Runs one device-level agent-device command that may run before <c>app.open()</c> (on a fresh worker, or after a failed test recycled the
    /// worker and closed the previous session). When agent-device refuses the command for a missing session and this handle has not explicitly
    /// closed the app with <c>app.close()</c>, opens a device-only session without launching any app and retries the command once. Upstream's
    /// <c>deviceCommand</c>.
    /// </summary>
    internal async Task<T> DeviceCommandAsync<T>(
        string label,
        Func<IDeviceClient, CancellationToken, Task<T>> run,
        CancellationToken cancellationToken
    )
    {
        var client = Client;
        var held = Held;
        Exception? missingSession = null;
        try
        {
            return await Timing
                .RaceAbortAsync(() => Track(run(client, cancellationToken)), cancellationToken, label)
                .ConfigureAwait(false);
        }
        catch (Exception cause) when (CanRecoverDeviceSession(held, cancellationToken, cause))
        {
            missingSession = cause;
        }
        catch (Exception cause)
        {
            throw DeviceErrors.TranslateError(cause, label, _where);
        }

        try
        {
            await EnsureDeviceSessionAsync(client, cancellationToken).ConfigureAwait(false);
            AssertHandleOpen(held);
            if (_appClosed || _closingApp)
            {
                throw missingSession!;
            }

            return await Timing
                .RaceAbortAsync(() => Track(run(client, cancellationToken)), cancellationToken, label)
                .ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            throw DeviceErrors.TranslateError(cause, label, _where);
        }
    }

    private bool CanRecoverDeviceSession(
        RevocableHandle<MobileSurface>? held,
        CancellationToken cancellationToken,
        Exception cause
    )
    {
        if (cancellationToken.IsCancellationRequested || !DeviceErrors.IsNoSession(cause))
        {
            return false;
        }

        if (held is { Current: null })
        {
            return false;
        }

        if (_appSession)
        {
            return false;
        }

        return !_appClosed && !_closingApp;
    }

    /// <summary>
    /// Opens a device-only agent-device session (no app launched) when a device command meets a missing session before <c>app.open()</c>.
    /// Concurrent callers share the single in-flight open, and a race against a session that just became active is ignored so callers proceed
    /// to retry their command. Leaves the app session unset so screen reads still require <c>app.open()</c> or <c>screen.navigate()</c>.
    /// Upstream's <c>ensureDeviceSession</c>.
    /// </summary>
    private Task EnsureDeviceSessionAsync(IDeviceClient client, CancellationToken cancellationToken) =>
        Timing.RaceAbortAsync(() => AcquireOpeningDeviceSession(client), cancellationToken, "open device session");

    private Task AcquireOpeningDeviceSession(IDeviceClient client)
    {
        lock (_worker.OpeningDeviceSessionGate)
        {
            if (_worker.OpeningDeviceSession is { } existing)
            {
                return existing;
            }

            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var pending = completion.Task;
            _worker.OpeningDeviceSession = pending;
            _ = pending.ContinueWith(
                static task => _ = task.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default
            );
            _ = OpenDeviceSessionAsync(client, completion);
            return pending;
        }
    }

    [SlopwatchSuppress("SW003", "Another open won the session race, matching upstream: the command retry proceeds")]
    private async Task OpenDeviceSessionAsync(IDeviceClient client, TaskCompletionSource completion)
    {
        Exception? failure = null;
        try
        {
            await client
                .CallAsync(
                    DeviceMethods.AppsOpen,
                    Selection.ToArgs(("snapshot", JsonValue.Create(false))),
                    CancellationToken.None
                )
                .ConfigureAwait(false);
            if (ReferenceEquals(_worker.Tracked, client) && _worker.ActiveSurface?._appSession != true)
            {
                _worker.DeviceOnlySession = true;
            }
        }
        catch (Exception cause) when (DeviceErrors.IsSessionAlreadyActive(cause))
        {
            // Another open won the race for the session: the command retry proceeds.
        }
        catch (Exception cause)
        {
            failure = cause;
        }

        lock (_worker.OpeningDeviceSessionGate)
        {
            if (ReferenceEquals(_worker.OpeningDeviceSession, completion.Task))
            {
                _worker.OpeningDeviceSession = null;
            }
        }

        if (failure is null)
        {
            completion.TrySetResult();
        }
        else
        {
            completion.TrySetException(failure);
        }
    }

    private async Task BootAsync(CancellationToken cancellationToken)
    {
        if (IsAttached)
        {
            // The user's session is open on its device already; a boot under it is not ours to make.
            _worker.Bound = new BoundDevice(
                _name,
                _binding?.DeviceId ?? "",
                _binding?.Device ?? _binding?.DeviceId ?? ""
            );
            return;
        }

        var booted = await CommandAsync(
                "boot",
                DeviceMethods.DevicesBoot,
                WarmedSessions.BootRequest(Selection),
                cancellationToken
            )
            .ConfigureAwait(false);
        AttachStateLifecycle(booted);
        await DrainStateAsync(null, cancellationToken).ConfigureAwait(false);
        _worker.Bound = new BoundDevice(_name, Text(booted?["id"]) ?? "", Text(booted?["device"]) ?? "");

        // Nothing is installed here: a device provider that installed the build from appPath says so on the binding,
        // and otherwise the suite installs it where it wants to, with app.install().
    }

    public Task OpenAsync(string url, CancellationToken cancellationToken)
    {
        // A device app has no URL: app.open() is the fresh launch of the pinned app.
        if (DeviceLinks.IsLink(url))
        {
            return Task.FromException(
                DeviceSupport.Unsupported(
                    "a device app has no URL to open; app.open() launches the pinned app, and a deep link opens with screen.navigate"
                )
            );
        }

        // A provider whose agent lives inside the running app cannot relaunch it: the open attaches to the app you launched.
        return Options.Provider is { AttachesToRunningApp: true }
            ? AttachAsync(cancellationToken)
            : RestartAsync(cancellationToken);
    }

    /// <summary>
    /// The engine session's link open: an agent's link is locked to http(s) and <c>app.linkBase</c>'s scheme
    /// (<see cref="DeviceLinks.NavigationLink"/>), a test's <c>Screen.NavigateAsync</c> takes a custom deep link too
    /// (<see cref="DeviceLinks.ScreenLink"/>), by <see cref="OperationContext.Origin"/> as upstream's <c>navigate</c> of the handle in
    /// <c>mobile/src/handle.ts</c> does.
    /// </summary>
    public Task OpenLinkAsync(string url, OperationContext context, CancellationToken cancellationToken) =>
        NavigateAsync(url, null, context, cancellationToken);

    /// <summary>
    /// <c>navigate</c> of the handle: an agent's link is locked to http(s) and <c>app.linkBase</c>'s scheme (<see cref="DeviceLinks.NavigationLink"/>), a
    /// test's <c>Screen.NavigateAsync</c> takes a custom deep link too (<see cref="DeviceLinks.ScreenLink"/>), into <paramref name="app"/> (the <c>app</c>
    /// of <see cref="MobileNavigateOptions"/>) or the pinned app. Upstream's <c>navigate</c> in <c>mobile/src/handle.ts</c>.
    /// </summary>
    public Task NavigateAsync(string url, string? app, OperationContext context, CancellationToken cancellationToken) =>
        AppOperationAsync(cancellationToken, () => NavigateCoreAsync(url, app, context, cancellationToken));

    private async Task NavigateCoreAsync(
        string url,
        string? app,
        OperationContext context,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(context);
        var target =
            context.Origin == OperationOrigin.Agent
                ? DeviceLinks.NavigationLink(url, _app.LinkBase)
                : DeviceLinks.ScreenLink(url, _app.LinkBase);
        await OpenLinkAsync(
                target,
                app,
                cancellationToken,
                InputBudget("open link", context.Timeout ?? ActionTimeout, cancellationToken, context.TimeoutSignal)
            )
            .ConfigureAwait(false);
    }

    private async Task AttachAsync(CancellationToken cancellationToken)
    {
        var app = PinnedApp
            ?? throw DeviceSupport.Unsupported(
                $"launching the app needs the target's `app.bundleId`, or {UninstalledBuild}"
            );
        await OpenAppAsync(app, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// <c>app.open()</c>: <see cref="RestartAsync(CancellationToken, InputBudget?)"/> under the call's budget, which bounds the launch and
    /// the initial accessibility snapshot. Upstream's <c>openRequestedApp</c> under <c>operate</c>.
    /// </summary>
    public Task RestartAsync(OperationContext operation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return RestartAsync(
            cancellationToken,
            InputBudget("app.open", operation.Timeout ?? Time.Unbounded, cancellationToken, operation.TimeoutSignal)
        );
    }

    /// <summary>
    /// <c>app.open(options)</c>: starts the requested app fresh unless this handle launched it and has not closed it since, else brings it forward; restart
    /// relaunches it either way, keeping its data. Upstream's <c>openRequestedApp</c>.
    /// </summary>
    internal Task OpenRequestedAppAsync(
        object? options,
        OperationContext operation,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(operation);
        return AppOperationAsync(cancellationToken, async () =>
        {
            await OpenRequestedAppCoreAsync(options, operation, cancellationToken).ConfigureAwait(false);
            return true;
        });
    }

    private async Task OpenRequestedAppCoreAsync(
        object? options,
        OperationContext operation,
        CancellationToken cancellationToken
    )
    {
        var requested = MobileAppOpenOptionsOf(options);
        if (requested.App is not null && string.IsNullOrWhiteSpace(requested.App))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "app.open({ app }) takes a bundle id, package, or display name"
            );
        }

        var app = requested.App
            ?? PinnedApp
            ?? throw DeviceSupport.Unsupported($"app.open() needs the target's `app.bundleId`, or {UninstalledBuild}");
        var running = _appSession && (app == PinnedApp || app == _appIdentity);
        var relaunch = !running || requested.Restart;
        var hasLaunchOptions =
            requested.LaunchArguments is not null
            || requested.LaunchArgumentValues is not null
            || requested.Permissions is not null
            || requested.AllPermissions;
        if (running && !requested.Restart && hasLaunchOptions)
        {
            var hint =
                app == PinnedApp && Options.Provider is not { AttachesToRunningApp: true } && !IsAttached
                    ? " or call app.close() first"
                    : "";
            throw new TestException("INVALID_ARGUMENT", $"the app is already running; pass {{ restart: true }}{hint}");
        }

        await OpenAppAsync(
                app,
                new OpenAppOptions
                {
                    Relaunch = relaunch,
                    LaunchArguments = requested.LaunchArguments,
                    LaunchArgumentValues = requested.LaunchArgumentValues,
                    Permissions = requested.Permissions,
                    AllPermissions = requested.AllPermissions,
                },
                cancellationToken,
                InputBudget("app.open", operation.Timeout ?? Time.Unbounded, cancellationToken, operation.TimeoutSignal)
            )
            .ConfigureAwait(false);
    }

    /// <summary>The options of <c>app.open()</c>: an engine options object, a plain <see cref="AppOpenOptions"/>, or none.</summary>
    private static MobileAppOpenOptions MobileAppOpenOptionsOf(object? options) =>
        options switch
        {
            null => new MobileAppOpenOptions(),
            MobileAppOpenOptions mobile => mobile,
            AppOpenOptions core => new MobileAppOpenOptions { Restart = core.Restart },
            _ => throw new TestException("INVALID_ARGUMENT", "app.open() takes an options object"),
        };

    /// <summary>Launches the pinned app fresh: the device's "recreate the context".</summary>
    public async Task RestartAsync(CancellationToken cancellationToken, InputBudget? budget = null)
    {
        var app = PinnedApp
            ?? throw DeviceSupport.Unsupported(
                $"launching the app needs the target's `app.bundleId`, or {UninstalledBuild}"
            );
        await OpenAppAsync(app, new OpenAppOptions { Relaunch = true }, cancellationToken, budget)
            .ConfigureAwait(false);
    }

    /// <summary>Clears the pinned app's persisted state and leaves it closed: the device equivalent of a fresh context. The next <c>app.open()</c> launches it fresh. Upstream's <c>reset</c>.</summary>
    public Task ClearStateAsync(CancellationToken cancellationToken) =>
        AppOperationAsync(cancellationToken, () => ClearStateCoreAsync(cancellationToken));

    [SlopwatchSuppress(
        "SW003",
        "A runtime or provider that cannot reset permissions keeps them, and the clear still succeeds, as upstream's reset does"
    )]
    private async Task ClearStateCoreAsync(CancellationToken cancellationToken)
    {
        var app = PinnedApp
            ?? throw DeviceSupport.Unsupported(
                $"context.storage.clear() needs the target's `app.bundleId`, or {UninstalledBuild}"
            );
        JsonNode? cleared;
        try
        {
            cleared = await CommandAsync(
                    "clear app state",
                    DeviceMethods.SettingsUpdate,
                    Selection.ToArgs(
                        ("setting", JsonValue.Create("clear-app-state")),
                        ("state", JsonValue.Create("clear")),
                        ("app", JsonValue.Create(app))
                    ),
                    cancellationToken
                )
                .ConfigureAwait(false);
        }
        catch (Exception error) when (DeviceErrors.IsAppNotInstalled(error))
        {
            throw DeviceErrors.AppNotInstalled(error, app, _where, "clear app state of");
        }

        // Cleared state is closed: the next app.open() launches it fresh.
        _appSession = false;
        _appIdentity = null;
        _launching = false;
        ScreenReplaced();
        if (Options.Platform != MobilePlatform.Ios)
        {
            return;
        }

        try
        {
            await SetAllPermissionsAsync(app, PermissionState.Reset, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception cause)
            when (cause is EngineException { Code: EngineErrorCodes.UnsupportedCapability }
                || DeviceErrors.IsProviderRefusal(cause)
            )
        {
            // A simulator whose runtime or provider cannot reset permissions keeps them; the data is cleared either way.
        }

        // agent-device leaves the App Groups, where an app may keep its login.
        var options = new CommandExecOptions { Env = _runtime.StateEnvironment(), Signal = cancellationToken };
        await DeviceErrors
            .RunCommandAsync(
                "clear app state",
                async _ =>
                {
                    await Track(IosState.ClearIosAppGroupsAsync(cleared, options, _runtime.StateRunner))
                        .ConfigureAwait(false);
                    return true;
                },
                cancellationToken,
                _where
            )
            .ConfigureAwait(false);
    }

    public Task BackAsync(CancellationToken cancellationToken) => BackAsync(DefaultContext, cancellationToken);

    public async Task BackAsync(OperationContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        RequireApp();
        var input = InputBudget("back", cancellationToken, context.TimeoutSignal);
        var before = _latestScreen;
        await CommandAsync(
                "back",
                (client, token) =>
                    SendInputAsync(
                        input,
                        () => client.CallAsync(DeviceMethods.CommandBack, ActionSettle(context), token),
                        token
                    ),
                cancellationToken
            )
            .ConfigureAwait(false);
        MarkAction(before);
    }

    public Task<Observation> ObserveAsync(CancellationToken cancellationToken) =>
        ObserveAsync(ActionTimeout, cancellationToken);

    /// <summary>
    /// Observes the screen within <paramref name="timeout"/>, the operation budget that bounds every device command of the observation:
    /// the snapshot and the viewport probe share it (upstream's <c>observe</c> under <c>inputBudget('observe', operation.timeoutMs)</c>).
    /// </summary>
    public Task<Observation> ObserveAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        ObserveAsync(null, timeout, cancellationToken);

    /// <summary>
    /// Reads the screen size in the coordinate space of screen taps under one <c>screen.viewport</c> budget shared by the snapshot and the
    /// viewport probe (upstream's <c>AgentDeviceSurface.viewport</c>). It binds no generation, so refs of an earlier observation stay valid.
    /// </summary>
    public Task<ViewportSize> ViewportAsync(CancellationToken cancellationToken) =>
        ViewportAsync(ActionTimeout, cancellationToken);

    /// <summary><see cref="ViewportAsync(CancellationToken)"/> under the operation budget <paramref name="timeout"/> (upstream's <c>viewport(operation, budget)</c>).</summary>
    public async Task<ViewportSize> ViewportAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        var budget = InputBudget("screen.viewport", timeout, cancellationToken);
        var raw = await SnapshotOrEmptyAsync(Options.Snapshot == SnapshotMode.Interactive, budget, cancellationToken)
            .ConfigureAwait(false);
        var projected = Project(raw);
        return ShownViewport(await ViewportForAsync(projected.Screen, budget, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// <see cref="ObserveAsync(TimeSpan, CancellationToken)"/> with <paramref name="options"/>: with <see cref="ObserveOptions.Pixels"/> the
    /// screenshot is taken under the same budget as the snapshot and the viewport probe (upstream's <c>observe(operation, options)</c>).
    /// </summary>
    public async Task<Observation> ObserveAsync(
        ObserveOptions? options,
        TimeSpan timeout,
        CancellationToken cancellationToken
    )
    {
        RequireApp();
        if (options is { Pixels: true, FullPage: true })
        {
            throw new EngineException(
                "UNSUPPORTED_CAPABILITY",
                "a device observation captures the screen; there is no page beyond it to capture"
            );
        }

        var budget = InputBudget("observe", timeout, cancellationToken);
        var raw = await SnapshotOrEmptyAsync(Options.Snapshot == SnapshotMode.Interactive, budget, cancellationToken)
            .ConfigureAwait(false);
        var projected = Project(raw);
        _generation = projected.Index.ToDictionary(entry => entry.Id, entry => Bind(entry, projected));
        var viewport = await ViewportForAsync(projected.Screen, budget, cancellationToken).ConfigureAwait(false);
        var shown = ShownViewport(viewport);
        Route = LocationFor(raw, projected, viewport) ?? "";
        var (pixels, maskedRegionCount) =
            options?.Pixels == true
                ? await CapturePixelsAsync(projected, viewport, options.Comparable, budget, cancellationToken)
                    .ConfigureAwait(false)
                : (null, null);
        return new Observation
        {
            Route = Route,
            Pixels = pixels,
            MaskedRegionCount = maskedRegionCount,
            Roots = [SnapshotProjection.ScreenRoot(projected.Roots, shown)],
            Viewport = new TraceViewport((int)Math.Round(shown.Width), (int)Math.Round(shown.Height)),
            Truncated = raw.Truncated || raw.Sparse,
            KeyboardVisible = projected.Read.KeyboardVisible,
        };
    }

    public Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken) =>
        PerformAsync(node, action, DefaultContext, cancellationToken);

    public Task PerformAsync(
        SemanticNode node,
        LocatorAction action,
        OperationContext context,
        CancellationToken cancellationToken
    ) => _runtime.Actions.PerformAsync(this, node, action, context, cancellationToken);

    public Task PressAsync(string key, CancellationToken cancellationToken) =>
        _runtime.Actions.PressAsync(this, key, cancellationToken);

    /// <summary>One key to the focused field for <c>context.keyboard.press</c>: <see cref="PressAsync"/>, its budget named after the fixture call.</summary>
    internal Task PressFocusedKeyAsync(string key, CancellationToken cancellationToken) =>
        _runtime.Actions.PressAsync(this, key, "context.keyboard.press", cancellationToken);

    public Task SwipeAsync(LocatorAction.Swipe swipe, CancellationToken cancellationToken = default) =>
        SwipeAsync(swipe, DefaultContext, cancellationToken);

    /// <summary>The viewport swipe: upstream's <c>session.swipe(action, operation)</c>, through <c>perform(root, swipe)</c>.</summary>
    public Task SwipeAsync(LocatorAction.Swipe swipe, OperationContext context, CancellationToken cancellationToken) =>
        _runtime.Actions.SwipeAsync(this, swipe, context, cancellationToken);

    /// <summary>
    /// <see cref="LocatorAction.ScrollTo"/> on the screen: upstream's <c>perform(rootRef, scrollTo, operation)</c> on the observation root,
    /// which is <see cref="SnapshotProjection.RootId"/>.
    /// </summary>
    public Task ScrollToAsync(ScrollEdge edge, OperationContext context, CancellationToken cancellationToken) =>
        PerformAsync(
            new SemanticNode(new NodeRef(SnapshotProjection.RootId, "")),
            new LocatorAction.ScrollTo(edge),
            context,
            cancellationToken
        );

    public Task<EngineScreenshot> ScreenshotAsync(CancellationToken cancellationToken) =>
        ScreenshotAsync(ActionTimeout, cancellationToken);

    /// <summary>The masked screenshot within <paramref name="timeout"/>, the operation budget its snapshot and capture share.</summary>
    public Task<EngineScreenshot> ScreenshotAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        _runtime.Actions.ScreenshotAsync(this, timeout, cancellationToken);

    /// <summary>
    /// A redacted screenshot as a PNG <see cref="Blob"/>, within <paramref name="timeout"/>, the operation budget its snapshot and capture
    /// share. The device paints secure fields as dots, but the last typed character shows in clear, so every secure node's bounds are
    /// painted over before the image leaves. An image that cannot be redacted is not returned at all (upstream's <c>screenshot</c> in
    /// <c>mobile/src/surface.ts</c>).
    /// </summary>
    public async Task<Blob> ScreenshotArtifactAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        _ = _artifactsDir ?? throw DeviceSupport.InvalidState("screenshot outside an attempt");
        RequireApp();
        var masked = await MaskedScreenshotAsync(
                normalizeStatusBar: false,
                InputBudget("screenshot", timeout, cancellationToken),
                cancellationToken
            )
            .ConfigureAwait(false);
        return Blob.FromBytes(masked.Png, "image/png");
    }

    /// <summary>
    /// Ends this attempt (the handle's <c>Dispose</c>, once per test attempt). The device stays booted under its
    /// session for the next attempt on the slot, as upstream's <c>endAttempt</c> leaves its worker; the run's finish closes it, for a
    /// device with or without a lease.
    /// </summary>
    public ValueTask DisposeAsync()
    {
        var (timeout, signal) = EndBudget ?? (E2EDefaults.CleanupTimeout, CancellationToken.None);
        return new(EndAttemptAsync(timeout, signal));
    }

    /// <summary>The budget and signal the attempt's end runs under, when the host gave one. Upstream's <c>close(options)</c> takes them; the port's revocable handle disposes without arguments.</summary>
    internal (TimeSpan Timeout, CancellationToken Signal)? EndBudget { get; set; }

    /// <summary>
    /// Ends this attempt and closes the agent-device session it runs on, within a budget: a close that outlives it is abandoned, as one
    /// that fails is. The engine's worker is dropped with it (upstream's <c>endAttempt</c> then <c>dispose</c> without reuse).
    /// </summary>
    internal async Task CloseAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        var client = _worker.Client;
        _runtime.Unregister(this);
        ClearAttemptState();
        try
        {
            if (client is null)
            {
                return;
            }

            // Upstream's endAttempt, then dispose without reuse: a recording still marked is stopped before the session closes.
            await CleanupBudget
                .WithinAsync(token => StopDanglingAsync(token), timeout, cancellationToken)
                .ConfigureAwait(false);
            // After the stops settle: a stop that is still finalizing writes into this directory.
            DeleteVideoScratchOnceStopsSettle();
            // Upstream's `close` wipes what the attempt left before its worker is disposed. A wipe that fails leaves the worker, and its
            // dirty apps, for the next attempt's `open` or the worker's dispose to retry.
            await DrainStateAsync(timeout, cancellationToken).ConfigureAwait(false);
            // The budget absorbs a failed close, but a locale that could not be put back is the dispose's failure. It is reported
            // as soon as the restore fails, so a close that hangs past the budget cannot lose it.
            Exception? restoreFailure = null;
            Exception? scrubFailure = null;
            await CleanupBudget
                .WithinAsync(
                    token =>
                        DisposeWorkerAsync(
                            _runtime,
                            _slot,
                            _worker,
                            timeout,
                            reuse: null,
                            token,
                            onRestoreFailure: cause => restoreFailure = cause,
                            onScrubFailure: cause => scrubFailure = cause
                        ),
                    timeout,
                    cancellationToken
                )
                .ConfigureAwait(false);
            if (restoreFailure is not null)
            {
                ExceptionDispatchInfo.Capture(restoreFailure).Throw();
            }

            if (scrubFailure is not null)
            {
                ExceptionDispatchInfo.Capture(scrubFailure).Throw();
            }
        }
        finally
        {
            // After the close, as upstream clears `attempt` once `dispose` is done. Only the close that held the client frees the slot,
            // so a second close of the same session never frees the slot a newer attempt took.
            _runtime.ReleaseSlot(_slot.Target, _slot.HostId, _slot.Slot);
            _runtime.ReleaseDeviceLease();
        }
    }

    /// <summary>
    /// Ends this attempt and keeps its worker: the device stays booted for the next attempt on the slot (upstream's <c>endAttempt</c>).
    /// A provider's recording still marked is stopped, and a native one is stopped too; a stop that fails stays marked for the next
    /// attempt, which finishes it before it records.
    /// </summary>
    internal async Task EndAttemptAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        // The attempt is over: reject queued app operations before the cleanup below starts, while the worker stays.
        EndNow();
        try
        {
            await CleanupBudget
                .WithinAsync(token => StopDanglingAsync(token), timeout, cancellationToken)
                .ConfigureAwait(false);
            // After the stops settle: a stop that is still finalizing writes into this directory.
            DeleteVideoScratchOnceStopsSettle();
            // Upstream's `close`: a locale that could not be put back is reported once what the attempt left on the device is wiped.
            Exception? localeError = null;
            try
            {
                await RestoreLocaleWithinAsync(timeout, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception cause) when (!cancellationToken.IsCancellationRequested)
            {
                localeError = cause;
            }

            await DrainStateAsync(timeout, cancellationToken).ConfigureAwait(false);
            if (localeError is not null)
            {
                ExceptionDispatchInfo.Capture(localeError).Throw();
            }
        }
        finally
        {
            ClearAttemptState();
            if (_runtime.Unregister(this))
            {
                _runtime.ReleaseSlot(_slot.Target, _slot.HostId, _slot.Slot);
            }
        }
    }

    /// <summary>
    /// Puts back a device locale within the cleanup budget. Unlike the cleanup that absorbs its failures, a restore that fails or outlives
    /// the budget is the attempt's cleanup failure, and is tried again before the next attempt starts (upstream's <c>endAttempt</c>).
    /// </summary>
    private async Task RestoreLocaleWithinAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (_worker.LocaleToRestore is null && _worker.LocaleChanges.Count == 0)
        {
            return;
        }

        using var budget = new CancellationTokenSource(
            timeout == Timeout.InfiniteTimeSpan ? Timeout.InfiniteTimeSpan
            : timeout < TimeSpan.Zero ? TimeSpan.Zero
            : timeout
        );
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, budget.Token);
        await RestoreLocaleAsync(linked.Token).ConfigureAwait(false);
    }

    /// <summary>A new attempt must never read or drive the screen the previous test left behind (upstream's <c>requireApp</c>).</summary>
    internal void RequireApp()
    {
        if (!_appSession)
        {
            throw DeviceSupport.InvalidState("the app is not open; call app.open() or screen.navigate() first");
        }
    }

    private void ClearAttemptState()
    {
        _ended = true;
        _appSession = false;
        _appClosed = false;
        _closingApp = false;
        _appIdentity = null;
        _launchedIds.Clear();
        _pinnedId = null;
        InstalledApp = null;
        _knownViewport = null;
        _knownViewportReported = false;
        _latestScreen = null;
        _unchangedCapture = null;
        _generation = [];
        ClearLocated();
    }

    /// <summary>
    /// The harness stops the video before it ends the attempt. A recording still marked belongs to an attempt cut short, or to a stop
    /// that failed, and the device must not keep recording into the next attempt. A screen recording's pending start is settled first.
    /// </summary>
    [SlopwatchSuppress(
        "SW003",
        "A settle or stop that fails is left marked: the next attempt's start finishes or reports it"
    )]
    private async Task StopDanglingAsync(CancellationToken cancellationToken)
    {
        switch (_worker.Recording)
        {
            case LeaseRecording lease:
                await StopLeaseQuietlyAsync(_worker, lease, cancellationToken).ConfigureAwait(false);
                break;
            case ScreenRecording video when _worker.Client is { } client:
                try
                {
                    await _inflight.SettleAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (Exception) when (!cancellationToken.IsCancellationRequested)
                {
                    // A command that never settles is abandoned here, as upstream's settle is; the stop goes on. A caller's cancel is not
                    // absorbed: it surfaces as cancellation.
                }

                if (IsAttached)
                {
                    // Only a recording the device confirmed is ours to stop: an unconfirmed start may be the owner's.
                    if (ReferenceEquals(_worker.Recording, video) && video.Confirmed)
                    {
                        try
                        {
                            await StopScreenRecordingAsync(video, cancellationToken).ConfigureAwait(false);
                        }
                        catch (Exception) when (!cancellationToken.IsCancellationRequested)
                        {
                            // Marked still: the next attempt's start finishes it, or fails.
                        }
                    }

                    break;
                }

                await StopQuietlyAsync(
                        client,
                        Selection.ToArgs(("action", JsonValue.Create("stop"))),
                        video,
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                break;
        }
    }

    /// <summary>
    /// Disposes a worker (upstream's <c>dispose</c>): closes its agent-device session, and with it the device's recording, unless
    /// <paramref name="reuse"/> is granted and the device is leased, in which case the lease and its session stay for the next worker.
    /// A reuse that is revoked while the worker is disposing closes the session at once. A provider's recording still marked is
    /// stopped within the same budget, and a stop that hangs does not hold the close up.
    /// </summary>
    internal static async Task DisposeWorkerAsync(
        MobileRuntime runtime,
        (string Target, string? HostId, int Slot) slot,
        DeviceWorker worker,
        TimeSpan timeout,
        CancellationToken? reuse,
        CancellationToken cancellationToken,
        Action<Exception>? onRestoreFailure = null,
        Action<Exception>? onScrubFailure = null
    )
    {
        worker.ActiveSurface?.EndNow();
        // The last chance to put back a locale a failed restore left set: the next worker on this slot would start in it. Half the budget, so
        // the session still gets time to close. A replacement worker cannot take the restore over, so a failure keeps no session for one and
        // is the worker's run error once the session is closed.
        Exception? restoreFailure = null;
        if (worker.LocaleToRestore is not null || worker.LocaleChanges.Count > 0)
        {
            using var half = new CancellationTokenSource(
                timeout == Timeout.InfiniteTimeSpan ? Timeout.InfiniteTimeSpan
                : timeout < TimeSpan.Zero ? TimeSpan.Zero
                : timeout / 2
            );
            using var restoring = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, half.Token);
            try
            {
                await RestoreLocaleAsync(runtime, worker, null, restoring.Token).ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                restoreFailure = cause;
                onRestoreFailure?.Invoke(cause);
            }
        }

        // What the handles left on the device is wiped before the session goes, within the dispose's budget. A wipe that fails keeps no
        // session for a replacement worker, and is the worker's run error once the session is closed.
        Exception? scrubFailure = null;
        if (worker.Bound is not null && worker.Lifecycle is { NeedsCleanup: true } lifecycle)
        {
            try
            {
                await lifecycle.DrainAndScrubAsync(cancellationToken, timeout).ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                scrubFailure = cause;
                onScrubFailure?.Invoke(cause);
            }
        }

        // An attached session is the user's: it outlives the worker whatever the permission says.
        var attached = worker.Binding?.Attached == true;
        var inflight = runtime.InflightOf(slot.Target, slot.Slot, worker.Binding);
        Exception? stopFailure = null;
        if (attached && worker.Client is { } attachedClient)
        {
            stopFailure = await StopAttachedRecordingBeforeDisposeAsync(
                    worker,
                    attachedClient,
                    inflight,
                    timeout,
                    cancellationToken
                )
                .ConfigureAwait(false);
        }

        var client = worker.Client;
        var dangling = worker.Recording;
        Task? pendingDeviceOpen;
        lock (worker.OpeningDeviceSessionGate)
        {
            pendingDeviceOpen = worker.OpeningDeviceSession;
            worker.OpeningDeviceSession = null;
        }

        var deviceOnlySession = worker.DeviceOnlySession;
        var keep =
            restoreFailure is null
            && scrubFailure is null
            && !deviceOnlySession
            && pendingDeviceOpen is null
            && worker.Binding?.LeaseId is not null
            && dangling is not ScreenRecording
            && reuse is { IsCancellationRequested: false };
        worker.Client = null;
        worker.Tracked = null;
        worker.Bound = null;
        worker.Lifecycle?.Detach();
        worker.Lifecycle = null;
        worker.DeviceOnlySession = false;
        // A restore that failed above is thrown below; the next init may bind another device.
        worker.LocaleToRestore = null;
        runtime.DropWorker(slot, worker);

        // The caller and the reuse revocation may both close: one send, under a lock, so sessions.close goes out once.
        var closeGate = new object();
        Task? closing = null;
        Task Close()
        {
            lock (closeGate)
            {
                // An attached session is the user's: nothing here ends it, whatever revokes the reuse.
                return closing ??= client is null || attached ? Task.CompletedTask : CloseAfterPendingAsync();
            }
        }
        async Task CloseAfterPendingAsync()
        {
            var late = false;
            if (pendingDeviceOpen is not null)
            {
                await pendingDeviceOpen
                    .ContinueWith(
                        static task => _ = task.Exception,
                        CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default
                    )
                    .ConfigureAwait(false);
                late = cancellationToken.IsCancellationRequested;
            }

            // If dispose timed out while a replacement worker may reuse this slot, do not race-close the replacement's session.
            if (late && reuse is { IsCancellationRequested: false })
            {
                return;
            }

            await CloseSessionQuietlyAsync(client!).ConfigureAwait(false);
        }
        var registration = reuse?.Register(() => Close());
        try
        {
            if (!keep && !attached)
            {
                // Sent now and awaited through `closing` below, so the close is never held up by the stop.
                _ = Close();
            }

            await CleanupBudget
                .WithinAsync(
                    async token =>
                    {
                        if (dangling is LeaseRecording lease)
                        {
                            await StopLeaseQuietlyAsync(worker, lease, token).ConfigureAwait(false);
                        }

                        await (closing ?? Task.CompletedTask).ConfigureAwait(false);
                    },
                    timeout,
                    cancellationToken
                )
                .ConfigureAwait(false);
        }
        finally
        {
            registration?.Dispose();
            if (worker.ReleaseClaim is { } releaseClaim)
            {
                // The claim outlives the dispose until every device command this worker sent has settled, so a replacement worker or
                // another run cannot collide with pending work.
                worker.ReleaseClaim = null;
                inflight.WhenSettled(releaseClaim);
            }
        }

        if (worker.OwnReceiptDir is { } ownReceipts)
        {
            worker.OwnReceiptDir = null;
            MobileStateLifecycle.PruneDirtySlotLedger(ownReceipts);
        }

        if (restoreFailure is not null)
        {
            ExceptionDispatchInfo.Capture(restoreFailure).Throw();
        }

        if (stopFailure is not null)
        {
            ExceptionDispatchInfo.Capture(stopFailure).Throw();
        }

        if (scrubFailure is not null)
        {
            ExceptionDispatchInfo.Capture(scrubFailure).Throw();
        }
    }

    /// <summary>
    /// What an attached worker does with its device before it goes: waits (within half the budget) for the commands in flight, then stops a
    /// recording the device confirmed, with the outer cleanup token, so a slow drain does not skip the stop. A recording whose start is
    /// still pending is stopped by the client captured here when the device confirms it late, and a stop that fails then is warned about
    /// on stderr. Returns the failure of the stop, for the dispose to report once the worker is gone. Upstream's <c>dispose</c> on an
    /// attached session.
    /// </summary>
    [SlopwatchSuppress(
        "SW003",
        "A command that never settles is abandoned here; the claim waits for it, as upstream's dispose does"
    )]
    private static async Task<Exception?> StopAttachedRecordingBeforeDisposeAsync(
        DeviceWorker worker,
        IDeviceClient client,
        InflightCommands inflight,
        TimeSpan timeout,
        CancellationToken cancellationToken
    )
    {
        using var half = new CancellationTokenSource(
            timeout == Timeout.InfiniteTimeSpan ? Timeout.InfiniteTimeSpan
            : timeout < TimeSpan.Zero ? TimeSpan.Zero
            : timeout / 2
        );
        using var drain = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, half.Token);
        try
        {
            await inflight.SettleAsync(drain.Token).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // A command that never settles is abandoned here; the claim waits for it.
        }

        if (worker.Recording is not ScreenRecording video)
        {
            return null;
        }

        var session = worker.Bound?.Session ?? worker.Binding?.Session ?? "";
        if (video.Confirmed)
        {
            try
            {
                await StopAttachedRecordingAsync(worker, video, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                return new EngineException(
                    EngineErrorCodes.EngineFailure,
                    $"could not stop video recording on attached session \"{session}\" before worker dispose: {cause.Message}",
                    retryable: false,
                    cause
                );
            }

            return null;
        }

        if (video.Starting is { } starting)
        {
            // A start that outlived the dispose budget may still succeed later: the captured client stops it then.
            inflight.Track(LateStopAsync(starting, video, client, worker, session));
        }

        return null;
    }

    private static async Task LateStopAsync(
        Task starting,
        ScreenRecording video,
        IDeviceClient client,
        DeviceWorker worker,
        string session
    )
    {
        await starting.ConfigureAwait(false);
        if (!video.Confirmed)
        {
            return;
        }

        try
        {
            await client
                .CallAsync(
                    DeviceMethods.RecordingRecord,
                    DeviceArgs.Of(("action", JsonValue.Create("stop"))),
                    CancellationToken.None
                )
                .ConfigureAwait(false);
            ClearRecording(worker, video);
        }
        catch (Exception cause)
        {
            await Console
                .Error.WriteLineAsync(
                    $"warning: late video recording stop failed on attached session \"{session}\": {cause.Message}; stop it with `npx agent-device record stop --session {session}`"
                )
                .ConfigureAwait(false);
        }
    }

    /// <summary>Sends the agent-device session close. The session is going away either way, so a failure is absorbed.</summary>
    private static async Task CloseSessionQuietlyAsync(IDeviceClient client)
    {
        try
        {
            await client.CallAsync(DeviceMethods.SessionsClose, null, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // The session is going away either way.
        }
    }

    /// <summary>
    /// Snapshot for an observation. Without a pinned app, an observation before anything is open is an empty screen
    /// rather than a fault: the model's next move is the open tool, and failing the step would take that move away.
    /// </summary>
    private async Task<RawSnapshot> SnapshotOrEmptyAsync(
        bool interactiveOnly,
        InputBudget? budget,
        CancellationToken cancellationToken
    )
    {
        try
        {
            return await SnapshotAsync(interactiveOnly, budget, cancellationToken).ConfigureAwait(false);
        }
        catch (EngineException cause)
            when (_worker.Client is not null && !ManagesApp && cause.Code == EngineErrorCodes.InvalidState)
        {
            return RawSnapshot.Empty with { StartedAt = _runtime.Clock.GetUtcNow(), Action = _actions };
        }
    }

    internal async Task<RawSnapshot> SnapshotAsync(
        bool interactiveOnly,
        InputBudget? budget,
        CancellationToken cancellationToken,
        CaptureMode mode = CaptureMode.Settle
    )
    {
        var held = Held;
        var last = RawSnapshot.Empty with { StartedAt = _runtime.Clock.GetUtcNow(), Action = _actions };
        foreach (var backoff in SparseRetryBackoffMilliseconds)
        {
            if (backoff > 0)
            {
                // A sparse capture is still the screen: a retry the budget cannot fit returns it instead of timing out.
                if (budget is not null && budget.Remaining <= TimeSpan.FromMilliseconds(backoff) + last.Duration)
                {
                    return last;
                }

                await _runtime.Delay(TimeSpan.FromMilliseconds(backoff), cancellationToken).ConfigureAwait(false);
            }

            AssertHandleOpen(held);
            cancellationToken.ThrowIfCancellationRequested();
            var startedAt = _runtime.Clock.GetTimestamp();
            var startedAtUtc = _runtime.Clock.GetUtcNow();
            var action = _actions;
            try
            {
                var raw = await CaptureAsync(interactiveOnly, budget, cancellationToken, mode).ConfigureAwait(false);
                last = raw with
                {
                    StartedAt = startedAtUtc,
                    Duration = _runtime.Clock.GetElapsedTime(startedAt),
                    Action = action,
                };
            }
            catch (EngineException timedOut)
                when (timedOut.Code == EngineErrorCodes.OperationTimeout
                    && backoff > 0
                    && !cancellationToken.IsCancellationRequested
                )
            {
                // A sparse capture is still the screen: a retry that timed out returns it (upstream's catch in `snapshot`).
                AssertHandleOpen(held);
                return last;
            }

            AssertHandleOpen(held);
            _launching = false;
            if ((last.AppBundleId ?? last.AppName) is { } identity)
            {
                _appIdentity = identity;
            }

            if (!last.Sparse)
            {
                // A slow capture may return pre-transition focus even after the field has blurred.
                if (Options.Platform != MobilePlatform.Ios || interactiveOnly)
                {
                    return last;
                }

                return last with
                {
                    FocusRead =
                        startedAtUtc - _lastActionAt < TimeSpan.FromMilliseconds(Options.TransitionMilliseconds)
                            ? FocusRead.Transition
                            : FocusRead.Settled,
                };
            }

            // A point tap checks the screen as it is now: no waiting for a sparse tree to fill.
            if (mode == CaptureMode.Point)
            {
                return last;
            }
        }

        return last;
    }

    /// <summary>
    /// One capture, taken again once when the iOS runner acquired the tree but failed its own presentation check on it
    /// (a viewport it could not read, a malformed graph). The check is per capture and a capture is a read, so the
    /// retry is safe. A second failure is the runner's and propagates.
    /// </summary>
    private async Task<RawSnapshot> CaptureAsync(
        bool interactiveOnly,
        InputBudget? budget,
        CancellationToken cancellationToken,
        CaptureMode mode
    )
    {
        Task<JsonNode?> Command(CancellationToken token) =>
            TimedAsync("snapshot", () =>
                CommandAsync(
                    "snapshot",
                    DeviceMethods.CaptureSnapshot,
                    DeviceArgs.Of(("interactiveOnly", JsonValue.Create(interactiveOnly))),
                    token
                )
            );

        async Task<RawSnapshot> Take()
        {
            var raw = RawSnapshot.Read(
                await (
                    budget is null ? Command(cancellationToken) : budget.ReadAsync(Command, cancellationToken)
                ).ConfigureAwait(false)
            );
            if (InDp() && raw.Coordinates is { Unit: "px" })
            {
                throw DeviceErrors.DensityUnknown("snapshot");
            }

            return raw;
        }

        try
        {
            return await Take().ConfigureAwait(false);
        }
        catch (Exception cause)
            when (mode != CaptureMode.Point
                && !cancellationToken.IsCancellationRequested
                && DeviceErrors.IsSnapshotPresentationFailure(cause)
            )
        {
            return await Take().ConfigureAwait(false);
        }
    }

    /// <summary>Whether two viewports are one screen, in the same orientation or rotated; rects from the tree carry fractions.</summary>
    private static bool SameScreen(ViewportSize a, ViewportSize b)
    {
        static bool Near(double x, double y) => Math.Abs(x - y) < 1;
        return (Near(a.Width, b.Width) && Near(a.Height, b.Height))
            || (Near(a.Width, b.Height) && Near(a.Height, b.Width));
    }

    /// <summary>
    /// The screen a capture is measured against, by one rule. On iOS a size is learned when it is plainly the screen's: the first one the
    /// session reads, the one it knows, or that one rotated. A tree of any other size may be an app drawn smaller than the screen (behind
    /// Notification Center, iOS shrinks it to a third), so an observation's <see cref="ViewportForAsync"/> checks it against the device
    /// before it replaces the known one. On Android a viewport agent-device reports is the window's, whatever its size after a rotation,
    /// so it always replaces the known one. A size read off the nodes is a dialog or a capture taken mid-rotation as often as the screen,
    /// so it replaces only a size the session read off nodes too and that one rotated, or a reported one turned a quarter, and the known
    /// one stands for it otherwise. <c>reported</c> is whether agent-device reported the screen, which masking a screenshot in dp needs:
    /// nodes may not span the window, and the same extent read twice proves no more than once. Upstream's <c>learnScreen</c>.
    /// </summary>
    private (ViewportSize? Screen, bool Reported) LearnScreen(ViewportSize? read, bool reported)
    {
        var before = _knownViewport;
        if (Options.Platform == MobilePlatform.Ios)
        {
            if (read is { } seen && (before is not { } known || SameScreen(seen, known)))
            {
                _knownViewport = seen;
            }

            return (read, reported);
        }

        if (
            read is { } size
            && (
                reported
                || before is not { } prior
                || (_knownViewportReported ? TurnedScreen(size, prior) : SameScreen(size, prior))
            )
        )
        {
            _knownViewport = size;
            _knownViewportReported = reported;
        }

        return (_knownViewport, _knownViewportReported);
    }

    /// <summary>Whether <paramref name="a"/> is <paramref name="b"/> turned a quarter: each side within a unit of <paramref name="b"/>'s other side, and not of the same side. Upstream's <c>turnedScreen</c>.</summary>
    private static bool TurnedScreen(ViewportSize a, ViewportSize b)
    {
        static bool Near(double x, double y) => Math.Abs(x - y) < 1;
        return Near(a.Width, b.Height)
            && Near(a.Height, b.Width)
            && !(Near(a.Width, b.Width) && Near(a.Height, b.Height));
    }

    /// <summary>Projects a snapshot and learns its screen (see <see cref="LearnScreen"/>).</summary>
    private ProjectedSnapshot Project(RawSnapshot raw, bool keyboardCheck = false)
    {
        var projected = SnapshotProjection.ProjectSnapshot(
            raw.Nodes,
            () => $"n{++_idCounter}",
            raw.Viewport,
            raw.RefsGeneration,
            SnapshotProjection.KeyboardBand(raw.Nodes, raw.Keyboard, raw.Viewport)
        );
        var (screen, reported) = LearnScreen(projected.Viewport, raw.Viewport is not null);
        var shown = Keyboard.KeyboardShownIn(raw, IsTruncated(raw));
        var ios = Options.Platform == MobilePlatform.Ios;
        var keyboardOn = _knownViewport ?? screen;
        projected.Read = new ScreenRead(
            raw.StartedAt,
            raw.Duration,
            raw.Action,
            !IsTruncated(raw),
            LayoutOf(projected.Index),
            shown.Shown,
            ios && shown.Unknown is { Settling: true },
            ios ? TapCaptureBlock(raw, shown) : null,
            keyboardOn is { } size ? KeyboardTop(raw, size) : null
        );
        projected.OriginUnknown = raw.Warnings?.Contains(DeviceErrors.OriginWarning) == true;
        projected.Screen = screen;
        projected.ScreenReported = reported;
        projected.Density = raw.Coordinates is { Unit: "dp" } label ? label.PixelDensity : null;
        _latestScreen = projected;
        if (!keyboardCheck)
        {
            _screenReadAction = raw.Action;
        }

        _unchangedCapture = (raw, projected, _runtime.Clock.GetUtcNow());

        return projected;
    }

    /// <summary>
    /// The viewport of a snapshot: its own geometry when that is the screen, else the last one this session learned, else the
    /// device's logical screen size read off one screenshot. A tree whose size is neither the known one nor that one rotated
    /// replaces it only when the screenshot's size, in either orientation, agrees: a screenshot reports the portrait size even
    /// in landscape, so it confirms a size but cannot pick the orientation. That check runs on iOS only: an Android screenshot
    /// under dp reports the whole display, system bars included, and a window that leaves out a bar never matches it. Only a
    /// simulator's screenshot reports a logical size; on a real device the tree's size is taken as it comes. A device whose size
    /// cannot be learned at all fails the observation: the harness measures every rect and point against the viewport, so an
    /// invented one would misplace every tap. On Android <paramref name="captureViewport"/> is the capture's screen as
    /// <see cref="LearnScreen"/> settled it, and is taken as it is.
    /// </summary>
    private async Task<ViewportSize> ViewportForAsync(
        ViewportSize? captureViewport,
        InputBudget budget,
        CancellationToken cancellationToken
    )
    {
        if (captureViewport is { } settled && Options.Platform == MobilePlatform.Android)
        {
            return settled;
        }

        if (_knownViewport is { } known)
        {
            if (captureViewport is not { } read)
            {
                return known;
            }

            if (
                !SameScreen(read, known)
                && await ProbeViewportAsync(budget, cancellationToken).ConfigureAwait(false) is { } device
                && !SameScreen(read, device)
            )
            {
                return known;
            }

            _knownViewport = read;
            return read;
        }

        var probed = await ProbeViewportAsync(budget, cancellationToken).ConfigureAwait(false)
            ?? throw new EngineException(
                EngineErrorCodes.EngineFailure,
                "the device reported no screen geometry: the snapshot has no bounds and the screenshot no logical size, so the viewport is unknown",
                retryable: false
            );
        _knownViewport = probed;
        return probed;
    }

    /// <summary>
    /// Whether this session's geometry is in dp: on Android unless <see cref="MobileOptions.Coordinates"/> is <see cref="MobileCoordinates.Px"/>.
    /// A capture agent-device labels <c>px</c> there read no display density, so its geometry is in physical pixels, and it fails. Upstream's <c>inDp</c>.
    /// </summary>
    private bool InDp() => Options.Platform == MobilePlatform.Android && Options.Coordinates != MobileCoordinates.Px;

    /// <summary>
    /// The viewport as it leaves the engine: whole units on Android, where agent-device reports dp with a fraction that the engine keeps
    /// inside, and as read on iOS. Upstream's <c>shownViewport</c>.
    /// </summary>
    private ViewportSize ShownViewport(ViewportSize viewport) =>
        Options.Platform == MobilePlatform.Android
            ? new ViewportSize(Math.Floor(viewport.Width + 0.5), Math.Floor(viewport.Height + 0.5))
            : viewport;

    /// <summary>The device's logical screen size as its screenshot reports it. Null when it reports none.</summary>
    private Task<ViewportSize?> ProbeViewportAsync(InputBudget budget, CancellationToken cancellationToken) =>
        CaptureScreenshotAsync(
            (shot, _) => Task.FromResult(DeviceSupport.LogicalScreenSize(shot)),
            normalizeStatusBar: false,
            budget,
            cancellationToken
        );

    private const string UninstalledBuild =
        "the build the target's `app.appPath` names installed first with `app.install()`";

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    /// <summary>A JSON number, whatever type backs it: one parsed from the daemon's text and one built in code differ.</summary>
    private static double? Number(JsonNode? node) =>
        node is JsonValue && JsonSerializer.SerializeToElement(node) is { ValueKind: JsonValueKind.Number } element
            ? element.GetDouble()
            : null;

    /// <summary>When an unfiltered iOS capture started relative to the last action: during its transition or after it. Upstream's <c>focusRead</c>.</summary>
    internal enum FocusRead
    {
        Transition,
        Settled,
    }

    /// <summary>
    /// How a snapshot is read: <see cref="Settle"/> waits for a sparse tree to fill and retries the runner's presentation
    /// failure, <see cref="Point"/> takes the one capture a point tap is checked against. Upstream's <c>SnapshotMode</c>,
    /// named apart from <see cref="E2E.Mobile.SnapshotMode"/>, the option.
    /// </summary>
    internal enum CaptureMode
    {
        Settle,
        Point,
    }

    /// <summary>What the latest capture says about a field's focus. Upstream's <c>'pending' | 'confirmed' | undefined</c>.</summary>
    internal enum FieldFocusState
    {
        Unknown,
        Pending,
        Confirmed,
    }

    /// <summary>The snapshot fields this engine reads off agent-device's response. An unfiltered iOS capture can confirm focus once the last transition ends.</summary>
    internal sealed record RawSnapshot(
        IReadOnlyList<RawNode> Nodes,
        bool Truncated,
        string? AppName,
        string? AppBundleId,
        bool Sparse,
        ViewportSize? Viewport = null,
        string? KeyboardKind = null,
        Rect? KeyboardFrame = null,
        long? RefsGeneration = null,
        bool? KeyboardProbeVisible = null,
        IReadOnlyList<string>? Warnings = null,
        string? KeyboardReason = null,
        CoordinateLabel? Coordinates = null,
        FocusRead? FocusRead = null
    )
    {
        public static RawSnapshot Empty { get; } = new([], false, null, null, false);

        /// <summary>When the capture started, how long it took, and the number of actions sent before it. Upstream's <c>Capture</c>.</summary>
        public DateTimeOffset StartedAt { get; init; }

        public TimeSpan Duration { get; init; }

        public int Action { get; init; }

        /// <summary>The capture's keyboard fact, as <see cref="SnapshotProjection.KeyboardBand(IReadOnlyList{RawNode}, KeyboardFact, ViewportSize?)"/> reads it.</summary>
        public KeyboardFact Keyboard => new(KeyboardKind, KeyboardFrame, KeyboardProbeVisible);

        public static RawSnapshot Read(JsonNode? response)
        {
            if (response is not JsonObject data)
            {
                return Empty;
            }

            IReadOnlyList<RawNode> nodes;
            try
            {
                nodes = data["nodes"] is JsonArray array ? ReadRawNodes(array) : [];
            }
            catch (JsonException cause)
            {
                throw new EngineException(
                    EngineErrorCodes.EngineFailure,
                    $"the device returned a snapshot this engine cannot read: {cause.Message}",
                    retryable: false,
                    cause
                );
            }

            ViewportSize? viewport =
                Number(data["viewport"]?["width"]) is > 0 and var width
                && Number(data["viewport"]?["height"]) is > 0 and var height
                    ? new ViewportSize(width, height)
                    : null;
            return new RawSnapshot(
                nodes,
                data["truncated"] is JsonValue truncated && truncated.TryGetValue<bool>(out var cut) && cut,
                Text(data["appName"]),
                Text(data["appBundleId"]),
                Text(data["snapshotQuality"]?["state"]) == "sparse",
                viewport,
                Text(data["keyboard"]?["kind"]),
                Number(data["keyboard"]?["frame"]?["x"]) is { } frameX
                && Number(data["keyboard"]?["frame"]?["y"]) is { } frameY
                && Number(data["keyboard"]?["frame"]?["width"]) is { } frameWidth
                && Number(data["keyboard"]?["frame"]?["height"]) is { } frameHeight
                    ? new Rect(frameX, frameY, frameWidth, frameHeight)
                    : null,
                Number(data["refsGeneration"]) is { } generation ? (long)generation : null,
                data["keyboard"]?["visible"] is JsonValue probe && probe.TryGetValue<bool>(out var probed)
                    ? probed
                    : null,
                data["warnings"] is JsonArray warnings ? [.. warnings.Select(Text).OfType<string>()] : null,
                Text(data["keyboard"]?["reason"]),
                Text(data["coordinates"]?["unit"]) is { } unit
                    ? new CoordinateLabel(unit, Number(data["coordinates"]?["pixelDensity"]))
                    : null
            );
        }
    }
}

/// <summary>
/// Commands still running on a device. agent-device takes no abort signal, so a cancelled or timed-out call is only abandoned by its
/// caller: it keeps executing. The next attempt waits for these to settle before it opens anything, so a ghost tap can never land in
/// a retry. Upstream's <c>inflight</c> set, with its <c>track</c> and <c>settleInflight</c>, on the surface.
/// </summary>
internal sealed class InflightCommands
{
    private readonly HashSet<Task> _pending = [];
    private bool _unconfirmedAbort;

    /// <summary>Registers one device command as in flight until it settles.</summary>
    public void Track(Task pending, Func<Task, bool>? unconfirmed = null)
    {
        lock (_pending)
        {
            if (!_pending.Add(pending))
            {
                return;
            }
        }

        _ = pending.ContinueWith(
            settled =>
            {
                // Read, so a command that fails after its caller gave up is not left unobserved.
                _ = settled.Exception;
                lock (_pending)
                {
                    // A request the caller left that ends without the daemon's answer is not confirmation that the daemon finished the command.
                    _unconfirmedAbort |= unconfirmed?.Invoke(settled) ?? false;
                    _pending.Remove(settled);
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
    }

    /// <summary>
    /// Runs <paramref name="done"/> right away when no device command is still pending, else once every dispatched one has settled. Upstream's
    /// <c>whenSettled</c>.
    /// </summary>
    public void WhenSettled(Action done)
    {
        ArgumentNullException.ThrowIfNull(done);
        Task[] pending;
        lock (_pending)
        {
            pending = [.. _pending];
        }

        if (pending.Length == 0)
        {
            done();
            return;
        }

        _ = Task.WhenAll(
                pending.Select(task =>
                    task.ContinueWith(
                        static _ => { },
                        CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default
                    )
                )
            )
            .ContinueWith(
                _ => WhenSettled(done),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
    }

    /// <summary>
    /// Waits for every abandoned command to settle, within the caller's budget. A command that never settles fails the attempt launch
    /// instead of racing it: the launch timeout is the honest bound on a stuck device. Upstream's <c>settleInflight</c>.
    /// </summary>
    public async Task SettleAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            Task[] pending;
            lock (_pending)
            {
                if (_unconfirmedAbort)
                {
                    throw new EngineException(
                        EngineErrorCodes.EngineFailure,
                        "an earlier device request was aborted without confirmation that the daemon finished; later attempts on this device are blocked",
                        retryable: false
                    );
                }

                pending = [.. _pending];
            }

            if (pending.Length == 0)
            {
                return;
            }

            try
            {
                var settled = pending.Select(task =>
                    task.ContinueWith(
                        static _ => { },
                        CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default
                    )
                );
                await Task.WhenAll(settled).WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw DeviceSupport.Cancelled("settling in-flight device commands cancelled");
            }
        }
    }
}

/// <summary>
/// The client a session's commands go through. agent-device takes no abort signal, and upstream's client is called without one, so a command
/// the caller gave up on keeps running on the device. The port's HTTP client would abort its request on a cancel and end the tracked task
/// while the daemon may still run the command; this call runs under a token the caller cannot cancel, and the caller leaves by racing it
/// (<c>WaitAsync</c> in <c>RunCommandAsync</c>, <c>ActAsync</c>, and <see cref="InputBudget"/>). The call is tracked in flight itself, so it
/// stays there until the daemon answers. Once the caller left, the request is given <see cref="E2EDefaults.LaunchTimeout"/> to answer (the
/// bound of <c>SettleInflightAsync</c> on the next start) and is aborted after that. An abort without a successful answer blocks later
/// attempts on that device, since daemon completion is unknown. .NET-only: upstream's client has no signal to detach.
/// A press, a hardware button press and a snapshot are the exception, as in upstream's client, which takes a signal for <c>interactions.press</c> (e2e-inc/e2e#1685), <c>command.hardwareButton</c> (e2e-inc/e2e#2297) and <c>capture.snapshot</c> (e2e-inc/e2e#3230): its
/// request is aborted as soon as the caller leaves, and that abort does not block later attempts, since agent-device owns the drain of
/// native work it already accepted.
/// </summary>
internal sealed class TrackedClient(IDeviceClient inner, InflightCommands inflight, TimeProvider? timeProvider = null)
    : IDeviceClient
{
    public Task<JsonNode?> CallAsync(string method, JsonObject? options, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var abort = new CancellationTokenSource(Timeout.InfiniteTimeSpan, timeProvider ?? TimeProvider.System);
        var callerLeft = new System.Runtime.CompilerServices.StrongBox<bool>();
        var cancellable =
            method
            is DeviceMethods.InteractionsPress
                or DeviceMethods.CommandHardwareButton
                or DeviceMethods.CaptureSnapshot;
        var left = cancellationToken.CanBeCanceled
            ? cancellationToken.Register(
                static state =>
                {
                    var (source, flag, now) = ((
                        CancellationTokenSource,
                        System.Runtime.CompilerServices.StrongBox<bool>,
                        bool
                    ))
                        state!;
                    Volatile.Write(ref flag.Value, true);
                    if (now)
                    {
                        try
                        {
                            source.Cancel();
                        }
                        catch (AggregateException)
                        {
                            // A callback of the client's own registration threw; the caller is leaving either way.
                        }

                        return;
                    }

                    source.CancelAfter(E2EDefaults.LaunchTimeout);
                },
                (abort, callerLeft, cancellable)
            )
            : default;
        Task<JsonNode?> pending;
        try
        {
            pending = inner.CallAsync(method, options, abort.Token);
        }
        catch
        {
            left.Dispose();
            abort.Dispose();
            throw;
        }

        inflight.Track(pending, settled =>
            Volatile.Read(ref callerLeft.Value)
            && !settled.IsCompletedSuccessfully
            && !DaemonAnswered(settled)
            && !(cancellable && settled.IsCanceled)
        );
        _ = pending.ContinueWith(
            static (_, state) =>
            {
                var (registration, source) = ((CancellationTokenRegistration, CancellationTokenSource))state!;
                registration.Dispose();
                source.Dispose();
            },
            (left, abort),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
        return pending;
    }

    /// <summary>True when the daemon itself answered with a failure: an error it reported, not a transport failure that carries a cause.</summary>
    private static bool DaemonAnswered(Task settled) =>
        settled.Exception?.InnerException is AgentDeviceError { Reported: true };
}

/// <summary>The agent-device session a worker drives, and the device agent-device booted for it (upstream's <c>BoundDevice</c>, <c>surface.ts</c>).</summary>
internal sealed record BoundDevice(string Session, string DeviceId, string DeviceName);
