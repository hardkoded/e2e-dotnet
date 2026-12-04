// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Engine;

namespace E2E.Electron;

/// <summary>How the window's layout maps the snapshot's device pixels to the viewport's CSS pixels. Upstream's <c>WindowGeometry</c>.</summary>
/// <param name="Scale">Device pixels per CSS pixel.</param>
/// <param name="ScrollX">The visual viewport's horizontal scroll offset, in CSS pixels.</param>
/// <param name="ScrollY">The visual viewport's vertical scroll offset, in CSS pixels.</param>
/// <param name="Width">The viewport's width, in CSS pixels.</param>
/// <param name="Height">The viewport's height, in CSS pixels.</param>
internal sealed record WindowGeometry(double Scale, double ScrollX, double ScrollY, double Width, double Height);

/// <summary><c>Tree</c> is the observation for a model; <c>Node</c> is what a locator reads. Upstream's <c>ProjectionMode</c>.</summary>
internal enum ProjectionMode
{
    /// <summary>The observation for a model.</summary>
    Tree,

    /// <summary>What a locator reads.</summary>
    Node,
}

/// <summary>Upstream's <c>ProjectionOptions</c>.</summary>
internal sealed record ProjectionOptions
{
    public required ProjectionMode Mode { get; init; }

    public required string TestIdAttribute { get; init; }

    /// <summary>Mints a node id from a backend DOM node id; ids carry the window, so a ref never binds in another one.</summary>
    public required Func<int, string> IdOf { get; init; }

    /// <summary>The root's id, stable for the surface.</summary>
    public required string RootId { get; init; }

    /// <summary>What a relative link resolves against: the document's &lt;base href&gt;, else its URL.</summary>
    public string? BaseUrl { get; init; }

    /// <summary>The document's title, the root's name.</summary>
    public string? Title { get; init; }

    /// <summary>Backend ids of elements a locator's CSS selector matched: kept as nodes even where the tree would leave them out.</summary>
    public IReadOnlySet<int>? Keep { get; init; }

    /// <summary>Overrides the mode's node cap; past it nodes are left out and the tree marked truncated.</summary>
    public int? MaxNodes { get; init; }
}

/// <summary>Upstream's <c>Projection</c>.</summary>
/// <param name="Root">The projected tree.</param>
/// <param name="Truncated">Nodes were left out past the node cap. A nested document is never entered; its frame is a node of its own.</param>
internal sealed record Projection(SemanticNode Root, bool Truncated);

/// <summary>
/// Projects one window's Chromium accessibility tree onto the engine contract's semantic tree. The roles, names, values, and states are
/// what Chromium computed (<c>Accessibility.getFullAXTree</c>); the boxes, attributes, and input values come from one DOM snapshot of the
/// same document (<see cref="DomSnapshot"/>), joined on each node's backend DOM node id. <see cref="Fields"/> reads one element; this walks
/// the tree and folds its text. Nothing runs in the page, so an app's content security policy, its frozen globals, and its mutation
/// observers never see a read. Pure: the surface reads the two documents, this turns them into nodes. Port of upstream's <c>tree.ts</c>.
/// .NET-only holder name: C# has no free functions.
/// </summary>
internal static class Tree
{
    /// <summary>Controls that are their text wherever it is drawn: a text query answers with the control, and its state.</summary>
    private static readonly HashSet<string> TextIsTheNode =
    [
        "button",
        "link",
        "heading",
        "tab",
        "menuitem",
        "menuitemcheckbox",
        "menuitemradio",
        "option",
        "checkbox",
        "radio",
        "switch",
        "treeitem",
        "textbox",
        "searchbox",
        "combobox",
    ];

    /// <summary>Roles whose node never reaches the tree: text runs, list bullets, line breaks.</summary>
    private static readonly HashSet<string> DroppedRoles = ["InlineTextBox", "ListMarker", "LineBreak"];

    /// <summary>Upstream's <c>POLICIES</c>: how an observation and a locator's read differ.</summary>
    private static readonly Dictionary<ProjectionMode, ProjectionPolicy> Policies = new()
    {
        [ProjectionMode.Tree] = new ProjectionPolicy
        {
            TextLimit = ObservationLimits.Text,
            NameLimit = ObservationLimits.Name,
            MaxNodes = 5000,
            Attributes = new HashSet<string> { "type", "autocomplete", "href", "role", "placeholder" },
            RedactHref = true,
            EditingHostRole = true,
            CheckableValue = false,
            EmptyState = false,
            DescendantText = false,
            HiddenTestIds = false,
        },
        [ProjectionMode.Node] = new ProjectionPolicy
        {
            TextLimit = int.MaxValue,
            NameLimit = int.MaxValue,
            MaxNodes = int.MaxValue,
            Attributes = null,
            RedactHref = false,
            EditingHostRole = false,
            CheckableValue = true,
            EmptyState = true,
            DescendantText = true,
            HiddenTestIds = true,
        },
    };

    /// <summary>Projects the window's accessibility tree onto the contract's semantic tree. Upstream's <c>projectTree</c>.</summary>
    public static Projection ProjectTree(
        IReadOnlyList<AXNode> axNodes,
        DomSnapshot snapshot,
        WindowGeometry geometry,
        ProjectionOptions options
    )
    {
        var projector = new TreeProjector(axNodes, snapshot, geometry, options);
        var rootNode = axNodes.FirstOrDefault(node => node.ParentId is null) ?? axNodes.FirstOrDefault();
        var children = rootNode is null ? [] : projector.Children(rootNode);
        projector.PlaceAbsent(children);
        var rootName = options.Title ?? Fields.StringOf(rootNode?.Name);
        var root = new SemanticNode(new NodeRef(options.RootId, ""))
        {
            Role = "document",
            Name = string.IsNullOrEmpty(rootName) ? null : Cut(rootName, Policies[options.Mode].NameLimit),
            Rect = new BoundingBox(0, 0, geometry.Width, geometry.Height),
            Children = children.Count == 0 ? null : [.. children.Select(Finish)],
        };
        return new Projection(root, projector.Truncated);
    }

    /// <summary>A name as a person reads it: an icon font's glyph is a picture, not a character, so a button drawn as an icon and "Scan" is named "Scan". A name of glyphs alone is kept as it is, the only name the node has.</summary>
    internal static string SpokenName(string name)
    {
        var spoken = Snapshot.Collapse(ReplaceIconGlyphs(name));
        return spoken == "" ? Snapshot.Collapse(name) : spoken;
    }

    /// <summary>
    /// Replaces each private-use code point (an icon font's glyphs, which Chromium puts in a name from CSS generated content) with a
    /// space: upstream's <c>/\p{Co}/gu</c>. .NET-only form: a code point beyond the BMP is a surrogate pair there.
    /// </summary>
    private static string ReplaceIconGlyphs(string name)
    {
        var builder = new StringBuilder(name.Length);
        foreach (var rune in name.EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) == System.Globalization.UnicodeCategory.PrivateUse)
            {
                builder.Append(' ');
            }
            else
            {
                builder.Append(rune.ToString());
            }
        }

        return builder.ToString();
    }

    private static string Cut(string value, int limit) => value.Length > limit ? value[..limit] : value;

    /// <summary>Whether <c>next</c> starts below <c>previous</c>, which with no white space between them means a block boundary, not inline markup.</summary>
    private static bool StartsNewLine(Draft previous, Draft next) =>
        previous.Rect is { } above && next.Rect is { } below && below.Y >= above.Y + above.Height - 0.5;

    /// <summary>
    /// The text a node reads as: its text runs, and with <paramref name="deep"/> its descendants' too. Runs join as the source has them:
    /// with white space where the source had some or where a block boundary falls, and with none between inline markup
    /// (<c>&lt;span&gt;$&lt;/span&gt;&lt;span&gt;10&lt;/span&gt;</c> reads <c>$10</c>). Two table cells side by side read with a space between
    /// them.
    /// </summary>
    private static string TextOf(Draft draft, bool deep, DomSnapshot snapshot)
    {
        var parts = new List<Draft>();

        void Walk(Draft node)
        {
            foreach (var child in node.Children)
            {
                if (child.IsText)
                {
                    parts.Add(child);
                }
                else if (deep)
                {
                    if (child.Children.Count == 0 && child.Text is not null)
                    {
                        parts.Add(child);
                    }
                    else
                    {
                        Walk(child);
                    }
                }
            }
        }

        Walk(draft);
        var joined = new StringBuilder();
        for (var at = 0; at < parts.Count; at++)
        {
            if (at > 0 && Separated(parts[at - 1], parts[at], snapshot))
            {
                joined.Append(' ');
            }

            joined.Append(parts[at].Text ?? "");
        }

        return Snapshot.Collapse(joined.ToString());
    }

    private static bool Separated(Draft previous, Draft part, DomSnapshot snapshot)
    {
        if (previous.SpaceAfter || part.SpaceBefore)
        {
            return true;
        }

        if (snapshot.CellOf(previous.Order) != snapshot.CellOf(part.Order))
        {
            return true;
        }

        return snapshot.Gap(previous.Order, part.Order) || StartsNewLine(previous, part);
    }

    /// <summary>A draft as a contract node, empty fields left out.</summary>
    private static SemanticNode Finish(Draft draft) =>
        new(new NodeRef(draft.Id, ""))
        {
            Role = draft.Role,
            Name = draft.Name,
            Text = draft.Text,
            Value = draft.Value,
            TestId = draft.TestId,
            InputPurpose = draft.InputPurpose,
            States = StatesOf(draft.States),
            Level = draft.Level,
            Attributes = draft.Attributes,
            Rect = draft.Rect,
            Children = draft.Children.Count == 0 ? null : [.. draft.Children.Select(Finish)],
        };

    /// <summary>The contract's states from the named flags a draft collected; null when it has none. .NET-only: upstream's <c>states</c> is a plain record.</summary>
    private static SemanticNodeStates? StatesOf(Dictionary<string, bool> states)
    {
        if (states.Count == 0)
        {
            return null;
        }

        return new SemanticNodeStates(
            Secure: Flag(states, "secure"),
            Hidden: Flag(states, "hidden"),
            Checked: Flag(states, "checked"),
            Disabled: Flag(states, "disabled"),
            Selected: Flag(states, "selected"),
            Expanded: Flag(states, "expanded"),
            Pressed: Flag(states, "pressed"),
            Focused: Flag(states, "focused"),
            Readonly: Flag(states, "readonly"),
            Empty: Flag(states, "empty")
        );
    }

    private static bool? Flag(Dictionary<string, bool> states, string name) =>
        states.TryGetValue(name, out var value) ? value : null;

    /// <summary>A node under construction: the contract node's fields, mutable, with the text the projection folds. Upstream's <c>Draft</c>.</summary>
    private sealed class Draft
    {
        public required string Id { get; init; }

        public string? Role { get; set; }

        public string? Name { get; set; }

        public string? Text { get; set; }

        public string? Value { get; set; }

        public string? TestId { get; set; }

        public string? InputPurpose { get; set; }

        public required Dictionary<string, bool> States { get; init; }

        public int? Level { get; set; }

        public Dictionary<string, string>? Attributes { get; set; }

        /// <summary>The node's box, which line breaks between text runs are read from too.</summary>
        public BoundingBox? Rect { get; set; }

        public List<Draft> Children { get; set; } = [];

        /// <summary>A text run: its text folds into the parent when it is the parent's only content.</summary>
        public bool IsText { get; init; }

        /// <summary>A run's source had white space before its text, which joining the runs keeps.</summary>
        public bool SpaceBefore { get; init; }

        /// <summary>A run's source had white space after its text, which joining the runs keeps.</summary>
        public bool SpaceAfter { get; init; }

        /// <summary>The node's position in the DOM snapshot, its document order.</summary>
        public required int Order { get; init; }
    }

    /// <summary>One projection: the walk over the accessibility tree, and the state it keeps (the node count, the drafts by backend id). Upstream's <c>TreeProjector</c>.</summary>
    private sealed class TreeProjector
    {
        private readonly Dictionary<int, Draft> _drafted = [];
        private readonly Dictionary<string, AXNode> _nodes = [];
        private readonly DomSnapshot _snapshot;
        private readonly WindowGeometry _geometry;
        private readonly ProjectionOptions _options;
        private readonly ProjectionPolicy _policy;
        private readonly FieldContext _context;
        private readonly string _testIdAttribute;
        private int _kept;

        /// <summary>Starts a projection.</summary>
        public TreeProjector(
            IReadOnlyList<AXNode> axNodes,
            DomSnapshot snapshot,
            WindowGeometry geometry,
            ProjectionOptions options
        )
        {
            foreach (var node in axNodes)
            {
                _nodes[node.NodeId] = node;
            }

            _snapshot = snapshot;
            _geometry = geometry;
            _options = options;
            _policy = options.MaxNodes is { } maxNodes
                ? Policies[options.Mode] with
                {
                    MaxNodes = maxNodes,
                }
                : Policies[options.Mode];
            _context = new FieldContext(_policy, options.TestIdAttribute, options.BaseUrl);
            _testIdAttribute = options.TestIdAttribute.ToLowerInvariant();
        }

        /// <summary>Nodes were left out past the node cap.</summary>
        public bool Truncated { get; private set; }

        public List<Draft> Children(AXNode node) =>
            [.. (node.ChildIds ?? []).SelectMany(id => _nodes.TryGetValue(id, out var child) ? Build(child) : [])];

        /// <summary>
        /// An element a locator asks for that the tree leaves out (<c>hidden</c>, <c>display: none</c>) is still there to count, as on the
        /// web: one a CSS selector matched, and on a locator's read one with a test id. It joins the tree at its place in the document,
        /// under its nearest ancestor that is in the tree, read by the same field rules as any other element.
        /// </summary>
        public void PlaceAbsent(List<Draft> roots)
        {
            var wanted = new HashSet<int>(_options.Keep ?? new HashSet<int>());
            if (_policy.HiddenTestIds)
            {
                // Content under aria-hidden or inert, or behind a modal dialog, is out of the accessibility tree and on screen
                // all the same: a text query finds it, as on the web, on the element that holds the text, each one under the
                // element that hides them. It has no role, so a role query still does not.
                static bool Hides(DomFacts facts) =>
                    string.Equals(
                        facts.Attributes.GetValueOrDefault("aria-hidden"),
                        "true",
                        StringComparison.OrdinalIgnoreCase
                    ) || facts.Attributes.ContainsKey("inert");
                var hiding = new HashSet<int>();
                foreach (var (backendId, facts) in _snapshot.Elements())
                {
                    if (Hides(facts))
                    {
                        hiding.Add(backendId);
                    }
                }

                // A modal dialog showModal() opened holds the rest of the page inert with no attribute: Chromium's tree keeps
                // only the document's root, ignored for the dialog, and the dialog under it, and leaves out what the dialog
                // blocks. The dialog's own content and the elements that hold it are not blocked, so they are not placed.
                var blocking = new HashSet<int>();
                var dialogs = new List<int>();
                foreach (var node in _nodes.Values)
                {
                    if (node.BackendDOMNodeId is not { } backend)
                    {
                        continue;
                    }

                    if (node.Ignored && node.IgnoredReasons?.Any(reason => reason.Name == "activeModalDialog") == true)
                    {
                        blocking.Add(backend);
                    }

                    var index = _snapshot.Element(backend)?.Index;
                    if (
                        !node.Ignored
                        && index is not null
                        && node.Properties?.Any(entry => entry.Name == "modal" && entry.Value.Value is true) == true
                    )
                    {
                        dialogs.Add(index.Value);
                    }
                }

                // A dialog showModal() opened that Chromium does not call modal (`aria-modal="false"`, `role="menu"`) blocks the
                // page all the same, but nothing says which elements hold it: blocking without one would place <body> with the
                // script's source and the dialog's text, so nothing is placed for the dialog, as before.
                if (dialogs.Count == 0)
                {
                    blocking.Clear();
                }

                var holdsDialog = new HashSet<int>(dialogs.SelectMany(index => _snapshot.Ancestors(index)));
                var inDialog = new HashSet<int>(dialogs.SelectMany(index => _snapshot.Subtree(index)));

                // Whether the element hides itself or sits under one that does; a page that hides nothing is not walked.
                bool Hidden(int backend, int index)
                {
                    if (hiding.Count == 0 && blocking.Count == 0)
                    {
                        return false;
                    }

                    if (hiding.Contains(backend))
                    {
                        return true;
                    }

                    if (_snapshot.Ancestors(index).Any(hiding.Contains))
                    {
                        return true;
                    }

                    if (blocking.Count == 0 || holdsDialog.Contains(backend) || inDialog.Contains(index))
                    {
                        return false;
                    }

                    return blocking.Contains(backend) || _snapshot.Ancestors(index).Any(blocking.Contains);
                }

                foreach (var (backend, facts) in _snapshot.Elements())
                {
                    // Elements only: their text runs fold into them, so a locator answers with the element that holds the text.
                    var offTree =
                        !facts.NodeName.StartsWith('#') && facts.Bounds is not null && Hidden(backend, facts.Index);
                    if (facts.Attributes.ContainsKey(_testIdAttribute) || offTree)
                    {
                        wanted.Add(backend);
                    }
                }
            }

            var absent = wanted
                .SelectMany(backend =>
                {
                    var facts = _drafted.ContainsKey(backend) ? null : _snapshot.Element(backend);
                    return facts is null ? [] : new[] { (Backend: backend, Facts: facts) };
                })
                .OrderBy(entry => entry.Facts.Index)
                .ToList();
            foreach (var (backend, facts) in absent)
            {
                var draft = Element(backend, null, facts, "generic");
                var siblings = ParentOf(facts.Index)?.Children ?? roots;
                if (!Fields.IsSecure(facts) && !Fields.IsTextField(facts))
                {
                    AdoptContent(draft, siblings);
                }

                var at = siblings.FindIndex(sibling => sibling.Order > draft.Order);
                siblings.Insert(at < 0 ? siblings.Count : at, draft);
            }
        }

        private List<Draft> Build(AXNode node)
        {
            var chromium = Fields.StringOf(node.Role) ?? "";
            if (Fields.IsHiddenSubtree(node) || DroppedRoles.Contains(chromium))
            {
                return [];
            }

            var backend = node.BackendDOMNodeId;
            var facts = backend is null ? null : _snapshot.Element(backend.Value);
            // The text as rendered, `text-transform` applied, as the web's innerText reads it.
            if (chromium == "StaticText")
            {
                return backend is null ? [] : TextRun(backend.Value, facts, Fields.StringOf(node.Name) ?? "");
            }

            // Chromium leaves the text of a label out once the label names a checkbox or radio, though it is on screen: such
            // a text node reads from the DOM, so the label has text to find and to tap.
            var unnamed = node.Ignored && facts?.Bounds is not null ? _snapshot.SourceText(facts.Index) : null;
            if (backend is not null && unnamed is not null)
            {
                return TextRun(backend.Value, facts, unnamed);
            }

            var (role, silent) = Fields.RoleOf(node, facts, _policy);
            var name = SpokenName(Fields.StringOf(node.Name) ?? "");
            // A container Chromium leaves out, or one that says nothing, gives its place to its children: unless a test id,
            // a name, a locator's selector, or taking focus makes it addressable, so an action reaches it rather than the
            // container its text would fold into.
            var addressable =
                facts?.Attributes.ContainsKey(_testIdAttribute) == true
                || (backend is not null && _options.Keep?.Contains(backend.Value) == true)
                || Fields.IsFocusable(node)
                || (!node.Ignored && name != "");
            if (backend is null)
            {
                return Children(node);
            }

            List<Draft>? children = null;
            if (silent && !addressable)
            {
                children = Children(node);
                // Inline markup splits a sentence into parts (`Order <strong>ABC123</strong>`). A locator finds the sentence
                // on the container that holds all of it, as on the web: a container with text of its own beside other
                // content stays, with its parts under it.
                var sentence = _policy.DescendantText && children.Count > 1 && children.Any(child => child.IsText);
                if (!sentence)
                {
                    return children;
                }
            }

            if (!Take())
            {
                return children ?? [];
            }

            var draft = Element(backend.Value, node, facts, silent ? "generic" : role);
            if (name != "")
            {
                draft.Name = Cut(name, _policy.NameLimit);
            }

            if (Fields.IsSecure(facts))
            {
                return [draft];
            }

            // A native field's inner editor repeats its value as text, which says nothing new. An editing host
            // (contenteditable) keeps its content, which is its text.
            if (!Fields.IsTextField(facts))
            {
                draft.Children = children ?? Children(node);
            }

            FoldText(draft);
            // A closed select's option has no text run: its text is its label, which Chromium names it by.
            if (draft.Text is null && facts?.NodeName == "OPTION" && name != "")
            {
                draft.Text = Cut(name, _policy.TextLimit);
            }

            return [draft];
        }

        /// <summary>Counts one more node against the cap; false once the cap is reached.</summary>
        private bool Take()
        {
            if (_kept >= _policy.MaxNodes)
            {
                Truncated = true;
                return false;
            }

            _kept++;
            return true;
        }

        private List<Draft> TextRun(int backend, DomFacts? facts, string rendered)
        {
            var text = Snapshot.Collapse(rendered);
            if (text == "" || !Take())
            {
                return [];
            }

            var rect = RectOf(facts);
            // The white space comes from the text node's own source: Chromium's name for a run trims what the next element's run follows.
            var source = (facts is null ? null : _snapshot.SourceText(facts.Index)) ?? rendered;
            var run = new Draft
            {
                Id = _options.IdOf(backend),
                Text = Cut(text, _policy.TextLimit),
                States = IsHidden(facts, rect) ? new Dictionary<string, bool> { ["hidden"] = true } : [],
                Rect = rect,
                IsText = true,
                SpaceBefore = source.Length > 0 && Snapshot.IsJsWhitespace(source[0]),
                SpaceAfter = source.Length > 0 && Snapshot.IsJsWhitespace(source[^1]),
                Order = facts?.Index ?? -1,
            };
            _drafted[backend] = run;
            return [run];
        }

        /// <summary>An element's node, without its name, children, or text. <paramref name="node"/> is null for one the accessibility tree leaves out.</summary>
        private Draft Element(int backend, AXNode? node, DomFacts? facts, string role)
        {
            var fields = Fields.ElementFields(node, facts, role, _context);
            var value = fields.Value;
            var rect = RectOf(facts);
            var draft = new Draft
            {
                Id = _options.IdOf(backend),
                Role = role,
                States = fields.States,
                TestId = fields.TestId,
                InputPurpose = fields.InputPurpose,
                Level = fields.Level,
                Attributes = fields.Attributes,
                Value = value is null ? null : Cut(value, _policy.TextLimit),
                Rect = rect,
                IsText = false,
                Order = facts?.Index ?? -1,
            };
            if (IsHidden(facts, rect))
            {
                draft.States["hidden"] = true;
            }

            if (Fields.IsButtonInput(facts) && !string.IsNullOrEmpty(draft.Value))
            {
                draft.Text = draft.Value;
            }

            // What toBeEmpty reads, never on a secure field: a field by its value, anything else by its text content, as the
            // web engine reads it (a select's option text counts, and so does hidden text).
            if (_policy.EmptyState && !Fields.IsSecure(facts))
            {
                draft.States["empty"] = Fields.IsTextField(facts) ? (value ?? "") == "" : facts?.HasText != true;
            }

            _drafted[backend] = draft;
            return draft;
        }

        /// <summary>
        /// Text runs that are the node's only content are the node's text, not nodes of their own. Beside other children they stay nodes,
        /// and an observation does not repeat them on the node; a locator reads all of it, and keeps several runs as nodes so an exact
        /// text query finds each one (<c>&lt;span&gt;Price&lt;/span&gt; &lt;span&gt;$10&lt;/span&gt;</c>).
        /// </summary>
        private void FoldText(Draft draft)
        {
            var onlyText = draft.Children.Count > 0 && draft.Children.All(child => child.IsText);
            if (_policy.DescendantText || onlyText)
            {
                var text = TextOf(draft, _policy.DescendantText, _snapshot);
                if (text != "")
                {
                    draft.Text = Cut(text, _policy.TextLimit);
                }
            }

            if (!onlyText)
            {
                return;
            }

            if (!_policy.DescendantText)
            {
                draft.Children = [];
            }
            else if (draft.Children.Count == 1 && !RunStandsApart(draft, draft.Children[0]))
            {
                draft.Children = [];
            }
        }

        /// <summary>
        /// Whether a node's lone text run stays a node of its own for a locator: the run sits inside elements the tree leaves out
        /// (<c>&lt;div role="toolbar"&gt;&lt;span&gt;Unselect All&lt;/span&gt;&lt;/div&gt;</c>), so the text has a box of its own, which is where a
        /// tap on the text belongs and what a text query on the web answers with. Decided by the document's structure alone, never by where
        /// things are drawn.
        /// </summary>
        private bool RunStandsApart(Draft draft, Draft run)
        {
            if (draft.Role is not null && TextIsTheNode.Contains(draft.Role))
            {
                return false;
            }

            return _snapshot.ParentOf(run.Order) != draft.Order;
        }

        /// <summary>
        /// The content of an element the tree left out. The text runs and elements the tree already holds for it move under it, so its
        /// text is not read twice and a query scoped to it finds them. With no text run among them, the text comes from the DOM: the
        /// elements it adopted may hold only part of it, and hidden content placed under it later has its text there.
        /// </summary>
        private void AdoptContent(Draft draft, List<Draft> siblings)
        {
            var inside = _snapshot.Subtree(draft.Order);
            // Its text runs, and the elements in it the tree kept (a button in a display: contents wrapper), so a query scoped
            // to it finds them.
            var adopted = siblings.Where(sibling => inside.Contains(sibling.Order)).ToList();
            foreach (var child in adopted)
            {
                siblings.Remove(child);
            }

            draft.Children = adopted;
            if (adopted.Any(child => child.IsText))
            {
                FoldText(draft);
                return;
            }

            var text = _snapshot.TextContent(draft.Order);
            if (text != "")
            {
                draft.Text = Cut(text, _policy.TextLimit);
            }
        }

        /// <summary>The nearest DOM ancestor of the node at <paramref name="index"/> that is an element in the tree; null when it sits under the root.</summary>
        private Draft? ParentOf(int index)
        {
            foreach (var backend in _snapshot.Ancestors(index))
            {
                if (_drafted.TryGetValue(backend, out var draft) && !draft.IsText)
                {
                    return draft;
                }
            }

            return null;
        }

        private BoundingBox? RectOf(DomFacts? facts)
        {
            var box = facts?.Bounds;
            if (box is null || box.Count < 4)
            {
                return null;
            }

            var (scale, scrollX, scrollY, _, _) = _geometry;
            return new BoundingBox(box[0] / scale - scrollX, box[1] / scale - scrollY, box[2] / scale, box[3] / scale);
        }

        /// <summary>
        /// Hidden as the web reads it: by its <c>visibility</c>, else by its box. An element with no box of its own
        /// (<c>display: contents</c>) is shown while something inside it is rendered, and a checkbox or radio with none while its label
        /// draws it.
        /// </summary>
        private bool IsHidden(DomFacts? facts, BoundingBox? rect)
        {
            if (facts is null || facts.Invisible)
            {
                return true;
            }

            var sized = rect is not null && rect.Width > 0 && rect.Height > 0;
            if (sized || (rect is null && _snapshot.RendersContent(facts.Index)))
            {
                return false;
            }

            return !(Fields.IsCheckable(facts) && _snapshot.DrawnByLabel(facts.Index));
        }
    }
}
