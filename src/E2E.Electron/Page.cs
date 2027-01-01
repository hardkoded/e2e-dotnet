// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Engine.Cdp;
using E2E.Internal;
using CdpSession = E2E.Engine.Cdp.Session;

namespace E2E.Electron;

/// <summary>The events of a <see cref="PageTarget"/>. Upstream's <c>PageEvent</c>.</summary>
public enum PageEvent
{
    /// <summary>The page closed.</summary>
    Close,

    /// <summary>The page's renderer crashed.</summary>
    Crash,

    /// <summary>The current document fired its load event.</summary>
    Load,

    /// <summary>The page has another document.</summary>
    Document,

    /// <summary>The page's main frame went to another document. Upstream's <c>navigate</c>.</summary>
    Navigate,
}

/// <summary>
/// One page target of the app: a window's or a view's web contents, its DevTools session, the isolated world the engine's page-side code
/// runs in, and its keyboard, mouse, and touchscreen. Port of upstream's <c>page.ts</c>.
/// </summary>
public sealed class PageTarget : IInputTarget
{
    /// <summary>The isolated world the engine's own page-side reads run in, apart from the app's globals. Upstream's <c>WORLD_NAME</c>.</summary>
    public const string WorldName = "__e2e_electron__";

    /// <summary>The largest timer a timeout can ask for, in milliseconds (upstream's <c>MAX_TIMER_MS</c>).</summary>
    public const long MaxTimerMs = 2_147_483_647;

    /// <summary>How long past its operation's end a gesture may still hold the page's input, to release what it pressed.</summary>
    private static readonly TimeSpan ReleaseDelay = TimeSpan.FromSeconds(1);

    /// <summary>Chromium rejects top-level Page commands while a new RenderFrameHost has committed in the renderer but not yet in the browser process.</summary>
    private static readonly Regex CommittingPage = new(
        "Not attached to an active page",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1)
    );

    private static readonly TimeSpan CommitRetry = TimeSpan.FromMilliseconds(10);

    private readonly object _gate = new();
    private readonly Dictionary<PageEvent, List<Action>> _handlers = [];
    private string _address;
    private bool _closed;
    private Func<Task<bool>>? _staysOpen;
    private bool _rendererCrashed;

    /// <summary>Why touchscreen emulation failed on the window's own session. Upstream's <c>windowTouchFailure</c>.</summary>
    private EngineException? _windowTouchFailure;

    /// <summary>Why touchscreen emulation failed on a frame of another site; kept until the page has another document. Upstream's <c>frameTouchFailure</c>.</summary>
    private EngineException? _frameTouchFailure;
    private Task<int>? _isolated;
    private int _documents;
    private int _toDocument;
    private long _nextNodeId = 1;
    private int _withinDocument;
    private int _inChildFrames;
    private bool _loaded;
    private string? _failedUrl;
    private bool _guest;
    private Func<Action, Task>? _keyboardFocus;
    private Task _gestures = Task.CompletedTask;
    private int _captures;
    private bool _recording;
    private readonly Dictionary<string, (int? ContextId, Task<string> Handle)> _scripts = [];
    private readonly Dictionary<string, Task> _bindings = [];

    /// <summary>Creates the page of <paramref name="targetId"/>.</summary>
    /// <param name="targetId">The DevTools target id.</param>
    /// <param name="session">The target's session.</param>
    /// <param name="url">The page's address.</param>
    /// <param name="opener">The window whose page opened this one with <c>window.open</c> or a link, when one did.</param>
    /// <param name="held">What is held down, shared across the app's pages. Default: the opener's, else a new one.</param>
    /// <param name="emulatesTouch">Whether this target emulates a touchscreen (<c>electron({ touchscreen: true })</c>).</param>
    public PageTarget(
        string targetId,
        CdpSession session,
        string url,
        PageTarget? opener = null,
        HeldInput? held = null,
        bool emulatesTouch = false
    )
    {
        TargetId = targetId;
        Session = session;
        Opener = opener;
        _address = url;
        EmulatesTouch = emulatesTouch;
        Held = held ?? opener?.Held ?? new HeldInput();
        Keyboard = new E2E.Engine.Cdp.Keyboard(this, Held);
        Mouse = new Mouse(this, Keyboard, Held);
        Touchscreen = new E2E.Engine.Cdp.Touchscreen(this, Keyboard);
    }

    /// <summary>The DevTools target id.</summary>
    public string TargetId { get; }

    /// <inheritdoc />
    public CdpSession Session { get; }

    /// <summary>The window whose page opened this one with <c>window.open</c> or a link, when one did.</summary>
    public PageTarget? Opener { get; }

    /// <summary>The page's keyboard.</summary>
    public E2E.Engine.Cdp.Keyboard Keyboard { get; }

    /// <summary>The page's mouse.</summary>
    public Mouse Mouse { get; }

    /// <summary>The page's touchscreen. Upstream's <c>touchscreen</c>.</summary>
    public E2E.Engine.Cdp.Touchscreen Touchscreen { get; }

    /// <summary>Whether this target emulates a touchscreen (<c>electron({ touchscreen: true })</c>). Upstream's <c>emulatesTouch</c>.</summary>
    public bool EmulatesTouch { get; }

    /// <summary>What is held down, shared across the app's pages.</summary>
    public HeldInput Held { get; }

    /// <summary>
    /// A node id carries this generation to reject nodes of an old document. Both context teardown and frame navigation can advance it
    /// in one load.
    /// </summary>
    public int Generation => Volatile.Read(ref _documents);

    /// <summary>Reserves <paramref name="count"/> ids for one read's new nodes and returns the first: a read that was abandoned never shares one with a later read. Upstream's <c>reserveIds</c>.</summary>
    public long ReserveIds(int count) => Interlocked.Add(ref _nextNodeId, count) - count;

    /// <summary>How many times the page went to another history entry of the same document (a fragment, pushState, back to one).</summary>
    public int SameDocumentNavigations => Volatile.Read(ref _withinDocument);

    /// <summary>How many times a frame inside the page navigated, to another document or within its own.</summary>
    public int ChildFrameNavigations => Volatile.Read(ref _inChildFrames);

    /// <summary>How many times the page's main frame went to another document: a window that closes tears its document down without one. Upstream's <c>documentNavigations</c>.</summary>
    public int DocumentNavigations => Volatile.Read(ref _toDocument);

    /// <summary>Whether the current document has fired its load event.</summary>
    public bool HasLoaded => Volatile.Read(ref _loaded);

    /// <summary>Whether a recording's screencast owns the session. .NET-only: upstream's video test reads the field on a hand-made page.</summary>
    internal bool Recording => Volatile.Read(ref _recording);

    /// <summary>The largest stride CDP accepts. Only the act of capturing matters, not the encoded frames. Upstream's <c>SKIP_FRAMES</c>.</summary>
    private const int SkipFrames = int.MaxValue;

    /// <summary>Replaces what <see cref="BringToFrontAsync"/> does. .NET-only: upstream's integration test assigns <c>page.bringToFront</c> with <c>Object.assign</c>.</summary>
    internal Func<Task>? BringToFrontHook { get; set; }

    /// <summary>Replaces what <see cref="EvaluateAsync{T}(string, object?[])"/> does. .NET-only: upstream's unit tests assign <c>page.evaluate</c> with a fake function.</summary>
    internal Func<string, object?[], Task<object?>>? EvaluateHook { get; set; }

    /// <summary>The page's address. Upstream's <c>url()</c>.</summary>
    public string Url() => Volatile.Read(ref _address);

    /// <summary>The page went to <paramref name="url"/>. Upstream's <c>navigated</c>.</summary>
    public void Navigated(string url) => Volatile.Write(ref _address, url);

    /// <summary>
    /// The browser says the page's target is at <paramref name="url"/>. For a page that did not load it names the address that failed, while the
    /// document is the error page, whose address the page keeps. Upstream's <c>targetNavigated</c>.
    /// </summary>
    public void TargetNavigated(string url)
    {
        if (url != Volatile.Read(ref _failedUrl))
        {
            Navigated(url);
        }
    }

    /// <summary>
    /// What gives this page the keyboard, for one whose keys go through another page's element (a <c>&lt;webview&gt;</c> guest); null for
    /// one that takes them itself. It calls <paramref name="focus"/>'s argument to check the call still runs. Upstream's <c>focusKeyboardWith</c>.
    /// </summary>
    public void FocusKeyboardWith(Func<Action, Task>? focus) => Volatile.Write(ref _keyboardFocus, focus);

    /// <summary>Makes the page's keys reach it, before keyboard input. Upstream's <c>takeKeyboard</c>.</summary>
    public async Task TakeKeyboardAsync(Action check)
    {
        if (Volatile.Read(ref _keyboardFocus) is { } focus)
        {
            await focus(check).ConfigureAwait(false);
        }
    }

    /// <summary>The kind of target the browser says the page is. Upstream's <c>typed</c>.</summary>
    public void Typed(string type) => Volatile.Write(ref _guest, type == "webview");

    /// <summary>Whether the page is a <c>&lt;webview&gt;</c> guest of another page. Upstream's <c>isGuest</c>.</summary>
    public bool IsGuest() => Volatile.Read(ref _guest);

    /// <summary>Whether the page closed. Upstream's <c>isClosed</c>.</summary>
    public bool IsClosed() => Volatile.Read(ref _closed);

    /// <summary>
    /// The browser destroyed the page's own target, as it does when the window closes and when the app quits: <paramref name="staysOpen"/>
    /// tells the two apart. A connection that drops closes the page without this. Upstream's <c>destroyed</c>.
    /// </summary>
    public void Destroyed(Func<Task<bool>> staysOpen)
    {
        ArgumentNullException.ThrowIfNull(staysOpen);
        if (IsClosed())
        {
            return;
        }

        _staysOpen = staysOpen;
        Emit(PageEvent.Close);
    }

    /// <summary>Whether the window closed while its app stays open: the browser destroyed the page's own target, and the app is not quitting. Upstream's <c>closedAlone</c>.</summary>
    public async Task<bool> ClosedAloneAsync() => _staysOpen is not null && await _staysOpen().ConfigureAwait(false);

    /// <summary>Whether the page's renderer crashed. Upstream's <c>isCrashed</c>.</summary>
    public bool IsCrashed() => Volatile.Read(ref _rendererCrashed);

    /// <summary>Failure recorded if touchscreen emulation could not be enabled or restored on this live page. Upstream's <c>touchEmulationError</c>.</summary>
    public EngineException? TouchEmulationError => _windowTouchFailure ?? _frameTouchFailure;

    /// <summary>Marks this page as failed for touchscreen emulation so subsequent steps fail closed instead of running half-emulated. Upstream's <c>failTouchEmulation</c>.</summary>
    public void FailTouchEmulation(TouchEmulationScope scope, EngineException error)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (scope == TouchEmulationScope.Window)
        {
            _windowTouchFailure ??= error;
        }
        else
        {
            _frameTouchFailure ??= error;
        }
    }

    /// <summary>Calls <paramref name="handler"/> at each <paramref name="pageEvent"/>; dispose the result to stop. Upstream's <c>on</c>.</summary>
    public IDisposable On(PageEvent pageEvent, Action handler)
    {
        lock (_gate)
        {
            if (!_handlers.TryGetValue(pageEvent, out var handlers))
            {
                handlers = [];
                _handlers[pageEvent] = handlers;
            }

            handlers.Add(handler);
        }

        return new Off(() =>
        {
            lock (_gate)
            {
                if (_handlers.TryGetValue(pageEvent, out var handlers))
                {
                    handlers.Remove(handler);
                }
            }
        });
    }

    /// <summary>Completes at the page's next <paramref name="pageEvent"/>. Upstream's <c>next</c>.</summary>
    public Task NextAsync(PageEvent pageEvent)
    {
        var source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        IDisposable? stop = null;
        stop = On(pageEvent, () =>
        {
            stop?.Dispose();
            source.TrySetResult();
        });
        return source.Task;
    }

    /// <summary>Tells the page's handlers of <paramref name="pageEvent"/>. Upstream's <c>emit</c>.</summary>
    public void Emit(PageEvent pageEvent)
    {
        if (pageEvent == PageEvent.Close)
        {
            if (Interlocked.Exchange(ref _closed, true))
            {
                return;
            }

            Keyboard.Reset();
            Mouse.Reset();
        }

        Action[] handlers;
        lock (_gate)
        {
            handlers = _handlers.TryGetValue(pageEvent, out var list) ? [.. list] : [];
        }

        foreach (var handler in handlers)
        {
            handler();
        }
    }

    /// <summary>The document's title; empty while the page has no document to ask. Upstream's <c>title</c>.</summary>
    public async Task<string> TitleAsync()
    {
        var response = await Session
            .SendAsync("Runtime.evaluate", new { expression = "document.title", returnByValue = true })
            .ConfigureAwait(false);
        var value = response.GetProperty("result").TryGetProperty("value", out var title) ? title : default;
        return value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
    }

    /// <summary>Brings the page's window to the front. Upstream's <c>bringToFront</c>.</summary>
    public async Task BringToFrontAsync()
    {
        if (BringToFrontHook is { } hook)
        {
            await hook().ConfigureAwait(false);
            return;
        }

        await Session.SendAsync("Page.bringToFront").ConfigureAwait(false);
    }

    /// <summary>The page went to another entry of its document. Upstream's <c>navigatedWithinDocument</c>.</summary>
    public void NavigatedWithinDocument() => Interlocked.Increment(ref _withinDocument);

    /// <summary>Why the current document is an error page, when the address it was to show did not load. Upstream's <c>loadFailure</c>.</summary>
    public TestException? LoadFailure() =>
        Volatile.Read(ref _failedUrl) is { } url
            ? new TestException("ACTION_FAILED", $"navigation failed: the window could not load {url}")
            : null;

    /// <summary>The address the current document stands in for, when it did not load. Upstream's <c>unreachableUrl</c>.</summary>
    public string? UnreachableUrl => Volatile.Read(ref _failedUrl);

    /// <summary>The page's main frame went to another document. Upstream's <c>navigatedToDocument</c>.</summary>
    /// <param name="unreachableUrl">The address that did not load, when the document is the error page shown in its place.</param>
    public void NavigatedToDocument(string? unreachableUrl = null)
    {
        Volatile.Write(ref _failedUrl, unreachableUrl);
        Interlocked.Increment(ref _toDocument);
        Emit(PageEvent.Navigate);
    }

    /// <summary>A frame inside the page navigated. Upstream's <c>navigatedInChildFrame</c>.</summary>
    public void NavigatedInChildFrame() => Interlocked.Increment(ref _inChildFrames);

    /// <summary>The current document fired its load event. Upstream's <c>markLoaded</c>.</summary>
    public void MarkLoaded()
    {
        Volatile.Write(ref _loaded, true);
        Emit(PageEvent.Load);
    }

    /// <summary>
    /// The page has another document: the isolated world of the last one is dropped, and its nodes are no longer this page's. Neither are
    /// its frames of other sites, so a frame's refusal to emulate a touchscreen goes too. A refusal on the window's own session stays: a
    /// new document does not emulate a touchscreen the window refused. Upstream's <c>documentChanged</c>.
    /// </summary>
    public void DocumentChanged()
    {
        lock (_gate)
        {
            _isolated = null;
            _scripts.Clear();
        }

        _frameTouchFailure = null;
        Volatile.Write(ref _rendererCrashed, false);
        Interlocked.Increment(ref _documents);
        Volatile.Write(ref _loaded, false);
        Emit(PageEvent.Document);
    }

    /// <summary>
    /// The renderer crashed: its document is gone, and so is every answer it owed. A gesture still waiting for one would hold the next
    /// back for good, and nothing it pressed is held in the renderer that comes next. Upstream's <c>crashed</c>.
    /// </summary>
    public void Crashed()
    {
        DocumentChanged();
        lock (_gate)
        {
            _bindings.Clear();
            _gestures = Task.CompletedTask;
        }

        Volatile.Write(ref _rendererCrashed, true);
        Keyboard.Reset();
        Mouse.Reset();
    }

    /// <summary>
    /// Runs one gesture after the ones before it have let go. A gesture its caller stopped waiting for still has keys and buttons to
    /// release once the page answers; the next one starts with none held. One that never lets go (a page that stopped drawing frames
    /// answers no wait for one) holds its turn only a moment past <paramref name="deadline"/>, its operation's end. Its turn starts when
    /// the one before it ends, however long it waited. Upstream's <c>exclusive</c>.
    /// </summary>
    public Task<T> ExclusiveAsync<T>(Func<Task<T>> gesture, Deadline deadline, TimeProvider? clock = null)
    {
        clock ??= TimeProvider.System;
        lock (_gate)
        {
            var before = _gestures;
            var run = RunAfterAsync(before, gesture);
            _gestures = HoldAsync(before, run, deadline, clock);
            return run;
        }
    }

    /// <inheritdoc cref="ExclusiveAsync{T}(Func{Task{T}}, Deadline, TimeProvider?)"/>
    public Task ExclusiveAsync(Func<Task> gesture, Deadline deadline, TimeProvider? clock = null) =>
        ExclusiveAsync(
            async () =>
            {
                await gesture().ConfigureAwait(false);
                return true;
            },
            deadline,
            clock
        );

    /// <summary>
    /// Video owns the session's one screencast while it records, even if a gesture or screenshot is in progress. Upstream's
    /// <c>setRecording</c>.
    /// </summary>
    public void SetRecording(bool active)
    {
        Volatile.Write(ref _recording, active);
        if (Volatile.Read(ref _captures) > 0)
        {
            DrawForCapture(!active);
        }
    }

    /// <summary>
    /// Keeps frames flowing until the last screenshot or gesture releases the window. Upstream's <c>keepDrawing</c>.
    /// </summary>
    public Action KeepDrawing()
    {
        if (Interlocked.Increment(ref _captures) == 1 && !Volatile.Read(ref _recording))
        {
            DrawForCapture(true);
        }

        var released = 0;
        return () =>
        {
            if (
                Interlocked.Exchange(ref released, 1) == 0
                && Interlocked.Decrement(ref _captures) == 0
                && !Volatile.Read(ref _recording)
            )
            {
                DrawForCapture(false);
            }
        };
    }

    /// <summary>
    /// A hidden window may never answer a screenshot request unless something captures it. Chromium draws nothing of a window that is
    /// hidden or minimized, and a screencast is the protocol's way to say so. Upstream's <c>captured</c>.
    /// </summary>
    public async Task<T> CapturedAsync<T>(Func<Task<T>> capture)
    {
        var release = KeepDrawing();
        try
        {
            return await capture().ConfigureAwait(false);
        }
        finally
        {
            release();
        }
    }

    /// <summary>
    /// A screencast makes Chromium draw a hidden window at its normal frame rate. Skip the frames on the wire. Commands on this session
    /// go out in order, so the next input need not wait for a reply. Upstream's <c>drawForCapture</c>.
    /// </summary>
    private void DrawForCapture(bool active) =>
        _ = Quietly(
            active
                ? Session.SendAsync(
                    "Page.startScreencast",
                    new
                    {
                        format = "jpeg",
                        quality = 1,
                        maxWidth = 16,
                        maxHeight = 16,
                        everyNthFrame = SkipFrames,
                    }
                )
                : Session.SendAsync("Page.stopScreencast")
        );

    /// <summary>
    /// Keeps a function as a private DevTools handle until Chromium destroys its context. Only constant engine sources belong here, never
    /// call data. A failed installation leaves the next read free to try again. Upstream's <c>script</c>.
    /// </summary>
    public Task<string> ScriptAsync(string source, int? contextId = null)
    {
        lock (_gate)
        {
            if (_scripts.TryGetValue(source, out var cached) && cached.ContextId == contextId)
            {
                return cached.Handle;
            }

            var installed = InstallScriptAsync(source, contextId);
            _scripts[source] = (contextId, installed);
            _ = installed.ContinueWith(
                _ =>
                {
                    lock (_gate)
                    {
                        if (_scripts.TryGetValue(source, out var current) && ReferenceEquals(current.Handle, installed))
                        {
                            _scripts.Remove(source);
                        }
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.NotOnRanToCompletion,
                TaskScheduler.Default
            );
            return installed;
        }
    }

    private async Task<string> InstallScriptAsync(string source, int? contextId)
    {
        var response = await Session
            .SendAsync(
                "Runtime.evaluate",
                contextId is { } id
                    ? new Dictionary<string, object> { ["expression"] = $"({source})", ["contextId"] = id }
                    : new Dictionary<string, object> { ["expression"] = $"({source})" }
            )
            .ConfigureAwait(false);
        if (response.TryGetProperty("exceptionDetails", out var details))
        {
            throw new InvalidOperationException(Thrown(details));
        }

        return
            response.GetProperty("result").TryGetProperty("objectId", out var objectId)
            && objectId.GetString() is { } handle
            ? handle
            : throw new InvalidOperationException("the window could not install the page function");
    }

    /// <summary>The execution context of the engine's isolated world in the page's main frame, made once per document. Upstream's <c>world</c>.</summary>
    public Task<int> WorldAsync()
    {
        lock (_gate)
        {
            if (_isolated is null)
            {
                var world = MakeWorldAsync();
                _isolated = world;
                _ = world.ContinueWith(
                    _ =>
                    {
                        lock (_gate)
                        {
                            if (ReferenceEquals(_isolated, world))
                            {
                                _isolated = null;
                            }
                        }
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted,
                    TaskScheduler.Default
                );
            }

            return _isolated;
        }
    }

    /// <summary>The execution context of the current document's isolated world if it has already been created. Upstream's <c>currentWorld</c>.</summary>
    public Task<int>? CurrentWorld()
    {
        lock (_gate)
        {
            return _isolated;
        }
    }

    /// <summary>Registers a DevTools runtime binding in the engine's isolated world once per session. Upstream's <c>ensureBinding</c>.</summary>
    public Task EnsureBindingAsync(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        Task pending;
        lock (_gate)
        {
            if (!_bindings.TryGetValue(name, out pending!))
            {
                pending = BindAsync(name);
                _bindings[name] = pending;
                _ = pending.ContinueWith(
                    _ =>
                    {
                        lock (_gate)
                        {
                            if (_bindings.TryGetValue(name, out var current) && ReferenceEquals(current, pending))
                            {
                                _bindings.Remove(name);
                            }
                        }
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted,
                    TaskScheduler.Default
                );
            }
        }

        return pending;
    }

    private async Task BindAsync(string name) =>
        await Session
            .SendAsync("Runtime.addBinding", new { name, executionContextName = WorldName })
            .ConfigureAwait(false);

    /// <summary>
    /// Runs test code in the page's own world, where the app's globals are: <paramref name="source"/> is a function expression called
    /// with <paramref name="arg"/>. Throws <see cref="EvaluateException"/> when the code throws. Upstream's <c>evaluateInPage</c>.
    /// </summary>
    public async Task<object?> EvaluateInPageAsync(string source, object? arg)
    {
        var response = await Session
            .SendAsync("Runtime.evaluate", new { expression = "globalThis" })
            .ConfigureAwait(false);
        if (
            !response.GetProperty("result").TryGetProperty("objectId", out var scope)
            || scope.GetString() is not { } objectId
        )
        {
            throw new InvalidOperationException("the page has no global object to run code on");
        }

        try
        {
            return await Evaluate
                .CallForPlainDataAsync(Session, "screen.evaluate", objectId, source, arg, userGesture: true)
                .ConfigureAwait(false);
        }
        finally
        {
            _ = Quietly(Session.SendAsync("Runtime.releaseObject", new { objectId }));
        }
    }

    /// <summary>
    /// Retries a CDP <c>Page.*</c> command across Chromium's brief RenderDocument commit gap (<c>-32000: Not attached to an active page</c>)
    /// until it succeeds or <paramref name="deadline"/> expires. Calls <paramref name="onRefused"/> on a committing-page refusal so a caller
    /// can withdraw an optimistic commit mark before waiting. Upstream's <c>retryWhileCommitting</c>.
    /// </summary>
    /// <param name="send">One attempt.</param>
    /// <param name="deadline">When the retries stop.</param>
    /// <param name="signal">Cuts the wait between attempts short.</param>
    /// <param name="onRefused">Called on each refusal, before the wait.</param>
    /// <param name="clock">.NET-only: the clock the deadline and the wait read. Default: the system's.</param>
    public static async Task<T> RetryWhileCommittingAsync<T>(
        Func<Task<T>> send,
        Deadline deadline,
        CancellationToken signal = default,
        Action? onRefused = null,
        TimeProvider? clock = null
    )
    {
        ArgumentNullException.ThrowIfNull(send);
        ArgumentNullException.ThrowIfNull(deadline);
        clock ??= TimeProvider.System;
        Exception? lastCause = null;
        for (var attempt = 0; ; attempt++)
        {
            if (attempt > 0 && deadline.Remaining(clock.GetUtcNow()) <= TimeSpan.Zero)
            {
                throw CommitTimeout(lastCause);
            }

            try
            {
                return await send().ConfigureAwait(false);
            }
            catch (ProtocolError cause) when (cause.Code == -32000 && CommittingPage.IsMatch(cause.Message))
            {
                lastCause = cause;
                onRefused?.Invoke();
                var remaining = deadline.Remaining(clock.GetUtcNow());
                if (remaining <= TimeSpan.Zero)
                {
                    throw CommitTimeout(cause);
                }

                await Time.Sleep(remaining < CommitRetry ? remaining : CommitRetry, clock, signal)
                    .ConfigureAwait(false);
            }
        }
    }

    private static EngineException CommitTimeout(Exception? cause) =>
        new(
            EngineErrorCodes.OperationTimeout,
            "timed out waiting for the page to finish committing",
            retryable: false,
            inner: cause
        );

    /// <summary>
    /// Reloads the page's document and completes once the new one has loaded: a load the document before it was still finishing does not
    /// count. A reload refused while the page is committing a new document is sent again until <paramref name="budget"/> runs out. A
    /// renderer that crashed just before an accepted reload took it down is reloaded once more. Throws when the window closes, its renderer
    /// crashes again or in the new document, or the document does not load. Upstream's <c>reload</c>.
    /// </summary>
    /// <param name="budget">The call's budget: it sends the command, and its mark is withdrawn when a send is refused.</param>
    /// <param name="signal">The call's cancellation.</param>
    /// <param name="send">What reloads the page. Default: the <c>Page.reload</c> command.</param>
    public async Task ReloadAsync(Budget budget, CancellationToken signal = default, Func<Task>? send = null)
    {
        ArgumentNullException.ThrowIfNull(budget);
        var before = Generation;
        var navigations = DocumentNavigations;
        Task? sending = null;
        var sendGate = new object();
        var resent = false;
        var lost = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var lostCause = new InvalidOperationException("the renderer's crash took the reload");
        using var stopRetry = CancellationTokenSource.CreateLinkedTokenSource(signal);
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Gone()
        {
            stopRetry.Cancel();
            ended.TrySetException(
                new InvalidOperationException(
                    "the window closed or its renderer crashed while it reloaded (Target closed)"
                )
            );
        }

        // A crash the engine learns of before the reload is answered predates it, and the reload recovers the window. One learned
        // of after the answer, with no new document yet, took the reload with it.
        void OnCrash()
        {
            lock (sendGate)
            {
                if (resent || DocumentNavigations != navigations)
                {
                    Gone();
                }
                else if (sending?.IsCompletedSuccessfully == true)
                {
                    lost.TrySetException(lostCause);
                }
            }
        }

        using var closed = On(PageEvent.Close, Gone);
        using var crashed = On(PageEvent.Crash, OnCrash);
        Absorb(ended.Task);
        try
        {
            Task<bool> SendReload()
            {
                // Read again before each attempt so an earlier navigation that finished during a commit-gap retry cannot satisfy this reload.
                before = Generation;
                lock (sendGate)
                {
                    navigations = DocumentNavigations;
                    sending = send is null ? Session.SendAsync("Page.reload") : send();
                    return SendAndAnswerAsync(sending);
                }
            }

            static async Task<bool> SendAndAnswerAsync(Task sent)
            {
                await sent.ConfigureAwait(false);
                return true;
            }

            while (true)
            {
                lock (sendGate)
                {
                    sending = null;
                    lost = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                }

                var reload = RetryWhileCommittingAsync(
                    () => budget.SendAsync(SendReload),
                    budget.Waits,
                    stopRetry.Token,
                    () =>
                    {
                        // A reload the page already took is never unsent, whatever the resend is told.
                        if (!resent)
                        {
                            budget.Withdraw();
                        }
                    },
                    budget.Clock
                );
                Absorb(reload);
                await (await Task.WhenAny(reload, ended.Task).ConfigureAwait(false)).ConfigureAwait(false);
                var stopped = Task.WhenAny(ended.Task, lost.Task).Unwrap();
                Absorb(stopped);
                try
                {
                    // Each wait subscribes before it checks the state: an event on the DevTools reader thread between the check and the
                    // subscription would otherwise be missed, and the wait would last until the budget ends.
                    await WaitUntilAsync(PageEvent.Document, () => Generation != before, stopped).ConfigureAwait(false);
                    await WaitUntilAsync(PageEvent.Load, () => HasLoaded, stopped).ConfigureAwait(false);
                    break;
                }
                catch (InvalidOperationException cause) when (ReferenceEquals(cause, lostCause))
                {
                    resent = true;
                }
            }

            if (LoadFailure() is { } failure)
            {
                throw failure;
            }
        }
        finally
        {
            await stopRetry.CancelAsync().ConfigureAwait(false);
        }
    }

    private static void Absorb(Task task) =>
        _ = task.ContinueWith(
            static finished => _ = finished.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default
        );

    private async Task WaitUntilAsync(PageEvent pageEvent, Func<bool> done, Task ended)
    {
        while (true)
        {
            var signal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = On(pageEvent, () => signal.TrySetResult());
            if (done())
            {
                return;
            }

            await (await Task.WhenAny(signal.Task, ended).ConfigureAwait(false)).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Calls a self-contained page function (<paramref name="function"/>, a function expression's source) in the isolated world with
    /// JSON arguments and returns its JSON result. Upstream's <c>evaluate</c>.
    /// </summary>
    public async Task<T?> EvaluateAsync<T>(string function, params object?[] args)
    {
        if (EvaluateHook is { } hook)
        {
            var raw = await hook(function, args).ConfigureAwait(false);
            return raw switch
            {
                T typed => typed,
                JsonElement element when element.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null) =>
                    element.Deserialize<T>(),
                _ => default,
            };
        }

        var contextId = await WorldAsync().ConfigureAwait(false);
        var expression = $"({function})(...{JsonSerializer.Serialize(args)})";
        var response = await Session
            .SendAsync(
                "Runtime.evaluate",
                new
                {
                    expression,
                    contextId,
                    returnByValue = true,
                    awaitPromise = true,
                }
            )
            .ConfigureAwait(false);
        if (response.TryGetProperty("exceptionDetails", out var details))
        {
            throw new InvalidOperationException(Thrown(details));
        }

        return response.GetProperty("result").TryGetProperty("value", out var value) ? value.Deserialize<T>() : default;
    }

    /// <summary>What a page function threw, as the protocol reports it. Upstream's <c>thrown</c>.</summary>
    public static string Thrown(JsonElement details)
    {
        if (
            details.TryGetProperty("exception", out var exception)
            && exception.TryGetProperty("description", out var description)
            && description.ValueKind == JsonValueKind.String
        )
        {
            return description.GetString() ?? "";
        }

        return details.TryGetProperty("text", out var text) ? text.GetString() ?? "" : "";
    }

    private static async Task RunAfterAsync(Task before, Func<Task> gesture)
    {
        await before.ConfigureAwait(false);
        await gesture().ConfigureAwait(false);
    }

    private static async Task<T> RunAfterAsync<T>(Task before, Func<Task<T>> gesture)
    {
        await before.ConfigureAwait(false);
        return await gesture().ConfigureAwait(false);
    }

    private static async Task HoldAsync(Task before, Task run, Deadline deadline, TimeProvider clock)
    {
        await before.ConfigureAwait(false);
        using var lapsed = new CancellationTokenSource();
        // Upstream clamps to Node's longest timer: a longer delay is no wait there, and Task.Delay refuses one past its own limit.
        var wait = TimeSpan.FromMilliseconds(
            Math.Min((deadline.Remaining(clock.GetUtcNow()) + ReleaseDelay).TotalMilliseconds, MaxTimerMs)
        );
        var timer = Task.Delay(wait, clock, lapsed.Token);
        var settled = Quietly(run);
        await Task.WhenAny(settled, timer).ConfigureAwait(false);
        await lapsed.CancelAsync().ConfigureAwait(false);
    }

    /// <summary>Waits for <paramref name="work"/> and absorbs its failure.</summary>
    private static async Task Quietly(Task work)
    {
        try
        {
            await work.ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Upstream's .catch(() => undefined): the work's own caller sees its failure.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            // Nothing else to do: the caller of the work sees its failure.
            System.Diagnostics.Debug.WriteLine($"an abandoned page call failed: {cause.Message}");
        }
    }

    private async Task<int> MakeWorldAsync()
    {
        var tree = await Session.SendAsync("Page.getFrameTree").ConfigureAwait(false);
        var frameId = tree.GetProperty("frameTree").GetProperty("frame").GetProperty("id").GetString();
        var world = await Session
            .SendAsync(
                "Page.createIsolatedWorld",
                new
                {
                    frameId,
                    worldName = WorldName,
                    grantUniveralAccess = false,
                }
            )
            .ConfigureAwait(false);
        return world.GetProperty("executionContextId").GetInt32();
    }

    private sealed class Off(Action off) : IDisposable
    {
        public void Dispose() => off();
    }
}
