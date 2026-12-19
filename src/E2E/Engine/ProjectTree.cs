// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>A child document's tree, and where its viewport sits inside the frame element's border box. Upstream's <c>FrameChild</c> (<c>dom/project.ts</c>).</summary>
internal sealed record FrameChild(SemanticNode Tree, BoundingBox Inset);

/// <summary>
/// Where the frame a node was located in sits: its element's border box and the content box inside it. Null for a frame with no
/// box. <paramref name="Ancestors"/> are the frames around it, whose content boxes clip what it shows. Upstream's <c>LocatedFrame</c>
/// (<c>dom/project.ts</c>).
/// </summary>
internal sealed record LocatedFrame(
    BoundingBox Border,
    BoundingBox Inset,
    IReadOnlyList<LocatedFrame>? Ancestors = null
);

/// <summary>
/// The host side of a read: the flat node list each document's reader answered, built into the contract's tree, with every child
/// document under its iframe node and every box in the top-level viewport. Upstream's <c>assembleTree</c> and <c>locatedNode</c>
/// (<c>dom/project.ts</c>); the web engine builds its observation in the page (<c>PageScript.Collect</c>) and places frame boxes
/// itself, so this is the path an engine without element handles (the Electron engine, #3171) reads through.
/// </summary>
internal static class ProjectTree
{
    /// <summary>
    /// Rebuilds the tree from the depth-first node list, which holds at least the root. Descendants always follow their parent, so
    /// children are complete before a parent is built. Child documents attach under their iframe nodes.
    /// </summary>
    public static SemanticNode AssembleTree(
        IReadOnlyList<RawObservedNode> nodes,
        IReadOnlyList<string> ids,
        IReadOnlyList<string>? framePath,
        IReadOnlyDictionary<int, FrameChild>? frameChildren = null
    )
    {
        var childLists = new List<SemanticNode>[nodes.Count];
        for (var index = 0; index < childLists.Length; index++)
        {
            childLists[index] = [];
        }

        var built = new SemanticNode[nodes.Count];
        for (var index = nodes.Count - 1; index >= 0; index--)
        {
            var raw = nodes[index];
            var embedded = frameChildren?.GetValueOrDefault(index);
            // Children were appended last first, so one reverse puts them in document order.
            var children = new List<SemanticNode>(childLists[index]);
            children.Reverse();
            if (embedded is not null)
            {
                // A hidden iframe renders nothing of its document, which reads its own nodes as visible all the same.
                var tree = raw.Hidden ? HideTree(embedded.Tree) : embedded.Tree;
                if (raw.Rect is { } border)
                {
                    // A child document measured its nodes against its own viewport, which starts at the frame element's content
                    // box. Shifted by that box and clipped to it, every box in the tree is in the top-level viewport's CSS pixels.
                    children.Insert(0, PlaceInFrame(tree, ContentBox(border.Box, embedded.Inset)));
                }
                else
                {
                    // An iframe with no box (display: none) still holds its document, every node of it hidden and nowhere on screen.
                    children.Insert(0, HideTree(Unplaced(embedded.Tree)));
                }
            }

            var node = ToSemanticNode(new NodeRef(ids[index], ""), raw, children, framePath);
            built[index] = node;
            if (raw.Parent >= 0)
            {
                childLists[raw.Parent].Add(node);
            }
        }

        return built[0];
    }

    /// <summary>
    /// One located node, outside any tree, as the observation tree would report it: its box in the top-level viewport's space, and
    /// no box when its frame has none or the node lies outside it. <paramref name="framed"/> says the node was located in a frame
    /// at all (upstream's <c>undefined</c> frame): without it the box stands as read.
    /// </summary>
    public static SemanticNode LocatedNode(NodeRef reference, RawObservedNode raw, LocatedFrame? frame, bool framed)
    {
        var node = ToSemanticNode(reference, raw, [], null, located: true);
        if (!framed || node.Rect is null)
        {
            return node;
        }

        if (frame is null)
        {
            return node with { Rect = null, Origin = null };
        }

        var box = ContentBox(frame.Border, frame.Inset);
        // The tree is clipped once per frame it is placed in; a located node meets all its frames at once.
        var shown = (BoundingBox?)box;
        foreach (var ancestor in frame.Ancestors ?? [])
        {
            shown = shown is { } bounds ? ClipRect(bounds, ContentBox(ancestor.Border, ancestor.Inset)) : null;
        }

        if (shown is not { } visible)
        {
            return node with { Rect = null, Origin = null };
        }

        var (rect, origin) = FramePlacement.PlaceBoxInFrame(node.Rect, node.Origin, box, visible);
        return node with { Rect = rect, Origin = origin };
    }

    /// <summary>The part of <paramref name="rect"/> inside <paramref name="bounds"/>, null when they share no area. Upstream's <c>clipRect</c>.</summary>
    private static BoundingBox? ClipRect(BoundingBox rect, BoundingBox bounds)
    {
        var x0 = Math.Max(rect.X, bounds.X);
        var y0 = Math.Max(rect.Y, bounds.Y);
        var x1 = Math.Min(rect.X + rect.Width, bounds.X + bounds.Width);
        var y1 = Math.Min(rect.Y + rect.Height, bounds.Y + bounds.Height);
        return x1 <= x0 || y1 <= y0 ? null : new BoundingBox(x0, y0, x1 - x0, y1 - y0);
    }

    /// <summary>A frame element's content box, from its border box and where the content box sits inside it.</summary>
    private static BoundingBox ContentBox(BoundingBox border, BoundingBox inset) =>
        new(border.X + inset.X, border.Y + inset.Y, inset.Width, inset.Height);

    /// <summary>The tree with no boxes: the document of a frame that has none.</summary>
    private static SemanticNode Unplaced(SemanticNode node) =>
        node with
        {
            Rect = null,
            Origin = null,
            Children = node.Children?.Select(Unplaced).ToArray(),
        };

    /// <summary>The tree with every node hidden: the document of a frame that is itself hidden.</summary>
    private static SemanticNode HideTree(SemanticNode node) =>
        node with
        {
            States = (node.States ?? new SemanticNodeStates()) with { Hidden = true },
            Children = node.Children?.Select(HideTree).ToArray(),
        };

    /// <summary>The tree with every box translated into the frame's space and clipped to its box; a box left empty by the clip is dropped.</summary>
    private static SemanticNode PlaceInFrame(SemanticNode node, BoundingBox frame)
    {
        var placed = node.Rect is { } rect ? FramePlacement.PlaceBoxInFrame(rect, node.Origin, frame) : (null, null);
        return node with
        {
            Rect = placed.Item1,
            Origin = placed.Item2,
            Children = node.Children?.Select(child => PlaceInFrame(child, frame)).ToArray(),
        };
    }

    // One raw node as the contract carries it, as the web engine's ToNode builds it from the walk's DTO: placeholder into the
    // attributes when the page script read it apart, whole href and test id restored on a located read, states flattened.
    private static SemanticNode ToSemanticNode(
        NodeRef reference,
        RawObservedNode raw,
        IReadOnlyList<SemanticNode> children,
        IReadOnlyList<string>? framePath,
        bool located = false
    )
    {
        var attributes = raw.Attributes is null
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : new Dictionary<string, string>(raw.Attributes, StringComparer.Ordinal);
        if (located && raw.WholeHref is not null)
        {
            attributes["href"] = raw.WholeHref;
        }

        if (raw.Placeholder is not null && !attributes.ContainsKey("placeholder"))
        {
            attributes["placeholder"] = raw.Placeholder;
        }

        return new SemanticNode(
            reference,
            raw.Role,
            raw.Name,
            children.Count > 0 ? children : [],
            new SemanticNodeStates(
                Secure: raw.Secure ? true : null,
                Hidden: raw.Hidden ? true : null,
                Checked: raw.CheckedReported ? raw.Checked : null,
                Disabled: raw.Disabled ? true : null,
                Selected: raw.Selected ? true : null,
                Expanded: raw.ExpandedAbsent ? null : raw.Expanded,
                Pressed: raw.Pressed,
                Focused: raw.Focused ? true : null,
                Readonly: raw.Readonly,
                Empty: raw.Secure ? null : raw.Empty
            ),
            raw.Text,
            raw.Secure ? null : raw.Value,
            raw.Secure ? null : raw.Selection,
            raw.TestId,
            raw.InputPurpose,
            raw.Level,
            attributes.Count == 0 ? null : attributes,
            raw.Rect?.Box,
            raw.Origin?.Point,
            null,
            framePath is { Count: > 0 } ? framePath : null
        );
    }
}
