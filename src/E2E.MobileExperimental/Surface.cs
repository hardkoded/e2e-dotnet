// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.State;
using CorePoint = E2E.MobileExperimental.Core.Point;
using CoreRect = E2E.MobileExperimental.Core.Rect;
using CoreViewportSize = E2E.MobileExperimental.Core.ViewportSize;
using EnginePoint = E2E.Engine.Point;

namespace E2E.MobileExperimental;

/// <summary>The device a started surface is bound to. Upstream's <c>BoundDevice</c>.</summary>
internal sealed record BoundDevice(string Session, string DeviceId, string DeviceName);

/// <summary>
/// Upstream's <c>surface.ts</c>: the surface a worker drives on one device, reading its screen, performing actions and keeping its state.
/// </summary>
internal sealed class NativeMobileSurface : ISurfaceHost, IAppsHost, IStateLifecycleHost, IScreenRecorder
{
    /// <summary>Upstream's <c>PUSH_POLL_MS</c>.</summary>
    private const double PushPollMs = 30;

    /// <summary>Upstream's <c>MAX_LOCATED_REFS</c>.</summary>
    private const int MaxLocatedRefs = 2048;

    /// <summary>Upstream's <c>RESTORE_MS</c>.</summary>
    private const double RestoreMs = 30_000;

    private static readonly double[] s_keyboardSettleBackoffMs = [0, 250, 500, 1_000];

    private static readonly TimeSpan RestoreTimeout = TimeSpan.FromMilliseconds(RestoreMs);

    private readonly DeviceAccess _access;
    private readonly IStateCommandRunner? _stateRunner;
    private readonly TimeProvider _time;
    private readonly Func<IStorageBackend>? _createLocalStorageBackend;
    private readonly DriverLink _link;
    private readonly ScreenRest _rest;
    private readonly SurfaceApps _apps;
    private readonly SurfaceActions _actions;
    private readonly SurfaceScreenshots _screenshots;
    private readonly VideoRecorder _videos;
    private readonly MobileStateLifecycle _stateLifecycle;
    private readonly LocatedRefs _located = new();
    private readonly Lock _localeGate = new();
    private readonly HashSet<Task> _localeChanges = [];
    private OpenHandle? _handle;
    private SlotBinding? _device;
    private Dictionary<string, NodeBinding> _generation = new(StringComparer.Ordinal);
    private int _idCounter;
    private BoundDevice? _bound;
    private LocaleRestore? _localeToRestore;

    public NativeMobileSurface(
        DeviceAccess access,
        SurfaceSettings? settings = null,
        IStateCommandRunner? stateRunner = null,
        TimeProvider? time = null,
        Func<IStorageBackend>? createLocalStorageBackend = null
    )
    {
        ArgumentNullException.ThrowIfNull(access);
        _access = access;
        Options = access.Options;
        Settings = settings ?? SurfaceSettings.From(access.Options);
        _stateRunner = stateRunner;
        _time = time ?? TimeProvider.System;
        _createLocalStorageBackend = createLocalStorageBackend;
        _link = new DriverLink(() => _handle?.OnTiming, _time);
        _rest = new ScreenRest(Options.Platform, Settings, _link, ReadScreen, _time);
        _apps = new SurfaceApps(this);
        _actions = new SurfaceActions(this, ResolveRef);
        _screenshots = new SurfaceScreenshots(Options, _link);
        _videos = new VideoRecorder(this);
        _stateLifecycle = new MobileStateLifecycle(this, _time);
    }

    public MobileOptions Options { get; }

    public SurfaceSettings Settings { get; }

    public DriverLink Link => _link;

    public ScreenRest Rest => _rest;

    public bool SupportsStorage => _stateLifecycle.HasBackend;

    public string? PinnedApp => _apps.PinnedApp;

    public string? AppPath => _apps.Declared.AppPath;

    public string? LinkBase => _apps.Declared.LinkBase;

    public BoundDevice BoundDevice => _bound ?? throw Support.InvalidState("the mobile engine is not started");

    public IReadOnlyList<string> Drives
    {
        get
        {
            var ids = new List<string>();
            if (_device is not null)
            {
                ids.Add(_device.DeviceId);
            }

            if (_bound is not null && _bound.DeviceId != _device?.DeviceId)
            {
                ids.Add(_bound.DeviceId);
            }

            return ids;
        }
    }

    public IOpenMobileDriver RequireDriver() => _link.RequireDriver();

    public Task<T> Command<T>(string label, Run<T> run, EngineCall operation) => _link.Command(label, run, operation);

    public Task<T> ScreenCommand<T>(string label, Run<T> run, EngineCall operation) =>
        _rest.Changing(() => Command(label, run, operation));

    public Task<T> PressOnDevice<T>(string label, Run<T> run, EngineCall operation)
    {
        var budget = InputBudget(label, operation);
        return _rest.Changing(() => _link.Input(label, operation, driver => budget.Send(call => run(driver, call))));
    }

    public InputBudget InputBudget(string label, EngineCall operation) => _rest.InputBudget(label, operation);

    public void WhenSettled(Action done) => _link.WhenSettled(done);

    public async Task Start(NamedMobileApp app, string projectRoot, MobileResource resource, CancellationToken signal)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(resource);
        var binding = resource.Binding;
        _apps.ProjectRoot = projectRoot;
        _apps.Declared = app;
        _device = binding;
        _link.Where = $"session {resource.Session} on {binding.Device}";
        var driver = await Connection
            .OpenDevice(_access, binding.DeviceId, new DriverCall(Connection.OpenDeviceMs, signal))
            .ConfigureAwait(false);
        _link.Driver = driver;
        var device = driver.Session.Device;
        _stateLifecycle.Attach(
            StorageBackend(driver),
            new SlotTaintKey(
                resource.ReceiptDir ?? MobileStateLifecycle.ReceiptDirectory(),
                $"{StateCodec.WireName(Options.Platform)}:{device.Id}"
            )
        );
        await _stateLifecycle.DrainAndScrubAsync(signal).ConfigureAwait(false);
        _bound = new BoundDevice(resource.Session, device.Id, device.Name);
    }

    private IStorageBackend? StorageBackend(IOpenMobileDriver driver)
    {
        var platform = Options.Platform;
        var device = driver.Session.Device;
        var host = _stateRunner?.HostPlatform ?? ProcessPlatform();
        if (
            Bindings.IsApksimId(device.Id)
            || (platform == Platform.Ios && (host != "darwin" || device.Kind == DeviceKind.Device))
        )
        {
            return null;
        }

        if (_createLocalStorageBackend is not null)
        {
            return _createLocalStorageBackend();
        }

        return MobileState.CreateLocalStorageBackend(
            platform,
            device.Id,
            DeviceKindName(device.Kind),
            AppPath is not null,
            appId => _apps.Forget(appId, true),
            EnvironmentVariables(),
            _stateRunner
        );
    }

    public async Task Open(EngineOpenOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (_handle is not null)
        {
            throw Support.InvalidState("a handle is already open on this mobile session");
        }

        var signal = options.Signal;
        await _link.SettleInflight(signal).ConfigureAwait(false);
        await RestoreLocale(signal).ConfigureAwait(false);
        if (
            _link.Driver is null
            || (_videos.Active && !await _videos.Settle(CallFor(signal, RestoreTimeout)).ConfigureAwait(false))
        )
        {
            await Reopen(signal).ConfigureAwait(false);
        }

        await _stateLifecycle.DrainAndScrubAsync(options.Signal).ConfigureAwait(false);
        _handle = new OpenHandle
        {
            Traced = options.Traced,
            OnEvent = options.OnEvent,
            OnTiming = options.OnTiming,
            Videos = new AttemptVideos(),
        };
        _apps.OpenHandle();
        ForgetNodes();
    }

    [SlopwatchSuppress("SW003", "As upstream: a failed close leaves the reopen to open the device")]
    private async Task Reopen(CancellationToken signal)
    {
        var driver = _link.Driver;
        if (driver is not null)
        {
            try
            {
                await Connection.CloseDevice(driver).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // As upstream: a close that fails leaves the reopen to open the device.
            catch (Exception) { }
#pragma warning restore CA1031
        }

        _link.Driver = null;
        _videos.Forget();
        _link.Driver = await Connection
            .OpenDevice(_access, BoundDevice.DeviceId, new DriverCall(Connection.OpenDeviceMs, signal))
            .ConfigureAwait(false);
        ScreenReplaced();
    }

    public void ScreenReplaced()
    {
        _rest.MarkAction(null);
        ForgetNodes();
    }

    private void ForgetNodes()
    {
        _generation = new Dictionary<string, NodeBinding>(StringComparer.Ordinal);
        _located.Clear();
        _rest.ForgetUnchanged();
    }

    [SlopwatchSuppress("SW003", "As upstream: a failed settle leaves the close to stop the recording")]
    public async Task Close(EngineDisposeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var signal = options.Signal;
        var videos = _handle?.Videos;
        _handle = null;
        _apps.CloseHandle();
        ForgetNodes();
        if (_videos.Active)
        {
            try
            {
                await _link.SettleInflight(signal).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // As upstream: a failed settle leaves the close to stop the recording.
            catch (Exception) { }
#pragma warning restore CA1031
            await _videos.Settle(CallFor(signal, options.Timeout ?? RestoreTimeout)).ConfigureAwait(false);
        }

        if (videos is not null)
        {
            await UntilAborted(videos.Discard(), signal).ConfigureAwait(false);
        }

        Exception? localeFailure = null;
        try
        {
            await RestoreLocale(signal).ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            localeFailure = cause;
        }

        await _stateLifecycle.DrainAndScrubAsync(options.Signal, options.Timeout).ConfigureAwait(false);
        if (localeFailure is not null)
        {
            throw localeFailure;
        }
    }

    public async Task SetLocale(string? locale, EngineCall operation)
    {
        var tag = Locale.RequireLocale(locale);
        await ScreenCommand("context.setLocale", (driver, call) => TrackLocale(driver.SetLocale(tag, call)), operation)
            .ConfigureAwait(false);
    }

    private async Task<Envelope<LocaleChange>> TrackLocale(Task<Envelope<LocaleChange>> pending)
    {
        var tracked = RecordLocale(pending);
        lock (_localeGate)
        {
            _localeChanges.Add(tracked);
        }

        try
        {
            return await tracked.ConfigureAwait(false);
        }
        finally
        {
            lock (_localeGate)
            {
                _localeChanges.Remove(tracked);
            }
        }
    }

    private async Task<Envelope<LocaleChange>> RecordLocale(Task<Envelope<LocaleChange>> pending)
    {
        var result = await pending.ConfigureAwait(false);
        if (result.Ok)
        {
            lock (_localeGate)
            {
                _localeToRestore ??= new LocaleRestore(result.Value!.Previous);
            }
        }

        return result;
    }

    private async Task RestoreLocale(CancellationToken signal)
    {
        Task[] pending;
        lock (_localeGate)
        {
            pending = [.. _localeChanges];
        }

        if (pending.Length > 0)
        {
            await Timing
                .RaceAbortAsync(
                    () => Task.WhenAll(pending).ContinueWith(_ => { }, TaskScheduler.Default),
                    signal,
                    "settling a device locale change"
                )
                .ConfigureAwait(false);
        }

        var restore = _localeToRestore;
        if (restore is null || _link.Driver is null)
        {
            return;
        }

        await Command(
                "restore the device locale",
                (driver, call) => driver.SetLocale(restore.Locale, call),
                CallFor(signal, RestoreTimeout)
            )
            .ConfigureAwait(false);
        if (ReferenceEquals(_localeToRestore, restore))
        {
            _localeToRestore = null;
        }
    }

    public IReadOnlyDictionary<string, string> Info()
    {
        var device = _bound?.DeviceName ?? _device?.Device;
        var info = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["platform"] = StateCodec.WireName(Options.Platform),
        };
        if (device is not null)
        {
            info["device"] = device;
        }

        return info;
    }

    private OpenHandle OpenHandleFor(string what) =>
        _handle ?? throw Support.InvalidState($"{what} outside an open handle");

    public async Task StartVideo(EngineCall operation)
    {
        await _videos.Start(OpenHandleFor("startVideo").Videos, operation).ConfigureAwait(false);
    }

    public Task<IReadOnlyList<VideoSegment>> StopVideo(EngineCall operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        _ = OpenHandleFor("stopVideo");
        return _videos.Stop(operation);
    }

    public async Task Dispose(EngineDisposeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var videos = _handle?.Videos;
        _handle = null;
        _apps.CloseHandle();
        var total = options.Timeout ?? RestoreTimeout;
        var half = options.Timeout is { } budget
            ? TimeSpan.FromMilliseconds(Math.Max(0, Math.Floor(budget.TotalMilliseconds / 2)))
            : RestoreTimeout;
        using var whole = new CancelScope(options.Signal, total, _time);
        using var halfScope = new CancelScope(options.Signal, half, _time);
        using var extraBudget = new CancelScope(options.Signal, options.Timeout, _time);
        var failures = new List<Exception>();
        async Task Attempt(Func<Task> work)
        {
            try
            {
                await work().ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                failures.Add(cause);
            }
        }

        var driver = _link.Driver;
        if (_localeToRestore is not null || HasLocaleChanges())
        {
            await Attempt(() => RestoreLocale(halfScope.Token)).ConfigureAwait(false);
        }

        if (_bound is not null && _stateLifecycle.NeedsCleanup)
        {
            await Attempt(() => _stateLifecycle.DrainAndScrubAsync(options.Signal, options.Timeout))
                .ConfigureAwait(false);
        }

        if (driver is not null && _videos.Active)
        {
            await _videos.Settle(new EngineCall(halfScope.Token, half, OperationOrigin.Test)).ConfigureAwait(false);
        }

        _link.Driver = null;
        _bound = null;
        _device = null;
        _stateLifecycle.Detach();
        ForgetNodes();
        _apps.ForgetDevice();
        _localeToRestore = null;
        var closed = driver is null ? null : CloseThenForget(driver);
        var all = new List<Task>();
        if (videos is not null)
        {
            all.Add(videos.Discard());
        }

        if (closed is not null)
        {
            all.Add(closed);
        }

        await UntilAborted(Task.WhenAll(all), whole.Token).ConfigureAwait(false);
        if (failures.Count > 0)
        {
            throw failures[0];
        }
    }

    private bool HasLocaleChanges()
    {
        lock (_localeGate)
        {
            return _localeChanges.Count > 0;
        }
    }

    [SlopwatchSuppress("SW003", "As upstream: a failed close leaves the videos to be forgotten")]
    private async Task CloseThenForget(IOpenMobileDriver driver)
    {
        try
        {
            await Connection.CloseDevice(driver).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // As upstream: a close that fails leaves the videos to be forgotten.
        catch (Exception) { }
#pragma warning restore CA1031
        finally
        {
            _videos.Forget();
        }
    }

    public Task OpenApp(string app, bool relaunch, EngineCall operation) => _apps.OpenApp(app, relaunch, operation);

    public Task OpenRequestedApp(AppLaunchOptions options, EngineCall call) => _apps.OpenRequestedApp(options, call);

    public Task Navigate(Uri url, string? app, EngineCall call, InputBudget input) =>
        _apps.Navigate(url, app, call, input);

    public Task CloseApp(EngineCall operation) => _apps.CloseApp(operation);

    public Task<InstalledApp> InstallApp(string? appPath, InstallAppOptions options, EngineCall operation) =>
        _apps.InstallApp(appPath, options, operation);

    public Task<bool> UninstallApp(string? app, EngineCall operation) => _apps.UninstallApp(app, operation);

    public Task<bool> IsAppInstalled(string? app, EngineCall operation) => _apps.IsAppInstalled(app, operation);

    public Task SetPermission(Permission permission, PermissionState state, EngineCall operation) =>
        _apps.SetPermission(permission, state, operation);

    public Task Reset(EngineCall operation) => _apps.Reset(operation);

    private async Task<Screens.Capture> Snapshot(CancellationToken signal, bool interactiveOnly, InputBudget budget)
    {
        var sameHandle = _apps.SameHandle();
        if (signal.IsCancellationRequested)
        {
            throw Errors.Cancelled("snapshot cancelled");
        }

        var startedAt = NowMs();
        var action = _rest.Action;
        var raw = await _link
            .Timed(
                "snapshot",
                Errors.RunCommand(
                    "snapshot",
                    () =>
                        budget.Read(call =>
                            _link
                                .RequireDriver()
                                .Snapshot(new SnapshotParams { InteractiveOnly = interactiveOnly }, call)
                        ),
                    signal,
                    _link.Where
                )
            )
            .ConfigureAwait(false);

        // Upstream's raceAbort rejects a read that was aborted while it ran. Here a read that finished before the wait began keeps its
        // answer, and an action would then send input for a cancelled call.
        if (signal.IsCancellationRequested)
        {
            throw Errors.Cancelled("snapshot cancelled");
        }

        sameHandle();
        if (!(raw.Viewport.Width > 0) || !(raw.Viewport.Height > 0))
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                "the device reported no screen size, so nothing on it can be placed",
                retryable: false
            );
        }

        _apps.NoteForeground(raw);
        var readsFocus = Options.Platform == Platform.Ios && !interactiveOnly;
        return new Screens.Capture(
            raw,
            startedAt,
            NowMs() - startedAt,
            action,
            readsFocus ? _rest.FocusReadFor(startedAt, action) : null
        );
    }

    public async Task<Screen> ReadScreen(EngineCall operation, InputBudget input)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(input);
        return Project(await Snapshot(operation.Signal, false, input).ConfigureAwait(false));
    }

    private async Task<Screen> ReadScreenFor(EngineCall operation, InputBudget input, bool interactiveOnly)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(input);
        return Project(await Snapshot(operation.Signal, interactiveOnly, input).ConfigureAwait(false));
    }

    public async Task<Screen> CheckKeyboard(EngineCall operation, InputBudget input)
    {
        var screen = Project(await Snapshot(operation.Signal, false, input).ConfigureAwait(false), keyboardCheck: true);
        _rest.ForgetUnchanged();
        return screen;
    }

    async Task<Screens.Capture> IAppsHost.ReadInteractive(EngineCall operation, InputBudget input)
    {
        return await Snapshot(operation.Signal, true, input).ConfigureAwait(false);
    }

    private Screen Project(Screens.Capture capture, bool keyboardCheck = false)
    {
        var screen = Screens.ReadScreen(capture, () =>
        {
            _idCounter += 1;
            return $"n{_idCounter.ToString(CultureInfo.InvariantCulture)}";
        });
        _rest.NoteScreen(screen, keyboardCheck);
        return screen;
    }

    public async Task<CoreViewportSize> Viewport(EngineCall operation, InputBudget budget)
    {
        var screen = await ReadScreenFor(operation, budget, Settings.InteractiveSnapshots).ConfigureAwait(false);
        return Support.ShownViewport(screen.Viewport, Options.Platform);
    }

    private EngineSnapshot DescribeScreen(Screen screen)
    {
        var viewport = Support.ShownViewport(screen.Viewport, Options.Platform);
        var location = Support.ScreenLocation(_apps.Location(screen.Capture.Raw), Nodes.ScreenTitle(screen));
        var snapshot = new EngineSnapshot(
            Nodes.ScreenRoot(screen.Roots, viewport),
            new E2E.Reports.ViewportSize
            {
                Width = (int)Math.Round(viewport.Width),
                Height = (int)Math.Round(viewport.Height),
            }
        )
        {
            Truncated = screen.Capture.Raw.Truncated,
            Location = location,
        };
        return snapshot;
    }

    public async Task<EngineSnapshot> Observe(EngineCall operation, ObserveOptions? options, InputBudget budget)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(budget);
        _apps.RequireApp();
        if (options?.Pixels == true && options.FullPage)
        {
            throw Support.Unsupported(
                "a device observation captures the screen; there is no page beyond it to capture"
            );
        }

        var screen = await ReadScreenFor(operation, budget, Settings.InteractiveSnapshots).ConfigureAwait(false);
        var pixels =
            options?.Pixels == true
                ? await _screenshots.Pixels(screen, options.Comparable, operation, budget).ConfigureAwait(false)
                : null;
        _generation = new Dictionary<string, NodeBinding>(
            screen.Index.Select(entry => new KeyValuePair<string, NodeBinding>(
                entry.Id,
                Screens.BindNode(entry, screen)
            )),
            StringComparer.Ordinal
        );
        var snapshot = DescribeScreen(screen);
        var keyboard = screen.Capture.Raw.Keyboard;
        if (keyboard is not KeyboardInfo.Unknown)
        {
            snapshot = snapshot with { KeyboardVisible = keyboard is KeyboardInfo.Visible };
        }

        if (pixels is not null)
        {
            snapshot = snapshot with { Pixels = pixels };
        }

        return snapshot;
    }

    public async Task<IReadOnlyList<SemanticNode>> Locate(
        LocatorExpression expression,
        EngineCall operation,
        InputBudget budget
    )
    {
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(budget);
        _apps.RequireApp();
        var startedMs = NowMs();
        Screen screen;
        try
        {
            screen = await ReadScreenFor(operation, budget, false).ConfigureAwait(false);
            while (IsPushedAway(expression, screen, budget))
            {
                await Support.Sleep(PushPollMs, operation.Signal, _time).ConfigureAwait(false);
                screen = await ReadScreenFor(operation, budget, false).ConfigureAwait(false);
            }
        }
        catch (Exception cause)
        {
            var arriving = Errors.IsUnreadableScreen(cause) || (_apps.IsLaunching && Errors.IsAppNotOpen(cause));
            if (operation.Signal.IsCancellationRequested || !arriving || budget.RemainingMs < NowMs() - startedMs)
            {
                throw;
            }

            throw new EngineException(EngineErrorCodes.NodeStale, Errors.Message(cause), retryable: true, cause);
        }

        var onEvent = _handle?.Traced == true ? _handle.OnEvent : null;
        if (onEvent is not null)
        {
            DriverLink.TellHarness(() => onEvent(new EngineEvent.Snapshot(DescribeScreen(screen))));
        }

        var matches = E2E.MobileExperimental.Locate.ResolveExpression(expression, screen.Index, Options.Platform);
        foreach (var entry in matches)
        {
            _located.Set(entry.Id, Screens.BindNode(entry, screen, expression));
        }

        _located.Trim(MaxLocatedRefs);
        return [.. matches.Select(entry => Nodes.WithEmptyState(entry.Node))];
    }

    private bool IsPushedAway(LocatorExpression expression, Screen screen, InputBudget budget)
    {
        var before = _rest.PushedAway(screen.Read);
        if (before is null || budget.RemainingMs < PushPollMs + (2 * screen.Read.DurationMs))
        {
            return false;
        }

        return E2E
            .MobileExperimental.Locate.ResolveExpression(expression, screen.Index, Options.Platform)
            .Any(entry => Screens.WasOn(entry, before));
    }

    public Task<ViewportIntersection> ViewportIntersection(NodeRef reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        _apps.RequireApp();
        var binding = ResolveRef(reference);
        if (binding.Node.Rect is not { } rect)
        {
            throw Support.Unsupported(
                $"node {reference.Id} has no bounds on the screen, so whether it is in the viewport is unknown"
            );
        }

        var viewport = binding.Viewport;
        var width = Math.Min(rect.X + rect.Width, viewport.Width) - Math.Max(rect.X, 0);
        var height = Math.Min(rect.Y + rect.Height, viewport.Height) - Math.Max(rect.Y, 0);
        return Task.FromResult(new ViewportIntersection(width > 0 && height > 0));
    }

    private NodeBinding ResolveRef(NodeRef reference)
    {
        if (_located.TryGet(reference.Id, out var located))
        {
            return located!;
        }

        if (_generation.TryGetValue(reference.Id, out var entry))
        {
            return entry;
        }

        throw new EngineException(
            EngineErrorCodes.NodeStale,
            $"node {reference.Id} is not part of the newest observation",
            retryable: true
        );
    }

    public async Task Perform(NodeRef reference, LocatorAction action, EngineCall operation, InputBudget input)
    {
        _apps.RequireApp();
        if (reference.Id == Nodes.RootId)
        {
            await _actions.OnScreen(action, operation, input).ConfigureAwait(false);
            return;
        }

        await _actions.OnNode(reference, action, operation, input).ConfigureAwait(false);
    }

    public async Task PerformAt(EnginePoint point, PointerAction action, EngineCall operation, InputBudget input)
    {
        _apps.RequireApp();
        await _actions.AtPoint(point, action, operation, input).ConfigureAwait(false);
    }

    public async Task TypeText(string text, bool replace, EngineCall operation, InputBudget input)
    {
        _apps.RequireApp();
        await _actions.TypeText(text, replace, operation, input).ConfigureAwait(false);
    }

    public async Task PressFocusedKey(string key, EngineCall operation, InputBudget input)
    {
        _apps.RequireApp();
        await _actions.PressFocusedKey(key, operation, input).ConfigureAwait(false);
    }

    public async Task DismissKeyboard(EngineCall operation, InputBudget input)
    {
        _apps.RequireApp();
        await _actions.DismissKeyboard(operation, input).ConfigureAwait(false);
    }

    public async Task Back(EngineCall operation, InputBudget input)
    {
        _apps.RequireApp();
        await _actions.Back(operation, input).ConfigureAwait(false);
    }

    public async Task<bool> KeyboardShown(EngineCall operation, InputBudget input)
    {
        _apps.RequireApp();
        double captureMs = 0;
        foreach (var backoffMs in s_keyboardSettleBackoffMs)
        {
            if (backoffMs > 0)
            {
                if (budgetRemaining(input) <= backoffMs + captureMs)
                {
                    break;
                }

                await Support.Sleep(backoffMs, operation.Signal, _time).ConfigureAwait(false);
            }

            var screen = await CheckKeyboard(operation, input).ConfigureAwait(false);
            captureMs = screen.Capture.DurationMs;
            var shown = Keyboard.KeyboardShownIn(screen.Capture.Raw);
            if (shown is not null)
            {
                return shown.Value;
            }
        }

        throw new EngineException(
            EngineErrorCodes.EngineFailure,
            "the device cannot tell whether the keyboard is shown",
            retryable: false
        );
    }

    private static double budgetRemaining(InputBudget budget) => budget.RemainingMs;

    public Task<EngineStorageData> CaptureState(EngineCall operation) => _stateLifecycle.CaptureAsync(operation);

    public Task RestoreState(EngineStorageData state, EngineCall operation) =>
        _stateLifecycle.RestoreAsync(state, operation);

    private string RequireStateAppId(string label)
    {
        if (_bound is null)
        {
            throw Support.InvalidState("the mobile engine is not started");
        }

        var app = _apps.PinnedApp;
        if (app is null)
        {
            throw Support.Unsupported(
                $"{label} needs `app.bundleId` or a build installed with `app.install()` on this worker"
            );
        }

        if (!MobileStateLifecycle.IsValidAppId(app))
        {
            throw Support.Unsupported(
                $"{label} needs a bundle id or Android package name in `app.bundleId` (for example, \"com.example.app\"), not {JsonSerializer.Serialize(app)}"
            );
        }

        return app;
    }

    public Task<Blob> Screenshot(EngineScreenshotOptions options, EngineCall operation, InputBudget budget)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(budget);
        _apps.RequireApp();
        SurfaceScreenshots.RejectPartialScreenshot(options);
        return Image(options, operation, budget);
    }

    private async Task<Blob> Image(EngineScreenshotOptions options, EngineCall operation, InputBudget budget)
    {
        _ = options;
        var image = await _screenshots.Image(operation, budget).ConfigureAwait(false);
        return Blob.FromBytes(image, "image/png");
    }

    Task IStateLifecycleHost.TrackDeviceCommand(Task pending)
    {
        _link.Track(pending);
        return pending;
    }

    Task IStateLifecycleHost.SettleDeviceCommandsAsync(CancellationToken cancellationToken) =>
        _link.SettleInflight(cancellationToken);

    Task<T> IStateLifecycleHost.RunAppOperationAsync<T>(
        CancellationToken cancellationToken,
        string label,
        Func<string, Task<T>> run
    ) => _apps.Lifecycle(cancellationToken, () => run(RequireStateAppId(label)));

    void IStateLifecycleHost.OnScreenMutated(string? closedApp) => _apps.NoteStopped(closedApp);

    async Task IScreenRecorder.Start(string file, EngineCall operation) =>
        await Command(
                "start video recording",
                (driver, call) =>
                    driver.StartVideo(new VideoStartParams { Path = file, ShowTouches = Settings.ShowTouches }, call),
                operation
            )
            .ConfigureAwait(false);

    async Task IScreenRecorder.Stop(EngineCall operation) =>
        await Command("stop video recording", (driver, call) => driver.StopVideo(call), operation)
            .ConfigureAwait(false);

    private double NowMs() => _time.GetUtcNow().ToUnixTimeMilliseconds();

    private static EngineCall CallFor(CancellationToken signal, TimeSpan timeout) =>
        new(signal, timeout, OperationOrigin.Test);

    [SlopwatchSuppress("SW003", "As upstream: a cleanup that is abandoned is not reported")]
    private static async Task UntilAborted(Task pending, CancellationToken signal)
    {
        try
        {
            await Timing.RaceAbortAsync(() => pending, signal, "cleanup").ConfigureAwait(false);
        }
#pragma warning disable CA1031 // As upstream: a cleanup that is abandoned is not reported.
        catch (Exception) { }
#pragma warning restore CA1031
    }

    private static string ProcessPlatform() =>
        OperatingSystem.IsMacOS() ? "darwin"
        : OperatingSystem.IsWindows() ? "win32"
        : "linux";

    private static string DeviceKindName(DeviceKind kind) =>
        kind switch
        {
            DeviceKind.Simulator => "simulator",
            DeviceKind.Emulator => "emulator",
            DeviceKind.Device => "device",
            DeviceKind.Tv => "tv",
            _ => JsonNamingPolicy.KebabCaseLower.ConvertName(kind.ToString()),
        };

    private static IReadOnlyDictionary<string, string?> EnvironmentVariables()
    {
        var env = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            env[(string)entry.Key] = entry.Value as string;
        }

        return env;
    }

    private sealed class OpenHandle
    {
        public required bool Traced { get; init; }

        public Action<EngineEvent>? OnEvent { get; init; }

        public Action<string, double>? OnTiming { get; init; }

        public required AttemptVideos Videos { get; init; }
    }

    private sealed record LocaleRestore(string? Locale);

    private sealed class CancelScope : IDisposable
    {
        private readonly CancellationTokenSource? _timeout;
        private readonly CancellationTokenSource _linked;

        public CancelScope(CancellationToken signal, TimeSpan? timeout, TimeProvider time)
        {
            _timeout = timeout is { } span ? new CancellationTokenSource(span, time) : null;
            _linked = _timeout is null
                ? CancellationTokenSource.CreateLinkedTokenSource(signal)
                : CancellationTokenSource.CreateLinkedTokenSource(signal, _timeout.Token);
        }

        public CancellationToken Token => _linked.Token;

        public void Dispose()
        {
            _linked.Dispose();
            _timeout?.Dispose();
        }
    }

    private sealed class LocatedRefs
    {
        private readonly Dictionary<string, NodeBinding> _entries = new(StringComparer.Ordinal);
        private readonly Queue<string> _order = new();

        public void Set(string id, NodeBinding binding)
        {
            if (!_entries.ContainsKey(id))
            {
                _order.Enqueue(id);
            }

            _entries[id] = binding;
        }

        public bool TryGet(string id, out NodeBinding? binding) => _entries.TryGetValue(id, out binding);

        public void Trim(int max)
        {
            while (_entries.Count > max && _order.Count > 0)
            {
                _entries.Remove(_order.Dequeue());
            }
        }

        public void Clear()
        {
            _entries.Clear();
            _order.Clear();
        }
    }
}
