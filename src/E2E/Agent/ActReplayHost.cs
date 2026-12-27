// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Cache;
using E2E.Engine;
using E2E.Internal;
using E2E.Reports;
using static E2E.Agent;

namespace E2E;

public sealed partial class Agent
{
    /// <summary>
    /// The host an act replays a recording through (upstream builds it in <c>agent/step-cache.ts</c>, as <c>StepCacheHost</c>). Its actions perform one
    /// recorded action on the engine and arm the change wait its settle policy asks for, like the dispatcher's, but take no
    /// action slot and record nothing: the replay takes the slot and records the action as the recording holds it. A fresh input is filled
    /// by its pointer from the dispatcher's templates.
    /// </summary>
    private sealed class ActReplayHost(
        AttemptScope scope,
        ObservationFeed feed,
        StepAccounting budget,
        ActionDispatcher dispatcher,
        Func<ReplayToolCall, Task<ReplayToolResult>> callTool,
        CancellationToken token
    ) : IStepCacheHost, IExecutorActions
    {
        public IExecutorActions Actions => this;

        public CancellationToken Signal => token;

        public Redactor Redact => scope.Redactor;

        public TimeSpan ReplayTimeout => scope.ReplayTimeout;

        public int RemainingMs() => budget.RemainingMs();

        public TimeProvider Time => TimeProvider.System;

        public PreparedObservation? FirstActedOn => feed.FirstActedOn;

        public PreparedObservation? Latest => feed.Latest;

        public bool TraceEligible => feed.TraceEligible;

        public async Task<PreparedObservation> ObserveAsync(SettleMode mode) =>
            feed.PreparedOf(await feed.ProbeAsync(mode, token).ConfigureAwait(false));

        public async Task<PreparedObservation> ObserveAsync(
            SettleMode mode,
            RecordedTarget? target,
            ISettleClock? clock
        ) => feed.PreparedOf(await feed.ProbeAsync(mode, token, clock).ConfigureAwait(false));

        public string ScreenPathOf(PreparedObservation screen)
        {
            var origin = scope.AppOrigin;
            return CacheRoute.AppLocation(screen.Location ?? screen.Route, origin);
        }

        // The watched host settles through its own look, which this one never needs.
        public async Task SettleAsync(SettleMode mode) => await ObserveAsync(mode).ConfigureAwait(false);

        public Task<ReplayToolResult> CallToolAsync(ReplayToolCall call) => callTool(call);

        // The step records the call as this run made it, whether or not it matched the recording.
        public void CommitReplayedTool(CompletedToolCall call) => budget.Recorder.RecordToolCall(call.Tool, call);

        public bool TryReserve() => budget.TryReserve();

        public Task BeforeAsync() => dispatcher.BeforeAsync(ActionSource.Replay);

        public void MarkActing() => feed.MarkActing();

        // The points the replay last dispatched, which the next commit reports: where the recorded point landed on this screen, not the recorded one.
        private Point? _tapped;
        private (Point From, Point To)? _dragged;

        // The action as the replay dispatched it: a point action reads the point it acted at. The step still records the action as read.
        private RecordedAction Dispatched(RecordedAction action)
        {
            RecordedAction shown;
            switch (action.Kind)
            {
                case "tapAt" or "hoverAt" when _tapped is { } point:
                    shown = action.Copy();
                    // The summary names the point, so the one recorded for the old point is dropped and described afresh.
                    shown.Summary = null;
                    shown.Point = point;
                    return shown;
                case "dragAt"
                or "swipeAt" when _dragged is { } drag && action.From is not null && action.To is not null:
                    shown = action.Copy();
                    shown.Summary = null;
                    shown.From = action.From.Copy();
                    shown.From.Point = drag.From;
                    shown.To = action.To.Copy();
                    shown.To.Point = drag.To;
                    return shown;
                default:
                    return action;
            }
        }

        public Task CommitAsync(RecordedAction action)
        {
            // The step records the action as read, and templates its evidence when it finishes.
            budget.Recorder.Record(action);
            return dispatcher.NotifyAsync(Dispatched(action), ActionSource.Replay);
        }

        public Task TapAsync(
            ExecutorTarget target,
            ClickOptions? options,
            CancellationToken cancellationToken = default
        ) => ClickAsync("tap", target, options, cancellationToken);

        public Task DoubleTapAsync(
            ExecutorTarget target,
            ClickOptions? options,
            CancellationToken cancellationToken = default
        ) => ClickAsync("doubleTap", target, options, cancellationToken);

        public Task SecondaryTapAsync(
            ExecutorTarget target,
            ClickOptions? options,
            CancellationToken cancellationToken = default
        ) => ClickAsync("secondaryTap", target, options, cancellationToken);

        public Task LongPressAsync(ExecutorTarget target, CancellationToken cancellationToken = default) =>
            PerformAsync(target, new LocatorAction.LongPress(), "longPress", cancellationToken);

        public Task HoverAsync(ExecutorTarget target, CancellationToken cancellationToken = default) =>
            PerformAsync(target, new LocatorAction.Hover(), "hover", cancellationToken);

        // Upstream's dragOnto: the destination is resolved beside the source on every attempt, so both come from the same look.
        public async Task DragAsync(
            ExecutorTarget source,
            ExecutorTarget destination,
            CancellationToken cancellationToken = default
        )
        {
            var reached = await TargetedAsync(source, cancellationToken, found =>
                    scope.Target.PerformAsync(
                        found.Ref,
                        new LocatorAction.DragTo(Resolve(destination).Ref),
                        budget.ActionOperation(OperationContext.Agent, scope.ActionTimeout, cancellationToken)
                    )
                )
                .ConfigureAwait(false);
            dispatcher.ArmAfter(new RecordedAction { Kind = "drag" }, reached, replaying: true);
        }

        private Task ClickAsync(
            string kind,
            ExecutorTarget target,
            ClickOptions? options,
            CancellationToken cancellationToken
        ) =>
            PerformAsync(
                target,
                ActionDispatcher.ClickAction(
                    kind,
                    ActionDispatcher.RequireClickModifiers(options, kind, scope.EngineCapabilities)
                ),
                kind,
                cancellationToken
            );

        // A recorded secret's marker fills that secret.
        public Task TypeAsync(ExecutorTarget target, string value, CancellationToken cancellationToken = default)
        {
            return value.StartsWith("<secret:", StringComparison.Ordinal) && value.EndsWith('>')
                ? TypeSecretAsync(target, value["<secret:".Length..^1], cancellationToken, armed: null)
                : PerformAsync(target, new LocatorAction.Fill(value, false), "fill", cancellationToken);
        }

        public async Task<TypeParamResult> TypeParamAsync(
            ExecutorTarget target,
            string path,
            CancellationToken cancellationToken = default
        )
        {
            var input = dispatcher.DeclaredInput(path);
            await PerformAsync(target, new LocatorAction.Fill(input.Value, false), "fill", cancellationToken)
                .ConfigureAwait(false);
            return TypeParamResult.Filled;
        }

        public Task TypeSecretAsync(
            ExecutorTarget target,
            string secretName,
            CancellationToken cancellationToken = default
        ) => TypeSecretAsync(target, secretName, cancellationToken, armed: "<secret:" + secretName + ">");

        private async Task TypeSecretAsync(
            ExecutorTarget target,
            string secretName,
            CancellationToken cancellationToken,
            string? armed
        )
        {
            var secret = dispatcher.DeclaredSecret(secretName);
            // Recorded by stable name only; replay re-runs the full authorization (upstream's replay calls the dispatcher's typeSecret).
            // It runs before the provider is asked, for the node as it is now; a provider's value joins redaction before it is typed.
            // Authorization runs again for each attempt, on the node as a relocation found it, as the dispatcher's typeSecret does.
            await TargetedAsync(target, cancellationToken, async found =>
                {
                    var resolved = await SecretFill
                        .AuthorizeSecretFillAsync(dispatcher.PolicyHost, scope, secret, found, cancellationToken)
                        .ConfigureAwait(false);
                    await scope
                        .Target.PerformAsync(
                            found.Ref,
                            new LocatorAction.Fill(resolved.Value, true),
                            budget.ActionOperation(OperationContext.Agent, scope.ActionTimeout, cancellationToken)
                        )
                        .ConfigureAwait(false);
                })
                .ConfigureAwait(false);
            dispatcher.ArmAfter(new RecordedAction { Kind = "fill", Value = armed });
        }

        public Task ClearAsync(ExecutorTarget target, CancellationToken cancellationToken = default) =>
            PerformAsync(target, new LocatorAction.Clear(), "clear", cancellationToken);

        public async Task PressAsync(ExecutorTarget? target, string key, CancellationToken cancellationToken = default)
        {
            if (target is null)
            {
                await PressKeyAsync(key, cancellationToken).ConfigureAwait(false);
                return;
            }

            await PerformAsync(target, new LocatorAction.Press(key), "press", cancellationToken).ConfigureAwait(false);
        }

        // A recorded keyboard input goes to whatever holds focus as given: the focus it relies on is the effect of the recorded actions before it.
        public async Task TypeTextAsync(
            string value,
            TypeTextOptions? options = null,
            CancellationToken cancellationToken = default
        )
        {
            await scope
                .Target.Keyboard.TypeAsync(
                    value,
                    options?.Replace == true,
                    budget.ActionOperation(OperationContext.Agent, scope.ActionTimeout, cancellationToken)
                )
                .ConfigureAwait(false);
            dispatcher.ArmAfter(new RecordedAction { Kind = "typeText" });
        }

        public async Task PressKeyAsync(string key, CancellationToken cancellationToken = default)
        {
            // Upstream's `keyboard.press` session guard (engine/session.ts).
            Keys.RequireKey(key);
            await scope
                .Target.Keyboard.PressAsync(
                    key,
                    budget.ActionOperation(OperationContext.Agent, scope.ActionTimeout, cancellationToken)
                )
                .ConfigureAwait(false);
            dispatcher.ArmAfter(new RecordedAction { Kind = "pressKey" });
        }

        public async Task DismissKeyboardAsync(CancellationToken cancellationToken = default)
        {
            await scope
                .Target.Keyboard.DismissAsync(
                    budget.ActionOperation(OperationContext.Agent, scope.ActionTimeout, cancellationToken)
                )
                .ConfigureAwait(false);
            dispatcher.ArmAfter(new RecordedAction { Kind = "dismissKeyboard" }, replaying: true);
        }

        public Task SelectAsync(ExecutorTarget target, string value, CancellationToken cancellationToken = default) =>
            PerformAsync(target, new LocatorAction.Select(value), "select", cancellationToken);

        public Task CheckAsync(ExecutorTarget target, bool check, CancellationToken cancellationToken = default) =>
            check
                ? PerformAsync(target, new LocatorAction.Check(), "check", cancellationToken)
                : PerformAsync(target, new LocatorAction.Uncheck(), "uncheck", cancellationToken);

        // The recorded paths are authorized against the project root again, as the recording's were.
        // The replay asks first (AuthorizeUpload), before it takes the slot, and the upload spends that decision.
        private AuthorizedUpload? _authorizedUpload;

        public void AuthorizeUpload(IReadOnlyList<string> paths) =>
            _authorizedUpload = dispatcher.AuthorizeUpload(paths);

        public Task UploadAsync(
            ExecutorTarget target,
            IReadOnlyList<string> paths,
            CancellationToken cancellationToken = default
        )
        {
            var authorized = _authorizedUpload ?? dispatcher.AuthorizeUpload(paths);
            _authorizedUpload = null;
            return PerformAsync(
                target,
                new LocatorAction.SetInputFiles(authorized.Resolved),
                "upload",
                cancellationToken
            );
        }

        public Task ScrollToAsync(ExecutorTarget target, CancellationToken cancellationToken = default) =>
            PerformAsync(target, new LocatorAction.ScrollIntoView(), "scrollTo", cancellationToken);

        public async Task ScrollUntilAsync(
            string text,
            ScrollDirection direction,
            ExecutorTarget? list = null,
            CancellationToken cancellationToken = default
        )
        {
            await dispatcher.PageUntilAsync(text, direction, list, cancellationToken).ConfigureAwait(false);
            // A scroll to a text that only paged has read the screen it left, so nothing is left to change (upstream's armAfter).
            if (scope.Target.Verbs.Contains("scrollTo"))
            {
                dispatcher.ArmAfter(new RecordedAction { Kind = "scrollUntil" });
            }
        }

        public async Task ScrollAsync(
            ExecutorTarget? list,
            ScrollDirection direction,
            int times = 1,
            CancellationToken cancellationToken = default
        )
        {
            for (var repeat = 0; repeat < times; repeat++)
            {
                if (list is null)
                {
                    await scope
                        .Target.SwipeAsync(
                            new LocatorAction.Swipe(direction, Swipe.DefaultDistance, Swipe.DefaultDuration),
                            budget.ActionOperation(OperationContext.Agent, scope.ActionTimeout, cancellationToken)
                        )
                        .ConfigureAwait(false);
                }
                else
                {
                    await TargetedAsync(list, cancellationToken, found =>
                            scope.Target.PerformAsync(
                                found.Ref,
                                new LocatorAction.Swipe(direction, Swipe.DefaultDistance, Swipe.DefaultDuration),
                                budget.ActionOperation(OperationContext.Agent, scope.ActionTimeout, cancellationToken)
                            )
                        )
                        .ConfigureAwait(false);
                }

                dispatcher.ArmAfter(new RecordedAction { Kind = "scroll" });
            }
        }

        public async Task NavigateAsync(string url, CancellationToken cancellationToken = default)
        {
            ActionDispatcher.RefuseNavigateCredentials(url);
            var operation = budget.Operation(OperationContext.Agent, scope.ActionTimeout, cancellationToken);
            await (
                scope.OpensLinks
                    ? scope.Target.App.OpenLinkAsync(url.Trim(), operation)
                    : scope.Target.App.OpenAsync(url.Trim(), operation)
            ).ConfigureAwait(false);
            dispatcher.ArmAfter(new RecordedAction { Kind = "navigate" });
        }

        public async Task BackAsync(CancellationToken cancellationToken = default)
        {
            await scope
                .Target.App.BackAsync(budget.Operation(OperationContext.Agent, scope.ActionTimeout, cancellationToken))
                .ConfigureAwait(false);
            dispatcher.ArmAfter(new RecordedAction { Kind = "back" });
        }

        public async Task ResizeAsync(TraceViewport size, CancellationToken cancellationToken = default)
        {
            var viewport = Geometry.RequireViewportSize(size);
            await scope
                .Target.App.ResizeAsync(
                    new ViewportSize { Width = viewport.Width, Height = viewport.Height },
                    budget.Operation(OperationContext.Agent, scope.ActionTimeout, cancellationToken)
                )
                .ConfigureAwait(false);
            scope.Steps.AttachViewport(new StepViewport(viewport.Width, viewport.Height, 1));
            dispatcher.ArmAfter(new RecordedAction { Kind = "resize" });
        }

        public async Task SwitchTabAsync(int tab, CancellationToken cancellationToken = default)
        {
            await scope
                .Target.App.SwitchTabAsync(
                    tab - 1,
                    budget.Operation(OperationContext.Agent, scope.ActionTimeout, cancellationToken)
                )
                .ConfigureAwait(false);
            dispatcher.ArmAfter(new RecordedAction { Kind = "switchTab", Tab = tab - 1 }, replaying: true);
        }

        public async Task CloseTabAsync(int tab, CancellationToken cancellationToken = default)
        {
            await scope
                .Target.App.CloseTabAsync(
                    tab - 1,
                    budget.Operation(OperationContext.Agent, scope.ActionTimeout, cancellationToken)
                )
                .ConfigureAwait(false);
            dispatcher.ArmAfter(new RecordedAction { Kind = "closeTab" });
        }

        // A recorded bare point goes to the engine as given and arms the next look; the replay commits the action as recorded. The result's
        // prose is for a model, which a replay has none of.
        public async Task<PointTapResult> TapAtAsync(Point point, CancellationToken cancellationToken = default)
        {
            await scope
                .Target.PerformAtAsync(
                    point,
                    new PointerAction.Tap(),
                    budget.ActionOperation(OperationContext.Agent, scope.ActionTimeout, cancellationToken)
                )
                .ConfigureAwait(false);
            _tapped = point;
            dispatcher.ArmAfter(new RecordedAction { Kind = "tapAt" });
            return new PointTapResult(point, null, "");
        }

        public async Task<PointTapResult> HoverAtAsync(Point point, CancellationToken cancellationToken = default)
        {
            await scope
                .Target.PerformAtAsync(
                    point,
                    new PointerAction.Hover(),
                    budget.ActionOperation(OperationContext.Agent, scope.ActionTimeout, cancellationToken)
                )
                .ConfigureAwait(false);
            _tapped = point;
            dispatcher.ArmAfter(new RecordedAction { Kind = "hoverAt" });
            return new PointTapResult(point, null, "");
        }

        public async Task<PointDragResult> DragAtAsync(
            Point from,
            Point to,
            CancellationToken cancellationToken = default
        )
        {
            await scope
                .Target.PerformAtAsync(
                    from,
                    new PointerAction.DragTo(to),
                    budget.ActionOperation(OperationContext.Agent, scope.ActionTimeout, cancellationToken)
                )
                .ConfigureAwait(false);
            _dragged = (from, to);
            dispatcher.ArmAfter(new RecordedAction { Kind = "dragAt" });
            return new PointDragResult(from, to, null, null, "");
        }

        public async Task<PointDragResult> SwipeAtAsync(
            Point from,
            Point to,
            CancellationToken cancellationToken = default
        )
        {
            await scope
                .Target.PerformAtAsync(
                    from,
                    new PointerAction.SwipeTo(to),
                    budget.ActionOperation(OperationContext.Agent, scope.ActionTimeout, cancellationToken)
                )
                .ConfigureAwait(false);
            _dragged = (from, to);
            dispatcher.ArmAfter(new RecordedAction { Kind = "swipeAt" });
            return new PointDragResult(from, to, null, null, "");
        }

        // A replay places its points from the recording and never hit-tests one.
        public Task<PointHit> HitTestAsync(Point point, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("A replay never hit-tests a point.");

        // Upstream's feed.resolve for a replayed target, which the newest screen must still match; a target the replay did not build holds its node.
        private SemanticNode Resolve(ExecutorTarget target) =>
            target.Replay is not null
                ? feed.Resolve(target).Node
                : target.Node
                    ?? throw new InvalidOperationException("A replayed target holds the node it was found as.");

        // Upstream's replay acts through the dispatcher, so a node gone stale is found again and the action retried (its targeted loop).
        private Task<SemanticNode> TargetedAsync(
            ExecutorTarget target,
            CancellationToken cancellationToken,
            Func<SemanticNode, Task> perform
        ) => dispatcher.TargetedAsync(Resolve(target), cancellationToken, (found, _, _) => perform(found), target);

        private async Task PerformAsync(
            ExecutorTarget target,
            LocatorAction action,
            string kind,
            CancellationToken cancellationToken,
            string? value = null
        )
        {
            // Upstream's session guard (`perform` in engine/session.ts) checks a press key before the engine is asked, on a replay too.
            if (action is LocatorAction.Press press)
            {
                Keys.RequireKey(press.Key);
            }

            var reached = await TargetedAsync(target, cancellationToken, found =>
                    scope.Target.PerformAsync(
                        found.Ref,
                        action,
                        budget.ActionOperation(OperationContext.Agent, scope.ActionTimeout, cancellationToken)
                    )
                )
                .ConfigureAwait(false);
            // Upstream's replay acts through the dispatcher, whose armAfter reads the key and the node it acted on: a caret key on the focused
            // text field arms no change wait while replaying (changeWaitAfter).
            dispatcher.ArmAfter(
                new RecordedAction
                {
                    Kind = kind,
                    Value = value,
                    Key = (action as LocatorAction.Press)?.Key,
                },
                reached,
                replaying: true
            );
        }
    }
}
