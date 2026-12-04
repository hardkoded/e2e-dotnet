// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Electron.InPage;
using E2E.Engine;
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
                            .DevTools.CallOnAsync<InPage.Readiness>(
                                target.Window.Page,
                                target.BackendNodeId,
                                check,
                                args
                            )
                            .ConfigureAwait(false);
                        if (
                            state!.Ok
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
    /// <paramref name="enabled"/> asks, scrolled into view, and the topmost thing at its centre (or a label for it). Gives up with the last reason
    /// at the deadline. Upstream's <c>actionablePoint</c>.
    /// </summary>
    public static async Task<Point> ActionablePointAsync(WaitTarget target, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(target);
        var (devtools, window, backendNodeId) = (target.DevTools, target.Window, target.BackendNodeId);
        var session = window.Page.Session;
        var reason = "it never became actionable";
        Point? point = null;
        var covered = false;

        async Task<(Point? Point, string? Reason)> Probe()
        {
            var state = await devtools
                .CallOnAsync<InPage.Readiness>(window.Page, backendNodeId, NodeOps.CheckEnabled, enabled)
                .ConfigureAwait(false);
            if (!state!.Ok)
            {
                return (null, state.Reason ?? "");
            }

            // After a read where something covered the element, it is scrolled to the window's centre, clear of sticky chrome at an edge.
            if (covered)
            {
                await devtools
                    .CallOnAsync<JsonElement>(window.Page, backendNodeId, NodeOps.ScrollIntoView)
                    .ConfigureAwait(false);
            }
            else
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

            // A checkbox or radio a label draws has no box of its own: the click goes to the label, as on the web.
            var box = await ContentBoxAsync(target).ConfigureAwait(false)
                ?? PointBox(
                    await devtools
                        .CallOnAsync<LabelPointResult?>(window.Page, backendNodeId, NodeOps.LabelPoint)
                        .ConfigureAwait(false)
                );
            if (box is null)
            {
                return (null, "it has no box on screen (hidden, or empty)");
            }

            // A node wider or taller than the window is clicked in the middle of the part the window shows.
            var metrics = await session.SendAsync("Page.getLayoutMetrics").ConfigureAwait(false);
            var viewport = metrics.GetProperty("cssVisualViewport");
            var shown = Clip(
                box.Value,
                viewport.GetProperty("clientWidth").GetDouble(),
                viewport.GetProperty("clientHeight").GetDouble()
            );
            if (shown is null)
            {
                return (null, "it is outside the window");
            }

            var centre = Whole(
                new Point(shown.Value.X + (shown.Value.Width / 2), shown.Value.Y + (shown.Value.Height / 2))
            );
            var hit = await devtools
                .CallOnAsync<InPage.Readiness>(window.Page, backendNodeId, NodeOps.HitTest, centre.X, centre.Y)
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
                            reason = found.Reason ?? reason;
                            return false;
                        }

                        point = found.Point;
                        return true;
                    },
                    OnTimeout = _ => ElectronErrors.NotActionable($"the element cannot take the action: {reason}"),
                }
            )
            .ConfigureAwait(false);
        return point ?? throw ElectronErrors.NotActionable($"the element cannot take the action: {reason}");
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

    /// <summary>A point as the one-pixel box around it, so it clips and centres as any box does. Upstream's <c>pointBox</c>.</summary>
    private static Box? PointBox(LabelPointResult? point) =>
        point is null ? null : new Box(point.X - 0.5, point.Y - 0.5, 1, 1);

    private static Box BoxOf(IReadOnlyList<double> quad)
    {
        double At(int index) => index < quad.Count ? quad[index] : 0;
        double[] xs = [At(0), At(2), At(4), At(6)];
        double[] ys = [At(1), At(3), At(5), At(7)];
        var x = xs.Min();
        var y = ys.Min();
        return new Box(x, y, xs.Max() - x, ys.Max() - y);
    }

    /// <summary>The part of a box inside a viewport of the given size, or null when none of it is.</summary>
    private static Box? Clip(Box box, double width, double height)
    {
        var left = Math.Max(0, box.X);
        var top = Math.Max(0, box.Y);
        var right = Math.Min(width, box.X + box.Width);
        var bottom = Math.Min(height, box.Y + box.Height);
        return right > left && bottom > top ? new Box(left, top, right - left, bottom - top) : null;
    }
}
