// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Engine;
using E2E.Internal;
using static E2E.Agent;

namespace E2E;

/// <summary>
/// Upstream's <c>PlacedPoint</c> (<c>agent/actions.ts</c>): a bare viewport point and the listed node that contained it, if any, with the
/// container key (<paramref name="Within"/>) and twin <paramref name="Position"/> of that node. The recorder places the point inside the
/// node's box.
/// </summary>
internal sealed record PlacedPoint(
    Point Point,
    SemanticNode? Under = null,
    string? Within = null,
    TracePosition? Position = null,
    bool TwinsWithoutTestId = false,
    bool CountedOnEarlierLook = false,
    IdScope? IdScope = null
);

/// <summary>
/// Upstream's <c>Placement</c>: where a node sat when it was acted on, for the trace. The container it sat in, and its place among the
/// controls its own description matched. <paramref name="TwinsWithoutTestId"/>: other controls matched the node's fields apart from its test id
/// (<see cref="RecordedTarget.TwinsWithoutTestId"/>). <paramref name="CountedOnEarlierLook"/>: the count was taken on a look an earlier action of the
/// step ran from (<see cref="RecordedTarget.CountedOnEarlierLook"/>).
/// </summary>
/// <remarks>
/// <paramref name="Within"/> is the container's key (<see cref="AgentActions.ContainerKey"/>). <paramref name="IdScope"/> says how the target's
/// test id is scoped (<see cref="Relocate.RecordingIdScope"/>), null when the target is not told by its test id.
/// </remarks>
internal readonly record struct Placement(
    string? Within,
    TracePosition? Position,
    bool TwinsWithoutTestId = false,
    bool CountedOnEarlierLook = false,
    IdScope? IdScope = null
);

/// <summary>
/// Upstream's <c>idScope</c> of a <c>Placement</c>: the container key and ancestor test id that tell a target's test id apart, or
/// <see cref="Ambiguous"/> when nothing does. Upstream types it inline, a union with the string <c>ambiguous</c>; C# has no such type.
/// </summary>
internal sealed record IdScope(string? Within = null, string? WithinTestId = null, bool IsAmbiguous = false)
{
    /// <summary>Upstream's <c>'ambiguous'</c>.</summary>
    public static IdScope Ambiguous { get; } = new(IsAmbiguous: true);
}

/// <summary>
/// Upstream's <c>agent/actions.ts</c>, the part that names the container a node sits in: the key a trace records with an action
/// (<c>within</c>) and a replay requires of the node it re-finds.
/// </summary>
internal static class AgentActions
{
    /// <summary>The name an event reports for an action string (upstream's <c>ActionName</c>); a project tool reads <see cref="ActionName.Tool"/>.</summary>
    public static ActionName NameOf(string action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (action.StartsWith(ActionNames.ProjectToolEventPrefix, StringComparison.Ordinal))
        {
            return ActionName.Tool;
        }

        return action switch
        {
            "tap" => ActionName.Tap,
            "doubleTap" => ActionName.DoubleTap,
            "longPress" => ActionName.LongPress,
            "secondaryTap" => ActionName.SecondaryTap,
            "hover" => ActionName.Hover,
            "scrollTo" => ActionName.ScrollTo,
            "fill" or "clear" => ActionName.Type,
            "press" => ActionName.Press,
            "select" => ActionName.Select,
            "check" or "uncheck" => ActionName.Check,
            "upload" => ActionName.Upload,
            "drag" => ActionName.Drag,
            "scroll" => ActionName.Scroll,
            "scrollUntil" => ActionName.ScrollUntil,
            "navigate" => ActionName.Navigate,
            "back" => ActionName.Back,
            "resize" => ActionName.Resize,
            "switchTab" => ActionName.SwitchTab,
            "closeTab" => ActionName.CloseTab,
            "tapAt" => ActionName.TapAt,
            "hoverAt" => ActionName.HoverAt,
            "dragAt" => ActionName.DragAt,
            "swipeAt" => ActionName.SwipeAt,
            "typeText" => ActionName.TypeText,
            "pressKey" => ActionName.PressKey,
            "dismissKeyboard" => ActionName.DismissKeyboard,
            _ => throw new ArgumentException("\"" + action + "\" is not an action an event reports.", nameof(action)),
        };
    }

    /// <summary>The project tool an action string names, or null.</summary>
    public static string? ToolNameOf(string action) =>
        action.StartsWith(ActionNames.ProjectToolEventPrefix, StringComparison.Ordinal)
            ? action[ActionNames.ProjectToolEventPrefix.Length..]
            : null;

    /// <summary>
    /// Upstream's <c>actionEvent</c>: the <c>onAction</c> event of one committed action. A point action carries its points; a secret fill
    /// reads <see cref="ActionName.TypeSecret"/>. Points are values, so a hook cannot move what the trace cache records.
    /// </summary>
    public static ActionEvent EventOf(RecordedAction action, int index, string summary, ActionSource source)
    {
        ArgumentNullException.ThrowIfNull(action);
        return action.Kind switch
        {
            "tapAt" when action.Point is { } point => new TapAtActionEvent(index, action.Kind, summary, source, point),
            "hoverAt" when action.Point is { } point => new HoverAtActionEvent(
                index,
                action.Kind,
                summary,
                source,
                point
            ),
            "dragAt" when action.From is { Point: { } from } && action.To is { Point: { } to } => new DragAtActionEvent(
                index,
                action.Kind,
                summary,
                source,
                from,
                to
            ),
            "swipeAt" when action.From is { Point: { } from } && action.To is { Point: { } to } =>
                new SwipeAtActionEvent(index, action.Kind, summary, source, from, to),
            "fill" when action.Value is { } value && value.StartsWith("<secret:", StringComparison.Ordinal) =>
                new ActionEvent(index, action.Kind, summary, source) { ActionName = ActionName.TypeSecret },
            _ => new ActionEvent(index, action.Kind, summary, source),
        };
    }

    /// <summary>Roles whose first text names the thing a control belongs to: a row's key, a list item's title.</summary>
    private static readonly HashSet<string> ContainerRoles = new(
        ["row", "listitem", "article", "group", "region", "dialog", "alert", "alertdialog", "tabpanel"],
        StringComparer.Ordinal
    );

    /// <summary>
    /// Upstream's <c>containerKey</c>: the key of the nearest named container a node sits in, when that key says more than the node's own
    /// name. Ten rows each with a "Delete" button are ten identical descriptors; "Delete in the row that starts with Budget draft" is one.
    /// A row, list item or article is keyed by its title, the other buttons it holds and the groups between it and the node; a region or group
    /// by its heading; a dialog by its first text; an alert by its own label. Only the nearest container counts. A container whose first text
    /// belongs to a twin of the row the node came up through is a list, and keys nothing by that text: a windowed list renders whichever rows
    /// are near the viewport, so its first row is a scroll position, not a place. The text is read redacted, as the model reads it and the
    /// trace records it.
    /// </summary>
    public static string? ContainerKey(
        SemanticNode node,
        IReadOnlyDictionary<SemanticNode, SemanticNode> parents,
        Redactor redactor
    )
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(parents);
        ArgumentNullException.ThrowIfNull(redactor);
        var own = Squash(Read(node.Name ?? node.Text, redactor));
        var record = ContainerLabel.EnclosingRow(node, parents);
        var groups = new List<string>();
        var came = node;
        while (parents.TryGetValue(came, out var container))
        {
            if (
                record is not null
                && container.Role == "group"
                && ContainerLabel.OwnLabel(container, redactor) is { } group
            )
            {
                groups.Add(group);
            }

            if ((record is null || ReferenceEquals(container, record)) && ContainerRoles.Contains(container.Role ?? ""))
            {
                var row = ContainerLabel.IsRecord(container.Role);
                var title = row
                    ? ContainerLabel.RowTitle(container, redactor)
                    : ContainerLabel.FirstLeafText(container, redactor, skipButtons: container.Role == "dialog");
                var leaf = NamedAfterTwinOf(container, came, redactor) ? null : title;
                var label = ContainerLabel.OwnLabel(container, redactor);
                if (row)
                {
                    return groups.Count == 0 && !string.IsNullOrEmpty(leaf) && Squash(leaf) == own
                        ? null
                        : ContainerLabel.RowLabel(container, node.Ref.Id, leaf, redactor, groups);
                }

                var alert = container.Role is "alert" or "alertdialog";
                var section = container.Role is "region" or "group";
                if (section)
                {
                    var heading = ContainerLabel.SectionHeading(container, redactor)
                        ?? (
                            label is null
                                ? null
                                : ContainerLabel.FirstLeafText(
                                    container,
                                    redactor,
                                    skipButtons: true,
                                    exceptId: node.Ref.Id
                                )
                        );
                    if (!string.IsNullOrEmpty(heading))
                    {
                        return TextRules.Collapse(
                            label is not null && label != heading
                                ? "[" + UploadPaths.Quote(label) + "," + UploadPaths.Quote(heading) + "]"
                                : heading
                        );
                    }
                }

                var key = alert || (section && label is not null) ? label : leaf ?? label;
                var clean = key is null ? "" : TextRules.Collapse(key);
                return clean.Length == 0 || Squash(clean) == own ? null : clean;
            }

            came = container;
        }

        return null;
    }

    /// <summary>Upstream's <c>parentsOf</c>: the parent of every non-root node of the tree.</summary>
    public static Dictionary<SemanticNode, SemanticNode> ParentsOf(IEnumerable<SemanticNode> roots)
    {
        var parents = new Dictionary<SemanticNode, SemanticNode>(ReferenceEqualityComparer.Instance);
        foreach (var node in LocatorResolver.Walk(roots))
        {
            foreach (var child in node.Children ?? [])
            {
                parents[child] = node;
            }
        }

        return parents;
    }

    // Whether the container's first text sits in a child that is a container of the same role as the branch, the child the keyed node
    // came up through, and not the branch itself: the container is then a list of such rows, named after whichever one comes first.
    private static bool NamedAfterTwinOf(SemanticNode container, SemanticNode branch, Redactor redactor)
    {
        if (!ContainerRoles.Contains(branch.Role ?? ""))
        {
            return false;
        }

        foreach (var child in container.Children ?? [])
        {
            var own = child.Children is null or { Count: 0 }
                ? (Read(child.Text ?? child.Name, redactor) ?? "").Trim()
                : "";
            if (own.Length == 0 && ContainerLabel.FirstLeafText(child, redactor) is null)
            {
                continue;
            }

            return !ReferenceEquals(child, branch) && child.Role == branch.Role;
        }

        return false;
    }

    // Upstream redacts each node field once, when it builds the observation; the port keeps raw nodes, so the text is redacted here.
    private static string? Read(string? text, Redactor redactor) => RedactField(text, ObservationLimits.Text, redactor);

    private static string Squash(string? text) => TextRules.Normalize(text ?? "").ToLowerInvariant();

    /// <summary>Upstream's <c>NODE_ACTION_PROSE</c>: how each node action reads around the node it acted on.</summary>
    private static readonly Dictionary<string, string> NodeActionProse = new(StringComparer.Ordinal)
    {
        ["tap"] = "tap {0}",
        ["doubleTap"] = "double-tap {0}",
        ["longPress"] = "long-press {0}",
        ["secondaryTap"] = "secondary-tap {0}",
        ["hover"] = "hover over {0}",
        ["scrollTo"] = "scroll {0} into view",
    };

    /// <summary>How a keyboard dismissal reads, recorded or uncertain. Upstream's <c>DISMISS_KEYBOARD_SUMMARY</c>.</summary>
    internal const string DismissKeyboardSummary = "dismiss the keyboard";

    /// <summary>
    /// Upstream's <c>describeAction</c> (the <c>summary</c> of its <c>DescribedAction</c>): one committed action as redacted, bounded prose,
    /// <c>tap button "Approve"</c> or <c>fill secret "password" into textbox "Password"</c>. A secret's value never appears, its name stands in.
    /// A typed or selected value, a key, a location, and an uploaded path pass through <paramref name="redactor"/>. The target is the descriptor
    /// the action holds flat; <paramref name="target"/> and <paramref name="destination"/> stand in for the ones a point action sat in, which the
    /// recorder reads off the listed node before it drops an anonymous one.
    /// </summary>
    public static string DescribeAction(
        RecordedAction action,
        Redactor redactor,
        RecordedTarget? target = null,
        RecordedTarget? destination = null
    )
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(redactor);
        switch (action.Kind)
        {
            case "tapAt" or "hoverAt":
                target ??= action.Described ?? action.Under?.Target;
                break;
            case "dragAt" or "swipeAt":
                target ??= action.Described ?? action.From?.Under?.Target;
                destination ??= action.DescribedDestination ?? action.To?.Under?.Target;
                break;
            default:
                // The Text of a scrollUntil and a tool gap is the text paged toward and the tool's name, not the target's text.
                var descriptor = E2E.Cache.TraceRecorder.TargetOf(action);
                if (action.Kind is "scrollUntil" or "tool")
                {
                    descriptor.Text = null;
                }

                target ??= action.Described ?? descriptor;
                destination ??= action.DescribedDestination ?? action.Destination;
                break;
        }

        target = Described(target);
        destination = Described(destination);
        var where = DescribeForSummary(target);
        string Safe(string value) => QuoteText(redactor.Redact(TextRules.SanitizeText(value)));
        var prose = action.Kind switch
        {
            "tap" or "doubleTap" or "longPress" or "secondaryTap" or "hover" or "scrollTo" => string.Format(
                CultureInfo.InvariantCulture,
                NodeActionProse[action.Kind],
                where
            ) + (action.Modifiers is { Count: > 0 } held ? " with " + string.Join('+', held) + " held" : ""),
            "fill" when Trace.IsSecretMarker(action) => "fill secret "
                + QuoteText(action.Value![8..^1])
                + " into "
                + where,
            "fill" when action.Param is { } pointer => "type param " + Safe(pointer) + " into " + where,
            "fill" => "type " + Safe(action.Value ?? "") + " into " + where,
            "clear" => "type " + Safe("") + " into " + where,
            "press" => "press " + Safe(action.Key ?? "") + " on " + where,
            "select" => "select " + Safe(action.Value ?? "") + " in " + where,
            "check" => "check " + where,
            "uncheck" => "uncheck " + where,
            "upload" => "upload " + string.Join(", ", (action.Paths ?? []).Select(Safe)) + " to " + where,
            "drag" => "drag " + where + " to " + DescribeForSummary(destination),
            "scroll" => target is null ? "scroll " + action.Direction : "scroll " + action.Direction + " on " + where,
            "scrollUntil" => "scroll "
                + action.Direction
                + (target is null ? "" : " on " + where)
                + " until "
                + Safe(action.Text ?? "")
                + " shows"
                + PagesTaken(action.Screens),
            "navigate" => "navigate to " + Safe(action.Url ?? ""),
            "back" => "navigate back",
            "resize" => "resize the viewport to "
                + Number(action.Size?.Width ?? 0)
                + "x"
                + Number(action.Size?.Height ?? 0),
            "switchTab" => "switch to tab " + Number((action.Tab ?? 0) + 1),
            "closeTab" => "close tab " + Number((action.Tab ?? 0) + 1),
            "typeText" => "type "
                + Safe(action.Value ?? "")
                + " into the focused field"
                + (action.Replace == true ? ", replacing its value" : ""),
            "pressKey" => "press " + Safe(action.Key ?? "") + " on the focused field",
            "dismissKeyboard" => DismissKeyboardSummary,
            "tapAt" or "hoverAt" => (action.Kind == "tapAt" ? "tap" : "hover over")
                + " the point "
                + PointText(action.Point)
                + (target is null ? "" : " on " + where),
            "dragAt" or "swipeAt" => (action.Kind == "dragAt" ? "drag" : "swipe")
                + " from the point "
                + PointText(action.From?.Point)
                + (target is null ? "" : " on " + where)
                + " to the point "
                + PointText(action.To?.Point)
                + (destination is null ? "" : " on " + DescribeForSummary(destination)),
            "tool" => "tool " + redactor.Redact(action.Text ?? ""),
            "callTool" => "tool " + redactor.Redact(action.Tool ?? ""),
            _ => action.Kind,
        };
        return TextRules.Bound(prose, Trace.MaxTraceSummaryChars);
    }

    /// <summary>
    /// Upstream's <c>recordingTarget</c>: a target whose test id the recording can tell apart, stored as that id, its scope, and its label as a
    /// veto (<see cref="RecordedTarget.ActionLabel"/>) rather than as a second way to find it. Any other target is stored as described.
    /// </summary>
    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(target))]
    public static RecordedTarget? RecordingTarget(RecordedTarget? target, IdScope? scope, Redactor redactor)
    {
        ArgumentNullException.ThrowIfNull(redactor);
        if (
            scope is null
            || scope.IsAmbiguous
            || target is null
            || target.TestId?.Contains("<secret:", StringComparison.Ordinal) == true
        )
        {
            return target;
        }

        return new RecordedTarget
        {
            ActionLabel = target.Name ?? target.Text,
            Role = target.Role,
            TestId = target.TestId,
            Placeholder = target.Placeholder,
            InputPurpose = target.InputPurpose,
            Within = scope.Within is null || target.Within is null ? null : target.Within,
            WithinTestId = scope.WithinTestId is null ? null : redactor.Redact(scope.WithinTestId),
        };
    }

    /// <summary>
    /// Upstream's <c>unsafeTarget</c> of <c>describeAction</c>, before the length check: whether a target acted on in this placement cannot be
    /// recorded for a replay: nothing tells its test id apart, or <paramref name="redactor"/>, as it is now, changes what scopes it.
    /// </summary>
    public static bool UnsafeTarget(string? within, IdScope? scope, Redactor redactor)
    {
        ArgumentNullException.ThrowIfNull(redactor);
        return scope?.IsAmbiguous == true
            || (scope?.WithinTestId is { } parent && redactor.Redact(parent) != parent)
            || (within is not null && redactor.Redact(within) != within);
    }

    // A descriptor that names nothing is no target (upstream's describeTarget returns undefined for it).
    private static RecordedTarget? Described(RecordedTarget? target) =>
        target is { } named
        && (
            named.Role is not null
            || named.Name is not null
            || named.Text is not null
            || named.TestId is not null
            || named.Placeholder is not null
            || named.InputPurpose is not null
        )
            ? named
            : null;

    // Upstream's describeForSummary: the target's label, the container it sat in, then its place among its twins, (2 of 3).
    private static string DescribeForSummary(RecordedTarget? target)
    {
        if (target is null)
        {
            return "the screen";
        }

        var label = RecordedTarget.TargetLabel(target);
        var placed = target.Within is null ? label : label + " in " + QuoteText(target.Within);
        return target.Position is null
            ? placed
            : placed + " (" + Number(target.Position.Index + 1) + " of " + Number(target.Position.Of) + ")";
    }

    // Upstream's quote: a value bounded to 40 characters, as JSON text.
    private static string QuoteText(string value) => UploadPaths.Quote(TextRules.Bound(value, 40));

    private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    private static string PointText(Point? point) =>
        point is { } at ? "(" + Number(at.X) + ", " + Number(at.Y) + ")" : "(0, 0)";

    private static string PagesTaken(int? screens) =>
        screens is not { } pages
            ? ""
            : " (" + (pages == 0 ? "already there" : Number(pages) + (pages == 1 ? " screen" : " screens")) + ")";
}
