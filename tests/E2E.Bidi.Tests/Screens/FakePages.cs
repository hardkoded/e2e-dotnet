// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Bidi.Install;
using E2E.Engine;
using BrowserName = E2E.Bidi.Install.BrowserName;

namespace E2E.Bidi.Tests.Screens;

/// <summary>
/// .NET-only: the page answers of upstream's <c>withPages(fake)</c> in <c>screens.test.ts</c>, trimmed to what the screens cases here
/// read: a document and a title naming the tab's browsing context, and a document that says it is visible while its tab is the one in
/// front, as in a browser.
/// </summary>
internal static class FakePages
{
    /// <summary>The browsing context a command went to. Upstream's <c>contextOf</c>.</summary>
    internal static string ContextOf(JsonElement parameters)
    {
        if (parameters.TryGetProperty("target", out var target) && target.TryGetProperty("context", out var targeted))
        {
            return targeted.GetString()!;
        }

        foreach (var name in new[] { "context", "rootBrowsingContext", "root" })
        {
            if (parameters.TryGetProperty(name, out var named))
            {
                return named.GetString()!;
            }
        }

        return "";
    }

    internal static string ContextOf(Sent sent) => ContextOf(sent.Params);

    /// <summary>Gives every tab of the fake a page of its own, as upstream's <c>withPages</c>.</summary>
    internal static void WithPages(FakeBrowserSession fake)
    {
        fake.Answer("browsingContext.getTree", parameters =>
            FakeAnswer.Success(
                $$"""{"contexts":[{"context":"{{ContextOf(parameters)}}","url":"http://app/{{ContextOf(parameters)}}","userContext":"uc1","children":[],"clientWindow":"w","parent":null,"originalOpener":null}]}"""
            )
        );
        fake.Answer("script.evaluate", parameters =>
        {
            var context = ContextOf(parameters);
            var expression = parameters.GetProperty("expression").GetString();
            var value =
                expression == "document.visibilityState"
                    ? fake.Front == context
                        ? "visible"
                        : "hidden"
                    : $"title of {context}";
            return FakeAnswer.Success(
                $$"""{"type":"success","result":{"type":"string","value":{{JsonSerializer.Serialize(value)}}},"realm":"r"}"""
            );
        });
        fake.Answer("browsingContext.navigate", parameters =>
            FakeAnswer.Success($$"""{"navigation":null,"url":"http://app/{{ContextOf(parameters)}}"}""")
        );
    }

    /// <summary>What <c>withTwoTabs</c> hands a screens case: the fake, its surface, the second screen, and both tabs' contexts.</summary>
    internal sealed record TwoTabs(
        FakeBrowserSession Fake,
        BidiSurface Surface,
        EngineScreen Second,
        string First,
        string Other
    );

    /// <summary>A Firefox (or Chromium) surface with a shown first tab and a second screen behind it. Upstream's <c>withTwoTabs</c>.</summary>
    internal static async Task<TwoTabs> WithTwoTabsAsync(BrowserName browser = BrowserName.Chromium)
    {
        var fake = await FakeBrowserSession.StartAsync(browser);
        WithPages(fake);
        var surface = await fake.StartedAsync(new BidiOptions { Browser = browser });
        var second = await surface.OpenScreenAsync(FakeBrowserSession.Operation());
        return new TwoTabs(fake, surface, second, surface.OpenTabs()[0].Context, surface.OpenTabs()[1].Context);
    }
}
