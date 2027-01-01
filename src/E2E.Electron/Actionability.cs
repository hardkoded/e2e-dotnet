// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using E2E.Engine.InPage;
using E2E.Internal;

namespace E2E.Electron;

/// <summary>A box in viewport CSS pixels. Upstream's <c>Box</c> in <c>actionability.ts</c>.</summary>
internal readonly record struct Box(double X, double Y, double Width, double Height);

/// <summary>One node an action waits on: where it is, and the deadline the wait gives up at. Upstream's <c>WaitTarget</c>.</summary>
internal record WaitTarget(
    DevTools DevTools,
    AppWindow Window,
    int BackendNodeId,
    OperationContext Operation,
    Deadline Deadline,
    TimeProvider Clock
);

/// <summary>
/// The waits before an action: until the node can take it, and for a pointer action the point to send it to. Port of upstream's
/// <c>actionability.ts</c>. .NET-only holder name: C# has no free functions.
/// </summary>
internal static class Actionability
{
    /// <summary>Why Chromium's accessibility tree leaves out a node a modal dialog or an <c>inert</c> element blocks.</summary>
    private static readonly HashSet<string> InertReasons = ["activeModalDialog", "inertElement"];

    /// <summary>
    /// Whether the node, or the label that draws a checkbox with no box, is the same in two frames in a row. The read waits for two of the
    /// window's frames, which a hidden window on Linux draws about once a second, so it can outlast the wait: one the wait's deadline cuts
    /// short learns nothing and answers with <paramref name="last"/>, the reason of the wait's last poll, or, before any poll has finished,
    /// that the window drew too few frames to show the node holding still. Either way the wait gives up with its own reason before the
    /// operation's timeout ends the step. Upstream's <c>checkStable</c>.
    /// </summary>
    public static async Task<E2E.Engine.InPage.Readiness> CheckStableAsync(WaitTarget target, string? last)
    {
        ArgumentNullException.ThrowIfNull(target);
        var cut = new Exception("the stability read outlasted the wait");
        try
        {
            async Task<E2E.Engine.InPage.Readiness> ReadAsync()
            {
                return await target
                    .DevTools.CallOnAsync<E2E.Engine.InPage.Readiness>(
                        target.Window.Page,
                        target.BackendNodeId,
                        NodeOps.CheckStable
                    )
                    .ConfigureAwait(false)
                    ?? new E2E.Engine.InPage.Readiness { Ok = false, Reason = last ?? "" };
            }

            var left = target.Deadline.Remaining(target.Clock.GetUtcNow());
            return await Time.WithTimeout(
                    ReadAsync(),
                    left > TimeSpan.FromMilliseconds(1) ? left : TimeSpan.FromMilliseconds(1),
                    () => cut
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause) when (ReferenceEquals(cause, cut))
        {
            return new E2E.Engine.InPage.Readiness
            {
                Ok = false,
                Reason = last ?? "it is not stable (its window drew no two frames in time to show it holding still)",
            };
        }
    }

    /// <summary>Waits until a page-side check passes, for actions that need no point. Gives up with the check's last reason at the deadline. Upstream's <c>waitReady</c>.</summary>
    public static async Task WaitReadyAsync(WaitTarget target, string check, params object?[] args)
    {
        ArgumentNullException.ThrowIfNull(target);
        var reason = "";
        await Time.PollConditionAsync(
                new PollConditionOptions
                {
                    Deadline = target.Deadline,
                    Clock = target.Clock,
                    Token = target.Operation.Signal,
                    Negated = false,
                    Evaluate = async () =>
                    {
                        var state = await target
                            .DevTools.CallOnAsync<E2E.Engine.InPage.Readiness>(
                                target.Window.Page,
                                target.BackendNodeId,
                                check,
                                args
                            )
                            .ConfigureAwait(false);
                        if (!state!.Ok && state.Final)
                        {
                            throw ElectronErrors.NotActionable($"the element cannot take the action: {state.Reason}");
                        }

                        if (
                            state.Ok
                            && (check == NodeOps.CheckConnected || !await BlockedAsync(target).ConfigureAwait(false))
                        )
                        {
                            return true;
                        }

                        reason = state.Ok ? "it is inert (a modal or the app blocks it)" : state.Reason ?? "";
                        return false;
                    },
                    OnTimeout = _ => ElectronErrors.NotActionable($"the element cannot take the action: {reason}"),
                }
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Waits until the node can take a pointer action, then returns the point to send it to: in the document, laid out with a box, enabled when
    /// <paramref name="enabled"/> asks, scrolled into view unless <paramref name="scroll"/> is false, its box the same in two frames in a row
    /// and still enabled then when <paramref name="stable"/> asks, and the topmost thing at its centre (or a label for it). Gives up with the
    /// last reason at the deadline. Upstream's <c>actionablePoint</c>.
    /// </summary>
    public static async Task<Point> ActionablePointAsync(
        WaitTarget target,
        bool enabled,
        bool scroll = true,
        bool stable = false,
        int? control = null
    )
    {
        ArgumentNullException.ThrowIfNull(target);
        var (devtools, window, backendNodeId) = (target.DevTools, target.Window, target.BackendNodeId);
        var session = window.Page.Session;
        string? reason = null;
        Point? point = null;
        var covered = false;

        async Task<(Point? Point, string? Reason)> Probe()
        {
            var state = await devtools
                .CallOnAsync<E2E.Engine.InPage.Readiness>(window.Page, backendNodeId, NodeOps.CheckEnabled, enabled)
                .ConfigureAwait(false);
            if (!state!.Ok)
            {
                return (null, state.Reason ?? "");
            }

            // After a read where something covered the element, it is scrolled to the window's centre, clear of sticky chrome at an edge.
            if (scroll && covered)
            {
                await devtools
                    .CallOnAsync<JsonElement>(window.Page, backendNodeId, NodeOps.ScrollIntoView)
                    .ConfigureAwait(false);
            }
            else if (scroll)
            {
                try
                {
                    await session.SendAsync("DOM.scrollIntoViewIfNeeded", new { backendNodeId }).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    await devtools
                        .CallOnAsync<JsonElement>(window.Page, backendNodeId, NodeOps.ScrollIntoView)
                        .ConfigureAwait(false);
                }
            }

            // A checkbox or radio a label draws has no box of its own: the click goes to the label, as on the web. The label is
            // scrolled into view before the waits below, so they read it where the touch finds it.
            var own = await ContentBoxAsync(target).ConfigureAwait(false);
            var fallback = scroll && own is null ? await FallbackBoxAsync(target, true).ConfigureAwait(false) : null;
            if (stable)
            {
                var still = await CheckStableAsync(target, reason).ConfigureAwait(false);
                if (!still.Ok)
                {
                    return (null, still.Reason ?? "");
                }

                // A control can turn disabled while it scrolls in or settles: it is touched only if it is still enabled at rest.
                var rested = await devtools
                    .CallOnAsync<E2E.Engine.InPage.Readiness>(window.Page, backendNodeId, NodeOps.CheckEnabled, enabled)
                    .ConfigureAwait(false);
                if (!rested!.Ok)
                {
                    return (null, rested.Reason ?? "");
                }

                if (control is { } controlId)
                {
                    var controlRested = await devtools
                        .CallOnAsync<E2E.Engine.InPage.Readiness>(window.Page, controlId, NodeOps.CheckControlEnabled)
                        .ConfigureAwait(false);
                    if (!controlRested!.Ok)
                    {
                        return (null, controlRested.Reason ?? "");
                    }
                }

                own = await ContentBoxAsync(target).ConfigureAwait(false);
                fallback = null;
            }

            var box = own ?? fallback ?? await FallbackBoxAsync(target, false).ConfigureAwait(false);
            if (box is null)
            {
                return (null, "it has no box on screen (hidden, or empty)");
            }

            // A node wider or taller than the window is clicked in the middle of the part the window shows. One that is not
            // scrolled to, in the middle of the part its scrolling ancestors show too.
            var metrics = await session.SendAsync("Page.getLayoutMetrics").ConfigureAwait(false);
            var viewport = metrics.GetProperty("cssVisualViewport");
            Box? area;
            if (scroll || own is null)
            {
                area = new Box(
                    0,
                    0,
                    viewport.GetProperty("clientWidth").GetDouble(),
                    viewport.GetProperty("clientHeight").GetDouble()
                );
            }
            else
            {
                area = await devtools.VisibleBoxAsync(window.Page, backendNodeId).ConfigureAwait(false);
            }

            var shown = area is null ? null : Clip(box.Value, area.Value);
            if (shown is null)
            {
                return (null, "it is outside the window");
            }

            var centre = Whole(
                new Point(shown.Value.X + (shown.Value.Width / 2), shown.Value.Y + (shown.Value.Height / 2))
            );
            var hit = await devtools
                .CallOnAsync<E2E.Engine.InPage.Readiness>(
                    window.Page,
                    backendNodeId,
                    NodeOps.HitTest,
                    centre.X,
                    centre.Y
                )
                .ConfigureAwait(false);
            covered = !hit!.Ok;
            return hit.Ok ? (centre, null) : (null, hit.Reason ?? "");
        }

        await Time.PollConditionAsync(
                new PollConditionOptions
                {
                    Deadline = target.Deadline,
                    Clock = target.Clock,
                    Token = target.Operation.Signal,
                    Negated = false,
                    Evaluate = async () =>
                    {
                        var found = await Probe().ConfigureAwait(false);
                        if (found.Point is null)
                        {
                            reason = found.Reason;
                            return false;
                        }

                        point = found.Point;
                        return true;
                    },
                    OnTimeout = _ =>
                        ElectronErrors.NotActionable(
                            $"the element cannot take the action: {reason ?? "it never became actionable"}"
                        ),
                }
            )
            .ConfigureAwait(false);
        return point
            ?? throw ElectronErrors.NotActionable(
                $"the element cannot take the action: {reason ?? "it never became actionable"}"
            );
    }

    /// <summary>The node's first content box with an area, in viewport CSS pixels; null when it has none. A node that is gone fails. Upstream's <c>contentBox</c>.</summary>
    public static async Task<Box?> ContentBoxAsync(WaitTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        JsonElement result;
        try
        {
            result = await target
                .Window.Page.Session.SendAsync("DOM.getContentQuads", new { backendNodeId = target.BackendNodeId })
                .ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            if (ElectronErrors.Gone().IsMatch(cause.Message))
            {
                throw;
            }

            return null;
        }

        foreach (var quad in result.GetProperty("quads").EnumerateArray())
        {
            var box = BoxOf(quad.EnumerateArray().Select(each => each.GetDouble()).ToArray());
            if (box.Width * box.Height > 0)
            {
                return box;
            }
        }

        return null;
    }

    /// <summary>Rounds a point to whole CSS pixels: Chromium truncates fractional pointer coordinates. Upstream's <c>whole</c>.</summary>
    public static Point Whole(Point point) => new(Math.Floor(point.X + 0.5), Math.Floor(point.Y + 0.5));

    /// <summary>
    /// Whether Chromium holds the node inert. It alone knows which modal dialog is on top and what a closed shadow root holds; the page-side
    /// checks read only the <c>inert</c> attributes the page can reach. Upstream's <c>blocked</c>.
    /// </summary>
    private static async Task<bool> BlockedAsync(WaitTarget target)
    {
        var result = await target
            .Window.Page.Session.SendAsync(
                "Accessibility.getPartialAXTree",
                new { backendNodeId = target.BackendNodeId, fetchRelatives = false }
            )
            .ConfigureAwait(false);
        var nodes = result.GetProperty("nodes");
        if (nodes.GetArrayLength() == 0)
        {
            return false;
        }

        return nodes[0].TryGetProperty("ignoredReasons", out var reasons)
            && reasons
                .EnumerateArray()
                .Any(reason => InertReasons.Contains(reason.GetProperty("name").GetString() ?? ""));
    }

    /// <summary>The box a node with no content box is reached through, as the page reads it. Upstream's <c>fallbackBox</c>.</summary>
    private static async Task<Box?> FallbackBoxAsync(WaitTarget target, bool scroll)
    {
        var (devtools, window, backendNodeId) = (target.DevTools, target.Window, target.BackendNodeId);
        if (scroll)
        {
            await devtools
                .CallOnAsync<JsonElement>(window.Page, backendNodeId, NodeOps.ScrollIntoViewIfNeeded, true)
                .ConfigureAwait(false);
        }

        var found = await devtools
            .CallOnAsync<StableBoxResult>(window.Page, backendNodeId, NodeOps.StableBox, false)
            .ConfigureAwait(false);
        return found?.Box is { } box ? new Box(box.X, box.Y, box.Width, box.Height) : null;
    }

    private static Box BoxOf(IReadOnlyList<double> quad)
    {
        double At(int index) => index < quad.Count ? quad[index] : 0;
        double[] xs = [At(0), At(2), At(4), At(6)];
        double[] ys = [At(1), At(3), At(5), At(7)];
        var x = xs.Min();
        var y = ys.Min();
        return new Box(x, y, xs.Max() - x, ys.Max() - y);
    }

    /// <summary>The part of a box inside <paramref name="area"/>, or null when none of it is. Upstream's <c>clip</c>.</summary>
    private static Box? Clip(Box box, Box area)
    {
        var left = Math.Max(area.X, box.X);
        var top = Math.Max(area.Y, box.Y);
        var right = Math.Min(area.X + area.Width, box.X + box.Width);
        var bottom = Math.Min(area.Y + area.Height, box.Y + box.Height);
        return right > left && bottom > top ? new Box(left, top, right - left, bottom - top) : null;
    }
}
