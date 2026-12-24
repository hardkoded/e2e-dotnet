// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Engine;
using static E2E.Mobile.Tests.RawNodes;

namespace E2E.Mobile.Tests.Locate;

public sealed class LocatorExpressionsOverADeviceSnapshotTests
{
    private static TextMatch Exact(string value) => TextMatch.FromString(value);

    private static LocatorExpression Role(string role, TextMatch? name = null, RoleOptions? options = null) =>
        LocatorExpression.ForRole(role, name, options ?? new RoleOptions());

    private static LocatorExpression Text(string kind, string value, bool visible = false, bool exact = true) =>
        LocatorExpression.For(
            kind,
            Exact(value),
            new TextMatchOptions { Exact = exact, Visible = visible },
            nameof(value)
        );

    private sealed record Capture(RawNode[] Nodes, ViewportSize? Viewport);

    /// <summary>A query over a snapshot captured on a real device, answered with the matches' test ids.</summary>
    private static Func<string, string, List<string?>> Captured(MobilePlatform platform, string scenario)
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "snapshots",
            platform == MobilePlatform.Android ? "android" : "ios",
            scenario + ".json"
        );
        var raw = JsonSerializer.Deserialize<Capture>(
            File.ReadAllText(path),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }
        )!;
        var counter = 0;
        var index = SnapshotProjection.ProjectSnapshot(raw.Nodes, () => $"n{++counter}", raw.Viewport).Index;
        return (kind, value) =>
            [.. DeviceLocator.ResolveExpression(Text(kind, value), index, platform).Select(entry => entry.Node.TestId)];
    }

    private static List<string> Names(LocatorExpression expression)
    {
        var index = Project(SettingsNodes).Index;
        return
        [
            .. DeviceLocator
                .ResolveExpression(expression, index, MobilePlatform.Ios)
                .Select(entry => entry.Node.Name ?? ""),
        ];
    }

    [Fact]
    public void Answers_role_queries_with_name_filters_and_skips_hidden_nodes()
    {
        Assert.Equal(["Back"], Names(Role("button")));
        Assert.Equal(["Back"], Names(Role("button", Exact("Back"))));
        Assert.Equal(["Back"], Names(Role("button", TextMatch.FromRegex(new Regex("^ba", RegexOptions.IgnoreCase)))));
        Assert.Empty(Names(Role("switch", options: new RoleOptions { Checked = true })));
        Assert.Equal(["Airplane Mode"], Names(Role("switch", options: new RoleOptions { Checked = false })));
    }

    [Fact]
    public void Matches_expanded_false_on_a_collapsed_node_only_not_on_one_that_cannot_expand()
    {
        RawNode[] nodes =
        [
            new()
            {
                Ref = "@e1",
                Index = 0,
                Depth = 0,
                Type = "application",
                Label = "Shop",
                Rect = new Rect(0, 0, 390, 844),
            },
            new()
            {
                Ref = "@e2",
                Index = 1,
                ParentIndex = 0,
                Depth = 1,
                Type = "Other",
                Label = "Size",
                Value = "combo box, collapsed",
                Rect = new Rect(0, 100, 390, 44),
            },
            new()
            {
                Ref = "@e3",
                Index = 2,
                ParentIndex = 0,
                Depth = 1,
                Type = "Other",
                Label = "Color",
                Value = "combo box, expanded",
                Rect = new Rect(0, 150, 390, 44),
            },
            new()
            {
                Ref = "@e4",
                Index = 3,
                ParentIndex = 0,
                Depth = 1,
                Type = "Other",
                Label = "Store",
                Value = "combo box",
                Rect = new Rect(0, 200, 390, 44),
            },
        ];
        var counter = 0;
        var index = SnapshotProjection.ProjectSnapshot(nodes, () => $"n{++counter}").Index;
        List<string> Combos(RoleOptions options) =>
            [
                .. DeviceLocator
                    .ResolveExpression(Role("combobox", options: options), index, MobilePlatform.Ios)
                    .Select(entry => entry.Node.Name ?? ""),
            ];
        Assert.Equal(["Size"], Combos(new RoleOptions { Expanded = false }));
        Assert.Equal(["Color"], Combos(new RoleOptions { Expanded = true }));
        Assert.Equal(["Size", "Color", "Store"], Combos(new RoleOptions()));
        Assert.Equal(["Size", "Color", "Store"], Combos(new RoleOptions { Pressed = false }));
    }

    [Fact]
    public void Matches_a_mixed_checkbox_on_neither_checked_state()
    {
        var all = N("@e2", index: 1, parentIndex: 0, depth: 1, type: "checkbox", label: "All") with
        {
            CheckedIsMixed = true,
        };
        RawNode[] nodes =
        [
            N("@e1", index: 0, depth: 0, type: "application", label: "Shop", rect: R(0, 0, 390, 844)),
            all,
            N("@e3", index: 2, parentIndex: 0, depth: 1, type: "checkbox", label: "Milk", @checked: false),
        ];
        var counter = 0;
        var index = SnapshotProjection.ProjectSnapshot(nodes, () => $"n{++counter}").Index;
        List<string> Boxes(RoleOptions options) =>
            [
                .. DeviceLocator
                    .ResolveExpression(Role("checkbox", options: options), index, MobilePlatform.Ios)
                    .Select(entry => entry.Node.Name ?? ""),
            ];
        Assert.Equal(["Milk"], Boxes(new RoleOptions { Checked = false }));
        Assert.Empty(Boxes(new RoleOptions { Checked = true }));
        Assert.Equal(["All", "Milk"], Boxes(new RoleOptions()));
    }

    [Fact]
    public void Drops_hidden_nodes_from_any_query_kind_when_it_says_visible()
    {
        Assert.Equal(["Hidden"], Names(Text("text", "Hidden")));
        Assert.Empty(Names(Text("text", "Hidden", visible: true)));

        // Upstream also names `states: { hidden: true }` on this role query. A role query here has no hidden state.
        Assert.Equal(["Back"], Names(Role("button", options: new RoleOptions { Visible = true })));
        Assert.Equal(["Search"], Names(Text("label", "Search", visible: true)));
        Assert.Equal(
            ["About"],
            Names(
                new LocatorExpression
                {
                    Kind = "index",
                    Source = Text("text", "About", visible: true),
                    Index = LocatorExpression.LastIndex,
                }
            )
        );
    }

    [Fact]
    public void Answers_label_text_display_value_and_test_id_queries()
    {
        Assert.Equal(["Search"], Names(Text("label", "Search")));
        Assert.Equal(["About"], Names(Text("text", "About")));
        Assert.Equal(["About"], Names(Text("text", "abo", exact: false)));
        Assert.Equal(["Search"], Names(Text("displayValue", "wifi")));
        Assert.Empty(Names(Text("displayValue", "hunter2")));
        Assert.Equal(["About"], Names(Text("testid", "ABOUT")));
        Assert.Empty(Names(Text("placeholder", "anything")));
    }

    [Fact]
    public void Finds_a_described_Android_node_by_the_text_it_shows_and_by_its_description_only_as_a_label()
    {
        var found = Captured(MobilePlatform.Android, "control-inventory");
        // A text view the app describes.
        Assert.Equal(["inventory-header"], found("text", "Plain controls, every state exposed"));
        Assert.Empty(found("text", "Inventory heading"));
        Assert.Equal(["inventory-header"], found("label", "Inventory heading"));
        // A filled field shows what was typed, an empty one its hint.
        Assert.Equal(["name-input"], found("text", "Ada Lovelace"));
        Assert.Empty(found("text", "Name field"));
        Assert.Equal(["name-input"], found("label", "Name field"));
        Assert.Equal(["key-input"], found("text", "Key echo"));
        Assert.Empty(found("text", "Key echo field"));
        Assert.Equal(["key-input"], found("label", "Key echo field"));
        Assert.Equal(["key-input"], found("placeholder", "Key echo"));
    }

    [Fact]
    public void Finds_an_iOS_node_by_its_one_label_as_text_and_as_label()
    {
        var found = Captured(MobilePlatform.Ios, "control-inventory");
        Assert.Equal(["name-input"], found("text", "Name field"));
        Assert.Equal(["name-input"], found("label", "Name field"));
        Assert.Empty(found("text", "Ada Lovelace"));
        Assert.Equal(["name-input"], found("displayValue", "Ada Lovelace"));
    }

    [Fact]
    public void Finds_a_node_that_shows_no_text_by_its_name()
    {
        var index = Project(
            N("e1", index: 0, depth: 0, type: "android.widget.ImageButton", contentDescription: "Close")
        ).Index;
        Assert.Equal("Close", index[0].Node.Name);
        Assert.Null(index[0].Node.Text);
        Assert.Single(DeviceLocator.ResolveExpression(Text("text", "Close"), index, MobilePlatform.Android));
    }

    [Fact]
    public void Keeps_separate_matching_siblings_and_scopes_a_filter_to_its_own_subtree_even_with_nested_scopes()
    {
        var index = Project(
            N(index: 0, type: "Cell", identifier: "outer", label: "Offer"),
            N(index: 1, parentIndex: 0, type: "Cell", identifier: "inner", label: "Offer"),
            N(index: 2, parentIndex: 1, type: "Other"),
            N(index: 3, parentIndex: 2, type: "StaticText", identifier: "leaf", label: "Offer"),
            N(index: 4, parentIndex: 0, type: "StaticText", identifier: "price", label: "Free"),
            N(index: 5, type: "Cell", identifier: "next", label: "Offer")
        ).Index;
        var cells = Role("listitem");
        List<string?> Ids(LocatorExpression expression) =>
            [
                .. DeviceLocator
                    .ResolveExpression(expression, index, MobilePlatform.Ios)
                    .Select(entry => entry.Node.TestId),
            ];

        Assert.Equal(["leaf", "next"], Ids(Text("label", "Offer")));
        Assert.Equal(["leaf", "price"], Ids(Role("text") with { Parent = cells }));
        Assert.Equal(
            ["inner", "next"],
            Ids(
                new LocatorExpression
                {
                    Kind = "filter",
                    Source = cells,
                    HasText = Exact("Offer"),
                    HasTextExact = true,
                    HasNot = Text("text", "Free"),
                }
            )
        );
        Assert.Equal(
            ["inner"],
            Ids(
                new LocatorExpression
                {
                    Kind = "filter",
                    Source = cells,
                    Has = Text("text", "Offer"),
                    HasNotText = Exact("Free"),
                    HasNotTextExact = true,
                }
            )
        );
    }

    [Fact]
    public void Answers_text_and_label_queries_with_the_innermost_match_when_an_ancestor_echoes_the_text()
    {
        var index = Project(SettingsNodes).Index;
        var matches = DeviceLocator.ResolveExpression(Text("text", "About"), index, MobilePlatform.Ios);
        Assert.Equal(["text"], matches.Select(entry => entry.Node.Role));
        Assert.Equal(
            ["text"],
            DeviceLocator
                .ResolveExpression(Text("label", "About"), index, MobilePlatform.Ios)
                .Select(entry => entry.Node.Role)
        );

        // The echoing cell still answers role queries, and filters by its subtree text.
        Assert.Equal(["About"], Names(Role("listitem", Exact("About"))));
        Assert.Equal(
            ["About"],
            Names(
                new LocatorExpression
                {
                    Kind = "filter",
                    Source = Role("listitem"),
                    HasText = Exact("About"),
                    HasTextExact = true,
                }
            )
        );
    }

    [Fact]
    public void Resolves_a_label_query_to_the_text_field_inside_the_host_view_iOS_wraps_a_React_Native_input_in()
    {
        var index = Project(
            N("@e1", index: 0, depth: 0, type: "Application", label: "Benchmark"),
            N("@e2", index: 1, parentIndex: 0, depth: 1, type: "Other", label: "Name field"),
            N(
                "@e3",
                index: 2,
                parentIndex: 1,
                depth: 2,
                type: "TextField",
                label: "Name field",
                value: "Ada",
                identifier: "name-input"
            ),
            N("@e4", index: 3, parentIndex: 0, depth: 1, type: "Other", label: "Passphrase field"),
            N("@e5", index: 4, parentIndex: 3, depth: 2, type: "SecureTextField", label: "Passphrase field")
        ).Index;
        var field = DeviceLocator.ResolveExpression(Text("label", "Name field"), index, MobilePlatform.Ios);
        Assert.Equal([("textbox", "name-input")], field.Select(entry => (entry.Node.Role!, entry.Node.TestId!)));
        var pattern = LocatorExpression.For(
            "label",
            TextMatch.FromRegex(new Regex("field$")),
            new TextMatchOptions(),
            "value"
        );
        Assert.Equal(
            ["textbox", "textbox"],
            DeviceLocator.ResolveExpression(pattern, index, MobilePlatform.Ios).Select(entry => entry.Node.Role)
        );

        // A role query keeps both, since the host view answers to no vocabulary role of its own.
        Assert.Equal(2, DeviceLocator.ResolveExpression(Role("textbox"), index, MobilePlatform.Ios).Count);
    }

    [Fact]
    public void Scopes_filters_and_indexes()
    {
        var inBar = Role("button") with { Parent = Role("navigation") };
        Assert.Equal(["Back"], Names(inBar));
        var cellsWithAbout = new LocatorExpression
        {
            Kind = "filter",
            Source = Role("listitem"),
            HasText = Exact("About"),
            HasTextExact = true,
        };
        Assert.Equal(["About"], Names(cellsWithAbout));
        var cellsHavingText = new LocatorExpression
        {
            Kind = "filter",
            Source = Role("listitem"),
            Has = Role("text"),
        };
        Assert.Equal(["About"], Names(cellsHavingText));
        var cellsWithoutText = new LocatorExpression
        {
            Kind = "filter",
            Source = Role("listitem"),
            HasNot = Role("text"),
        };
        Assert.Equal(["Scroller"], Names(cellsWithoutText));
        Assert.Equal(
            ["Scroller"],
            Names(
                new LocatorExpression
                {
                    Kind = "index",
                    Source = Role("listitem"),
                    Index = LocatorExpression.LastIndex,
                }
            )
        );
        Assert.Empty(
            Names(
                new LocatorExpression
                {
                    Kind = "index",
                    Source = Role("listitem"),
                    Index = 5,
                }
            )
        );
    }

    // .NET-only: upstream's text pattern carries its exactness, which the port's TextMatch does not, so the expression does (HasTextExact).
    [Fact]
    public void A_hasText_filter_is_a_case_insensitive_substring_unless_the_expression_says_exact()
    {
        var substring = new LocatorExpression
        {
            Kind = "filter",
            Source = Role("listitem"),
            HasText = Exact("abou"),
        };
        Assert.Equal(["About"], Names(substring));
        Assert.Empty(Names(substring with { HasTextExact = true }));
    }

    [Fact]
    public void Excludes_by_subtree_text_with_hasNotText_a_string_as_a_substring_and_a_RegExp_as_written()
    {
        var cells = Role("listitem");
        Assert.Equal(
            ["Scroller"],
            Names(
                new LocatorExpression
                {
                    Kind = "filter",
                    Source = cells,
                    HasNotText = Exact("abo"),
                }
            )
        );
        Assert.Equal(
            ["Scroller"],
            Names(
                new LocatorExpression
                {
                    Kind = "filter",
                    Source = cells,
                    HasNotText = TextMatch.FromRegex(new Regex("^About$", RegexOptions.IgnoreCase)),
                }
            )
        );
        Assert.Empty(
            Names(
                new LocatorExpression
                {
                    Kind = "filter",
                    Source = cells,
                    HasText = Exact("About"),
                    HasNotText = Exact("About"),
                    HasTextExact = true,
                    HasNotTextExact = true,
                }
            )
        );
    }

    [Fact]
    public void Excludes_an_unnamed_container_by_its_descendant_text_with_hasNotText()
    {
        var index = Project(
            N("@e1", index: 0, depth: 0, type: "application", label: "Fixture"),
            N("@e2", index: 1, parentIndex: 0, depth: 1, type: "cell", label: "", identifier: "child-match"),
            N("@e3", index: 2, parentIndex: 1, depth: 2, type: "static-text", label: "About"),
            N("@e4", index: 3, parentIndex: 0, depth: 1, type: "cell", label: "", identifier: "child-other"),
            N("@e5", index: 4, parentIndex: 3, depth: 2, type: "static-text", label: "Other"),
            N("@e6", index: 5, parentIndex: 0, depth: 1, type: "cell", label: "", identifier: "empty")
        ).Index;
        var source = Role("listitem");
        Assert.Equal(
            ["", "", ""],
            DeviceLocator.ResolveExpression(source, index, MobilePlatform.Ios).Select(entry => entry.Node.Name ?? "")
        );

        List<string?> Ids(TextMatch pattern, bool exact) =>
            [
                .. DeviceLocator
                    .ResolveExpression(
                        new LocatorExpression
                        {
                            Kind = "filter",
                            Source = source,
                            HasNotText = pattern,
                            HasNotTextExact = exact,
                        },
                        index,
                        MobilePlatform.Ios
                    )
                    .Select(entry => entry.Node.TestId),
            ];

        Assert.Equal(["child-other", "empty"], Ids(Exact("About"), exact: true));
        Assert.Equal(
            ["child-other", "empty"],
            Ids(TextMatch.FromRegex(new Regex("^about$", RegexOptions.IgnoreCase)), exact: false)
        );
        Assert.Equal(["child-match", "child-other", "empty"], Ids(Exact("Missing"), exact: true));
    }

    [Fact]
    public void Unions_matches_in_traversal_order_without_duplicates()
    {
        var back = Role("button");
        var search = Text("label", "Search");
        Assert.Equal(
            ["Back", "Search"],
            Names(
                new LocatorExpression
                {
                    Kind = "union",
                    Left = search,
                    Right = back,
                }
            )
        );
        Assert.Equal(
            ["Back"],
            Names(
                new LocatorExpression
                {
                    Kind = "union",
                    Left = back,
                    Right = back,
                }
            )
        );
        Assert.Equal(
            ["Back"],
            Names(
                new LocatorExpression
                {
                    Kind = "index",
                    Source = new LocatorExpression
                    {
                        Kind = "union",
                        Left = search,
                        Right = back,
                    },
                    Index = 0,
                }
            )
        );
    }

    [Fact]
    public void Routes_agent_device_selectors_to_the_selector_matcher_and_rejects_other_custom_nodes()
    {
        static LocatorExpression Selector(string selector, LocatorExpression? scope = null) =>
            DeviceLocator.SelectorExpression(selector) with
            {
                Parent = scope,
            };

        Assert.Equal(["About"], Names(Selector("id=ABOUT")));
        Assert.Equal(["Airplane Mode"], Names(Selector("id=NOPE || label=\"Airplane Mode\"")));
        Assert.Matches(
            "invalid agent-device selector",
            Assert.Throws<EngineException>(() => Names(Selector("@e3"))).Message
        );
        // A scoped selector matches among the scope's descendants only, and still parses when the scope matches nothing.
        var bar = new LocatorExpression { Kind = "testid", Value = "General" };
        Assert.Equal(["Back"], Names(Selector("label=\"Back\"", bar)));
        Assert.Empty(Names(Selector("id=ABOUT", bar)));
        Assert.Empty(Names(Selector("id=General", bar)));
        Assert.Matches(
            "invalid agent-device selector",
            Assert
                .Throws<EngineException>(() =>
                    Names(Selector("@e3", new LocatorExpression { Kind = "testid", Value = "NOPE" }))
                )
                .Message
        );
        var frame = Assert.Throws<EngineException>(() =>
            Names(
                new LocatorExpression
                {
                    Kind = "custom",
                    Type = "frame",
                    CustomValue = "iframe",
                    Source = Role("button"),
                }
            )
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", frame.Code);
    }
}
