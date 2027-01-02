// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;

namespace E2E.MobileExperimental.Core.Android;

// What the server's tree means to the engine: units, roles, what is in front, and which app it belongs to. Upstream's
// `android/tree.rs`. Its free functions are static members of the `Tree` record, which Protocol.cs declares.

/// <summary>Turns the pixels of a screen into the session's unit and back.</summary>
internal readonly record struct Geometry
{
    /// <summary>Pixels per dp on a screen of the baseline density.</summary>
    private const double BaselineDpi = 160.0;

    /// <summary>The order <c>Surface.ROTATION_*</c> turns a phone through. A tablet starts at landscape.</summary>
    private static readonly Orientation[] Turns =
    [
        Core.Orientation.Portrait,
        Core.Orientation.LandscapeLeft,
        Core.Orientation.PortraitUpsideDown,
        Core.Orientation.LandscapeRight,
    ];

    private readonly Display _display;
    private readonly AndroidCoordinates _unit;

    public Geometry(Display display, AndroidCoordinates unit)
    {
        _display = display;
        _unit = unit;
    }

    /// <summary>Pixels per unit.</summary>
    public double Scale() => _unit == AndroidCoordinates.Dp ? _display.DensityDpi / BaselineDpi : 1.0;

    public CoordinateUnit Unit() => _unit == AndroidCoordinates.Dp ? CoordinateUnit.Dp : CoordinateUnit.Px;

    public ViewportSize Viewport() => new(_display.Width / Scale(), _display.Height / Scale());

    /// <summary>Android clips the box of a view to its parents, and one that is scrolled out of them ends before it starts.</summary>
    internal Rect Rect(Bounds bounds)
    {
        var scale = Scale();
        double Units(int pixels) => pixels / scale;
        double Size(int start, int end) => Units(Math.Max(unchecked(end - start), 0));
        return new Rect(
            Units(bounds.Left),
            Units(bounds.Top),
            Size(bounds.Left, bounds.Right),
            Size(bounds.Top, bounds.Bottom)
        );
    }

    public Point Pixels(Point point) => new(point.X * Scale(), point.Y * Scale());

    private int Natural()
    {
        var turned = _display.Rotation % 2 != 0;
        return (_display.Width > _display.Height) != turned ? 1 : 0;
    }

    public Orientation Orientation() => Turns[(Natural() + (((_display.Rotation % 4) + 4) % 4)) % 4];

    public int RotationFor(Orientation orientation)
    {
        var wanted = Math.Max(Array.IndexOf(Turns, orientation), 0);
        return (wanted + 4 - Natural()) % 4;
    }
}

/// <summary>Where the content of the screen is missing.</summary>
internal abstract record Gap
{
    internal sealed record Window(int Id) : Gap;

    internal sealed record Children(int Id, uint View) : Gap;
}

internal sealed partial record Tree
{
    /// <summary><c>AccessibilityWindowInfo.TYPE_*</c>.</summary>
    internal const byte Application = 1;
    internal const byte InputMethod = 2;

    /// <summary>The class of a view that is nothing in particular.</summary>
    private const string PlainView = "android.view.View";

    /// <summary>The packages whose windows ask something on top of an app, and are not the app.</summary>
    public static readonly IReadOnlyList<string> Prompts =
    [
        "android",
        "com.android.permissioncontroller",
        "com.google.android.permissioncontroller",
        "com.android.packageinstaller",
        "com.google.android.packageinstaller",
        "com.android.systemui",
    ];

    /// <summary>The classes Jetpack Compose names a role with.</summary>
    private static readonly string[] ComposeRoles =
    [
        "android.widget.Button",
        "android.widget.CheckBox",
        "android.widget.RadioButton",
        "android.widget.Spinner",
        "android.widget.NumberPicker",
    ];

    /// <summary>The app the snapshot is about: the one in the active window, or the one under a prompt that took it over.</summary>
    private static string? AppOf(IReadOnlyList<Window> windows)
    {
        static bool IsApp(Window window) => window.Kind == Application && window.Nodes.Count > 0;
        static bool IsPrompt(Window window) => PackageOf(window) is { } package && Prompts.Contains(package);
        // Of several windows on the highest layer, the last one counts.
        static Window? Front(IEnumerable<Window> found) => found.Reverse().MaxBy(window => window.Layer);

        var active = windows.FirstOrDefault(window => window.Active && window.Nodes.Count > 0);
        var app = (active is not null && IsApp(active) && !IsPrompt(active) ? active : null)
            ?? Front(windows.Where(window => IsApp(window) && !IsPrompt(window)))
            ?? active
            ?? Front(windows.Where(IsApp));
        return app is null ? null : PackageOf(app);
    }

    private static string? PackageOf(Window window) => window.Nodes.Count > 0 ? window.Nodes[0].Package : null;

    /// <summary>
    /// Gives each control of Jetpack Compose its role. Compose leaves the control an <c>android.view.View</c>, and names the
    /// role on a child it makes up, which has nothing else to it.
    /// </summary>
    public static Tree FoldRoles(Tree tree)
    {
        var windows = tree.Windows.Select(window =>
        {
            var nodes = window.Nodes.ToList();
            var parents = Parents(nodes);
            var named = new List<(int At, int Parent)>();
            for (var at = 0; at < nodes.Count; at++)
            {
                if (parents[at] is { } parent && NamesRole(nodes, at, parent))
                {
                    named.Add((at, parent));
                }
            }

            var counts = named.CountBy(pair => pair.Parent).ToDictionary();
            named.RemoveAll(pair => counts[pair.Parent] != 1);
            foreach (var (at, parent) in named)
            {
                nodes[parent] = nodes[parent] with
                {
                    Class = nodes[at].Class,
                    RoleDescription = nodes[at].RoleDescription,
                };
            }

            var removed = named.Select(pair => pair.At).ToHashSet();
            return window with { Nodes = nodes.Where((_, at) => !removed.Contains(at)).ToList() };
        });
        return tree with { Windows = windows.ToList() };
    }

    /// <summary>
    /// Marks what a disabled control holds as disabled with it. Android disables one view at a time: the row of a menu is
    /// disabled and its title is not, though both are grey and a tap on either does nothing. What takes a touch of its own,
    /// can be checked, or scrolls says so for itself, since a disabled group still passes touches on to what is in it.
    /// </summary>
    public static Tree DisableContents(Tree tree)
    {
        var windows = tree.Windows.Select(window =>
        {
            var nodes = window.Nodes.ToList();
            var parents = Parents(nodes);
            var disabled = new bool[nodes.Count];
            for (var at = 0; at < nodes.Count; at++)
            {
                var node = nodes[at];
                var acts = TakesTouches(node) || node.Has(Bits.Checkable | Bits.Scrollable);
                if (!acts && parents[at] is { } parent && disabled[parent])
                {
                    nodes[at] = node with { Bits = node.Bits & ~Bits.Enabled };
                }

                disabled[at] = !nodes[at].Has(Bits.Enabled);
            }

            return window with
            {
                Nodes = nodes,
            };
        });
        return tree with { Windows = windows.ToList() };
    }

    /// <summary>
    /// Whether a node is there only to name the role of its parent, by a class or, as for a switch and a tab, in words. A
    /// scroll container or a neighbour cuts the box of the control and not the one of the child.
    /// A tab that is selected takes no click.
    /// </summary>
    private static bool NamesRole(IReadOnlyList<Node> nodes, int at, int parent)
    {
        var (node, control) = (nodes[at], nodes[parent]);
        var (inner, outer) = (node.Bounds, control.Bounds);
        const uint Acts = Bits.Clickable | Bits.Checkable;
        var name = node.Class;
        return control.Class == PlainView
            && control.RoleDescription is null
            && control.Has(Acts | Bits.Selected)
            && (
                (name is not null && ComposeRoles.Contains(name))
                || (name == PlainView && node.RoleDescription is not null)
            )
            && (at + 1 >= nodes.Count || nodes[at + 1].Depth <= node.Depth)
            && node.Has(Bits.Visible)
            && !node.Has(Acts | Bits.Editable | Bits.Partial)
            && string.IsNullOrEmpty(node.Text)
            && string.IsNullOrEmpty(node.Description)
            && string.IsNullOrEmpty(node.ResourceId)
            && node.Range is null
            && Math.Max(inner.Left, outer.Left) < Math.Min(inner.Right, outer.Right)
            && Math.Max(inner.Top, outer.Top) < Math.Min(inner.Bottom, outer.Bottom);
    }

    /// <summary>The nodes of every window, the app's first and the ones in front of it after it, and which of them a tap reaches.</summary>
    public static List<RawNode> Nodes(Tree tree, Geometry geometry)
    {
        var app = AppOf(tree.Windows);
        var nodes = new List<RawNode>(tree.Windows.Sum(window => window.Nodes.Count));
        foreach (var window in BackToFront(tree))
        {
            foreach (var node in window.Nodes)
            {
                nodes.Add(Raw(node, window, app, (uint)nodes.Count, geometry));
            }
        }

        var hittable = Hittable(tree);
        for (var at = 0; at < nodes.Count; at++)
        {
            nodes[at] = nodes[at] with { Hittable = hittable[at] };
        }

        return nodes;
    }

    private static List<Window> BackToFront(Tree tree) => tree.Windows.OrderBy(window => window.Layer).ToList();

    /// <summary>Whether a class is one of a text field, which Android calls editable only while it takes text.</summary>
    public static bool IsField(string name) =>
        name.EndsWith("EditText", StringComparison.Ordinal)
        || name.EndsWith("AutoCompleteTextView", StringComparison.Ordinal);

    /// <summary>
    /// What a node says of itself beside its text: its description, and its state. The state of a control with a range is the
    /// words its app has for where it stands, or else the number.
    /// <para>
    /// Android has a state description for those words. React Native does not use it: it writes
    /// <c>accessibilityValue.text</c> at the end of the description, after the label and a comma, and the label is nowhere
    /// else. So a description that ends in a part naming where the control stands is taken apart there. A label with a comma
    /// of its own stays whole, since nothing tells its last part from a value in words.
    /// </para>
    /// </summary>
    private static (string? Description, string? State) Spoken(Node node)
    {
        var (description, state) = (node.Description, node.State);
        if (node.Range is not { } range)
        {
            return (description, state);
        }

        if (state is not null)
        {
            return (description, range.IsRestatedBy(state) ? range.Position() : state);
        }

        var comma = description?.LastIndexOf(", ", StringComparison.Ordinal) ?? -1;
        return comma >= 0 && range.IsNamedIn(description![(comma + 2)..])
            ? (description[..comma], description[(comma + 2)..])
            : (description, range.Position());
    }

    private static RawNode Raw(Node node, Window window, string? app, uint index, Geometry geometry)
    {
        var secure = node.Has(Bits.Password);
        var editable = node.Has(Bits.Editable);
        var hintShowing = node.Has(Bits.HintShowing);
        var (description, state) = Spoken(node);
        var label = node.Text ?? description;
        string? value;
        if (secure)
        {
            value = null;
        }
        else if (editable || (node.Class is { } name && IsField(name)))
        {
            value = hintShowing ? null : node.Text;
        }
        else
        {
            value = state;
        }

        var isChecked =
            node.Has(Bits.Mixed) ? Checked.Mixed
            : node.Has(Bits.Checked) ? Checked.True
            : Checked.False;
        return RawNode.New(index, node.Depth, node.Class ?? PlainView) with
        {
            RoleDescription = node.RoleDescription,
            ContentDescription = description != label ? description : null,
            Label = label,
            Value = value,
            Identifier = node.ResourceId,
            Placeholder = node.Hint,
            Rect = geometry.Rect(node.Bounds),
            Enabled = node.Has(Bits.Enabled),
            Selected = node.Has(Bits.Selected),
            Checked = node.Has(Bits.Checkable) ? isChecked : null,
            Expanded =
                node.Has(Bits.Expanded) ? true
                : node.Has(Bits.Collapsed) ? false
                : null,
            Focused = node.Has(Bits.Focused),
            Secure = secure,
            Editable = editable,
            HintShowing = hintShowing,
            Heading = node.Has(Bits.Heading),
            Scrollable = node.Has(Bits.Scrollable),
            HiddenAbove = node.Has(Bits.MoreAbove),
            HiddenBelow = node.Has(Bits.MoreBelow),
            Touchable = TakesTouches(node),
            Invisible = !node.Has(Bits.Visible),
            Actions = node.Actions,
            ViewId = node.View,
            WindowId = window.Id.ToString(CultureInfo.InvariantCulture),
            WindowTitle = window.Title,
            BundleId = node.Package != app ? node.Package : null,
            OnKeyboard = window.Kind == InputMethod,
        };
    }

    /// <summary>Whether a window holds an app or what took its place, and is no bar around one.</summary>
    private static bool HoldsContent(Window window) =>
        window.Kind == Application || (window.Active && window.Kind != InputMethod);

    /// <summary>
    /// What to say of a tree that tells nothing of what is on the screen: no window answered, or only the bars around one that
    /// did not.
    /// </summary>
    public static string? Unanswered(Tree tree)
    {
        static bool Answered(Window window) => window.Nodes.Count > 0;
        var silent = !tree.Windows.Any(window => window.Kind != InputMethod && Answered(window));
        var missingActive = tree.Windows.Any(window => window.Active && HoldsContent(window) && !Answered(window));
        var content = tree.Windows.Where(HoldsContent).ToList();
        var noneTold = content.Count > 0 && !content.Any(Answered);
        return silent || missingActive || noneTold
            ? "no window of the device answered, so the screen is off or its app is busy"
            : null;
    }

    /// <summary>
    /// Where the content of the screen is missing: the windows that did not answer, and the views that gave fewer children than
    /// they count. Keys and status icons that come and go say nothing about it.
    /// </summary>
    public static List<Gap> Gaps(Tree tree)
    {
        static IEnumerable<Gap> OfWindow(Window window)
        {
            if (window.Nodes.Count == 0)
            {
                yield return new Gap.Window(window.Id);
            }

            foreach (var node in window.Nodes.Where(node => node.Has(Bits.Partial)))
            {
                yield return new Gap.Children(window.Id, node.View);
            }
        }

        return tree.Windows.Where(HoldsContent).SelectMany(OfWindow).ToList();
    }

    public static RawSnapshot Snapshot(
        Tree tree,
        Geometry geometry,
        SnapshotParams @params,
        IReadOnlyDictionary<string, string?> appNames,
        double captureMs
    )
    {
        var app = AppOf(tree.Windows);
        var nodes = Nodes(tree, geometry);
        var isWhole = tree.Windows.Any(HoldsContent) && Gaps(tree).Count == 0;
        var warnings = new List<string>();
        if (Unanswered(tree) is { } unanswered)
        {
            warnings.Add(unanswered);
        }

        if (tree.ContentHidden)
        {
            warnings.Add("a window on the screen forbids captures (FLAG_SECURE), so a screenshot shows it black");
        }

        if (@params.InteractiveOnly)
        {
            nodes = Interactive(nodes, tree);
        }

        return new RawSnapshot
        {
            Nodes = nodes,
            Viewport = geometry.Viewport(),
            Scale = geometry.Scale(),
            Unit = geometry.Unit(),
            Orientation = geometry.Orientation(),
            AppName = app is not null && appNames.TryGetValue(app, out var appName) ? appName : null,
            AppBundleId = app,
            Keyboard = Keyboard(tree, geometry),
            Truncated = !isWhole,
            Warnings = warnings,
            CaptureMs = captureMs,
        };
    }

    /// <summary>
    /// The software keyboard, by the part of its window that is on the screen. It is off it while the keyboard slides in or out.
    /// </summary>
    private static KeyboardInfo Keyboard(Tree tree, Geometry geometry)
    {
        if (tree.Windows.Count == 0)
        {
            return new KeyboardInfo.Unknown();
        }

        var (width, height) = (tree.Display.Width, tree.Display.Height);
        foreach (var window in tree.Windows.Where(window => window.Kind == InputMethod))
        {
            var (left, top, right, bottom) = (
                window.Touchable.Left,
                window.Touchable.Top,
                window.Touchable.Right,
                window.Touchable.Bottom
            );
            var shown = new Bounds(
                Math.Max(left, 0),
                Math.Max(top, 0),
                Math.Min(right, width),
                Math.Min(bottom, height)
            );
            if (shown.Left < shown.Right && shown.Top < shown.Bottom)
            {
                return new KeyboardInfo.Visible(geometry.Rect(shown));
            }
        }

        return new KeyboardInfo.Absent();
    }

    /// <summary>Whether a tap at each node's center reaches it, in the order of <see cref="Nodes(Tree, Geometry)"/>.</summary>
    private static List<bool> Hittable(Tree tree)
    {
        var screen = new Bounds(0, 0, tree.Display.Width, tree.Display.Height);
        var answers = new List<bool>();
        foreach (var window in BackToFront(tree))
        {
            var front = Front.Of(tree, window, _ => true);
            for (var at = 0; at < window.Nodes.Count; at++)
            {
                var node = window.Nodes[at];
                var center = Center(node.Bounds);
                var isShown =
                    node.Has(Bits.Visible)
                    && node.Has(Bits.Enabled)
                    && Contains(node.Bounds, center)
                    && Contains(screen, center);
                answers.Add(isShown && !front.Covers(at));
            }
        }

        return answers;
    }

    /// <summary>Whether the app has something over the center of a view, also where the keyboard is over both.</summary>
    public static bool IsCoveredByApp(Tree tree, uint view)
    {
        foreach (var window in tree.Windows)
        {
            for (var at = 0; at < window.Nodes.Count; at++)
            {
                if (window.Nodes[at].View == view)
                {
                    return Front.Of(tree, window, HoldsContent).Covers(at);
                }
            }
        }

        return false;
    }

    private static bool Contains(Bounds bounds, (int X, int Y) point) =>
        point.X >= bounds.Left && point.X < bounds.Right && point.Y >= bounds.Top && point.Y < bounds.Bottom;

    private static (int X, int Y) Center(Bounds bounds) =>
        unchecked((bounds.Left + ((bounds.Right - bounds.Left) / 2), bounds.Top + ((bounds.Bottom - bounds.Top) / 2)));

    /// <summary>What takes the touches meant for the views of a window: other windows, and views of its own.</summary>
    private sealed class Front
    {
        private readonly IReadOnlyList<Node> _nodes;
        private readonly int?[] _parents;
        private readonly List<int> _touched;
        private readonly List<Window> _above;

        private Front(IReadOnlyList<Node> nodes, int?[] parents, List<int> touched, List<Window> above)
        {
            _nodes = nodes;
            _parents = parents;
            _touched = touched;
            _above = above;
        }

        public static Front Of(Tree tree, Window window, Func<Window, bool> counts)
        {
            var nodes = window.Nodes;
            return new Front(
                nodes,
                Parents(nodes),
                Enumerable.Range(0, nodes.Count).Where(at => TakesTouches(nodes[at])).ToList(),
                tree.Windows.Where(other => other.Layer > window.Layer && counts(other)).ToList()
            );
        }

        public bool Covers(int at)
        {
            var center = Center(_nodes[at].Bounds);
            return _above.Any(other => Contains(other.Touchable, center))
                || _touched.Any(other =>
                    Contains(_nodes[other].Bounds, center) && IsDrawnOver(other, at, _nodes, _parents)
                );
        }
    }

    private static bool TakesTouches(Node node) =>
        node.Has(Bits.Clickable | Bits.LongClickable | Bits.Editable) && node.Has(Bits.Visible);

    private static int?[] Parents(IReadOnlyList<Node> nodes)
    {
        var path = new List<int>();
        var parents = new int?[nodes.Count];
        for (var at = 0; at < nodes.Count; at++)
        {
            var depth = nodes[at].Depth;
            if (depth < (uint)path.Count)
            {
                path.RemoveRange((int)depth, path.Count - (int)depth);
            }

            parents[at] = path.Count > 0 ? path[^1] : null;
            path.Add(at);
        }

        return parents;
    }

    /// <summary>
    /// Whether node <paramref name="a"/> is drawn over node <paramref name="b"/>: of the two branches they are on,
    /// <paramref name="a"/>'s comes later. A node and its own child are one thing to a finger.
    /// </summary>
    private static bool IsDrawnOver(int a, int b, IReadOnlyList<Node> nodes, int?[] parents)
    {
        while (nodes[a].Depth > nodes[b].Depth)
        {
            if (parents[a] is not { } parent)
            {
                return false;
            }

            a = parent;
        }

        while (nodes[b].Depth > nodes[a].Depth)
        {
            if (parents[b] is not { } parent)
            {
                return false;
            }

            b = parent;
        }

        if (a == b)
        {
            return false;
        }

        while (parents[a] != parents[b])
        {
            if (parents[a] is not { } upA || parents[b] is not { } upB)
            {
                return false;
            }

            (a, b) = (upA, upB);
        }

        return nodes[a].DrawingOrder > nodes[b].DrawingOrder;
    }

    /// <summary>Keeps what a user can act on, each under the nearest ancestor that was kept.</summary>
    private static List<RawNode> Interactive(List<RawNode> nodes, Tree tree)
    {
        const uint Acts =
            Bits.Clickable | Bits.LongClickable | Bits.Editable | Bits.Checkable | Bits.Scrollable | Bits.Focusable;
        var sources = BackToFront(tree).SelectMany(window => window.Nodes);
        var kept = new List<RawNode>();
        // The depths, before and after, of the kept ancestors.
        var path = new Stack<(uint Before, uint After)>();
        foreach (var (node, source) in nodes.Zip(sources))
        {
            while (path.TryPeek(out var last) && last.Before >= node.Depth)
            {
                path.Pop();
            }

            if (!source.Has(Acts) && source.Actions.Count == 0)
            {
                continue;
            }

            var depth = path.TryPeek(out var ancestor) ? ancestor.After + 1 : 0;
            path.Push((node.Depth, depth));
            kept.Add(node with { Depth = depth, Index = (uint)kept.Count });
        }

        return kept;
    }

    /// <summary>
    /// The button of the alert that is up, best first: a permission prompt, a crash dialog, or an app's own
    /// <c>AlertDialog</c>. A dialog with one button has it for both answers.
    /// </summary>
    public static RawNode? AlertButton(IReadOnlyList<RawNode> nodes, AlertAction action)
    {
        IEnumerable<RawNode> Shown() => nodes.Where(node => !node.Invisible && node.Enabled && !node.Rect.IsEmpty);
        RawNode? WithId(string id) => Shown().FirstOrDefault(node => node.Identifier == id);
        // The part of an id in a prompt's own window, after the package that asks.
        static string? PromptId(RawNode node)
        {
            if (node.Identifier is not { } identifier)
            {
                return null;
            }

            var split = identifier.IndexOf(":id/", StringComparison.Ordinal);
            return split >= 0 && Prompts.Contains(identifier[..split]) ? identifier[(split + ":id/".Length)..] : null;
        }

        string[] answers = ["permission_allow", "permission_deny", "permission_dont_allow", "permission_no_upgrade"];
        if (
            Shown()
                .Any(node =>
                    PromptId(node) is { } name
                    && answers.Any(answer => name.StartsWith(answer, StringComparison.Ordinal))
                )
        )
        {
            string[] names =
                action == AlertAction.Accept
                    ?
                    [
                        "permission_allow_all",
                        "permission_allow_foreground_only",
                        "permission_allow",
                        "permission_allow_always",
                        "permission_allow_selected",
                        "permission_allow_one_time",
                    ]
                    :
                    [
                        "permission_deny",
                        "permission_deny_and_dont_ask_again",
                        "permission_deny_dont_ask_again",
                        "permission_dont_allow_more_selected",
                        "permission_no_upgrade",
                        "permission_no_upgrade_and_dont_ask_again",
                        "permission_no_upgrade_one_time",
                        "permission_no_upgrade_one_time_and_dont_ask_again",
                    ];
            return names
                .Select(name =>
                    Shown()
                        .FirstOrDefault(node =>
                            PromptId(node) is { } id
                            && (id == name || (id.EndsWith("_button", StringComparison.Ordinal) && id[..^7] == name))
                        )
                )
                .FirstOrDefault(found => found is not null);
        }

        string[] ids =
            action == AlertAction.Accept
                ? ["android:id/aerr_wait", "android:id/aerr_restart", "android:id/aerr_close", "android:id/button1"]
                : ["android:id/aerr_close", "android:id/button2", "android:id/button3"];
        if (ids.Select(WithId).FirstOrDefault(found => found is not null) is { } button)
        {
            return button;
        }

        string[] dialog = ["android:id/button1", "android:id/button2", "android:id/button3"];
        var buttons = dialog.Select(WithId).OfType<RawNode>().Take(2).ToList();
        return buttons.Count == 1 ? buttons[0] : null;
    }
}

/// <summary>The methods of upstream's <c>Range</c> and its <c>numbers</c> function.</summary>
internal readonly partial record struct Range
{
    /// <summary>The distance from 1 to the next float: Rust's <c>f32::EPSILON</c>, which is not <see cref="float.Epsilon"/>.</summary>
    private const double Epsilon = 1.1920928955078125e-7;

    /// <summary>How far along the range the control stands, in hundredths.</summary>
    private double? Percent()
    {
        var span = (double)Max - Min;
        return span > 0.0 ? ((double)Current - Min) / span * 100.0 : null;
    }

    /// <summary>
    /// Whether <paramref name="number"/> is where the control stands, give or take the few steps of a float that arithmetic on
    /// a range of this size adds.
    /// </summary>
    private bool IsAt(double number)
    {
        // MaxNumber skips a NaN, as Rust's max does.
        double size = float.MaxNumber(float.MaxNumber(Math.Abs(Min), Math.Abs(Max)), Math.Abs(Current));
        return Math.Abs(number - Current) <= 4.0 * Epsilon * size;
    }

    /// <summary>
    /// Where the control stands, as its app would write the number. A slider that snaps to steps computes it, and is at
    /// 30.000002 where it means 30.
    /// </summary>
    public string Position()
    {
        double current = Current;
        var whole = Math.Round(current, MidpointRounding.AwayFromZero);
        if (IsAt(whole))
        {
            return ((long)whole).ToString(CultureInfo.InvariantCulture);
        }

        // Rust's name for it.
        if (double.IsInfinity(current))
        {
            return current > 0 ? "inf" : "-inf";
        }

        // Six digits, written out in full as Rust writes a number: never with an exponent.
        var short6 = double.Parse(current.ToString("E5", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        return short6.ToString(s_plain, CultureInfo.InvariantCulture);
    }

    private static readonly string s_plain = "0." + new string('#', 60);

    /// <summary>
    /// Whether a state says no more than the range does, as the ones do that a toolkit writes when the app wrote none: "30%"
    /// of a <c>SeekBar</c>, "30 percent." of Compose, "30.0" of a Material 3 <c>Slider</c>. Words an app wrote stay its value:
    /// "4 of 5", "Loud", "3 stars", "$120".
    /// <para>
    /// A percentage is told by its number, since Compose writes the word in the language of the device. It is less than one off
    /// the share: a <c>SeekBar</c> rounds it, and Compose keeps it from 1 to 99 anywhere between the two ends. Beside the
    /// number it holds words, a percent sign, and the marks of a right-to-left script, and no other sign. So "1 star" at the
    /// start of a range of 1 to 5 and "$50" are no percentage, and "30 dB" on a range of 0 to 100 cannot be told from one.
    /// </para>
    /// </summary>
    public bool IsRestatedBy(string state)
    {
        if (Numbers(state) is not [var number])
        {
            return false;
        }

        var isBare = state.Trim().All(letter => char.IsAsciiDigit(letter) || ".,-\u2212".Contains(letter));
        static bool WritesPercent(Rune letter) =>
            Typing.IsAlphanumeric(letter)
            || Rune.IsWhiteSpace(letter)
            || (letter.IsBmp && "%\u066a.,\u200e\u200f\u061c".Contains((char)letter.Value));
        var isPercentage =
            state.EnumerateRunes().All(WritesPercent) && Percent() is { } percent && Math.Abs(number - percent) < 1.0;
        return isPercentage || (isBare && IsAt(number));
    }

    /// <summary>Whether a text names where the control stands.</summary>
    public bool IsNamedIn(string text) => Numbers(text).Exists(IsAt);

    /// <summary>
    /// The numbers a text holds, each a run of Latin digits with at most one decimal mark in it, and a minus when one leads it.
    /// </summary>
    private static List<double> Numbers(string text)
    {
        int Digits(int from)
        {
            var end = from;
            while (end < text.Length && char.IsAsciiDigit(text[end]))
            {
                end++;
            }

            return end - from;
        }

        var found = new List<double>();
        var at = 0;
        while (at < text.Length)
        {
            if (!char.IsAsciiDigit(text[at]))
            {
                at++;
                continue;
            }

            var start = at;
            var whole = Digits(start);
            var mark = start + whole;
            var fraction = mark < text.Length && text[mark] is '.' or ',' ? Digits(mark + 1) : 0;
            at = mark + (fraction == 0 ? 0 : fraction + 1);
            var isNegative =
                start > 0 && text[start - 1] is '-' or '\u2212' && (start == 1 || char.IsWhiteSpace(text[start - 2]));
            var number = double.Parse(text[start..at].Replace(',', '.'), CultureInfo.InvariantCulture);
            found.Add(isNegative ? -number : number);
        }

        return found;
    }
}
