// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using BidiTestbed.E2ETests.Fixtures;

namespace BidiTestbed.E2ETests.GetByLabel;

/// <summary>
/// Upstream's <c>test.describe('getByLabel')</c> of <c>apps/testbed/tests/get-by-label.e2e.ts</c>, which upstream runs on <c>web()</c> and, through
/// <c>e2e.bidi.config.ts</c>, on <c>bidi()</c>. This is the <c>bidi()</c> run, over the same content through the testbed's <c>/content</c> route (upstream's <c>content()</c>).
/// </summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Bidi")]
public sealed class GetByLabelTests : TestbedTest
{
    private static string Content(string html) =>
        "/content?html="
        + Convert
            .ToBase64String(System.Text.Encoding.UTF8.GetBytes(html))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private static Regex Pattern(string source) => new(source, RegexOptions.None, TimeSpan.FromSeconds(5));

    [Fact]
    public async Task Skips_a_button_named_by_its_own_text()
    {
        await BidiContext.GotoAsync(
            Content("""<button>Contacts</button><div role="tab" aria-label="Contacts">C</div>""")
        );
        await Expect.That(Screen.GetByLabel("Contacts")).ToHaveCountAsync(1);
        await Expect.That(Screen.GetByLabel("Contacts")).ToHaveTextAsync("C");
    }

    [Fact]
    public async Task Matches_a_control_by_exact_substring_and_regex_label_queries()
    {
        await BidiContext.GotoAsync(
            Content("""<label for="email">Work   email</label><input id="email"><button>Work email</button>""")
        );
        await Expect.That(Screen.GetByLabel("Work email")).ToHaveAttributeAsync("id", "email");
        await Expect.That(Screen.GetByLabel("work", exact: false)).ToHaveAttributeAsync("id", "email");
        await Expect.That(Screen.GetByLabel(Pattern(@"^Work\s+email$"))).ToHaveAttributeAsync("id", "email");
        await Expect.That(Screen.GetByLabel("Work")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Matches_a_control_labelled_by_aria_labelledby_or_by_a_label_around_it()
    {
        await BidiContext.GotoAsync(
            Content(
                """
                <span id="billing">Billing address</span><input id="by-labelledby" aria-labelledby="billing"><button>Billing address</button>
                <label>Phone <input id="by-wrapping-label"></label><button>Phone</button>
                """
            )
        );
        await Expect.That(Screen.GetByLabel("Billing address")).ToHaveAttributeAsync("id", "by-labelledby");
        await Expect.That(Screen.GetByLabel("Phone")).ToHaveAttributeAsync("id", "by-wrapping-label");
    }

    [Fact]
    public async Task Skips_elements_named_only_by_a_placeholder_title_alt_text_or_fieldset_legend()
    {
        await BidiContext.GotoAsync(
            Content(
                """
                <input placeholder="Search">
                <input title="Coupon code">
                <img alt="Company logo" width="10" height="10">
                <fieldset><legend>Shipping</legend><input></fieldset>
                """
            )
        );
        await Expect.That(Screen.GetByRole("textbox", "Search")).ToHaveCountAsync(1);
        await Expect.That(Screen.GetByLabel("Search")).ToHaveCountAsync(0);
        await Expect.That(Screen.GetByRole("textbox", "Coupon code")).ToHaveCountAsync(1);
        await Expect.That(Screen.GetByLabel("Coupon code")).ToHaveCountAsync(0);
        await Expect.That(Screen.GetByRole("image", "Company logo")).ToHaveCountAsync(1);
        await Expect.That(Screen.GetByLabel("Company logo")).ToHaveCountAsync(0);
        await Expect.That(Screen.GetByRole("group", "Shipping")).ToHaveCountAsync(1);
        await Expect.That(Screen.GetByLabel("Shipping")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Matches_a_labelled_control_inside_a_frame_and_skips_a_button_named_by_its_own_text_there()
    {
        var frame = Content("""<label for="card">Card number</label><input id="card"><button>Card number</button>""");
        await BidiContext.GotoAsync(Content($"""<iframe src="{frame}"></iframe>"""));
        var inner = ScreenMembers.FrameLocator("iframe");
        await Expect.That(inner.GetByLabel("Card number")).ToHaveAttributeAsync("id", "card");
        await Expect.That(inner.GetByLabel("card", exact: false)).ToHaveAttributeAsync("id", "card");
    }
}
