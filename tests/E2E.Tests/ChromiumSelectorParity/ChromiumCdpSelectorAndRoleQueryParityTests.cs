// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.ChromiumSelectorParity;

/// <summary>
/// Upstream's <c>describe('Chromium CDP selector and role-query parity')</c> of
/// <c>packages/web/tests/integration/chromium-selector-parity.test.ts</c>. The port drives Chromium through Playwright, so a raw
/// selector is Playwright's own; each case runs the engine and Playwright side by side and compares the <c>data-testid</c> of every
/// match. The direct <c>querySelectorAllDeep</c> check of upstream's last <c>it</c> has no counterpart here, since the port has no
/// CDP node-ops engine, so that test is <c>Partial_</c> and checks the same page through the engine. The raw role accname test
/// is <c>Partial_</c> too: Playwright names a native option by its text until Microsoft.Playwright 1.66.0, so upstream's
/// option-label name assertions wait on #4169.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ChromiumCdpSelectorAndRoleQueryParityTests : IAsyncLifetime
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private IEngineSession _engine = null!;
    private IPage _page = null!;

    public async Task InitializeAsync()
    {
        _engine = await WebSemanticsTests.OpenAsync("about:blank", new WebEngineOptions { Headless = true });
        _page = WebEngine.SurfaceOf(_engine)!.Page();
    }

    Task IAsyncLifetime.DisposeAsync() => _engine.DisposeAsync().AsTask();

    private static TextMatch Exact(string value) => TextMatch.FromString(value);

    private static LocatorExpression ByRole(string role, string? name = null) =>
        LocatorExpression.ForRole(role, name is null ? null : Exact(name), new RoleOptions());

    private static LocatorExpression RawSelector(string value) => WebLocators.SelectorNode(value);

    private async Task SetContentAsync(string html, string? init = null)
    {
        await _page.SetContentAsync(html);
        if (init is not null)
        {
            await _page.EvaluateAsync(init);
        }
    }

    private async Task<string[]> RawIdsAsync(string selector)
    {
        var nodes = await _engine.LocateAsync(RawSelector(selector), Timeout, CancellationToken.None);
        return [.. nodes.Select(node => node.TestId!)];
    }

    private Task<string[]> PlaywrightIdsAsync(string selector) =>
        _page
            .Locator(selector)
            .EvaluateAllAsync<string[]>("elements => elements.map(element => element.getAttribute('data-testid'))");

    private async Task ExpectSameAsPlaywrightAsync(string selector, string[] expected)
    {
        Assert.Equal(expected, await PlaywrightIdsAsync(selector));
        Assert.Equal(expected, await RawIdsAsync(selector));
    }

    [Fact]
    public async Task Partial_Aligns_raw_role_disabled_states_for_native_controls_options_optgroups_and_shadow_isolated_fieldsets()
    {
        await SetContentAsync(
            """
            <button disabled data-testid="native">Native</button>
            <div role="button" disabled data-testid="custom">Custom</div>
            <div aria-disabled="true"><button data-testid="desc">Desc</button></div>
            <select disabled><option data-testid="opt-enabled">Berlin</option><option disabled data-testid="opt-disabled">Paris</option></select>
            <fieldset disabled><select><option data-testid="opt-fs-disabled">Rome</option></select></fieldset>
            <fieldset disabled><div id="shadow-fs-host"></div></fieldset>
            """,
            """
            () => {
              document.getElementById('shadow-fs-host').attachShadow({ mode: 'open' }).innerHTML =
                '<select><option data-testid="opt-shadow-enabled">Tokyo</option></select>';
            }
            """
        );
        await ExpectSameAsPlaywrightAsync("role=button[disabled=true]", ["native", "desc"]);
        await ExpectSameAsPlaywrightAsync("role=button[disabled=false]", ["custom"]);
        await ExpectSameAsPlaywrightAsync("role=option[name=\"Berlin\"][disabled=false]", ["opt-enabled"]);
        await ExpectSameAsPlaywrightAsync("role=option[name=\"Paris\"][disabled=true]", ["opt-disabled"]);
        await ExpectSameAsPlaywrightAsync("role=option[name=\"Rome\"][disabled=true]", ["opt-fs-disabled"]);
        await ExpectSameAsPlaywrightAsync("role=option[name=\"Tokyo\"][disabled=false]", ["opt-shadow-enabled"]);
        await ExpectSameAsPlaywrightAsync("role=option[name=\"Tokyo\"][disabled=true]", []);
    }

    [Fact]
    public async Task Aligns_raw_role_names_that_hold_a_presentational_icon_whose_alt_and_title_add_nothing()
    {
        await SetContentAsync(
            """
            <button data-testid="pres-alt"><img role="presentation" alt="icon">Dismiss</button>
            <button data-testid="pres-title"><span role="none" title="Tip"></span>Open</button>
            <button data-testid="pres-global"><img role="none" aria-hidden="false" alt="icon">Close</button>
            <button data-testid="pres-svg"><svg role="presentation" width="10" height="10"><title>Star</title></svg>Save</button>
            """
        );
        await ExpectSameAsPlaywrightAsync("role=button[name=\"Dismiss\"]", ["pres-alt"]);
        await ExpectSameAsPlaywrightAsync("role=button[name=\"Open\"]", ["pres-title"]);
        await ExpectSameAsPlaywrightAsync("role=button[name=\"iconClose\"]", ["pres-global"]);
        await ExpectSameAsPlaywrightAsync("role=button[name=\"Save\"]", ["pres-svg"]);
    }

    [Fact]
    public async Task Aligns_raw_role_shadow_host_accname_in_default_and_include_hidden_modes()
    {
        await SetContentAsync(
            """
            <x-box id="shadow-btn" role="button" data-testid="shadow-btn">Fallback</x-box>
            <button data-testid="inc-hidden"><span aria-hidden="true">Help</span> FAQ</button>
            """,
            """
            () => {
              document.getElementById('shadow-btn').attachShadow({ mode: 'open' }).innerHTML = '<span>Shadow</span>';
            }
            """
        );
        await ExpectSameAsPlaywrightAsync("role=button[name=\"Shadow\"]", ["shadow-btn"]);
        await ExpectSameAsPlaywrightAsync("role=button[name=\"FallbackShadow\"]", []);
        await ExpectSameAsPlaywrightAsync("role=button[include-hidden=true][name=\"FallbackShadow\"]", ["shadow-btn"]);
        await ExpectSameAsPlaywrightAsync("role=button[include-hidden=true][name=\"Help FAQ\"]", ["inc-hidden"]);
    }

    [Fact]
    public async Task Partial_Aligns_raw_role_accname_descendant_exclusions_table_figure_captions_aria_owns_block_separators_placeholder_types_and_prohibited_roles()
    {
        await SetContentAsync(
            """
            <style>.show-og[hidden] { display: block !important; }</style>
            <select>
              <optgroup hidden label="Hidden"><option data-testid="opt-hidden">One</option></optgroup>
              <optgroup hidden class="show-og" label="Shown"><option data-testid="opt-shown-override">Override</option></optgroup>
              <option data-testid="opt-vis">Two</option>
              <option data-testid="opt-label" label="Compact layout">Compact</option>
            </select>
            <button data-testid="opt-label-btn">Pick <select><option label="Large" data-testid="opt-label-inner">L</option></select></button>
            <div role="button" data-testid="status-btn">Inbox <span role="status" aria-labelledby="counter">3</span></div><span id="counter">Unread</span>
            <div role="button" data-testid="empty-block">Alpha<div></div>Beta</div>
            <input type="text" placeholder="Hello" data-testid="ph-text">
            <input type="date" placeholder="Hello" data-testid="ph-date">
            <input type="color" placeholder="Hello" data-testid="ph-color">
            <strong title="Label" data-testid="prohibited-strong">Word</strong>
            <p aria-label="Label" data-testid="prohibited-p">Para</p>
            <time aria-label="Label" data-testid="prohibited-time">noon</time>
            <button data-testid="note-btn">Inbox <span role="note">3</span></button>
            <button data-testid="tablist-btn">Inbox <span role="tablist">3</span></button>
            <button data-testid="math-btn">Inbox <math><mi>3</mi></math></button>
            <button aria-owns="owned-note" data-testid="owns-note-btn">Mail</button><span id="owned-note" role="note">9</span>
            <div role="button" data-testid="table-cap-btn">Open <table><caption>Q1</caption><tr><td>100</td></tr></table></div>
            <div role="button" data-testid="table-plain-btn">Open <table><tr><td>Report</td></tr></table></div>
            <div role="button" data-testid="table-title-btn">Open <table title="T"><tr><td>Summary</td></tr></table></div>
            <div role="button" data-testid="table-pres-btn">Open <table role="presentation"><caption>Cap</caption><tr><td>Cell</td></tr></table></div>
            <div role="button" data-testid="fig-aria-btn">Open <figure aria-label="Photo"><figcaption>Caption</figcaption></figure></div>
            <div role="button" aria-owns="owned-fig" data-testid="fig-owns-btn">Open <figure id="owned-fig" aria-label="Snap"></figure></div>
            """
        );
        await ExpectSameAsPlaywrightAsync(
            "role=option",
            ["opt-shown-override", "opt-vis", "opt-label", "opt-label-inner"]
        );
        // Not ported (#4169): Playwright's role selector names native options by their text until Microsoft.Playwright 1.66.0,
        // so `role=option[name="Compact layout"]` and `role=button[name="Pick Large"]` have no counterpart here yet.
        await ExpectSameAsPlaywrightAsync("role=button[name=\"Inbox Unread\"]", ["status-btn"]);
        await ExpectSameAsPlaywrightAsync("role=button[name=\"Alpha Beta\"]", ["empty-block"]);
        await ExpectSameAsPlaywrightAsync("role=button[name=\"AlphaBeta\"]", []);
        await ExpectSameAsPlaywrightAsync("role=textbox[name=\"Hello\"]", ["ph-text"]);
        await ExpectSameAsPlaywrightAsync("role=strong[name=\"Label\"]", []);
        await ExpectSameAsPlaywrightAsync("role=paragraph[name=\"Label\"]", []);
        await ExpectSameAsPlaywrightAsync("role=time[name=\"Label\"]", []);
        await ExpectSameAsPlaywrightAsync("role=button[name=\"Inbox\"]", ["note-btn", "tablist-btn", "math-btn"]);
        await ExpectSameAsPlaywrightAsync("role=button[name=\"Inbox 3\"]", []);
        await ExpectSameAsPlaywrightAsync("role=button[name=\"Mail\"]", ["owns-note-btn"]);
        await ExpectSameAsPlaywrightAsync("role=button[name=\"Open Q1\"]", ["table-cap-btn"]);
        await ExpectSameAsPlaywrightAsync("role=button[name=\"Open Report\"]", ["table-plain-btn"]);
        await ExpectSameAsPlaywrightAsync("role=button[name=\"Open Summary\"]", ["table-title-btn"]);
        await ExpectSameAsPlaywrightAsync("role=button[name=\"Open Cap Cell\"]", ["table-pres-btn"]);
        await ExpectSameAsPlaywrightAsync("role=button[name=\"Open Photo\"]", ["fig-aria-btn"]);
        await ExpectSameAsPlaywrightAsync("role=button[name=\"Open Snap\"]", ["fig-owns-btn"]);
    }

    [Fact]
    public async Task Aligns_anchored_regex_text_matching_and_shadow_root_text_suppression()
    {
        await SetContentAsync(
            """<button data-testid="outer">Save <span>or <b data-testid="deep">Save</b> as</span></button><div id="shadow-text" data-testid="shadow-text-host"></div>""",
            """
            () => {
              document.getElementById('shadow-text').attachShadow({ mode: 'open' }).innerHTML = 'Hello <span>or <b>Hello</b></span>';
            }
            """
        );
        await ExpectSameAsPlaywrightAsync("button:text-matches(\"^Save\")", ["outer"]);
        await ExpectSameAsPlaywrightAsync("text=/^Save/", ["outer", "deep"]);
        Assert.Empty(await RawIdsAsync("text:light=/^Hello/"));
    }

    [Fact]
    public async Task Keeps_an_or_inside_a_has_filter_in_document_order_across_an_open_shadow_root_as_outside_the_filter()
    {
        await SetContentAsync(
            "<article data-testid=\"account\"><div id=\"profile\"></div><div data-testid=\"fallback\">No priority</div></article>",
            """
            () => {
              document.getElementById('profile').attachShadow({ mode: 'open' }).innerHTML =
                '<div data-testid="profile"><span data-testid="vip">Priority</span></div>';
            }
            """
        );
        static LocatorExpression ByTestId(string value, LocatorExpression? scope = null) =>
            new()
            {
                Kind = "testid",
                Value = value,
                Parent = scope,
            };
        var preferred = new LocatorExpression
        {
            Kind = "index",
            Index = 0,
            Source = new LocatorExpression
            {
                Kind = "union",
                Left = ByTestId("profile"),
                Right = ByTestId("fallback"),
            },
        };
        var pwPreferred = _page.GetByTestId("profile").Or(_page.GetByTestId("fallback")).First;
        Assert.Equal("profile", await pwPreferred.GetAttributeAsync("data-testid"));
        Assert.Equal(
            1,
            await _page
                .GetByTestId("account")
                .Filter(new LocatorFilterOptions { Has = pwPreferred.GetByTestId("vip") })
                .CountAsync()
        );
        Assert.Equal(
            ["profile"],
            (await _engine.LocateAsync(preferred, Timeout, CancellationToken.None)).Select(node => node.TestId)
        );
        Assert.Single(
            await _engine.LocateAsync(
                new LocatorExpression
                {
                    Kind = "filter",
                    Source = ByTestId("account"),
                    Has = ByTestId("vip", preferred),
                },
                Timeout,
                CancellationToken.None
            )
        );
    }

    [Fact]
    public async Task Validates_CSS_syntax_up_front_while_matching_Playwright_on_empty_prefix_non_CSS_chains_shorthand_quotes_and_uppercase_pseudo_classes()
    {
        await SetContentAsync(
            """
            <article data-testid="art">First</article>
            <div id="box" data-testid="box"><span data-testid="box-span">Hi</span></div>
            <section data-testid="sec-a"><button>A</button></section>
            <section data-testid="sec-b"><button>B</button></section>
            <button id='"ok"' data-testid="quoted">Yes</button>
            <button id="ok" data-testid="plain">OK</button>
            """
        );
        foreach (
            var selector in new[] { "#absent >> css=div[", "#absent >> :nth-match(div..x, 1)", "button:has(div[)" }
        )
        {
            var error = await Assert.ThrowsAsync<TestException>(() =>
                _engine.LocateAsync(RawSelector(selector), Timeout, CancellationToken.None)
            );
            Assert.Equal("INVALID_LOCATOR", error.Code);
        }

        await ExpectSameAsPlaywrightAsync("#absent >> xpath=///[", []);
        await ExpectSameAsPlaywrightAsync("#absent >> role=button[bogus=1]", []);
        await ExpectSameAsPlaywrightAsync("#absent >> text=/[/", []);
        await ExpectSameAsPlaywrightAsync("#absent >> :nth-match(span, 0)", []);
        await ExpectSameAsPlaywrightAsync("id=\"ok\"", ["quoted"]);
        await ExpectSameAsPlaywrightAsync("id=ok", ["plain"]);
        await ExpectSameAsPlaywrightAsync("article:VISIBLE", ["art"]);
        await ExpectSameAsPlaywrightAsync("article:HAS-TEXT(\"First\")", ["art"]);
        await ExpectSameAsPlaywrightAsync("#box >> :SCOPE", ["box"]);
        await ExpectSameAsPlaywrightAsync("#box >> :SCOPE > span", ["box-span"]);
        await ExpectSameAsPlaywrightAsync(":is(:nth-match(span, 1), :nth-match(article, 1))", ["art", "box-span"]);

        var filtered = new LocatorExpression
        {
            Kind = "filter",
            Source = RawSelector("section"),
            Has = RawSelector(":NTH-MATCH(button, 1)"),
        };
        Assert.Equal(
            ["sec-a", "sec-b"],
            (await _engine.LocateAsync(filtered, Timeout, CancellationToken.None)).Select(node => node.TestId!)
        );
    }

    [Fact]
    public async Task Reads_XPath_fills_and_types_on_a_page_that_replaced_the_global_Document_as_MooTools_does()
    {
        await SetContentAsync(
            """
            <input data-testid="name"><ul><li data-testid="a">a</li><li data-testid="b">b</li></ul>
            """,
            "() => { Reflect.set(window, 'Document', function Document() {}); }"
        );
        await ExpectSameAsPlaywrightAsync("//li", ["a", "b"]);

        var input = Assert.Single(
            await _engine.LocateAsync(RawSelector("[data-testid=\"name\"]"), Timeout, CancellationToken.None)
        );
        await _engine.PerformAsync(input, new LocatorAction.Fill("Ada"), CancellationToken.None);
        await _engine.TypeTextAsync("!", replace: false, CancellationToken.None);
        Assert.Equal("Ada!", await _page.EvaluateAsync<string>("() => document.querySelector('input').value"));
    }

    [Fact]
    public async Task Partial_Handles_form_controls_named_ownerDocument_across_display_contents_forms_and_fallback_ARIA_role_lists_in_check()
    {
        await SetContentAsync(
            """
            <form id="empty-shadow-form"></form><input form="empty-shadow-form" name="ownerDocument">
            <form style="display:contents" data-testid="contents-form">Text<input name="ownerDocument"><button data-testid="go">Go</button></form>
            <div id="cb" role="toggle checkbox" aria-checked="false" tabindex="0">Subscribe</div>
            <div id="btn" role="button checkbox" aria-checked="false" tabindex="0">NotCheckbox</div>
            """
        );
        await _page.EvaluateAsync(
            """
            () => {
              const el = document.getElementById('cb');
              el.addEventListener('click', () => {
                el.setAttribute('aria-checked', el.getAttribute('aria-checked') === 'true' ? 'false' : 'true');
              });
            }
            """
        );
        await ExpectSameAsPlaywrightAsync("#empty-shadow-form >> form:has(button)", []);
        // Upstream's CDP engine guards a form with a control named ownerDocument and answers ["go"] for
        // role=button[name="Go"]. Playwright's own role selector reads the shadowed form.ownerDocument and answers [], and the
        // port delegates raw selectors to Playwright, so that assertion has no counterpart here.
        await ExpectSameAsPlaywrightAsync("form[data-testid=\"contents-form\"]:visible", ["contents-form"]);
        // Upstream also calls the CDP in-page querySelectorAllDeep/queryXPath directly on a form whose input is named
        // parentElement; Playwright's role selector overflows its stack on that page, and the port has no CDP node-ops engine,
        // so that check has no counterpart here.

        var checkbox = Assert.Single(
            await _engine.LocateAsync(ByRole("checkbox", "Subscribe"), Timeout, CancellationToken.None)
        );
        await _engine.PerformAsync(checkbox, new LocatorAction.Check(), CancellationToken.None);
        Assert.Equal(
            "true",
            await _page.EvaluateAsync<string>("() => document.getElementById('cb').getAttribute('aria-checked')")
        );
        await _engine.PerformAsync(checkbox, new LocatorAction.Uncheck(), CancellationToken.None);
        Assert.Equal(
            "false",
            await _page.EvaluateAsync<string>("() => document.getElementById('cb').getAttribute('aria-checked')")
        );

        var button = Assert.Single(await _engine.LocateAsync(RawSelector("#btn"), Timeout, CancellationToken.None));
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            _engine.PerformAsync(button, new LocatorAction.Check(), CancellationToken.None)
        );
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
    }
}
