// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.ReadNodeStates;

[Collection(BrowserCollection.Name)]
public sealed class DisabledStateTests(ChromiumPage chromium) : IClassFixture<ChromiumPage>
{
    [Fact]
    public async Task Inherits_from_a_disabled_fieldset_except_inside_its_first_legend()
    {
        await chromium.Page.SetContentAsync(
            """
            <fieldset disabled>
              <legend>Billing <button data-testid="legend-action">Edit</button></legend>
              <label>Card <input data-testid="fenced-input"></label>
              <button data-testid="fenced-button">Pay</button>
              <select data-testid="fenced-select"><option>One</option></select>
              <textarea data-testid="fenced-textarea"></textarea>
              <legend>Second <button data-testid="second-legend-action">Not exempt</button></legend>
            </fieldset>
            <fieldset>
              <legend>Shipping</legend>
              <button data-testid="free-button">Ship</button>
            </fieldset>
            <button data-testid="own-disabled" disabled>Own</button>
            <button data-testid="own-enabled">Enabled</button>
            """
        );
        var states = await DisabledByTestIdAsync();
        Assert.Equal(
            new Dictionary<string, bool>
            {
                ["legend-action"] = false,
                ["fenced-input"] = true,
                ["fenced-button"] = true,
                ["fenced-select"] = true,
                ["fenced-textarea"] = true,
                ["second-legend-action"] = true,
                ["free-button"] = false,
                ["own-disabled"] = true,
                ["own-enabled"] = false,
            },
            states
        );
        await AssertAgreesWithPlaywrightAsync(states);
    }

    [Fact]
    public async Task Follows_nested_fieldsets_an_inner_legend_frees_nothing_from_an_outer_disabled_fieldset()
    {
        await chromium.Page.SetContentAsync(
            """
            <fieldset disabled>
              <legend>Outer</legend>
              <fieldset data-testid="inner-fieldset">
                <legend>Inner <button data-testid="inner-legend-action">Still fenced</button></legend>
                <button data-testid="inner-button">Fenced twice</button>
              </fieldset>
            </fieldset>
            <fieldset>
              <legend>Outer open</legend>
              <fieldset disabled>
                <legend>Inner closed <button data-testid="closed-legend-action">Free</button></legend>
                <button data-testid="closed-button">Fenced</button>
              </fieldset>
            </fieldset>
            """
        );
        var states = await DisabledByTestIdAsync();
        Assert.True(states["inner-legend-action"]);
        Assert.True(states["inner-button"]);
        Assert.False(states["closed-legend-action"]);
        Assert.True(states["closed-button"]);
        states.Remove("inner-fieldset");
        await AssertAgreesWithPlaywrightAsync(states);
    }

    [Fact]
    public async Task Leaves_a_disabled_fieldset_itself_and_the_options_of_a_disabled_select_enabled()
    {
        await chromium.Page.SetContentAsync(
            """
            <fieldset disabled data-testid="fieldset">
              <legend>Billing</legend>
              <select data-testid="fenced-select"><option data-testid="fenced-option">Card</option></select>
            </fieldset>
            <select disabled data-testid="own-select">
              <option data-testid="option-of-disabled">Free</option>
              <optgroup label="Paid" disabled><option data-testid="in-disabled-optgroup">Pro</option></optgroup>
              <option data-testid="own-option" disabled>Team</option>
            </select>
            """
        );
        var states = await DisabledByTestIdAsync();
        Assert.Equal(
            new Dictionary<string, bool>
            {
                ["fieldset"] = false,
                ["fenced-select"] = true,
                ["fenced-option"] = true,
                ["own-select"] = true,
                ["option-of-disabled"] = false,
                ["in-disabled-optgroup"] = true,
                ["own-option"] = true,
            },
            states
        );
        await AssertAgreesWithPlaywrightAsync(states);
    }

    [Fact]
    public async Task Inherits_aria_disabled_from_an_ancestor_across_a_shadow_root_and_through_a_slot_until_an_aria_disabled_false_cuts_the_chain()
    {
        await chromium.Page.SetContentAsync(
            """
            <div aria-disabled="true">
              <button data-testid="under-aria">Save</button>
              <div role="group" aria-disabled="false">
                <button data-testid="reenabled">Cancel</button>
              </div>
              <span data-testid="plain-text">Just text</span>
              <x-host data-testid="host"></x-host>
            </div>
            <div role="toolbar" aria-disabled="true" data-testid="own-aria">
              <button data-testid="in-toolbar">Bold</button>
            </div>
            <button data-testid="outside">Outside</button>
            <x-locked><button data-testid="slotted">Slotted</button></x-locked>
            <x-unlocked aria-disabled="true"><button data-testid="slotted-reenabled">Slotted again</button></x-unlocked>
            <script>
              document.querySelector('x-locked').attachShadow({ mode: 'open' }).innerHTML = '<div aria-disabled="true"><slot></slot></div>';
              document.querySelector('x-unlocked').attachShadow({ mode: 'open' }).innerHTML = '<div role="group" aria-disabled="false"><slot></slot></div>';
              const host = document.querySelector('x-host');
              const root = host.attachShadow({ mode: 'open' });
              const button = document.createElement('button');
              button.textContent = 'Shadow';
              button.setAttribute('data-testid', 'in-shadow');
              root.appendChild(button);
            </script>
            """
        );
        var states = await DisabledByTestIdAsync();
        Assert.True(states["under-aria"]);
        Assert.False(states["reenabled"]);
        Assert.False(states["plain-text"]);
        Assert.True(states["in-shadow"]);
        Assert.True(states["own-aria"]);
        Assert.True(states["in-toolbar"]);
        Assert.False(states["outside"]);
        Assert.True(states["slotted"]);
        Assert.False(states["slotted-reenabled"]);
        states.Remove("host");
        // Unlike Playwright, the chain follows slots.
        states.Remove("slotted");
        states.Remove("slotted-reenabled");
        await AssertAgreesWithPlaywrightAsync(states);
    }

    [Fact]
    public async Task Inherits_aria_disabled_by_the_ARIA_role_of_the_descendant_so_an_editor_stays_enabled_and_an_image_map_link_and_a_datalist_do_not()
    {
        await chromium.Page.SetContentAsync(
            """
            <section role="group" aria-disabled="true" aria-label="Locked settings">
              <div contenteditable data-testid="editor">Draft</div>
              <img src="data:image/gif;base64,R0lGODlhAQABAAAAACw=" usemap="#regions" width="40" height="40" alt="map">
              <map name="regions"><area href="#uk" alt="UK" coords="0,0,40,40" data-testid="area"></map>
              <input list="cities"><datalist id="cities" data-testid="datalist"><option>London</option></datalist>
            </section>
            """
        );
        var states = new Dictionary<string, bool>();
        foreach (var testId in new[] { "editor", "area", "datalist" })
        {
            states[testId] = (await chromium.ReadAsync(chromium.Page.GetByTestId(testId)))!.Disabled;
        }

        Assert.Equal(
            new Dictionary<string, bool>
            {
                ["editor"] = false,
                ["area"] = true,
                ["datalist"] = true,
            },
            states
        );
        await AssertAgreesWithPlaywrightAsync(states);
    }

    [Fact]
    public async Task Reads_aria_disabled_without_case_sensitivity_on_the_element_and_above_it_only_for_roles_that_take_it()
    {
        await chromium.Page.SetContentAsync(
            """
            <button data-testid="own" aria-disabled="TRUE">Own</button>
            <div aria-disabled="TrUe"><button data-testid="inherited">Inherited</button></div>
            <div role="group" aria-disabled="FALSE"><button data-testid="cut">Cut</button></div>
            <span aria-disabled="TRUE" data-testid="plain">Plain</span>
            <a aria-disabled="true" data-testid="hrefless">Previous</a>
            <div contenteditable aria-disabled="true" data-testid="editor">Draft</div>
            """
        );
        var states = await DisabledByTestIdAsync();
        var expected = new Dictionary<string, bool>
        {
            ["own"] = true,
            ["inherited"] = true,
            ["cut"] = false,
            ["plain"] = false,
            ["hrefless"] = false,
            ["editor"] = false,
        };
        foreach (var (testId, disabled) in expected)
        {
            Assert.True(states[testId] == disabled, testId);
        }

        await AssertAgreesWithPlaywrightAsync(states);
    }

    // The `disabled` state per test id, false when the node reports none.
    private async Task<Dictionary<string, bool>> DisabledByTestIdAsync() =>
        (await chromium.CaptureAsync())
            .Where(node => node.TestId is not null)
            .ToDictionary(node => node.TestId!, node => node.Disabled);

    // Playwright's answer for the same elements, the reference the reader must agree with.
    private async Task AssertAgreesWithPlaywrightAsync(Dictionary<string, bool> states)
    {
        foreach (var (testId, disabled) in states)
        {
            Assert.True(disabled == await chromium.Page.GetByTestId(testId).IsDisabledAsync(), testId);
        }
    }
}
