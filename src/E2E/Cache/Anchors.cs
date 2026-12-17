// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// Anchors: the step's recorded delta. The nodes a step made appear (<see cref="CacheEntry.Appeared"/>)
/// and the nodes it made vanish (<see cref="CacheEntry.Gone"/>), each with the value and states a step
/// sets on a control it leaves on screen. A replay passes on its own only when the delta happened again:
/// everything that appeared is there, everything that vanished is gone, at least one of those changes
/// happened during the replay (<see cref="Evidenced"/>), and no alert shows that the recording never saw
/// (<see cref="Mismatch"/>). Presence is enough; uniqueness is not asked.
/// </summary>
internal static class Anchors
{
    /// <summary>The most anchors one side of the delta records.</summary>
    public const int Max = Trace.MaxTraceAnchors;

    /// <summary>The states a step sets on a control. Focus is where the pointer went, not what the step did.</summary>
    private static readonly IReadOnlyList<string> States = Trace.TraceAnchorStates;

    /// <summary>
    /// Roles an app announces an outcome in: the live regions a screen reader reads out on change, and
    /// the alert dialog. They are recorded before any other anchor, so the cap never crowds them out.
    /// </summary>
    private static readonly HashSet<string> AnnouncementRoles = new(
        ["alert", "alertdialog", "status"],
        StringComparer.OrdinalIgnoreCase
    );

    /// <summary>
    /// The announcements that interrupt. A replay that raises one the recording never saw has another
    /// outcome than the recording, so each one is checked both ways.
    /// </summary>
    private static readonly HashSet<string> AlertRoles = new(
        ["alert", "alertdialog"],
        StringComparer.OrdinalIgnoreCase
    );

    /// <summary>
    /// Text that cannot read the same on the next run: a minted id, a countdown or age, a date, an ISO 8601
    /// instant, a clock time. An anchor made of it hands every replay off, so it is skipped while some stable anchor exists on either side of the delta;
    /// with nothing else, the volatile ones stay, because a replay that always hands off is still safer than
    /// one that passes on mechanics alone. An alert keeps it, and is compared with these parts read as one
    /// placeholder each (<see cref="AlertShape"/>).
    /// </summary>
    private static readonly Regex[] VolatileSpans =
    [
        // The lookbehind is upstream's JavaScript \b: .NET's \b also counts non-ASCII letters as word characters.
        new(
            @"(?<![A-Za-z0-9_])\d{4}-\d{2}-\d{2}T\d{2}:\d{2}(?::\d{2}(?:\.\d+)?)?(?:Z|[+-]\d{2}(?::?\d{2})?)?",
            RegexOptions.CultureInvariant
        ),
        new(@"\b(?=[A-Za-z0-9_-]*\d)(?=[A-Za-z0-9_-]*[A-Za-z])[A-Za-z0-9_-]{12,}\b", RegexOptions.CultureInvariant),
        new(
            @"\b\d+\s*(?:ms|s|secs?|seconds?|m|mins?|minutes?|h|hrs?|hours?|d|days?|weeks?|months?|years?)\b",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase
        ),
        Dates.MonthDayDate,
        Dates.DayMonthDate,
        Dates.IsoDate,
        Dates.ClockTime,
    ];

    /// <summary>
    /// A count that names what it counts: a pagination range, <c>12 items</c>, <c>3 records imported</c>.
    /// It is the step's own result when the step made it appear on the screen it acted on. It is the data
    /// instead, which the next run reads differently, when the other side of the delta already showed the
    /// same text with other numbers, or when the step moved to another route.
    /// </summary>
    private static readonly Regex[] CountText =
    [
        new(@"\b\d+\s*(?:to|-|\u2013)\s*\d+\s+of\s+\d+\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase),
        new(
            @"\b\d+\s+(?:results?|items?|rows?|entries|records?|matches|total)\b",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase
        ),
        // CJK counts put the counter word right after the digits (42件), with no word boundary or space for the English patterns to match.
        // As in English, the counter has to end the word: after it comes the end, a non-letter, a particle (の, を, が, 의, 이, 는, ...),
        // a copula (42件です, 42건입니다, 42건이에요), or a "records"/"results" noun. で alone is left out, since 3行で書く is not a count, and
        // です has to end the word too (3行ですべて書く). A Korean particle only counts when no Hangul follows it (2024 개도국 is a word). A counter that starts a longer word (3个月, 2024 개발자) or an ordinal (第3条) is not a count.
        // The (?<![A-Za-z0-9_]) is upstream's JavaScript \b, and \z its end-of-input $.
        new(
            @"(?<!第\s*)(?<![A-Za-z0-9_])[0-9]+\s*(?:件|個|个|項目?|项目?|条|筆|笔|行|개|건|행)(?=\z|[^\p{L}]|[の中をがはも]|で(?:す|した)(?=\z|[^\p{L}])|[의이가을를은는도](?![가-힣])|입니다|이(?:에요|었)|예요|였|记录|記錄|記録|结果|結果)",
            RegexOptions.CultureInvariant
        ),
    ];

    /// <summary>
    /// Every field an anchor records. Unlike target relocation, text is never optional here: for a target, text is a fallback identity and a
    /// relabeled button is still the button, but for an anchor the text is the effect (a status reading "saved" rather than "empty"), so a looser
    /// match would pass a step whose save never took. Upstream's <c>ANCHOR_FIELDS</c>.
    /// </summary>
    private static readonly DescriptorField[] AnchorFields =
    [
        DescriptorField.Role,
        DescriptorField.Name,
        DescriptorField.Text,
        DescriptorField.TestId,
        DescriptorField.Placeholder,
        DescriptorField.InputPurpose,
    ];

    private static readonly Regex BareNumber = new(@"^\d+$", RegexOptions.CultureInvariant);

    private static readonly Regex Digits = new(@"\d+", RegexOptions.CultureInvariant);

    /// <summary>
    /// Every node of a prepared observation's node map that can serve as an anchor, in document order: a visible node with a
    /// name, a text, a test id, or a placeholder. The text is kept only when it differs from the name: for an
    /// anchor the text is the effect, a status reading "saved" rather than "empty". <paramref name="record"/> is the
    /// form a name, text, or value is stored in, such as with secrets redacted, and <paramref name="redact"/> the
    /// form a test id or placeholder is. The nodes are a prepared observation's, whose
    /// strings were redacted as the engine cut them, so a secret the cut stopped partway through leaves no part to see. A secure field's value is never read.
    /// </summary>
    public static List<AnchorNode> Project(
        IReadOnlyDictionary<string, SemanticNode> nodes,
        Func<string, string> record,
        Func<string, string> redact
    )
    {
        static string? Field(string? value) =>
            value is null || TextRules.Normalize(value) is not { Length: > 0 } text ? null : text;
        var anchors = new List<AnchorNode>();
        foreach (var node in nodes.Values)
        {
            var name = Field(node.Name);
            var text = Field(node.Text) is { } read && read != name ? read : null;
            var testId = Field(node.TestId);
            var placeholder = Field(node.Attributes?.GetValueOrDefault("placeholder"));
            if (node.States?.Hidden == true || (name is null && text is null && testId is null && placeholder is null))
            {
                continue;
            }

            var value = node.Value is null || node.States?.Secure == true ? null : Field(node.Value);
            var states = States.Where(state => StateOf(node.States, state)).ToList();
            // Each field is bounded to the descriptor budget after it is redacted (upstream's describeTarget bounds each field the same way), so
            // a stored anchor is one the reader accepts.
            var target = new RecordedTarget
            {
                Role = Field(node.Role) is { } role ? Trace.BoundDescriptor(redact(role)) : null,
                Name = name is null ? null : Trace.BoundDescriptor(record(name)),
                Text = text is null ? null : Trace.BoundDescriptor(record(text)),
                TestId = testId is null ? null : Trace.BoundDescriptor(redact(testId)),
                Placeholder = placeholder is null ? null : Trace.BoundDescriptor(redact(placeholder)),
                InputPurpose = node.InputPurpose is null or "none" or "" ? null : node.InputPurpose,
                Value = value is null ? null : Trace.BoundDescriptor(record(value)),
                States = states.Count == 0 ? null : states,
            };
            anchors.Add(new AnchorNode(target, KeyOf(target), node.Children is null or { Count: 0 }));
        }

        return anchors;
    }

    /// <summary>
    /// One step's delta between its start and end screens, each side ordered announcements first, then
    /// leaves, then containers, each in document order, deduplicated and capped. A container's name is
    /// usually its children's names joined, so it repeats what the leaves already say, and on a list-heavy
    /// screen those repeats would crowd the one status line that names the effect out of the cap. A node counts as appeared only when no start
    /// node has its set key, as upstream's <c>describeDelta</c> compares. A node counts as gone only when no end node
    /// matches its anchor the way <see cref="Mismatch"/> checks one: a radio "Express" the pick replaced
    /// with a status reading "Express" vanished, but an anchor of that name would still match the status,
    /// and the recording would fail its own check on every replay. <paramref name="routeMoved"/> says the step
    /// ended on another route than it began on, whose counts are that screen's data rather than the step's result.
    /// <para>
    /// An anchor made of text that never repeats (<see cref="IsTextVolatile"/>, a bare number) is dropped whenever either side of the delta has a
    /// stable anchor: a clock is never a step's result. A count is dropped only from a side that has a stable anchor of its own, since
    /// <c>3 records imported</c> is how an import reports its result. With no stable anchor anywhere the volatile ones stay.
    /// </para>
    /// </summary>
    public static (List<RecordedTarget> Appeared, List<RecordedTarget> Gone) Describe(
        IReadOnlyList<AnchorNode> start,
        IReadOnlyList<AnchorNode> end,
        bool routeMoved
    )
    {
        var startKeys = start.Select(anchor => anchor.Key).ToHashSet(StringComparer.Ordinal);
        var endKeys = end.Select(anchor => anchor.Key).ToHashSet(StringComparer.Ordinal);
        var appeared = Side(end, start, anchor => startKeys.Contains(anchor.Key), routeMoved);
        var candidates = AnchorCandidates(end);
        var gone = Side(
            start,
            end,
            anchor => endKeys.Contains(anchor.Key) || AnchorIn(anchor.Target, candidates(anchor.Target)),
            routeMoved
        );
        static List<RecordedTarget> Pick(DeltaSide side, DeltaSide other)
        {
            var kept =
                side.Stable.Count > 0 ? side.Stable
                : other.Stable.Count > 0 ? side.WithCounts
                : side.All;
            return kept.Take(Max).ToList();
        }

        return (Pick(appeared, gone), Pick(gone, appeared));
    }

    /// <summary>
    /// The anchors that keep the recorded end state from holding on <paramref name="live"/>, or null when
    /// it holds. It holds with every appeared anchor present, no gone anchor present, and no alert on
    /// screen that was not on <paramref name="before"/> and is not one the recording saw appear. The
    /// report names the anchors that failed, not the first ones recorded, so it says which part of the
    /// outcome did not happen again.
    /// </summary>
    public static DeltaMismatch? Mismatch(
        CacheEntry entry,
        IReadOnlyList<AnchorNode> live,
        IReadOnlyList<AnchorNode> before
    )
    {
        var missing = entry.Appeared.Where(anchor => !AppearedIn(anchor, live)).ToList();
        var present = entry.Gone.Where(anchor => AnchorIn(anchor, live)).ToList();
        var earlier = before.Where(anchor => IsAlert(anchor.Target)).ToList();
        var unrecordedAlerts = live.Where(anchor =>
                IsAlert(anchor.Target)
                && !AnchorIn(anchor.Target, earlier)
                && !entry.Appeared.Any(recorded => AppearedIn(recorded, [anchor]))
            )
            .Select(anchor => anchor.Target)
            .ToList();
        return missing.Count == 0 && present.Count == 0 && unrecordedAlerts.Count == 0
            ? null
            : new DeltaMismatch(missing, present, unrecordedAlerts);
    }

    /// <summary>
    /// Whether the replay itself produced some of the recorded delta, measured from
    /// <paramref name="baseline"/>, the first screen the replay saw on the route it ended on: an anchor
    /// that appeared was absent there, or a gone one was there. A recording with no delta is never
    /// evidence. A null baseline means the replay saw no screen on that route before its last action, so
    /// that action moved the route, which is the evidence.
    /// <para>
    /// A control one of the recorded actions targeted (<paramref name="inputTargets"/>) that shows on both
    /// sides of the delta, a field typed into or a switch flipped, echoes the input. Such echoes are
    /// evidence only when the delta holds nothing else.
    /// </para>
    /// </summary>
    public static bool Evidenced(
        CacheEntry entry,
        IReadOnlyList<AnchorNode>? baseline,
        IEnumerable<RecordedTarget> inputTargets
    )
    {
        if (baseline is null)
        {
            return true;
        }

        var targets = inputTargets.Select(IdentityKey).ToHashSet(StringComparer.Ordinal);
        var goneIdentities = entry.Gone.Select(IdentityKey).ToHashSet(StringComparer.Ordinal);
        var changed = entry
            .Appeared.Select(IdentityKey)
            .Where(goneIdentities.Contains)
            .ToHashSet(StringComparer.Ordinal);
        bool Echoes(RecordedTarget anchor) =>
            changed.Contains(IdentityKey(anchor)) && targets.Contains(IdentityKey(anchor));
        var outcome = entry.Appeared.Concat(entry.Gone).Any(anchor => !Echoes(anchor));
        bool Counted(RecordedTarget anchor) => !outcome || !Echoes(anchor);
        return entry.Appeared.Any(anchor => Counted(anchor) && !AppearedIn(anchor, baseline))
            || entry.Gone.Any(anchor => Counted(anchor) && AnchorIn(anchor, baseline));
    }

    /// <summary>
    /// Upstream's <c>anchorCandidates</c>: on an exact-key miss, search the smallest group sharing a required field. A whole form can
    /// share one value but have a different name for each input.
    /// </summary>
    private static Func<RecordedTarget, IReadOnlyList<AnchorNode>> AnchorCandidates(IReadOnlyList<AnchorNode> nodes)
    {
        var fields = new (string Name, Func<RecordedTarget, string?> Get)[]
        {
            ("value", target => target.Value),
            ("name", target => target.Name),
            ("text", target => target.Text),
            ("placeholder", target => target.Placeholder),
            ("testId", target => target.TestId),
        };
        var getters = new Dictionary<string, Func<RecordedTarget, string?>>(StringComparer.Ordinal);
        foreach (var (name, get) in fields)
        {
            getters[name] = get;
        }

        var groups = new Dictionary<string, Dictionary<string, List<AnchorNode>>>(StringComparer.Ordinal);

        // Build each index on demand so a unique value needs no other indexes.
        Func<string, string, IReadOnlyList<AnchorNode>> group = (name, key) =>
        {
            if (!groups.TryGetValue(name, out var buckets))
            {
                buckets = new Dictionary<string, List<AnchorNode>>(StringComparer.Ordinal);
                foreach (var node in nodes)
                {
                    if (getters[name](node.Target) is not { } value)
                    {
                        continue;
                    }

                    if (!buckets.TryGetValue(value, out var bucket))
                    {
                        buckets[value] = bucket = [];
                    }

                    bucket.Add(node);
                }

                groups[name] = buckets;
            }

            if (!buckets.TryGetValue(key, out var matched))
            {
                return [];
            }

            return matched;
        };

        return anchor =>
        {
            // Alerts match after masking volatile text, so raw text cannot narrow them.
            if (IsAlert(anchor))
            {
                return nodes;
            }

            IReadOnlyList<AnchorNode> best = nodes;
            foreach (var (name, get) in fields)
            {
                if (get(anchor) is not { } key)
                {
                    continue;
                }

                // A semantic match can survive a changed test id.
                if (
                    name == "testId"
                    && Relocate.DescriptorTiers(anchor).Any(tier => tier.Kind == DescriptorTierKind.Semantic)
                )
                {
                    continue;
                }

                var matches = group(name, key);
                if (matches.Count <= 1)
                {
                    return matches;
                }

                if (matches.Count < best.Count)
                {
                    best = matches;
                }
            }

            return best;
        };
    }

    /// <summary>One side of the delta in recording order, not yet capped: all of it, the part that is not volatile, and all but the text that never repeats.</summary>
    private sealed record DeltaSide(
        IReadOnlyList<RecordedTarget> All,
        IReadOnlyList<RecordedTarget> Stable,
        IReadOnlyList<RecordedTarget> WithCounts
    );

    /// <summary>The side of the delta <paramref name="nodes"/> holds and <paramref name="other"/> does not (<paramref name="inOther"/>), ordered and not yet capped.</summary>
    private static DeltaSide Side(
        IReadOnlyList<AnchorNode> nodes,
        IReadOnlyList<AnchorNode> other,
        Func<AnchorNode, bool> inOther,
        bool routeMoved
    )
    {
        HashSet<string>? otherShapes = null;
        bool CountIsData(RecordedTarget count)
        {
            if (routeMoved)
            {
                return true;
            }

            otherShapes ??= other.Select(anchor => CountShape(anchor.Target)).ToHashSet(StringComparer.Ordinal);
            return otherShapes.Contains(CountShape(count));
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var announcements = new List<RecordedTarget>();
        var leaves = new List<RecordedTarget>();
        var containers = new List<RecordedTarget>();
        foreach (var anchor in nodes)
        {
            if (!seen.Add(anchor.Key) || inOther(anchor))
            {
                continue;
            }

            (
                anchor.Target.Role is { } role && AnnouncementRoles.Contains(role) ? announcements
                : anchor.Leaf ? leaves
                : containers
            ).Add(anchor.Target);
        }

        var all = announcements.Concat(leaves).Concat(containers).ToList();
        return new DeltaSide(
            all,
            all.Where(anchor => IsAlert(anchor) || !IsVolatile(anchor, CountIsData)).ToList(),
            all.Where(anchor => IsAlert(anchor) || !IsTextVolatile(anchor)).ToList()
        );
    }

    /// <summary>
    /// Whether an anchor's text, or a minted test id that is all it has, cannot read the same on the next run; <paramref name="countIsData"/> decides an
    /// anchor holding a count. A bare number is a badge or a tally, <c>11</c> unread, and is volatile when it is
    /// all the anchor has to say; the same digit inside a named control, a status labelled "Counter" that reads
    /// <c>1</c>, is the step's effect and stays.
    /// </summary>
    private static bool IsVolatile(RecordedTarget anchor, Func<RecordedTarget, bool> countIsData)
    {
        return IsTextVolatile(anchor)
            || (
                AnchorTexts(anchor).Any(text => CountText.Any(pattern => pattern.IsMatch(text))) && countIsData(anchor)
            );
    }

    /// <summary>Whether an anchor is a clock, date, minted id or bare number: never a step's result, whatever the other side shows.</summary>
    private static bool IsTextVolatile(RecordedTarget anchor)
    {
        var label = anchor.Name ?? anchor.Text;
        var bare =
            label is not null
            && BareNumber.IsMatch(label)
            && anchor.TestId is null
            && (anchor.Name is null || anchor.Text is null || anchor.Name == anchor.Text);
        return bare
            || Relocate.DescriptorTiers(anchor).Any(tier => tier.Kind == DescriptorTierKind.Shape)
            || AnchorTexts(anchor).Any(text => VolatileSpans.Any(pattern => pattern.IsMatch(text)));
    }

    /// <summary>The texts an anchor can say its text in: its text, name and value.</summary>
    private static List<string> AnchorTexts(RecordedTarget anchor) =>
        new[] { anchor.Text, anchor.Name, anchor.Value }.OfType<string>().ToList();

    /// <summary>An anchor's key with every digit run read as one placeholder: the text a running count keeps while its numbers move.</summary>
    private static string CountShape(RecordedTarget anchor)
    {
        return KeyOf(
            new RecordedTarget
            {
                Role = anchor.Role,
                Name = anchor.Name is null ? null : Digits.Replace(anchor.Name, "#"),
                Text = anchor.Text is null ? null : Digits.Replace(anchor.Text, "#"),
                TestId = anchor.TestId,
                Placeholder = anchor.Placeholder,
                InputPurpose = anchor.InputPurpose,
                Value = anchor.Value is null ? null : Digits.Replace(anchor.Value, "#"),
                States = anchor.States,
            }
        );
    }

    /// <summary>
    /// Upstream's <c>anchorIn</c>: whether a recorded anchor is on screen, on every tier but a test id shape
    /// (<see cref="Relocate.DescriptorTiers"/>): a vanished anchor stays exact, as entries recorded beside siblings of its shape expect.
    /// </summary>
    private static bool AnchorIn(RecordedTarget anchor, IReadOnlyList<AnchorNode> nodes) =>
        AnchorOnTiers(anchor, nodes, tier => tier.Kind != DescriptorTierKind.Shape);

    /// <summary>Upstream's <c>appearedIn</c>: whether an anchor that appeared is on screen, on any tier: a minted test id matches any node of its shape.</summary>
    private static bool AppearedIn(RecordedTarget anchor, IReadOnlyList<AnchorNode> nodes) =>
        AnchorOnTiers(anchor, nodes, _ => true);

    /// <summary>
    /// Upstream's <c>anchorOnTiers</c>: whether some tier of a recorded anchor that <paramref name="tried"/> admits equals some projected node
    /// on every field the anchor recorded (role, name, text, test id, placeholder, input purpose), and on its value and states exactly: an empty
    /// field is not the field filled in, nor an unchecked switch the switch turned on. A test id is forgiven when the other fields still identify
    /// the node, since some apps mint them per render. An alert is compared by its shape.
    /// </summary>
    private static bool AnchorOnTiers(
        RecordedTarget anchor,
        IReadOnlyList<AnchorNode> nodes,
        Func<DescriptorTier, bool> tried
    )
    {
        var states = StatesKey(anchor);
        Func<RecordedTarget, RecordedTarget> shape = IsAlert(anchor) ? AlertShaped : descriptor => descriptor;
        return Relocate
            .DescriptorTiers(anchor)
            .Any(tier =>
                tried(tier)
                && nodes.Any(node =>
                    Relocate.TierView(tier, node.Target) is { } view
                    && string.Equals(node.Target.Value, anchor.Value, StringComparison.Ordinal)
                    && StatesKey(node.Target) == states
                    && Relocate.FieldsEqual(shape(tier.Descriptor), shape(view), AnchorFields)
                )
            );
    }

    // An alert with its volatile parts read as placeholders; any other anchor as it is.
    private static RecordedTarget Shape(RecordedTarget anchor) => IsAlert(anchor) ? AlertShaped(anchor) : anchor;

    private static RecordedTarget AlertShaped(RecordedTarget anchor)
    {
        return new RecordedTarget
        {
            Role = anchor.Role,
            Name = anchor.Name is null ? null : AlertShape(anchor.Name),
            Text = anchor.Text is null ? null : AlertShape(anchor.Text),
            TestId = anchor.TestId,
            Placeholder = anchor.Placeholder,
            InputPurpose = anchor.InputPurpose,
            Value = anchor.Value,
            States = anchor.States,
        };
    }

    private static bool IsAlert(RecordedTarget anchor)
    {
        return anchor.Role is { } role && AlertRoles.Contains(role);
    }

    /// <summary>
    /// An alert text with its volatile parts read as one placeholder each: <c>Session expires at 17:42</c>
    /// and <c>Session expires at 17:45</c> are the same alert.
    /// </summary>
    private static string AlertShape(string text)
    {
        return VolatileSpans.Aggregate(text, (masked, span) => span.Replace(masked, "#"));
    }

    /// <summary>
    /// Set key for one anchor. An anchor the other fields identify is keyed without its test id, so an app that mints test ids
    /// per render cannot make every unchanged control look new; a node only a test id identifies keeps it.
    /// The states and the value make a control that changed a node of the delta on both sides: the switch
    /// as it was, gone, and as it is, appeared. An alert is keyed by its shape, so one whose countdown
    /// ticked while the step ran stayed on screen.
    /// </summary>
    private static string KeyOf(RecordedTarget anchor)
    {
        return IdentityKey(anchor) + "\n" + anchor.Value + "\n" + StatesKey(anchor);
    }

    /// <summary>
    /// A control's key without what a step sets on it, its value and states: the same control before and after.
    /// It is the anchor's loosest identifying tier (<see cref="Relocate.DescriptorTiers"/>) over the anchor fields: without the test id whenever
    /// the other fields identify the node, and a minted test id read as its shape.
    /// </summary>
    private static string IdentityKey(RecordedTarget anchor)
    {
        var shape = Shape(anchor);
        var tiers = Relocate.DescriptorTiers(shape);
        var loosest = tiers.Count == 0 ? shape : tiers[^1].Descriptor;
        return string.Join(
            '\n',
            loosest.Role,
            loosest.Name,
            loosest.Text,
            loosest.TestId,
            loosest.Placeholder,
            loosest.InputPurpose
        );
    }

    private static string StatesKey(RecordedTarget anchor)
    {
        return anchor.States is null ? "" : string.Join(',', anchor.States);
    }

    private static bool StateOf(SemanticNodeStates? states, string state)
    {
        return state switch
        {
            "checked" => states?.Checked == true,
            "expanded" => states?.Expanded == true,
            "pressed" => states?.Pressed == true,
            _ => states?.Selected == true,
        };
    }
}

/// <summary>One node projected as an anchor, with its set key and whether it has no children.</summary>
internal sealed record AnchorNode(RecordedTarget Target, string Key, bool Leaf);

/// <summary>What kept a recorded end state from holding on a fresh observation (<see cref="Anchors.Mismatch"/>), anchor by anchor.</summary>
/// <param name="Missing">Appeared anchors no node matches.</param>
/// <param name="Present">Gone anchors some node still matches.</param>
/// <param name="UnrecordedAlerts">Alerts on screen that were not there before and the recording never saw appear.</param>
internal sealed record DeltaMismatch(
    IReadOnlyList<RecordedTarget> Missing,
    IReadOnlyList<RecordedTarget> Present,
    IReadOnlyList<RecordedTarget> UnrecordedAlerts
);
