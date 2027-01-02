// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.NUnit.Tests.Helpers;

namespace E2E.NUnit.Tests.Forms;

/// <summary>
/// <c>test.describe('forms')</c> of upstream's <c>apps/testbed/tests/forms.e2e.ts</c>, against the playground's <c>/forms</c> page.
/// All five tests are ported. The class carries the <c>forms</c> category (upstream's <c>tags: ['forms']</c>).
/// </summary>
[Category("forms")]
public sealed class FormsTests : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" } }""",
        AppContext.BaseDirectory,
        _ => null
    );

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    // Upstream's beforeEach. NUnit runs the base class's SetUp (which starts the session) before this one.
    [SetUp]
    public async Task OpenForms()
    {
        await Screen.NavigateAsync("/forms");
    }

    [Test]
    public async Task Fills_clears_and_submits_a_profile()
    {
        await Screen.GetByLabel("Full name").FillAsync("Ada Lovelace");
        await Screen.GetByPlaceholder("Tell us about yourself").FillAsync("First programmer.");
        await Screen.GetByLabel("Team").SelectOptionAsync("Web");
        await Expect.That(Screen.GetByLabel("Team")).ToHaveValueAsync("web");
        await Screen.GetByLabel("Team").SelectOptionAsync(new E2E.SelectOption { Index = 2 });
        await Expect.That(Screen.GetByLabel("Team")).ToHaveValueAsync("mobile");

        var notifications = Screen.GetByRole("group", "Notifications");
        await Expect.That(notifications.GetByRole("checkbox")).ToHaveCountAsync(2);
        await Screen.GetByLabel("Email notifications").CheckAsync();
        await Screen.GetByLabel("Weekly digest").UncheckAsync();
        await Expect.That(Screen.GetByLabel("Email notifications")).ToBeCheckedAsync();
        await Expect.That(Screen.GetByLabel("Weekly digest")).Not.ToBeCheckedAsync();

        await Screen.GetByRole("button", "Save profile").TapAsync();
        await Expect.That(Screen.GetByRole("status", "Save result")).ToHaveTextAsync("Saved profile for Ada Lovelace");
    }

    [Test]
    public async Task Validates_required_fields()
    {
        await Screen.GetByLabel("Full name").FillAsync("temp");
        await Screen.GetByLabel("Full name").ClearAsync();
        await Screen.GetByRole("button", "Save profile").TapAsync();
        await Expect.That(Screen.GetByRole("status", "Save result")).ToHaveTextAsync("Name is required");
    }

    [Test]
    public async Task Reads_current_values_without_retrying()
    {
        var prefilled = Screen.GetByDisplayValue("prefilled-value");
        await Expect.That(prefilled).ToBeVisibleAsync();

        await Screen.GetByLabel("Full name").FillAsync("Grace");
        var value = await Screen.GetByLabel("Full name").InputValueAsync();
        Assert.That(value, Is.EqualTo("Grace"));
        var placeholder = await Screen.GetByLabel("Full name").GetAttributeAsync("placeholder");
        Assert.That(placeholder, Is.EqualTo("Ada Lovelace"));
    }

    [Test]
    public async Task Types_with_key_events_where_fill_leaves_the_app_cold()
    {
        var city = Screen.GetByLabel("City");
        var suggestions = Screen.GetByRole("list", "City suggestions").GetByRole("listitem");

        await city.FillAsync("W");
        await Expect.That(city).ToHaveValueAsync("W");
        await Expect.That(suggestions).ToHaveCountAsync(0);

        await city.ClearAsync();
        await city.PressSequentiallyAsync("Wa", new PressSequentiallyOptions { Delay = TimeSpan.FromMilliseconds(20) });
        await Expect.That(city).ToHaveValueAsync("Wa");
        await Expect.That(suggestions).ToHaveCountAsync(1);
        await Expect.That(suggestions.First()).ToHaveTextAsync("Warsaw");
    }

    [Test]
    public async Task PressSequentially_appends_to_a_prefilled_field_it_focuses()
    {
        await Screen.NavigateAsync(
            Content(
                """<input aria-label="City" value="War"><textarea aria-label="Note">Hello</textarea>"""
                    + """<div contenteditable role="textbox" aria-label="Rich">Hello <b>big</b><span contenteditable="false"><span contenteditable="true">Nested</span></span></div>"""
                    + """<div contenteditable role="textbox" aria-label="Lines"><p>Hello</p><p><br></p></div>"""
                    + """<input aria-label="Amount" value="10" onfocus="this.select()">"""
                    + """<div contenteditable role="textbox" aria-label="Draft" onfocus="getSelection().selectAllChildren(this)">Hello</div>"""
                    + """<div contenteditable><input aria-label="Inline" value="Hello"></div>"""
            )
        );
        var city = Screen.GetByRole("textbox", "City");
        var note = Screen.GetByRole("textbox", "Note");
        var rich = Screen.GetByRole("textbox", "Rich");
        var lines = Screen.GetByRole("textbox", "Lines");
        var amount = Screen.GetByRole("textbox", "Amount");
        var draft = Screen.GetByRole("textbox", "Draft");
        var inline = Screen.GetByRole("textbox", "Inline");
        await city.PressAsync("Home");
        await note.PressSequentiallyAsync("saw");
        await city.PressSequentiallyAsync("saw");
        await rich.PressSequentiallyAsync("saw");
        await lines.PressSequentiallyAsync("saw");
        await amount.PressSequentiallyAsync("25");
        await draft.PressSequentiallyAsync("saw");
        await inline.PressSequentiallyAsync("saw");
        await Expect.That(city).ToHaveValueAsync("Warsaw");
        await Expect.That(note).ToHaveValueAsync("Hellosaw");
        await Expect.That(rich).ToHaveTextAsync("Hello bigNestedsaw");
        await Expect
            .That(WebContext.Locator("""[aria-label="Rich"] [contenteditable="true"]"""))
            .ToHaveTextAsync("Nested");
        await Expect.That(WebContext.Locator("""[aria-label="Lines"] p:last-child""")).ToHaveTextAsync("saw");
        await Expect.That(amount).ToHaveValueAsync("25");
        await Expect.That(draft).ToHaveTextAsync("saw");
        await Expect.That(inline).ToHaveValueAsync("Hellosaw");
    }
}
