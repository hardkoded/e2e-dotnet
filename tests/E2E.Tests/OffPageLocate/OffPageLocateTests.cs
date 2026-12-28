// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.OffPageLocate;

/// <summary>
/// .NET-only: on Firefox and WebKit a locate matches in Playwright's utility world and reads through a reader installed once in the
/// frame's document (issue #4682). Without the browser installed a test returns at once.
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
}
