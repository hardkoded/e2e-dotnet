// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using static E2E.Tests.CheckActions.CheckPage;

namespace E2E.Tests.GetByLabel;

/// <summary>
/// Upstream's <c>test.describe('getByLabel')</c> (<c>apps/testbed/tests/get-by-label.e2e.ts</c>) against a real Chromium: <c>getByLabel</c>
/// matches elements labelled by <c>aria-label</c>, <c>aria-labelledby</c>, or <c>&lt;label&gt;</c>, and skips elements named only by their own
/// text. The port has no testbed, so each test opens the same content in a page of its own (a frame's content as an iframe <c>srcdoc</c>,
/// where upstream serves it as a second document).
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class GetByLabelTests
{
    private static Regex Pattern(string source) => new(source, RegexOptions.None, TimeSpan.FromSeconds(5));

    [Fact]
    public Task Skips_a_button_named_by_its_own_text() =>
        RunWithScreenAsync(
            """<button>Contacts</button><div role="tab" aria-label="Contacts">C</div>""",
            async session =>
            {
                var screen = session.Screen;
                await Expect.That(screen.GetByLabel("Contacts")).ToHaveCountAsync(1);
                await Expect.That(screen.GetByLabel("Contacts")).ToHaveTextAsync("C");
            }
        );

    [Fact]
    public Task Matches_a_control_by_exact_substring_and_regex_label_queries() =>
        RunWithScreenAsync(
            """<label for="email">Work   email</label><input id="email"><button>Work email</button>""",
            async session =>
            {
                var screen = session.Screen;
                await Expect.That(screen.GetByLabel("Work email")).ToHaveAttributeAsync("id", "email");
                await Expect.That(screen.GetByLabel("work", exact: false)).ToHaveAttributeAsync("id", "email");
                await Expect.That(screen.GetByLabel(Pattern(@"^Work\s+email$"))).ToHaveAttributeAsync("id", "email");
                await Expect.That(screen.GetByLabel("Work")).ToHaveCountAsync(0);
            }
        );

    [Fact]
    public Task Matches_a_control_labelled_by_aria_labelledby_or_by_a_label_around_it() =>
        RunWithScreenAsync(
            """
            <span id="billing">Billing address</span><input id="by-labelledby" aria-labelledby="billing"><button>Billing address</button>
            <label>Phone <input id="by-wrapping-label"></label><button>Phone</button>
            """,
            async session =>
            {
                var screen = session.Screen;
                await Expect.That(screen.GetByLabel("Billing address")).ToHaveAttributeAsync("id", "by-labelledby");
                await Expect.That(screen.GetByLabel("Phone")).ToHaveAttributeAsync("id", "by-wrapping-label");
            }
        );

    [Fact]
    public Task Skips_elements_named_only_by_a_placeholder_title_alt_text_or_fieldset_legend() =>
        RunWithScreenAsync(
            """
            <input placeholder="Search">
            <input title="Coupon code">
            <img alt="Company logo" width="10" height="10">
            <fieldset><legend>Shipping</legend><input></fieldset>
            """,
            async session =>
            {
                var screen = session.Screen;
                await Expect.That(screen.GetByRole("textbox", "Search")).ToHaveCountAsync(1);
                await Expect.That(screen.GetByLabel("Search")).ToHaveCountAsync(0);
                await Expect.That(screen.GetByRole("textbox", "Coupon code")).ToHaveCountAsync(1);
                await Expect.That(screen.GetByLabel("Coupon code")).ToHaveCountAsync(0);
                await Expect.That(screen.GetByRole("image", "Company logo")).ToHaveCountAsync(1);
                await Expect.That(screen.GetByLabel("Company logo")).ToHaveCountAsync(0);
                await Expect.That(screen.GetByRole("group", "Shipping")).ToHaveCountAsync(1);
                await Expect.That(screen.GetByLabel("Shipping")).ToHaveCountAsync(0);
            }
        );

    [Fact]
    public Task Matches_a_labelled_control_inside_a_frame_and_skips_a_button_named_by_its_own_text_there() =>
        RunWithScreenAsync(
            "<iframe srcdoc=\""
                + """<label for="card">Card number</label><input id="card"><button>Card number</button>""".Replace(
                    "\"",
                    "&quot;",
                    StringComparison.Ordinal
                )
                + "\"></iframe>",
            async session =>
            {
                var frame = session.Web().FrameLocator("iframe");
                await Expect.That(frame.GetByLabel("Card number")).ToHaveAttributeAsync("id", "card");
                await Expect.That(frame.GetByLabel("card", exact: false)).ToHaveAttributeAsync("id", "card");
            }
        );

    [Fact]
    public Task Matches_a_label_that_carries_a_zero_width_space_or_a_soft_hyphen_by_the_word_without_it() =>
        RunWithScreenAsync(
            "<label>이름\u200b확인<input id=\"confirm\"></label><label>Co\u00adworker<input id=\"coworker\"></label>",
            async session =>
            {
                var screen = session.Screen;
                await Expect.That(screen.GetByLabel("이름확인")).ToHaveAttributeAsync("id", "confirm");
                await Expect.That(screen.GetByLabel("Coworker")).ToHaveAttributeAsync("id", "coworker");
                await Expect.That(screen.GetByLabel("Co\u00adworker")).ToHaveAttributeAsync("id", "coworker");
            }
        );
}
