// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.BrowserInfo;

/// <summary>
/// <c>describe('what a handle adds to context')</c> of upstream's <c>browser-info.test.ts</c>. Partial: upstream reads the members, the metadata, and the alias
/// off <c>handle.extend()</c>, and compares the matcher sets of <c>expect(context)</c> and <c>expect(browser)</c>. C# has no <c>extend</c>: the same three are read
/// off the <see cref="WebContext"/> of a real web attempt, and the matchers of <c>Expect.That(context)</c> and <c>Expect.That(context.Browser)</c> are the same
/// type over the same browser. .NET-only rows: it runs on the in-tree engine handle and on the contract-v2 web engine.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class WhatAHandleAddsToContextTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Partial_Puts_the_browser_members_on_context_flat_names_the_browser_in_metadata_and_keeps_browser_as_the_deprecated_alias(
        bool contractV2
    )
    {
        using var site = await FixtureApp.StartAsync();
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                EngineHandle = contractV2 ? null : EngineHandleAdapter.ToHandle(new WebEngineAdapter(headless: true)),
                Definition = contractV2
                    ? WebDefinition.DefineWebEngine(new WebEngineOptions { Headless = true }).AsDefinition()
                    : null,
                Model = new ScriptedModel(_ => ModelResponses.Done("passed", "unused")),
                BaseUrl = site.Url,
                TestTitle = "what a handle adds to context",
                ActionTimeout = TimeSpan.FromSeconds(5),
                AssertionTimeout = TimeSpan.FromSeconds(4),
                TestTimeout = TimeSpan.FromSeconds(30),
            }
        );

        var context = Assert.IsType<WebContext>(session.Context.Context);
        Assert.Equal("web", context.Platform);

        // Flat members: goto and cookies are on the context itself, and the browser's own name and version are not.
        var members = typeof(WebContext).GetMethods().Select(method => method.Name).ToHashSet();
        Assert.Contains("GotoAsync", members);
        Assert.Contains("CookiesAsync", members);
        Assert.Null(typeof(WebContext).GetProperty("Version"));

        var browser = session.BrowserCore;
        var metadata = Assert.IsType<WebMetadata>(context.Metadata);
        Assert.Equal(new WebMetadata(browser.Name, browser.Version), metadata);
        Assert.Equal(BrowserName.Chromium, context.Browser.Name);

        // Expect.That(context) and Expect.That(browser) reach the same matchers.
        Assert.Equal(Expect.That(browser).GetType(), Expect.That(context).GetType());
    }
}
