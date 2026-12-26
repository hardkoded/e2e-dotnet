// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// A recording of one verified <c>act</c>. Its file name is the hash of a trace cache key (<c>TraceCacheKeyHash</c>):
/// the cache schema, the replay policy version, the project, the test, the target, the engine's name and contract version, the app's
/// identity, the instruction's and params' digests, the agent's name, a digest of the agent's redacted context, and which repeat of
/// that same call in the attempt it is. The model id and the engine's package version are not part of the key.
/// </summary>
public sealed class CacheEntry
{
    public int Schema { get; set; } = 1;

    /// <summary>The test title. A secret value in it is masked.</summary>
    public string? Test { get; set; }

    /// <summary>
    /// Upstream's <c>recordedFor.targetId</c>: the name of the target the step ran on. Provenance, never read by a replay: the target is already in
    /// the key. A secret value in it is masked. Null on an entry recorded before it was stored.
    /// </summary>
    public string? TargetId { get; set; }

    public string? Instruction { get; set; }

    /// <summary>The engine platform the step ran on. Null on an entry recorded before it was stored.</summary>
    public string? Engine { get; set; }

    /// <summary>SHA-256 of the params as the key holds them, a placeholder for each unique value.</summary>
    public string? ParamsDigest { get; set; }

    /// <summary>Zero-based repeat of the step among identical acts in the attempt.</summary>
    public int? CallIndex { get; set; }

    /// <summary>Name of the configured agent the step ran with. A secret value in it is masked.</summary>
    public string? Agent { get; set; }

    /// <summary>
    /// Upstream's <c>recordedFor.actor</c>: the name of the context the step ran on, when it is one <c>context.create()</c> made. Part of the key,
    /// so two contexts given the same instruction record apart. Null for the test's own.
    /// </summary>
    public string? Actor { get; set; }

    /// <summary>
    /// Upstream's <c>recordedFor.identityDigest</c>: SHA-256 of the whole redacted test id, target id, and agent name, only when one of them
    /// is longer than an entry keeps or ends like a cut (<c>TextRules.BoundIsAmbiguous</c>): two steps whose stored text is the same
    /// share the digest only when their names differ in a secret value alone. Null on an entry recorded before it was stored, or whose names are kept whole.
    /// </summary>
    public string? IdentityDigest { get; set; }

    /// <summary>
    /// The configured model that recorded the step, as <see cref="IAgentModel.Name"/> spells it (provider and model id together).
    /// Null on an entry recorded before it was stored, or by an agent with no configured model. It never keys the entry.
    /// </summary>
    [JsonConverter(typeof(OptionalTextConverter))]
    public string? RecordedBy { get; set; }

    /// <summary>
    /// Upstream's <c>keyedBy</c>: the parts of the key outside the step itself, as they were when it was recorded. Provenance, never read
    /// by a replay: when a step's key no longer finds this entry, comparing it with the run's says what changed. Null on an older entry.
    /// </summary>
    [JsonConverter(typeof(KeyContextConverter))]
    public TraceKeyContext? KeyedBy { get; set; }

    /// <summary>
    /// Upstream's <c>summary</c> of a trace: the recorded run's verdict, which a whole replay answers with. Null on an entry recorded before
    /// it was stored: upstream refuses such an entry, the port keeps reading it and answers "step passed" (.NET-only leniency, so recorded
    /// caches stay readable).
    /// </summary>
    public string? Summary { get; set; }

    public string? Route { get; set; }

    public string? EndRoute { get; set; }

    public List<RecordedAction> Actions { get; set; } = [];

    /// <summary>Nodes on screen when the step passed and not when it began (<see cref="Anchors"/>).</summary>
    public List<RecordedTarget> Appeared { get; set; } = [];

    /// <summary>Nodes on screen when the step began and gone when it passed.</summary>
    public List<RecordedTarget> Gone { get; set; } = [];

    /// <summary>
    /// Upstream's <c>endWaitMs</c>: how long the recorded run took from its last action to its passing verdict, plus a margin. A replay
    /// waits up to this long for the recorded end state to show: the recorded run waited for its effect too (a report that takes half a
    /// minute), and the click alone proves nothing. Null on an entry recorded before it was stored.
    /// </summary>
    public int? EndWaitMs { get; set; }

    /// <summary>
    /// Whether <see cref="EndWaitMs"/> is well formed: absent, or between zero and <see cref="Trace.MaxTraceEndWaitMs"/>. Upstream's
    /// <c>readTrace</c>, which makes a malformed entry a miss.
    /// </summary>
    internal bool HasValidEndWait() => EndWaitMs is null or >= 0 and <= Trace.MaxTraceEndWaitMs;

    /// <summary>
    /// Upstream's <c>truncated</c>: the recording is withheld from replay because it cannot be stored faithfully: it passed the action cap
    /// (<see cref="Trace.MaxTraceActions"/>), a replay input held a secret or passed <see cref="Trace.MaxTraceInputChars"/>, or a target had no
    /// descriptor a replay could re-find it by. It still documents what happened; a replay never takes it (<c>decideTraceReplay</c>). Null when whole.
    /// </summary>
    public bool? Truncated { get; set; }

    /// <summary>
    /// Whether the entry is within the caps a recording keeps: at most <see cref="Trace.MaxTraceActions"/> actions, locations within
    /// <see cref="Trace.MaxTraceInputChars"/>, and at most <see cref="Trace.MaxTraceAnchors"/> anchors on each side of the delta, each a well
    /// formed descriptor (<see cref="RecordedTarget.HasValidDescriptor"/>). Upstream's <c>readActionTrace</c> and <c>readAnchors</c>, which make an
    /// entry over a cap a miss.
    /// </summary>
    internal bool HasValidCaps() =>
        Actions.Count <= Trace.MaxTraceActions
        && Summary is not { Length: > Trace.MaxTraceSummaryChars }
        && Route is not { Length: > Trace.MaxTraceInputChars }
        && EndRoute is not { Length: > Trace.MaxTraceInputChars }
        && Appeared.Count <= Trace.MaxTraceAnchors
        && Gone.Count
            <= (Actions.Any(action => action?.Param is not null) ? Trace.MaxBoundGoneAnchors : Trace.MaxTraceAnchors)
        && Appeared.All(anchor => anchor.HasValidDescriptor())
        && Gone.All(anchor => anchor.HasValidDescriptor());

    private const int MaxRecordedByChars = 300;

    /// <summary>
    /// Whether the fields that name the step are well formed: each absent, or nonblank text within <see cref="Trace.MaxTraceDescriptorChars"/> (the params digest is lowercase SHA-256 hex, the repeat index is not negative).
    /// Upstream's <c>readProvenance</c> (<c>cache/trace-read.ts</c>), which makes a malformed <c>recordedFor</c> a miss.
    /// </summary>
    internal bool HasValidProvenance() =>
        IsDescriptor(Test)
        && IsDescriptor(TargetId)
        && IsDescriptor(Agent)
        && IsDescriptor(Actor)
        && IsOptionalDigest(ParamsDigest)
        && IsOptionalDigest(IdentityDigest)
        && CallIndex is null or >= 0;

    // Upstream's isOptionalDigest: absent, or a lowercase SHA-256 hex digest.
    private static bool IsOptionalDigest(string? value) =>
        value is null || value.Length == 64 && value.All(char.IsAsciiHexDigitLower);

    private static bool IsDescriptor(string? value) =>
        value is null || !string.IsNullOrWhiteSpace(value) && value.Length <= Trace.MaxTraceDescriptorChars;

    /// <summary>
    /// Upstream's <c>readRecordedModel</c>: the model attribution when it is nonblank text within its budget, else null. A malformed
    /// attribution never makes a recording unreadable.
    /// </summary>
    internal static string? ReadRecordedBy(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.Length > MaxRecordedByChars ? null : value;

    /// <summary>A shallow copy of this entry, which the trace template rewrites.</summary>
    internal CacheEntry Copy() => (CacheEntry)MemberwiseClone();

    /// <summary>Sets the fields that name the step this entry is recorded for, from <paramref name="step"/>.</summary>
    internal void SetStep(CacheEntry step)
    {
        Test = step.Test;
        TargetId = step.TargetId;
        Instruction = step.Instruction;
        Engine = step.Engine;
        ParamsDigest = step.ParamsDigest;
        CallIndex = step.CallIndex;
        Agent = step.Agent;
        Actor = step.Actor;
        IdentityDigest = step.IdentityDigest;
        KeyedBy = step.KeyedBy;
    }
}

/// <summary>Reads a string and takes any other JSON value for no text, so a malformed optional field never makes a recording unreadable.</summary>
internal sealed class OptionalTextConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            return reader.GetString();
        }

        reader.Skip();
        return null;
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}

public sealed class RecordedAction
{
    public string Kind { get; set; } = "";

    /// <summary>
    /// Upstream's <c>summary</c> of a recorded action (<c>AgentActions.DescribeAction</c>): redacted, bounded prose, <c>tap button "Approve"</c>,
    /// the only view a mid-step hand-off notice shows. Secret values never appear, a secret's name stands in. Null on an action recorded before
    /// the summary was stored: upstream refuses such an entry, the port keeps reading it (.NET-only leniency, so recorded caches stay readable).
    /// </summary>
    public string? Summary { get; set; }

    /// <summary>
    /// Upstream's <c>screens</c> of a <c>scrollUntil</c> before it is recorded: how many pages it took, which only the summary says, never the
    /// trace, since a replay pages for itself. Not stored.
    /// </summary>
    [JsonIgnore]
    internal int? Screens { get; set; }

    /// <summary>
    /// The target as it was described, which the summary reads: the stored fields keep only what replay checks
    /// (<see cref="AgentActions.RecordingTarget"/>). Not stored.
    /// </summary>
    [JsonIgnore]
    internal RecordedTarget? Described { get; set; }

    /// <summary>The <see cref="Described"/> of a <c>drag</c>'s drop target. Not stored.</summary>
    [JsonIgnore]
    internal RecordedTarget? DescribedDestination { get; set; }

    /// <summary>Whether <see cref="Summary"/> is well formed: absent, or within <see cref="Trace.MaxTraceSummaryChars"/>. Upstream's <c>readBoundedText</c>, which makes an oversized summary a miss.</summary>
    internal bool HasValidSummary() => Summary is not { Length: > Trace.MaxTraceSummaryChars };

    public string? Role { get; set; }

    public string? Name { get; set; }

    public string? TestId { get; set; }

    /// <summary>
    /// Upstream's <c>within</c>: the key of the container the target sat in (a row's first cell), with secrets redacted. Relocation
    /// requires the same key, so one row's "Delete" is never taken for another's. Null when the target sat in no named container.
    /// </summary>
    public string? Within { get; set; }

    /// <summary>
    /// Upstream's <c>placeholder</c> of the target descriptor: the placeholder of the field the action named, with secrets redacted. A field
    /// named only by its placeholder relocates by it. Null when the target has none.
    /// </summary>
    public string? Placeholder { get; set; }

    /// <summary>
    /// Upstream's <c>selector</c> of the target descriptor: the structural selector the engine reported for the node, with secrets redacted.
    /// Provenance only: relocation never reads it, and an anchor leaves it out (upstream's <c>anchors.ts</c> strips it).
    /// </summary>
    public string? Selector { get; set; }

    /// <summary>Upstream's <c>inputPurpose</c> of the target descriptor, such as <c>password</c>. Null for <c>none</c> and for a target that is no field.</summary>
    public string? InputPurpose { get; set; }

    /// <summary>Upstream's <c>withinTestId</c> of the target descriptor: a unique ancestor test id that scopes a repeated control.</summary>
    public string? WithinTestId { get; set; }

    /// <summary>
    /// Upstream's <c>actionLabel</c> of the target descriptor: the label of a control found by its test id. A replay that finds the id under
    /// another label stops. It never finds a control by itself.
    /// </summary>
    public string? ActionLabel { get; set; }

    /// <summary>
    /// Upstream's <c>actionLabelPattern</c> of the target descriptor: a hand-written <see cref="ActionLabel"/> that lets the trailing counter
    /// change, such as <c>Checkout ({integer})</c>.
    /// </summary>
    public string? ActionLabelPattern { get; set; }

    /// <summary>Upstream's <c>alertText</c> of the target descriptor: the message the dialog that holds the target must show.</summary>
    public string? AlertText { get; set; }

    /// <summary>
    /// Upstream's <c>position</c> of the target descriptor: where the target stood among the controls its own description matched on the screen it
    /// was acted on (<see cref="Relocate.DescribePosition"/>). Null when the description named it alone.
    /// </summary>
    public TracePosition? Position { get; set; }

    /// <summary>
    /// Upstream's <c>twinsWithoutTestId</c> of the target descriptor: set only on a target recorded by its test id when its other fields matched
    /// other controls too. Replay falls back to those fields once the test id is gone; this tells it a lone match there is as likely a twin, so it
    /// diverges instead. A target recorded before this field existed lacks it and is matched as it was.
    /// </summary>
    public bool? TwinsWithoutTestId { get; set; }

    /// <summary>
    /// Upstream's <c>countedOnEarlierLook</c> of the target descriptor: set when <see cref="Position"/> or <see cref="TwinsWithoutTestId"/> was
    /// counted on the look an earlier action of the same step had already run from, so replay does not stop on a lone match for that count.
    /// </summary>
    public bool? CountedOnEarlierLook { get; set; }

    /// <summary>Whether <see cref="Position"/>, and the position of every other target the action holds, is well formed: absent, or two integers with the index below the count. Upstream's <c>readPosition</c>.</summary>
    internal bool HasValidPosition() =>
        (Position?.IsValid() ?? true)
        && (Destination?.Position?.IsValid() ?? true)
        && (Under?.Target?.Position?.IsValid() ?? true)
        && (From?.Under?.Target?.Position?.IsValid() ?? true)
        && (To?.Under?.Target?.Position?.IsValid() ?? true);

    public string? Value { get; set; }

    public string? Key { get; set; }

    /// <summary>
    /// Upstream's <c>replace</c> of a <c>typeText</c>: whether the field's value was cleared before the text went in. Present on a
    /// <c>typeText</c> and on no other action.
    /// </summary>
    public bool? Replace { get; set; }

    /// <summary>
    /// Upstream's <c>derived</c> of a <c>tool</c> gap: the rule that made a typed value this run's data (<see cref="DerivedReason"/>), set only
    /// on the gap a fill recorded in place of its value. A replay stops at the gap whatever its rule, which only names the hand-off.
    /// </summary>
    public DerivedReason? Derived { get; set; }

    /// <summary>
    /// Whether the keyboard fields are well formed: a <c>typeText</c> holds a bounded <see cref="Value"/> and <see cref="Replace"/>, a
    /// <c>pressKey</c> holds a <see cref="Key"/> of one to 64 characters, and no other action holds a <see cref="Replace"/>. Upstream's
    /// <c>readAction</c>, which makes a malformed entry a miss.
    /// </summary>
    internal bool HasValidKeyboard() =>
        Kind switch
        {
            "typeText" => Value is { Length: <= Trace.MaxTraceInputChars } && Replace is not null && Key is null,
            "pressKey" => Key is { Length: > 0 and <= 64 } && Value is null && Replace is null,
            _ => Replace is null,
        };

    /// <summary>
    /// On a <c>fill</c> of a fresh input, the JSON Pointer of the <c>unique()</c> param it fills (upstream's <c>value: { param }</c>), in place of
    /// <see cref="Value"/>. Null on every other action.
    /// </summary>
    public string? Param { get; set; }

    public string? Url { get; set; }

    /// <summary><c>up</c>, <c>down</c>, <c>left</c>, or <c>right</c> for <c>scroll</c> and <c>scrollUntil</c>.</summary>
    public string? Direction { get; set; }

    /// <summary>Consecutive identical scrolls folded into one action. Null means one.</summary>
    public int? Times { get; set; }

    /// <summary>
    /// The text a <c>scrollUntil</c> paged toward and the name of a project tool a <c>tool</c> gap ran; on every other action, upstream's
    /// <c>text</c> of the target descriptor: the text of the node when it differs from its name, with secrets redacted.
    /// </summary>
    public string? Text { get; set; }

    /// <summary>
    /// The text of the node a <c>scrollUntil</c> paged to, which is the <c>text</c> of its target descriptor (upstream's <c>target.text</c>). It is
    /// kept apart from <see cref="Text"/>, because that holds the text the action paged toward. Internal: a stored field the reader checks, not
    /// public API. Null when the node names no text, and on every other action.
    /// </summary>
    [JsonInclude]
    internal string? TargetText { get; set; }

    /// <summary>
    /// Upstream's <c>spans</c>: the share of the viewport the scrolled list covered when recorded, 0 to 1. A list that filled the screen
    /// (<see cref="CacheKeys.MainListShare"/>) scrolls as the viewport does when a replay cannot re-find it; a smaller region never does.
    /// Null for a scroll with no list, and for a list on an engine that does not measure the viewport.
    /// </summary>
    public double? Spans { get; set; }

    /// <summary>Whether <see cref="Spans"/> is well formed: absent, or between zero and one on a <c>scroll</c> or <c>scrollUntil</c>. Upstream's <c>readAction</c>.</summary>
    internal bool HasValidSpans() => Spans is null || (Kind is "scroll" or "scrollUntil" && Spans is >= 0 and <= 1);

    /// <summary>
    /// Upstream's <c>paths</c> of an <c>upload</c>: the files attached, by project-relative path as the executor gave them. A replay input like a
    /// typed value, expanded with the call's params and authorized against the project root again before it reaches the engine.
    /// </summary>
    public List<string>? Paths { get; set; }

    /// <summary>
    /// Whether <see cref="Paths"/> is well formed: an <c>upload</c> holds one to <see cref="Trace.MaxTraceUploadPaths"/> non-empty paths and
    /// every other action none. Upstream's <c>readInputPaths</c>, which makes a malformed entry a miss.
    /// </summary>
    internal bool HasValidPaths() =>
        Kind == "upload"
            ? Paths is { Count: > 0 and <= Trace.MaxTraceUploadPaths }
                && Paths.All(path => !string.IsNullOrEmpty(path) && path.Length <= Trace.MaxTraceInputChars)
            : Paths is null;

    /// <summary>
    /// The viewport point of a <c>tapAt</c> or <c>hoverAt</c>, in CSS pixels, where the model aimed (upstream's <c>PointAction.point</c>). Replayed as
    /// given on a viewport of <see cref="Viewport"/>'s size, or at <see cref="Under"/>'s place in the live node.
    /// </summary>
    public Point? Point { get; set; }

    /// <summary>The size of the viewport a point action was placed in, the precondition of its replay (upstream's <c>viewport</c> of a point action).</summary>
    public TraceViewport? Viewport { get; set; }

    /// <summary>
    /// Upstream's <c>within</c> of a point action: the listed node that held the point and the point's place inside its box, when the node has
    /// a durable descriptor. Replay re-finds the node and acts at the same place in its live box, so a layout shift moves the point with it.
    /// </summary>
    public RecordedPointPlace? Under { get; set; }

    /// <summary>The start of a <c>dragAt</c> or <c>swipeAt</c>, placed the way a point action's one point is.</summary>
    public RecordedPointEnd? From { get; set; }

    /// <summary>The end of a <c>dragAt</c>, or of a <c>swipeAt</c> (which keeps its path from the start and holds no node at the end).</summary>
    public RecordedPointEnd? To { get; set; }

    /// <summary>
    /// Whether the target the action holds flat is well formed. A targeted verb (<see cref="E2E.Cache.TraceRecorder.TargetedKinds"/>) must hold a
    /// descriptor a replay can read: one that names the node, with no field over its budget (<see cref="RecordedTarget.HasValidDescriptor"/>).
    /// A <c>scroll</c> holds its target optionally, so one with no field reads as no target, and one with fields must be well formed. A
    /// <c>scrollUntil</c>'s target is read with its own <see cref="TargetText"/>, not <see cref="Text"/>, which holds the text it pages toward. Upstream's
    /// <c>readDescriptor</c> on the <c>target</c> of each node action, which makes a target that names nothing a miss.
    /// </summary>
    internal bool HasValidTarget() =>
        (Kind == "scrollUntil" || TargetText is null)
        && Kind switch
        {
            _ when E2E.Cache.TraceRecorder.TargetedKinds.Contains(Kind) => TargetDescriptor().HasValidDescriptor(),
            "scroll" or "scrollUntil" when HasTargetFields() => TargetDescriptor().HasValidDescriptor(),
            _ => true,
        };

    /// <summary>The target the action names, read as upstream's <c>target</c>: a <c>scrollUntil</c> takes its text from <see cref="TargetText"/>.</summary>
    private RecordedTarget TargetDescriptor()
    {
        var target = E2E.Cache.TraceRecorder.TargetOf(this);
        target.Text = Kind == "scrollUntil" ? TargetText : target.Text;
        return target;
    }

    /// <summary>
    /// Whether the action holds a target. A present target counts even when a field is empty, and a position alone does not make one: the
    /// port's recorder writes a position for an unnamed list container with no field to name it by, and a stored recording must still read.
    /// .NET-only leniency; upstream's <c>describePlaced</c> drops such a target.
    /// </summary>
    private bool HasTargetFields()
    {
        var target = TargetDescriptor();
        return target.Role is not null
            || target.Name is not null
            || target.TestId is not null
            || target.Within is not null
            || target.WithinTestId is not null
            || target.ActionLabel is not null
            || target.ActionLabelPattern is not null
            || target.AlertText is not null
            || target.Text is not null
            || target.Placeholder is not null
            || target.InputPurpose is not null;
    }

    /// <summary>
    /// Whether the point fields are well formed: a <c>tapAt</c> or <c>hoverAt</c> holds a finite <see cref="Point"/> and a positive
    /// <see cref="Viewport"/>, a <c>dragAt</c> or <c>swipeAt</c> holds both ends and a viewport, and every other action holds none of them. Upstream's
    /// <c>readAction</c>, which makes a malformed entry a miss.
    /// </summary>
    internal bool HasValidPoints() =>
        Kind switch
        {
            "tapAt" or "hoverAt" => Point is { } point
                && RecordedPointPlace.IsFinite(point)
                && Viewport is { Width: > 0, Height: > 0 }
                && From is null
                && To is null
                && (Under?.IsValid() ?? true),
            "dragAt" or "swipeAt" => Point is null
                && Under is null
                && Viewport is { Width: > 0, Height: > 0 }
                && From is { } from
                && from.IsValid()
                && To is { } to
                && to.IsValid(),
            _ => Point is null && Viewport is null && Under is null && From is null && To is null,
        };

    /// <summary>The viewport a <c>resize</c> set, in CSS pixels, replayed as given (upstream's <c>size</c> of a <c>ResizeAction</c>). Null on every other action.</summary>
    public TraceViewport? Size { get; set; }

    /// <summary>
    /// Whether <see cref="Size"/> is well formed: a <c>resize</c> holds one whose sides are within <see cref="Geometry.ViewportLimits"/>, and
    /// every other action none. Upstream's <c>readAction</c>, which makes a malformed entry a miss.
    /// </summary>
    internal bool HasValidSize() =>
        Kind == "resize"
            ? Size is { } size && Geometry.ViewportLimits.Fits(size.Width) && Geometry.ViewportLimits.Fits(size.Height)
            : Size is null;

    /// <summary>
    /// The open tab a <c>switchTab</c> shows or a <c>closeTab</c> closes, by its zero-based place in the order the tabs opened, replayed as given
    /// (upstream's <c>tab</c> of a <c>SwitchTabAction</c> and a <c>CloseTabAction</c>). Null on every other action.
    /// </summary>
    public int? Tab { get; set; }

    /// <summary>
    /// Whether <see cref="Tab"/> is well formed: a <c>switchTab</c> or <c>closeTab</c> holds a place from zero, and every other action none.
    /// Upstream's <c>readAction</c>, which makes a malformed entry a miss.
    /// </summary>
    internal bool HasValidTab() => Kind is "switchTab" or "closeTab" ? Tab is >= 0 : Tab is null;

    /// <summary>
    /// Upstream's <c>destination</c> of a <c>drag</c>: the node the source was dropped on, described like the source with the container it
    /// sat in. A replay re-finds both ends on one screen before it drags. Null on every other action.
    /// </summary>
    public RecordedTarget? Destination { get; set; }

    /// <summary>
    /// Whether <see cref="Destination"/> is well formed: a <c>drag</c> holds one that names a node, and every other action none.
    /// Upstream's <c>readAction</c>, which makes a drag that lost its destination a miss.
    /// </summary>
    internal bool HasValidDestination() =>
        Kind == "drag"
            ? Destination is { } destination
                && (
                    destination.Role is not null
                    || destination.Name is not null
                    || destination.TestId is not null
                    || destination.WithinTestId is not null
                )
                && destination.HasValidDescriptor()
            : Destination is null;

    /// <summary>
    /// Whether the replay inputs are within <see cref="Trace.MaxTraceInputChars"/>: a typed or selected <see cref="Value"/>, a navigated <see cref="Url"/>,
    /// and the <see cref="Text"/> a <c>scrollUntil</c> pages toward. Upstream's <c>readTypedValue</c> and <c>readInputText</c>, which make an oversized
    /// input a miss: a recording never holds one, since it poisons the trace instead (<see cref="CacheEntry.Truncated"/>).
    /// </summary>
    internal bool HasValidInputs() =>
        (
            Param is null
            || (Kind == "fill" && Value is null && Param.StartsWith('/') && Param.Length <= Trace.MaxTraceInputChars)
        )
        && Value is not { Length: > Trace.MaxTraceInputChars }
        && Url is not { Length: > Trace.MaxTraceInputChars }
        && (Kind != "scrollUntil" || Text is not { Length: > Trace.MaxTraceInputChars });

    /// <summary>Upstream's <c>tool</c> of a <c>callTool</c>: the name of the read-only project tool the replay runs again. Null on every other action.</summary>
    public string? Tool { get; set; }

    /// <summary>
    /// Upstream's <c>input</c> of a <c>callTool</c>: the JSON the replay hands the tool, as the call had it. Null on every other action.
    /// </summary>
    public JsonNode? Input { get; set; }

    /// <summary>
    /// Upstream's <c>outputDigest</c> of a <c>callTool</c>: the SHA-256 of what the tool returned. A
    /// replay goes on only when the tool returns output that digests to it again. Null on every other action.
    /// </summary>
    public string? OutputDigest { get; set; }

    /// <summary>
    /// Whether the <c>callTool</c> fields are well formed: a <c>callTool</c> holds a bounded <see cref="Tool"/> name, an <see cref="Input"/> a
    /// recording admits (<see cref="ToolCall.ReadToolInputJson"/>) and a lowercase SHA-256 <see cref="OutputDigest"/>, and no other action
    /// holds any of them. Upstream's <c>readAction</c> for <c>callTool</c>, which makes a malformed entry a miss.
    /// </summary>
    internal bool HasValidCallTool() =>
        Kind == "callTool"
            ? Tool is { Length: > 0 and <= Trace.MaxTraceDescriptorChars }
                && Input is not null
                && ToolCall.ReadToolInputJson(Input) is not null
                && OutputDigest is { Length: 64 } digest
                && digest.All(char.IsAsciiHexDigitLower)
            : Tool is null && Input is null && OutputDigest is null;

    /// <summary>A shallow copy of this action, which the trace template rewrites.</summary>
    internal RecordedAction Copy() => (RecordedAction)MemberwiseClone();

    /// <summary>Keys a <c>tap</c>, <c>doubleTap</c>, or <c>secondaryTap</c> held for the click, replayed with it. Null holds none.</summary>
    public List<string>? Modifiers { get; set; }

    /// <summary>
    /// Whether <see cref="Modifiers"/> is well formed: absent, or on a <c>tap</c>, <c>doubleTap</c>, or <c>secondaryTap</c> as a non-empty list of
    /// distinct key modifier names. Upstream's <c>readModifiers</c>, which makes a malformed entry a miss.
    /// </summary>
    internal bool HasValidModifiers() =>
        Modifiers is null
        || (
            Kind is "tap" or "doubleTap" or "secondaryTap"
            && Modifiers.Count > 0
            && Modifiers.Distinct(StringComparer.Ordinal).Count() == Modifiers.Count
            && Modifiers.All(name => KeyModifiers.TryParse(name, out _))
        );
}

/// <summary>
/// Upstream's <c>within</c> of a <c>TracePointEnd</c>: the node a bare point sat in, and the point's place inside its box. Upstream types it
/// inline (<c>{ target, fx, fy }</c>); C# has no inline object type, so it is a class (.NET-only name). The property that holds it is
/// <c>Under</c>, because <see cref="RecordedAction.Within"/> already names a container key here.
/// </summary>
public sealed class RecordedPointPlace
{
    /// <summary>How a replay re-finds the node: its role, label, test id and container key.</summary>
    public RecordedTarget? Target { get; set; }

    /// <summary>The point's place across the node's box, 0 at the left edge and 1 at the right.</summary>
    public double Fx { get; set; }

    /// <summary>The point's place down the node's box, 0 at the top edge and 1 at the bottom.</summary>
    public double Fy { get; set; }

    internal static bool IsFinite(Point point) => double.IsFinite(point.X) && double.IsFinite(point.Y);

    internal bool IsValid() => Target is { } target && target.HasValidDescriptor() && IsFraction(Fx) && IsFraction(Fy);

    // Upstream's isFraction: a place inside a box is a number from 0 to 1.
    private static bool IsFraction(double value) => value is >= 0 and <= 1;

    internal RecordedPointPlace Copy() => (RecordedPointPlace)MemberwiseClone();
}

/// <summary>Upstream's <c>TracePointEnd</c>: a recorded point and, when a listed node with a durable descriptor contained it, its place inside that node's box.</summary>
public sealed class RecordedPointEnd
{
    /// <summary>
    /// The point the end was placed at. Null when a stored end lost it: upstream's <c>readPointEnd</c> then reads the end as undefined, so
    /// <see cref="TraceRead.ReadTraceEntry(CacheEntry?)"/> makes the entry a miss, where a 0,0 default would replay a point nobody recorded.
    /// </summary>
    public Point? Point { get; set; }

    public RecordedPointPlace? Under { get; set; }

    internal bool IsValid() => Point is { } point && RecordedPointPlace.IsFinite(point) && (Under?.IsValid() ?? true);

    internal RecordedPointEnd Copy() => (RecordedPointEnd)MemberwiseClone();
}

/// <summary>
/// Upstream's <c>TracePosition</c>: the place of a target among the <see cref="Of"/> controls its description matched, counted from zero in
/// document order. Strict number handling: a count stored as text is not a count.
/// </summary>
[JsonNumberHandling(JsonNumberHandling.Strict)]
public sealed class TracePosition
{
    public int Index { get; set; }

    public int Of { get; set; }

    /// <summary>
    /// Upstream's <c>readPosition</c>: a well-formed position holds a count of one to <see cref="Trace.MaxTracePositionOf"/> and an index inside
    /// it. <c>of: 1</c> is an anonymous or minted-test-id target counted alone; a named target never records a position under two.
    /// </summary>
    internal bool IsValid() => Of is >= 1 and <= Trace.MaxTracePositionOf && Index >= 0 && Index < Of;
}

public sealed class RecordedTarget
{
    public string? Role { get; set; }

    public string? Name { get; set; }

    public string? TestId { get; set; }

    /// <summary>Upstream's <c>within</c>: the key of the container the target sat in. See <see cref="RecordedAction.Within"/>.</summary>
    public string? Within { get; set; }

    /// <summary>Upstream's <c>withinTestId</c>. See <see cref="RecordedAction.WithinTestId"/>.</summary>
    public string? WithinTestId { get; set; }

    /// <summary>Upstream's <c>actionLabel</c>. See <see cref="RecordedAction.ActionLabel"/>.</summary>
    public string? ActionLabel { get; set; }

    /// <summary>Upstream's <c>actionLabelPattern</c>. See <see cref="RecordedAction.ActionLabelPattern"/>.</summary>
    public string? ActionLabelPattern { get; set; }

    /// <summary>Upstream's <c>alertText</c>. See <see cref="RecordedAction.AlertText"/>.</summary>
    public string? AlertText { get; set; }

    /// <summary>An anchor's text when it differs from its name, with secrets redacted.</summary>
    public string? Text { get; set; }

    /// <summary>An anchor's placeholder.</summary>
    public string? Placeholder { get; set; }

    /// <summary>The target descriptor's structural selector, provenance only (see <see cref="RecordedAction.Selector"/>). Anchors never set it.</summary>
    public string? Selector { get; set; }

    /// <summary>An anchor's input purpose, such as <c>password</c>. Null for <c>none</c>.</summary>
    public string? InputPurpose { get; set; }

    /// <summary>An anchor's value, with secrets redacted. Null for an empty or secure field.</summary>
    public string? Value { get; set; }

    /// <summary>Upstream's <c>position</c>: where the target stood among the controls its own description matched. See <see cref="RecordedAction.Position"/>.</summary>
    public TracePosition? Position { get; set; }

    /// <summary>
    /// Upstream's <c>twinsWithoutTestId</c> of the target descriptor: set only on a target recorded by its test id when its other fields matched
    /// other controls too. Replay falls back to those fields once the test id is gone; this tells it a lone match there is as likely a twin, so it
    /// diverges instead. A target recorded before this field existed lacks it and is matched as it was.
    /// </summary>
    public bool? TwinsWithoutTestId { get; set; }

    /// <summary>
    /// Upstream's <c>countedOnEarlierLook</c> of the target descriptor: set when <see cref="Position"/> or <see cref="TwinsWithoutTestId"/> was
    /// counted on the look an earlier action of the same step had already run from, so replay does not stop on a lone match for that count.
    /// </summary>
    public bool? CountedOnEarlierLook { get; set; }

    /// <summary>An anchor's <c>checked</c>, <c>expanded</c>, <c>pressed</c>, and <c>selected</c> states that are on. Null for none.</summary>
    public List<string>? States { get; set; }

    /// <summary>
    /// Whether the descriptor is one a replay can re-find: a text field names the node (an empty one names nothing), no text field is over
    /// <see cref="Trace.MaxTraceDescriptorChars"/>, and <see cref="Position"/> and <see cref="States"/> are well formed. Upstream's
    /// <c>readDescriptor</c>, which makes a target with no field, or with a field over its budget, a miss.
    /// </summary>
    internal bool HasValidDescriptor() =>
        TextFields.Any(field => !string.IsNullOrEmpty(field))
        && TextFields.All(field => field is not { Length: > Trace.MaxTraceDescriptorChars })
        && Selector is not { Length: > Trace.MaxTraceDescriptorChars }
        && (Position?.IsValid() ?? true)
        && HasValidActionLabel()
        && HasValidFlags()
        && HasValidStates();

    /// <summary>
    /// Whether the placement flags are well formed. Upstream's <c>readDescriptor</c>: <see cref="TwinsWithoutTestId"/> is <c>true</c> and rides on a
    /// target with a test id; <see cref="CountedOnEarlierLook"/> is <c>true</c> and qualifies a count (<see cref="Position"/> or
    /// <see cref="TwinsWithoutTestId"/>).
    /// </summary>
    internal bool HasValidFlags() =>
        (TwinsWithoutTestId is null || (TwinsWithoutTestId == true && TestId is not null))
        && (
            CountedOnEarlierLook is null
            || (CountedOnEarlierLook == true && (Position is not null || TwinsWithoutTestId is not null))
        );

    private IEnumerable<string?> TextFields =>
        [
            Role,
            Name,
            TestId,
            Within,
            WithinTestId,
            ActionLabel,
            ActionLabelPattern,
            AlertText,
            Text,
            Placeholder,
            InputPurpose,
            Value,
        ];

    // Upstream's readDescriptor: only a hand-written pattern varies the trailing counter, and never beside a literal label.
    private bool HasValidActionLabel() =>
        ActionLabelPattern is null
        || (ActionLabel is null && ActionLabelPattern.EndsWith(" ({integer})", StringComparison.Ordinal));

    /// <summary>
    /// Whether <see cref="States"/> is well formed: absent, or a non-empty list of <see cref="Trace.TraceAnchorStates"/>, each once, in sorted order, as
    /// the anchors write them. Upstream's <c>readStates</c>, which makes an anchor with any other states a miss.
    /// </summary>
    internal bool HasValidStates() =>
        States is null
        || (
            States.Count > 0
            && States.All(state => state is not null && Trace.TraceAnchorStates.Contains(state))
            && States.Zip(States.Skip(1)).All(pair => string.CompareOrdinal(pair.First, pair.Second) < 0)
        );

    /// <summary>A shallow copy of this node, which the trace template rewrites.</summary>
    internal RecordedTarget Copy() => (RecordedTarget)MemberwiseClone();

    /// <summary>A node as every report line that names one reads it (upstream's <c>targetLabel</c>): its role, then its label in quotes.</summary>
    internal static string TargetLabel(RecordedTarget target)
    {
        var label = target.Name ?? target.Text ?? target.Placeholder ?? target.TestId ?? "";
        var role = target.Role ?? "node";
        return label.Length == 0 ? role : role + " " + LocatorExpect.Quote(TextRules.Bound(label, 40));
    }
}

public sealed class CacheLookup
{
    public CacheEntry? Entry { get; init; }

    /// <summary><c>no-entry</c> or <c>invalid-entry</c> (an unreadable or oversized entry, or a key that is not a SHA-256 digest) when <see cref="Entry"/> is null.</summary>
    public string? Reason { get; init; }
}

/// <summary>
/// Where the replay cache keeps its entries: the file store by default, or a host's own through <c>cache.store</c> (upstream's <c>CacheStore</c>,
/// <c>cache/store.ts</c>).
/// </summary>
public interface IStepCache
{
    /// <summary>Upstream's <c>CacheStore.writable</c>: false when the store never writes or deletes. Its digest in the config is this flag.</summary>
    bool Writable { get; }

    CacheLookup Read(string key);

    /// <summary>Persists one trace, returning its size in bytes, or null when not written (upstream's <c>write</c> returns <c>{ bytes } | undefined</c>).</summary>
    int? Write(string key, CacheEntry entry);

    /// <summary>Returns when the entry is absent; throws when deletion fails, so the best-effort caller can avoid reporting a successful eviction.</summary>
    void Delete(string key);
}

/// <summary>JSON files in a directory, one per cache key. An entry over the byte cap is ignored on read and not written.</summary>
public sealed class FileStepCache : IStepCache
{
    public const int SchemaVersion = 1;

    /// <summary>Hard wire ceiling on one entry, on both the read and the write path (upstream's <c>MAX_CACHE_WIRE_BYTES</c>).</summary>
    public const int MaxCacheWireBytes = 1_048_576;

    private readonly string _directory;
    private readonly int _maxBytes;

    // Key hashes by the step each entry was recorded for, read once on the first strict miss that asks.
    private Dictionary<string, List<string>>? _recordings;

    // Upstream's `FileCacheStore.keyHashes` step: the entry files of the directory. A seam for a test to fail the listing.
    internal Func<string, IEnumerable<string>> EnumerateEntryFiles { get; set; } =
        directory => Directory.EnumerateFiles(directory, "*.json");

    public FileStepCache(string directory)
        : this(directory, MaxCacheWireBytes, true) { }

    /// <summary>
    /// Upstream's <c>FileCacheStoreOptions</c> as arguments: <paramref name="maxBytes"/> is the entry size cap for tests (production passes
    /// the wire ceiling, which clamps it); a store that is not <paramref name="writable"/> never writes and never deletes.
    /// </summary>
    public FileStepCache(string directory, int maxBytes, bool writable)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _directory = directory;
        _maxBytes = Math.Min(maxBytes, MaxCacheWireBytes);
        Writable = writable;
    }

    /// <summary>False when the store never writes or deletes (upstream's <c>FileCacheStore.writable</c>).</summary>
    public bool Writable { get; }

    /// <summary>The directory the entry files are in, where a trace page names a step's entry.</summary>
    internal string CacheDirectory => _directory;

    public CacheLookup Read(string key)
    {
        var path = EntryPath(key);
        if (path is null)
        {
            return new CacheLookup { Reason = "invalid-entry" };
        }

        if (!File.Exists(path))
        {
            return new CacheLookup { Reason = "no-entry" };
        }

        var info = new FileInfo(path);
        if (info.Length > _maxBytes)
        {
            return new CacheLookup { Reason = "invalid-entry" };
        }

        try
        {
            var entry = JsonSerializer.Deserialize<CacheEntry>(File.ReadAllText(path), JsonDefaults.Options);
            if (entry is null || entry.Schema != SchemaVersion)
            {
                return new CacheLookup { Reason = "invalid-entry" };
            }

            return new CacheLookup { Entry = entry };
        }
        catch (JsonException)
        {
            return new CacheLookup { Reason = "invalid-entry" };
        }
        catch (IOException)
        {
            return new CacheLookup { Reason = "invalid-entry" };
        }
    }

    /// <summary>
    /// Persists one entry, returning its size in bytes, or null when not written: the store is not writable, or the entry is over the byte cap.
    /// </summary>
    public int? Write(string key, CacheEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (!Writable)
        {
            return null;
        }

        var path = EntryPath(key);
        if (path is null)
        {
            return null;
        }

        var serialized = JsonSerializer.Serialize(entry, JsonDefaults.Options);
        var bytes = Encoding.UTF8.GetByteCount(serialized);
        if (bytes > _maxBytes)
        {
            return null;
        }

        Directory.CreateDirectory(_directory);
        AtomicWrite.WriteFileAtomic(path, serialized);
        return bytes;
    }

    public void Delete(string key)
    {
        if (!Writable)
        {
            return;
        }

        var path = EntryPath(key);
        if (path is null)
        {
            return;
        }

        try
        {
            // A missing file is no error; a missing directory is the same absence. Anything else throws, so the caller
            // does not report an eviction that did not happen.
            File.Delete(path);
        }
        catch (DirectoryNotFoundException)
        {
            // The entry is absent.
        }
    }

    /// <summary>
    /// The key of an entry recorded for the same step as <paramref name="step"/> under a key other
    /// than <paramref name="key"/>, with the key context it recorded, or null. Only an entry that records the whole step counts: one
    /// written before the engine, params, repeat, and agent were stored could be another call of
    /// the same instruction. Strict mode uses it to tell a step whose key changed under its
    /// recording from a step that was never recorded. <paramref name="unlisted"/> is true when the cache directory could not be listed, so
    /// nothing says whether the step was ever recorded (upstream's <c>'unlisted'</c>).
    /// </summary>
    internal (string Key, TraceKeyContext? KeyedBy)? UnderAnotherKey(string key, CacheEntry step, out bool unlisted)
    {
        unlisted = false;
        var stepKey = StepKey(step);
        if (stepKey is null)
        {
            return null;
        }

        try
        {
            _recordings ??= ListRecordings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            unlisted = true;
            return null;
        }

        foreach (var candidate in _recordings.GetValueOrDefault(stepKey) ?? [])
        {
            // Listed once: an entry evicted since is no evidence.
            if (!string.Equals(candidate, key, StringComparison.Ordinal) && TryRead(candidate) is { } recorded)
            {
                return (candidate, recorded.KeyedBy);
            }
        }

        return null;
    }

    private Dictionary<string, List<string>> ListRecordings()
    {
        var recordings = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (!Directory.Exists(_directory))
        {
            return recordings;
        }

        foreach (var path in EnumerateEntryFiles(_directory))
        {
            var key = Path.GetFileNameWithoutExtension(path);
            if (!IsKeyHash(key))
            {
                continue;
            }

            // An entry with no actions, and a truncated one, never replays under any key, so neither is ever the reason a step is stale.
            var entry = TryRead(key);
            var stepKey = entry is { Actions.Count: > 0, Truncated: not true } ? StepKey(entry) : null;
            if (stepKey is not null)
            {
                if (!recordings.TryGetValue(stepKey, out var keys))
                {
                    recordings[stepKey] = keys = [];
                }

                keys.Add(key);
            }
        }

        return recordings;
    }

    // An entry that vanished or cannot be read since the listing is no evidence either way.
    private CacheEntry? TryRead(string key)
    {
        try
        {
            return Read(key).Entry;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? StepKey(CacheEntry step)
    {
        if (
            step.Test is null
            || step.Instruction is null
            || step.Engine is null
            || step.ParamsDigest is null
            || step.CallIndex is null
            || step.Agent is null
        )
        {
            return null;
        }

        return JsonSerializer.Serialize(
            new object?[]
            {
                step.Test,
                step.Engine,
                step.Instruction,
                step.ParamsDigest,
                step.CallIndex.Value,
                step.Agent,
                step.IdentityDigest,
                step.Actor,
            }
        );
    }

    // Upstream's KEY_HASH: a bare lowercase SHA-256 digest.
    private static bool IsKeyHash(string key) =>
        key.Length == 64 && key.All(c => char.IsAsciiDigit(c) || c is >= 'a' and <= 'f');

    /// <summary>
    /// Upstream's <c>entryPath</c>. The key hash is the only caller-supplied path component and must be a bare digest, so traversal is
    /// impossible by construction; null when it is not one.
    /// </summary>
    private string? EntryPath(string key) => IsKeyHash(key) ? Path.Combine(_directory, key + ".json") : null;
}

/// <summary>Upstream's <c>ParamTemplate</c>: one <c>unique()</c> param, its JSON Pointer in the params and this call's value.</summary>
internal readonly record struct ParamTemplate(string Pointer, string Value);

internal static partial class CacheKeys
{
    /// <summary>
    /// Version of the rules that decide whether a recording replays. Bump it when those
    /// rules change, so old entries become misses instead of wrong replays.
    /// </summary>
    public const string ReplayPolicyVersion = "6";

    /// <summary>
    /// Upstream's <c>MAIN_LIST_SHARE</c> (<c>cache/relocate.ts</c>): the share of the viewport a scrolled node must have covered when
    /// it was addressed to scroll as the viewport does once it cannot be re-found. Scrolling the main list and scrolling the screen
    /// are the same gesture, while a smaller region that vanished is gone.
    /// </summary>
    public const double MainListShare = 0.5;

    private static readonly JsonSerializerOptions KeyJson = Json(
        new LeafConverter<Secret>(Canonical),
        new LeafConverter<UniqueValue>(Canonical)
    );

    private static readonly JsonSerializerOptions DisplayJson = Json(
        new LeafConverter<Secret>(Display),
        new LeafConverter<UniqueValue>(Display)
    );

    /// <summary>
    /// SHA-256/JCS of the params as the key digests them (<see cref="Identity.ParamsDigest"/>): a placeholder for each unique value and
    /// the name of each secret. An entry records it as its provenance.
    /// </summary>
    public static string ParamsDigest(IReadOnlyDictionary<string, object?>? parameters)
    {
        return Identity.ParamsDigest(Project(parameters));
    }

    /// <summary>
    /// Upstream's projected (secret-free) call parameters, as the key digests them: the params as <c>validateParams</c> reads them
    /// (a secret as its kind, name and purpose) with a placeholder for each unique value (<see cref="TemplateParams"/>). No params is
    /// the empty object.
    /// </summary>
    public static JsonObject Project(IReadOnlyDictionary<string, object?>? parameters)
    {
        var (projected, templates) = ActParams.ValidateParams(parameters, "agent.act");
        return TemplateParams(projected, templates);
    }

    /// <summary>
    /// Upstream's <c>templateParams</c>: the params as the key digests them, each template's leaf replaced by its placeholder, at any depth.
    /// Two calls whose params differ only in <c>unique()</c> values share a key, and therefore a recording. A missing params object is the
    /// empty object, so <c>act(x)</c> and <c>act(x, {})</c> share one entry. Returns a copy; <paramref name="parameters"/> is not changed.
    /// </summary>
    public static JsonObject TemplateParams(JsonObject? parameters, IReadOnlyList<ParamTemplate> templates)
    {
        var pointers = templates.Select(template => template.Pointer).ToHashSet(StringComparer.Ordinal);
        JsonNode? Walk(JsonNode? value, string pointer) =>
            pointers.Contains(pointer)
                ? Placeholder("fill:" + pointer, null)
                : value switch
                {
                    JsonObject map => WalkObject(map, pointer),
                    JsonArray list => new JsonArray([
                        .. list.Select((item, index) => Walk(item, ParamPointer(pointer, index))),
                    ]),
                    _ => value?.DeepClone(),
                };
        JsonObject WalkObject(JsonObject map, string pointer)
        {
            var copy = new JsonObject();
            foreach (var (key, item) in map)
            {
                copy[key] = Walk(item, ParamPointer(pointer, key));
            }

            return copy;
        }

        return WalkObject(parameters ?? [], "");
    }

    public static string Canonical(object? value)
    {
        return value switch
        {
            null => "",
            UniqueValue => "<unique>",
            Secret secret => "<secret:" + secret.Name + ">",
            string text => text,
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture) ?? "",
            _ => Json(value),
        };
    }

    public static string Display(object? value)
    {
        return value switch
        {
            null => "",
            Secret secret when secret.Purpose is null => secret.ToString(),
            Secret secret => secret + " (" + secret.Purpose + ")",
            UniqueValue unique => unique.Value,
            string text => text,
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture) ?? "",
            _ => JsonSerializer.Serialize(value, DisplayJson),
        };
    }

    /// <summary>
    /// Upstream's <c>spellings</c>: every distinct spelling of every template (as typed, then each encoding that differs), with the
    /// placeholder that stands for it, longest text first so a longer value, or a longer encoding of one, is claimed whole. Equal
    /// lengths order by pointer, then placeholder, so the result is stable.
    /// </summary>
    private static List<(string Text, string Slot, string Pointer)> Spellings(IReadOnlyList<ParamTemplate> templates)
    {
        var found = new List<(string Text, string Slot, string Pointer)>();
        foreach (var template in templates.Where(template => template.Value.Length > 0))
        {
            var seen = new HashSet<string>(StringComparer.Ordinal) { template.Value };
            found.Add((template.Value, Placeholder(template.Pointer, null), template.Pointer));
            foreach (var (name, encode) in Encodings)
            {
                var spelled = encode(template.Value);
                if (!string.IsNullOrEmpty(spelled) && seen.Add(spelled))
                {
                    found.Add((spelled, Placeholder(template.Pointer, name), template.Pointer));
                }
            }
        }

        return
        [
            .. found
                .OrderByDescending(spelling => spelling.Text.Length)
                .ThenBy(spelling => spelling.Pointer, StringComparer.InvariantCulture)
                .ThenBy(spelling => spelling.Slot, StringComparer.InvariantCulture),
        ];
    }

    /// <summary>
    /// Upstream's <c>spellingsDistinct</c>: whether no two templates share a spelling. Two marked params with one value, or one whose
    /// value is another's encoded form (<c>a b</c> and <c>a%20b</c>), would leave the text unable to say which param it spelled.
    /// </summary>
    private static bool SpellingsDistinct(IReadOnlyList<ParamTemplate> templates)
    {
        var owners = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (text, _, pointer) in Spellings(templates))
        {
            if (owners.TryGetValue(text, out var owner) && !string.Equals(owner, pointer, StringComparison.Ordinal))
            {
                return false;
            }

            owners[text] = pointer;
        }

        return true;
    }

    /// <summary>
    /// Upstream's <c>templateSegments</c>: a text split into its literal parts and the placeholders that stand for each template's value, in
    /// any of its spellings. A slot written for one spelling is not literal text, so a shorter spelling never matches inside it.
    /// </summary>
    private static List<(bool Literal, string Text)> TemplateSegments(
        string value,
        IReadOnlyList<ParamTemplate> templates
    )
    {
        List<(bool Literal, string Text)> segments = [(true, value)];
        foreach (var (text, slot, _) in Spellings(templates))
        {
            List<(bool Literal, string Text)> next = [];
            foreach (var segment in segments)
            {
                if (!segment.Literal || !segment.Text.Contains(text, StringComparison.Ordinal))
                {
                    next.Add(segment);
                    continue;
                }

                var parts = segment.Text.Split(text);
                for (var index = 0; index < parts.Length; index++)
                {
                    if (parts[index].Length > 0)
                    {
                        next.Add((true, parts[index]));
                    }

                    if (index < parts.Length - 1)
                    {
                        next.Add((false, slot));
                    }
                }
            }

            segments = next;
        }

        return segments;
    }

    /// <summary>
    /// Upstream's <c>templateText</c>: replaces every occurrence of each template's value in <paramref name="value"/>, in any of its
    /// spellings, with the matching placeholder.
    /// </summary>
    public static string TemplateText(string value, IReadOnlyList<ParamTemplate> templates) =>
        templates.Count == 0
            ? value
            : string.Concat(TemplateSegments(value, templates).Select(segment => segment.Text));

    /// <summary>
    /// Upstream's <c>paramPointer</c>: extends a JSON Pointer (RFC 6901) by one key; <c>~</c> and <c>/</c> in a key become <c>~0</c> and
    /// <c>~1</c>.
    /// </summary>
    public static string ParamPointer(string parent, string key) =>
        parent + "/" + key.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);

    /// <summary>Upstream's <c>paramPointer</c> for an array index: the index follows its parent after one slash.</summary>
    public static string ParamPointer(string parent, int index) =>
        parent + "/" + index.ToString(CultureInfo.InvariantCulture);

    /// <summary>Upstream's <c>PLACEHOLDER_PREFIX</c>: what every placeholder opens with, so a text that already spells one is told apart.</summary>
    public const string PlaceholderPrefix = "{{param:";

    private static string Placeholder(string pointer, string? encoding) =>
        PlaceholderPrefix + SpellPointer(pointer) + (encoding is null ? "" : "|" + encoding) + "}}";

    /// <summary>
    /// Upstream's <c>spellPointer</c>: JSON Pointer already escapes a literal tilde, leaving <c>~2</c> and <c>~3</c> free. A pipe is spelled
    /// <c>~2</c>, and a brace that would begin the closing delimiter (one followed by a brace or the end) is spelled <c>~3</c>. A single
    /// internal brace stays, so existing unambiguous recordings keep their keys.
    /// </summary>
    private static string SpellPointer(string pointer) =>
        EscapableBracePattern().Replace(pointer.Replace("|", "~2", StringComparison.Ordinal), "~3");

    /// <summary>Upstream's <c>readPointer</c>: decodes <see cref="SpellPointer"/> back to the JSON Pointer.</summary>
    private static string ReadPointer(string spelled) =>
        spelled.Replace("~2", "|", StringComparison.Ordinal).Replace("~3", "}", StringComparison.Ordinal);

    [GeneratedRegex(@"\}(?=\}|\z)")]
    private static partial Regex EscapableBracePattern();

    /// <summary>
    /// Upstream's <c>expandText</c>: fills every placeholder in one regex pass from <paramref name="values"/> (pointer to value), in the
    /// encoding the placeholder names, so an expanded value is never read again. Returns <see langword="null"/> (a miss) when one names
    /// a parameter the call did not mark or an encoding this codec does not know, or when the encoding cannot spell the value (an
    /// unpaired surrogate has no <c>uri</c> spelling).
    /// </summary>
    public static string? ExpandText(string text, IReadOnlyDictionary<string, string> values)
    {
        var missing = false;
        var expanded = PlaceholderPattern()
            .Replace(text, match =>
            {
                // Upstream's parsePlaceholder: the encoding follows the last bar; an unknown one makes the placeholder unusable.
                var inner = match.Groups[1].Value;
                var bar = inner.LastIndexOf('|');
                var pointer = ReadPointer(bar == -1 ? inner : inner[..bar]);
                Func<string, string?>? encode = null;
                if (bar != -1)
                {
                    var name = inner[(bar + 1)..];
                    encode = Encodings
                        .FirstOrDefault(encoding => string.Equals(encoding.Name, name, StringComparison.Ordinal))
                        .Encode;
                    if (encode is null)
                    {
                        missing = true;
                        return "";
                    }
                }

                if (
                    !values.TryGetValue(pointer, out var value)
                    || (encode is null ? value : encode(value)) is not { } filled
                )
                {
                    missing = true;
                    return "";
                }

                return filled;
            });
        return missing ? null : expanded;
    }

    [GeneratedRegex(@"\{\{param:(.*?)\}\}", RegexOptions.Singleline)]
    private static partial Regex PlaceholderPattern();

    /// <summary>
    /// Upstream's <c>ENCODERS</c>: the other spellings a value takes in recorded text, in upstream's order. <c>uri</c> is
    /// <c>encodeURIComponent</c> (a space is <c>%20</c>), <c>form</c> is a URL's query, <c>slug</c> is the slug an app derives for a
    /// record's path, and <c>flat</c> is <c>normalizeText</c>, the way the screen and the end anchors show a multi-line value. An
    /// encoder returns <see langword="null"/> when the value has no such spelling.
    /// </summary>
    private static readonly (string Name, Func<string, string?> Encode)[] Encodings =
    [
        ("uri", UriEncode),
        ("form", FormEncode),
        ("slug", SlugEncode),
        ("flat", TextRules.Normalize),
    ];

    /// <summary>
    /// Upstream's <c>encodeURIComponent</c>: everything but letters, digits and <c>-_.!~*'()</c> percent-encoded. An unpaired
    /// surrogate cannot be encoded, so the value has no uri spelling.
    /// </summary>
    private static string? UriEncode(string value)
    {
        for (var index = 0; index < value.Length; index++)
        {
            if (char.IsHighSurrogate(value[index]) && index + 1 < value.Length && char.IsLowSurrogate(value[index + 1]))
            {
                index++;
            }
            else if (char.IsSurrogate(value[index]))
            {
                return null;
            }
        }

        var builder = new StringBuilder();
        foreach (var octet in Encoding.UTF8.GetBytes(value))
        {
            if (
                octet
                is (>= (byte)'a' and <= (byte)'z')
                    or (>= (byte)'A' and <= (byte)'Z')
                    or (>= (byte)'0' and <= (byte)'9')
                    or (byte)'-'
                    or (byte)'_'
                    or (byte)'.'
                    or (byte)'!'
                    or (byte)'~'
                    or (byte)'*'
                    or (byte)'\''
                    or (byte)'('
                    or (byte)')'
            )
            {
                builder.Append((char)octet);
            }
            else
            {
                builder.Append('%').Append(octet.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }

    /// <summary>The slug an app derives for a record's path: lowercase, letters and digits kept, every other run as one dash, no dash at either end.</summary>
    private static string SlugEncode(string value)
    {
        var builder = new StringBuilder();
        var dash = false;
        foreach (var rune in value.ToLowerInvariant().EnumerateRunes())
        {
            if (
                Rune.IsLetterOrDigit(rune)
                || Rune.GetUnicodeCategory(rune) is UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber
            )
            {
                if (dash && builder.Length > 0)
                {
                    builder.Append('-');
                }

                dash = false;
                builder.Append(rune.ToString());
            }
            else
            {
                dash = true;
            }
        }

        return builder.ToString();
    }

    /// <summary>The value as a form submission writes it: <c>+</c> for a space, and everything but letters, digits and <c>*-._</c> percent-encoded.</summary>
    private static string FormEncode(string value)
    {
        var builder = new StringBuilder();
        foreach (var octet in Encoding.UTF8.GetBytes(value))
        {
            if (
                octet
                is (>= (byte)'a' and <= (byte)'z')
                    or (>= (byte)'A' and <= (byte)'Z')
                    or (>= (byte)'0' and <= (byte)'9')
                    or (byte)'*'
                    or (byte)'-'
                    or (byte)'.'
                    or (byte)'_'
            )
            {
                builder.Append((char)octet);
            }
            else if (octet == (byte)' ')
            {
                builder.Append('+');
            }
            else
            {
                builder.Append('%').Append(octet.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }

    /// <summary>The scalar leaves of the params that no template marked, as the text a recording would spell them in (upstream's <c>literalLeaves</c>).</summary>
    private static List<ParamTemplate> LiteralLeaves(JsonObject? parameters, IReadOnlyList<ParamTemplate> templates)
    {
        var pointers = templates.Select(template => template.Pointer).ToHashSet(StringComparer.Ordinal);
        List<ParamTemplate> leaves = [];
        void Walk(JsonNode? value, string pointer)
        {
            if (pointers.Contains(pointer))
            {
                return;
            }

            switch (value)
            {
                case JsonObject map:
                    foreach (var (key, item) in map)
                    {
                        Walk(item, ParamPointer(pointer, key));
                    }

                    break;
                case JsonArray list:
                    for (var index = 0; index < list.Count; index++)
                    {
                        Walk(list[index], ParamPointer(pointer, index));
                    }

                    break;
                case JsonValue scalar:
                    leaves.Add(
                        new ParamTemplate(
                            pointer,
                            scalar.GetValueKind() == JsonValueKind.String
                                ? scalar.GetValue<string>()
                                : scalar.ToJsonString()
                        )
                    );
                    break;
            }
        }

        Walk(parameters ?? [], "");
        return leaves;
    }

    /// <summary>
    /// Upstream's <c>templatesCollide</c>: whether a <c>unique()</c> value cannot be told apart from the rest of the params: two marked
    /// params share a spelling, or a marked value is spelled inside an unmarked one. The recording is text with no provenance, so a
    /// <c>select</c> of the unmarked choice <c>Daily</c> that ran while the marked title happened to be <c>Daily</c> would be stored as
    /// the title's slot and replay the next run's title as the choice. Such a step is not recorded. Unmarked values are compared in
    /// every spelling a recording can give them too: a URL spells the choice <c>a b</c> as <c>a%20b</c>, which a marked <c>a%20b</c>
    /// would claim.
    /// </summary>
    public static bool TemplatesCollide(JsonObject? parameters, IReadOnlyList<ParamTemplate> templates)
    {
        if (templates.Count == 0)
        {
            return false;
        }

        if (!SpellingsDistinct(templates))
        {
            return true;
        }

        var marked = Spellings(templates);
        return Spellings(LiteralLeaves(parameters, templates))
            .Any(plain => marked.Any(slot => plain.Text.Contains(slot.Text, StringComparison.Ordinal)));
    }

    private static string Json(object value)
    {
        try
        {
            return JsonSerializer.Serialize(value, KeyJson);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            throw new TestException("INVALID_ARGUMENT", "Act params must serialize as JSON: " + ex.Message, ex);
        }
    }

    private static JsonSerializerOptions Json(params JsonConverter[] converters)
    {
        var options = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        foreach (var converter in converters)
        {
            options.Converters.Add(converter);
        }

        return options;
    }
}

/// <summary>Writes a nested <see cref="Secret"/> or <see cref="UniqueValue"/> param as one string.</summary>
internal sealed class LeafConverter<T>(Func<T, string> write) : JsonConverter<T>
{
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        throw new NotSupportedException();
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(write(value));
    }
}
