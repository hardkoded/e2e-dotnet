// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.KeptBuiltins;

/// <summary>
/// .NET-only, for the built-ins the web engine keeps on Firefox and WebKit, where upstream reads from an isolated world
/// (e2e-inc/e2e#4280). Without Playwright's build a test returns at once.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class KeptBuiltinsTests
{
    private const string Page = """
        <!doctype html><title>Orders</title>
        <script>
          window.Map = window.Set = window.WeakMap = window.WeakRef = window.Element = 1;
          [].__proto__.toJSON = function () { return 'replaced'; };
          JSON.stringify = function () { return '{}'; };
        </script>
        <h1>Orders</h1>
        <label>Name <input id="name"></label>
        <input type="checkbox" aria-label="Agree">
        <button onclick="greeting.textContent = 'Hello ' + document.getElementById('name').value">Greet</button>
        <p id="greeting"></p>
        <iframe srcdoc="<script>window.Map = 1;</script><button>Framed</button>"></iframe>
        """;

    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Locates_acts_and_observes_on_a_page_that_replaced_built_ins(BrowserName browser)
    {
        using (var playwright = await Microsoft.Playwright.Playwright.CreateAsync())
        {
            var type = browser == BrowserName.Firefox ? playwright.Firefox : playwright.Webkit;
            if (!File.Exists(type.ExecutablePath))
            {
                return;
            }
        }

        using var site = await TinySite.StartAsync(context => TinySite.RespondAsync(context, Page));
        await using var client = await Launch.LaunchAsync(
            new WebEngineAdapter(new WebEngineOptions { Headless = true, BrowserName = browser }),
            new LaunchOptions { App = new LaunchApp { Url = site.Url } }
        );
        var screen = client.Screen;
        var web = Assert.IsType<WebContext>(client);
        await web.GotoAsync("/");

        await screen.GetByLabel("Name").FillAsync("Ada");
        await screen.GetByRole("checkbox", new() { Name = "Agree" }).CheckAsync();
        await screen.GetByRole("button", new() { Name = "Greet" }).ClickAsync();
        await Expect.That(screen.GetByText("Hello Ada")).ToBeVisibleAsync();
        Assert.Equal(1, await web.Locator("iframe >> internal:control=enter-frame >> button").CountAsync());
        var tree = await screen.TreeAsync();
        Assert.Contains("button \"Framed\"", tree, StringComparison.Ordinal);
        Assert.Contains("checkbox \"Agree\"", tree, StringComparison.Ordinal);
    }
}
