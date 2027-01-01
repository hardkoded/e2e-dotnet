// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.Helpers.ScreenHelpers;
using Rect = E2E.MobileExperimental.Core.Rect;
using Subject = E2E.MobileExperimental.Selector;

namespace E2E.MobileExperimental.Tests.Selector;

/// <summary><c>describe('the selector grammar')</c> of <c>packages/mobile-experimental/tests/unit/selector.test.ts</c>.</summary>
public sealed class TheSelectorGrammarTests
{
    private static readonly Rect s_rect = new(0, 100, 200, 40);

    [Fact]
    public void Requires_every_term_and_takes_the_first_alternative_that_matches()
    {
        Node[] nodes =
        [
            Of("Button", "Save"),
            Of("Button", "Send") with
            {
                Identifier = "submit",
            },
            Of("StaticText", "Save"),
            Of("Button", "Save"),
        ];
        Assert.Equal([0u, 3u], Found("role=button label=\"Save\"", nodes));
        Assert.Equal([0u, 3u], Found("role=button && label=\"Save\" || id=submit", nodes));
        Assert.Equal([1u], Found("role=button label=\"Gone\" || identifier=submit||label=Save", nodes));
    }

    [Fact]
    public void Compares_whole_values_without_case_or_runs_of_space()
    {
        Node[] nodes = [Of("Button", "  Sign\n In "), Of("Button", "Sign In Now")];
        Assert.Equal([0u], Found("LABEL=\"sign   in\"", nodes));
        Assert.Empty(Found("label=sign", nodes));
    }

    [Theory]
    [InlineData(@"label=""a || b && c=d""", "a || b && c=d")]
    [InlineData(@"label='it""s'", "it\"s")]
    [InlineData(@"label='it\'s'", "it's")]
    [InlineData(@"label=""tab\there""", "tab here")]
    [InlineData(@"label=""\u0041\ud83d\ude00""", "A\U0001F600")]
    [InlineData(@"label=""C:\dir""", @"C:\dir")]
    [InlineData(@"label=""\\""", "\\")]
    [InlineData("label=/foo/", "/foo/")]
    [InlineData("label=a~=/b", "a~=/b")]
    [InlineData("label=a&&b", "a&&b")]
    [InlineData("label=a|b", "a|b")]
    [InlineData("label=żółw", "Żółw")]
    public void Reads_a_selector_as_the_text_it_quotes(string selector, string text) =>
        Assert.Equal([0u], Found(selector, [Of("Button", text)]));

    [Fact]
    public void Matches_a_pattern_against_part_of_the_text_with_its_own_case()
    {
        Node[] nodes = [Of("Button", "Order 12 / Paid"), Of("Button", "order 7")];
        Assert.Equal([0u], Found(@"label~=/^Order \d+/", nodes));
        Assert.Equal([0u, 1u], Found(@"label~=/^order \d+/i", nodes));
        Assert.Equal([0u], Found(@"role=button label~=/12 \/ paid$/i", nodes));
        Assert.Equal([1u], Found(@"label~=/gone \|\| nothing/ || label~='7$'", nodes));
    }

    [Theory]
    [InlineData("   ", "it is empty")]
    [InlineData("label=a ||", "a || has nothing on one side")]
    [InlineData("label=a && && id=b", "a && has no term before it")]
    [InlineData("label=a &&", "a && has no term after it")]
    [InlineData("label=\"a", "a \" is never closed")]
    [InlineData("label~=/a", "a / is never closed")]
    [InlineData("Save", "is not a term, which is key=value")]
    [InlineData("colour=red", "\"colour\" is not a selector key")]
    [InlineData("label=", "label has no value")]
    [InlineData("visible=yes", "visible is true or false, not yes")]
    [InlineData("visible~=/true/", "visible is true or false, so it takes no pattern")]
    [InlineData("label~=foo", "is not a pattern")]
    [InlineData("label~=/a/g", "is not a pattern flag")]
    [InlineData("label~=/(/", "does not compile")]
    [InlineData(@"label~=/\2/u", "does not compile")]
    [InlineData(@"label~=/\u{110000}/u", "does not compile")]
    [InlineData(@"label~=/[\d-a]/u", "does not compile")]
    [InlineData(@"label~=/\a/u", "does not compile")]
    [InlineData(@"label~=/\B+/", "does not compile")]
    [InlineData(@"label~=/{2}/", "does not compile")]
    [InlineData(@"label~=/[z-a]/", "does not compile")]
    [InlineData(@"label~=/[\8]/u", "does not compile")]
    [InlineData(@"label~=/a{1x}/u", "does not compile")]
    [InlineData(@"label~=/(?i)a/", "does not compile")]
    [InlineData(@"label~=/(?</", "does not compile")]
    [InlineData(@"label~=/(?<x>a)(?<x>b)/", "does not compile")]
    [InlineData(@"label~=/\k<y>/u", "does not compile")]
    [InlineData(@"label~=/\p{Greek}/u", "does not compile")]
    [InlineData(@"label~=/\p{Script=Emoji}/u", "does not compile")]
    [InlineData(@"label~=/(a){99999999999}\1/", "does not compile")]
    [InlineData(@"label~=/(a){2}??\1/", "does not compile")]
    [InlineData(@"label~=/x(a){0}+\1/", "does not compile")]
    [InlineData(
        @"label~=/((((((((((((((((((((((a)+)+)+)+)+)+)+)+)+)+)+)+)+)+)+)+)+)+)+)+)+)+\1/",
        "nests repeated groups too deeply"
    )]
    public void Refuses_a_selector_and_says_why(string selector, string reason)
    {
        var error = Assert.Throws<EngineException>(() => Subject.CompileSelector(selector, Platform.Ios));
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Contains(reason, error.Message);
    }

    [Fact]
    public void Reads_the_flags_of_a_node_and_tells_off_from_not_checkable()
    {
        Node[] nodes =
        [
            Of("Switch", "on") with
            {
                Checked = Checked.True,
                Selected = true,
            },
            Of("Switch", "off") with
            {
                Checked = Checked.False,
                Enabled = false,
            },
            Of("Switch", "some") with
            {
                Checked = Checked.Mixed,
                Focused = true,
            },
        ];
        Assert.Equal([0u], Found("checked", nodes));
        Assert.Equal([1u], Found("checked=false", nodes));
        Assert.Equal([0u], Found("selected=\"TRUE\"", nodes));
        Assert.Equal([2u], Found("focused", nodes));
    }

    [Theory]
    [InlineData("android", "edittext", "android.widget.EditText")]
    [InlineData("android", "appcompatimagebutton", "androidx.appcompat.widget.AppCompatImageButton")]
    [InlineData("android", "text", "android.widget.TextView")]
    [InlineData("android", "textview", "android.widget.TextView")]
    [InlineData("ios", "text", "StaticText")]
    [InlineData("ios", "securetextfield", "SecureTextField")]
    [InlineData("ios", "element", "")]
    public void On_a_platform_a_role_names_a_class(string platform, string role, string className) =>
        Assert.Equal([0u], Found($"role={role}", [Of(className)], platform == "ios" ? Platform.Ios : Platform.Android));

    [Fact]
    public void Puts_what_the_app_says_of_a_node_before_its_class()
    {
        Node[] nodes =
        [
            Of("Other") with
            {
                RoleDescription = "Radio  Button",
            },
            Of("StaticText") with
            {
                Heading = true,
            },
            Of("Other") with
            {
                Editable = true,
            },
            Of("TextView") with
            {
                Editable = false,
            },
        ];
        Assert.Equal([0u], Found("role=radio", nodes));
        Assert.Equal([1u], Found("role=heading", nodes));
        Assert.Equal([2u], Found("role=text-field", nodes));
        Assert.Equal([2u], Found("editable", nodes));
    }

    [Theory]
    [InlineData("profile's-save")]
    [InlineData("save \"all\"")]
    [InlineData("a||b")]
    [InlineData("back\\slash")]
    [InlineData("com.example:id/save")]
    public void Finds_the_node_with_the_identifier_by_the_selector_projected_for_it(string identifier)
    {
        Node[] nodes =
        [
            Of("Button", "Other") with
            {
                Identifier = "a",
            },
            Of("Button", "Save") with
            {
                Identifier = identifier,
            },
        ];
        Assert.Equal([1u], Found(Project(nodes).Index[1].Node.Selector!, nodes));
    }

    [Fact]
    public void Calls_a_button_in_a_tab_bar_a_tab_and_still_a_button()
    {
        Node[] nodes =
        [
            Of("TabBar"),
            Of("Other") with
            {
                Depth = 1,
            },
            Of("Button", "Home") with
            {
                Depth = 2,
            },
            Of("Cell") with
            {
                Depth = 1,
            },
            Of("Button", "Badge") with
            {
                Depth = 2,
            },
            Of("Button", "Compose"),
            Of("Button", "Search") with
            {
                Subrole = "_UITabButton",
            },
            Of("Other") with
            {
                Subrole = "_UIFloatingTabBar",
            },
            Of("Cell", "Library") with
            {
                Depth = 1,
                Subrole = "_UIFloatingTabBarItemCell",
            },
            Of("Image") with
            {
                Subrole = "_UITabButton",
            },
        ];
        Assert.Equal([2u, 6u, 8u], Found("role=tab", nodes));
        Assert.Equal([0u, 7u], Found("role=tab-bar", nodes));
        Assert.Equal([2u, 4u, 5u, 6u], Found("role=button", nodes));
    }

    private static Node Of(string role, string? label = null) => new(role) { Label = label, Rect = s_rect };

    private static IEnumerable<uint> Found(string selector, Node[] nodes, Platform platform = Platform.Ios) =>
        Subject.CompileSelector(selector, platform)(Project(nodes).Index).Select(entry => entry.Raw.Index);
}
