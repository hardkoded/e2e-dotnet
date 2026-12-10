// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.FileAppFrames;

/// <summary>
/// Upstream's <c>describe('frames of a file app')</c> (<c>packages/web/tests/integration/file-app-frames.test.ts</c>, tester-army/e2e at
/// <c>9dbe1d5</c>): a file app's observation admits a child frame only while its document is blank, <c>srcdoc</c>, or the app's page again
/// (written by it), and holds that bound for the document the reader walked, not the URL the frame showed before the read.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class FramesOfAFileAppTests : IDisposable
{
    private readonly FileAppFramesFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task Reads_its_own_frames_and_leaves_a_frame_on_another_local_file_a_boundary()
    {
        var (session, _) = await _fixture.OpenFileAppAsync();

        var seen = await FileAppFramesFixture.ObserveAsync(session);

        Assert.Contains("inline content", seen.Tree);
        // `document.open()` gives the blank frame the app page's own URL.
        Assert.Contains("written content", seen.Tree);
        Assert.DoesNotContain(FileAppFramesFixture.Secret, seen.Tree);
        Assert.DoesNotContain("outside page", seen.Tree);
        Assert.False(seen.Truncated);
    }

    [Theory]
    [InlineData("a fragment", "#details")]
    [InlineData("another query", "?tab=2")]
    public async Task Reads_a_frame_the_page_wrote_after_the_page_moved_to(string moved, string move)
    {
        Assert.NotEmpty(moved);
        var (session, page) = await _fixture.OpenFileAppAsync();
        await page.EvaluateAsync("(url) => history.replaceState(null, '', url)", move);

        var seen = await FileAppFramesFixture.ObserveAsync(session);

        // The written frame keeps the URL it was written at: the same file.
        Assert.Contains("written content", seen.Tree);
    }

    [Fact]
    public async Task Leaves_out_a_frame_that_was_blank_when_checked_and_on_another_local_file_when_read()
    {
        var (session, page) = await _fixture.OpenFileAppAsync();
        var before = await FileAppFramesFixture.ObserveAsync(session);
        // The window a page that keeps re-pointing a blank frame at a local file races for.
        _fixture.Show(page.Frames[1], () => "about:blank");

        var after = await FileAppFramesFixture.ObserveAsync(session);

        Assert.Contains("inline content", after.Tree);
        Assert.Contains("written content", after.Tree);
        Assert.DoesNotContain(FileAppFramesFixture.Secret, after.Tree);
        // Left out as a boundary, not as a failed read, and none of its nodes published.
        Assert.False(after.Truncated);
        Assert.Equal(before.Refs, after.Refs);
    }

    // The app page's own URL is what Firefox shows for a file that renamed itself with `history.replaceState`; a frame the browser shows at
    // a file is never read, even at the main document's.
    [Theory]
    [InlineData("its own file")]
    [InlineData("the app page's file")]
    public async Task Leaves_out_a_frame_the_browser_shows_at_after_the_read_whatever_its_document_says(string file)
    {
        var (session, page) = await _fixture.OpenFileAppAsync();
        var outside = page.Frames[4];
        var shown = file == "its own file" ? _fixture.OutsideUrl : _fixture.AppUrl;
        // Blank to the checks before the read; from the read on, the frame names itself blank while the browser shows a file.
        _fixture.Forge(outside, "about:blank");
        _fixture.Show(outside, () => _fixture.Forged(outside) ? shown : "about:blank");

        var seen = await FileAppFramesFixture.ObserveAsync(session);

        Assert.True(_fixture.Forged(outside));
        Assert.Contains("inline content", seen.Tree);
        Assert.DoesNotContain("outside page", seen.Tree);
        Assert.False(seen.Truncated);
    }

    [Fact]
    public async Task Reads_a_page_the_app_wrote_into_a_new_window_without_the_local_file_it_frames()
    {
        var (session, page) = await _fixture.OpenFileAppAsync();
        var popup = await page.RunAndWaitForPopupAsync(() =>
            page.EvaluateAsync(
                """
                () => {
                  const written = window.open('');
                  written.document.write('<p>popup content</p><iframe title="local" src="../secret.txt"></iframe>');
                  written.document.close();
                }
                """
            )
        );
        await popup.WaitForLoadStateAsync(LoadState.Load);
        await session.SwitchTabAsync(1, OperationContext.Test, CancellationToken.None);

        var seen = await FileAppFramesFixture.ObserveAsync(session);

        Assert.Contains("popup content", seen.Tree);
        Assert.DoesNotContain(FileAppFramesFixture.Secret, seen.Tree);
        // The browser shows `about:blank`; the written document is the app page's.
        Assert.Equal(_fixture.AppUrl, seen.Location);
    }

    [Fact]
    public async Task Names_the_file_it_read_when_the_browser_shows_a_blank_page_after_the_read()
    {
        var (session, page) = await _fixture.StartAsync();
        await page.GotoAsync(_fixture.SecretUrl, new PageGotoOptions { WaitUntil = WaitUntilState.Load });
        _fixture.Show(page.MainFrame, () => "about:blank");

        var seen = await FileAppFramesFixture.ObserveAsync(session);

        // The location names the file whose text was read, so the harness withholds it.
        Assert.Contains(FileAppFramesFixture.Secret, seen.Tree);
        Assert.Equal(_fixture.SecretUrl, seen.Location);
    }

    [Fact]
    public async Task Keeps_no_read_of_a_file_when_the_browser_shows_another_file_after_the_read()
    {
        var (session, page) = await _fixture.StartAsync();
        await page.GotoAsync(_fixture.SecretUrl, new PageGotoOptions { WaitUntil = WaitUntilState.Load });
        _fixture.Show(page.MainFrame, () => _fixture.AppUrl);

        var stale = await Assert.ThrowsAsync<EngineException>(() => FileAppFramesFixture.ObserveAsync(session));

        Assert.Equal(EngineErrorCodes.NodeStale, stale.Code);
        Assert.True(stale.Retryable);
    }

    [Fact]
    public async Task Takes_the_location_from_the_browser_when_the_page_names_another()
    {
        var (session, page) = await _fixture.StartAsync();
        await page.GotoAsync(_fixture.OutsideUrl, new PageGotoOptions { WaitUntil = WaitUntilState.Load });
        _fixture.Forge(page.MainFrame, "about:blank");

        var seen = await FileAppFramesFixture.ObserveAsync(session);

        Assert.True(_fixture.Forged(page.MainFrame));
        Assert.Equal(_fixture.OutsideUrl, seen.Location);
    }

    [Fact]
    public async Task Admits_no_frame_at_a_URL_the_page_names_for_itself()
    {
        var (session, page) = await _fixture.OpenFileAppAsync();
        const string embedded = "data:text/html,<p>embedded page</p>";
        _fixture.Forge(page.MainFrame, embedded);
        await page.EvaluateAsync(
            """
            (src) => new Promise((resolve) => {
              const frame = document.createElement('iframe');
              frame.addEventListener('load', () => resolve(), { once: true });
              frame.src = src;
              document.body.append(frame);
            })
            """,
            embedded
        );

        var seen = await FileAppFramesFixture.ObserveAsync(session);

        Assert.True(_fixture.Forged(page.MainFrame));
        Assert.Contains("inline content", seen.Tree);
        Assert.DoesNotContain("embedded page", seen.Tree);
        Assert.Equal(_fixture.AppUrl, seen.Location);
    }

    [Fact]
    public async Task Takes_no_file_location_from_a_page_on_a_site()
    {
        var (session, page) = await _fixture.StartAsync("https://app.test/");
        await page.RouteAsync("https://app.test/", route =>
            route.FulfillAsync(new RouteFulfillOptions { ContentType = "text/html", Body = "<p>site page</p>" })
        );
        await page.GotoAsync("https://app.test/", new PageGotoOptions { WaitUntil = WaitUntilState.Load });
        _fixture.Forge(page.MainFrame, _fixture.SecretUrl);

        var seen = await FileAppFramesFixture.ObserveAsync(session);

        Assert.True(_fixture.Forged(page.MainFrame));
        Assert.Equal("https://app.test/", seen.Location);
    }

    [Fact]
    public async Task Reads_no_frame_at_an_off_site_pages_own_URL_on_a_target_with_a_site()
    {
        var (session, page) = await _fixture.StartAsync("https://app.test/");
        await page.RouteAsync("https://other.test/", route =>
            route.FulfillAsync(
                new RouteFulfillOptions
                {
                    ContentType = "text/html",
                    Body = "<p>other page</p><iframe title=\"framed\" src=\"https://other.test/framed\"></iframe>",
                }
            )
        );
        await page.RouteAsync("https://other.test/framed", route =>
            route.FulfillAsync(new RouteFulfillOptions { ContentType = "text/html", Body = "<p>framed page</p>" })
        );
        await page.GotoAsync("https://other.test/", new PageGotoOptions { WaitUntil = WaitUntilState.Load });
        // The frame shows, and its read names, the off-site page's own URL.
        var framed = page.Frames[1];
        _fixture.Forge(framed, "https://other.test/");
        _fixture.Show(framed, () => "https://other.test/");

        var seen = await FileAppFramesFixture.ObserveAsync(session);

        Assert.Contains("other page", seen.Tree);
        Assert.DoesNotContain("framed page", seen.Tree);
    }
}
