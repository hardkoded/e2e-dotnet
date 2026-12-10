// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Desktop;

/// <summary>
/// What the surface asks of the nodes of a read: whether one is the node a binding names, what takes a press at a point, and the tree as the
/// harness is handed it. Upstream's <c>node-checks.ts</c>; a C# file cannot hold free functions, so they are static members of this class.
/// </summary>
internal static class NodeChecks
{
    /// <summary>Roles whose <c>Click</c> may be a selection (<c>AXSelected</c>), not a press of their own.</summary>
    private static readonly HashSet<string> SelectedByClick = ["row", "cell", "treeitem", "option", "tab"];

    /// <summary>
    /// Whether a node of a fresh read is the one a binding names: by its id when that comes from its identity, else by its role, name, developer
    /// id, place, and as many twins around it as before.
    /// </summary>
    internal static bool SameNode(NodeBinding candidate, NodeBinding binding) =>
        binding.Stable
            ? candidate.Id == binding.Id
            : candidate.Role == binding.Role
                && candidate.Name == binding.Name
                && candidate.TestId == binding.TestId
                && SameRect(candidate.Rect, binding.Rect)
                && candidate.Likeness == binding.Likeness;

    /// <summary>Whether a node takes a press of its own, as the driver's hit test judges an element under the pointer.</summary>
    internal static bool Pressable(NodeBinding binding) =>
        binding.Actions.Contains("Click") && !SelectedByClick.Contains(binding.Role ?? "");

    /// <summary>The ids of the nodes above the node <paramref name="id"/> in a tree, from the root down; none when the tree does not hold it.</summary>
    internal static List<string> Ancestors(SemanticNode root, string id)
    {
        static List<string>? Above(SemanticNode node, string id)
        {
            if (node.Ref.Id == id)
            {
                return [];
            }

            foreach (var child in node.Children ?? [])
            {
                if (Above(child, id) is { } below)
                {
                    return [node.Ref.Id, .. below];
                }
            }

            return null;
        }

        return Above(root, id) ?? [];
    }

    /// <summary>Whether a rect holds a point.</summary>
    internal static bool Holds(Rect rect, Point point) =>
        point.X >= rect.X && point.Y >= rect.Y && point.X < rect.X + rect.Width && point.Y < rect.Y + rect.Height;

    /// <summary>
    /// An observation tree with each field cut at the contract's limit, the end dropped: a name at <see cref="ObservationLimits.Name"/>, text, a
    /// value, and a selection at <see cref="ObservationLimits.Text"/>. The harness reads a field exactly at its limit as one that may have been
    /// cut (and redacts a secret it may end with), and one long label can no longer crowd the controls after it out of what the agent reads.
    /// <c>locate</c> matches on the whole tree, and single-node reads carry the whole value.
    /// </summary>
    internal static SemanticNode Bounded(SemanticNode node)
    {
        static string? Cut(string? text, int limit) => text is not null && text.Length > limit ? text[..limit] : text;
        return node with
        {
            Name = Cut(node.Name, ObservationLimits.Name),
            Text = Cut(node.Text, ObservationLimits.Text),
            Value = Cut(node.Value, ObservationLimits.Text),
            Selection = Cut(node.Selection, ObservationLimits.Text),
            Children = node.Children is null ? null : [.. node.Children.Select(Bounded)],
        };
    }

    /// <summary>
    /// Whether a locator's matches in a read that left out items of a long list out of view (<c>ChildrenOutOfView</c>) are all it would match in the
    /// whole window. Every item left out is hidden, so an expression whose matches are never hidden (a role query, or one asked to be
    /// <c>Visible</c>) misses none of them, when its scope, if any, is whole too: a scope's missed match could change which nodes the query searches
    /// (the first match of a text scope could be an item left out). Nor does an index or a union of such expressions miss one. A filter on what a
    /// node holds is whole only when none of its candidates holds a list with items left out. Any other expression (a text or test id query, which
    /// match hidden nodes, or a selector) could miss one. Upstream's <c>wholeInReadWithItemsOutOfView</c>.
    /// </summary>
    internal static bool WholeInReadWithItemsOutOfView(LocatorExpression expression, SemanticNode root) =>
        WholeInReadWithItemsOutOfView(expression, root, expression.IncludeHidden);

    /// <summary>
    /// <paramref name="includeHidden"/> is <see cref="LocatorExpression.IncludeHidden"/> of the whole expression (.NET-only: <c>ToBeAttachedAsync</c> and
    /// <c>WaitForAsync</c> set it), which makes a role query match a hidden node too, so it can match an item left out; a <c>Visible</c> query never does.
    /// </summary>
    private static bool WholeInReadWithItemsOutOfView(
        LocatorExpression expression,
        SemanticNode root,
        bool includeHidden
    )
    {
        switch (expression.Kind)
        {
            case "index":
                return WholeInReadWithItemsOutOfView(expression.Source!, root, includeHidden);
            case "union":
                return WholeInReadWithItemsOutOfView(expression.Left!, root, includeHidden)
                    && WholeInReadWithItemsOutOfView(expression.Right!, root, includeHidden);
            case "filter":
                if (!WholeInReadWithItemsOutOfView(expression.Source!, root, includeHidden))
                {
                    return false;
                }

                var conditions =
                    expression.Has is not null
                    || expression.HasNot is not null
                    || expression.HasText is not null
                    || expression.HasNotText is not null;
                return !conditions
                    || !ExpressionResolution.ResolveExpression(expression.Source!, [root]).Any(HoldsItemsOutOfView);
            case "selector" or "frame":
                return false;
            default:
                return ((expression.Kind == "role" && !includeHidden) || expression.Visible)
                    && (
                        expression.Parent is null
                        || WholeInReadWithItemsOutOfView(expression.Parent, root, includeHidden)
                    );
        }
    }

    /// <summary>Whether a node, or a node under it, left out children out of view.</summary>
    private static bool HoldsItemsOutOfView(SemanticNode node) =>
        (node.ChildrenOutOfView ?? 0) > 0 || (node.Children ?? []).Any(HoldsItemsOutOfView);

    /// <summary>Whether two rects are the same; two missing rects are not.</summary>
    internal static bool SameRect(Rect? a, Rect? b) =>
        a is { } left
        && b is { } right
        && left.X == right.X
        && left.Y == right.Y
        && left.Width == right.Width
        && left.Height == right.Height;

    /// <summary>Whether two lists of secure-field rects are the same, in order. Upstream's <c>sameRects</c>.</summary>
    internal static bool SameRects(IReadOnlyList<Rect>? a, IReadOnlyList<Rect> b) =>
        a is not null && a.Count == b.Count && a.Zip(b).All(pair => SameRect(pair.First, pair.Second));
}
