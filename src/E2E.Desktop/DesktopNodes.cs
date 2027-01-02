// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Desktop;

/// <summary>What an action needs to know about a node, kept beside the node the harness sees. Upstream's <c>NodeBinding</c>.</summary>
public sealed record NodeBinding
{
    public required string Id { get; init; }

    /// <summary>The driver's snapshot-qualified ref (<c>@s8f3k2p9:e3</c>); null for a node it gives none, such as static text.</summary>
    public string? Ref { get; init; }

    public string? Role { get; init; }

    public string? Name { get; init; }

    public required NodeStates States { get; init; }

    /// <summary>The actions the driver says the element takes (<c>Click</c>, <c>SetValue</c>, <c>Expand</c>, ...).</summary>
    public required IReadOnlyList<string> Actions { get; init; }

    /// <summary>The window the snapshot read the node in.</summary>
    public string? WindowId { get; init; }

    /// <summary>The node's box in the window, which finds it again where its id cannot (a look-alike's).</summary>
    public Rect? Rect { get; init; }

    /// <summary>
    /// Whether the id comes from the node's identity and every ancestor's, and so names it in the next snapshot too; a look-alike's, or one inside
    /// a look-alike, is new in every snapshot.
    /// </summary>
    public bool Stable { get; init; }

    /// <summary>
    /// How many look-alikes the node and each of its ancestors have among their siblings, root first (<c>/1/2/1</c>): a look-alike found again by
    /// its role and place is the same one only if no twin around it came or went.
    /// </summary>
    public required string Likeness { get; init; }

    /// <summary>The developer id (<c>AXIdentifier</c>), which a look-alike found again by its place must still carry.</summary>
    public string? TestId { get; init; }

    /// <summary>Read with <c>-i</c>, whose ids and look-alike counts a check of the same control must read the same way to compare.</summary>
    public bool Interactive { get; init; }

    /// <summary>Read with the out-of-view items of long lists listed (a locator's read), which a check of the same control must read the same way to compare.</summary>
    public bool OffscreenItems { get; init; }

    /// <summary>
    /// Hidden only because a scroll area holds it out of view, which a scroll into view can undo; one in a minimized window, under a hidden
    /// ancestor, or with no size stays hidden whatever scrolls.
    /// </summary>
    public bool ScrolledOut { get; init; }
}

/// <summary>The first scrollable node along each axis, which the observation root's swipe in that direction scrolls.</summary>
public sealed record ScrollTargets(string? Vertical, string? Horizontal);

/// <summary>A snapshot as the engine keeps it: the tree the harness sees, and a binding for every node in it. Upstream's <c>ProjectedScreen</c>.</summary>
public sealed record ProjectedScreen
{
    public required SemanticNode Root { get; init; }

    public required IReadOnlyDictionary<string, NodeBinding> Bindings { get; init; }

    /// <summary>The ids of <see cref="Bindings"/> in the order the nodes were projected, which a dictionary does not keep (.NET-only: a JavaScript Map does).</summary>
    public required IReadOnlyList<string> BindingOrder { get; init; }

    /// <summary>The window, in screen points: the viewport every node's rect is measured from.</summary>
    public required Rect Window { get; init; }

    public required double ViewportWidth { get; init; }

    public required double ViewportHeight { get; init; }

    public bool Truncated { get; init; }

    /// <summary>A long list in the window lists only some of its items: the rest lie out of view, so the read still holds everything the window shows.</summary>
    public bool Elided { get; init; }

    /// <summary>
    /// The read was cut short by its deadline, a stall, or the node budget (<c>complete: false</c>, <c>truncated</c>), which the next read may not be; a
    /// tree cut only at its depth limit is cut the same way every time.
    /// </summary>
    public bool CutShort { get; init; }

    /// <summary>The deadline stopped the read: the caller's time ran out before the window was read whole.</summary>
    public bool TimedOut { get; init; }

    /// <summary>The app did not answer for the window itself (<c>root_unread</c>).</summary>
    public bool RootUnread { get; init; }

    public string? WindowId { get; init; }

    /// <summary>Set by the surface: the sheet on the window that held its focus when the window was read (see <c>SheetKey</c>).</summary>
    public string? Sheet { get; init; }

    public string? Title { get; init; }

    public ScrollTargets? ScrollTargets { get; init; }
}

/// <summary>What <see cref="DesktopNodes.ProjectSnapshot"/> takes beside the snapshot. Upstream's options bag of <c>projectSnapshot</c>.</summary>
public sealed record ProjectionOptions
{
    /// <summary>Every node of a minimized window is hidden: accessibility still reads its controls, but nothing of it is on screen.</summary>
    public bool Minimized { get; init; }

    /// <summary>Marks the bindings of a read the driver pruned, whose tree, and so whose ids and look-alike counts, differ from a whole read's.</summary>
    public bool Interactive { get; init; }

    /// <summary>Marks the bindings of a read that listed the items of long lists out of view, which an observation leaves out.</summary>
    public bool OffscreenItems { get; init; }

    /// <summary>Hears each identity a look-alike sibling made shared, for a caller that must retire it.</summary>
    public Action<string>? OnLookAlike { get; init; }

    /// <summary>Looks up the id an identity held before, without handing one out.</summary>
    public Func<string, string?>? PriorIdOf { get; init; }

    /// <summary>
    /// The point every rect is measured from, where it is not the tree's own root: the window a read of the status items is shown beside.
    /// </summary>
    public Rect? Origin { get; init; }
}

/// <summary>
/// The native driver's snapshot tree projected onto the contract's semantic nodes. The driver speaks one closed role and state vocabulary (the one
/// agent-desktop defined, which the engine was first built on); this maps it onto the ARIA names <c>screen.getByRole</c> and the agent use on every
/// other engine, so <c>getByRole('textbox')</c> means the same field in a browser, on a phone, and in a desktop app. .NET-only holder name
/// (C# has no free functions): upstream's <c>projectSnapshot</c> and its tables in <c>nodes.ts</c>.
/// </summary>
public static partial class DesktopNodes
{
    /// <summary>The observation root's id: one window, the same id across observations, as the contract requires. Upstream's <c>ROOT_ID</c>.</summary>
    public const string RootId = "root";

    /// <summary>The longest accessible name a node carries as its <c>label</c> attribute, far past any control's.</summary>
    private const int MaxLabelChars = 1_000;

    /// <summary>
    /// ARIA's name for each driver role that has one. A role missing here keeps the driver's own token: it is still one closed vocabulary, just not
    /// one a browser shares. Upstream's <c>ROLE_MAP</c>.
    /// </summary>
    private static readonly Dictionary<string, string> RoleMap = new(StringComparer.Ordinal)
    {
        ["alert"] = "alert",
        ["alertdialog"] = "alertdialog",
        ["application"] = "application",
        ["article"] = "article",
        ["banner"] = "banner",
        ["button"] = "button",
        ["cell"] = "cell",
        ["checkbox"] = "checkbox",
        ["column"] = "columnheader",
        ["combobox"] = "combobox",
        ["complementary"] = "complementary",
        ["contentinfo"] = "contentinfo",
        ["definition"] = "definition",
        ["dialog"] = "dialog",
        ["disclosure"] = "button",
        ["document"] = "document",
        ["form"] = "form",
        ["grid"] = "grid",
        ["group"] = "group",
        ["heading"] = "heading",
        ["image"] = "image",
        ["incrementor"] = "spinbutton",
        ["link"] = "link",
        ["list"] = "list",
        ["listbox"] = "listbox",
        ["log"] = "log",
        ["main"] = "main",
        ["marquee"] = "marquee",
        ["math"] = "math",
        ["menu"] = "menu",
        ["menubar"] = "menubar",
        ["menubutton"] = "button",
        ["menuitem"] = "menuitem",
        ["navigation"] = "navigation",
        ["note"] = "note",
        ["option"] = "option",
        ["outline"] = "tree",
        ["paragraph"] = "paragraph",
        ["popover"] = "dialog",
        ["progressbar"] = "progressbar",
        ["radiobutton"] = "radio",
        ["radiogroup"] = "radiogroup",
        ["region"] = "region",
        ["row"] = "row",
        ["scrollbar"] = "scrollbar",
        ["search"] = "search",
        ["separator"] = "separator",
        ["sheet"] = "dialog",
        ["slider"] = "slider",
        ["statictext"] = "text",
        ["status"] = "status",
        ["switch"] = "switch",
        ["tab"] = "tab",
        ["tablist"] = "tablist",
        ["tabpanel"] = "tabpanel",
        ["table"] = "table",
        ["term"] = "term",
        ["textfield"] = "textbox",
        ["timer"] = "timer",
        ["toolbar"] = "toolbar",
        ["tooltip"] = "tooltip",
        ["treeitem"] = "treeitem",
        ["webarea"] = "document",
        ["window"] = "window",
    };

    /// <summary>Roles whose checked state is a fact whenever it is not stated: an unchecked box reports no <c>checked</c>. Upstream's <c>CHECKABLE_ROLES</c>.</summary>
    private static readonly HashSet<string> CheckableRoles = ["checkbox", "switch", "radiobutton"];

    /// <summary>Roles whose name labels what they hold, so it is never their text. Upstream's <c>INPUT_ROLES</c>.</summary>
    private static readonly HashSet<string> InputRoles =
    [
        "textfield",
        "combobox",
        "slider",
        "incrementor",
        "datefield",
        "timefield",
        "colorwell",
    ];

    /// <summary>Roles the driver reads text into <c>value</c>, which the contract calls <c>text</c>. Upstream's <c>TEXT_ROLES</c>.</summary>
    private static readonly HashSet<string> TextRoles = ["statictext", "heading"];

    /// <summary>Roles the driver names by the text inside them when they have no name of their own. Upstream's <c>CONTENT_ROLES</c>.</summary>
    private static readonly HashSet<string> ContentRoles = ["row", "cell", "treeitem", "option", "listitem"];

    /// <summary>Roles of a pane that lays out what it holds. Upstream's <c>LAYOUT_PANE_ROLES</c>.</summary>
    private static readonly HashSet<string> LayoutPaneRoles =
    [
        "scrollarea",
        "splitgroup",
        "tabpanel",
        "region",
        "main",
        "navigation",
        "complementary",
    ];

    /// <summary>Roles that collect items. Upstream's <c>COLLECTION_ROLES</c>.</summary>
    private static readonly HashSet<string> CollectionRoles =
    [
        "outline",
        "table",
        "list",
        "listbox",
        "grid",
        "browser",
        "tablist",
        "menubar",
        "toolbar",
        "menu",
    ];

    /// <summary>The ARIA roles whose text a locator reads from inside them. Upstream's <c>SUBTREE_TEXT_ROLES</c>.</summary>
    private static readonly HashSet<string> SubtreeTextRoles =
    [
        .. ContentRoles
            .Concat(CollectionRoles)
            .Concat(LayoutPaneRoles)
            .Concat(["group", "window", "dialog", "sheet", "popover"])
            .Select(role => RoleMap.GetValueOrDefault(role, role)),
    ];

    /// <summary>The ARIA roles whose text is what they show. Upstream's <c>SHOWN_TEXT_ROLES</c>.</summary>
    private static readonly HashSet<string> ShownTextRoles =
    [
        .. TextRoles.Select(role => RoleMap.GetValueOrDefault(role, role)),
    ];

    private enum Hiding
    {
        None,
        Scrolled,
        Other,
    }

    /// <summary>
    /// A label: a whitespace-only one is no label. Nothing is cut here: <c>locate</c> answers single-node reads, which carry the whole value, and
    /// the harness cuts what it shows the agent.
    /// </summary>
    private static string? Label(string? value) => value is null || value.Trim().Length == 0 ? null : value;

    /// <summary>What a text node shows: its value, which the app may name otherwise (a <c>5</c> named <c>Words</c>). Upstream's <c>shownText</c> (<c>nodes.ts</c>).</summary>
    private static string? ShownText(RawNode node) => Label(node.Value ?? node.Name);

    /// <summary>
    /// A control collapsed to no width or height draws nothing. Only a leaf: a container with no box can still hold drawn children, listed or
    /// cut off at the depth limit. Upstream's <c>collapsed</c>.
    /// </summary>
    private static bool Collapsed(RawNode node) =>
        node.Bounds is { } box
        && (box.Width <= 0 || box.Height <= 0)
        && (node.Children ?? []).Count == 0
        && (node.ChildrenCount ?? 0) == 0
        && (node.Elided ?? 0) == 0;

    /// <summary>Whether a node, and so everything inside it, is off screen by its own account, whatever its ancestors are. Upstream's <c>concealed</c>.</summary>
    private static bool Concealed(RawNode node) =>
        HasState(node, "offscreen") || HasState(node, "hidden") || Collapsed(node);

    /// <summary>
    /// What a row or a cell shows: every text inside it in reading order, joined by spaces, as the driver joins the names of those texts into its
    /// name. The two differ when a text inside has a name of its own, and then the name is not text the row shows. A heading with no text of its
    /// own gives the text inside it. A row on screen shows only the text inside it that is on screen too, so text scrolled out of it is no visible
    /// match through the row; a row that is itself hidden keeps all of it, which is what a query finds it by to scroll to. Null with no text to
    /// show. Upstream's <c>contentText</c>.
    /// </summary>
    private static string? ContentText(RawNode node, bool hidden)
    {
        var texts = new List<string>();

        void Collect(RawNode parent)
        {
            foreach (var child in parent.Children ?? [])
            {
                if (!hidden && Concealed(child))
                {
                    continue;
                }

                var shown = TextRoles.Contains(child.Role) ? ShownText(child) : null;
                if (shown is null)
                {
                    Collect(child);
                }
                else
                {
                    texts.Add(shown.Trim());
                }
            }
        }

        Collect(node);
        return Label(string.Join(' ', texts));
    }

    /// <summary>What a projected node shows by itself: a text field its value, a text its text. Upstream's <c>leafText</c>.</summary>
    private static string? LeafText(SemanticNode node)
    {
        if (node.Role == "textbox")
        {
            return Label(node.Value);
        }

        return node.Role is not null && ShownTextRoles.Contains(node.Role) ? Label(node.Text) : null;
    }

    /// <summary>
    /// A matched container with the text shown inside it as its text: static text, headings, and text field values, not password fields or
    /// hidden nodes, which a node that is itself hidden keeps. With none, and for any other node, the node as it was. Only what a locator
    /// answers reads this way, so <c>getByText</c> matches no container. Upstream's <c>withSubtreeText</c>.
    /// </summary>
    internal static SemanticNode WithSubtreeText(SemanticNode node)
    {
        if (node.Role is null || !SubtreeTextRoles.Contains(node.Role))
        {
            return node;
        }

        var hidden = node.States?.Hidden == true;
        var texts = new List<string>();

        void Collect(SemanticNode parent)
        {
            foreach (var child in parent.Children ?? [])
            {
                if (child.Role == "menubar" || (!hidden && child.States?.Hidden == true))
                {
                    continue;
                }

                if (LeafText(child) is { } shown)
                {
                    texts.Add(shown.Trim());
                }
                else
                {
                    Collect(child);
                }
            }
        }

        Collect(node);
        var text = Label(string.Join(' ', texts));
        return text is null ? node : node with { Text = text };
    }

    /// <summary>A node the driver reports but nothing reads: a wrapper with no name, value, id, ref, or text of its own.</summary>
    private static bool Transparent(RawNode raw)
    {
        // A secure node is never dropped: the tree says it is there, without its value.
        if (raw.RefId is not null || raw.NativeId is not null || HasState(raw, "secure"))
        {
            return false;
        }

        if (Label(raw.Name) is not null || Label(raw.Value) is not null)
        {
            return false;
        }

        return raw.Role is "group" or "unknown" or "layoutitem" or "matte" or "splitter";
    }

    private static bool HasState(RawNode raw, string state) => raw.States?.Contains(state) == true;

    /// <summary>
    /// What makes a node the same node in the next snapshot, among its parent's children: its role and its developer id, else its role and name
    /// (or, for static text, its text). A field's value is not part of it, so a field keeps its id while it is typed into, and a status with a
    /// developer id keeps its id while its text changes. <paramref name="named"/> adds the name to the developer id, for siblings a toolkit gives
    /// one id (AppKit menu items share <c>menuItemSelected:</c>). Upstream's <c>identityOf</c>.
    /// </summary>
    private static string IdentityOf(RawNode node, bool named = false)
    {
        var name = node.Name ?? (TextRoles.Contains(node.Role) ? node.Value : null) ?? "";
        var id = node.NativeId?.Value;
        // A tagged tuple, so no id or name, whatever characters it holds, can spell another kind's key.
        return id is null
            ? JsonSerializer.Serialize(new[] { "name", node.Role, name })
            : JsonSerializer.Serialize(named ? new[] { "id+name", node.Role, id, name } : ["id", node.Role, id]);
    }

    /// <summary>
    /// Projects one snapshot. <paramref name="idFor"/> turns a node's identity (its parent's id, and its own role and developer id or name) into the id
    /// the harness sees: the caller hands out the same id for the same identity across observations, so a control keeps its id for as long as it
    /// exists, as the contract asks. A node with a look-alike sibling has no identity (null) and gets a new id, which no later snapshot gives out
    /// again. The window is always <c>root</c>. Wrappers nothing reads (anonymous groups) are dropped and their children lifted, so the model reads
    /// the controls, not the scaffolding (the driver leaves the window's title-bar buttons out). Every node of a minimized window is hidden:
    /// accessibility still reads its controls, but nothing of it is on screen. Upstream's <c>projectSnapshot</c>.
    /// </summary>
    public static ProjectedScreen ProjectSnapshot(
        RawSnapshot raw,
        Func<string?, string> idFor,
        ProjectionOptions? options = null
    )
    {
        ArgumentNullException.ThrowIfNull(raw);
        ArgumentNullException.ThrowIfNull(idFor);
        options ??= new ProjectionOptions();
        var window = options.Origin ?? raw.Tree.Bounds ?? new Rect(0, 0, 0, 0);
        var bindings = new Dictionary<string, NodeBinding>(StringComparer.Ordinal);
        var bindingOrder = new List<string>();
        string? firstVertical = null;
        string? firstHorizontal = null;
        string? centredVertical = null;
        string? centredHorizontal = null;
        var center = new Point(window.Width / 2, window.Height / 2);
        var scrollersOffCenter = 0;

        // `hiddenAbove`: an ancestor is hidden, a wrapper left out included, so nothing under it is on screen; the resolver reads each node's own
        // state only. `Scrolled` when a scroll area is all that hides it, which a scroll into view of the node can undo, else `Other`.
        // `prior`: the id the node held before, which a cut gave it a fresh one in place of; look-alikes under it are reported against that id,
        // which their identities are kept under.
        SemanticNode Project(RawNode node, string id, bool stable, string likeness, Hiding hiddenAbove, string? prior)
        {
            var offscreen = HasState(node, "offscreen");
            var role =
                RoleMap.TryGetValue(node.Role, out var mapped) ? mapped
                : node.Role == "unknown" ? null
                : node.Role;
            var secure = HasState(node, "secure");
            var hidden = HasState(node, "hidden") || offscreen || options.Minimized || hiddenAbove != Hiding.None;
            // A control collapsed to no width or height draws nothing, and the driver will not act on it. Only a leaf: a container with no box can still
            // hold drawn children, listed or cut off at the depth limit.
            var drawsNothing = id != RootId && Collapsed(node);
            if (drawsNothing)
            {
                hidden = true;
            }

            var scrolledOut =
                (offscreen || hiddenAbove == Hiding.Scrolled)
                && !options.Minimized
                && hiddenAbove != Hiding.Other
                && !drawsNothing;
            // A mixed checkbox is neither checked nor unchecked: no state, so check() and uncheck() always reach the control.
            bool? isChecked = null;
            if (CheckableRoles.Contains(node.Role) && !HasState(node, "indeterminate"))
            {
                isChecked = HasState(node, "checked") || node.Value == "1";
            }
            else if (HasState(node, "checked"))
            {
                isChecked = true;
            }

            var expanded = false;
            var expandedAbsent = true;

            // A status item with a menu says so while the menu is closed too.
            if (HasState(node, "collapsed"))
            {
                expandedAbsent = false;
            }

            if (
                (node.Role is "combobox" or "disclosure" or "menubutton" or "treeitem")
                && (
                    node.AvailableActions?.Contains("Expand") == true
                    || node.AvailableActions?.Contains("Collapse") == true
                )
            )
            {
                expanded = HasState(node, "expanded");
                expandedAbsent = false;
            }
            else if (HasState(node, "expanded"))
            {
                expanded = true;
                expandedAbsent = false;
            }

            // The driver marks a text field whose value cannot be set `readonly`, and offers SetValue on one whose value can. A combo box takes text
            // only when its value can be set; a pop-up menu takes none, which is not read-only, so it gets no state, as on a device.
            var settable = node.AvailableActions?.Contains("SetValue") == true;
            bool? readOnly = null;
            if (node.Role == "textfield" && (settable || HasState(node, "readonly")))
            {
                readOnly = !settable;
            }
            else if (node.Role == "combobox" && settable)
            {
                readOnly = false;
            }

            var isText = TextRoles.Contains(node.Role);
            var name = Label(node.Name ?? (isText ? node.Value : null));
            // A control shows its name (a button's title) as its text, as on a device; an input's name is a label, not what it holds.
            var text =
                isText ? ShownText(node)
                : InputRoles.Contains(node.Role) ? null
                : (ContentRoles.Contains(node.Role) ? ContentText(node, hidden) : null) ?? name;
            // A checkbox's value is its state ("0", "1"), already in `checked`; a secure field's is never reported. A snapshot may leave out the
            // value of an empty text field; it is the empty string, as inputValue() reads it, so getByDisplayValue('') finds the field.
            var value =
                secure || isText || CheckableRoles.Contains(node.Role) ? null
                : node.Role == "textfield" ? node.Value ?? ""
                : node.Value;
            BoundingBox? rect = node.Bounds is { } bounds
                ? new BoundingBox(bounds.X - window.X, bounds.Y - window.Y, bounds.Width, bounds.Height)
                : null;
            var attributes = new Dictionary<string, string>(StringComparer.Ordinal);
            // Under the names a device node uses: the accessible name, and the developer's identifier, which is also the test id. A text's name is
            // its text, which textContent reads, and attributes are not cut as name and text are: a paragraph would ride along whole in every
            // observation, so text, and a name longer than any control's, get no label.
            if (name is not null && !secure && !isText && name.Length <= MaxLabelChars)
            {
                attributes["label"] = name;
            }

            if (node.NativeId is not null)
            {
                attributes["identifier"] = node.NativeId.Value;
            }

            var placeholder = Label(node.Placeholder);
            if (placeholder is not null)
            {
                attributes["placeholder"] = placeholder;
            }

            if (Label(node.Hint) is { } hint)
            {
                attributes["hint"] = hint;
            }

            if (Label(node.Description) is { } description)
            {
                attributes["description"] = description;
            }

            if (node.NativeId is not null)
            {
                attributes["native-id-kind"] = node.NativeId.Kind;
            }

            // A swipe on the window scrolls a node the driver offers Scroll along the swipe's axis, which it scrolls only then and only while
            // visible and enabled: a list with no scroll mechanism, a pane off screen, or a carousel for a swipe down would refuse it. The innermost
            // such node under the window's center wins, else the first; a node inside a scroller that clips the center is not under it.
            var disabled = HasState(node, "disabled");
            if (node.RefId is not null && node.AvailableActions?.Contains("Scroll") == true && !hidden && !disabled)
            {
                IReadOnlyList<string> axes = node.ScrollAxes ?? ["vertical", "horizontal"];
                var centred = scrollersOffCenter == 0 && HoldsPoint(rect, center);
                if (axes.Contains("vertical"))
                {
                    firstVertical ??= id;
                    centredVertical = centred ? id : centredVertical;
                }

                if (axes.Contains("horizontal"))
                {
                    firstHorizontal ??= id;
                    centredHorizontal = centred ? id : centredHorizontal;
                }
            }

            var states = new NodeStates
            {
                Focused = HasState(node, "focused"),
                Disabled = disabled,
                Secure = secure,
                Expanded = expanded,
                ExpandedAbsent = expandedAbsent,
                Selected = HasState(node, "selected"),
                Hidden = hidden,
                Pressed = HasState(node, "pressed"),
                Readonly = readOnly,
            };
            if (isChecked is { } on)
            {
                states = new NodeStates
                {
                    Focused = states.Focused,
                    Disabled = states.Disabled,
                    Secure = states.Secure,
                    Expanded = states.Expanded,
                    ExpandedAbsent = states.ExpandedAbsent,
                    Selected = states.Selected,
                    Hidden = states.Hidden,
                    Pressed = states.Pressed,
                    Readonly = states.Readonly,
                    Checked = on,
                };
            }

            var testId = node.NativeId is null || node.NativeId.Value == "" ? null : node.NativeId.Value;
            var binding = new NodeBinding
            {
                Id = id,
                Ref = node.RefId,
                Role = role,
                Name = name,
                States = states,
                Actions = node.AvailableActions ?? [],
                WindowId = raw.Window?.Id,
                Rect = node.Bounds is null ? null : new Rect(rect!.X, rect.Y, rect.Width, rect.Height),
                Stable = stable,
                Likeness = likeness,
                Interactive = options.Interactive,
                OffscreenItems = options.OffscreenItems,
                ScrolledOut = scrolledOut,
                TestId = testId,
            };
            bindings[id] = binding;
            bindingOrder.Add(id);

            var kept = new List<RawNode>();
            var underHidden = new Dictionary<RawNode, Hiding>(ReferenceEqualityComparer.Instance);
            // Whether a wrapper left out had children the read cut off: its unread children are this node's, and one could be a twin of a listed one.
            var wrapperCut = false;
            void Collect(RawNode child, Hiding throughHidden)
            {
                if (Transparent(child))
                {
                    if (ChildrenCut(child))
                    {
                        wrapperCut = true;
                    }

                    var hiddenWrapper =
                        throughHidden == Hiding.Other || HasState(child, "hidden") ? Hiding.Other
                        : throughHidden == Hiding.Scrolled || HasState(child, "offscreen") ? Hiding.Scrolled
                        : Hiding.None;
                    foreach (var grandchild in child.Children ?? [])
                    {
                        Collect(grandchild, hiddenWrapper);
                    }
                }
                else
                {
                    kept.Add(child);
                    if (throughHidden != Hiding.None)
                    {
                        underHidden[child] = throughHidden;
                    }
                }
            }

            foreach (var child in node.Children ?? [])
            {
                Collect(child, Hiding.None);
            }

            // A row read without its content (`unread`) has lost the name its content gives it, so it could take the identity another row held
            // while that one was the scrolled-out row: it gets none. It still counts toward its siblings' look-alikes, so a sibling it shares an
            // identity with does not take that identity over while it is unread.
            static bool Unread(RawNode child) => HasState(child, "unread");

            Dictionary<string, int> Tally(bool named)
            {
                var counts = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var child in kept)
                {
                    var key = IdentityOf(child, named);
                    counts[key] = counts.GetValueOrDefault(key) + 1;
                }

                return counts;
            }

            var plain = Tally(false);
            var namedTally = Tally(true);
            // Siblings sharing a developer id tell themselves apart by name. A look-alike that still matches has no identity: if the first of two
            // "Delete" buttons goes, the second must not take over its id, so each look-alike gets a new id every snapshot. A node whose children
            // the read cut off lists only some of them: one that looks unique may have a twin the read did not reach, so none takes an id.
            var cut = ChildrenCut(node) || wrapperCut;
            var clipsCenter =
                node.AvailableActions?.Contains("Scroll") == true && rect is not null && !HoldsPoint(rect, center);
            if (clipsCenter)
            {
                scrollersOffCenter++;
            }

            var children = new List<SemanticNode>();
            foreach (var child in kept)
            {
                var plainKey = IdentityOf(child);
                var namedKey = IdentityOf(child, true);
                var seen =
                    Unread(child) ? null
                    : plain.GetValueOrDefault(plainKey) == 1 ? plainKey
                    : namedTally.GetValueOrDefault(namedKey) == 1 ? namedKey
                    : null;
                var identity = cut ? null : seen;
                // An identity two siblings share may pass on to neither, even where their names tell them apart now.
                if (prior is not null && plain.GetValueOrDefault(plainKey) > 1)
                {
                    options.OnLookAlike?.Invoke($"{prior}/{plainKey}");
                }

                if (prior is not null && namedTally.GetValueOrDefault(namedKey) > 1)
                {
                    options.OnLookAlike?.Invoke($"{prior}/{namedKey}");
                }

                // A child's id is built on its parent's: under a look-alike, whose id is new every snapshot, so is the child's, and no identity is
                // kept for it.
                var childStable = stable && identity is not null;
                var childId = idFor(childStable ? $"{id}/{identity}" : null);
                var childPrior =
                    childStable ? childId
                    : prior is not null && seen is not null ? options.PriorIdOf?.Invoke($"{prior}/{seen}")
                    : null;
                children.Add(
                    Project(
                        child,
                        childId,
                        childStable,
                        $"{likeness}/{(plain.TryGetValue(plainKey, out var count) ? count : 1)}",
                        hidden ? (scrolledOut ? Hiding.Scrolled : Hiding.Other) : underHidden.GetValueOrDefault(child),
                        childPrior
                    )
                );
            }

            if (clipsCenter)
            {
                scrollersOffCenter--;
            }

            if (placeholder is not null && !attributes.ContainsKey("placeholder"))
            {
                attributes["placeholder"] = placeholder;
            }

            return new SemanticNode(
                new NodeRef(id, ""),
                role,
                name,
                children,
                new SemanticNodeStates(
                    Secure: states.Secure ? true : null,
                    Hidden: states.Hidden ? true : null,
                    Checked: states.CheckedReported ? states.Checked : null,
                    Disabled: states.Disabled ? true : null,
                    Selected: states.Selected ? true : null,
                    Expanded: states.ExpandedAbsent ? null : states.Expanded,
                    Pressed: states.Pressed,
                    Focused: states.Focused ? true : null,
                    Readonly: states.Readonly
                ),
                text,
                value,
                null,
                testId,
                secure ? "password" : null,
                node.Role == "heading" ? HeadingLevel(node) : null,
                attributes,
                rect,
                ChildrenOutOfView: node.Elided is > 0 ? node.Elided : null
            );
        }

        var root = Project(raw.Tree, RootId, true, "", Hiding.None, RootId);
        var vertical = centredVertical ?? firstVertical;
        var horizontal = centredHorizontal ?? firstHorizontal;
        var title = Label(raw.Tree.Name) ?? Label(raw.Window?.Title);
        return new ProjectedScreen
        {
            Root = root,
            Bindings = bindings,
            BindingOrder = bindingOrder,
            Window = window,
            ViewportWidth = window.Width,
            ViewportHeight = window.Height,
            Truncated = raw.Complete == false || raw.Truncated == true || HasTruncatedSubtree(raw.Tree),
            Elided = HasElided(raw.Tree),
            CutShort = raw.Complete == false || raw.Truncated == true,
            TimedOut = raw.TimedOut == true,
            RootUnread = raw.RootUnread == true,
            WindowId = raw.Window?.Id,
            // The window's accessibility root carries its title; the window server's is the app's name without Screen Recording permission.
            Title = title,
            ScrollTargets = vertical is null && horizontal is null ? null : new ScrollTargets(vertical, horizontal),
        };
    }

    /// <summary>Whether a projected box is there and holds the point. Upstream's <c>holds</c> on a projected rect.</summary>
    private static bool HoldsPoint(BoundingBox? box, Point point) =>
        box is not null && NodeChecks.Holds(new Rect(box.X, box.Y, box.Width, box.Height), point);

    /// <summary>
    /// A window's screen with the app's status items beside it: their <c>menubar</c> is the last child of the window, and their nodes keep
    /// bindings with no window. A read of either cut short cuts the screen short, and a list either left out items of makes the screen one
    /// that did. Upstream's <c>withStatusItems</c>.
    /// </summary>
    public static ProjectedScreen WithStatusItems(ProjectedScreen screen, ProjectedScreen items)
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(items);
        var bindings = new Dictionary<string, NodeBinding>(screen.Bindings, StringComparer.Ordinal);
        var order = new List<string>(screen.BindingOrder);
        foreach (var id in items.BindingOrder)
        {
            if (id == RootId)
            {
                continue;
            }

            if (!bindings.ContainsKey(id))
            {
                order.Add(id);
            }

            bindings[id] = items.Bindings[id];
        }

        // An open popover can scroll on an axis the window has nothing for: a swipe on the screen then scrolls it.
        var vertical = screen.ScrollTargets?.Vertical ?? items.ScrollTargets?.Vertical;
        var horizontal = screen.ScrollTargets?.Horizontal ?? items.ScrollTargets?.Horizontal;
        return screen with
        {
            ScrollTargets =
                vertical is null && horizontal is null ? screen.ScrollTargets : new ScrollTargets(vertical, horizontal),
            Root = screen.Root with { Children = [.. screen.Root.Children ?? [], .. items.Root.Children ?? []] },
            Bindings = bindings,
            BindingOrder = order,
            Truncated = screen.Truncated || items.Truncated,
            Elided = screen.Elided || items.Elided,
            CutShort = screen.CutShort || items.CutShort,
            TimedOut = screen.TimedOut || items.TimedOut,
        };
    }

    /// <summary>A heading's level: the one the app reports, else one its description names (<c>heading level 2</c>).</summary>
    private static int? HeadingLevel(RawNode node)
    {
        if (node.Level is { } level)
        {
            return level;
        }

        var match = HeadingLevelPattern().Match(node.Description ?? "");
        return match.Success
            ? int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)
            : null;
    }

    /// <summary>
    /// Whether the read listed only some of a node's children: it cut them off, or left out items of a long list that are out of view. Either way,
    /// one that looks unique may have a twin the read did not list.
    /// </summary>
    private static bool ChildrenCut(RawNode node) => CutOff(node) || (node.Elided ?? 0) > 0;

    /// <summary>Whether the read cut a node's children off: the driver flags the node, or counts more children than it listed at the depth limit.</summary>
    private static bool CutOff(RawNode node) =>
        node.SubtreeTruncated == true || (node.ChildrenCount is { } count && count > (node.Children?.Count ?? 0));

    /// <summary>Whether the read cut off part of the tree, which can hold what the window shows. Items left out of view are not a cut.</summary>
    private static bool HasTruncatedSubtree(RawNode node) =>
        CutOff(node) || (node.Children ?? []).Any(HasTruncatedSubtree);

    /// <summary>Whether the read left out items of a long list out of view anywhere in the tree.</summary>
    private static bool HasElided(RawNode node) => (node.Elided ?? 0) > 0 || (node.Children ?? []).Any(HasElided);

    [GeneratedRegex(@"\blevel (\d)\b", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex HeadingLevelPattern();
}
