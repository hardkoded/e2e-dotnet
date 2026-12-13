// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.ObservationMetadata;

/// <summary>Upstream's <c>describe.each(browsers)('non-ASCII metadata on $name')</c> of <c>observation-metadata.test.ts</c>.</summary>
[Collection(BrowserCollection.Name)]
public sealed class NonAsciiMetadataOnBrowserTests
{
    [Theory]
    [InlineData(BrowserName.Chromium, "b:")]
    [InlineData(BrowserName.Firefox, "{\"")]
    [InlineData(BrowserName.Webkit, "b:")]
    public async Task Goes_as(BrowserName browser, string sent)
    {
        // Without the browser installed the test returns at once, as upstream's `skipIf` skips it.
        using var playwright = await Playwright.CreateAsync();
        var type = browser switch
        {
            BrowserName.Firefox => playwright.Firefox,
            BrowserName.Webkit => playwright.Webkit,
            _ => playwright.Chromium,
        };
        if (!File.Exists(type.ExecutablePath))
        {
            return;
        }

        var answers = new List<JsonElement>();
        using var site = await TinySite.StartAsync(ObservationMetadataTests.s_page);
        await using var session = await ObservationMetadataTests
            .RecordingEngine(answers, browser)
            .StartAsync(new EngineStartOptions(), CancellationToken.None);
        await session.OpenAsync(site.Url, CancellationToken.None);
        await session.ObserveAsync(CancellationToken.None);

        Assert.Equal(sent, ObservationMetadataTests.Prefix(Assert.Single(answers)));
    }
}
