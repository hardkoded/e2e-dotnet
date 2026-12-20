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
    private const string Page = """
        <cart-total data-testid="total"></cart-total>
        <ul><li data-testid="row">Shipping <shipping-cost></shipping-cost></li></ul>
        <card-frame data-testid="card"><span>Slotted</span></card-frame>
        <plain-host data-testid="unslotted"><span>Never shown</span></plain-host>
        <closed-total data-testid="closed"></closed-total>
        <button data-testid="save" style="text-transform: uppercase">Save<br>all <x-icon></x-icon></button>
        <drop-down data-testid="menu"><div>Delete item</div></drop-down>
        <details data-testid="folded"><summary>More</summary><p data-testid="inside">Folded <x-icon></x-icon></p></details>
        <div contenteditable data-testid="editor"><div>A   B</div><x-icon></x-icon></div>
        <details data-testid="bare">Bare <x-icon></x-icon></details>
        <div data-testid="skipped" style="content-visibility: hidden">Skipped <x-icon></x-icon></div>
        <fwd-outer data-testid="forwarded">Forwarded</fwd-outer>
        <up-case data-testid="cased">shout</up-case>
        <veil-box data-testid="veiled">Veiled</veil-box>
        <p data-testid="plain" style="text-transform: capitalize">ab<x-empty></x-empty>cd  ef<br>gh <svg><text>Label</text></svg></p>
        <p data-testid="chart"><svg><text>Shown<tspan style="display: none">Hidden</tspan></text></svg> <shipping-cost></shipping-cost></p>
        <script>
          const attach = (tag, html, mode = 'open') => document.querySelectorAll(tag).forEach((host) => { host.attachShadow({ mode }).innerHTML = html; });
          attach('cart-total', '<style>p { margin: 0 }</style><p>Total: <b>$5.00</b></p><p style="display:none">Hidden</p>');
          attach('shipping-cost', '<b>$4.00</b>');
          attach('card-frame', '<i>Before </i><slot>Fallback</slot><i> after</i>');
          attach('plain-host', '<i>Only shadow</i>');
          attach('closed-total', '<p>Closed total</p>', 'closed');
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
        _page = WebEngine.SurfaceOf(_session)!.Page();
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
    }

    [Fact]
    public async Task Keeps_reading_an_element_around_a_host_as_innerText_does_its_case_its_line_breaks_and_no_slot_the_root_hides()
    {
        Assert.Equal(["SAVE ALL *"], await TextsAsync(ByTestId("save")));
        Assert.Equal(["Menu"], await TextsAsync(ByTestId("menu")));
    }

    [Fact]
    public async Task Leaves_out_what_innerText_leaves_out_around_a_host_a_folded_details_body_skipped_content_and_text_a_slot_hides_or_restyles()
    {
        Assert.Equal(["More"], await TextsAsync(ByTestId("folded")));
        Assert.Equal([""], await TextsAsync(ByTestId("inside")));
        Assert.Equal([""], await TextsAsync(ByTestId("bare")));
        Assert.Equal([""], await TextsAsync(ByTestId("skipped")));
        Assert.Equal([""], await TextsAsync(ByTestId("forwarded")));
        Assert.Equal(["SHOUT"], await TextsAsync(ByTestId("cased")));
        Assert.Equal([""], await TextsAsync(ByTestId("veiled")));
        Assert.Equal(["Shown $4.00"], await TextsAsync(ByTestId("chart")));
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
