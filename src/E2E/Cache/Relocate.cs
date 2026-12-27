// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using E2E.Cache;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>How a relocation failed. Upstream's <c>RelocationFailure</c>.</summary>
internal static class RelocationFailure
{
    public const string TargetNotFound = "target-not-found";

    public const string TargetAmbiguous = "target-ambiguous";
}

/// <summary>
/// Upstream's <c>RelocationResult</c>: the node a descriptor was re-found as, or why it was not. The id is the node's reference in the
/// observation (upstream's per-observation node id).
/// </summary>
internal abstract record RelocationResult
{
    /// <summary>Exactly one node matched, or the recorded position picked one of several.</summary>
    public sealed record Found(string Id) : RelocationResult;

    /// <summary>
    /// No node matched (<see cref="RelocationFailure.TargetNotFound"/>), or several share the matched identity
    /// (<see cref="RelocationFailure.TargetAmbiguous"/>, with their ids): a caller with other evidence (a recorded point) may still tell them apart.
    /// <paramref name="TwinLeft"/> (upstream's <c>twinLeft</c>) marks named matches refused as twins of the recorded node: one match where the
    /// recording saw twins of it, or one or more once the test id an earlier look found the node by is gone. Each is as likely a twin, so no other
    /// evidence settles it and no candidate may be picked. A replay that looks again keeps the mark on later looks of that relocation.
    /// </summary>
    public sealed record Failed(string Failure, IReadOnlyList<string>? Candidates = null, bool TwinLeft = false)
        : RelocationResult;
}

/// <summary>Upstream's result of <c>resultLocator</c>: the fields of a locator a replay check finds its element by (.NET-only shape).</summary>
internal sealed record ResultLocatorDescriptor(
    string? TestId = null,
    string? Role = null,
    string? Name = null,
    string? Text = null,
    string? WithinTestId = null,
    string? WithinLabel = null
);

/// <summary>Upstream's <c>locateResult</c> answer: the result's locator, or why no stable locator can be built (.NET-only result type).</summary>
internal readonly record struct ResultLocation(ResultLocatorDescriptor? Locator, string? Rejection = null);

/// <summary>The fields of a descriptor a tier compares. Upstream's <c>DescriptorField</c>, which names them by key.</summary>
internal enum DescriptorField
{
    Role,
    Name,
    TestId,
    Placeholder,
    InputPurpose,
    Text,
    Within,
}

/// <summary>The rung of the matching ladder a <see cref="DescriptorTier"/> is. Upstream types it as the strings <c>strict</c>, <c>semantic</c>, and <c>shape</c>.</summary>
internal enum DescriptorTierKind
{
    Strict,
    Semantic,
    Shape,
}

/// <summary>One rung of the matching ladder (<see cref="Relocate.DescriptorTiers"/>): the fields it compares, and how it reads a candidate (<see cref="Relocate.TierView"/>).</summary>
internal sealed record DescriptorTier(DescriptorTierKind Kind, RecordedTarget Descriptor);

/// <summary>
/// Upstream's <c>cache/relocate.ts</c>: deterministic target relocation. Re-finds a recorded target descriptor in a fresh observation:
/// exactly one node must match, or replay diverges. This is the conservative public ReplayPolicy (<see cref="CacheKeys.ReplayPolicyVersion"/>):
/// no scoring, no vision, no fuzzy matching beyond reading a minted test id by its shape (<see cref="DescriptorTiers"/>). The fail-closed
/// contract (one match or hand off) is not tunable.
/// Candidates are compared through the same <see cref="TraceRecorder.DescribeTarget"/> projection the recorder used, so redaction, whitespace
/// collapsing, and bounding cannot make a node unequal to its own recording. The matching vocabulary, which tiers a descriptor is tried in and
/// what "equal on the recorded fields" means, is exposed so end anchors are checked by the same rules and can never drift from relocation.
/// </summary>
internal static class Relocate
{
    /// <summary>Beyond this many twins a description is not a control set but a list; a position there would be noise. Upstream's <c>MAX_POSITIONED_TWINS</c>.</summary>
    public const int MaxPositionedTwins = 1000;

    private static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(2);

    /// <summary>Identity fields that must match whenever the recording captured them.</summary>
    private static readonly DescriptorField[] IdentityFields =
    [
        DescriptorField.Role,
        DescriptorField.Name,
        DescriptorField.TestId,
        DescriptorField.Placeholder,
        DescriptorField.InputPurpose,
    ];

    /// <summary>Text is identity too when neither a test id nor a name was recorded.</summary>
    private static readonly DescriptorField[] IdentityFieldsWithText = [.. IdentityFields, DescriptorField.Text];

    /// <summary>The counter a label ends with, which an <see cref="RecordedTarget.ActionLabelPattern"/> lets change.</summary>
    private static readonly Regex TrailingCounter = new(@" \([0-9]+\)\z", RegexOptions.CultureInvariant, MatchTimeout);

    /// <summary>The uuid a test id part may spell.</summary>
    private static readonly Regex Uuid = new(
        "[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        MatchTimeout
    );

    private static readonly Regex TestIdSeparators = new("([-_:./]+)", RegexOptions.CultureInvariant, MatchTimeout);

    /// <summary>A test id part an app mints: a hex id or hash, a cuid, a recent epoch time in seconds or milliseconds.</summary>
    private static readonly Regex[] MintedTestIdPart =
    [
        new(
            @"\A(?=.*[0-9])(?=.*[a-f])[0-9a-f]{8,}\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
            MatchTimeout
        ),
        new(@"\A(?=(?:[^0-9]*[0-9]){2})(?=.*[A-Za-z])[A-Za-z0-9]{8,}\z", RegexOptions.CultureInvariant, MatchTimeout),
        new(@"\A1[5-9][0-9]{8}(?:[0-9]{3})?\z", RegexOptions.CultureInvariant, MatchTimeout),
    ];

    /// <summary>A node's descriptor projection alongside its node.</summary>
    private sealed record DescribedNode(SemanticNode Node, RecordedTarget Descriptor);

    /// <summary>
    /// The projection of one observation under one redactor, shared by every lookup into it. Upstream's <c>projections</c> <c>WeakMap</c>.
    /// The projection also depends on the redactor it was made under: a lookup under another one projects again.
    /// </summary>
    private sealed class Projection(
        Redactor redactor,
        IReadOnlyList<DescribedNode> described,
        IReadOnlyList<SemanticNode> roots
    )
    {
        private IReadOnlyDictionary<SemanticNode, SemanticNode>? _parents;

        public Redactor Redactor { get; } = redactor;

        public IReadOnlyList<DescribedNode> Described { get; } = described;

        public IReadOnlyDictionary<SemanticNode, SemanticNode> Parents => _parents ??= AgentActions.ParentsOf(roots);
    }

    private static readonly ConditionalWeakTable<PreparedObservation, Projection> Projections = new();

    /// <summary>
    /// A descriptor with nothing to identify the control by: no test id, name, text, or placeholder, only a role. An icon button and a form
    /// built without labels are made of these. Such a descriptor relocates by its place among the unnamed controls of its kind, and it is matched
    /// strictly (<see cref="FieldsIdentical"/>): an unnamed textbox must never stand in for a named one.
    /// </summary>
    private static bool IsAnonymous(RecordedTarget descriptor) =>
        descriptor.TestId is null
        && descriptor.Name is null
        && descriptor.Text is null
        && descriptor.Placeholder is null;

    /// <summary>
    /// Whether a descriptor can identify a node at all. Role or selector alone cannot: a wrong match acts on the wrong control, so such a
    /// descriptor is not relocatable and, as an anchor, would prove nothing. An anonymous one is relocatable by its recorded place only when that
    /// place means something on the next screen: it was the one unnamed control of its role, or it sits in a named container (<c>within</c>) that
    /// tells it from its twins. A place counted among twins with no container is an order, and rows that reorder would hand the action to the
    /// wrong one, so such a target hands off.
    /// </summary>
    public static bool IsRelocatableDescriptor(RecordedTarget descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        return IsWrappedButton(descriptor)
            || !IsAnonymous(descriptor)
            || (descriptor.Role is not null && IsPlaced(descriptor));
    }

    /// <summary>Whether a recorded place tells the target apart: it was counted alone, or sits in a named container.</summary>
    private static bool IsPlaced(RecordedTarget descriptor) =>
        descriptor.Position is { } position && (position.Of == 1 || descriptor.Within is not null);

    /// <summary>The semantic tier of a descriptor: every identity field but the test id.</summary>
    private static RecordedTarget WithoutTestId(RecordedTarget descriptor)
    {
        var semantic = descriptor.Copy();
        semantic.TestId = null;
        return semantic;
    }

    /// <summary>
    /// The tiers a recorded descriptor is matched in, strictest first. <b>Strict</b>: every identity field the recording captured must match.
    /// <b>Semantic</b>: only when a test id was recorded and the remaining fields still identify the node, the same descriptor without it. Test
    /// ids are the strongest discriminator when stable, but some apps mint them per render; a node the semantic fields still identify has not
    /// moved, its label has not changed, and refusing it would fail on cosmetics. <b>Shape</b>: only when the test id is all that identifies the
    /// node and holds a minted part: the test id with each such part read as <c>#</c> (<c>rf__node-#</c>, <c>row-#-delete</c>), compared with
    /// candidates read the same way. A shape names no node alone, so a target matches by it only where a place means something
    /// (<see cref="RelocateDescriptor"/>). Empty for a descriptor that identifies nothing.
    /// </summary>
    public static IReadOnlyList<DescriptorTier> DescriptorTiers(RecordedTarget descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        if (!IsRelocatableDescriptor(descriptor))
        {
            return [];
        }

        var strict = new DescriptorTier(DescriptorTierKind.Strict, descriptor);
        if (descriptor.TestId is null || (IsIdTarget(descriptor) && TestIdShape(descriptor.TestId) is null))
        {
            return [strict];
        }

        var semantic = WithoutTestId(descriptor);
        // A test id that churned is forgiven only when the semantic fields still identify the node. Dropping it must not leave an anonymous
        // descriptor: a position counted among test-id twins says nothing about the unnamed controls of that role, so it would relocate to an
        // unrelated one.
        if (IsRelocatableDescriptor(semantic) && !IsAnonymous(semantic))
        {
            return [strict, new DescriptorTier(DescriptorTierKind.Semantic, semantic)];
        }

        if (TestIdShape(descriptor.TestId) is not { } shape)
        {
            return [strict];
        }

        var shaped = descriptor.Copy();
        shaped.TestId = shape;
        return [strict, new DescriptorTier(DescriptorTierKind.Shape, shaped)];
    }

    /// <summary>A candidate as a tier compares it: as described, or by its test id shape, null when it has none.</summary>
    public static RecordedTarget? TierView(DescriptorTier tier, RecordedTarget candidate)
    {
        ArgumentNullException.ThrowIfNull(tier);
        ArgumentNullException.ThrowIfNull(candidate);
        return tier.Kind != DescriptorTierKind.Shape
            ? candidate
            : DescriptorTiers(candidate).FirstOrDefault(rung => rung.Kind == DescriptorTierKind.Shape)?.Descriptor;
    }

    /// <summary>Whether a tier tells nodes apart only by their count and place: an unnamed control, or a test id shape.</summary>
    private static bool MatchesByPlace(DescriptorTier tier) =>
        tier.Kind == DescriptorTierKind.Shape || (IsAnonymous(tier.Descriptor) && !IsWrappedButton(tier.Descriptor));

    /// <summary>The test id with each uuid and minted part read as <c>#</c>, null when it has none.</summary>
    private static string? TestIdShape(string testId)
    {
        var parts = TestIdSeparators.Split(Uuid.Replace(testId, "#"));
        for (var index = 0; index < parts.Length; index += 2)
        {
            if (MintedTestIdPart.Any(pattern => pattern.IsMatch(parts[index])))
            {
                parts[index] = "#";
            }
        }

        var shape = string.Concat(parts);
        return string.Equals(shape, testId, StringComparison.Ordinal) ? null : shape;
    }

    private static string? Field(RecordedTarget descriptor, DescriptorField field) =>
        field switch
        {
            DescriptorField.Role => descriptor.Role,
            DescriptorField.Name => descriptor.Name,
            DescriptorField.TestId => descriptor.TestId,
            DescriptorField.Placeholder => descriptor.Placeholder,
            DescriptorField.InputPurpose => descriptor.InputPurpose,
            DescriptorField.Text => descriptor.Text,
            DescriptorField.Within => descriptor.Within,
            _ => null,
        };

    /// <summary>Every listed field the recording captured must be present and equal on the candidate.</summary>
    public static bool FieldsEqual(
        RecordedTarget recorded,
        RecordedTarget candidate,
        IEnumerable<DescriptorField> fields
    )
    {
        ArgumentNullException.ThrowIfNull(recorded);
        ArgumentNullException.ThrowIfNull(candidate);
        return fields.All(field =>
            Field(recorded, field) is not { } value
            || string.Equals(Field(candidate, field), value, StringComparison.Ordinal)
        );
    }

    /// <summary>Like <see cref="FieldsEqual"/>, but a field the recording lacks must be absent on the candidate too.</summary>
    private static bool FieldsIdentical(
        RecordedTarget recorded,
        RecordedTarget candidate,
        IEnumerable<DescriptorField> fields
    ) => fields.All(field => string.Equals(Field(candidate, field), Field(recorded, field), StringComparison.Ordinal));

    /// <summary>Whether the projection of a node names anything at all. Upstream's <c>describeTarget</c> returns nothing for such a node.</summary>
    internal static bool NamesAnything(RecordedTarget described) =>
        described.Role is not null
        || described.Name is not null
        || described.Text is not null
        || described.TestId is not null
        || described.Placeholder is not null
        || described.InputPurpose is not null;

    /// <summary>
    /// The node of an observation a relocation named by its reference. No upstream counterpart: upstream's result names a key of the map of
    /// nodes it was given (<c>nodes.get(id)</c>); the port names nodes by their <see cref="SemanticNode.Ref"/>.
    /// </summary>
    internal static SemanticNode? NodeOf(PreparedObservation observation, string id)
    {
        ArgumentNullException.ThrowIfNull(observation);
        return observation.Nodes.GetValueOrDefault(id);
    }

    /// <summary>Projects every node of an observation the way the recorder described its targets, once per observation and redactor. Hidden nodes are candidates too, as upstream's <c>describeNodes</c> keeps them.</summary>
    private static Projection Project(PreparedObservation observation, Redactor redactor)
    {
        if (Projections.TryGetValue(observation, out var cached) && ReferenceEquals(cached.Redactor, redactor))
        {
            return cached;
        }

        var described = new List<DescribedNode>();
        foreach (var node in LocatorResolver.Walk(observation.Tree))
        {
            var descriptor = TraceRecorder.DescribeTarget(node, redactor);
            if (NamesAnything(descriptor))
            {
                described.Add(new DescribedNode(node, descriptor));
            }
        }

        var projection = new Projection(redactor, described, observation.Tree);
        Projections.AddOrUpdate(observation, projection);
        return projection;
    }

    /// <summary>
    /// Relocates one descriptor against the nodes of a fresh observation, tier by tier (<see cref="DescriptorTiers"/>), each exactly-one-or-diverge.
    /// Ambiguity at any tier diverges immediately: two candidates sharing the matched identity cannot be told apart by waiting, and acting on
    /// either would be a guess. The one exception is a recorded <c>position</c>: the recording itself found the same twins and noted which one it
    /// acted on, so the same count of twins resolves to the same one; any other count diverges as before.
    /// Upstream takes a map of redacted nodes; the port takes the prepared observation that holds that map and the redactor the descriptors are read through, and the result
    /// names nodes by their reference.
    /// </summary>
    public static RelocationResult RelocateDescriptor(
        RecordedTarget descriptor,
        PreparedObservation observation,
        Redactor redactor
    )
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        var (matches, tier) = MatchingIds(descriptor, observation, redactor);
        if (tier is null)
        {
            return new RelocationResult.Failed(RelocationFailure.TargetNotFound);
        }

        var position = descriptor.Position;
        // A lone match is the node only where the recording saw no twin on the tier that matched: one twin where it counted two is as likely
        // the other one. A tier that matches by place has only its count. The strict tier has twins when the recording counted a position on it
        // (one counted by place belongs to the shape tier, DescribePosition), and the semantic tier when the fields beside the test id matched
        // other controls; a count taken on the strict tier says nothing about the semantic one. A count taken on a look an earlier action of the
        // step changed proves nothing. The strict tier of a nameless target with a test id ignores its text, so its count may cover controls the
        // text tells apart: a lone match showing the recorded text is the node, unless the recording saw that text twice.
        var toldByText =
            matches.Count == 1
            && descriptor.Name is null
            && descriptor.TestId is not null
            && descriptor.Text is not null
            && descriptor.TwinsWithoutTestId != true
            && Project(observation, redactor).Described.FirstOrDefault(candidate => candidate.Node.Ref.Id == matches[0])
                is { } told
            && string.Equals(told.Descriptor.Text, descriptor.Text, StringComparison.Ordinal);
        var countedNamed =
            tier.Kind == DescriptorTierKind.Strict
            && position is { Of: > 1 }
            && !toldByText
            && !DescriptorTiers(descriptor).Any(MatchesByPlace);
        var twinned =
            descriptor.CountedOnEarlierLook != true
            && (countedNamed || (tier.Kind == DescriptorTierKind.Semantic && descriptor.TwinsWithoutTestId == true));
        var alone = MatchesByPlace(tier) ? position?.Of == 1 : !twinned;
        var positioned =
            position is { } place && place.Of == matches.Count && place.Index >= 0 && place.Index < matches.Count
                ? matches[place.Index]
                : null;
        if ((matches.Count == 1 && alone ? matches[0] : positioned) is not { } id)
        {
            return new RelocationResult.Failed(
                RelocationFailure.TargetAmbiguous,
                matches,
                matches.Count == 1 && twinned
            );
        }

        if (descriptor.AlertText is { } message && EnclosingAlert(id, observation, redactor, message) is null)
        {
            return new RelocationResult.Failed(RelocationFailure.TargetNotFound);
        }

        if (descriptor.ActionLabel is not null || descriptor.ActionLabelPattern is not null)
        {
            var control = TraceRecorder.DescribeTarget(observation.Nodes[id], redactor);
            var label = control.Name ?? control.Text;
            var pattern = descriptor.ActionLabelPattern;
            var matchesLabel = pattern is null
                ? label == descriptor.ActionLabel
                : label is not null && label != pattern && TrailingCounter.Replace(label, " ({integer})") == pattern;
            if (!matchesLabel)
            {
                return new RelocationResult.Failed(RelocationFailure.TargetNotFound);
            }
        }

        return new RelocationResult.Found(id);
    }

    /// <summary>
    /// The ids a descriptor matches in a fresh observation, in document order, and the tier that matched: the strictest tier
    /// (<see cref="DescriptorTiers"/>) that matches anything decides, so a churned test id still falls back to the semantic fields, and a minted
    /// one to its shape. No tier when nothing matches. The recorder uses the same projection to notice, before it writes a target, that the
    /// description alone would not tell the target from its twins.
    /// </summary>
    private static (IReadOnlyList<string> Ids, DescriptorTier? Tier) MatchingIds(
        RecordedTarget descriptor,
        PreparedObservation observation,
        Redactor redactor
    )
    {
        foreach (var tier in DescriptorTiers(descriptor))
        {
            // A shape is tried only where a place means something, as for an unnamed control: alone when recorded (DescribePosition), or in a
            // named container.
            if (tier.Kind == DescriptorTierKind.Shape && !IsPlaced(descriptor))
            {
                continue;
            }

            var matches = TierMatches(tier, observation, descriptor.Within, redactor);
            if (matches.Count > 0)
            {
                return (matches, tier);
            }
        }

        return ([], null);
    }

    /// <summary>
    /// Upstream's <c>relocationGroupCounter</c>: a counter of the group a descriptor matched on <paramref name="observation"/>: how many nodes
    /// of a later observation the tier that matched here still matches, even when a stronger or weaker tier matches there. The caller defines
    /// which nodes count. Null when no tier matches.
    /// </summary>
    public static Func<PreparedObservation, Func<SemanticNode, bool>, int>? RelocationGroupCounter(
        RecordedTarget descriptor,
        PreparedObservation observation,
        Redactor redactor
    )
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        var (_, tier) = MatchingIds(descriptor, observation, redactor);
        if (tier is null)
        {
            return null;
        }

        return (current, eligible) =>
            TierMatches(tier, current, descriptor.Within, redactor)
                .Count(id => NodeOf(current, id) is { } node && eligible(node));
    }

    /// <summary>
    /// Upstream's <c>matchedTierRank</c>: how strict the tier a descriptor matches on <paramref name="observation"/> is: its place in
    /// <see cref="DescriptorTiers"/>, 0 for the strict tier. Tiers are not nested (the semantic tier of a nameless target compares its text,
    /// the strict tier does not), so whether a match is on a weaker tier than another look's is read from this rank, never from whether that
    /// look's tier still matches. Null when no tier matches.
    /// </summary>
    public static int? MatchedTierRank(RecordedTarget descriptor, PreparedObservation observation, Redactor redactor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        var (_, tier) = MatchingIds(descriptor, observation, redactor);
        if (tier is null)
        {
            return null;
        }

        var rank = DescriptorTiers(descriptor).ToList().FindIndex(rung => rung.Kind == tier.Kind);
        return rank < 0 ? null : rank;
    }

    /// <summary>Check the container only for candidates that already match the tier.</summary>
    private static List<string> TierMatches(
        DescriptorTier tier,
        PreparedObservation observation,
        string? within,
        Redactor redactor
    )
    {
        var projection = Project(observation, redactor);
        var recorded = tier.Descriptor;
        if (IsWrappedButton(recorded))
        {
            var wrappers = LocatorResolver
                .Walk(observation.Tree)
                .Where(node => TraceRecorder.DescribeTarget(node, redactor).TestId == recorded.WithinTestId)
                .Take(2)
                .ToList();
            if (wrappers is not [{ Children: [var child, ..] }])
            {
                return [];
            }

            if (WrapperId(child, observation, projection.Parents, redactor) != recorded.WithinTestId)
            {
                return [];
            }

            return within is not null && AgentActions.ContainerKey(child, projection.Parents, redactor) != within
                ? []
                : [child.Ref.Id];
        }

        var identical = IsAnonymous(recorded);
        var byId = IsIdTarget(recorded);
        var fields = recorded.TestId is null && recorded.Name is null ? IdentityFieldsWithText : IdentityFields;
        SemanticNode? parent = null;
        if (recorded.WithinTestId is { } scope)
        {
            var containers = projection
                .Described.Where(candidate => candidate.Descriptor.TestId == scope)
                .Take(2)
                .ToList();
            if (containers.Count != 1)
            {
                return [];
            }

            parent = containers[0].Node;
        }

        var matches = projection
            .Described.Where(candidate =>
            {
                if (TierView(tier, candidate.Descriptor) is not { } view)
                {
                    return false;
                }

                if (
                    byId
                        ? recorded.TestId != view.TestId
                        : !(identical ? FieldsIdentical(recorded, view, fields) : FieldsEqual(recorded, view, fields))
                )
                {
                    return false;
                }

                if (parent is not null)
                {
                    var current = candidate.Node;
                    while (projection.Parents.TryGetValue(current, out var above) && !ReferenceEquals(above, parent))
                    {
                        current = above;
                    }

                    if (!projection.Parents.ContainsKey(current))
                    {
                        return false;
                    }
                }

                // A recorded container key must hold: the same "Delete" in another row is a different control.
                return within is null
                    || string.Equals(
                        AgentActions.ContainerKey(candidate.Node, projection.Parents, redactor),
                        within,
                        StringComparison.Ordinal
                    );
            })
            .ToList();
        // A control found by its id alone must still be the kind of control it was.
        if (byId && matches is [var only] && !FieldsEqual(recorded, only.Descriptor, fields))
        {
            return [];
        }

        return [.. matches.Select(candidate => candidate.Node.Ref.Id)];
    }

    // Upstream's stableId: a test id the recording can name a node by: stored as it reads, holding no secret, and not minted per render.
    private static string? StableId(SemanticNode node, Redactor redactor)
    {
        var id = node.TestId;
        return
            !string.IsNullOrEmpty(id)
            && id == TraceRecorder.DescribeTarget(node, redactor).TestId
            && !id.Contains("<secret:", StringComparison.Ordinal)
            && TestIdShape(id) is null
            ? id
            : null;
    }

    /// <summary>Upstream's <c>resultLocator</c>: the locator of a result check, or null when no stable locator can be built.</summary>
    public static ResultLocatorDescriptor? ResultLocator(
        SemanticNode node,
        string check,
        PreparedObservation observation,
        Redactor redactor
    )
    {
        var located = LocateResult(node, check, observation, redactor);
        return located.Rejection is null ? located.Locator : null;
    }

    /// <summary>
    /// Upstream's <c>locateResult</c>: the locator of a result check, or why a replay cannot find it again. A fixed reason, never echoing
    /// screen text.
    /// </summary>
    public static ResultLocation LocateResult(
        SemanticNode node,
        string check,
        PreparedObservation observation,
        Redactor redactor
    )
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(observation);
        node = NodeOf(observation, node.Ref.Id) ?? node;
        var idScope = RecordingIdScope(node, null, observation, redactor);
        if (idScope is { IsAmbiguous: true })
        {
            return new ResultLocation(
                null,
                "names a node that shares its test ID with another node on the screen, so a replay cannot tell them apart"
            );
        }

        var testId = StableId(node, redactor);
        var within = idScope?.WithinTestId;
        if (string.IsNullOrEmpty(within))
        {
            var parents = Project(observation, redactor).Parents;
            var row = ContainerLabel.EnclosingRow(node, parents);
            if (row is not null)
            {
                within = StableId(row, redactor);
                if (within is null)
                {
                    return new ResultLocation(
                        null,
                        "names a node inside a row, list item or article that has no stable test ID, so a replay cannot tell it from the others"
                    );
                }
            }
        }

        var parent = string.IsNullOrEmpty(within)
            ? null
            : observation.Nodes.Values.FirstOrDefault(candidate => candidate.TestId == within);
        var withinLabel = parent is not null ? ContainerLabel.ResultScopeLabel(parent, node.Ref.Id, redactor) : null;
        var needsLabel =
            check == "visible"
            && (
                !string.IsNullOrEmpty(node.Name)
                || !string.IsNullOrEmpty(node.Text)
                || !string.IsNullOrEmpty(node.Value)
            );
        ResultLocatorDescriptor Scoped(
            string? role = null,
            string? name = null,
            string? text = null,
            string? id = null
        ) =>
            new(
                TestId: id,
                Role: role,
                Name: name,
                Text: text,
                WithinTestId: string.IsNullOrEmpty(within) ? null : within,
                WithinLabel: withinLabel
            );
        if (testId is not null && idScope is not null && !needsLabel)
        {
            return new ResultLocation(Scoped(id: testId));
        }

        if (!string.IsNullOrEmpty(node.Role) && !string.IsNullOrEmpty(node.Name) && check != "pattern")
        {
            return new ResultLocation(Scoped(role: node.Role, name: node.Name));
        }

        if (!string.IsNullOrEmpty(node.Text) && check != "pattern")
        {
            return new ResultLocation(Scoped(text: node.Text));
        }

        return !string.IsNullOrEmpty(node.Role)
            ? new ResultLocation(Scoped(role: node.Role))
            : new ResultLocation(null, "names a node with no stable test ID, role or fixed text to find it by");
    }

    // Upstream's showsMessage: whether the node, outside any dialog below it, shows the message.
    private static bool ShowsMessage(SemanticNode node, string message, Redactor redactor)
    {
        if (node.States?.Hidden == true || node.States?.Secure == true || node.Role == "button")
        {
            return false;
        }

        if (
            E2E.Agent.RedactField(node.Text, ObservationLimits.Text, redactor) == message
            || (
                node.Children is null or { Count: 0 }
                && E2E.Agent.RedactField(node.Name, ObservationLimits.Name, redactor) == message
            )
        )
        {
            return true;
        }

        return node.Children?.Any(child => !IsDialog(child) && ShowsMessage(child, message, redactor)) ?? false;
    }

    private static bool IsDialog(SemanticNode node) => node.Role is "alert" or "alertdialog" or "dialog";

    /// <summary>
    /// Upstream's <c>enclosingAlert</c>: the nearest dialog or alert above a node, none when it is hidden, or when
    /// <paramref name="message"/> is given and the dialog does not show it.
    /// </summary>
    public static SemanticNode? EnclosingAlert(
        string id,
        PreparedObservation observation,
        Redactor redactor,
        string? message = null
    )
    {
        ArgumentNullException.ThrowIfNull(observation);
        var parents = Project(observation, redactor).Parents;
        if (observation.Nodes.GetValueOrDefault(id) is not { } current)
        {
            return null;
        }

        while (parents.TryGetValue(current, out var node))
        {
            if (node.States?.Hidden == true)
            {
                return null;
            }

            if (IsDialog(node))
            {
                return message is null || ShowsMessage(node, message, redactor) ? node : null;
            }

            current = node;
        }

        return null;
    }

    // Upstream's wrapperId: the test id of a wrapper that holds one unnamed-by-id button and nothing else, outside any list.
    private static string? WrapperId(
        SemanticNode node,
        PreparedObservation observation,
        IReadOnlyDictionary<SemanticNode, SemanticNode> parents,
        Redactor redactor
    )
    {
        if (node.Role != "button" || !string.IsNullOrEmpty(node.TestId))
        {
            return null;
        }

        if (!parents.TryGetValue(node, out var parent) || parent.Children is not { Count: 1 })
        {
            return null;
        }

        if (
            !string.IsNullOrEmpty(parent.Role)
            || !string.IsNullOrEmpty(parent.Name)
            || !string.IsNullOrEmpty(parent.Text)
        )
        {
            return null;
        }

        if (
            StableId(parent, redactor) is not { } id
            || Project(observation, redactor).Described.Count(candidate => candidate.Descriptor.TestId == id) != 1
        )
        {
            return null;
        }

        var current = parent;
        while (parents.TryGetValue(current, out var ancestor))
        {
            if (ContainerLabel.IsRecord(ancestor.Role))
            {
                return null;
            }

            current = ancestor;
        }

        return id;
    }

    /// <summary>
    /// Upstream's <c>recordingIdScope</c>: what a recording stores beside a node's test id so the id names that node alone, and stays in its row,
    /// dialog or named section. Empty when the id is unique and needs nothing, null when the node is not told by its id, and
    /// <see cref="IdScope.Ambiguous"/> when nothing tells it apart.
    /// </summary>
    public static IdScope? RecordingIdScope(
        SemanticNode node,
        string? within,
        PreparedObservation observation,
        Redactor redactor
    )
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(observation);
        // The ancestry is read by node identity, so take the observation's own node of this ref.
        node = NodeOf(observation, node.Ref.Id) ?? node;
        var parents = Project(observation, redactor).Parents;
        if (StableId(node, redactor) is not { } testId)
        {
            return WrapperId(node, observation, parents, redactor) is { } wrapper ? new IdScope(within, wrapper) : null;
        }

        bool Alone(string? withinTestId, string? key) =>
            TierMatches(
                new DescriptorTier(
                    DescriptorTierKind.Strict,
                    new RecordedTarget
                    {
                        TestId = testId,
                        Within = key,
                        WithinTestId = withinTestId,
                    }
                ),
                observation,
                key,
                redactor
            ).Count == 1;

        var unique = Alone(null, null);
        var record = ContainerLabel.EnclosingRow(node, parents);
        var needsScope = !unique;
        var current = node;
        while (parents.TryGetValue(current, out var parent))
        {
            current = parent;
            if (record is not null && !ReferenceEquals(parent, record))
            {
                continue;
            }

            var row = ReferenceEquals(parent, record);
            var section = parent.Role is "region" or "group";
            var named = !string.IsNullOrEmpty(parent.Name) || !string.IsNullOrEmpty(parent.Text);
            var labelled =
                IsDialog(parent)
                || (parent.Role == "group" && named)
                || (
                    section
                    && within is not null
                    && (named || !string.IsNullOrEmpty(ContainerLabel.SectionHeading(parent, redactor)))
                );
            if (unique && !row && !labelled)
            {
                continue;
            }

            if (StableId(parent, redactor) is { } withinTestId && Alone(withinTestId, null))
            {
                return (row || labelled) && within is not null
                    ? new IdScope(within, withinTestId)
                    : new IdScope(WithinTestId: withinTestId);
            }

            if (row || labelled)
            {
                needsScope = true;
                break;
            }
        }

        if (!needsScope)
        {
            return new IdScope();
        }

        if (within is not null && Alone(null, within))
        {
            return new IdScope(within);
        }

        var target = TraceRecorder.DescribeTarget(node, redactor);
        return
            TierMatches(new DescriptorTier(DescriptorTierKind.Strict, target), observation, within, redactor).Count == 1
            ? null
            : IdScope.Ambiguous;
    }

    private static bool IsWrappedButton(RecordedTarget target) =>
        target.Role == "button" && !string.IsNullOrEmpty(target.WithinTestId) && IsAnonymous(target);

    /// <summary>Upstream's <c>isIdTarget</c>: whether a test id, or the wrapper's, is all that names the control.</summary>
    public static bool IsIdTarget(RecordedTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return IsWrappedButton(target)
            || (target.TestId is not null && target.Position is null && target.Name is null && target.Text is null);
    }

    /// <summary>
    /// Whether a node its test id tells apart has twins once the test id is set aside: other controls in its container that its semantic tier
    /// (<see cref="DescriptorTiers"/>) also matches on the screen it was acted on. Replay falls back to that tier when the test id is gone, and a
    /// lone match there is then as likely one of them. False for a node with no semantic tier. Upstream takes a map of redacted nodes; the port takes
    /// the prepared observation and the redactor its nodes are read through.
    /// </summary>
    public static bool HasTwinsWithoutTestId(
        SemanticNode node,
        string? within,
        PreparedObservation observation,
        Redactor redactor
    )
    {
        ArgumentNullException.ThrowIfNull(node);
        var described = TraceRecorder.DescribeTarget(node, redactor);
        if (!NamesAnything(described))
        {
            return false;
        }

        var semantic = DescriptorTiers(described).FirstOrDefault(tier => tier.Kind == DescriptorTierKind.Semantic);
        return semantic is not null && TierMatches(semantic, observation, within, redactor).Count > 1;
    }

    /// <summary>
    /// Where <paramref name="node"/> stands among the controls its own description matches on the screen it was acted on, or null when the
    /// description already names it alone. Recorded with the target so a replay can tell one "Set up" button per card apart without an app
    /// change; a distinct label makes it unnecessary. Upstream takes a map of redacted nodes; the port takes the prepared observation and the
    /// redactor its nodes are read through.
    /// </summary>
    public static TracePosition? DescribePosition(
        SemanticNode node,
        string? within,
        PreparedObservation observation,
        Redactor redactor
    )
    {
        ArgumentNullException.ThrowIfNull(node);
        var described = TraceRecorder.DescribeTarget(node, redactor);
        if (!NamesAnything(described) || (described.Role is null && IsAnonymous(described)))
        {
            return null;
        }

        // A target whose loosest tier matches by place, an unnamed control or a test id shape, has no identity to match alone; its position is
        // what makes it relocatable, so it is counted among its twins on that tier even when it is the only one, and described with a placeholder
        // position to do so.
        var probe = described.Copy();
        probe.Within = within;
        probe.Position = new TracePosition { Index = 0, Of = 1 };
        var tiers = DescriptorTiers(probe);
        if (tiers.Count == 0)
        {
            return null;
        }

        var loosest = tiers[^1];
        var byPlace = MatchesByPlace(loosest);
        var ids = byPlace
            ? TierMatches(loosest, observation, within, redactor)
            : [.. MatchingIds(probe, observation, redactor).Ids];
        if (ids.Count < (byPlace ? 1 : 2) || ids.Count > MaxPositionedTwins)
        {
            return null;
        }

        var index = ids.IndexOf(node.Ref.Id);
        return index == -1 ? null : new TracePosition { Index = index, Of = ids.Count };
    }
}
