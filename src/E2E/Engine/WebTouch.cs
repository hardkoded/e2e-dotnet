// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.Json;
using E2E.Engine.InPage;
using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>
/// Touchscreen emulation through Chromium's CDP touch input (upstream's <c>Touchscreen</c> in <c>web/src/chromium/cdp/input.ts</c> and the touch
/// gestures of <c>web/src/chromium/actions.ts</c>). A finger that is down is lifted with <c>touchEnd</c>, or <c>touchCancel</c> when a gesture
/// fails, so the app never reads the failed gesture as a tap. Each touch names itself with an object identity: a move, lift, or cancel for a
/// touch that is no longer the active one sends nothing.
/// </summary>
internal static class WebTouch
{
    /// <summary>How long a touch gesture keeps its finger down before a lift in its timeout, so a cancel reaches the page (upstream's <c>RELEASE_MARGIN_MS</c>).</summary>
    private const int ReleaseMarginMs = 100;

    /// <summary>How far a finger moves before Chromium starts to scroll the content under it, in window pixels (upstream's <c>TOUCH_SLOP_PX</c>).</summary>
    private const double TouchSlopPx = 15;

    /// <summary>How long a touch drag holds its finger on the source before it moves (upstream's <c>DRAG_HOLD_MS</c>).</summary>
    private static readonly TimeSpan DragHold = TimeSpan.FromMilliseconds(50);

    /// <summary>How many moves an unpaced touch drag makes (upstream's <c>TOUCH_STEPS</c>).</summary>
    private const int TouchSteps = 8;

    /// <summary>The shortest swipe Chromium reads as a pan rather than a tap, in window pixels (upstream's <c>MIN_TOUCH_SWIPE_PX</c>).</summary>
    private const double MinTouchSwipePx = 16;

    /// <summary>How long a finger rests for Chromium to take it to have stopped (upstream's <c>TOUCH_REST_MS</c>).</summary>
    private static readonly TimeSpan TouchRest = TimeSpan.FromMilliseconds(60);

    /// <summary>The most of its box one drag of a touch swipe scrolls (upstream's <c>MAX_DRAG_SHARE</c>).</summary>
    private const double MaxDragShare = 0.65;

    /// <summary>How long a paced touch swipe takes by default (upstream's <c>SWIPE_TO_MS</c>).</summary>
    private static readonly TimeSpan SwipeToDefault = TimeSpan.FromMilliseconds(300);

    /// <summary>A frame is 60 Hz for pacing paced touch drags (upstream's <c>FRAME_MS</c>).</summary>
    internal const double FrameMs = 16;

    /// <summary>How often an actionability wait reads the page (upstream's poll condition interval).</summary>
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(25);

    private static readonly string?[] CoveredAligns = [null, .. NodeOps.RetryAligns];

    private static readonly int[] CoveredWaitsMs = [0, 20, 100, 100, 500];

    private static readonly ConditionalWeakTable<IPage, TouchPageState> States = new();

    private static TouchPageState StateOf(IPage page) =>
        States.GetValue(page, static candidate => new TouchPageState(candidate));

    /// <summary>
    /// Marks a page of a browser attached through <c>connect</c> or a provider: it may run on another machine with another clock, so its touch
    /// events carry no times (upstream's <c>CdpPageOptions.remote</c>).
    /// </summary>
    public static void SetRemote(IPage page, bool remote) => StateOf(page).Remote = remote;

    /// <summary>Records a key the test pressed with <c>keyboard.down</c>, so touch events carry its modifier mask.</summary>
    public static void RecordKeyDown(IPage page, string key)
    {
        if (ModifierNameOf(key) is { } modifier)
        {
            StateOf(page).RecordDown(modifier);
        }
    }

    /// <summary>Records a key the test released with <c>keyboard.up</c>.</summary>
    public static void RecordKeyUp(IPage page, string key)
    {
        if (ModifierNameOf(key) is { } modifier)
        {
            StateOf(page).RecordUp(modifier);
        }
    }

    private static string? ModifierNameOf(string key)
    {
        return key switch
        {
            "Shift" or "ShiftLeft" or "ShiftRight" => "Shift",
            "Control" or "ControlLeft" or "ControlRight" => "Control",
            "Alt" or "AltLeft" or "AltRight" or "Option" => "Alt",
            "Meta" or "MetaLeft" or "MetaRight" or "Command" or "Cmd" => "Meta",
            "ControlOrMeta" => OperatingSystem.IsMacOS() ? "Meta" : "Control",
            _ => null,
        };
    }

    private static int MaskOf(IEnumerable<string> modifiers)
    {
        var bits = 0;
        foreach (var modifier in modifiers)
        {
            bits |= modifier switch
            {
                "Alt" => 1,
                "Control" => 2,
                "Meta" => 4,
                "Shift" => 8,
                _ => 0,
            };
        }

        return bits;
    }

    /// <summary>
    /// Re-applies touch emulation after a screenshot, which Chromium can clear during a capture beyond the viewport (upstream's
    /// <c>restoreTouchEmulation</c>). Every open frame's session is restored on its own; a frame that closed or detached meanwhile is skipped.
    /// </summary>
    public static async Task RestoreTouchEmulationAsync(IPage page, bool touchscreen, bool quiet = false)
    {
        if (!touchscreen || page.IsClosed)
        {
            return;
        }

        var state = StateOf(page);
        foreach (var frame in page.Frames)
        {
            try
            {
                var session = await state.FrameSessionAsync(frame).ConfigureAwait(false);
                await session
                    .SendAsync(
                        "Emulation.setTouchEmulationEnabled",
                        new Dictionary<string, object> { ["enabled"] = true, ["maxTouchPoints"] = 1 }
                    )
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is PlaywrightException or ObjectDisposedException)
            {
                if (!quiet)
                {
                    throw;
                }
            }
        }
    }

    // --- fixed point helpers ---

    private static Point Whole(Point point) =>
        new(Math.Round(point.X, MidpointRounding.AwayFromZero), Math.Round(point.Y, MidpointRounding.AwayFromZero));

    private static Point Whole(double x, double y) => Whole(new Point(x, y));

    /// <summary>Upstream's <c>hundredths</c>: a point truncated to hundredths of a CSS pixel, as Playwright rounds its action points.</summary>
    private static Point Hundredths(Point point) =>
        new(Math.Truncate(point.X * 100) / 100, Math.Truncate(point.Y * 100) / 100);

    private static double Distance(Point a, Point b) =>
        Math.Sqrt(((b.X - a.X) * (b.X - a.X)) + ((b.Y - a.Y) * (b.Y - a.Y)));

    private static bool IsCut(Exception cause) =>
        cause is EngineException { Code: EngineErrorCodes.OperationTimeout } engine
        && engine.Message.Contains("the touch was cancelled before it ended", StringComparison.Ordinal);

    private static EngineException CutError() =>
        new(
            EngineErrorCodes.OperationTimeout,
            "the touch was cancelled before it ended: the step timed out",
            retryable: false
        );

    // A cut at a screen-level gesture reaches the test as an action failure with its own message, as upstream's translateEngineError preserves it.
    private static Exception AsActionFailure(EngineException cut) =>
        new EngineException(EngineErrorCodes.NotActionable, cut.Message, retryable: false, cut);

    internal static EngineException NotActionable(string message) =>
        new(EngineErrorCodes.NotActionable, message, retryable: false);

    // --- keyboard modifiers for touch gestures ---

    private static IReadOnlyList<string> RequestedModifiers(IReadOnlyList<KeyModifier>? modifiers)
    {
        if (modifiers is null || modifiers.Count == 0)
        {
            return [];
        }

        var names = new List<string>(modifiers.Count);
        foreach (var modifier in modifiers)
        {
            names.Add(
                modifier switch
                {
                    KeyModifier.Shift => "Shift",
                    KeyModifier.Control => "Control",
                    KeyModifier.Alt => "Alt",
                    KeyModifier.Meta => "Meta",
                    _ => OperatingSystem.IsMacOS() ? "Meta" : "Control",
                }
            );
        }

        return names;
    }

    private static async Task KeyboardDownAsync(IPage page, string modifier)
    {
        await page.Keyboard.DownAsync(modifier).ConfigureAwait(false);
        StateOf(page).RecordDown(modifier);
    }

    private static async Task KeyboardUpAsync(IPage page, string modifier)
    {
        await page.Keyboard.UpAsync(modifier).ConfigureAwait(false);
        StateOf(page).RecordUp(modifier);
    }

    /// <summary>
    /// Applies <paramref name="modifiers"/> for <paramref name="action"/> and unwinds changes afterward (upstream's <c>Keyboard.withModifiers</c>).
    /// With <paramref name="replace"/>, any held modifiers not in <paramref name="modifiers"/> are temporarily released for the action and
    /// re-pressed afterward, matching Playwright <c>click({ modifiers })</c>.
    /// </summary>
    internal static async Task WithModifiersAsync(
        IPage page,
        IReadOnlyList<KeyModifier>? modifiers,
        bool replace,
        Func<Task> action
    )
    {
        var state = StateOf(page);
        var wanted = RequestedModifiers(modifiers);
        var paused = new List<string>();
        var added = new List<string>();
        var failures = new List<Exception>();
        try
        {
            if (replace)
            {
                foreach (var heldName in state.HeldNamesReversed())
                {
                    if (!wanted.Contains(heldName, StringComparer.Ordinal))
                    {
                        await KeyboardUpAsync(page, heldName).ConfigureAwait(false);
                        paused.Add(heldName);
                    }
                }
            }

            foreach (var name in wanted)
            {
                if (state.HasModifier(name))
                {
                    continue;
                }

                await KeyboardDownAsync(page, name).ConfigureAwait(false);
                added.Add(name);
            }

            await action().ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            failures.Add(cause);
        }
        finally
        {
            for (var index = added.Count - 1; index >= 0; index--)
            {
                try
                {
                    await KeyboardUpAsync(page, added[index]).ConfigureAwait(false);
                }
                catch (Exception failure)
                {
                    failures.Add(failure);
                }
            }

            for (var index = paused.Count - 1; index >= 0; index--)
            {
                try
                {
                    await KeyboardDownAsync(page, paused[index]).ConfigureAwait(false);
                }
                catch (Exception failure)
                {
                    failures.Add(failure);
                }
            }
        }

        if (failures.Count > 0)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failures[0]).Throw();
        }
    }

    // --- touch gestures ---

    private delegate Task Touch(Point at, Func<Func<Point, double?, Task>, Task>? held = null, double? startAt = null);

    private static bool PageClosed(IPage page) => page.IsClosed;

    private static bool IsClosedError(Exception cause)
    {
        if (cause is not (PlaywrightException or System.TimeoutException))
        {
            return false;
        }

        var message = WebErrors.Message(cause);
        return message.Contains("Target page, context or browser has been closed", StringComparison.OrdinalIgnoreCase)
            || message.Contains("Target closed", StringComparison.OrdinalIgnoreCase)
            || message.Contains("Browser has been closed", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Runs one touch gesture with <paramref name="modifiers"/> held from before it finds where to touch until its finger lifts (upstream's
    /// <c>touchGesture</c>). A failure after the finger went down, the call's cancellation, a timeout, or a closed tab cancels the touch so the
    /// app never reads the failed gesture as a tap. The finger lifts once; a cancel is sent before the call fails. Then, unless
    /// <paramref name="waitFrame"/> is false, it waits for the touched frame's next frame.
    /// </summary>
    [SlopwatchSuppress(
        "SW003",
        "A failed lift or cancel is secondary to the gesture error, as upstream catches and ignores"
    )]
    private static async Task TouchGestureAsync(
        IPage page,
        OperationBudget budget,
        IReadOnlyList<KeyModifier>? modifiers,
        bool replaceModifiers,
        Func<Touch, Task> run,
        IFrame? frame,
        bool waitFrame,
        Func<bool> dialogOpen
    )
    {
        var state = StateOf(page);
        var token = budget.CancellationToken;

        async Task TouchOne(Point at, Func<Func<Point, double?, Task>, Task>? held, double? startAt)
        {
            var id = new object();
            var down = false;
            var stopped = false;
            var gate = new Lock();
            Task? lifting = null;

            Task Lift(bool cancel)
            {
                lock (gate)
                {
                    if (lifting is null && down)
                    {
                        // A lift the browser refused can leave the touch active, and the next gesture would start inside it.
                        lifting = cancel ? state.CancelAsync(id, budget) : EndThenCancelAsync(state, id, budget);
                    }

                    return lifting ?? Task.CompletedTask;
                }
            }

            void Stop()
            {
                lock (gate)
                {
                    stopped = true;
                }

                _ = Lift(true).ContinueWith(static done => _ = done.Exception, TaskContinuationOptions.OnlyOnFaulted);
            }

            void Going()
            {
                if (budget.Expired)
                {
                    throw CutError();
                }

                if (Volatile.Read(ref stopped))
                {
                    throw CutError();
                }

                budget.ThrowIfCancellationRequested();
            }

            async Task Move(Point to, double? moveAt)
            {
                Going();
                await SendWithinAsync(() => state.MoveAsync(to.X, to.Y, id, budget, moveAt), budget)
                    .ConfigureAwait(false);
            }

            using var registration = token.Register(Stop);
            // A call with little time left keeps a share of it for the touch, so a tap that takes a moment is not cancelled at once.
            var left = budget.Left;
            var delay = left - TimeSpan.FromMilliseconds(Math.Min(ReleaseMarginMs, left.TotalMilliseconds / 4));
            if (delay > TimeSpan.Zero)
            {
                _ = StopAfterAsync(delay, Stop);
            }

            try
            {
                await SendWithinAsync(
                        () =>
                        {
                            lock (gate)
                            {
                                down = true;
                            }

                            return state.StartAsync(at.X, at.Y, id, budget, startAt);
                        },
                        budget
                    )
                    .ConfigureAwait(false);
                Going();
                if (held is not null)
                {
                    await held(Move).ConfigureAwait(false);
                }

                Going();
                await Lift(false).ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                try
                {
                    await Lift(true).ConfigureAwait(false);
                }
                catch (Exception liftFailure)
                    when (liftFailure is PlaywrightException or EngineException or OperationCanceledException) { }

                if (down && (PageClosed(page) || IsClosedError(cause)))
                {
                    // A touch that closed its own tab or popup succeeded, at whatever point the tab closed.
                    return;
                }

                if (cause is OperationCanceledException && budget.Expired)
                {
                    throw CutError();
                }

                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cause).Throw();
            }
        }

        await WithModifiersAsync(page, modifiers, replaceModifiers, () =>
                run((at, held, startAt) => TouchOne(at, held, startAt))
            )
            .ConfigureAwait(false);

        if (waitFrame && !PageClosed(page))
        {
            await WaitTouchFrameAsync(page, budget, frame, dialogOpen).ConfigureAwait(false);
        }
    }

    [SlopwatchSuppress("SW003", "A timer stop callback runs best-effort after the gesture, and its failure is ignored")]
    private static async Task StopAfterAsync(TimeSpan delay, Action stop)
    {
        try
        {
            await Task.Delay(delay, CancellationToken.None).ConfigureAwait(false);
            stop();
        }
        catch (Exception) { }
    }

    [SlopwatchSuppress("SW003", "A failed touch cancel is superseded by the original lift failure being rethrown")]
    private static async Task EndThenCancelAsync(TouchPageState state, object id, OperationBudget budget)
    {
        try
        {
            await state.EndAsync(id, budget).ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is PlaywrightException or EngineException or OperationCanceledException)
        {
            try
            {
                await state.CancelAsync(id, budget).ConfigureAwait(false);
            }
            catch (Exception) { }

            throw;
        }
    }

    /// <summary>
    /// Sends one touch input bounded by the operation's budget: a stalled renderer ends its wait at the deadline instead of holding the test.
    /// </summary>
    private static async Task SendWithinAsync(Func<Task> send, OperationBudget budget)
    {
        budget.ThrowIfCancellationRequested();
        var call = send();
        try
        {
            await budget.WithinAsync(call).ConfigureAwait(false);
        }
        catch (EngineException) when (budget.Expired)
        {
            throw CutError();
        }
    }

    /// <summary>
    /// Waits for the touched frame (and the main frame when different) to paint a frame after a touch lift, bounded by 100 ms before the call's
    /// end so a dialog or stalled renderer ends the wait without failing the step (upstream's <c>waitTouchFrame</c>).
    /// </summary>
    private static async Task WaitTouchFrameAsync(
        IPage page,
        OperationBudget budget,
        IFrame? frame,
        Func<bool> dialogOpen
    )
    {
        if (PageClosed(page) || dialogOpen())
        {
            return;
        }

        var frames = new List<IFrame> { page.MainFrame };
        if (frame is not null && frame != page.MainFrame && frame.ParentFrame is not null)
        {
            frames.Insert(0, frame);
        }

        var waits = frames
            .Select(candidate =>
                PageWorld
                    .FrameRunAsync(candidate, PageScript.NextRenderedFrame)
                    .ContinueWith(
                        static done =>
                        {
                            _ = done.Exception;
                            return true;
                        },
                        CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default
                    )
            )
            .ToArray();
        var all = Task.WhenAll(waits);
        while (!all.IsCompleted)
        {
            if (PageClosed(page) || dialogOpen() || budget.Left <= TimeSpan.FromMilliseconds(ReleaseMarginMs))
            {
                return;
            }

            await Task.WhenAny(all, Task.Delay(10)).ConfigureAwait(false);
        }
    }

    private static async Task WaitFramesAsync(IEnumerable<IFrame> frames)
    {
        var waits = frames
            .Select(candidate =>
                PageWorld
                    .FrameRunAsync(candidate, PageScript.NextRenderedFrame)
                    .ContinueWith(static done => _ = done.Exception, TaskContinuationOptions.ExecuteSynchronously)
            )
            .ToArray();
        if (waits.Length == 0)
        {
            return;
        }

        var all = Task.WhenAll(waits);
        await Task.WhenAny(all, Task.Delay(200)).ConfigureAwait(false);
    }

    // --- navigation wait after a touch action ---

    /// <summary>
    /// Waits for a navigation the action starts to finish loading, bounded by the action's budget, stopping when a dialog opens or the tab closes
    /// (upstream's <c>CdpPage.afterAction</c>). A navigation the action did not start returns at once after a short flush. True when a new
    /// document loaded meanwhile.
    /// </summary>
    internal static async Task<bool> AfterActionAsync(
        IPage page,
        OperationBudget budget,
        Func<bool> dialogOpen,
        Func<Task> action
    )
    {
        var started = 0;
        var loaded = 0;
        var replaced = 0;
        IRequest? navigation = null;

        void OnRequest(object? sender, IRequest request)
        {
            if (request.IsNavigationRequest && ReferenceEquals(request.Frame, page.MainFrame))
            {
                Volatile.Write(ref navigation, request);
                Volatile.Write(ref started, 1);
                Volatile.Write(ref loaded, 0);
            }
        }

        // A download, a 204 and a cancelled navigation never load.
        void OnFailed(object? sender, IRequest request)
        {
            // Only the latest one: a navigation the page replaced fails while its successor still loads.
            if (ReferenceEquals(request, Volatile.Read(ref navigation)))
            {
                Volatile.Write(ref loaded, 1);
            }
        }

        void OnDownload(object? sender, IDownload download) => Volatile.Write(ref loaded, 1);

        void OnResponse(object? sender, IResponse response)
        {
            if (response.Status is 204 or 205)
            {
                OnFailed(sender, response.Request);
            }
        }

        void OnLoad(object? sender, IPage loadedPage)
        {
            if (Volatile.Read(ref started) == 1)
            {
                Volatile.Write(ref loaded, 1);
                Volatile.Write(ref replaced, 1);
            }
        }

        // Only a navigation request starts a wait: a same-document navigation (a hash link, pushState) makes none and fires no load, and
        // upstream's wait ends on its Page.navigatedWithinDocument.
        page.Request += OnRequest;
        page.RequestFailed += OnFailed;
        page.Response += OnResponse;
        page.Download += OnDownload;
        page.Load += OnLoad;
        try
        {
            await action().ConfigureAwait(false);

            // Flush pending browser-side events so a navigation the input started is observed before returning.
            for (var waited = 0; waited < 50 && Volatile.Read(ref started) == 0; waited += 5)
            {
                if (PageClosed(page) || dialogOpen())
                {
                    return Volatile.Read(ref replaced) == 1;
                }

                await Task.Delay(5).ConfigureAwait(false);
            }

            if (Volatile.Read(ref started) == 0 || Volatile.Read(ref loaded) == 1)
            {
                return Volatile.Read(ref replaced) == 1;
            }

            while (Volatile.Read(ref loaded) == 0)
            {
                // The poll window keeps a lead, so a load that never ends does not time the action out (upstream's waits budget).
                if (PageClosed(page) || dialogOpen() || budget.PollWindowLeft <= TimeSpan.Zero)
                {
                    return Volatile.Read(ref replaced) == 1;
                }

                await budget.DelayAsync(TimeSpan.FromMilliseconds(10)).ConfigureAwait(false);
            }

            return Volatile.Read(ref replaced) == 1;
        }
        finally
        {
            page.Request -= OnRequest;
            page.RequestFailed -= OnFailed;
            page.Response -= OnResponse;
            page.Download -= OnDownload;
            page.Load -= OnLoad;
        }
    }

    // --- element actionability ---

    internal sealed class TouchPointDto
    {
        public double X { get; set; }
        public double Y { get; set; }
    }

    internal sealed class TouchRectDto
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
    }

    private sealed class TouchProbeDto
    {
        public bool Ok { get; set; }
        public string? Reason { get; set; }
        public bool? Final { get; set; }
        public bool? Covered { get; set; }
        public bool? Outside { get; set; }
        public TouchViewDto? Turned { get; set; }
        public bool? Detached { get; set; }
        public TouchPointDto? Point { get; set; }
        public bool? Guarded { get; set; }
        public TouchRectDto? Box { get; set; }
    }

    private sealed class TouchViewDto
    {
        public double Width { get; set; }
        public double Height { get; set; }
    }

    private sealed class SwipeAreaDto
    {
        public bool Ok { get; set; }
        public string? Reason { get; set; }
        public bool? Final { get; set; }
        public bool? Detached { get; set; }
        public TouchRectDto? Box { get; set; }
        public TouchRectDto? Shown { get; set; }
    }

    private sealed class FrameBoxDto
    {
        public double Left { get; set; }
        public double Top { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
    }

    private sealed class FramePointDto
    {
        public double X { get; set; }
        public double Y { get; set; }
        public bool Hit { get; set; }
        public FrameBoxDto? Box { get; set; }
        public bool Animated { get; set; }
        public bool Scaled { get; set; }
    }

    private sealed record PlacedPoint(
        Point Point,
        bool Hit,
        IReadOnlyList<FrameBoxDto> Boxes,
        bool Animated,
        IReadOnlyList<IFrame> Ancestors,
        bool Scaled = false
    );

    /// <summary>Where to press. <c>Guarded</c>: upstream's <c>guardPress</c> already runs on the element. <c>Framed</c>: it is in a child frame. <c>OwnBox</c>: the element's own box, what a swipe measures its wheel by.</summary>
    internal sealed record ActionableTarget(
        Point Point,
        Point Local,
        bool Guarded = false,
        bool Framed = false,
        TouchRectDto? OwnBox = null
    );

    /// <summary>The page point Playwright's click should aim at for an element in a child frame, and whether the frame's drawn scale makes Playwright's own hit test unreliable (<c>Force</c>).</summary>
    internal sealed record SubframeClickPoint(Point Point, bool Scaled);

    private static async Task<IFrame> ElementFrameAsync(IElementHandle element)
    {
        try
        {
            return await PageWorld.OwnerFrameAsync(element).ConfigureAwait(false)
                ?? throw new EngineException(EngineErrorCodes.NodeStale, "the element left the page", retryable: true);
        }
        catch (PlaywrightException ex) when (WebErrors.IsDetached(ex) || WebErrors.IsNavigationRace(ex))
        {
            throw new EngineException(EngineErrorCodes.NodeStale, "the element left the page", retryable: true, ex);
        }
    }

    /// <summary>Where a point of <paramref name="element"/>'s frame lands on the page and whether it is hit there, or null when the frame went away (upstream's <c>page.frameOffset</c>).</summary>
    internal static async Task<(Point Point, bool Hit)?> FrameOffsetAsync(
        IPage page,
        IElementHandle element,
        Point local,
        OperationBudget budget
    )
    {
        var frame = await ElementFrameAsync(element).ConfigureAwait(false);
        var placed = await ToPageAsync(page, frame, local, null, budget, DocumentScripts.ClosedShadowRootsKey)
            .ConfigureAwait(false);
        return placed is null ? null : (placed.Point, placed.Hit);
    }

    private static async Task<PlacedPoint?> ToPageAsync(
        IPage page,
        IFrame frame,
        Point local,
        string? align,
        OperationBudget budget,
        string closedRootsKey
    )
    {
        if (frame.ParentFrame is null)
        {
            return new PlacedPoint(local, true, [], false, [], false);
        }

        var at = local;
        var hit = true;
        var animated = false;
        var scaled = false;
        var boxes = new List<FrameBoxDto>();
        var ancestors = new List<IFrame>();
        var current = frame;
        while (current.ParentFrame is { } parent)
        {
            ancestors.Add(parent);
            IElementHandle? owner = null;
            try
            {
                owner = await PageWorld.FrameElementAsync(current).ConfigureAwait(false);
                if (owner is null)
                {
                    return null;
                }

                var placed = await budget
                    .WithinAsync(
                        PageWorld.ElementEvaluateAsync<FramePointDto>(
                            owner,
                            PageScript.FramePoint,
                            new Dictionary<string, object?>
                            {
                                ["x"] = at.X,
                                ["y"] = at.Y,
                                ["hitTest"] = true,
                                ["align"] = align,
                                ["closedRootsKey"] = closedRootsKey,
                            }
                        )
                    )
                    .ConfigureAwait(false);
                if (placed is null)
                {
                    return null;
                }

                hit &= placed.Hit;
                animated |= placed.Animated;
                scaled |= placed.Scaled;
                if (placed.Box is not null)
                {
                    boxes.Add(placed.Box);
                }

                at = new Point(placed.X, placed.Y);
            }
            catch (PlaywrightException ex) when (WebErrors.IsDetached(ex) || WebErrors.IsNavigationRace(ex))
            {
                return null;
            }
            finally
            {
                if (owner is not null)
                {
                    WebSupport.DisposeQuietly(owner);
                }
            }

            current = parent;
        }

        return current.ParentFrame is null ? new PlacedPoint(at, hit, boxes, animated, ancestors, scaled) : null;
    }

    private static bool FrameMoved(PlacedPoint before, PlacedPoint after)
    {
        if (Math.Abs(before.Point.X - after.Point.X) > 0.0001 || Math.Abs(before.Point.Y - after.Point.Y) > 0.0001)
        {
            return true;
        }

        if (before.Boxes.Count != after.Boxes.Count)
        {
            return true;
        }

        for (var index = 0; index < before.Boxes.Count; index++)
        {
            var a = before.Boxes[index];
            var b = after.Boxes[index];
            if (a.Left != b.Left || a.Top != b.Top || a.Width != b.Width || a.Height != b.Height)
            {
                return true;
            }
        }

        return false;
    }

    private static async Task<TouchProbeDto?> EvaluateProbeAsync(
        OperationBudget budget,
        IElementHandle element,
        Dictionary<string, object?> args
    )
    {
        try
        {
            return await budget
                .WithinAsync(PageWorld.ElementEvaluateAsync<TouchProbeDto>(element, PageScript.TouchProbe, args))
                .ConfigureAwait(false);
        }
        catch (PlaywrightException ex) when (WebErrors.IsDetached(ex) || WebErrors.IsNavigationRace(ex))
        {
            throw new EngineException(EngineErrorCodes.NodeStale, "the element left the page", retryable: true, ex);
        }
    }

    private static Task<TouchProbeDto?> AimWithinAsync(
        OperationBudget budget,
        IElementHandle element,
        string closedRootsKey,
        double left,
        double top,
        double right,
        double bottom,
        bool pageOnly
    ) =>
        EvaluateProbeAsync(
            budget,
            element,
            new Dictionary<string, object?>
            {
                ["op"] = "aimWithin",
                ["left"] = left,
                ["top"] = top,
                ["right"] = right,
                ["bottom"] = bottom,
                ["pageOnly"] = pageOnly,
                ["closedRootsKey"] = closedRootsKey,
            }
        );

    /// <summary>
    /// Upstream's <c>aimFrameInPage</c> (<c>chromium/actionability.ts</c>, e2e-inc/e2e#4099): the centre of the element's part the page
    /// viewport shows, when the frame is not scaled, the frame's own viewport hits the element there, and the point hits through every
    /// frame on the way. Null when the in-frame point should be kept instead.
    /// </summary>
    private static async Task<TouchProbeDto?> AimFrameInPageAsync(
        IPage page,
        IElementHandle element,
        IFrame frame,
        TouchProbeDto probed,
        OperationBudget budget,
        string closedRootsKey
    )
    {
        if (frame.ParentFrame is null || probed.Turned is not null || (!probed.Ok && probed.Covered != true))
        {
            return null;
        }

        var offset = await ToPageAsync(page, frame, new Point(0, 0), null, budget, closedRootsKey)
            .ConfigureAwait(false);
        if (offset is null || offset.Scaled)
        {
            return null;
        }

        var viewport = await WebSupport.CurrentViewportAsync(page, budget).ConfigureAwait(false);
        var aimed = await AimWithinAsync(
                budget,
                element,
                closedRootsKey,
                -offset.Point.X,
                -offset.Point.Y,
                viewport.Width - offset.Point.X,
                viewport.Height - offset.Point.Y,
                pageOnly: true
            )
            .ConfigureAwait(false);
        if (aimed is null || !aimed.Ok)
        {
            return null;
        }

        var point = new Point(aimed.Point?.X ?? 0, aimed.Point?.Y ?? 0);
        var shown = await ToPageAsync(page, frame, point, null, budget, closedRootsKey).ConfigureAwait(false);
        return shown is not null && shown.Hit ? aimed : null;
    }

    /// <summary>
    /// Upstream's <c>aimInPageView</c> (<c>chromium/actionability.ts</c>, e2e-inc/e2e#3924): when the in-frame point is covered in the page,
    /// aims at the part of the element the page viewport and the frame's own viewport both show. Null when it stays the same point or still
    /// misses through a frame.
    /// </summary>
    private static async Task<(Point Local, PlacedPoint Placed)?> AimInPageViewAsync(
        IPage page,
        IElementHandle element,
        IFrame frame,
        Point local,
        PlacedPoint first,
        OperationBudget budget,
        string closedRootsKey
    )
    {
        var viewport = await WebSupport.CurrentViewportAsync(page, budget).ConfigureAwait(false);
        var offsetX = first.Point.X - local.X;
        var offsetY = first.Point.Y - local.Y;
        var aimed = await AimWithinAsync(
                budget,
                element,
                closedRootsKey,
                -offsetX,
                -offsetY,
                viewport.Width - offsetX,
                viewport.Height - offsetY,
                pageOnly: false
            )
            .ConfigureAwait(false);
        if (aimed is null || !aimed.Ok)
        {
            return null;
        }

        var point = new Point(aimed.Point?.X ?? 0, aimed.Point?.Y ?? 0);
        if (point.X == local.X && point.Y == local.Y)
        {
            return null;
        }

        var shown = await ToPageAsync(page, frame, point, null, budget, closedRootsKey).ConfigureAwait(false);
        return shown is not null && shown.Hit ? (point, shown) : null;
    }

    /// <summary>
    /// Upstream's <c>aimAtQuads</c> (<c>web/src/chromium/actionability.ts</c>, e2e-inc/e2e#4031): the middle of the first content quad of the
    /// element whose clipped area is still a pixel, to hundredths, when that point hits the element through its frame's hit test. Returns the
    /// point, or the hit test's reason when the point is covered, or neither when no quad remains in view. .NET-only: where the engine
    /// has no DevTools session for the element's quads, they come from <see cref="PageScript.ContentQuads"/>, as Playwright exposes none.
    /// </summary>
    private static async Task<(Point? Point, string? Reason, TouchRectDto? Box)> AimAtQuadsAsync(
        IElementHandle element,
        TouchViewDto view,
        OperationBudget budget,
        string closedRootsKey
    )
    {
        JsonElement? quads;
        try
        {
            quads = await budget.WithinAsync(PageWorld.ContentQuadsAsync(element)).ConfigureAwait(false)
                ?? await budget
                    .WithinAsync(PageWorld.ElementEvaluateAsync<JsonElement?>(element, PageScript.ContentQuads))
                    .ConfigureAwait(false);
        }
        catch (PlaywrightException ex) when (WebErrors.IsDetached(ex) || WebErrors.IsNavigationRace(ex))
        {
            throw new EngineException(EngineErrorCodes.NodeStale, "the element left the page", retryable: true, ex);
        }

        if (quads is not { ValueKind: JsonValueKind.Array } list)
        {
            return (null, null, null);
        }

        foreach (var quad in list.EnumerateArray())
        {
            var values = quad.EnumerateArray().Select(static value => value.GetDouble()).ToList();
            var shown = ClipToView(values, view.Width, view.Height);
            if (PolygonArea(shown) <= 0.99)
            {
                continue;
            }

            var point = Hundredths(new Point(shown.Average(static at => at.X), shown.Average(static at => at.Y)));
            var hit = await EvaluateProbeAsync(
                    budget,
                    element,
                    new Dictionary<string, object?>
                    {
                        ["op"] = "hitTest",
                        ["x"] = point.X,
                        ["y"] = point.Y,
                        ["closedRootsKey"] = closedRootsKey,
                    }
                )
                .ConfigureAwait(false);
            if (hit is null || hit.Ok != true)
            {
                return (null, hit?.Reason ?? "it is not hit there", null);
            }

            var box = await OpAsync<TouchRectDto>(element, "box", [], budget).ConfigureAwait(false);
            return (point, null, box);
        }

        return (null, null, null);
    }

    /// <summary>The part of a flat content quad that stays inside the frame's viewport, as upstream's <c>clipToView</c> (Sutherland–Hodgman).</summary>
    private static List<Point> ClipToView(IReadOnlyList<double> quad, double width, double height)
    {
        var polygon = new List<Point>(quad.Count / 2);
        for (var index = 0; index + 1 < quad.Count; index += 2)
        {
            polygon.Add(new Point(quad[index], quad[index + 1]));
        }

        (bool AlongX, double Edge, int Inward)[] edges =
        [
            (true, 0, 1),
            (true, width, -1),
            (false, 0, 1),
            (false, height, -1),
        ];
        foreach (var (alongX, edge, inward) in edges)
        {
            var input = polygon;
            polygon = new List<Point>();
            for (var index = 0; index < input.Count; index++)
            {
                var a = input[index];
                var b = input[(index + 1) % input.Count];
                var aValue = alongX ? a.X : a.Y;
                var bValue = alongX ? b.X : b.Y;
                var aInside = inward * (aValue - edge) >= 0;
                var bInside = inward * (bValue - edge) >= 0;
                if (aInside != bInside)
                {
                    var t = (edge - aValue) / (bValue - aValue);
                    polygon.Add(
                        alongX ? new Point(edge, a.Y + t * (b.Y - a.Y)) : new Point(a.X + t * (b.X - a.X), edge)
                    );
                }

                if (bInside)
                {
                    polygon.Add(b);
                }
            }
        }

        return polygon;
    }

    /// <summary>The area of a polygon, in square CSS pixels, as upstream's <c>polygonArea</c>.</summary>
    private static double PolygonArea(IReadOnlyList<Point> polygon)
    {
        var twice = 0.0;
        for (var index = 0; index < polygon.Count; index++)
        {
            var a = polygon[index];
            var b = polygon[(index + 1) % polygon.Count];
            twice += (a.X * b.Y) - (b.X * a.Y);
        }

        return Math.Abs(twice) / 2;
    }

    /// <summary>
    /// The page point the port's Playwright click should aim at for an element inside a child frame, following upstream's <c>actionableTarget</c>
    /// aim (e2e-inc/e2e#4099): the centre of the element's part the page viewport shows when that is a clean hit through every frame and the
    /// frame is not scaled, else the in-frame point, aiming at the part the page viewport and the frame show when the frame clips it. A turned
    /// element aims at the middle of its drawn shape (e2e-inc/e2e#4031). Null when the element is not actionable now, the frame cannot be read,
    /// or the element needs no in-frame aim, so the caller keeps Playwright's own click and its retries. .NET-only: on the Playwright path this
    /// supplies the click <c>Position</c> Playwright itself computes wrongly.
    /// </summary>
    internal static async Task<SubframeClickPoint?> TrySubframeClickPointAsync(
        IPage page,
        IElementHandle element,
        OperationBudget budget
    )
    {
        const string closedRootsKey = DocumentScripts.ClosedShadowRootsKey;
        var left = budget.PollWindowLeft;
        if (left <= TimeSpan.Zero)
        {
            return null;
        }

        var attempt = budget.WithTimeout(
            TimeSpan.FromMilliseconds(Math.Min(4000, Math.Max(25, left.TotalMilliseconds / 3)))
        );
        try
        {
            var frame = await ElementFrameAsync(element).ConfigureAwait(false);
            if (frame.ParentFrame is null)
            {
                return null;
            }

            // A frame sandboxed without scripts never runs the in-page timer a probe waits on; Playwright's own click still works there (#4127).
            if (
                await attempt
                    .WithinAsync(
                        PageWorld.ElementEvaluateAsync<bool>(element, "() => matchMedia('(scripting: none)').matches")
                    )
                    .ConfigureAwait(false)
            )
            {
                return null;
            }

            await attempt.WithinAsync(PageWorld.ScrollIntoViewIfNeededAsync(element, attempt)).ConfigureAwait(false);
            var probed = await EvaluateProbeAsync(
                    attempt,
                    element,
                    new Dictionary<string, object?>
                    {
                        ["op"] = "probe",
                        ["enabled"] = true,
                        ["scroll"] = false,
                        ["align"] = null,
                        ["closedRootsKey"] = closedRootsKey,
                    }
                )
                .ConfigureAwait(false);
            if (probed is null || probed.Detached == true || (!probed.Ok && probed.Covered != true))
            {
                return null;
            }

            var aimed = await AimFrameInPageAsync(page, element, frame, probed, attempt, closedRootsKey)
                .ConfigureAwait(false);
            Point? local = aimed?.Point is { } aimedPoint ? new Point(aimedPoint.X, aimedPoint.Y) : null;
            if (local is null)
            {
                if (probed.Ok)
                {
                    local = new Point(probed.Point?.X ?? 0, probed.Point?.Y ?? 0);
                    if (probed.Turned is { } view)
                    {
                        var (quadPoint, quadReason, _) = await AimAtQuadsAsync(element, view, attempt, closedRootsKey)
                            .ConfigureAwait(false);
                        if (quadReason is not null)
                        {
                            return null;
                        }

                        if (quadPoint is { } point)
                        {
                            local = point;
                        }
                    }
                }
                else if (probed.Turned is { } view)
                {
                    var (quadPoint, _, _) = await AimAtQuadsAsync(element, view, attempt, closedRootsKey)
                        .ConfigureAwait(false);
                    if (quadPoint is not { } point)
                    {
                        return null;
                    }

                    local = point;
                }
            }

            if (local is not { } chosen)
            {
                return null;
            }

            var first = await ToPageAsync(page, frame, chosen, null, attempt, closedRootsKey).ConfigureAwait(false);
            if (first is null)
            {
                return null;
            }

            if (!first.Hit)
            {
                var shown = await AimInPageViewAsync(page, element, frame, chosen, first, attempt, closedRootsKey)
                    .ConfigureAwait(false);
                if (shown is not null)
                {
                    chosen = shown.Value.Local;
                    first = shown.Value.Placed;
                }
            }

            return first.Hit ? new SubframeClickPoint(first.Point, first.Scaled) : null;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is EngineException || WebErrors.IsPlaywright(ex))
        {
            return null;
        }
    }

    /// <summary>Waits before the <paramref name="retry"/>th look at a covered element, within the operation's time (upstream's <c>COVERED_WAITS_MS</c>).</summary>
    internal static async Task CoveredPauseAsync(int retry, OperationBudget budget)
    {
        var wait = TimeSpan.FromMilliseconds(CoveredWaitsMs[Math.Min(retry, CoveredWaitsMs.Length) - 1]);
        var rest = budget.PollWindowLeft;
        if (wait > rest)
        {
            wait = rest;
        }

        if (wait > TimeSpan.Zero)
        {
            await budget.DelayAsync(wait).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Whether the element is <c>display: contents</c>: it has no box of its own, and Playwright neither scrolls its content into view nor
    /// sees content drawn in its shadow root. .NET-only: upstream's node ops read such an element's content for every action.
    /// </summary>
    internal static Task<bool> IsDisplayContentsAsync(IElementHandle element, OperationBudget budget) =>
        budget.WithinAsync(
            PageWorld.ElementEvaluateAsync<bool>(
                element,
                "(element) => element.ownerDocument.defaultView?.getComputedStyle(element).display === 'contents'"
            )
        );

    /// <summary>Whether the element draws something (upstream's <c>visible</c>, of its <c>checkVisible</c>).</summary>
    internal static async Task<bool> CheckVisibleAsync(IElementHandle element, OperationBudget budget)
    {
        var probed = await EvaluateProbeAsync(
                budget,
                element,
                new Dictionary<string, object?>
                {
                    ["op"] = "visible",
                    ["closedRootsKey"] = DocumentScripts.ClosedShadowRootsKey,
                }
            )
            .ConfigureAwait(false);
        return probed?.Ok == true;
    }

    internal static async Task<ActionableTarget> ActionableTargetAsync(
        IPage page,
        IElementHandle element,
        OperationBudget budget,
        bool enabled,
        bool scroll,
        Func<bool> dialogOpen,
        bool followFrame = false,
        bool guard = false,
        Position? position = null,
        ScrollDirection? swipe = null
    )
    {
        const string closedRootsKey = DocumentScripts.ClosedShadowRootsKey;
        var isSwipe = swipe is not null;
        var reason = "it never became actionable";
        var covered = false;
        var retries = 0;
        var frameRetries = 0;
        var frameScrolled = false;
        var frame = await ElementFrameAsync(element).ConfigureAwait(false);
        var scrollsFrameFirst = scroll && !isSwipe && frame.ParentFrame is not null;
        ActionableTarget? found = null;

        var deadline = budget.PollWindowLeft;
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        // Upstream's sampledPoll: the deadline that cuts the whole action off says what this wait last saw.
        budget.Waiting = () =>
            reason == "it never became actionable"
                ? null
                : NotActionable($"the element cannot take the action: {reason}");
        try
        {
            while (true)
            {
                budget.ThrowIfCancellationRequested();
                string? align = null;
                if (covered && scroll)
                {
                    await CoveredPauseAsync(++retries, budget).ConfigureAwait(false);
                    if (budget.PollWindowLeft <= TimeSpan.Zero)
                    {
                        throw NotActionable($"the element cannot take the action: {reason}");
                    }

                    align = CoveredAligns[retries % CoveredAligns.Length];
                }

                covered = false;
                if (scrollsFrameFirst && align is null && frameRetries == 0)
                {
                    try
                    {
                        await budget
                            .WithinAsync(PageWorld.ScrollIntoViewIfNeededAsync(element, budget))
                            .ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex) when (WebErrors.IsPlaywright(ex) || ex is EngineException)
                    {
                        // Upstream's scrollIntoFrameView swallows its errors; a deadline that cut it leaves the probe's reason.
                        if (budget.PollWindowLeft <= TimeSpan.Zero)
                        {
                            throw NotActionable($"the element cannot take the action: {reason}");
                        }
                    }
                }

                TouchProbeDto? probed;
                try
                {
                    if (isSwipe)
                    {
                        // Upstream's swipeBox: enabled, scrolled into view, aimed, and wheel-aimed when a container inside the element covers it.
                        probed = await EvaluateProbeAsync(
                                budget,
                                element,
                                new Dictionary<string, object?>
                                {
                                    ["op"] = "swipeBox",
                                    ["vertical"] = swipe is ScrollDirection.Up or ScrollDirection.Down,
                                    ["align"] = align,
                                    ["closedRootsKey"] = closedRootsKey,
                                }
                            )
                            .ConfigureAwait(false);
                    }
                    else
                    {
                        var still = await EvaluateProbeAsync(
                                budget,
                                element,
                                new Dictionary<string, object?>
                                {
                                    ["op"] = "stableBox",
                                    ["closedRootsKey"] = closedRootsKey,
                                }
                            )
                            .ConfigureAwait(false);
                        probed = still is { Ok: false }
                            ? still
                            : await EvaluateProbeAsync(
                                    budget,
                                    element,
                                    new Dictionary<string, object?>
                                    {
                                        ["op"] = "probe",
                                        ["enabled"] = enabled,
                                        ["scroll"] = scroll,
                                        ["align"] = align,
                                        ["guard"] = guard && frame.ParentFrame is null,
                                        ["at"] = position is null ? null : new { x = position.X, y = position.Y },
                                        ["closedRootsKey"] = closedRootsKey,
                                    }
                                )
                                .ConfigureAwait(false);
                    }
                }
                catch (Exception ex)
                    when (ex is PlaywrightException or EngineException
                        && (PageClosed(page) || WebErrors.IsTargetClosed(ex))
                    )
                {
                    // Upstream's poll keeps the last reason when the tab closes under it: nothing was pressed.
                    throw NotActionable($"the element cannot take the action: {reason}");
                }

                if (probed is null || probed.Detached == true)
                {
                    throw new EngineException(EngineErrorCodes.NodeStale, "the element left the page", retryable: true);
                }

                if (!probed.Ok && probed.Final == true)
                {
                    throw NotActionable($"the element cannot take the action: {probed.Reason}");
                }

                // A caller's own point is pressed as given, and upstream's aimFrameInPage runs only for the boolean form: nothing below aims
                // elsewhere on the element.
                var aimed =
                    frame.ParentFrame is null || position is not null || isSwipe
                        ? null
                        : await AimFrameInPageAsync(page, element, frame, probed, budget, closedRootsKey)
                            .ConfigureAwait(false);
                TouchProbeDto? chosen = aimed;
                if (chosen is null && probed.Ok)
                {
                    chosen = probed;
                    if (position is null && probed.Turned is { } view)
                    {
                        var (quadPoint, quadReason, quadBox) = await AimAtQuadsAsync(
                                element,
                                view,
                                budget,
                                closedRootsKey
                            )
                            .ConfigureAwait(false);
                        if (quadReason is not null)
                        {
                            covered = true;
                            reason = quadReason;
                            chosen = null;
                        }
                        else if (quadPoint is { } point)
                        {
                            chosen = new TouchProbeDto
                            {
                                Ok = true,
                                Point = new TouchPointDto { X = point.X, Y = point.Y },
                                Box = quadBox,
                            };
                        }
                    }
                }
                else if (chosen is null)
                {
                    covered = probed.Covered == true || probed.Outside == true;
                    reason = probed.Reason ?? reason;
                    if (position is null && probed.Turned is { } view)
                    {
                        var (quadPoint, _, quadBox) = await AimAtQuadsAsync(element, view, budget, closedRootsKey)
                            .ConfigureAwait(false);
                        if (quadPoint is { } point)
                        {
                            covered = false;
                            chosen = new TouchProbeDto
                            {
                                Ok = true,
                                Point = new TouchPointDto { X = point.X, Y = point.Y },
                                Box = quadBox,
                            };
                        }
                    }
                }

                if (chosen is not null)
                {
                    var local = new Point(chosen.Point?.X ?? 0, chosen.Point?.Y ?? 0);
                    if (frame.ParentFrame is null)
                    {
                        found = new ActionableTarget(
                            Hundredths(local),
                            local,
                            chosen.Guarded == true,
                            OwnBox: chosen.Box
                        );
                    }
                    else
                    {
                        var first = await ToPageAsync(page, frame, local, null, budget, closedRootsKey)
                            .ConfigureAwait(false)
                            ?? throw new EngineException(
                                EngineErrorCodes.NodeStale,
                                "the frame the element is in went away",
                                retryable: true
                            );
                        if (position is null && !first.Hit && (frameRetries > 0 || !scroll))
                        {
                            var shown = await AimInPageViewAsync(
                                    page,
                                    element,
                                    frame,
                                    local,
                                    first,
                                    budget,
                                    closedRootsKey
                                )
                                .ConfigureAwait(false);
                            if (shown is not null)
                            {
                                local = shown.Value.Local;
                                first = shown.Value.Placed;
                            }
                        }

                        if (!first.Hit)
                        {
                            if (!scroll)
                            {
                                reason = "the frame it is in is hidden, or something covers the frame there";
                            }
                            else
                            {
                                var frameAlign =
                                    frameRetries == 0
                                        ? "center"
                                        : NodeOps.RetryAligns[(frameRetries - 1) % NodeOps.RetryAligns.Length];
                                frameRetries++;
                                await ToPageAsync(page, frame, local, frameAlign, budget, closedRootsKey)
                                    .ConfigureAwait(false);
                                frameScrolled = true;
                                covered = true;
                                reason = "the frame it is in is hidden, or something covers the frame there";
                            }
                        }
                        else if (isSwipe || followFrame)
                        {
                            // A swipe takes the first placed point, and the press follows a frame that moves, as upstream's clickNode reads
                            // it again just before pressing.
                            found = new ActionableTarget(
                                Hundredths(first.Point),
                                local,
                                Framed: true,
                                OwnBox: chosen.Box
                            );
                        }
                        else
                        {
                            var framesToTick = new List<IFrame>(first.Ancestors) { frame };
                            await WaitFramesAsync(framesToTick).ConfigureAwait(false);
                            var second = await ToPageAsync(page, frame, local, null, budget, closedRootsKey)
                                .ConfigureAwait(false)
                                ?? throw new EngineException(
                                    EngineErrorCodes.NodeStale,
                                    "the frame the element is in went away",
                                    retryable: true
                                );
                            if (!second.Hit)
                            {
                                if (!scroll)
                                {
                                    reason = "the frame it is in is hidden, or something covers the frame there";
                                }
                                else
                                {
                                    var frameAlign =
                                        frameRetries == 0
                                            ? "center"
                                            : NodeOps.RetryAligns[(frameRetries - 1) % NodeOps.RetryAligns.Length];
                                    frameRetries++;
                                    await ToPageAsync(page, frame, local, frameAlign, budget, closedRootsKey)
                                        .ConfigureAwait(false);
                                    frameScrolled = true;
                                    covered = true;
                                    reason = "the frame it is in is hidden, or something covers the frame there";
                                }
                            }
                            else if (FrameMoved(first, second))
                            {
                                reason = "the frame it is in is still moving";
                            }
                            else
                            {
                                var justScrolled = frameScrolled;
                                frameScrolled = false;
                                var settled = second;
                                if (justScrolled || first.Animated || second.Animated)
                                {
                                    await WaitFramesAsync(framesToTick).ConfigureAwait(false);
                                    var third = await ToPageAsync(page, frame, local, null, budget, closedRootsKey)
                                        .ConfigureAwait(false)
                                        ?? throw new EngineException(
                                            EngineErrorCodes.NodeStale,
                                            "the frame the element is in went away",
                                            retryable: true
                                        );
                                    if (!third.Hit)
                                    {
                                        reason = "the frame it is in is hidden, or something covers the frame there";
                                    }
                                    else if (FrameMoved(second, third))
                                    {
                                        reason = "the frame it is in is still moving";
                                    }
                                    else
                                    {
                                        settled = third;
                                        found = new ActionableTarget(Hundredths(settled.Point), local, Framed: true);
                                    }
                                }
                                else
                                {
                                    found = new ActionableTarget(Hundredths(settled.Point), local, Framed: true);
                                }
                            }
                        }
                    }
                }

                if (found is not null)
                {
                    return found;
                }

                var elapsed = stopwatch.Elapsed;
                if (elapsed >= deadline || budget.Expired || PageClosed(page) || dialogOpen())
                {
                    throw NotActionable($"the element cannot take the action: {reason}");
                }

                var pause = PollInterval;
                var left = deadline - elapsed;
                if (left < pause)
                {
                    pause = left;
                }

                await Task.Delay(pause, budget.CancellationToken).ConfigureAwait(false);
            }
        }
        catch (EngineException ex)
            when (ex.Code == EngineErrorCodes.OperationTimeout && reason != "it never became actionable")
        {
            // Upstream's beforeDeadline: a look the deadline cuts short answers with the last reason.
            throw NotActionable($"the element cannot take the action: {reason}");
        }
        finally
        {
            budget.Waiting = null;
        }
    }

    // --- hover ---

    /// <summary>
    /// Moves the pointer onto a node where its actionability check finds it, and looks again while the pointer does not reach it (upstream's
    /// <c>hover</c> and <c>hoverOnce</c>). The port hovers only a <c>display: contents</c> element this way, which has no box of its own, so
    /// upstream's box comparisons do not apply.
    /// </summary>
    public static async Task HoverNodeAsync(
        IPage page,
        IElementHandle element,
        OperationBudget budget,
        Func<bool> dialogOpen,
        Func<Point, Task> moveOnto
    )
    {
        while (true)
        {
            var target = await ActionableTargetAsync(
                    page,
                    element,
                    budget,
                    enabled: false,
                    scroll: true,
                    dialogOpen,
                    followFrame: true
                )
                .ConfigureAwait(false);
            budget.ThrowIfExpired();
            var watched = await OpAsync<TouchProbeDto>(element, "watchPointer", [], budget).ConfigureAwait(false);
            if (watched.Detached == true)
            {
                throw new EngineException(
                    EngineErrorCodes.NodeStale,
                    "the element left the document before the pointer moved",
                    retryable: true
                );
            }

            TouchProbeDto? reached = null;
            try
            {
                if (target.Framed)
                {
                    await moveOnto(target.Point).ConfigureAwait(false);
                }

                await budget
                    .WithinAsync(page.Mouse.MoveAsync((float)target.Point.X, (float)target.Point.Y))
                    .ConfigureAwait(false);
                reached = await OpAsync<TouchProbeDto>(element, "pointerReached", [], budget).ConfigureAwait(false);
            }
            finally
            {
                // A move that failed leaves no listener behind. Not awaited: a stuck page answers no call.
                if (reached is null)
                {
                    _ = OpAsync<TouchProbeDto>(element, "pointerReached", [], budget)
                        .ContinueWith(
                            static stopped => _ = stopped.Exception,
                            CancellationToken.None,
                            TaskContinuationOptions.ExecuteSynchronously,
                            TaskScheduler.Default
                        );
                }
            }

            if (reached.Detached == true)
            {
                if (reached.Ok)
                {
                    return;
                }

                throw new EngineException(
                    EngineErrorCodes.NodeStale,
                    "the element left the document before the pointer reached it",
                    retryable: true
                );
            }

            if (
                await MissedUnderPointerAsync(page, element, target, budget, enabled: false, followFrame: true)
                    .ConfigureAwait(false)
                is not { } missed
            )
            {
                return;
            }

            if (budget.PollWindowLeft <= TimeSpan.Zero)
            {
                throw NotActionable($"the element cannot take the action: {missed}");
            }
        }
    }

    /// <summary>
    /// Moves the pointer to where a press is about to go and refuses one the element would no longer take (upstream's <c>moveOverNode</c>).
    /// </summary>
    public static async Task MoveOverNodeAsync(
        IPage page,
        IElementHandle element,
        ActionableTarget target,
        OperationBudget budget,
        Func<Point, Task> moveOnto
    )
    {
        if (target.Framed)
        {
            await moveOnto(target.Point).ConfigureAwait(false);
        }

        await budget
            .WithinAsync(page.Mouse.MoveAsync((float)target.Point.X, (float)target.Point.Y))
            .ConfigureAwait(false);
        if (
            await MissedUnderPointerAsync(page, element, target, budget, enabled: true, followFrame: false)
                .ConfigureAwait(false) is
            { } missed
        )
        {
            throw new EngineException(EngineErrorCodes.NodeStale, missed, retryable: true);
        }
    }

    /// <summary>
    /// Why the element no longer takes the pointer where it was found, or null when it does (upstream's <c>missedUnderPointer</c>).
    /// </summary>
    private static async Task<string?> MissedUnderPointerAsync(
        IPage page,
        IElementHandle element,
        ActionableTarget found,
        OperationBudget budget,
        bool enabled,
        bool followFrame
    )
    {
        const string frameMoved = "the frame the element is in moved or was covered as the pointer reached it";
        var local = found.Local;
        if (found.Framed)
        {
            var frame = await ElementFrameAsync(element).ConfigureAwait(false);
            var placed = await ToPageAsync(page, frame, local, null, budget, DocumentScripts.ClosedShadowRootsKey)
                .ConfigureAwait(false);
            if (placed is null)
            {
                return frameMoved;
            }

            var now = Hundredths(placed.Point);
            if (now != found.Point)
            {
                if (!followFrame)
                {
                    return frameMoved;
                }

                local = new Point(
                    local.X + (found.Point.X - placed.Point.X),
                    local.Y + (found.Point.Y - placed.Point.Y)
                );
                placed = await ToPageAsync(page, frame, local, null, budget, DocumentScripts.ClosedShadowRootsKey)
                    .ConfigureAwait(false);
            }

            if (
                placed is not { Hit: true }
                || Math.Abs(placed.Point.X - found.Point.X) >= 0.01
                || Math.Abs(placed.Point.Y - found.Point.Y) >= 0.01
            )
            {
                return frameMoved;
            }
        }

        // Upstream's checkPressable: the element still takes the action, and is what a press at the point reaches.
        var hit = await OpAsync<TouchProbeDto>(
                element,
                "enabled",
                new Dictionary<string, object?> { ["enabled"] = enabled },
                budget
            )
            .ConfigureAwait(false);
        if (hit.Ok)
        {
            hit = await OpAsync<TouchProbeDto>(
                    element,
                    "hitTest",
                    new Dictionary<string, object?> { ["x"] = local.X, ["y"] = local.Y },
                    budget
                )
                .ConfigureAwait(false);
        }

        return hit.Ok
            ? null
            : $"the element moved, was covered, or stopped taking the action as the pointer reached it: {hit.Reason}";
    }

    // --- taps ---

    /// <summary>Taps a node with touch events: <paramref name="count"/> taps at the point its actionability check finds (upstream's <c>touchTapNode</c>).</summary>
    public static async Task TapNodeAsync(
        IPage page,
        IElementHandle element,
        long count,
        IReadOnlyList<KeyModifier>? modifiers,
        OperationBudget budget,
        Func<bool> dialogOpen,
        Func<Task<bool>>? skip = null
    )
    {
        try
        {
            // The node is checked before the modifiers go down, so a page that enables it while one is held does not get the tap.
            await ActionableTargetAsync(page, element, budget, enabled: true, scroll: true, dialogOpen)
                .ConfigureAwait(false);
            // Read once the node is actionable, just before the tap: true makes no tap (upstream's `skip`).
            if (skip is not null && await skip().ConfigureAwait(false))
            {
                return;
            }

            await TouchGestureAsync(
                    page,
                    budget,
                    modifiers,
                    modifiers is { Count: > 0 },
                    async touch =>
                    {
                        // Found again with the modifiers held, so the tap lands where a held modifier moved the node.
                        var target = await ActionableTargetAsync(
                                page,
                                element,
                                budget,
                                enabled: true,
                                scroll: true,
                                dialogOpen
                            )
                            .ConfigureAwait(false);

                        await AfterActionAsync(page, budget, dialogOpen, async () =>
                            {
                                for (long sent = 0; sent < count; sent++)
                                {
                                    if (PageClosed(page))
                                    {
                                        return;
                                    }

                                    budget.Send();
                                    await touch(target.Point).ConfigureAwait(false);
                                }
                            })
                            .ConfigureAwait(false);
                    },
                    frame: await ElementFrameAsync(element).ConfigureAwait(false),
                    waitFrame: true,
                    dialogOpen
                )
                .ConfigureAwait(false);
        }
        catch (EngineException ex) when (IsCut(ex))
        {
            throw AsActionFailure(ex);
        }
    }

    /// <summary>Taps a viewport point with touch events (upstream's <c>touchTap</c>).</summary>
    public static async Task TapPointAsync(
        IPage page,
        Point at,
        long count,
        OperationBudget budget,
        Func<bool> dialogOpen
    )
    {
        var point = at;
        try
        {
            await TouchGestureAsync(
                    page,
                    budget,
                    null,
                    false,
                    async touch =>
                    {
                        await AfterActionAsync(page, budget, dialogOpen, async () =>
                            {
                                for (long sent = 0; sent < count; sent++)
                                {
                                    if (PageClosed(page))
                                    {
                                        return;
                                    }

                                    await touch(point).ConfigureAwait(false);
                                }
                            })
                            .ConfigureAwait(false);
                    },
                    frame: null,
                    waitFrame: true,
                    dialogOpen
                )
                .ConfigureAwait(false);
        }
        catch (EngineException ex) when (IsCut(ex))
        {
            throw AsActionFailure(ex);
        }
    }

    // --- long press ---

    /// <summary>Waits <paramref name="duration"/> with a finger down, never past 100 ms before the call's end (upstream's <c>holdFinger</c>).</summary>
    private static async Task HoldFingerAsync(OperationBudget budget, TimeSpan duration)
    {
        var left = budget.Left - TimeSpan.FromMilliseconds(ReleaseMarginMs);
        var wait = duration < left ? duration : left;
        if (wait > TimeSpan.Zero)
        {
            await budget.DelayAsync(wait).ConfigureAwait(false);
        }

        if (left <= TimeSpan.Zero || duration > left)
        {
            throw CutError();
        }
    }

    private static async Task LongPressCoreAsync(
        IPage page,
        OperationBudget budget,
        Func<Task<Point>> point,
        TimeSpan duration,
        IFrame? frame,
        Func<bool> dialogOpen
    )
    {
        await TouchGestureAsync(
                page,
                budget,
                null,
                false,
                async touch =>
                {
                    var at = await point().ConfigureAwait(false);
                    budget.Send();
                    await AfterActionAsync(page, budget, dialogOpen, () =>
                            touch(at, _ => HoldFingerAsync(budget, duration))
                        )
                        .ConfigureAwait(false);
                },
                frame,
                waitFrame: true,
                dialogOpen
            )
            .ConfigureAwait(false);
    }

    /// <summary>Holds a finger on the node where its actionability check finds it (upstream's <c>touchLongPressNode</c>).</summary>
    public static async Task LongPressNodeAsync(
        IPage page,
        IElementHandle element,
        TimeSpan duration,
        OperationBudget budget,
        Func<bool> dialogOpen
    )
    {
        var frame = await ElementFrameAsync(element).ConfigureAwait(false);
        try
        {
            await LongPressCoreAsync(
                    page,
                    budget,
                    async () =>
                        (
                            await ActionableTargetAsync(page, element, budget, enabled: true, scroll: true, dialogOpen)
                                .ConfigureAwait(false)
                        ).Point,
                    duration,
                    frame,
                    dialogOpen
                )
                .ConfigureAwait(false);
        }
        catch (EngineException ex) when (IsCut(ex))
        {
            throw AsActionFailure(ex);
        }
    }

    /// <summary>Holds a finger at a viewport point (upstream's <c>touchLongPress</c>).</summary>
    public static async Task LongPressPointAsync(
        IPage page,
        Point at,
        TimeSpan duration,
        OperationBudget budget,
        Func<bool> dialogOpen
    )
    {
        var point = at;
        try
        {
            await LongPressCoreAsync(page, budget, () => Task.FromResult(point), duration, null, dialogOpen)
                .ConfigureAwait(false);
        }
        catch (EngineException ex) when (IsCut(ex))
        {
            throw AsActionFailure(ex);
        }
    }

    // --- touch drags ---

    private sealed record SwipePath(Point From, Point To);

    private static double StopwatchMs() => System.Diagnostics.Stopwatch.GetElapsedTime(0).TotalMilliseconds;

    private static Point AtStep(Point from, Point to, int index, int steps) =>
        Whole(new Point(from.X + ((to.X - from.X) * index / steps), from.Y + ((to.Y - from.Y) * index / steps)));

    /// <summary>
    /// Puts a finger down at <paramref name="route"/>'s start, holds for the given hold when one is set, moves it to its end or to where
    /// <paramref name="target"/> answers after the hold, and lifts it (upstream's <c>touchDrag</c>). Unpaced moves go out together, then the
    /// finger rests 60 ms and makes its last two moves; paced moves go out at their times, every answer awaited before the lift.
    /// </summary>
    private static async Task TouchDragAsync(
        IPage page,
        OperationBudget budget,
        SwipePath route,
        TimeSpan? hold,
        TimeSpan? duration,
        IFrame? frame,
        bool waitFrame,
        Func<Task<Point>>? target,
        Func<bool> dialogOpen,
        bool asActionFailure
    )
    {
        var from = route.From;
        var steps = duration is null
            ? TouchSteps
            : Math.Max(2, (int)Math.Round(duration.Value.TotalMilliseconds / FrameMs, MidpointRounding.AwayFromZero));
        try
        {
            // Planned touch times in epoch milliseconds, so a stalled process does not change the speed Chromium reads from a paced drag.
            var clock = (DateTime.UtcNow - DateTime.UnixEpoch).TotalMilliseconds - StopwatchMs();
            await TouchGestureAsync(
                    page,
                    budget,
                    null,
                    false,
                    touch =>
                        touch(
                            from,
                            async move =>
                            {
                                if (hold is { } holdMs)
                                {
                                    await HoldFingerAsync(budget, holdMs).ConfigureAwait(false);
                                }

                                var to = target is null ? route.To : await target().ConfigureAwait(false);
                                if (duration is null)
                                {
                                    var moves = new List<Point>();
                                    for (var index = 1; index <= steps - 1; index++)
                                    {
                                        moves.Add(AtStep(from, to, index, steps));
                                    }

                                    var last = moves.Count > 0 ? moves[^1] : (Point?)null;
                                    if (moves.Count > 0)
                                    {
                                        moves.RemoveAt(moves.Count - 1);
                                    }

                                    await Task.WhenAll(moves.Select(point => move(point, null))).ConfigureAwait(false);
                                    await HoldFingerAsync(budget, TouchRest).ConfigureAwait(false);
                                    if (last is { } lastPoint)
                                    {
                                        await move(lastPoint, null).ConfigureAwait(false);
                                    }

                                    await move(to, null).ConfigureAwait(false);
                                    return;
                                }

                                var replies = new List<Task>();
                                Exception? failed = null;
                                var startedAt = StopwatchMs();
                                for (var index = 1; index <= steps; index++)
                                {
                                    var due = startedAt + (duration.Value.TotalMilliseconds * index / steps);
                                    var wait = TimeSpan.FromMilliseconds(due - StopwatchMs());
                                    await HoldFingerAsync(budget, wait > TimeSpan.Zero ? wait : TimeSpan.Zero)
                                        .ConfigureAwait(false);
                                    if (failed is not null)
                                    {
                                        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failed).Throw();
                                    }

                                    var at = AtStep(from, to, index, steps);
                                    var reply = move(at, clock + due);
                                    _ = reply.ContinueWith(
                                        cause =>
                                        {
                                            failed ??= cause.Exception?.InnerException ?? cause.Exception;
                                        },
                                        CancellationToken.None,
                                        TaskContinuationOptions.OnlyOnFaulted
                                            | TaskContinuationOptions.ExecuteSynchronously,
                                        TaskScheduler.Default
                                    );
                                    replies.Add(reply);
                                }

                                await Task.WhenAll(replies).ConfigureAwait(false);
                            },
                            duration is null ? null : clock + StopwatchMs()
                        ),
                    frame,
                    waitFrame,
                    dialogOpen
                )
                .ConfigureAwait(false);
        }
        catch (EngineException ex) when (IsCut(ex))
        {
            if (asActionFailure)
            {
                throw AsActionFailure(ex);
            }

            throw;
        }
    }

    /// <summary>Drags a pointer between two viewport points with touch input (upstream's <c>performAt</c> touch branch of <c>dragTo</c>/<c>swipeTo</c>).</summary>
    public static Task DragPointAsync(
        IPage page,
        Point from,
        Point to,
        TimeSpan? duration,
        OperationBudget budget,
        Func<bool> dialogOpen
    )
    {
        return TouchDragAsync(
            page,
            budget,
            new SwipePath(from, to),
            hold: null,
            duration: duration ?? SwipeToDefault,
            frame: null,
            waitFrame: true,
            target: null,
            dialogOpen,
            asActionFailure: true
        );
    }

    /// <summary>Drags a pointer to a point with a hold before the move (upstream's touch <c>dragTo</c> at a point).</summary>
    public static Task DragPointAsync(IPage page, Point from, Point to, OperationBudget budget, Func<bool> dialogOpen)
    {
        return TouchDragAsync(
            page,
            budget,
            new SwipePath(from, to),
            hold: DragHold,
            duration: null,
            frame: null,
            waitFrame: true,
            target: null,
            dialogOpen,
            asActionFailure: true
        );
    }

    /// <summary>The target's box in its own frame's viewport, as the page serializes it: what <see cref="ConfirmAsync"/> compares.</summary>
    internal static async Task<string?> BoxAsync(IElementHandle target, OperationBudget budget)
    {
        var box = await OpAsync<JsonElement?>(target, "box", [], budget).ConfigureAwait(false);
        return box is { ValueKind: not JsonValueKind.Null } measured ? measured.GetRawText() : null;
    }

    /// <summary>
    /// Upstream's <c>confirm</c> in <c>dragTo</c>: the point to release at when the drop target still holds where it was found before the
    /// drag's first move, else null so the caller finds it again. A cover that the drag's start puts over a target that did not move is
    /// left to take the drop.
    /// </summary>
    internal static async Task<Point?> ConfirmAsync(
        IPage page,
        IElementHandle target,
        ActionableTarget found,
        string? box,
        OperationBudget budget
    )
    {
        try
        {
            var still = await OpAsync<TouchProbeDto>(
                    target,
                    "hitTest",
                    new Dictionary<string, object?> { ["x"] = found.Local.X, ["y"] = found.Local.Y },
                    budget
                )
                .ConfigureAwait(false);
            if (still is null || still.Detached == true)
            {
                return null;
            }

            if (!still.Ok && (box is null || await BoxAsync(target, budget).ConfigureAwait(false) != box))
            {
                return null;
            }

            var frame = await ElementFrameAsync(target).ConfigureAwait(false);
            var placed = await ToPageAsync(page, frame, found.Local, null, budget, DocumentScripts.ClosedShadowRootsKey)
                .ConfigureAwait(false);
            if (placed is not { Hit: true })
            {
                return null;
            }

            var now = Whole(placed.Point);
            var was = Whole(found.Point);
            return now.X == was.X && now.Y == was.Y ? Hundredths(placed.Point) : null;
        }
        catch (Exception ex)
            when (!page.IsClosed && (ex is PlaywrightException or EngineException { Code: EngineErrorCodes.NodeStale }))
        {
            // Upstream's confirm finds the target again when a check of the earlier find fails.
            return null;
        }
    }

    private static Task<T> OpAsync<T>(
        IElementHandle element,
        string op,
        Dictionary<string, object?> args,
        OperationBudget budget
    )
    {
        args["op"] = op;
        args["closedRootsKey"] = DocumentScripts.ClosedShadowRootsKey;
        return budget.WithinAsync(PageWorld.ElementEvaluateAsync<T>(element, PageScript.TouchProbe, args));
    }

    internal static async Task<ActionableTarget> DropTargetAsync(
        IPage page,
        IElementHandle target,
        Func<Task> verifyUnique,
        OperationBudget budget,
        bool scroll,
        bool pressed,
        Func<bool> dialogOpen
    )
    {
        try
        {
            await verifyUnique().ConfigureAwait(false);
            // The drop point is the target's centre to hundredths, not the whole pixel: a sortable list reads which half it fell in.
            return await ActionableTargetAsync(page, target, budget, enabled: false, scroll: scroll, dialogOpen)
                .ConfigureAwait(false);
        }
        catch (EngineException cause) when (cause.Code is EngineErrorCodes.NotActionable or EngineErrorCodes.NodeStale)
        {
            var reason =
                "the drop target " + System.Text.RegularExpressions.Regex.Replace(cause.Message, "^the element ", "");
            if (pressed)
            {
                throw new EngineException(
                    EngineErrorCodes.ActionMayHaveCommitted,
                    reason + ", and the source was already pressed",
                    retryable: false,
                    cause
                );
            }

            if (cause.Code == EngineErrorCodes.NotActionable)
            {
                throw new EngineException(EngineErrorCodes.NotActionable, reason, retryable: false, cause);
            }

            throw;
        }
    }

    /// <summary>
    /// Drags a node onto another with a finger (upstream's <c>touchDragTo</c>): the source is scrolled into view and waited on, the target is
    /// waited on where it is, the source is checked again at the same point, then the finger holds 50 ms, finds the target again, moves there,
    /// and lifts. A target that cannot take the drag after the finger went down may have committed the action.
    /// </summary>
    public static async Task DragToNodeAsync(
        IPage page,
        IElementHandle source,
        IElementHandle target,
        Func<Task> verifyTargetUnique,
        OperationBudget budget,
        Func<bool> dialogOpen
    )
    {
        var sourceFrame = await ElementFrameAsync(source).ConfigureAwait(false);
        var targetFrame = await ElementFrameAsync(target).ConfigureAwait(false);
        var from = await ActionableTargetAsync(page, source, budget, enabled: true, scroll: true, dialogOpen)
            .ConfigureAwait(false);
        if (
            await target.IsVisibleAsync().ConfigureAwait(false)
            && !await ReachableAsync(target, budget).ConfigureAwait(false)
        )
        {
            // The finger cannot scroll once it is down, so the target comes into view first, and the source stays with it when both fit.
            await ScrollIntoViewNearestAsync(target, budget).ConfigureAwait(false);
            await DropTargetAsync(page, target, verifyTargetUnique, budget, scroll: true, pressed: false, dialogOpen)
                .ConfigureAwait(false);
            await ScrollIntoViewNearestAsync(source, budget).ConfigureAwait(false);
            from = await ActionableTargetAsync(page, source, budget, enabled: true, scroll: true, dialogOpen)
                .ConfigureAwait(false);
        }

        var drop = await DropTargetAsync(
                page,
                target,
                verifyTargetUnique,
                budget,
                scroll: false,
                pressed: false,
                dialogOpen
            )
            .ConfigureAwait(false);
        // The target's wait can outlast a layout that moved or covered the source: the finger must land where the source was checked.
        ActionableTarget again;
        try
        {
            again = await ActionableTargetAsync(page, source, budget, enabled: true, scroll: false, dialogOpen)
                .ConfigureAwait(false);
        }
        catch (EngineException ex) when (IsCut(ex))
        {
            throw AsActionFailure(ex);
        }

        if (again.Point.X != from.Point.X || again.Point.Y != from.Point.Y)
        {
            throw new EngineException(
                EngineErrorCodes.NodeStale,
                "the dragTo source moved while its target was waited on",
                retryable: true
            );
        }

        async Task<Point> FindTargetAgain()
        {
            try
            {
                return (
                    await DropTargetAsync(
                            page,
                            target,
                            verifyTargetUnique,
                            budget,
                            scroll: false,
                            pressed: true,
                            dialogOpen
                        )
                        .ConfigureAwait(false)
                ).Point;
            }
            catch (Exception cause) when (PageClosed(page) && cause is not OperationCanceledException)
            {
                // A tab the touch closed has no target to find: the move that follows reports the tab closing as the drag's doing.
                return drop.Point;
            }
        }

        await TouchDragAsync(
                page,
                budget,
                new SwipePath(from.Point, drop.Point),
                hold: DragHold,
                duration: null,
                frame: sourceFrame,
                waitFrame: true,
                target: FindTargetAgain,
                dialogOpen,
                asActionFailure: true
            )
            .ConfigureAwait(false);
        _ = targetFrame;
    }

    // Upstream's probeActionable(false, false) of a drop target: whether it can take the drop where it is.
    private static async Task<bool> ReachableAsync(IElementHandle target, OperationBudget budget)
    {
        var probed = await EvaluateProbeAsync(
                budget,
                target,
                new Dictionary<string, object?>
                {
                    ["op"] = "probe",
                    ["enabled"] = false,
                    ["scroll"] = false,
                    ["align"] = null,
                    ["guard"] = false,
                    ["at"] = null,
                    ["closedRootsKey"] = DocumentScripts.ClosedShadowRootsKey,
                }
            )
            .ConfigureAwait(false);
        return probed is not { Ok: false };
    }

    private static Task ScrollIntoViewNearestAsync(IElementHandle element, OperationBudget budget) =>
        budget.WithinAsync(
            PageWorld.ElementEvaluateAsync<JsonElement?>(
                element,
                "(el) => el.scrollIntoView({ block: 'nearest', inline: 'nearest', behavior: 'instant' })"
            )
        );

    /// <summary>Swipes the viewport in a direction with touch drags (upstream's <c>touchSwipePage</c> without a given point).</summary>
    public static Task SwipeViewportAsync(
        IPage page,
        LocatorAction.Swipe action,
        OperationBudget budget,
        Func<bool> dialogOpen
    ) => TouchSwipePageAsync(page, budget, action, null, dialogOpen);

    /// <summary>Swipes the scroll container under a viewport point (upstream's <c>performAt</c> touch branch of a swipe).</summary>
    public static Task SwipePointAsync(
        IPage page,
        Point at,
        LocatorAction.Swipe action,
        OperationBudget budget,
        Func<bool> dialogOpen
    ) => TouchSwipePageAsync(page, budget, action, Whole(at), dialogOpen);

    /// <summary>Swipes the scroll container under a viewport point for a pointer swipe.</summary>
    public static Task SwipePointAsync(
        IPage page,
        Point at,
        PointerAction.Swipe action,
        OperationBudget budget,
        Func<bool> dialogOpen
    ) =>
        SwipePointAsync(
            page,
            at,
            new LocatorAction.Swipe(action.Direction, action.Distance, action.Duration),
            budget,
            dialogOpen
        );

    /// <summary>
    /// Swipes between two viewport points with touch drags (upstream's <c>performAt</c> touch branch of <c>swipeTo</c>): a path too short for
    /// Chromium to read as a pan fails before the finger goes down.
    /// </summary>
    public static async Task SwipeToPointAsync(
        IPage page,
        Point from,
        Point to,
        TimeSpan? duration,
        OperationBudget budget,
        Func<bool> dialogOpen
    )
    {
        var start = Whole(from);
        var end = Whole(to);
        var zoom = await ZoomOfAsync(page, budget).ConfigureAwait(false);
        if (Distance(start, end) < MinTouchSwipePx / zoom)
        {
            throw NotActionable("the requested touch swipe path is too short for Chromium to read as a pan");
        }

        await TouchDragAsync(
                page,
                budget,
                new SwipePath(start, end),
                hold: null,
                duration: duration ?? SwipeToDefault,
                frame: null,
                waitFrame: true,
                target: null,
                dialogOpen,
                asActionFailure: true
            )
            .ConfigureAwait(false);
    }

    // --- directional touch swipes ---

    internal sealed class ScrollExtentDto
    {
        public double Extent { get; set; }
        public TouchRectDto? Box { get; set; }
        public TouchPointDto? Start { get; set; }
        public bool? InFrame { get; set; }
    }

    private sealed record SwipeSplit(SwipePath Route, int Drags, Point Local);

    private static string DirectionName(ScrollDirection direction) =>
        direction switch
        {
            ScrollDirection.Up => "up",
            ScrollDirection.Down => "down",
            ScrollDirection.Left => "left",
            _ => "right",
        };

    /// <summary>The page's zoom: how many window pixels one CSS pixel spans (upstream's <c>zoomOf</c>).</summary>
    [SlopwatchSuppress("SW003", "Reading page zoom is best-effort and falls back to scale 1 when the page is gone")]
    private static async Task<double> ZoomOfAsync(IPage page, OperationBudget budget)
    {
        try
        {
            var session = await StateOf(page).SessionAsync(budget).ConfigureAwait(false);
            var metrics = await budget.WithinAsync(session.SendAsync("Page.getLayoutMetrics")).ConfigureAwait(false);
            if (
                metrics is { ValueKind: JsonValueKind.Object } value
                && value.TryGetProperty("cssVisualViewport", out var visual)
                && visual.TryGetProperty("zoom", out var zoom)
                && zoom.TryGetDouble(out var number)
                && number > 0
            )
            {
                return number;
            }
        }
        catch (Exception ex) when (ex is PlaywrightException or EngineException) { }

        return 1;
    }

    /// <summary>
    /// The path of one finger that drags the content under it <paramref name="scroll"/> pixels in <paramref name="direction"/> (upstream's
    /// <c>touchSwipePath</c>). From <paramref name="startBox"/> when it is given, else centred on the box and a pixel inside it; it ends where it
    /// gets to inside the viewport. Null when the path is too short for Chromium to read as a pan.
    /// </summary>
    private static SwipePath? TouchSwipePath(
        TouchRectDto? startBox,
        Point? startPoint,
        double scroll,
        ScrollDirection direction,
        ViewportSize viewport,
        double zoom
    )
    {
        var travel = Math.Max(1, Math.Round(scroll, MidpointRounding.AwayFromZero)) + (TouchSlopPx / zoom);
        var (dx, dy) = direction switch
        {
            ScrollDirection.Down => (0.0, -1.0),
            ScrollDirection.Up => (0.0, 1.0),
            ScrollDirection.Right => (-1.0, 0.0),
            _ => (1.0, 0.0),
        };
        static double Inside(double value, double edge, double size) =>
            Math.Min(edge + size - 1, Math.Max(edge + 1, value));
        var from = startBox is not null
            ? Whole(
                Inside(startBox.X + (startBox.Width / 2) - ((dx * travel) / 2), startBox.X, startBox.Width),
                Inside(startBox.Y + (startBox.Height / 2) - ((dy * travel) / 2), startBox.Y, startBox.Height)
            )
            : startPoint!.Value;
        var to = Whole(
            Math.Min(viewport.Width - 1, Math.Max(1, from.X + (dx * travel))),
            Math.Min(viewport.Height - 1, Math.Max(1, from.Y + (dy * travel)))
        );
        return Distance(from, to) < MinTouchSwipePx / zoom ? null : new SwipePath(from, to);
    }

    private static SwipePath? TouchSwipePath(
        TouchRectDto box,
        double scroll,
        ScrollDirection direction,
        ViewportSize viewport,
        double zoom
    ) => TouchSwipePath(box, null, scroll, direction, viewport, zoom);

    private static SwipePath? TouchSwipePath(
        Point start,
        double scroll,
        ScrollDirection direction,
        ViewportSize viewport,
        double zoom
    ) => TouchSwipePath(null, start, scroll, direction, viewport, zoom);

    /// <summary>
    /// The drags of a touch swipe that scrolls <paramref name="total"/> pixels, <paramref name="drags"/> at least (upstream's
    /// <c>touchSwipeDrags</c>). When the edge cut the planned path short, there are as many more as cover the total, on an equal shorter path
    /// each. Null when the edge leaves less than a pan's room.
    /// </summary>
    private static (SwipePath Route, int Drags)? TouchSwipeDrags(
        SwipePath planned,
        TouchRectDto? startBox,
        Point? startPoint,
        double total,
        int drags,
        ScrollDirection direction,
        ViewportSize viewport,
        double zoom
    )
    {
        var reach = Distance(planned.From, planned.To) - (TouchSlopPx / zoom);
        if (reach >= Math.Round(total / drags, MidpointRounding.AwayFromZero) - 1)
        {
            return (planned, drags);
        }

        if (reach < MinTouchSwipePx / zoom)
        {
            return null;
        }

        var more = Math.Max(drags, (int)Math.Ceiling(total / reach));
        var route = TouchSwipePath(startBox, startPoint, total / more, direction, viewport, zoom);
        return route is null ? null : (route, more);
    }

    private static Dictionary<string, object?> MeasureArgs(
        ScrollDirection direction,
        Point at,
        string closedRootsKey
    ) =>
        new()
        {
            ["direction"] = DirectionName(direction),
            ["at"] = new { x = at.X, y = at.Y },
            ["closedRootsKey"] = closedRootsKey,
        };

    private sealed record SwipeMotion(ScrollDirection Direction, TimeSpan Duration, int Drags);

    /// <summary>
    /// A touch swipe on the page for <paramref name="action"/>'s distance of the scroll container under <paramref name="at"/>, or under the
    /// viewport's centre (upstream's <c>touchSwipePage</c>).
    /// </summary>
    private static async Task TouchSwipePageAsync(
        IPage page,
        OperationBudget budget,
        LocatorAction.Swipe action,
        Point? at,
        Func<bool> dialogOpen
    )
    {
        const string closedRootsKey = DocumentScripts.ClosedShadowRootsKey;
        var viewport = await WebSupport.CurrentViewportAsync(page, budget).ConfigureAwait(false);
        var zoom = await ZoomOfAsync(page, budget).ConfigureAwait(false);
        var centre = at ?? Whole(viewport.Width / 2.0, viewport.Height / 2.0);
        var drags = Math.Max(1, (int)Math.Ceiling(action.Distance / MaxDragShare));
        var slop = TouchSlopPx / zoom;
        var measure = MeasureArgs(action.Direction, centre, closedRootsKey);
        if (at is null)
        {
            measure["touch"] = new { share = action.Distance / drags, slop };
        }

        var extent = await budget
            .WithinAsync(PageWorld.PageEvaluateAsync<ScrollExtentDto>(page, PageScript.ScrollExtent, measure))
            .ConfigureAwait(false)
            ?? new ScrollExtentDto();
        budget.ThrowIfExpired();
        var total = extent.Extent * action.Distance;
        var from = extent.Start is { } start ? new Point(start.X, start.Y) : centre;
        var planned = TouchSwipePath(from, total / drags, action.Direction, viewport, zoom);
        var split = planned is null
            ? null
            : TouchSwipeDrags(planned, null, from, total, drags, action.Direction, viewport, zoom);
        if (split is null)
        {
            throw NotActionable(
                at is null
                    ? "there is not enough visible room in the viewport for a touch swipe"
                    : "there is not enough room from the starting point to pan in that direction"
            );
        }

        var chosen = split.Value;
        async Task<SwipePath?> NextAsync()
        {
            if (extent.Box is null && at is not null)
            {
                return chosen.Route;
            }

            var again = new Dictionary<string, object?>(measure);
            again.Remove("touch");
            if (extent.Box is null)
            {
                if (extent.InFrame != true)
                {
                    again["page"] = true;
                }

                again["touch"] = new { share = action.Distance / chosen.Drags, slop };
            }

            ScrollExtentDto? now;
            try
            {
                now = await PageWorld
                    .PageEvaluateAsync<ScrollExtentDto>(page, PageScript.ScrollExtent, again)
                    .ConfigureAwait(false);
            }
            catch (PlaywrightException ex) when (WebErrors.IsNavigationRace(ex) || WebErrors.IsDetached(ex))
            {
                return null;
            }

            if (extent.Box is not null)
            {
                return now?.Box is null ? null : chosen.Route;
            }

            if (extent.InFrame == true && now?.InFrame != true)
            {
                return null;
            }

            return now?.Start is null
                ? null
                : TouchSwipePath(
                    new Point(now.Start.X, now.Start.Y),
                    total / chosen.Drags,
                    action.Direction,
                    viewport,
                    zoom
                );
        }

        await TouchSwipeAsync(
                page,
                budget,
                page.MainFrame,
                chosen.Route,
                chosen.Drags,
                action.Duration,
                NextAsync,
                dialogOpen
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// A touch swipe on the node for <paramref name="action"/>'s distance of its box, from the part of its box its overflow-clipping ancestors
    /// and the viewport leave in view (upstream's <c>touchSwipeNode</c>).
    /// </summary>
    public static async Task SwipeNodeAsync(
        IPage page,
        IElementHandle element,
        LocatorAction.Swipe action,
        OperationBudget budget,
        Func<bool> dialogOpen
    )
    {
        const string closedRootsKey = DocumentScripts.ClosedShadowRootsKey;
        var frame = await ElementFrameAsync(element).ConfigureAwait(false);
        var vertical = action.Direction is ScrollDirection.Up or ScrollDirection.Down;
        var zoom = await ZoomOfAsync(page, budget).ConfigureAwait(false);
        var deadline = budget.PollWindowLeft;
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        string? reason = null;
        SwipeSplit? split = null;
        var covered = false;
        var retries = 0;
        var frameRetries = 0;

        async Task<T> EvalAsync<T>(string op, Dictionary<string, object?>? extra = null)
        {
            var args = extra ?? [];
            args["op"] = op;
            args["closedRootsKey"] = closedRootsKey;
            return await budget
                .WithinAsync(PageWorld.ElementEvaluateAsync<T>(element, PageScript.TouchProbe, args))
                .ConfigureAwait(false);
        }

        while (true)
        {
            budget.ThrowIfCancellationRequested();
            split = null;
            var align = covered ? NodeOps.RetryAligns[retries++ % NodeOps.RetryAligns.Length] : null;
            covered = false;

            // Checked before any scroll, as a tap's wait does: a hidden or inert node, or one with no area, is not worth moving the page for.
            var ready = await EvalAsync<TouchProbeDto>(
                    "enabled",
                    new Dictionary<string, object?> { ["enabled"] = false }
                )
                .ConfigureAwait(false);
            if (ready is null || ready.Detached == true)
            {
                throw new EngineException(EngineErrorCodes.NodeStale, "the element left the page", retryable: true);
            }

            if (!ready.Ok)
            {
                if (ready.Final == true)
                {
                    throw NotActionable($"the element cannot take the swipe: {ready.Reason}");
                }

                reason = ready.Reason;
                goto Retry;
            }

            TouchRectDto? box;
            try
            {
                box = await EvalAsync<TouchRectDto?>("box").ConfigureAwait(false);
            }
            catch (PlaywrightException ex) when (WebErrors.IsDetached(ex) || WebErrors.IsNavigationRace(ex))
            {
                throw new EngineException(EngineErrorCodes.NodeStale, "the element left the page", retryable: true, ex);
            }

            if (box is null)
            {
                reason = "it has no box on screen to swipe";
                goto Retry;
            }

            budget.ThrowIfExpired();
            if (align is null && frameRetries == 0)
            {
                // The browser's own scroll, as Playwright's: it leaves alone an element that shows, or one that fills the view. Playwright's
                // scrollIntoViewIfNeeded waits for its actionability stability check, which a cross-origin frame below the fold never reports,
                // so a frame's element scrolls itself into its ancestors' view in the page.
                try
                {
                    if (frame.ParentFrame is null)
                    {
                        await budget
                            .WithinAsync(
                                element.ScrollIntoViewIfNeededAsync(
                                    new ElementHandleScrollIntoViewIfNeededOptions
                                    {
                                        Timeout = budget.PlaywrightTimeout,
                                    }
                                )
                            )
                            .ConfigureAwait(false);
                    }
                    else
                    {
                        await budget
                            .WithinAsync(
                                PageWorld.ElementEvaluateAsync<JsonElement?>(
                                    element,
                                    "(el) => el.scrollIntoView({ block: 'nearest', inline: 'nearest', behavior: 'instant' })"
                                )
                            )
                            .ConfigureAwait(false);
                    }
                }
                catch (PlaywrightException ex) when (WebErrors.IsDetached(ex) || WebErrors.IsNavigationRace(ex))
                {
                    throw new EngineException(
                        EngineErrorCodes.NodeStale,
                        "the element left the page",
                        retryable: true,
                        ex
                    );
                }
            }

            SwipeAreaDto? area;
            try
            {
                area = await EvalAsync<SwipeAreaDto>("swipeArea", new Dictionary<string, object?> { ["align"] = align })
                    .ConfigureAwait(false);
            }
            catch (PlaywrightException ex) when (WebErrors.IsDetached(ex) || WebErrors.IsNavigationRace(ex))
            {
                throw new EngineException(EngineErrorCodes.NodeStale, "the element left the page", retryable: true, ex);
            }

            if (area is null || area.Detached == true)
            {
                throw new EngineException(EngineErrorCodes.NodeStale, "the element left the page", retryable: true);
            }

            if (!area.Ok)
            {
                if (area.Final == true)
                {
                    throw NotActionable($"the element cannot take the swipe: {area.Reason}");
                }

                reason = area.Reason;
                goto Retry;
            }

            var shown = area.Shown!;
            box = area.Box!;

            var topLeft = await ToPageAsync(page, frame, new Point(shown.X, shown.Y), null, budget, closedRootsKey)
                .ConfigureAwait(false);
            var bottomRight = await ToPageAsync(
                    page,
                    frame,
                    new Point(shown.X + shown.Width, shown.Y + shown.Height),
                    null,
                    budget,
                    closedRootsKey
                )
                .ConfigureAwait(false);
            if (topLeft is null || bottomRight is null)
            {
                reason = "the frame it is in is hidden, or something covers the frame where the swipe would start";
                goto Retry;
            }

            // Two corners of the part in view, in the page's viewport: the frames on the way move and scale them, and a mirrored frame swaps them.
            var scaleX = (bottomRight.Point.X - topLeft.Point.X) / shown.Width;
            var scaleY = (bottomRight.Point.Y - topLeft.Point.Y) / shown.Height;
            if (Math.Abs(scaleX) < 1e-6 || Math.Abs(scaleY) < 1e-6)
            {
                reason = "there is not enough visible room in the element for a touch swipe";
                goto Retry;
            }

            var inPage = new TouchRectDto
            {
                X = Math.Min(topLeft.Point.X, bottomRight.Point.X),
                Y = Math.Min(topLeft.Point.Y, bottomRight.Point.Y),
                Width = Math.Abs(bottomRight.Point.X - topLeft.Point.X),
                Height = Math.Abs(bottomRight.Point.Y - topLeft.Point.Y),
            };
            var viewport = await WebSupport.CurrentViewportAsync(page, budget).ConfigureAwait(false);
            var drags = Math.Max(1, (int)Math.Ceiling(action.Distance / MaxDragShare));
            var total = (vertical ? box.Height * Math.Abs(scaleY) : box.Width * Math.Abs(scaleX)) * action.Distance;
            var planned = TouchSwipePath(inPage, total / drags, action.Direction, viewport, zoom);
            var found = planned is null
                ? null
                : TouchSwipeDrags(planned, inPage, null, total, drags, action.Direction, viewport, zoom);
            if (found is null)
            {
                reason = "there is not enough visible room in the element for a touch swipe";
                goto Retry;
            }

            var from = found.Value.Route.From;
            var local = new Point(
                shown.X + ((from.X - topLeft.Point.X) / scaleX),
                shown.Y + ((from.Y - topLeft.Point.Y) / scaleY)
            );
            var hit = await EvalAsync<TouchProbeDto>(
                    "hitTest",
                    new Dictionary<string, object?> { ["x"] = local.X, ["y"] = local.Y }
                )
                .ConfigureAwait(false);
            if (hit is null || hit.Detached == true)
            {
                throw new EngineException(EngineErrorCodes.NodeStale, "the element left the page", retryable: true);
            }

            if (!hit.Ok)
            {
                covered = true;
                reason = $"the swipe cannot start on it: {hit.Reason}";
                goto Retry;
            }

            var framed = await ToPageAsync(page, frame, local, null, budget, closedRootsKey).ConfigureAwait(false);
            if (framed is null)
            {
                reason = "the frame it is in is hidden, or something covers the frame where the swipe would start";
                goto Retry;
            }

            if (framed.Hit && frame.ParentFrame is null)
            {
                split = new SwipeSplit(found.Value.Route, found.Value.Drags, local);
                break;
            }

            if (framed.Hit)
            {
                // A frame on the way can slide while the node holds still in it: the start must hold still where it is drawn.
                var frames = new List<IFrame>(framed.Ancestors) { frame };
                await WaitFramesAsync(frames).ConfigureAwait(false);
                var rested = await ToPageAsync(page, frame, local, null, budget, closedRootsKey).ConfigureAwait(false);
                if (rested is null)
                {
                    reason = "the frame it is in is hidden, or something covers the frame where the swipe would start";
                    goto Retry;
                }

                // A transition can show its starting position twice while it waits for its first frame, as a tap's wait reads it.
                PlacedPoint settled;
                if (framed.Animated || rested.Animated)
                {
                    await WaitFramesAsync(frames).ConfigureAwait(false);
                    settled = await ToPageAsync(page, frame, local, null, budget, closedRootsKey).ConfigureAwait(false)
                        ?? rested;
                }
                else
                {
                    settled = rested;
                }

                if (
                    Math.Abs(rested.Point.X - from.X) > 0.5
                    || Math.Abs(rested.Point.Y - from.Y) > 0.5
                    || Math.Abs(settled.Point.X - from.X) > 0.5
                    || Math.Abs(settled.Point.Y - from.Y) > 0.5
                )
                {
                    reason = "the frame it is in is still moving";
                    goto Retry;
                }

                if (settled.Hit)
                {
                    split = new SwipeSplit(found.Value.Route, found.Value.Drags, local);
                    break;
                }
            }

            // Something in a frame above, such as the page's sticky chrome, covers the frame where the swipe would start: the frame is
            // scrolled within the frames above it, as a tap's wait does.
            var frameAlign =
                frameRetries == 0 ? "center" : NodeOps.RetryAligns[(frameRetries - 1) % NodeOps.RetryAligns.Length];
            frameRetries++;
            await ToPageAsync(page, frame, local, frameAlign, budget, closedRootsKey).ConfigureAwait(false);
            reason = "the frame it is in is hidden, or something covers the frame where the swipe would start";

            Retry:
            var elapsed = stopwatch.Elapsed;
            if (
                elapsed >= deadline
                || budget.Expired
                || PageClosed(page)
                || dialogOpen()
                || budget.CancellationToken.IsCancellationRequested
            )
            {
                throw NotActionable($"the element cannot take the swipe: {reason ?? "it never became actionable"}");
            }

            var pause = PollInterval;
            var left = deadline - elapsed;
            if (left < pause)
            {
                pause = left;
            }

            await Task.Delay(pause, CancellationToken.None).ConfigureAwait(false);
        }

        if (split is null)
        {
            throw NotActionable($"the element cannot take the swipe: {reason ?? "it never became actionable"}");
        }

        var chosen = split;
        // A drag can close the drawer the node is in, move or cover its frame, or open an overlay over it: the next drag would land on what is there now.
        async Task<SwipePath?> NextAsync()
        {
            try
            {
                if (await EvalAsync<TouchRectDto?>("box").ConfigureAwait(false) is null)
                {
                    return null;
                }

                var stillHit = await EvalAsync<TouchProbeDto>(
                        "hitTest",
                        new Dictionary<string, object?> { ["x"] = chosen.Local.X, ["y"] = chosen.Local.Y }
                    )
                    .ConfigureAwait(false);
                if (stillHit is null || !stillHit.Ok)
                {
                    return null;
                }

                if (frame.ParentFrame is null)
                {
                    return chosen.Route;
                }

                var framedNow = await ToPageAsync(page, frame, chosen.Local, null, budget, closedRootsKey)
                    .ConfigureAwait(false);
                if (framedNow is null || !framedNow.Hit)
                {
                    return null;
                }

                if (
                    Math.Abs(framedNow.Point.X - chosen.Route.From.X) > 0.5
                    || Math.Abs(framedNow.Point.Y - chosen.Route.From.Y) > 0.5
                )
                {
                    return null;
                }

                return chosen.Route;
            }
            catch (PlaywrightException ex) when (WebErrors.IsNavigationRace(ex) || WebErrors.IsDetached(ex))
            {
                return null;
            }
        }

        await TouchSwipeAsync(page, budget, frame, chosen.Route, chosen.Drags, action.Duration, NextAsync, dialogOpen)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Swipes one finger <paramref name="drags"/> times along <paramref name="route"/>, then along the path <paramref name="next"/> answers
    /// before each later drag, each taking <paramref name="duration"/> (upstream's <c>touchSwipe</c>). Drags that cannot fit in the time left
    /// fail before the finger goes down; a later drag that no longer fits or is cut short fails as input that may have reached the page.
    /// </summary>
    private static async Task TouchSwipeAsync(
        IPage page,
        OperationBudget budget,
        IFrame frame,
        SwipePath route,
        int drags,
        TimeSpan duration,
        Func<Task<SwipePath?>> next,
        Func<bool> dialogOpen
    )
    {
        var needed = drags * duration.TotalMilliseconds;
        var left = budget.Left.TotalMilliseconds - ReleaseMarginMs;
        if (needed >= left)
        {
            var shortMessage =
                $"the swipe's drags take {Math.Round(needed, MidpointRounding.AwayFromZero)} ms, but only {Math.Max(0, Math.Floor(left))} ms of its timeout remain";
            var shortError = new EngineException(EngineErrorCodes.OperationTimeout, shortMessage, retryable: false);
            throw new EngineException(
                EngineErrorCodes.OperationTimeout,
                shortMessage + ". Nothing was sent.",
                retryable: false,
                shortError
            );
        }

        var token = Guid.NewGuid().ToString("N");
        try
        {
            await budget
                .WithinAsync(
                    PageWorld.FrameRunAsync(frame, "(token) => { window.__e2eTouchSwipeToken = token; }", token)
                )
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (WebErrors.IsPlaywright(ex) || ex is System.TimeoutException)
        {
            throw new EngineException(
                EngineErrorCodes.NodeStale,
                "the frame the swipe is in went away",
                retryable: true,
                ex
            );
        }

        async Task<bool> SameDocumentAsync()
        {
            try
            {
                var current = await PageWorld
                    .FrameEvaluateAsync<string?>(frame, "() => window.__e2eTouchSwipeToken ?? null")
                    .ConfigureAwait(false);
                return current == token;
            }
            catch (Exception ex) when (ex is PlaywrightException or System.TimeoutException or ObjectDisposedException)
            {
                return false;
            }
        }

        for (var drag = 0; drag < drags; drag++)
        {
            if (!await SameDocumentAsync().ConfigureAwait(false))
            {
                return;
            }

            // `next` reads the page, which the last drag can still take to another document while it runs.
            var dragPath = drag == 0 ? route : await next().ConfigureAwait(false);
            if (!await SameDocumentAsync().ConfigureAwait(false))
            {
                return;
            }

            if (dragPath is null)
            {
                break;
            }

            var remaining = budget.Left.TotalMilliseconds - ReleaseMarginMs;
            if (drag > 0 && duration.TotalMilliseconds >= remaining)
            {
                var shortText =
                    $"the next takes {Math.Round(duration.TotalMilliseconds, MidpointRounding.AwayFromZero)} ms, but only {Math.Max(0, Math.Floor(remaining))} ms of its timeout remain";
                throw new EngineException(
                    EngineErrorCodes.ActionMayHaveCommitted,
                    $"the swipe sent {drag} of its {drags} drags, and {shortText}. Raise the timeout.",
                    retryable: false,
                    new EngineException(EngineErrorCodes.OperationTimeout, $"the swipe's {shortText}", retryable: false)
                );
            }

            // The swipe waits for a frame after its last drag instead.
            try
            {
                await TouchDragAsync(
                        page,
                        budget,
                        dragPath,
                        hold: null,
                        duration: duration,
                        frame: frame,
                        waitFrame: false,
                        target: null,
                        dialogOpen,
                        asActionFailure: false
                    )
                    .ConfigureAwait(false);
            }
            catch (EngineException ex) when (IsCut(ex))
            {
                throw new EngineException(
                    EngineErrorCodes.ActionMayHaveCommitted,
                    ex.Message,
                    retryable: false,
                    new EngineException(EngineErrorCodes.OperationTimeout, ex.Message, retryable: false)
                );
            }
        }

        // Chromium answers the last move before the compositor updates the document; a swipe that left the document has no frame to wait for.
        if (await SameDocumentAsync().ConfigureAwait(false) && !PageClosed(page))
        {
            await WaitTouchFrameAsync(page, budget, frame, dialogOpen).ConfigureAwait(false);
        }
    }
}

/// <summary>Per-page touch state: the CDP session, the touchscreen finger, and the modifier keys the test holds (upstream's cdp input state).</summary>
internal sealed class TouchPageState
{
    private readonly IPage _page;
    private readonly Lock _gate = new();
    private readonly List<string> _heldModifiers = [];
    private readonly Touchscreen _touchscreen;
    private readonly Dictionary<IFrame, ICDPSession> _frameSessions = [];
    private readonly Dictionary<IFrame, Task<ICDPSession>> _frameOpenings = [];
    private ICDPSession? _session;
    private Task<ICDPSession>? _opening;

    /// <summary>Whether the page's browser may run on another machine (upstream's <c>Touchscreen.remote</c>).</summary>
    public bool Remote { get; set; }

    public TouchPageState(IPage page)
    {
        _page = page;
        _touchscreen = new Touchscreen(this);
    }

    public IReadOnlyList<string> HeldNamesReversed()
    {
        lock (_gate)
        {
            var copy = new List<string>(_heldModifiers);
            copy.Reverse();
            return copy;
        }
    }

    public bool HasModifier(string name)
    {
        lock (_gate)
        {
            return _heldModifiers.Contains(name, StringComparer.Ordinal);
        }
    }

    public void RecordDown(string name)
    {
        lock (_gate)
        {
            if (!_heldModifiers.Contains(name, StringComparer.Ordinal))
            {
                _heldModifiers.Add(name);
            }
        }
    }

    public void RecordUp(string name)
    {
        lock (_gate)
        {
            _heldModifiers.RemoveAll(held => string.Equals(held, name, StringComparison.Ordinal));
        }
    }

    /// <summary>The CDP modifier bit field shared with pointer events, from the keys held now.</summary>
    public int ModifierMask()
    {
        lock (_gate)
        {
            var bits = 0;
            foreach (var modifier in _heldModifiers)
            {
                bits |= modifier switch
                {
                    "Alt" => 1,
                    "Control" => 2,
                    "Meta" => 4,
                    "Shift" => 8,
                    _ => 0,
                };
            }

            return bits;
        }
    }

    public async Task<ICDPSession> SessionAsync(OperationBudget? _ = null)
    {
        if (_session is { } existing)
        {
            return existing;
        }

        Task<ICDPSession> opening;
        lock (_gate)
        {
            opening = _opening ??= _page.Context.NewCDPSessionAsync(_page);
        }

        try
        {
            var session = await opening.ConfigureAwait(false);
            lock (_gate)
            {
                _session = session;
                _opening = null;
            }

            return session;
        }
        catch
        {
            lock (_gate)
            {
                _opening = null;
            }

            throw;
        }
    }

    /// <summary>The CDP session of one frame of the page, kept for the page's life so emulation on it is not cleared by a detach.</summary>
    public async Task<ICDPSession> FrameSessionAsync(IFrame frame)
    {
        if (frame.ParentFrame is null)
        {
            return await SessionAsync().ConfigureAwait(false);
        }

        Task<ICDPSession> opening;
        lock (_gate)
        {
            if (_frameSessions.TryGetValue(frame, out var existing))
            {
                return existing;
            }

            opening = _frameOpenings.TryGetValue(frame, out var inFlight)
                ? inFlight
                : (_frameOpenings[frame] = _page.Context.NewCDPSessionAsync(frame));
        }

        try
        {
            var session = await opening.ConfigureAwait(false);
            lock (_gate)
            {
                _frameSessions[frame] = session;
                _frameOpenings.Remove(frame);
            }

            return session;
        }
        catch
        {
            lock (_gate)
            {
                _frameOpenings.Remove(frame);
            }

            throw;
        }
    }

    public Task StartAsync(double x, double y, object id, OperationBudget budget, double? at = null) =>
        _touchscreen.StartAsync(x, y, id, budget, at);

    public Task MoveAsync(double x, double y, object id, OperationBudget budget, double? at = null) =>
        _touchscreen.MoveAsync(x, y, id, budget, at);

    public Task EndAsync(object id, OperationBudget budget) => _touchscreen.EndAsync(id, budget);

    public Task CancelAsync(object id, OperationBudget budget) => _touchscreen.CancelAsync(id, budget);

    public Task<JsonElement?> SendTouchEventAsync(
        string type,
        IReadOnlyList<IReadOnlyDictionary<string, double>> points,
        OperationBudget budget
    ) => _touchscreen.SendAsync(type, points, budget);
}

/// <summary>
/// The tab's touchscreen, one finger, in viewport CSS pixels (upstream's <c>Touchscreen</c>). Each event carries the modifiers the keyboard holds
/// when it goes out.
/// </summary>
internal sealed class Touchscreen(TouchPageState state)
{
    /// <summary>How long after the last planned time the lift of a paced gesture is reported (upstream's <c>LIFT_MS</c>).</summary>
    private const double LiftMs = 1;

    private readonly Lock _gate = new();
    private object? _active;
    private double? _lastAt;

    public async Task StartAsync(double x, double y, object id, OperationBudget budget, double? at = null)
    {
        lock (_gate)
        {
            _active = id;
            _lastAt = at;
        }

        await SendAsync("touchStart", [new Dictionary<string, double> { ["x"] = x, ["y"] = y }], budget, at)
            .ConfigureAwait(false);
    }

    public async Task MoveAsync(double x, double y, object id, OperationBudget budget, double? at = null)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(_active, id))
            {
                return;
            }

            _lastAt = at;
        }

        await SendAsync("touchMove", [new Dictionary<string, double> { ["x"] = x, ["y"] = y }], budget, at)
            .ConfigureAwait(false);
    }

    public async Task EndAsync(object id, OperationBudget budget)
    {
        double? liftAt;
        lock (_gate)
        {
            if (!ReferenceEquals(_active, id))
            {
                return;
            }

            liftAt = _lastAt + LiftMs;
        }

        await SendAsync("touchEnd", [], budget, liftAt).ConfigureAwait(false);
        lock (_gate)
        {
            if (ReferenceEquals(_active, id))
            {
                _active = null;
            }
        }
    }

    public async Task CancelAsync(object id, OperationBudget budget)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(_active, id))
            {
                return;
            }

            _active = null;
        }

        await SendAsync("touchCancel", [], budget).ConfigureAwait(false);
    }

    public async Task<JsonElement?> SendAsync(
        string type,
        IReadOnlyList<IReadOnlyDictionary<string, double>> points,
        OperationBudget budget,
        double? at = null
    )
    {
        var session = await state.SessionAsync(budget).ConfigureAwait(false);
        var parameters = new Dictionary<string, object>
        {
            ["type"] = type,
            ["touchPoints"] = points,
            ["modifiers"] = state.ModifierMask(),
        };
        if (at is { } milliseconds && !state.Remote)
        {
            parameters["timestamp"] = milliseconds / 1000;
        }

        return await session.SendAsync("Input.dispatchTouchEvent", parameters).ConfigureAwait(false);
    }
}
