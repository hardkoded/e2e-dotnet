// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.KeyboardShadowFocus;

/// <summary>
/// Upstream's <c>describe('an iframe editor in $name')</c>: typing reaches the editable body of a frame once it has focus. Runs on Chromium
/// only, the one browser the port installs.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class AnIframeEditorTests
{
    private const string Editor = """<iframe srcdoc="<body contenteditable></body>"></iframe>""";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task Types_into_the_editable_body_of_the_frame_once_it_focuses_it()
    {
        var (session, page) = await ShadowFocusPage.OpenAsync();
        await using (session)
        {
            await page.SetContentAsync(Editor);
            var body = Assert.Single(
                await session.LocateAsync(
                    WebLocators.FrameNode("iframe", WebLocators.SelectorNode("body")),
                    Timeout,
                    CancellationToken.None
                )
            );
            await session.PerformAsync(body, new LocatorAction.Focus(), CancellationToken.None);
            await session.ObserveAsync(CancellationToken.None);
            await session.TypeTextAsync("Hi", replace: false, CancellationToken.None);
            Assert.Equal("Hi", await ContentAsync(page));
        }
    }

    [Fact]
    public async Task Refuses_typing_while_focus_is_outside_the_frame_of_the_editor()
    {
        var (session, page) = await ShadowFocusPage.OpenAsync();
        await using (session)
        {
            await page.SetContentAsync("""<button id="stop">Stop</button>""" + Editor);
            var stop = Assert.Single(
                await session.LocateAsync(WebLocators.SelectorNode("#stop"), Timeout, CancellationToken.None)
            );
            await session.PerformAsync(stop, new LocatorAction.Focus(), CancellationToken.None);
            await session.ObserveAsync(CancellationToken.None);
            var error = await Assert.ThrowsAsync<EngineException>(() =>
                session.TypeTextAsync("lost", replace: false, CancellationToken.None)
            );
            Assert.Equal("NOT_ACTIONABLE", error.Code);
            Assert.Equal("", await ContentAsync(page));
        }
    }

    private static Task<string?> ContentAsync(Microsoft.Playwright.IPage page) =>
        page.EvaluateAsync<string?>("() => document.querySelector('iframe').contentDocument.body.textContent");
}
