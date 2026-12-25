// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.ScopedSelectors;

/// <summary>
/// Upstream's <c>describe('a selector scoped inside a locator')</c> of <c>packages/web/tests/integration/scoped-selectors.test.ts</c>. A
/// <c>selector</c> expression with a scope (<c>browser.locator(css, { within })</c>) matches what Playwright's own
/// <c>within.locator(css)</c> matches on the same page: every element the selector reaches from any scope match, each once, in
/// Playwright's order (scope match by scope match, so not always document order), with XPath, <c>:scope</c>, and <c>..</c> read from the
/// scope element. Each case runs the engine and Playwright side by side and compares the <c>data-testid</c> of every match.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ASelectorScopedInsideALocatorTests : IAsyncLifetime
{
    private const string Page = """
        <div><li class="x" data-testid="loose">loose</li></div>
        <ul id="a" aria-label="Fruits" data-testid="a">
          <li class="x" data-testid="a1">apple</li>
          <li class="x" data-testid="a2">banana<ul data-testid="a2-list"><li class="x" data-testid="a2-inner">plantain</li></ul></li>
        </ul>
        <ul id="b" aria-label="Greens" data-testid="b"><li class="x" data-testid="b1">kale</li></ul>
        <div class="x" data-testid="outside">outside</div>
        <div role="group" aria-label="Billing" data-testid="billing"><span class="v" data-testid="billing-v">9.99</span></div>
        <div role="group" aria-label="Billing" data-testid="billing-2"><span class="v" data-testid="billing-2-v">19.99</span></div>
        <div role="group" aria-label="Billing address" data-testid="address"><span class="v" data-testid="address-v">Main St</span></div>
        <section data-testid="grouped"><div role="group"><span class="v">grouped</span></div></section>
        <section data-testid="bare"><span class="v">bare</span></section>
        <input value="draft" aria-label="Note" data-testid="note">
        <iframe id="frame" srcdoc="<ul aria-label='Framed'><li class='x' data-testid='f1'>fig</li></ul>"></iframe>
        <iframe id="hidden" style="visibility: hidden" srcdoc="<ul aria-label='Hidden'><li class='x' data-testid='h1'>hidden</li></ul>"></iframe>
        <article data-testid="outer"><article data-testid="inner"><p class="direct" data-testid="early">early</p></article><p class="direct" data-testid="late">late</p></article>
        <ol id="plans" aria-label="Plans" data-testid="plans"><li data-testid="basic">Basic</li><style>li { margin: 0 }</style><li data-testid="pro">Pro</li><li data-testid="team">Team</li></ol>
        <div id="host" data-testid="host"></div>
        <section class="pair" data-testid="pair-1"><div class="wrapper"><div class="inner"><button>One</button></div></div></section>
        <section class="pair" data-testid="pair-2"><div class="wrapper"><div class="inner"><button>Two</button></div></div></section>
        <section data-testid="deck"><div><button data-testid="d1">D1</button></div></section>
        <seat-map data-testid="seats"></seat-map><button class="seat" data-testid="9a">9A</button>
        <h2>Orders</h2>
        <article><order-action></order-action><a href="#receipt" data-testid="receipt">Receipt</a></article>
        <article><button data-testid="cancel">Cancel</button></article>
        <script>
          document.querySelector('order-action').attachShadow({ mode: 'open' }).innerHTML = '<button data-testid="refund">Refund</button>';
          document.querySelector('seat-map').attachShadow({ mode: 'open' }).innerHTML = '<div id="row" data-testid="row"><button class="seat" data-testid="3a">3A</button></div>';
        </script>
        <script>
          const root = document.getElementById('host').attachShadow({ mode: 'closed' });
          root.innerHTML = '<ul aria-label="Shadow"><li class="x" data-testid="s1">shade</li></ul>';
        </script>
        """;

    private IEngineSession _engine = null!;
    private IPage _page = null!;

    public async Task InitializeAsync()
    {
        _engine = await WebSemanticsTests.OpenAsync("about:blank", new WebEngineOptions { Headless = true });
        _page = WebEngineAdapter.SurfaceOf(_engine)!.Page();
        await _page.SetContentAsync(Page);
        await _page.FrameLocator("#frame").Locator("li").WaitForAsync();
        await _page.FrameLocator("#hidden").Locator("li").WaitForAsync(new() { State = WaitForSelectorState.Attached });
    }

    Task IAsyncLifetime.DisposeAsync() => _engine.DisposeAsync().AsTask();

    public static TheoryData<string, string, string, string[]> Cases =>
        new()
        {
            { "CSS under nested and repeated scope matches", "ul", "li.x", ["a1", "a2", "a2-inner", "b1"] },
            { "a leading // XPath, read from the scope", "#b", "//li", ["b1"] },
            { ":scope, the scope element itself", "#a", ":scope > li", ["a1", "a2"] },
            {
                ":is() with a :scope branch, whose other branches skip the scope itself",
                "#a",
                ":is(:scope > li, ul)",
                ["a1", "a2", "a2-list"]
            },
            { "an XPath parent step, which leaves the scope", "[data-testid=\"a1\"]", "xpath=..", ["a"] },
            { ":scope inside :nth-child(of), the scope element itself", "#a", ":nth-child(1 of :scope > li)", ["a1"] },
            { "a >> chain", "#a", "li >> nth=1 >> li", ["a2-inner"] },
            {
                "nested scope matches, in scope order rather than document order",
                "article",
                ":scope > .direct",
                ["late", "early"]
            },
            { "a position, which picks from the matches of every scope match together", "ul", "li >> nth=0", ["a1"] },
            {
                "children the page does not render, such as a <style>",
                "#plans",
                ":scope > *",
                ["basic", null!, "pro", "team"]
            },
            { "a light-tree selector, from a scope inside an open shadow root", "#row", "css:light=button", ["3a"] },
            {
                "a leading ~, with the light DOM of every later sibling before their shadow roots",
                "h2",
                ":scope ~ article button",
                ["cancel", "refund"]
            },
            {
                "a leading + in a selector list, in document order through a shadow root",
                "h2",
                ":scope + article button, :scope + article a",
                ["refund", "receipt"]
            },
        };

    private static TextMatch Exact(string value) => TextMatch.FromString(value);

    private static LocatorExpression ByRole(string role, string? name = null) =>
        LocatorExpression.ForRole(role, name is null ? null : Exact(name), new RoleOptions());

    private static LocatorExpression Css(string selector, LocatorExpression? scope = null) =>
        WebLocators.SelectorNode(selector, scope);

    private static LocatorExpression Label(string value) =>
        LocatorExpression.For("label", Exact(value), new TextMatchOptions { Exact = true }, nameof(value));

    private static LocatorExpression Framed(string selector, LocatorExpression source) =>
        WebLocators.FrameNode(selector, source);

    /// <summary>The test ids of what the engine locates for <paramref name="expression"/>.</summary>
    private async Task<string[]> LocatedAsync(LocatorExpression expression) =>
        [
            .. (await _engine.LocateAsync(expression, TimeSpan.FromSeconds(5), CancellationToken.None)).Select(node =>
                node.TestId!
            ),
        ];

    /// <summary>The test ids of what Playwright's own locator matches.</summary>
    private static async Task<string[]> PlaywrightAsync(ILocator locator) =>
        await locator.EvaluateAllAsync<string[]>(
            "elements => elements.map(element => element.getAttribute('data-testid'))"
        );

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task Matches_Playwright_for(string _, string scope, string selector, string[] expected)
    {
        Assert.Equal(expected, await PlaywrightAsync(_page.Locator(scope).Locator(selector)));
        Assert.Equal(expected, await LocatedAsync(Css(selector, Css(scope))));
    }

    [Fact]
    public async Task Scopes_under_semantic_filtered_positioned_and_union_locators_the_way_Playwright_does()
    {
        var fruits = ByRole("list", "Fruits");
        Assert.Equal(
            await PlaywrightAsync(_page.GetByRole(AriaRole.List, new() { Name = "Fruits" }).Locator("li")),
            await LocatedAsync(Css("li", fruits))
        );
        var banana = new LocatorExpression
        {
            Kind = "filter",
            Source = ByRole("listitem"),
            HasText = Exact("banana"),
        };
        Assert.Equal(["a2-inner"], await LocatedAsync(Css("li", banana)));
        Assert.Equal(
            ["b1"],
            await LocatedAsync(
                Css(
                    "li",
                    new LocatorExpression
                    {
                        Kind = "index",
                        Source = Css("ul"),
                        Index = LocatorExpression.LastIndex,
                    }
                )
            )
        );
        var both = new LocatorExpression
        {
            Kind = "union",
            Left = ByRole("list", "Greens"),
            Right = fruits,
        };
        Assert.Equal(["a1", "a2", "b1"], await LocatedAsync(Css(":scope > li", both)));
        // An exact label scope composes through the reader's own label engine, so `Billing address` is no match.
        var billing = Label("Billing");
        Assert.Equal(["billing-v", "billing-2-v"], await LocatedAsync(Css(".v", billing)));
        // A filter after a position still narrows that scope: the first Billing group does not hold 19.99.
        var firstBilling = new LocatorExpression
        {
            Kind = "index",
            Source = billing,
            Index = 0,
        };
        Assert.Equal(
            ["billing-v"],
            await LocatedAsync(
                Css(
                    ".v",
                    new LocatorExpression
                    {
                        Kind = "filter",
                        Source = firstBilling,
                        HasText = Exact("9.99"),
                    }
                )
            )
        );
        Assert.Empty(
            await LocatedAsync(
                Css(
                    ".v",
                    new LocatorExpression
                    {
                        Kind = "filter",
                        Source = firstBilling,
                        HasText = Exact("19.99"),
                    }
                )
            )
        );
    }

    [Fact]
    public async Task Scopes_a_screen_query_under_it_and_nests_inside_a_frame_as_Playwright_does()
    {
        var underSelector = LocatorExpression.ForRole("listitem", null, new RoleOptions()) with
        {
            Parent = Css("ul", Css("#a > li")),
        };
        Assert.Equal(
            await PlaywrightAsync(_page.Locator("#a > li").Locator("ul").GetByRole(AriaRole.Listitem)),
            await LocatedAsync(underSelector)
        );
        Assert.Equal(["a2-inner"], await LocatedAsync(underSelector));
        var nested = Css("li", Css("ul", Framed("#frame", Css("body"))));
        Assert.Equal(
            await PlaywrightAsync(_page.FrameLocator("#frame").Locator("body").Locator("ul").Locator("li")),
            await LocatedAsync(nested)
        );
        Assert.Equal(["f1"], await LocatedAsync(nested));
    }

    [Fact]
    public async Task Serves_as_a_has_filter_read_under_each_candidate()
    {
        var withInner = new LocatorExpression
        {
            Kind = "filter",
            Source = Css("#a > li"),
            Has = Css("li", Css("ul")),
        };
        Assert.Equal(
            await PlaywrightAsync(_page.Locator("#a > li").Filter(new() { Has = _page.Locator("ul").Locator("li") })),
            await LocatedAsync(withInner)
        );
        Assert.Equal(["a2"], await LocatedAsync(withInner));
        // Both sections hold a `.v`; only one holds it inside a group.
        var withGrouped = new LocatorExpression
        {
            Kind = "filter",
            Source = Css("section"),
            Has = Css(".v", Css("[role=\"group\"]")),
        };
        Assert.Equal(
            await PlaywrightAsync(
                _page.Locator("section").Filter(new() { Has = _page.Locator("[role=\"group\"]").Locator(".v") })
            ),
            await LocatedAsync(withGrouped)
        );
        Assert.Equal(["grouped"], await LocatedAsync(withGrouped));
        LocatorExpression Filter(
            LocatorExpression source,
            LocatorExpression? has = null,
            LocatorExpression? hasNot = null
        ) =>
            new()
            {
                Kind = "filter",
                Source = source,
                Has = has,
                HasNot = hasNot,
            };
        var withLight = Filter(Css("#row"), Css("css:light=button"));
        Assert.Equal(
            await PlaywrightAsync(_page.Locator("#row").Filter(new() { Has = _page.Locator("css:light=button") })),
            await LocatedAsync(withLight)
        );
        Assert.Equal(["row"], await LocatedAsync(withLight));
        var lightUnderFirst = Css(
            "css:light=button",
            new LocatorExpression
            {
                Kind = "index",
                Source = Css("#row"),
                Index = 0,
            }
        );
        Assert.Equal(
            await PlaywrightAsync(_page.Locator("#row").First.Locator("css:light=button")),
            await LocatedAsync(lightUnderFirst)
        );
        Assert.Equal(["3a"], await LocatedAsync(lightUnderFirst));
        Assert.Equal(["row"], await LocatedAsync(Filter(Css("#row"), Css("*css:light=button"))));
        var decks = "[data-testid=\"deck\"], seat-map";
        var firstLightInDiv = Filter(Css(decks), Css("css:light=button >> nth=0", Css("div")));
        Assert.Equal(
            await PlaywrightAsync(
                _page.Locator(decks).Filter(new() { Has = _page.Locator("div").Locator("css:light=button >> nth=0") })
            ),
            await LocatedAsync(firstLightInDiv)
        );
        Assert.Equal(["deck", "seats"], await LocatedAsync(firstLightInDiv));
        var buttonInFirstInner = ByRole("button") with { Parent = Css("css:light=.inner >> nth=0", Css(".wrapper")) };
        var withButton = Filter(Css("section.pair"), buttonInFirstInner);
        Assert.Equal(
            await PlaywrightAsync(
                _page
                    .Locator("section.pair")
                    .Filter(
                        new()
                        {
                            Has = _page
                                .Locator(".wrapper")
                                .Locator("css:light=.inner >> nth=0")
                                .GetByRole(AriaRole.Button),
                        }
                    )
            ),
            await LocatedAsync(withButton)
        );
        Assert.Equal(["pair-1", "pair-2"], await LocatedAsync(withButton));
        Assert.Empty(await LocatedAsync(Filter(Css("section.pair"), hasNot: buttonInFirstInner)));
        var ownWrapperButton = Filter(Css("section"), ByRole("button") with { Parent = Css(":scope > .wrapper") });
        Assert.Equal(
            await PlaywrightAsync(
                _page
                    .Locator("section")
                    .Filter(new() { Has = _page.Locator(":scope > .wrapper").GetByRole(AriaRole.Button) })
            ),
            await LocatedAsync(ownWrapperButton)
        );
        Assert.Equal(["pair-1", "pair-2"], await LocatedAsync(ownWrapperButton));
        var ownWrapperCss = Filter(Css("section"), Css("button", Css(":scope > .wrapper")));
        Assert.Equal(
            await PlaywrightAsync(
                _page.Locator("section").Filter(new() { Has = _page.Locator(":scope > .wrapper").Locator("button") })
            ),
            await LocatedAsync(ownWrapperCss)
        );
        Assert.Equal(["pair-1", "pair-2"], await LocatedAsync(ownWrapperCss));
        var childWrapperButton = Filter(Css("section"), ByRole("button") with { Parent = Css("> .wrapper") });
        Assert.Equal(
            await PlaywrightAsync(
                _page.Locator("section").Filter(new() { Has = _page.Locator("> .wrapper").GetByRole(AriaRole.Button) })
            ),
            await LocatedAsync(childWrapperButton)
        );
        Assert.Equal(["pair-1", "pair-2"], await LocatedAsync(childWrapperButton));
    }

    [Fact]
    public async Task Keeps_children_the_page_does_not_render_under_a_semantic_scope_as_Playwright_does()
    {
        string[] children = ["basic", null!, "pro", "team"];
        Assert.Equal(children, await PlaywrightAsync(_page.GetByTestId("plans").Locator(":scope > *")));
        var byTestId = new LocatorExpression { Kind = "testid", Value = "plans" };
        Assert.Equal(children, await LocatedAsync(Css(":scope > *", byTestId)));
        Assert.Equal(children, await LocatedAsync(Css(":scope > *", ByRole("list", "Plans"))));
    }

    [Fact]
    public async Task Follows_its_scope_into_a_frame_and_finds_nothing_under_a_scope_a_hidden_frame_hides()
    {
        var nodes = await _engine.LocateAsync(
            Css("li", Framed("#frame", ByRole("list", "Framed"))),
            TimeSpan.FromSeconds(5),
            CancellationToken.None
        );
        var fig = Assert.Single(nodes);
        Assert.Equal("f1", fig.TestId);
        // The match's box is in the top-level viewport, like any node in a frame.
        var box = (await _page.FrameLocator("#frame").Locator("li").BoundingBoxAsync())!;
        Assert.Equal(box.Y, fig.Rect!.Y, 3);
        // A role query never matches inside a hidden frame, so nothing is under it; a selector scope still reaches.
        Assert.Empty(await LocatedAsync(Css("li", Framed("#hidden", ByRole("list", "Hidden")))));
        Assert.Equal(["h1"], await LocatedAsync(Css("li", Framed("#hidden", Css("ul")))));
        var missing = await Assert.ThrowsAsync<EngineException>(() =>
            LocatedAsync(Css("li", Framed("#missing", Css("ul"))))
        );
        Assert.Equal("FRAME_NOT_FOUND", missing.Code);
    }

    [Fact]
    public async Task Reaches_under_a_scope_inside_a_closed_shadow_root_as_Playwright_does_from_that_element()
    {
        Assert.Equal(["s1"], await LocatedAsync(Css("li", ByRole("list", "Shadow"))));
        Assert.Equal(["s1"], await LocatedAsync(Css("xpath=./li", ByRole("list", "Shadow"))));
        // Playwright's :scope combinators climb through the root's host, which a closed root does not give back (docs/reference/web.mdx).
        Assert.Empty(await LocatedAsync(Css(":scope > li", ByRole("list", "Shadow"))));
    }

    [Fact]
    public async Task Refuses_a_display_value_scope_whose_predicate_lives_outside_Playwright()
    {
        var refused = await Assert.ThrowsAsync<EngineException>(() =>
            LocatedAsync(
                Css(
                    "span",
                    LocatorExpression.For(
                        "displayValue",
                        Exact("draft"),
                        new TextMatchOptions { Exact = true },
                        "value"
                    )
                )
            )
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
    }
}
