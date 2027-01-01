// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using Point = E2E.MobileExperimental.Core.Point;
using Rect = E2E.MobileExperimental.Core.Rect;
using ViewportSize = E2E.MobileExperimental.Core.ViewportSize;

namespace E2E.MobileExperimental;

/// <summary>One node of a read screen, beside what the platform reported. Upstream's <c>ProjectedNode</c>.</summary>
internal sealed class ProjectedNode(string id, string kind, RawNode raw, ProjectedNode? parent, bool onKeyboard)
{
    public string Id { get; } = id;

    public string Kind { get; } = kind;

    public RawNode Raw { get; } = raw;

    public ProjectedNode? Parent { get; } = parent;

    public bool OnKeyboard { get; } = onKeyboard;

    public bool BehindKeyboard { get; set; }

    /// <summary>Set once the node's children are projected.</summary>
    public SemanticNode Node { get; set; } = null!;
}

/// <summary>Upstream's <c>ProjectedSnapshot</c>.</summary>
internal record ProjectedSnapshot(
    IReadOnlyList<SemanticNode> Roots,
    IReadOnlyList<ProjectedNode> Index,
    ViewportSize Viewport
);

/// <summary>Upstream's <c>nodes.ts</c>.</summary>
internal static partial class Nodes
{
    public const string RootId = "root";

    public const string FloatingTab = "_UIFloatingTabBarItemCell";

    public const string FloatingTabBar = "_UIFloatingTabBar";

    private const string SecureKind = "secure-text-field";

    private const string AndroidCloseApp = "android:id/aerr_close";

    private const string AndroidWaitForApp = "android:id/aerr_wait";

    private const string HorizontalScrollKind = "horizontal-scroll-view";

    private const int KindCacheLimit = 1024;

    private const string SystemUiPackage = "com.android.systemui";

    private const double SystemBarMaxShare = 0.25;

    private const double SystemBarMinWidthShare = 0.9;

    private const double StatusIconBandShare = 0.08;

    private const double StatusIconMaxWidthShare = 0.5;

    private static readonly Dictionary<string, string> s_roleMap = new(StringComparer.Ordinal)
    {
        ["pop-up-button"] = "button",
        ["text-field"] = "textbox",
        ["search-field"] = "textbox",
        ["text-view"] = "textbox",
        ["secure-text-field"] = "textbox",
        ["toggle"] = "switch",
        ["check-box"] = "checkbox",
        ["static-text"] = "text",
        ["cell"] = "listitem",
        ["tab-bar"] = "tablist",
        ["tab-group"] = "tablist",
        ["segmented-control"] = "tablist",
        ["menu-bar"] = "menubar",
        ["menu-item"] = "menuitem",
        ["menu-bar-item"] = "menuitem",
        ["menu-button"] = "menuitem",
        ["radio-group"] = "radiogroup",
        ["radio-button"] = "radio",
        ["stepper"] = "spinbutton",
        ["table-row"] = "row",
        ["sheet"] = "dialog",
        ["navigation-bar"] = "navigation",
        ["activity-indicator"] = "status",
        ["progress-indicator"] = "progressbar",
    };

    private static readonly HashSet<string> s_textInputRoles = ["textbox", "searchbox", "combobox"];

    private static readonly HashSet<string> s_fieldRoles = ["textbox", "searchbox"];

    private static readonly HashSet<string> s_checkableRoles = ["switch", "checkbox"];

    private static readonly HashSet<string> s_checkedValues = ["1", "on", "true", "checked", "selected"];

    private static readonly HashSet<string> s_uncheckedValues = ["0", "off", "false", "unchecked"];

    private static readonly Dictionary<string, string> s_reactNativeRoleDescriptions = new(StringComparer.Ordinal)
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

    private static readonly HashSet<string> s_reactNativeStateWords = ["checked", "unchecked", "expanded", "collapsed"];

    private static readonly HashSet<string> s_reactNativeLooseStateWords = ["mixed", "busy"];

    private static readonly Dictionary<string, string> s_androidRoleMap = new(StringComparer.Ordinal)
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
        ["abs-list-view"] = "list",
        ["grid-view"] = "list",
        ["scroll-view"] = "group",
        ["view-group"] = "group",
        ["view"] = "group",
        ["compose-view"] = "group",
        ["view-factory-holder"] = "group",
        ["card-view"] = "group",
    };

    private static readonly string[] s_androidTitleIds = [":id/collapsing_toolbar", ":id/action_bar", ":id/toolbar"];

    private static readonly ConcurrentDictionary<string, string> s_normalizedKinds = new(StringComparer.Ordinal);

    private static readonly HashSet<string> s_tabContainerKinds = ["tab-bar", "segmented-control"];

    private static readonly HashSet<string> s_statusIconKinds =
    [
        "text-view",
        "image-view",
        "frame-layout",
        "linear-layout",
        "view",
        "view-group",
    ];

    private static readonly HashSet<string> s_scrollKinds =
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

    private static readonly HashSet<string> s_verticalScrollKinds =
    [
        "nested-scroll-view",
        "table",
        "list-view",
        "abs-list-view",
        "grid-view",
    ];

    public static bool MayTakeText(SemanticNode node)
    {
        if (node.Role is null)
        {
            return false;
        }

        if (s_textInputRoles.Contains(node.Role))
        {
            return true;
        }

        if (node.Role != "other")
        {
            return false;
        }

        if (node.Value is not null)
        {
            return true;
        }

        var children = node.Children ?? [];
        return children.Count > 0 && children.All(child => child.Role == "text" && child.Children is null);
    }

    /// <summary>Upstream's <c>showsCrashDialog</c>: a set of nodes holds the Android crash dialog of an app, without the wait-for-app one.</summary>
    public static bool ShowsCrashDialog(IReadOnlyList<RawNode> nodes) =>
        nodes.Any(node => node.Identifier == AndroidCloseApp)
        && !nodes.Any(node => node.Identifier == AndroidWaitForApp);

    private static readonly HashSet<string> s_singleLineKinds =
    [
        "text-field",
        "textfield",
        "search-field",
        "secure-text-field",
        "securetextfield",
    ];

    /// <summary>Upstream's <c>holdsOneLine</c>: a node whose single-line field kinds would press Return for a line break.</summary>
    public static bool HoldsOneLine(ProjectedNode entry) => s_singleLineKinds.Contains(entry.Kind);

    public static SemanticNode WithEmptyState(SemanticNode node) =>
        node.States?.Secure == true
            ? node
            : node with
            {
                States = (node.States ?? new SemanticNodeStates()) with { Empty = !HoldsContent(node) },
            };

    /// <summary>Upstream's <c>rectOf</c>: a frame that is all zero is none.</summary>
    public static Rect? RectOf(RawNode raw)
    {
        var rect = raw.Rect;
        return rect is { X: 0, Y: 0, Width: 0, Height: 0 } ? null : rect;
    }

    /// <summary>.NET-only: a semantic node's box as the core's <see cref="Rect"/>.</summary>
    public static Rect? RectOf(SemanticNode node) =>
        node.Rect is { } box ? new Rect(box.X, box.Y, box.Width, box.Height) : null;

    public static bool KeyboardOnScreen(IReadOnlyList<RawNode> nodes, ViewportSize screen) =>
        DrawnKeyboard(nodes, screen).Count > 0;

    public static Rect? KeyboardBand(IReadOnlyList<RawNode> nodes, ViewportSize screen)
    {
        var drawn = DrawnKeyboard(nodes, screen);
        if (drawn.Count == 0)
        {
            return null;
        }

        var x = drawn.Min(rect => rect.X);
        var y = drawn.Min(rect => rect.Y);
        var right = drawn.Max(rect => rect.X + rect.Width);
        var bottom = Math.Max(screen.Height, drawn.Max(rect => rect.Y + rect.Height));
        return new Rect(x, y, right - x, bottom - y);
    }

    public static ProjectedNode? MenuTriggerOf(ProjectedNode entry, IReadOnlyList<ProjectedNode> index) =>
        entry.Kind != "pop-up-button"
            ? null
            : index.FirstOrDefault(candidate =>
                candidate.Parent == entry
                && IsMenuTrigger(candidate.Raw, candidate.Parent)
                && !candidate.Raw.Invisible
                && candidate.Raw.Rect.Width > 0
                && candidate.Raw.Rect.Height > 0
            );

    public static ProjectedSnapshot ProjectSnapshot(
        IReadOnlyList<RawNode> raw,
        Func<string> mintId,
        ViewportSize viewport,
        Rect? keyboard = null
    )
    {
        ArgumentNullException.ThrowIfNull(raw);
        ArgumentNullException.ThrowIfNull(mintId);
        var parents = ParentPositions(raw);
        var echoes = EchoedLinks(raw, parents);
        var echoedTexts = echoes.Values.ToHashSet();
        var children = new Dictionary<int, List<int>>();
        var roots = new List<int>();
        for (var position = 0; position < parents.Length; position++)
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

        var index = new List<ProjectedNode>();

        SemanticNode Build(int position, ProjectedNode? parent, bool parentOnKeyboard)
        {
            var source = raw[position];
            var id = mintId();
            var kind = KindOf(source);
            var onKeyboard = parentOnKeyboard || source.OnKeyboard;
            var rect = RectOf(source);
            var android = IsAndroidClass(source.Role);
            var spelled = android || kind != "other" ? null : ReactNativeValue(source);
            var nativeRole = IsMenuTrigger(source, parent)
                ? "group"
                : RoleOf(kind, android, source.Subrole, ContainerKind(parent));
            var role = EditableRole(
                DescribedRole(source, echoedTexts.Contains(position)) ?? nativeRole,
                source.Editable
            );
            var editable = source.Editable == true || (role is not null && s_textInputRoles.Contains(role));
            var fieldValue = spelled is null ? source.Value : spelled.Value.Value;
            var value = source.HintShowing ? "" : fieldValue;
            var secure = kind == SecureKind || source.Secure;
            bool? isChecked = source.Checked switch
            {
                Checked.Mixed => null,
                Checked.True => true,
                Checked.False => false,
                _ => CheckedOf(role, value),
            };
            var identifier = NonEmpty(source.Identifier);
            var kids = children.TryGetValue(position, out var found) ? found : [];
            var blank = editable && !secure && string.IsNullOrEmpty(value) && NonEmpty(source.Placeholder) is null;
            var folded = !android && blank ? FoldedPlaceholder(source, kids, raw, children) : null;
            var label = folded is null ? NonEmpty(source.Label) : folded.Value.Label;
            var name = NonEmpty(source.ContentDescription) ?? label;
            var placeholder = folded?.Placeholder ?? NonEmpty(source.Placeholder);
            var attributes = NodeAttributes(source, android, identifier, placeholder);
            var entry = new ProjectedNode(id, kind, source, parent, onKeyboard);
            index.Add(entry);
            var childNodes = kids.Where(child => child != folded?.Child)
                .Select(child => Build(child, entry, onKeyboard))
                .ToList();
            entry.BehindKeyboard =
                !onKeyboard
                && !source.Focused
                && IsBehind(keyboard, rect, viewport, android)
                && childNodes.All(child => child.States?.Hidden == true);
            var disabled =
                !source.Enabled || (echoes.TryGetValue(position, out var echoedText) && !raw[echoedText].Enabled);
            var states = new SemanticNodeStates(
                Secure: secure ? true : null,
                Hidden: source.Invisible || entry.BehindKeyboard ? true : null,
                Checked: isChecked,
                Disabled: disabled ? true : null,
                Selected: source.Selected ? true : null,
                Expanded: spelled?.Expanded,
                Focused: source.Focused ? true : null,
                Readonly: ReadOnlyState(role, source.Editable, android)
            );
            var echoesLabel = android && !editable && value == source.Label;
            entry.Node = new SemanticNode(
                new NodeRef(id, ""),
                Role: role,
                Name: name,
                Children: childNodes.Count > 0 ? childNodes : null,
                States: states == new SemanticNodeStates() ? null : states,
                Text: label,
                Value: !secure && !string.IsNullOrEmpty(value) && !echoesLabel ? value : null,
                TestId: identifier,
                InputPurpose: secure ? "password" : null,
                Attributes: attributes,
                Rect: rect is { } box ? new BoundingBox(box.X, box.Y, box.Width, box.Height) : null,
                Selector: identifier is null ? null : $"id={QuoteTerm(identifier)}"
            );
            return entry.Node;
        }

        bool DisplayOnly(int position)
        {
            var node = raw[position];
            if (node.Editable == true || !s_statusIconKinds.Contains(KindOf(node)))
            {
                return false;
            }

            return !children.TryGetValue(position, out var kids) || kids.TrueForAll(DisplayOnly);
        }

        var rootNodes = roots
            .Where(position => !IsSystemBar(raw[position], viewport, () => DisplayOnly(position)))
            .Select(position => Build(position, null, false))
            .ToList();
        return new ProjectedSnapshot(rootNodes, index, viewport);
    }

    public static SemanticNode ScreenRoot(IReadOnlyList<SemanticNode> roots, ViewportSize viewport) =>
        new(
            new NodeRef(RootId, ""),
            Role: "screen",
            Children: roots.Count == 0 ? null : roots,
            Rect: new BoundingBox(0, 0, viewport.Width, viewport.Height)
        );

    public static string? ScreenTitle(ProjectedSnapshot snapshot)
    {
        var index = snapshot.Index;
        static string? TextOf(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
        static bool IsText(ProjectedNode entry) => entry.Node.Role is "text" or "heading";
        var bar = index.FirstOrDefault(entry => entry.Kind == "navigation-bar")
            ?? index.FirstOrDefault(entry =>
                s_androidTitleIds.Any(suffix =>
                    entry.Raw.Identifier?.EndsWith(suffix, StringComparison.Ordinal) == true
                )
            );
        if (bar is null)
        {
            return null;
        }

        if (bar.Kind == "navigation-bar")
        {
            var identifier = TextOf(bar.Raw.Identifier);
            var shown =
                identifier is not null
                && index.Any(entry => IsText(entry) && entry.Raw.Label == identifier && IsWithin(entry, bar));
            return shown ? identifier : null;
        }

        return TextOf(bar.Raw.Label)
            ?? index
                .FirstOrDefault(entry => IsText(entry) && TextOf(entry.Raw.Label) is not null && IsWithin(entry, bar))
                ?.Raw.Label;
    }

    public static bool IsWithin(ProjectedNode entry, ProjectedNode ancestor)
    {
        for (var current = entry.Parent; current is not null; current = current.Parent)
        {
            if (current == ancestor)
            {
                return true;
            }
        }

        return false;
    }

    public static ScrollBox? ScrollBoxOf(ProjectedNode? entry)
    {
        for (var current = entry; current is not null; current = current.Parent)
        {
            var box = current.Kind == HorizontalScrollKind ? null : ScrollBoxFor(current);
            if (box is not null)
            {
                return box;
            }
        }

        return null;
    }

    public static ProjectedNode? ScrollerBeside(Point point, ProjectedNode entry)
    {
        for (var current = entry.Parent; current is not null; current = current.Parent)
        {
            var box = ScrollsSideways(current) ? ScrollBoxFor(current) : null;
            if (
                box is not null
                && !Support.Contains(box.Rect, point)
                && Support.Contains(box.Rect, point with { X = box.Rect.X })
            )
            {
                return current;
            }
        }

        return null;
    }

    public static bool IsScrolledAway(Point point, ProjectedNode entry)
    {
        for (var current = entry.Parent; current is not null; current = current.Parent)
        {
            var box = ScrollBoxFor(current);
            if (box is not null && !Support.Contains(box.Rect, point))
            {
                return true;
            }
        }

        return false;
    }

    public static ScrollBox? ScrollBoxAt(IReadOnlyList<ProjectedNode> index, Point point, ScrollDirection direction)
    {
        var vertical = direction is ScrollDirection.Up or ScrollDirection.Down;
        ScrollBox? found = null;
        foreach (var entry in index)
        {
            var box = vertical && entry.Kind == HorizontalScrollKind ? null : ScrollBoxFor(entry);
            if (
                box is not null
                && Support.Contains(box.Rect, point)
                && (found is null || box.Rect.Width * box.Rect.Height < found.Rect.Width * found.Rect.Height)
            )
            {
                found = box;
            }
        }

        return found;
    }

    private static bool HoldsContent(SemanticNode node)
    {
        if (node.States?.Secure == true)
        {
            return false;
        }

        if (node.Role is not null && s_fieldRoles.Contains(node.Role))
        {
            return !string.IsNullOrEmpty(node.Value);
        }

        return !string.IsNullOrWhiteSpace(node.Text)
            || !string.IsNullOrWhiteSpace(node.Value)
            || (node.Children ?? []).Any(HoldsContent);
    }

    private static List<Rect> DrawnKeyboard(IReadOnlyList<RawNode> nodes, ViewportSize screen) =>
        [
            .. nodes
                .Where(node =>
                {
                    var rect = node.Rect;
                    return node.OnKeyboard
                        && !node.Invisible
                        && rect.Width > 0
                        && rect.Height > 0
                        && rect.X < screen.Width
                        && rect.X + rect.Width > 0
                        && rect.Y < screen.Height
                        && rect.Y + rect.Height > 0;
                })
                .Select(node => node.Rect),
        ];

    private static (bool? Expanded, string? Value)? ReactNativeValue(RawNode node)
    {
        if (node.RoleDescription is null || node.Value is null)
        {
            return null;
        }

        var words = node.Value.Split(", ").Skip(1).ToList();
        bool? expanded = null;
        var kept = new List<string>();
        while (words.Count > 0)
        {
            var word = words[0];
#pragma warning disable CA1308 // Upstream compares in lower case.
            var state = word.ToLowerInvariant();
#pragma warning restore CA1308
            if (s_reactNativeLooseStateWords.Contains(state))
            {
                kept.Add(word);
            }
            else if (!s_reactNativeStateWords.Contains(state))
            {
                break;
            }
            else if (state is "expanded" or "collapsed")
            {
                expanded = state == "expanded";
            }

            words.RemoveAt(0);
        }

        List<string> rest = [.. kept, .. words];
        return (expanded, rest.Count == 0 ? null : string.Join(", ", rest));
    }

    private static string KindOf(RawNode raw) => NormalizeKind(raw.Role);

    private static bool IsAndroidClass(string role) => role.Contains('.', StringComparison.Ordinal);

    private static string NormalizeKind(string type)
    {
        if (s_normalizedKinds.TryGetValue(type, out var kept))
        {
            return kept;
        }

        var name = type[(type.LastIndexOf('.') + 1)..];
        name = CamelBoundary().Replace(name, "$1-$2");
#pragma warning disable CA1308 // Upstream's kinds are lower case.
        var kind = SpaceOrUnderscore().Replace(name, "-").ToLowerInvariant();
#pragma warning restore CA1308
        if (s_normalizedKinds.Count < KindCacheLimit)
        {
            s_normalizedKinds[type] = kind;
        }

        return kind;
    }

    private static string? RoleOf(string kind, bool android, string? subrole, string? parentKind)
    {
        if (kind.Length == 0)
        {
            return null;
        }

        if (android)
        {
            return s_androidRoleMap.TryGetValue(kind, out var mapped) ? mapped
                : kind.EndsWith("layout", StringComparison.Ordinal) ? "group"
                : kind;
        }

        if (subrole == FloatingTab)
        {
            return "tab";
        }

        if (subrole == FloatingTabBar)
        {
            return "tablist";
        }

        if (kind == "button" && parentKind is not null && s_tabContainerKinds.Contains(parentKind))
        {
            return "tab";
        }

        return s_roleMap.GetValueOrDefault(kind, kind);
    }

    private static string? ContainerKind(ProjectedNode? parent)
    {
        var node = parent;
        while (node?.Kind == "other")
        {
            node = node.Parent;
        }

        return node?.Kind;
    }

    private static string? DescribedRole(RawNode source, bool echoesLink)
    {
        if (source.Heading)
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

#pragma warning disable CA1308 // Upstream's table is lower case.
        return s_reactNativeRoleDescriptions.GetValueOrDefault(source.RoleDescription.ToLowerInvariant());
#pragma warning restore CA1308
    }

    private static bool DescribesLink(RawNode node) =>
        string.Equals(node.RoleDescription, "link", StringComparison.OrdinalIgnoreCase);

    private static Dictionary<int, int> EchoedLinks(IReadOnlyList<RawNode> raw, int?[] parents)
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

    private static string? RawName(RawNode node) => NonEmpty(node.ContentDescription) ?? NonEmpty(node.Label);

    private static bool IsMenuTrigger(RawNode node, ProjectedNode? parent) =>
        parent?.Kind == "pop-up-button"
        && KindOf(node) == "button"
        && RawName(node) is null
        && NonEmpty(node.Identifier) is null;

    private static (string Label, string Placeholder, int Child)? FoldedPlaceholder(
        RawNode source,
        List<int> kids,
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

        return (label[..^(placeholder.Length + 2)], placeholder, child);
    }

    private static string? NonEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;

    private static Dictionary<string, string>? NodeAttributes(
        RawNode source,
        bool android,
        string? identifier,
        string? placeholder
    )
    {
        var contentDescription = android ? NonEmpty(source.ContentDescription) : null;
        var ownText = source.HintShowing ? null : NonEmpty(source.Label);
        var label = android ? contentDescription ?? ownText : NonEmpty(source.Label);
        var type = NonEmpty(source.Role);
        var attributes = new Dictionary<string, string>(StringComparer.Ordinal);
        if (label is not null)
        {
            attributes["label"] = label;
        }

        if (identifier is not null)
        {
            attributes["resource-id"] = identifier;
        }

        if (type is not null)
        {
            attributes["class"] = type;
        }

        if (contentDescription is not null)
        {
            attributes["content-desc"] = contentDescription;
        }

        if (placeholder is not null)
        {
            attributes["placeholder"] = placeholder;
        }

        return attributes.Count == 0 ? null : attributes;
    }

    private static string? EditableRole(string? role, bool? editable)
    {
        if (editable != true)
        {
            return role;
        }

        return role is not null && s_textInputRoles.Contains(role) ? role : "textbox";
    }

    private static bool? ReadOnlyState(string? role, bool? editable, bool android)
    {
        if (!android || editable is null)
        {
            return null;
        }

        if (role == "combobox")
        {
            return editable.Value ? false : null;
        }

        return role is "textbox" or "searchbox" ? !editable.Value : null;
    }

    private static bool? CheckedOf(string? role, string? value)
    {
        if (role is null || !s_checkableRoles.Contains(role) || value is null)
        {
            return null;
        }

#pragma warning disable CA1308 // Upstream's table is lower case.
        var lowered = value.Trim().ToLowerInvariant();
#pragma warning restore CA1308
        if (s_checkedValues.Contains(lowered))
        {
            return true;
        }

        return s_uncheckedValues.Contains(lowered) ? false : null;
    }

    private static int?[] ParentPositions(IReadOnlyList<RawNode> raw)
    {
        var open = new Stack<int>();
        var parents = new int?[raw.Count];
        for (var position = 0; position < raw.Count; position++)
        {
            var depth = raw[position].Depth;
            while (open.Count > 0 && raw[open.Peek()].Depth >= depth)
            {
                open.Pop();
            }

            parents[position] = open.Count > 0 ? open.Peek() : null;
            open.Push(position);
        }

        return parents;
    }

    private static bool IsSystemBar(RawNode node, ViewportSize screen, Func<bool> displayOnly)
    {
        if (node.BundleId != SystemUiPackage || RectOf(node) is not { } rect)
        {
            return false;
        }

        var (_, y, width, height) = rect;
        var band = screen.Height * StatusIconBandShare;
        var inEdgeBand = y + height <= band || y >= screen.Height - band;
        if (inEdgeBand && width < screen.Width * StatusIconMaxWidthShare && displayOnly())
        {
            return true;
        }

        if (height >= screen.Height * SystemBarMaxShare || width < screen.Width * SystemBarMinWidthShare)
        {
            return false;
        }

        return y <= 0 || y + height >= screen.Height - 1e-6;
    }

    private static bool IsBehind(Rect? keyboard, Rect? rect, ViewportSize screen, bool android)
    {
        if (keyboard is not { } band || rect is not { } box)
        {
            return false;
        }

        if (android)
        {
            return Support.Contains(band, Support.CentreOf(box));
        }

        var start = new Point(Math.Max(box.X, 0), Math.Max(box.Y, 0));
        var end = new Point(Math.Min(box.X + box.Width, screen.Width), Math.Min(box.Y + box.Height, screen.Height));
        return start.X < end.X && start.Y < end.Y && Support.Contains(band, start) && Support.Contains(band, end);
    }

    private static string QuoteTerm(string value) => NeedsQuotes().IsMatch(value) ? LocatorExpect.Quote(value) : value;

    private static bool ScrollsSideways(ProjectedNode entry)
    {
        if (entry.Kind == HorizontalScrollKind)
        {
            return true;
        }

        if (s_verticalScrollKinds.Contains(entry.Kind))
        {
            return false;
        }

        var raw = entry.Raw;
        return !IsAndroidClass(raw.Role) || (entry.Kind != "scroll-view" && !raw.HiddenAbove && !raw.HiddenBelow);
    }

    // Upstream's `scrollBox`.
    private static ScrollBox? ScrollBoxFor(ProjectedNode entry)
    {
        var scrolls = s_scrollKinds.Contains(entry.Kind) || entry.Raw.Scrollable;
        if (!scrolls || entry.Node.States?.Hidden == true)
        {
            return null;
        }

        return RectOf(entry.Node) is { Width: > 0, Height: > 0 } rect
            ? new ScrollBox(rect, entry.Raw.HiddenAbove, entry.Raw.HiddenBelow, entry.Raw.Hittable)
            : null;
    }

    [GeneratedRegex("([a-z0-9])([A-Z])")]
    private static partial Regex CamelBoundary();

    [GeneratedRegex(@"[\s_]+")]
    private static partial Regex SpaceOrUnderscore();

    [GeneratedRegex("""[\s"'|\\]""")]
    private static partial Regex NeedsQuotes();
}
