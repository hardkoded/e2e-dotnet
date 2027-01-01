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

    /// <summary>The scroll alignments of a covered node's probes, in turn: the first leaves Chromium's own. Upstream's <c>COVERED_ALIGNS</c>.</summary>
    private static readonly string?[] CoveredAligns = [null, .. NodeOps.RetryAligns];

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
            async Task<E2E.Engine.InPage.Readiness> ReadAsync() =>
                await HoldsStillAsync(target).ConfigureAwait(false)
                    ? new E2E.Engine.InPage.Readiness { Ok = true }
                    : new E2E.Engine.InPage.Readiness { Ok = false, Reason = "it is not stable (it is still moving)" };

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

    /// <summary>Whether the box a pointer reaches the node through is the same before and after a frame. Upstream's <c>holdsStill</c>.</summary>
    private static async Task<bool> HoldsStillAsync(WaitTarget target)
    {
        var (devtools, window, backendNodeId) = (target.DevTools, target.Window, target.BackendNodeId);
        var first = (
            await devtools
                .CallOnAsync<StableBoxResult>(window.Page, backendNodeId, NodeOps.StableBox)
                .ConfigureAwait(false)
        )!;
        if (first.Moving)
        {
            return false;
        }

        await window.Page.EvaluateAsync<JsonElement>(NodeOps.NextFrame).ConfigureAwait(false);
        var second = (
            await devtools
                .CallOnAsync<StableBoxResult>(window.Page, backendNodeId, NodeOps.StableBox)
                .ConfigureAwait(false)
        )!;
        return !second.Moving && first.Box == second.Box;
    }

    /// <summary>
    /// Whether a click at the point reaches the node: as the document sees it, or as the node's own shadow tree does. Upstream's
    /// <c>hitTest</c>.
    /// </summary>
    public static async Task<E2E.Engine.InPage.Readiness> HitTestAsync(WaitTarget target, double x, double y)
    {
        ArgumentNullException.ThrowIfNull(target);
        var (devtools, window, backendNodeId) = (target.DevTools, target.Window, target.BackendNodeId);
        var hit = (
            await devtools
                .CallOnAsync<E2E.Engine.InPage.Readiness>(window.Page, backendNodeId, NodeOps.HitTest, x, y)
                .ConfigureAwait(false)
        )!;
        return
            hit.Ok
            || await devtools
                .CallOnAsync<bool>(window.Page, backendNodeId, NodeOps.OwnTreeHit, x, y)
                .ConfigureAwait(false)
            ? new E2E.Engine.InPage.Readiness { Ok = true }
            : hit;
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
        string? reason = null;
        Point? point = null;
        var covered = false;
        var retries = 0;

        async Task<ActionableProbe> ProbeActionableAsync(bool scrolls, string? align)
        {
            object?[] args = align is null ? [enabled, scrolls] : [enabled, scrolls, align];
            return (
                await devtools
                    .CallOnAsync<ActionableProbe>(window.Page, backendNodeId, NodeOps.ProbeActionable, args)
                    .ConfigureAwait(false)
            )!;
        }

        async Task<(Point? Point, string? Reason)> Probe()
        {
            // After a read where something covered the element, it is aligned elsewhere in the window in turn, clear of sticky chrome.
            if (covered && scroll)
            {
                retries++;
            }

            var align = covered && scroll ? CoveredAligns[retries % CoveredAligns.Length] : null;
            covered = false;
            var probed = await ProbeActionableAsync(scroll, align).ConfigureAwait(false);
            if (stable && (probed.Ok || probed.Covered))
            {
                var still = await CheckStableAsync(target, reason).ConfigureAwait(false);
                if (!still.Ok)
                {
                    return (null, still.Reason ?? "");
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

                probed = await ProbeActionableAsync(false, null).ConfigureAwait(false);
            }

            if (probed.Ok)
            {
                return (Hundredths(new Point(probed.Point!.X, probed.Point.Y)), null);
            }

            if (probed.Covered)
            {
                var box = (
                    await devtools
                        .CallOnAsync<StableBoxResult>(window.Page, backendNodeId, NodeOps.StableBox, false)
                        .ConfigureAwait(false)
                )!.Box;
                var own = box is null
                    ? null
                    : await devtools
                        .CallOnAsync<LabelPointResult>(window.Page, backendNodeId, NodeOps.OwnTreePoint, box)
                        .ConfigureAwait(false);
                if (own is not null)
                {
                    return (Hundredths(new Point(own.X, own.Y)), null);
                }
            }

            covered = probed.Covered || probed.Outside;
            return (null, probed.Reason ?? "");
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

    private static Box BoxOf(IReadOnlyList<double> quad)
    {
        double At(int index) => index < quad.Count ? quad[index] : 0;
        double[] xs = [At(0), At(2), At(4), At(6)];
        double[] ys = [At(1), At(3), At(5), At(7)];
        var x = xs.Min();
        var y = ys.Min();
        return new Box(x, y, xs.Max() - x, ys.Max() - y);
    }

    private static Point Hundredths(Point point) =>
        new(Math.Truncate(point.X * 100) / 100, Math.Truncate(point.Y * 100) / 100);
}
