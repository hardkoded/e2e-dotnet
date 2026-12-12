// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron.Tests.Locate;

/// <summary>Ported from <c>describe('a label query')</c> in upstream's <c>packages/electron/tests/integration/locate.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ALabelQueryTests(LocateWindow fixture) : IClassFixture<LocateWindow>
{
    private TestWindow Opened => fixture.Opened;

    private Task<IReadOnlyList<SemanticNode>> Locate(LocatorExpression expression) => fixture.LocateAsync(expression);

    private static LocatorExpression Label(string value, bool exact = true) =>
        new()
        {
            Kind = "label",
            Value = value,
            Exact = exact,
        };

    [Fact]
    public async Task Matches_a_labelled_element_and_skips_a_button_named_by_its_own_text()
    {
        await Opened.SetContentAsync("""<button>Contacts</button><div role="tab" aria-label="Contacts">C</div>""");
        Assert.Equal(["tab"], (await Locate(Label("Contacts"))).Select(node => node.Role));
    }

    [Fact]
    public async Task Matches_a_control_by_exact_substring_and_regex_label_queries()
    {
        await Opened.SetContentAsync(
            """<label for="email">Work   email</label><input id="email"><button>Work email</button>"""
        );
        (string, string)[] field = [("textbox", "Work email")];
        Assert.Equal(field, (await Locate(Label("Work email"))).Select(node => (node.Role!, node.Name!)));
        Assert.Equal(field, (await Locate(Label("work", exact: false))).Select(node => (node.Role!, node.Name!)));
        Assert.Equal(
            field,
            (
                await Locate(
                    LocatorExpression.For(
                        "label",
                        TextMatch.FromRegex(
                            new System.Text.RegularExpressions.Regex(
                                @"^Work\s+email$",
                                System.Text.RegularExpressions.RegexOptions.None,
                                TimeSpan.FromSeconds(5)
                            )
                        ),
                        new TextMatchOptions(),
                        "label"
                    )
                )
            ).Select(node => (node.Role!, node.Name!))
        );
        Assert.Empty(await Locate(Label("Work")));
    }

    [Fact]
    public async Task Matches_a_control_labelled_by_aria_labelledby_or_by_a_label_around_it()
    {
        await Opened.SetContentAsync(
            """
            <span id="billing">Billing address</span><input aria-labelledby="billing"><button>Billing address</button>
            <label>Phone <input></label><button>Phone</button>
            """
        );
        foreach (var name in new[] { "Billing address", "Phone" })
        {
            Assert.Equal([("textbox", name)], (await Locate(Label(name))).Select(node => (node.Role!, node.Name!)));
        }
    }

    [Fact]
    public async Task Skips_elements_named_only_by_a_placeholder_title_alt_text_or_fieldset_legend()
    {
        await Opened.SetContentAsync(
            """
            <input placeholder="Search">
            <input title="Coupon code">
            <img alt="Company logo" width="10" height="10">
            <fieldset><legend>Shipping</legend><input></fieldset>
            """
        );
        foreach (
            var (kind, name) in new[]
            {
                ("textbox", "Search"),
                ("textbox", "Coupon code"),
                ("image", "Company logo"),
                ("group", "Shipping"),
            }
        )
        {
            Assert.Single(await Locate(LocateWindow.Role(kind, name)));
            Assert.Empty(await Locate(Label(name)));
        }
    }
}
