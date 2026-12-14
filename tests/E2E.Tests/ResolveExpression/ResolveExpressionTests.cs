// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Tests.ResolveExpression;

/// <summary>
/// The reference locator semantics. The screen is an iOS Settings page as the
/// mobile engine projects one: an application node, a navigation bar with a
/// button, a cell echoing its static text, a switch, two fields, a hidden button.
/// Not ported: "refuses a role query whose value is not a string" (the port's role is a typed string).
/// </summary>
public sealed class ResolveExpressionTests
{
    private static readonly SemanticNode[] Settings =
    [
        new SemanticNode(
            new NodeRef("app", ""),
            Role: "application",
            Name: "Settings",
            Text: "Settings",
            Children:
            [
                new SemanticNode(
                    new NodeRef("bar", ""),
                    Role: "navigation",
                    Name: "General",
                    Text: "General",
                    Children:
                    [
                        new SemanticNode(
                            new NodeRef("back", ""),
                            Role: "button",
                            Name: "Back",
                            Text: "Back",
                            TestId: "BackButton"
                        ),
                    ]
                ),
                new SemanticNode(
                    new NodeRef("about", ""),
                    Role: "listitem",
                    Name: "About",
                    Text: "About",
                    TestId: "ABOUT",
                    Children:
                    [
                        new SemanticNode(new NodeRef("about-text", ""), Role: "text", Name: "About", Text: "About"),
                    ]
                ),
                new SemanticNode(
                    new NodeRef("airplane", ""),
                    Role: "switch",
                    Name: "Airplane Mode",
                    Text: "Airplane Mode",
                    States: new SemanticNodeStates(Checked: false)
                ),
                new SemanticNode(
                    new NodeRef("search", ""),
                    Role: "textbox",
                    Name: "Search",
                    Text: "Search",
                    Value: "wifi"
                ),
                new SemanticNode(
                    new NodeRef("password", ""),
                    Role: "textbox",
                    Name: "Password",
                    Text: "Password",
                    InputPurpose: "password",
                    States: new SemanticNodeStates(Secure: true)
                ),
                new SemanticNode(
                    new NodeRef("hidden", ""),
                    Role: "button",
                    Name: "Hidden",
                    Text: "Hidden",
                    States: new SemanticNodeStates(Hidden: true, Disabled: true)
                ),
                new SemanticNode(new NodeRef("scroller", ""), Role: "listitem", Name: "Scroller", Text: "Scroller"),
            ]
        ),
    ];

    private static readonly Screen Screen = ScreenFixture.Create(Settings);

    [Fact]
    public async Task Answers_role_queries_with_name_filters_and_skips_hidden_nodes()
    {
        Assert.Equal(["back"], await Ids(Screen.GetByRole("button")));
        Assert.Equal(["back"], await Ids(Screen.GetByRole("button", "Back")));
        Assert.Equal(["back"], await Ids(Screen.GetByRole("button", new Regex("^ba", RegexOptions.IgnoreCase))));
        Assert.Empty(await Ids(Screen.GetByRole("switch", new RoleOptions { Checked = true })));
        Assert.Equal(["airplane"], await Ids(Screen.GetByRole("switch", new RoleOptions { Checked = false })));
        Assert.Equal(["about", "scroller"], await Ids(Screen.GetByRole("listitem")));
    }

    [Fact]
    public async Task Matches_expanded_false_on_a_collapsed_node_only_not_on_one_that_cannot_expand()
    {
        var controls = ScreenFixture.Create(
            new SemanticNode(
                new NodeRef("menu", ""),
                Role: "button",
                Name: "Menu",
                States: new SemanticNodeStates(Expanded: false)
            ),
            new SemanticNode(
                new NodeRef("open", ""),
                Role: "button",
                Name: "Open",
                States: new SemanticNodeStates(Expanded: true)
            ),
            new SemanticNode(new NodeRef("save", ""), Role: "button", Name: "Save"),
            new SemanticNode(
                new NodeRef("bold", ""),
                Role: "button",
                Name: "Bold",
                States: new SemanticNodeStates(Pressed: false)
            )
        );
        Assert.Equal(["menu"], await Ids(controls.GetByRole("button", new RoleOptions { Expanded = false })));
        Assert.Equal(["open"], await Ids(controls.GetByRole("button", new RoleOptions { Expanded = true })));
        Assert.Equal(
            ["menu", "open", "save", "bold"],
            await Ids(controls.GetByRole("button", new RoleOptions { Pressed = false }))
        );
    }

    [Fact]
    public async Task Requires_a_heading_level_exactly_so_a_tree_without_levels_answers_nothing()
    {
        var headings = ScreenFixture.Create(
            new SemanticNode(new NodeRef("h1", ""), Role: "heading", Level: 1),
            new SemanticNode(new NodeRef("h2", ""), Role: "heading", Level: 2),
            new SemanticNode(new NodeRef("h", ""), Role: "heading")
        );
        Assert.Equal(["h2"], await Ids(headings.GetByRole("heading", new RoleOptions { Level = 2 })));
        Assert.Equal(["h1", "h2", "h"], await Ids(headings.GetByRole("heading")));
        Assert.Empty(await Ids(Screen.GetByRole("listitem", new RoleOptions { Level = 1 })));
    }

    [Fact]
    public async Task Matches_a_text_query_against_what_a_node_shows_and_against_its_name_only_when_it_shows_nothing()
    {
        SemanticNode[] pair =
        [
            new SemanticNode(new NodeRef("label", ""), Role: "text", Name: "Words", Text: "Words"),
            new SemanticNode(new NodeRef("count", ""), Role: "text", Name: "Words", Text: "5"),
            new SemanticNode(new NodeRef("omitted", ""), Role: "button", Name: "Close"),
            new SemanticNode(new NodeRef("empty", ""), Role: "button", Name: "Close", Text: ""),
            new SemanticNode(new NodeRef("blank", ""), Role: "button", Name: "Close", Text: " \n\t"),
        ];
        var screen = ScreenFixture.Create(pair);
        Assert.Equal(["label"], await Ids(screen.GetByText("Words")));
        Assert.Equal(["count"], await Ids(screen.GetByText("5")));
        Assert.Equal(["label", "count"], await Ids(screen.GetByLabel("Words")));
        Assert.Equal(["omitted", "empty", "blank"], await Ids(screen.GetByText("Close")));
        Assert.Equal(["Words", "5", "Close", "Close", "Close"], pair.Select(ExpressionResolution.ShownText));
        // `hasText` reads the name too, so it keeps the value a text query for its label skips.
        Assert.Equal(["label", "count"], await Ids(screen.GetByRole("text").Filter("Words")));
    }

    /// <summary>Partial: the port's role options cannot ask for the hidden state, so the role part is not checked.</summary>
    [Fact]
    public async Task Drops_hidden_nodes_from_the_text_label_and_index_queries_when_it_says_visible()
    {
        Assert.Equal(["hidden"], await Ids(Screen.GetByText("Hidden")));
        Assert.Empty(await Ids(Screen.GetByText("Hidden", new TextMatchOptions { Visible = true })));
        Assert.Equal(["search"], await Ids(Screen.GetByLabel("Search", new TextMatchOptions { Visible = true })));
        Assert.Equal(
            ["about-text"],
            await Ids(Screen.GetByText("About", new TextMatchOptions { Visible = true }).Last())
        );
    }

    [Fact]
    public async Task Answers_label_text_display_value_placeholder_and_test_id_queries()
    {
        Assert.Equal(["search"], await Ids(Screen.GetByLabel("Search")));
        Assert.Equal(["about-text"], await Ids(Screen.GetByText("About")));
        Assert.Equal(["about-text"], await Ids(Screen.GetByText("abo", exact: false)));
        Assert.Equal(["search"], await Ids(Screen.GetByDisplayValue("wifi")));
        Assert.Empty(await Ids(Screen.GetByDisplayValue("hunter2")));
        Assert.Equal(["about"], await Ids(Screen.GetByTestId("ABOUT")));
        Assert.Empty(await Ids(Screen.GetByPlaceholder("anything")));
        // The port's node carries the placeholder as a field; upstream's carries it as an attribute.
        var field = ScreenFixture.Create(
            new SemanticNode(
                new NodeRef("email", ""),
                Role: "textbox",
                Attributes: new Dictionary<string, string> { ["placeholder"] = "you@example.test" }
            )
        );
        Assert.Equal(["email"], await Ids(field.GetByPlaceholder("you@example.test")));
    }

    [Fact]
    public async Task Answers_text_and_label_queries_with_the_innermost_match_when_an_ancestor_echoes_the_text()
    {
        Assert.Equal(
            ["text"],
            (await Screen.GetByText("About").ResolveAsync(CancellationToken.None)).Select(match => match.Role)
        );
        Assert.Equal(["about-text"], await Ids(Screen.GetByLabel("About")));

        // The echoing cell still answers role queries, and filters by its subtree text.
        Assert.Equal(["about"], await Ids(Screen.GetByRole("listitem", "About")));
        Assert.Equal(["about"], await Ids(Screen.GetByRole("listitem").Filter("About")));
    }

    [Fact]
    public async Task Reads_text_from_the_name_or_the_visible_text()
    {
        var nodes = ScreenFixture.Create(
            new SemanticNode(new NodeRef("named", ""), Role: "button", Name: "Save"),
            new SemanticNode(new NodeRef("texted", ""), Text: "Save"),
            new SemanticNode(new NodeRef("other", ""), Name: "Cancel")
        );
        Assert.Equal(["named", "texted"], await Ids(nodes.GetByText("Save")));
        Assert.Equal(["named"], await Ids(nodes.GetByLabel("Save")));
    }

    [Fact]
    public async Task Scopes_filters_and_indexes()
    {
        Assert.Equal(["back"], await Ids(Screen.GetByRole("navigation").GetByRole("button")));
        Assert.Equal(["about"], await Ids(Screen.GetByRole("listitem").Filter("About")));
        Assert.Equal(["about"], await Ids(Screen.GetByRole("listitem").Filter(Screen.GetByRole("text"))));
        Assert.Equal(["about"], await Ids(Screen.GetByRole("listitem").First()));
        Assert.Equal(["scroller"], await Ids(Screen.GetByRole("listitem").Last()));
        Assert.Empty(await Ids(Screen.GetByRole("listitem").Nth(5)));
    }

    [Fact]
    public async Task Searches_strict_descendants_of_a_scope_each_once_in_document_order()
    {
        Assert.Empty(await Ids(Screen.GetByRole("application").GetByRole("application")));
        var nested = ScreenFixture.Create(
            new SemanticNode(
                new NodeRef("outer", ""),
                Role: "group",
                Children:
                [
                    new SemanticNode(
                        new NodeRef("inner", ""),
                        Role: "group",
                        Children: [new SemanticNode(new NodeRef("leaf", ""), Role: "button")]
                    ),
                    new SemanticNode(new NodeRef("sibling", ""), Role: "button"),
                ]
            )
        );
        Assert.Equal(["leaf", "sibling"], await Ids(nested.GetByRole("group").GetByRole("button")));
        Assert.Empty(await Ids(nested.GetByRole("list").GetByRole("button")));
    }

    [Fact]
    public async Task Resolves_has_inside_each_candidate_never_against_the_whole_screen()
    {
        var list = ScreenFixture.Create(
            new SemanticNode(
                new NodeRef("alpha", ""),
                Role: "listitem",
                Text: "Alpha",
                Children: [new SemanticNode(new NodeRef("remove", ""), Role: "button", Name: "Remove")]
            ),
            new SemanticNode(
                new NodeRef("beta", ""),
                Role: "listitem",
                Text: "Beta",
                Children: [new SemanticNode(new NodeRef("note", ""), Role: "text", Text: "Read only")]
            )
        );
        var items = list.GetByRole("listitem");
        Assert.Equal(["alpha"], await Ids(items.Filter(list.GetByRole("button", "Remove"))));
        Assert.Equal(["beta"], await Ids(items.Filter(list.GetByText("Read only"))));
        Assert.Empty(await Ids(items.Filter(list.GetByRole("link"))));
        Assert.Equal(["alpha"], await Ids(items.Filter("Alpha").Filter(list.GetByRole("button"))));
        Assert.Empty(await Ids(items.Filter("Beta").Filter(list.GetByRole("button"))));
    }

    [Fact]
    public async Task Matches_hasText_against_the_name_text_or_value_of_the_node_or_a_descendant()
    {
        var rows = ScreenFixture.Create(
            new SemanticNode(
                new NodeRef("by-value", ""),
                Role: "row",
                Children: [new SemanticNode(new NodeRef("field", ""), Role: "textbox", Value: "draft")]
            ),
            new SemanticNode(new NodeRef("by-name", ""), Role: "row", Name: "draft"),
            new SemanticNode(new NodeRef("other", ""), Role: "row", Text: "final")
        );
        Assert.Equal(["by-value", "by-name"], await Ids(rows.GetByRole("row").Filter("draft")));
        Assert.Equal(["other"], await Ids(rows.GetByRole("row").Filter(new Regex("FIN", RegexOptions.IgnoreCase))));
    }

    [Fact]
    public async Task Keeps_every_innermost_text_match_however_deep_or_far_apart_the_echoes_are()
    {
        var echoes = ScreenFixture.Create(
            new SemanticNode(
                new NodeRef("screen", ""),
                Role: "application",
                Name: "Save",
                Children:
                [
                    new SemanticNode(
                        new NodeRef("form", ""),
                        Name: "Save",
                        Children:
                        [
                            new SemanticNode(
                                new NodeRef("row", ""),
                                Name: "Save",
                                Children: [new SemanticNode(new NodeRef("label", ""), Text: "Save")]
                            ),
                            new SemanticNode(new NodeRef("note", ""), Text: "Draft"),
                        ]
                    ),
                    new SemanticNode(
                        new NodeRef("footer", ""),
                        Children:
                        [
                            new SemanticNode(
                                new NodeRef("button", ""),
                                Name: "Save",
                                Children: [new SemanticNode(new NodeRef("icon", ""), Text: "Draft")]
                            ),
                        ]
                    ),
                ]
            ),
            new SemanticNode(new NodeRef("toast", ""), Text: "Save")
        );
        Assert.Equal(["label", "button", "toast"], await Ids(echoes.GetByText("Save")));
        // Inside a scope the scope's own echo is not a candidate, and its innermost match still wins.
        Assert.Empty(await Ids(echoes.GetByText("Draft").GetByText("Save")));
        Assert.Equal(["label", "button"], await Ids(echoes.GetByRole("application").GetByText("Save")));
    }

    [Fact]
    public async Task Resolves_a_nested_has_inside_the_subtree_of_each_enclosing_match()
    {
        var table = ScreenFixture.Create(
            new SemanticNode(
                new NodeRef("t1", ""),
                Role: "table",
                Children:
                [
                    new SemanticNode(
                        new NodeRef("r1", ""),
                        Role: "row",
                        Children: [new SemanticNode(new NodeRef("c1", ""), Role: "cell", Text: "Paid")]
                    ),
                    new SemanticNode(
                        new NodeRef("r2", ""),
                        Role: "row",
                        Children:
                        [
                            new SemanticNode(new NodeRef("c2", ""), Role: "cell", Text: "Due"),
                            new SemanticNode(new NodeRef("b2", ""), Role: "button", Name: "Pay"),
                        ]
                    ),
                ]
            ),
            new SemanticNode(
                new NodeRef("t2", ""),
                Role: "table",
                Children:
                [
                    new SemanticNode(
                        new NodeRef("r3", ""),
                        Role: "row",
                        Children: [new SemanticNode(new NodeRef("c3", ""), Role: "cell", Text: "Due")]
                    ),
                ]
            )
        );
        var dueRows = table.GetByRole("row").Filter(has: table.GetByText("Due"));
        var payable = dueRows.Filter(has: table.GetByRole("button"));
        Assert.Equal(["t1"], await Ids(table.GetByRole("table").Filter(has: payable)));
        Assert.Equal(["t2"], await Ids(table.GetByRole("table").Filter(has: dueRows, hasNot: payable)));
        Assert.Equal(
            ["t1"],
            await Ids(table.GetByRole("table").Filter(has: table.GetByText("Paid").Or(table.GetByRole("button"))))
        );
        // A union inside a scope answers in document order, each node once.
        Assert.Equal(["c1", "c2", "b2", "c3"], await Ids(table.GetByRole("button").Or(table.GetByRole("cell"))));
    }

    [Fact]
    public void Reads_text_from_the_visible_text_alone_when_the_engine_asks_as_a_browser_does()
    {
        SemanticNode[] nodes =
        [
            new SemanticNode(new NodeRef("label", ""), Text: "Email"),
            new SemanticNode(new NodeRef("field", ""), Role: "textbox", Name: "Email"),
            new SemanticNode(new NodeRef("button", ""), Role: "button", Name: "Email", Text: "Email"),
        ];
        var options = new ResolveExpressionOptions { TextQuery = E2E.Engine.TextQuery.Text };
        Assert.Equal(
            ["label", "button"],
            ExpressionResolution
                .ResolveExpression(new LocatorExpression { Kind = "text", Value = "Email" }, nodes, options)
                .Select(found => found.Ref.Id)
        );
        Assert.Equal(
            ["field", "button"],
            ExpressionResolution
                .ResolveExpression(new LocatorExpression { Kind = "label", Value = "Email" }, nodes, options)
                .Select(found => found.Ref.Id)
        );
    }

    [Fact]
    public void Matches_label_queries_against_provided_labels_instead_of_name()
    {
        SemanticNode[] nodes =
        [
            new SemanticNode(new NodeRef("button", ""), Role: "button", Name: "Contacts", Text: "Contacts"),
            new SemanticNode(
                new NodeRef("tablist", ""),
                Role: "tablist",
                Children: [new SemanticNode(new NodeRef("tab", ""), Role: "tab", Name: "Contacts", Text: "C")]
            ),
            new SemanticNode(new NodeRef("field", ""), Role: "textbox", Name: "Email address"),
        ];
        var labelled = new Dictionary<string, IReadOnlyList<string>>
        {
            ["tab"] = ["Contacts"],
            ["tablist"] = ["Contacts"],
            ["field"] = ["Email   address", "Work email"],
        };
        IEnumerable<string> ResolveLabel(LocatorExpression expression) =>
            ExpressionResolution
                .ResolveExpression(
                    expression,
                    nodes,
                    new ResolveExpressionOptions { Labels = found => labelled.GetValueOrDefault(found.Ref.Id) }
                )
                .Select(found => found.Ref.Id);

        // Keep every labelled match, like a browser label query, so the tab doesn't hide the tablist.
        Assert.Equal(["tablist", "tab"], ResolveLabel(new LocatorExpression { Kind = "label", Value = "Contacts" }));
        Assert.Equal(["field"], ResolveLabel(new LocatorExpression { Kind = "label", Value = "Email address" }));
        Assert.Equal(
            ["field"],
            ResolveLabel(
                new LocatorExpression
                {
                    Kind = "label",
                    Value = "work",
                    Exact = false,
                }
            )
        );
        Assert.Equal(
            ["field"],
            ResolveLabel(
                LocatorExpression.For(
                    "label",
                    TextMatch.FromRegex(new Regex("^Work", RegexOptions.None, TimeSpan.FromSeconds(5))),
                    new TextMatchOptions(),
                    "label"
                )
            )
        );
        Assert.Empty(ResolveLabel(new LocatorExpression { Kind = "label", Value = "Email" }));
    }

    [Fact]
    public void Keeps_matching_parents_before_their_children_across_roots_and_respects_the_accessibility_tree()
    {
        SemanticNode[] nodes =
        [
            new SemanticNode(
                new NodeRef("outer", ""),
                Role: "group",
                Children: [new SemanticNode(new NodeRef("inner", ""), Role: "group")]
            ),
            new SemanticNode(
                new NodeRef("excluded", ""),
                Role: "group",
                Children: [new SemanticNode(new NodeRef("last", ""), Role: "group")]
            ),
        ];
        var groups = new LocatorExpression { Kind = "role", Role = "group" };
        var options = new ResolveExpressionOptions { OffTree = item => item.Ref.Id == "excluded" };
        var matches = ExpressionResolution.ResolveExpression(groups, nodes, options);
        Assert.Equal(["outer", "inner", "last"], matches.Select(match => match.Ref.Id));
        var last = ExpressionResolution.ResolveExpression(
            new LocatorExpression
            {
                Kind = "index",
                Source = groups,
                Index = LocatorExpression.LastIndex,
            },
            nodes,
            options
        );
        Assert.Equal(matches.TakeLast(1), last);
    }

    // Upstream's ResolveExpressionOptions.offTree (tester-army/e2e#2719): a role query leaves out a node out of the
    // accessibility tree though it renders; other kinds and a visible query keep it.
    [Fact]
    public void Leaves_out_an_off_tree_node_for_a_role_query_only()
    {
        SemanticNode[] nodes =
        [
            new SemanticNode(new NodeRef("shown", ""), Role: "button", Name: "Save", Text: "Save"),
            new SemanticNode(new NodeRef("off", ""), Role: "button", Name: "Save", Text: "Save"),
        ];
        var options = new ResolveExpressionOptions { OffTree = node => node.Ref.Id == "off" };
        var role = new LocatorExpression
        {
            Kind = "role",
            Role = "button",
            Value = "Save",
        };

        Assert.Equal(
            ["shown"],
            ExpressionResolution.ResolveExpression(role, nodes, options).Select(found => found.Ref.Id)
        );
        Assert.Equal(
            ["shown", "off"],
            ExpressionResolution
                .ResolveExpression(new LocatorExpression { Kind = "text", Value = "Save" }, nodes, options)
                .Select(found => found.Ref.Id)
        );
        Assert.Equal(
            ["shown", "off"],
            ExpressionResolution
                .ResolveExpression(
                    new LocatorExpression
                    {
                        Kind = "role",
                        Role = "button",
                        Visible = true,
                    },
                    nodes
                )
                .Select(found => found.Ref.Id)
        );
        // Without the option a role query reads the hidden state alone, as before.
        Assert.Equal(
            ["shown", "off"],
            ExpressionResolution.ResolveExpression(role, nodes).Select(found => found.Ref.Id)
        );
    }

    [Fact]
    public void Answers_a_scoped_text_query_with_the_scope_itself_when_the_text_is_its_own_only_when_the_engine_asks()
    {
        SemanticNode[] nodes =
        [
            new SemanticNode(new NodeRef("toast", ""), TestId: "toast", Text: "Saved"),
            new SemanticNode(
                new NodeRef("card", ""),
                TestId: "card",
                Text: "Saved",
                Children: [new SemanticNode(new NodeRef("line", ""), Text: "Saved")]
            ),
        ];
        var options = new ResolveExpressionOptions { TextQuery = E2E.Engine.TextQuery.Text };
        static LocatorExpression Scoped(string testId) =>
            new()
            {
                Kind = "text",
                Value = "Saved",
                Parent = new LocatorExpression { Kind = "testid", Value = testId },
            };

        static IEnumerable<string> Found(
            LocatorExpression expression,
            SemanticNode[] nodes,
            ResolveExpressionOptions? options = null
        ) => ExpressionResolution.ResolveExpression(expression, nodes, options).Select(found => found.Ref.Id);

        Assert.Equal(["toast"], Found(Scoped("toast"), nodes, options));
        Assert.Equal(["line"], Found(Scoped("card"), nodes, options));
        Assert.Empty(Found(Scoped("toast"), nodes));
        // Only a text query: a label names what is inside the scope, never the scope by its own name.
        SemanticNode[] named =
        [
            new SemanticNode(new NodeRef("group", ""), TestId: "group", Name: "Saved", Text: "Saved"),
        ];
        var labelled = new LocatorExpression
        {
            Kind = "label",
            Value = "Saved",
            Parent = new LocatorExpression { Kind = "testid", Value = "group" },
        };
        Assert.Empty(Found(labelled, named, options));
    }

    /// <summary>A custom node of the <c>native</c> type, as an engine with its own selectors makes one.</summary>
    private static LocatorExpression Native(string value) =>
        new()
        {
            Kind = "custom",
            Type = "native",
            CustomValue = value,
        };

    [Fact]
    public void Hands_a_custom_node_to_the_engine_hook_and_refuses_one_without_it()
    {
        IReadOnlyList<SemanticNode> ByTestId(
            LocatorExpression expression,
            IReadOnlyList<SemanticNode> candidates,
            Func<LocatorExpression, IReadOnlyList<SemanticNode>> _
        ) => [.. candidates.Where(candidate => $"id={candidate.TestId ?? ""}" == expression.CustomValue?.AsString())];

        var options = new ResolveExpressionOptions { Custom = ByTestId };
        Assert.Equal(
            ["about"],
            ExpressionResolution.ResolveExpression(Native("id=ABOUT"), Settings, options).Select(m => m.Ref.Id)
        );
        Assert.Empty(
            ExpressionResolution.ResolveExpression(
                new LocatorExpression
                {
                    Kind = "filter",
                    Source = Screen.GetByRole("listitem").Query,
                    Has = Native("id=BackButton"),
                },
                Settings,
                options
            )
        );
        var refused = Assert.Throws<EngineException>(() =>
            ExpressionResolution.ResolveExpression(Native("id=ABOUT"), Settings)
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
        Assert.Contains("\"native\"", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Lets_the_hook_resolve_the_source_a_custom_node_wraps_over_the_same_range()
    {
        var framed = new LocatorExpression
        {
            Kind = "custom",
            Type = "frame",
            CustomValue = "iframe",
            Source = Screen.GetByRole("button").Query,
        };
        IReadOnlyList<SemanticNode> ViaSource(
            LocatorExpression expression,
            IReadOnlyList<SemanticNode> _,
            Func<LocatorExpression, IReadOnlyList<SemanticNode>> resolve
        ) => expression.Source is null ? [] : resolve(expression.Source);

        Assert.Equal(
            ["back"],
            ExpressionResolution
                .ResolveExpression(framed, Settings, new ResolveExpressionOptions { Custom = ViaSource })
                .Select(m => m.Ref.Id)
        );
    }

    [Fact]
    public void Hands_a_custom_node_inside_has_only_the_descendants_of_each_candidate()
    {
        var seen = new List<string[]>();
        var items = new SemanticNode[]
        {
            new SemanticNode(
                new NodeRef("a", ""),
                Role: "listitem",
                Children: [new SemanticNode(new NodeRef("a1", ""))]
            ),
            new SemanticNode(new NodeRef("b", ""), Role: "listitem"),
        };
        var expression = new LocatorExpression
        {
            Kind = "filter",
            Source = Screen.GetByRole("listitem").Query,
            Has = Native("*"),
        };

        var matches = ExpressionResolution.ResolveExpression(
            expression,
            items,
            new ResolveExpressionOptions
            {
                Custom = (_, candidates, _) =>
                {
                    seen.Add([.. candidates.Select(candidate => candidate.Ref.Id)]);
                    return candidates;
                },
            }
        );

        Assert.Equal(["a"], matches.Select(match => match.Ref.Id));
        Assert.Equal(2, seen.Count);
        Assert.Equal(["a1"], seen[0]);
        Assert.Empty(seen[1]);
    }

    [Fact]
    public void Hands_a_scoped_custom_node_the_descendants_of_every_scope_match_in_one_call_and_refuses_before_resolving_the_scope_without_a_hook()
    {
        var seen = new List<string[]>();
        IReadOnlyList<SemanticNode> All(
            LocatorExpression _,
            IReadOnlyList<SemanticNode> candidates,
            Func<LocatorExpression, IReadOnlyList<SemanticNode>> __
        )
        {
            seen.Add([.. candidates.Select(candidate => candidate.Ref.Id)]);
            return candidates;
        }

        static SemanticNode Leaf(string id, string? role = null, SemanticNode[]? children = null) =>
            new(new NodeRef(id, ""), Role: role, Children: children);

        SemanticNode[] lists =
        [
            Leaf("l1", "list", [Leaf("a"), Leaf("l2", "list", [Leaf("b")])]),
            Leaf("c"),
            Leaf("l3", "list", [Leaf("d")]),
        ];
        static LocatorExpression Scoped(LocatorExpression scope) => Native("*") with { Parent = scope };
        var options = new ResolveExpressionOptions { Custom = All };
        var list = new LocatorExpression { Kind = "role", Role = "list" };

        // Nested scopes merge, so `b` is a candidate once; `c` and the scope matches themselves are none.
        Assert.Equal(
            ["a", "l2", "b", "d"],
            ExpressionResolution.ResolveExpression(Scoped(list), lists, options).Select(match => match.Ref.Id)
        );
        Assert.Equal(
            [
                ["a", "l2", "b", "d"],
            ],
            seen
        );
        // A scope that matches nothing still hands the hook its node, so a malformed one fails.
        Assert.Empty(
            ExpressionResolution.ResolveExpression(
                Scoped(new LocatorExpression { Kind = "role", Role = "table" }),
                lists,
                options
            )
        );
        Assert.Empty(seen[^1]);
        // A role query with a pattern would throw ENGINE_FAILURE if the scope were resolved first.
        var malformed = Screen.GetByRole("list", new Regex("list")).Query;
        Assert.Equal(
            "UNSUPPORTED_CAPABILITY",
            Assert.Throws<EngineException>(() => ExpressionResolution.ResolveExpression(Scoped(malformed), lists)).Code
        );
    }

    [Fact]
    public void Lets_the_hook_of_a_scoped_custom_node_resolve_its_source_inside_the_scope_only_in_document_order()
    {
        IReadOnlyList<SemanticNode> ViaSource(
            LocatorExpression expression,
            IReadOnlyList<SemanticNode> _,
            Func<LocatorExpression, IReadOnlyList<SemanticNode>> resolve
        ) => expression.Source is null ? [] : resolve(expression.Source);

        static SemanticNode Node(string id, string? role = null, SemanticNode[]? children = null) =>
            new(new NodeRef(id, ""), Role: role, Children: children);

        SemanticNode[] page =
        [
            Node("outside-before", "button"),
            Node("form-1", "form", [Node("a", "button"), Node("b", "button")]),
            Node("outside-between", "button"),
            Node("form-2", "form", [Node("c", "button")]),
            Node("outside-after", "button"),
        ];
        static LocatorExpression Framed(LocatorExpression scope, LocatorExpression source) =>
            new()
            {
                Kind = "custom",
                Type = "frame",
                CustomValue = "iframe",
                Source = source,
                Parent = scope,
            };
        static LocatorExpression Role(string role) => new() { Kind = "role", Role = role };
        var options = new ResolveExpressionOptions { Custom = ViaSource };

        Assert.Equal(
            ["a", "b", "c"],
            ExpressionResolution
                .ResolveExpression(Framed(Role("form"), Role("button")), page, options)
                .Select(match => match.Ref.Id)
        );
        // An index the source carries picks within each scope match on its own, including nested scopes.
        var first = new LocatorExpression
        {
            Kind = "index",
            Source = Role("button"),
            Index = 0,
        };
        Assert.Equal(
            ["a", "c"],
            ExpressionResolution
                .ResolveExpression(Framed(Role("form"), first), page, options)
                .Select(match => match.Ref.Id)
        );
        SemanticNode[] nested =
        [
            Node(
                "outer",
                "form",
                [Node("a", "button"), Node("inner", "form", [Node("b", "button"), Node("c", "button")])]
            ),
        ];
        Assert.Equal(
            ["a", "b"],
            ExpressionResolution
                .ResolveExpression(Framed(Role("form"), first), nested, options)
                .Select(match => match.Ref.Id)
        );
        Assert.Empty(ExpressionResolution.ResolveExpression(Framed(Role("table"), Role("button")), page, options));

        // An unsupported nested selector still fails even when the scope matches nothing or only leaves.
        var unsupportedNested = new LocatorExpression
        {
            Kind = "custom",
            Type = "unknown",
            CustomValue = "x",
        };
        IReadOnlyList<SemanticNode> OnlyFrame(
            LocatorExpression expression,
            IReadOnlyList<SemanticNode> _,
            Func<LocatorExpression, IReadOnlyList<SemanticNode>> resolve
        ) =>
            expression.Type != "frame" ? throw new InvalidOperationException("UNSUPPORTED")
            : expression.Source is null ? []
            : resolve(expression.Source);
        var onlyFrame = new ResolveExpressionOptions { Custom = OnlyFrame };
        Assert.Equal(
            "UNSUPPORTED",
            Assert
                .Throws<InvalidOperationException>(() =>
                    ExpressionResolution.ResolveExpression(Framed(Role("table"), unsupportedNested), page, onlyFrame)
                )
                .Message
        );
        SemanticNode[] leafOnly = [Node("empty-form", "form")];
        Assert.Equal(
            "UNSUPPORTED",
            Assert
                .Throws<InvalidOperationException>(() =>
                    ExpressionResolution.ResolveExpression(Framed(Role("form"), unsupportedNested), leafOnly, onlyFrame)
                )
                .Message
        );
    }

    private static async Task<IEnumerable<string>> Ids(Locator locator) =>
        (await locator.ResolveAsync(CancellationToken.None)).Select(match => match.Ref.Id);
}
