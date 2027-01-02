// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Engine.Cdp;
using E2E.Engine.InPage;
using E2E.Internal;
using CdpSession = E2E.Engine.Cdp.Session;

namespace E2E.Electron;

/// <summary>What a launch reads from the run and the attempt. Upstream's <c>LaunchSetup</c>.</summary>
/// <param name="Executable">The binary to start.</param>
/// <param name="ProjectRoot">The directory the paths the target names are relative to.</param>
/// <param name="App">The app the target declares.</param>
/// <param name="Env">The run's environment, of which the app gets a few variables.</param>
/// <param name="UserDataDir">The attempt's own user-data directory.</param>
/// <param name="Attempt">The attempt the app logs to.</param>
/// <param name="Extra">What <c>app.open()</c> added for this launch, over the target's arguments and the engine's <c>env</c>.</param>
public sealed record LaunchSetup(
    string Executable,
    string ProjectRoot,
    EngineAppInfo App,
    IReadOnlyDictionary<string, string?> Env,
    string UserDataDir,
    EngineAttemptContext Attempt,
    LaunchExtra? Extra = null
);

/// <summary>The arguments and variables one launch adds to the target's own. Upstream's <c>LaunchExtra</c>.</summary>
/// <param name="Args">Arguments after the target's.</param>
/// <param name="Env">Variables over the engine's <c>env</c>.</param>
/// <param name="Cwd">The directory the process starts in, over the engine's <c>cwd</c>.</param>
public sealed record LaunchExtra(
    IReadOnlyList<string> Args,
    IReadOnlyDictionary<string, string> Env,
    string? Cwd = null
);

/// <summary>A download the app started: the name the server or the link gave it, where it is saved, and Electron's state for it. Upstream's <c>AppDownload</c>.</summary>
/// <param name="Filename">The name the server or the link gave it.</param>
/// <param name="Path">Where it is saved.</param>
/// <param name="State"><c>progressing</c>, <c>completed</c>, <c>cancelled</c> or <c>interrupted</c>.</param>
public sealed record AppDownload(string Filename, string Path, string State);

/// <summary>
/// The running app: one launch of the Electron binary, the page targets it opens attached and registered as windows, its main process reached
/// over the inspector when it has one, and a quit that ends it within a budget. Launches and quits run one at a time. Port of upstream's
/// <c>app-process.ts</c>.
/// </summary>
internal sealed partial class AppProcess
{
    /// <summary>
    /// Lines of each kind a launch holds until it ends, the oldest of each dropped first: uncaught errors, console errors and warnings, the rest,
    /// and the browser's own lines apart, as <c>app.Logs</c> and <c>app.Errors</c> keep them, so chatter never pushes an error out. Upstream's
    /// <c>HELD_LOG_LIMIT</c>.
    /// </summary>
    private const int HeldLogLimit = 500;

    /// <summary>
    /// Characters the lines of each kind a launch holds may add up to, the oldest dropped first but the newest always kept. Core cuts each field
    /// only once it has the line, after redaction, so a held line is as long as the app logged it. Upstream's <c>HELD_LOG_CHARS</c>.
    /// </summary>
    private const int HeldLogChars = 1_048_576;

    /// <summary>How long the app gets to close itself when its data is thrown away anyway: a <c>beforeunload</c> handler would otherwise hold every test end for the full budget. Upstream's <c>DISCARD_CLOSE_MS</c>.</summary>
    public static readonly TimeSpan DiscardCloseTime = TimeSpan.FromSeconds(1);

    /// <summary>How long it gets when <c>app.restart()</c> keeps its data: time to flush it. Upstream's <c>RESTART_CLOSE_MS</c>.</summary>
    public static readonly TimeSpan RestartCloseTime = TimeSpan.FromSeconds(5);

    /// <summary>How long the main process gets to answer a question whose answer is optional.</summary>
    private static readonly TimeSpan AnswerTime = TimeSpan.FromMilliseconds(500);

    /// <summary>How long a killed app gets to exit, and let go of its files, before its data is deleted.</summary>
    private static readonly TimeSpan ExitWaitTime = TimeSpan.FromSeconds(2);

    /// <summary>How long of the exit wait an app that would not quit gets to write its data and exit on its own. Upstream's <c>FORCE_EXIT_MS</c>.</summary>
    private static readonly TimeSpan ForceExitTime = TimeSpan.FromSeconds(1);

    /// <summary>How long a failed launch waits for each answer it asks the app for, to say why it failed.</summary>
    private static readonly TimeSpan FailureAnswerTime = TimeSpan.FromMilliseconds(250);

    /// <summary>What a failed launch keeps of its time to say why and end the app: the main process and its ready state asked, then the app killed and its exit waited for as long again.</summary>
    private static readonly TimeSpan FailureReportTime = FailureAnswerTime * 3;

    /// <summary>How long setting the downloads directory may take of a launch's budget.</summary>
    private static readonly TimeSpan DownloadsSetupTime = TimeSpan.FromSeconds(2);

    /// <summary>Replaces what <see cref="EvaluateAsync"/> asks the main process. .NET-only: upstream's integration test replaces <c>app.evaluate</c> with <c>vi.spyOn</c>.</summary>
    internal Func<string, object?, Task<object?>>? EvaluateHook { get; set; }

    /// <summary>How long a pointer gesture can wait for an optional window visibility check. Upstream's <c>VISIBILITY_MS</c>.</summary>
    private static readonly TimeSpan VisibilityTime = TimeSpan.FromMilliseconds(25);

    /// <summary>How long reading a window's OS title may take.</summary>
    private static readonly TimeSpan TitleTime = TimeSpan.FromSeconds(1);

    /// <summary>How long a launch waits for its first window to draw a frame: a window that never draws must not hang it. Upstream's <c>FIRST_FRAME_MS</c>.</summary>
    private static readonly TimeSpan FirstFrameTime = TimeSpan.FromSeconds(1);

    /// <summary>How long connecting to the main process's inspector may take.</summary>
    private static readonly TimeSpan InspectorConnectTime = TimeSpan.FromSeconds(5);

    /// <summary>How long after its first window loaded an app may still open its inspector. Node prints the inspector's address before it runs the app's code, so an app with a window and no address will never print one.</summary>
    private static readonly TimeSpan InspectorGraceTime = TimeSpan.FromMilliseconds(500);

    /// <summary>How many of the app's last stderr lines a failed launch quotes.</summary>
    private const int QuotedStderrLines = 20;

    /// <summary>The longest stderr line a launch failure quotes, in characters.</summary>
    private const int QuotedLineChars = 500;

    private const string WebviewUnfocused =
        "keyboard input to this screen goes through its <webview> element, and that element did not take focus in the window that holds it, so the keys would reach another element";

    private const string NoInspector =
        "the app's main process opened no inspector, so app.evaluate and context.waitForDownload cannot run in it and windows are known by their document titles only: a packaged app built with the EnableNodeCliInspectArguments fuse off ignores --inspect";

    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web);

    private readonly ResolvedElectronOptions _options;
    private readonly Windows _windows;
    private readonly DialogRouter _dialogs;
    private readonly object _gate = new();
    private RunningApp? _app;
    private string? _exit;

    /// <summary>The exit of an app a failed launch killed, which the next quit waits for.</summary>
    private Task<ProcessExit>? _exiting;

    private Task _queue = Task.CompletedTask;

    /// <summary>Creates the app process of one surface.</summary>
    public AppProcess(ResolvedElectronOptions options, Windows windows, DialogRouter dialogs)
    {
        _options = options;
        _windows = windows;
        _dialogs = dialogs;
    }

    /// <summary>.NET-only: what a test reloads a guest with instead of the main process. Upstream's unit test spies on <c>reloadGuest</c>.</summary>
    internal Func<PageTarget, Action, Task>? ReloadGuestOverride { get; set; }

    /// <summary>.NET-only: what a test quits the app with instead of the real quit. Upstream's tests assign <c>app.quit</c> a mock.</summary>
    internal Func<TimeSpan, TimeSpan, Task>? QuitOverride { get; set; }

    /// <summary>.NET-only: what a test launches the app with instead of the real launch. Upstream's tests assign <c>app.launch</c> a mock.</summary>
    internal Func<LaunchSetup, OperationContext, Budget, Task>? LaunchOverride { get; set; }

    /// <summary>The Electron and Chromium versions the last launch reported; null before the app first launched. Upstream's <c>versions</c> of the surface.</summary>
    public IReadOnlyDictionary<string, string>? Versions { get; private set; }

    private const string QuittingBinding = "__e2eQuitting";

    /// <summary>How long a poll for a quit under way waits between answers.</summary>
    private static readonly TimeSpan QuitPollTime = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Waits while the running app quits on its own, within the budget: it ends the wait when the app exits, or when the app or one of its
    /// windows vetoes the quit. An app that cannot say, as one that opened no inspector, is not waited for. Upstream's <c>waitForPendingExit</c>.
    /// </summary>
    public async Task WaitForPendingExitAsync(Budget budget)
    {
        ArgumentNullException.ThrowIfNull(budget);
        var app = App;
        if (app is null)
        {
            return;
        }

        var main = await app.Main.ConfigureAwait(false);
        if (main is not null)
        {
            await Task.WhenAll(_windows.Open().Select(window => ClosingAsync(app, window.Page, budget)))
                .ConfigureAwait(false);
        }

        await WaitForPendingExitAsync(
                app.Quit,
                main is null ? null : () => main.EvaluateAsync(QuittingScript, null),
                app.Process.Exited,
                () => ReferenceEquals(App, app),
                () => AwaitGoneAsync(app),
                budget
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// The loop of <see cref="WaitForPendingExitAsync(Budget)"/> over what it reads of the app. .NET-only: a seam so a test can stand in for
    /// the app (upstream's tests set <c>app.app</c> to a stand-in). <paramref name="evaluate"/> asks the main process, and is null when the
    /// app has none.
    /// </summary>
    internal static async Task WaitForPendingExitAsync(
        PendingExit quit,
        Func<Task<object?>>? evaluate,
        Task exited,
        Func<bool> current,
        Func<Task> gone,
        Budget budget
    )
    {
        ArgumentNullException.ThrowIfNull(quit);
        ArgumentNullException.ThrowIfNull(exited);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(gone);
        ArgumentNullException.ThrowIfNull(budget);
        if (evaluate is null)
        {
            await gone().ConfigureAwait(false);
            return;
        }

        var ended = exited.ContinueWith(static _ => true, TaskScheduler.Default);
        while (current())
        {
            budget.Check();
            int noticed;
            lock (quit.NoticeGate)
            {
                noticed = quit.Notices;
            }

            var probe = ProbeQuittingAsync(evaluate);
            // Raced against the exit: a probe that loses, or gets no answer in time, stays unread, its failure absorbed.
            Ignore(probe);
            var within = Min(AnswerTime, budget.Deadline.Remaining(budget.Clock.GetUtcNow()));
            var answered = await Budgets
                .AnswerWithinAsync(Task.WhenAny(probe, exited), within, budget.Clock)
                .ConfigureAwait(false);
            if (ReferenceEquals(answered, exited))
            {
                break;
            }
            else if (answered is not null)
            {
                var quitting = await probe.ConfigureAwait(false);
                lock (quit.NoticeGate)
                {
                    // A notice that came after the question was sent is the newer answer.
                    if (quit.Notices == noticed)
                    {
                        quit.Quitting = quitting;
                    }
                }
            }

            if (!quit.Quitting)
            {
                break;
            }

            var polled = await Budgets
                .AnswerWithinAsync(
                    ended,
                    Min(QuitPollTime, budget.Deadline.Remaining(budget.Clock.GetUtcNow())),
                    budget.Clock
                )
                .ConfigureAwait(false);
            if (polled)
            {
                break;
            }
        }

        await gone().ConfigureAwait(false);
        budget.Check();
    }

    /// <summary>The exit is seen by the process first: the app is let go of a moment later. .NET-only: the exit is handled on its own task.</summary>
    private static async Task AwaitGoneAsync(RunningApp app)
    {
        if (app.Gone is { } gone && app.Process.Ended is not null)
        {
            await Budgets
                .AnswerWithinAsync(gone.ContinueWith(static _ => true, TaskScheduler.Default), AnswerTime)
                .ConfigureAwait(false);
        }
    }

    // Answered once the main process finished the task it is in: one that closed a window may call app.quit() later in it.
    private const string QuittingScript =
        "() => new Promise((resolve) => setImmediate(() => resolve(Reflect.get(globalThis, Symbol.for('e2e.quitting')) === true)))";

    /// <summary>
    /// Waits for a window whose page already closed itself to be gone, or for the app to exit: the tap that closed it returns before the
    /// app hears of it. A <c>&lt;webview&gt;</c> guest its host keeps is not waited for. Upstream's <c>closing</c>.
    /// </summary>
    private static async Task ClosingAsync(RunningApp app, PageTarget page, Budget budget)
    {
        TimeSpan Left() => budget.Deadline.Remaining(budget.Clock.GetUtcNow());
        // Armed first: the window may be gone between the questions and the wait.
        var gone = page.NextAsync(PageEvent.Close);

        async Task<bool?> ClosedAsync()
        {
            try
            {
                var response = await page
                    .Session.SendAsync("Runtime.evaluate", new { expression = "window.closed", returnByValue = true })
                    .ConfigureAwait(false);
                return response.GetProperty("result").TryGetProperty("value", out var value)
                    && value.ValueKind == JsonValueKind.True;
            }
            catch (Exception cause) when (ElectronErrors.ClosedWindow(cause))
            {
                return true;
            }
        }

        async Task<bool?> GuestAsync()
        {
            try
            {
                var response = await app
                    .Process.Browser.Root.SendAsync("Target.getTargetInfo", new { targetId = page.TargetId })
                    .ConfigureAwait(false);
                return response.GetProperty("targetInfo").GetProperty("type").GetString() == "webview";
            }
#pragma warning disable CA1031 // Upstream's rejection handler takes any failure: a target that is gone is no guest.
            catch (Exception cause) when (cause is not OperationCanceledException)
#pragma warning restore CA1031
            {
                System.Diagnostics.Debug.WriteLine(cause.Message);
                return false;
            }
        }

        var closed = await Budgets
            .AnswerWithinAsync(ClosedAsync(), Min(AnswerTime, Left()), budget.Clock)
            .ConfigureAwait(false);
        if (closed != true || page.IsClosed())
        {
            return;
        }

        var guest = await Budgets
            .AnswerWithinAsync(GuestAsync(), Min(AnswerTime, Left()), budget.Clock)
            .ConfigureAwait(false);
        if (guest != false || page.IsClosed())
        {
            return;
        }

        await Budgets
            .AnswerWithinAsync(Task.WhenAny(gone, app.Process.Exited), Left(), budget.Clock)
            .ConfigureAwait(false);
    }

    /// <summary>Whether the main process says a quit is under way; a window that closed under the question says so too.</summary>
    private static async Task<bool> ProbeQuittingAsync(Func<Task<object?>> evaluate)
    {
        try
        {
            var answer = await evaluate().ConfigureAwait(false);
            return answer is true or JsonElement { ValueKind: JsonValueKind.True };
        }
        catch (Exception cause) when (ElectronErrors.ClosedWindow(cause))
        {
            return true;
        }
    }

    /// <summary>Whether an app is running.</summary>
    public bool Running => RunningOverride ?? App is not null;

    /// <summary>.NET-only: what a test reports as running instead of the launched app. Upstream's tests spy on <c>app.running</c>.</summary>
    internal bool? RunningOverride { get; set; }

    private RunningApp? App
    {
        get
        {
            lock (_gate)
            {
                return _app;
            }
        }
        set
        {
            lock (_gate)
            {
                _app = value;
            }
        }
    }

    /// <summary>
    /// The app's environment: the few variables of the run's that a process needs to start and draw, and the locale's <c>LC_*</c>, with each of
    /// <paramref name="layers"/> over them in turn: the engine's <c>env</c> option, then a test's own. The rest of the run's environment stays
    /// with the runner: it holds provider keys and tokens, and an app can log or upload what it is given. Never <c>ELECTRON_RUN_AS_NODE</c>,
    /// which would start the binary as plain Node.js, nor <c>NODE_OPTIONS</c>. Upstream's <c>launchEnv</c>.
    /// </summary>
    public static Dictionary<string, string> LaunchEnv(
        IReadOnlyDictionary<string, string?> runEnv,
        IEnumerable<IReadOnlyDictionary<string, string>> layers,
        string? platform = null
    )
    {
        ArgumentNullException.ThrowIfNull(runEnv);
        ArgumentNullException.ThrowIfNull(layers);
        platform ??= NodePlatform.Current;
        var env = new Dictionary<string, string>(StringComparer.Ordinal);

        // Windows reads a variable's name in any case: a later layer's `path` replaces an earlier `PATH`, never sits beside it.
        void Set(string key, string value)
        {
            if (platform == "win32")
            {
                foreach (
                    var known in env
                        .Keys.Where(name => name != key && string.Equals(name, key, StringComparison.OrdinalIgnoreCase))
                        .ToList()
                )
                {
                    env.Remove(known);
                }
            }

            env[key] = value;
        }

        foreach (var (key, value) in runEnv)
        {
            var name = key.ToUpperInvariant();
            if (
                value is not null
                && ValidEnvName(key)
                && (InheritedEnv.Contains(name) || name.StartsWith("LC_", StringComparison.Ordinal))
            )
            {
                Set(key, value);
            }
        }

        foreach (var layer in layers)
        {
            foreach (var (key, value) in layer)
            {
                if (ValidEnvName(key) && !ElectronOptionsResolver.RefusedEnv.Contains(key.ToUpperInvariant()))
                {
                    Set(key, value);
                }
            }
        }

        return env;
    }

    /// <summary>Why nothing can be read or run: the app quit on its own during the test, or was never opened.</summary>
    public Exception NotRunning()
    {
        string? exit;
        lock (_gate)
        {
            exit = _exit;
        }

        return ElectronErrors.InvalidState(
            exit is null
                ? "the app is not running: open it with app.open()"
                : $"the app quit on its own{(exit == "" ? "" : $" {exit}")}: open it again with app.open() or app.restart()"
        );
    }

    /// <summary>
    /// Runs a launch or a quit after the ones before it: <c>app.open()</c> and <c>app.restart()</c> that overlap would each start a main
    /// process, and only one is tracked. Upstream's <c>serialized</c>.
    /// </summary>
    public Task<T> SerializedAsync<T>(Func<Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        lock (_gate)
        {
            var run = AfterAsync(_queue, work);
            _queue = Swallow(run);
            return run;
        }
    }

    /// <summary>Quits the running app, if any: a graceful quit within <paramref name="grace"/> and the budget, then its process tree killed. Upstream's <c>quit</c>.</summary>
    /// <param name="budget">What the quit may spend.</param>
    /// <param name="grace">How long the app gets to quit on its own.</param>
    /// <param name="exitWait">How long a killed app gets to exit. Default: two seconds.</param>
    public async Task QuitAsync(TimeSpan budget, TimeSpan grace, TimeSpan? exitWait = null)
    {
        if (QuitOverride is { } quit)
        {
            await quit(budget, grace).ConfigureAwait(false);
            return;
        }

        var wait = exitWait ?? ExitWaitTime;
        // A failed launch waited only briefly for the app it killed: its files in the user-data directory, removed after
        // this quit, are let go of first.
        Task<ProcessExit>? exiting;
        RunningApp? app;
        lock (_gate)
        {
            exiting = _exiting;
            _exiting = null;
            app = _app;
            _app = null;
            _exit = null;
        }

        if (exiting is not null)
        {
            await Budgets.AnswerWithinAsync(exiting, ExitWaitTime).ConfigureAwait(false);
        }

        _windows.Clear();
        if (app is null)
        {
            return;
        }

        await StopAsync(app, budget < grace ? budget : grace, wait).ConfigureAwait(false);
        if (app.Process.Ended is null && wait < ExitWaitTime)
        {
            lock (_gate)
            {
                _exiting = app.Process.Exited;
            }
        }
    }

    /// <summary>
    /// Launches the app on the attempt's user-data directory and waits for its first window to load, all within one budget:
    /// <paramref name="budget"/> when the operation did other work before the launch, such as quitting the app. Upstream's <c>launch</c>.
    /// </summary>
    public async Task LaunchAsync(LaunchSetup setup, OperationContext operation, Budget? budget = null)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(operation);
        using var owned = budget is null ? new Budget(operation, "app.open") : null;
        budget ??= owned!;
        if (LaunchOverride is { } launch)
        {
            await launch(setup, operation, budget).ConfigureAwait(false);
            return;
        }

        // One budget for the whole launch, ending a little before the operation does so the launch reports why it failed
        // rather than the operation timing out; each phase gets what the ones before it left.
        // An operation cancelled, or out of time after the quit before it, starts no app.
        budget.Check();
        // A failed launch then asks the app why and quits it: that is left out of the launch's own time, up to half of it.
        // With under 1.5 s left, half is less than the report can take, so a very short launch can still end in TEST_TIMEOUT.
        var available = budget.Waits.Remaining(budget.Clock.GetUtcNow());
        var reserved = FailureReportTime < available / 2 ? FailureReportTime : available / 2;
        var timeout = Max(TimeSpan.FromMilliseconds(1), available - reserved);
        var deadline = new Deadline(timeout, budget.Clock);
        RunningApp app;
        Action launched;
        Task attached;
        var opened = false;
        try
        {
            (app, launched, attached) = Start(setup);
        }
        catch (Exception cause)
        {
            // The operating system refused the binary outright, before any process existed.
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"could not launch {setup.Executable}: {cause.Message}",
                retryable: false,
                cause
            );
        }

        App = app;
        var quitEarly = QuitEarlyAsync(app.Process);
        Ignore(quitEarly);
        var unattached = UnattachedAsync(attached);
        Ignore(unattached);
        try
        {
            // Any window counts, not the first one opened: a splash screen may close, or never finish loading, before the app's real window is there.
            List<PageTarget> Open() => [.. _windows.Open().Select(window => window.Page)];
            Task<PageTarget> WindowAsync() =>
                Timing.RaceAbortAsync(
                    async () =>
                        await RaceAsync(
                                LoadedAsync(app, Open, deadline, budget.Clock, operation.Signal),
                                AsPage(quitEarly),
                                unattached
                            )
                            .ConfigureAwait(false),
                    operation.Signal,
                    "waiting for the first window to load"
                );
            var first = await WindowAsync().ConfigureAwait(false);
            opened = true;
            // Still inside the launch: an app that quits here, or a caller that stopped waiting, fails it. A window that loaded
            // as the wait for one ran out still gets the operation's time to connect its main process and place its downloads:
            // with none left, an app with an inspector would be taken for one with none, and save downloads where it likes.
            TimeSpan Left() => Max(TimeSpan.FromMilliseconds(1), budget.Waits.Remaining(budget.Clock.GetUtcNow()));
            await Timing
                .RaceAbortAsync(
                    () =>
                    {
                        var setUp = SetUpAsync(app, setup, Left);
                        Ignore(setUp);
                        Ignore(quitEarly);
                        return Task.WhenAny(setUp, quitEarly).Unwrap();
                    },
                    operation.Signal,
                    "setting up the app"
                )
                .ConfigureAwait(false);
            // A splash screen can close while the app is set up: the launch ends on a window that is there.
            do
            {
                while (first.IsClosed())
                {
                    first = await WindowAsync().ConfigureAwait(false);
                }

                var shown = first;
                await Timing
                    .RaceAbortAsync(
                        () =>
                        {
                            var ready = InputReadyAsync(shown, deadline, budget.Clock, Left);
                            Ignore(ready);
                            Ignore(quitEarly);
                            return Task.WhenAny(ready, quitEarly).Unwrap();
                        },
                        operation.Signal,
                        "waiting for the first window to run its scripts and draw"
                    )
                    .ConfigureAwait(false);
            } while (first.IsClosed());

            // The window that loaded is the one read, not one still on its way.
            _windows.StartOn(_windows.Show(Open().IndexOf(first)));
        }
        catch (Exception cause)
        {
            // Read before the engine's own quit, which ends the process too.
            var exited = app.Process.Ended;
            bool? ready = null;
            var stuck = 0;
            List<string> failed = [];
            try
            {
                var main = exited is null
                    ? await Budgets.AnswerWithinAsync(app.Main, FailureAnswerTime).ConfigureAwait(false)
                    : null;
                // Electron can stall before its ready event on a loaded machine; say so rather than blame the app's window.
                ready = await ReadyAsync(main).ConfigureAwait(false);
                stuck = app.Pages.Values.Count(page => !_windows.Has(page));
                failed = [.. _windows.Open().Select(window => window.Page.UnreachableUrl).OfType<string>().Distinct()];
            }
            finally
            {
                // Killed, with no graceful quit and only a moment's wait for its exit: an app that failed to launch has nothing to
                // save, and the time is the report's. The next quit waits for the rest.
                await QuitAsync(TimeSpan.Zero, TimeSpan.Zero, FailureAnswerTime).ConfigureAwait(false);
            }

            // Exit can precede the last line on stderr. Leave time to report the known exit even if a helper holds the pipe open.
            if (exited is not null && !budget.Waits.Expired(budget.Clock.GetUtcNow()))
            {
                await Budgets
                    .AnswerWithinAsync(app.Process.Exited, budget.Waits.Remaining(budget.Clock.GetUtcNow()))
                    .ConfigureAwait(false);
            }

            if (cause is EngineException)
            {
                throw;
            }

            throw LaunchError(setup, app.Process, new Seen(exited, ready, stuck, failed, timeout, opened), cause);
        }
        finally
        {
            launched();
        }
    }

    /// <summary>Runs a function in the app's main process; a failure is the function's own unless the app quit under it. Upstream's <c>evaluate</c>.</summary>
    /// <param name="function">The source of a function expression taking the main process's <c>electron</c> module and <paramref name="arg"/>.</param>
    /// <param name="arg">The argument, as JSON.</param>
    public async Task<object?> EvaluateAsync(string function, object? arg)
    {
        if (EvaluateHook is { } hook)
        {
            return await hook(function, arg).ConfigureAwait(false);
        }

        var app = App ?? throw NotRunning();
        var main = await MainOfAsync(app).ConfigureAwait(false);
        try
        {
            return await main.EvaluateAsync(function, arg).ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            // An app that exits under the function fails it before its exit is seen: wait for that a moment. Only then:
            // the function's own error is reported at once.
            var exiting =
                ReferenceEquals(App, app)
                && (
                    ElectronErrors.ClosedWindow(cause)
                    || cause.Message.Contains("Execution context was destroyed", StringComparison.Ordinal)
                );
            if (exiting)
            {
                await Budgets.AnswerWithinAsync(app.Process.Exited, AnswerTime).ConfigureAwait(false);
            }

            if (!ReferenceEquals(App, app))
            {
                throw new EngineException(
                    EngineErrorCodes.InvalidState,
                    "the app quit while app.evaluate ran",
                    retryable: false,
                    cause
                );
            }

            if (cause is not EvaluateException)
            {
                throw;
            }

            // Its message is the test's, never read for a pattern.
            throw new TestException("EVALUATE_FAILED", $"app.evaluate: {cause.Message}", cause);
        }
    }

    /// <summary>.NET-only: what a test lists downloads through instead of the main process. Upstream's tests assign <c>app.downloads</c>.</summary>
    internal Func<Task<IReadOnlyList<AppDownload>>>? DownloadsHook { get; set; }

    /// <summary>Every download the app started since it launched, in order, each as it stands now. Upstream's <c>downloads</c>.</summary>
    public async Task<IReadOnlyList<AppDownload>> DownloadsAsync()
    {
        if (DownloadsHook is { } hook)
        {
            return await hook().ConfigureAwait(false);
        }

        var app = App ?? throw NotRunning();
        var main = await MainOfAsync(app).ConfigureAwait(false);
        var result = await main.EvaluateAsync("() => globalThis.e2eDownloads ?? []", null).ConfigureAwait(false);
        return result is JsonElement list ? list.Deserialize<List<AppDownload>>(s_json) ?? [] : [];
    }

    /// <summary>The page can report visible even when its native window was opened with show: false. Upstream's <c>windowVisible</c>.</summary>
    public async Task<bool> WindowVisibleAsync(PageTarget page)
    {
        ArgumentNullException.ThrowIfNull(page);
        // Only a confirmed visible window can skip the gesture's temporary drawing request.
        var visible = await Budgets
            .AnswerWithinAsync(EvaluateAsync(WindowVisibleScript, page.TargetId), VisibilityTime)
            .ConfigureAwait(false);
        return visible is JsonElement { ValueKind: JsonValueKind.True };
    }

    /// <summary>The OS window title of a page's <c>BrowserWindow</c>, read in the main process; null for a view, or when the app does not answer. Upstream's <c>windowTitle</c>.</summary>
    public async Task<string?> WindowTitleAsync(PageTarget page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var app = App;
        var main = app is null ? null : await Budgets.AnswerWithinAsync(app.Main, TitleTime).ConfigureAwait(false);
        if (main is null)
        {
            return null;
        }

        var title = await Budgets
            .AnswerWithinAsync(main.EvaluateAsync(OsWindowTitle, page.TargetId), TitleTime)
            .ConfigureAwait(false);
        return title is JsonElement { ValueKind: JsonValueKind.String } text ? text.GetString() : null;
    }

    /// <summary>
    /// The OS window title of a page's <c>BrowserWindow</c>, as <see cref="WindowTitleAsync"/> reads it, but waited for as long as the caller
    /// waits: "" only when the app answered with none (a view, or an app with no main-process inspector), never because it answered late.
    /// Upstream's <c>answeredWindowTitle</c>.
    /// </summary>
    public async Task<string> AnsweredWindowTitleAsync(PageTarget page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var app = App ?? throw NotRunning();
        var main = await app.Main.ConfigureAwait(false);
        if (main is null)
        {
            return "";
        }

        var title = await main.EvaluateAsync(OsWindowTitle, page.TargetId).ConfigureAwait(false);
        return title is JsonElement { ValueKind: JsonValueKind.String } text ? text.GetString() ?? "" : "";
    }

    /// <summary>The id of the running app's main process, which owns its menu bar and its OS windows. Upstream's <c>pid</c>.</summary>
    public int Pid()
    {
        var pid = App?.Process.Pid;
        if (pid is null)
        {
            throw NotRunning();
        }

        return pid.Value;
    }

    /// <summary>
    /// The OS window id of the <c>BrowserWindow</c> that shows a page, as the native driver names windows (the window server's id
    /// on macOS), read in the main process; null for a page in no window of its own. Upstream's <c>osWindowId</c>.
    /// </summary>
    public async Task<string?> OsWindowIdAsync(PageTarget page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var app = App ?? throw NotRunning();
        var main = await MainOfAsync(app).ConfigureAwait(false);
        var source = await main.EvaluateAsync(MediaSourceId, page.TargetId).ConfigureAwait(false);
        return source is JsonElement { ValueKind: JsonValueKind.String } text ? OsWindowIdOf(text.GetString()) : null;
    }

    /// <summary>The window id a media source id names (<c>window:&lt;id&gt;:&lt;index&gt;</c>), or null when it names none. Upstream's <c>/^window:(\\d+):/</c>.</summary>
    private static string? OsWindowIdOf(string? source)
    {
        if (source is null || !source.StartsWith("window:", StringComparison.Ordinal))
        {
            return null;
        }

        var rest = source[7..];
        var colon = rest.IndexOf(':');
        if (colon <= 0 || !rest[..colon].All(char.IsAsciiDigit))
        {
            return null;
        }

        return rest[..colon];
    }

    /// <summary>
    /// Keys typed on a page whose <c>&lt;webview&gt;</c> has focus go to the guest only once the element is focused again: a focus a tap
    /// moved there from the window leaves them with the host page. Upstream's <c>refocusWebview</c>.
    /// </summary>
    public async Task RefocusWebviewAsync(PageTarget page, Action check)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(check);
        if (App?.Pages.Values.Any(each => each.IsGuest()) != true)
        {
            return;
        }

        check();
        var response = await page
            .Session.SendAsync("Runtime.evaluate", new { expression = $"({RefocusWebview})()", returnByValue = true })
            .ConfigureAwait(false);
        if (
            response.GetProperty("result").TryGetProperty("value", out var taken)
            && taken.ValueKind == JsonValueKind.False
        )
        {
            throw ElectronErrors.NotActionable(WebviewKeysLost);
        }
    }

    /// <summary>Reloads a <c>&lt;webview&gt;</c> guest alone: <c>Page.reload</c> on its session would reload the page that holds it. Upstream's <c>reloadGuest</c>.</summary>
    public async Task ReloadGuestAsync(PageTarget page, Action check)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(check);
        if (ReloadGuestOverride is { } reload)
        {
            await reload(page, check).ConfigureAwait(false);
            return;
        }

        var app = App ?? throw NotRunning();
        var main = await Budgets.AnswerWithinAsync(app.Main, AnswerTime).ConfigureAwait(false);
        check();
        if (main is null)
        {
            await page
                .Session.SendAsync("Runtime.evaluate", new { expression = "location.reload()" })
                .ConfigureAwait(false);
            return;
        }

        await main.EvaluateAsync(ReloadContents, page.TargetId).ConfigureAwait(false);
    }

    /// <summary>
    /// Gives a <c>&lt;webview&gt;</c> guest the keyboard: keys sent to its session go to whatever the window that holds it has focused, so its
    /// element there is focused first. Upstream's <c>webviewFocus</c>.
    /// </summary>
    private static Func<Action, Task> WebviewFocus(RunningApp app, PageTarget guest, string? embedderId)
    {
        Task<int?>? contentsId = null;
        async Task<int?> ContentsIdAsync()
        {
            try
            {
                var main = await app.Main.ConfigureAwait(false);
                if (main is null)
                {
                    return null;
                }

                var id = await main.EvaluateAsync(ContentsIdOf, guest.TargetId).ConfigureAwait(false);
                return id is JsonElement { ValueKind: JsonValueKind.Number } number ? number.GetInt32() : null;
            }
#pragma warning disable CA1031 // Upstream's .catch(() => undefined): the guest is then found by its address.
            catch (Exception cause) when (cause is not OperationCanceledException)
#pragma warning restore CA1031
            {
                System.Diagnostics.Debug.WriteLine(cause.Message);
                return null;
            }
        }

        return async check =>
        {
            if (embedderId is null || !app.Pages.TryGetValue(embedderId, out var embedder) || embedder.IsClosed())
            {
                throw ElectronErrors.NotActionable(WebviewUnfocused);
            }

            await embedder.TakeKeyboardAsync(check).ConfigureAwait(false);
            var id = await (contentsId ??= ContentsIdAsync()).ConfigureAwait(false);
            check();
            var argument = JsonSerializer.Serialize(new { contentsId = id, url = guest.Url() });
            var response = await embedder
                .Session.SendAsync(
                    "Runtime.evaluate",
                    new { expression = $"({FocusWebview})({argument})", returnByValue = true }
                )
                .ConfigureAwait(false);
            if (
                !response.GetProperty("result").TryGetProperty("value", out var focused)
                || focused.ValueKind != JsonValueKind.True
            )
            {
                throw ElectronErrors.NotActionable(WebviewUnfocused);
            }
        };
    }

    /// <summary>Closes one window, past any <c>beforeunload</c> guard, and resolves once it is gone. Upstream's <c>closeWindow</c>.</summary>
    public async Task CloseWindowAsync(PageTarget page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var app = App ?? throw NotRunning();
        var gone = page.IsClosed() ? Task.CompletedTask : page.NextAsync(PageEvent.Close);
        var main = await Budgets.AnswerWithinAsync(app.Main, AnswerTime).ConfigureAwait(false);
        var guest = page.IsGuest();
        // The main process closes a view as well as a window; the protocol's own close is for an app with no inspector.
        var closed = false;
        if (main is not null)
        {
            try
            {
                closed =
                    await main.EvaluateAsync(
                            CloseContents,
                            new Dictionary<string, object?> { ["targetId"] = page.TargetId, ["webview"] = guest }
                        )
                        .ConfigureAwait(false)
                        is JsonElement { ValueKind: JsonValueKind.True };
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                closed = false;
            }
        }

        if (!closed)
        {
            await app
                .Process.Browser.Root.SendAsync("Target.closeTarget", new { targetId = page.TargetId })
                .ConfigureAwait(false);
        }
        else if (guest)
        {
            // A guest's own target is not reported destroyed to the session that watches windows.
            page.Emit(PageEvent.Close);
        }

        await gone.ConfigureAwait(false);
    }

    private static Task<T> AfterAsync<T>(Task before, Func<Task<T>> work) =>
        before
            .ContinueWith(_ => work(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default)
            .Unwrap();

    private static Task Swallow(Task run) =>
        run.ContinueWith(static _ => { }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);

    private static TimeSpan Max(TimeSpan first, TimeSpan second) => first >= second ? first : second;

    private static async Task QuitEarlyAsync(ElectronProcess process)
    {
        await process.Exited.ConfigureAwait(false);
        throw new InvalidOperationException("the app quit");
    }

    /// <summary>
    /// <c>Promise.race</c>, which handles what both sides reject with: <see cref="Task.WhenAny{T}(Task{T}, Task{T})"/> leaves the losing
    /// task unobserved, and the run takes a task that faults unobserved for a rejection nobody handled, which fails the test.
    /// </summary>
    private static Task<T> RaceAsync<T>(params Task<T>[] tasks)
    {
        foreach (var task in tasks)
        {
            Ignore(task);
        }

        return Task.WhenAny(tasks).Unwrap();
    }

    /// <summary>
    /// Fails once the engine cannot attach to the app's windows, with the reason; it never completes otherwise, nor for an app
    /// that closed, whose quit says why. Upstream's <c>unattached</c>.
    /// </summary>
    private static async Task<PageTarget> UnattachedAsync(Task attached)
    {
        // WhenAny waits without throwing: a closed app or connection must leave this pending, so that its quit fails the launch.
        await Task.WhenAny(attached).ConfigureAwait(false);
        if (attached.Exception?.InnerException is { } cause && !ElectronErrors.ClosedWindow(cause))
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"could not attach to the app's windows: {cause.Message}",
                retryable: false,
                cause
            );
        }

        return await new TaskCompletionSource<PageTarget>().Task.ConfigureAwait(false);
    }

    private static async Task<PageTarget> AsPage(Task quitEarly)
    {
        await quitEarly.ConfigureAwait(false);
        throw new InvalidOperationException("the app quit");
    }

    /// <summary>The first of the app's open windows, in the order they were registered (see <see cref="Windows.Open"/>), to have a parsed document: a window is read from then on.</summary>
    private static async Task<PageTarget> LoadedAsync(
        RunningApp app,
        Func<List<PageTarget>> pages,
        Deadline deadline,
        TimeProvider clock,
        CancellationToken signal
    )
    {
        try
        {
            while (!signal.IsCancellationRequested && app.Process.Ended is null)
            {
                // Arm before reading so a window that finishes parsing during another's read wakes us too.
                var changed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                app.WakeLaunch = () => changed.TrySetResult(true);
                var open = pages();
                var within = Min(AnswerTime, deadline.Remaining(clock.GetUtcNow()));
                var ready = await Task.WhenAll(open.Select(page => ParsedAsync(page, within))).ConfigureAwait(false);
                var first = open.Where((page, index) => ready[index] && !page.IsClosed() && page.UnreachableUrl is null)
                    .FirstOrDefault();
                if (first is not null)
                {
                    return first;
                }

                if (deadline.Expired(clock.GetUtcNow()))
                {
                    break;
                }

                // A busy renderer can miss a probe even after its last event.
                await Budgets
                    .AnswerWithinAsync(
                        changed.Task,
                        Min(TimeSpan.FromMilliseconds(100), deadline.Remaining(clock.GetUtcNow())),
                        clock
                    )
                    .ConfigureAwait(false);
            }

            signal.ThrowIfCancellationRequested();
            throw new InvalidOperationException("no window loaded");
        }
        finally
        {
            app.WakeLaunch = null;
        }
    }

    private static TimeSpan Min(TimeSpan first, TimeSpan second) => first <= second ? first : second;

    /// <summary>
    /// Whether the page's document has been parsed. A window starts on an empty document while its first page is on the way, and that
    /// document is done at once: the target's own address, which names the page being loaded, says the window is not there yet.
    /// </summary>
    private static async Task<bool> ParsedAsync(PageTarget page, TimeSpan within)
    {
        // A renderer that crashed or is busy never answers, and a window that closed fails the read: neither is loaded.
        var read = await Budgets
            .AnswerWithinAsync(
                page.Session.SendAsync(
                    "Runtime.evaluate",
                    new { expression = "[document.readyState, location.href]", returnByValue = true }
                ),
                within
            )
            .ConfigureAwait(false);
        if (read.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var value = read.GetProperty("result").GetProperty("value");
        var state = value[0].GetString();
        var address = value[1].GetString();
        if (address == "about:blank")
        {
            // A window held from its start attached with no address, and hears of its page only once that commits. The browser
            // already names the page it is loading.
            var info = await Budgets
                .AnswerWithinAsync(
                    page.Session.SendAsync("Target.getTargetInfo", new { targetId = page.TargetId }),
                    within
                )
                .ConfigureAwait(false);
            if (info.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            var targetInfo = info.GetProperty("targetInfo");
            string? url =
                targetInfo.TryGetProperty("url", out var urlProperty) && urlProperty.ValueKind == JsonValueKind.String
                    ? urlProperty.GetString()
                    : null;
            if (url != address)
            {
                return false;
            }
        }

        return state is "interactive" or "complete";
    }

    /// <summary>Ends an app: a graceful quit within <paramref name="grace"/>, then its process tree killed and waited for. Upstream's <c>stop</c>.</summary>
    private static async Task StopAsync(RunningApp app, TimeSpan grace, TimeSpan exitWait)
    {
        var process = app.Process;
        if (process.Ended is not null)
        {
            return;
        }

        if (grace > TimeSpan.Zero && await QuitGracefullyAsync(app, grace).ConfigureAwait(false))
        {
            return;
        }

        var exitDeadline = new Deadline(exitWait, TimeProvider.System);
        if (
            grace > TimeSpan.Zero
            && await FlushAndExitAsync(app, Min(ForceExitTime, exitWait / 2)).ConfigureAwait(false)
        )
        {
            return;
        }

        process.KillNow();
        // Its files in the user-data directory are deleted next: wait, briefly, until it has let go of them.
        await Budgets
            .AnswerWithinAsync(process.Exited, exitDeadline.Remaining(TimeProvider.System.GetUtcNow()))
            .ConfigureAwait(false);
    }

    /// <summary>Asks the app to quit, and whether it exited within <paramref name="grace"/>. Upstream's <c>quitGracefully</c>.</summary>
    private static async Task<bool> QuitGracefullyAsync(RunningApp app, TimeSpan grace)
    {
        var process = app.Process;
        var main = await Budgets.AnswerWithinAsync(app.Main, AnswerTime).ConfigureAwait(false);
        if (main is null)
        {
            Ignore(process.Browser.Root.SendAsync("Browser.close"));
        }
        else
        {
            // A beforeunload guard would keep its window open, and the app's quit handlers from running: Electron ignores one
            // whose will-prevent-unload event is prevented.
            await Budgets
                .AnswerWithinAsync(main.EvaluateAsync(PreventUnloadGuards, null), Min(grace, AnswerTime))
                .ConfigureAwait(false);
            Ignore(main.EvaluateAsync("({ app: electronApp }) => electronApp.quit()", null));
        }

        return await Budgets.AnswerWithinAsync(process.Exited, grace).ConfigureAwait(false) is not null;
    }

    /// <summary>
    /// Ends an app that would not quit, and whether it exited within <paramref name="within"/>: its cookies and storage are written first,
    /// which a kill would lose. Upstream's <c>flushAndExit</c>.
    /// </summary>
    private static async Task<bool> FlushAndExitAsync(RunningApp app, TimeSpan within)
    {
        var deadline = new Deadline(within, TimeProvider.System);
        TimeSpan Left() => deadline.Remaining(TimeProvider.System.GetUtcNow());
        var main = await Budgets.AnswerWithinAsync(app.Main, Left()).ConfigureAwait(false);
        if (main is null)
        {
            return false;
        }

        Ignore(
            Budgets.AnswerWithinAsync(main.EvaluateAsync(FlushAndExit, (long)(Left() / 2).TotalMilliseconds), Left())
        );
        return await Budgets.AnswerWithinAsync(app.Process.Exited, Left()).ConfigureAwait(false) is not null;
    }

    /// <summary>
    /// Waits for a window to be ready for input: its deferred and module scripts ran, and it drew a frame, so <c>autofocus</c> applied.
    /// Upstream's <c>inputReady</c>.
    /// </summary>
    private static async Task InputReadyAsync(
        PageTarget page,
        Deadline deadline,
        TimeProvider clock,
        Func<TimeSpan> left
    )
    {
        await Budgets
            .AnswerWithinAsync(page.EvaluateAsync<JsonElement>(ScriptsRan), deadline.Remaining(clock.GetUtcNow()))
            .ConfigureAwait(false);
        await Budgets
            .AnswerWithinAsync(page.EvaluateAsync<JsonElement>(NodeOps.NextFrame), Min(left(), FirstFrameTime))
            .ConfigureAwait(false);
    }

    private static void Ignore(Task task) =>
        _ = task.ContinueWith(
            static failed => _ = failed.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default
        );

    /// <summary>A stderr line as a failed launch quotes it: whole up to <see cref="QuotedLineChars"/> characters, and only its length past that. Any cut could keep the start of a secret, which the run's redaction, matching whole values only, would let through.</summary>
    private static string QuotedLine(string line) =>
        line.Length <= QuotedLineChars ? line : $"(a line of {line.Length} characters)";

    /// <summary>Why a launch failed, from what the app did: not <c>OPERATION_TIMEOUT</c>, whose message the harness replaces. Upstream's <c>launchError</c>.</summary>
    private static EngineException LaunchError(LaunchSetup setup, ElectronProcess process, Seen seen, Exception cause)
    {
        var appPath = setup.App.AppPath;
        var output = StderrQuote(process);
        if (process.SpawnError is not null)
        {
            return new EngineException(
                EngineErrorCodes.EngineFailure,
                $"could not launch {setup.Executable}{(appPath is null ? "" : $" with {appPath}")}: {process.SpawnError.Message}",
                retryable: false,
                process.SpawnError
            );
        }

        if (seen.Exited is { } exited)
        {
            var how = DescribeExit(exited);
            return new EngineException(
                EngineErrorCodes.InvalidState,
                $"the app quit {(seen.Opened ? "right after it opened its first window" : "before it opened a window")}{(how == "" ? "" : $" ({how})")}{NoDisplayHint(output)}{output}",
                retryable: false,
                cause
            );
        }

        var timeout = (long)seen.Timeout.TotalMilliseconds;
        var message =
            seen.Ready == false
                ? $"Electron did not become ready within {timeout}ms (its ready event never fired), so the app opened no window"
            : seen.Failed.Count > 0
                ? $"the app opened no window that loaded a page within {timeout}ms: its window{(seen.Failed.Count == 1 ? "" : "s")} could not load {string.Join(", ", seen.Failed)}{output}"
            : seen.Stuck > 0
                ? $"the app opened no window that loaded a page within {timeout}ms: {seen.Stuck} window{(seen.Stuck == 1 ? " has" : "s have")} loaded nothing yet"
            : $"the app opened no window within {timeout}ms";
        return new EngineException(
            EngineErrorCodes.InvalidState,
            seen.Ready != false && seen.Failed.Count > 0 ? message : $"{message}{KeychainHint()}{output}",
            retryable: false,
            cause
        );
    }

    /// <summary>What the app wrote to stderr, for a failure's message; empty when it wrote nothing.</summary>
    private static string StderrQuote(ElectronProcess process)
    {
        // A longer line is left out: a minified stack or a data: URL in one would fill the report.
        var lines = process.StderrTail(QuotedStderrLines).Select(QuotedLine).ToList();
        return lines.Count == 0 ? "" : $". The app wrote to stderr:\n{string.Join('\n', lines)}";
    }

    /// <summary>Electron has no headless mode: on a machine with no display it exits at once, and its own message is easy to miss.</summary>
    private static string NoDisplayHint(string output) =>
        NoDisplay().IsMatch(output)
            ? ": there is no display, and Electron has no headless mode; run under a virtual display such as xvfb-run"
            : "";

    /// <summary>An unsigned macOS build that reads the keychain waits on a prompt no test can answer.</summary>
    private static string KeychainHint() =>
        OperatingSystem.IsMacOS()
            ? " (an app that waits on a keychain prompt opens none: add '--use-mock-keychain' to app.launchArguments)"
            : "";

    private static string DescribeExit(ProcessExit exit) =>
        exit.Signal is not null ? $"on {exit.Signal}"
        : exit.Code is { } code ? $"with exit code {code}"
        : "";

    /// <summary>Which <see cref="HeldLogLimit"/> and <see cref="HeldLogChars"/> bucket a held line counts against. Upstream's <c>heldKind</c>.</summary>
    private static HeldKind HeldKindOf(AppLogEntry entry)
    {
        // The browser's own lines and dialog notices reach the trace alone: they never push out a line `app.logs` keeps.
        if (entry.Source == AppLogSource.System || (entry.Source == AppLogSource.Console && entry.TraceOnly))
        {
            return HeldKind.TraceOnly;
        }

        if (entry.Source == AppLogSource.Error)
        {
            return HeldKind.Errors;
        }

        return entry.Source == AppLogSource.Console && entry.Level is AppLogLevel.Error or AppLogLevel.Warning
            ? HeldKind.ErrorsAndWarnings
            : HeldKind.Other;
    }

    /// <summary>Whether a string is a variable name <c>spawn</c> will not split into another variable.</summary>
    private static bool ValidEnvName(string key) => key != "" && !key.Contains('=', StringComparison.Ordinal);

    /// <summary>The Electron and Chromium versions of the running app, for the report's environment.</summary>
    private static async Task<Dictionary<string, string>> ReadVersionsAsync(RunningApp app, MainProcess? main)
    {
        if (main is not null)
        {
            var answer = await main.EvaluateAsync(
                    "() => ({ electron: process.versions.electron ?? '', chromium: process.versions.chrome ?? '' })",
                    null
                )
                .ConfigureAwait(false);
            if (answer is JsonElement versions)
            {
                return new Dictionary<string, string>
                {
                    ["electron"] = versions.GetProperty("electron").GetString() ?? "",
                    ["chromium"] = versions.GetProperty("chromium").GetString() ?? "",
                };
            }
        }

        // Without the main process, the browser's own answer: the app can change its user agent, so this is the fallback.
        var response = await app.Process.Browser.Root.SendAsync("Browser.getVersion").ConfigureAwait(false);
        var product = response.GetProperty("product").GetString() ?? "";
        var userAgent = response.GetProperty("userAgent").GetString() ?? "";
        var electron = ElectronVersion().Match(userAgent);
        return new Dictionary<string, string>
        {
            ["electron"] = electron.Success ? electron.Groups[1].Value : "",
            ["chromium"] = ProductPrefix().Replace(product, ""),
        };
    }

    /// <summary>
    /// Sends downloads to the attempt's own directory, never the user's: Electron saves one without asking in a hidden window. A download
    /// the app placed itself, in its own <c>will-download</c> handler, stays where the app put it. A name already taken in the directory, by
    /// this launch or one before it in the attempt, gets a number (<c>note (1).txt</c>), as a browser numbers one, so no download replaces another.
    /// </summary>
    private static async Task PlaceDownloadsAsync(MainProcess main, string directory, TimeSpan within)
    {
        Directory.CreateDirectory(directory);
        var saved = Directory.EnumerateFileSystemEntries(directory).Select(Path.GetFileName).ToList();
        await Budgets
            .AnswerWithinAsync(
                main.EvaluateAsync(
                    PlaceDownloads,
                    new Dictionary<string, object?> { ["downloads"] = directory, ["saved"] = saved }
                ),
                within
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Keeps the app's windows drawing while the app hides them, as the engine's launch switches keep covered ones. <c>hide()</c> stops a
    /// window's compositor on Windows and Linux: a screenshot of it then never returns and a recording gets no frame, whatever the DevTools
    /// protocol asks for. Electron keeps the compositor of a window whose contents have background throttling off, so it is turned off for
    /// every window, the ones opened later too. Only the main process can: an app with no inspector keeps the limit.
    /// </summary>
    private static async Task KeepWindowsDrawingAsync(MainProcess main, TimeSpan within) =>
        await Budgets.AnswerWithinAsync(main.EvaluateAsync(KeepDrawing, null), within).ConfigureAwait(false);

    /// <summary>
    /// Whether the app stays open as one of its windows closes, as its main process says: <c>app.quit()</c> destroys every window's target
    /// before the process exits. An app that cannot say, as one that opened no inspector, already quit, or whose quit is not watched, is taken
    /// to be quitting. Upstream's <c>staysOpen</c>.
    /// </summary>
    private static async Task<bool> StaysOpenAsync(RunningApp app)
    {
        if (app.Quit.Quitting)
        {
            return false;
        }

        var main = await Budgets.AnswerWithinAsync(app.Main, AnswerTime).ConfigureAwait(false);
        if (main is null)
        {
            return false;
        }

        var open = await Budgets
            .AnswerWithinAsync(
                main.EvaluateAsync("() => Reflect.get(globalThis, Symbol.for('e2e.quitting')) === false", null),
                AnswerTime
            )
            .ConfigureAwait(false);
        return open is JsonElement { ValueKind: JsonValueKind.True };
    }

    /// <summary>Tracks a quit until exit, or until the app or one of its windows vetoes it. Upstream's <c>watchQuit</c>.</summary>
    private static async Task WatchQuitAsync(RunningApp app, MainProcess main, TimeSpan within) =>
        await Budgets
            .AnswerWithinAsync(
                Task.Run(async () =>
                {
                    // A binding that cannot be added is no failure: the quit is still tracked in the main process, and read from it.
                    await Budgets
                        .AnswerWithinAsync(
                            main.BindAsync(QuittingBinding, payload =>
                                {
                                    lock (app.Quit.NoticeGate)
                                    {
                                        app.Quit.Notices++;
                                        app.Quit.Quitting = payload == "true";
                                    }
                                })
                                .ContinueWith(static _ => true, TaskScheduler.Default),
                            within
                        )
                        .ConfigureAwait(false);
                    return await main.EvaluateAsync(WatchQuit, QuittingBinding).ConfigureAwait(false);
                }),
                within
            )
            .ConfigureAwait(false);

    [GeneratedRegex(@"Missing X server|Unable to open X display|cannot open display", RegexOptions.IgnoreCase, 1000)]
    private static partial Regex NoDisplay();

    [GeneratedRegex(@"Electron/(\S+)", RegexOptions.None, 1000)]
    private static partial Regex ElectronVersion();

    [GeneratedRegex(@"^[^/]*/", RegexOptions.None, 1000)]
    private static partial Regex ProductPrefix();

    /// <summary>The running app's main process, or why a function cannot run there.</summary>
    private static async Task<MainProcess> MainOfAsync(RunningApp app) =>
        await app.Main.ConfigureAwait(false) ?? throw ElectronErrors.Unsupported(NoInspector);

    private static async Task<bool?> ReadyAsync(MainProcess? main)
    {
        if (main is null)
        {
            return null;
        }

        var answer = await Budgets
            .AnswerWithinAsync(
                main.EvaluateAsync("({ app: electronApp }) => electronApp.isReady()", null),
                FailureAnswerTime
            )
            .ConfigureAwait(false);
        return answer is JsonElement { ValueKind: JsonValueKind.True or JsonValueKind.False } ready
            ? ready.ValueKind == JsonValueKind.True
            : null;
    }

    /// <summary>
    /// What a launch does once the app has a window that loaded: its main process connected, its downloads placed, its versions reported.
    /// Resolves to the app path the main process reports, or null when it cannot be asked.
    /// </summary>
    private async Task SetUpAsync(RunningApp app, LaunchSetup setup, Func<TimeSpan> left)
    {
        // Only now is an app with no inspector known to have none: the address is printed before the app's own code runs.
        // One that printed it is being connected to, and that has a bound of its own.
        _ = Task.Delay(InspectorGraceTime)
            .ContinueWith(
                _ =>
                {
                    if (!app.Process.InspectorSeen)
                    {
                        app.WithoutMain();
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default
            );
        var main = await Budgets
            .AnswerWithinAsync(app.Main, Min(left(), InspectorGraceTime + InspectorConnectTime))
            .ConfigureAwait(false);
        var downloads = Path.Combine(setup.UserDataDir, "Downloads");
        if (main is null)
        {
            if (app.Process.Ended is null)
            {
                setup.Attempt.AppLog?.Invoke(
                    new AppLogEntry(AppLogSource.Console, AppLogLevel.Warning, $"[engine] {NoInspector}")
                );
            }

            // The browser's own setting, for an app whose main process cannot be asked: it places what the default session downloads.
            await Budgets
                .AnswerWithinAsync(
                    app.Process.Browser.Root.SendAsync(
                        "Browser.setDownloadBehavior",
                        new { behavior = "allow", downloadPath = downloads }
                    ),
                    Min(left(), DownloadsSetupTime)
                )
                .ConfigureAwait(false);
        }
        else
        {
            await PlaceDownloadsAsync(main, downloads, Min(left(), DownloadsSetupTime)).ConfigureAwait(false);
            await WatchQuitAsync(app, main, Min(left(), AnswerTime)).ConfigureAwait(false);
            await KeepWindowsDrawingAsync(main, Min(left(), AnswerTime)).ConfigureAwait(false);
        }

        var versions = await Budgets.AnswerWithinAsync(ReadVersionsAsync(app, main), left()).ConfigureAwait(false);
        if (versions is not null)
        {
            Versions = versions;
            setup.Attempt.Environment?.Invoke(versions);
        }
    }

    /// <summary>
    /// Starts the binary and follows it (<see cref="Watch"/>). Nothing is awaited: a binary that cannot start shows as a process that ended.
    /// </summary>
    private (RunningApp App, Action Launched, Task Attached) Start(LaunchSetup setup)
    {
        var appPath = setup.App.AppPath;
        // An app launched from its path is held before its ready event until the engine attached. A packaged binary is
        // not: its first window may run before the engine holds it.
        var hold = appPath is null ? null : DevTools.HoldFirstWindows(setup.UserDataDir);
        List<string> holdArgs = hold is null ? [] : [.. hold.Args, Path.GetFullPath(appPath!, setup.ProjectRoot)];
        List<string> args =
        [
            $"--user-data-dir={setup.UserDataDir}",
            // A window that is not held can start its first document before it emulates a touchscreen. Every renderer
            // reads this switch as it starts, so every document has touch events from its first script. The switch alone
            // leaves `navigator.maxTouchPoints` at 0 and the pointer media queries on a mouse, which only emulation changes.
            .. (_options.Touchscreen ? new[] { "--touch-events=enabled" } : Array.Empty<string>()),
            .. holdArgs,
            .. setup.App.LaunchArguments ?? [],
            .. setup.Extra?.Args ?? [],
        ];
        var process = new ElectronProcess(
            new LaunchCommand(
                setup.Executable,
                args,
                Path.GetFullPath(setup.Extra?.Cwd ?? _options.Cwd ?? ".", setup.ProjectRoot),
                LaunchEnv(setup.Env, [_options.Env, setup.Extra?.Env ?? new Dictionary<string, string>()])
            )
        );
        var none = new TaskCompletionSource<MainProcess?>(TaskCreationOptions.RunContinuationsAsynchronously);
        void WithoutMain() => none.TrySetResult(null);
        _ = process.Exited.ContinueWith(
            _ => WithoutMain(),
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default
        );
        Action<PageTarget?, AppLogEntry>? watchedLog = null;
        // The main process is no window: its lines name none, and keep the prefix that tells them from a window's.
        void Log(string type, string text, LogLocation? location)
        {
            if (!string.IsNullOrWhiteSpace(text))
            {
                watchedLog?.Invoke(
                    null,
                    new AppLogEntry(
                        AppLogSource.Console,
                        E2E.Engine.ConsoleTexts.LevelOf(type),
                        $"[main] {text}",
                        Location: location
                    )
                );
            }
        }

        var connected = ConnectMainAsync(process, Log);
        var main = Task.WhenAny(connected, none.Task)
            .ContinueWith(
                static first => first.Result,
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default
            )
            .Unwrap();
        // Node keeps a finished process alive for its inspector's client: let go, or the app never exits.
        process.OnWaitingForInspector(() => _ = CloseAfter(connected));
        _ = process.Exited.ContinueWith(
            _ => CloseAfter(connected),
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default
        );
        var app = new RunningApp(process, main, WithoutMain);
        var watched = Watch(app, setup.Attempt, hold?.Release);
        watchedLog = watched.Log;
        return (app, watched.Launched, watched.Attached);
    }

    private static async Task<MainProcess?> ConnectMainAsync(ElectronProcess process, MainConsole log)
    {
        try
        {
            var address = await process.Inspector.ConfigureAwait(false);
            return await MainProcess.ConnectAsync(new Uri(address), InspectorConnectTime, log).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Upstream's connect is `.catch(() => undefined)`: any failure is an app with no main process.
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    private static async Task CloseAfter(Task<MainProcess?> connected) =>
        (await connected.ConfigureAwait(false))?.Close();

    /// <summary>
    /// Follows one launched app: its page targets, attached as they appear, registered as windows once they answer, its logs sent to the attempt that
    /// launched it, and its own quit noticed. Its logs stop once another launch replaced it, so an app slow to die never writes into a later
    /// attempt; what it logs while it quits still arrives.
    /// <para>
    /// What a page logs waits until it is registered as a window or known never to be one, since a page logs before it answers, and until the
    /// launch that started it chose the window it ends on, which is the first: a splash registered before it is not. The main process's lines wait
    /// in the same line during the launch, so the two keep the order they came in. <c>releaseFile</c>, when set, is the file written so an app
    /// held by <see cref="DevTools.HoldFirstWindows(string)"/> lets go. It returns where the main process's lines go, <c>Launched</c>, which ends
    /// that second wait once the launch is over, and <c>Attached</c>, which settles once new windows are held and the held app, if any, let go.
    /// </para>
    /// </summary>
    private (Action<PageTarget?, AppLogEntry> Log, Action Launched, Task Attached) Watch(
        RunningApp app,
        EngineAttemptContext attempt,
        string? releaseFile
    )
    {
        var root = app.Process.Browser.Root;
        bool Current() => ReferenceEquals(App, app);
        bool Replaced()
        {
            var running = App;
            return running is not null && !ReferenceEquals(running, app);
        }

        // Each page known to be a window or not: the window it registered as, else null.
        var windowOf = new ConditionalWeakTable<PageTarget, StrongBox<AppWindow?>>();
        // What was logged and not yet sent, in the order it came; a null page is the main process. Guarded by `heldGate`, and sent from under it
        // so lines from different threads keep the order they were held in.
        var heldGate = new object();
        List<HeldLog> held = [];
        var launching = true;

        void Release()
        {
            if (launching || Replaced())
            {
                return;
            }

            // A page not yet known holds only its own entries, so one that never answers stops no other window's or the main process's: the
            // rest go in the order they came.
            List<HeldLog> waiting = [];
            foreach (var next in held)
            {
                if (next.Page is not null && !windowOf.TryGetValue(next.Page, out _))
                {
                    waiting.Add(next);
                    continue;
                }

                var window =
                    next.Page is null ? null
                    : windowOf.TryGetValue(next.Page, out var box) ? box.Value
                    : null;
                var entry = next.Entry;
                attempt.AppLog?.Invoke(
                    window is null || entry.Source == AppLogSource.System
                        ? entry
                        : entry with
                        {
                            ScreenId = Windows.ScreenId(window),
                            FirstScreen = _windows.IsFirst(window),
                        }
                );
            }

            held = waiting;
        }

        void Log(PageTarget? page, AppLogEntry entry)
        {
            if (Replaced() || page?.Url().StartsWith("devtools://", StringComparison.Ordinal) == true)
            {
                return;
            }

            lock (heldGate)
            {
                var kind = HeldKindOf(entry);
                var chars =
                    entry.Source == AppLogSource.Error
                        ? entry.Error is { } parts
                            ? parts.Name.Length + parts.Message.Length + parts.Stack.Length
                            : entry.Text.Length
                        : entry.Text.Length
                            + (entry.Source == AppLogSource.Console ? entry.Location?.Url.Length ?? 0 : 0);
                held.Add(new HeldLog(page, entry, kind, chars));
                var same = held.Where(each => each.Kind == kind).ToList();
                var count = same.Count;
                var total = same.Sum(each => (long)each.Chars);
                foreach (var oldest in same)
                {
                    if (count == 1 || (count <= HeldLogLimit && total <= HeldLogChars))
                    {
                        break;
                    }

                    held.Remove(oldest);
                    count--;
                    total -= oldest.Chars;
                }

                Release();
            }
        }

        var report = new AppReport(
            Log,
            url =>
            {
                if (Current())
                {
                    attempt.Navigation?.Invoke(url);
                }
            },
            Current
        );
        async Task AdoptAsync(JsonElement info, string sessionId)
        {
            var targetId = info.GetProperty("targetId").GetString()!;
            var session = app.Process.Browser.Session(sessionId);
            // A window or a view is a page target; workers, and the browser itself, are not windows.
            if (info.GetProperty("type").GetString() != "page" || app.Pages.ContainsKey(targetId))
            {
                Ignore(session.SendAsync("Runtime.runIfWaitingForDebugger"));
                return;
            }

            PageTarget? opener = null;
            if (info.TryGetProperty("openerId", out var openerId) && openerId.ValueKind == JsonValueKind.String)
            {
                app.Pages.TryGetValue(openerId.GetString()!, out opener);
            }

            var page = new PageTarget(
                targetId,
                session,
                info.GetProperty("url").GetString() ?? "",
                opener,
                app.Held,
                _options.Touchscreen
            );
            app.Pages[targetId] = page;
            if (Current())
            {
                _windows.Attach(page);
            }

            // A window that has loaded nothing has no renderer and never answers: it becomes a window once it does.
            session.On("Page.domContentEventFired", _ => app.WakeLaunch?.Invoke());
            AppWindow? window = null;
            try
            {
                // A window that has loaded nothing has no renderer and never answers: it becomes a window once it does.
                await FollowAsync(page, report, app.Process.Browser).ConfigureAwait(false);
                if (Current() && !page.IsClosed())
                {
                    window = _windows.Add(page);
                    app.WakeLaunch?.Invoke();
                }
            }
            catch
            {
                // .NET-only: a window held for the reader's scripts must not stay paused when following it failed.
                Ignore(session.SendAsync("Runtime.runIfWaitingForDebugger"));
                throw;
            }
            finally
            {
                if (window is null)
                {
                    _windows.Discard(page);
                }

                lock (heldGate)
                {
                    windowOf.AddOrUpdate(page, new StrongBox<AppWindow?>(window));
                    Release();
                }
            }
        }

        root.On("Target.attachedToTarget", @event =>
            Ignore(AdoptAsync(@event.GetProperty("targetInfo").Clone(), @event.GetProperty("sessionId").GetString()!))
        );
        root.On("Target.targetInfoChanged", @event =>
        {
            var info = @event.GetProperty("targetInfo");
            var url = info.GetProperty("url").GetString() ?? "";
            if (app.Pages.TryGetValue(info.GetProperty("targetId").GetString()!, out var page))
            {
                page.TargetNavigated(url);
                var type = info.GetProperty("type").GetString() ?? "";
                page.Typed(type);
                var embedder = info.TryGetProperty("parentId", out var parent) ? parent.GetString() : null;
                page.FocusKeyboardWith(type == "webview" ? WebviewFocus(app, page, embedder) : null);
            }

            // A window confirmed against this address may be loaded now.
            if (url != "")
            {
                app.WakeLaunch?.Invoke();
            }
        });
        root.On("Target.targetDestroyed", @event =>
        {
            var targetId = @event.GetProperty("targetId").GetString()!;
            if (app.Pages.TryRemove(targetId, out var page))
            {
                page.Destroyed(() => StaysOpenAsync(app));
            }
        });
        Ignore(root.SendAsync("Target.setDiscoverTargets", new { discover = true }));
        // Each new window waits, before its first document runs a script, for the scripts the reader depends on (`FollowAsync`), and an app
        // held by a `--require` module lets go of its ready event.
        var attached = DevTools.HoldNewWindowsAsync(root, releaseFile);
        app.Gone = app.Process.Exited.ContinueWith(
            exited =>
            {
                foreach (var page in app.Pages.Values)
                {
                    page.Emit(PageEvent.Close);
                }

                app.Pages.Clear();
                // The app quit on its own (its last window closed, or it called app.quit()): there is nothing left to close.
                lock (_gate)
                {
                    if (!ReferenceEquals(_app, app))
                    {
                        return;
                    }

                    _app = null;
                    _exit = DescribeExit(exited.Result);
                }

                _windows.Clear();
            },
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnRanToCompletion,
            TaskScheduler.Default
        );
        return (
            Log,
            () =>
            {
                lock (heldGate)
                {
                    launching = false;
                    Release();
                }
            },
            attached
        );
    }

    /// <summary>
    /// Starts one page's protocol domains and sends its log to the attempt, answers its dialogs, and keeps its crashed and navigated states.
    /// Resolves once the page answers, which a page with a renderer does.
    /// </summary>
    private async Task FollowAsync(PageTarget page, AppReport report, Connection browser)
    {
        var session = page.Session;
        string? mainFrame = null;
        void NavigatedTo(string url)
        {
            page.Navigated(url);
            if (_windows.IsShownPage(page))
            {
                report.Navigated(url);
            }
        }

        session.On("Runtime.consoleAPICalled", @event =>
        {
            ConsoleTexts.ReleaseArguments(session, @event.GetProperty("args"));
            var text = E2E.Engine.ConsoleTexts.ConsoleText(@event.GetProperty("args").EnumerateArray());
            var location = E2E.Engine.ConsoleTexts.LocationOf(
                @event.TryGetProperty("stackTrace", out var stackTrace) ? stackTrace : null
            );
            if (!string.IsNullOrWhiteSpace(text))
            {
                report.Log(
                    page,
                    new AppLogEntry(
                        AppLogSource.Console,
                        E2E.Engine.ConsoleTexts.LevelOf(@event.GetProperty("type").GetString() ?? "log"),
                        text,
                        Location: location
                    )
                );
            }
        });
        // The browser's own lines (a failed load, a deprecation): the app's console calls are `Runtime.consoleAPICalled`.
        session.On("Log.entryAdded", @event =>
        {
            var entry = @event.GetProperty("entry");
            if (entry.TryGetProperty("args", out var args))
            {
                ConsoleTexts.ReleaseArguments(session, args);
            }

            var text = entry.GetProperty("text").GetString() ?? "";
            var level = entry.GetProperty("level").GetString() ?? "info";
            if (!string.IsNullOrWhiteSpace(text))
            {
                report.Log(
                    page,
                    new AppLogEntry(
                        AppLogSource.Console,
                        level == "verbose" ? AppLogLevel.Debug : E2E.Engine.ConsoleTexts.LevelOf(level),
                        text,
                        TraceOnly: true
                    )
                );
            }
        });
        session.On("Runtime.exceptionThrown", @event =>
            report.Log(page, E2E.Engine.ConsoleTexts.ExceptionEvent(@event.GetProperty("exceptionDetails")))
        );
        // A beforeunload guard is accepted: dismissing it would keep the window open through the engine's own quit. Any
        // other dialog goes to the handler `context.onDialog` registered.
        session.On("Page.javascriptDialogOpening", @event =>
        {
            var type = @event.GetProperty("type").GetString();
            var message = @event.GetProperty("message").GetString() ?? "";

            // A first script can open the dialog before Chromium marks the new page active in the browser process.
            async Task AnswerAsync(bool accept) =>
                await PageTarget
                    .RetryWhileCommittingAsync(
                        () => session.SendAsync("Page.handleJavaScriptDialog", new { accept }),
                        new Deadline(AnswerTime, TimeProvider.System)
                    )
                    .ConfigureAwait(false);

            if (type is not ("alert" or "confirm") || !report.Current())
            {
                Ignore(AnswerAsync(type == "beforeunload"));
                return;
            }

            report.Log(
                page,
                new AppLogEntry(AppLogSource.System, AppLogLevel.Info, $"{type} dialog opened: {message}")
            );
            _dialogs.Dispatch(
                new OpenDialog
                {
                    Type = type == "alert" ? DialogType.Alert : DialogType.Confirm,
                    Message = message,
                    Answer = AnswerAsync,
                }
            );
        });
        // A crashed renderer answers nothing, and reads say so until it reloads. The session lives on: the renderer the
        // reload starts answers on it, in a new document.
        session.On("Inspector.targetCrashed", _ =>
        {
            _windows.MarkCrashed(page);
            page.Crashed();
            var crash = new ErrorParts("Crash", "a window's renderer crashed", "");
            report.Log(
                page,
                new AppLogEntry(
                    AppLogSource.Error,
                    AppLogLevel.Error,
                    global::E2E.AppLogRoute.ErrorLine(crash),
                    Error: crash
                )
            );
            page.Emit(PageEvent.Crash);
        });
        session.On("Page.loadEventFired", _ =>
        {
            _windows.MarkLoaded(page);
            page.MarkLoaded();
        });
        // A javascript: URL that returns HTML replaces the document without a frameNavigated event.
        session.On("Runtime.executionContextsCleared", _ => page.DocumentChanged());
        session.On("Page.frameNavigated", @event =>
        {
            var frame = @event.GetProperty("frame");
            if (frame.TryGetProperty("parentId", out _))
            {
                page.NavigatedInChildFrame();
                return;
            }

            mainFrame = frame.GetProperty("id").GetString();
            var fragment = frame.TryGetProperty("urlFragment", out var f) ? f.GetString() : null;
            page.DocumentChanged();
            page.NavigatedToDocument(
                frame.TryGetProperty("unreachableUrl", out var unreachable) ? unreachable.GetString() : null
            );
            // The address next: a read that sees the new generation sees the new address too, so a tree is never checked against the
            // address of the document before it.
            NavigatedTo((frame.GetProperty("url").GetString() ?? "") + fragment);
        });
        session.On("Page.navigatedWithinDocument", @event =>
        {
            if (@event.GetProperty("frameId").GetString() != mainFrame)
            {
                if (mainFrame is not null)
                {
                    page.NavigatedInChildFrame();
                }

                return;
            }

            page.NavigatedWithinDocument();
            NavigatedTo(@event.GetProperty("url").GetString() ?? "");
        });
        var touchscreen = _options.Touchscreen;
        void RecordTouchFailure(TouchEmulationScope scope, Exception cause)
        {
            if (ElectronErrors.ClosedWindow(cause) || page.IsClosed())
            {
                return;
            }

            var error = DevTools.TouchEmulationError(scope, cause);
            report.Log(page, new AppLogEntry(AppLogSource.System, AppLogLevel.Error, error.Message));
            page.FailTouchEmulation(scope, error);
        }

        DevTools.FollowOtherRenderers(page, session, browser, touchscreen, (cause, scope) =>
            RecordTouchFailure(scope, cause)
        );
        // Sent before the window is let go, so the first document of a window the engine held already reads as one on a touchscreen.
        // A live window or frame that rejects touchscreen emulation records the failure so the steps in it fail closed.
        Task? touch = touchscreen
            ? DevTools
                .EmulateTouchAsync(session)
                .ContinueWith(
                    task =>
                    {
                        if (task.IsFaulted)
                        {
                            RecordTouchFailure(
                                TouchEmulationScope.Window,
                                task.Exception?.GetBaseException()
                                    ?? new InvalidOperationException("touch emulation failed")
                            );
                        }
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                )
            : null;
        // The window was held for the scripts (`Watch`).
        var enabled = DevTools.StartWindow(session);
        Ignore(
            session
                .SendAsync("Page.getFrameTree")
                .ContinueWith(
                    tree =>
                    {
                        mainFrame ??= tree
                            .Result.GetProperty("frameTree")
                            .GetProperty("frame")
                            .GetProperty("id")
                            .GetString();
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnRanToCompletion,
                    TaskScheduler.Default
                )
        );
        // A hidden or background window still takes focus, as the window a user works in does.
        Ignore(session.SendAsync("Emulation.setFocusEmulationEnabled", new { enabled = true }));
        if (touch is not null)
        {
            await Task.WhenAll(enabled, touch).ConfigureAwait(false);
        }
        else
        {
            await enabled.ConfigureAwait(false);
        }
    }

    /// <summary>
    /// What is known of a quit the app started: the flag its main process reported or a probe answered, and a count of the notices the main
    /// process sent, so a probe's answer older than a notice is not taken as newer. Upstream's <c>quitting</c> of <c>RunningApp</c>; the count and its gate are .NET-only.
    /// </summary>
    internal sealed class PendingExit
    {
        /// <summary>Whether a quit is under way.</summary>
        public volatile bool Quitting;

        /// <summary>How many quit notices the main process sent.</summary>
        public int Notices;

        /// <summary>Orders a notice and the write of a probe's answer.</summary>
        public object NoticeGate { get; } = new();
    }

    /// <summary>One launched app. Upstream's <c>RunningApp</c>.</summary>
    private sealed class RunningApp(ElectronProcess process, Task<MainProcess?> main, Action withoutMain)
    {
        public ElectronProcess Process { get; } = process;

        /// <summary>The main process, or null for an app that opened no inspector; settles once that is known.</summary>
        public Task<MainProcess?> Main { get; } = main;

        /// <summary>Decides <see cref="Main"/> as null: the app will open no inspector.</summary>
        public Action WithoutMain { get; } = withoutMain;

        public ConcurrentDictionary<string, PageTarget> Pages { get; } = new();

        public HeldInput Held { get; } = new();

        /// <summary>What is known of a quit under way. Upstream's <c>quitting</c>.</summary>
        public PendingExit Quit { get; } = new();

        /// <summary>Settles once the tracking of the app's exit ran: the app is no longer the running one. .NET-only: the exit is handled on its own task.</summary>
        public volatile Task? Gone;

        /// <summary>Only the launch waiting for its first parsed document listens. Upstream's <c>wakeLaunch</c>.</summary>
        public volatile Action? WakeLaunch;
    }

    /// <summary>Where one launched app's events go: the attempt that launched it, for as long as that app is the running one. Upstream's <c>AppReport</c>.</summary>
    private sealed record AppReport(Action<PageTarget?, AppLogEntry> Log, Action<string> Navigated, Func<bool> Current);

    /// <summary>A <see cref="HeldLogLimit"/> and <see cref="HeldLogChars"/> bucket.</summary>
    private enum HeldKind
    {
        Errors,
        ErrorsAndWarnings,
        Other,
        TraceOnly,
    }

    /// <summary>One line logged and not yet sent, with the bucket it counts against and its length.</summary>
    private sealed record HeldLog(PageTarget? Page, AppLogEntry Entry, HeldKind Kind, int Chars);

    /// <summary>What a failed launch saw of the app, for its message.</summary>
    private sealed record Seen(
        ProcessExit? Exited,
        bool? Ready,
        int Stuck,
        IReadOnlyList<string> Failed,
        TimeSpan Timeout,
        bool Opened
    );
}
