// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using Point = E2E.MobileExperimental.Core.Point;
using Rect = E2E.MobileExperimental.Core.Rect;
using SwipeAction = E2E.Engine.LocatorAction.Swipe;
using ViewportSize = E2E.MobileExperimental.Core.ViewportSize;

namespace E2E.MobileExperimental;

/// <summary>One edge drag: how long the finger moves, and the pause before the next. Upstream's <c>EdgeDrag</c>.</summary>
internal sealed record EdgeDrag(double DurationMs, double GapMs);

/// <summary>Upstream's <c>surface-scroll.ts</c>.</summary>
internal sealed class SurfaceScroll
{
    /// <summary>Upstream's <c>LEAST_PROGRESS</c>.</summary>
    private const double LeastProgress = 0.05;

    /// <summary>Upstream's <c>SLOW_EDGE_DRAG</c>.</summary>
    private static readonly EdgeDrag s_slowEdgeDrag = new(300, 0);

    /// <summary>Upstream's <c>EDGE_DRAG</c>.</summary>
    private static readonly Dictionary<Platform, EdgeDrag> s_edgeDrag = new()
    {
        [Platform.Ios] = new EdgeDrag(60, 150),
        [Platform.Android] = new EdgeDrag(32, 0),
    };

    private readonly ISurfaceHost _host;

    public SurfaceScroll(ISurfaceHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        _host = host;
    }

    public async Task<Screen> FullScreen(EngineCall operation, InputBudget input)
    {
        var latest = _host.Settings.InteractiveSnapshots ? null : _host.Rest.Reusable;
        return latest ?? await _host.ReadScreen(operation, input).ConfigureAwait(false);
    }

    public IReadOnlyList<Drag> ScreenDrags(Screen screen, SwipeAction action)
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(action);
        var bounds = new Rect(0, 0, screen.Viewport.Width, screen.Viewport.Height);
        var container = Nodes.ScrollBoxAt(
            screen.Index,
            new Point(bounds.Width / 2, bounds.Height / 2),
            action.Direction
        );
        var region = ScrollRegion(container?.Rect ?? bounds, screen.Viewport, screen.Read, "the screen");
        return Support.SwipeDrags(region, action.Direction, action.Distance);
    }

    public async Task SwipeNode(NodeBinding target, SwipeAction action, InputBudget input, CancellationToken signal)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(input);
        var rect = Nodes.RectOf(target.Node);
        if (rect is null)
        {
            throw Support.NotActionable($"node {target.Id} has no bounds to swipe within");
        }

        var region = ScrollRegion(rect, target.Viewport, target.Read, $"node {target.Id}");
        await Pan(
                Support.SwipeDrags(region, action.Direction, action.Distance),
                action.Duration.TotalMilliseconds,
                input,
                signal
            )
            .ConfigureAwait(false);
    }

    public async Task Pan(IReadOnlyList<Drag> drags, double durationMs, InputBudget input, CancellationToken signal)
    {
        ArgumentNullException.ThrowIfNull(drags);
        ArgumentNullException.ThrowIfNull(input);
        var driver = _host.Link.RequireDriver();
        var needed = drags.Count * durationMs;
        var remaining = input.RemainingMs;
        if (!input.HasSent && needed >= remaining)
        {
            var text = string.Create(
                CultureInfo.InvariantCulture,
                $"the swipe's drags take {needed} ms, but only {Math.Max(0, Math.Floor(remaining))} ms of its timeout remain"
            );
            var shortError = new EngineException(EngineErrorCodes.OperationTimeout, text, retryable: false);
            throw new EngineException(
                EngineErrorCodes.OperationTimeout,
                $"{shortError.Message}. Nothing was sent.",
                retryable: false,
                shortError
            );
        }

        foreach (var drag in drags)
        {
            if (signal.IsCancellationRequested)
            {
                throw Errors.Cancelled("swipe cancelled");
            }

            await input
                .Swipe(
                    call =>
                        driver.Swipe(
                            new SwipeParams
                            {
                                From = new Point(drag.X, drag.Y),
                                To = new Point(drag.X + drag.Dx, drag.Y + drag.Dy),
                                DurationMs = (uint)durationMs,
                            },
                            call
                        ),
                    durationMs
                )
                .ConfigureAwait(false);
        }
    }

    public async Task Centre(NodeBinding target, EngineCall operation, InputBudget input)
    {
        await CentreDown(target, operation, input).ConfigureAwait(false);
        await CentreAcross(target, operation, input).ConfigureAwait(false);
    }

    private async Task CentreAcross(NodeBinding target, EngineCall operation, InputBudget input)
    {
        var rest = _host.Rest;
        var last = double.PositiveInfinity;
        while (true)
        {
            var screen = await FullScreen(operation, input).ConfigureAwait(false);
            var places = Screens.ScrolledTo(target, screen.Index);
            var found = places.Count > 0 ? places[0] : null;
            var foundRect = found is null ? null : Nodes.RectOf(found.Node);
            if (found is null || foundRect is null)
            {
                return;
            }

            var point = Support.CentreOf(foundRect.Value);
            var scroller = Nodes.ScrollerBeside(point, found);
            if (scroller is not null && Screens.BindNode(scroller, screen).Aim?.Blocked == Blocked.Covered)
            {
                return;
            }

            var box = scroller is null ? null : Nodes.RectOf(scroller.Node);
            Rect? region = box is null
                ? null
                : ScrollTo.Above(ScrollTo.ClipTo(box.Value, screen.Viewport), screen.Read.KeyboardTop);
            if (region is null || region.Value.Width < 1 || region.Value.Height < 1)
            {
                return;
            }

            var offset = point.X - (region.Value.X + (region.Value.Width / 2));
            if (last - Math.Abs(offset) < region.Value.Width * LeastProgress)
            {
                return;
            }

            last = Math.Abs(offset);
            await Pan(
                    Support.SwipeDrags(
                        region.Value,
                        offset > 0 ? ScrollDirection.Right : ScrollDirection.Left,
                        Math.Min(last / region.Value.Width, 1)
                    ),
                    ScrollStep.Duration.TotalMilliseconds,
                    input,
                    operation.Signal
                )
                .ConfigureAwait(false);
            rest.NoteGesture(operation);
            await rest.SettleScreen(input, operation.Signal).ConfigureAwait(false);
        }
    }

    private async Task CentreDown(NodeBinding target, EngineCall operation, InputBudget input)
    {
        var rest = _host.Rest;
        var screen = await FullScreen(operation, input).ConfigureAwait(false);
        var found = Screens.Refind(target, screen.Index);
        if (found is null)
        {
            throw GoneFromScreen(target);
        }

        var entry = Screens.BindNode(found, screen);
        var centring = CentringOf(found, screen);
        if (centring is null)
        {
            if (_host.Options.Platform == Platform.Ios && found.BehindKeyboard)
            {
                throw Support.NotActionable(Support.UnderKeyboard($"node {target.Id}"));
            }

            return;
        }

        if (centring.Drags.Count == 0 && IsInView(found, centring.Region))
        {
            return;
        }

        while (true)
        {
            var (region, drags) = (centring.Region, centring.Drags);
            var before = ScrollTo.RegionSignature(screen.Index, region);
            if (drags.Count > 0)
            {
                await Pan(drags, ScrollStep.Duration.TotalMilliseconds, input, operation.Signal).ConfigureAwait(false);
                rest.NoteGesture(operation);
                await rest.SettleScreen(input, operation.Signal).ConfigureAwait(false);
                screen = await FullScreen(operation, input).ConfigureAwait(false);
            }

            var places = Screens.ScrolledTo(entry, screen.Index);
            if (places.Any(place => IsInView(place, region)))
            {
                return;
            }

            found = places.Count > 0 ? places[0] : null;
            if (found is null && !screen.Read.Complete)
            {
                return;
            }

            centring = found is null ? null : CentringOf(found, screen);
            if (centring is null || ScrollTo.RegionSignature(screen.Index, region) == before)
            {
                throw Support.NotActionable($"node {target.Id} is still out of view after its container was scrolled");
            }
        }
    }

    private Centring? CentringOf(ProjectedNode found, Screen screen)
    {
        var options = _host.Options;
        var container = Nodes.ScrollBoxOf(found.Parent);
        var rect = Nodes.RectOf(found.Node);
        if (container is null || rect is null)
        {
            return null;
        }

        var region = ScrollTo.Above(ScrollTo.ClipTo(container.Rect, screen.Viewport), screen.Read.KeyboardTop);
        if (region.Width < 1 || region.Height < 1)
        {
            return null;
        }

        var visible = new ScrollBox(
            region,
            container.HiddenAbove || region.Y > container.Rect.Y + 1,
            container.HiddenBelow || region.Y + region.Height < container.Rect.Y + container.Rect.Height - 1,
            container.Hittable
        );
        var androidUnit = Support.MeasuresInDp(options) ? BoxUnit.Dp : BoxUnit.Px;
        var covered = container.Hittable && Screens.BindNode(found, screen).Aim?.Blocked == Blocked.Covered;
        return new Centring(
            region,
            Support.CentringDrags(
                rect.Value,
                visible,
                options.Platform == Platform.Ios ? BoxUnit.Points : androidUnit,
                covered
            )
        );
    }

    public async Task ToEdge(
        NodeBinding? entry,
        ScrollEdge edge,
        EngineCall operation,
        InputBudget input,
        bool recheck = false
    )
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(input);
        var platform = _host.Options.Platform;
        var signal = operation.Signal;
        var driver = _host.Link.RequireDriver();
        var first = await _host.ReadScreen(operation, input).ConfigureAwait(false);
        var bounds = entry is null
            ? new Rect(0, 0, first.Viewport.Width, first.Viewport.Height)
            : EdgeBounds(entry, first, recheck);
        var region = ScrollRegion(
            bounds,
            first.Viewport,
            first.Read,
            entry is null ? "the screen" : $"node {entry.Id}"
        );
        var drag = Support.DragWithin(region, ScrollTo.EdgeDirection(edge), 0.5);
        var seesFrames = _host.Link.SeesFrames;
        var (durationMs, gapMs) = seesFrames ? s_edgeDrag[platform] : s_slowEdgeDrag;
        var swipe = new SwipeParams
        {
            From = new Point(drag.X, drag.Y),
            To = new Point(drag.X + drag.Dx, drag.Y + drag.Dy),
            DurationMs = (uint)durationMs,
        };
        var shown = first;
        var clock = _host.Rest.Time;
        var device = new ToEdgeDevice(
            async count =>
            {
                for (var sent = 0; sent < count; sent++)
                {
                    if (signal.IsCancellationRequested)
                    {
                        throw Errors.Cancelled("scrollTo cancelled");
                    }

                    await input.Swipe(call => driver.Swipe(swipe, call), durationMs).ConfigureAwait(false);
                    if (gapMs > 0)
                    {
                        await Support.Sleep(gapMs, signal, clock).ConfigureAwait(false);
                    }
                }
            },
            async () =>
            {
                shown = await _host.ReadScreen(operation, input).ConfigureAwait(false);
                return Signature(shown);
            },
            () => input.RemainingMs,
            ms => Support.Sleep(ms, signal, clock),
            durationMs + gapMs,
            Math.Max(Math.Abs(drag.Dx), Math.Abs(drag.Dy)),
            platform == Platform.Ios,
            seesFrames ? new ToEdgeFrames(_host.Rest, input, () => shown, region, edge) : null
        );
        await ScrollTo.DragToEdge(device, Signature(first), clock).ConfigureAwait(false);

        string? Signature(Screen screen) =>
            screen.Read.Complete ? ScrollTo.RegionSignature(screen.Index, region) : null;
    }

    private static EngineException GoneFromScreen(NodeBinding entry) =>
        new(EngineErrorCodes.NodeStale, $"node {entry.Id} is gone from the screen; re-resolve", retryable: true);

    private static Rect ScrollRegion(Rect? bounds, ViewportSize viewport, ScreenRead read, string target)
    {
        Rect? rect = bounds is null ? null : ScrollTo.ClipTo(bounds.Value, viewport);
        if (rect is null || rect.Value.Width < 1 || rect.Value.Height < 1)
        {
            throw Support.NotActionable($"{target} has no bounds on screen to scroll within");
        }

        var region = ScrollTo.Above(rect.Value, read.KeyboardTop);
        if (region.Height < 1)
        {
            throw Support.NotActionable($"the soft keyboard covers {target}; dismiss it first");
        }

        return region;
    }

    private static Rect? EdgeBounds(NodeBinding entry, Screen screen, bool recheck)
    {
        var found = Screens.Refind(entry, screen.Index);
        if (found is null)
        {
            throw GoneFromScreen(entry);
        }

        var unchanged =
            screen.Read.Complete
            && screen.Read.Layout == entry.Read.Layout
            && screen.Read.KeyboardVisible == entry.Read.KeyboardVisible
            && Support.SameRect(Nodes.RectOf(found.Node), Nodes.RectOf(entry.Node));
        if (recheck && !unchanged)
        {
            throw new EngineException(
                EngineErrorCodes.NodeStale,
                "the screen changed after the transition check; re-resolve",
                retryable: true
            );
        }

        return Nodes.RectOf(found.Node);
    }

    private static bool IsInView(ProjectedNode node, Rect region)
    {
        var rect = Nodes.RectOf(node.Node);
        return rect is not null
            && rect.Value.Y + rect.Value.Height > region.Y
            && rect.Value.Y < region.Y + region.Height;
    }

    private sealed record Centring(Rect Region, IReadOnlyList<Drag> Drags);

    private sealed class ToEdgeDevice(
        Func<int, Task> drag,
        Func<Task<string?>> read,
        Func<double> remainingMs,
        Func<double, Task> wait,
        double holdMs,
        double dragLength,
        bool springs,
        IEdgeFrames? frames
    ) : IEdgeDevice
    {
        public double HoldMs => holdMs;

        public double DragLength => dragLength;

        public bool Springs => springs;

        public IEdgeFrames? Frames => frames;

        public Task Drag(int count) => drag(count);

        public Task<string?> Read() => read();

        public double RemainingMs() => remainingMs();

        public Task Wait(double ms) => wait(ms);
    }

    private sealed class ToEdgeFrames(
        ScreenRest rest,
        InputBudget input,
        Func<Screen> shown,
        Rect region,
        ScrollEdge edge
    ) : IEdgeFrames
    {
        public Task<bool> CameToRest(double limitMs) => rest.CameToRestAtEdge(limitMs, input);

        public bool? ShowsEdge() => ScrollTo.ShowsEdge(shown().Index, region, edge);
    }
}
