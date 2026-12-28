// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using Point = E2E.MobileExperimental.Core.Point;
using Rect = E2E.MobileExperimental.Core.Rect;
using ViewportSize = E2E.MobileExperimental.Core.ViewportSize;

namespace E2E.MobileExperimental;

/// <summary>Upstream's <c>focusRead</c> of a capture, <c>'transition' | 'settled'</c>.</summary>
internal enum FocusRead
{
    Transition,
    Settled,
}

/// <summary>Upstream's <c>ScreenRead</c>.</summary>
internal sealed record ScreenRead(
    double StartedAt,
    double DurationMs,
    int Action,
    bool Complete,
    string Layout,
    Stage? Stage,
    bool KeyboardVisible,
    double? KeyboardTop
);

/// <summary>Upstream's <c>Screen</c>.</summary>
internal sealed record Screen(ProjectedSnapshot Projection, Screens.Capture Capture, ScreenRead Read, Rect? Keyboard)
    : ProjectedSnapshot(Projection);

/// <summary>Upstream's <c>Stage</c>: what a screen shows its content on.</summary>
internal sealed record Stage(
    string Controllers,
    string Windows,
    bool Presented,
    bool Changing,
    IReadOnlyDictionary<uint, Rect>? Views = null
);

/// <summary>Upstream's <c>StageChange</c>.</summary>
internal enum StageChange
{
    Nothing,
    Screen,
    Unknown,
}

/// <summary>Why a touch cannot reach an aimed point. Upstream's <c>Aim.blocked</c>.</summary>
internal enum Blocked
{
    Covered,
    OffScreen,
    ScrolledAway,
    UnderTheKeyboard,
}

/// <summary>Upstream's <c>Aim</c>.</summary>
internal sealed record Aim(Point Point, NodeTarget Target, Blocked? Blocked);

/// <summary>Upstream's <c>NodeBinding</c>: a node as the screen that resolved it read it.</summary>
internal sealed record NodeBinding
{
    public required string Id { get; init; }

    public required SemanticNode Node { get; init; }

    public required Aim? Aim { get; init; }

    public required Aim? ControlAim { get; init; }

    public required ViewportSize Viewport { get; init; }

    public required bool TakesText { get; init; }

    public required bool HidesText { get; init; }

    public required bool InDialog { get; init; }

    public required int Ordinal { get; init; }

    public required int Lookalikes { get; init; }

    public required ScreenRead Read { get; init; }

    public required LocatorExpression? LocatedBy { get; init; }
}

/// <summary>Upstream's <c>focusAfterTap</c> answer, <c>'here' | 'elsewhere' | 'unreported'</c>.</summary>
internal enum FocusPlace
{
    Here,
    Elsewhere,
    Unreported,
}

/// <summary>Upstream's <c>screen.ts</c>.</summary>
internal static class Screens
{
    private const string ControllerHolder = "UIViewControllerWrapperView";

    private const string AndroidSystemUi = "com.android.systemui";

    private const double KeptShare = 2.0 / 3;

    private const double CoveringWidth = 0.9;

    private const double CoveringHeight = 0.4;

    private static readonly HashSet<string> s_keyboardWindows = ["UITextEffectsWindow", "UIRemoteKeyboardWindow"];

    private static readonly HashSet<string> s_dialogs = ["Sheet", "Dialog"];

    private static readonly ConditionalWeakTable<IReadOnlyList<ProjectedNode>, LookalikeIndex> s_lookalikes = [];

    /// <summary>
    /// Upstream's <c>Capture</c>: a snapshot and when it was taken. Nested here, its module, so it does not hide
    /// <c>Core.IosXctest.Capture</c>.
    /// </summary>
    internal sealed record Capture(
        RawSnapshot Raw,
        double StartedAt,
        double DurationMs,
        int Action,
        FocusRead? FocusRead = null
    );

    public static Screen ReadScreen(Capture capture, Func<string> mintId)
    {
        ArgumentNullException.ThrowIfNull(capture);
        var raw = capture.Raw;
        var viewport = raw.Viewport;
        Rect? shown = raw.Keyboard is KeyboardInfo.Visible visible ? visible.Frame : null;
        var drawn = shown ?? Nodes.KeyboardBand(raw.Nodes, viewport);
        var keyboard = raw.Keyboard is KeyboardInfo.Unknown ? drawn : shown;
        var projection = Nodes.ProjectSnapshot(raw.Nodes, mintId, viewport, keyboard);
        var read = new ScreenRead(
            capture.StartedAt,
            capture.DurationMs,
            capture.Action,
            !raw.Truncated,
            LayoutOf(projection.Index),
            StageOf(raw),
            MobileExperimental.Keyboard.KeyboardShownIn(raw) == true,
            drawn?.Y
        );
        return new Screen(projection, capture, read, keyboard);
    }

    public static StageChange StageChangeBetween(Stage? before, Stage? now, ViewportSize viewport)
    {
        if (before is null || now is null || before.Windows != now.Windows)
        {
            return StageChange.Unknown;
        }

        if (before.Views is not null && now.Views is not null)
        {
            return KeepsViews(before.Views, now.Views, viewport) ? StageChange.Nothing : StageChange.Unknown;
        }

        return now.Presented || now.Controllers != before.Controllers ? StageChange.Screen : StageChange.Nothing;
    }

    public static NodeBinding BindNode(ProjectedNode entry, Screen screen, LocatorExpression? locatedBy = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(screen);
        var node = entry.Node with { Children = null };
        LookalikesIn(screen.Index).Places.TryGetValue(entry, out var place);
        var aim = AimAt(entry, screen);
        var trigger = Nodes.MenuTriggerOf(entry, screen.Index);
        var control = trigger ?? ControlOf(entry, screen.Index);
        return new NodeBinding
        {
            Id = entry.Id,
            Node = node,
            Aim = aim,
            ControlAim = control == entry ? aim : AimAt(control, screen, trigger is null ? null : TargetParent(entry)),
            Viewport = screen.Viewport,
            TakesText = Nodes.MayTakeText(entry.Node),
            HidesText = entry.Raw.Secure,
            InDialog = IsInDialog(entry),
            Ordinal = place?.Ordinal ?? -1,
            Lookalikes = place?.Group.Count ?? 0,
            Read = screen.Read,
            LocatedBy = locatedBy,
        };
    }

    public static bool SameInputPolicy(SemanticNode before, SemanticNode after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        return before.InputPurpose == after.InputPurpose
            && before.States?.Disabled == after.States?.Disabled
            && before.States?.Secure == after.States?.Secure
            && before.States?.Hidden == after.States?.Hidden;
    }

    public static bool WasOn(ProjectedNode entry, ProjectedSnapshot screen)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(screen);
        return LookalikesIn(screen.Index).Groups.ContainsKey(LookalikeKey(entry.Node));
    }

    public static bool StandsAlone(NodeBinding entry, IReadOnlyList<ProjectedNode> before)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return (entry.Node.TestId is not null && Named(entry, before).Count == 1) || Alike(entry, before).Count == 1;
    }

    public static ProjectedNode? FindTapped(
        NodeBinding entry,
        IReadOnlyList<ProjectedNode> index,
        IReadOnlyList<ProjectedNode> before
    )
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Node.TestId is not null && Named(entry, before).Count == 1)
        {
            var now = Named(entry, index);
            return now.Count == 1 ? now[0] : null;
        }

        var here = Alike(entry, index);
        if (Alike(entry, before).Count != 1 || here.Count != 1)
        {
            return null;
        }

        return Support.SameRect(Nodes.RectOf(here[0].Node), Nodes.RectOf(entry.Node)) ? here[0] : null;
    }

    public static ProjectedNode? Refind(NodeBinding entry, IReadOnlyList<ProjectedNode> index)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var candidates = Alike(entry, index);
        if (candidates.Count <= 1 || Nodes.RectOf(entry.Node) is not { } rect)
        {
            return candidates.Count > 0 ? candidates[0] : null;
        }

        var was = Support.CentreOf(rect);
        var best = candidates[0];
        var bestDistance = double.PositiveInfinity;
        var ordered = candidates.Count == entry.Lookalikes;
        for (var position = 0; position < candidates.Count; position++)
        {
            var candidate = candidates[position];
            if (Nodes.RectOf(candidate.Node) is not { } now)
            {
                continue;
            }

            var at = Support.CentreOf(now);
            var distance = double.Hypot(at.X - was.X, at.Y - was.Y);
            if (distance < bestDistance || (distance == bestDistance && ordered && position == entry.Ordinal))
            {
                best = candidate;
                bestDistance = distance;
            }
        }

        return best;
    }

    public static FocusPlace FocusAfterTap(NodeBinding entry, IReadOnlyList<ProjectedNode> index)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var byId = entry.Node.TestId is null ? [] : Named(entry, index);
        var here = Alike(entry, index);
        var field = Refind(entry, index);
        if (byId.Count == 1)
        {
            field = byId[0];
        }
        else if (here.Count == entry.Lookalikes)
        {
            field = entry.Ordinal >= 0 && entry.Ordinal < here.Count ? here[entry.Ordinal] : null;
        }

        var focused = index
            .Where(candidate =>
                candidate.Node.States?.Focused == true
                && MobileExperimental.Keyboard.TypesIntoNode(candidate.Node, Nodes.MayTakeText(candidate.Node))
            )
            .ToList();
        if (field?.Node.States?.Focused == true)
        {
            return FocusPlace.Here;
        }

        if (focused.Count == 0)
        {
            return FocusPlace.Unreported;
        }

        bool IsField(ProjectedNode candidate) =>
            field is null
                ? candidate.Node.Role == entry.Node.Role
                    && Support.SameRect(Nodes.RectOf(candidate.Node), Nodes.RectOf(entry.Node))
                : Nodes.IsWithin(candidate, field) || Nodes.IsWithin(field, candidate);
        return focused.Exists(IsField) ? FocusPlace.Here : FocusPlace.Elsewhere;
    }

    public static IReadOnlyList<ProjectedNode> ScrolledTo(NodeBinding entry, IReadOnlyList<ProjectedNode> index)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var candidates = Alike(entry, index);
        if (candidates.Count == 1)
        {
            return candidates;
        }

        return candidates.Count == entry.Lookalikes ? [.. candidates.Skip(entry.Ordinal).Take(1)] : [];
    }

    public static ProjectedNode? SamePlace(NodeBinding entry, IReadOnlyList<ProjectedNode> index)
    {
        var found = Refind(entry, index);
        return found is not null && Support.SameRect(Nodes.RectOf(found.Node), Nodes.RectOf(entry.Node)) ? found : null;
    }

    public static IReadOnlyList<Rect>? SecureBounds(Screen screen)
    {
        ArgumentNullException.ThrowIfNull(screen);
        if (!screen.Read.Complete)
        {
            return null;
        }

        var bounds = new List<Rect>();
        foreach (var entry in screen.Index.Where(entry => entry.Node.States?.Secure == true))
        {
            if (Nodes.RectOf(entry.Node) is not { } rect)
            {
                return null;
            }

            bounds.Add(rect);
        }

        return bounds;
    }

    public static bool SameSecureBounds(Screen before, Screen after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        var was = SecureBounds(before);
        var now = SecureBounds(after);
        if (was is null || was.Count != now?.Count)
        {
            return false;
        }

        if (before.Viewport != after.Viewport)
        {
            return false;
        }

        return was.Select((rect, index) => Support.SameRect(rect, now[index])).All(same => same);
    }

    private static bool KeepsViews(
        IReadOnlyDictionary<uint, Rect> before,
        IReadOnlyDictionary<uint, Rect> now,
        ViewportSize viewport
    )
    {
        var kept = 0;
        foreach (var (view, rect) in now)
        {
            var known = before.TryGetValue(view, out var was);
            if (known)
            {
                kept++;
            }

            var moved = !known || was.X != rect.X || was.Y != rect.Y;
            if (
                moved
                && rect.Width >= viewport.Width * CoveringWidth
                && rect.Height >= viewport.Height * CoveringHeight
            )
            {
                return false;
            }
        }

        return kept >= before.Count * KeptShare;
    }

    private static Stage? AndroidStage(RawSnapshot raw)
    {
        var views = new Dictionary<uint, Rect>();
        var windows = new List<string>();
        foreach (var node in raw.Nodes.Where(node => !node.OnKeyboard))
        {
            if (node.WindowId is { } window && !windows.Contains(window))
            {
                windows.Add(window);
            }

            if (node.ViewId is { } view && !node.Invisible && node.BundleId != AndroidSystemUi)
            {
                views[view] = node.Rect;
            }
        }

        if (views.Count == 0)
        {
            return null;
        }

        var state = raw.Keyboard switch
        {
            KeyboardInfo.Visible => "visible",
            KeyboardInfo.Absent => "absent",
            _ => "unknown",
        };
        return new Stage("", string.Join(' ', [state, .. windows]), Presented: false, Changing: false, views);
    }

    private static Stage? StageOf(RawSnapshot raw) =>
        raw.Unit == CoordinateUnit.Pt ? IosStage(raw.Nodes) : AndroidStage(raw);

    private static Stage? IosStage(IReadOnlyList<RawNode> nodes)
    {
        var controllers = new List<string>();
        var windows = new List<string>();
        var open = new Stack<OpenNode>();
        var identified = false;
        var presented = false;
        var changing = false;
        foreach (var node in nodes)
        {
            while (open.Count > 0 && open.Peek().Depth >= node.Depth)
            {
                open.Pop();
            }

            var parent = open.Count > 0 ? open.Peek() : null;
            var isFirst = (parent?.Children ?? 0) == 0;
            if (parent is not null)
            {
                parent.Children++;
            }

            var windowId = node.WindowId;
            identified |= windowId is not null;
            presented |= s_dialogs.Contains(node.Role);
            if (windowId is not null && parent?.HoldsControllers == true)
            {
                controllers.Add(windowId);
                changing |= !isFirst;
            }
            else if (node.Role == "Alert")
            {
                presented = true;
            }
            else if (node.Role == "Window" && (node.Subrole is null || !s_keyboardWindows.Contains(node.Subrole)))
            {
                windows.Add(node.Role);
                presented |= windows.Count > 1;
            }
            else if (windowId is not null)
            {
                if (isFirst)
                {
                    windows.Add(windowId);
                }
                else
                {
                    presented = true;
                }
            }

            open.Push(new OpenNode(node.Depth, node.Subrole == ControllerHolder));
        }

        return identified
            ? new Stage(string.Join(' ', controllers), string.Join(' ', windows), presented, changing)
            : null;
    }

    private static string LayoutOf(IReadOnlyList<ProjectedNode> index)
    {
        var rects = new List<string>();
        foreach (var entry in index.Where(entry => !entry.OnKeyboard))
        {
            var node = entry.Node;
            var rect = Nodes.RectOf(node);
            if (node.Role == "text")
            {
                if (node.TestId is null)
                {
                    continue;
                }

                rects.Add(
                    rect is { } at ? $"text {node.TestId} {Rounded(at.X)},{Rounded(at.Y)}" : $"text {node.TestId}"
                );
            }
            else if (rect is { } box)
            {
                rects.Add(
                    $"{node.Role} {node.TestId} {Rounded(box.X)},{Rounded(box.Y)},{Rounded(box.Width)},{Rounded(box.Height)}"
                );
            }
        }

        rects.Sort(StringComparer.Ordinal);
        return Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', rects))));
    }

    // JavaScript's `Math.round`.
    private static string Rounded(double value) =>
        Math.Floor(value + 0.5).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static bool IsInDialog(ProjectedNode entry)
    {
        for (var container = entry.Parent; container is not null; container = container.Parent)
        {
            if (container.Node.Role is "dialog" or "alert")
            {
                return true;
            }
        }

        return false;
    }

    private static NodeTargetParent TargetParent(ProjectedNode entry) =>
        new()
        {
            Role = entry.Raw.Role,
            Identifier = entry.Raw.Identifier,
            Label = entry.Raw.Label,
        };

    private static Aim? AimAt(ProjectedNode entry, Screen screen, NodeTargetParent? parent = null)
    {
        var raw = entry.Raw;
        if (Nodes.RectOf(raw) is not { } rect)
        {
            return null;
        }

        var point = Support.CentreOf(rect);
        var target = new NodeTarget
        {
            Role = raw.Role,
            Identifier = raw.Identifier,
            Label = raw.Label,
            Rect = rect,
            Parent = parent,
        };
        return new Aim(point, target, BlockedAt(point, entry, screen));
    }

    private static Blocked? BlockedAt(Point point, ProjectedNode entry, Screen screen)
    {
        var viewport = screen.Viewport;
        if (!Support.Contains(viewport.Rect(), point))
        {
            return Nodes.IsScrolledAway(point, entry) ? Blocked.ScrolledAway : Blocked.OffScreen;
        }

        var raw = entry.Raw;
        if (raw.Hittable || !raw.Enabled || raw.Invisible)
        {
            return null;
        }

        var index = screen.Index;
        var position = LookalikesIn(index).Places.TryGetValue(entry, out var place) ? place.Position : index.Count;
        for (var at = position + 1; at < index.Count; at++)
        {
            var inside = index[at].Raw;
            if (inside.Depth <= raw.Depth)
            {
                break;
            }

            if (inside.Hittable && Support.Contains(inside.Rect, point))
            {
                return null;
            }
        }

        return !entry.OnKeyboard && screen.Keyboard is { } keyboard && Support.Contains(keyboard, point)
            ? Blocked.UnderTheKeyboard
            : Blocked.Covered;
    }

    private static int DepthBelow(ProjectedNode entry, ProjectedNode ancestor)
    {
        var hops = 0;
        for (var current = entry.Parent; current is not null; current = current.Parent)
        {
            hops++;
            if (current == ancestor)
            {
                return hops;
            }
        }

        return hops;
    }

    private static ProjectedNode ControlOf(ProjectedNode entry, IReadOnlyList<ProjectedNode> index)
    {
        var role = entry.Node.Role;
        if (role is not ("switch" or "checkbox"))
        {
            return entry;
        }

        var control = entry;
        var depth = 0;
        foreach (var candidate in index)
        {
            if (candidate.Node.Role != role || candidate.Node.Rect is null || !Nodes.IsWithin(candidate, entry))
            {
                continue;
            }

            var candidateDepth = DepthBelow(candidate, entry);
            if (candidateDepth > depth)
            {
                control = candidate;
                depth = candidateDepth;
            }
        }

        return control;
    }

    private static (string?, string?, string?, string?) LookalikeKey(SemanticNode node) =>
        (node.Role, node.TestId, node.Name, node.Text);

    private static LookalikeIndex LookalikesIn(IReadOnlyList<ProjectedNode> index) =>
        s_lookalikes.GetValue(index, static nodes =>
        {
            var grouped = new LookalikeIndex([], []);
            for (var position = 0; position < nodes.Count; position++)
            {
                var entry = nodes[position];
                var key = LookalikeKey(entry.Node);
                if (!grouped.Groups.TryGetValue(key, out var group))
                {
                    grouped.Groups[key] = group = [];
                }

                grouped.Places[entry] = new LookalikePlace(position, group.Count, group);
                group.Add(entry);
            }

            return grouped;
        });

    private static IReadOnlyList<ProjectedNode> Alike(NodeBinding entry, IReadOnlyList<ProjectedNode> index) =>
        LookalikesIn(index).Groups.TryGetValue(LookalikeKey(entry.Node), out var group) ? group : [];

    private static List<ProjectedNode> Named(NodeBinding entry, IReadOnlyList<ProjectedNode> index) =>
        [
            .. index.Where(candidate =>
                candidate.Node.Role == entry.Node.Role && candidate.Node.TestId == entry.Node.TestId
            ),
        ];

    private sealed record OpenNode(uint Depth, bool HoldsControllers)
    {
        public int Children { get; set; }
    }

    private sealed record LookalikePlace(int Position, int Ordinal, List<ProjectedNode> Group);

    private sealed record LookalikeIndex(
        Dictionary<(string?, string?, string?, string?), List<ProjectedNode>> Groups,
        Dictionary<ProjectedNode, LookalikePlace> Places
    );
}
