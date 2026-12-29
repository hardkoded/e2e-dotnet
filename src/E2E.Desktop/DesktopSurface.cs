// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using static E2E.Desktop.DesktopWindows;
using static E2E.Desktop.NodeChecks;

namespace E2E.Desktop;

/// <summary>One open window of the app under test, as the screens of the context list it. Upstream's <c>OpenWindow</c>.</summary>
/// <param name="Id">The window server's id of the window, valid while the window stays open.</param>
/// <param name="Title">The window's title.</param>
/// <param name="Active">Whether it is the active window, the one a call that names no screen reads.</param>
/// <param name="Readable">Whether it is a window of the app's own that accessibility reads: not a dialog macOS put over the app, nor one only the window server lists.</param>
public sealed record OpenWindow(string Id, string Title, bool Active, bool Readable);

/// <summary>What a desktop worker is given when it initializes. Upstream's <c>EngineInitInfo</c>, which the port's engine builds from its start options.</summary>
internal sealed record DesktopStartOptions
{
    public required string ProjectRoot { get; init; }

    public required EngineAppInfo App { get; init; }

    public bool Headed { get; init; }

    public IReadOnlyDictionary<string, string?> Env { get; init; } = new Dictionary<string, string?>();

    public CancellationToken Signal { get; init; }

    public Action<string> Log { get; init; } = static _ => { };
}

/// <summary>What one open handle is given. Upstream's <c>Pick&lt;EngineLaunchOptions, 'traced' | 'onEvent'&gt;</c>.</summary>
internal sealed record DesktopOpenOptions
{
    /// <summary>Receives the screen a locate read, for a handle that keeps a trace; null for one that does not.</summary>
    public Action<Observation>? Screen { get; init; }
}

/// <summary>
/// One worker's desktop session: the macOS app the target declares, driven through the engine's native driver (<see cref="IDesktopDriver"/>). The
/// app is launched in the background, and every action goes through the accessibility API or into the app's own event queue, so the user's
/// pointer, focus, and typing stay where they are, unless the target opts into physical input with <c>physicalInput</c>. Port of upstream's
/// <c>DesktopSurface</c> in <c>surface.ts</c>.
/// </summary>
internal sealed partial class DesktopSurface
{
    /// <summary>The cause of a read of an app that quit since it launched.</summary>
    private static readonly Exception Quit = LaunchWait.Quit;

    /// <summary>The cause of a screenshot withheld because its secure fields could not be shown masked, which the harness reads as masking it could not prove.</summary>
    private static readonly Exception Unmasked = new InvalidOperationException(
        "the secure fields of the screenshot could not be placed"
    );

    /// <summary>The most elements one driver snapshot reads (<c>MAX_NODES</c> in <c>crates/e2e-desktop-napi/src/snapshot.rs</c>): a larger window is read in part.</summary>
    private const string MaxSnapshotNodes = "8,000";

    private readonly Func<IDesktopDriver> _loadDriver;

    /// <summary>The app process the engine launched, its launch record, and the launches and quits of it.</summary>
    private readonly AppProcess _appProcess;

    private IDesktopDriver? _driver;
    private EngineAppInfo _app = new();
    private string _projectRoot = Directory.GetCurrentDirectory();

    /// <summary>What <c>app.open()</c> launches: the target's <c>appPath</c> bundle, resolved, else its <c>bundleId</c>.</summary>
    private LaunchTarget? _launchTarget;

    /// <summary>Whether the app is launched in the foreground: with <c>desktop({ physicalInput })</c>, or a run that asked for a visible surface (<c>--headed</c>). Physical input stays with <c>desktop({ physicalInput })</c> alone, since the engine declares it when it is created.</summary>
    private bool _foreground;

    private volatile Handle? _handle;

    /// <summary>Whether <c>app.open()</c> launched or attached the app, so a later one without <c>restart</c> leaves it running. Upstream's <c>opened</c>.</summary>
    private bool _opened;

    /// <summary>How many closes still restore the clipboard or quit the app: an attempt started before they settle could launch the app they then quit. Upstream's <c>closing</c>.</summary>
    private int _closing;

    /// <summary>The window a test made active with <c>window.activate()</c>, which every read and command then uses until it closes or the app quits.</summary>
    private string? _chosenWindow;

    /// <summary>Where a point is measured, for calls that name no screen and for each window a call named.</summary>
    private readonly PointWindows _points = new();

    /// <summary>Which window is the first one, and the order the others opened in.</summary>
    private readonly OpenWindows _openWindows;

    /// <summary>The newest binding of every node id an observation or a locate handed out, newest last.</summary>
    private readonly Dictionary<string, NodeBinding> _bindings = new(StringComparer.Ordinal);

    private readonly List<string> _bindingOrder = [];

    /// <summary>The id handed out for each node identity since the app launched; see <see cref="DesktopNodes.ProjectSnapshot"/>.</summary>
    private readonly Dictionary<string, string> _ids = new(StringComparer.Ordinal);

    private int _sequence;
    private string _driverVersion = "unknown";

    /// <summary>The run's environment cut to <c>INHERITED_ENV</c>: all the app is given of it.</summary>
    private IReadOnlyDictionary<string, string> _appEnv = new Dictionary<string, string>();

    /// <summary>The worker's progress line, which tells an <c>e2e mcp</c> session it attached to the user's copy rather than launched one. Upstream's <c>log</c>.</summary>
    private Action<string> _log = static _ => { };

    /// <summary>
    /// The text the attempt last copied or cut from an app in the background, which the driver does through accessibility and keeps off the
    /// system clipboard; a Paste into an app in the background inserts it. Never logged or reported. Upstream's <c>copied</c>.
    /// </summary>
    private string? _copied;

    /// <summary>Names this engine to the driver's clipboard keeper: a Copy or Cut it presses saves the user's clipboard, and <see cref="ReleaseClipboardAsync"/> puts it back. Upstream's <c>clipboardHolder</c>.</summary>
    private uint? _clipboardHolder;

    /// <summary>Serializes everything that moves or presses the real pointer. Upstream's <c>pointerQueue</c>.</summary>
    private readonly LifecycleQueue _pointerQueue = new();

    /// <summary>How many closes or restarts of the app are releasing the pointer and have not settled. Upstream's <c>closingApp</c>.</summary>
    private int _closingApp;

    /// <summary>Names the holder of the pointer to the driver, renewed once its state is given up. Upstream's <c>pointerHolder</c>.</summary>
    private uint? _pointerHolder;

    /// <summary>Whether the current holder sent mouse input the driver keeps state for. Upstream's <c>pointerUsed</c>.</summary>
    private bool _pointerUsed;

    /// <summary>Holders whose buttons may still be down, to release before more input. Upstream's <c>pendingHeldHolders</c>.</summary>
    private readonly List<uint> _pendingHeldHolders = [];

    /// <summary>Holders with no button down whose state the driver still keeps. Upstream's <c>pendingIdleHolders</c>.</summary>
    private readonly List<uint> _pendingIdleHolders = [];

    /// <summary>Where the last <c>screen.mouse.move</c> left the pointer; null after anything else moved it. Upstream's <c>pointerPosition</c>.</summary>
    private PointerPosition? _pointerPosition;

    /// <summary>The buttons held down. Upstream's <c>heldButtons</c>.</summary>
    private readonly Dictionary<DesktopMouseButton, ButtonOwner> _heldButtons = [];

    /// <summary>The buttons whose press or release may or may not have reached the app. Upstream's <c>uncertainButtons</c>.</summary>
    private readonly Dictionary<DesktopMouseButton, ButtonOwner> _uncertainButtons = [];

    /// <summary><paramref name="loadDriver"/> is how the native driver is loaded; tests pass a scripted one. Upstream's <c>loadDriver</c> parameter.</summary>
    public DesktopSurface(ResolvedDesktopOptions options, string platform, Func<IDesktopDriver>? loadDriver = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        Options = options;
        Platform = platform;
        _loadDriver = loadDriver ?? DesktopDriverCalls.LoadNativeDriver;
        _appProcess = new AppProcess(new AppHost(this));
        _openWindows = new OpenWindows(new ScreenLock(this));
    }

    public ResolvedDesktopOptions Options { get; }

    /// <summary>The worker's private state directory, which the tests read for the owner file and the launch record. .NET-only: upstream's tests read the private <c>home</c> field by a cast.</summary>
    internal string? Home => _appProcess.Home;

    /// <summary>The id handed out for each node identity, which the tests read for what a window's reads retire. .NET-only: upstream's tests read the private <c>ids</c> field by a cast.</summary>
    internal IReadOnlyDictionary<string, string> Ids => _ids;

    public string Platform { get; }

    /// <summary>The version of the package the native driver came from; <c>unknown</c> before the driver is loaded. Upstream's <c>driverVersion</c>.</summary>
    internal string DriverVersion => _driverVersion;

    /// <summary>The open handle's bookkeeping.</summary>
    private sealed class Handle(Action<Observation>? screen)
    {
        public Action<Observation>? Screen { get; } = screen;
    }

    /// <summary>Upstream's <c>FULL_PAGE_REFUSAL</c>.</summary>
    internal const string FullPageRefusal =
        "a desktop window has no page beyond what it shows, so a full-page screenshot is not supported; take the window";

    // --- lifecycle ---

    /// <summary>Loads the native driver once in the runner, so a machine without it fails before any test starts. One worker per target: two would share one screen and one app. Upstream's <c>prepare</c>.</summary>
    public int Prepare()
    {
        _ = _loadDriver();
        return 1;
    }

    /// <summary>Upstream's <c>init</c>.</summary>
    public async Task StartAsync(DesktopStartOptions info)
    {
        ArgumentNullException.ThrowIfNull(info);
        // The Windows driver cannot yet tell a copy the user started from one another run launched, so it never attaches.
        if (Options.Attach && Platform != "macos")
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "desktop({ attach: true }) attaches on macOS only; on Windows the session launches its own copy. Remove attach from the config"
            );
        }

        _projectRoot = info.ProjectRoot;
        _app = info.App;
        _log = info.Log;
        // An engine handle can serve one host after another: nothing of the last one's app or screen carries over. Cleared before
        // anything below can throw, so a dispose after a failed init never quits the last host's app.
        _appProcess.ClearLaunch();
        Forget();
        _foreground = Options.PhysicalInput || info.Headed;
        var driver = _driver = _loadDriver();
        _clipboardHolder = driver.InputId();
        _pointerHolder = driver.InputId();
        _appEnv = LaunchOwnership.InheritedEnv(info.Env, Platform);
        // A worker that was killed left its launch record behind, and maybe the app it launched.
        await LaunchOwnership.SweepStateDirectoriesAsync(driver).ConfigureAwait(false);
        // A private state directory per worker, named for the process that owns it so a later sweep can tell it was left behind.
        await _appProcess.OpenAsync(driver).ConfigureAwait(false);
        var status = driver.Status();
        _driverVersion = driver.Version;
        if (!status.Accessibility)
        {
            throw new EngineException(
                "ENGINE_FAILURE",
                "the desktop engine has no Accessibility permission. In System Settings > Privacy & Security > Accessibility, allow the app that starts e2e (your terminal, IDE, or CI agent), then run again",
                retryable: false
            );
        }

        _launchTarget = await ResolveLaunchTargetAsync(info.Signal).ConfigureAwait(false);
        info.Log($"desktop driver {_driverVersion} on {(Platform == "windows" ? "Windows" : "macOS")}");
    }

    /// <summary>
    /// What <c>app.open()</c> launches. An <c>appPath</c> on macOS is an <c>.app</c> bundle, which is what gets launched even when <c>bundleId</c> is set
    /// too, and its <c>CFBundleIdentifier</c> must then equal <c>bundleId</c>. On Windows it is an <c>.exe</c>, which <c>bundleId</c> must then name.
    /// </summary>
    private async Task<LaunchTarget?> ResolveLaunchTargetAsync(CancellationToken signal)
    {
        if (_app.AppPath is null)
        {
            return _app.BundleId is null ? null : new LaunchTarget(null, _app.BundleId, _app.BundleId);
        }

        var bundle = Path.GetFullPath(_app.AppPath, _projectRoot);
        var checkedBundle = await LaunchOwnership
            .CheckAppPathAsync(bundle, _app.BundleId, Platform, signal)
            .ConfigureAwait(false);
        if (checkedBundle.Problem is { } problem)
        {
            throw new EngineException("ENGINE_FAILURE", problem, retryable: false);
        }

        var real = LaunchOwnership.RealPath(bundle);
        return new LaunchTarget(real, null, checkedBundle.BundleId!);
    }

    /// <summary>Takes the screen for one handle. Upstream's <c>open</c>.</summary>
    public void Open(DesktopOpenOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (_handle is not null)
        {
            throw Unsupported(
                "the desktop runtime supports one context at a time on this screen. Close the open one first"
            );
        }

        if (Volatile.Read(ref _closing) > 0)
        {
            throw Unsupported(
                "the desktop runtime supports one context at a time on this screen, and the last one is still closing. Wait for its close to finish first"
            );
        }

        _handle = new Handle(options.Screen);
        _copied = null;
        Forget();
    }

    /// <summary>Upstream's <c>info</c>.</summary>
    public IReadOnlyDictionary<string, string> Info() =>
        new Dictionary<string, string> { ["platform"] = Platform, ["desktop-driver"] = _driverVersion };

    /// <summary>
    /// Quits the app the handle's test launched, so the next test starts from a closed app as the first one did. A quit that fails is reported, and
    /// the engine keeps the process as its own, so <see cref="DisposeAsync"/> tries again. The handle stops reaching the app at once, and the
    /// surface stays taken until the close settles, so an <see cref="Open"/> before then is refused (<c>UNSUPPORTED_CAPABILITY</c>), whether
    /// the close succeeds or fails. Upstream's <c>close</c>.
    /// </summary>
    public async Task CloseAsync(CancellationToken signal, int timeoutMs, CancellationToken timeoutSignal = default)
    {
        // Counted before the handle is let go, so an open on another thread never sees neither.
        Interlocked.Increment(ref _closing);
        try
        {
            _handle = null;
            _copied = null;
            Forget();
            await ReleasePointerAsync(signal, timeoutMs, timeoutSignal).ConfigureAwait(false);
            await ReleaseClipboardAsync(signal, timeoutMs, timeoutSignal).ConfigureAwait(false);
            await _appProcess.QuitAsync(signal, timeoutMs, timeoutSignal).ConfigureAwait(false);
        }
        finally
        {
            Interlocked.Decrement(ref _closing);
        }
    }

    /// <summary>Upstream's <c>dispose</c>.</summary>
    public async Task DisposeAsync(CancellationToken signal, int timeoutMs, CancellationToken timeoutSignal = default)
    {
        var quit = false;
        try
        {
            await ReleasePointerAsync(signal, timeoutMs, timeoutSignal).ConfigureAwait(false);
            await ReleaseClipboardAsync(signal, timeoutMs, timeoutSignal).ConfigureAwait(false);
            await _appProcess.QuitAsync(signal, timeoutMs, timeoutSignal).ConfigureAwait(false);
            quit = true;
        }
        finally
        {
            await _appProcess.CloseAsync(quit).ConfigureAwait(false);
            _driver = null;
            _handle = null;
            _copied = null;
            _pendingHeldHolders.Clear();
            _pendingIdleHolders.Clear();
            Forget();
        }
    }

    /// <summary>
    /// Puts back the clipboard the user had before this engine's first Copy or Cut, once no other session in the process still holds it, and
    /// unless the user copied something since (the driver's <c>releaseClipboard</c>). It runs before the app quits: an app that quits hands the
    /// pasteboard the data it promised, which would read as a newer copy. A failure is logged and never fails the cleanup; its message names no
    /// clipboard content. It takes at most half the cleanup's time: the driver waits for another session's Copy or Cut to end first, and the
    /// quit after it must keep time to stop the app. Upstream's <c>releaseClipboard</c>.
    /// </summary>
    private async Task ReleaseClipboardAsync(
        CancellationToken signal,
        int timeoutMs,
        CancellationToken timeoutSignal = default
    )
    {
        var driver = _driver;
        if (driver is null || _clipboardHolder is not { } holder)
        {
            return;
        }

        try
        {
            await DesktopDriverCalls
                .CallAsync(
                    () => driver.ReleaseClipboardAsync(holder),
                    new DriverCall
                    {
                        Label = "restore the clipboard",
                        Input = false,
                        Signal = signal,
                        TimeoutSignal = timeoutSignal,
                        TimeoutMs = timeoutMs / 2,
                    }
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            _log($"the clipboard from before the session's Copy or Cut could not be put back: {cause.Message}");
        }
        finally
        {
            // The next attempt holds under a new name: a release cut off here may still run, and must not end that one's hold.
            _clipboardHolder = driver.InputId();
        }
    }

    /// <summary>Upstream's <c>doctor</c>.</summary>
    public async Task<IReadOnlyList<EngineDoctorCheck>> DoctorAsync(EngineDoctorInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        var checks = new List<EngineDoctorCheck>();
        IDesktopDriver? driver = null;
        try
        {
            driver = _loadDriver();
        }
        catch (Exception cause)
        {
            checks.Add(new EngineDoctorCheck("desktop-driver", EngineDoctorStatus.Fail, cause.Message));
        }

        if (driver is not null)
        {
            var status = driver.Status();
            checks.Add(
                new EngineDoctorCheck("desktop-driver", EngineDoctorStatus.Pass, $"desktop driver {driver.Version}")
            );
            // Windows asks for neither permission: UI Automation and window capture need none.
            if (Platform == "macos")
            {
                checks.Add(
                    status.Accessibility
                        ? new EngineDoctorCheck(
                            "accessibility",
                            EngineDoctorStatus.Pass,
                            "Accessibility permission granted"
                        )
                        : new EngineDoctorCheck(
                            "accessibility",
                            EngineDoctorStatus.Fail,
                            "Allow the app that starts e2e (your terminal or IDE) in System Settings > Privacy & Security > Accessibility, then restart it and re-run e2e doctor"
                        )
                );
                checks.Add(
                    status.ScreenRecording
                        ? new EngineDoctorCheck(
                            "screen-recording",
                            EngineDoctorStatus.Pass,
                            "Screen Recording permission granted"
                        )
                        : new EngineDoctorCheck(
                            "screen-recording",
                            EngineDoctorStatus.Warn,
                            "Screenshots need Screen Recording: allow your terminal or IDE in System Settings > Privacy & Security > Screen Recording, then restart it"
                        )
                );
            }
        }

        if (info.App.AppPath is { } appPath)
        {
            var bundle = Path.GetFullPath(appPath, info.ProjectRoot);
            // What init checks of the bundle, so a bundle doctor passes is one init accepts.
            var checkedBundle =
                Directory.Exists(bundle) || File.Exists(bundle)
                    ? await LaunchOwnership
                        .CheckAppPathAsync(bundle, info.App.BundleId, Platform, info.Signal)
                        .ConfigureAwait(false)
                    : BundleCheck.Failed($"app.appPath {bundle} does not exist; build the app or fix the path");
            checks.Add(
                checkedBundle.Problem is { } problem
                    ? new EngineDoctorCheck("app-path", EngineDoctorStatus.Fail, problem)
                    : new EngineDoctorCheck("app-path", EngineDoctorStatus.Pass, bundle)
            );
        }

        return checks;
    }

    // --- the app ---

    /// <summary>
    /// <c>app.open()</c>: a running app that was opened is left alone unless <paramref name="restart"/> is set. Otherwise the copy of the app the
    /// engine launched is quit, and the app launched fresh, in the background unless <c>physicalInput</c> or the run's <c>--headed</c>, with the
    /// target's launch arguments. A copy the engine did not launch (the developer's own) is left alone, and never read or driven. A launch that
    /// failed after the app started still leaves the engine owning the new process, so the end of the test quits it. Upstream's <c>openApp</c>.
    /// </summary>
    public async Task OpenAppAsync(DesktopOperation context, bool restart = false)
    {
        // The budget counts from the call, so time spent waiting for another launch or quit is part of it.
        // A launch is the whole app's: it waits for whichever window the app shows, not the one the call names.
        var operation = context.WithoutScreen().WithDeadline();
        if (operation.Signal.IsCancellationRequested)
        {
            throw Timing.CallAborted(operation.Signal, operation.TimeoutSignal, "open the app");
        }

        await _appProcess
            .Serially(async () =>
            {
                // Cancelled or timed out while it waited for another launch or quit: not a success, even with the app running.
                if (operation.Signal.IsCancellationRequested)
                {
                    throw Timing.CallAborted(operation.Signal, operation.TimeoutSignal, "open the app");
                }

                if (
                    !restart
                    && _opened
                    && _appProcess.Pid is { } pid
                    && await _appProcess.RunningAsync(pid).ConfigureAwait(false)
                )
                {
                    return 0;
                }

                await LaunchFreshAsync(operation).ConfigureAwait(false);
                _opened = true;
                return 0;
            })
            .ConfigureAwait(false);
    }

    /// <summary><see cref="OpenAppAsync"/>'s launch, once no other launch or quit of this surface is running.</summary>
    private async Task LaunchFreshAsync(DesktopOperation operation)
    {
        var target = _launchTarget
            ?? throw Unsupported("launching the app needs the target's app.bundleId or app.appPath");
        Interlocked.Increment(ref _closingApp);
        Launched launched;
        try
        {
            await ReleasePointerAsync(operation.Signal, operation.TimeoutMs, operation.TimeoutSignal)
                .ConfigureAwait(false);
            if (Options.Attach)
            {
                var copy = await _appProcess.AttachAsync(target, operation).ConfigureAwait(false);
                Forget();
                if (copy is not null)
                {
                    // The copy runs with the arguments the user started it with: a session that needs its own cannot have them, so it fails rather than drive a copy set up otherwise.
                    if (DesktopLaunchArguments.LaunchArgumentList(_app, Platform).Count > 0)
                    {
                        _appProcess.Drop();
                        throw InvalidState(
                            $"{(copy.App == "" ? target.Label : copy.App)} is already running (process {copy.Pid}), and desktop({{ attach: true }}) cannot give a running copy the target's launchArguments; quit the app, or remove launchArguments"
                        );
                    }

                    _log(
                        $"attached to the copy of {_appProcess.AppName ?? target.Label} the user already runs (process {copy.Pid}), with the user's own documents and accounts; closing the session leaves it open"
                    );
                    await ReopenAttachedAsync(copy, operation).ConfigureAwait(false);
                    await WaitReadableAsync(operation, target.Label, attached: true, []).ConfigureAwait(false);
                    return;
                }
            }

            launched = await _appProcess
                .LaunchAsync(
                    target,
                    new LaunchSpec(
                        DesktopLaunchArguments.LaunchArgumentList(_app, Platform),
                        Platform == "macos",
                        _appEnv,
                        _foreground
                    ),
                    operation
                )
                .ConfigureAwait(false);
            Forget();
        }
        finally
        {
            Interlocked.Decrement(ref _closingApp);
        }

        // A driver built before it reported them answers without the list.
        var surface = new LaunchedSurface(
            this,
            operation,
            _appProcess.AppName ?? target.Label,
            attached: false,
            launched.RunningBefore ?? []
        );
        await LaunchWait.WindowReadableAsync(operation, surface).ConfigureAwait(false);
        if (surface.Shown is { } shown)
        {
            _openWindows.Launched(shown);
        }
    }

    /// <summary>
    /// Sends an attached copy that shows no window the reopen event a click on its Dock icon sends, in the background, so the session opens
    /// on a window it can use: Finder, and an app that runs on with its last window closed, open one. One that opens none (a menu bar app)
    /// opens on the empty screen, as before. A reopen the driver could not send, or could not confirm, opens on what the app shows and says
    /// which in the progress line; running out of time or being cancelled fails the open. On a locked screen nothing is sent: the open fails
    /// there anyway. Upstream's <c>reopenAttached</c>.
    /// </summary>
    private async Task ReopenAttachedAsync(RunningCopy copy, DesktopOperation operation)
    {
        // A locked screen lists no window of any app: the read after this fails on it, and the app is sent nothing first.
        if (RequireDriver().ScreenLocked() == true)
        {
            return;
        }

        var app = _appProcess.AppName ?? "the app";
        Reopened reopened;
        try
        {
            var inputId = RequireDriver().InputId();
            reopened = await InputAsync(
                    (driver, timeoutMs) => driver.ReopenAsync(copy.Pid, copy.Started, inputId, timeoutMs),
                    new DriverCall
                    {
                        Label = $"reopen {app}",
                        Input = true,
                        Signal = operation.Signal,
                        TimeoutSignal = operation.TimeoutSignal,
                        TimeoutMs = operation.TimeoutMs,
                        // A cut-off reopen whose `open` has not run yet sends the app nothing.
                        OnCutOff = () => _driver?.CancelInput(inputId),
                    }
                )
                .ConfigureAwait(false);
        }
        catch (DriverFailure cause)
        {
            // A call that ended after `open` ran may have delivered the event, so the line never claims it did not.
            _log(
                cause.NotDelivered
                    ? $"{app} shows no window, and the session could not send it the reopen event that opens one ({cause.Message}); it opens with no window"
                    : $"{app} shows no window, and the reopen event the session sent may or may not have reached it ({cause.Message}); it opens on the screen it shows now"
            );
            return;
        }

        if (!reopened.Sent)
        {
            return;
        }

        _log(
            reopened.Window
                ? $"{app} showed no window, so the session sent it the reopen event a click on its Dock icon sends, and it opened one in the background"
                : $"{app} showed no window and opened none on the reopen event a click on its Dock icon sends; the session opens with no window"
        );
    }

    /// <summary>Waits until the window of the app the engine launched or attached to can be read, as <see cref="LaunchWait.WindowReadableAsync"/> says. Upstream's <c>waitReadable</c>.</summary>
    private Task WaitReadableAsync(
        DesktopOperation operation,
        string label,
        bool attached,
        IReadOnlyList<int> runningBefore
    ) =>
        LaunchWait.WindowReadableAsync(
            operation,
            new LaunchedSurface(this, operation, _appProcess.AppName ?? label, attached, runningBefore)
        );

    /// <summary>What the app process needs of this surface. Upstream passes an object literal to <c>new AppProcess</c>; .NET-only adapter for <see cref="IAppProcessHost"/>.</summary>
    private sealed class AppHost(DesktopSurface surface) : IAppProcessHost
    {
        public IDesktopDriver? Driver() => surface._driver;

        public IDesktopDriver RequireDriver() => surface.RequireDriver();

        public void OnGone() => surface.Forget();
    }

    /// <summary>What the launch wait asks of this surface. Upstream passes an object literal to <c>windowReadable</c>; .NET-only adapter for <see cref="ILaunchedApp"/>.</summary>
    private sealed class LaunchedSurface(
        DesktopSurface surface,
        DesktopOperation operation,
        string app,
        bool attached,
        IReadOnlyList<int> runningBefore
    ) : ILaunchedApp
    {
        public string App { get; } = app;

        /// <summary>The window the newest launch read showed: the first one. Upstream's <c>shown</c>.</summary>
        public string? Shown { get; private set; }

        public bool Foreground => surface._foreground;

        public bool Attached { get; } = attached;

        public IReadOnlyList<int> RunningBefore { get; } = runningBefore;

        public async Task<WindowsRead> ReadAsync(TimeSpan timeout)
        {
            var read = await surface
                .ReadWindowsAsync(
                    new DesktopOperation(
                        operation.Origin,
                        (int)Math.Min(Math.Ceiling(timeout.TotalMilliseconds), int.MaxValue),
                        operation.Signal,
                        null,
                        operation.TimeoutSignal
                    )
                )
                .ConfigureAwait(false);
            Shown = read.Screen?.WindowId;
            return read;
        }

        public ProjectedScreen? Readable(WindowsRead read) => surface.Readable(read);

        public bool InDock() => surface.InDock();

        public async Task<bool> ExitedAsync()
        {
            if (
                surface._appProcess.Pid is not { } pid
                || await surface._appProcess.RunningAsync(pid).ConfigureAwait(false)
            )
            {
                return false;
            }

            surface.Forget();
            surface._appProcess.Exited();
            return true;
        }

        public bool? ScreenLocked() => surface.RequireDriver().ScreenLocked();
    }

    /// <summary>The windows of the app the engine launched, for the screens of the context; none while it is not running. Upstream's <c>windows</c>.</summary>
    public async Task<IReadOnlyList<OpenWindow>> WindowsAsync(DesktopOperation operation)
    {
        var windows = await OwnWindowsAsync(operation).ConfigureAwait(false);
        var active = ActiveWindow(windows)?.Id;
        // URL filters read the listed location. The app and window label belongs only on observations.
        return
        [
            .. windows.Select(window => new OpenWindow(
                window.Id,
                window.Title ?? "",
                window.Id == active,
                IsReadable(window)
            )),
        ];
    }

    /// <summary>
    /// <c>window.activate()</c>: reads and acts in the window <paramref name="id"/> names from now on, rather than the focused one, until it closes
    /// or the app quits. Upstream's <c>activateWindow</c>.
    /// </summary>
    public async Task ActivateWindowAsync(string id, DesktopOperation operation)
    {
        var windows = await OwnWindowsAsync(operation).ConfigureAwait(false);
        if (!windows.Any(window => window.Id == id))
        {
            throw NotActionable("the window has closed; context.screens() lists the open ones");
        }

        _chosenWindow = id;
        // A point taken in the window read before is not in this one's coordinates: the next point action measures from the window now in use.
        _points.ForgetActive();
    }

    /// <summary>
    /// <c>screens.list</c>: the windows a test can name, the first one first and the rest in the order they were first listed. A listing that
    /// failed, or a locked screen's, is never none: it would pass for every window having closed. Upstream's <c>screens</c>.
    /// </summary>
    public async Task<IReadOnlyList<EngineScreen>> ScreensAsync(DesktopOperation operation)
    {
        var windows = await OwnWindowsAsync(operation, WindowListing.WhileRunning).ConfigureAwait(false);
        var listed = _openWindows.InOrder(windows);
        if (
            listed.Count == 0
            && _appProcess.Pid is { } pid
            && await _appProcess.RunningAsync(pid).ConfigureAwait(false)
        )
        {
            UnlessLocked();
        }

        var active = ActiveWindow(windows)?.Id;
        return
        [
            .. listed.Select(window => new EngineScreen(
                window.Id,
                window.Title ?? "",
                window.Id == active,
                window.Id == _openWindows.FirstId
            )),
        ];
    }

    /// <summary><c>screens.activate</c>: <see cref="ActivateWindowAsync"/> on the window a screen id names. Upstream's <c>activateScreen</c>.</summary>
    public async Task ActivateScreenAsync(string screen, DesktopOperation operation) =>
        await ActivateWindowAsync(await OpenScreenAsync(screen, operation).ConfigureAwait(false), operation)
            .ConfigureAwait(false);

    /// <summary><c>screens.close</c>: <see cref="CloseWindowAsync"/> on the window a screen id names. Upstream's <c>closeScreen</c>.</summary>
    public async Task CloseScreenAsync(string screen, DesktopOperation operation) =>
        await CloseWindowAsync(await OpenScreenAsync(screen, operation).ConfigureAwait(false), operation)
            .ConfigureAwait(false);

    /// <summary>The open window a screen id names; <c>ACTION_FAILED</c> for one that closed, and for the first one while the app has no window. Upstream's <c>openScreen</c>.</summary>
    private async Task<string> OpenScreenAsync(string screen, DesktopOperation operation)
    {
        var where = Named(screen, await OwnWindowsAsync(operation, WindowListing.AppMustRun).ConfigureAwait(false));
        return where is CallWindow.NamedWindow named ? named.Id : throw ClosedWindow(screen);
    }

    /// <summary>Where a call goes, by its <see cref="OperationContext.Screen"/>, in a listing made for that call. Upstream's <c>named</c>.</summary>
    private CallWindow Named(string? screen, IReadOnlyList<RawWindow> windows) => _openWindows.Resolve(screen, windows);

    /// <summary>What <see cref="OpenWindows"/> asks of the OS. .NET-only adapter for upstream's object literal.</summary>
    private sealed class ScreenLock(DesktopSurface surface) : IScreenLock
    {
        public bool Locked() => surface.RequireDriver().ScreenLocked() == true;

        public string? AppName() => surface._appProcess.AppName;
    }

    /// <summary>
    /// <c>window.close()</c>: closes the window <paramref name="id"/> names as its close button does. One that already closed is left alone.
    /// Upstream's <c>closeWindow</c>.
    /// </summary>
    public async Task CloseWindowAsync(string id, DesktopOperation operation)
    {
        if (_appProcess.Pid is not { } pid)
        {
            return;
        }

        var driver = RequireDriver();
        var inputId = driver.InputId();
        try
        {
            await InputAsync(
                    (d, timeoutMs) => d.CloseWindowAsync(pid, id, inputId, timeoutMs),
                    new DriverCall
                    {
                        Label = "close window",
                        Input = true,
                        Signal = operation.Signal,
                        TimeoutSignal = operation.TimeoutSignal,
                        TimeoutMs = operation.TimeoutMs,
                        OnCutOff = () => _driver?.CancelInput(inputId),
                    }
                )
                .ConfigureAwait(false);
        }
        catch (DriverFailure cause)
            when (cause.NotDelivered && cause.Code == "WINDOW_NOT_FOUND" && cause.Details?.ContainsKey("kind") != true)
        {
            // Already closed: the driver found no such window, and pressed nothing. One accessibility cannot read is still open.
            return;
        }
        catch (DriverFailure cause)
            when (cause.NotDelivered && cause.Code is "WINDOW_NOT_FOUND" or "ACTION_NOT_SUPPORTED")
        {
            // The app is open and the window is there: it has no close button, or accessibility cannot reach it.
            throw NotActionable($"close window: {cause.Message}");
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            throw DesktopDriverCalls.Translate(cause, "close window", true);
        }
    }

    /// <summary>
    /// The window a test made active, while the app still lists it. Once it closed, commands follow the focused window again, as a closed tab hands
    /// the screen to another. A locked screen lists no window, which is no proof that one closed: it fails the read instead.
    /// Upstream's <c>activeChoice</c>.
    /// </summary>
    private string? ActiveChoice(IReadOnlyList<RawWindow> windows)
    {
        var chosen = _chosenWindow;
        if (chosen is null || windows.Any(window => window.Id == chosen))
        {
            return chosen;
        }

        UnlessLocked();
        _chosenWindow = null;
        _points.ForgetActive();
        return null;
    }

    /// <summary>The window a command reads or acts in: the one the test made active, else the first by <see cref="ByPreference"/>. Upstream's <c>activeWindow</c>.</summary>
    private RawWindow? ActiveWindow(IReadOnlyList<RawWindow> windows)
    {
        var chosen = ActiveChoice(windows);
        return chosen is null
            ? ByPreference(windows).FirstOrDefault()
            : windows.FirstOrDefault(window => window.Id == chosen);
    }

    /// <summary><c>app.close()</c>: the app quit, as at the end of every test. Upstream's <c>closeApp</c>.</summary>
    public Task CloseAppAsync(DesktopOperation operation) =>
        _appProcess.QuitLaunchedAsync(
            operation.Signal,
            operation.TimeoutMs,
            () =>
                Unsupported(
                    $"{_appProcess.AppName ?? "the app"} is a copy the user started, which the session attached to; the engine never quits it. Ask the user to quit it"
                ),
            operation.TimeoutSignal,
            async () =>
            {
                Interlocked.Increment(ref _closingApp);
                try
                {
                    await ReleasePointerAsync(operation.Signal, operation.TimeoutMs, operation.TimeoutSignal)
                        .ConfigureAwait(false);
                }
                catch
                {
                    Interlocked.Decrement(ref _closingApp);
                    throw;
                }

                return () => Interlocked.Decrement(ref _closingApp);
            }
        );

    /// <summary>Every binding of the screen before: after a launch or a quit, none names a control that still exists.</summary>
    private void Forget()
    {
        _opened = false;
        _points.Clear();
        _pointerPosition = null;
        _chosenWindow = null;
        _openWindows.Reset();
        _bindings.Clear();
        _bindingOrder.Clear();
        _ids.Clear();
    }

    /// <summary>The node id for an identity: the one it had before, else a new one, never handed out before since the app launched.</summary>
    private string IdFor(string? identity)
    {
        string? id = null;
        if (identity is not null)
        {
            _ids.TryGetValue(identity, out id);
        }

        if (id is null)
        {
            id = "n" + (++_sequence).ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (identity is not null)
            {
                _ids[identity] = id;
            }
        }

        return id;
    }
}
