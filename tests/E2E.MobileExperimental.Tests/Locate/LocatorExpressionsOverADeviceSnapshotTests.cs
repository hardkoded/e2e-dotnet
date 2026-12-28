// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.Helpers.ScreenHelpers;
using static E2E.MobileExperimental.Tests.Locate.LocateHelpers;
using Rect = E2E.MobileExperimental.Core.Rect;
using Subject = E2E.MobileExperimental.Locate;

namespace E2E.MobileExperimental.Tests.Locate;

/// <summary><c>describe('locator expressions over a device snapshot')</c> of <c>packages/mobile-experimental/tests/unit/locate.test.ts</c>.</summary>
public sealed class LocatorExpressionsOverADeviceSnapshotTests
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(1);

    [Fact]
    public void Answers_role_queries_with_name_filters_and_skips_hidden_nodes()
    {
        Assert.Equal(["Back"], Names(Query("role", "button")));
        Assert.Equal(["Back"], Names(Query("role", "button") with { Value = "Back" }));
        Assert.Equal(
            ["Back"],
            Names(Query("role", "button") with { Value = new Regex("^ba", RegexOptions.IgnoreCase, s_timeout) })
        );
        Assert.Empty(Names(Query("role", "switch") with { Checked = true }));
        Assert.Equal(["Airplane Mode"], Names(Query("role", "switch") with { Checked = false }));
    }

    [Fact]
    public void Matches_expanded_false_on_a_collapsed_node_only_not_on_one_that_cannot_expand()
    {
        static Node Combo(string label, string value, double y) =>
            new("Other")
            {
                Depth = 1,
                Label = label,
                Value = value,
                RoleDescription = "combo box",
                Rect = new Rect(0, y, 390, 44),
            };
        var index = Project([
            new("application")
            {
                Depth = 0,
                Label = "Shop",
                Rect = new Rect(0, 0, 390, 844),
            },
            Combo("Size", "combo box, collapsed", 100),
            Combo("Color", "combo box, expanded", 150),
            Combo("Store", "combo box", 200),
        ]).Index;
        IEnumerable<string> Combos(bool? expanded = null, bool? pressed = null) =>
            Subject
                .ResolveExpression(
                    Query("role", "combobox") with
                    {
                        Expanded = expanded,
                        Pressed = pressed,
                    },
                    index,
                    Platform.Ios
                )
                .Select(entry => entry.Node.Name ?? "");
        Assert.Equal(["Size"], Combos(expanded: false));
        Assert.Equal(["Color"], Combos(expanded: true));
        Assert.Equal(["Size", "Color", "Store"], Combos());
        Assert.Equal(["Size", "Color", "Store"], Combos(pressed: false));
    }

    [Fact]
    public void Matches_a_mixed_checkbox_on_neither_checked_state()
    {
        var index = Project([
            new("application")
            {
                Depth = 0,
                Label = "Shop",
                Rect = new Rect(0, 0, 390, 844),
            },
            new("checkbox")
            {
                Depth = 1,
                Label = "All",
                Checked = Checked.Mixed,
                Rect = new Rect(0, 100, 390, 44),
            },
            new("checkbox")
            {
                Depth = 1,
                Label = "Milk",
                Checked = Checked.False,
                Rect = new Rect(0, 150, 390, 44),
            },
            new("Other")
            {
                Depth = 1,
                Label = "Some",
                Value = "checkbox, mixed",
                RoleDescription = "checkbox",
                Checked = Checked.Mixed,
                Rect = new Rect(0, 200, 390, 44),
            },
        ]).Index;
        IEnumerable<string> Boxes(bool? isChecked) =>
            Subject
                .ResolveExpression(Query("role", "checkbox") with { Checked = isChecked }, index, Platform.Ios)
                .Select(entry => entry.Node.Name ?? "");
        Assert.Equal(["Milk"], Boxes(false));
        Assert.Empty(Boxes(true));
        Assert.Equal(["All", "Milk", "Some"], Boxes(null));
    }

    [Fact]
    public void Drops_hidden_nodes_from_any_query_kind_when_it_says_visible()
    {
        Assert.Equal(["Hidden"], Names(Query("text", "Hidden")));
        Assert.Empty(Names(Query("text", "Hidden") with { Visible = true }));
        Assert.Equal(["Back"], Names(Query("role", "button") with { Visible = true }));
        Assert.Equal(["Search"], Names(Query("label", "Search") with { Visible = true }));
        Assert.Equal(["About"], Names(Last(Query("text", "About") with { Visible = true })));
    }

    [Fact]
    public void Answers_label_text_display_value_and_test_id_queries()
    {
        Assert.Equal(["Search"], Names(Query("label", "Search")));
        Assert.Equal(["About"], Names(Query("text", "About")));
        Assert.Equal(["About"], Names(Query("text", "abo") with { Exact = false }));
        Assert.Equal(["Search"], Names(Query("displayValue", "wifi")));
        Assert.Empty(Names(Query("displayValue", "hunter2")));
        Assert.Equal(["About"], Names(Query("testid", "ABOUT")));
        Assert.Empty(Names(Query("placeholder", "anything")));
    }

    [Fact]
    public void Finds_a_described_Android_node_by_the_text_it_shows_and_by_its_description_only_as_a_label()
    {
        var found = Finder(
            Platform.Android,
            [
                new("android.view.View")
                {
                    Identifier = "inventory-header",
                    Label = "Plain controls, every state exposed",
                    ContentDescription = "Inventory heading",
                    Heading = true,
                },
                new("android.widget.EditText")
                {
                    Identifier = "name-input",
                    Label = "Ada Lovelace",
                    Value = "Ada Lovelace",
                    ContentDescription = "Name field",
                    Placeholder = "Type your name",
                    Editable = true,
                },
                new("android.widget.EditText")
                {
                    Identifier = "key-input",
                    Label = "Key echo",
                    ContentDescription = "Key echo field",
                    Placeholder = "Key echo",
                    Editable = true,
                    HintShowing = true,
                },
            ]
        );
        Assert.Equal(["inventory-header"], found("text", "Plain controls, every state exposed"));
        Assert.Empty(found("text", "Inventory heading"));
        Assert.Equal(["inventory-header"], found("label", "Inventory heading"));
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
        var found = Finder(
            Platform.Ios,
            [
                new("TextField")
                {
                    Identifier = "name-input",
                    Label = "Name field",
                    Value = "Ada Lovelace",
                    Placeholder = "Type your name",
                    Editable = true,
                },
            ]
        );
        Assert.Equal(["name-input"], found("text", "Name field"));
        Assert.Equal(["name-input"], found("label", "Name field"));
        Assert.Empty(found("text", "Ada Lovelace"));
        Assert.Equal(["name-input"], found("displayValue", "Ada Lovelace"));
    }

    [Fact]
    public void Finds_a_node_that_shows_no_text_by_its_name()
    {
        var index = Project([new("android.widget.ImageButton") { Depth = 0, ContentDescription = "Close" }]).Index;
        Assert.Equal("Close", index[0].Node.Name);
        Assert.Null(index[0].Node.Text);
        Assert.Single(Subject.ResolveExpression(Query("text", "Close"), index, Platform.Android));
    }

    [Fact]
    public void Keeps_separate_matching_siblings_and_scopes_a_filter_to_its_own_subtree_even_with_nested_scopes()
    {
        var index = Project([
            new("Cell")
            {
                Depth = 0,
                Identifier = "outer",
                Label = "Offer",
            },
            new("Cell")
            {
                Depth = 1,
                Identifier = "inner",
                Label = "Offer",
            },
            new("Other") { Depth = 2 },
            new("StaticText")
            {
                Depth = 3,
                Identifier = "leaf",
                Label = "Offer",
            },
            new("StaticText")
            {
                Depth = 1,
                Identifier = "price",
                Label = "Free",
            },
            new("Cell")
            {
                Depth = 0,
                Identifier = "next",
                Label = "Offer",
            },
        ]).Index;
        var cells = Query("role", "listitem");
        IEnumerable<string?> Ids(LocatorExpression expression) =>
            Subject.ResolveExpression(expression, index, Platform.Ios).Select(entry => entry.Node.TestId);
        Assert.Equal(["leaf", "next"], Ids(Query("label", "Offer")));
        Assert.Equal(["leaf", "price"], Ids(Query("role", "text") with { Parent = cells }));
        Assert.Equal(
            ["inner", "next"],
            Ids(Filter(cells) with { HasText = "Offer", HasTextExact = true, HasNot = Query("text", "Free") })
        );
        Assert.Equal(
            ["inner"],
            Ids(Filter(cells) with { Has = Query("text", "Offer"), HasNotText = "Free", HasNotTextExact = true })
        );
    }

    [Fact]
    public void Answers_text_and_label_queries_with_the_innermost_match_when_an_ancestor_echoes_the_text()
    {
        var index = Project(SettingsNodes).Index;
        IEnumerable<string?> Roles(LocatorExpression expression) =>
            Subject.ResolveExpression(expression, index, Platform.Ios).Select(entry => entry.Node.Role);
        Assert.Equal(["text"], Roles(Query("text", "About")));
        Assert.Equal(["text"], Roles(Query("label", "About")));
        Assert.Equal(["About"], Names(Query("role", "listitem") with { Value = "About" }));
        Assert.Equal(
            ["About"],
            Names(Filter(Query("role", "listitem")) with { HasText = "About", HasTextExact = true })
        );
    }

    [Fact]
    public void Resolves_a_label_query_to_the_text_field_inside_the_host_view_iOS_wraps_a_React_Native_input_in()
    {
        var index = Project([
            new("Application") { Depth = 0, Label = "Benchmark" },
            new("Other") { Depth = 1, Label = "Name field" },
            new("TextField")
            {
                Depth = 2,
                Label = "Name field",
                Value = "Ada",
                Identifier = "name-input",
            },
            new("Other") { Depth = 1, Label = "Passphrase field" },
            new("SecureTextField") { Depth = 2, Label = "Passphrase field" },
        ]).Index;
        var field = Subject.ResolveExpression(Query("label", "Name field"), index, Platform.Ios);
        Assert.Equal([("textbox", "name-input")], field.Select(entry => (entry.Node.Role!, entry.Node.TestId!)));
        var pattern = new LocatorExpression
        {
            Kind = "label",
            Value = new Regex("field$", RegexOptions.None, s_timeout),
        };
        Assert.Equal(
            ["textbox", "textbox"],
            Subject.ResolveExpression(pattern, index, Platform.Ios).Select(entry => entry.Node.Role)
        );
        Assert.Equal(2, Subject.ResolveExpression(Query("role", "textbox"), index, Platform.Ios).Count);
    }

    [Fact]
    public void Scopes_filters_and_indexes()
    {
        Assert.Equal(["Back"], Names(Query("role", "button") with { Parent = Query("role", "navigation") }));
        var cells = Query("role", "listitem");
        Assert.Equal(["About"], Names(Filter(cells) with { HasText = "About", HasTextExact = true }));
        Assert.Equal(["About"], Names(Filter(cells) with { Has = Query("role", "text") }));
        Assert.Equal(["Scroller"], Names(Filter(cells) with { HasNot = Query("role", "text") }));
        Assert.Equal(["Scroller"], Names(Last(cells)));
        Assert.Empty(
            Names(
                new()
                {
                    Kind = "index",
                    Source = cells,
                    Index = 5,
                }
            )
        );
    }

    [Fact]
    public void Excludes_by_subtree_text_with_hasNotText_a_string_as_a_substring_and_a_RegExp_as_written()
    {
        var cells = Query("role", "listitem");
        Assert.Equal(["Scroller"], Names(Filter(cells) with { HasNotText = "abo" }));
        Assert.Equal(
            ["Scroller"],
            Names(Filter(cells) with { HasNotText = new Regex("^About$", RegexOptions.IgnoreCase, s_timeout) })
        );
        Assert.Empty(
            Names(
                Filter(cells) with
                {
                    HasText = "About",
                    HasTextExact = true,
                    HasNotText = "About",
                    HasNotTextExact = true,
                }
            )
        );
    }

    [Fact]
    public void Excludes_an_unnamed_container_by_its_descendant_text_with_hasNotText()
    {
        var index = Project([
            new("Application") { Depth = 0, Label = "Fixture" },
            new("Cell")
            {
                Depth = 1,
                Label = "",
                Identifier = "child-match",
            },
            new("StaticText") { Depth = 2, Label = "About" },
            new("Cell")
            {
                Depth = 1,
                Label = "",
                Identifier = "child-other",
            },
            new("StaticText") { Depth = 2, Label = "Other" },
            new("Cell")
            {
                Depth = 1,
                Label = "",
                Identifier = "empty",
            },
        ]).Index;
        var source = Query("role", "listitem");
        Assert.Equal(
            ["", "", ""],
            Subject.ResolveExpression(source, index, Platform.Ios).Select(entry => entry.Node.Name ?? "")
        );
        IEnumerable<string?> Ids(TextMatch pattern) =>
            Subject
                .ResolveExpression(
                    Filter(source) with
                    {
                        HasNotText = pattern,
                        HasNotTextExact = true,
                    },
                    index,
                    Platform.Ios
                )
                .Select(entry => entry.Node.TestId);
        Assert.Equal(["child-other", "empty"], Ids("About"));
        Assert.Equal(["child-other", "empty"], Ids(new Regex("^about$", RegexOptions.IgnoreCase, s_timeout)));
        Assert.Equal(["child-match", "child-other", "empty"], Ids("Missing"));
    }

    [Fact]
    public void Unions_matches_in_traversal_order_without_duplicates()
    {
        var back = Query("role", "button");
        var search = Query("label", "Search");
        Assert.Equal(["Back", "Search"], Names(Union(search, back)));
        Assert.Equal(["Back"], Names(Union(back, back)));
        Assert.Equal(
            ["Back"],
            Names(
                new()
                {
                    Kind = "index",
                    Source = Union(search, back),
                    Index = 0,
                }
            )
        );
    }

    [Fact]
    public void Routes_selectors_to_the_selector_matcher_and_rejects_any_other_custom_locator()
    {
        Assert.Equal(["About"], Names(Custom("id=ABOUT")));
        Assert.Equal(["Airplane Mode"], Names(Custom("id=NOPE || label=\"Airplane Mode\"")));
        Assert.Contains("invalid selector", Assert.Throws<EngineException>(() => Names(Custom("@e3"))).Message);
        var bar = Query("testid", "General");
        Assert.Equal(["Back"], Names(Custom("label=\"Back\"") with { Parent = bar }));
        Assert.Empty(Names(Custom("id=ABOUT") with { Parent = bar }));
        Assert.Empty(Names(Custom("id=General") with { Parent = bar }));
        Assert.Contains(
            "invalid selector",
            Assert.Throws<EngineException>(() => Names(Custom("@e3") with { Parent = Query("testid", "NOPE") })).Message
        );
        var frame = new LocatorExpression
        {
            Kind = "custom",
            Type = "frame",
            CustomValue = "iframe",
            Source = Query("role", "button"),
        };
        Assert.Equal("UNSUPPORTED_CAPABILITY", Assert.Throws<EngineException>(() => Names(frame)).Code);
    }

    private static Func<string, string, IEnumerable<string?>> Finder(Platform platform, Node[] nodes)
    {
        var index = Project(nodes).Index;
        return (kind, value) =>
            Subject.ResolveExpression(Query(kind, value), index, platform).Select(entry => entry.Node.TestId);
    }

    private static LocatorExpression Filter(LocatorExpression source) => new() { Kind = "filter", Source = source };

    private static LocatorExpression Last(LocatorExpression source) =>
        new()
        {
            Kind = "index",
            Source = source,
            Index = LocatorExpression.LastIndex,
        };

    private static LocatorExpression Union(LocatorExpression left, LocatorExpression right) =>
        new()
        {
            Kind = "union",
            Left = left,
            Right = right,
        };

    private static LocatorExpression Custom(string selector) =>
        new()
        {
            Kind = "custom",
            Type = "selector",
            CustomValue = selector,
        };
}
