// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.Support;
using E2E.Engine;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Ported from <c>describe('check()')</c> in upstream's <c>packages/electron/tests/integration/actions.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
[Collection("Electron apps")]
public sealed class CheckTests : IAsyncLifetime
{
    private readonly LaunchApp _apps = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _apps.DisposeAsync();

    [Fact]
    public async Task Checks_a_switch_defined_by_ElementInternals_a_role_list_or_an_upper_case_aria_checked_unchecks_one_whose_role_attribute_comes_without_aria_checked_checks_an_option_with_no_aria_checked_yet_and_leaves_a_checked_one_alone()
    {
        var page = """
            <body>
                  <x-switch tabindex="0" style="display:block;width:40px;height:20px">Internal</x-switch>
                  <div role="switch checkbox" aria-checked="false" tabindex="0" style="width:40px;height:20px" onclick="this.setAttribute('aria-checked', String(this.getAttribute('aria-checked') !== 'true'))">Listed</div>
                  <div role="checkbox" aria-checked="TRUE" tabindex="0" style="width:40px;height:20px" onclick="document.title = 'clicked'">Upper</div>
                  <x-switch role="switch" data-on tabindex="0" style="display:block;width:40px;height:20px">Held</x-switch>
                  <div role="listbox" aria-label="Colors"><div role="option" tabindex="0" onclick="this.setAttribute('aria-checked', 'true')">Blue</div></div>
                  <script>
                    customElements.define('x-switch', class extends HTMLElement {
                      constructor() {
                        super();
                        this.internals = this.attachInternals();
                        this.internals.role = 'switch';
                        this.internals.ariaChecked = String(this.hasAttribute('data-on'));
                        this.addEventListener('click', () => { this.internals.ariaChecked = String(this.internals.ariaChecked !== 'true'); });
                      }
                    });
                  </script></body>
            """;
        var on = await SurfaceOnPage.OpenAsync(_apps, page);
        // The reader runs in the page, which cannot see a role an element gives itself through its internals: the element
        // is found by its text, and its state is Chromium's.
        await on.PerformAsync(await on.TextAsync("Internal"), new LocatorAction.Check());
        Assert.Equal(
            "true",
            Reading.Json<string>(
                await on
                    .Windows.Require()
                    .Page.EvaluateInPageAsync("() => document.querySelector('x-switch').internals.ariaChecked", null)
            )
        );
        await on.PerformAsync(await on.NamedAsync("switch", "Listed"), new LocatorAction.Check());
        Assert.True((await on.NamedAsync("switch", "Listed")).States?.Checked);
        // Already checked: nothing is clicked.
        await on.PerformAsync(await on.NamedAsync("checkbox", "Upper"), new LocatorAction.Check());
        Assert.NotEqual("clicked", await on.Windows.Require().Page.TitleAsync());
        await on.PerformAsync(await on.NamedAsync("switch", "Held"), new LocatorAction.Uncheck());
        Assert.Equal(
            "false",
            Reading.Json<string>(
                await on
                    .Windows.Require()
                    .Page.EvaluateInPageAsync("() => document.querySelector('[data-on]').internals.ariaChecked", null)
            )
        );
        await on.PerformAsync(await on.NamedAsync("option", "Blue"), new LocatorAction.Check());
        Assert.True((await on.NamedAsync("option", "Blue")).States?.Checked);
    }

    [Fact]
    public async Task Checks_the_control_a_labels_text_names_waits_on_that_control_to_be_enabled_and_reads_it_after_the_click()
    {
        var page = """
            <body>
                  <label><input type="checkbox">Plain</label>
                  <label><input type="checkbox" aria-disabled="true">Locked</label>
                  <label role="switch" aria-checked="false"><input type="checkbox" disabled hidden>SMS reminders</label>
                  <input type="checkbox" id="kept"><label for="kept" onclick="event.preventDefault(); this.replaceWith(this.cloneNode(true))">Kept</label>
                  <label onclick="event.preventDefault(); this.replaceWith(this.cloneNode(true))"><input type="checkbox">Wrapped</label>
                  <ul><li><label><input type="checkbox" onchange="document.title = 'done ' + this.checked; this.closest('li').remove()">Buy milk</label></li>
                  <li><input type="checkbox" id="eggs" onchange="this.closest('li').remove()"><label for="eggs">Buy eggs</label></li></ul>
                  <input type="checkbox" id="swap" onclick="event.preventDefault(); this.replaceWith(Object.assign(document.createElement('input'), { type: 'checkbox', id: 'swap' }))"><label for="swap">Swap</label>
                  <input type="checkbox" id="taken" onchange="this.replaceWith(Object.assign(document.createElement('input'), { type: 'checkbox', id: 'taken' }))"><label for="taken">Taken</label>
                  <label><input type="checkbox" onclick="event.preventDefault(); this.replaceWith(Object.assign(document.createElement('input'), { type: 'checkbox', checked: true }))">Clone</label>
                  <input type="checkbox" id="saved" onchange="this.replaceWith(Object.assign(document.createElement('span'), { textContent: 'Saved' }))"><label for="saved">Save</label>
                  <input type="checkbox" aria-label="Reset" onclick="event.preventDefault(); this.replaceWith(Object.assign(document.createElement('input'), { type: 'checkbox', ariaLabel: 'Reset again' }))"></body>
            """;
        var on = await SurfaceOnPage.OpenAsync(_apps, page);
        var check = new LocatorAction.Check();
        await on.PerformAsync(await on.TextAsync("Plain"), check);
        Assert.True((await on.NamedAsync("checkbox", "Plain")).States?.Checked);
        // The label is enabled; the checkbox it names is not, and a click on the label would toggle it.
        await on.RejectsAsync(
            await on.TextAsync("Locked"),
            check,
            "NOT_ACTIONABLE",
            "the control its label names is disabled"
        );
        Assert.NotEqual(true, (await on.NamedAsync("checkbox", "Locked")).States?.Checked);
        Assert.True((await on.NamedAsync("switch", "SMS reminders")).States?.Disabled);
        await on.RejectsAsync(
            await on.NamedAsync("switch", "SMS reminders"),
            check,
            "NOT_ACTIONABLE",
            "the control its label names is disabled"
        );
        // The label cancels the click and puts a copy of itself in its place: the checkbox it names is still unchecked.
        await on.RejectsAsync(await on.TextAsync("Kept"), check, "NOT_ACTIONABLE", "did not check it");
        Assert.NotEqual(true, (await on.NamedAsync("checkbox", "Kept")).States?.Checked);
        // The same with a label that wraps its checkbox: the checkbox leaves the page with the label, unchecked once the click is cancelled.
        await on.RejectsAsync(await on.TextAsync("Wrapped"), check, "NOT_ACTIONABLE", "did not check it");
        // A todo list removes the row, label and box, once the box is checked: the click took.
        await on.PerformAsync(await on.TextAsync("Buy milk"), check);
        Assert.Equal("done true", await on.Windows.Require().Page.TitleAsync());
        await on.PerformAsync(await on.TextAsync("Buy eggs"), check);
        // The label stays and names a new box: that box is read, as the page shows it, whatever the one that left was.
        await on.RejectsAsync(
            await on.TextAsync("Swap"),
            check,
            "NOT_ACTIONABLE",
            "the control its label names now is unchecked"
        );
        await on.RejectsAsync(
            await on.TextAsync("Taken"),
            check,
            "NOT_ACTIONABLE",
            "the control its label names now is unchecked"
        );
        await on.PerformAsync(await on.TextAsync("Clone"), check);
        Assert.True((await on.NamedAsync("checkbox", "Clone")).States?.Checked);
        // The label stays and its box, checked, gives way to a "Saved": the click took.
        await on.PerformAsync(await on.TextAsync("Save"), check);
        // The box itself, clicked and replaced by an unchecked one.
        await on.RejectsAsync(
            await on.NamedAsync("checkbox", "Reset"),
            check,
            "NOT_ACTIONABLE",
            "did not check it: it left the page unchecked"
        );
    }

    [Fact]
    public async Task Clicks_nothing_when_the_app_sets_the_wanted_state_while_the_check_waits_for_the_box()
    {
        await using var app = await PublicApp.OneWindowAsync(
            """<body><label><input type="checkbox" disabled onchange="window.saved = this.checked">Notify</label></body>"""
        );
        await app.ScreenEvaluateAsync<object>(
            """
            () => {
              setTimeout(() => {
                const loaded = document.querySelector('input');
                loaded.checked = true;
                loaded.disabled = false;
              }, 300);
            }
            """
        );

        await app.Screen.GetByRole("checkbox", "Notify").CheckAsync();

        await Expect.That(app.Screen.GetByRole("checkbox", "Notify")).ToBeCheckedAsync();
        Assert.Null(await app.ScreenEvaluateAsync<bool?>("() => Reflect.get(window, 'saved') ?? null"));
    }

    [Fact]
    public async Task Reads_the_ARIA_checkbox_that_replaces_the_clicked_one_and_counts_the_click_done_when_what_the_locator_finds_now_has_no_checked_state_or_is_another_item_of_a_positional_locator()
    {
        const string page = """
            <body>
              <div role="checkbox" aria-checked="false" tabindex="0" onclick="const next = this.cloneNode(true); next.setAttribute('aria-checked', 'true'); this.replaceWith(next)">Saved copy</div>
              <div role="checkbox" aria-checked="false" tabindex="0" onclick="this.replaceWith(this.cloneNode(true))">Stale copy</div>
              <div role="checkbox" aria-checked="false" tabindex="0" data-testid="terms" onclick="this.outerHTML = '<p data-testid=terms>Accepted</p>'">Terms</div>
              <ul id="list"><li><div role="checkbox" aria-checked="false" tabindex="0" onclick="this.parentElement.remove()">Alpha</div></li>
              <li><div role="checkbox" aria-checked="false" tabindex="0" onclick="this.parentElement.remove()">Beta</div></li></ul></body>
            """;
        await using var app = await PublicApp.OneWindowAsync(page);
        var screen = app.Screen;
        var refusalWait = new ActionOptions { Timeout = TimeSpan.FromSeconds(3) };

        await screen.GetByRole("checkbox", "Saved copy").CheckAsync();
        await Expect.That(screen.GetByRole("checkbox", "Saved copy")).ToBeCheckedAsync();

        var refused = await Assert.ThrowsAnyAsync<E2EException>(() =>
            screen.GetByRole("checkbox", "Stale copy").CheckAsync(refusalWait)
        );
        Assert.Contains("did not check it", refused.Message, StringComparison.Ordinal);
        await Expect.That(screen.GetByRole("checkbox", "Stale copy")).Not.ToBeCheckedAsync();

        await screen.GetByTestId("terms").CheckAsync(refusalWait);
        await Expect.That(screen.GetByText("Accepted")).ToHaveCountAsync(1);

        await screen.Members<ElectronScreenMembers>().Locator("#list [role=checkbox]").First().CheckAsync();
        await Expect.That(screen.GetByRole("checkbox", "Alpha")).ToHaveCountAsync(0);
        await Expect.That(screen.GetByRole("checkbox", "Beta")).Not.ToBeCheckedAsync();
    }
}
