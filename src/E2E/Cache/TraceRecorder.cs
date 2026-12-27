// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;
using static E2E.Agent;

namespace E2E.Cache;

/// <summary>
/// Upstream's <c>TraceRecorder</c> (<c>cache/recorder.ts</c>): records every grammar action a step commits, with the target
/// described at commit time, the moment the harness resolved the node, so replay can find it again in a fresh look. A scroll
/// repeated in the same direction on the same target is one action that ran several times. Every string that could carry screen
/// content passes through the redactor as it is recorded. Replay inputs are verbatim or nothing: a value the redactor would alter, or
/// one over <see cref="Trace.MaxTraceInputChars"/>, poisons the trace (<see cref="CacheEntry.Truncated"/>) instead of being bent to fit, and so does an
/// action past the action cap and a target no replay could re-find. A poisoned trace still documents what happened; it never replays.
/// Each action keeps the readable summary <see cref="AgentActions.DescribeAction"/> gives it, redacted and bounded, and a
/// summary never poisons the trace. The port keeps the recorded actions in the order they ran for <see cref="Finalize"/>.
/// </summary>
/// <param name="redactor">The step's redactor, read at each record: a secret the step resolves late masks what it recorded after.</param>
/// <param name="maxActions">Upstream's <c>maxActions</c> option: the action cap, at most <see cref="Trace.MaxTraceActions"/>.</param>
internal sealed class TraceRecorder(Func<Redactor> redactor, int? maxActions = null)
{
    private static readonly JsonSerializerOptions IdentityJson = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly List<RecordedAction> _actions = [];
    private readonly int _maxActions = Math.Min(maxActions ?? Trace.MaxTraceActions, Trace.MaxTraceActions);
    private bool _truncated;

    // A read-only tool call that ends records itself beside an action or a mutating call (the tool loop starts a turn's calls together), so every write to the trace takes this lock.
    private readonly object _gate = new();

    /// <summary>Upstream's <c>canVerify</c>: whether the trace can replay with checks: it is truncated or ends at a gap, or the checks prove its last action.</summary>
    public bool CanVerify(IReadOnlyList<ReplayCheck> checks) =>
        _truncated || EndsAtGap || Checks.CanVerify(checks, _actions);

    /// <summary>Number of actions recorded so far, gaps included.</summary>
    public int RecordedCount => _actions.Count;

    /// <summary>
    /// How many actions and gaps were handed to the recorder, a scroll that folds into the one before it included. Upstream counts
    /// them in the step session's <c>record</c> (<c>actionsAfterEndMismatch</c>); the port's dispatcher records straight into the shared
    /// recorder, so the count lives here. Not <see cref="RecordedCount"/>, which a fold leaves as it was.
    /// </summary>
    public int PushedCount { get; private set; }

    /// <summary>The recorded actions in order. No upstream equivalent: upstream hands them over only in <see cref="Finalize"/>.</summary>
    public IReadOnlyList<RecordedAction> Actions => _actions;

    /// <summary>Describes one committed grammar action on <paramref name="node"/>, ready to record: the session adds its path and alert digest before recording.</summary>
    public RecordedAction Prepare(
        string kind,
        SemanticNode node,
        string? value = null,
        string? key = null,
        string? within = null,
        TracePosition? position = null,
        bool twinsWithoutTestId = false,
        bool countedOnEarlierLook = false,
        IdScope? idScope = null
    )
    {
        Poison(within, idScope);
        var described = DescribeTarget(node, redactor(), within, position, twinsWithoutTestId, countedOnEarlierLook);
        var action = ActionOf(kind, Bounded(AgentActions.RecordingTarget(described, idScope, redactor())));
        action.Value = value;
        action.Key = key;
        action.Described = described;
        return action;
    }

    /// <summary>Records one committed grammar action on <paramref name="node"/>, described now. Returns the action as recorded.</summary>
    public RecordedAction Record(
        string kind,
        SemanticNode node,
        string? value = null,
        string? key = null,
        string? within = null,
        TracePosition? position = null,
        bool twinsWithoutTestId = false,
        bool countedOnEarlierLook = false,
        IdScope? idScope = null
    ) => Record(Prepare(kind, node, value, key, within, position, twinsWithoutTestId, countedOnEarlierLook, idScope));

    /// <summary>Describes one committed <c>tapAt</c> or <c>hoverAt</c>, ready to record.</summary>
    public RecordedAction PreparePoint(string kind, PlacedPoint point, TraceViewport viewport)
    {
        ArgumentNullException.ThrowIfNull(point);
        ArgumentNullException.ThrowIfNull(viewport);
        Poison(point.Within, point.IdScope);
        var action = new RecordedAction
        {
            Kind = kind,
            Point = point.Point,
            Viewport = viewport,
            Under = WithinOf(point),
        };
        action.Described = DescribePlaced(point);
        return action;
    }

    /// <summary>
    /// Records one committed <c>tapAt</c> or <c>hoverAt</c> (upstream's <c>record</c> of a point action): the point and the viewport it was placed in,
    /// and, when a node with a durable descriptor contained it, its place inside that node's box. Returns the action as recorded.
    /// </summary>
    public RecordedAction Record(string kind, PlacedPoint point, TraceViewport viewport) =>
        Record(PreparePoint(kind, point, viewport));

    /// <summary>Describes one committed <c>dragAt</c> or <c>swipeAt</c>, ready to record.</summary>
    public RecordedAction PrepareDrag(PlacedPoint from, PlacedPoint to, TraceViewport viewport, string kind = "dragAt")
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        ArgumentNullException.ThrowIfNull(viewport);
        Poison(from.Within, from.IdScope);
        Poison(to.Within, to.IdScope);
        // A swipe keeps its path from wherever its start lands, so only the start is placed inside a node.
        var action = new RecordedAction
        {
            Kind = kind,
            Viewport = viewport,
            From = new RecordedPointEnd { Point = from.Point, Under = WithinOf(from) },
            To = new RecordedPointEnd { Point = to.Point, Under = kind == "swipeAt" ? null : WithinOf(to) },
        };
        action.Described = DescribePlaced(from);
        action.DescribedDestination = DescribePlaced(to);
        return action;
    }

    /// <summary>Records one committed <c>dragAt</c> or <c>swipeAt</c> (upstream's <c>record</c> of either): both points with the viewport, each placed inside its node.</summary>
    public RecordedAction Record(PlacedPoint from, PlacedPoint to, TraceViewport viewport, string kind = "dragAt") =>
        Record(PrepareDrag(from, to, viewport, kind));

    /// <summary>
    /// Poisons the trace when a target acted on in this placement cannot be recorded for a replay (upstream's <c>unsafeTarget</c> in
    /// <c>record</c>, <see cref="AgentActions.UnsafeTarget"/>). Nothing is recorded after a gap, so nothing is poisoned there.
    /// </summary>
    internal void Poison(string? within, IdScope? idScope)
    {
        lock (_gate)
        {
            if (!EndsAtGap && AgentActions.UnsafeTarget(within, idScope, redactor()))
            {
                _truncated = true;
            }
        }
    }

    /// <summary>
    /// Upstream's <c>bounded</c> of <c>toRecorded</c>, with its length check of <c>describeAction</c>: a container key past the descriptor budget
    /// is cut, and the trace never replays.
    /// </summary>
    internal RecordedTarget Bounded(RecordedTarget target)
    {
        if (target.Within is not { Length: > Trace.MaxTraceDescriptorChars } within)
        {
            return target;
        }

        lock (_gate)
        {
            if (!EndsAtGap)
            {
                _truncated = true;
            }
        }

        var cut = target.Copy();
        cut.Within = Trace.BoundDescriptor(within);
        return cut;
    }

    /// <summary>Upstream's <c>describePlaced</c> for a point: the listed node that held it, described whether or not a replay could re-find it, for the summary alone.</summary>
    private RecordedTarget? DescribePlaced(PlacedPoint placed) =>
        placed.Under is null
            ? null
            : DescribeTarget(
                placed.Under,
                redactor(),
                placed.Within,
                placed.Position,
                placed.TwinsWithoutTestId,
                placed.CountedOnEarlierLook
            );

    /// <summary>
    /// Upstream's <c>withinOf</c>: a bare point's place inside the box of the listed node that contained it. The point replays as given on a
    /// same-sized viewport; when a node with a durable descriptor contained it, its place inside that node's box lets replay follow the node
    /// instead. An anonymous container, a group among groups on a screen merged into one accessibility node, could not be re-found and is not
    /// kept: the point alone is the honest record. The twin position the node sat at among look-alikes is kept with the container key.
    /// </summary>
    private RecordedPointPlace? WithinOf(PlacedPoint placed)
    {
        if (placed.Under is not { Rect: { Width: > 0, Height: > 0 } box } under)
        {
            return null;
        }

        var target = Bounded(
            AgentActions.RecordingTarget(
                DescribeTarget(
                    under,
                    redactor(),
                    placed.Within,
                    placed.Position,
                    placed.TwinsWithoutTestId,
                    placed.CountedOnEarlierLook
                ),
                placed.IdScope,
                redactor()
            )
        );
        if (target.Name is null && target.TestId is null && target.WithinTestId is null)
        {
            return null;
        }

        return new RecordedPointPlace
        {
            Target = target,
            Fx = Fraction((placed.Point.X - box.X) / box.Width),
            Fy = Fraction((placed.Point.Y - box.Y) / box.Height),
        };
    }

    /// <summary>Upstream's <c>fraction</c>: a place inside a box as a fraction of its side, clamped to the box and rounded so the entry stays small.</summary>
    private static double Fraction(double value) =>
        Math.Round(Math.Clamp(value, 0, 1) * 10_000, MidpointRounding.AwayFromZero) / 10_000;

    /// <summary>
    /// An action on <paramref name="target"/>, not yet recorded: the descriptor's fields flat on the action. No upstream counterpart: upstream
    /// nests the descriptor as <c>target</c>; the port's actions carry its fields (.NET-only shape, kept so stored recordings stay readable).
    /// </summary>
    internal static RecordedAction ActionOf(string kind, RecordedTarget target) =>
        new()
        {
            Kind = kind,
            Role = target.Role,
            Name = target.Name,
            TestId = target.TestId,
            Within = target.Within,
            WithinTestId = target.WithinTestId,
            ActionLabel = target.ActionLabel,
            ActionLabelPattern = target.ActionLabelPattern,
            AlertText = target.AlertText,
            Text = target.Text,
            Placeholder = target.Placeholder,
            Selector = target.Selector,
            InputPurpose = target.InputPurpose,
            Position = target.Position,
            TwinsWithoutTestId = target.TwinsWithoutTestId,
            CountedOnEarlierLook = target.CountedOnEarlierLook,
        };

    /// <summary>Records one committed grammar action as given, replayed ones included. Returns it. <paramref name="path"/> and
    /// <paramref name="alertDigest"/> are the location and alert digest the session recorded with it (upstream's <c>record</c>).</summary>
    public RecordedAction Record(RecordedAction action, string? path = null, string? alertDigest = null)
    {
        lock (_gate)
        {
            return RecordLocked(action, path, alertDigest);
        }
    }

    private RecordedAction RecordLocked(RecordedAction action, string? path, string? alertDigest)
    {
        ArgumentNullException.ThrowIfNull(action);

        // Replay always stops at a gap, so nothing after it is recorded: it would never replay, and a value it could not keep would only
        // mark the trace truncated. Returning before Stored keeps it from doing that for an action replay never reaches.
        if (EndsAtGap)
        {
            PushedCount++;
            return action;
        }

        var recorded = Stored(action);
        var onPath = TracePath(path);
        if (onPath is not null)
        {
            recorded.OnPath = onPath;
        }

        if (!string.IsNullOrEmpty(alertDigest))
        {
            recorded.AlertDigest = alertDigest;
        }

        Push(recorded);
        return recorded;
    }

    private string? TracePath(string? path) => string.IsNullOrEmpty(path) ? null : Verbatim(path);

    /// <summary>
    /// Upstream's <c>toRecorded</c>: the stored variant of one action. A targeted commit whose node yields no descriptor a replay could re-find
    /// it by (none at all, or an unnamed twin with no named row to tell it apart) cannot replay, so the trace stays honest by poisoning instead
    /// of guessing; and a replay input is kept by <see cref="Verbatim"/>. A secret fill holds its marker, a name, and is not an input.
    /// </summary>
    private RecordedAction Stored(RecordedAction action)
    {
        var stored = action.Copy();
        stored.Summary = Summarized(action);
        if (TargetedKinds.Contains(action.Kind))
        {
            Require(TargetOf(action));
            if (action.Kind == "drag")
            {
                Require(action.Destination);
            }
        }

        switch (action.Kind)
        {
            case "fill" when Trace.IsSecretMarker(action):
                break;
            case "fill" when action.Param is { } param:
                stored.Param = Verbatim(param);
                break;
            case "fill" or "select" or "typeText":
                stored.Value = action.Value is null ? null : Verbatim(action.Value);
                break;
            case "press" or "pressKey":
                stored.Key = action.Key is null ? null : Verbatim(action.Key);
                break;
            case "navigate":
                stored.Url = action.Url is null ? null : Verbatim(action.Url);
                break;
            case "scrollUntil":
                stored.Text = action.Text is null ? null : Verbatim(action.Text);
                break;
            case "upload" when action.Paths is { } paths:
                stored.Paths = [.. paths.Select(Verbatim)];
                break;
        }

        return stored;
    }

    /// <summary>
    /// The summary an action is stored with: the one it brought (a replayed action holds the entry's own, templated), else the one
    /// <see cref="AgentActions.DescribeAction"/> reads off it. Either way it is redacted and bounded again, so no text reaches the entry unredacted.
    /// </summary>
    private string Summarized(RecordedAction action)
    {
        var current = redactor();
        var summary = action.Summary ?? AgentActions.DescribeAction(action, current);
        // Redacted again as a whole: a secret resolved after the node was described still masks the descriptor text the prose holds.
        return TextRules.Bound(current.Redact(summary), Trace.MaxTraceSummaryChars);
    }

    /// <summary>Upstream's node verbs: the actions that name the node they act on, so they replay only by re-finding it.</summary>
    internal static readonly HashSet<string> TargetedKinds =
    [
        "tap",
        "doubleTap",
        "secondaryTap",
        "longPress",
        "hover",
        "scrollTo",
        "fill",
        "clear",
        "press",
        "select",
        "check",
        "uncheck",
        "upload",
        "drag",
    ];

    /// <summary>The descriptor an action holds flat (the port's shape; upstream nests it as <c>target</c>).</summary>
    internal static RecordedTarget TargetOf(RecordedAction action) =>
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
            Text = action.Text,
            Placeholder = action.Placeholder,
            Selector = action.Selector,
            InputPurpose = action.InputPurpose,
            Position = action.Position,
            TwinsWithoutTestId = action.TwinsWithoutTestId,
            CountedOnEarlierLook = action.CountedOnEarlierLook,
        };

    /// <summary>Upstream's <c>require</c>: poisons the trace when <paramref name="descriptor"/> is missing or is one no replay could re-find a node by.</summary>
    private void Require(RecordedTarget? descriptor)
    {
        if (descriptor is null || !Relocate.IsRelocatableDescriptor(descriptor))
        {
            _truncated = true;
        }
    }

    /// <summary>
    /// Upstream's <c>verbatim</c>: a replay input, verbatim or poisoned. A value the redactor alters carried a registered secret; an oversized
    /// one cannot be stored whole. Either way the trace is marked non-replayable and a redacted, bounded copy is kept for documentation only.
    /// </summary>
    private string Verbatim(string value)
    {
        var redacted = redactor().Redact(value);
        if (string.Equals(redacted, value, StringComparison.Ordinal) && value.Length <= Trace.MaxTraceInputChars)
        {
            return value;
        }

        _truncated = true;
        return TextRules.Bound(redacted, Trace.MaxTraceInputChars);
    }

    // Upstream's endsAtGap: whether the recording ends at a gap. Replay always stops at one.
    private bool EndsAtGap => _actions.Count > 0 && _actions[^1].Kind == "tool";

    /// <summary>
    /// Upstream's <c>push</c>, past the fold of a scroll: an action past the cap is not kept, and the trace is marked truncated so it never replays,
    /// instead of the flag being dropped with the action. A read-only call takes no action from the step's budget, so only the trace's own cap bounds it.
    /// </summary>
    private void Push(RecordedAction action)
    {
        PushedCount++;
        if (EndsAtGap)
        {
            return;
        }

        var steps = _actions.Count(recorded => recorded.Kind != "callTool");
        if (_actions.Count >= Trace.MaxTraceActions || (action.Kind != "callTool" && steps >= _maxActions))
        {
            _truncated = true;
            return;
        }

        _actions.Add(action);
    }

    /// <summary>
    /// Records one live scroll. A scroll that repeats the one before it, in the same direction on the same target, is one action
    /// that ran several times, so it folds into it. Upstream folds in its <c>push</c>; the port folds only live scrolls, since a
    /// replay commits the entry's own actions, which are already folded.
    /// </summary>
    public void RecordScroll(RecordedAction scroll, string? path = null, string? alertDigest = null)
    {
        lock (_gate)
        {
            RecordScrollLocked(scroll, path, alertDigest);
        }
    }

    private void RecordScrollLocked(RecordedAction scroll, string? path, string? alertDigest)
    {
        ArgumentNullException.ThrowIfNull(scroll);
        if (EndsAtGap)
        {
            PushedCount++;
            return;
        }

        var onPath = TracePath(path);
        if (onPath is not null)
        {
            scroll.OnPath = onPath;
        }

        if (!string.IsNullOrEmpty(alertDigest))
        {
            scroll.AlertDigest = alertDigest;
        }

        if (
            _actions.Count > 0
            && _actions[^1] is { Kind: "scroll" } last
            && string.Equals(last.Direction, scroll.Direction, StringComparison.Ordinal)
            && string.Equals(last.OnPath, scroll.OnPath, StringComparison.Ordinal)
            && string.Equals(last.AlertDigest, scroll.AlertDigest, StringComparison.Ordinal)
            && SameTarget(last, scroll)
        )
        {
            // The smallest coverage of the repeats decides the viewport fallback, so a list that shrank on the way is never
            // promoted by its first size.
            PushedCount++;
            last.Times = (last.Times ?? 1) + 1;
            last.Spans = last.Spans is { } previous && scroll.Spans is { } current ? Math.Min(previous, current) : null;
            return;
        }

        scroll.Summary = Summarized(scroll);
        Push(scroll);
    }

    /// <summary>
    /// Upstream's <c>sameTarget</c>: two recorded scrolls name the same target when every descriptor field, the place among twins, and the flags
    /// that qualify it agree. A scroll that saw twins beside its test id, or counted on an earlier look, is not the one before it.
    /// </summary>
    private static bool SameTarget(RecordedAction a, RecordedAction b) =>
        string.Equals(a.Role, b.Role, StringComparison.Ordinal)
        && string.Equals(a.Name, b.Name, StringComparison.Ordinal)
        && string.Equals(a.TestId, b.TestId, StringComparison.Ordinal)
        && string.Equals(a.Within, b.Within, StringComparison.Ordinal)
        && string.Equals(a.WithinTestId, b.WithinTestId, StringComparison.Ordinal)
        && string.Equals(a.ActionLabel, b.ActionLabel, StringComparison.Ordinal)
        && string.Equals(a.ActionLabelPattern, b.ActionLabelPattern, StringComparison.Ordinal)
        && string.Equals(a.AlertText, b.AlertText, StringComparison.Ordinal)
        && string.Equals(a.Text, b.Text, StringComparison.Ordinal)
        && string.Equals(a.Placeholder, b.Placeholder, StringComparison.Ordinal)
        && string.Equals(a.Selector, b.Selector, StringComparison.Ordinal)
        && string.Equals(a.InputPurpose, b.InputPurpose, StringComparison.Ordinal)
        && a.Position?.Index == b.Position?.Index
        && a.Position?.Of == b.Position?.Of
        && a.TwinsWithoutTestId == b.TwinsWithoutTestId
        && a.CountedOnEarlierLook == b.CountedOnEarlierLook;

    /// <summary>
    /// Records one project-tool call as a gap: a mutating one, one an executor ran through <c>runTool</c>, or one whose input or output cannot
    /// be stored, with the rule that made its input this run's data when one did. Replay ends here rather than skipping it: it cannot run
    /// the call again, and a replay that silently dropped it would prove nothing.
    /// </summary>
    public RecordedAction RecordGap(string toolName, DerivedReason? derived = null) =>
        Record(
            new RecordedAction
            {
                Kind = "tool",
                Text = redactor().Redact(toolName),
                Derived = derived,
            }
        );

    /// <summary>
    /// Upstream's <c>recordToolCall</c>: records a read-only project-tool call that has ended: a replayable <c>callTool</c> when
    /// <paramref name="completed"/> is given, else a gap.
    /// </summary>
    public RecordedAction RecordToolCall(
        string toolName,
        CompletedToolCall? completed = null,
        DerivedReason? derived = null
    )
    {
        lock (_gate)
        {
            return RecordToolCallLocked(toolName, completed, derived);
        }
    }

    private RecordedAction RecordToolCallLocked(string toolName, CompletedToolCall? completed, DerivedReason? derived)
    {
        // A read-only call changes nothing, so it is no repair after an end-mismatch, even as a gap: it does not count (upstream's session counts
        // only the actions and gaps it is handed, not a tool call).
        var pushed = PushedCount;
        var recorded = completed is null
            ? RecordGap(toolName, derived)
            : Record(
                new RecordedAction
                {
                    Kind = "callTool",
                    Tool = completed.Tool,
                    Input = completed.Input,
                    OutputDigest = Ids.CanonicalDigest(completed.Output),
                }
            );
        PushedCount = pushed;
        return recorded;
    }

    /// <summary>The summary a run-time value gap records (upstream's <c>DERIVED_GAP_SUMMARY</c>, <c>tool type (run-time value)</c>), as the text after <c>tool</c>.</summary>
    private const string DerivedGapSummary = "type (run-time value)";

    /// <summary>
    /// Upstream's <c>recordDerivedGap</c>: records a fill whose value was this run's data as a gap, with the rule that said so
    /// (<c>agent/derived.ts</c>). Replay hands the step over before it, so the executor derives the value afresh, and the report can say why.
    /// </summary>
    public RecordedAction RecordDerivedGap(DerivedReason reason) =>
        Record(
            new RecordedAction
            {
                Kind = "tool",
                Text = DerivedGapSummary,
                Derived = reason,
            }
        );

    /// <summary>
    /// Upstream's <c>gapFrom</c>: turns the recording from <paramref name="index"/> on into a gap for this run's data, as
    /// <see cref="RecordDerivedGap"/> records one: the actions there were the pieces of a value the step derived (values typed in a row
    /// that join into a code the screen showed), and none of them may replay, so they are dropped. A recording that never replays
    /// (truncated) is left as it is. When the piece at <paramref name="index"/> is already a gap, from a one-time-code field that records
    /// each fill as its own gap, the run is left as it is.
    /// </summary>
    public void GapFrom(int index, DerivedReason reason)
    {
        lock (_gate)
        {
            GapFromLocked(index, reason);
        }
    }

    private void GapFromLocked(int index, DerivedReason reason)
    {
        if (_truncated || index < 0 || index >= _actions.Count)
        {
            return;
        }

        // The piece at `index` is itself a gap, so the run is already gaps, not the code: leave them.
        if (_actions[index].Kind == "tool")
        {
            return;
        }

        _actions.RemoveRange(index, _actions.Count - index);
        RecordDerivedGap(reason);
    }

    /// <summary>
    /// Forgets every recorded action. No upstream equivalent: a replay that misses before it ran an action leaves nothing to
    /// keep, and the port's replay commits through this recorder.
    /// </summary>
    public void Clear()
    {
        lock (_gate)
        {
            ClearLocked();
        }
    }

    private void ClearLocked()
    {
        _actions.Clear();
        PushedCount = 0;
        _truncated = false;
    }

    /// <summary>
    /// Upstream's <c>recordedProvenance</c>: the step as an entry stores it. The test id, target id, and agent name are redacted, then cut
    /// to <see cref="Trace.MaxTraceDescriptorChars"/>; when one of the redacted names is longer than an entry keeps or ends like a cut, the
    /// entry also keeps <see cref="CacheEntry.IdentityDigest"/>, the SHA-256 of the whole redacted names, so two steps whose cut names agree
    /// stay apart. Returns a copy; <paramref name="step"/> is not changed.
    /// </summary>
    public static CacheEntry RecordedProvenance(CacheEntry step, Func<string, string> redact)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(redact);
        var testId = redact(step.Test ?? "");
        var targetId = redact(step.TargetId ?? "");
        var agent = step.Agent is null ? null : redact(step.Agent);
        var actor = step.Actor is null ? null : redact(step.Actor);
        var ambiguous = new[] { testId, targetId, agent ?? "", actor ?? "" }.Any(text =>
            TextRules.BoundIsAmbiguous(text, Trace.MaxTraceDescriptorChars)
        );
        var recorded = step.Copy();
        recorded.Test = step.Test is null ? null : Trace.BoundDescriptor(testId);
        recorded.TargetId = step.TargetId is null ? null : Trace.BoundDescriptor(targetId);
        recorded.Agent = Trace.BoundDescriptor(agent);
        recorded.Actor = actor is null ? null : Trace.BoundDescriptor(actor);
        recorded.IdentityDigest = ambiguous
            ? Ids.Sha256Hex(
                JsonSerializer.Serialize(
                    actor is null ? new[] { testId, targetId, agent } : new[] { testId, targetId, agent, actor },
                    IdentityJson
                )
            )
            : null;
        return recorded;
    }

    /// <summary>
    /// Concludes recording into the entry of <paramref name="step"/>, or null when nothing was recorded: a step that committed no
    /// actions has no flow worth replaying, or the checks do not verify its last action. The texts are recorded raw, as the step saw them,
    /// and the caller templates the finished entry with <see cref="CacheKeys.TemplateTrace"/>. The routes are replay preconditions, so they follow
    /// the input rule (upstream's <c>anchorPath</c>): a route the redactor alters carried a secret (a token in a query string), and one too long
    /// to keep whole cannot be compared, so either marks the trace non-replayable rather than storing it bent.
    /// </summary>
    public CacheEntry? Finalize(
        CacheEntry step,
        string route,
        string endRoute,
        string? recordedBy = null,
        string? summary = null,
        IReadOnlyList<ReplayCheck>? verify = null,
        IReadOnlyList<string>? exempt = null
    )
    {
        ArgumentNullException.ThrowIfNull(step);
        if (_actions.Count == 0)
        {
            return null;
        }

        var entry = new CacheEntry { Schema = step.Schema };
        entry.SetStep(step);
        entry.RecordedBy = CacheEntry.ReadRecordedBy(recordedBy is null ? null : redactor().Redact(recordedBy));
        // Upstream's conclusion.summary: the recorded run's verdict, redacted and bounded, "step passed" when blank. A verdict can quote
        // what a project tool returned, which may differ on the run that replays it, so a trace that called one stores the generic summary.
        // A gap or a truncated trace needs no summary either, and neither does one that looks like a credential.
        var calledTool = _actions.Any(action => action.Kind is "callTool" or "tool");
        var omitSummary = calledTool || _truncated || Checks.ResemblesCredential(summary ?? "");
        var verdict = omitSummary ? "" : TextRules.Bound(redactor().Redact(summary ?? ""), Trace.MaxTraceSummaryChars);
        entry.Summary = string.IsNullOrWhiteSpace(verdict) ? "step passed" : verdict;
        entry.Route = AnchorPath(route);
        entry.EndRoute = EndsAtGap ? null : AnchorPath(endRoute);
        entry.Actions = [.. _actions];
        var prefix = _truncated || EndsAtGap;
        var checks = prefix ? [] : Checks.ReadChecks(verify, new ReadChecksOptions(Exempt: exempt));
        if (checks is null || !CanVerify(checks))
        {
            return null;
        }

        if (checks.Any(check => CheckFields(check).Any(value => redactor().Redact(value) != value)))
        {
            return null;
        }

        entry.Verify = checks;
        entry.Truncated = _truncated ? true : null;
        return entry;
    }

    private static IEnumerable<string> CheckFields(ReplayCheck check)
    {
        foreach (
            var value in new[]
            {
                check.TestId,
                check.Role,
                check.Name,
                check.Text,
                check.WithinTestId,
                check.WithinLabel,
                check.BeforeLabel,
                check.Check,
                check.Expected,
            }
        )
        {
            if (value is not null)
            {
                yield return value;
            }
        }
    }

    private string AnchorPath(string value) => value.Length == 0 ? value : Verbatim(value);

    /// <summary>
    /// Upstream's <c>describeTarget</c> (<c>agent/actions.ts</c>): how a replay will find the node again, by its role, its label,
    /// its text when that differs from the label, its test id, its placeholder, and its input purpose, redacted. Never the value a field
    /// holds. <paramref name="within"/> is the key of the container it sat in and <paramref name="position"/> its place among its twins
    /// (upstream's <c>describePlaced</c>); the key is redacted again and bounded.
    /// </summary>
    public static RecordedTarget DescribeTarget(
        SemanticNode node,
        Redactor redactor,
        string? within = null,
        TracePosition? position = null,
        bool twinsWithoutTestId = false,
        bool countedOnEarlierLook = false
    )
    {
        ArgumentNullException.ThrowIfNull(node);
        // Each field is bounded to the descriptor budget at record time, as upstream's describeTarget bounds it (`field`), so a recording
        // never holds a field the reader would reject. A blank field is absent, as upstream's `field` makes it.
        // As upstream's describeTarget: the name is the node's name alone, and a text is a second field when it says something else.
        // A node with no name records its text as the text, not as its name. "Says something else" is compared before the bound, so two
        // texts that agree in their first characters are still two fields.
        var name = node.Name is null ? null : RedactField(node.Name, ObservationLimits.Name, redactor);
        var text = RedactField(node.Text, ObservationLimits.Text, redactor);
        return new RecordedTarget
        {
            Role = node.Role is null
                ? null
                : NonEmpty(Trace.BoundDescriptor(AgentObservation.RedactText(node.Role, redactor))),
            Name = NonEmpty(Trace.BoundDescriptor(name)),
            Text = text == name ? null : NonEmpty(Trace.BoundDescriptor(text)),
            TestId = NonEmpty(Trace.BoundDescriptor(Redact(node.TestId, redactor))),
            Placeholder = NonEmpty(
                Trace.BoundDescriptor(
                    RedactField(node.Attributes?.GetValueOrDefault("placeholder"), ObservationLimits.Text, redactor)
                )
            ),
            Selector = NonEmpty(Trace.BoundDescriptor(Redact(node.Selector, redactor))),
            InputPurpose = node.InputPurpose is null or "none" or "" ? null : node.InputPurpose,
            Within = within is null ? null : redactor.Redact(within),
            Position = position,
            TwinsWithoutTestId = twinsWithoutTestId ? true : null,
            CountedOnEarlierLook = countedOnEarlierLook ? true : null,
        };
    }

    private static string? NonEmpty(string? text) => string.IsNullOrEmpty(text) ? null : text;
}

/// <summary>Upstream's <c>CompletedToolCall</c>: a read-only project-tool call that returned, its input and output already checked to be plain, secret-free JSON.</summary>
/// <param name="Tool">The tool's name.</param>
/// <param name="Input">The input as stored.</param>
/// <param name="Output">What the tool returned, as JSON; a JSON <c>null</c> for a tool that returned nothing.</param>
internal sealed record CompletedToolCall(string Tool, JsonNode Input, JsonNode? Output);
