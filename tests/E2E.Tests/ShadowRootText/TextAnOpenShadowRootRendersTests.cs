// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.ShadowRootText;

[Collection(BrowserCollection.Name)]
public sealed class TextAnOpenShadowRootRendersTests : IAsyncLifetime
{
    internal const string Page = """
          <cart-total data-testid="total"></cart-total>
          <ul><li data-testid="row">Shipping <shipping-cost></shipping-cost></li></ul>
          <card-frame data-testid="card"><span>Slotted</span></card-frame>
          <plain-host data-testid="unslotted"><span>Never shown</span></plain-host>
          <closed-total data-testid="closed"></closed-total>
          <p data-testid="separated">Shared by<x-gap></x-gap><span>Mina</span></p>
          <p data-testid="flagged">Urgent<svg style="display: block" width="9" height="9"></svg>High <shipping-cost></shipping-cost></p>
          <p data-testid="wrapped" style="width: 60px"><a>Terms</a> <a>Policy</a> <shipping-cost></shipping-cost></p>
          <p data-testid="tight">Save<x-gap style="display: inline-block"><i></i></x-gap>All</p>
          <label data-testid="plan">Plan<select><option>Standard</option></select> <shipping-cost></shipping-cost></label>
          <label data-testid="empty-plan">Plan<select></select>ned <shipping-cost></shipping-cost></label>
          <label data-testid="plain-plan">Plan<select><option>Standard</option></select></label>
          <label data-testid="hidden-plan">Plan<select style="visibility: hidden"><option>Standard</option></select> <shipping-cost></shipping-cost></label>
          <label data-testid="hidden-plain-plan">Plan<select style="visibility: hidden"><option>Standard</option></select></label>
          <button data-testid="save" style="text-transform: uppercase">Save<br>all <x-icon></x-icon></button>
          <article data-testid="schedule">From<span style="display: inline-block"><b style="display: block">Kyoto</b><time style="display: block">09:00</time></span>JST <x-icon></x-icon></article>
          <section data-testid="rent"><span style="display: table-cell">$1800</span>/mo <x-icon></x-icon></section>
          <table data-testid="grid"><tr><td>a</td><!----><td>b <x-icon></x-icon></td></tr><!----><tr><td>c</td></tr></table>
          <button data-testid="localized" lang="ja" style="text-transform: capitalize">日本語help don't _id «&#x202f;bonjour&#x202f;» <span>ab_</span>test <span>日本語</span>help <x-icon></x-icon></button>
          <p data-testid="formula">Copay <math><mn>25</mn><mo>+</mo><mn>10</mn></math> USD <shipping-cost></shipping-cost></p>
          <h2 data-testid="dutch" lang="nl" style="text-transform: capitalize">ijsselmeer <x-icon></x-icon></h2>
          <p data-testid="masked" style="-webkit-text-security: disc">AB123456<x-icon></x-icon></p>
          <div data-testid="masked-card" style="-webkit-text-security: disc">
            <div>AB12</div>
            <div><x-icon></x-icon></div>
          </div>
          <style>.intro::first-line { text-transform: uppercase }</style>
          <p data-testid="intro" class="intro" style="white-space: pre-line">How to export
        data <x-icon></x-icon></p>
          <div data-testid="intro-slot"><intro-slot>How to export
        data</intro-slot></div>
          <p data-testid="intro-host" class="intro"><plain-host></plain-host><br>data <x-icon></x-icon></p>
          <p data-testid="intro-abs" class="intro" style="position: relative; white-space: pre-line; margin: 0 0 60px"><span style="position: absolute; top: 40px">zz</span>How to export
        data <x-icon></x-icon></p>
          <p data-testid="intro-contents" class="intro" style="white-space: pre-line"><span style="display: contents; position: absolute">How to export</span>
        data <x-icon></x-icon></p>
          <style>.lead::first-letter { text-transform: uppercase } .noted::before { content: "note: " } .shout { text-transform: uppercase } .shout::first-letter { text-transform: none }</style>
          <p data-testid="lead" class="lead">"paid <x-icon></x-icon></p>
          <p data-testid="noted" class="lead noted">paid <x-icon></x-icon></p>
          <p data-testid="shout" class="shout">paid <x-icon></x-icon></p>
          <p data-testid="boxed" class="lead"><button>paid</button> <x-icon></x-icon></p>
          <p data-testid="nested" class="shout"><span>paid <x-icon></x-icon></span></p>
          <p data-testid="prefixed" class="lead"><span class="noted">paid <x-icon></x-icon></span></p>
          <p data-testid="broken" class="lead"><br>paid <x-icon></x-icon></p>
          <drop-down data-testid="menu"><div>Delete item</div></drop-down>
          <details data-testid="folded"><summary>More</summary><p data-testid="inside">Folded <x-icon></x-icon></p></details>
          <div contenteditable data-testid="editor"><div>A   B</div><x-icon></x-icon></div>
          <details data-testid="bare">Bare <x-icon></x-icon></details>
          <div data-testid="skipped" style="content-visibility: hidden">Skipped <x-icon></x-icon></div>
          <article data-testid="gallery">Trail pack<x-icon></x-icon><noscript><img src="pack.jpg" alt="Trail pack"></noscript></article>
          <fwd-outer data-testid="forwarded">Forwarded</fwd-outer>
          <form lang="tr">
            <input type="hidden" name="getAttribute">
            <up-case data-testid="cased">istanbul</up-case>
          </form>
          <veil-box data-testid="veiled">Veiled</veil-box>
          <div data-testid="fare">$<div hidden="until-found">Coupon</div>120 <x-icon></x-icon></div>
          <h2 data-testid="replies">Replies<div style="visibility: hidden; position: absolute">Mark all read</div>: 3 <x-icon></x-icon></h2>
          <p data-testid="pin">JR<svg width="16" height="16"><circle cx="8" cy="8" r="6"/><text visibility="hidden">Kyoto</text></svg>12 <shipping-cost></shipping-cost></p>
          <p data-testid="plain" style="text-transform: capitalize">ab<x-empty></x-empty>cd  ef<br>gh <svg><text>Label</text></svg></p>
          <p data-testid="chart"><svg><text style="text-transform: uppercase"><title>Seat</title><desc>Row</desc>Shown<tspan style="display: none">Hidden</tspan><tspan style="text-transform: lowercase"> Mon</tspan></text></svg> <shipping-cost></shipping-cost></p>
          <p data-testid="map"><svg width="200" height="40"><switch><text y="30" systemLanguage="zz">Maisons</text><text y="30">Homes</text></switch></svg> <shipping-cost></shipping-cost></p>
          <script>
            const attach = (tag, html, mode = 'open') => document.querySelectorAll(tag).forEach((host) => { host.attachShadow({ mode }).innerHTML = html; });
            attach('cart-total', '<style>p { margin: 0 }</style><p>Total: <b>$5.00</b></p><p style="display:none">Hidden</p>');
            attach('shipping-cost', '<b>$4.00</b>');
            attach('x-gap', ' <slot></slot> ');
            attach('card-frame', '<i>Before </i><slot>Fallback</slot><i> after</i>');
            attach('plain-host', '<i>Only shadow</i>');
            attach('closed-total', '<p>Closed total</p>', 'closed');
            attach('intro-slot', '<style>p::first-line { text-transform: uppercase }</style><p style="white-space: pre-line; margin: 0"><slot></slot><b>*</b></p>');
            attach('x-icon', '<svg width="8" height="8"></svg><b>*</b>');
            attach('x-empty', '<svg width="8" height="8"></svg>');
            attach('drop-down', '<b>Menu</b><div style="display:none"><slot></slot></div>');
            attach('fwd-outer', '<div style="display:none"><fwd-inner><slot></slot></fwd-inner></div>');
            document.querySelector('fwd-outer').shadowRoot.querySelector('fwd-inner').attachShadow({ mode: 'open' }).innerHTML = '<slot></slot>';
            attach('up-case', '<b style="text-transform: uppercase"><slot></slot></b>');
            attach('veil-box', '<span style="visibility: hidden"><slot></slot></span>');
          </script>
        """;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private IEngineSession _session = null!;
    private IPage _page = null!;

    public async Task InitializeAsync()
    {
        _session = await WebSemanticsTests.OpenAsync("about:blank", new WebEngineOptions { Headless = true });
        _page = WebEngineAdapter.SurfaceOf(_session)!.Page();
        await _page.SetContentAsync(Page);
    }

    Task IAsyncLifetime.DisposeAsync() => _session.DisposeAsync().AsTask();

    private static LocatorExpression ByTestId(string value, string? hasText = null)
    {
        var source = new LocatorExpression { Kind = "testid", Value = value };
        return hasText is null
            ? source
            : new LocatorExpression
            {
                Kind = "filter",
                Source = source,
                HasText = hasText,
            };
    }

    private async Task<List<string>> TextsAsync(LocatorExpression expression) =>
        (await _session.LocateAsync(expression, Timeout, CancellationToken.None))
            .Select(node => Regex.Replace(node.Text ?? "", "\\s+", " ").Trim())
            .ToList();

    [Fact]
    public async Task Reads_a_host_and_an_element_around_one_with_the_root_in_place_and_only_what_the_root_renders()
    {
        Assert.Equal(["Total: $5.00"], await TextsAsync(ByTestId("total")));
        Assert.Equal(["Shipping $4.00"], await TextsAsync(ByTestId("row")));
        Assert.Equal(["SlottedBefore after"], await TextsAsync(ByTestId("card")));
        Assert.Equal(["Only shadow"], await TextsAsync(ByTestId("unslotted")));
        Assert.Equal(["Shared by Mina"], await TextsAsync(ByTestId("separated")));
        Assert.Equal(["Urgent High $4.00"], await TextsAsync(ByTestId("flagged")));
        Assert.Equal(["SaveAll"], await TextsAsync(ByTestId("tight")));
        Assert.Equal(["Terms Policy $4.00"], await TextsAsync(ByTestId("wrapped")));
        Assert.Equal(["Plan Standard $4.00"], await TextsAsync(ByTestId("plan")));
        Assert.Equal(["Planned $4.00"], await TextsAsync(ByTestId("empty-plan")));
        Assert.Equal(["Plan $4.00"], await TextsAsync(ByTestId("hidden-plan")));
    }

    [Fact]
    public async Task Keeps_reading_an_element_around_a_host_as_innerText_does_its_case_its_masking_its_line_breaks_and_no_slot_the_root_hides()
    {
        Assert.Equal(["SAVE ALL *"], await TextsAsync(ByTestId("save")));
        Assert.Equal(["From Kyoto 09:00 JST *"], await TextsAsync(ByTestId("schedule")));
        Assert.Equal(["$1800/mo *"], await TextsAsync(ByTestId("rent")));
        Assert.Equal(["a b * c"], await TextsAsync(ByTestId("grid")));
        Assert.Equal(
            ["日本語Help Don't _Id « Bonjour » Ab_Test 日本語help *"],
            await TextsAsync(ByTestId("localized"))
        );
        Assert.Equal(["Copay 25 + 10 USD $4.00"], await TextsAsync(ByTestId("formula")));
        Assert.Equal(["IJsselmeer *"], await TextsAsync(ByTestId("dutch")));
        Assert.Equal(["•••••••••"], await TextsAsync(ByTestId("masked")));
        Assert.Equal(["•••• •"], await TextsAsync(ByTestId("masked-card")));
        Assert.Equal(["HOW TO EXPORT data *"], await TextsAsync(ByTestId("intro")));
        Assert.Equal(["HOW TO EXPORT data *"], await TextsAsync(ByTestId("intro-slot")));
        Assert.Equal(["ONLY SHADOW data *"], await TextsAsync(ByTestId("intro-host")));
        Assert.Equal(["zz HOW TO EXPORT data *"], await TextsAsync(ByTestId("intro-abs")));
        Assert.Equal(["HOW TO EXPORT data *"], await TextsAsync(ByTestId("intro-contents")));
        Assert.Equal(["\"Paid *"], await TextsAsync(ByTestId("lead")));
        Assert.Equal(["paid *"], await TextsAsync(ByTestId("noted")));
        Assert.Equal(["pAID *"], await TextsAsync(ByTestId("shout")));
        Assert.Equal(["paid *"], await TextsAsync(ByTestId("boxed")));
        Assert.Equal(["pAID *"], await TextsAsync(ByTestId("nested")));
        Assert.Equal(["paid *"], await TextsAsync(ByTestId("prefixed")));
        Assert.Equal(["paid *"], await TextsAsync(ByTestId("broken")));
        Assert.Equal(["Menu"], await TextsAsync(ByTestId("menu")));
    }

    [Fact]
    public async Task Leaves_out_what_innerText_leaves_out_around_a_host_and_cases_what_it_keeps_a_folded_details_body_skipped_content_text_a_slot_hides_or_restyles_line_breaks_of_a_hidden_block_and_SVG_runs_without_their_title_or_desc()
    {
        Assert.Equal(["More"], await TextsAsync(ByTestId("folded")));
        Assert.Equal([""], await TextsAsync(ByTestId("inside")));
        Assert.Equal([""], await TextsAsync(ByTestId("bare")));
        Assert.Equal([""], await TextsAsync(ByTestId("skipped")));
        Assert.Equal(["Trail pack*"], await TextsAsync(ByTestId("gallery")));
        Assert.Equal([""], await TextsAsync(ByTestId("forwarded")));
        Assert.Equal(["İSTANBUL"], await TextsAsync(ByTestId("cased")));
        Assert.Equal([""], await TextsAsync(ByTestId("veiled")));
        Assert.Equal(["$120 *"], await TextsAsync(ByTestId("fare")));
        Assert.Equal(["Replies: 3 *"], await TextsAsync(ByTestId("replies")));
        Assert.Equal(["JR12 $4.00"], await TextsAsync(ByTestId("pin")));
        Assert.Equal(["SHOWN mon $4.00"], await TextsAsync(ByTestId("chart")));
        Assert.Equal(["Homes $4.00"], await TextsAsync(ByTestId("map")));
    }

    [Fact]
    public async Task Returns_innerText_unchanged_when_the_open_root_under_an_element_renders_no_text()
    {
        var innerText = await _page.EvaluateAsync<string?>(
            "() => document.querySelector('[data-testid=\"plain\"]')?.innerText"
        );
        var matched = await _session.LocateAsync(ByTestId("plain"), Timeout, CancellationToken.None);
        Assert.Equal(new string?[] { innerText }, matched.Select(node => node.Text).ToList());
    }

    [Fact]
    public async Task Keeps_an_editors_value_as_innerText_reads_it_spaces_collapsed_and_no_line_added_around_a_block()
    {
        var matched = await _session.LocateAsync(ByTestId("editor"), Timeout, CancellationToken.None);
        Assert.Equal(["A B"], matched.Select(node => node.Value).ToList());
    }

    [Fact]
    public async Task Agrees_with_filter_hasText_on_an_open_root_and_on_a_closed_one()
    {
        Assert.Equal(["Total: $5.00"], await TextsAsync(ByTestId("total", "$5.00")));
        Assert.Equal([""], await TextsAsync(ByTestId("closed")));
        Assert.Empty(await TextsAsync(ByTestId("closed", "Closed total")));
    }
}
