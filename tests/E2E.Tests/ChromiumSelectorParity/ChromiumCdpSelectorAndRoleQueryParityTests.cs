// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;
using Microsoft.Playwright;

namespace E2E.Tests.ChromiumSelectorParity;

/// <summary>
/// Upstream's <c>describe('Chromium CDP selector and role-query parity')</c> of
/// <c>packages/web/tests/integration/chromium-selector-parity.test.ts</c>. The port drives Chromium through Playwright, so a raw
/// selector is Playwright's own; each case runs the engine and Playwright side by side and compares the <c>data-testid</c> of every
/// match. The direct <c>querySelectorAllDeep</c> check of upstream's last <c>it</c> has no counterpart here, since the port has no
/// CDP node-ops engine, so that test is <c>Partial_</c> and checks the same page through the engine.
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
        _page = WebEngineAdapter.SurfaceOf(_engine)!.Page();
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

    private async Task<string[]> LocatedIdsAsync(LocatorExpression expression) =>
        [.. (await LocateNodesAsync(expression)).Select(node => node.TestId!)];

    private Task<IReadOnlyList<SemanticNode>> LocateNodesAsync(LocatorExpression expression) =>
        _engine.LocateAsync(expression, Timeout, CancellationToken.None);

    [Fact]
    public async Task Names_an_element_by_its_aria_label_or_content_when_its_aria_labelledby_targets_hold_only_whitespace()
    {
        await SetContentAsync(
            """
            <span id="blank"> </span><span id="empty"></span>
            <button aria-labelledby="blank" aria-label="Close" data-testid="close">x</button>
            <button aria-labelledby="empty blank" data-testid="save">Save</button>
            """
        );
        Assert.Equal(
            [("close", "Close"), ("save", "Save")],
            (await LocateNodesAsync(ByRole("button"))).Select(node => (node.TestId!, node.Name!))
        );
        // Playwright for .NET's role engine still names this button with the blank text, so only the port's answer is checked.
        Assert.Equal(["close"], await RawIdsAsync("role=button[name=\"Close\"s]"));
        Assert.Equal(["close"], await LocatedIdsAsync(ByRole("button", "Close")));
    }

    private async Task<string> PlaywrightTestIdAsync(ILocator locator) =>
        (await locator.GetAttributeAsync("data-testid"))!;

    private async Task<string> TreeAsync() =>
        JsonSerializer.Serialize(
            (await _engine.ObserveAsync(CancellationToken.None)).Roots,
            new JsonSerializerOptions(JsonDefaults.Options) { WriteIndented = false }
        );

    [Fact]
    public async Task Filters_icons_by_their_own_disabled_state_before_reading_the_surrounding_control()
    {
        await SetContentAsync(
            """
            <label for="q"><span role="img" aria-label="Info" data-testid="label">i</span></label><input id="q" disabled>
            <button disabled><span role="img" aria-label="Save" data-testid="button">icon</span></button>
            """
        );
        foreach (var disabled in new[] { false, true })
        {
            var matches = await LocateNodesAsync(
                LocatorExpression.ForRole("image", null, new RoleOptions { Disabled = disabled })
            );
            var ids = await _page
                .GetByRole(AriaRole.Img, new PageGetByRoleOptions { Disabled = disabled })
                .EvaluateAllAsync<string[]>("icons => icons.map(icon => icon.getAttribute('data-testid'))");
            Assert.Equal(disabled ? [] : ["label", "button"], ids);
            Assert.Equal(ids, matches.Select(node => node.TestId!));
            Assert.All(matches, node => Assert.True(node.States?.Disabled));
        }
    }

    [Fact]
    public async Task Filters_implicit_text_roles_by_their_own_disabled_state()
    {
        await SetContentAsync("<button disabled><strong>Save</strong></button>");
        foreach (var disabled in new[] { false, true })
        {
            var matches = await LocateNodesAsync(
                LocatorExpression.ForRole("strong", null, new RoleOptions { Disabled = disabled })
            );
            var count = await _page
                .GetByRole(AriaRole.Strong, new PageGetByRoleOptions { Disabled = disabled })
                .CountAsync();
            Assert.Equal(disabled ? 0 : 1, count);
            Assert.Equal(count, matches.Count);
        }
    }

    [Fact]
    public async Task Matches_the_checked_state_of_a_menu_item_inside_a_checked_control_label()
    {
        await SetContentAsync(
            """
            <label for="gift"><span role="menuitemcheckbox" aria-checked="false">Wrap</span></label>
            <input type="checkbox" id="gift" checked>
            """
        );
        var matches = await LocateNodesAsync(
            LocatorExpression.ForRole("menuitemcheckbox", null, new RoleOptions { Checked = false })
        );
        Assert.Equal(
            1,
            await _page.GetByRole(AriaRole.Menuitemcheckbox, new PageGetByRoleOptions { Checked = false }).CountAsync()
        );
        Assert.Single(matches);
    }

    [Fact]
    public async Task Partial_Aligns_raw_role_disabled_states_for_native_controls_options_optgroups_and_shadow_isolated_fieldsets()
    {
        await SetContentAsync(
            """
            <button disabled data-testid="native">Native</button>
            <div role="button" disabled data-testid="custom">Custom</div>
            <div aria-disabled="true"><button data-testid="desc">Desc</button></div>
            <ul><li aria-disabled="true" data-testid="li">Item</li></ul>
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
        await ExpectSameAsPlaywrightAsync("role=listitem[disabled=false]", ["li"]);
        await ExpectSameAsPlaywrightAsync("role=option[name=\"Berlin\"][disabled=false]", ["opt-enabled"]);
        await ExpectSameAsPlaywrightAsync("role=option[name=\"Paris\"][disabled=true]", ["opt-disabled"]);
        await ExpectSameAsPlaywrightAsync("role=option[name=\"Rome\"][disabled=true]", ["opt-fs-disabled"]);
        await ExpectSameAsPlaywrightAsync("role=option[name=\"Tokyo\"][disabled=false]", ["opt-shadow-enabled"]);
        await ExpectSameAsPlaywrightAsync("role=option[name=\"Tokyo\"][disabled=true]", []);
    }

    [Fact]
    public async Task Names_a_table_with_an_empty_caption_by_that_caption_not_its_title()
    {
        await SetContentAsync(
            """
            <table title="Unified patch" data-testid="patch"><caption></caption><tr><th scope="row">7</th><td>await backoff(attempt)</td></tr></table>
            <table title="Split patch" data-testid="nocap"><tr><th scope="row">8</th><td>return retry()</td></tr></table>
            <table title="Folded patch" data-testid="folded"><caption hidden></caption><tr><th scope="row">9</th><td>throw error</td></tr></table>
            """
        );
        Assert.Empty(await LocateNodesAsync(ByRole("table", "Unified patch")));
        Assert.Equal(
            [("nocap", "Split patch")],
            (await LocateNodesAsync(ByRole("table", "Split patch"))).Select(node => (node.TestId!, node.Name!))
        );
        Assert.Equal(
            [("folded", "Folded patch")],
            (await LocateNodesAsync(ByRole("table", "Folded patch"))).Select(node => (node.TestId!, node.Name!))
        );
        Assert.Equal(
            [""],
            (await LocateNodesAsync(RawSelector("[data-testid=\"patch\"]"))).Select(node => node.Name ?? "")
        );
        await ExpectSameAsPlaywrightAsync("role=table[name=\"Unified patch\"s]", []);
    }

    [Fact]
    public async Task Aligns_raw_role_names_that_hold_a_nested_element_listing_itself_in_aria_labelledby()
    {
        await SetContentAsync(
            """
            <span id="file">Report</span>
            <ul role="menu"><li role="menuitem" data-testid="dl"><a id="action" href="/report" aria-labelledby="action file">Download</a></li><li role="menuitem" data-testid="img"><img id="icon" alt="Download" aria-labelledby="icon file"></li></ul>
            """
        );
        Assert.Equal(
            [("dl", "Download Report"), ("img", "Download Report")],
            (await LocateNodesAsync(ByRole("menuitem"))).Select(node => (node.TestId!, node.Name!))
        );
        await ExpectSameAsPlaywrightAsync("role=menuitem[name=\"Download Report\"s]", ["dl", "img"]);
        await ExpectSameAsPlaywrightAsync("role=menuitem[name=\"Report\"s]", []);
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
    public async Task Aligns_raw_role_accname_descendant_exclusions_table_figure_captions_aria_owns_block_separators_placeholder_types_and_prohibited_roles()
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
            <div role="textbox" contenteditable placeholder="Hello" data-testid="ph-editor"></div>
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
        await ExpectSameAsPlaywrightAsync("role=option[name=\"Compact layout\"]", ["opt-label"]);
        await ExpectSameAsPlaywrightAsync("role=button[name=\"Pick Large\"]", ["opt-label-btn"]);
        await ExpectSameAsPlaywrightAsync("role=button[name=\"Inbox Unread\"]", ["status-btn"]);
        await ExpectSameAsPlaywrightAsync("role=button[name=\"Alpha Beta\"]", ["empty-block"]);
        await ExpectSameAsPlaywrightAsync("role=button[name=\"AlphaBeta\"]", []);
        await ExpectSameAsPlaywrightAsync("role=textbox[name=\"Hello\"]", ["ph-text"]);
        Assert.Equal(
            ["ph-text"],
            await _page
                .GetByRole(AriaRole.Textbox, new PageGetByRoleOptions { Name = "Hello", Exact = true })
                .EvaluateAllAsync<string[]>("els => els.map(el => el.getAttribute('data-testid'))")
        );
        Assert.Equal(["ph-text"], await LocatedIdsAsync(ByRole("textbox", "Hello")));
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
        await ExpectSameAsPlaywrightAsync("#shadow-text:text-is(\"Hello\")", []);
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
    public async Task Keeps_a_regex_getByText_match_whose_direct_children_do_not_match_even_when_a_deeper_descendant_does_as_Playwright_does()
    {
        await SetContentAsync(
            """<div data-testid="banner">Error: <span>the request failed with <code data-testid="code">Error 500</code></span></div><x-settings data-testid="host">Notifications overview</x-settings>""",
            """
            () => {
              document.querySelector('x-settings').attachShadow({ mode: 'open' }).innerHTML =
                '<slot></slot><button>Manage <strong data-testid="strong">Notifications</strong></button>';
            }
            """
        );
        foreach (
            var (regex, expected) in new (Regex, string[])[]
            {
                (new Regex("^Error"), ["banner", "code"]),
                (new Regex("^Notifications\\b"), ["host", "strong"]),
            }
        )
        {
            Assert.Equal(
                expected,
                await _page
                    .GetByText(regex)
                    .EvaluateAllAsync<string[]>("els => els.map(el => el.getAttribute('data-testid'))")
            );
            var located = await LocateNodesAsync(
                LocatorExpression.For("text", TextMatch.FromRegex(regex), new TextMatchOptions(), "text")
            );
            Assert.Equal(expected, located.Select(node => node.TestId!));
        }
    }

    [Fact]
    public async Task Keeps_a_selector_list_inside_a_has_filter_in_document_order_across_an_open_shadow_root_as_outside_the_filter()
    {
        await SetContentAsync(
            "<article data-testid=\"ticket\"><issue-tools></issue-tools><button>Reply</button></article>",
            """
            () => {
              document.querySelector('issue-tools').attachShadow({ mode: 'open' }).innerHTML = '<a href="#">Details</a>';
            }
            """
        );
        var ticket = new LocatorExpression { Kind = "testid", Value = "ticket" };
        Assert.Equal(
            1,
            await _page
                .GetByTestId("ticket")
                .Filter(
                    new LocatorFilterOptions
                    {
                        Has = _page.Locator("a,button").Last.Filter(new() { HasText = "Reply" }),
                    }
                )
                .CountAsync()
        );
        var lastReply = new LocatorExpression
        {
            Kind = "filter",
            Source = new LocatorExpression
            {
                Kind = "index",
                Index = LocatorExpression.LastIndex,
                Source = RawSelector("a,button"),
            },
            HasText = Exact("Reply"),
        };
        Assert.Single(
            await LocateNodesAsync(
                new LocatorExpression
                {
                    Kind = "filter",
                    Source = ticket,
                    Has = lastReply,
                }
            )
        );
    }

    [Fact]
    public async Task Evaluates_nth_match_and_layout_anchors_in_a_scope_selector_after_chain_from_the_scopes_parent_not_once_per_scope()
    {
        await SetContentAsync(
            """
            <table>
              <tr><td data-testid="rent">Rent</td><td data-testid="rent-amount">$20</td></tr>
              <tr><td data-testid="fee">Fee</td><td data-testid="fee-amount">$2</td></tr>
            </table>
            """
        );
        await ExpectSameAsPlaywrightAsync("tr >> :scope > :nth-match(td, 2)", ["rent-amount"]);
        await ExpectSameAsPlaywrightAsync("tr >> :is(:scope > :nth-match(td, 2))", ["rent-amount"]);
        await ExpectSameAsPlaywrightAsync("tr >> :scope > td:below(td:text-is(\"$20\"))", ["fee-amount", "fee"]);
        await ExpectSameAsPlaywrightAsync("tr >> :scope > :nth-match(:scope > td, 2)", ["rent-amount", "fee-amount"]);
        await ExpectSameAsPlaywrightAsync("tr >> > td:right-of(> td:text-is(\"Rent\"))", ["rent-amount"]);
        await ExpectSameAsPlaywrightAsync(
            "tr >> > td:right-of(:nth-match(> td:text-is(\"Rent\"), 1))",
            ["rent-amount"]
        );
        await ExpectSameAsPlaywrightAsync("tr >> > :nth-match(td:right-of(> td:text-is(\"Fee\")), 1)", ["fee-amount"]);
        await ExpectSameAsPlaywrightAsync("tr >> :nth-match(td, 1)", ["rent", "fee"]);
    }

    [Fact]
    public async Task Matches_a_sibling_before_the_scope_after_a_chain_but_not_its_parent_as_Playwright_does()
    {
        await SetContentAsync(
            """
            <section>
              <h2>Pending</h2>
              <article><button data-testid="a100">Review A-100</button></article>
              <article><button data-testid="a101">Review A-101</button></article>
            </section>
            """
        );
        await ExpectSameAsPlaywrightAsync("article >> h2 + :scope > button", ["a100"]);
        await ExpectSameAsPlaywrightAsync("article >> h2 ~ :scope > button", ["a100", "a101"]);
        await ExpectSameAsPlaywrightAsync("article >> section > h2 ~ :scope > button", []);
        await ExpectSameAsPlaywrightAsync("article >> body h2 ~ :scope > button", []);
        await ExpectSameAsPlaywrightAsync("article >> :is(h2 + :scope) > button", []);
    }

    [Fact]
    public async Task Orders_a_single_selector_is_like_its_inner_selector_across_an_open_shadow_root_and_a_selector_list_in_document_order()
    {
        await SetContentAsync(
            "<seat-map></seat-map><button class=\"seat\" data-testid=\"9a\">9A</button>",
            """
            () => {
              document.querySelector('seat-map').attachShadow({ mode: 'open' }).innerHTML =
                '<button class="seat" data-testid="3a">3A</button>';
            }
            """
        );
        await ExpectSameAsPlaywrightAsync(":is(.seat)", ["9a", "3a"]);
        await ExpectSameAsPlaywrightAsync(":where(.seat):visible", ["9a", "3a"]);
        await ExpectSameAsPlaywrightAsync(":is(.seat, .berth)", ["3a", "9a"]);
        await ExpectSameAsPlaywrightAsync(":is(:is(.seat, .berth))", ["3a", "9a"]);
    }

    [Fact]
    public async Task Keeps_a_light_inside_is_or_where_to_the_light_DOM_while_the_other_branches_still_reach_an_open_shadow_root_as_Playwright_does()
    {
        await SetContentAsync(
            "<footer><help-widget></help-widget><a href=\"#\" data-testid=\"terms\">Terms</a><button data-testid=\"save\">Save</button></footer>",
            """
            () => {
              document.querySelector('help-widget').attachShadow({ mode: 'open' }).innerHTML =
                '<a href="#" data-testid="help">Help</a><button data-testid="chat">Chat</button>';
            }
            """
        );
        await ExpectSameAsPlaywrightAsync("footer :is(a, :light(button))", ["help", "terms", "save"]);
        await ExpectSameAsPlaywrightAsync("footer :where(:light(button))", ["save"]);
        await ExpectSameAsPlaywrightAsync("footer button:is(:light(button))", ["save", "chat"]);
    }

    [Fact]
    public async Task Orders_layout_matches_by_the_last_layout_pseudo_class_including_one_inside_is_as_Playwright_does()
    {
        await SetContentAsync(
            """
            <style>button, div { display: block; width: 100px; height: 40px }</style>
            <div id="front">Front</div><button data-testid="1a">1A</button><button data-testid="2a">2A</button><div id="exit">Exit</div>
            """
        );
        await ExpectSameAsPlaywrightAsync("button:below(#front):above(#exit)", ["2a", "1a"]);
        await ExpectSameAsPlaywrightAsync("button:above(#exit):below(#front)", ["1a", "2a"]);
        await ExpectSameAsPlaywrightAsync(":is(button:above(#exit))", ["2a", "1a"]);
        await ExpectSameAsPlaywrightAsync("button:is(:above(#exit))", ["2a", "1a"]);
        await ExpectSameAsPlaywrightAsync(":is(button:above(#exit), span)", ["1a", "2a"]);
        await ExpectSameAsPlaywrightAsync(":is(:is(button:above(#exit), span))", ["1a", "2a"]);
    }

    [Fact]
    public async Task Leaves_out_raw_role_cells_of_a_presentational_row_or_row_group_but_not_of_a_table_nested_in_one()
    {
        await SetContentAsync(
            """
            <table>
              <tr><th scope="col">Item</th><th scope="col">Available</th></tr>
              <tr><td data-testid="coffee">Coffee</td><td data-testid="stock">14</td></tr>
              <tr role="presentation"><td colspan="2">Last synced 09:30</td></tr>
              <tbody role="none"><tr><td>Archived</td></tr></tbody>
              <tr role="presentation"><td><table><tr><td data-testid="nested">Tea</td></tr></table></td></tr>
            </table>
            """
        );
        await ExpectSameAsPlaywrightAsync("role=cell", ["coffee", "stock", "nested"]);
    }

    [Fact]
    public async Task Aligns_raw_role_row_names_that_hold_a_custom_listbox_a_hidden_placeholder_a_file_input_a_labelled_button_and_a_hidden_labelledby_target()
    {
        await SetContentAsync(
            """
            <table>
              <tr data-testid="cy"><td>Cy</td><td><div role="listbox" aria-label="Plan"><div role="option" aria-selected="true">Pro</div><div role="option">Free</div></div></td></tr>
              <tr data-testid="ben"><td>Ben</td><td><select><option hidden selected>Select plan</option><option>Pro</option></select></td></tr>
              <tr data-testid="ada"><td>Ada</td><td><input type="file" accept=".csv"></td></tr>
              <tr data-testid="dan"><td>Dan</td><td><button id="mail">Send</button></td></tr>
              <tr data-testid="eva"><td>Eva</td><td><span hidden id="hint">Manage</span><button aria-labelledby="hint">Edit</button></td></tr>
            </table>
            <label for="mail">Notify</label>
            """
        );
        await ExpectSameAsPlaywrightAsync("role=row[name=\"Cy Pro\"s]", ["cy"]);
        await ExpectSameAsPlaywrightAsync("role=row[name=\"Ben\"s]", ["ben"]);
        await ExpectSameAsPlaywrightAsync("role=row[name=\"Ada Choose File\"s]", ["ada"]);
        await ExpectSameAsPlaywrightAsync("role=row[name=\"Dan Notify\"s]", ["dan"]);
        await ExpectSameAsPlaywrightAsync("role=row[name=\"Eva Edit\"s]", ["eva"]);
    }

    [Fact]
    public async Task Aligns_raw_role_descriptions_for_an_empty_error_region_a_repeated_id_a_progressbar_and_a_closed_details()
    {
        await SetContentAsync(
            """
            <p><input aria-label="Code" title="Three capitals" aria-describedby="code-error" data-testid="code"><span id="code-error" role="alert"></span></p>
            <p><input aria-label="Email" aria-describedby="email-error email-error" data-testid="email"><span id="email-error" role="alert">Email required</span></p>
            <p><input aria-label="Password" aria-describedby="strength" data-testid="password"><span id="strength">Strength <span role="progressbar" aria-valuenow="20">Weak</span></span></p>
            <div><input aria-label="Coupon" aria-describedby="rules" data-testid="coupon"><div id="rules"><details><summary>Format</summary>Code <p>Three capitals</p></details></div></div>
            <div><input aria-label="Voucher" aria-describedby="voucher-rules" data-testid="voucher"><div id="voucher-rules" hidden><details><summary>Format</summary>Code <p>Three capitals</p></details></div></div>
            """
        );
        await ExpectSameAsPlaywrightAsync("role=textbox[name=\"Code\"s][description=\"\"s]", ["code"]);
        await ExpectSameAsPlaywrightAsync("role=textbox[name=\"Email\"s][description=\"Email required\"s]", ["email"]);
        await ExpectSameAsPlaywrightAsync(
            "role=textbox[name=\"Password\"s][description=\"Strength Weak\"s]",
            ["password"]
        );
        await ExpectSameAsPlaywrightAsync("role=textbox[name=\"Coupon\"s][description=\"Format\"s]", ["coupon"]);
        await ExpectSameAsPlaywrightAsync(
            "role=textbox[name=\"Voucher\"s][description=\"Format Code Three capitals\"s]",
            ["voucher"]
        );
    }

    [Fact]
    public async Task Validates_CSS_syntax_up_front_while_matching_Playwright_on_empty_prefix_non_CSS_chains_shorthand_quotes_and_uppercase_pseudo_classes()
    {
        await SetContentAsync(
            """
            <article data-testid="art">First</article>
            <time data-testid="date">2026-12-03</time>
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
        await ExpectSameAsPlaywrightAsync("time:text-is(\"\\32 026-12-03\")", ["date"]);
        await ExpectSameAsPlaywrightAsync("time:has-text(\"\\32 026\")", ["date"]);
        await ExpectSameAsPlaywrightAsync("article:has-text(\"Fi\\\nrst\")", ["art"]);
        await ExpectSameAsPlaywrightAsync("time:text-is(\"2026-\\\r\n12-03\")", ["date"]);
        await ExpectSameAsPlaywrightAsync("text=\"\\32 026-12-03\"", []);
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

    [Fact]
    public async Task Reads_a_labelled_controls_own_content_not_its_label_when_its_aria_labelledby_lists_itself_as_Playwright_does()
    {
        await SetContentAsync(
            """
            <label id="org" for="picker">Organization</label><button role="combobox" id="picker" aria-labelledby="org picker" data-testid="picker">Acme</button>
            <label id="alerts" for="toggle">Notifications</label><button role="switch" id="toggle" aria-labelledby="alerts toggle" aria-checked="false" data-testid="toggle">Off</button>
            <label for="email">Email</label><span id="kind">Work</span><input id="email" aria-labelledby="kind email" placeholder="you@example.test" data-testid="email">
            """
        );
        async Task<(string?, string?)[]> NamesAsync(string role) =>
            [.. (await LocateNodesAsync(ByRole(role))).Select(node => (node.TestId, node.Name))];
        Assert.Equal(
            "picker",
            await PlaywrightTestIdAsync(
                _page.GetByRole(AriaRole.Combobox, new() { Name = "Organization Acme", Exact = true })
            )
        );
        Assert.Equal([("picker", "Organization Acme")], await NamesAsync("combobox"));
        Assert.Equal([("toggle", "Notifications Off")], await NamesAsync("switch"));
        await ExpectSameAsPlaywrightAsync("role=switch[name=\"Notifications Off\"]", ["toggle"]);
        await ExpectSameAsPlaywrightAsync("role=textbox[name=\"Work\"]", ["email"]);
    }

    [Fact]
    public async Task Names_a_table_without_a_caption_by_its_summary_attribute_as_Playwright_does()
    {
        await SetContentAsync(
            """
            <table summary="Projects" data-testid="projects"><tr><td>Archived</td></tr></table>
            <table summary="Ignored" data-testid="captioned"><caption>Invoices</caption><tr><td>Paid</td></tr></table>
            """
        );
        Assert.Equal(
            "projects",
            await PlaywrightTestIdAsync(_page.GetByRole(AriaRole.Table, new() { Name = "Projects", Exact = true }))
        );
        Assert.Equal(
            [("projects", "Projects")],
            (await LocateNodesAsync(ByRole("table", "Projects"))).Select(node => (node.TestId!, node.Name!))
        );
        await ExpectSameAsPlaywrightAsync("role=table[name=\"Projects\"s]", ["projects"]);
        await ExpectSameAsPlaywrightAsync("role=table[name=\"Invoices\"s]", ["captioned"]);
    }

    [Fact]
    public async Task Reads_the_expanded_state_of_a_details_role_button_from_its_open_attribute_as_Playwright_does()
    {
        await SetContentAsync(
            """
            <details role="button" open data-testid="open"><summary>Hint</summary>Mix blue and yellow.</details>
            <details role="button" data-testid="closed"><summary>Tip</summary>Add white.</details>
            """
        );
        Task<string[]> ExpandedIdsAsync(bool expanded) =>
            LocatedIdsAsync(LocatorExpression.ForRole("button", null, new RoleOptions { Expanded = expanded }));
        Assert.Equal("open", await PlaywrightTestIdAsync(_page.GetByRole(AriaRole.Button, new() { Expanded = true })));
        Assert.Equal(["open"], await ExpandedIdsAsync(true));
        Assert.Equal(["closed"], await ExpandedIdsAsync(false));
    }

    [Fact]
    public async Task Aligns_raw_role_checked_and_selected_states_when_the_page_defines_its_own_getters_on_the_control()
    {
        await SetContentAsync(
            """<input type="checkbox" aria-label="Box" data-testid="box"><select size="2" aria-label="Plan"><option data-testid="basic">Basic</option><option selected data-testid="pro">Pro</option></select>""",
            """
            () => {
              Object.defineProperty(document.querySelector('[data-testid=box]'), 'checked', { configurable: true, get: () => true });
              Object.defineProperty(document.querySelector('[data-testid=basic]'), 'selected', { configurable: true, get: () => true });
            }
            """
        );
        Assert.Equal(0, await _page.Locator("role=checkbox[checked=true]").CountAsync());
        Assert.Empty(await RawIdsAsync("role=checkbox[checked=true]"));
        Assert.Equal(1, await _page.Locator("role=option[selected=true]").CountAsync());
        Assert.Equal(["pro"], await RawIdsAsync("role=option[selected=true]"));
    }

    [Fact]
    public async Task Leaves_the_text_of_a_visibility_collapse_descendant_out_of_a_role_name_as_Playwright_does()
    {
        await SetContentAsync(
            """
            <style>.hint::after { content: "Ctrl+O"; visibility: collapse; }</style>
            <div role="menu">
              <div role="menuitem" data-testid="save">Save <kbd style="visibility: collapse">Ctrl+S</kbd></div>
              <div role="menuitem" data-testid="open" class="hint">Open</div>
              <div role="menuitem" data-testid="print">Print <kbd style="display: contents; visibility: collapse">Ctrl+P</kbd></div>
            </div>
            <select id="shipping"><option data-testid="ship" style="visibility: collapse">Ship</option></select>
            <button aria-labelledby="shipping" data-testid="buy">Buy</button>
            """
        );
        async Task<string> MenuItemAsync(string name) =>
            await PlaywrightTestIdAsync(_page.GetByRole(AriaRole.Menuitem, new() { Name = name, Exact = true }));
        Assert.Equal("save", await MenuItemAsync("Save"));
        Assert.Equal("open", await MenuItemAsync("OpenCtrl+O"));
        Assert.Equal("print", await MenuItemAsync("Print Ctrl+P"));
        Assert.Equal(
            "ship",
            await PlaywrightTestIdAsync(_page.GetByRole(AriaRole.Option, new() { Name = "Ship", Exact = true }))
        );
        Assert.Equal(
            [("save", "Save"), ("open", "OpenCtrl+O"), ("print", "Print Ctrl+P")],
            (await LocateNodesAsync(ByRole("menuitem"))).Select(node => (node.TestId!, node.Name!))
        );
        Assert.Equal(["ship"], await LocatedIdsAsync(ByRole("option", "Ship")));
        await ExpectSameAsPlaywrightAsync("role=menuitem[name=\"Save\"s]", ["save"]);
        await ExpectSameAsPlaywrightAsync("role=menuitem[name=\"Print Ctrl+P\"s]", ["print"]);
        await ExpectSameAsPlaywrightAsync("role=button[name=\"Ship\"s]", ["buy"]);
    }

    [Fact]
    public async Task Names_a_row_by_the_label_of_an_image_button_inside_it_not_its_alt_as_Playwright_does()
    {
        await SetContentAsync(
            """
            <table><tr data-testid="invoice"><td>Invoice</td><td><input type="image" alt="PDF" id="pdf"></td></tr></table>
            <label for="pdf">Download</label>
            """
        );
        Assert.Equal(
            "invoice",
            await PlaywrightTestIdAsync(
                _page.GetByRole(AriaRole.Row, new() { Name = "Invoice Download", Exact = true })
            )
        );
        Assert.Equal(["invoice"], await LocatedIdsAsync(ByRole("row", "Invoice Download")));
        await ExpectSameAsPlaywrightAsync("role=row[name=\"Invoice Download\"s]", ["invoice"]);
    }

    [Fact]
    public async Task Reads_a_located_element_hidden_from_the_accessibility_tree_with_the_empty_name_Playwright_reads()
    {
        await SetContentAsync(
            """
            <header aria-hidden="true"><button data-testid="menu" aria-label="Open menu">=</button></header>
            <div hidden><button data-testid="later" aria-label="Archive">A</button></div>
            """
        );
        async Task<string[]> NameOfAsync(string testId) =>
            [
                .. (await LocateNodesAsync(new LocatorExpression { Kind = "testid", Value = testId })).Select(node =>
                    node.Name ?? ""
                ),
            ];
        Assert.Equal([""], await NameOfAsync("menu"));
        Assert.Equal([""], await NameOfAsync("later"));
    }

    [Fact]
    public async Task Reads_a_located_status_alert_or_list_item_by_its_accessible_name_which_its_text_does_not_give_though_the_tree_shows_the_text()
    {
        await SetContentAsync(
            """
            <output data-testid="saved">Changes saved.</output>
            <div role="status" aria-label="Sync" data-testid="sync">Done</div>
            <div role="alert" data-testid="alert">Disk almost full</div>
            <ul><li data-testid="item">Apples</li></ul>
            """
        );
        async Task<(string, string)[]> LocatedAsync(string role) =>
            [.. (await LocateNodesAsync(ByRole(role))).Select(node => (node.TestId!, node.Name ?? ""))];
        Assert.Equal([("saved", ""), ("sync", "Sync")], await LocatedAsync("status"));
        Assert.Equal([("alert", "")], await LocatedAsync("alert"));
        Assert.Equal([("item", "")], await LocatedAsync("listitem"));
        Assert.Equal(1, await _page.GetByRole(AriaRole.Status, new() { Name = "", Exact = true }).CountAsync());
        var tree = await TreeAsync();
        Assert.Contains("\"name\":\"Changes saved.\"", tree, StringComparison.Ordinal);
        Assert.Contains("\"name\":\"Apples\"", tree, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Names_a_located_control_by_its_hidden_label_legend_figcaption_or_caption_as_Playwright_does()
    {
        await SetContentAsync(
            """
            <label for="email" hidden>Email</label><input id="email" data-testid="email">
            <fieldset data-testid="billing"><legend style="display:none">Billing <span>address</span></legend><input aria-label="Street"></fieldset>
            <fieldset title="Fallback" data-testid="shipping"><legend aria-hidden="true">Shipping</legend><input aria-label="City"></fieldset>
            <figure data-testid="chart"><figcaption style="visibility:hidden">Revenue</figcaption><img alt="Bars" src="data:,"></figure>
            <table data-testid="prices"><caption hidden>Prices</caption><tr><td>1</td></tr></table>
            """
        );
        var expected = new (string Id, string Name)[]
        {
            ("email", "Email"),
            ("billing", "Billing address"),
            ("shipping", "Shipping"),
            ("chart", "Revenue"),
            ("prices", "Prices"),
        };
        var located = (await LocateNodesAsync(RawSelector("[data-testid]")))
            .Select(node => (node.TestId!, node.Name ?? ""))
            .ToArray();
        var playwright = await Task.WhenAll(
            expected.Select(async entry =>
                (entry.Id, (await _page.GetByTestId(entry.Id).AriaSnapshotAsync()).Split('"')[1])
            )
        );
        Assert.Equal(expected, playwright);
        Assert.Equal(expected, located);
    }

    [Fact]
    public async Task Leaves_an_aria_owns_target_inside_a_hidden_container_out_of_the_owner_name_as_Playwright_getByRole_does()
    {
        await SetContentAsync(
            """<div role="tablist"><button role="tab" aria-owns="count" data-testid="tab">Events</button></div><div hidden><span id="count">10</span></div>"""
        );
        foreach (var (name, ids) in new (string, string[])[] { ("Events", ["tab"]), ("Events10", []) })
        {
            Assert.Equal(
                ids.Length,
                await _page.GetByRole(AriaRole.Tab, new() { Name = name, Exact = true }).CountAsync()
            );
            var located = await LocateNodesAsync(ByRole("tab", name));
            Assert.Equal(ids, located.Select(node => node.TestId!));
            // Playwright matches the role query in this port; the located node's name is the reader's.
            Assert.All(located, node => Assert.Equal("Events", node.Name));
        }
    }

    [Fact]
    public async Task Reads_a_checkbox_its_label_draws_over_no_box_as_hidden_as_Playwright_does_though_a_role_query_and_the_tree_still_list_it()
    {
        await SetContentAsync(
            """
            <label><input type="checkbox" data-testid="zero" style="appearance:none;width:0;height:0;border:0;margin:0;padding:0"> I agree to the terms</label>
            <label><input type="checkbox" data-testid="clipped" style="position:absolute;width:1px;height:1px;margin:-1px;overflow:hidden;clip:rect(0 0 0 0)"> Send me updates</label>
            """
        );
        Assert.False(
            await _page
                .GetByRole(AriaRole.Checkbox, new() { Name = "I agree to the terms", Exact = true })
                .IsVisibleAsync()
        );
        Assert.True(await _page.GetByTestId("clipped").IsVisibleAsync());
        async Task<(string, bool)[]> LocatedAsync(string name) =>
            [
                .. (await LocateNodesAsync(ByRole("checkbox", name))).Select(node =>
                    (node.TestId!, node.States?.Hidden == true)
                ),
            ];
        Assert.Equal([("zero", true)], await LocatedAsync("I agree to the terms"));
        Assert.Equal([("clipped", false)], await LocatedAsync("Send me updates"));
        var tree = await TreeAsync();
        Assert.Contains("\"role\":\"checkbox\",\"name\":\"I agree to the terms\"", tree, StringComparison.Ordinal);
        Assert.DoesNotContain("\"hidden\":true", tree, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Names_a_row_by_the_separate_lines_of_a_contenteditable_cell_inside_it_as_Playwright_does()
    {
        await SetContentAsync(
            """
            <table role="treegrid"><tr data-testid="owner"><td>Owner</td><td contenteditable="true">Bob<br>Jones</td></tr></table>
            """
        );
        Assert.Equal(
            "owner",
            await PlaywrightTestIdAsync(_page.GetByRole(AriaRole.Row, new() { Name = "Owner Bob Jones", Exact = true }))
        );
        Assert.Equal(["owner"], await LocatedIdsAsync(ByRole("row", "Owner Bob Jones")));
        await ExpectSameAsPlaywrightAsync("""role=row[name="Owner Bob Jones"s]""", ["owner"]);
        await SetContentAsync(
            """
            <table role="treegrid">
              <tr data-testid="assignee"><td>Owner</td><td contenteditable="true" aria-label="Assignee">Bob<br>Jones</td></tr>
              <tr data-testid="unassigned"><td>Owner</td><td contenteditable="true" title="Unassigned"></td></tr>
            </table>
            """
        );
        Assert.Equal(
            [("assignee", "Owner Assignee"), ("unassigned", "Owner Unassigned")],
            (await LocateNodesAsync(ByRole("row"))).Select(node => (node.TestId!, node.Name!))
        );
        await ExpectSameAsPlaywrightAsync("""role=row[name="Owner Assignee"s]""", ["assignee"]);
        await ExpectSameAsPlaywrightAsync("""role=row[name="Owner Unassigned"s]""", ["unassigned"]);
    }

    [Fact]
    public async Task Leaves_a_selected_option_inside_a_hidden_group_of_an_embedded_listbox_out_of_a_row_name_as_Playwright_does()
    {
        await SetContentAsync(
            """
            <table role="treegrid"><tr data-testid="priority"><td>Priority</td><td><div role="listbox" aria-multiselectable="true">
              <div role="option" aria-selected="true">New</div>
              <div role="group" hidden><div role="option" aria-selected="true">Legacy</div></div>
            </div></td></tr></table>
            """
        );
        foreach (
            var (name, ids) in new (string, string[])[] { ("Priority New", ["priority"]), ("Priority New Legacy", []) }
        )
        {
            Assert.Equal(
                ids.Length,
                await _page.GetByRole(AriaRole.Row, new() { Name = name, Exact = true }).CountAsync()
            );
            Assert.Equal(ids, await LocatedIdsAsync(ByRole("row", name)));
        }
    }

    [Fact]
    public async Task Reads_a_located_file_input_as_Choose_File_and_a_labelled_button_input_by_its_value_or_default_never_its_label_as_Playwright_does()
    {
        await SetContentAsync(
            """
            <input type="file" data-testid="file">
            <input type="file" title="Upload essay" data-testid="essay">
            <label for="start">Ready?</label> <input type="submit" id="start" value="Start quiz" data-testid="start">
            <label for="go">Go now</label> <input type="button" id="go" data-testid="go">
            <label for="send">Send it</label> <input type="submit" id="send" data-testid="send">
            <label for="clear">Clear all</label> <input type="reset" id="clear" data-testid="clear">
            """
        );
        async Task<string[]> NameOfAsync(string testId) =>
            [
                .. (await LocateNodesAsync(new LocatorExpression { Kind = "testid", Value = testId })).Select(node =>
                    node.Name ?? ""
                ),
            ];
        Assert.Equal(
            2,
            await _page.GetByRole(AriaRole.Button, new() { Name = "Choose File", Exact = true }).CountAsync()
        );
        Assert.Equal(
            "start",
            await PlaywrightTestIdAsync(_page.GetByRole(AriaRole.Button, new() { Name = "Start quiz", Exact = true }))
        );
        Assert.Equal(["Choose File"], await NameOfAsync("file"));
        Assert.Equal(["Choose File"], await NameOfAsync("essay"));
        Assert.Equal(["Start quiz"], await NameOfAsync("start"));
        foreach (var label in new[] { "Go now", "Send it", "Clear all" })
        {
            Assert.Equal(0, await _page.GetByRole(AriaRole.Button, new() { Name = label, Exact = true }).CountAsync());
            Assert.Empty(await LocateNodesAsync(ByRole("button", label)));
        }

        Assert.Equal(
            "send",
            await PlaywrightTestIdAsync(_page.GetByRole(AriaRole.Button, new() { Name = "Submit", Exact = true }))
        );
        Assert.Equal(
            "clear",
            await PlaywrightTestIdAsync(_page.GetByRole(AriaRole.Button, new() { Name = "Reset", Exact = true }))
        );
        Assert.Equal([""], await NameOfAsync("go"));
        Assert.Equal(["Submit"], await NameOfAsync("send"));
        Assert.Equal(["Reset"], await NameOfAsync("clear"));
    }

    [Fact]
    public async Task Gives_a_located_field_an_empty_name_not_its_aria_placeholder_or_editor_placeholder_though_the_tree_shows_the_placeholder()
    {
        await SetContentAsync(
            """
            <div contenteditable="true" role="textbox" data-placeholder="Describe" data-testid="editor"><p><br></p></div>
            <div contenteditable="true" placeholder="Reason" data-testid="ce"></div>
            <textarea aria-placeholder="Notes" data-testid="notes"></textarea>
            <input aria-placeholder="Reference" data-testid="ref">
            <input placeholder="Postcode" data-testid="native">
            """
        );
        var located = (await LocateNodesAsync(RawSelector("[data-testid]"))).Select(node =>
            (node.TestId!, node.Name ?? "")
        );
        var unnamed = await _page
            .GetByRole(AriaRole.Textbox, new() { Name = "", Exact = true })
            .EvaluateAllAsync<string[]>("els => els.map(el => el.getAttribute('data-testid'))");
        Assert.Equal(["editor", "notes", "ref"], unnamed);
        Assert.Equal([("editor", ""), ("ce", ""), ("notes", ""), ("ref", ""), ("native", "Postcode")], located);
        var tree = await TreeAsync();
        Assert.Contains("\"name\":\"Describe\"", tree, StringComparison.Ordinal);
        Assert.Contains("\"name\":\"Notes\"", tree, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Names_an_SVG_by_the_aria_label_of_its_child_title_as_Playwright_does()
    {
        await SetContentAsync(
            """
            <svg role="img" width="100" height="40" data-testid="chart"><title aria-label="Average price">Avg</title><path d="M0 20H100" stroke="green"/></svg>
            """
        );
        async Task<(string, string?)[]> NamedAsync(string name) =>
            [.. (await LocateNodesAsync(ByRole("image", name))).Select(node => (node.TestId!, node.Name))];
        Assert.Equal(
            "chart",
            await PlaywrightTestIdAsync(_page.GetByRole(AriaRole.Img, new() { Name = "Average price", Exact = true }))
        );
        Assert.Equal(0, await _page.GetByRole(AriaRole.Img, new() { Name = "Avg", Exact = true }).CountAsync());
        Assert.Equal([("chart", "Average price")], await NamedAsync("Average price"));
        Assert.Empty(await NamedAsync("Avg"));
        await ExpectSameAsPlaywrightAsync("""role=img[name="Average price"s]""", ["chart"]);
        await ExpectSameAsPlaywrightAsync("""role=img[name="Avg"s]""", []);
    }

    [Fact]
    public async Task Gives_a_section_or_form_with_a_blank_aria_label_its_landmark_role_as_Playwright_does()
    {
        await SetContentAsync(
            """
            <section aria-label="Groceries" data-testid="named">Milk</section>
            <section aria-label="" data-testid="untitled">Untitled draft</section>
            <form aria-label="" data-testid="tags"><input aria-label="Tag"></form>
            <form aria-label=" " data-testid="colors"><input aria-label="Color"></form>
            """
        );
        Task<string[]> PlaywrightRoleIdsAsync(AriaRole role) =>
            _page.GetByRole(role).EvaluateAllAsync<string[]>("els => els.map(el => el.getAttribute('data-testid'))");
        Assert.Equal(["named", "untitled"], await PlaywrightRoleIdsAsync(AriaRole.Region));
        Assert.Equal(["named", "untitled"], await LocatedIdsAsync(ByRole("region")));
        Assert.Equal(["tags", "colors"], await PlaywrightRoleIdsAsync(AriaRole.Form));
        Assert.Equal(["tags", "colors"], await LocatedIdsAsync(ByRole("form")));
    }

    [Fact]
    public async Task Reads_a_comboboxs_own_content_when_its_ariaLabelledByElements_lists_itself_as_Playwright_does()
    {
        await SetContentAsync(
            """
            <span>Region</span><button role="combobox" aria-expanded="false" data-testid="region">West</button>
            """,
            """
            () => {
              const button = document.querySelector('button');
              button.ariaLabelledByElements = [document.querySelector('span'), button];
            }
            """
        );
        Assert.Equal(
            "region",
            await PlaywrightTestIdAsync(
                _page.GetByRole(AriaRole.Combobox, new() { Name = "Region West", Exact = true })
            )
        );
        Assert.Equal(
            [("region", "Region West")],
            (await LocateNodesAsync(ByRole("combobox"))).Select(node => (node.TestId!, node.Name!))
        );
    }

    [Fact]
    public async Task Leaves_an_output_in_a_label_out_of_the_name_the_label_gives_its_control_as_Playwright_does()
    {
        await SetContentAsync(
            """
            <label>Budget <input type="range" value="100" data-testid="budget"> <output>100</output></label>
            <input type="range" aria-labelledby="level" data-testid="level"><output id="level" title="Volume">7</output>
            """
        );
        Assert.Equal(
            [("budget", "Budget")],
            (await LocateNodesAsync(ByRole("slider", "Budget"))).Select(node => (node.TestId!, node.Name!))
        );
        Assert.Equal(1, await _page.GetByRole(AriaRole.Slider, new() { Name = "Budget", Exact = true }).CountAsync());
        await ExpectSameAsPlaywrightAsync("""role=slider[name="Budget"]""", ["budget"]);
        await ExpectSameAsPlaywrightAsync("""role=slider[name="Volume"]""", ["level"]);
    }

    [Fact]
    public async Task Leaves_text_that_content_visibility_hidden_or_a_closed_details_does_not_render_out_of_a_role_name_as_Playwright_does()
    {
        await SetContentAsync(
            """
            <button data-testid="appointments">Appointments <span style="content-visibility: hidden; display: inline-block"><span>Loading</span></span></button>
            <details id="copay"><summary>Copay</summary><p>Due on arrival</p></details>
            <button aria-labelledby="edit-copay copay" data-testid="edit"><span id="edit-copay">Edit</span></button>
            <details id="fee"><summary>Fee</summary>Due on arrival</details>
            <button aria-labelledby="edit-fee fee" data-testid="edit-fee"><span id="edit-fee">Edit</span></button>
            """
        );
        foreach (
            var (name, ids) in new (string, string[])[]
            {
                ("Appointments", ["appointments"]),
                ("Edit Copay", ["edit"]),
                ("Edit Fee", ["edit-fee"]),
            }
        )
        {
            Assert.Equal(
                ids,
                await _page
                    .GetByRole(AriaRole.Button, new() { Name = name, Exact = true })
                    .EvaluateAllAsync<string[]>("els => els.map(el => el.getAttribute('data-testid'))")
            );
            Assert.Equal(ids, await LocatedIdsAsync(ByRole("button", name)));
        }
    }

    [Fact]
    public async Task Names_a_control_from_only_the_figcaption_of_a_figure_inside_its_label_or_aria_labelledby_target_as_Playwright_does()
    {
        await SetContentAsync(
            """
            <label><input type="radio" name="pay" data-testid="visa"><figure><img alt="Visa logo" width="20" height="10"><figcaption>Visa card</figcaption></figure></label>
            <div role="dialog" aria-labelledby="preview-title" data-testid="preview"><div id="preview-title">Preview <figure>photo.png<figcaption>Screenshot</figcaption></figure></div></div>
            <input aria-label="Password" aria-describedby="strength" data-testid="password"><figure id="strength"><figcaption>Strength <span role="progressbar" aria-valuenow="20">Weak</span></figcaption></figure>
            """
        );
        Assert.Equal(1, await _page.GetByRole(AriaRole.Radio, new() { Name = "Visa card", Exact = true }).CountAsync());
        Assert.Equal(
            1,
            await _page.GetByRole(AriaRole.Dialog, new() { Name = "Preview Screenshot", Exact = true }).CountAsync()
        );
        await ExpectSameAsPlaywrightAsync("""role=radio[name="Visa card"]""", ["visa"]);
        await ExpectSameAsPlaywrightAsync("""role=dialog[name="Preview Screenshot"]""", ["preview"]);
        await ExpectSameAsPlaywrightAsync(
            """role=textbox[name="Password"s][description="Strength Weak"s]""",
            ["password"]
        );
        Assert.Equal(
            [("visa", "Visa card")],
            (await LocateNodesAsync(ByRole("radio", "Visa card"))).Select(node => (node.TestId!, node.Name!))
        );
        Assert.Equal(["preview"], await LocatedIdsAsync(ByRole("dialog", "Preview Screenshot")));
    }

    [Fact]
    public async Task Partial_Aligns_raw_role_names_and_descriptions_for_CSS_generated_content_a_hidden_aria_owns_target_and_labelled_or_embedded_reference_targets()
    {
        await SetContentAsync(
            """
            <style>
              #dismiss { content: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='12' height='12'/%3E") / "Dismiss"; }
              .published::before { content: "Draft "; display: none; }
              .draft::before { content: "Draft"; display: block; }
              .next::before { content: "\2192" / "Next"; }
            </style>
            <button id="dismiss" data-testid="dismiss"></button>
            <button class="published" data-testid="published">Invoice PDF</button>
            <button class="draft" data-testid="draft">Invoice report</button>
            <button class="next" data-testid="next"> invoice</button>
            <div role="tablist"><button role="tab" aria-owns="badge" data-testid="tab">Events</button></div>
            <div hidden><span id="badge">10</span></div>
            <label for="tax-info">How tax is calculated</label><button id="tax-info">Tax breakdown</button>
            <input aria-label="Tax rate" aria-describedby="tax-info" data-testid="tax">
            <span id="title">Manage</span>
            <select aria-label="Project" id="project"><option>Sales</option><option selected>Development</option></select>
            <dialog open aria-labelledby="title project" data-testid="dialog">Settings</dialog>
            <input value="Platform" id="platform"><span id="verb">Publish</span>
            <span role="tooltip" id="tip" aria-labelledby="verb platform">Publish Platform</span>
            <button aria-describedby="tip" data-testid="save">Save</button>
            <label for="ref">Native</label><span id="other">Other</span>
            <button id="ref" aria-labelledby="other">Contents</button>
            <button aria-labelledby="ref" data-testid="outer">Fallback</button>
            <label for="self">Native</label><button id="self" aria-labelledby="self">Own text</button>
            <input aria-label="Field" aria-describedby="self" data-testid="field">
            <span id="pin-label">PIN</span><input type="password" role="combobox" id="pin" value="2468">
            <div role="dialog" aria-labelledby="pin-label pin" data-testid="pin-dialog">Unlock</div>
            """
        );
        await ExpectSameAsPlaywrightAsync("""role=button[name="Dismiss"s]""", ["dismiss"]);
        await ExpectSameAsPlaywrightAsync("""role=button[name="Invoice PDF"s]""", ["published"]);
        await ExpectSameAsPlaywrightAsync("""role=button[name="Draft Invoice report"s]""", ["draft"]);
        await ExpectSameAsPlaywrightAsync("""role=button[name="Next invoice"s]""", ["next"]);
        await ExpectSameAsPlaywrightAsync("""role=tab[name="Events"s]""", ["tab"]);
        await ExpectSameAsPlaywrightAsync(
            """role=textbox[name="Tax rate"s][description="How tax is calculated"s]""",
            ["tax"]
        );
        await ExpectSameAsPlaywrightAsync("""role=dialog[name="Manage Development"s]""", ["dialog"]);
        await ExpectSameAsPlaywrightAsync("""role=button[description="Publish Platform"s]""", ["save"]);
        await ExpectSameAsPlaywrightAsync("""role=button[name="Contents"s]""", ["outer"]);
        await ExpectSameAsPlaywrightAsync("""role=textbox[description="Own text"s]""", ["field"]);
        // Partial: upstream's raw engine leaves the password's value out where its Playwright reads it. The port's raw selector is
        // Playwright's own, so both read "PIN 2468", and upstream's two raw assertions on the password are not checked.
        Assert.Equal(["pin-dialog"], await PlaywrightIdsAsync("""role=dialog[name="PIN 2468"s]"""));
    }

    [Fact]
    public async Task Names_a_cell_by_the_summary_of_a_nested_table_without_a_caption_as_Playwright_does()
    {
        await SetContentAsync(
            """
            <table><tr><td data-testid="report">Summary <table summary="Sales by region"><tr><td>East</td></tr></table></td></tr></table>
            """
        );
        Assert.Equal(
            "report",
            await PlaywrightTestIdAsync(
                _page.GetByRole(AriaRole.Cell, new() { Name = "Summary Sales by region", Exact = true })
            )
        );
        Assert.Equal(
            [("report", "Summary Sales by region")],
            (await LocateNodesAsync(ByRole("cell", "Summary Sales by region"))).Select(node =>
                (node.TestId!, node.Name!)
            )
        );
        await ExpectSameAsPlaywrightAsync("""role=cell[name="Summary Sales by region"s]""", ["report"]);
    }

    [Fact]
    public async Task Leaves_the_title_of_an_empty_display_contents_element_slotted_into_a_button_out_of_its_name_but_keeps_the_shadow_text_of_a_display_contents_host()
    {
        await SetContentAsync(
            """
            <book-trip><span title="Discount" style="display:contents"></span></book-trip><pay-now><b>Pay</b></pay-now><button data-testid="save"><save-label style="display:contents"></save-label></button>
            """,
            """
            () => {
              document.querySelector('book-trip').attachShadow({ mode: 'open' }).innerHTML = '<button data-testid="book">Book <slot></slot></button>';
              document.querySelector('pay-now').attachShadow({ mode: 'open' }).innerHTML = '<button data-testid="pay"><span style="display:contents"><slot></slot></span></button>';
              document.querySelector('save-label').attachShadow({ mode: 'open' }).innerHTML = 'Save';
            }
            """
        );
        Assert.Equal(1, await _page.GetByRole(AriaRole.Button, new() { Name = "Book", Exact = true }).CountAsync());
        await ExpectSameAsPlaywrightAsync("""role=button[name="Book"]""", ["book"]);
        await ExpectSameAsPlaywrightAsync("""role=button[name="Pay"]""", ["pay"]);
        Assert.Equal(["save"], await RawIdsAsync("""role=button[name="Save"]"""));
        async Task<(string, string)[]> NamedAsync(string name) =>
            [.. (await LocateNodesAsync(ByRole("button", name))).Select(node => (node.TestId!, node.Name!))];
        Assert.Equal([("book", "Book")], await NamedAsync("Book"));
        Assert.Equal([("save", "Save")], await NamedAsync("Save"));
    }

    [Fact]
    public async Task Reads_the_text_of_a_label_nested_in_another_label_of_the_same_control_once_as_Playwright_does()
    {
        await SetContentAsync(
            """
            <label>Notifications <label><input type="checkbox" role="switch" data-testid="alerts"><span>On</span></label></label>
            """
        );
        Assert.Equal(
            1,
            await _page.GetByRole(AriaRole.Switch, new() { Name = "Notifications On", Exact = true }).CountAsync()
        );
        await ExpectSameAsPlaywrightAsync("""role=switch[name="Notifications On"]""", ["alerts"]);
        Assert.Equal(
            [("alerts", "Notifications On")],
            (await LocateNodesAsync(ByRole("switch", "Notifications On"))).Select(node => (node.TestId!, node.Name!))
        );
    }

    [Fact]
    public async Task Leaves_aria_hidden_text_out_of_a_raw_role_name_read_through_aria_labelledby_from_a_slot_with_assigned_content_as_Playwright_does()
    {
        await SetContentAsync(
            """
            <guest-field><span slot="label">Guest <span aria-hidden="true">*</span></span></guest-field>
            """,
            """
            () => {
              document.querySelector('guest-field').attachShadow({ mode: 'open' }).innerHTML = '<slot name="label" id="label"></slot><input aria-labelledby="label" data-testid="guest">';
            }
            """
        );
        await ExpectSameAsPlaywrightAsync("""role=textbox[name="Guest"]""", ["guest"]);
    }

    [Fact]
    public async Task Aligns_raw_role_names_that_use_the_value_of_a_text_input_select_or_slider_referenced_directly_by_aria_labelledby()
    {
        await SetContentAsync(
            """
            <span id="verb">Ship to</span> <input id="city" value="Berlin">
            <button data-testid="ship" aria-labelledby="verb city">Ship</button>
            <span id="speed-label">Delivery</span>
            <select id="speed"><option>Standard</option><option selected>Express</option></select>
            <button data-testid="choose" aria-labelledby="speed-label speed">Choose</button>
            <span id="qty-label">Boxes</span> <input id="qty" type="range" min="1" max="9" value="3">
            <button data-testid="pack" aria-labelledby="qty-label qty">Pack</button>
            <input id="self" data-testid="self" value="Hamburg" aria-labelledby="self verb">
            """
        );
        await ExpectSameAsPlaywrightAsync("""role=button[name="Ship to Berlin"s]""", ["ship"]);
        await ExpectSameAsPlaywrightAsync("""role=button[name="Delivery Express"s]""", ["choose"]);
        await ExpectSameAsPlaywrightAsync("""role=button[name="Boxes 3"s]""", ["pack"]);
        await ExpectSameAsPlaywrightAsync("""role=textbox[name="Ship to"s]""", ["self"]);
    }

    [Fact]
    public async Task Names_a_figure_whose_aria_labelledby_target_is_empty_with_the_empty_name_not_its_figcaption_as_Playwright_does()
    {
        await SetContentAsync(
            """
            <span id="variant"></span><figure aria-labelledby="variant" data-testid="photo"><img alt="Back view"><figcaption>Trail pack</figcaption></figure>
            """
        );
        Assert.Equal(1, await _page.GetByRole(AriaRole.Figure, new() { Name = "", Exact = true }).CountAsync());
        await ExpectSameAsPlaywrightAsync("""role=figure[name=""]""", ["photo"]);
        Assert.Equal(
            [("photo", (string?)null)],
            (await LocateNodesAsync(ByRole("figure", ""))).Select(node => (node.TestId!, node.Name))
        );
    }

    [Fact]
    public async Task Aligns_raw_role_names_read_through_aria_labelledby_from_an_svgs_desc_only_when_the_svg_is_hidden()
    {
        await SetContentAsync(
            """
            <button aria-labelledby="hidden-chart" data-testid="hidden-chart-ref">Details</button>
            <svg id="hidden-chart" style="display:none"><desc>Sales</desc><text>Up 20%</text></svg>
            <button aria-labelledby="shown-chart" data-testid="shown-chart-ref">Details</button>
            <svg id="shown-chart" width="10" height="10"><desc>Costs</desc><text>Down 5%</text></svg>
            """
        );
        await ExpectSameAsPlaywrightAsync("""role=button[name="Sales Up 20%"s]""", ["hidden-chart-ref"]);
        await ExpectSameAsPlaywrightAsync("""role=button[name="Down 5%"s]""", ["shown-chart-ref"]);
    }

    [Fact]
    public async Task Reads_a_button_inputs_text_from_its_native_value_not_a_value_getter_the_page_defines_on_it_as_Playwright_does()
    {
        await SetContentAsync(
            """
            <input type="button" value="Visa ending 1234" data-key="pm_1" data-testid="visa">
            """,
            """
            () => {
              const visa = document.querySelector('[data-testid=visa]');
              Object.defineProperty(visa, 'value', { configurable: true, get: () => visa.dataset['key'] });
            }
            """
        );
        Assert.Equal(1, await _page.GetByText("Visa ending 1234", new() { Exact = true }).CountAsync());
        Assert.Equal(
            1,
            await _page.GetByRole(AriaRole.Button).Filter(new() { HasTextRegex = new("Visa") }).CountAsync()
        );
        Assert.Equal(0, await _page.GetByRole(AriaRole.Button).Filter(new() { HasTextString = "pm_1" }).CountAsync());
        foreach (
            var selector in new[] { """text="Visa ending 1234" """.Trim(), """role=button[name="Visa ending 1234"]""" }
        )
        {
            Assert.Equal(1, await _page.Locator(selector).CountAsync());
        }

        Assert.Equal(
            ["visa"],
            await LocatedIdsAsync(
                new LocatorExpression
                {
                    Kind = "text",
                    Value = "Visa ending 1234",
                    Exact = true,
                }
            )
        );
        Assert.Equal(
            ["visa"],
            await LocatedIdsAsync(
                new LocatorExpression
                {
                    Kind = "filter",
                    Source = ByRole("button"),
                    HasText = new Regex("Visa"),
                }
            )
        );
        Assert.Empty(
            await LocatedIdsAsync(
                new LocatorExpression
                {
                    Kind = "filter",
                    Source = ByRole("button"),
                    HasText = "pm_1",
                }
            )
        );
        foreach (var selector in new[] { "text=\"Visa ending 1234\"", """role=button[name="Visa ending 1234"]""" })
        {
            // Counted as Playwright counts, in its utility world: EvaluateAll queries in the page's main world, past the getter.
            Assert.Equal(1, await _page.Locator(selector).CountAsync());
            Assert.Equal(["visa"], await RawIdsAsync(selector));
        }
    }

    [Fact]
    public async Task Reads_a_located_element_whose_role_prohibits_a_name_with_the_empty_name_Playwright_reads_not_its_title()
    {
        await SetContentAsync(
            """
            <time datetime="2026-12-31" title="December 31" data-testid="due">Dec 31</time>
            <strong title="December 31" data-testid="count">5</strong>
            <div role="generic" title="Draft" data-testid="note">Hi</div>
            <span title="Tooltip" data-testid="tip">i</span>
            """
        );
        var names = new List<string>();
        foreach (var testId in new[] { "due", "count", "note", "tip" })
        {
            var nodes = await LocateNodesAsync(new LocatorExpression { Kind = "testid", Value = testId });
            names.AddRange(nodes.Select(node => node.Name ?? ""));
        }

        Assert.Equal(["", "", "", "Tooltip"], names);
    }

    [Fact]
    public async Task Finds_a_banner_and_contentinfo_inside_an_element_whose_explicit_role_is_not_sectioning_as_Playwright_does()
    {
        await SetContentAsync(
            """
            <div role="feed region"><header data-testid="feed-header">Course updates</header><article>Quiz due</article></div>
            <div role="region" aria-label="Plain"><header data-testid="region-header">Inside region</header></div>
            <section role="tabpanel" aria-label="Dashboard"><header data-testid="tabpanel-header">Account home</header></section>
            <article role="tabpanel" aria-label="Activity"><footer data-testid="tabpanel-footer">Last sign-in: today</footer></article>
            """
        );
        Task<string[]> PlaywrightRoleIdsAsync(AriaRole role) =>
            _page.GetByRole(role).EvaluateAllAsync<string[]>("els => els.map(el => el.getAttribute('data-testid'))");
        Assert.Equal(["feed-header", "tabpanel-header"], await PlaywrightRoleIdsAsync(AriaRole.Banner));
        Assert.Equal(["feed-header", "tabpanel-header"], await LocatedIdsAsync(ByRole("banner")));
        Assert.Equal(["tabpanel-footer"], await PlaywrightRoleIdsAsync(AriaRole.Contentinfo));
        Assert.Equal(["tabpanel-footer"], await LocatedIdsAsync(ByRole("contentinfo")));
    }
}
