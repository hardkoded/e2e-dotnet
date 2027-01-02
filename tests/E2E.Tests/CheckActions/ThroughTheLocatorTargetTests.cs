// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E;
using E2E.Engine;
using static E2E.Tests.CheckActions.CheckPage;

namespace E2E.Tests.CheckActions;

/// <summary>
/// <c>check</c> and <c>uncheck</c> through a screen locator, ported from upstream
/// <c>check-actions.test.ts</c>. Upstream's locator is a CSS selector; this port finds the
/// control by role and name.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ThroughTheLocatorTargetTests
{
    [Fact]
    public async Task Checks_a_radio_the_app_replaces_with_its_selected_view()
    {
        await RunWithScreenAsync(
            """
            <div id="plan"><label><input type="radio" name="plan" id="pro"
              onchange="document.getElementById('plan').innerHTML = '<p>Pro selected</p>'">Pro</label></div>
            """,
            async session =>
            {
                await session.Screen.GetByRole("radio", "Pro").CheckAsync();
                Assert.Equal(
                    "Pro selected",
                    await session.Web().EvaluateAsync<string>("() => document.getElementById('plan').textContent")
                );
            }
        );
    }

    [Fact]
    public async Task Leaves_what_replaced_the_control_to_the_next_read_even_an_unchecked_copy()
    {
        await RunWithScreenAsync(
            """
            <div id="terms"><label><input type="checkbox" id="box"
              onchange="document.getElementById('terms').innerHTML = '<label><input type=checkbox id=box>Agree</label>'">Agree</label></div>
            """,
            async session =>
            {
                await session.Screen.GetByRole("checkbox", "Agree").CheckAsync();
                Assert.False(await session.Web().EvaluateAsync<bool>("() => document.getElementById('box').checked"));
            }
        );
    }

    [Fact]
    public async Task Checks_a_radio_that_navigates_on_change()
    {
        using var site = await TinySite.StartAsync(context =>
            TinySite.RespondAsync(
                context,
                context.Request.Url!.AbsolutePath == "/"
                    ? """<label><input type="radio" name="plan" id="pro" onchange="location.href = '/next'">Pro</label>"""
                    : "<p>Next page</p>"
            )
        );
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = EngineDefinitions.Of(WebEngine.Create(new WebEngineOptions { Headless = true })),
                HookApp = HookApps.At(site.Url),
                Model = new ScriptedModel(_ => throw new InvalidOperationException("no model call expected")),
                BaseUrl = site.Url,
                TestTitle = "check actions > through the locator target",
                ActionTimeout = TimeSpan.FromSeconds(2),
            }
        );
        await session.Screen.NavigateAsync("/");

        await session.Screen.GetByRole("radio", "Pro").CheckAsync();
        await session.Web().WaitForURLAsync("/next");
        session.Complete(null);
    }

    [Fact]
    public async Task Checks_and_unchecks_a_checkbox_and_clicks_nothing_already_in_the_wanted_state()
    {
        await RunWithScreenAsync(
            CountClicks + """<label><input type="checkbox" id="box">Notify</label>""",
            async session =>
            {
                var box = session.Screen.GetByRole("checkbox", "Notify");
                await box.CheckAsync();
                await box.CheckAsync();
                Assert.True(await session.Web().EvaluateAsync<bool>("() => document.getElementById('box').checked"));
                await box.UncheckAsync();
                Assert.False(await session.Web().EvaluateAsync<bool>("() => document.getElementById('box').checked"));
                Assert.Equal(2, await session.Web().EvaluateAsync<int>("() => window.clicks"));
            }
        );
    }

    [Fact]
    public async Task Checks_an_ARIA_checkbox_and_switches_whose_state_ElementInternals_holds()
    {
        await RunWithScreenAsync(
            """
            <div role="checkbox" id="box" aria-checked="false" tabindex="0"
              onclick="this.setAttribute('aria-checked', String(this.getAttribute('aria-checked') !== 'true'))">Notify</div>
            <x-switch id="internal" tabindex="0" style="display:block;width:40px;height:20px">Internal</x-switch>
            <x-switch id="held" role="switch" data-on tabindex="0" style="display:block;width:40px;height:20px">Held</x-switch>
            <script>
              customElements.define('x-switch', class extends HTMLElement {
                constructor() {
                  super();
                  const internals = this.attachInternals();
                  internals.role = 'switch';
                  internals.ariaChecked = String(this.hasAttribute('data-on'));
                  this.addEventListener('click', () => { internals.ariaChecked = String(internals.ariaChecked !== 'true'); this.dataset.state = internals.ariaChecked; });
                }
              });
            </script>
            """,
            async session =>
            {
                await session.Screen.GetByRole("checkbox", "Notify").CheckAsync();
                Assert.Equal(
                    "true",
                    await session
                        .Web()
                        .EvaluateAsync<string>("() => document.getElementById('box').getAttribute('aria-checked')")
                );
                await session.Web().Locator("#internal").CheckAsync();
                await session.Web().Locator("#internal").CheckAsync();
                Assert.Equal(
                    "true",
                    await session.Web().EvaluateAsync<string>("() => document.getElementById('internal').dataset.state")
                );
                await session.Web().Locator("#held").UncheckAsync();
                Assert.Equal(
                    "false",
                    await session.Web().EvaluateAsync<string>("() => document.getElementById('held').dataset.state")
                );
            }
        );
    }

    [Fact]
    public async Task Waits_for_a_controlled_checkbox_that_commits_its_state_after_a_timer()
    {
        await RunWithScreenAsync(
            """
            <label><input type="checkbox" id="box"
              onclick="const box = this; const next = box.checked; event.preventDefault();
                setTimeout(() => { box.checked = next; }, 300)">Notify</label>
            """,
            async session =>
            {
                await session.Screen.GetByRole("checkbox", "Notify").CheckAsync();
                Assert.True(await session.Web().EvaluateAsync<bool>("() => document.getElementById('box').checked"));
            }
        );
    }

    [Fact]
    public async Task Waits_for_a_switch_whose_aria_checked_flips_after_a_timer()
    {
        await RunWithScreenAsync(
            """
            <button role="switch" id="toggle" aria-checked="true"
              onclick="setTimeout(() => this.setAttribute('aria-checked', String(this.getAttribute('aria-checked') !== 'true')), 300)">Wi-Fi</button>
            """,
            async session =>
            {
                await session.Screen.GetByRole("switch", "Wi-Fi").UncheckAsync();
                Assert.Equal(
                    "false",
                    await session
                        .Web()
                        .EvaluateAsync<string>("() => document.getElementById('toggle').getAttribute('aria-checked')")
                );
            }
        );
    }

    [Fact]
    public async Task Fails_a_rejected_click_on_a_control_a_later_re_render_replaces()
    {
        await RunWithScreenAsync(
            """
            <div id="terms"><label><input type="checkbox" id="box" onclick="event.preventDefault();
              setTimeout(() => { document.getElementById('terms').innerHTML = '<label><input type=checkbox id=box>Agree</label>'; }, 300)">Agree</label></div>
            """,
            async session =>
            {
                var failure = await Assert.ThrowsAsync<TestException>(() =>
                    session.Screen.GetByRole("checkbox", "Agree").CheckAsync()
                );
                var error = Assert.IsType<EngineException>(failure.InnerException);
                Assert.Equal("ACTION_FAILED", failure.Code);
                Assert.Equal("NOT_ACTIONABLE", error.Code);
                Assert.Equal(
                    "check clicked the control but its checked state did not change before the control was replaced",
                    error.Message
                );
            }
        );
    }

    [Fact]
    public async Task Checks_the_checkbox_a_switch_label_wraps_not_the_label()
    {
        await RunWithScreenAsync(
            """<label role="switch" aria-checked="false" id="sms"><input type="checkbox" id="box" hidden>SMS reminders</label>""",
            async session =>
            {
                await session.Web().Locator("#sms").CheckAsync();
                Assert.True(await session.Web().EvaluateAsync<bool>("() => document.getElementById('box').checked"));
            }
        );
    }

    [Fact]
    public async Task Fails_a_click_that_left_the_control_as_it_was()
    {
        await RunWithScreenAsync(
            """<label><input type="checkbox" id="box" onclick="event.preventDefault()">Locked</label>""",
            async session =>
            {
                var failure = await Assert.ThrowsAsync<TestException>(() =>
                    session.Screen.GetByRole("checkbox", "Locked").CheckAsync()
                );
                var error = Assert.IsType<EngineException>(failure.InnerException);
                Assert.Equal("ACTION_FAILED", failure.Code);
                Assert.Equal("NOT_ACTIONABLE", error.Code);
                Assert.Equal("check clicked the control but its checked state did not change", error.Message);
            }
        );
    }

    [Fact]
    public async Task Refuses_to_uncheck_a_radio_without_clicking_it()
    {
        await RunWithScreenAsync(
            CountClicks + """<label><input type="radio" name="plan" id="pro" checked>Pro</label>""",
            async session =>
            {
                var failure = await Assert.ThrowsAsync<TestException>(() =>
                    session.Screen.GetByRole("radio", "Pro").UncheckAsync()
                );
                var error = Assert.IsType<EngineException>(failure.InnerException);
                Assert.Equal("ACTION_FAILED", failure.Code);
                Assert.Equal("NOT_ACTIONABLE", error.Code);
                Assert.Equal(0, await session.Web().EvaluateAsync<int>("() => window.clicks"));
            }
        );
    }

    [Fact]
    public async Task Unchecks_an_ARIA_radio_by_clicking_it_leaving_the_radio_behavior_to_its_script()
    {
        await RunWithScreenAsync(
            """
            <div role="radio" id="pro" aria-checked="true" tabindex="0"
              onclick="this.setAttribute('aria-checked', 'false')">Pro</div>
            """,
            async session =>
            {
                await session.Screen.GetByRole("radio", "Pro").UncheckAsync();
                Assert.Equal(
                    "false",
                    await session
                        .Web()
                        .EvaluateAsync<string>("() => document.getElementById('pro').getAttribute('aria-checked')")
                );
            }
        );
    }

    [Fact]
    public async Task Fails_an_ARIA_radio_whose_click_keeps_it_checked_naming_the_radio_group()
    {
        await RunWithScreenAsync(
            """<div role="radio" id="pro" aria-checked="true" tabindex="0">Pro</div>""",
            async session =>
            {
                var failure = await Assert.ThrowsAsync<TestException>(() =>
                    session.Screen.GetByRole("radio", "Pro").UncheckAsync()
                );
                var error = Assert.IsType<EngineException>(failure.InnerException);
                Assert.Equal("NOT_ACTIONABLE", error.Code);
                Assert.Contains("another radio in its group", error.Message);
            }
        );
    }

    [Fact]
    public async Task Refuses_a_control_that_cannot_be_checked_and_the_text_inside_a_non_button_switch()
    {
        await RunWithScreenAsync(
            """
            <button id="go">Go</button>
            <div role="switch" aria-checked="false" tabindex="0" onclick="this.setAttribute('aria-checked', 'true')"><span id="wifi">Wi-Fi</span></div>
            """,
            async session =>
            {
                foreach (var selector in new[] { "#go", "#wifi" })
                {
                    var failure = await Assert.ThrowsAsync<TestException>(() =>
                        session.Web().Locator(selector).CheckAsync()
                    );
                    var error = Assert.IsType<EngineException>(failure.InnerException);
                    Assert.Equal("ACTION_FAILED", failure.Code);
                    Assert.Equal("NOT_ACTIONABLE", error.Code);
                }

                Assert.Equal(
                    "false",
                    await session
                        .Web()
                        .EvaluateAsync<string>(
                            "() => document.querySelector('[role=switch]').getAttribute('aria-checked')"
                        )
                );
            }
        );
    }

    [Fact]
    public async Task Reads_the_native_checked_state_and_type_not_getters_the_page_defines_on_the_box()
    {
        await RunWithScreenAsync(
            """
            <label><input type="checkbox" id="all">Select all</label>
            <label><input is="digest-switch" type="checkbox" id="digest">Daily digest</label><script>
              const all = document.getElementById('all');
              all.indeterminate = true;
              const { get, set } = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'checked');
              Object.defineProperty(all, 'checked', { set, get() { return this.indeterminate || get.call(this); } });
              customElements.define('digest-switch', class extends HTMLInputElement { get type() { return 'switch'; } }, { extends: 'input' });
            </script>
            """,
            async session =>
            {
                await session.Screen.GetByRole("checkbox", "Select all").CheckAsync();
                Assert.True(
                    await session
                        .Web()
                        .EvaluateAsync<bool>(
                            "() => Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'checked').get.call(document.getElementById('all'))"
                        )
                );
                await session.Web().Locator("#digest").CheckAsync();
                Assert.True(await session.Web().EvaluateAsync<bool>("() => document.getElementById('digest').checked"));
            }
        );
    }

    [Fact]
    public async Task Checks_a_native_option_by_its_aria_checked()
    {
        await RunWithScreenAsync(
            """
            <select multiple onchange="this.options[0].ariaChecked = String(this.options[0].selected)">
              <option id="blue" aria-checked="false">Blue</option><option>Red</option></select>
            """,
            async session =>
            {
                await session.Web().Locator("#blue").CheckAsync();
                Assert.Equal(
                    "true,true",
                    await session
                        .Web()
                        .EvaluateAsync<string>(
                            "() => [document.getElementById('blue').selected, document.getElementById('blue').ariaChecked].join()"
                        )
                );
            }
        );
    }
}
