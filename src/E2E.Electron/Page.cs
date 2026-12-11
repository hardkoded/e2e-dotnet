// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Electron.Cdp;
using E2E.Internal;
using CdpSession = E2E.Electron.Cdp.Session;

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
}

/// <summary>
/// One page target of the app: a window's or a view's web contents, its DevTools session, the isolated world the engine's page-side code
/// runs in, and its keyboard and mouse. Port of upstream's <c>page.ts</c>.
/// </summary>
public sealed class PageTarget : IInputTarget
{
    /// <summary>The isolated world the engine's own page-side reads run in, apart from the app's globals. Upstream's <c>WORLD_NAME</c>.</summary>
    public const string WorldName = "__e2e_electron__";

    /// <summary>How long past its operation's end a gesture may still hold the page's input, to release what it pressed.</summary>
    private static readonly TimeSpan ReleaseDelay = TimeSpan.FromSeconds(1);

    private readonly object _gate = new();
    private readonly Dictionary<PageEvent, List<Action>> _handlers = [];
    private string _address;
    private bool _closed;
    private Task<int>? _isolated;
    private int _documents;
    private long _nextNodeId = 1;
    private int _withinDocument;
    private int _inChildFrames;
    private bool _loaded;
    private Task _gestures = Task.CompletedTask;
    private int _captures;

    /// <summary>Creates the page of <paramref name="targetId"/>.</summary>
    /// <param name="targetId">The DevTools target id.</param>
    /// <param name="session">The target's session.</param>
    /// <param name="url">The page's address.</param>
    /// <param name="opener">The window whose page opened this one with <c>window.open</c> or a link, when one did.</param>
    /// <param name="held">What is held down, shared across the app's pages. Default: the opener's, else a new one.</param>
    public PageTarget(
        string targetId,
        CdpSession session,
        string url,
        PageTarget? opener = null,
        HeldInput? held = null
    )
    {
        TargetId = targetId;
        Session = session;
        Opener = opener;
        _address = url;
        Held = held ?? opener?.Held ?? new HeldInput();
        Keyboard = new Cdp.Keyboard(this, Held);
        Mouse = new Mouse(this, Keyboard, Held);
    }

    /// <summary>The DevTools target id.</summary>
    public string TargetId { get; }

    /// <inheritdoc />
    public CdpSession Session { get; }

    /// <summary>The window whose page opened this one with <c>window.open</c> or a link, when one did.</summary>
    public PageTarget? Opener { get; }

    /// <summary>The page's keyboard.</summary>
    public Cdp.Keyboard Keyboard { get; }

    /// <summary>The page's mouse.</summary>
    public Mouse Mouse { get; }

    /// <summary>What is held down, shared across the app's pages.</summary>
    public HeldInput Held { get; }

    /// <summary>
    /// How many documents the page has left behind. A node id carries it, so a node of a document the window no longer shows is told
    /// from one that left the document it is in.
    /// </summary>
    public int Generation => Volatile.Read(ref _documents);

    /// <summary>Reserves <paramref name="count"/> ids for one read's new nodes and returns the first: a read that was abandoned never shares one with a later read. Upstream's <c>reserveIds</c>.</summary>
    public long ReserveIds(int count) => Interlocked.Add(ref _nextNodeId, count) - count;

    /// <summary>How many times the page went to another history entry of the same document (a fragment, pushState, back to one).</summary>
    public int SameDocumentNavigations => Volatile.Read(ref _withinDocument);

    /// <summary>How many times a frame inside the page navigated, to another document or within its own.</summary>
    public int ChildFrameNavigations => Volatile.Read(ref _inChildFrames);

    /// <summary>Whether the current document has fired its load event.</summary>
    public bool HasLoaded => Volatile.Read(ref _loaded);

    /// <summary>Set while a recording's screencast runs on the page: a capture then leaves the screencast alone.</summary>
    public bool Recording { get; set; }

    /// <summary>Replaces what <see cref="BringToFrontAsync"/> does. .NET-only: upstream's integration test assigns <c>page.bringToFront</c> with <c>Object.assign</c>.</summary>
    internal Func<Task>? BringToFrontHook { get; set; }

    /// <summary>The page's address. Upstream's <c>url()</c>.</summary>
    public string Url() => Volatile.Read(ref _address);

    /// <summary>The page went to <paramref name="url"/>. Upstream's <c>navigated</c>.</summary>
    public void Navigated(string url) => Volatile.Write(ref _address, url);

    /// <summary>Whether the page closed. Upstream's <c>isClosed</c>.</summary>
    public bool IsClosed() => Volatile.Read(ref _closed);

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

    /// <summary>A frame inside the page navigated. Upstream's <c>navigatedInChildFrame</c>.</summary>
    public void NavigatedInChildFrame() => Interlocked.Increment(ref _inChildFrames);

    /// <summary>The current document fired its load event. Upstream's <c>markLoaded</c>.</summary>
    public void MarkLoaded()
    {
        Volatile.Write(ref _loaded, true);
        Emit(PageEvent.Load);
    }

    /// <summary>
    /// The page has another document: the isolated world of the last one is dropped, and its nodes are no longer this page's. Upstream's
    /// <c>documentChanged</c>.
    /// </summary>
    public void DocumentChanged()
    {
        lock (_gate)
        {
            _isolated = null;
        }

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
            _gestures = Task.CompletedTask;
        }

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
    /// Runs a capture with the page counted as being captured. Chromium draws nothing of a window that is hidden or minimized, and a
    /// screenshot of one never returns, unless something captures it: a screencast is the protocol's way to say so. Its frames are not
    /// read. Upstream's <c>captured</c>.
    /// </summary>
    public async Task<T> CapturedAsync<T>(Func<Task<T>> capture)
    {
        var first = Interlocked.Increment(ref _captures) == 1;
        if (!Recording && first)
        {
            await Quietly(
                    Session.SendAsync(
                        "Page.startScreencast",
                        new
                        {
                            format = "jpeg",
                            quality = 1,
                            maxWidth = 16,
                            maxHeight = 16,
                        }
                    )
                )
                .ConfigureAwait(false);
        }

        try
        {
            return await capture().ConfigureAwait(false);
        }
        finally
        {
            if (Interlocked.Decrement(ref _captures) == 0 && !Recording)
            {
                await Quietly(Session.SendAsync("Page.stopScreencast")).ConfigureAwait(false);
            }
        }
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
                .CallForPlainDataAsync(Session, objectId, source, arg, userGesture: true)
                .ConfigureAwait(false);
        }
        finally
        {
            _ = Quietly(Session.SendAsync("Runtime.releaseObject", new { objectId }));
        }
    }

    /// <summary>
    /// Reloads the page's document and completes once the new one has loaded: a load the document before it was still finishing does not
    /// count. Throws when the window closes or its renderer crashes instead. Upstream's <c>reload</c>.
    /// </summary>
    public async Task ReloadAsync()
    {
        var before = Generation;
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Gone() =>
            ended.TrySetException(
                new InvalidOperationException(
                    "the window closed or its renderer crashed while it reloaded (Target closed)"
                )
            );
        using var closed = On(PageEvent.Close, Gone);
        using var crashed = On(PageEvent.Crash, Gone);
        _ = ended.Task.ContinueWith(
            static task => _ = task.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default
        );
        await Session.SendAsync("Page.reload").ConfigureAwait(false);
        // Each wait subscribes before it checks the state: an event on the DevTools reader thread between the check and the
        // subscription would otherwise be missed, and the wait would last until the budget ends.
        await WaitUntilAsync(PageEvent.Document, () => Generation != before, ended.Task).ConfigureAwait(false);
        await WaitUntilAsync(PageEvent.Load, () => HasLoaded, ended.Task).ConfigureAwait(false);
    }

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
        var wait = deadline.Remaining(clock.GetUtcNow()) + ReleaseDelay;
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
