// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json.Nodes;
using E2E.Cache;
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

    /// <summary>
    /// Upstream's <c>observe(mode, target, clock)</c>: a capture bounded by the replay's <paramref name="clock"/>, for a
    /// target's wait or the recorded-path check. A host that ignores the clock is still a valid host (.NET-only default).
    /// </summary>
    Task<PreparedObservation> ObserveAsync(SettleMode mode, RecordedTarget? target, ISettleClock? clock) =>
        ObserveAsync(mode);

    /// <summary>Where a screen is, as the replay's recorded-path check compares it (upstream's ObservedScreen.path).</summary>
    string ScreenPathOf(PreparedObservation screen) => CacheRoute.AppLocation(screen.Location ?? screen.Route, null);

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

    /// <summary>
    /// Upstream's <c>settle</c>: waits for the screen to settle as <paramref name="mode"/> asks before a project tool runs. Not one of the screens
    /// the replay saw on its way to the end state: the end check measures its evidence from those.
    /// </summary>
    Task SettleAsync(SettleMode mode);

    /// <summary>Upstream's <c>callTool</c>: runs a recorded project tool again.</summary>
    Task<ReplayToolResult> CallToolAsync(ReplayToolCall call);

    /// <summary>Upstream's <c>commitReplayedTool</c>: records a project-tool call the replay ran and whose output has a digest, whether or not it matched the recording.</summary>
    void CommitReplayedTool(CompletedToolCall call);

    /// <summary>Marks the newest observation as the one the step's first action is taken on.</summary>
    void MarkActing();

    /// <summary>Records one action the replay finished, for the step's cache entry, and hands it to the test's <c>OnAction</c> hook.</summary>
    Task CommitAsync(RecordedAction action);
}

/// <summary>Upstream's <c>SettleClock</c> (<c>agent/observation.ts</c>): how much time a replay capture has, and the cancel signal that ends it.</summary>
internal interface ISettleClock
{
    int RemainingMs();

    CancellationToken Signal { get; }
}

/// <summary>Upstream's <c>ReplayGuardError</c>: the outcome guard stopped the replay, and which hand-off reason that is.</summary>
internal sealed class ReplayGuardError(string message, ReplayHandOffReason reason = ReplayHandOffReason.EndMismatch)
    : Exception(message)
{
    public ReplayHandOffReason Reason { get; } = reason;

    /// <summary>True when the guard fired while an action was in flight, so the replay stops before that action completes.</summary>
    public bool MidAction { get; set; }
}

/// <summary>What an end-state check answers for one screen: keep waiting, the end state holds, or reject it at once.</summary>
internal enum ScreenHold
{
    Wait,
    Holds,
    Reject,
}

/// <summary>Upstream's <c>ReplayToolCall</c>: one recorded read-only project-tool call handed to the host during replay.</summary>
/// <param name="Name">The tool's name.</param>
/// <param name="Input">The input as recorded, expanded with this call's params.</param>
internal sealed record ReplayToolCall(string Name, JsonNode Input);

/// <summary>What <see cref="ReplayToolResult"/> says of a replayed call.</summary>
internal enum ReplayToolStatus
{
    /// <summary>The call returned output as plain JSON.</summary>
    Ok,

    /// <summary>The call's output cannot be stored: it is this run's data.</summary>
    Gap,

    /// <summary>The tool no longer runs as recorded: gone, renamed, mutating, or with a schema that no longer takes the recorded input, which a recording made now would not hold.</summary>
    Failed,
}

/// <summary>
/// Upstream's <c>ReplayToolResult</c>: what the host returned from replaying one recorded call: its output as plain JSON, or why the call
/// cannot replay.
/// </summary>
internal sealed record ReplayToolResult(ReplayToolStatus Status, JsonNode? Output = null, string? Why = null);

/// <summary>Upstream's <c>ReplayOutcome.toolStop</c> kinds: how a read-only tool call stopped a replay.</summary>
internal enum ToolStopKind
{
    /// <summary>The tool returned other output than recorded.</summary>
    Changed,

    /// <summary>The tool threw.</summary>
    Threw,

    /// <summary>The tool's output holds a secret or cannot be cached.</summary>
    Uncacheable,
}

/// <summary>Upstream's <c>ReplayOutcome.toolStop</c>: the tool a replay stopped at, and how.</summary>
internal sealed record ToolStop(string Tool, ToolStopKind Kind);

/// <summary>Upstream's <c>ReplayOptions</c>.</summary>
internal sealed class ReplayOptions
{
    /// <summary>
    /// The step's settled start capture. The first action's look reads it instead of capturing again: nothing has happened
    /// since it was taken.
    /// </summary>
    public PreparedObservation? Initial { get; init; }

    /// <summary>Upstream's <c>trace.startPath</c>: where the recording began, so an action recorded there follows the live start screen.</summary>
    public string? StartPath { get; init; }

    /// <summary>Upstream's <c>beforeAction</c>: notified before each recorded action runs, for the outcome guard's alert state.</summary>
    public Action<RecordedAction, int>? BeforeAction { get; init; }
}

/// <summary>Upstream's <c>ReplayOutcome</c>.</summary>
internal sealed class ReplayOutcome
{
    /// <summary>True when every recorded action executed; the step self-finalizes.</summary>
    public required bool Completed { get; init; }

    /// <summary>The actions that ran. A folded scroll that ran only some of its repeats counts as one.</summary>
    public required int Executed { get; init; }

    public required int Total { get; init; }

    /// <summary>Prose summaries of the executed actions, for the hand-off notice, one per recorded action from the first.</summary>
    public required IReadOnlyList<string> Summaries { get; init; }

    /// <summary>What each read-only tool call the replay ran returned this run, by its place in <see cref="Summaries"/>.</summary>
    public IReadOnlyDictionary<int, JsonNode?> ToolOutputs { get; init; } = new Dictionary<int, JsonNode?>();

    /// <summary>On a <see cref="ReplayHandOffReason.Gap"/> at a read-only project-tool call: the tool, and whether it returned other output than recorded, threw, or cannot replay, since its output holds a secret or cannot be cached.</summary>
    public ToolStop? ToolStop { get; init; }

    /// <summary>The zero-based place of the recorded action the replay stopped at (upstream's <c>stoppedAt.index</c>, one-based there); the count of actions on a completed replay.</summary>
    public int StoppedIndex { get; init; }

    /// <summary>Present exactly when <see cref="Completed"/> is false.</summary>
    public ReplayHandOffReason? StopReason { get; init; }

    /// <summary>The action whose commit state is unknown, on <see cref="ReplayHandOffReason.ActionUncertain"/> only.</summary>
    public string? UncertainAction { get; init; }

    /// <summary>Upstream's <c>stoppedMidAction</c>: the guard stopped the replay while an action was in flight.</summary>
    public bool StoppedMidAction { get; init; }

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
    /// <summary>The answer of a yes-or-no probe in <see cref="PollSettled{T}"/>: upstream returns <c>true</c> where the probe holds (.NET-only: a reference answer).</summary>
    private static readonly object Held = new();

    /// <summary>A probe that rejected the screen, which ends <see cref="VerifyEndState"/> at once rather than polling again.</summary>
    private static readonly object Rejected = new();

    /// <summary>
    /// The screen a look starts from: one already in hand, which nothing has happened to since it was captured, or a fresh
    /// capture settled as far as the previous action requires.
    /// </summary>
    private readonly record struct Look(PreparedObservation? InHand, SettleMode Settle, string? OnPath = null);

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
        var toolOutputs = new Dictionary<int, JsonNode?>();
        var current = 0;
        var total = trace.Count;
        var token = host.Signal;

        ReplayOutcome Stop(
            ReplayHandOffReason stopReason,
            string? partial = null,
            string? detail = null,
            string? uncertainAction = null,
            DerivedReason? derived = null,
            ToolStop? toolStop = null,
            bool stoppedMidAction = false
        )
        {
            var executed = summaries.Count;
            if (partial is not null)
            {
                summaries.Add(partial);
            }

            return new ReplayOutcome
            {
                Completed = false,
                Executed = executed,
                Total = total,
                Summaries = summaries,
                ToolOutputs = toolOutputs,
                StoppedIndex = current,
                StopReason = stopReason,
                Detail = detail,
                UncertainAction = uncertainAction,
                StoppedMidAction = stoppedMidAction,
                Derived = derived,
                ToolStop = toolStop,
            };
        }

        RecordedAction? previous = null;
        // The start capture serves the first action's look, until a tool runs: it took as long as it took.
        var initialScreen = options?.Initial;
        var openingAnchor = options?.Initial is not null ? options.StartPath : null;
        var navigated = false;
        for (var position = 0; position < trace.Count; position++)
        {
            var action = trace[position];
            current = position;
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

            // A read-only project tool the recording called: run again, and it must return what it did.
            if (string.Equals(action.Kind, "callTool", StringComparison.Ordinal))
            {
                // A tool reads no screen, but what the action before it set off (a code "Send code" mailed) must land before the tool looks for it.
                if (previous is not null && position > 0 && ReferenceEquals(previous, trace[position - 1]))
                {
                    try
                    {
                        await host.SettleAsync(SettlePolicy.For(previous).Look).ConfigureAwait(false);
                    }
                    catch (ReplayGuardError guard)
                    {
                        return Stop(guard.Reason, null, guard.Message);
                    }
                    catch (Exception ex)
                        when (!token.IsCancellationRequested
                            && ex is not OperationCanceledException
                            && !(ex is E2EException hard && StepExecutors.IsRuntimeHardStop(hard))
                        )
                    {
                        return Stop(ReplayHandOffReason.ActionFailed, null, host.Redact.Redact(FirstLine(ex.Message)));
                    }

                    if (!host.TraceEligible)
                    {
                        return Stop(ReplayHandOffReason.ActionFailed);
                    }
                }

                initialScreen = null;
                var called = action.Tool ?? "";
                ReplayToolResult result;
                try
                {
                    result = await host.CallToolAsync(new ReplayToolCall(called, action.Input!)).ConfigureAwait(false);
                }
                catch (Exception ex)
                    when (!token.IsCancellationRequested
                        && !(ex is OperationCanceledException)
                        && !(ex is E2EException hard && StepExecutors.IsRuntimeHardStop(hard))
                    )
                {
                    // A tool that throws may work on the next run: a gap, never stale. Its message is the project's own and may quote what the
                    // tool read, a secret split over lines included, so no part of it is kept.
                    return Stop(
                        ReplayHandOffReason.Gap,
                        null,
                        "tool threw",
                        toolStop: new ToolStop(called, ToolStopKind.Threw)
                    );
                }

                if (result.Status != ReplayToolStatus.Ok)
                {
                    return result.Status == ReplayToolStatus.Gap
                        ? Stop(
                            ReplayHandOffReason.Gap,
                            null,
                            result.Why,
                            toolStop: new ToolStop(called, ToolStopKind.Uncacheable)
                        )
                        : Stop(ReplayHandOffReason.ActionFailed, null, result.Why);
                }

                var outputDigest = Ids.CanonicalDigest(result.Output);

                // The call ran either way: it is recorded, and the executor is handed what it returned.
                host.CommitReplayedTool(new CompletedToolCall(called, action.Input!, result.Output));
                toolOutputs[position] = result.Output;
                var recordedSummary = action.Summary ?? AgentActions.DescribeAction(action, Redactor.None);
                summaries.Add(recordedSummary);
                // A changed output is this run's data, as a fresh code is: a gap.
                if (!string.Equals(outputDigest, action.OutputDigest, StringComparison.Ordinal))
                {
                    return Stop(
                        ReplayHandOffReason.Gap,
                        null,
                        "tool output changed",
                        toolStop: new ToolStop(called, ToolStopKind.Changed)
                    );
                }

                continue;
            }

            options?.BeforeAction?.Invoke(action, position);
            if (action.Kind == "navigate")
            {
                navigated = true;
            }

            var recordedPath = previous is null ? action.OnPath ?? openingAnchor : action.OnPath;
            var onPath = navigated
                ? action.OnPath
                : LivePath(
                    recordedPath,
                    options?.StartPath,
                    options?.Initial is { } opening ? host.ScreenPathOf(opening) : null
                );

            // The look before this action: the start capture serves the first one; after that, the previous action's settle
            // policy says how far a fresh capture settles.
            var look =
                previous is not null ? new Look(null, SettlePolicy.For(previous).Look, onPath)
                : initialScreen is { } initial ? new Look(initial, SettleMode.Raw, onPath)
                : HeldStill with { OnPath = onPath };

            var summary = action.Summary ?? AgentActions.DescribeAction(action, Redactor.None);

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
                // An action with no target (or a scroll with no list) reads no screen, so the recorded screen is checked before it acts.
                var unscoped =
                    action.Kind
                        is "back"
                            or "resize"
                            or "switchTab"
                            or "closeTab"
                            or "navigate"
                            or "typeText"
                            or "pressKey"
                            or "dismissKeyboard"
                    || (action.Kind is "press" or "scroll" or "scrollUntil" && !HasTarget(action));
                if (unscoped && (position > 0 || onPath is not null))
                {
                    await CheckBeforeDispatch(host, look).ConfigureAwait(false);
                }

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
                        // A viewport scroll relocates nothing, so each later repeat checks the recorded screen again, as the
                        // live loop did between them.
                        for (var index = 0; index < (action.Times ?? 1); index++)
                        {
                            var repeat = index == 0 ? look : HeldStill with { OnPath = onPath };
                            if (index > 0)
                            {
                                await CheckBeforeDispatch(host, repeat).ConfigureAwait(false);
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
                            var repeat = index == 0 ? look : HeldStill with { OnPath = onPath };
                            ExecutorTarget? scrolledList = null;
                            if (onList)
                            {
                                var list = await Relocate(host, action, repeat).ConfigureAwait(false);
                                if (list.Node is null)
                                {
                                    // A list refused as the twin of the recorded one is not lost: scrolling the screen would scroll the twin.
                                    if (list.TwinLeft || !FilledTheScreen(action))
                                    {
                                        return Stop(list.Failure, Partial());
                                    }

                                    onList = false;
                                }

                                scrolledList = list.Node is null
                                    ? null
                                    : ReplayedTarget(DescriptorOf(action)!, list, host.Redact);
                            }
                            else if (index > 0)
                            {
                                // A viewport scroll relocates nothing, so each later repeat checks the recorded screen again, as the
                                // live loop did between them.
                                await CheckBeforeDispatch(host, repeat).ConfigureAwait(false);
                            }

                            // One slot for the whole scroll, taken once its first repeat has a place to land.
                            if (index == 0 && !await ReserveAsync(host).ConfigureAwait(false))
                            {
                                return Stop(ReplayHandOffReason.ActionBudget);
                            }

                            await host
                                .Actions.ScrollAsync(scrolledList, Direction(action.Direction), 1, token)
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
                                scrolled.Node is null
                                    ? null
                                    : ReplayedTarget(DescriptorOf(action)!, scrolled, host.Redact),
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
                        if (ends?.Source?.Node is null || ends.Destination?.Node is null)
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
                                ReplayedTarget(DescriptorOf(action)!, ends.Source, host.Redact),
                                ReplayedTarget(action.Destination!, ends.Destination, host.Redact),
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

                        await PerformAsync(
                                host.Actions,
                                ReplayedTarget(DescriptorOf(action)!, found, host.Redact),
                                action,
                                token
                            )
                            .ConfigureAwait(false);
                        break;
                }
            }
            catch (Exception cause)
            {
                if (GuardCause(cause) is { } guard)
                {
                    return Stop(
                        guard.Reason,
                        Partial(),
                        guard.Message,
                        stoppedMidAction: guard.MidAction || !ReferenceEquals(guard, cause)
                    );
                }

                if (IsReplayFatal(cause, token))
                {
                    throw;
                }

                if (IsUncertainCommit(cause))
                {
                    // The action's input may have reached the app. The executor verifies the state before it tries anything like it again.
                    return Stop(
                        ReplayHandOffReason.ActionUncertain,
                        Partial(),
                        host.Redact.Redact(FirstLine(cause.Message)),
                        // A recorded summary can be edited; a dismissal is named as the executor reads it.
                        action.Kind == "dismissKeyboard"
                            ? AgentActions.DismissKeyboardSummary
                            : summary
                    );
                }

                // A step or test timeout cancels the token. That is the step's own end, not a stale recording.
                return Stop(ReplayHandOffReason.ActionFailed, Partial(), host.Redact.Redact(FirstLine(cause.Message)));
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
            ToolOutputs = toolOutputs,
        };
    }

    // The target a replayed action is dispatched with, for a node a relocation found (upstream's `new ReplayTarget(descriptor, relocated)`).
    private static ExecutorTarget ReplayedTarget(RecordedTarget descriptor, Relocated found, Redactor redactor) =>
        new(found.Node!) { Replay = new ReplayTarget(descriptor, found.Node!, found.Screen!, found.Rank, redactor) };

    // Upstream's isUncertainCommit: any error in the cause chain reports an unknown commit state (the engine's error under the agent's).
    private static bool IsUncertainCommit(Exception? error)
    {
        for (var depth = 0; depth < 16 && error is not null; depth++, error = error.InnerException)
        {
            if (error is EngineException { Code: EngineErrorCodes.ActionMayHaveCommitted })
            {
                return true;
            }
        }

        return false;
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

    /// <summary>
    /// Backoff between looks at the screen while it settles; the last delay repeats until the retry timeout. Capped at half a second: a
    /// capture costs far less than that, and a tail of seconds read a debounced search or a slow fetch seconds after it had rendered.
    /// </summary>
    internal static readonly TimeSpan[] RetryDelays =
    [
        TimeSpan.FromMilliseconds(100),
        TimeSpan.FromMilliseconds(200),
        TimeSpan.FromMilliseconds(300),
        TimeSpan.FromMilliseconds(400),
        TimeSpan.FromMilliseconds(500),
    ];

    /// <summary>
    /// Upstream's <c>verifyEndState</c>: waits up to <paramref name="timeoutMs"/> (the project's assertion timeout) for the recorded checks
    /// to hold on the live screen. <paramref name="holds"/> answers whether a screen holds them, whether it rejects the replay at once, or
    /// whether to keep waiting. With <paramref name="settle"/> the screen must also hold still afterwards, since a check on a hidden or
    /// counted element can hold before an animation ends. <paramref name="strict"/> keeps the whole timeout: a strict run has no executor
    /// to hand the step to.
    /// </summary>
    public static async Task<bool> VerifyEndState(
        IReplayHost host,
        Func<PreparedObservation, ScreenHold> holds,
        int timeoutMs,
        bool settle = false,
        bool strict = false
    )
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(holds);
        var remaining = host.RemainingMs();
        var reserve = strict ? 0 : Math.Min(20_000, remaining / 2);
        var deadline = new Deadline(
            host.Time.GetUtcNow() + TimeSpan.FromMilliseconds(Math.Min(timeoutMs, remaining - reserve))
        );
        try
        {
            while (!deadline.Expired(host.Time.GetUtcNow()))
            {
                var present = await PollSettled<object>(
                        host,
                        screen =>
                            holds(screen) switch
                            {
                                ScreenHold.Holds => Held,
                                ScreenHold.Wait => null,
                                _ => Rejected,
                            },
                        new Look(null, SettleMode.Raw),
                        deadline
                    )
                    .ConfigureAwait(false);
                if (
                    present is null
                    || ReferenceEquals(present, Rejected)
                    || !host.TraceEligible
                    || deadline.Expired(host.Time.GetUtcNow())
                )
                {
                    return false;
                }

                if (!settle)
                {
                    return true;
                }

                var settled = await CaptureBefore(host, SettleMode.HeldStill, deadline).ConfigureAwait(false);
                if (settled is not { Kind: PreparedKind.Semantic } || !host.TraceEligible)
                {
                    return false;
                }

                var result = holds(settled);
                if (result != ScreenHold.Wait)
                {
                    return result == ScreenHold.Holds;
                }

                var wait = deadline.Remaining(host.Time.GetUtcNow());
                var delay = wait < RetryDelays[0] ? wait : RetryDelays[0];
                if (delay <= TimeSpan.Zero)
                {
                    return false;
                }

                await Task.Delay(delay, host.Time, host.Signal).ConfigureAwait(false);
            }

            return false;
        }
        catch (Exception cause) when (!IsReplayFatal(cause, host.Signal))
        {
            return false;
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
            case "fill" when action.Param is { } param:
                return actions.TypeParamAsync(target, param, token);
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
            WithinTestId = action.WithinTestId,
            ActionLabel = action.ActionLabel,
            ActionLabelPattern = action.ActionLabelPattern,
            AlertText = action.AlertText,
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
    /// Upstream's <c>pollSettled</c>: probes the first look, then re-probes fresh raw captures on the <see cref="RetryDelays"/> backoff until
    /// the probe answers or the wait runs out, so a screen mid-transition gets a few looks before replay gives the step up. The first look
    /// is the one in hand, or a capture settled as far as the previous action requires. A pixel screen or an ineligible trace is a guard
    /// error; a looked-for recorded screen that never appears is one too.
    /// </summary>
    private static async Task<T?> PollSettled<T>(
        IReplayHost host,
        Func<PreparedObservation, T?> probe,
        Look look,
        Deadline? deadline = null,
        RecordedTarget? target = null
    )
        where T : class
    {
        var bound = deadline ?? new Deadline(host.Time.GetUtcNow() + host.ReplayTimeout);
        var screen = look.InHand ?? await CaptureBefore(host, look.Settle, bound, target).ConfigureAwait(false);
        var wrongPath = look.OnPath is not null;
        for (var attempt = 0; screen is not null && !bound.Expired(host.Time.GetUtcNow()); attempt++)
        {
            if (screen.Kind == PreparedKind.Pixels)
            {
                throw new ReplayGuardError("the target needs a semantic screen", ReplayHandOffReason.TargetNotFound);
            }

            if (!host.TraceEligible)
            {
                throw new ReplayGuardError(
                    "incomplete screen before the next action",
                    ReplayHandOffReason.ActionFailed
                );
            }

            wrongPath = look.OnPath is not null && host.ScreenPathOf(screen) != look.OnPath;
            if (!wrongPath && probe(screen) is { } answer)
            {
                return answer;
            }

            var left = bound.Remaining(host.Time.GetUtcNow());
            var delay = RetryDelays[Math.Min(attempt, RetryDelays.Length - 1)];
            if (left < delay)
            {
                delay = left;
            }

            if (delay <= TimeSpan.Zero || host.RemainingMs() <= delay.TotalMilliseconds)
            {
                break;
            }

            await Task.Delay(delay, host.Time, host.Signal).ConfigureAwait(false);
            screen = await CaptureBefore(host, SettleMode.Raw, bound, target).ConfigureAwait(false);
        }

        if (wrongPath)
        {
            throw new ReplayGuardError(
                "the recorded screen did not appear before the next action",
                ReplayHandOffReason.TargetNotFound
            );
        }

        return null;
    }

    // Upstream's checkBeforeDispatch: polls until the next action's screen can be read, or the guard stops the replay.
    private static async Task<PreparedObservation> CheckBeforeDispatch(IReplayHost host, Look look)
    {
        var screen = await PollSettled<PreparedObservation>(host, current => current, look).ConfigureAwait(false);
        if (screen is null)
        {
            throw new ReplayGuardError("incomplete screen before the next action", ReplayHandOffReason.ActionFailed);
        }

        return screen;
    }

    // Upstream's captureBefore: one capture bounded by the replay's deadline. Null when the deadline has passed; a timeout at the
    // deadline is no capture, another error is the step's own.
    private static async Task<PreparedObservation?> CaptureBefore(
        IReplayHost host,
        SettleMode mode,
        Deadline deadline,
        RecordedTarget? target = null
    )
    {
        if (deadline.Remaining(host.Time.GetUtcNow()) <= TimeSpan.Zero)
        {
            return null;
        }

        var clock = new ReplayClock(deadline, host.Time, host.Signal);
        try
        {
            var screen = await host.ObserveAsync(mode, target, clock).ConfigureAwait(false);
            return deadline.Expired(host.Time.GetUtcNow()) ? null : screen;
        }
        catch (Exception cause)
        {
            if (IsReplayFatal(cause, host.Signal))
            {
                throw;
            }

            if (deadline.Remaining(host.Time.GetUtcNow()) <= Time.PollInterval && Time.IsOperationTimeout(cause))
            {
                return null;
            }

            throw;
        }
    }

    private sealed class ReplayClock(Deadline deadline, TimeProvider time, CancellationToken signal) : ISettleClock
    {
        public CancellationToken Signal { get; } = signal;

        public int RemainingMs() => (int)Math.Max(0, deadline.Remaining(time.GetUtcNow()).TotalMilliseconds);
    }

    private static string? LivePath(string? recorded, string? startPath, string? opening) =>
        recorded is not null && recorded == startPath ? opening ?? recorded : recorded;

    private static bool IsReplayFatal(Exception cause, CancellationToken signal) =>
        signal.IsCancellationRequested || (cause is E2EException hard && StepExecutors.IsRuntimeHardStop(hard));

    private static ReplayGuardError? GuardCause(Exception? cause)
    {
        for (var depth = 0; depth < 16 && cause is not null; depth++, cause = cause.InnerException)
        {
            if (cause is ReplayGuardError guard)
            {
                return guard;
            }
        }

        return null;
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
        var settled = await PollSettled<Relocated>(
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
                            ? new Relocated(node, default, [], observation, Rank: rank)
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
                look,
                null,
                descriptor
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
    internal static RelocationResult HeldToTier(RelocationResult result, int? held, int? rank)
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
    internal static int? StrongerTier(int? held, int? rank) =>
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
        bool TwinLeft = false,
        int? Rank = null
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
            var screen = await CheckBeforeDispatch(host, look).ConfigureAwait(false);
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
                    ? new Judged(new Relocated(node, default, [], screen, Rank: rank), false)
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

        var settled = await PollSettled<Ends>(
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
                look,
                null,
                null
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

        // A control found by its id alone and refused by its label is another control now, wherever the point falls.
        if (within.Target is { } recorded && RelocateRules.IsIdTarget(recorded))
        {
            return null;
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

/// <summary>
/// Upstream's <c>ReplayTarget</c>: the match replay made for a recorded target, held while the action waits and retries. A node resolved from
/// a later look stands for it only if the recording still picks it, on the strongest tier any look matched it on (so a matched test id is
/// kept), and its observed role, name, placeholder, and input purpose are the same, including details the recording lacks. A control that had
/// a test id among same-named controls needs that test id too.
/// </summary>
internal sealed class ReplayTarget
{
    private static readonly DescriptorField[] ObservedFields =
    [
        DescriptorField.Role,
        DescriptorField.Placeholder,
        DescriptorField.InputPurpose,
    ];

    private readonly string _id;
    private readonly RecordedTarget _descriptor;
    private readonly IReadOnlyDictionary<string, SemanticNode> _original;
    private readonly Redactor _redactor;
    private int? _held;
    private RecordedTarget _observed;
    private bool _twinned;

    public ReplayTarget(
        RecordedTarget descriptor,
        SemanticNode node,
        PreparedObservation screen,
        int? rank,
        Redactor redactor
    )
    {
        _id = node.Ref.Id;
        _descriptor = descriptor;
        _original = screen.Nodes;
        _redactor = redactor;
        _held = rank;
        _observed = TraceRecorder.DescribeTarget(node, redactor);
        _twinned = RelocateRules.HasTwinsWithoutTestId(node, null, screen, redactor);
    }

    /// <summary>Upstream's <c>actionLabelPattern</c>: the recorded target's hand-written label pattern, if it has one.</summary>
    public string? ActionLabelPattern => _descriptor.ActionLabelPattern;

    /// <summary>Upstream's <c>matches</c>: whether <paramref name="node"/> of <paramref name="observation"/> is still the control replay matched.</summary>
    public bool Matches(SemanticNode node, PreparedObservation observation)
    {
        if (ReferenceEquals(observation.Nodes, _original))
        {
            return node.Ref.Id == _id;
        }

        var rank = RelocateRules.MatchedTierRank(_descriptor, observation, _redactor);
        var result = Replay.HeldToTier(
            RelocateRules.RelocateDescriptor(_descriptor, observation, _redactor),
            _held,
            rank
        );
        _held = Replay.StrongerTier(_held, rank);
        if (result is not RelocationResult.Found found || found.Id != node.Ref.Id)
        {
            return false;
        }

        var observed = _observed;
        var candidate = TraceRecorder.DescribeTarget(node, _redactor);
        if (!RelocateRules.NamesAnything(observed) || !RelocateRules.NamesAnything(candidate))
        {
            return false;
        }

        // A hand-written label pattern lets the name's counter change; the relocation above has checked the pattern.
        if (
            !RelocateRules.FieldsEqual(observed, candidate, ObservedFields)
            || (_descriptor.ActionLabelPattern is null && observed.Name != candidate.Name)
        )
        {
            return false;
        }

        if (
            observed.Name is null
            && observed.TestId is null
            && !RelocateRules.FieldsEqual(observed, candidate, [DescriptorField.Text])
        )
        {
            return false;
        }

        if (observed.TestId is not null && candidate.TestId != observed.TestId)
        {
            var probe = observed.Copy();
            if (_twinned)
            {
                probe.TwinsWithoutTestId = true;
            }

            if (
                RelocateRules.RelocateDescriptor(probe, observation, _redactor) is not RelocationResult.Found same
                || same.Id != node.Ref.Id
            )
            {
                return false;
            }
        }

        _observed = candidate;
        _twinned = _twinned || RelocateRules.HasTwinsWithoutTestId(node, null, observation, _redactor);
        return true;
    }
}
