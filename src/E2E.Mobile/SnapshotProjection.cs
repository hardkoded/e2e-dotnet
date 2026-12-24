// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Mobile;

/// <summary>
/// Projection of an agent-device accessibility snapshot onto the contract's <see cref="SemanticNode"/>
/// tree. agent-device hands back a flat list with tree coordinates (<c>index</c>, <c>parentIndex</c>,
/// <c>depth</c>) and platform element types; this class rebuilds the tree, maps the types onto the closed
/// role vocabulary <c>screen.GetByRole</c> and trace relocation speak, and mints the ids the surface owns.
/// </summary>
public static partial class SnapshotProjection
{
    /// <summary>
    /// The id of the root node every observation is reported under. It is the same across observations,
    /// as the contract requires: the viewport swipe is addressed from an earlier observation.
    /// </summary>
    public const string RootId = "root";

    /// <summary>
    /// Platform element types onto the role vocabulary. Anything not listed keeps its lower-cased type as
    /// the role, so no information is lost; the map only makes the common controls answer the same
    /// <c>GetByRole</c> a browser does.
    /// </summary>
    private static readonly Dictionary<string, string> RoleMap = new(StringComparer.Ordinal)
    {
        ["button"] = "button",
        ["link"] = "link",
        ["text-field"] = "textbox",
        ["textfield"] = "textbox",
        ["search-field"] = "textbox",
        ["text-view"] = "textbox",
        ["edit-text"] = "textbox",
        ["secure-text-field"] = "textbox",
        ["securetextfield"] = "textbox",
        ["switch"] = "switch",
        ["toggle"] = "switch",
        ["checkbox"] = "checkbox",
        ["check-box"] = "checkbox",
        ["slider"] = "slider",
        ["image"] = "image",
        ["image-view"] = "image",
        ["static-text"] = "text",
        ["text"] = "text",
        ["cell"] = "listitem",
        ["list-item"] = "listitem",
        ["table-cell"] = "listitem",
        ["collection-cell"] = "listitem",
        ["tab"] = "tab",
        ["tab-bar-item"] = "tab",
        ["tab-bar-button"] = "tab",
        ["tab-bar"] = "tablist",
        ["tab-group"] = "tablist",
        ["segmented-control"] = "tablist",
        ["menu"] = "menu",
        ["menu-bar"] = "menubar",
        ["menu-item"] = "menuitem",
        ["menu-bar-item"] = "menuitem",
        ["menu-button"] = "menuitem",
        ["toolbar"] = "toolbar",
        ["radio-group"] = "radiogroup",
        ["radio-button"] = "radio",
        ["stepper"] = "spinbutton",
        ["table-row"] = "row",
        ["alert"] = "alert",
        ["dialog"] = "dialog",
        ["sheet"] = "dialog",
        ["action-sheet"] = "dialog",
        ["heading"] = "heading",
        ["header"] = "heading",
        ["navigation-bar"] = "navigation",

        // A spinner says something is happening; a bar says how far along it is.
        ["activity-indicator"] = "status",
        ["progress-indicator"] = "progressbar",
    };

    private static readonly HashSet<string> SecureKinds = ["secure-text-field", "securetextfield", "password-field"];

    private static readonly HashSet<string> TextInputRoles = ["textbox", "searchbox", "combobox"];

    /// <summary>Roles <c>ToBeEmpty</c> reads by value, as Playwright reads an input or textarea.</summary>
    private static readonly HashSet<string> FieldRoles = ["textbox", "searchbox"];

    private static readonly HashSet<string> CheckableRoles = ["switch", "checkbox"];

    private static readonly HashSet<string> CheckedValues = ["1", "on", "true", "checked", "selected"];

    private static readonly HashSet<string> UncheckedValues = ["0", "off", "false", "unchecked"];

    /// <summary>Kinds that span the screen and hold everything else.</summary>
    internal static readonly HashSet<string> ScreenKinds = ["application", "app", "window"];

    /// <summary>
    /// The role descriptions React Native writes into an iOS view's accessibility value for the roles
    /// UIKit has no trait for, onto the contract role each stands for. Fabric
    /// (<c>RCTViewComponentView.mm</c>) writes <c>checkbox</c> and <c>radio button</c>; Paper
    /// (<c>RCTView.m</c>) writes the whole list.
    /// </summary>
    private static readonly Dictionary<string, string> ReactNativeRoleDescriptions = new(StringComparer.Ordinal)
    {
        ["alert"] = "alert",
        ["checkbox"] = "checkbox",
        ["combo box"] = "combobox",
        ["menu"] = "menu",
        ["menu bar"] = "menubar",
        ["menu item"] = "menuitem",
        ["progress bar"] = "progressbar",
        ["radio button"] = "radio",
        ["radio group"] = "radiogroup",
        ["scroll bar"] = "scrollbar",
        ["spin button"] = "spinbutton",
        ["switch"] = "switch",
        ["tab"] = "tab",
        ["tab list"] = "tablist",
        ["timer"] = "timer",
        ["tool bar"] = "toolbar",
    };

    /// <summary>The state words React Native writes after the role description, and the state each one sets.</summary>
    private static readonly Dictionary<string, SpelledStates> ReactNativeStateWords = new(StringComparer.Ordinal)
    {
        ["checked"] = new(Checked: true),
        ["unchecked"] = new(Checked: false),
        ["expanded"] = new(Expanded: true),
        ["collapsed"] = new(Expanded: false),
    };

    /// <summary>State words with no contract state (<c>mixed</c>, <c>busy</c>): kept in the value, so they still read.</summary>
    private static readonly HashSet<string> ReactNativeLooseStateWords = ["mixed", "busy"];

    /// <summary>
    /// Android view classes onto the role vocabulary, keyed by the simple class name in kebab case. A
    /// <c>TextView</c> is static text here where an iOS <c>TextView</c> is an editor, which is why the two
    /// platforms keep separate maps.
    /// </summary>
    private static readonly Dictionary<string, string> AndroidRoleMap = new(StringComparer.Ordinal)
    {
        ["text-view"] = "text",
        ["edit-text"] = "textbox",
        ["auto-complete-text-view"] = "textbox",
        ["text-input-edit-text"] = "textbox",
        ["search-view"] = "textbox",
        ["button"] = "button",
        ["image-button"] = "button",
        ["material-button"] = "button",
        ["image-view"] = "image",
        ["switch"] = "switch",
        ["switch-compat"] = "switch",
        ["switch-material"] = "switch",
        ["toggle-button"] = "switch",
        ["check-box"] = "checkbox",
        ["material-check-box"] = "checkbox",
        ["radio-button"] = "radio",
        ["seek-bar"] = "slider",
        ["slider"] = "slider",
        ["spinner"] = "combobox",
        ["progress-bar"] = "progressbar",
        ["radio-group"] = "radiogroup",
        ["number-picker"] = "spinbutton",
        ["toolbar"] = "toolbar",
        ["tab-layout"] = "tablist",
        ["tab-widget"] = "tablist",
        ["bottom-navigation-view"] = "tablist",
        ["tab-layout$tab-view"] = "tab",
        ["bottom-navigation-item-view"] = "tab",
        ["web-view"] = "document",
        ["recycler-view"] = "list",
        ["list-view"] = "list",

        // React Native's `FlatList` and any view with `accessibilityRole="list"`.
        ["abs-list-view"] = "list",
        ["grid-view"] = "list",
        ["scroll-view"] = "group",
        ["view-group"] = "group",
        ["view"] = "group",
        ["compose-view"] = "group",
        ["view-factory-holder"] = "group",
        ["card-view"] = "group",
    };

    /// <summary>
    /// The roles of .NET MAUI controls whose iOS platform class names them. MAUI reports its <c>CheckBox</c> as a
    /// <c>MauiCheckBox</c> (a <c>UIButton</c> subclass XCTest calls a button) and its <c>RadioButton</c> as a
    /// <c>SemanticSwitchContentView</c> (a switch); without this map a role query finds neither as what the app made
    /// them, where Android maps their material classes. Keyed by the normalized class name.
    /// </summary>
    private static readonly Dictionary<string, string> MauiIosRoleMap = new(StringComparer.Ordinal)
    {
        ["microsoft-maui-platform-maui-check-box"] = "checkbox",
        ["microsoft-maui-platform-semantic-switch-content-view"] = "radio",
    };

    /// <summary>Identifier suffixes of the view that carries an Android screen's title.</summary>
    private static readonly string[] AndroidTitleIds = [":id/collapsing_toolbar", ":id/action_bar", ":id/toolbar"];

    /// <summary>iOS containers whose button children a browser would call tabs.</summary>
    private static readonly HashSet<string> TabContainerKinds = ["tab-bar", "segmented-control"];

    /// <summary>The package that owns Android's system bars.</summary>
    private const string SystemUiPackage = "com.android.systemui";

    /// <summary>The share of the screen a bar stays under.</summary>
    private const double SystemBarMaxShare = 0.25;

    private const double SystemBarMinWidthShare = 0.9;

    /// <summary>The screen edge band a status icon sits in.</summary>
    private const double StatusIconBandShare = 0.08;

    /// <summary>The width share a status icon stays under.</summary>
    private const double StatusIconMaxWidthShare = 0.5;

    /// <summary>The classes a status icon is built from: it shows, and offers nothing to act on.</summary>
    private static readonly HashSet<string> StatusIconKinds =
    [
        "text-view",
        "image-view",
        "frame-layout",
        "linear-layout",
        "view",
        "view-group",
    ];

    /// <summary>An element type without the <c>XCUIElementType</c> prefix a WebDriver-backed iOS snapshot may carry.</summary>
    private static string ElementType(string type) => XcuiElementTypePrefix().Replace(type, "");

    /// <summary>The most raw types <see cref="NormalizeKind"/> keeps; one past that is normalized on every use.</summary>
    private const int KindCacheLimit = 1024;

    /// <summary>
    /// Each raw type's kind, kept for the process. A capture of a thousand nodes holds a few dozen types, and the
    /// projection reads each node's kind several times; the limit keeps a producer's arbitrary strings from growing it.
    /// </summary>
    private static readonly ConcurrentDictionary<string, string> NormalizedKinds = new();

    /// <summary>One element-type spelling for <c>NavigationBar</c>, <c>XCUIElementTypeNavigationBar</c>, <c>navigation-bar</c>, and <c>android.widget.NavigationBar</c> alike.</summary>
    private static string NormalizeKind(string type)
    {
        if (NormalizedKinds.TryGetValue(type, out var kept))
        {
            return kept;
        }

        var simple = ElementType(type[(type.LastIndexOf('.') + 1)..]);
        simple = WordBoundary().Replace(simple, "$1-$2");
        var kind = Separators().Replace(simple, "-").ToLowerInvariant();
        if (NormalizedKinds.Count < KindCacheLimit)
        {
            NormalizedKinds.TryAdd(type, kind);
        }

        return kind;
    }

    /// <summary>
    /// Projects one snapshot. <paramref name="mintId"/> is called once per node in document order, so the
    /// surface's id space stays unique across observations. <paramref name="publishedViewport"/> is the one
    /// agent-device published with the snapshot; a producer that measured none leaves it to <see cref="ViewportOf"/>.
    /// <paramref name="refsGeneration"/> is the capture the refs were issued from.
    /// Android's system bars are left out with their children, see <see cref="IsSystemBar"/>.
    /// <paramref name="keyboard"/> is the band the soft keyboard covers. A node the keyboard draws over is hidden, as one
    /// scrolled off screen is: its centre is in the band and none of its children shows. Exempt are the keyboard's own
    /// nodes (see <see cref="KeyboardSide"/>) and the focused node, the field the keyboard types into: the platform keeps
    /// it above the keyboard, and on iOS its reported frame can lag behind where it moved to.
    /// </summary>
    public static ProjectedSnapshot ProjectSnapshot(
        IReadOnlyList<RawNode> raw,
        Func<string> mintId,
        ViewportSize? publishedViewport = null,
        long? refsGeneration = null,
        Rect? keyboard = null
    )
    {
        var viewport = publishedViewport ?? ViewportOf(raw);
        var parents = ParentPositions(raw);
        var echoes = EchoedLinks(raw, parents);
        var echoedTexts = new HashSet<int>(echoes.Values);
        var children = new Dictionary<int, List<int>>();
        var roots = new List<int>();
        for (var position = 0; position < parents.Count; position++)
        {
            if (parents[position] is not { } parent)
            {
                roots.Add(position);
            }
            else if (children.TryGetValue(parent, out var siblings))
            {
                siblings.Add(position);
            }
            else
            {
                children[parent] = [position];
            }
        }

        var keyboardSide = keyboard is { } band ? KeyboardSide(raw, parents, roots, children, band) : [];
        var index = new List<ProjectedNode>();

        // Whether every node from `position` down is a class that only shows (`StatusIconKinds`).
        bool DisplayOnly(int position)
        {
            var node = raw[position];
            if (node.Editable == true || !StatusIconKinds.Contains(NormalizeKind(node.Type ?? "")))
            {
                return false;
            }

            return !children.TryGetValue(position, out var below) || below.All(DisplayOnly);
        }

        SemanticNode Build(int position, ProjectedNode? parent, bool parentOnKeyboard)
        {
            var source = raw[position];
            var id = mintId();
            var kind = KindOf(source);
            var onKeyboard =
                parentOnKeyboard
                || keyboardSide.Contains(position)
                || source.KeyboardOwned == true
                || IsKeyboardElement(source);
            var android = IsAndroidClass(source.Type);

            // The role React Native spelled into the value outranks the platform's `Other`: it is the role
            // the app declared, and iOS had no trait for it. Only an `Other` carries that encoding; a
            // native control's value is its own.
            var spelled = android || kind != "other" ? null : ReactNativeValue(source.Value);
            var role = EditableRole(
                spelled?.Role
                    ?? DescribedRole(source, echoedTexts.Contains(position))
                    ?? MauiIosRole(source, android)
                    ?? RoleOf(kind, android, ContainerKind(parent)),
                source.Editable
            );
            var editable = source.Editable == true || (role is not null && TextInputRoles.Contains(role));

            var value =
                ShowsHint(source, android, editable) ? ""
                : spelled is null ? source.Value
                : spelled.Value;

            // iOS names a secure field by class; UIAutomator flags a password `EditText` by attribute, the
            // class being the plain one.
            var secure = SecureKinds.Contains(kind) || source.Password == true;
            var checkedState = source.CheckedIsMixed
                ? null
                : spelled?.States.Checked ?? (source.Checked ?? CheckedOf(role, value));
            var expanded = spelled?.States.Expanded;
            var reported = new Dictionary<string, bool>(StringComparer.Ordinal);
            // An echoing link span takes the disabled state of its `Text`, which React Native sets on the
            // `Text` alone.
            var disabled =
                source.Enabled == false
                || (echoes.TryGetValue(position, out var echoedText) && raw[echoedText].Enabled == false);
            if (disabled)
            {
                reported["disabled"] = true;
            }

            if (source.Selected == true)
            {
                reported["selected"] = true;
            }

            if (source.Focused == true)
            {
                reported["focused"] = true;
            }

            if (source.VisibleToUser == false)
            {
                reported["hidden"] = true;
            }

            if (secure)
            {
                reported["secure"] = true;
            }

            if (checkedState is { } isChecked)
            {
                reported["checked"] = isChecked;
            }

            if (expanded is { } isExpanded)
            {
                reported["expanded"] = isExpanded;
            }

            var readOnly = ReadOnlyState(role, source.Editable, android);
            if (readOnly is { } isReadOnly)
            {
                reported["readonly"] = isReadOnly;
            }

            var identifier = NonEmpty(source.Identifier);
            IReadOnlyList<int> kids = children.TryGetValue(position, out var below) ? below : [];
            var blank = editable && !secure && string.IsNullOrEmpty(value) && NonEmpty(source.Placeholder) is null;
            var folded = !android && blank ? FoldedPlaceholder(source, kids, raw, children) : null;
            var label = folded is null ? NonEmpty(source.Label) : folded.Label;
            var name = NonEmpty(source.ContentDescription) ?? label;
            var entry = new ProjectedNode
            {
                Id = id,
                Ref = StripRef(source.Ref),
                Kind = kind,
                Raw = source,
                Parent = parent,
                Selector = identifier is null ? null : $"id={QuoteTerm(identifier)}",
                States = reported,
                OnKeyboard = onKeyboard,
            };
            index.Add(entry);
            var childNodes = kids.Where(child => child != folded?.Child)
                .Select(child => Build(child, entry, onKeyboard))
                .ToList();
            if (
                !onKeyboard
                && source.Focused != true
                && UnderKeyboard(source.Rect, keyboard)
                && childNodes.All(child => child.States?.Hidden == true)
            )
            {
                reported["hidden"] = true;
            }

            // A secure field's value is never observed; the tree carries that it is secure, not what it
            // holds. Android echoes a text view's label as its value, which would render every line twice,
            // so that echo is dropped; a field keeps a value equal to its label, since iOS names an
            // unlabeled field by its text and the value is what a test reads.
            var showsValue = !(
                secure || string.IsNullOrEmpty(value) || (android && !editable && value == source.Label)
            );
            var placeholder = folded?.Placeholder ?? NonEmpty(source.Placeholder);
            var node = new SemanticNode(
                new NodeRef(id, ""),
                role,
                // A device label is the node's visible text and, unless the platform carries an accessible
                // name beside it, its name too: Android names a node by its text and reports the content
                // description an app set beside visible text separately, so a labeled text view or a filled
                // field answers `GetByLabel` by that description and `GetByText` by what it shows. The model
                // rendering elides `Text` whenever it equals `Name`.
                name,
                childNodes,
                new SemanticNodeStates(
                    Secure: secure ? true : null,
                    Hidden: reported.ContainsKey("hidden") ? true : null,
                    Checked: checkedState,
                    Disabled: reported.ContainsKey("disabled") ? true : null,
                    Selected: reported.ContainsKey("selected") ? true : null,
                    Expanded: expanded,
                    Pressed: false,
                    Focused: reported.ContainsKey("focused") ? true : null,
                    Readonly: readOnly
                ),
                label,
                showsValue ? value : null,
                null,
                // The accessibility identifier (iOS) or resource id (Android) is the node's test id.
                identifier,
                secure ? "password" : null,
                null,
                NodeAttributes(source, android, identifier, placeholder),
                source.Rect is { } rect ? new BoundingBox(rect.X, rect.Y, rect.Width, rect.Height) : null
            );
            entry.Node = node;
            return node;
        }

        var rootNodes = roots
            .Where(position => !IsSystemBar(raw[position], viewport, () => DisplayOnly(position)))
            .Select(position => Build(position, null, false))
            .ToList();
        return new ProjectedSnapshot
        {
            Roots = rootNodes,
            Index = index,
            Viewport = viewport,
            RefsGeneration = refsGeneration,
        };
    }

    /// <summary>Platform element types that are the soft keyboard or one of its keys, as agent-device names them.</summary>
    private static readonly HashSet<string> KeyboardKinds = ["keyboard", "key"];

    /// <summary>
    /// Whether a raw node is the soft keyboard: the keyboard element or one of its keys (a capture can list keys with no
    /// keyboard around them), or the suggestion strip UIKit draws along its top edge (<c>UISystemInputAssistantView</c>),
    /// which XCTest lists beside the keyboard, not inside it.
    /// </summary>
    private static bool IsKeyboardElement(RawNode node) =>
        KeyboardKinds.Contains(KindOf(node)) || node.Identifier == "SystemInputAssistantView";

    /// <summary>
    /// Whether the tree lists the soft keyboard drawn on screen: a keyboard or a key with a nonzero frame that overlaps the
    /// screen. The suggestion strip alone is not one: with a hardware keyboard, XCTest lists the strip and no keys. A keyboard
    /// left in the tree off screen after it was dismissed is not one either, and with no viewport and no window to bound the
    /// screen nothing counts, since the tree's own extent would hold the keyboard it is asked about.
    /// </summary>
    public static bool KeyboardOnScreen(IReadOnlyList<RawNode> nodes, ViewportSize? viewport)
    {
        var screen = viewport ?? ScreenOf(nodes);
        return screen is { } bounds
            && OnScreenRects(DrawnKeyboardRects(nodes, node => KeyboardKinds.Contains(KindOf(node))), bounds).Count > 0;
    }

    /// <summary>
    /// The top edge of the highest keyboard element drawn on <paramref name="viewport"/>, the suggestion strip included, so a
    /// drag that starts above it starts on neither the keys nor the strip; null when there is none.
    /// </summary>
    public static double? KeyboardElementsTop(IReadOnlyList<RawNode> nodes, ViewportSize viewport)
    {
        var onScreen = OnScreenRects(DrawnKeyboardRects(nodes), viewport);
        return onScreen.Count == 0 ? null : onScreen.Min(rect => rect.Y);
    }

    /// <summary>The rects that overlap a screen of this size.</summary>
    private static List<Rect> OnScreenRects(IReadOnlyList<Rect> rects, ViewportSize screen) =>
        [
            .. rects.Where(rect =>
                rect.X < screen.Width && rect.X + rect.Width > 0 && rect.Y < screen.Height && rect.Y + rect.Height > 0
            ),
        ];

    /// <summary>The frames of the tree's drawn nodes (a nonzero frame, not hidden from the user) that <paramref name="include"/> picks, by default every keyboard element.</summary>
    private static List<Rect> DrawnKeyboardRects(IReadOnlyList<RawNode> nodes, Func<RawNode, bool>? include = null)
    {
        include ??= IsKeyboardElement;
        return
        [
            .. nodes
                .Where(node => node.Rect is { Width: > 0, Height: > 0 } && node.VisibleToUser != false && include(node))
                .Select(node => node.Rect!.Value),
        ];
    }

    /// <summary>
    /// The band the soft keyboard covers: the frame the capture's producer measured or derived, else the keyboard elements
    /// in the tree (the keys and the suggestion strip above them), from the highest one's top edge to the bottom of the
    /// screen, since the dock under the keys is the keyboard's too. agent-device's iOS simulator capture publishes no frame,
    /// only the elements. A producer that saw no docked keyboard (<c>absent</c>, a rejected tree, a probe that says hidden)
    /// leaves no band, whatever the tree holds. <paramref name="kind"/>, <paramref name="frame"/> and <paramref name="visible"/>
    /// are the capture's keyboard fact: its kind, its frame, and what a <c>visibility-only</c> probe says.
    /// </summary>
    public static Rect? KeyboardBand(
        IReadOnlyList<RawNode> nodes,
        string? kind,
        Rect? frame,
        bool? visible,
        ViewportSize? viewport
    )
    {
        if (kind is "visible" or "derived")
        {
            return frame;
        }

        if (kind is "absent" or "tree-rejected" || (kind == "visibility-only" && visible != true))
        {
            return null;
        }

        var boards = DrawnKeyboardRects(nodes);
        if (boards.Count == 0)
        {
            return null;
        }

        var left = double.PositiveInfinity;
        var right = double.NegativeInfinity;
        var top = double.PositiveInfinity;
        var bottom = (viewport ?? ViewportOf(nodes))?.Height ?? 0;
        foreach (var rect in boards)
        {
            left = Math.Min(left, rect.X);
            right = Math.Max(right, rect.X + rect.Width);
            top = Math.Min(top, rect.Y);
            bottom = Math.Max(bottom, rect.Y + rect.Height);
        }

        return new Rect(left, top, right - left, bottom - top);
    }

    /// <summary>
    /// Whether the soft keyboard draws over the point a touch on <paramref name="rect"/> aims at, its centre: the keyboard
    /// sits above every app window, so a touch there lands on a key, and the user sees the keyboard, not the node.
    /// </summary>
    private static bool UnderKeyboard(Rect? rect, Rect? keyboard)
    {
        if (rect is not { } node || keyboard is not { } band)
        {
            return false;
        }

        var x = node.X + (node.Width / 2);
        var y = node.Y + (node.Height / 2);
        return x >= band.X && x <= band.X + band.Width && y >= band.Y && y <= band.Y + band.Height;
    }

    /// <summary>
    /// The positions whose subtrees belong to the keyboard, beyond the keyboard element itself: the window that holds it,
    /// and the nodes after it under the same parent that lie inside the band. Both platforms put the keyboard's dock (the
    /// globe and dictation buttons) and suggestion bar there, outside the keyboard element, and agent-device marks them
    /// <c>keyboardOwned</c> only on some captures. A later sibling that starts above the band is app content, not dock:
    /// XCTest lists the keyboard either before the app or after it, so document order alone cannot say which side of the
    /// keyboard a node is on.
    /// </summary>
    private static HashSet<int> KeyboardSide(
        IReadOnlyList<RawNode> raw,
        IReadOnlyList<int?> parents,
        IReadOnlyList<int> roots,
        Dictionary<int, List<int>> children,
        Rect band
    )
    {
        var side = new HashSet<int>();
        for (var position = 0; position < raw.Count; position++)
        {
            if (KindOf(raw[position]) != "keyboard")
            {
                continue;
            }

            var parent = parents[position];
            IReadOnlyList<int> siblings =
                parent is not { } owner ? roots
                : children.TryGetValue(owner, out var below) ? below
                : [];
            foreach (var sibling in siblings)
            {
                if (sibling > position && raw[sibling].Rect is { } rect && rect.Y >= band.Y)
                {
                    side.Add(sibling);
                }
            }

            for (var ancestor = parent; ancestor is { } at; ancestor = parents[at])
            {
                if (KindOf(raw[at]) == "window")
                {
                    side.Add(at);
                    break;
                }
            }
        }

        return side;
    }

    /// <summary>
    /// The screen's logical size, read off the application or window node when the platform emits one,
    /// else the extent of every rect; null for a snapshot with no geometry at all.
    /// </summary>
    public static ViewportSize? ViewportOf(IReadOnlyList<RawNode> raw)
    {
        var screen = ScreenOf(raw);
        if (screen is not null)
        {
            return screen;
        }

        double width = 0;
        double height = 0;
        foreach (var node in raw)
        {
            if (node.Rect is { } rect)
            {
                width = Math.Max(width, rect.X + rect.Width);
                height = Math.Max(height, rect.Y + rect.Height);
            }
        }

        return width > 0 && height > 0 ? new ViewportSize(width, height) : null;
    }

    /// <summary>The screen's logical size from the largest application or window node; null when the tree has none.</summary>
    private static ViewportSize? ScreenOf(IReadOnlyList<RawNode> raw)
    {
        // The largest window, not the first: a system bar can be a window too, and a 63-pixel screen would
        // keep every bar as "too tall to be a bar".
        ViewportSize? screen = null;
        foreach (var node in raw)
        {
            if (!ScreenKinds.Contains(KindOf(node)) || node.Rect is not { } rect || rect.Width <= 0 || rect.Height <= 0)
            {
                continue;
            }

            if (screen is not { } best || rect.Width * rect.Height > best.Width * best.Height)
            {
                screen = new ViewportSize(rect.Width, rect.Height);
            }
        }

        return screen;
    }

    /// <summary>
    /// The one root the contract wants over a device's several top-level elements. Its box is the
    /// viewport; it carries no name of its own, the foreground app being reported as the snapshot's
    /// location.
    /// </summary>
    public static SemanticNode ScreenRoot(IReadOnlyList<SemanticNode> roots, ViewportSize viewport) =>
        new(
            new NodeRef(RootId, ""),
            "screen",
            Children: roots,
            Rect: new BoundingBox(0, 0, viewport.Width, viewport.Height)
        );

    /// <summary>
    /// The visible screen's title. On iOS, the navigation bar's identifier when a text inside the bar shows
    /// it: UIKit and SwiftUI put the title in both, while the bar's label is the back button on a pushed
    /// screen and an untitled screen's identifier is a class name with no such text. On Android, the
    /// toolbar's own label, else the first text inside it. A toolbar's resource id is never a title. An iOS tree read
    /// through the accessibility service (IDB, as Revyl's simulators report it) has no navigation bar: there the title is
    /// its first heading (<see cref="TitleHeading"/>), an element XCTest never reports. The snapshot's viewport is the
    /// screen its frames are measured against; a caller passes none when the frames are not screen positions, and then no
    /// heading is read. Null when the screen has no title, which is the honest answer for a launch screen, a full-screen
    /// sheet, or Android's Settings home.
    /// </summary>
    public static string? ScreenTitle(ProjectedSnapshot snapshot, MobilePlatform platform) =>
        ScreenTitle(snapshot, platform, snapshot.Viewport);

    /// <summary><see cref="ScreenTitle(ProjectedSnapshot, MobilePlatform)"/> with the screen its frames are measured against named by the caller, null where they are not screen positions (upstream's <c>{ ...projected, viewport }</c>).</summary>
    public static string? ScreenTitle(ProjectedSnapshot snapshot, MobilePlatform platform, ViewportSize? viewport)
    {
        var bar = snapshot.Index.FirstOrDefault(entry => entry.Kind == "navigation-bar")
            ?? snapshot.Index.FirstOrDefault(entry =>
                AndroidTitleIds.Any(suffix => entry.Raw.Identifier?.EndsWith(suffix, StringComparison.Ordinal) == true)
            );
        if (bar is null)
        {
            return platform == MobilePlatform.Ios ? TitleHeading(snapshot, viewport)?.Raw.Label : null;
        }

        // Whitespace is not a title. Trimming stays here: the name of every node is read without it.
        static string? TextOf(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

        if (bar.Kind == "navigation-bar")
        {
            var identifier = TextOf(bar.Raw.Identifier);
            var shown =
                identifier is not null
                && snapshot.Index.Any(entry =>
                    entry.Node.Role == "text" && entry.Raw.Label == identifier && IsWithin(entry, bar)
                );
            return shown ? identifier : null;
        }

        var label = TextOf(bar.Raw.Label);
        if (label is not null)
        {
            return label;
        }

        return snapshot
            .Index.FirstOrDefault(entry =>
                entry.Node.Role == "text" && TextOf(entry.Raw.Label) is not null && IsWithin(entry, bar)
            )
            ?.Raw.Label;
    }

    /// <summary>
    /// The heading that titles an iOS screen with no navigation bar: the first drawn heading in tree order, when it starts in the top
    /// third of the screen. The first, not the first in that band: once a scroll moves the title above the screen, the subtitle heading
    /// under it is no title, so the screen is untitled until the title comes back. A heading hidden from the user, without a frame, or
    /// beside the screen (a carousel's other page) is not drawn on it, a web page's headings are its content, and an Android node whose
    /// class happens to end in <c>Heading</c> is not one at all. Upstream's <c>titleHeading</c>.
    /// </summary>
    private static ProjectedNode? TitleHeading(ProjectedSnapshot snapshot, ViewportSize? screen)
    {
        if (screen is not { } viewport)
        {
            return null;
        }

        var first = snapshot.Index.FirstOrDefault(entry =>
            entry.Kind == "heading"
            && !IsAndroidClass(entry.Raw.Type)
            && entry.Raw.Label is { } label
            && label.Trim().Length > 0
            && entry.Node.States?.Hidden != true
            && entry.Raw.Rect is { } rect
            && rect.Width > 0
            && rect.Height > 0
            && rect.X < viewport.Width
            && rect.X + rect.Width > 0
            && !InsideWebView(entry)
        );
        return first?.Raw.Rect is { } box && box.Y >= 0 && box.Y < viewport.Height / 3 ? first : null;
    }

    /// <summary>True when <paramref name="entry"/> sits inside a web view, whose headings belong to the page.</summary>
    private static bool InsideWebView(ProjectedNode entry)
    {
        for (var current = entry.Parent; current is not null; current = current.Parent)
        {
            if (current.Kind == "web-view")
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when <paramref name="entry"/> is a strict descendant of <paramref name="ancestor"/>.</summary>
    public static bool IsWithin(ProjectedNode entry, ProjectedNode ancestor)
    {
        for (var current = entry.Parent; current is not null; current = current.Parent)
        {
            if (ReferenceEquals(current, ancestor))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Android's <c>HorizontalScrollView</c>, which scrolls sideways only, so a vertical drag on it moves nothing.</summary>
    private const string HorizontalScrollKind = "horizontal-scroll-view";

    /// <summary>
    /// Platform element types that scroll: <c>scroll-view</c> (iOS and Android <c>ScrollView</c>, React Native's <c>ScrollView</c>),
    /// <c>table</c> and <c>collection-view</c> (iOS <c>UITableView</c> and <c>UICollectionView</c>, SwiftUI lists), and the Android lists
    /// (<c>RecyclerView</c>, <c>ListView</c>, <c>GridView</c>, React Native's <c>FlatList</c>). Upstream's <c>SCROLL_KINDS</c>.
    /// </summary>
    private static readonly HashSet<string> ScrollKinds =
    [
        "scroll-view",
        "horizontal-scroll-view",
        "nested-scroll-view",
        "table",
        "collection-view",
        "recycler-view",
        "list-view",
        "abs-list-view",
        "grid-view",
    ];

    /// <summary>
    /// Returns the nearest vertical scroll container at or above <paramref name="entry"/>, or null if none exists. Upstream's
    /// <c>scrollBoxOf</c>.
    /// </summary>
    public static ScrollBox? ScrollBoxOf(ProjectedNode? entry)
    {
        for (var current = entry; current is not null; current = current.Parent)
        {
            var box = current.Kind == HorizontalScrollKind ? null : ScrollBoxOfEntry(current);
            if (box is not null)
            {
                return box;
            }
        }

        return null;
    }

    /// <summary>
    /// Returns the node's <see cref="ScrollBox"/> if it is a visible, non-empty scroll container in <see cref="ScrollKinds"/> or marked
    /// scrollable by Android. Upstream's <c>scrollBox</c>.
    /// </summary>
    private static ScrollBox? ScrollBoxOfEntry(ProjectedNode entry)
    {
        var rect = entry.Node.Rect;
        var scrolls = ScrollKinds.Contains(entry.Kind) || entry.Raw.Scrollable == true;
        if (!scrolls || rect is not { } box || box.Width <= 0 || box.Height <= 0 || entry.Node.States?.Hidden == true)
        {
            return null;
        }

        return new ScrollBox(
            box.X,
            box.Y,
            box.Width,
            box.Height,
            entry.Raw.HiddenContentAbove == true,
            entry.Raw.HiddenContentBelow == true
        );
    }

    /// <summary>
    /// Returns the smallest scroll container containing <paramref name="point"/> that can scroll in <paramref name="direction"/>.
    /// Upstream's <c>scrollBoxAt</c>.
    /// </summary>
    public static ScrollBox? ScrollBoxAt(IReadOnlyList<ProjectedNode> index, Point point, ScrollDirection direction)
    {
        var vertical = direction is ScrollDirection.Up or ScrollDirection.Down;
        ScrollBox? found = null;
        foreach (var entry in index)
        {
            var box = vertical && entry.Kind == HorizontalScrollKind ? null : ScrollBoxOfEntry(entry);
            if (
                box is { } candidate
                && DeviceSupport.Contains(candidate.Rect, point)
                && (found is not { } current || candidate.Width * candidate.Height < current.Width * current.Height)
            )
            {
                found = candidate;
            }
        }

        return found;
    }

    /// <summary>
    /// React Native has no UIKit trait for <c>checkbox</c>, <c>radio</c>, and the other roles above, so on
    /// iOS it spells the role and the checked or expanded state into the view's accessibility value,
    /// comma-separated and before any value the app set: <c>checkbox, unchecked</c>,
    /// <c>radio button, checked</c>. XCTest then reports an <c>Other</c> whose value says what it is. This
    /// reads that shape back: the role from the leading description, the states from the words after it,
    /// and what follows as the value proper. Null for a value that does not start with a description,
    /// which is every other value.
    /// </summary>
    private static SpelledValue? ReactNativeValue(string? value)
    {
        if (value is null)
        {
            return null;
        }

        var parts = value.Split(", ");
        if (!ReactNativeRoleDescriptions.TryGetValue(parts[0].ToLowerInvariant(), out var role))
        {
            return null;
        }

        var checkedState = default(bool?);
        var expanded = default(bool?);
        var rest = new List<string>();
        var position = 1;
        for (; position < parts.Length; position++)
        {
            var word = parts[position].ToLowerInvariant();
            if (ReactNativeStateWords.TryGetValue(word, out var state))
            {
                checkedState = state.Checked ?? checkedState;
                expanded = state.Expanded ?? expanded;
                continue;
            }

            if (ReactNativeLooseStateWords.Contains(word))
            {
                rest.Add(parts[position]);
                continue;
            }

            break;
        }

        rest.AddRange(parts.Skip(position));
        return new SpelledValue(
            role,
            new SpelledStates(checkedState, expanded),
            rest.Count == 0 ? null : string.Join(", ", rest)
        );
    }

    /// <summary>
    /// Platform element type of one raw node as a kebab-case token: XCTest sends <c>NavigationBar</c> and
    /// <c>StaticText</c>, Android sends <c>android.widget.TextView</c>; both read as one vocabulary here,
    /// the Android package prefix dropped. <c>Role</c> is the fallback some platforms send instead.
    /// </summary>
    private static string KindOf(RawNode raw) => NormalizeKind(raw.Type ?? raw.Role ?? "");

    /// <summary>True when a raw type is a qualified Android class name.</summary>
    private static bool IsAndroidClass(string? type) =>
        type is not null && type.Contains('.', StringComparison.Ordinal);

    /// <summary>
    /// The kind of the nearest ancestor that is not an <c>Other</c> wrapper. XCTest can nest a tab bar's
    /// buttons in one, as it does for the whole app after a document picker closes, and the tab bar still
    /// says what they are.
    /// </summary>
    private static string? ContainerKind(ProjectedNode? parent)
    {
        var node = parent;
        while (node?.Kind == "other")
        {
            node = node.Parent;
        }

        return node?.Kind;
    }

    /// <summary>The role a .NET MAUI control's iOS platform class names, or null for any other node.</summary>
    private static string? MauiIosRole(RawNode source, bool android) =>
        android || source.Role is null ? null : MauiIosRoleMap.GetValueOrDefault(NormalizeKind(source.Role));

    /// <summary>
    /// Contract role for one platform element type. XCTest reports the items of a tab bar or segmented
    /// control as plain buttons; the parent says what they are, so a <c>tablist</c> scope finds its
    /// <c>tab</c> children as it does on the web.
    /// </summary>
    private static string? RoleOf(string kind, bool android, string? parentKind)
    {
        if (kind.Length == 0)
        {
            return null;
        }

        if (android)
        {
            return AndroidRoleMap.GetValueOrDefault(kind)
                ?? (kind.EndsWith("layout", StringComparison.Ordinal) ? "group" : kind);
        }

        if (kind == "button" && parentKind is not null && TabContainerKinds.Contains(parentKind))
        {
            return "tab";
        }

        return RoleMap.GetValueOrDefault(kind) ?? kind;
    }

    /// <summary>
    /// The role an app declared beside the platform's class: Android's heading flag (React Native's
    /// <c>accessibilityRole="header"</c>), else the localized role description React Native writes for the
    /// roles Android has no class for (<c>Tab</c>, <c>Tab List</c>, <c>Radio Group</c>), read through the
    /// words it spells into an iOS value. Null when neither names a contract role.
    /// <c>Link</c> is not among those words: iOS reports a link as a <c>Link</c> element, which is a
    /// <c>link</c> already. On Android a <c>Link</c>-described node is a <c>link</c> unless it only echoes
    /// its link span (<see cref="EchoedLinks"/>).
    /// </summary>
    private static string? DescribedRole(RawNode source, bool echoesLink)
    {
        if (source.Heading == true)
        {
            return "heading";
        }

        if (source.RoleDescription is null)
        {
            return null;
        }

        if (DescribesLink(source))
        {
            return echoesLink ? null : "link";
        }

        return ReactNativeRoleDescriptions.GetValueOrDefault(source.RoleDescription.ToLowerInvariant());
    }

    /// <summary>Whether React Native described a node as a <c>Link</c> (<c>role="link"</c>).</summary>
    private static bool DescribesLink(RawNode node) =>
        string.Equals(node.RoleDescription, "link", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The link spans that echo the <c>Text</c> they sit in, each with that <c>Text</c>'s position. Before
    /// React Native 0.84, a <c>Text</c> with <c>role="link"</c> (expo-router's <c>Link</c>) holds a virtual
    /// <c>Button</c> child for its link span, described as a <c>Link</c> and named by the span's text. A tap
    /// on the text lands on that button, so the button is the link and the text keeps its class role, also
    /// when an <c>accessibilityLabel</c> gives the text a different name.
    /// </summary>
    private static Dictionary<int, int> EchoedLinks(IReadOnlyList<RawNode> raw, IReadOnlyList<int?> parents)
    {
        var echoes = new Dictionary<int, int>();
        for (var position = 0; position < raw.Count; position++)
        {
            var node = raw[position];
            if (parents[position] is not { } parent || !DescribesLink(node) || KindOf(node) != "button")
            {
                continue;
            }

            var text = raw[parent];
            var name = RawName(node);
            if (name is not null && DescribesLink(text) && NonEmpty(text.Label) == name)
            {
                echoes[position] = parent;
            }
        }

        return echoes;
    }

    /// <summary>The name an Android node goes by: its content description, else its label.</summary>
    private static string? RawName(RawNode node) => NonEmpty(node.ContentDescription) ?? NonEmpty(node.Label);

    /// <summary>
    /// Whether a field is empty and showing its hint, whose text the platform reports as the value.
    /// UIAutomator flags it with <c>hintShowing</c>. XCTest has no flag: an empty iOS field reports its
    /// placeholder as its value, so a value equal to the placeholder reads as empty, the same test
    /// agent-device's runner makes. A field holding exactly its placeholder text reads empty too; the
    /// snapshot cannot tell the two apart.
    /// </summary>
    private static bool ShowsHint(RawNode source, bool android, bool editable)
    {
        if (source.HintShowing == true)
        {
            return true;
        }

        if (android || !editable)
        {
            return false;
        }

        var placeholder = source.Placeholder?.Trim();
        return !string.IsNullOrEmpty(placeholder) && source.Value?.Trim() == placeholder;
    }

    /// <summary>
    /// The placeholder an empty iOS field folds into its label, with the child that draws it. Compose
    /// Multiplatform reports no placeholder: it draws one as a text inside the field and appends that text to
    /// the field's label, so an empty "Name" field with the example "Ada Lovelace" reads
    /// <c>"Name, Ada Lovelace"</c> over one <c>StaticText</c> child. Null unless the field's only child is that
    /// text and the field has a label of its own.
    /// </summary>
    private static Folded? FoldedPlaceholder(
        RawNode source,
        IReadOnlyList<int> kids,
        IReadOnlyList<RawNode> raw,
        Dictionary<int, List<int>> children
    )
    {
        if (kids.Count != 1)
        {
            return null;
        }

        var child = kids[0];
        var text = raw[child];
        if (children.ContainsKey(child))
        {
            return null;
        }

        var placeholder = NonEmpty(text.Label);
        var label = source.Label;
        if (KindOf(text) != "static-text" || placeholder is null || label is null)
        {
            return null;
        }

        if (!label.EndsWith($", {placeholder}", StringComparison.Ordinal) || label.Length == placeholder.Length + 2)
        {
            return null;
        }

        return new Folded(label[..^(placeholder.Length + 2)], placeholder, child);
    }

    /// <summary>
    /// The node a locate hands the harness, with the <c>empty</c> state <c>ToBeEmpty</c> reads: empty when it holds no content
    /// (<see cref="HoldsContent"/>). A secure field gets no state, as it withholds its value. Observations leave the state out: it is
    /// no use to the model. Maps to <c>withEmptyState</c> in <c>packages/mobile/src/nodes.ts</c>.
    /// </summary>
    public static SemanticNode WithEmptyState(SemanticNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.States?.Secure == true)
        {
            return node;
        }

        return node with
        {
            States = (node.States ?? new SemanticNodeStates()) with { Empty = !HoldsContent(node) },
        };
    }

    /// <summary>
    /// Whether the node holds content: a text field its value, as it is, so its label or hint never counts; a secure field nothing,
    /// so a container does not tell whether one is filled; any other node its own text or value, or any node below it that holds
    /// content. Fields go by role, not <see cref="MayTakeText"/>: an iOS <c>other</c> holding only text is as often a container as a
    /// drawn field.
    /// </summary>
    private static bool HoldsContent(SemanticNode node)
    {
        if (node.States?.Secure == true)
        {
            return false;
        }

        if (node.Role is not null && FieldRoles.Contains(node.Role))
        {
            return !string.IsNullOrEmpty(node.Value);
        }

        return !string.IsNullOrWhiteSpace(node.Text)
            || !string.IsNullOrWhiteSpace(node.Value)
            || (node.Children?.Any(HoldsContent) ?? false);
    }

    /// <summary>
    /// Whether a node may take typed text: a text input role, or an <c>other</c> (only iOS reports one, for an element it
    /// did not classify) that holds a value or nothing but text. agent-device 0.21.33's simulator accessibility tree
    /// reports a custom-drawn field (Compose Multiplatform, Flutter) that way: a filled one with its text as the value,
    /// an empty one over the placeholder it draws. A childless, valueless <c>other</c>, such as a React Native
    /// <c>Pressable</c>, and a container of controls stay refused.
    /// </summary>
    public static bool MayTakeText(SemanticNode node)
    {
        if (node.Role is null)
        {
            return false;
        }

        if (TextInputRoles.Contains(node.Role))
        {
            return true;
        }

        if (node.Role != "other")
        {
            return false;
        }

        return node.Value is not null
            || (
                node.Children is { Count: > 0 } children
                && children.All(child => child.Role == "text" && child.Children is null or { Count: 0 })
            );
    }

    /// <summary>
    /// Upstream's <c>nodeAttributes</c>: what <c>getAttribute</c> reads on a device node, under the names an Appium suite asks for.
    /// <c>label</c> is the accessibility label: on iOS the label, on Android the content description, else the node's text. An Android
    /// field showing only its hint has no <c>text</c> and gets no <c>label</c>; an empty described field has <c>text: ""</c> and keeps
    /// <c>label</c> and <c>content-desc</c>. <c>resource-id</c> is the test id. <c>class</c> is the Android class, or the iOS element type
    /// without its <c>XCUIElementType</c> prefix. <c>content-desc</c> is Android only. Empty when the node carries none of them.
    /// </summary>
    private static IReadOnlyDictionary<string, string> NodeAttributes(
        RawNode source,
        bool android,
        string? identifier,
        string? placeholder
    )
    {
        var description = NonEmpty(source.ContentDescription);
        var descriptionOnly = source.Text == "" ? NonEmpty(source.Label) : null;
        var contentDescription = android ? (description ?? descriptionOnly) : null;
        var ownText = source.HintShowing == true ? null : NonEmpty(source.Label);
        var attributes = new Dictionary<string, string>(StringComparer.Ordinal);
        Add("label", android ? (contentDescription ?? ownText) : NonEmpty(source.Label));
        Add("resource-id", identifier);
        Add("class", NonEmpty(source.Type is null ? null : ElementType(source.Type)));
        Add("content-desc", contentDescription);
        Add("placeholder", placeholder);
        return attributes;

        void Add(string name, string? value)
        {
            if (value is not null)
            {
                attributes[name] = value;
            }
        }
    }

    /// <summary>The string itself, or null for an absent or empty one.</summary>
    private static string? NonEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;

    /// <summary>
    /// A node the platform reports as editable takes typed text whatever its class, so a custom input view,
    /// or a class the maps do not know, is a <c>textbox</c> rather than its verbatim kind; a role that
    /// already takes text is kept. The flag outranks a control role too: Android sets it from
    /// <c>TextView.isTextEditable()</c>, so a <c>Button</c> reporting it is a text view configured for
    /// input, and typed text and secrets have to reach it.
    /// </summary>
    /// <summary>
    /// A text field's read-only state, where the platform says whether it takes text: Android's <c>TextView.isTextEditable()</c>. iOS has
    /// no such fact: agent-device fills in <c>editable: true</c> for every text field and text view from its element type, so an iOS node
    /// carries no state rather than call a read-only text view editable. agent-device leaves the flag out where it does not know, and so
    /// does the node. A combobox is editable only when the platform says it takes text; a picker that takes none is not read-only, so it
    /// gets no state (upstream's <c>readOnlyState</c>).
    /// </summary>
    private static bool? ReadOnlyState(string? role, bool? editable, bool android)
    {
        if (!android || editable is not { } takesText)
        {
            return null;
        }

        return role switch
        {
            "combobox" => takesText ? false : null,
            "textbox" or "searchbox" => !takesText,
            _ => null,
        };
    }

    private static string? EditableRole(string? role, bool? editable)
    {
        if (editable != true)
        {
            return role;
        }

        return role is not null && TextInputRoles.Contains(role) ? role : "textbox";
    }

    private static bool? CheckedOf(string? role, string? value)
    {
        if (role is null || !CheckableRoles.Contains(role) || value is null)
        {
            return null;
        }

        var lowered = value.Trim().ToLowerInvariant();
        if (CheckedValues.Contains(lowered))
        {
            return true;
        }

        return UncheckedValues.Contains(lowered) ? false : null;
    }

    private static string StripRef(string? reference) =>
        reference is null ? ""
        : reference.StartsWith('@') ? reference[1..]
        : reference;

    /// <summary>
    /// Parent position of every raw node. <c>parentIndex</c> is authoritative when it names a node in the
    /// list; otherwise <c>depth</c> reconstructs nesting from the document order agent-device emits; a node
    /// with neither is a root.
    /// </summary>
    private static List<int?> ParentPositions(IReadOnlyList<RawNode> raw)
    {
        var byIndex = new Dictionary<int, int>();
        for (var position = 0; position < raw.Count; position++)
        {
            if (raw[position].Index is { } index)
            {
                byIndex[index] = position;
            }
        }

        var lastAtDepth = new List<int?>();
        var parents = new List<int?>(raw.Count);
        for (var position = 0; position < raw.Count; position++)
        {
            var node = raw[position];
            int? parent = null;
            if (
                node.ParentIndex is >= 0 and var parentIndex
                && byIndex.TryGetValue(parentIndex, out var resolved)
                && resolved < position
            )
            {
                parent = resolved;
            }

            if (parent is null && node.Depth is > 0 and var above)
            {
                parent = above - 1 < lastAtDepth.Count ? lastAtDepth[above - 1] : null;
            }

            if (node.Depth is { } depth)
            {
                while (lastAtDepth.Count <= depth)
                {
                    lastAtDepth.Add(null);
                }

                lastAtDepth[depth] = position;
                lastAtDepth.RemoveRange(depth + 1, lastAtDepth.Count - depth - 1);
            }

            parents.Add(parent);
        }

        return parents;
    }

    /// <summary>
    /// Whether a top-level element is one of Android's system bars: the status bar along the top edge
    /// (clock, signal, battery) or the three-button navigation bar along the bottom, each a window of
    /// <c>com.android.systemui</c>. Neither belongs to the app under test, and what they show follows the
    /// device's clock and radio: an end anchor on "T-Mobile, three bars" handed every replay of a recording
    /// off to the model once the emulator read "signal full". The notification shade, quick settings, and a
    /// system dialog are systemui windows too, but they cover the screen instead of hugging an edge, and
    /// stay. So does a heads-up notification or any other compact systemui popup: a bar spans the screen
    /// edge to edge, a popup sits inset from the sides, and its controls are worth acting on.
    /// <para>
    /// agent-device 0.21.15 reports the status bar's icons (clock, signal, battery, a notification icon) as
    /// top-level nodes of their own rather than children of one bar, so a narrow systemui node lying wholly
    /// inside the edge band, built only of text, images, and layouts, is the bar too. A popup is wide or
    /// holds a control, and stays.
    /// </para>
    /// </summary>
    private static bool IsSystemBar(RawNode node, ViewportSize? screen, Func<bool> displayOnly)
    {
        if (node.BundleId != SystemUiPackage || node.Rect is not { } rect || screen is not { } size)
        {
            return false;
        }

        var band = size.Height * StatusIconBandShare;
        var inEdgeBand = rect.Y + rect.Height <= band || rect.Y >= size.Height - band;
        if (inEdgeBand && rect.Width < size.Width * StatusIconMaxWidthShare && displayOnly())
        {
            return true;
        }

        if (rect.Height >= size.Height * SystemBarMaxShare || rect.Width < size.Width * SystemBarMinWidthShare)
        {
            return false;
        }

        // After agent-device's dp conversion, an edge-to-edge bar can end a floating-point rounding error short of the screen height.
        return rect.Y <= 0 || rect.Y + rect.Height >= size.Height - 1e-6;
    }

    /// <summary>Quotes one selector term value the way agent-device's parser reads it back.</summary>
    private static string QuoteTerm(string value) =>
        QuotedTermCharacters().IsMatch(value) ? JsonText.Quote(value) : value;

    [GeneratedRegex("([a-z0-9])([A-Z])")]
    private static partial Regex WordBoundary();

    [GeneratedRegex("^XCUIElementType(?=[A-Z])")]
    private static partial Regex XcuiElementTypePrefix();

    [GeneratedRegex(@"[\s_]+")]
    private static partial Regex Separators();

    [GeneratedRegex("[\\s\"]")]
    private static partial Regex QuotedTermCharacters();

    /// <summary>The states React Native spelled into an iOS accessibility value.</summary>
    private sealed record SpelledStates(bool? Checked = null, bool? Expanded = null);

    /// <summary>What React Native spelled into an iOS accessibility value.</summary>
    private sealed record SpelledValue(string Role, SpelledStates States, string? Value);

    private sealed record Folded(string Label, string Placeholder, int Child);
}
