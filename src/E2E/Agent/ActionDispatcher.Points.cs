// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Cache;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

// The point verbs of upstream's action dispatcher (agent/action-dispatcher.ts): tapAt, hoverAt, dragAt, swipeAt, and hitTest.
internal sealed partial class ActionDispatcher
{
    public Task<PointHit> HitTestAsync(Point point, CancellationToken cancellationToken = default)
    {
        Geometry.RequireFinitePoint(point, "hitTest");
        // Resolved in queue order, so a batched turn reads each point against the screen its earlier actions left.
        return _accounting.Queue.RunAsync(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var observation = RequireLatest();
            var clamped = Geometry.ClampToViewport(point, ViewportOf(observation));
            // The control is reported whatever the engine can do with it: the verb the executor calls next is gated on its own action kind.
            var hit = PointTap.HitTest(observation, clamped);
            return Task.FromResult(
                new PointHit(
                    clamped,
                    hit.Control is null ? null : new ExecutorTarget(hit.Control),
                    hit.Under is null ? null : new ExecutorTarget(hit.Under),
                    PointTap.DescribePointHit(clamped, hit.Control, hit.Under, Prose())
                )
            );
        });
    }

    public Task<PointTapResult> TapAtAsync(Point point, CancellationToken cancellationToken = default) =>
        PointVerbAsync("tapAt", point, cancellationToken);

    public Task<PointTapResult> HoverAtAsync(Point point, CancellationToken cancellationToken = default) =>
        PointVerbAsync("hoverAt", point, cancellationToken);

    // Upstream's pointVerb: taps or hovers one viewport point in queue order against the newest observation. The engine gets the bare point,
    // where the model aimed, and the trace keeps it inside the node under it. An engine that takes no bare point gets the listed, enabled
    // control containing it, acted on by its id. The point is clamped to the viewport first, so one placed off the edge lands on the edge
    // rather than failing the engine.
    private Task<PointTapResult> PointVerbAsync(string verb, Point point, CancellationToken cancellationToken)
    {
        Geometry.RequireFinitePoint(point, verb);
        var nodeVerb = PointTap.PointVerbs[verb].Node;
        return _accounting.Queue.RunAsync(async () =>
        {
            var observation = RequireLatest();
            var viewport = ViewportOf(observation);
            var clamped = Geometry.ClampToViewport(point, viewport);
            var hit = PointTap.HitTest(observation, clamped);
            // A tap by id lands on the control's center, not where the model aimed: only an engine without the bare point gets it, and
            // only when it takes the node verb.
            var bare = TakesBarePoint(verb);
            var control = hit.Control is not null && !bare && TakesNodeVerb(nodeVerb) ? hit.Control : null;
            var summary = PointTap.DescribePointAction(
                verb,
                clamped,
                hit.Control,
                hit.Under,
                control is not null,
                Prose()
            );
            if (control is not null)
            {
                var target = new ExecutorTarget(control);
                await RunNowAsync(nodeVerb, token => ByIdAsync(control, nodeVerb, token), cancellationToken)
                    .ConfigureAwait(false);
                return new PointTapResult(clamped, target, summary);
            }

            if (!bare)
            {
                throw new TestException(
                    "UNSUPPORTED_CAPABILITY",
                    "the point ("
                        + Num(clamped.X)
                        + ", "
                        + Num(clamped.Y)
                        + ") is on nothing the screen lists and this engine "
                        + nodeVerb
                        + "s listed nodes only; "
                        + nodeVerb
                        + " a node by id instead"
                );
            }

            var placed = Placed(observation, hit.Under, clamped);
            await RunNowAsync(
                    verb,
                    async token =>
                    {
                        await _scope
                            .Target.PerformAtAsync(
                                clamped,
                                nodeVerb == "tap" ? new PointerAction.Tap() : new PointerAction.Hover(),
                                _accounting.ActionOperation(OperationContext.Agent, _scope.ActionTimeout, token)
                            )
                            .ConfigureAwait(false);
                        await CommitAsync(verb, placed, viewport).ConfigureAwait(false);
                    },
                    cancellationToken
                )
                .ConfigureAwait(false);
            return new PointTapResult(clamped, hit.Control is null ? null : new ExecutorTarget(hit.Control), summary);
        });
    }

    public Task<PointDragResult> DragAtAsync(Point from, Point to, CancellationToken cancellationToken = default) =>
        PointPathAsync("dragAt", from, to, cancellationToken);

    public Task<PointDragResult> SwipeAtAsync(Point from, Point to, CancellationToken cancellationToken = default) =>
        PointPathAsync("swipeAt", from, to, cancellationToken);

    // Upstream's pointPath: drags or swipes between two points in queue order against the newest observation, the way a point verb taps one.
    // The engine gets the bare points through its dragTo or swipeTo pointer kind, where the model aimed, and the trace keeps each inside the
    // node under it. A drag on an engine that takes no bare drag gets the two different listed, enabled controls holding the ends, joined by
    // id like drag; a swipe has no node form. Both points are clamped to the viewport first.
    private Task<PointDragResult> PointPathAsync(string verb, Point from, Point to, CancellationToken cancellationToken)
    {
        Geometry.RequireFinitePoint(from, verb);
        Geometry.RequireFinitePoint(to, verb);
        return _accounting.Queue.RunAsync(async () =>
        {
            var observation = RequireLatest();
            var viewport = ViewportOf(observation);
            var start = Geometry.ClampToViewport(from, viewport);
            var end = Geometry.ClampToViewport(to, viewport);
            var fromHit = PointTap.HitTest(observation, start);
            var toHit = PointTap.HitTest(observation, end);
            // A drag by id runs between the controls' centers, not where the model aimed: only an engine without the bare drag gets it, and
            // only between two different controls, since a node dragged onto itself does nothing.
            var byId =
                verb == "dragAt"
                && !TakesBarePoint("dragAt")
                && TakesNodeVerb("drag")
                && fromHit.Control is not null
                && toHit.Control is not null
                && fromHit.Control.Ref.Id != toHit.Control.Ref.Id;
            var summary = PointTap.DescribePointDrag(
                verb == "dragAt" ? "Dragged" : "Swiped",
                start,
                end,
                fromHit.Control,
                toHit.Control,
                fromHit.Under,
                toHit.Under,
                byId,
                Prose()
            );
            if (byId)
            {
                var source = new ExecutorTarget(fromHit.Control!);
                var destination = new ExecutorTarget(toHit.Control!);
                await RunNowAsync("dragTo", token => DragOntoAsync(source, destination, token), cancellationToken)
                    .ConfigureAwait(false);
                return new PointDragResult(start, end, source, destination, summary);
            }

            if (!TakesBarePoint(verb))
            {
                var path =
                    "from (" + Num(start.X) + ", " + Num(start.Y) + ") to (" + Num(end.X) + ", " + Num(end.Y) + ")";
                throw new TestException(
                    "UNSUPPORTED_CAPABILITY",
                    verb == "dragAt"
                        ? "the drag "
                            + path
                            + " does not join two different controls the screen lists and this engine drags listed nodes only; drag a node onto another by id instead"
                        : "this engine takes no swipe between two points, so the swipe "
                            + path
                            + " was not sent; scroll the viewport or a listed node instead"
                );
            }

            var placedFrom = Placed(observation, fromHit.Under, start);
            var placedTo = Placed(observation, toHit.Under, end);
            await RunNowAsync(
                    verb,
                    async token =>
                    {
                        await _scope
                            .Target.PerformAtAsync(
                                start,
                                verb == "dragAt" ? new PointerAction.DragTo(end) : new PointerAction.SwipeTo(end),
                                _accounting.ActionOperation(OperationContext.Agent, _scope.ActionTimeout, token)
                            )
                            .ConfigureAwait(false);
                        await CommitAsync(verb, placedFrom, placedTo, viewport).ConfigureAwait(false);
                    },
                    cancellationToken
                )
                .ConfigureAwait(false);
            return new PointDragResult(
                start,
                end,
                fromHit.Control is null ? null : new ExecutorTarget(fromHit.Control),
                toHit.Control is null ? null : new ExecutorTarget(toHit.Control),
                summary
            );
        });
    }

    // The tap or hover of a listed control by its id, for an engine without the bare point: the node verb of upstream's pointVerb.
    private async Task ByIdAsync(SemanticNode control, string nodeVerb, CancellationToken token)
    {
        if (nodeVerb == "hover")
        {
            var hovered = await TargetedAsync(control, new LocatorAction.Hover(), token).ConfigureAwait(false);
            await CommitAsync("hover", hovered).ConfigureAwait(false);
            return;
        }

        var node = await TargetedAsync(control, ClickAction("tap", null), token).ConfigureAwait(false);
        await CommitAsync(Target(node, "tap", PlacementOf(node))).ConfigureAwait(false);
    }

    // Upstream's `verbs.has(nodeVerb)`: whether the engine takes the node verb a point verb falls back to, by the locator action kind it declares.
    private bool TakesNodeVerb(string nodeVerb) =>
        _scope.ActionKinds?.Contains(nodeVerb == "drag" ? "dragTo" : nodeVerb) == true;

    // Whether the engine declared the pointer kind a point verb needs: upstream's `verbs.has('tapAt')`, `hoverAt`, `dragAt`, and `swipeAt`.
    private bool TakesBarePoint(string verb)
    {
        var kind = verb switch
        {
            "tapAt" => "tap",
            "hoverAt" => "hover",
            "swipeAt" => "swipeTo",
            _ => "dragTo",
        };
        return _scope.Target.PointerActions.Contains(kind);
    }

    // Upstream's requireLatest: the newest observation, which an action addresses; before the first look there is nothing to address.
    private PreparedObservation RequireLatest() =>
        _feed.Latest
        ?? throw new TestException("LOCATOR_NOT_FOUND", "no observation has been captured yet; observe before acting");

    // The viewport a point is placed in. An engine that reports none cannot place one.
    private static TraceViewport ViewportOf(PreparedObservation observation) =>
        observation.Viewport
        ?? throw new TestException(
            "UNSUPPORTED_CAPABILITY",
            "this engine reports no viewport size, so a point cannot be placed on it"
        );

    // How point results name nodes: by the line of the screen the model holds.
    private PointTap.NodeProse Prose() =>
        node => SnapshotText.FormatNode(node, 0, _scope.Redactor, _scope.AppOrigin).TrimStart();

    // Upstream's traceHandle: the listed node whose box contained the point, with where that node sat (its container key and twin position), for the recorder's
    // withinOf to place the point inside its box, so replay can follow the node when the layout shifts. Nothing for a screen without a tree.
    // The port's tree has no single root that stands for the page (it lists the page's top-level nodes), so upstream's skip of the root has
    // nothing to skip.
    private PlacedPoint Placed(PreparedObservation observation, SemanticNode? under, Point point)
    {
        if (under is null || observation.Kind == PreparedKind.Pixels)
        {
            return new PlacedPoint(point);
        }

        var placement = PlacementOf(under);
        return new PlacedPoint(
            point,
            under,
            placement.Within,
            placement.Position,
            placement.TwinsWithoutTestId,
            placement.CountedOnEarlierLook,
            placement.IdScope
        );
    }

    private static string Num(double value) => value.ToString("R", CultureInfo.InvariantCulture);
}
