// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Electron.InPage;
using E2E.Engine;
using E2E.Internal;
using E2E.Reports;

namespace E2E.Electron;

/// <summary>
/// The Electron surface: one app per attempt, launched by <c>app.open()</c> with an empty user-data directory of the attempt's own, its windows
/// read through Chromium's accessibility tree over the DevTools protocol and driven with trusted input events. The state has three lifetimes:
/// the worker's (options, executable), the attempt's (its user-data directory and artifacts), and the running app's (<see cref="AppProcess"/>
/// and <see cref="Windows"/>). Port of upstream's <c>surface.ts</c>.
/// </summary>
internal sealed partial class ElectronSurface
{
    /// <summary>How long a read waits for a crashed window to load again. Upstream's <c>CRASH_RELOAD_WAIT_MS</c>.</summary>
    private static readonly TimeSpan s_crashReloadWait = TimeSpan.FromSeconds(2);

    /// <summary>How long the read that hands the trace an action's screen may take. Upstream's <c>TRACE_READ_MS</c>.</summary>
    private static readonly TimeSpan s_traceRead = TimeSpan.FromSeconds(1);

    /// <summary>How long a window gets to say its document's title. Upstream's <c>TITLE_MS</c>.</summary>
    private static readonly TimeSpan s_title = TimeSpan.FromSeconds(1);

    private static readonly LaunchExtra s_noExtra = new([], new Dictionary<string, string>());

    private readonly ResolvedElectronOptions _options;
    private readonly DevTools _devtools = new();
    private readonly Windows _windowList;
    private readonly DialogRouter _dialogs;
    private readonly AppProcess _app;
    private string _projectRoot = Directory.GetCurrentDirectory();
    private EngineAppInfo _appInfo = new();
    private IReadOnlyDictionary<string, string?> _runEnv = new Dictionary<string, string?>();
    private string? _executable;
    private EngineStartOptions? _attempt;
    private string? _userDataDir;

    /// <summary>What <c>electron.launch()</c> added to this attempt's launches.</summary>
    private LaunchExtra _launchExtra = s_noExtra;

    private string? _ownedArtifactsDir;
    private int _artifactCounter;
    private Recorder? _recorder;

    /// <summary>Recordings started this attempt, for their file names.</summary>
    private int _recordings;

    /// <summary>Creates the surface of one engine over its resolved options.</summary>
    public ElectronSurface(ResolvedElectronOptions options)
        : this(options, new Windows(), new DialogRouter(), null) { }

    /// <summary>
    /// Creates a surface over an app, its windows and its dialogs that the caller launched. .NET-only: upstream's integration tests assign these
    /// private fields with <c>Object.assign</c>.
    /// </summary>
    internal ElectronSurface(ResolvedElectronOptions options, AppProcess app, Windows windows, DialogRouter dialogs)
        : this(options, windows, dialogs, app) { }

    private ElectronSurface(ResolvedElectronOptions options, Windows windows, DialogRouter dialogs, AppProcess? app)
    {
        _options = options;
        _windowList = windows;
        _dialogs = dialogs;
        _app = app ?? new AppProcess(options, windows, dialogs);
        _windowList.OnShown = window => _recorder?.Follow(window?.Page);
    }

    /// <summary>.NET-only: what a test finds windows through instead of the registry. Upstream's tests replace <c>surface.findWindow</c>.</summary>
    internal Func<WindowMatcher, OperationContext, Task<AppWindow>>? FindWindowHook { get; set; }

    /// <summary>The attempt the surface runs, which a test over a launched app sets. .NET-only: upstream's integration tests assign the private field.</summary>
    internal EngineStartOptions? AttemptForTest
    {
        set => _attempt = value;
    }

    /// <summary>The project root, which a test's relative paths resolve against. Upstream's <c>root</c>.</summary>
    public string Root => _projectRoot;

    /// <summary>The options the surface was made with.</summary>
    public ResolvedElectronOptions Options => _options;

    /// <summary>Whether the shown window's renderer crashed: a wait on the window ends with that, where a closing window is waited through. Upstream's <c>shownCrashed</c>.</summary>
    public bool ShownCrashed => _windowList.Current() is { } window && _windowList.IsCrashed(window);

    /// <summary>Whether the app is running: a wait on its window goes on through a window closing or loading, and ends when the app is gone. Upstream's <c>appRunning</c>.</summary>
    public bool AppRunning => _app.Running;

    // --- run and worker lifecycle ---

    /// <summary>Downloads the project's Electron binary when it is missing. Upstream's <c>prepare</c>.</summary>
    public Task PrepareAsync(EnginePrepareInfo info, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(info);
        return ElectronExecutable.EnsureElectronBinaryAsync(
            info.ProjectRoot ?? Directory.GetCurrentDirectory(),
            _options.ExecutablePath,
            info.Env,
            info.Log,
            cancellationToken
        );
    }

    /// <summary>The checks of <c>e2e doctor</c>. Upstream's <c>doctor</c>.</summary>
    public IReadOnlyList<EngineDoctorCheck> Doctor(EngineDoctorInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        var executable = ElectronExecutable.DescribeExecutable(info.ProjectRoot, _options.ExecutablePath, info.Env);
        var checks = new List<EngineDoctorCheck> { new("electron", Status(executable.Status), executable.Message) };
        var problem = info.App.AppPath is null
            ? null
            : ElectronExecutable.AppPathProblem(info.ProjectRoot, info.App.AppPath);
        if (problem is not null)
        {
            checks.Add(new EngineDoctorCheck("electron-app", EngineDoctorStatus.Fail, problem));
        }

        return checks;
    }

    /// <summary>Takes what a run gives every attempt: the project root, the app, the environment. Upstream's <c>init</c>.</summary>
    public void Init(string projectRoot, EngineAppInfo app, IReadOnlyDictionary<string, string?> env)
    {
        _projectRoot = projectRoot;
        _appInfo = app;
        _runEnv = env;
        _executable = ElectronExecutable.ResolveExecutable(projectRoot, _options.ExecutablePath, env);
        // Checked once here, so a wrong path is one error rather than every test's launch failing.
        var problem = app.AppPath is null ? null : ElectronExecutable.AppPathProblem(projectRoot, app.AppPath);
        if (problem is not null)
        {
            throw new ConfigurationException("INVALID_CONFIG", problem);
        }

        ElectronOptionsResolver.CheckLaunchArguments(app.LaunchArguments);
        ElectronOptionsResolver.CheckCwd("electron({ cwd })", projectRoot, _options.Cwd, false);
    }

    /// <summary>Starts an attempt: its user-data directory, which the app's data lives in for the whole attempt. Upstream's <c>startAttempt</c>.</summary>
    public void StartAttempt(EngineStartOptions attempt)
    {
        _attempt = attempt;
        Interlocked.Exchange(ref _artifactCounter, 0);
        Interlocked.Exchange(ref _recordings, 0);
        _dialogs.Reset();
        _launchExtra = s_noExtra;
        // The app's data lives here for the whole attempt: `app.restart()` keeps it, `app.clearState()` empties it.
        _userDataDir = Directory.CreateTempSubdirectory("e2e-electron-").FullName;
        // .NET-only: the start options may name no artifacts directory; the attempt then gets one of its own, removed when it ends.
        _ownedArtifactsDir = attempt.ArtifactsDir is null
            ? Directory.CreateTempSubdirectory("e2e-electron-artifacts-").FullName
            : null;
    }

    /// <summary>Ends an attempt: the recording not collected is abandoned, the app quit, its data removed. Upstream's <c>endAttempt</c>.</summary>
    public async Task EndAttemptAsync(TimeSpan timeout, CancellationToken signal)
    {
        var uncollected = _recorder;
        _recorder = null;
        if (uncollected is not null)
        {
            try
            {
                await uncollected.AbandonAsync().ConfigureAwait(false);
            }
#pragma warning disable CA1031 // An abandoned recording's failure is nobody's to report.
            catch (Exception cause)
#pragma warning restore CA1031
            {
                System.Diagnostics.Trace.TraceInformation($"Electron recording abandoned: {cause.Message}");
            }
        }

        try
        {
            await _app.SerializedAsync(async () =>
                {
                    await _app.QuitAsync(timeout, AppProcess.DiscardCloseTime).ConfigureAwait(false);
                    return true;
                })
                .ConfigureAwait(false);
        }
        finally
        {
            var userDataDir = _userDataDir;
            var artifactsDir = _ownedArtifactsDir;
            _userDataDir = null;
            _ownedArtifactsDir = null;
            _attempt = null;
            // settleAttempt reported what the attempt's dialogs left; its handlers go with it.
            _dialogs.Reset();
            // Retried: Chromium's helper processes can still be closing their files in it. Not bound to the quit's token: a quit that
            // used the whole cleanup time must not leave the directories behind.
            if (userDataDir is not null)
            {
                await RemoveDirectoryAsync(userDataDir, CancellationToken.None).ConfigureAwait(false);
            }

            if (artifactsDir is not null)
            {
                await RemoveDirectoryAsync(artifactsDir, CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    /// <summary>A dialog the test's last step opened has no next step to fail: the attempt fails with it, as a step would. Upstream's <c>settleAttempt</c>.</summary>
    public async Task SettleAttemptAsync(TimeSpan timeout)
    {
        await Budgets
            .AnswerWithinAsync(
                Task.Run(async () =>
                {
                    await _dialogs.SettledAsync().ConfigureAwait(false);
                    return true;
                }),
                timeout
            )
            .ConfigureAwait(false);
        FailOnDialog();
    }

    /// <summary>Ends the worker's state. Upstream's <c>dispose</c>.</summary>
    public Task DisposeAsync(TimeSpan timeout, CancellationToken signal) => EndAttemptAsync(timeout, signal);

    // --- the app ---

    /// <summary><c>app.open()</c> and <c>app.restart()</c>: quits the app if it runs and launches it again on the attempt's app data. Upstream's <c>restart</c>.</summary>
    public async Task RestartAsync(OperationContext operation)
    {
        // A dialog the app left unanswered is this step's failure, not one of the next app's.
        FailOnDialog();
        // Started now: the quit, and a launch or quit ahead in the queue, spend the operation's time too.
        var budget = new Budget(operation, "app.open");
        await _app.SerializedAsync(async () =>
            {
                // A call cancelled, or out of time, while it waited for its turn does nothing to the app.
                budget.Check();
                await _app.QuitAsync(BudgetOf(operation), AppProcess.RestartCloseTime).ConfigureAwait(false);
                await LaunchAsync(operation, budget).ConfigureAwait(false);
                return true;
            })
            .ConfigureAwait(false);
    }

    /// <summary><c>app.clearState()</c>: quits the app, empties its data, and launches it again. Upstream's <c>reset</c>.</summary>
    public async Task ResetAsync(OperationContext operation)
    {
        FailOnDialog();
        var budget = new Budget(operation, "app.clearState");
        await _app.SerializedAsync(async () =>
            {
                budget.Check();
                await _app.QuitAsync(BudgetOf(operation), AppProcess.DiscardCloseTime).ConfigureAwait(false);
                // A quit that took the rest of the time leaves the app's data as it was.
                budget.Check();
                if (_userDataDir is not null)
                {
                    await RemoveDirectoryAsync(_userDataDir, operation.Signal).ConfigureAwait(false);
                    // As private as CreateTempSubdirectory made it: the app's data is no other local user's to list.
                    var created = Directory.CreateDirectory(_userDataDir);
                    if (!OperatingSystem.IsWindows())
                    {
                        created.UnixFileMode =
                            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
                    }
                }

                await LaunchAsync(operation, budget).ConfigureAwait(false);
                return true;
            })
            .ConfigureAwait(false);
    }

    /// <summary><c>electron.userDataDir</c>: the attempt's own directory, there before the app is launched so a test can put data in it. Upstream's <c>dataDirectory</c>.</summary>
    public string DataDirectory() =>
        _userDataDir
        ?? throw ElectronErrors.InvalidState("electron.userDataDir is read inside a test: no attempt is running");

    /// <summary><c>electron.launch()</c>: a fresh launch as <c>app.open()</c> does, with <paramref name="extra"/> added to this and every later launch of the attempt. Upstream's <c>launchWith</c>.</summary>
    public async Task LaunchWithAsync(LaunchExtra extra, OperationContext operation)
    {
        FailOnDialog();
        var budget = new Budget(operation, "electron.launch");
        await _app.SerializedAsync(async () =>
            {
                budget.Check();
                // Set in turn with the launches: one already under way starts with what it was asked for.
                _launchExtra = extra;
                await _app.QuitAsync(BudgetOf(operation), AppProcess.RestartCloseTime).ConfigureAwait(false);
                await LaunchAsync(operation, budget).ConfigureAwait(false);
                return true;
            })
            .ConfigureAwait(false);
    }

    private async Task LaunchAsync(OperationContext operation, Budget budget)
    {
        var attempt = _attempt
            ?? throw ElectronErrors.InvalidState("app.open() runs inside a test: no attempt is running");
        var userDataDir = _userDataDir
            ?? throw ElectronErrors.InvalidState("app.open() runs inside a test: no attempt is running");
        var executable = _executable ?? throw ElectronErrors.InvalidState("the electron engine was not initialized");
        await _app.LaunchAsync(
                new LaunchSetup(executable, _projectRoot, _appInfo, _runEnv, userDataDir, attempt, _launchExtra),
                operation,
                budget
            )
            .ConfigureAwait(false);
        if (_recorder is not null)
        {
            await _recorder.SnapAsync().ConfigureAwait(false);
        }
    }

    // --- reading ---

    private ProjectionContext Projection() => new(_options.TestIdAttribute, _windowList.Open());

    /// <summary>
    /// Reads the shown window. A window can close between being picked and being read, before its close event arrives: it is discarded and the
    /// window shown in its place is read. A window whose renderer crashed answers nothing: the read waits, until <paramref name="deadline"/>,
    /// for the app to load it again, then says it crashed. Null when no window is open. Upstream's <c>readShown</c>.
    /// </summary>
    private async Task<RawRead?> ReadShownAsync(Deadline deadline, TimeProvider? clock = null)
    {
        clock ??= TimeProvider.System;
        while (true)
        {
            var window = _windowList.Current();
            if (window is null)
            {
                return null;
            }

            if (_windowList.IsCrashed(window))
            {
                var page = window.Page;
                await WaitForLoadOrCloseAsync(page, deadline.Remaining(clock.GetUtcNow())).ConfigureAwait(false);
                // A crashed window that closed leaves the one shown in its place to read.
                if (page.IsClosed())
                {
                    continue;
                }

                if (_windowList.IsCrashed(window))
                {
                    throw Crashed();
                }
            }

            // A read the renderer's crash leaves pending would never settle: the crash ends it, and the next pass waits.
            var crash = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var stopWaiting = window.Page.On(PageEvent.Crash, () => crash.TrySetResult(true));
            try
            {
                var read = Locate.ReadWindowAsync(_devtools, window);
                if (await Task.WhenAny(read, crash.Task).ConfigureAwait(false) == read)
                {
                    return await read.ConfigureAwait(false);
                }

                // The abandoned read ends with the crash; its failure is nobody's.
                _ = read.ContinueWith(
                    static task => _ = task.Exception,
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted,
                    TaskScheduler.Default
                );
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

    private static async Task WaitForLoadOrCloseAsync(PageTarget page, TimeSpan wait)
    {
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var load = page.On(PageEvent.Load, () => done.TrySetResult(true));
        using var close = page.On(PageEvent.Close, () => done.TrySetResult(true));
        await Budgets.AnswerWithinAsync(done.Task, wait).ConfigureAwait(false);
    }

    /// <summary>
    /// Whether work on a window failed because the window closed, which can happen before its close event arrives. It is forgotten here, so the
    /// caller goes on with the window shown in its place. Upstream's <c>closedUnder</c>.
    /// </summary>
    private bool ClosedUnder(AppWindow window, Exception cause)
    {
        if (!window.Page.IsClosed() && !ElectronErrors.ClosedWindow(cause))
        {
            return false;
        }

        _windowList.Discard(window.Page);
        return true;
    }

    /// <summary>The snapshot of the shown window, with pixels when asked. Upstream's <c>observe</c>.</summary>
    public async Task<EngineSnapshot> ObserveAsync(OperationContext operation, ObserveOptions? options = null)
    {
        return await Budgets
            .WithBudgetAsync(operation, "observe", async _ =>
            {
                // An observation (the agent's, failure evidence) never waits on a crashed window.
                var raw = await ReadShownAsync(new Deadline(TimeSpan.Zero, TimeProvider.System)).ConfigureAwait(false);
                if (raw is null)
                {
                    return new EngineSnapshot(
                        new SemanticNode(new NodeRef(Windows.RootId, ""), Role: "document"),
                        new ViewportSize { Width = 0, Height = 0 }
                    );
                }

                // An observation goes to a model, a report, or a file: never of a local file the app's own pages are not.
                var left = LeftApp(raw.Window);
                if (left is not null)
                {
                    throw new ConfigurationException("POLICY_DENIED", left);
                }

                var snapshot = Locate.ProjectRead(raw, ProjectionMode.Tree, Projection());
                return options?.Pixels == true
                    ? await Capture.WithPixelsAsync(_devtools, raw, snapshot, options.FullPage).ConfigureAwait(false)
                    : snapshot;
            })
            .ConfigureAwait(false);
    }

    /// <summary>The nodes of the shown window a locator expression matches. Upstream's <c>locate</c>.</summary>
    public async Task<IReadOnlyList<SemanticNode>> LocateAsync(LocatorExpression expression, OperationContext operation)
    {
        // An app that is not running has nothing to find, ever: say so rather than let the locator wait out its timeout.
        FailOnDialog();
        if (!_app.Running)
        {
            throw _app.NotRunning();
        }

        return await Budgets
            .WithBudgetAsync(operation, "locate", async budget =>
            {
                // A crashed window is waited on briefly, for a reload already under way; every read waiting the whole timeout
                // would make each step of a test whose app crashed take it.
                while (true)
                {
                    var wait = Min(s_crashReloadWait, budget.Waits.Remaining(budget.Clock.GetUtcNow()));
                    var raw = await ReadShownAsync(new Deadline(wait, TimeProvider.System)).ConfigureAwait(false);
                    if (raw is null)
                    {
                        return (IReadOnlyList<SemanticNode>)[];
                    }

                    var sink = _attempt?.Screen;
                    if (sink is not null && LeftApp(raw.Window) is null)
                    {
                        try
                        {
                            sink(ToObservation(Locate.ProjectRead(raw, ProjectionMode.Tree, Projection())));
                        }
#pragma warning disable CA1031 // The trace is evidence; a sink that throws never fails the step.
                        catch (Exception cause)
#pragma warning restore CA1031
                        {
                            // Never fails the step.
                            System.Diagnostics.Trace.TraceInformation($"Electron trace sink failed: {cause.Message}");
                        }
                    }

                    try
                    {
                        return await Locate
                            .LocateInAsync(_devtools, raw, expression, Projection())
                            .ConfigureAwait(false);
                    }
                    catch (Exception cause) when (cause is not OperationCanceledException)
                    {
                        // The window closed between its read and the query (a popup that closes itself): the window shown in its
                        // place is the one to find the node in, as a read that met the closed window does.
                        if (!ClosedUnder(raw.Window, cause))
                        {
                            throw;
                        }
                    }
                }
            })
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Hands the trace the screen an action left, as <see cref="LocateAsync"/> hands it the one it matched against: bounded to a second, and
    /// never failing the action. Upstream's <c>traceScreen</c>.
    /// </summary>
    private async Task TraceScreenAsync()
    {
        var sink = _attempt?.Screen;
        if (sink is null)
        {
            return;
        }

        try
        {
            var raw = await Budgets
                .AnswerWithinAsync(ReadShownAsync(new Deadline(TimeSpan.Zero, TimeProvider.System)), s_traceRead)
                .ConfigureAwait(false);
            if (raw is not null && LeftApp(raw.Window) is null)
            {
                sink(ToObservation(Locate.ProjectRead(raw, ProjectionMode.Tree, Projection())));
            }
        }
#pragma warning disable CA1031 // The trace is evidence; a read that fails or a sink that throws never fails the step.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            // Never fails the step.
            System.Diagnostics.Trace.TraceInformation($"Electron trace screen failed: {cause.Message}");
        }
    }

    // --- acting ---

    private ActionContext ActionContextOf() => new(_devtools, _windowList, _projectRoot);

    /// <summary>Why the window is not one to observe, trace, or capture: it shows a local file outside the app's directory. Upstream's <c>leftApp</c>.</summary>
    private string? LeftApp(AppWindow window) => FileBound.OutsideApp(window.Page.Url(), _app.AppDirectory);

    /// <summary>Fails the step that follows a dialog nothing answered, or whose handler failed. Upstream's <c>failOnDialog</c>.</summary>
    public void FailOnDialog()
    {
        var unhandled = _dialogs.Take();
        if (unhandled is not null)
        {
            throw unhandled;
        }
    }

    private AppWindow RequireWindow()
    {
        FailOnDialog();
        if (!_app.Running)
        {
            throw _app.NotRunning();
        }

        return _windowList.Require();
    }

    /// <summary>
    /// Every action goes through here: its input within the operation's budget, then time for the UI to settle when an agent acts (it reads the
    /// screen right after; a test's own steps verify with <c>expect</c>), then the screen it left for the trace. Upstream's <c>act</c>.
    /// </summary>
    private async Task ActAsync(OperationContext operation, string label, AppWindow window, Func<Budget, Task> input)
    {
        await Budgets
            .WithBudgetAsync(operation, label, budget =>
                window.Page.ExclusiveAsync(() => input(budget), budget.Deadline)
            )
            .ConfigureAwait(false);
        if (operation.Origin == OperationOrigin.Agent)
        {
            await Task.Delay(
                    Min(TimeSpan.FromMilliseconds(_options.SettleMs), operation.Timeout ?? Time.Unbounded),
                    operation.Signal
                )
                .ConfigureAwait(false);
        }

        await TraceScreenAsync().ConfigureAwait(false);
    }

    /// <summary>Performs a locator action on a node, or on the window itself. Upstream's <c>perform</c>.</summary>
    public async Task PerformAsync(NodeRef nodeRef, LocatorAction action, OperationContext operation)
    {
        ArgumentNullException.ThrowIfNull(nodeRef);
        ArgumentNullException.ThrowIfNull(action);
        if (nodeRef.Id == Windows.RootId)
        {
            var shown = RequireWindow();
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
                    Actions.SwipeWindowAsync(ActionContextOf(), shown, swipe, budget)
                )
                .ConfigureAwait(false);
            return;
        }

        FailOnDialog();
        var (window, backendNodeId) = _windowList.Bind(nodeRef);
        await ActAsync(operation, EngineActionKinds.Of(action), window, budget =>
            {
                // Bound again once its turn has come: the gesture before it may have loaded another document.
                _windowList.Bind(nodeRef);
                return Actions.PerformOnNodeAsync(ActionContextOf(), window, backendNodeId, action, budget);
            })
            .ConfigureAwait(false);
    }

    /// <summary>A pointer action at a viewport point of the shown window. Upstream's <c>performAt</c>.</summary>
    public async Task PerformAtAsync(Point point, PointerAction action, OperationContext operation)
    {
        var window = RequireWindow();
        await ActAsync(operation, EngineActionKinds.Of(action), window, budget =>
                Actions.PerformAtPointAsync(ActionContextOf(), window, point, action, budget)
            )
            .ConfigureAwait(false);
    }

    /// <summary>Types into the focused element. Upstream's <c>typeText</c>.</summary>
    public async Task TypeTextAsync(string text, bool replace, OperationContext operation)
    {
        var window = RequireWindow();
        await ActAsync(operation, "keyboard.type", window, budget =>
                Actions.TypeTextAsync(ActionContextOf(), window, text, replace, budget)
            )
            .ConfigureAwait(false);
    }

    /// <summary>Presses one key, or a combination. Upstream's <c>pressKey</c>.</summary>
    public async Task PressKeyAsync(string key, OperationContext operation)
    {
        var window = RequireWindow();
        await ActAsync(operation, "keyboard.press", window, budget => Actions.PressKeyAsync(window, key, budget))
            .ConfigureAwait(false);
    }

    // --- the fixture's keyboard and mouse ---

    /// <summary>
    /// <c>electron.keyboard.*</c> and <c>electron.mouse.*</c>: input to the shown window, wherever its focus and pointer are, taking its turn
    /// after the gestures before it as every action does. Upstream's <c>input</c>.
    /// </summary>
    public async Task InputAsync(string label, Func<AppWindow, Budget, Task> send, OperationContext operation)
    {
        var window = RequireWindow();
        await ActAsync(operation, label, window, budget => send(window, budget)).ConfigureAwait(false);
    }

    // --- windows as tabs ---

    /// <summary>Shows the window at an index as the one <c>screen</c> reads. Upstream's <c>switchTab</c>.</summary>
    public async Task SwitchTabAsync(int index, OperationContext operation)
    {
        var window = _windowList.Show(index);
        await Budgets
            .WithBudgetAsync(operation, "switch window", _ => window.Page.BringToFrontAsync())
            .ConfigureAwait(false);
    }

    /// <summary>Closes the window at an index. Upstream's <c>closeTab</c>.</summary>
    public async Task CloseTabAsync(int index, OperationContext operation)
    {
        var window = _windowList.Closable(index);
        await Budgets
            .WithBudgetAsync(operation, "close window", budget =>
                budget.SendAsync(() => _app.CloseWindowAsync(window.Page))
            )
            .ConfigureAwait(false);
    }

    // --- what the fixture asks ---

    /// <summary>The app's open windows, in the order they were registered (see <see cref="Windows.Open"/>). Upstream's <c>openWindows</c>.</summary>
    public IReadOnlyList<AppWindow> OpenWindows() => _windowList.Open();

    /// <summary><c>electron.activeWindow()</c>: the window <c>screen</c> reads. Upstream's <c>shownWindow</c>.</summary>
    public AppWindow ShownWindow()
    {
        if (!_app.Running)
        {
            throw _app.NotRunning();
        }

        return _windowList.Require();
    }

    /// <summary>Whether a window is the active one. Upstream's <c>isActiveWindow</c>.</summary>
    public bool IsActiveWindow(AppWindow window) => _windowList.IsShownPage(window.Page);

    /// <summary><c>window.activate()</c>: reads and acts in the window from now on. Upstream's <c>activateWindow</c>.</summary>
    public async Task ActivateWindowAsync(AppWindow window, OperationContext operation)
    {
        FailOnDialog();
        await Budgets
            .WithBudgetAsync(operation, "activate window", async budget =>
            {
                // A call cancelled meanwhile (a waitForWindow whose trigger outlasted the step) shows no other window, one cancelled
                // while the window is raised included: the window `screen` reads changes last.
                budget.Check();
                try
                {
                    await window.Page.BringToFrontAsync().ConfigureAwait(false);
                }
#pragma warning disable CA1031 // A window that cannot be raised is still made the active one.
                catch (Exception cause) when (cause is not OperationCanceledException)
#pragma warning restore CA1031
                {
                    // Still activated below.
                    System.Diagnostics.Trace.TraceInformation($"Electron window could not be raised: {cause.Message}");
                }

                budget.Check();
                _windowList.Activate(window);
            })
            .ConfigureAwait(false);
    }

    /// <summary><c>window.close()</c>: any window, the app's last one too. Upstream's <c>closeWindow</c>.</summary>
    public async Task CloseWindowAsync(AppWindow window, OperationContext operation)
    {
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
    /// <c>window.evaluate()</c>: runs test code in the window's page, with the app's own globals. <paramref name="function"/> is a function
    /// expression's source: C# cannot print a function's source (upstream's <c>functionSource</c>). Upstream's <c>evaluateInWindow</c>.
    /// </summary>
    public async Task<object?> EvaluateInWindowAsync(
        AppWindow window,
        string function,
        object? arg,
        OperationContext operation
    )
    {
        FailOnDialog();
        if (window.Page.IsClosed())
        {
            throw new TestException("ACTION_FAILED", "window.evaluate: the window has closed");
        }

        Evaluate.CheckJsonArgument(arg, "window.evaluate");
        // Its message is the test's, never read for a pattern.
        var run = RunEvaluateAsync(window.Page.EvaluateInPageAsync(function, arg), "window.evaluate");
        // A cancelled step never awaits it.
        _ = run.ContinueWith(
            static task => _ = task.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default
        );
        // Not input: a timeout is the function's, and nothing the engine sent may have committed.
        return await Budgets.WithBudgetAsync(operation, "window.evaluate", _ => run).ConfigureAwait(false);
    }

    private static async Task<object?> RunEvaluateAsync(Task<object?> run, string caller)
    {
        try
        {
            return await run.ConfigureAwait(false);
        }
        catch (EvaluateException cause)
        {
            throw new TestException("EVALUATE_FAILED", $"{caller}: {cause.Message}", cause);
        }
    }

    /// <summary><c>window.reload()</c>: the window's document loaded again. Upstream's <c>reloadWindow</c>.</summary>
    public async Task ReloadWindowAsync(AppWindow window, OperationContext operation)
    {
        FailOnDialog();
        if (window.Page.IsClosed())
        {
            throw new TestException("ACTION_FAILED", "window.reload: the window has closed");
        }

        await Budgets
            .WithBudgetAsync(operation, "window.reload", budget => budget.SendAsync(window.Page.ReloadAsync))
            .ConfigureAwait(false);
    }

    /// <summary><c>electron.window()</c>: the first open window <paramref name="which"/> matches, waited for until the operation's deadline. Upstream's <c>findWindow</c>.</summary>
    public async Task<AppWindow> FindWindowAsync(WindowMatcher which, OperationContext operation)
    {
        if (FindWindowHook is { } hook)
        {
            return await hook(which, operation).ConfigureAwait(false);
        }

        FailOnDialog();
        if (!_app.Running)
        {
            throw _app.NotRunning();
        }

        return await _windowList.FindAsync(which, page => _app.WindowTitleAsync(page), operation).ConfigureAwait(false);
    }

    /// <summary>
    /// <c>electron.waitForWindow()</c>: runs <paramref name="trigger"/>, waits for a window that was not open before it, and makes that window
    /// the active one. The trigger is test code: its error is reported as it is. Upstream's <c>waitForWindow</c>.
    /// </summary>
    public async Task<AppWindow> WaitForWindowAsync(Func<Task> trigger, OperationContext operation)
    {
        FailOnDialog();
        if (!_app.Running)
        {
            throw _app.NotRunning();
        }

        var before = _windowList.Open().ToHashSet();
        var timeout = operation.Timeout ?? Time.Unbounded;
        var deadline = new Deadline(timeout, TimeProvider.System);
        var triggerMs = await RunTriggerAsync(trigger, deadline, "electron.waitForWindow", operation)
            .ConfigureAwait(false);
        TestException TimedOut() =>
            new(
                "ACTION_FAILED",
                $"no window opened within {Milliseconds(timeout)}ms; the trigger resolved after {triggerMs}ms"
            );
        // The wait includes the trigger's own time: a window it opened after that ran out is not taken.
        if (deadline.Expired(DateTimeOffset.UtcNow))
        {
            throw TimedOut();
        }

        AppWindow? opened = null;
        await Time.PollConditionAsync(
                new PollConditionOptions
                {
                    Deadline = deadline,
                    Clock = TimeProvider.System,
                    Token = operation.Signal,
                    Negated = false,
                    Evaluate = () =>
                    {
                        opened = _windowList.Open().FirstOrDefault(window => !before.Contains(window));
                        return Task.FromResult<bool?>(opened is not null);
                    },
                    OnTimeout = _ => TimedOut(),
                }
            )
            .ConfigureAwait(false);
        var found = opened ?? throw ElectronErrors.InvalidState("the window was lost");
        await ActivateWindowAsync(found, operation).ConfigureAwait(false);
        return found;
    }

    /// <summary>
    /// <c>window.title()</c>: the document's title, else the OS window's for a document with none, or one that does not answer as a crashed
    /// renderer's does not. Either is a title <c>electron.window({ title })</c> matches. Upstream's <c>windowTitle</c>.
    /// </summary>
    public async Task<string> WindowTitleAsync(AppWindow window, OperationContext operation)
    {
        var document = await Budgets
            .AnswerWithinAsync(window.Page.TitleAsync(), Min(s_title, operation.Timeout ?? Time.Unbounded))
            .ConfigureAwait(false);
        if (!string.IsNullOrEmpty(document))
        {
            return document;
        }

        return await _app.WindowTitleAsync(window.Page).ConfigureAwait(false) ?? "";
    }

    /// <summary>
    /// The title <c>expect(electron).toHaveTitle</c> polls: the document's, read within the operation so a read the deadline cuts off is a
    /// timeout and never another title, else the OS window's for a document with none. A window whose renderer crashed is waited on as
    /// <see cref="ReadShownAsync"/> waits on it: briefly, for the app to load it again, and then said to have crashed. Upstream's <c>currentTitle</c>.
    /// </summary>
    public async Task<string> CurrentTitleAsync(AppWindow window, OperationContext operation)
    {
        var page = window.Page;
        async Task<string> Read()
        {
            var document = await page.TitleAsync().ConfigureAwait(false);
            // The OS title is read within the operation too: a main process that answers late has said nothing, not ''.
            return document.Length != 0 ? document : await _app.AnsweredWindowTitleAsync(page).ConfigureAwait(false);
        }

        return await Budgets
            .WithBudgetAsync(operation, "window title", async budget =>
            {
                while (true)
                {
                    if (_windowList.IsCrashed(window))
                    {
                        await WaitForLoadOrCloseAsync(
                                page,
                                Min(s_crashReloadWait, budget.Waits.Remaining(budget.Clock.GetUtcNow()))
                            )
                            .ConfigureAwait(false);
                        if (page.IsClosed())
                        {
                            throw ElectronErrors.InvalidState("the window closed");
                        }

                        if (_windowList.IsCrashed(window))
                        {
                            throw Crashed();
                        }
                    }

                    // A read the renderer's crash leaves pending would never settle: the crash ends it, and the next pass waits.
                    var crash = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    using var stopWaiting = page.On(PageEvent.Crash, () => crash.TrySetResult(true));
                    var read = Read();
                    if (await Task.WhenAny(read, crash.Task).ConfigureAwait(false) == read)
                    {
                        return await read.ConfigureAwait(false);
                    }

                    _ = read.ContinueWith(
                        static task => _ = task.Exception,
                        CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted,
                        TaskScheduler.Default
                    );
                    if (!_windowList.IsCrashed(window))
                    {
                        // The crash was of an earlier document: read again.
                        continue;
                    }
                }
            })
            .ConfigureAwait(false);
    }

    /// <summary><c>electron.onDialog()</c>: answers the app's dialogs from now on, until what it returns is called. Upstream's <c>onDialog</c>.</summary>
    public Action OnDialog(DialogHandler handler) => _dialogs.Add(handler);

    /// <summary>
    /// Runs a function in the app's main process. <paramref name="function"/> is the source of a function expression taking the main process's
    /// <c>electron</c> module and <paramref name="arg"/>. Upstream's <c>evaluate</c>.
    /// </summary>
    public async Task<object?> EvaluateAsync(string function, object? arg, OperationContext operation)
    {
        FailOnDialog();
        // Started outside the bound, so a failure of the function's own is reported as it is.
        var run = _app.EvaluateAsync(function, arg);
        // A cancelled step never awaits it.
        _ = run.ContinueWith(
            static task => _ = task.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default
        );
        // Not input: a timeout is the function's, and nothing the engine sent may have committed.
        return await Budgets.WithBudgetAsync(operation, "electron.evaluate", _ => run).ConfigureAwait(false);
    }

    // --- reads of one node ---

    /// <summary>Reads allow-listed computed styles of a node. Upstream's <c>readStyle</c>.</summary>
    public async Task<IReadOnlyDictionary<string, string>> ReadStyleAsync(
        NodeRef nodeRef,
        IReadOnlyList<string> properties,
        OperationContext operation
    )
    {
        var requested = ComputedStyles.ValidateComputedStyleProperties(properties);
        var (window, backendNodeId) = _windowList.Bind(nodeRef);
        return await Budgets
            .WithBudgetAsync(operation, "read computed style", async _ =>
                (IReadOnlyDictionary<string, string>)(
                    await _devtools
                        .CallOnAsync<Dictionary<string, string>>(
                            window.Page,
                            backendNodeId,
                            NodeOps.ReadStyle,
                            requested
                        )
                        .ConfigureAwait(false)
                    ?? []
                )
            )
            .ConfigureAwait(false);
    }

    /// <summary>How much of a node is inside the window. Upstream's <c>viewportIntersection</c>.</summary>
    public async Task<ViewportIntersection> ViewportIntersectionAsync(NodeRef nodeRef, OperationContext operation)
    {
        var (window, backendNodeId) = _windowList.Bind(nodeRef);
        return await Budgets
            .WithBudgetAsync(operation, "measure viewport intersection", async _ =>
            {
                var measured = await _devtools
                    .CallOnAsync<NodeIntersection>(window.Page, backendNodeId, NodeOps.ViewportIntersection)
                    .ConfigureAwait(false);
                return new ViewportIntersection(measured?.Intersects ?? false, measured?.Ratio);
            })
            .ConfigureAwait(false);
    }

    // --- history ---

    /// <summary><c>app.back()</c>: the shown window's previous history entry, when it has one. Upstream's <c>back</c>.</summary>
    public async Task BackAsync(OperationContext operation)
    {
        var window = RequireWindow();
        await ActAsync(operation, "back", window, async budget =>
            {
                var page = window.Page;
                var session = page.Session;
                var history = await session.SendAsync("Page.getNavigationHistory").ConfigureAwait(false);
                var currentIndex = history.GetProperty("currentIndex").GetInt32();
                var entries = history.GetProperty("entries");
                if (currentIndex < 1)
                {
                    throw ElectronErrors.NotActionable("the window has no page to go back to");
                }

                var previous = entries[currentIndex - 1];
                var entryId = previous.GetProperty("id").GetInt32();
                var entryUrl = previous.GetProperty("url").GetString();
                var before = (page.Generation, page.SameDocumentNavigations, page.ChildFrameNavigations);
                await budget
                    .SendAsync(() => session.SendAsync("Page.navigateToHistoryEntry", new { entryId }))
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
                                if (page.Generation != before.Generation)
                                {
                                    return Task.FromResult<bool?>(page.HasLoaded);
                                }

                                if (page.SameDocumentNavigations != before.SameDocumentNavigations)
                                {
                                    return Task.FromResult<bool?>(true);
                                }

                                return Task.FromResult<bool?>(
                                    page.ChildFrameNavigations != before.ChildFrameNavigations && page.Url() == entryUrl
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
            })
            .ConfigureAwait(false);
    }

    // --- downloads ---

    /// <summary>
    /// Runs <paramref name="trigger"/> and waits for the next download the app starts to finish, then copies the file into the attempt's
    /// artifacts. The trigger is test code: its error is reported as it is. Upstream's <c>waitForDownload</c>.
    /// </summary>
    public async Task<DownloadedFile> WaitForDownloadAsync(Func<Task> trigger, OperationContext operation)
    {
        var attempt = _attempt ?? throw ElectronErrors.InvalidState("a download is waited for inside a test");
        FailOnDialog();
        var timeout = operation.Timeout ?? Time.Unbounded;
        var deadline = new Deadline(timeout, TimeProvider.System);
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
                "electron.waitForDownload: the app's main process did not answer",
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
                "electron.waitForDownload"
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
        // Worded as raceAbort words the same cancel.
        if (operation.Signal.IsCancellationRequested)
        {
            throw new EngineException(
                EngineErrorCodes.Cancelled,
                "electron.waitForDownload cancelled",
                retryable: false
            );
        }

        if (deadline.Expired(DateTimeOffset.UtcNow))
        {
            throw Unanswered();
        }

        var triggerMs = await RunTriggerAsync(trigger, deadline, "electron.waitForDownload", operation)
            .ConfigureAwait(false);
        TestException TimedOut() =>
            new(
                "ACTION_FAILED",
                $"no download finished within {Milliseconds(timeout)}ms; the trigger resolved after {triggerMs}ms"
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
                            var next = before < all.Count ? all[before] : null;
                            if (next is null || next.State == "progressing")
                            {
                                return false;
                            }

                            finished = next;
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
        if (download.State != "completed")
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"the download of {download.Filename} was {download.State}",
                retryable: false
            );
        }

        var artifactNumber = Interlocked.Increment(ref _artifactCounter);
        var safeName = SafeName().Replace(System.IO.Path.GetFileName(download.Filename), "-");
        var relative = string.Create(
            CultureInfo.InvariantCulture,
            $"downloads/{artifactNumber:D3}-{(safeName.Length == 0 ? "download" : safeName)}"
        );
        var absolute = System.IO.Path.Combine(ArtifactsDirOf(attempt), relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(absolute)!);
        File.Copy(download.Path, absolute, true);
        return new DownloadedFile(relative, absolute, download.Filename);
    }

    // --- pixels ---

    /// <summary>The window's viewport, or with <paramref name="options"/> its whole page, cut to their clip. Upstream's <c>screenshot</c>.</summary>
    public async Task<string> ScreenshotAsync(
        string? label,
        OperationContext operation,
        EngineScreenshotOptions? options = null
    )
    {
        var window = RequireWindow();
        var attempt = _attempt ?? throw ElectronErrors.InvalidState("a screenshot is taken inside a test");
        return await Budgets
            .WithBudgetAsync(operation, "screenshot", async _ =>
            {
                var artifactNumber = Interlocked.Increment(ref _artifactCounter);
                return await Capture
                    .ScreenshotFileAsync(
                        _devtools,
                        window,
                        ArtifactsDirOf(attempt),
                        Capture.ScreenshotName(artifactNumber, label),
                        () => LeftApp(window),
                        options
                    )
                    .ConfigureAwait(false);
            })
            .ConfigureAwait(false);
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
        var recordingNumber = Interlocked.Increment(ref _recordings);
        var name = recordingNumber == 1 ? "video" : $"video-part{recordingNumber}";
        // Never pixels of a local file outside the app's directory, as no screenshot is.
        var recorder = new Recorder(ffmpeg, ArtifactsDirOf(attempt), $"video/{name}.webm", page =>
            FileBound.OutsideApp(page.Url(), _app.AppDirectory) is null
        );
        _recorder = recorder;
        recorder.Follow(_windowList.Current()?.Page);
    }

    /// <summary>Ends the recording and returns its files. Upstream's <c>stopVideo</c>.</summary>
    public async Task<IReadOnlyList<VideoSegment>> StopVideoAsync()
    {
        var recorder = _recorder;
        _recorder = null;
        return recorder is null ? [] : [.. await recorder.StopAsync().ConfigureAwait(false)];
    }

    // --- helpers ---

    /// <summary>The observation the session returns for a snapshot: .NET-only adapter, the port's session speaks <see cref="Observation"/> where upstream's engine returns the snapshot.</summary>
    public static Observation ToObservation(EngineSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return new Observation
        {
            Route = snapshot.Location ?? "",
            Location = snapshot.Location,
            Tabs = snapshot.Tabs,
            Roots = [snapshot.Root],
            Truncated = snapshot.Truncated,
            KeyboardVisible = snapshot.KeyboardVisible,
            Viewport = new TraceViewport(snapshot.Viewport.Width, snapshot.Viewport.Height),
            Pixels = snapshot.Pixels is { } pixels
                ? new EngineScreenshot(pixels.Data, pixels.Scale, snapshot.MaskedRegionCount, pixels.Scroll)
                : null,
            MaskedRegionCount = snapshot.Pixels is null ? snapshot.MaskedRegionCount : null,
        };
    }

    /// <summary>Where the attempt's artifacts go: its own directory, else one the surface made for the attempt. .NET-only: the start options may name none.</summary>
    private string ArtifactsDirOf(EngineStartOptions attempt) =>
        attempt.ArtifactsDir
        ?? _ownedArtifactsDir
        ?? throw ElectronErrors.InvalidState("the attempt has no artifacts directory: no attempt is running");

    private static EngineDoctorStatus Status(string status) =>
        status switch
        {
            "pass" => EngineDoctorStatus.Pass,
            "warn" => EngineDoctorStatus.Warn,
            _ => EngineDoctorStatus.Fail,
        };

    private static EngineException Crashed() =>
        ElectronErrors.InvalidState(
            "the window's renderer crashed: reload it from the main process with electron.evaluate, or restart the app"
        );

    /// <summary>The time a quit or a launch of an operation may spend.</summary>
    private static TimeSpan BudgetOf(OperationContext operation) => operation.Timeout ?? Time.Unbounded;

    private static TimeSpan Min(TimeSpan first, TimeSpan second) => first <= second ? first : second;

    private static TimeSpan Max(TimeSpan first, TimeSpan second) => first >= second ? first : second;

    private static long Milliseconds(TimeSpan time) => (long)time.TotalMilliseconds;

    /// <summary>Removes a directory, retried: Chromium's helper processes can still be closing their files in it.</summary>
    private static async Task RemoveDirectoryAsync(string directory, CancellationToken signal)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                Directory.Delete(directory, true);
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
                    return;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(100), signal).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Runs a wait's trigger, test code, within the wait's deadline, and returns how long it took. A trigger still running at the deadline fails
    /// the wait and is left to finish on its own; its error, before then, is its own. Upstream's <c>runTrigger</c>.
    /// </summary>
    private static async Task<long> RunTriggerAsync(
        Func<Task> trigger,
        Deadline deadline,
        string api,
        OperationContext operation
    )
    {
        var started = TimeProvider.System.GetTimestamp();
        // A step cancelled before its trigger runs never runs it; one cancelled while it runs ends then, as cancelled, not at
        // its timeout.
        await Timing
            .RaceAbortAsync(
                () =>
                {
                    // Test code: a trigger that does not return its promise returns none.
                    var running = Task.Run(async () =>
                    {
                        await trigger().ConfigureAwait(false);
                        return true;
                    });
                    _ = running.ContinueWith(
                        static task => _ = task.Exception,
                        CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted,
                        TaskScheduler.Default
                    );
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
        return (long)TimeProvider.System.GetElapsedTime(started).TotalMilliseconds;
    }

    [GeneratedRegex(@"[^A-Za-z0-9._-]+", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex SafeName();
}

/// <summary>A download <c>electron.waitForDownload</c> finished: where it was copied to, relative to the attempt's artifacts and absolute, and the name it was offered under.</summary>
/// <param name="Path">Relative to the attempt's artifacts.</param>
/// <param name="AbsolutePath">The file's full path.</param>
/// <param name="SuggestedFilename">The name the server or the link gave it.</param>
public sealed record DownloadedFile(string Path, string AbsolutePath, string SuggestedFilename);
