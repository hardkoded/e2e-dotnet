// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Engine;
using E2E.Internal;
using static E2E.Agent;
using RelocateRules = E2E.Relocate;

namespace E2E;

/// <summary>
/// Upstream's <c>ReplayHost</c> (<c>agent/replay.ts</c>): what the replay engine needs from the act, and nothing more. The
/// members after <see cref="Redact"/> have no upstream counterpart. They carry what the port's act does around a replayed
/// action (its action slots, its recording), where upstream's dispatcher does it inside the
/// actions it hands the replay.
/// </summary>
internal interface IReplayHost
{
    /// <summary>
    /// One capture, settled as far as <paramref name="mode"/> asks: the act's own, so a replayed action never lands on a
    /// screen still reacting to the previous one.
    /// </summary>
    Task<PreparedObservation> ObserveAsync(SettleMode mode);

    /// <summary>The step's grammar. Targets are nodes of the newest observation.</summary>
    IExecutorActions Actions { get; }

    CancellationToken Signal { get; }

    Redactor Redact { get; }

    /// <summary>
    /// How long a replayed action waits for its target to show, and a look at the recorded end state before the recording's own wait
    /// starts (upstream's <c>RETRY_TIMEOUT_MS</c>, 15 s). Upstream backs off inside the step's clock.
    /// </summary>
    TimeSpan ReplayTimeout { get; }

    /// <summary>Upstream's <c>remainingMs</c>: the milliseconds left of the step's deadline.</summary>
    int RemainingMs();

    /// <summary>The clock the end wait reads and sleeps on. No upstream counterpart: upstream reads <c>Date.now()</c> and tests fake the timers.</summary>
    TimeProvider Time { get; }

    /// <summary>
    /// False once the step has seen a screen with no semantic tree (upstream's <c>traceEligible</c>): a recording may only describe a step
    /// observed with semantic evidence throughout, and a replay cannot prove its end state against pixels.
    /// </summary>
    bool TraceEligible => true;

    /// <summary>
    /// Takes one action slot. False when the step's budget is spent, and the replay hands the step over: upstream's dispatcher
    /// throws <c>STEP_BUDGET_EXHAUSTED</c> from the action instead.
    /// </summary>
    bool TryReserve();

    /// <summary>
    /// Authorizes the recorded paths of an upload against the project root, recording the decision on the step. Upstream's <c>upload</c>
    /// authorizes before the dispatcher takes the action slot, so a refused path costs no slot and calls no <c>OnBeforeAction</c> hook:
    /// the replay asks here before <see cref="TryReserve"/>, and the upload that follows spends the decision. Throws when the policy refuses.
    /// </summary>
    void AuthorizeUpload(IReadOnlyList<string> paths) { }

    /// <summary>Runs the test's <c>OnBeforeAction</c> hook for the action whose slot <see cref="TryReserve"/> just took (upstream's replay calls the dispatcher's <c>before</c>).</summary>
    Task BeforeAsync() => Task.CompletedTask;

    /// <summary>Marks the newest observation as the one the step's first action is taken on.</summary>
    void MarkActing();

    /// <summary>Records one action the replay finished, for the step's cache entry, and hands it to the test's <c>OnAction</c> hook.</summary>
    Task CommitAsync(RecordedAction action);
}

/// <summary>Upstream's <c>ReplayOptions</c>.</summary>
internal sealed class ReplayOptions
{
    /// <summary>
    /// The step's settled start capture. The first action's look reads it instead of capturing again: nothing has happened
    /// since it was taken.
    /// </summary>
    public PreparedObservation? Initial { get; init; }

    /// <summary>
    /// Upstream's <c>looksBeforeFree</c>: whether a free action takes a look first. A free action reads no screen, so without it the screen the previous
    /// action left goes unseen.
    /// </summary>
    public Func<bool>? LooksBeforeFree { get; init; }
}

/// <summary>Upstream's options of <c>verifyEndState</c>.</summary>
internal sealed class VerifyEndStateOptions
{
    /// <summary>How long the recording needed to reach its end state (<see cref="CacheEntry.EndWaitMs"/>). Null waits for nothing beyond the settling backoff.</summary>
    public int? WaitMs { get; init; }

    /// <summary>The end screen already in hand, which nothing has happened to since it was captured: the first look reads it instead of capturing again.</summary>
    public PreparedObservation? Initial { get; init; }
}

/// <summary>Upstream's <c>ReplayOutcome</c>.</summary>
internal sealed class ReplayOutcome
{
    /// <summary>True when every recorded action executed; the step self-finalizes.</summary>
    public required bool Completed { get; init; }

    /// <summary>The actions that ran. A folded scroll that ran only some of its repeats counts as one.</summary>
    public required int Executed { get; init; }

    public required int Total { get; init; }

    /// <summary>Prose summaries of the executed actions, for the hand-off notice.</summary>
    public required IReadOnlyList<string> Summaries { get; init; }

    /// <summary>Present exactly when <see cref="Completed"/> is false.</summary>
    public ReplayHandOffReason? StopReason { get; init; }

    /// <summary>The action whose commit state is unknown, on <see cref="ReplayHandOffReason.ActionUncertain"/> only.</summary>
    public string? UncertainAction { get; init; }

    /// <summary>On a <see cref="ReplayHandOffReason.Gap"/> at a typed value: the rule that made the value this run's data.</summary>
    public DerivedReason? Derived { get; init; }

    /// <summary>
    /// The redacted first line of the error that stopped the replay, on <see cref="ReplayHandOffReason.ActionFailed"/> and
    /// <see cref="ReplayHandOffReason.ActionUncertain"/>. Upstream's report does not name it; the port's cache detail does.
    /// </summary>
    public string? Detail { get; init; }
}

/// <summary>
/// Upstream's <c>agent/replay.ts</c>: zero-turn trace replay. Replays one recorded trace through the step's action grammar, with
/// no model call. Adaptive, never fatal: any reason the trace cannot finish, a gap, a target that moved, an action the live app
/// rejected, ends the replayed prefix and hands the step to the executor mid-step. Runtime hard stops rethrow untouched; they
/// are the step's truth, not a divergence.
/// </summary>
internal static class Replay
{
    /// <summary>The wait between two looks for a target, where upstream backs off on a list of delays.</summary>
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(20);

    /// <summary>
    /// The screen a look starts from: one already in hand, which nothing has happened to since it was captured, or a fresh
    /// capture settled as far as the previous action requires.
    /// </summary>
    private readonly record struct Look(PreparedObservation? InHand, SettleMode Settle);

    /// <summary>A fresh look that proves the screen holds still.</summary>
    private static readonly Look HeldStill = new(null, SettleMode.HeldStill);

    /// <summary>Replays one trace until it completes or diverges.</summary>
    public static async Task<ReplayOutcome> ReplayTrace(
        IReplayHost host,
        IReadOnlyList<RecordedAction> trace,
        ReplayOptions? options = null
    )
    {
        var summaries = new List<string>();
        var total = trace.Count;
        var token = host.Signal;

        ReplayOutcome Stop(
            ReplayHandOffReason stopReason,
            string? partial = null,
            string? detail = null,
            string? uncertainAction = null,
            DerivedReason? derived = null
        )
        {
            if (partial is not null)
            {
                summaries.Add(partial);
            }

            return new ReplayOutcome
            {
                Completed = false,
                Executed = summaries.Count,
                Total = total,
                Summaries = summaries,
                StopReason = stopReason,
                Detail = detail,
                UncertainAction = uncertainAction,
                Derived = derived,
            };
        }

        RecordedAction? previous = null;
        foreach (var action in trace)
        {
            // An earlier look (or action) lost the semantic evidence: no further recorded action can be placed or proven.
            if (!host.TraceEligible)
            {
                return Stop(ReplayHandOffReason.ActionFailed);
            }

            // A project tool ran here, and the grammar cannot reproduce it: the replay ends and the model takes over.
            if (string.Equals(action.Kind, "tool", StringComparison.Ordinal))
            {
                return Stop(ReplayHandOffReason.Gap, derived: action.Derived);
            }

            // The look before this action: the start capture serves the first one; after that, the previous action's settle
            // policy says how far a fresh capture settles.
            var look =
                previous is not null ? new Look(null, SettlePolicy.For(previous).Look)
                : options?.Initial is { } initial ? new Look(initial, SettleMode.Raw)
                : HeldStill;

            // An action with no target reads no screen, so the screen the previous action left would go unseen.
            if (
                previous is not null
                && !HasTarget(action)
                && !IsPointAction(action)
                && options?.LooksBeforeFree?.Invoke() == true
            )
            {
                await host.ObserveAsync(look.Settle).ConfigureAwait(false);
            }

            var summary = action.Summary ?? AgentActions.DescribeAction(action, Redactor.None);

            // A replayed action draws on the step's action budget like a live one. The first always fits.
            // An action with a target takes its slot once the target is found, so a lost target is a miss.
            if (
                (
                    action.Kind
                    is "back"
                        or "resize"
                        or "switchTab"
                        or "closeTab"
                        or "scroll"
                        or "scrollUntil"
                        or "press"
                        or "typeText"
                        or "pressKey"
                        or "dismissKeyboard"
                )
                && !HasTarget(action)
                && !await ReserveAsync(host).ConfigureAwait(false)
            )
            {
                return Stop(ReplayHandOffReason.ActionBudget);
            }

            // Repeats of a folded scroll done before it failed moved the screen: the outcome counts them as executed. The host
            // commits whole actions only, so the act's recording and hand-off prefix leave the partial scroll out.
            var repeated = 0;
            string? Partial() =>
                repeated == 0
                    ? null
                    : summary
                        + " ("
                        + repeated.ToString(CultureInfo.InvariantCulture)
                        + " of "
                        + (action.Times ?? 1).ToString(CultureInfo.InvariantCulture)
                        + " repeats)";
            try
            {
                // back, a viewport scroll, and a key press on the focused control target nothing, so they replay as given.
                // A scroll on a list re-finds the list before each repeat.
                switch (action.Kind)
                {
                    case "navigate":
                        if (!await ReserveAsync(host).ConfigureAwait(false))
                        {
                            return Stop(ReplayHandOffReason.ActionBudget);
                        }

                        await host.Actions.NavigateAsync(action.Url ?? "/", token).ConfigureAwait(false);
                        break;
                    case "back":
                        await host.Actions.BackAsync(token).ConfigureAwait(false);
                        break;
                    case "resize":
                        await host.Actions.ResizeAsync(action.Size!, token).ConfigureAwait(false);
                        break;
                    case "switchTab":
                        await host.Actions.SwitchTabAsync(action.Tab!.Value + 1, token).ConfigureAwait(false);
                        break;
                    case "closeTab":
                        await host.Actions.CloseTabAsync(action.Tab!.Value + 1, token).ConfigureAwait(false);
                        break;
                    case "press" when !HasTarget(action):
                        // A recording of the key with no node from before pressKey, which replays as pressKey does.
                        await host.Actions.PressAsync(null, action.Key ?? "Enter", token).ConfigureAwait(false);
                        break;
                    case "typeText":
                        // Keyboard input to whatever held focus, replayed as given: the focus it relies on is the effect of the recorded
                        // actions before it, and the end anchors decide whether it landed.
                        await host
                            .Actions.TypeTextAsync(
                                action.Value ?? "",
                                new TypeTextOptions { Replace = action.Replace == true },
                                token
                            )
                            .ConfigureAwait(false);
                        break;
                    case "pressKey":
                        await host.Actions.PressKeyAsync(action.Key ?? "Enter", token).ConfigureAwait(false);
                        break;
                    case "dismissKeyboard":
                        await host.Actions.DismissKeyboardAsync(token).ConfigureAwait(false);
                        break;
                    case "scroll" or "scrollUntil" when !TryDirection(action.Direction, out _):
                        return Stop(ReplayHandOffReason.InvalidEntry);
                    case "scroll" when !HasTarget(action):
                        // A viewport scroll relocates nothing, so each later repeat takes a settled look of its own, as the
                        // live loop did between them.
                        for (var index = 0; index < (action.Times ?? 1); index++)
                        {
                            if (index > 0)
                            {
                                await host.ObserveAsync(SettleMode.HeldStill).ConfigureAwait(false);
                            }

                            await host
                                .Actions.ScrollAsync(null, Direction(action.Direction), 1, token)
                                .ConfigureAwait(false);
                            repeated++;
                        }

                        break;
                    case "scroll":
                        // A scroll on a list is paced by the relocation before each repeat. A list that filled the screen when recorded
                        // and cannot be re-found scrolls as the viewport, which is what scrolling the main list does, for that repeat and
                        // every later one, instead of waiting out the relocation again on every repeat; a smaller region hands off.
                        var onList = true;
                        for (var index = 0; index < (action.Times ?? 1); index++)
                        {
                            SemanticNode? scrolledList = null;
                            if (onList)
                            {
                                var list = await Relocate(host, action, index == 0 ? look : HeldStill)
                                    .ConfigureAwait(false);
                                if (list.Node is null)
                                {
                                    // A list refused as the twin of the recorded one is not lost: scrolling the screen would scroll the twin.
                                    if (list.TwinLeft || !FilledTheScreen(action))
                                    {
                                        return Stop(list.Failure, Partial());
                                    }

                                    onList = false;
                                }

                                scrolledList = list.Node;
                            }
                            else if (index > 0)
                            {
                                // A viewport scroll relocates nothing, so each later repeat takes a settled look of its own, as the
                                // live loop did between them.
                                await host.ObserveAsync(SettleMode.HeldStill).ConfigureAwait(false);
                            }

                            // One slot for the whole scroll, taken once its first repeat has a place to land.
                            if (index == 0 && !await ReserveAsync(host).ConfigureAwait(false))
                            {
                                return Stop(ReplayHandOffReason.ActionBudget);
                            }

                            await host
                                .Actions.ScrollAsync(
                                    scrolledList is null ? null : new ExecutorTarget(scrolledList),
                                    Direction(action.Direction),
                                    1,
                                    token
                                )
                                .ConfigureAwait(false);
                            repeated++;
                        }

                        break;
                    case "scrollUntil":
                        var text = action.Text ?? "";
                        if (!HasTarget(action))
                        {
                            await host
                                .Actions.ScrollUntilAsync(text, Direction(action.Direction), null, token)
                                .ConfigureAwait(false);
                            break;
                        }

                        // A list that filled the screen and cannot be re-found is paged as the viewport; a smaller region hands off.
                        var scrolled = await Relocate(host, action, look).ConfigureAwait(false);
                        if (scrolled.Node is null && !FilledTheScreen(action))
                        {
                            return Stop(scrolled.Failure);
                        }

                        if (!await ReserveAsync(host).ConfigureAwait(false))
                        {
                            return Stop(ReplayHandOffReason.ActionBudget);
                        }

                        await host
                            .Actions.ScrollUntilAsync(
                                text,
                                Direction(action.Direction),
                                scrolled.Node is null ? null : new ExecutorTarget(scrolled.Node) { Recorded = action },
                                token
                            )
                            .ConfigureAwait(false);
                        break;
                    case "tapAt" or "hoverAt":
                        // A bare point, placed the way PlacePoint places one, then acted on through its point verb.
                        var placed = await PlacePoint(host, action.Point!.Value, action.Under, action.Viewport!, look)
                            .ConfigureAwait(false);
                        if (placed.Failure is { } placedFailure)
                        {
                            return Stop(placedFailure, null, placed.Why);
                        }

                        if (!await ReserveAsync(host).ConfigureAwait(false))
                        {
                            return Stop(ReplayHandOffReason.ActionBudget);
                        }

                        await (
                            action.Kind == "tapAt"
                                ? host.Actions.TapAtAsync(placed.Point, token)
                                : host.Actions.HoverAtAsync(placed.Point, token)
                        ).ConfigureAwait(false);
                        break;
                    case "drag":
                        // Both ends are re-found on one screen, so the nodes the drag joins come from the same look at the app.
                        var ends = await RelocateEnds(host, DescriptorOf(action), action.Destination, look)
                            .ConfigureAwait(false);
                        if (
                            ends?.Source?.Node is not { } dragSource
                            || ends.Destination?.Node is not { } dragDestination
                        )
                        {
                            return Stop(EndsFailure(ends));
                        }

                        host.MarkActing();
                        if (!await ReserveAsync(host).ConfigureAwait(false))
                        {
                            return Stop(ReplayHandOffReason.ActionBudget);
                        }

                        await host
                            .Actions.DragAsync(
                                new ExecutorTarget(dragSource),
                                new ExecutorTarget(dragDestination),
                                token
                            )
                            .ConfigureAwait(false);
                        break;
                    case "dragAt":
                        // Both ends are placed on one look, so a box that moved while the other end loaded is read where it is now.
                        // A stored end always holds its point: TraceRead.ReadTraceEntry makes an end that lost it a miss before a replay starts.
                        var dragPoints = await PlacePoints(host, action.From!, action.To!, action.Viewport!, look)
                            .ConfigureAwait(false);
                        if (dragPoints.Failure is { } dragFailure)
                        {
                            return Stop(dragFailure, null, dragPoints.Why);
                        }

                        if (!await ReserveAsync(host).ConfigureAwait(false))
                        {
                            return Stop(ReplayHandOffReason.ActionBudget);
                        }

                        await host.Actions.DragAtAsync(dragPoints.From, dragPoints.To, token).ConfigureAwait(false);
                        break;
                    case "swipeAt":
                        // A swipe is its start and its path: the end moves by as much as the start did, wherever it lands.
                        var swipeStart = await PlacePoint(
                                host,
                                action.From!.Point!.Value,
                                action.From.Under,
                                action.Viewport!,
                                look
                            )
                            .ConfigureAwait(false);
                        if (swipeStart.Failure is { } swipeFailure)
                        {
                            return Stop(swipeFailure, null, swipeStart.Why);
                        }

                        if (!await ReserveAsync(host).ConfigureAwait(false))
                        {
                            return Stop(ReplayHandOffReason.ActionBudget);
                        }

                        var recordedStart = action.From.Point.Value;
                        var recordedEnd = action.To!.Point!.Value;
                        await host
                            .Actions.SwipeAtAsync(
                                swipeStart.Point,
                                new Point(
                                    recordedEnd.X + swipeStart.Point.X - recordedStart.X,
                                    recordedEnd.Y + swipeStart.Point.Y - recordedStart.Y
                                ),
                                token
                            )
                            .ConfigureAwait(false);
                        break;
                    default:
                        var found = await Relocate(host, action, look).ConfigureAwait(false);
                        if (found.Node is null)
                        {
                            return Stop(found.Failure);
                        }

                        // Upstream authorizes an upload before it takes the slot, so a refused one costs no slot and runs no hook.
                        if (action is { Kind: "upload", Paths: { } uploadPaths })
                        {
                            host.AuthorizeUpload(uploadPaths);
                        }

                        if (!await ReserveAsync(host).ConfigureAwait(false))
                        {
                            return Stop(ReplayHandOffReason.ActionBudget);
                        }

                        await PerformAsync(host.Actions, new ExecutorTarget(found.Node), action, token)
                            .ConfigureAwait(false);
                        break;
                }
            }
            catch (EngineException ex)
                when (ex.Code == EngineErrorCodes.ActionMayHaveCommitted && !token.IsCancellationRequested)
            {
                // The action's input may have reached the app. The executor verifies the state before it tries anything like it again.
                return Stop(
                    ReplayHandOffReason.ActionUncertain,
                    Partial(),
                    host.Redact.Redact(FirstLine(ex.Message)),
                    summary
                );
            }
            catch (E2EException ex) when (!StepExecutors.IsRuntimeHardStop(ex) && !token.IsCancellationRequested)
            {
                // A step or test timeout cancels the token. That is the step's own end, not a stale recording.
                return Stop(ReplayHandOffReason.ActionFailed, Partial(), host.Redact.Redact(FirstLine(ex.Message)));
            }

            await host.CommitAsync(action).ConfigureAwait(false);
            summaries.Add(summary);
            previous = action;
        }

        return new ReplayOutcome
        {
            Completed = true,
            Executed = summaries.Count,
            Total = total,
            Summaries = summaries,
        };
    }

    // Takes the action's slot, then lets the test's OnBeforeAction hook see the action before it runs: upstream's runAction order.
    private static async Task<bool> ReserveAsync(IReplayHost host)
    {
        if (!host.TryReserve())
        {
            return false;
        }

        await host.BeforeAsync().ConfigureAwait(false);
        return true;
    }

    /// <summary>Whether the list a recorded scroll moved filled the screen (<see cref="CacheKeys.MainListShare"/>), so it scrolls as the viewport once it is lost.</summary>
    private static bool FilledTheScreen(RecordedAction action) => (action.Spans ?? 0) >= CacheKeys.MainListShare;

    /// <summary>Poll cadence while a replay waits for the recorded end state beyond the settling backoff.</summary>
    private static readonly TimeSpan EndWaitPoll = TimeSpan.FromSeconds(1);

    /// <summary>The step clock kept back from that wait, so a hand-off still has room to act.</summary>
    private const int EndWaitReserveMs = 20_000;

    /// <summary>Backoff between looks at the screen while it settles.</summary>
    private static readonly TimeSpan[] RetryDelays =
    [
        TimeSpan.FromMilliseconds(100),
        TimeSpan.FromMilliseconds(300),
        TimeSpan.FromMilliseconds(600),
        TimeSpan.FromSeconds(1),
        TimeSpan.FromSeconds(3),
    ];

    /// <summary>
    /// Waits for a trace's recorded end state on the live screen: <paramref name="holds"/> (the recorded delta, <c>Anchors.Mismatch</c>)
    /// must be true of one look, or the replay must not pass on its own. Waits on the settling backoff first, because the recording
    /// run's final look came seconds of model latency after its last action and a replay's comes right away: a save still in flight is
    /// a wait, not a divergence. Then it waits up to what the recording needed (<see cref="VerifyEndStateOptions.WaitMs"/>), while the
    /// step clock leaves room for a hand-off to act. A surface that cannot be observed at all is a mismatch too: the executor gets
    /// the step and judges the live state; only runtime hard stops propagate.
    /// </summary>
    public static async Task<bool> VerifyEndState(
        IReplayHost host,
        Func<PreparedObservation, bool> holds,
        VerifyEndStateOptions? options = null
    )
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(holds);
        var started = host.Time.GetUtcNow();
        try
        {
            if (
                await PollSettled(
                        host,
                        holds,
                        options?.Initial is { } initial ? new Look(initial, SettleMode.Raw) : HeldStill
                    )
                    .ConfigureAwait(false)
            )
            {
                return true;
            }

            // The settling backoff covers a slow re-render; the recorded run may have waited far longer than that for its effect, a
            // report that takes half a minute, and so does the replay, up to what the recording needed.
            var deadline =
                started
                + TimeSpan.FromMilliseconds(
                    Math.Min(options?.WaitMs ?? 0, Math.Max(0, host.RemainingMs() - EndWaitReserveMs))
                );
            while (true)
            {
                var pause = deadline - host.Time.GetUtcNow();
                if (pause <= TimeSpan.Zero)
                {
                    return false;
                }

                await Task.Delay(pause < EndWaitPoll ? pause : EndWaitPoll, host.Time, host.Signal)
                    .ConfigureAwait(false);
                var screen = await host.ObserveAsync(SettleMode.Raw).ConfigureAwait(false);
                if (!host.TraceEligible)
                {
                    return false;
                }

                if (holds(screen))
                {
                    return true;
                }
            }
        }
        catch (E2EException ex) when (!StepExecutors.IsRuntimeHardStop(ex) && !host.Signal.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>
    /// Upstream's <c>pollSettled</c> for a yes or no answer: probes the first look, then re-probes fresh raw captures on a fixed
    /// backoff until the probe holds or the wait runs out, so a screen mid-transition gets a few looks before replay gives the step up.
    /// A screen the caller already settled (the step's start capture) is read as it is.
    /// </summary>
    private static async Task<bool> PollSettled(IReplayHost host, Func<PreparedObservation, bool> probe, Look look)
    {
        var started = host.Time.GetUtcNow();
        var screen = look.InHand ?? await host.ObserveAsync(look.Settle).ConfigureAwait(false);
        for (var attempt = 0; ; attempt++)
        {
            if (!host.TraceEligible)
            {
                return false;
            }

            if (probe(screen))
            {
                return true;
            }

            // The backoff's last delay repeats until the wait runs out: the list shapes the first looks, the timeout bounds them.
            var delay = RetryDelays[Math.Min(attempt, RetryDelays.Length - 1)];
            if (
                host.Time.GetUtcNow() - started + delay > host.ReplayTimeout
                || host.RemainingMs() <= delay.TotalMilliseconds
            )
            {
                return false;
            }

            await Task.Delay(delay, host.Time, host.Signal).ConfigureAwait(false);
            screen = await host.ObserveAsync(SettleMode.Raw).ConfigureAwait(false);
        }
    }

    /// <summary>One recorded action on a node, through the grammar call of its kind.</summary>
    private static Task PerformAsync(
        IExecutorActions actions,
        ExecutorTarget target,
        RecordedAction action,
        CancellationToken token
    )
    {
        switch (action.Kind)
        {
            case "tap":
                return actions.TapAsync(target, ClickOptionsOf(action), token);
            case "doubleTap":
                return actions.DoubleTapAsync(target, ClickOptionsOf(action), token);
            case "secondaryTap":
                return actions.SecondaryTapAsync(target, ClickOptionsOf(action), token);
            case "longPress":
                return actions.LongPressAsync(target, token);
            case "hover":
                return actions.HoverAsync(target, token);
            case "fill"
                when action.Value is { } value
                    && value.StartsWith("<secret:", StringComparison.Ordinal)
                    && value.EndsWith('>'):
                return actions.TypeSecretAsync(target, value["<secret:".Length..^1], token);
            case "fill":
                return actions.TypeAsync(target, action.Value ?? "", token);
            case "press":
                return actions.PressAsync(target, action.Key ?? "Enter", token);
            case "select":
                return actions.SelectAsync(target, action.Value ?? "", token);
            case "check":
                return actions.CheckAsync(target, true, token);
            case "uncheck":
                return actions.CheckAsync(target, false, token);
            case "clear":
                return actions.ClearAsync(target, token);
            case "upload" when action.Paths is { } paths:
                return actions.UploadAsync(target, paths, token);
            case "scrollTo":
                return actions.ScrollToAsync(target, token);
            default:
                throw new AgentException("AUTOMATION_UNSUPPORTED", "Cannot replay " + action.Kind + ".");
        }
    }

    // The keys a recorded tap held, which it replays with. Null for a tap that held none.
    private static ClickOptions? ClickOptionsOf(RecordedAction action) =>
        action.Modifiers is { } names
            ? new ClickOptions
            {
                Modifiers =
                [
                    .. names.Select(name =>
                        KeyModifiers.TryParse(name, out var modifier)
                            ? modifier
                            : throw new AgentException("AUTOMATION_UNSUPPORTED", "Cannot replay modifier " + name + ".")
                    ),
                ],
            }
            : null;

    /// <summary>
    /// Upstream's <c>relocate</c> for a recorded action: re-finds the node the action named (<see cref="DescriptorOf"/>), looking again while
    /// the failure may pass.
    /// </summary>
    private static Task<Relocated> Relocate(IReplayHost host, RecordedAction action, Look look) =>
        Relocate(host, DescriptorOf(action), look);

    /// <summary>
    /// The descriptor a recorded action carries. Upstream's actions nest it as <c>target</c>; the port's carry its fields flat (.NET-only
    /// shape, see <c>TraceRecorder.ActionOf</c>), so a replay reads them back into one.
    /// </summary>
    private static RecordedTarget DescriptorOf(RecordedAction action) =>
        new()
        {
            Role = action.Role,
            Name = action.Name,
            TestId = action.TestId,
            Within = action.Within,
            // A scrollUntil's Text is the text it paged toward; its target's own text is TargetText (upstream's target.text).
            Text = action.Kind == "scrollUntil" ? action.TargetText : action.Text,
            Placeholder = action.Placeholder,
            Selector = action.Selector,
            InputPurpose = action.InputPurpose,
            Position = action.Position,
            TwinsWithoutTestId = action.TwinsWithoutTestId,
            CountedOnEarlierLook = action.CountedOnEarlierLook,
        };

    /// <summary>
    /// Upstream's <c>pollSettled</c> for a relocation: probes the first look, then fresh raw captures until the probe answers or the replay
    /// timeout runs out. The first look is the one in hand, or a capture settled as far as the previous action requires.
    /// </summary>
    private static async Task<T?> PollLooks<T>(IReplayHost host, Func<PreparedObservation, T?> probe, Look look)
        where T : class
    {
        var deadline = host.Time.GetUtcNow() + host.ReplayTimeout;
        var first = true;
        while (true)
        {
            var observation =
                first && look.InHand is { } inHand
                    ? inHand
                    : await host.ObserveAsync(first ? look.Settle : SettleMode.Raw).ConfigureAwait(false);
            first = false;
            if (probe(observation) is { } answer)
            {
                return answer;
            }

            if (host.Time.GetUtcNow() >= deadline)
            {
                return null;
            }

            await Task.Delay(RetryDelay, host.Time, host.Signal).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Upstream's <c>relocate</c>: relocates one descriptor against the settling screen, looking again while <see cref="Retryable"/> says the
    /// failure may pass. A caller that needs more of the node than its id says so in <paramref name="usable"/> (a point needs a place in the
    /// node's box, <c>PlacePoint</c>): a node listed before it is usable is still loading. Exactly one match, or the recorded position picking
    /// one of several, is the target.
    /// </summary>
    private static async Task<Relocated> Relocate(
        IReplayHost host,
        RecordedTarget descriptor,
        Look look,
        Func<Relocated, bool>? usable = null
    )
    {
        var last = new Relocated(null, ReplayHandOffReason.TargetNotFound, [], null);
        var refused = false;
        var waitingForBox = false;
        int? held = null;
        var settled = await PollLooks<Relocated>(
                host,
                observation =>
                {
                    var rank = RelocateRules.MatchedTierRank(descriptor, observation, host.Redact);
                    var result = HeldToTier(
                        RelocateRules.RelocateDescriptor(descriptor, observation, host.Redact),
                        held,
                        rank
                    );
                    held = StrongerTier(held, rank);
                    if (result is RelocationResult.Failed failed)
                    {
                        // Keep the refusal while looking for the recorded test id. Later looks can show more twins or none, and neither justifies a fallback.
                        var ambiguous = failed.Failure == RelocationFailure.TargetAmbiguous;
                        refused |= ambiguous && failed.TwinLeft;
                        // A new look-alike cannot stand in for the unique control we saw without a usable box. A twin refusal is no such
                        // look-alike: the recorded test id is gone from this look and may come back.
                        if (waitingForBox && !refused && ambiguous)
                        {
                            last = Failure(failed, observation, withScreen: false);
                            return descriptor.Position is null ? last : null;
                        }

                        var kept = refused && ambiguous ? failed with { TwinLeft = true } : failed;
                        if (ambiguous || !refused)
                        {
                            last = Failure(kept, observation);
                        }

                        return Retryable(kept, descriptor) ? null : last;
                    }

                    var found =
                        result is RelocationResult.Found hit && RelocateRules.NodeOf(observation, hit.Id) is { } node
                            ? new Relocated(node, default, [], observation)
                            : null;
                    if (found is not null && (usable?.Invoke(found) ?? true))
                    {
                        return found;
                    }

                    waitingForBox |= found is not null;
                    // The look-alikes of an earlier look no longer stand for a node this one found.
                    if (!refused)
                    {
                        last = new Relocated(null, ReplayHandOffReason.TargetNotFound, [], null);
                    }

                    return null;
                },
                look
            )
            .ConfigureAwait(false);
        if (settled?.Node is not null)
        {
            host.MarkActing();
        }

        return settled ?? last;
    }

    // A failed relocation as the replay reads it: a missing node carries nothing, an ambiguous one the look-alikes and the screen they are on.
    // An ambiguous result leaves the screen out on purpose when a unique control seen without a usable box gains a look-alike (Relocate,
    // RelocateEnds): with no screen, PlaceWithin lets the recorded point pick none of them.
    private static Relocated Failure(
        RelocationResult.Failed failed,
        PreparedObservation observation,
        bool withScreen = true
    ) =>
        failed.Failure == RelocationFailure.TargetAmbiguous
            ? new Relocated(
                null,
                ReplayHandOffReason.TargetAmbiguous,
                [
                    .. (failed.Candidates ?? [])
                        .Select(id => RelocateRules.NodeOf(observation, id))
                        .OfType<SemanticNode>(),
                ],
                withScreen ? observation : null,
                failed.TwinLeft
            )
            : new Relocated(null, ReplayHandOffReason.TargetNotFound, [], null);

    /// <summary>
    /// Upstream's <c>heldToTier</c>: holds a waiting end to the strongest tier any look matched it on (<c>MatchedTierRank</c>), found or among
    /// several: a test id a look showed holds the wait to it, even when an earlier look matched by name only. Matches on a weaker tier (the same
    /// name without the recorded test id) are controls a look told apart from it, one or several, so they are refused like twins of the recorded
    /// node: the wait keeps looking for the end and hands off at its cap. A match on the held tier or a stronger one passes as it is.
    /// </summary>
    private static RelocationResult HeldToTier(RelocationResult result, int? held, int? rank)
    {
        if (held is not { } strongest || rank is not { } current || current <= strongest)
        {
            return result;
        }

        return result switch
        {
            RelocationResult.Found found => new RelocationResult.Failed(
                RelocationFailure.TargetAmbiguous,
                [found.Id],
                true
            ),
            RelocationResult.Failed { Failure: RelocationFailure.TargetAmbiguous } failed => failed with
            {
                TwinLeft = true,
            },
            _ => result,
        };
    }

    // The stronger of a held tier rank and this look's, lower being stricter. Upstream's strongerTier.
    private static int? StrongerTier(int? held, int? rank) =>
        rank is not { } current ? held
        : held is { } strongest ? Math.Min(strongest, current)
        : current;

    /// <summary>
    /// Upstream's <c>retryable</c>: whether a failed relocation is worth another look. A missing target is: the screen may still be settling.
    /// So is ambiguity for a descriptor that recorded its position among twins: a form still rendering shows fewer of them than the recording
    /// counted, and the count catches up. So is a named match refused as a twin of the recorded node (<see cref="RelocationResult.Failed.TwinLeft"/>):
    /// the recorded test id may come back, or the count catch up, as for two of three. A count that catches up picks by order, so a twin that
    /// rendered ahead of the recorded node takes its place; that is the price of not failing a form that renders in steps. Other ambiguity never
    /// is: two matching nodes will not become one by waiting, and acting on either would be a guess.
    /// </summary>
    private static bool Retryable(RelocationResult.Failed result, RecordedTarget descriptor) =>
        result.Failure == RelocationFailure.TargetNotFound || result.TwinLeft || descriptor.Position is not null;

    // A relocation that keeps the look-alikes it found with the screen they are on, for a replay that needs boxes.
    private sealed record Relocated(
        SemanticNode? Node,
        ReplayHandOffReason Failure,
        IReadOnlyList<SemanticNode> Candidates,
        PreparedObservation? Screen,
        bool TwinLeft = false
    );

    /// <summary>Whether a recorded action acts on a bare viewport point, which takes its own look and reads its viewport.</summary>
    private static bool IsPointAction(RecordedAction action) =>
        action.Kind is "tapAt" or "hoverAt" or "dragAt" or "swipeAt";

    /// <summary>Where one recorded bare point lands on the live screen, or why it cannot (upstream's <c>placePoint</c> result).</summary>
    private readonly record struct Placed(Point Point, ReplayHandOffReason? Failure = null, string? Why = null);

    /// <summary>
    /// Upstream's <c>placePoint</c>: where one recorded bare point lands on the live screen: inside its re-found node's live box when it sat
    /// in one, else as recorded once the viewport is the recorded size. A failure names the hand-off. A node the replay cannot re-find
    /// (<c>Relocate.IsRelocatableDescriptor</c>: an anonymous container recorded without a place) places the point as no node was
    /// recorded, which is upstream's <c>pointEnd</c>.
    /// </summary>
    private static async Task<Placed> PlacePoint(
        IReplayHost host,
        Point point,
        RecordedPointPlace? within,
        TraceViewport viewport,
        Look look
    )
    {
        if (within?.Target is not { } recordedNode || !RelocateRules.IsRelocatableDescriptor(recordedNode))
        {
            var screen = look.InHand ?? await host.ObserveAsync(look.Settle).ConfigureAwait(false);
            if (screen.Kind == PreparedKind.Pixels)
            {
                return new Placed(default, ReplayHandOffReason.ActionFailed);
            }

            host.MarkActing();
            if (screen.Viewport is not { } live)
            {
                return new Placed(
                    default,
                    ReplayHandOffReason.ViewportChanged,
                    "recorded at " + Size(viewport) + ", the screen is of unknown size"
                );
            }

            if (live.Width != viewport.Width || live.Height != viewport.Height)
            {
                return new Placed(
                    default,
                    ReplayHandOffReason.ViewportChanged,
                    "recorded at " + Size(viewport) + ", the screen is " + Size(live)
                );
            }

            return new Placed(point);
        }

        var relocated = await Relocate(host, recordedNode, look, found =>
                PlaceWithin(found, within, point, viewport) is not null
            )
            .ConfigureAwait(false);
        var at = PlaceWithin(relocated, within, point, viewport);
        return at is { } placedAt
            ? new Placed(placedAt)
            : new Placed(default, relocated.Node is null ? relocated.Failure : ReplayHandOffReason.TargetNotFound);
    }

    private static string Size(TraceViewport viewport) =>
        viewport.Width.ToString(CultureInfo.InvariantCulture)
        + "x"
        + viewport.Height.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Both ends of a drag as one look found them (upstream's <c>Ends</c>), and whether an end refused as a twin is still not found on it. An
    /// endpoint refused because its group lost a control leaves its slot empty.
    /// </summary>
    private sealed record Ends(PreparedObservation Screen, Relocated? Source, Relocated? Destination, bool Refused);

    /// <summary>One end judged on one look, and whether it is worth another look.</summary>
    private sealed record Judged(Relocated Relocated, bool Wait);

    /// <summary>An end a look lists but cannot place a point in yet: not found on this look, and worth another. Upstream's <c>STILL_LOADING</c>.</summary>
    private static readonly Judged StillLoading = new(
        new Relocated(null, ReplayHandOffReason.TargetNotFound, [], null),
        true
    );

    /// <summary>Whether an end's point has a place in what a look found of it (upstream's <c>placeWithin</c> check for a drag between points).</summary>
    private sealed record EndPlaces(Func<Relocated, bool> Source, Func<Relocated, bool> Destination);

    /// <summary>
    /// Upstream's <c>relocateEnds</c>: re-finds a drag's two ends on one screen, so the nodes the drag joins come from the same look at the
    /// app, each end judged as <c>Relocate</c> judges one and the first end judged first, as before: a source still loading is waited for
    /// whatever the destination shows. An end with no descriptor (a bare point) needs no finding. Each end keeps its twin refusal on later looks,
    /// as <c>Relocate</c> does.
    /// <para>
    /// A drag between points passes <paramref name="places"/>, which says whether an end's point has a place in what a look found of it
    /// (<c>PlaceWithin</c>). An end listed before its point can be placed (mounted hidden, with no box yet, or outside the viewport) is still
    /// loading, whichever look it turns up on, and is waited for like one that is not listed. An endpoint its point picks out of look-alikes, or
    /// that is found alone, can wait for the other end.
    /// </para>
    /// <para>
    /// Nothing tells two same-named controls apart across looks: an engine may renumber its nodes, so the guard (<c>PointGroupGuard</c>) works by
    /// counts, as the <c>TwinLeft</c> refusal does. An end found alone stops the drag once a look-alike is listed beside it, shown or not, since
    /// the newcomer may sit under the recorded point. A group the point picks from stops the drag when it gains or loses a visible candidate, or
    /// when the end is re-found where its point cannot be placed. It cannot see a source and a twin that swap places at the same count; the
    /// recorded point then picks the twin, as it does among look-alikes on a single look (<c>PlaceWithin</c>). Returns the last look judged;
    /// null when no look could be read.
    /// </para>
    /// </summary>
    private static async Task<Ends?> RelocateEnds(
        IReplayHost host,
        RecordedTarget? source,
        RecordedTarget? destination,
        Look look,
        EndPlaces? places = null
    )
    {
        var refused = new HashSet<RecordedTarget>();
        Ends? latest = null;
        var guardSource = PointGroupGuard(source, places?.Source, host);
        var guardDestination = PointGroupGuard(destination, places?.Destination, host);
        var waitingForBox = new HashSet<RecordedTarget>();
        var held = new Dictionary<RecordedTarget, int>();

        Judged Judge(RecordedTarget descriptor, PreparedObservation screen)
        {
            var rank = RelocateRules.MatchedTierRank(descriptor, screen, host.Redact);
            held.TryGetValue(descriptor, out var heldRank);
            var result = HeldToTier(
                RelocateRules.RelocateDescriptor(descriptor, screen, host.Redact),
                held.ContainsKey(descriptor) ? heldRank : null,
                rank
            );
            if (StrongerTier(held.ContainsKey(descriptor) ? heldRank : null, rank) is { } strongest)
            {
                held[descriptor] = strongest;
            }

            if (result is RelocationResult.Found found)
            {
                return RelocateRules.NodeOf(screen, found.Id) is { } node
                    ? new Judged(new Relocated(node, default, [], screen), false)
                    : new Judged(new Relocated(null, ReplayHandOffReason.TargetNotFound, [], null), true);
            }

            if (result is not RelocationResult.Failed failed)
            {
                return StillLoading;
            }

            var ambiguous = failed.Failure == RelocationFailure.TargetAmbiguous;
            if (ambiguous && failed.TwinLeft)
            {
                refused.Add(descriptor);
            }

            // A twin refusal keeps looking for the recorded test id, also for an end found without a usable box.
            if (ambiguous && !refused.Contains(descriptor) && waitingForBox.Contains(descriptor))
            {
                return new Judged(Failure(failed, screen, withScreen: false), descriptor.Position is not null);
            }

            var marked = refused.Contains(descriptor) && ambiguous ? failed with { TwinLeft = true } : failed;
            return new Judged(Failure(marked, screen), Retryable(marked, descriptor));
        }

        bool Unplaced(Judged? judged, Func<Relocated, bool>? placed) =>
            placed is not null && judged?.Relocated.Node is not null && !placed(judged.Relocated);

        var settled = await PollLooks<Ends>(
                host,
                screen =>
                {
                    var listedSource = source is null ? null : Judge(source, screen);
                    var listedDestination = destination is null ? null : Judge(destination, screen);
                    var from = Unplaced(listedSource, places?.Source) ? StillLoading : listedSource;
                    var to = Unplaced(listedDestination, places?.Destination) ? StillLoading : listedDestination;
                    if (source is not null && ReferenceEquals(from, StillLoading))
                    {
                        waitingForBox.Add(source);
                    }

                    if (destination is not null && ReferenceEquals(to, StillLoading))
                    {
                        waitingForBox.Add(destination);
                    }

                    // A drop target found without a usable box that now has a look-alike, with no recorded position to pick between them.
                    var destinationLostIdentity =
                        destination is not null
                        && destination.Position is null
                        && waitingForBox.Contains(destination)
                        && !refused.Contains(destination)
                        && to?.Relocated is { Node: null, Failure: ReplayHandOffReason.TargetAmbiguous };
                    // A listed source still loading does not hold the drag past a drop target no wait can settle, as an unlisted one does.
                    var destinationUnsettled =
                        ReferenceEquals(from, StillLoading)
                        && to is { Wait: false, Relocated.Node: null }
                        && places?.Destination(to.Relocated) != true;
                    var waitingForDestination =
                        from?.Relocated.Node is null
                        && from is not null
                        && to?.Wait == true
                        && places is not null
                        && places.Source(from.Relocated)
                        && !places.Destination(to.Relocated);
                    var wait =
                        from is not null && from.Relocated.Node is null
                            ? from.Wait || waitingForDestination
                            : to?.Wait == true;
                    if (
                        destinationLostIdentity
                        || destinationUnsettled
                        || guardSource(screen, from?.Relocated, ReferenceEquals(from, StillLoading), wait)
                        || guardDestination(screen, to?.Relocated, ReferenceEquals(to, StillLoading), wait)
                    )
                    {
                        return new Ends(screen, null, null, true);
                    }

                    bool Unresolved(RecordedTarget? descriptor, Judged? judged) =>
                        descriptor is not null
                        && refused.Contains(descriptor)
                        && judged?.Relocated.Node is null
                        && judged is not null;
                    latest = new Ends(
                        screen,
                        from?.Relocated,
                        to?.Relocated,
                        Unresolved(source, from) || Unresolved(destination, to)
                    );
                    return wait ? null : latest;
                },
                look
            )
            .ConfigureAwait(false);
        return settled ?? latest;
    }

    /// <summary>
    /// Upstream's <c>pointGroupGuard</c>: once a point distinguishes twins, a later look must still contain the group it picked from, no larger
    /// and no smaller. An end found alone must stay alone: it may leave and come back while the other end loads, as a unique control does on a
    /// single look, but a look-alike listed beside it may be the one under the recorded point.
    /// </summary>
    private static Func<PreparedObservation, Relocated?, bool, bool, bool> PointGroupGuard(
        RecordedTarget? descriptor,
        Func<Relocated, bool>? places,
        IReplayHost host
    )
    {
        Func<PreparedObservation, Func<SemanticNode, bool>, int>? countGroup = null;
        var previousCount = 0;
        var startedAlone = false;
        return (screen, end, unplaced, waiting) =>
        {
            bool Placeable(SemanticNode node)
            {
                if (VisibleBox(node) is not { } box || screen.Viewport is not { } viewport)
                {
                    return false;
                }

                // The first whole pixel inside the box must still be available in this viewport.
                var first = new Point(Math.Ceiling(box.X), Math.Ceiling(box.Y));
                return Geometry.ContainsPoint(box, Geometry.ClampToViewport(first, viewport));
            }

            if (countGroup is null)
            {
                var picked =
                    end is not null && (end.Node is not null || end.Failure == ReplayHandOffReason.TargetAmbiguous);
                if (
                    !waiting
                    || descriptor is null
                    || descriptor.Position is not null
                    || !picked
                    || places is null
                    || !places(end!)
                )
                {
                    return false;
                }

                countGroup = RelocateRules.RelocationGroupCounter(descriptor, screen, host.Redact);
                if (countGroup is null)
                {
                    return false;
                }

                startedAlone = end!.Node is not null;
                previousCount = countGroup(screen, Placeable);
                return false;
            }

            // Any look-alike listed beside it, shown or not, may have taken its place; a twin refusal keeps looking for the recorded test id.
            if (startedAlone)
            {
                return end is { Node: null, Failure: ReplayHandOffReason.TargetAmbiguous, TwinLeft: false };
            }

            var count = countGroup(screen, Placeable);
            var lost = unplaced || count != previousCount;
            previousCount = count;
            return lost;
        };
    }

    // Why a drag's ends could not both be found: a twin refusal while its end is still missing, else the first end that failed.
    private static ReplayHandOffReason EndsFailure(Ends? ends)
    {
        if (ends?.Refused == true)
        {
            return ReplayHandOffReason.TargetAmbiguous;
        }

        var failed = new[] { ends?.Source, ends?.Destination }.FirstOrDefault(end =>
            end is not null && end.Node is null
        );
        return failed?.Failure ?? ReplayHandOffReason.TargetNotFound;
    }

    /// <summary>
    /// Upstream's <c>placePoints</c>: where both recorded points of a bare-point drag land, placed on one look (<c>RelocateEnds</c>), so a box
    /// that moved while the other end loaded is read where it is now. A failure names the hand-off.
    /// </summary>
    private static async Task<(Point From, Point To, ReplayHandOffReason? Failure, string? Why)> PlacePoints(
        IReplayHost host,
        RecordedPointEnd from,
        RecordedPointEnd to,
        TraceViewport viewport,
        Look look
    )
    {
        Point? Place(RecordedPointEnd end, Relocated? relocated) =>
            end.Under is null || relocated is null
                ? null
                : PlaceWithin(relocated, end.Under, end.Point!.Value, viewport);
        var ends = await RelocateEnds(
                host,
                from.Under?.Target,
                to.Under?.Target,
                look,
                new EndPlaces(
                    relocated => Place(from, relocated) is not null,
                    relocated => Place(to, relocated) is not null
                )
            )
            .ConfigureAwait(false);
        if (ends is null)
        {
            return (
                default,
                default,
                from.Under is null ? ReplayHandOffReason.ActionFailed : ReplayHandOffReason.TargetNotFound,
                null
            );
        }

        var live = ends.Screen.Viewport;
        var points = new List<Point>();
        foreach (var (end, relocated) in new[] { (from, ends.Source), (to, ends.Destination) })
        {
            if (end.Under is null)
            {
                if (live is not { } size || size.Width != viewport.Width || size.Height != viewport.Height)
                {
                    return (
                        default,
                        default,
                        ReplayHandOffReason.ViewportChanged,
                        "recorded at "
                            + Size(viewport)
                            + ", the screen is "
                            + (live is { } l ? Size(l) : "of unknown size")
                    );
                }

                points.Add(end.Point!.Value);
                continue;
            }

            if (Place(end, relocated) is not { } at)
            {
                return (
                    default,
                    default,
                    ends.Refused ? ReplayHandOffReason.TargetAmbiguous
                    : relocated is { Node: null } ? relocated.Failure
                    : ReplayHandOffReason.TargetNotFound,
                    null
                );
            }

            points.Add(at);
        }

        host.MarkActing();
        return (points[0], points[1], null, null);
    }

    /// <summary>
    /// Upstream's <c>placeWithin</c>: where a recorded point lands on the live screen: its place inside the re-found node's visible box, or
    /// among the visible look-alikes inside the one that contains the recorded point on a viewport of the recorded size. Only a visible box
    /// holds a point, as the hit test that recorded it skipped hidden nodes. The point verbs keep a point inside the viewport
    /// (<c>ClampToViewport</c>), so a box holds a point only where the kept point still lies in it: a node wholly outside the viewport would be
    /// acted on at the viewport's edge. Null when the node is gone, hidden, has no box or lies outside the viewport, or the point settles
    /// nothing: tapping the bare point could press whatever now sits there.
    /// </summary>
    private static Point? PlaceWithin(
        Relocated relocated,
        RecordedPointPlace within,
        Point point,
        TraceViewport viewport
    )
    {
        Point? Inside(BoundingBox box, TraceViewport live)
        {
            var at = new Point(box.X + within.Fx * box.Width, box.Y + within.Fy * box.Height);
            return Geometry.ContainsPoint(box, Geometry.ClampToViewport(at, live)) ? at : null;
        }

        if (relocated.Node is { } node)
        {
            return VisibleBox(node) is { } box && relocated.Screen?.Viewport is { } nodeViewport
                ? Inside(box, nodeViewport)
                : null;
        }

        // A named match refused as a twin of the recorded node is no choice to settle: the point may sit on the twin.
        if (
            relocated.Failure != ReplayHandOffReason.TargetAmbiguous
            || relocated.TwinLeft
            || relocated.Screen?.Viewport is not { } live
            || live.Width != viewport.Width
            || live.Height != viewport.Height
        )
        {
            return null;
        }

        var boxes = relocated.Candidates.Select(VisibleBox).ToList();
        var containing = boxes.OfType<BoundingBox>().Where(box => Geometry.ContainsPoint(box, point)).ToList();
        if (containing.Count == 1)
        {
            var picked = containing[0];
            if (Inside(picked, live) is not { } at)
            {
                return null;
            }

            // The pixel sent must land in the picked look-alike alone. Another one there may be drawn on top, even one whose box lies inside
            // the picked box: the tree carries no ancestry to call it a child. In an unchanged layout the pixel is the recorded point, which
            // lies in no other box.
            var kept = Geometry.ClampToViewport(at, live);
            var overlapped = boxes.Any(box =>
                box is not null && !ReferenceEquals(box, picked) && Geometry.ContainsPoint(box, kept)
            );
            return overlapped ? null : at;
        }

        // Several look-alikes hold the point and nest: a host view and the view inside it, a group inside a group, an anonymous container among
        // its kind. Whichever of them is the recorded node, the recorded point on a viewport of the recorded size names the same pixel, and it
        // is acted on as a bare point would be. Siblings that merely overlap under the point stay ambiguous and hand off.
        return containing.Count > 1 && Nested(containing) ? point : null;
    }

    // The box a recorded point can land in: the node's own, while the node shows. Upstream's visibleBox.
    private static BoundingBox? VisibleBox(SemanticNode? node) =>
        node?.States?.Hidden == true || node?.Rect is not { } rect || rect.Width <= 0 || rect.Height <= 0 ? null : rect;

    // Whether the boxes form one chain of containers, each holding the next smaller one, rather than siblings that overlap.
    private static bool Nested(List<BoundingBox> boxes)
    {
        var byArea = boxes.OrderBy(box => box.Width * box.Height).ToList();
        return byArea
            .Skip(1)
            .Select((box, index) => (Outer: box, Inner: byArea[index]))
            .All(pair =>
                pair.Inner.X >= pair.Outer.X
                && pair.Inner.Y >= pair.Outer.Y
                && pair.Inner.X + pair.Inner.Width <= pair.Outer.X + pair.Outer.Width
                && pair.Inner.Y + pair.Inner.Height <= pair.Outer.Y + pair.Outer.Height
            );
    }

    private static string FirstLine(string text)
    {
        var end = text.IndexOfAny(['\r', '\n']);
        return (end < 0 ? text : text[..end]).Trim();
    }
}
