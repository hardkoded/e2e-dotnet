// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Engine;
using E2E.Internal;
using Microsoft.Playwright;

namespace E2E.Tests.ObservationDepth;

/// <summary>
/// .NET-only: an observation nests an object and an array per level of the tree, past System.Text.Json's default depth of 64
/// (issue #4684). Upstream parses with <c>JSON.parse</c>, which has no depth limit; the port reads at
/// <see cref="JsonDefaults.ObservationDepth"/> and returns the tree of a page nested forty lists deep.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ObservationDepthTests
{
    private const int NestedLists = 40;

    [Fact]
    public void Observation_options_read_past_the_default_depth()
    {
        Assert.True(JsonDefaults.ObservationOptions.MaxDepth > 64);
        Assert.Equal(JsonDefaults.ObservationDepth, JsonDefaults.ObservationOptions.MaxDepth);
    }

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Reads_a_page_nested_forty_lists_deep(BrowserName browser)
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        using var site = await TinySite.StartAsync(DeepListsHtml(NestedLists));
        await using var client = await Launch.LaunchAsync(
            new WebEngineAdapter(new WebEngineOptions { Headless = true, BrowserName = browser }),
            new LaunchOptions { App = new LaunchApp { Url = site.Url } }
        );
        var web = Assert.IsType<WebContext>(client);
        await web.GotoAsync("/");

        var tree = await client.Screen.TreeAsync();

        Assert.Contains("Deepest", tree, StringComparison.Ordinal);
        Assert.Contains("listitem", tree, StringComparison.Ordinal);
    }

    private static string DeepListsHtml(int pairs)
    {
        var html = new StringBuilder("<!doctype html><title>Deep</title><body>");
        for (var index = 0; index < pairs; index++)
        {
            html.Append("<ul><li>");
        }

        html.Append("Deepest");
        for (var index = 0; index < pairs; index++)
        {
            html.Append("</li></ul>");
        }

        return html.Append("</body>").ToString();
    }

    private static async Task<bool> InstalledAsync(BrowserName browser)
    {
        if (browser == BrowserName.Chromium)
        {
            await WebEngineAdapter.EnsureChromiumAsync(headed: false, CancellationToken.None);
            return true;
        }

        using var playwright = await Playwright.CreateAsync();
        var type = browser == BrowserName.Firefox ? playwright.Firefox : playwright.Webkit;
        return File.Exists(type.ExecutablePath);
    }
}
