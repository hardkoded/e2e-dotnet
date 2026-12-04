// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json.Serialization;

namespace E2E.Electron;

/// <summary>A <c>DOMSnapshot</c> rare-string table: <c>Value[i]</c> is the string index for node <c>Index[i]</c>. Upstream's <c>RareStrings</c>.</summary>
internal sealed record RareStrings(
    [property: JsonPropertyName("index")] IReadOnlyList<int> Index,
    [property: JsonPropertyName("value")] IReadOnlyList<int> Value
);

/// <summary>A <c>DOMSnapshot</c> rare-boolean table: the nodes that hold the flag. The <c>{ index }</c> objects of upstream's <c>SnapshotDocument</c>.</summary>
internal sealed record RareBooleans([property: JsonPropertyName("index")] IReadOnlyList<int> Index);

/// <summary>The node tables of one <c>DOMSnapshot.captureSnapshot</c> document. The <c>nodes</c> of upstream's <c>SnapshotDocument</c>.</summary>
internal sealed record SnapshotNodes
{
    [JsonPropertyName("backendNodeId")]
    public IReadOnlyList<int>? BackendNodeId { get; init; }

    [JsonPropertyName("nodeName")]
    public IReadOnlyList<int>? NodeName { get; init; }

    [JsonPropertyName("attributes")]
    public IReadOnlyList<IReadOnlyList<int>>? Attributes { get; init; }

    [JsonPropertyName("inputValue")]
    public RareStrings? InputValue { get; init; }

    /// <summary>A textarea's current text.</summary>
    [JsonPropertyName("textValue")]
    public RareStrings? TextValue { get; init; }

    [JsonPropertyName("nodeType")]
    public IReadOnlyList<int>? NodeType { get; init; }

    [JsonPropertyName("nodeValue")]
    public IReadOnlyList<int>? NodeValue { get; init; }

    /// <summary>The option elements that are selected.</summary>
    [JsonPropertyName("optionSelected")]
    public RareBooleans? OptionSelected { get; init; }

    /// <summary>The checkboxes and radios that are checked.</summary>
    [JsonPropertyName("inputChecked")]
    public RareBooleans? InputChecked { get; init; }

    [JsonPropertyName("parentIndex")]
    public IReadOnlyList<int>? ParentIndex { get; init; }

    /// <summary>For every node inside a shadow root, that root's type: <c>open</c>, <c>closed</c>, or <c>user-agent</c>.</summary>
    [JsonPropertyName("shadowRootType")]
    public RareStrings? ShadowRootType { get; init; }
}

/// <summary>The layout tables of one <c>DOMSnapshot.captureSnapshot</c> document. The <c>layout</c> of upstream's <c>SnapshotDocument</c>.</summary>
internal sealed record SnapshotLayout
{
    [JsonPropertyName("nodeIndex")]
    public required IReadOnlyList<int> NodeIndex { get; init; }

    [JsonPropertyName("bounds")]
    public required IReadOnlyList<IReadOnlyList<double>> Bounds { get; init; }

    /// <summary>Per layout node, the computed styles the read asked for, as string indexes: <c>visibility</c> alone.</summary>
    [JsonPropertyName("styles")]
    public IReadOnlyList<IReadOnlyList<int>>? Styles { get; init; }
}

/// <summary>The fields of one <c>DOMSnapshot.captureSnapshot</c> document the engine reads. Upstream's <c>SnapshotDocument</c>.</summary>
internal sealed record SnapshotDocument
{
    [JsonPropertyName("nodes")]
    public required SnapshotNodes Nodes { get; init; }

    [JsonPropertyName("layout")]
    public required SnapshotLayout Layout { get; init; }
}

/// <summary>One element's facts from the snapshot. Upstream's <c>DomFacts</c>.</summary>
internal sealed record DomFacts
{
    /// <summary>The node's position in the snapshot, its document order.</summary>
    public required int Index { get; init; }

    public required string NodeName { get; init; }

    /// <summary>Attribute names in lower case.</summary>
    public required IReadOnlyDictionary<string, string> Attributes { get; init; }

    public string? InputValue { get; init; }

    /// <summary>A textarea's current text.</summary>
    public string? TextValue { get; init; }

    /// <summary>Whether the node's text content holds anything but white space, as <c>textContent</c> reads it.</summary>
    public required bool HasText { get; init; }

    /// <summary>An editing host's (<c>contenteditable</c>) text content, white space as written.</summary>
    public string? EditorText { get; init; }

    /// <summary>A select's value: what its first selected option submits.</summary>
    public string? SelectValue { get; init; }

    /// <summary>An option's value: its value attribute, else its text.</summary>
    public string? OptionValue { get; init; }

    /// <summary>An option that is selected now.</summary>
    public required bool Selected { get; init; }

    /// <summary>A checkbox or radio that is checked now, whatever its <c>checked</c> attribute says.</summary>
    public required bool Checked { get; init; }

    /// <summary>Device-pixel document bounds; null for a node with no layout box.</summary>
    public IReadOnlyList<double>? Bounds { get; init; }

    /// <summary>Its computed <c>visibility</c> is <c>hidden</c> or <c>collapse</c>.</summary>
    public required bool Invisible { get; init; }

    /// <summary>The nearest aria-disabled, its own included, says true: a nearer "false" enables it again.</summary>
    public required bool AriaDisabled { get; init; }

    /// <summary>
    /// A native control disabled by what holds it: for an option, a disabled optgroup; for another control in the document's tree, a
    /// disabled fieldset there holding it outside its first legend.
    /// </summary>
    public required bool InheritsDisabled { get; init; }

    /// <summary>
    /// A <c>td</c>'s or <c>th</c>'s role from its table, as the web engine's <c>tagRole</c> reads it: <c>gridcell</c> in a grid's or
    /// treegrid's table, else <c>cell</c>; <c>rowheader</c> or <c>columnheader</c>, or none for a lone header in a table of one row. Null
    /// on any other element. Worked out only when asked: only an element the accessibility tree leaves out needs it.
    /// </summary>
    public Func<string?>? CellRole { get; init; }
}

/// <summary>
/// The free functions and constants of upstream's <c>snapshot.ts</c>. .NET-only holder name: C# has no free functions. Also holds the
/// white space rules of JavaScript's <c>\s</c> and <c>trim</c>, which differ from .NET's (<see cref="IsJsWhitespace"/>).
/// </summary>
internal static class Snapshot
{
    /// <summary>The computed styles a snapshot is captured with, in the order <c>layout.styles</c> lists them. Upstream's <c>SNAPSHOT_STYLES</c>.</summary>
    public static readonly IReadOnlyList<string> SnapshotStyles = ["visibility"];

    /// <summary>Elements a screenshot paints over besides a secure field's value: the nested documents the engine does not read. Upstream's <c>MASKED_TAGS</c>.</summary>
    public static readonly IReadOnlyList<string> MaskedTags = ["IFRAME", "FRAME", "WEBVIEW", "EMBED", "OBJECT"];

    /// <summary>
    /// The concrete WAI-ARIA roles, as the web engine's <c>ARIA_ROLES</c> in <c>packages/web/src/in-page/read-semantics.ts</c> lists them: a
    /// <c>role</c> token outside it is skipped.
    /// </summary>
    private static readonly HashSet<string> AriaRoles =
    [
        "alert",
        "alertdialog",
        "application",
        "article",
        "banner",
        "blockquote",
        "button",
        "caption",
        "cell",
        "checkbox",
        "code",
        "columnheader",
        "combobox",
        "complementary",
        "contentinfo",
        "definition",
        "deletion",
        "dialog",
        "directory",
        "document",
        "emphasis",
        "feed",
        "figure",
        "form",
        "generic",
        "grid",
        "gridcell",
        "group",
        "heading",
        "img",
        "insertion",
        "link",
        "list",
        "listbox",
        "listitem",
        "log",
        "main",
        "mark",
        "marquee",
        "math",
        "meter",
        "menu",
        "menubar",
        "menuitem",
        "menuitemcheckbox",
        "menuitemradio",
        "navigation",
        "none",
        "note",
        "option",
        "paragraph",
        "presentation",
        "progressbar",
        "radio",
        "radiogroup",
        "region",
        "row",
        "rowgroup",
        "rowheader",
        "scrollbar",
        "search",
        "searchbox",
        "separator",
        "slider",
        "spinbutton",
        "status",
        "strong",
        "subscript",
        "superscript",
        "switch",
        "tab",
        "table",
        "tablist",
        "tabpanel",
        "term",
        "textbox",
        "time",
        "timer",
        "toolbar",
        "tooltip",
        "tree",
        "treegrid",
        "treeitem",
    ];

    /// <summary>
    /// Whether a character is white space as JavaScript's <c>\s</c> and <c>String.prototype.trim</c> read it. .NET-only: <c>char.IsWhiteSpace</c>
    /// adds U+0085 and leaves out U+FEFF.
    /// </summary>
    public static bool IsJsWhitespace(char c) =>
        c
            is '\t'
                or '\n'
                or '\v'
                or '\f'
                or '\r'
                or ' '
                or '\u00a0'
                or '\u1680'
                or '\u2028'
                or '\u2029'
                or '\u202f'
                or '\u205f'
                or '\u3000'
                or '\ufeff'
        || c is >= '\u2000' and <= '\u200a';

    /// <summary>Whether the text is not empty and holds white space only: JavaScript's <c>/^\s+$/</c>. .NET-only.</summary>
    public static bool IsBlank(string text) => text.Length > 0 && text.All(IsJsWhitespace);

    /// <summary>JavaScript's <c>String.prototype.trim</c>. .NET-only.</summary>
    public static string JsTrim(string text)
    {
        var start = 0;
        var end = text.Length;
        while (start < end && IsJsWhitespace(text[start]))
        {
            start++;
        }

        while (end > start && IsJsWhitespace(text[end - 1]))
        {
            end--;
        }

        return text[start..end];
    }

    /// <summary>
    /// An element's explicit role: the first token of its <c>role</c> that names a concrete WAI-ARIA role, as the web engine's
    /// <c>explicitRole</c> reads it (case as written), so <c>role="x-foo button"</c> is a button. Upstream's <c>explicitRoleOf</c>.
    /// </summary>
    public static string? ExplicitRoleOf(IReadOnlyDictionary<string, string> attributes)
    {
        var tokens = (attributes.TryGetValue("role", out var role) ? role : "").Split(
            ['\t', '\n', '\f', '\r', ' '],
            StringSplitOptions.RemoveEmptyEntries
        );
        return tokens.FirstOrDefault(token => AriaRoles.Contains(token));
    }

    /// <summary>A password input: it reports no value and no text, and a screenshot paints it over. Upstream's <c>isSecureField</c>.</summary>
    public static bool IsSecureField(string nodeName, IReadOnlyDictionary<string, string> attributes) =>
        nodeName == "INPUT"
        && attributes.TryGetValue("type", out var type)
        && string.Equals(type, "password", StringComparison.OrdinalIgnoreCase);

    /// <summary>Collapses runs of white space the way rendered text reads. Upstream's <c>collapse</c>.</summary>
    public static string Collapse(string text)
    {
        var builder = new StringBuilder(text.Length);
        var inSpace = false;
        foreach (var c in text)
        {
            if (IsJsWhitespace(c))
            {
                inSpace = true;
                continue;
            }

            if (inSpace)
            {
                builder.Append(' ');
                inSpace = false;
            }

            builder.Append(c);
        }

        if (inSpace)
        {
            builder.Append(' ');
        }

        return JsTrim(builder.ToString());
    }
}

/// <summary>
/// One <c>DOMSnapshot.captureSnapshot</c> document, indexed once: each element's facts by backend DOM node id, and the questions the
/// projection asks of the document's order (source text, white space between runs, table cells, subtrees). Pure: the surface reads the
/// snapshot, this answers from it. Upstream's <c>DomSnapshot</c>.
/// </summary>
internal sealed class DomSnapshot
{
    /// <summary>Elements a click on a label would press instead of the label's own control.</summary>
    private static readonly HashSet<string> ControlTags = ["A", "BUTTON", "INPUT", "SELECT", "TEXTAREA", "SUMMARY"];

    /// <summary><c>Node.TEXT_NODE</c>.</summary>
    private const int TextNode = 3;

    /// <summary><c>Node.ELEMENT_NODE</c>.</summary>
    private const int ElementNode = 1;

    private readonly IReadOnlyList<string> _strings;
    private readonly IReadOnlyList<int> _names;
    private readonly IReadOnlyList<int> _parents;
    private readonly IReadOnlyList<int> _types;
    private readonly IReadOnlyList<int> _values;
    private readonly IReadOnlyList<int> _backendIds;
    private readonly IReadOnlyList<IReadOnlyList<int>> _attributePairs;
    private readonly HashSet<int> _closedShadow;
    private readonly HashSet<int> _rendered;
    private readonly OrderedDictionary<int, DomFacts> _facts = [];

    /// <summary>Per node with a layout box, its device-pixel bounds.</summary>
    private readonly Dictionary<int, IReadOnlyList<double>?> _boxes = [];

    /// <summary>The label elements that name an id with <c>for</c>, by that id.</summary>
    private readonly Dictionary<string, List<int>> _labelsFor = [];

    /// <summary>Per node, how many white-space-only text nodes precede or are it.</summary>
    private readonly List<int> _blanks = [];

    /// <summary>Per node, its nearest table cell, or -1.</summary>
    private readonly List<int> _cells = [];

    /// <summary>
    /// The nodes inside a shadow tree. The snapshot has no node for a shadow root: every node in one carries its type, and the root's
    /// children have the host as their parent.
    /// </summary>
    private readonly HashSet<int> _inShadowTree;

    /// <summary>The nodes whose computed <c>visibility</c> is <c>hidden</c> or <c>collapse</c>.</summary>
    private readonly HashSet<int> _invisible = [];

    /// <summary>Per element, its element children in order; built on the first table cell's read.</summary>
    private Dictionary<int, List<int>>? _elementChildren;

    /// <summary>Per table, how many rows it lists; filled as lone headers ask.</summary>
    private readonly Dictionary<int, int> _rowCounts = [];

    /// <summary>Indexes the document.</summary>
    public DomSnapshot(SnapshotDocument document, IReadOnlyList<string> strings)
    {
        var nodes = document.Nodes;
        var layout = document.Layout;
        _strings = strings;
        _names = nodes.NodeName ?? [];
        _parents = nodes.ParentIndex ?? [];
        _types = nodes.NodeType ?? [];
        _values = nodes.NodeValue ?? [];
        _backendIds = nodes.BackendNodeId ?? [];
        _attributePairs = nodes.Attributes ?? [];
        _rendered = [.. layout.NodeIndex];
        var shadowRoots = Rare(nodes.ShadowRootType);
        _inShadowTree = [.. shadowRoots.Keys];
        _closedShadow = [.. shadowRoots.Where(entry => entry.Value == "closed").Select(entry => entry.Key)];
        for (var index = 0; index < _types.Count; index++)
        {
            _blanks.Add((index > 0 ? _blanks[index - 1] : 0) + (Snapshot.IsBlank(SourceText(index) ?? "") ? 1 : 0));
        }

        // A parent precedes its children, so its cell is known first.
        for (var index = 0; index < _names.Count; index++)
        {
            var name = NameAt(index);
            var parent = At(_parents, index) ?? -1;
            _cells.Add(
                name is "TD" or "TH" ? index
                : parent >= 0 && parent < _cells.Count ? _cells[parent]
                : -1
            );
        }

        IndexFacts(nodes, layout);
    }

    /// <summary>The element with this backend DOM node id, if the snapshot holds it. Upstream's <c>element</c>.</summary>
    public DomFacts? Element(int backendNodeId) => _facts.TryGetValue(backendNodeId, out var facts) ? facts : null;

    /// <summary>Every node of the document, text nodes included, by backend DOM node id. Upstream's <c>elements</c>.</summary>
    public IEnumerable<KeyValuePair<int, DomFacts>> Elements() => _facts;

    /// <summary>A text node's text as the source has it, white space included; null for any other node. Upstream's <c>sourceText</c>.</summary>
    public string? SourceText(int index) => At(_types, index) == TextNode ? Str(At(_values, index) ?? -1) ?? "" : null;

    /// <summary>
    /// Whether the source has white space (a text node of nothing else) between two nodes, which reads as a space, as it renders. Upstream's
    /// <c>gap</c>.
    /// </summary>
    public bool Gap(int from, int to) =>
        from >= 0 && to > from && (At(_blanks, to - 1) ?? 0) - (At(_blanks, from) ?? 0) > 0;

    /// <summary>The snapshot index of the node's parent, or -1 for the document. Upstream's <c>parentOf</c>.</summary>
    public int ParentOf(int index) => At(_parents, index) ?? -1;

    /// <summary>The node's nearest table cell, from the DOM: Chromium gives a layout table's cells no cell role. Upstream's <c>cellOf</c>.</summary>
    public int CellOf(int index) => At(_cells, index) ?? -1;

    /// <summary>
    /// The snapshot indices inside the node at <paramref name="index"/>, itself included: its descendants follow it in document order.
    /// Upstream's <c>subtree</c>.
    /// </summary>
    public HashSet<int> Subtree(int index)
    {
        var (start, end) = SubtreeRange(index);
        var inside = new HashSet<int>(end - start);
        for (var at = start; at < end; at++)
        {
            inside.Add(at);
        }

        return inside;
    }

    /// <summary>The text content of the node at <paramref name="index"/>, white space collapsed. Upstream's <c>textContent</c>.</summary>
    public string TextContent(int index)
    {
        var (start, end) = SubtreeRange(index);
        var text = new StringBuilder();
        for (var at = start; at < end; at++)
        {
            text.Append(SourceText(at) ?? "");
        }

        return Snapshot.Collapse(text.ToString());
    }

    /// <summary>The backend ids of the node's ancestors, nearest first. Upstream's <c>ancestors</c>.</summary>
    public IEnumerable<int> Ancestors(int index)
    {
        for (var at = At(_parents, index) ?? -1; at >= 0; at = At(_parents, at) ?? -1)
        {
            yield return _backendIds[at];
        }
    }

    /// <summary>
    /// Whether anything inside the node, itself aside, has a layout box: what a <c>display: contents</c> wrapper holds. Upstream's
    /// <c>rendersContent</c>.
    /// </summary>
    public bool RendersContent(int index)
    {
        var (start, end) = SubtreeRange(index);
        for (var at = start; at < end; at++)
        {
            if (at != index && _rendered.Contains(at))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether a shown label of the element's own draws it: a label around it or one whose <c>for</c> names it, with a box, that is no
    /// control itself and holds no other one. A checkbox or radio with no box under such a label is on screen as the label, as the web
    /// reads it. Upstream's <c>drawnByLabel</c>.
    /// </summary>
    public bool DrawnByLabel(int index)
    {
        var id = AttributesAt(index).GetValueOrDefault("id");
        // An empty `for` names no element, as `label.control` reads it; a `for` names an element in its own tree only.
        var scope = ScopeOf(index);
        List<int> labels =
            string.IsNullOrEmpty(id) || !_labelsFor.TryGetValue(id, out var named)
                ? []
                : [.. named.Where(label => ScopeOf(label) == scope)];
        // A label around the control is its label only when it has no `for`, which names another control or none, and is in
        // its tree: a label around a shadow host labels nothing inside its shadow tree.
        foreach (var at in AncestorsInTree(index))
        {
            if (NameAt(at) == "LABEL" && !AttributesAt(at).ContainsKey("for"))
            {
                labels.Add(at);
            }
        }

        return labels.Any(label =>
        {
            // A label that draws nothing (no box, or visibility hidden) puts no control on screen.
            if (
                !_boxes.TryGetValue(label, out var box)
                || box is null
                || (At(box, 2) ?? 0) == 0
                || (At(box, 3) ?? 0) == 0
                || _invisible.Contains(label)
            )
            {
                return false;
            }

            var (start, end) = SubtreeRange(label);
            for (var at = start; at < end; at++)
            {
                if (at != index && at != label && IsControl(at))
                {
                    return false;
                }
            }

            return true;
        });
    }

    /// <summary>
    /// How many rendered elements a screenshot must paint over and a selector cannot reach: password inputs and nested documents inside a
    /// closed shadow root, at any depth. The snapshot enters every shadow root, so it holds whatever the accessibility tree leaves out
    /// (<c>aria-hidden</c>, the node cap). Every other such element in the document, open shadow roots included, a selector mask covers.
    /// Upstream's <c>unmaskableCount</c>.
    /// </summary>
    public int UnmaskableCount()
    {
        if (_closedShadow.Count == 0)
        {
            return 0;
        }

        var count = 0;
        for (var index = 0; index < _names.Count; index++)
        {
            if (!_rendered.Contains(index))
            {
                continue;
            }

            var name = NameAt(index);
            if (!Snapshot.IsSecureField(name, AttributesAt(index)) && !Snapshot.MaskedTags.Contains(name))
            {
                continue;
            }

            for (var at = index; at >= 0; at = At(_parents, at) ?? -1)
            {
                if (_closedShadow.Contains(at))
                {
                    count++;
                    break;
                }
            }
        }

        return count;
    }

    private static int? At(IReadOnlyList<int> list, int index) => (uint)index < (uint)list.Count ? list[index] : null;

    private static double? At(IReadOnlyList<double> list, int index) =>
        (uint)index < (uint)list.Count ? list[index] : null;

    private string? Str(int index) => (uint)index < (uint)_strings.Count ? _strings[index] : null;

    /// <summary>The range of snapshot indices inside the node, itself included: its descendants follow it in document order.</summary>
    private (int Start, int End) SubtreeRange(int index)
    {
        var end = index + 1;
        var last = index;
        // A descendant's parent is the node or an earlier descendant, so the subtree is the run of nodes that follows it.
        while (end < _parents.Count && IsInside(_parents[end], index, last))
        {
            last = end;
            end++;
        }

        return (index, end);
    }

    private static bool IsInside(int parent, int root, int last) => parent >= root && parent <= last;

    /// <summary>
    /// The node's ancestors in its own tree, nearest first: the snapshot follows the tree as drawn, where a slotted node's parent is its
    /// slot, so the nodes of a shadow tree it is slotted through are passed over to reach its host and the host's own ancestors. A node in
    /// a shadow tree stops at its host.
    /// </summary>
    private IEnumerable<int> AncestorsInTree(int index)
    {
        var scope = ScopeOf(index);
        for (var at = At(_parents, index) ?? -1; at >= 0; at = At(_parents, at) ?? -1)
        {
            if (ScopeOf(at) == scope)
            {
                yield return at;
            }
            else if (scope != -1)
            {
                yield break;
            }
        }
    }

    /// <summary>
    /// The tree a node is in: the host of the shadow tree it is in, or -1 for the document's own. A shadow tree inside another one's is
    /// taken as the outer one: the snapshot marks the nodes of both alike.
    /// </summary>
    private int ScopeOf(int index)
    {
        if (!_inShadowTree.Contains(index))
        {
            return -1;
        }

        var at = index;
        while (_inShadowTree.Contains(At(_parents, at) ?? -1))
        {
            at = At(_parents, at) ?? -1;
        }

        return At(_parents, at) ?? -1;
    }

    private bool IsControl(int index)
    {
        if (ControlTags.Contains(NameAt(index)))
        {
            return true;
        }

        var attributes = AttributesAt(index);
        return attributes.ContainsKey("contenteditable") || attributes.GetValueOrDefault("role") is "button" or "link";
    }

    private string NameAt(int index) => Str(At(_names, index) ?? -1) ?? "";

    private Dictionary<string, string> AttributesAt(int index)
    {
        var pairs = index >= 0 && index < _attributePairs.Count ? _attributePairs[index] : [];
        var record = new Dictionary<string, string>();
        for (var at = 0; at + 1 < pairs.Count; at += 2)
        {
            record[(Str(pairs[at]) ?? "").ToLowerInvariant()] = Str(pairs[at + 1]) ?? "";
        }

        return record;
    }

    private Dictionary<int, string> Rare(RareStrings? table)
    {
        var values = new Dictionary<int, string>();
        if (table is null)
        {
            return values;
        }

        for (var at = 0; at < table.Index.Count; at++)
        {
            values[table.Index[at]] = Str(At(table.Value, at) ?? -1) ?? "";
        }

        return values;
    }

    private void IndexFacts(SnapshotNodes nodes, SnapshotLayout layout)
    {
        var inputValues = Rare(nodes.InputValue);
        var textValues = Rare(nodes.TextValue);
        var optionValues = OptionValues();
        var selectValues = SelectValues(nodes.OptionSelected?.Index ?? [], optionValues);
        var checkedNodes = new HashSet<int>(nodes.InputChecked?.Index ?? []);
        var selectedOptions = new HashSet<int>(nodes.OptionSelected?.Index ?? []);
        var withText = NodesWithText();
        for (var at = 0; at < layout.NodeIndex.Count; at++)
        {
            var node = layout.NodeIndex[at];
            if (!_boxes.ContainsKey(node))
            {
                _boxes[node] = at < layout.Bounds.Count ? layout.Bounds[at] : null;
            }

            var styles = layout.Styles is not null && at < layout.Styles.Count ? layout.Styles[at] : null;
            var visibility = Str(styles is not null && styles.Count > 0 ? styles[0] : -1);
            if (visibility is "hidden" or "collapse")
            {
                _invisible.Add(node);
            }
        }

        for (var index = 0; index < _backendIds.Count; index++)
        {
            var backendNodeId = _backendIds[index];
            var name = NameAt(index);
            var attributes = AttributesAt(index);
            var named = name == "LABEL" ? attributes.GetValueOrDefault("for") : null;
            if (named is not null)
            {
                if (!_labelsFor.TryGetValue(named, out var labels))
                {
                    _labelsFor[named] = labels = [];
                }

                labels.Add(index);
            }

            var box = _boxes.GetValueOrDefault(index);
            var editable = attributes.GetValueOrDefault("contenteditable");
            string? editor = null;
            if (editable is not null && !string.Equals(editable, "false", StringComparison.OrdinalIgnoreCase))
            {
                var (start, end) = SubtreeRange(index);
                var text = new StringBuilder();
                for (var at = start; at < end; at++)
                {
                    text.Append(SourceText(at) ?? "");
                }

                editor = text.ToString();
            }

            var captured = index;
            _facts[backendNodeId] = new DomFacts
            {
                Index = index,
                NodeName = name,
                Attributes = attributes,
                HasText = withText.Contains(index),
                Invisible = _invisible.Contains(index),
                Checked = checkedNodes.Contains(index),
                Selected = selectedOptions.Contains(index),
                AriaDisabled = AriaDisabled(index),
                InheritsDisabled = InheritsDisabled(index),
                InputValue = inputValues.GetValueOrDefault(index),
                TextValue = textValues.GetValueOrDefault(index),
                EditorText = editor,
                SelectValue = selectValues.GetValueOrDefault(index),
                OptionValue = optionValues.GetValueOrDefault(index),
                Bounds = box,
                CellRole = name is "TD" or "TH" ? () => CellRoleOf(captured, withText) : null,
            };
        }
    }

    /// <summary>See <see cref="DomFacts.CellRole"/>; null for a header with no role. <paramref name="withText"/> holds the nodes whose text is not blank.</summary>
    private string? CellRoleOf(int index, HashSet<int> withText)
    {
        var name = NameAt(index);
        var table = -1;
        foreach (var at in AncestorsInTree(index))
        {
            if (NameAt(at) == "TABLE")
            {
                table = at;
                break;
            }
        }

        if (name == "TD")
        {
            var role = table == -1 ? null : Snapshot.ExplicitRoleOf(AttributesAt(table));
            return role is "grid" or "treegrid" ? "gridcell" : "cell";
        }

        var scope = AttributesAt(index).GetValueOrDefault("scope", "").ToLowerInvariant();
        if (scope is "row" or "rowgroup")
        {
            return "rowheader";
        }

        if (scope is "col" or "colgroup")
        {
            return "columnheader";
        }

        var parent = At(_parents, index) ?? -1;
        var siblings = ChildrenOf(parent);
        var position = siblings.IndexOf(index);
        int? previous = position - 1 >= 0 && position - 1 < siblings.Count ? siblings[position - 1] : null;
        int? next = position >= 0 && position + 1 < siblings.Count ? siblings[position + 1] : null;
        if (previous is null && next is null)
        {
            var inRow = parent >= 0 && NameAt(parent) == "TR" && table != -1;
            return inRow && RowCount(table) <= 1 ? null : "columnheader";
        }

        if (previous is not null && next is not null && NameAt(previous.Value) == "TH" && NameAt(next.Value) == "TH")
        {
            return "columnheader";
        }

        bool IsData(int? cell) =>
            cell is not null
            && NameAt(cell.Value) == "TD"
            && (withText.Contains(cell.Value) || ChildrenOf(cell.Value).Count > 0);
        return IsData(previous) || IsData(next) ? "rowheader" : "columnheader";
    }

    /// <summary>A node's element children, in order.</summary>
    private List<int> ChildrenOf(int index)
    {
        if (_elementChildren is null)
        {
            var children = new Dictionary<int, List<int>>();
            for (var at = 0; at < _parents.Count; at++)
            {
                if (At(_types, at) is { } type && type != ElementNode)
                {
                    continue;
                }

                if (!children.TryGetValue(_parents[at], out var list))
                {
                    children[_parents[at]] = list = [];
                }

                list.Add(at);
            }

            _elementChildren = children;
        }

        return _elementChildren.GetValueOrDefault(index) ?? [];
    }

    /// <summary>How many rows <c>HTMLTableElement.rows</c> lists: the table's own rows and those of its row groups. Counted once per table.</summary>
    private int RowCount(int table)
    {
        if (_rowCounts.TryGetValue(table, out var known))
        {
            return known;
        }

        var count = 0;
        foreach (var child in ChildrenOf(table))
        {
            var name = NameAt(child);
            if (name == "TR")
            {
                count++;
            }
            else if (name is "THEAD" or "TBODY" or "TFOOT")
            {
                count += ChildrenOf(child).Count(row => NameAt(row) == "TR");
            }
        }

        _rowCounts[table] = count;
        return count;
    }

    /// <summary>See <see cref="DomFacts.AriaDisabled"/>.</summary>
    private bool AriaDisabled(int index)
    {
        for (var at = index; at >= 0; at = At(_parents, at) ?? -1)
        {
            if (AttributesAt(at).TryGetValue("aria-disabled", out var aria))
            {
                return string.Equals(aria, "true", StringComparison.OrdinalIgnoreCase);
            }
        }

        return false;
    }

    /// <summary>See <see cref="DomFacts.InheritsDisabled"/>.</summary>
    private bool InheritsDisabled(int index)
    {
        if (NameAt(index) == "OPTION")
        {
            var group = At(_parents, index) ?? -1;
            return group >= 0 && NameAt(group) == "OPTGROUP" && AttributesAt(group).ContainsKey("disabled");
        }

        // A fieldset disables the form controls in it, in its own tree only: not one in a shadow tree whose host it holds. An
        // optgroup is no form control. A control in a shadow tree keeps its own attribute's answer: the snapshot marks nested
        // shadow trees alike, so a fieldset in a component's shadow tree would pass for one in the tree of a control slotted
        // into it from an outer one, which it does not disable.
        if (NameAt(index) == "OPTGROUP" || ScopeOf(index) != -1)
        {
            return false;
        }

        // `child` is the ancestor before `at` in the control's tree: a fieldset's child, when `at` is a fieldset.
        var child = index;
        foreach (var at in AncestorsInTree(index))
        {
            var disabled = NameAt(at) == "FIELDSET" && AttributesAt(at).ContainsKey("disabled");
            if (disabled && NameAt(child) != "LEGEND")
            {
                return true;
            }

            if (disabled)
            {
                // Children follow their parent in the snapshot, in order: the first LEGEND whose parent is the fieldset is its first legend.
                var first = at + 1;
                while (first < _parents.Count && !(_parents[first] == at && NameAt(first) == "LEGEND"))
                {
                    first++;
                }

                if (first != child)
                {
                    return true;
                }
            }

            child = at;
        }

        return false;
    }

    /// <summary>The node indices whose text content holds anything but white space: every ancestor of such a text node.</summary>
    private HashSet<int> NodesWithText()
    {
        var marked = new HashSet<int>();
        for (var index = 0; index < _types.Count; index++)
        {
            if (Snapshot.JsTrim(SourceText(index) ?? "") == "")
            {
                continue;
            }

            for (var at = At(_parents, index) ?? -1; at >= 0 && !marked.Contains(at); at = At(_parents, at) ?? -1)
            {
                marked.Add(at);
            }
        }

        return marked;
    }

    /// <summary>
    /// Each option's value, by node index: its <c>value</c> attribute or else its text, as <c>HTMLOptionElement.value</c> reads it. An
    /// option's text is all the text under it, with ASCII white space collapsed and no other: a no-break space stays one.
    /// </summary>
    private Dictionary<int, string> OptionValues()
    {
        var texts = new Dictionary<int, string>();
        for (var index = 0; index < _names.Count; index++)
        {
            if (NameAt(index) == "OPTION")
            {
                texts[index] = texts.GetValueOrDefault(index) ?? "";
            }

            var text = SourceText(index);
            if (text is null)
            {
                continue;
            }

            var option = At(_parents, index) ?? -1;
            while (option >= 0 && NameAt(option) != "OPTION")
            {
                option = At(_parents, option) ?? -1;
            }

            if (option >= 0)
            {
                texts[option] = (texts.GetValueOrDefault(option) ?? "") + text;
            }
        }

        var values = new Dictionary<int, string>();
        foreach (var (option, text) in texts)
        {
            values[option] = AttributesAt(option).TryGetValue("value", out var value) ? value : AsciiCollapse(text);
        }

        return values;
    }

    /// <summary>Collapses runs of ASCII white space to one space and drops one leading and one trailing space.</summary>
    private static string AsciiCollapse(string text)
    {
        var builder = new StringBuilder(text.Length);
        var inSpace = false;
        foreach (var c in text)
        {
            if (c is '\t' or '\n' or '\f' or '\r' or ' ')
            {
                inSpace = true;
                continue;
            }

            if (inSpace)
            {
                builder.Append(' ');
                inSpace = false;
            }

            builder.Append(c);
        }

        if (inSpace)
        {
            builder.Append(' ');
        }

        var collapsed = builder.ToString();
        if (collapsed.StartsWith(' '))
        {
            collapsed = collapsed[1..];
        }

        return collapsed.EndsWith(' ') ? collapsed[..^1] : collapsed;
    }

    /// <summary>Each select's value, by node index: what its first selected option submits, as <c>HTMLSelectElement.value</c> reads it.</summary>
    private Dictionary<int, string> SelectValues(IReadOnlyList<int> selected, Dictionary<int, string> optionValues)
    {
        var values = new Dictionary<int, string>();
        foreach (var option in selected.Order())
        {
            var select = At(_parents, option) ?? -1;
            while (select >= 0 && NameAt(select) != "SELECT")
            {
                select = At(_parents, select) ?? -1;
            }

            if (select < 0 || values.ContainsKey(select))
            {
                continue;
            }

            values[select] = optionValues.GetValueOrDefault(option) ?? "";
        }

        return values;
    }
}
