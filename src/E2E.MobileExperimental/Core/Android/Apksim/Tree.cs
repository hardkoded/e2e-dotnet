// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace E2E.MobileExperimental.Core.Android.Apksim;

// Turns what the engine says of its windows and views into the tree a device sends, so all that follows is the same.
// Upstream's `android/apksim/tree.rs`.

/// <summary>What tells a field from every other one of its window for as long as the app runs, whatever moves.</summary>
internal abstract record FieldId
{
    /// <summary>Compose numbers its elements, and never gives a number twice.</summary>
    internal sealed record Virtual(long Number) : FieldId;

    /// <summary>A resource name, or the number React Native gives a view, that only one field of the window has.</summary>
    internal sealed record Named(string Name) : FieldId;
}

/// <summary>A text field, whose text is still in the tree.</summary>
/// <param name="Window">The window of the tree.</param>
/// <param name="Node">The node of the window.</param>
/// <param name="Key">The window as the engine names it, and the field in it. A field with nothing of its own has none.</param>
internal sealed record Field(int Window, int Node, (string Window, FieldId Id)? Key)
{
    public bool IsSame(Field other) => this == other || (Key is not null && Key == other.Key);
}

/// <summary>What one look at the engine found.</summary>
internal sealed class Views
{
    public required Tree Tree { get; set; }

    public List<Field> Fields { get; } = [];

    public List<string> Warnings { get; } = [];

    /// <summary>The app was not told yet how the display turned, so its views are where they were.</summary>
    public bool Turning { get; init; }

    /// <summary>The node of a field. .NET-only: the tree is read-only.</summary>
    public Node Node(Field field) => Tree.Windows[field.Window].Nodes[field.Node];

    /// <summary>Puts another node in the place of a field's. .NET-only: the tree is read-only.</summary>
    public void Replace(Field field, Node node)
    {
        var windows = Tree.Windows.ToList();
        var nodes = windows[field.Window].Nodes.ToList();
        nodes[field.Node] = node;
        windows[field.Window] = windows[field.Window] with { Nodes = nodes };
        Tree = Tree with { Windows = windows };
    }
}

internal readonly record struct Limits(uint? Depth, uint? Children);

/// <summary>A window as the engine's window manager has it.</summary>
internal sealed record ListedWindow
{
    [JsonPropertyName("title")]
    public string? Title { get; init; }

    [JsonPropertyName("type")]
    public required int Kind { get; init; }

    [JsonPropertyName("activity")]
    public string? Activity { get; init; }

    [JsonPropertyName("frame")]
    public string? Frame { get; init; }

    [JsonPropertyName("drawsFinished")]
    public ulong DrawsFinished { get; init; }

    [JsonPropertyName("input")]
    public Touch? Input { get; init; }

    internal sealed record Touch
    {
        [JsonPropertyName("touchable")]
        public required bool Touchable { get; init; }

        [JsonPropertyName("touchableRegion")]
        public string? TouchableRegion { get; init; }
    }

    /// <summary>Whether this is a window of the app's own that was drawn.</summary>
    public bool IsUp(string package) =>
        Kind < ViewTree.FirstSystemWindow
        && DrawsFinished > 0
        && Activity is { } activity
        && ViewTree.PackageIn(activity) == package;
}

/// <summary>How many frames each layer on the screen has drawn. Upstream's <c>Frames</c>.</summary>
internal sealed class LayerFrames : IEquatable<LayerFrames>
{
    private readonly List<(ulong Id, ulong Frame)> _layers;

    private LayerFrames(List<(ulong Id, ulong Frame)> layers, bool pending)
    {
        _layers = layers;
        Pending = pending;
    }

    /// <summary>A frame is drawn and not shown yet.</summary>
    public bool Pending { get; }

    private sealed record Layers
    {
        [JsonPropertyName("pending")]
        public ulong Pending { get; init; }

        [JsonPropertyName("root")]
        public required Layer Root { get; init; }
    }

    private sealed record Layer
    {
        [JsonPropertyName("id")]
        public required ulong Id { get; init; }

        [JsonPropertyName("hidden")]
        public bool Hidden { get; init; }

        [JsonPropertyName("buffer")]
        public Buffer? Buffer { get; init; }

        [JsonPropertyName("children")]
        public List<Layer>? Children { get; init; }
    }

    private sealed record Buffer
    {
        [JsonPropertyName("frame")]
        public required ulong Frame { get; init; }
    }

    /// <summary><paramref name="answer"/> is the engine's to <c>layers</c>.</summary>
    [SlopwatchSuppress("SW003", "What cannot be read is refused with the driver's own failure below")]
    public static LayerFrames Read(ReadOnlySpan<byte> answer, Call call)
    {
        void Collect(Layer layer, List<(ulong, ulong)> found)
        {
            if (layer.Hidden)
            {
                return;
            }

            if (layer.Buffer is { } buffer)
            {
                found.Add((layer.Id, buffer.Frame));
            }

            foreach (var child in layer.Children ?? [])
            {
                if (child is null)
                {
                    throw new DriverFailureException(ViewTree.Unreadable("layers", call));
                }

                Collect(child, found);
            }
        }

        Layers? layers = null;
        try
        {
            layers = JsonSerializer.Deserialize<Layers>(answer);
        }
        catch (JsonException)
        {
            // Said below.
        }

        if (layers?.Root is null)
        {
            throw new DriverFailureException(ViewTree.Unreadable("layers", call));
        }

        var found = new List<(ulong, ulong)>();
        Collect(layers.Root, found);
        return new LayerFrames(found, layers.Pending > 0);
    }

    /// <summary>How many frames were drawn since <paramref name="earlier"/>, when the same layers are up.</summary>
    public ulong? Since(LayerFrames earlier)
    {
        var same =
            _layers.Count == earlier._layers.Count
            && _layers
                .Zip(earlier._layers)
                .All(pair => pair.First.Id == pair.Second.Id && pair.First.Frame >= pair.Second.Frame);
        return same
            ? _layers.Zip(earlier._layers).Aggregate(0UL, (sum, pair) => sum + (pair.First.Frame - pair.Second.Frame))
            : null;
    }

    public bool Equals(LayerFrames? other) =>
        other is not null && Pending == other.Pending && _layers.SequenceEqual(other._layers);

    public override bool Equals(object? obj) => Equals(obj as LayerFrames);

    public override int GetHashCode() => HashCode.Combine(Pending, _layers.Count);
}

/// <summary>The free functions of upstream's <c>android/apksim/tree.rs</c>.</summary>
internal static class ViewTree
{
    /// <summary>A view takes two levels of JSON, and no thread reads much deeper than this without a deep stack.</summary>
    private const int Shallow = 120;

    /// <summary>Deeper than any app is, and little enough for <see cref="Stack"/>.</summary>
    private const int Deepest = 4_000;

    private const int Stack = 64 << 20;

    /// <summary>A window of a system's own from this layout type on, and part of an app below it.</summary>
    internal const int FirstSystemWindow = 2000;

    /// <summary><c>AccessibilityWindowInfo.TYPE_*</c>.</summary>
    private const byte Application = 1;
    private const byte System = 3;

    /// <summary>Compose lists the element that stands for the whole view again under itself, and that one the next, and so on.</summary>
    private const long Host = -1;

    /// <summary>How far Compose numbers the child that names the role of an element from the element.</summary>
    private const long RoleChild = 1_000_000_000;

    private static readonly JsonSerializerOptions s_dump = new() { MaxDepth = Deepest };

    private static readonly (string Suffix, string Widget)[] s_widgets =
    [
        ("AutoCompleteTextView", "android.widget.AutoCompleteTextView"),
        ("EditText", "android.widget.EditText"),
        ("CheckedTextView", "android.widget.CheckedTextView"),
        ("TextView", "android.widget.TextView"),
        ("DialogTitle", "android.widget.TextView"),
        ("ImageButton", "android.widget.ImageButton"),
        ("FloatingActionButton", "android.widget.ImageButton"),
        ("RadioButton", "android.widget.RadioButton"),
        ("ToggleButton", "android.widget.ToggleButton"),
        ("Button", "android.widget.Button"),
        ("CheckBox", "android.widget.CheckBox"),
        ("ReactSwitch", "android.widget.Switch"),
        ("SwitchCompat", "android.widget.Switch"),
        ("SwitchMaterial", "android.widget.Switch"),
        ("MaterialSwitch", "android.widget.Switch"),
        ("ImageView", "android.widget.ImageView"),
        ("SeekBar", "android.widget.SeekBar"),
        ("WebView", "android.webkit.WebView"),
        ("ReactViewGroup", "android.view.ViewGroup"),
    ];

    private sealed record Dump
    {
        [JsonPropertyName("display")]
        public required Screen Display { get; init; }

        [JsonPropertyName("windows")]
        public required List<DumpedWindow> Windows { get; init; }
    }

    private sealed record Screen
    {
        [JsonPropertyName("width")]
        public required int Width { get; init; }

        [JsonPropertyName("height")]
        public required int Height { get; init; }

        [JsonPropertyName("densityDpi")]
        public int DensityDpi { get; init; }

        /// <summary>Degrees.</summary>
        [JsonPropertyName("rotation")]
        public required int Rotation { get; init; }
    }

    private sealed record DumpedWindow
    {
        [JsonPropertyName("name")]
        public string? Name { get; init; }

        [JsonPropertyName("title")]
        public string? Title { get; init; }

        [JsonPropertyName("type")]
        public required int Kind { get; init; }

        /// <summary>Absent until the window has its place, as for the first frame of a popup.</summary>
        [JsonPropertyName("frame")]
        public int[]? Frame { get; init; }

        [JsonPropertyName("focused")]
        public bool Focused { get; init; }

        /// <summary>The display as the app was last told.</summary>
        [JsonPropertyName("appDisplay")]
        public Screen? AppDisplay { get; init; }

        [JsonPropertyName("root")]
        public View? Root { get; init; }
    }

    /// <summary>A view, or an element that Compose draws inside one.</summary>
    private sealed record View
    {
        [JsonPropertyName("class")]
        public string? Class { get; init; }

        [JsonPropertyName("id")]
        public string? Id { get; init; }

        [JsonPropertyName("resourceId")]
        public string? ResourceId { get; init; }

        [JsonPropertyName("virtualId")]
        public long? VirtualId { get; init; }

        /// <summary>The elements inside could not be read.</summary>
        [JsonPropertyName("virtualError")]
        public JsonElement? VirtualError { get; init; }

        [JsonPropertyName("bounds")]
        public int[]? Bounds { get; init; }

        [JsonPropertyName("shown")]
        public bool Shown { get; init; }

        [JsonPropertyName("text")]
        public string? Text { get; init; }

        /// <summary>Only on a view whose text can be edited.</summary>
        [JsonPropertyName("selection")]
        public JsonElement? Selection { get; init; }

        [JsonPropertyName("desc")]
        public string? Desc { get; init; }

        [JsonPropertyName("checked")]
        public JsonElement? Checked { get; init; }

        [JsonPropertyName("selected")]
        public bool Selected { get; init; }

        [JsonPropertyName("enabled")]
        public bool Enabled { get; init; }

        [JsonPropertyName("clickable")]
        public bool Clickable { get; init; }

        [JsonPropertyName("focused")]
        public bool Focused { get; init; }

        [JsonPropertyName("focusable")]
        public bool Focusable { get; init; }

        [JsonPropertyName("children")]
        public List<View>? Children { get; init; }
    }

    private sealed record WindowList
    {
        [JsonPropertyName("windows")]
        public required List<ListedWindow> Windows { get; init; }
    }

    private static Bounds? Rect(int[]? edges) =>
        edges is [var left, var top, var right, var bottom] ? new Bounds(left, top, right, bottom) : null;

    internal static DriverFailure Unreadable(string what, Call call) =>
        DriverFailure
            .Engine($"{call.Label}: the apksim engine described its {what} in a way this driver does not know")
            .WithHint("another version of the Android CLI may have changed it: update E2E.MobileExperimental");

    private static int DepthOf(ReadOnlySpan<byte> json)
    {
        var (depth, deepest, quoted, escaped) = (0, 0, false, false);
        foreach (var value in json)
        {
            if (escaped)
            {
                escaped = false;
            }
            else if (value == '\\' && quoted)
            {
                escaped = true;
            }
            else if (value == '"')
            {
                quoted = !quoted;
            }
            else if (!quoted && value is (byte)'{' or (byte)'[')
            {
                deepest = Math.Max(deepest, ++depth);
            }
            else if (!quoted && value is (byte)'}' or (byte)']')
            {
                depth = Math.Max(depth - 1, 0);
            }
        }

        return deepest;
    }

    private static Views? Parse(byte[] dump, Limits limits)
    {
        try
        {
            return JsonSerializer.Deserialize<Dump>(dump, s_dump) is { Display: not null, Windows: not null } parsed
                ? Convert(parsed, limits)
                : null;
        }
        // A frame or a box that is not four numbers is no dump either.
        catch (Exception error) when (error is JsonException or FormatException)
        {
            return null;
        }
    }

    /// <summary><paramref name="dump"/> is the answer to <c>dump-views</c>.</summary>
    public static Views Read(byte[] dump, Limits limits, Call call)
    {
        Views? views = null;
        var depth = DepthOf(dump);
        if (depth <= Shallow)
        {
            views = Parse(dump, limits);
        }
        else if (depth <= Deepest)
        {
            // Reading a deep tree takes a deep stack.
            ExceptionDispatchInfo? failed = null;
            var thread = new Thread(
                () =>
                {
                    try
                    {
                        views = Parse(dump, limits);
                    }
#pragma warning disable CA1031 // It goes to the thread that asked: one that leaves this thread would end the process.
                    catch (Exception error)
#pragma warning restore CA1031
                    {
                        failed = ExceptionDispatchInfo.Capture(error);
                    }
                },
                Stack
            );
            thread.Start();
            thread.Join();
            failed?.Throw();
        }

        return views ?? throw new DriverFailureException(Unreadable("views", call));
    }

    private static Views Convert(Dump dump, Limits limits)
    {
        // What the engine writes as null is no window and no view.
        if (dump.Windows.Contains(null!))
        {
            throw new FormatException("a window is null");
        }

        var display = dump.Display;
        // An activity that is covered or was left keeps its window, which nobody sees. The others are listed from back to
        // front.
        var windows = new List<(Bounds Bounds, DumpedWindow Window)>();
        foreach (var window in dump.Windows)
        {
            if (window.Frame is not null && Rect(window.Frame) is null)
            {
                throw new FormatException("a frame has four edges");
            }

            if (window.Root is { Shown: true } && Rect(window.Frame) is { } bounds)
            {
                windows.Add((bounds, window));
            }
        }

        // A popup is named after its anchor, and only an activity's window after the app. One app runs in an engine.
        var package = windows
            .Select(at => at.Window.Title is { } title ? PackageIn(title) : null)
            .FirstOrDefault(name => name is not null);
        var turning = windows.Any(at =>
            at.Window.AppDisplay is not { } told
            || (told.Width, told.Height, told.Rotation) != (display.Width, display.Height, display.Rotation)
        );
        var views = new Views
        {
            Tree = new Tree(
                new Display(
                    display.Width,
                    display.Height,
                    display.DensityDpi,
                    (int)Math.Floor(display.Rotation / 90.0)
                ),
                QuietMs: null,
                UnseenMs: null,
                ContentHidden: false,
                Windows: []
            ),
            Turning = turning,
        };
        var converted = new List<Window>(windows.Count);
        foreach (var (at, (bounds, window)) in windows.Index())
        {
            var name = window.Name ?? "";
            var walk = new Walk(package, limits, at, name, views.Fields);
            if (window.Root is { } root)
            {
                walk.Enter(root, parent: null, depth: 0, order: 0);
            }

            if (walk.EmptyWeb)
            {
                views.Warnings.Add("apksim says nothing of what a WebView shows, so its elements are missing here");
            }

            converted.Add(
                new Window
                {
                    Id = WindowId(name) ?? at + 1,
                    Kind = window.Kind < FirstSystemWindow ? Application : System,
                    Active = window.Focused,
                    Layer = at,
                    Bounds = bounds,
                    Touchable = bounds,
                    Title = string.IsNullOrEmpty(window.Title) ? null : window.Title,
                    Nodes = walk.Nodes,
                }
            );
        }

        UnnameTwins(views.Fields);
        views.Tree = Tree.FoldRoles(views.Tree with { Windows = converted });
        // The nodes that only name a role are gone, and the fields are still in the same order.
        var editable = views
            .Tree.Windows.SelectMany(window => window.Nodes.Index())
            .Where(node => node.Item.Has(Bits.Editable))
            .Select(node => node.Index)
            .ToList();
        for (var at = 0; at < Math.Min(views.Fields.Count, editable.Count); at++)
        {
            views.Fields[at] = views.Fields[at] with { Node = editable[at] };
        }

        return views;
    }

    /// <summary>Two fields of one name, as the rows of a list have, cannot be told apart.</summary>
    private static void UnnameTwins(List<Field> fields)
    {
        var counts = fields.Where(field => field.Key is not null).CountBy(field => field.Key!.Value).ToDictionary();
        for (var at = 0; at < fields.Count; at++)
        {
            if (fields[at].Key is { } key && counts[key] != 1)
            {
                fields[at] = fields[at] with { Key = null };
            }
        }
    }

    /// <summary>The app in a title like <c>dev.app/dev.app.MainActivity</c>.</summary>
    internal static string? PackageIn(string title)
    {
        var slash = title.IndexOf('/', StringComparison.Ordinal);
        return slash >= 0 && Instances.IsPackage(title[..slash]) ? title[..slash] : null;
    }

    /// <summary>The number the engine gives a window's root, which stays while the window does.</summary>
    private static int? WindowId(string name)
    {
        var at = name.LastIndexOf('@');
        return
            at >= 0
            && uint.TryParse(
                name.AsSpan(at + 1),
                global::System.Globalization.NumberStyles.AllowHexSpecifier,
                global::System.Globalization.CultureInfo.InvariantCulture,
                out var hash
            )
            ? (int)(hash & 0x7fff_ffff)
            : null;
    }

    /// <summary>
    /// The one role of an element with a checked state that has no class of its own. A device gives it in words, which the
    /// engine leaves out.
    /// </summary>
    private static bool NamesASwitch(View view, View? parent) =>
        parent is { Checked: not null }
        && parent.VirtualId is { } id
        && view.VirtualId == id + RoleChild
        && view.Class == "android.view.View";

    private static bool IsScroller(string name) =>
        ((string[])["ScrollView", "RecyclerView", "ListView", "GridView", "ViewPager", "ViewPager2"]).Any(end =>
            name.EndsWith(end, StringComparison.Ordinal)
        );

    /// <summary>
    /// The class Android tells accessibility tools: a widget of a library names the framework's one that it extends. The engine
    /// gives the class of the object instead. The first suffix that fits counts.
    /// </summary>
    private static string FrameworkClass(string name) =>
        name.StartsWith("android.", StringComparison.Ordinal)
            ? name
            : s_widgets.FirstOrDefault(widget => name.EndsWith(widget.Suffix, StringComparison.Ordinal)).Widget ?? name;

    private sealed class Walk(string? package, Limits limits, int window, string name, List<Field> fields)
    {
        public List<Node> Nodes { get; } = [];

        public bool EmptyWeb { get; private set; }

        public void Enter(View view, View? parent, uint depth, ushort order)
        {
            if (view.Children?.Contains(null!) == true)
            {
                throw new FormatException("a view is null");
            }

            var type = view.Class is null ? null : FrameworkClass(view.Class);
            var children = (view.Children ?? []).Where(child => child.VirtualId != Host).ToList();
            var editable = view.Selection is not null || (type is not null && Tree.IsField(type));
            var emptyWeb = type == "android.webkit.WebView" && children.Count == 0 && view.Shown;
            EmptyWeb |= emptyWeb;
            var kept =
                limits.Depth is { } deepest && depth >= deepest ? 0
                : limits.Children is { } most ? (int)Math.Min((uint)children.Count, most)
                : children.Count;
            (bool Set, uint Bit)[] set =
            [
                (view.Shown, Bits.Visible),
                (view.Enabled, Bits.Enabled),
                (view.Clickable, Bits.Clickable),
                (view.Focused, Bits.Focused),
                (view.Focusable, Bits.Focusable),
                (view.Selected, Bits.Selected),
                (view.Checked is not null, Bits.Checkable),
                (view.Checked is { ValueKind: JsonValueKind.True }, Bits.Checked),
                (editable, Bits.Editable),
                (type is not null && IsScroller(type), Bits.Scrollable),
                (kept < children.Count || emptyWeb || view.VirtualError is not null, Bits.Partial),
            ];
            static string? Filled(string? text) => string.IsNullOrEmpty(text) ? null : text;
            if (editable)
            {
                FieldId? id =
                    view.VirtualId is { } number ? new FieldId.Virtual(number)
                    : (view.ResourceId ?? view.Id) is { } named ? new FieldId.Named(named)
                    : null;
                fields.Add(new Field(window, Nodes.Count, id is null ? null : (name, id)));
            }

            if (view.Bounds is not null && Rect(view.Bounds) is null)
            {
                throw new FormatException("a box has four edges");
            }

            Nodes.Add(
                new Node
                {
                    Depth = depth,
                    Bits = set.Where(bit => bit.Set).Aggregate(0u, (bits, bit) => bits | bit.Bit),
                    Bounds = Rect(view.Bounds) ?? default,
                    DrawingOrder = order,
                    Class = type,
                    Package = package,
                    // A view with no name in the app's resources has a number, which is another one after the next start.
                    ResourceId = new[] { view.ResourceId, view.Id }
                        .Select(Filled)
                        .FirstOrDefault(id => id is not null && !id.StartsWith("#0x", StringComparison.Ordinal)),
                    Text = Filled(view.Text),
                    Description = Filled(view.Desc),
                    RoleDescription = NamesASwitch(view, parent) ? "Switch" : null,
                }
            );
            foreach (var (at, child) in children.Take(kept).Index())
            {
                Enter(child, view, depth + 1, (ushort)Math.Min(at, ushort.MaxValue));
            }
        }
    }

    /// <summary><paramref name="answer"/> is the engine's to <c>windows</c>.</summary>
    [SlopwatchSuppress("SW003", "What cannot be read is refused with the driver's own failure below")]
    public static List<ListedWindow> Listed(ReadOnlySpan<byte> answer, Call call)
    {
        WindowList? list = null;
        try
        {
            list = JsonSerializer.Deserialize<WindowList>(answer);
        }
        catch (JsonException)
        {
            // Said below.
        }

        return list?.Windows is { } windows && !windows.Contains(null!)
            ? windows
            : throw new DriverFailureException(Unreadable("windows", call));
    }

    private static Bounds? Region(string text)
    {
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var numbers = new int[words.Length];
        for (var at = 0; at < words.Length; at++)
        {
            if (
                !int.TryParse(
                    words[at],
                    global::System.Globalization.NumberStyles.AllowLeadingSign,
                    global::System.Globalization.CultureInfo.InvariantCulture,
                    out numbers[at]
                )
            )
            {
                return null;
            }
        }

        return Rect(numbers);
    }

    /// <summary>
    /// Gives each window the box in which it takes touches, which for a dialog is the whole screen, so nothing under it can be
    /// tapped.
    /// </summary>
    public static Tree Cover(Tree tree, IReadOnlyList<ListedWindow> listed)
    {
        var windows = tree.Windows.Select(window =>
        {
            var same = listed.LastOrDefault(other =>
                other.Title == window.Title && other.Frame is { } frame && Region(frame) == window.Bounds
            );
            if (same?.Input is not { } input)
            {
                return window;
            }

            var touchable = input.Touchable
                ? (input.TouchableRegion is { } region ? Region(region) : null) ?? window.Bounds
                : default;
            return window with { Touchable = touchable };
        });
        return tree with { Windows = windows.ToList() };
    }
}
