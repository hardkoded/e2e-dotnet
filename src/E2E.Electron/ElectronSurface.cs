// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Desktop;
using E2E.Engine;
using E2E.Internal;
using E2E.Reports;

namespace E2E.Electron;

/// <summary>A download the app finished: the file the app saved itself, which the test reads. The result of <see cref="ElectronContextMembers.WaitForDownloadAsync"/>.</summary>
/// <param name="Path">The app's own file, as an absolute path: the same as <paramref name="AbsolutePath"/>.</param>
/// <param name="AbsolutePath">Where the file is on this machine.</param>
/// <param name="SuggestedFilename">The name the server or the link gave the download.</param>
public sealed record ElectronDownload(string Path, string AbsolutePath, string SuggestedFilename);

/// <summary>A download <c>context.waitForDownload</c> saw finish. Upstream's <c>FinishedDownload</c>.</summary>
/// <param name="Path">Where the app saved it, in the attempt's user-data directory unless the app chose another place.</param>
/// <param name="SuggestedFilename">The name the server or the link gave the download.</param>
public sealed record FinishedDownload(string Path, string SuggestedFilename);

/// <summary>
/// The Electron surface: one app per attempt, launched by <c>app.open()</c> with an empty user-data directory of the attempt's own, its
/// windows read by the in-page reader the web engines share, and driven over the DevTools protocol with trusted input events. Everything here goes
/// through the engine contract and the DevTools protocol itself: the engine starts the binary and speaks the protocol with no library
/// between. The state has three lifetimes, each in a type of its own: the worker's (options, executable), the attempt's (its user-data
/// directory and artifacts), and the running app's (<see cref="AppProcess"/> and <see cref="Windows"/>). Port of upstream's
/// <c>surface.ts</c> (<c>ElectronSurface</c>).
/// </summary>
internal sealed partial class ElectronSurface
{
    /// <summary>How long a read waits for a crashed window to load again.</summary>
    private static readonly TimeSpan s_crashReloadWait = TimeSpan.FromSeconds(2);

    /// <summary>How often a read with no open window looks for one. Upstream's <c>WINDOW_POLL_MS</c>.</summary>
    private static readonly TimeSpan s_windowPoll = TimeSpan.FromMilliseconds(50);

    /// <summary>How long the read that hands the trace an action's screen may take.</summary>
    private static readonly TimeSpan s_traceRead = TimeSpan.FromSeconds(1);

    /// <summary>How long a window gets to say its document's title.</summary>
    private static readonly TimeSpan s_title = TimeSpan.FromSeconds(1);

    private static readonly LaunchExtra s_noExtra = new([], new Dictionary<string, string>());

    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web);

    private readonly ResolvedElectronOptions _options;
    private readonly DevTools _devtools;
    private readonly Windows _windows;
    private readonly DialogRouter _dialogs;

    /// <summary>Input that waits for a move or wheel event to reach the page on a frame. A click sends its press and release alongside the move. Upstream's <c>FRAME_INPUT</c>.</summary>
    private static readonly HashSet<string> FrameInput =
    [
        "mouse.move",
        "mouse.wheel",
        "hover",
        "longPress",
        "dragTo",
        "swipe",
        "swipeTo",
    ];

    /// <summary>Touch input that waits for frames (<c>checkStable</c> or <c>nextFrame</c> after lifting). Upstream's <c>TOUCH_FRAME_INPUT</c>.</summary>
    private static readonly HashSet<string> TouchFrameInput =
    [
        "tap",
        "doubleTap",
        "multiTap",
        "check",
        "uncheck",
        "setInputFiles",
        "setInputFilePayloads",
    ];

    /// <summary>Input whose keys go to whatever the page has the keyboard for. Upstream's <c>KEYBOARD_INPUT</c>.</summary>
    private static readonly HashSet<string> KeyboardInput =
    [
        "fill",
        "clear",
        "press",
        "keyboard.type",
        "keyboard.press",
        "keyboard.insertText",
        "keyboard.down",
        "keyboard.up",
    ];

    private readonly AppProcess _app;
    private string _projectRoot = Directory.GetCurrentDirectory();
    private EngineAppInfo _appInfo = new();
    private IReadOnlyDictionary<string, string?> _runEnv = new Dictionary<string, string?>();
    private string? _executable;
    private string? _installed;
    private EngineAttemptContext? _attempt;
    private string? _userDataDir;

    // Set when the attempt starts to end, ahead of the quit it waits for: a call queued behind that quit finds the handle closed, as upstream's `disposed`.
    private volatile bool _ending;

    /// <summary>Where the attempt's download copies are written, kept until the attempt ends.</summary>
    private string? _scratchDir;

    /// <summary>Downloads copied into the scratch directory, which names each copy.</summary>
    private int _downloads;
    private Recorder? _recorder;

    /// <summary>Recordings started this attempt, for their file names.</summary>
    private int _recordings;

    /// <summary>.NET-only: the clock an observation's budget reads, so a test can drive it (upstream's tests fake <c>Date</c>).</summary>
    internal TimeProvider Clock { get; init; } = TimeProvider.System;

    /// <summary>Creates the surface of one engine.</summary>
    public ElectronSurface(ResolvedElectronOptions options)
    {
        _options = options;
        _devtools = new DevTools();
        _windows = new Windows();
        _dialogs = new DialogRouter(error => _attempt?.OnEvent?.Invoke(new EngineEvent.Failure(error)));
        _app = new AppProcess(options, _windows, _dialogs);
        _windows.OnShown = window => _recorder?.Follow(window?.Page);
    }

    /// <summary>
    /// Creates a surface over an app, its windows and its dialogs that a test launched itself. .NET-only: upstream's integration tests
    /// <c>Object.assign</c> their own <c>app</c>, <c>windowList</c> and <c>dialogs</c> over the surface's private fields.
    /// </summary>
    internal ElectronSurface(
        ResolvedElectronOptions options,
        AppProcess app,
        Windows windows,
        DialogRouter dialogs,
        DevTools? devtools = null
    )
    {
        _options = options;
        _devtools = devtools ?? new DevTools();
        _app = app;
        _windows = windows;
        _dialogs = dialogs;
        _windows.OnShown = window => _recorder?.Follow(window?.Page);
    }

    /// <summary>The attempt the surface runs, which a test over a launched app sets. .NET-only: upstream's integration tests assign the private field.</summary>
    internal EngineAttemptContext? AttemptForTest
    {
        set => _attempt = value;
    }

    /// <summary>
    /// .NET-only: puts the surface mid-attempt, as a test of <c>app.restart()</c> and <c>context.storage.clear()</c> needs it. Upstream's tests
    /// <c>Object.assign</c> <c>userDataDir</c>, <c>attempt</c>, <c>executable</c> and <c>recorder</c> over the surface's private fields.
    /// </summary>
    internal void MidAttemptForTest(string userDataDir, EngineAttemptContext attempt, string executable)
    {
        _userDataDir = userDataDir;
        _attempt = attempt;
        _executable = executable;
        _recorder = null;
    }

    /// <summary>The project root, which a test's relative paths resolve against. Upstream's <c>root</c>.</summary>
    public string Root => _projectRoot;

    /// <summary>Whether the renderer of the screen's window crashed: a wait on the window ends with that, where a closing window is waited through. Upstream's <c>screenCrashed</c>.</summary>
    public bool ScreenCrashed(string? screen) =>
        _windows.Resolve(screen) is CallWindow.Found found && _windows.IsCrashed(found.Window);

    /// <summary>Whether the app is running: a wait on its window goes on through a window closing or loading, and ends when the app is gone. Upstream's <c>appRunning</c>.</summary>
    public bool AppRunning => _app.Running;

    // --- run and worker lifecycle ---

    /// <summary>Downloads the Electron binary when the project has none. Upstream's <c>prepare</c>.</summary>
    public async Task<EnginePrepareResult?> PrepareAsync(EnginePrepareInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        await ElectronExecutable
            .EnsureElectronBinaryAsync(
                info.ProjectRoot ?? Directory.GetCurrentDirectory(),
                _options.ExecutablePath,
                info.Env,
                info.Log,
                info.Signal
            )
            .ConfigureAwait(false);
        return null;
    }

    /// <summary>The checks <c>e2e doctor</c> runs for an Electron target. Upstream's <c>doctor</c>.</summary>
    public Task<IReadOnlyList<EngineDoctorCheck>> DoctorAsync(EngineDoctorInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        var executable = ElectronExecutable.DescribeExecutable(info.ProjectRoot, _options.ExecutablePath, info.Env);
        var checks = new List<EngineDoctorCheck>
        {
            new("electron", DoctorStatus(executable.Status), executable.Message),
        };
        var problem = info.App.AppPath is null
            ? null
            : ElectronExecutable.AppPathProblem(info.ProjectRoot, info.App.AppPath);
        if (problem is not null)
        {
            checks.Add(new EngineDoctorCheck("electron-app", EngineDoctorStatus.Fail, problem));
        }

        if (ElectronOptionsResolver.CwdProblem("electron({ cwd })", info.ProjectRoot, _options.Cwd) is { } cwd)
        {
            checks.Add(new EngineDoctorCheck("electron-cwd", EngineDoctorStatus.Fail, cwd));
        }

        return Task.FromResult<IReadOnlyList<EngineDoctorCheck>>(checks);
    }

    /// <summary>Records the run's facts and checks the target once. Upstream's <c>init</c>.</summary>
    public Task InitAsync(EngineInitInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        _projectRoot = info.ProjectRoot ?? Directory.GetCurrentDirectory();
        _appInfo = info.App ?? new EngineAppInfo();
        _runEnv = info.Env;
        _executable = ElectronExecutable.ResolveExecutable(_projectRoot, _options.ExecutablePath, info.Env);
        _installed = ElectronExecutable.InstalledVersion(_projectRoot, _options.ExecutablePath, info.Env);
        // Checked once here, so a wrong path is one error rather than every test's launch failing.
        var problem = _appInfo.AppPath is null
            ? null
            : ElectronExecutable.AppPathProblem(_projectRoot, _appInfo.AppPath);
        if (problem is not null)
        {
            throw new ConfigurationException("INVALID_CONFIG", problem);
        }

        ElectronOptionsResolver.CheckLaunchArguments(_appInfo.LaunchArguments);
        ElectronOptionsResolver.CheckCwd("electron({ cwd })", _projectRoot, _options.Cwd, false);
        return Task.CompletedTask;
    }

    /// <summary>What a worker resolved once, for every handle it opens: the project, the app, the binary. Upstream's <c>startWorker</c> reads the same facts once and hands them to each <c>ElectronSurface</c>.</summary>
    internal sealed record WorkerFacts(
        string ProjectRoot,
        EngineAppInfo App,
        IReadOnlyDictionary<string, string?> Env,
        string? Executable,
        string? Installed
    );

    /// <summary>The facts <see cref="InitAsync"/> resolved. Upstream's <c>startWorker</c> keeps them in its closure.</summary>
    internal WorkerFacts Worker() => new(_projectRoot, _appInfo, _runEnv, _executable, _installed);

    /// <summary>Takes the facts a worker resolved, as upstream's surface takes <c>projectRoot</c>, <c>app</c>, <c>executable</c>, <c>env</c> and <c>installed</c> from its options.</summary>
    internal void Adopt(WorkerFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        _projectRoot = facts.ProjectRoot;
        _appInfo = facts.App;
        _runEnv = facts.Env;
        _executable = facts.Executable;
        _installed = facts.Installed;
    }

    /// <summary>Facts about what the handle runs on: the versions of its last launch, else the installed binary's. Upstream's <c>info()</c>.</summary>
    internal IReadOnlyDictionary<string, string> Info() =>
        _app.Versions
        ?? (
            _installed is null
                ? new Dictionary<string, string>()
                : new Dictionary<string, string> { ["electron"] = _installed }
        );

    /// <summary>Starts an attempt: its own user-data directory, where the app's data lives. Upstream's <c>startAttempt</c>.</summary>
    public Task StartAttemptAsync(EngineAttemptContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        try
        {
            // Electron takes no launch settings: any override is refused before the attempt starts (upstream's `rejectUnknownOptions('electron launch', overrides, [])`).
            Internal.Options.RejectUnknownOptions("electron launch", context.Overrides);
        }
        catch (TestException refused)
        {
            return Task.FromException(refused);
        }

        _dialogs.Reset();
        _attempt = context;
        _recordings = 0;
        // The app's data lives here for the whole attempt: `app.restart()` keeps it, `context.storage.clear()` empties it.
        // A relative TMPDIR gives a relative directory, and an unpackaged app then opens no window.
        _userDataDir = Path.GetFullPath(Directory.CreateTempSubdirectory("e2e-electron-").FullName);
        _ending = false;
        return Task.CompletedTask;
    }

    /// <summary>Ends an attempt: the app is quit, its data removed. Upstream's <c>endAttempt</c>.</summary>
    public async Task EndAttemptAsync(EngineCleanupContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _ending = true;
        var uncollected = _recorder;
        _recorder = null;
        if (uncollected is not null)
        {
            try
            {
                await uncollected.AbandonAsync().ConfigureAwait(false);
            }
#pragma warning disable CA1031 // A recording nobody collects is thrown away: its failure never fails the attempt's end.
            catch (Exception cause) when (cause is not OperationCanceledException)
#pragma warning restore CA1031
            {
                Ignored(cause);
            }
        }

        ExceptionDispatchInfo? failure = null;
        try
        {
            await _app.SerializedAsync(async () =>
                {
                    await _app.QuitAsync(context.Timeout, AppProcess.DiscardCloseTime).ConfigureAwait(false);
                    return true;
                })
                .ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Held back until every directory is removed: the first failure is the one reported.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            failure = ExceptionDispatchInfo.Capture(cause);
        }

        var userDataDir = _userDataDir;
        _userDataDir = null;
        _attempt = null;
        // Its handlers go with the attempt.
        _dialogs.Reset();
        var scratch = _scratchDir;
        _scratchDir = null;
        _downloads = 0;
        // Each directory is removed even when an earlier step failed; the first failure is the one reported.
        foreach (var directory in new[] { userDataDir, scratch })
        {
            if (directory is null)
            {
                continue;
            }

            try
            {
                await RemoveDirectoryAsync(directory).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // As above.
            catch (Exception cause)
#pragma warning restore CA1031
            {
                failure ??= ExceptionDispatchInfo.Capture(cause);
            }
        }

        failure?.Throw();
    }

    /// <summary>Waits for the dialog handlers running now, within the call's budget: what they fail with goes out as <c>error</c> events. Upstream's <c>settleAttempt</c>.</summary>
    public async Task SettleAttemptAsync(EngineCleanupContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        await Budgets.AnswerWithinAsync(Answered(_dialogs.SettledAsync()), context.Timeout).ConfigureAwait(false);
    }

    /// <summary>Ends the attempt that is still open, if any. Upstream's <c>dispose</c>.</summary>
    public Task DisposeAsync(EngineDisposeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return EndAttemptAsync(new EngineCleanupContext(context.Signal, context.CleanupTimeout));
    }

    // --- the app ---

    /// <summary><c>app.open()</c> and <c>app.restart()</c>: quits the app if it runs and launches it again on the attempt's app data. Upstream's <c>restart</c>.</summary>
    public async Task RestartAsync(OperationContext operation)
    {
        // Started now: the quit, and a launch or quit ahead in the queue, spend the operation's time too.
        using var budget = new Budget(operation, "app.open");
        await _app.SerializedAsync(async () =>
            {
                // A call cancelled, or out of time, while it waited for its turn does nothing to the app.
                budget.Check();
                await _app.QuitAsync(operation.Timeout ?? Time.Unbounded, AppProcess.RestartCloseTime)
                    .ConfigureAwait(false);
                await LaunchAsync(operation, budget, s_noExtra).ConfigureAwait(false);
                return true;
            })
            .ConfigureAwait(false);
    }

    /// <summary>
    /// <c>app.open()</c>: launches the app, or keeps the one that runs once its own quit, if one is under way, has ended or been cancelled
    /// by the app. With <see cref="AppOpenOptions.Restart"/> it quits a running app and launches it again. The arguments, variables, and directory
    /// of <see cref="ElectronAppOpenOptions"/> apply to this launch only, so a running app refuses them without <c>Restart</c>. Upstream's <c>openApp</c>.
    /// </summary>
    public async Task OpenAppAsync(object? options, OperationContext operation)
    {
        var (restart, extra) = ElectronOptionsResolver.CheckLaunchOptions(options, _projectRoot);
        using var budget = new Budget(operation, "app.open");
        await _app.SerializedAsync(async () =>
            {
                budget.Check();
                if (!restart)
                {
                    await budget.RunAsync(() => _app.WaitForPendingExitAsync(budget)).ConfigureAwait(false);
                }

                if (_app.Running && !restart)
                {
                    if (extra is not null)
                    {
                        throw new TestException(
                            "INVALID_ARGUMENT",
                            "the app is already running; pass { restart: true } or call app.close() first"
                        );
                    }

                    return true;
                }

                if (restart)
                {
                    await _app.QuitAsync(operation.Timeout ?? Time.Unbounded, AppProcess.RestartCloseTime)
                        .ConfigureAwait(false);
                }

                await LaunchAsync(operation, budget, extra ?? s_noExtra).ConfigureAwait(false);
                return true;
            })
            .ConfigureAwait(false);
    }

    /// <summary><c>app.close()</c>: quits the app and preserves its data for the next launch. Upstream's <c>closeApp</c>.</summary>
    public async Task CloseAppAsync(OperationContext operation)
    {
        using var budget = new Budget(operation, "app.close");
        await _app.SerializedAsync(async () =>
            {
                budget.Check();
                await _app.QuitAsync(operation.Timeout ?? Time.Unbounded, AppProcess.RestartCloseTime)
                    .ConfigureAwait(false);
                return true;
            })
            .ConfigureAwait(false);
    }

    /// <summary><c>context.storage.clear()</c>: quits the app and empties its data, leaving it closed for the next <c>app.open()</c>. Upstream's <c>reset</c>.</summary>
    public async Task ResetAsync(OperationContext operation)
    {
        using var budget = new Budget(operation, "context.storage.clear");
        await _app.SerializedAsync(async () =>
            {
                budget.Check();
                await _app.QuitAsync(operation.Timeout ?? Time.Unbounded, AppProcess.DiscardCloseTime)
                    .ConfigureAwait(false);
                // A quit that took the rest of the time leaves the app's data as it was.
                budget.Check();
                // A disposed handle already deleted it: emptying it again would bring it back.
                var userDataDir = CheckOpen();
                await RemoveDirectoryAsync(userDataDir).ConfigureAwait(false);
                // As private as the temporary directory was made: the app's data is no other local user's to list.
                Directory.CreateDirectory(userDataDir);
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(
                        userDataDir,
                        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                    );
                }

                return true;
            })
            .ConfigureAwait(false);
    }

    /// <summary><c>app.userDataDir</c>: the attempt's own directory, there before the app is launched so a test can put data in it. Upstream's <c>dataDirectory</c>.</summary>
    public string DataDirectory() =>
        _userDataDir
        ?? throw ElectronErrors.InvalidState("app.userDataDir is read inside a test: no attempt is running");

    // --- reading ---

    /// <summary>
    /// Reads the window an operation goes to: the one <paramref name="screen"/> names, else the shown one. A window can close between being picked and
    /// being read, before its close event arrives: it is discarded and, for the shown window, the one shown in its place is read; a named window
    /// is never swapped for another, so its closing fails the read. A window whose renderer crashed answers nothing: the read waits, until
    /// <paramref name="deadline"/>, for the app to load it again, then says it crashed. Null when no window is open. Upstream's <c>readTarget</c>
    /// (<c>inTarget</c> runs its read).
    /// </summary>
    private async Task<WindowRead?> ReadTargetAsync(
        string? screen,
        Deadline deadline,
        StrongBox<AppWindow?>? named = null
    ) =>
        await InTargetAsync(
                screen,
                deadline,
                window => Locate.ReadWindowAsync(_devtools, window, ReadMode.Tree, ReadContext()),
                named
            )
            .ConfigureAwait(false);

    /// <summary>Runs one read of the window an operation goes to, as <see cref="ReadTargetAsync"/> describes. Upstream's <c>inTarget</c>. Internal, not private, as upstream's tests reach it as <c>surface['inTarget']</c>.</summary>
    internal async Task<T?> InTargetAsync<T>(
        string? screen,
        Deadline deadline,
        Func<AppWindow, Task<T>> readWindow,
        StrongBox<AppWindow?>? named = null,
        CancellationToken signal = default
    )
        where T : class
    {
        named ??= new StrongBox<AppWindow?>();
        while (true)
        {
            var where = _windows.Resolve(screen);
            if (where is CallWindow.None)
            {
                var now = DateTimeOffset.UtcNow;
                if (deadline.Expired(now))
                {
                    return null;
                }

                if (!_app.Running)
                {
                    throw _app.NotRunning();
                }

                // The app is between windows, as when it swaps its only one: the next one is waited for.
                named.Value = null;
                await Task.Delay(Min(s_windowPoll, deadline.Remaining(now)), signal).ConfigureAwait(false);
                continue;
            }

            if (where is CallWindow.Closed closed)
            {
                throw Windows.ClosedScreen(closed.Screen);
            }

            var window = ((CallWindow.Found)where).Window;
            if (window.Page.TouchEmulationError is { } touchFailure)
            {
                throw touchFailure;
            }

            // The first window closed and another became first while this read ran: not the window the read began on.
            if (named.Value is not null && window != named.Value)
            {
                throw new TestException("ACTION_FAILED", "the window closed while it was read");
            }

            if (screen is not null)
            {
                named.Value = window;
            }

            if (_windows.IsCrashed(window))
            {
                var page = window.Page;
                await WaitLoadedOrClosedAsync(page, deadline.Remaining(DateTimeOffset.UtcNow)).ConfigureAwait(false);
                // A crashed window that closed leaves the one shown in its place to read.
                if (page.IsClosed())
                {
                    continue;
                }

                if (_windows.IsCrashed(window))
                {
                    throw Crashed();
                }
            }

            // A read the renderer's crash leaves pending would never settle: the crash ends it, and the next pass waits.
            var crash = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var stopWaiting = window.Page.On(PageEvent.Crash, () => crash.TrySetResult(true));
            var read = readWindow(window);
            try
            {
                if (await Task.WhenAny(read, crash.Task).ConfigureAwait(false) == read)
                {
                    return await read.ConfigureAwait(false);
                }

                Absorb(read);
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                if (!ClosedUnder(window, cause))
                {
                    throw;
                }
            }
        }
    }

    /// <summary>
    /// Reads the window the operation goes to, again after a navigation replaced the document being read, while the call has time
    /// to. Upstream's <c>readThroughNavigation</c>.
    /// </summary>
    private async Task<WindowRead?> ReadThroughNavigationAsync(string? screen, Budget budget)
    {
        while (true)
        {
            try
            {
                return await ReadTargetAsync(screen, Never()).ConfigureAwait(false);
            }
            catch (Exception cause) when (cause is not OperationCanceledException)
            {
                var navigated =
                    cause is E2EException
                        ? cause is EngineException { Code: EngineErrorCodes.NodeStale }
                        : ElectronErrors.TornDown(cause);
                if (!navigated || !budget.Live() || budget.Waits.Expired(budget.Clock.GetUtcNow()))
                {
                    throw;
                }
            }
        }
    }

    /// <summary>
    /// Whether work on a window failed because the window closed, which can happen before its close event arrives. It is forgotten here,
    /// so the caller goes on with the window shown in its place. Upstream's <c>closedUnder</c>.
    /// </summary>
    private bool ClosedUnder(AppWindow window, Exception cause)
    {
        if (!window.Page.IsClosed() && !ElectronErrors.ClosedWindow(cause))
        {
            return false;
        }

        _windows.Discard(window.Page);
        return true;
    }

    /// <summary>Reads the window the operation goes to as the agent's observation. Upstream's <c>observe</c>.</summary>
    public async Task<EngineSnapshot> ObserveAsync(OperationContext operation, ObserveOptions? options)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return await Budgets
            .WithBudgetAsync(
                operation,
                "observe",
                async budget =>
                {
                    // An observation (the agent's, failure evidence) never waits on a crashed window.
                    var raw = await ReadThroughNavigationAsync(operation.Screen, budget).ConfigureAwait(false);
                    if (raw is null)
                    {
                        return new EngineSnapshot(
                            new SemanticNode(new NodeRef(Windows.RootId, ""), "document"),
                            new ViewportSize { Width = 0, Height = 0 }
                        );
                    }

                    var snapshot = Locate.SnapshotOf(raw, ReadContext());
                    return options?.Pixels == true
                        ? await Capture
                            .WithPixelsAsync(raw, snapshot, options.FullPage, options.Scale ?? ScreenshotScale.Css)
                            .ConfigureAwait(false)
                        : snapshot;
                },
                Clock
            )
            .ConfigureAwait(false);
    }

    /// <summary>Finds the nodes a locator expression matches in the window the operation goes to. Upstream's <c>locate</c>.</summary>
    public async Task<IReadOnlyList<SemanticNode>> LocateAsync(LocatorExpression expression, OperationContext operation)
    {
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(operation);
        // An app that is not running has nothing to find, ever: say so rather than let the locator wait out its timeout.
        if (!_app.Running)
        {
            throw _app.NotRunning();
        }

        return await Budgets
            .WithBudgetAsync<IReadOnlyList<SemanticNode>>(operation, "locate", async budget =>
            {
                // A crashed window is waited on briefly, for a reload already under way; every read waiting the whole timeout
                // would make each step of a test whose app crashed take it.
                var sink = _attempt?.Screen;
                var wait = Min(s_crashReloadWait, budget.Waits.Remaining(DateTimeOffset.UtcNow));
                var located = await InTargetAsync(
                        operation.Screen,
                        In(wait),
                        window => Locate.LocateInAsync(_devtools, window, expression, ReadContext(), sink is not null),
                        signal: operation.Signal
                    )
                    .ConfigureAwait(false)
                    ?? throw ElectronErrors.InvalidState("the app has no open window");

                if (sink is not null && located.Screen is { } screen)
                {
                    try
                    {
                        sink(Locate.SnapshotOf(screen, ReadContext()));
                    }
#pragma warning disable CA1031 // The trace is evidence; a sink that throws never fails the step.
                    catch (Exception cause) when (cause is not OperationCanceledException)
#pragma warning restore CA1031
                    {
                        Ignored(cause);
                    }
                }

                _windows.RememberLocator([.. located.Nodes.Select(node => node.Ref)], expression);
                return located.Nodes;
            })
            .ConfigureAwait(false);
    }

    // --- acting ---

    /// <summary>Performs a locator action on a node. Upstream's <c>perform</c>.</summary>
    public async Task PerformAsync(NodeRef nodeRef, LocatorAction action, OperationContext operation)
    {
        ArgumentNullException.ThrowIfNull(nodeRef);
        ArgumentNullException.ThrowIfNull(action);
        if (nodeRef.Id == Windows.RootId)
        {
            var shown = RequireWindow(operation);
            if (action is LocatorAction.ScrollIntoView)
            {
                return;
            }

            if (action is not LocatorAction.Swipe swipe)
            {
                throw ElectronErrors.NotActionable(
                    $"the window takes swipe and scrollIntoView only, not {EngineActionKinds.Of(action)}; act on a node"
                );
            }

            await ActAsync(operation, "swipe", shown, budget =>
                    Actions.SwipeWindowAsync(BuildActionContext(operation), shown, swipe, budget)
                )
                .ConfigureAwait(false);
            return;
        }
        var (window, node) = _windows.Bind(nodeRef, operation.Screen);
        await ActAsync(operation, EngineActionKinds.Of(action), window, async budget =>
            {
                // Bound again once its turn has come: the gesture before it may have loaded another document.
                _windows.Bind(nodeRef, operation.Screen);
                var located = _windows.LocatorOf(nodeRef) is { } expression
                    ? new ActionLocated(nodeRef, expression, async part =>
                        [
                            .. (
                                await Locate
                                    .LocateInAsync(_devtools, window, part, ReadContext(), false)
                                    .ConfigureAwait(false)
                            ).Nodes.Select(each => each.Ref),
                        ]
                    )
                    : null;
                await Actions
                    .PerformOnNodeAsync(
                        BuildActionContext(operation) with
                        {
                            Located = located,
                        },
                        window,
                        await _devtools.BackendNodeOfAsync(window.Page, node).ConfigureAwait(false),
                        action,
                        budget
                    )
                    .ConfigureAwait(false);
            })
            .ConfigureAwait(false);
    }

    /// <summary>Performs a pointer action at a viewport point. Upstream's <c>performAt</c>.</summary>
    public async Task PerformAtAsync(Point point, PointerAction action, OperationContext operation)
    {
        ArgumentNullException.ThrowIfNull(action);
        var window = RequireWindow(operation);
        await ActAsync(operation, EngineActionKinds.Of(action), window, budget =>
                Actions.PerformAtPointAsync(BuildActionContext(operation), window, point, action, budget)
            )
            .ConfigureAwait(false);
    }

    /// <summary>Types text into the focused field. Upstream's <c>typeText</c>.</summary>
    public async Task TypeTextAsync(string text, bool replace, OperationContext operation)
    {
        var window = RequireWindow(operation);
        await ActAsync(operation, "keyboard.type", window, budget =>
                Actions.TypeTextAsync(BuildActionContext(operation), window, text, replace, budget)
            )
            .ConfigureAwait(false);
    }

    /// <summary>Presses a key. Upstream's <c>pressKey</c>.</summary>
    public async Task PressKeyAsync(string key, OperationContext operation)
    {
        var window = RequireWindow(operation);
        await ActAsync(operation, "keyboard.press", window, budget => Actions.PressKeyAsync(window, key, budget))
            .ConfigureAwait(false);
    }

    /// <summary>The desktop engine's native driver, with the permission it needs to read and drive another app. Upstream's <c>nativeDriver</c>.</summary>
    private static IDesktopDriver NativeDriver(string what)
    {
        var driver = DesktopDriverCalls.Load(what);
        DesktopDriverCalls.RequireAccessibility(driver, what);
        return driver;
    }

    /// <summary>
    /// <c>screen.keyboard.press(key, { native: true })</c>: the key goes through the operating system to the active window's OS
    /// window, as a keyboard's would, so the app's menu takes its accelerators and <c>before-input-event</c> sees it. macOS only;
    /// the window must be shown and be the app's key window. Upstream's <c>pressNativeKey</c>.
    /// </summary>
    public async Task PressNativeKeyAsync(string key, OperationContext operation)
    {
        ArgumentNullException.ThrowIfNull(key);
        var window = RequireWindow(operation, crashedOk: true);
        // Refused before it waits its turn; the modifiers held when the turn comes are added then.
        _ = NativeKeys.NativeCombo(key);
        var driver = NativeDriver("a native key press");
        await ActAsync(
                operation,
                "keyboard.press",
                window,
                async budget =>
                {
                    var combo = NativeKeys.NativeCombo(key, window.Page.Keyboard.Modifiers());
                    var windowId = await _app.OsWindowIdAsync(window.Page).ConfigureAwait(false);
                    if (windowId is null)
                    {
                        throw ElectronErrors.NotActionable(
                            "a native key goes to an OS window, and the active window is a view inside one: activate the window that holds it"
                        );
                    }

                    var pid = _app.Pid();
                    await DesktopDriverCalls
                        .DriverCallAsync(driver, budget, true, call => driver.PressAsync(
                                new PressRequest
                                {
                                    Pid = pid,
                                    WindowId = windowId,
                                    Combo = combo,
                                    Physical = false,
                                    InputId = call.InputId,
                                    TimeoutMs = call.TimeoutMs,
                                }
                            ))
                        .ConfigureAwait(false);
                    // The key went down and up through the OS: a hold of it by `keyboard.down` ended, as a page press ends it.
                    if (KeyGrammar.ParseKey(key) is { } pressed)
                    {
                        window.Page.Keyboard.Forget(pressed.Name ?? pressed.Character!);
                    }
                },
                native: true
            )
            .ConfigureAwait(false);
    }

    // --- the app's menu bar ---

    /// <summary><c>app.menu.items()</c>: the app's menu bar, read through macOS accessibility with the menus closed. Upstream's <c>menuItems</c>.</summary>
    public async Task<IReadOnlyList<ElectronMenuItem>> MenuItemsAsync(OperationContext operation)
    {
        var driver = NativeDriver("app.menu");
        var pid = _app.Pid();
        return await Budgets
            .WithBudgetAsync(operation, "menu.items", async budget =>
            {
                var raw = await DesktopDriverCalls
                    .DriverCallAsync(driver, budget, false, call => driver.MenuBarAsync(pid, call.TimeoutMs))
                    .ConfigureAwait(false);
                return Menu.MenuItems(raw);
            })
            .ConfigureAwait(false);
    }

    /// <summary>
    /// <c>app.menu.click(path)</c>: waits for the item the path names to be there and enabled, then presses it as choosing it
    /// from the open menu does, with the menus closed and the app where it is (<see cref="Menu.PressMenuPathAsync"/>). Upstream's
    /// <c>clickMenu</c>.
    /// </summary>
    public async Task ClickMenuAsync(IReadOnlyList<TextMatch> path, OperationContext operation)
    {
        ArgumentNullException.ThrowIfNull(path);
        var driver = NativeDriver("app.menu");
        var pid = _app.Pid();
        await Budgets
            .WithBudgetAsync(operation, "menu.click", budget => Menu.PressMenuPathAsync(driver, budget, pid, path))
            .ConfigureAwait(false);
        await TraceScreenAsync(operation.Screen).ConfigureAwait(false);
    }

    // --- the fixture's keyboard and mouse ---

    /// <summary>.NET-only: what a test answers for input instead of sending it to a window. Upstream's tests replace <c>surface.input</c>.</summary>
    internal Func<string, OperationContext, Func<AppWindow, Budget, Task>, Task>? InputHook { get; set; }

    /// <summary>
    /// <c>screen.keyboard.*</c> and <c>screen.mouse.*</c>: input to the window the operation goes to, the shown one for the fixture, wherever its
    /// focus and pointer are, taking its turn after the gestures before it as every action does. Upstream's <c>input</c>.
    /// </summary>
    public async Task InputAsync(string label, Func<AppWindow, Budget, Task> send, OperationContext operation)
    {
        ArgumentNullException.ThrowIfNull(send);
        if (InputHook is { } hook)
        {
            await hook(label, operation, send).ConfigureAwait(false);
            return;
        }

        var window = RequireWindow(operation);
        await ActAsync(operation, label, window, budget => send(window, budget)).ConfigureAwait(false);
    }

    // --- windows as tabs ---

    /// <summary>Shows the window at <paramref name="index"/>. Upstream's <c>switchTab</c>.</summary>
    public async Task SwitchTabAsync(int index, OperationContext operation)
    {
        var window = _windows.Show(index);
        await Budgets
            .WithBudgetAsync(operation, "switch window", _ => window.Page.BringToFrontAsync())
            .ConfigureAwait(false);
    }

    /// <summary>Closes the window at <paramref name="index"/>. Upstream's <c>closeTab</c>.</summary>
    public async Task CloseTabAsync(int index, OperationContext operation)
    {
        var window = _windows.Closable(index);
        await Budgets
            .WithBudgetAsync(operation, "close window", budget =>
                budget.SendAsync(() => _app.CloseWindowAsync(window.Page))
            )
            .ConfigureAwait(false);
    }

    // --- windows as screens ---

    /// <summary><c>screens.list</c>: the open windows in the order they opened, each with the id that names it in an operation. Upstream's <c>screens</c>.</summary>
    public async Task<IReadOnlyList<EngineScreen>> ScreensAsync(OperationContext operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var screens = await _windows.ScreensAsync(window => WindowTitleAsync(window, operation)).ConfigureAwait(false);
        if (operation.Screen is not null && !_app.Running)
        {
            throw _app.NotRunning();
        }

        return screens;
    }

    /// <summary>
    /// The open window of a screen's own member (<c>url</c>, <c>evaluate</c>, <c>activate</c>, <c>close</c>), by the screen its operation names. An
    /// app that is not running is <c>INVALID_STATE</c>; a window that has closed, or an app with none open, is <c>ACTION_FAILED</c>, as the screen's
    /// <c>title()</c> is. A window that refused to emulate a touchscreen fails, unless <paramref name="allowFailedTouch"/> lets a test close it.
    /// Upstream's <c>screenWindow</c>.
    /// </summary>
    public AppWindow ScreenWindow(string? screen, bool allowFailedTouch = false)
    {
        if (!_app.Running)
        {
            throw _app.NotRunning();
        }

        return _windows.Resolve(screen) switch
        {
            CallWindow.Found found => allowFailedTouch || found.Window.Page.TouchEmulationError is null
                ? found.Window
                : throw found.Window.Page.TouchEmulationError!,
            CallWindow.Closed closed => throw Windows.ClosedScreen(closed.Screen),
            _ => throw new TestException(
                "ACTION_FAILED",
                "the app has no open window; context.screens() lists the open ones"
            ),
        };
    }

    // --- what the fixture asks ---

    /// <summary>The app's open windows, in the order they were registered (see <see cref="Windows.Open"/>). Upstream's <c>openWindows</c>.</summary>
    public IReadOnlyList<AppWindow> OpenWindows() => _windows.Open();

    /// <summary>
    /// <see cref="ScreenWindow"/> for a wait: with the app running and no window open it is <c>INVALID_STATE</c>, which a poll goes on through.
    /// Upstream's <c>waitedScreenWindow</c>.
    /// </summary>
    public AppWindow WaitedScreenWindow(string? screen)
    {
        if (!_app.Running)
        {
            throw _app.NotRunning();
        }

        return _windows.Open().Count == 0
            ? throw ElectronErrors.InvalidState("the app has no open window")
            : ScreenWindow(screen);
    }

    /// <summary>
    /// One window read for <c>screens.url</c>, <c>screens.title</c>, and <c>screen.url()</c>: a read on a window that is loading or closing makes the
    /// error retryable, so a wait goes on through it. Upstream's <c>readWindow</c>.
    /// </summary>
    public async Task<string> ReadWindowAsync(
        string? screen,
        OperationContext operation,
        Func<AppWindow, OperationContext, Task<string>> read
    )
    {
        ArgumentNullException.ThrowIfNull(read);
        try
        {
            return await read(WaitedScreenWindow(screen), operation).ConfigureAwait(false);
        }
        catch (EngineException cause) when (PassingWindowError(cause, screen))
        {
            throw ElectronErrors.Stale("the window was loading or closing", cause);
        }
    }

    /// <summary><c>screens.url</c>: the current URL of the window <paramref name="screen"/> names, else the shown one. Upstream's <c>readWindow</c> read of <c>url</c>.</summary>
    public Task<string> ScreenUrlAsync(string? screen, OperationContext operation) =>
        ReadWindowAsync(screen, operation, (window, _) => Task.FromResult(window.Page.Url()));

    /// <summary><c>screens.title</c>: the current title of the window <paramref name="screen"/> names, else the shown one. Upstream's <c>readWindow</c> read of <c>title</c>.</summary>
    public Task<string> ScreenTitleAsync(string? screen, OperationContext operation) =>
        ReadWindowAsync(screen, operation, (window, op) => CurrentTitleAsync(window, op));

    private bool PassingWindowError(EngineException cause, string? screen) =>
        cause.Retryable || (cause.Code == EngineErrorCodes.InvalidState && AppRunning && !ScreenCrashed(screen));

    /// <summary>The shown window: the window a call that names none goes to. Upstream's <c>shownWindow</c>.</summary>
    public AppWindow ShownWindow()
    {
        if (!_app.Running)
        {
            throw _app.NotRunning();
        }

        return _windows.Require();
    }

    /// <summary>Whether the window is the active one. Upstream's <c>isActiveWindow</c>.</summary>
    public bool IsActiveWindow(AppWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        return _windows.IsShownPage(window.Page);
    }

    /// <summary><c>window.activate()</c>: reads and acts in the window from now on. Upstream's <c>activateWindow</c>.</summary>
    public async Task ActivateWindowAsync(AppWindow window, OperationContext operation)
    {
        ArgumentNullException.ThrowIfNull(window);
        await Budgets
            .WithBudgetAsync(operation, "activate window", async budget =>
            {
                // A call cancelled meanwhile (a waitForWindow whose trigger outlasted the step) shows no other window, one cancelled
                // while the window is raised included: the shown window changes last.
                budget.Check();
                try
                {
                    await window.Page.BringToFrontAsync().ConfigureAwait(false);
                }
#pragma warning disable CA1031 // Upstream ignores a window that cannot be raised.
                catch (Exception cause) when (cause is not OperationCanceledException)
#pragma warning restore CA1031
                {
                    Ignored(cause);
                }

                budget.Check();
                _windows.Activate(window);
            })
            .ConfigureAwait(false);
    }

    /// <summary><c>window.close()</c>: any window, the app's last one too. Upstream's <c>closeWindow</c>.</summary>
    public async Task CloseWindowAsync(AppWindow window, OperationContext operation)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (window.Page.IsClosed())
        {
            return;
        }

        await Budgets
            .WithBudgetAsync(operation, "close window", budget =>
                budget.SendAsync(() => _app.CloseWindowAsync(window.Page))
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// A screen's <c>evaluate()</c> as <paramref name="api"/>: runs test code in the window's page, with the app's own
    /// globals. <paramref name="function"/> is the source of a function expression; .NET has no functions that can be sent to a page as source
    /// (upstream's <c>functionSource</c>).
    /// </summary>
    public async Task<object?> EvaluateInWindowAsync(
        AppWindow window,
        string function,
        object? arg,
        OperationContext operation,
        string api = "screen.evaluate"
    )
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(function);
        if (window.Page.IsClosed())
        {
            throw new TestException("ACTION_FAILED", $"{api}: the window has closed");
        }

        Evaluate.CheckJsonArgument(arg, api);
        var navigations = window.Page.DocumentNavigations;
        // Its message is the test's, never read for a pattern.
        var run = RunTranslatingAsync(
            () => window.Page.EvaluateInPageAsync(function, arg),
            cause => new TestException("EVALUATE_FAILED", $"{api}: {cause.Message}", cause)
        );
        // A cancelled step never awaits it.
        Absorb(run);
        // Not input: a timeout is the function's, and nothing the engine sent may have committed.
        return await Budgets
            .WithBudgetAsync(operation, api, async budget =>
            {
                try
                {
                    return await run.ConfigureAwait(false);
                }
                catch (Exception cause) when (cause is not (E2EException or OperationCanceledException))
                {
                    if (
                        ElectronErrors.ClosedWindow(cause)
                        && await Actions.ClosedAloneAsync(window.Page, budget, navigations).ConfigureAwait(false)
                    )
                    {
                        throw new TestException("ACTION_FAILED", $"{api}: the window has closed", cause);
                    }

                    throw;
                }
            })
            .ConfigureAwait(false);
    }

    /// <summary><c>screen.reload()</c> as <paramref name="api"/>: the window's document loaded again. Upstream's <c>reloadWindow</c>.</summary>
    public async Task ReloadWindowAsync(AppWindow window, OperationContext operation, string api = "screen.reload")
    {
        ArgumentNullException.ThrowIfNull(window);
        if (window.Page.IsClosed())
        {
            throw new TestException("ACTION_FAILED", $"{api}: the window has closed");
        }

        var page = window.Page;
        await Budgets
            .WithBudgetAsync(operation, api, budget =>
                page.ReloadAsync(
                    budget,
                    operation.Signal,
                    page.IsGuest() ? () => _app.ReloadGuestAsync(page, () => budget.Check()) : null
                )
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// <c>window.title()</c>: the document's title, else the OS window's for a document with none, or one that does not answer as a
    /// crashed renderer's does not. Either is a title a listed screen shows. Upstream's <c>windowTitle</c>.
    /// </summary>
    public async Task<string> WindowTitleAsync(AppWindow window, OperationContext operation)
    {
        ArgumentNullException.ThrowIfNull(window);
        var started = DateTimeOffset.UtcNow;
        var document = _windows.IsCrashed(window)
            ? null
            : await Budgets
                .AnswerWithinAsync(window.Page.TitleAsync(), Min(s_title, operation.Timeout ?? Time.Unbounded))
                .ConfigureAwait(false);
        if (!string.IsNullOrEmpty(document))
        {
            return document;
        }

        // Within what the operation has left: the OS title has a bound of its own, which a short operation ends before.
        return await Budgets
            .AnswerWithinAsync(
                _app.WindowTitleAsync(window.Page),
                (operation.Timeout ?? Time.Unbounded) - (DateTimeOffset.UtcNow - started)
            )
            .ConfigureAwait(false)
            ?? "";
    }

    /// <summary>
    /// The title <c>expect(screen).toHaveTitle</c> polls: the document's, read within the operation so a read the deadline cuts off is a
    /// timeout and never another title, else the OS window's for a document with none. A window whose renderer crashed is waited on as
    /// <see cref="ReadTargetAsync"/> waits on it: briefly, for the app to load it again, and then said to have crashed. Upstream's <c>currentTitle</c>.
    /// </summary>
    public async Task<string> CurrentTitleAsync(AppWindow window, OperationContext operation)
    {
        ArgumentNullException.ThrowIfNull(window);
        var page = window.Page;

        async Task<string> ReadAsync()
        {
            var document = await page.TitleAsync().ConfigureAwait(false);
            // The OS title is read within the operation too: a main process that answers late has said nothing, not ''.
            return document != "" ? document : await _app.AnsweredWindowTitleAsync(page).ConfigureAwait(false);
        }

        return await Budgets
            .WithBudgetAsync(operation, "window title", async budget =>
            {
                while (true)
                {
                    if (_windows.IsCrashed(window))
                    {
                        await WaitLoadedOrClosedAsync(
                                page,
                                Min(s_crashReloadWait, budget.Waits.Remaining(DateTimeOffset.UtcNow))
                            )
                            .ConfigureAwait(false);
                        if (page.IsClosed())
                        {
                            throw ElectronErrors.InvalidState("the window closed");
                        }

                        if (_windows.IsCrashed(window))
                        {
                            throw Crashed();
                        }
                    }

                    // A read the renderer's crash leaves pending would never settle: the crash ends it, and the next pass waits.
                    var crash = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    using var stopWaiting = page.On(PageEvent.Crash, () => crash.TrySetResult(true));
                    var read = ReadAsync();
                    if (await Task.WhenAny(read, crash.Task).ConfigureAwait(false) == read)
                    {
                        return await read.ConfigureAwait(false);
                    }

                    // The crash ended the read: the next pass waits for the window, or reads it again.
                    Absorb(read);
                }
            })
            .ConfigureAwait(false);
    }

    /// <summary><c>context.onDialog()</c>: answers the app's dialogs from now on, until what it returns is called. Upstream's <c>onDialog</c>.</summary>
    public Action OnDialog(DialogHandler handler) => _dialogs.Add(handler);

    /// <summary>Runs a function in the app's main process. <paramref name="function"/> is the source of a function expression taking the <c>electron</c> module and <paramref name="arg"/>. Upstream's <c>evaluate</c>.</summary>
    public async Task<object?> EvaluateAsync(string function, object? arg, OperationContext operation)
    {
        ArgumentNullException.ThrowIfNull(function);
        // Started outside the bound, so a failure of the function's own is reported as it is.
        var run = _app.EvaluateAsync(function, arg);
        // A cancelled step never awaits it.
        Absorb(run);
        // Not input: a timeout is the function's, and nothing the engine sent may have committed.
        return await Budgets.WithBudgetAsync(operation, "app.evaluate", _ => run).ConfigureAwait(false);
    }

    // --- reads of one node ---

    /// <summary>Measures how much of a node is in the viewport. Upstream's <c>viewportIntersection</c>.</summary>
    public async Task<ViewportIntersection> ViewportIntersectionAsync(NodeRef nodeRef, OperationContext operation)
    {
        var (window, node) = _windows.Bind(nodeRef, operation.Screen);
        if (window.Page.TouchEmulationError is { } failure)
        {
            throw failure;
        }

        var chromiumMajor = ChromiumMajor();
        return await Budgets
            .WithBudgetAsync(operation, "measure viewport intersection", async _ =>
                await _devtools
                    .ViewportIntersectionAsync(
                        window.Page,
                        await _devtools.BackendNodeOfAsync(window.Page, node).ConfigureAwait(false),
                        chromiumMajor
                    )
                    .ConfigureAwait(false)
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// The major of the Chromium the launch reported, not of the page's user agent, which an app can set: null until one reports it.
    /// Upstream's <c>chromiumMajor</c>, whose <c>parseInt</c> reads the major off a full version such as <c>156.0.8078.159</c>.
    /// </summary>
    private int? ChromiumMajor() =>
        _app.Versions is { } versions
        && versions.TryGetValue("chromium", out var chromium)
        && int.TryParse(chromium.Split('.')[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var major)
            ? major
            : null;

    // --- history ---

    /// <summary><c>app.back()</c>: the shown window's previous history entry, when it has one. Upstream's <c>back</c>.</summary>
    public async Task BackAsync(OperationContext operation)
    {
        var window = RequireWindow(operation, crashedOk: true);
        await ActAsync(operation, "back", window, async budget =>
            {
                var page = window.Page;
                var session = page.Session;
                var (previousUrl, (document, withinDocument, inChildFrames)) = await PageTarget
                    .RetryWhileCommittingAsync(
                        async () =>
                        {
                            var history = await session.SendAsync("Page.getNavigationHistory").ConfigureAwait(false);
                            var currentIndex = history.GetProperty("currentIndex").GetInt32();
                            var entries = history.GetProperty("entries");
                            if (currentIndex < 1 || currentIndex - 1 >= entries.GetArrayLength())
                            {
                                throw ElectronErrors.NotActionable("the window has no page to go back to");
                            }

                            var entry = entries[currentIndex - 1];
                            var entryId = entry.GetProperty("id").GetInt32();
                            var snapshot = (page.Generation, page.SameDocumentNavigations, page.ChildFrameNavigations);
                            await budget
                                .SendAsync(() => session.SendAsync("Page.navigateToHistoryEntry", new { entryId }))
                                .ConfigureAwait(false);
                            return (entry.GetProperty("url").GetString(), snapshot);
                        },
                        budget.Waits,
                        operation.Signal,
                        () =>
                        {
                            if (budget.Sent)
                            {
                                budget.Withdraw();
                            }
                        },
                        budget.Clock
                    )
                    .ConfigureAwait(false);
                // The command answers as the navigation starts: the step ends once the window shows the entry, a document that
                // loaded or, for an entry of the same document (a fragment, pushState, at the same URL too), the navigation to it,
                // as web()'s back waits for load. An entry only a frame inside the page made moves no part of the page's own
                // document, and is at the URL the window shows: a frame's navigation ends the step only while the window shows
                // the entry's URL, so a frame of the page being left that navigates on its own does not end a back to another
                // URL. The history's current entry cannot tell: it names the pending entry as soon as the command answers. Out of
                // time, the window may already be on its way to the entry (a document that committed and is still loading): a
                // timeout, which the budget reports as a back that may have happened, so the next step checks the window first.
                await Time.PollConditionAsync(
                        new PollConditionOptions
                        {
                            Deadline = budget.Waits,
                            Clock = budget.Clock,
                            Token = operation.Signal,
                            Negated = false,
                            Evaluate = () =>
                            {
                                if (page.Generation != document)
                                {
                                    return Task.FromResult<bool?>(page.HasLoaded);
                                }

                                if (page.SameDocumentNavigations != withinDocument)
                                {
                                    return Task.FromResult<bool?>(true);
                                }

                                return Task.FromResult<bool?>(
                                    page.ChildFrameNavigations != inChildFrames && page.Url() == previousUrl
                                );
                            },
                            OnTimeout = _ => new EngineException(
                                EngineErrorCodes.OperationTimeout,
                                "the window did not show its previous page in time",
                                retryable: false
                            ),
                        }
                    )
                    .ConfigureAwait(false);
                if (page.Generation != document && page.LoadFailure() is { } failure)
                {
                    throw failure;
                }
            })
            .ConfigureAwait(false);
    }

    // --- downloads ---

    /// <summary>
    /// Runs <paramref name="trigger"/> and waits for the next download the app starts to finish, then hands the attempt the file (a
    /// <c>download</c> event), which it copies into its report. The trigger is test code: its error is reported as it is. Upstream's <c>waitForDownload</c>.
    /// </summary>
    public async Task<FinishedDownload> WaitForDownloadAsync(Func<Task> trigger, OperationContext operation)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        var attempt = _attempt ?? throw ElectronErrors.InvalidState("a download is waited for inside a test");
        var timeout = operation.Timeout ?? Time.Unbounded;
        var deadline = In(timeout);
        TestException Unanswered() =>
            new(
                "ACTION_FAILED",
                $"no download finished within {Milliseconds(timeout)}ms: the app's main process did not answer"
            );

        // Read in the main process, which a busy app keeps from answering: each read ends with the wait. Its timeout is an
        // operation timeout, which the poll takes for a read the deadline cut off when it started with under a tick left.
        EngineException ReadTimedOut() =>
            new(
                EngineErrorCodes.OperationTimeout,
                "context.waitForDownload: the app's main process did not answer",
                retryable: false
            );

        // A step cancelled while the app was asked ends then, as cancelled.
        Task<IReadOnlyList<AppDownload>> Downloads() =>
            Timing.RaceAbortAsync(
                () =>
                    Time.WithTimeout(
                        _app.DownloadsAsync(),
                        Max(TimeSpan.FromMilliseconds(1), deadline.Remaining(DateTimeOffset.UtcNow)),
                        ReadTimedOut
                    ),
                operation.Signal,
                "context.waitForDownload"
            );

        // Any other read that timed out had time to answer in: the main process did not.
        Exception Blocked(Exception cause) =>
            cause is EngineException { Code: EngineErrorCodes.OperationTimeout } ? Unanswered() : cause;

        int before;
        try
        {
            before = (await Downloads().ConfigureAwait(false)).Count;
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            throw Blocked(cause);
        }

        // A trigger never runs once the wait is out of time, or its step was cancelled while the app was asked.
        // Worded as RaceAbortAsync words the same cancel.
        if (operation.Signal.IsCancellationRequested)
        {
            throw new EngineException(
                EngineErrorCodes.Cancelled,
                "context.waitForDownload cancelled",
                retryable: false
            );
        }

        if (deadline.Expired(DateTimeOffset.UtcNow))
        {
            throw Unanswered();
        }

        var triggerTime = await RunTriggerAsync(trigger, deadline, "context.waitForDownload", operation)
            .ConfigureAwait(false);
        TestException TimedOut() =>
            new(
                "ACTION_FAILED",
                $"no download finished within {Milliseconds(timeout)}ms; the trigger resolved after {Milliseconds(triggerTime)}ms"
            );

        // The wait includes the trigger's own time, as the window wait's does.
        if (deadline.Expired(DateTimeOffset.UtcNow))
        {
            throw TimedOut();
        }

        AppDownload? finished = null;
        // The last read starts at the deadline with almost no time: the poll ends that one with the ordinary timeout.
        try
        {
            await Time.PollConditionAsync(
                    new PollConditionOptions
                    {
                        Deadline = deadline,
                        Clock = TimeProvider.System,
                        Token = operation.Signal,
                        Negated = false,
                        Evaluate = async () =>
                        {
                            var all = await Downloads().ConfigureAwait(false);
                            if (before >= all.Count || all[before].State == "progressing")
                            {
                                return false;
                            }

                            finished = all[before];
                            return true;
                        },
                        OnTimeout = _ => TimedOut(),
                    }
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not OperationCanceledException)
        {
            throw Blocked(cause);
        }

        var download = finished ?? throw ElectronErrors.InvalidState("the download was lost");
        if (download.State == "interrupted")
        {
            throw new TestException(
                "ACTION_FAILED",
                $"download failed: Electron interrupted the download of {download.Filename} before it finished"
            );
        }

        if (download.State != "completed")
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"the download of {download.Filename} was {download.State}",
                retryable: false
            );
        }

        // The app's own file, which the test reads and may move or delete as soon as this returns: the report reads a copy of its own in
        // the attempt's scratch directory, which goes with the attempt.
        string? copy = null;
        try
        {
            var copies = Path.Combine(Scratch(), "downloads");
            Directory.CreateDirectory(copies);
            _downloads++;
            copy = Path.Combine(copies, _downloads.ToString(CultureInfo.InvariantCulture));
            File.Copy(download.Path, copy, true);
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            // Gone before it was copied: the download finished, and only the report's copy is lost.
            copy = null;
            Ignored(cause);
        }

        // None is reported once the wait gave up: a late one would land in a later step.
        if (operation.Signal.IsCancellationRequested)
        {
            throw new EngineException(
                EngineErrorCodes.Cancelled,
                "context.waitForDownload cancelled",
                retryable: false
            );
        }

        if (deadline.Expired(DateTimeOffset.UtcNow))
        {
            throw TimedOut();
        }

        if (copy is not null && attempt.Download is { } report)
        {
            await report(new EngineDownload(copy, download.Filename)).ConfigureAwait(false);
        }

        return new FinishedDownload(download.Path, download.Filename);
    }

    /// <summary>A directory of the attempt's own for the copies of downloads core keeps, removed when the attempt ends. Upstream's <c>scratch</c>.</summary>
    internal string Scratch()
    {
        if (ScratchHook is { } hook)
        {
            return hook();
        }

        return _scratchDir ??= Directory.CreateTempSubdirectory("e2e-electron-artifacts-").FullName;
    }

    /// <summary>.NET-only: where a test makes the scratch directory instead. Upstream's tests replace <c>surface.scratch</c>.</summary>
    internal Func<string>? ScratchHook { get; set; }

    // --- pixels ---

    /// <summary>The window's viewport as a PNG, or with <paramref name="options"/> its whole page, cut to their clip. Upstream's <c>screenshot</c>.</summary>
    public async Task<Blob> ScreenshotAsync(OperationContext operation, EngineScreenshotOptions? options = null)
    {
        var window = RequireWindow(operation);
        _ = _attempt ?? throw ElectronErrors.InvalidState("a screenshot is taken inside a test");
        var png = await Budgets
            .WithBudgetAsync(operation, "screenshot", _ => Capture.ScreenshotBytesAsync(window, options))
            .ConfigureAwait(false);
        return Blob.FromBytes(png, "image/png");
    }

    // --- video ---

    /// <summary>Starts a recording: of the shown window now, and of each one shown after it, through a relaunch too. Upstream's <c>startVideo</c>.</summary>
    public async Task StartVideoAsync(OperationContext operation)
    {
        var attempt = _attempt ?? throw ElectronErrors.InvalidState("a video is recorded inside a test");
        if (_recorder is not null)
        {
            throw ElectronErrors.InvalidState("a video is already recording");
        }

        var ffmpeg = await Budgets
            .WithBudgetAsync(operation, "video start", _ => Ffmpeg.EnsureFfmpegAsync(_runEnv, operation.Signal))
            .ConfigureAwait(false);
        _recordings++;
        var recorder = new Recorder(
            ffmpeg,
            Scratch(),
            $"video/video-{_recordings.ToString(CultureInfo.InvariantCulture)}.webm"
        );
        _recorder = recorder;
        recorder.Follow(_windows.Current()?.Page);
    }

    /// <summary>Ends the recording and returns its files. Upstream's <c>stopVideo</c>.</summary>
    public async Task<IReadOnlyList<VideoSegment>> StopVideoAsync()
    {
        var recorder = _recorder;
        _recorder = null;
        return recorder is null ? [] : [.. await recorder.StopAsync().ConfigureAwait(false)];
    }

    // --- shared with the fixtures ---

    [GeneratedRegex("[^A-Za-z0-9._-]+")]
    private static partial Regex UnsafeFilenameRun();

    /// <summary>The failure of work that is evidence or cleanup only: shown to a debugger, never to the step.</summary>
    private static void Ignored(Exception cause) => System.Diagnostics.Debug.WriteLine(cause.Message);

    private static Exception Crashed() =>
        ElectronErrors.InvalidState(
            "the window's renderer crashed: reload it from the main process with app.evaluate, or restart the app"
        );

    private static EngineDoctorStatus DoctorStatus(string status) =>
        status switch
        {
            "pass" => EngineDoctorStatus.Pass,
            "warn" => EngineDoctorStatus.Warn,
            _ => EngineDoctorStatus.Fail,
        };

    /// <summary>A task that has finished as a value, for <see cref="Budgets.AnswerWithinAsync{T}"/>, which waits for an answer.</summary>
    private static async Task<bool> Answered(Task task)
    {
        await task.ConfigureAwait(false);
        return true;
    }

    private static Deadline In(TimeSpan timeout) => new(timeout, TimeProvider.System);

    private static Deadline Never() => In(TimeSpan.Zero);

    private static TimeSpan Min(TimeSpan first, TimeSpan second) => first <= second ? first : second;

    private static TimeSpan Max(TimeSpan first, TimeSpan second) => first >= second ? first : second;

    private static long Milliseconds(TimeSpan span) => (long)span.TotalMilliseconds;

    /// <summary>A task nobody awaits any more: its late failure is absorbed so it never surfaces as an unobserved exception.</summary>
    private static void Absorb(Task task) =>
        _ = task.ContinueWith(
            static finished => _ = finished.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default
        );

    private static async Task<T> RunTranslatingAsync<T>(Func<Task<T>> run, Func<EvaluateException, Exception> translate)
    {
        try
        {
            return await run().ConfigureAwait(false);
        }
        catch (EvaluateException cause)
        {
            throw translate(cause);
        }
    }

    private static async Task RemoveDirectoryAsync(string path)
    {
        // Retried: Chromium's helper processes can still be closing their files in it.
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                Directory.Delete(path, true);
                return;
            }
            catch (DirectoryNotFoundException)
            {
                return;
            }
            catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
            {
                if (attempt >= 5)
                {
                    throw;
                }

                await Task.Delay(100).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Waits, for at most <paramref name="timeout"/>, for the page to load its document again or to close: what a crashed window is
    /// waited on for.
    /// </summary>
    private static async Task WaitLoadedOrClosedAsync(PageTarget page, TimeSpan timeout)
    {
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var load = page.On(PageEvent.Load, () => done.TrySetResult(true));
        using var close = page.On(PageEvent.Close, () => done.TrySetResult(true));
        await Budgets.AnswerWithinAsync(done.Task, timeout).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs a wait's trigger, test code, within the wait's deadline, and returns how long it took. A trigger still running at the deadline
    /// fails the wait and is left to finish on its own; its error, before then, is its own. Upstream's <c>runTrigger</c>.
    /// </summary>
    private static async Task<TimeSpan> RunTriggerAsync(
        Func<Task> trigger,
        Deadline deadline,
        string api,
        OperationContext operation
    )
    {
        var started = DateTimeOffset.UtcNow;
        // A step cancelled before its trigger runs never runs it; one cancelled while it runs ends then, as cancelled, not at
        // its timeout.
        await Timing
            .RaceAbortAsync(
                () =>
                {
                    // Test code: a trigger that does not return its task returns none.
                    var running = Task.Run(
                        async () =>
                        {
                            // A wait cancelled after its trigger was queued, before it started, never runs it.
                            operation.Signal.ThrowIfCancellationRequested();
                            await trigger().ConfigureAwait(false);
                            return true;
                        },
                        operation.Signal
                    );
                    Absorb(running);
                    return Time.WithTimeout(
                        running,
                        Max(TimeSpan.FromMilliseconds(1), deadline.Remaining(DateTimeOffset.UtcNow)),
                        () =>
                            new TestException(
                                "ACTION_FAILED",
                                $"{api} exceeded its timeout of {Milliseconds(operation.Timeout ?? Time.Unbounded)}ms while its trigger ran"
                            )
                    );
                },
                operation.Signal,
                api
            )
            .ConfigureAwait(false);
        return DateTimeOffset.UtcNow - started;
    }

    /// <summary>The attempt's app data directory, which an ended attempt (a disposed handle) no longer has. Upstream's <c>checkOpen</c>.</summary>
    private string CheckOpen() =>
        _ending
            ? throw ElectronErrors.InvalidState("the context has closed")
            : _userDataDir ?? throw ElectronErrors.InvalidState("the context has closed");

    private async Task LaunchAsync(OperationContext operation, Budget budget, LaunchExtra extra)
    {
        if (_attempt is not { } attempt || _userDataDir is not { } userDataDir)
        {
            throw ElectronErrors.InvalidState("app.open() runs inside a test: no attempt is running");
        }

        var executable = _executable ?? throw ElectronErrors.InvalidState("the electron engine was not initialized");
        await _app.LaunchAsync(
                new LaunchSetup(executable, _projectRoot, _appInfo, _runEnv, userDataDir, attempt, extra),
                operation,
                budget
            )
            .ConfigureAwait(false);
        if (_recorder is { } recorder)
        {
            await recorder.SnapAsync().ConfigureAwait(false);
        }
    }

    private ReadContext ReadContext() => new(_options.TestIdAttribute, _windows.Open());

    private ActionContext BuildActionContext(OperationContext operation) =>
        new(_devtools, _windows, _projectRoot, operation.Screen, _options.Touchscreen, ChromiumMajor());

    /// <summary>Keyboard input with no element of its own: it goes to whatever has focus. Upstream's <c>FOCUSED_KEYBOARD_INPUT</c>.</summary>
    private static readonly HashSet<string> FocusedKeyboardInput =
    [
        "keyboard.type",
        "keyboard.press",
        "keyboard.insertText",
        "keyboard.down",
        "keyboard.up",
    ];

    /// <summary>
    /// The window an operation's input goes to: the one it names, else the shown one. <c>INVALID_STATE</c> while the app is not running or has no
    /// open window, and <c>ACTION_FAILED</c> for a window the operation names that has closed. Upstream's <c>requireWindow</c>.
    /// </summary>
    private AppWindow RequireWindow(OperationContext operation, bool crashedOk = false)
    {
        if (!_app.Running)
        {
            throw _app.NotRunning();
        }

        return _windows.Resolve(operation.Screen) switch
        {
            CallWindow.Found found => found.Window.Page.TouchEmulationError is { } failure ? throw failure
            : !crashedOk && _windows.IsCrashed(found.Window) ? throw Crashed()
            : found.Window,
            CallWindow.Closed closed => throw Windows.ClosedScreen(closed.Screen),
            _ => throw ElectronErrors.InvalidState("the app has no open window"),
        };
    }

    /// <summary>
    /// Every action goes through here: its input within the operation's budget, then time for the UI to settle when an agent acts (it
    /// reads the screen right after; a test's own steps verify with <c>expect</c>), then the screen it left for the trace. Upstream's <c>act</c>.
    /// </summary>
    private async Task ActAsync(
        OperationContext operation,
        string label,
        AppWindow window,
        Func<Budget, Task> input,
        bool native = false
    )
    {
        var page = window.Page;
        Action? release = null;
        var ended = false;
        var gate = new object();
        try
        {
            await Budgets
                .WithBudgetAsync(operation, label, budget => page.ExclusiveAsync(
                        async () =>
                        {
                            // Checked again once its turn has come: the window may have refused to emulate a touchscreen meanwhile.
                            if (page.TouchEmulationError is { } touchFailure)
                            {
                                throw touchFailure;
                            }

                            // Hidden X11 and Windows windows can go a second between frames. Wake only this window for the gesture.
                            var needsFrames =
                                FrameInput.Contains(label) || (_options.Touchscreen && TouchFrameInput.Contains(label));
                            var hiddenThrottled =
                                OperatingSystem.IsLinux() || (OperatingSystem.IsWindows() && _options.Touchscreen);
                            if (
                                hiddenThrottled
                                && needsFrames
                                && !await _app.WindowVisibleAsync(page).ConfigureAwait(false)
                            )
                            {
                                budget.Check();
                                // A gesture its caller stopped waiting for can start after the call ended: it takes nothing then.
                                lock (gate)
                                {
                                    if (!ended)
                                    {
                                        release = page.KeepDrawing();
                                    }
                                }
                            }

                            if (KeyboardInput.Contains(label))
                            {
                                await page.TakeKeyboardAsync(() => budget.Check()).ConfigureAwait(false);
                                budget.Check();
                            }

                            if (!native && FocusedKeyboardInput.Contains(label))
                            {
                                await _app.RefocusWebviewAsync(page, () => budget.Check()).ConfigureAwait(false);
                                budget.Check();
                            }

                            await input(budget).ConfigureAwait(false);
                        },
                        budget.Deadline
                    ))
                .ConfigureAwait(false);
        }
        finally
        {
            // A renderer that never answers must not keep drawing after the call times out.
            Action? held;
            lock (gate)
            {
                ended = true;
                held = release;
            }

            held?.Invoke();
        }

        if (operation.Origin == OperationOrigin.Agent)
        {
            await Time.Sleep(
                    Min(TimeSpan.FromMilliseconds(_options.SettleMs), operation.Timeout ?? Time.Unbounded),
                    TimeProvider.System,
                    operation.Signal
                )
                .ConfigureAwait(false);
        }

        await TraceScreenAsync(operation.Screen).ConfigureAwait(false);
    }

    /// <summary>Hands the trace the screen an action left, as <c>locate</c> hands it the one it matched against: bounded to a second, and never failing the action. Upstream's <c>traceScreen</c>.</summary>
    private async Task TraceScreenAsync(string? screen)
    {
        var sink = _attempt?.Screen;
        if (sink is null)
        {
            return;
        }

        try
        {
            var raw = await Budgets
                .AnswerWithinAsync(ReadTargetAsync(screen, Never()), s_traceRead)
                .ConfigureAwait(false);
            if (raw is not null)
            {
                sink(Locate.SnapshotOf(raw, ReadContext()));
            }
        }
#pragma warning disable CA1031 // The trace is evidence; a read that fails or a sink that throws never fails the step.
        catch (Exception cause) when (cause is not OperationCanceledException)
#pragma warning restore CA1031
        {
            Ignored(cause);
        }
    }
}
