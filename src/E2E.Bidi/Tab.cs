// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using WebDriverBiDi;

namespace E2E.Bidi;

/// <summary>Where one node lives: the browsing context whose document holds it, and its id in that document's registry. Upstream's <c>NodeHome</c>.</summary>
/// <param name="Tab">The tab.</param>
/// <param name="Context">The browsing context.</param>
/// <param name="PageId">The id in that document's registry.</param>
internal sealed record NodeHome(Tab Tab, string Context, string PageId);

/// <summary>
/// One tab of an attempt: a top-level browsing context with its keyboard and mouse, and the node ids reads minted in it and in its frames. Ids live in the page (the
/// reader stamps each element and keeps it in a registry); the tab only remembers which browsing context, the tab's own document or a
/// frame's, holds each one. Port of upstream's <c>Tab</c> in <c>packages/bidi/src/tab.ts</c>.
/// </summary>
/// <param name="driver">The protocol session the tab is in. Upstream's <c>connection</c>.</param>
/// <param name="context">The tab's own browsing context.</param>
/// <param name="onPointerMove">Told after each move of the tab's mouse whether the pointer sits at the origin.</param>
/// <param name="syncFrameBeforeWheel">Whether wheel input waits for a painted frame first (Firefox). Upstream's <c>syncFrameBeforeWheel</c>.</param>
internal sealed class Tab(
    BiDiDriver driver,
    string context,
    Action<bool>? onPointerMove = null,
    bool syncFrameBeforeWheel = false
)
{
    /// <summary>Isolated sandbox for pre-wheel frame sync so fake timers or overridden globals in the page realm cannot stall it. Upstream's <c>FRAME_SANDBOX</c>.</summary>
    private const string FrameSandbox = "e2e-frame";

    /// <summary>Resolves after one painted frame in the sandbox, or immediately when hidden. Upstream's <c>NEXT_FRAME</c>.</summary>
    private const string NextFrame =
        "() => (document.visibilityState === 'hidden' ? undefined : new Promise((resolve) => requestAnimationFrame(() => setTimeout(resolve, 0))))";

    /// <summary>Upper bound on pre-wheel frame sync so a stalled paint never starves the wheel input itself. Upstream's <c>WHEEL_FRAME_CAP_MS</c>.</summary>
    private const int WheelFrameCapMs = 200;

    /// <summary>Nested frame depth a read enters, and focus is followed to; deeper frames stay boundary nodes. Upstream's <c>MAX_FRAME_DEPTH</c>.</summary>
    public const int MaxFrameDepth = 4;

    /// <summary>The id of every observation's root: the tab's document element, stable across reads and navigations. Upstream's <c>ROOT_ID</c>.</summary>
    public const string RootId = "root";

    private readonly Dictionary<string, string> _homes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FrameLink> _frames = new(StringComparer.Ordinal);

    /// <summary>Browsing contexts of the frames inside the tab, at any depth, as the browser reported them created.</summary>
    private readonly HashSet<string> _frameContexts = new(StringComparer.Ordinal);

    private readonly Lock _gate = new();
    private Task _turn = Task.CompletedTask;

    /// <summary>How many navigations the engine is making in the tab right now.</summary>
    private int _engineNavigations;

    /// <summary>The newest navigation that started while the engine navigated: its own, which the step that asked for it tells.</summary>
    private string? _ownNavigation;

    /// <summary>The protocol session the tab is in. Upstream's <c>connection</c>.</summary>
    public BiDiDriver Driver { get; } = driver;

    /// <summary>The tab's keyboard. Upstream's <c>keyboard</c>.</summary>
    public Keyboard Keyboard { get; } = new(driver, () => context);

    /// <summary>The tab's mouse. Upstream's <c>mouse</c>.</summary>
    public Mouse Mouse { get; } = new(driver, () => context, onPointerMove);

    /// <summary>The tab's own browsing context.</summary>
    public string Context { get; } = context;

    /// <summary>Set once the browser says the tab closed.</summary>
    public bool Closed { get; set; }

    /// <summary>The page id of the document element the root id stands for, from the newest read. Upstream's <c>rootPageId</c>.</summary>
    public string? RootPageId { get; set; }

    /// <summary>
    /// On Firefox, waits briefly for a painted frame in an isolated BiDi sandbox before wheel input so APZ hit-tests against the latest scroll
    /// tree. No-op on Chromium, and capped below the full call budget so a stalled paint never prevents the wheel event from dispatching.
    /// Upstream's <c>syncWheelFrame</c>.
    /// </summary>
    public async Task SyncWheelFrameAsync(Budget budget)
    {
        ArgumentNullException.ThrowIfNull(budget);
        if (!syncFrameBeforeWheel || !budget.Live())
        {
            return;
        }

        var cap = TimeSpan.FromMilliseconds(
            Math.Min(
                WheelFrameCapMs,
                Math.Max(1, Math.Floor(budget.Deadline.Remaining(budget.Clock.GetUtcNow()).TotalMilliseconds / 2))
            )
        );
        var parameters = new WebDriverBiDi.Script.CallFunctionCommandParameters(
            NextFrame,
            new WebDriverBiDi.Script.ContextTarget(Context) { Sandbox = FrameSandbox },
            true
        )
        {
            ResultOwnership = WebDriverBiDi.Script.ResultOwnership.None,
        };
        using var capped = CancellationTokenSource.CreateLinkedTokenSource(budget.Call.Signal);
        try
        {
            await Budgets
                .AnswerWithinAsync(Driver.Script.CallFunctionAsync(parameters, null, capped.Token), cap)
                .ConfigureAwait(false);
        }
        finally
        {
            // A sync that outlived its cap stops waiting for a paint that may never come.
            await capped.CancelAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Runs <paramref name="work"/> after every earlier piece of work on this tab: one gesture at a time. Upstream's <c>exclusive</c>.</summary>
    public Task<T> ExclusiveAsync<T>(Func<Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        Task<T> run;
        lock (_gate)
        {
            run = _turn
                .ContinueWith(_ => work(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default)
                .Unwrap();
            _turn = run.ContinueWith(
                static _ => { },
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default
            );
        }

        return run;
    }

    /// <summary>Runs one library entry in this tab's document. Upstream's <c>call</c>.</summary>
    public Task<T?> CallAsync<T>(string name, object?[] args, CancellationToken cancellationToken = default) =>
        PageLib.PageCallAsync<T>(Driver, Context, name, args, cancellationToken);

    /// <summary>
    /// Runs one node operation on the element that holds keyboard focus, in whichever document holds it: the tab's, or a frame's when focus
    /// went into an iframe. Null when nothing holds focus, or the frame that held it went away under the call. Upstream's <c>focused</c>.
    /// </summary>
    public async Task<T?> FocusedAsync<T>(string name, object?[] args, CancellationToken cancellationToken = default)
    {
        var at = Context;
        try
        {
            for (var depth = 0; depth < MaxFrameDepth; depth += 1)
            {
                var inner = await PageLib.FocusedFrameAsync(Driver, at, cancellationToken).ConfigureAwait(false);

                // The page answers with a window of its choosing, so only a frame the browser reported inside this tab is followed.
                if (inner is null || !Holds(inner))
                {
                    break;
                }

                at = inner;
            }

            return await PageLib
                .PageCallAsync<T>(Driver, at, "focused", [name, args], cancellationToken)
                .ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A frame that navigated or was removed answers no such frame, which for the tab's own document means the tab closed.
        catch (Exception cause)
            when (at != Context && cause is not OperationCanceledException && BidiErrors.FrameGone(cause))
#pragma warning restore CA1031
        {
            return default;
        }
    }

    /// <summary>Records the browsing context a read found each id in. Upstream's <c>remember</c>.</summary>
    public void Remember(string browsingContext, IEnumerable<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        lock (_gate)
        {
            foreach (var id in ids)
            {
                _homes[id] = browsingContext;
            }
        }
    }

    /// <summary>Records a frame's browsing context and how its iframe is found again. Upstream's <c>linkFrame</c>.</summary>
    public void LinkFrame(string child, string parent, string selector)
    {
        lock (_gate)
        {
            _frames[child] = new FrameLink(parent, selector);
        }
    }

    /// <summary>Records a frame the browser created inside the tab. Upstream's <c>addFrame</c>.</summary>
    public void AddFrame(string browsingContext)
    {
        lock (_gate)
        {
            _frameContexts.Add(browsingContext);
        }
    }

    /// <summary>Forgets a frame the browser destroyed. Upstream's <c>dropFrame</c>.</summary>
    public void DropFrame(string browsingContext)
    {
        lock (_gate)
        {
            _frameContexts.Remove(browsingContext);
            _frames.Remove(browsingContext);
        }
    }

    /// <summary>Whether a browsing context is the tab's own or a frame's inside it. Upstream's <c>holds</c>.</summary>
    public bool Holds(string browsingContext)
    {
        lock (_gate)
        {
            return browsingContext == Context
                || _frameContexts.Contains(browsingContext)
                || _frames.ContainsKey(browsingContext);
        }
    }

    /// <summary>Whether an id was minted in this tab. Upstream's <c>owns</c>.</summary>
    public bool Owns(string id)
    {
        lock (_gate)
        {
            return id == RootId || _homes.ContainsKey(id);
        }
    }

    /// <summary>Runs a navigation the engine makes in the tab, so the trace leaves it to the step that asked for it. Upstream's <c>navigating</c>.</summary>
    public async Task<T> NavigatingAsync<T>(Func<Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        Interlocked.Increment(ref _engineNavigations);
        try
        {
            return await work().ConfigureAwait(false);
        }
        finally
        {
            Interlocked.Decrement(ref _engineNavigations);
        }
    }

    /// <summary>Takes a navigation that started in the tab's own document. Upstream's <c>navigationStarted</c>.</summary>
    public void NavigationStarted(string? navigation)
    {
        if (navigation is not null && Volatile.Read(ref _engineNavigations) > 0)
        {
            lock (_gate)
            {
                _ownNavigation = navigation;
            }
        }
    }

    /// <summary>
    /// Takes a load of the tab's own document, and answers whether the app made it on its own to a place worth telling: not a navigation the
    /// engine made, and not a blank or <c>data:</c> document. Upstream's <c>loaded</c>.
    /// </summary>
    public bool Loaded(string? navigation, string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        lock (_gate)
        {
            if (navigation is not null && navigation == _ownNavigation)
            {
                _ownNavigation = null;
                return false;
            }
        }

        if (Volatile.Read(ref _engineNavigations) > 0)
        {
            return false;
        }

        return url != "" && url != "about:blank" && !url.StartsWith("data:", StringComparison.Ordinal);
    }

    /// <summary>Where a node of this tab lives; stale when no read of this tab listed it. Upstream's <c>home</c>.</summary>
    public NodeHome Home(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        lock (_gate)
        {
            if (id == RootId)
            {
                return RootPageId is null
                    ? throw BidiErrors.Stale("the page has not been read yet")
                    : new NodeHome(this, Context, RootPageId);
            }

            return _homes.TryGetValue(id, out var browsingContext)
                ? new NodeHome(this, browsingContext, id)
                : throw BidiErrors.Stale($"node {id} is not in this tab");
        }
    }

    /// <summary>Runs one node operation on a node of this tab. Upstream's <c>op</c>.</summary>
    public Task<T?> OpAsync<T>(
        NodeHome home,
        string name,
        object?[] args,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(home);
        return PageLib.PageCallAsync<T>(Driver, home.Context, "op", [home.PageId, name, args], cancellationToken);
    }

    /// <summary>
    /// Where a browsing context's viewport sits in the tab's: the sum of the content boxes of the iframes between them, measured now. With
    /// <paramref name="point"/> (in the context's own viewport), <c>Hit</c> says whether a click there reaches every iframe on the way: each
    /// shown and uncovered. Null when a frame on the way is gone. Upstream's <c>offsetOf</c>.
    /// </summary>
    public async Task<FrameOffset?> OffsetOfAsync(
        string browsingContext,
        (double X, double Y)? point = null,
        CancellationToken cancellationToken = default
    )
    {
        double x = 0;
        double y = 0;
        var hit = true;
        for (var at = browsingContext; at != Context; )
        {
            FrameLink? link;
            lock (_gate)
            {
                link = _frames.GetValueOrDefault(at);
            }

            if (link is null)
            {
                return null;
            }

            object?[] args = point is { } p ? [link.Selector, p.X + x, p.Y + y] : [link.Selector];
            var box = await PageLib
                .PageCallAsync<FrameBox>(Driver, link.Parent, "frameBox", args, cancellationToken)
                .ConfigureAwait(false);
            if (box is null)
            {
                return null;
            }

            hit &= box.Hit;
            x += box.X;
            y += box.Y;
            at = link.Parent;
        }

        return new FrameOffset(x, y, hit);
    }

    /// <summary>Forgets every id: the tab's documents were replaced, or the tab closed. Upstream's <c>forget</c>.</summary>
    public void Forget()
    {
        lock (_gate)
        {
            _homes.Clear();
            _frames.Clear();
            _frameContexts.Clear();
            RootPageId = null;
        }
    }

    /// <summary>A frame's browsing context: the context its iframe element is in, and the selector that finds the element there. Upstream's <c>FrameLink</c>.</summary>
    private sealed record FrameLink(string Parent, string Selector);
}

/// <summary>Where a frame's content starts in its parent's viewport, and whether a click at a point reaches it. What <c>frameBox</c> answers.</summary>
internal sealed record FrameBox(double X, double Y, bool Hit);

/// <summary>Where a browsing context's viewport sits in the tab's, and whether a click at a point reaches it through every iframe on the way.</summary>
internal sealed record FrameOffset(double X, double Y, bool Hit);
