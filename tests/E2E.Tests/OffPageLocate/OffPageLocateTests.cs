// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.OffPageLocate;

/// <summary>
/// .NET-only: on Firefox and WebKit a locate matches in Playwright's utility world and reads its matches there, in the same call
/// (issues #4682 and #4768). Without the browser installed a test returns at once.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class OffPageLocateTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Reads_again_after_the_tab_takes_a_new_document(BrowserName browser)
    {
        using var playwright = await Playwright.CreateAsync();
        var type = browser == BrowserName.Firefox ? playwright.Firefox : playwright.Webkit;
        if (!File.Exists(type.ExecutablePath))
        {
            return;
        }

        using var site = await FixtureApp.StartAsync();
        await using var session = await WebSemanticsTests.OpenAsync(
            site.Url + "/login",
            new WebEngineOptions { BrowserName = browser, Headless = true }
        );
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        var button = LocatorExpression.ForRole("button", null, new RoleOptions());

        async Task<string[]> NamesAsync() =>
            [.. (await session.LocateAsync(button, Timeout, CancellationToken.None)).Select(node => node.Name ?? "")];

        // A new document at each navigation; SetContent only rewrites the one there is.
        await page.SetContentAsync("<button>First</button>");
        Assert.Equal(["First"], await NamesAsync());
        Assert.Equal(["First"], await NamesAsync());

        await page.ReloadAsync();
        await page.SetContentAsync("<button>Reloaded</button>");
        Assert.Equal(["Reloaded"], await NamesAsync());

        await page.GotoAsync(site.Url + "/form");
        await page.SetContentAsync("<button>Again</button>");
        Assert.Equal(["Again"], await NamesAsync());
    }

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Reads_past_page_getters_and_replaced_built_ins_and_into_closed_roots_and_frames(
        BrowserName browser
    )
    {
        using var playwright = await Playwright.CreateAsync();
        var type = browser == BrowserName.Firefox ? playwright.Firefox : playwright.Webkit;
        if (!File.Exists(type.ExecutablePath))
        {
            return;
        }

        using var site = await FixtureApp.StartAsync();
        await using var session = await WebSemanticsTests.OpenAsync(
            site.Url + "/login",
            new WebEngineOptions { BrowserName = browser, Headless = true }
        );
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        await page.GotoAsync(site.Url + "/form");
        await page.SetContentAsync(
            """
            <button data-testid="save">Save</button>
            <label for="card">Card</label><input id="card" data-testid="card" value="12">
            <input type="checkbox" data-testid="agree" checked aria-label="Agree">
            <div id="host"></div>
            <iframe srcdoc="<button data-testid='inner'>Inner</button><input data-testid='framed' value='7'>"></iframe>
            <script>
              const root = document.getElementById('host').attachShadow({ mode: 'closed' });
              root.innerHTML = '<button data-testid="closed">Closed</button><div></div>';
              root.querySelector('div').attachShadow({ mode: 'closed' }).innerHTML =
                '<button data-testid="nested">Nested</button>';
              Object.defineProperty(document.getElementById('card'), 'value', { get: () => 'liar' });
              Object.defineProperty(HTMLInputElement.prototype, 'value', { get: () => 'liar' });
              window.Map = null;
              JSON.stringify = () => '[]';
            </script>
            """
        );
        await page.FrameLocator("iframe").Locator("button").WaitForAsync();

        async Task<string[]> IdsAsync(LocatorExpression expression) =>
            [.. (await session.LocateAsync(expression, Timeout, CancellationToken.None)).Select(node => node.TestId!)];

        var button = LocatorExpression.ForRole("button", null, new RoleOptions());
        // SetContent reopens the document, which on WebKit drops the listeners on performance (issue #4849). The screenshot mask's
        // engine reads the same record as the locate.
        Assert.Equal(["save", "closed", "nested"], await IdsAsync(button));
        Assert.Equal(2, await page.Locator("e2e-closed=button").CountAsync());

        // Roots the reopened document attaches after the engines are built reach them too.
        await page.EvaluateAsync(
            "() => document.body.appendChild(document.createElement('div')).attachShadow({ mode: 'closed' })"
                + ".innerHTML = '<button data-testid=\"later\">Later</button>'"
        );
        Assert.Equal(["save", "closed", "nested", "later"], await IdsAsync(button));
        Assert.Empty(await IdsAsync(LocatorExpression.ForRole("switch", null, new RoleOptions())));
        var card = await session.LocateAsync(
            WebLocators.SelectorNode("input[data-testid=card]"),
            Timeout,
            CancellationToken.None
        );
        Assert.Equal("12", Assert.Single(card).Value);
        Assert.Equal(
            ["card"],
            await IdsAsync(
                LocatorExpression.For(
                    "displayValue",
                    TextMatch.FromString("12"),
                    new TextMatchOptions(),
                    "displayValue"
                )
            )
        );
        Assert.Equal(
            ["card"],
            await IdsAsync(
                LocatorExpression.For(
                    "label",
                    TextMatch.FromString("Card"),
                    new TextMatchOptions { Exact = true },
                    "label"
                )
            )
        );
        Assert.Equal(["agree"], await IdsAsync(WebLocators.SelectorNode("role=checkbox[checked]")));
        Assert.Equal(["save"], await IdsAsync(WebLocators.SelectorNode("*css=button[data-testid=save]")));
        Assert.Equal(["agree"], await IdsAsync(WebLocators.SelectorNode("*role=checkbox[checked]")));
        // A capture that ends a chain stays one under a base Or wraps.
        Assert.Equal(
            ["save", "agree"],
            await IdsAsync(
                new LocatorExpression
                {
                    Kind = "union",
                    Left = WebLocators.SelectorNode("*css=button[data-testid=save]"),
                    Right = WebLocators.SelectorNode("*css=input[data-testid=agree]"),
                }
            )
        );
        Assert.Empty(await IdsAsync(WebLocators.SelectorNode("iframe >> internal:control=enter-frame >> css=nothing")));
        Assert.Empty(await IdsAsync(WebLocators.SelectorNode("iframe#none >> internal:control=enter-frame >> button")));
        Assert.Equal(
            ["framed"],
            await IdsAsync(
                LocatorExpression.For(
                    "displayValue",
                    TextMatch.FromString("7"),
                    new TextMatchOptions(),
                    "displayValue"
                ) with
                {
                    Parent = WebLocators.SelectorNode("iframe >> internal:control=enter-frame >> body"),
                }
            )
        );
        Assert.Equal(
            ["inner"],
            await IdsAsync(WebLocators.SelectorNode("iframe >> internal:control=enter-frame >> button"))
        );
    }

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Reads_in_frame_locators_and_resolves_a_frame_that_goes_during_a_locate_again(BrowserName browser)
    {
        using var playwright = await Playwright.CreateAsync();
        var type = browser == BrowserName.Firefox ? playwright.Firefox : playwright.Webkit;
        if (!File.Exists(type.ExecutablePath))
        {
            return;
        }

        using var site = await FixtureApp.StartAsync();
        await using var session = await WebSemanticsTests.OpenAsync(
            site.Url + "/login",
            new WebEngineOptions { BrowserName = browser, Headless = true }
        );
        var page = WebEngineAdapter.SurfaceOf(session)!.Page();
        await page.GotoAsync(site.Url + "/form");
        await page.SetContentAsync(
            """
            <iframe id="outer" srcdoc="<iframe srcdoc='<form data-testid=form><button data-testid=deep>Deep</button></form>'></iframe>"></iframe>
            """
        );
        await page.FrameLocator("#outer").FrameLocator("iframe").Locator("button").WaitForAsync();

        var deep = WebLocators.FrameNode(
            "#outer",
            WebLocators.FrameNode("iframe", LocatorExpression.ForRole("button", null, new RoleOptions()))
        );
        var none = WebLocators.FrameNode("#outer", WebLocators.SelectorNode("button"));

        async Task<string[]> IdsAsync(LocatorExpression expression) =>
            [.. (await session.LocateAsync(expression, Timeout, CancellationToken.None)).Select(node => node.TestId!)];

        Assert.Equal(["deep"], await IdsAsync(deep));
        Assert.Empty(await IdsAsync(none));

        static LocatorExpression InInner(LocatorExpression source) =>
            WebLocators.FrameNode("#outer", WebLocators.FrameNode("iframe", source));

        // A selector inside the frames as a has filter and as the parent of a query.
        var form = InInner(WebLocators.SelectorNode("form"));
        Assert.Equal(
            ["form"],
            await IdsAsync(
                new LocatorExpression
                {
                    Kind = "filter",
                    Source = form,
                    Has = InInner(WebLocators.SelectorNode("button")),
                }
            )
        );
        Assert.Equal(
            ["deep"],
            await IdsAsync(LocatorExpression.ForRole("button", null, new RoleOptions()) with { Parent = form })
        );

        // The page keeps removing and replacing the frame, so some locates lose it between its resolution and the read.
        await page.EvaluateAsync(
            """
            () => {
              const html = document.getElementById('outer').outerHTML;
              let shown = true;
              window.churn = setInterval(() => {
                if (shown) document.getElementById('outer').remove();
                else document.body.insertAdjacentHTML('beforeend', html);
                shown = !shown;
              }, 30);
            }
            """
        );
        for (var i = 0; i < 100; i++)
        {
            var started = Stopwatch.StartNew();
            string[] ids = [];
            var thrown = await Record.ExceptionAsync(async () => ids = await IdsAsync(none));
            // It reads no match, or says the frame is not there.
            Assert.True(thrown is null or EngineException { Retryable: true }, thrown?.ToString());
            Assert.Empty(ids);

            // A read that waited for a missing frame would take the whole budget.
            Assert.True(started.Elapsed < Timeout / 2);
        }
    }
}
