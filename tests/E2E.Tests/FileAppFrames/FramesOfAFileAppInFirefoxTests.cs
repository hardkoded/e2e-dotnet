// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.FileAppFrames;

/// <summary>
/// <c>describe.skipIf(!existsSync(firefox.executablePath()))('frames of a file app in Firefox')</c> of upstream's
/// <c>packages/web/tests/integration/file-app-frames.test.ts</c>. Without Firefox installed the test returns at once, as upstream's
/// <c>skipIf</c> skips it.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class FramesOfAFileAppInFirefoxTests : IDisposable
{
    private readonly FileAppFramesFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task Leaves_out_a_frame_on_another_local_file_that_renames_itself_the_app_page()
    {
        using var playwright = await Playwright.CreateAsync();
        if (!File.Exists(playwright.Firefox.ExecutablePath))
        {
            return;
        }

        var (session, page) = await _fixture.StartAsync(browser: BrowserName.Firefox);
        await page.GotoAsync(_fixture.AppUrl, new PageGotoOptions { WaitUntil = WaitUntilState.Load });
        await page.EvaluateAsync(
            """
            (src) => new Promise((resolve) => {
              const frame = document.createElement('iframe');
              frame.addEventListener('load', () => resolve(), { once: true });
              frame.src = src;
              document.body.append(frame);
            })
            """,
            "../renamed.html"
        );
        // Firefox lets a local file take another file's URL with `history.replaceState`.
        Assert.Equal(_fixture.AppUrl, page.Frames[^1].Url);

        var seen = await FileAppFramesFixture.ObserveAsync(session);

        Assert.Contains("inline content", seen.Tree);
        Assert.DoesNotContain("renamed page", seen.Tree);
        Assert.DoesNotContain(FileAppFramesFixture.Secret, seen.Tree);
    }
}
