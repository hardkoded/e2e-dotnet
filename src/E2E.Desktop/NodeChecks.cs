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
