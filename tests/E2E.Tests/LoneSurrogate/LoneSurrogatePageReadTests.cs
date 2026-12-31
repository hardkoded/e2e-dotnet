// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.LoneSurrogate;

/// <summary>
/// .NET-only: no upstream it. A page's string may hold a lone surrogate, which upstream's <c>JSON.parse</c> reads and
/// <c>System.Text.Json</c> refuses, so the engine reads page answers with a converter of its own. Each browser returns at once
/// without being installed.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class LoneSurrogatePageReadTests
{
    private const string Body =
        "<button></button><input><script>"
        + "const b = document.querySelector('button'); b.textContent = 'a\\ud800'; "
        + "document.querySelector('input').value = 'v\\udc00';</script>";

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Reads_a_locate_whose_strings_hold_a_lone_surrogate(BrowserName browser)
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        using var site = await TinySite.StartAsync(Body);
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = EngineDefinitions.Of(
                    WebEngine.Create(new WebEngineOptions { Headless = true, BrowserName = browser })
                ),
                HookApp = HookApps.At(site.Url),
                Model = new ScriptedModel(_ => ModelResponses.Done("passed", "unused")),
                BaseUrl = site.Url,
                TestTitle = "lone surrogate",
            }
        );
        await session.Screen.NavigateAsync("/");

        Assert.Equal("a\ud800", await session.Screen.GetByRole("button").TextContentAsync());
        Assert.Equal("v\udc00", await session.Screen.GetByRole("textbox").InputValueAsync());
    }

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Observes_a_page_whose_strings_hold_a_lone_surrogate(BrowserName browser)
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        using var site = await TinySite.StartAsync(Body);
        await using var session = await new WebEngineAdapter(
            new WebEngineOptions { Headless = true, BrowserName = browser }
        ).StartAsync(new EngineStartOptions { BaseUrl = site.Url }, CancellationToken.None);
        await session.OpenAsync(site.Url, CancellationToken.None);

        var observation = await session.ObserveAsync(CancellationToken.None);

        Assert.Contains(observation.Roots, node => node.Name == "a\ud800");
    }

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Reads_a_typed_dictionary_key_holding_a_lone_surrogate(BrowserName browser)
    {
        if (!await InstalledAsync(browser))
        {
            return;
        }

        using var site = await TinySite.StartAsync(Body);
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = EngineDefinitions.Of(
                    WebEngine.Create(new WebEngineOptions { Headless = true, BrowserName = browser })
                ),
                HookApp = HookApps.At(site.Url),
                Model = new ScriptedModel(_ => ModelResponses.Done("passed", "unused")),
                BaseUrl = site.Url,
                TestTitle = "lone surrogate",
            }
        );
        await session.Screen.NavigateAsync("/");

        var read = await session
            .Web()
            .EvaluateAsync<Dictionary<string, Dictionary<string, string>>>(
                "() => ({ 'a\\ud800': { '\\udc00': 'b' } })"
            );

        Assert.Equal("b", read!["a\ud800"]["\udc00"]);
    }

    private static async Task<bool> InstalledAsync(BrowserName browser)
    {
        using var playwright = await Playwright.CreateAsync();
        var type = browser switch
        {
            BrowserName.Firefox => playwright.Firefox,
            BrowserName.Webkit => playwright.Webkit,
            _ => playwright.Chromium,
        };
        return File.Exists(type.ExecutablePath);
    }
}
