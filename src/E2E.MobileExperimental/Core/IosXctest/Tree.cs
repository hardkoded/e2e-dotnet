// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace E2E.MobileExperimental.Core.IosXctest;

// Turns the runner's snapshot into the engine's. Upstream's `ios_xctest/tree.rs`.
//
// The runner reports what accessibility says and decides nothing. What a tap reaches, what the keyboard covers, and
// what React Native means by a value are worked out here.

/// <summary>What the runner answers to <c>snapshot</c>.</summary>
internal sealed record Capture
{
    public required string App { get; init; }

    /// <summary><c>UIInterfaceOrientation</c>'s raw value, or 0 when the runner cannot read it.</summary>
    public required byte Orientation { get; init; }

    public required double Scale { get; init; }

    /// <summary>The display in points, whichever way the runner itself is turned.</summary>
    public required double[] Screen { get; init; }

    public required bool Truncated { get; init; }

    public bool? KeyboardTruncated { get; init; }

    public required IReadOnlyList<Row> Nodes { get; init; }

    /// <summary>
    /// How many characters the password field that has the focus holds, or else the one at a point: it shows a dot for
    /// each. The count alone leaves here, and never the value.
    /// </summary>
    public int? SecretLength(Point point)
    {
        var fields = Nodes.Where(row => IosTree.FromRaw(row.Kind) == ElementType.SecureTextField).ToList();
        var field = fields.LastOrDefault(row => (row.Flags & 4) != 0)
            ?? fields.LastOrDefault(row => row.Rect.Contains(point));
        if (field is null)
        {
            return null;
        }

        var (value, placeholder) = (field.Texts[2], field.Texts[3]);
        return value is not null && value != placeholder ? value.EnumerateRunes().Count() : 0;
    }

    public RawSnapshot IntoSnapshot(double captureMs)
    {
        var root = Nodes.Count > 0 ? Nodes[0].Rect : default;
        var orientation = Orientation switch
        {
            1 => Core.Orientation.Portrait,
            2 => Core.Orientation.PortraitUpsideDown,
            3 => Core.Orientation.LandscapeLeft,
            4 => Core.Orientation.LandscapeRight,
            _ when root.Width > root.Height => Core.Orientation.LandscapeLeft,
            _ => Core.Orientation.Portrait,
        };
        if (Screen.Length != 2)
        {
            throw new DriverFailureException(
                DriverFailure.Engine("the XCTest runner's answer could not be read: a screen has two sides")
            );
        }

        var (shortSide, longSide) = (Math.Min(Screen[0], Screen[1]), Math.Max(Screen[0], Screen[1]));
        // An iPhone on its side can report a display smaller than the app that fills it. A window on an iPad is never larger.
        var sideways = orientation is Core.Orientation.LandscapeLeft or Core.Orientation.LandscapeRight;
        if (sideways && (root.X, root.Y) == (0.0, 0.0) && root.Width >= longSide && root.Height >= shortSide)
        {
            (shortSide, longSide) = (root.Height, root.Width);
        }

        var viewport = sideways ? new ViewportSize(longSide, shortSide) : new ViewportSize(shortSide, longSide);
        var rows = Nodes.Select(row => row.Copy()).ToList();
        if (App == Tree.Springboard)
        {
            Facing.FaceUser(rows, orientation, new ViewportSize(shortSide, longSide));
        }

        var nodes = rows.Select((row, index) => Tree.Node(index, row)).ToList();
        var ends = IosTree.SubtreeEnds(nodes);
        var keyboard = Tree.MarkKeyboard(nodes, ends, viewport, KeyboardTruncated ?? Truncated);
        Tree.MarkHidden(nodes, ends);
        Tree.MarkHittable(nodes, ends, viewport, keyboard);
        Tree.MarkInvisible(nodes, viewport);
        return new RawSnapshot
        {
            AppName = nodes.Count > 0 ? nodes[0].Label : null,
            AppBundleId = App.Length != 0 ? App : null,
            Nodes = nodes,
            Viewport = viewport,
            Scale = Scale,
            Unit = CoordinateUnit.Pt,
            Orientation = orientation,
            Keyboard = keyboard,
            Truncated = Truncated,
            Warnings = [],
            CaptureMs = captureMs,
        };
    }
}

/// <summary>One element as the runner sends it, in a JSON array.</summary>
[JsonConverter(typeof(RowConverter))]
internal sealed class Row : IFramed
{
    public uint Depth { get; init; }

    public uint Kind { get; init; }

    public uint Flags { get; init; }

    public Rect Rect { get; set; }

    Rect IFramed.Frame
    {
        get => Rect;
        set => Rect = value;
    }

    /// <summary>The identifier, label, value, and placeholder. Trailing empty ones are left out.</summary>
    public string?[] Texts { get; } = new string?[4];

    /// <summary>A row whose frame can be moved without changing the capture.</summary>
    internal Row Copy()
    {
        var copy = new Row
        {
            Depth = Depth,
            Kind = Kind,
            Flags = Flags,
            Rect = Rect,
        };
        Texts.CopyTo(copy.Texts, 0);
        return copy;
    }
}

/// <summary>.NET-only: serde's <c>Deserialize</c> of <c>Row</c>.</summary>
internal sealed class RowConverter : JsonConverter<Row>
{
    public override Row Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        var cells = document.RootElement;
        if (cells.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("expected a node's row");
        }

        var count = cells.GetArrayLength();
        if (count < 7)
        {
            throw new JsonException("a node's row is short");
        }

        uint Number(int at) =>
            cells[at].ValueKind == JsonValueKind.Number && cells[at].TryGetUInt32(out var value)
                ? value
                : throw new JsonException("a node's row holds no number");

        // The runner has no number for a frame that is not finite. An empty one keeps the node, and lets no tap at it.
        double? Side(int at) =>
            cells[at].ValueKind switch
            {
                JsonValueKind.Null => null,
                JsonValueKind.Number => cells[at].GetDouble(),
                _ => throw new JsonException("a node's row holds no frame"),
            };

        var (x, y, width, height) = (Side(3), Side(4), Side(5), Side(6));
        var row = new Row
        {
            Depth = Number(0),
            Kind = Number(1),
            Flags = Number(2),
            Rect =
                x is { } left && y is { } top && width is { } wide && height is { } tall
                    ? new Rect(left, top, wide, tall)
                    : default,
        };
        for (var text = 0; text < row.Texts.Length && 7 + text < count; text++)
        {
            var cell = cells[7 + text];
            if (cell.ValueKind != JsonValueKind.String)
            {
                throw new JsonException("a node's row holds no text");
            }

            row.Texts[text] = cell.GetString() is { Length: > 0 } read ? read : null;
        }

        return row;
    }

    public override void Write(Utf8JsonWriter writer, Row value, JsonSerializerOptions options) =>
        throw new NotSupportedException("a row is only read");
}

internal static class Tree
{
    public const string Springboard = "com.apple.springboard";

    /// <summary>What Rust parses as a number: no group separators, and no space before it.</summary>
    private const NumberStyles Percent =
        NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;

    public static bool TakesText(string role) =>
        role is "TextField" or "SecureTextField" or "SearchField" or "TextView";

    /// <summary>Whether a web view shows a page, and not its scroll bars alone.</summary>
    public static bool HasWebContent(IReadOnlyList<RawNode> nodes)
    {
        var ends = IosTree.SubtreeEnds(nodes);
        bool Page(int at) =>
            nodes.Take(ends[at]).Skip(at + 1).Any(node => node.Label is not null && ScrollBarOf(node) is null);
        return Enumerable.Range(0, nodes.Count).Any(at => nodes[at].Role == "WebView" && Page(at));
    }

    /// <summary>Whether an element at a place belongs to an alert or a sheet.</summary>
    public static bool IsPresented(IReadOnlyList<RawNode> nodes, Rect rect)
    {
        var ends = IosTree.SubtreeEnds(nodes);
        bool Presented(int at) => nodes[at].Role is "Alert" or "Sheet" && !nodes[at].Rect.IsEmpty;
        return Enumerable
            .Range(0, nodes.Count)
            .Where(Presented)
            .Any(at => nodes.Take(ends[at]).Skip(at).Any(node => node.Rect == rect));
    }

    /// <summary>The first alert on the screen.</summary>
    public static int? Alert(IReadOnlyList<RawNode> nodes)
    {
        for (var at = 0; at < nodes.Count; at++)
        {
            if (nodes[at].Role == "Alert" && !nodes[at].Rect.IsEmpty)
            {
                return at;
            }
        }

        return null;
    }

    /// <summary>Puts a system alert, which SpringBoard draws, over the app it covers. Without an app, the alert is the whole tree.</summary>
    public static RawSnapshot Over(RawSnapshot? app, RawSnapshot system, int alert)
    {
        var end = IosTree.SubtreeEnds(system.Nodes)[alert];
        var shift = system.Nodes[alert].Depth > 0 ? system.Nodes[alert].Depth - 1 : 0;
        var shown = system
            .Nodes.Take(end)
            .Skip(alert)
            .Select(node => node with { Depth = node.Depth - Math.Min(shift, node.Depth), BundleId = Springboard })
            .ToList();
        var under = app ?? system with { Nodes = [.. system.Nodes.Take(Math.Min(alert, 1))] };
        var nodes = under.Nodes.Select(node => node with { Hittable = false }).Concat(shown).ToList();
        Number(nodes);
        return under with { Nodes = nodes, Truncated = under.Truncated || system.Truncated };
    }

    /// <summary>Leaves out what only holds text or layout. The nodes that stay close up, so each is under the nearest one that also stayed.</summary>
    public static List<RawNode> KeepInteractive(IReadOnlyList<RawNode> nodes)
    {
        var kept = new List<RawNode>();
        // The depths, before and after, of the kept nodes around the current one.
        var around = new Stack<(uint Before, uint After)>();
        for (var at = 0; at < nodes.Count; at++)
        {
            var leaf = at + 1 >= nodes.Count || nodes[at + 1].Depth <= nodes[at].Depth;
            if (at > 0 && !IsInteractive(nodes[at], leaf))
            {
                continue;
            }

            var node = nodes[at];
            while (around.TryPeek(out var outer) && outer.Before >= node.Depth)
            {
                around.Pop();
            }

            var depth = around.TryPeek(out var last) ? last.After + 1 : 0;
            around.Push((node.Depth, depth));
            kept.Add(node with { Depth = depth });
        }

        Number(kept);
        return kept;
    }

    internal static RawNode Node(int index, Row row)
    {
        var role = IosTree.FromRaw(row.Kind).ToString();
        var (identifier, label, value, placeholder) = (row.Texts[0], row.Texts[1], row.Texts[2], row.Texts[3]);
        var secure = role == "SecureTextField";
        Checked? isChecked = null;
        var hintShowing = false;
        string? roleDescription = null;
        if (role is "Switch" or "Toggle" or "CheckBox" or "RadioButton")
        {
            isChecked = value is null ? null : IosTree.Toggled(value);
        }
        else if (TakesText(role))
        {
            hintShowing = placeholder is not null && (value == placeholder || value is null);
        }
        else if (role is "Other" or "Button" && value is not null)
        {
            (roleDescription, isChecked) = IosTree.Spoken(value);
        }

        return RawNode.New((uint)index, row.Depth, role) with
        {
            Rect = row.Rect,
            Enabled = (row.Flags & 1) == 0,
            Selected = (row.Flags & 2) != 0,
            Focused = (row.Flags & 4) != 0,
            Heading = (row.Flags & 8) != 0,
            Scrollable = Scrolls(role),
            Secure = secure,
            Checked = isChecked,
            HintShowing = hintShowing,
            RoleDescription = roleDescription,
            Identifier = identifier,
            Label = label,
            Placeholder = placeholder,
            Value = secure ? null : value,
        };
    }

    /// <summary>Finds the keyboard, its suggestion bar included, and marks its nodes.</summary>
    internal static KeyboardInfo MarkKeyboard(
        List<RawNode> nodes,
        int[] ends,
        ViewportSize viewport,
        bool keyboardTruncated
    )
    {
        var screen = viewport.Rect();
        Rect? frame = null;
        var keys = false;
        var at = 0;
        while (at < nodes.Count)
        {
            var keyboard = nodes[at].Role == "Keyboard";
            if (!keyboard && nodes[at].Identifier != "SystemInputAssistantView")
            {
                at++;
                continue;
            }

            var end = ends[at];
            var shown = nodes[at].Rect.Clip(screen);
            if (!shown.IsEmpty)
            {
                keys |= keyboard;
                frame = frame is { } known ? known.Union(shown) : shown;
            }

            for (var key = at; key < end; key++)
            {
                nodes[key] = nodes[key] with { OnKeyboard = true };
            }

            if (keyboard && !shown.IsEmpty && frame is { } current)
            {
                // The keys that switch the keyboard and dictate are under it, and beside it in its window.
                var (first, last) = (at, at);
                for (var window = at - 1; window >= 0; window--)
                {
                    if (nodes[window].Role == "Window" && ends[window] > at)
                    {
                        (first, last) = (window + 1, ends[window]);
                        break;
                    }
                }

                for (var index = first; index < last; index++)
                {
                    var node = nodes[index];
                    var withinKeyboardWidth =
                        node.Rect.X < shown.X + shown.Width && node.Rect.X + node.Rect.Width > shown.X;
                    if (
                        node.Role is "Button" or "Key"
                        && node.Rect.Height < screen.Height * 0.4
                        && node.Rect.Center().Y >= shown.Y + shown.Height
                        && node.Rect.Overlaps(screen)
                        && withinKeyboardWidth
                    )
                    {
                        nodes[index] = node with { OnKeyboard = true };
                        if (shown.Width >= screen.Width * 0.95)
                        {
                            current = current.Union(node.Rect.Clip(screen));
                        }
                    }
                }

                frame = current;
            }

            at = end;
        }

        return frame switch
        {
            // With a hardware keyboard attached, the suggestion bar alone is no keyboard.
            { } visible when keys => new KeyboardInfo.Visible(visible),
            _ when keyboardTruncated => new KeyboardInfo.Unknown(),
            _ => new KeyboardInfo.Absent(),
        };
    }

    /// <summary>Says which vertical scrollers have content above or below, from where their children are and from the scroll bar.</summary>
    internal static void MarkHidden(List<RawNode> nodes, int[] ends)
    {
        for (var at = 0; at < nodes.Count; at++)
        {
            if (!nodes[at].Scrollable || nodes[at].Rect.IsEmpty)
            {
                continue;
            }

            var frame = nodes[at].Rect;
            var (top, bottom) = (frame.Y, frame.Y + frame.Height);
            var (above, below) = (false, false);
            for (var index = at + 1; index < ends[at]; index++)
            {
                var child = nodes[index];
                var rect = child.Rect;
                if (rect.IsEmpty || child.OnKeyboard)
                {
                    continue;
                }

                if (ScrollBarOf(child) is { } bar)
                {
                    if (bar.Vertical && bar.Pages > 1)
                    {
                        above |= bar.Position > 0.0;
                        below |= bar.Position < 100.0;
                    }
                }
                else if (rect.X < frame.X + frame.Width && rect.X + rect.Width > frame.X)
                {
                    above |= rect.Y + rect.Height <= top;
                    below |= rect.Y >= bottom;
                }
            }

            nodes[at] = nodes[at] with { HiddenAbove = above, HiddenBelow = below };
        }
    }

    /// <summary>Marks what a tap at its own center reaches.</summary>
    internal static void MarkHittable(List<RawNode> nodes, int[] ends, ViewportSize viewport, KeyboardInfo keyboard)
    {
        var alert = Alert(nodes);
        var bars = Enumerable
            .Range(0, nodes.Count)
            .Select(at => Bar.At(nodes, ends, at, viewport))
            .OfType<Bar>()
            .ToList();
        // The scrollers around the current node, with their depth.
        var around = new List<(uint Depth, Rect Frame)>();
        for (var at = 0; at < nodes.Count; at++)
        {
            var node = nodes[at];
            while (around.Count > 0 && around[^1].Depth >= node.Depth)
            {
                around.RemoveAt(around.Count - 1);
            }

            var center = node.Rect.Center();
            var underKeyboard =
                keyboard is KeyboardInfo.Visible(var frame) && !node.OnKeyboard && frame.Contains(center);
            var behindAlert = alert is { } up && (at < up || at >= ends[up]);
            var underBar = around.Count > 0 && bars.Any(bar => bar.Covers(at, center));
            var shown =
                !node.Rect.IsEmpty
                && viewport.Contains(center)
                && around.TrueForAll(outer => outer.Frame.Contains(center));
            nodes[at] = node with { Hittable = node.Enabled && shown && !underKeyboard && !behindAlert && !underBar };
            if (node.Scrollable && !node.Rect.IsEmpty)
            {
                around.Add((node.Depth, node.Rect));
            }
        }
    }

    /// <summary>Marks what is wholly scrolled away or off the screen, since iOS does not say so. What still shows a child is not.</summary>
    internal static void MarkInvisible(List<RawNode> nodes, ViewportSize viewport)
    {
        var screen = viewport.Rect();
        // The scrollers around the current node, with their depth and the part of them that shows.
        var around = new Stack<(uint Depth, Rect Part)>();
        var parents = new Stack<int>();
        for (var at = 0; at < nodes.Count; at++)
        {
            var depth = nodes[at].Depth;
            while (around.TryPeek(out var outer) && outer.Depth >= depth)
            {
                around.Pop();
            }

            while (parents.TryPeek(out var parent) && nodes[parent].Depth >= depth)
            {
                parents.Pop();
            }

            var part = nodes[at].Rect.Clip(around.TryPeek(out var inside) ? inside.Part : screen);
            var empty = nodes[at].Rect.IsEmpty;
            nodes[at] = nodes[at] with { Invisible = !empty && part.IsEmpty };
            if (!empty && !part.IsEmpty)
            {
                foreach (var parent in parents)
                {
                    nodes[parent] = nodes[parent] with { Invisible = false };
                }
            }

            if (nodes[at].Scrollable && !empty)
            {
                around.Push((depth, part));
            }

            parents.Push(at);
        }
    }

    private static bool Scrolls(string role) => role is "ScrollView" or "Table" or "CollectionView" or "WebView";

    /// <summary>
    /// Reads a scroll bar. It names itself in the user's language (<c>Vertical scroll bar, 2 pages</c>), so its shape, its
    /// number of pages, and its value say what it is.
    /// </summary>
    private static (bool Vertical, double Position, uint Pages)? ScrollBarOf(RawNode node)
    {
        var (width, height) = (node.Rect.Width, node.Rect.Height);
        if (node.Role is not ("Other" or "ScrollBar") || Math.Min(width, height) > 40.0)
        {
            return null;
        }

        if (
            node.Value is not { } value
            || !value.EndsWith('%')
            || !double.TryParse(value[..^1].TrimEnd(), Percent, CultureInfo.InvariantCulture, out var position)
            || node.Label is not { } label
        )
        {
            return null;
        }

        var digits = string.Concat(label.SkipWhile(letter => !char.IsAsciiDigit(letter)).TakeWhile(char.IsAsciiDigit));
        return uint.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var pages)
            ? (height > width, position, pages)
            : null;
    }

    private static bool IsInteractive(RawNode node, bool leaf) =>
        node.Role switch
        {
            "StaticText"
            or "Image"
            or "Window"
            or "Group"
            or "NavigationBar"
            or "TabBar"
            or "Toolbar"
            or "StatusBar"
            or "ScrollBar"
            or "ActivityIndicator"
            or "ProgressIndicator"
            or "PageIndicator"
            or "LayoutArea"
            or "LayoutItem"
            or "Any"
            or "Table"
            or "CollectionView"
            or "ScrollView" => node.Scrollable && (node.HiddenAbove || node.HiddenBelow),
            // An app's own control: accessibility hides what is inside it, and keeps its label.
            "Other" => node.RoleDescription is not null
                || node.Checked is not null
                || (leaf && node.Label is not null && ScrollBarOf(node) is null),
            _ => true,
        };

    private static void Number(List<RawNode> nodes)
    {
        for (var index = 0; index < nodes.Count; index++)
        {
            nodes[index] = nodes[index] with { Index = (uint)index };
        }
    }

    /// <summary>A bar along an edge of the screen, which the content of a scroller slides under.</summary>
    /// <param name="Start">The bar and what is in it start here.</param>
    /// <param name="End">The bar and what is in it end before this.</param>
    /// <param name="OverStart">
    /// The content the bar belongs to starts here: the largest container around it inside its window. A sheet over that
    /// content has a branch of its own, which the bar does not cover.
    /// </param>
    /// <param name="OverEnd">That content ends before this.</param>
    /// <param name="Rect">Where the bar is.</param>
    private sealed record Bar(int Start, int End, int OverStart, int OverEnd, Rect Rect)
    {
        public static Bar? At(List<RawNode> nodes, int[] ends, int at, ViewportSize viewport)
        {
            var bar = nodes[at];
            // A toolbar can span the screen and hold nothing but its buttons.
            if (bar.Role is not ("NavigationBar" or "TabBar" or "Toolbar") || bar.Rect.Height >= viewport.Height / 4.0)
            {
                return null;
            }

            var depth = bar.Depth;
            int? owner = null;
            for (var position = at - 1; position >= 0; position--)
            {
                var node = nodes[position];
                if (node.Depth >= depth)
                {
                    continue;
                }

                if (node.Role is "Window" or "Application")
                {
                    break;
                }

                depth = node.Depth;
                owner = position;
            }

            return owner is { } found ? new Bar(at, ends[at], found, ends[found], bar.Rect) : null;
        }

        public bool Covers(int at, Point center) =>
            at >= OverStart && at < OverEnd && !(at >= Start && at < End) && Rect.Contains(center);
    }
}
