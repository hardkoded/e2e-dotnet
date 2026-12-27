// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Playwright;
using static E2E.Tests.History.HistoryMoves;

namespace E2E.Tests.History;

/// <summary>
/// .NET-only: Firefox and WebKit run on Playwright, which does not say whether the tab had an entry to move to, so the port probes
/// the page after the move. Upstream reads the history over CDP and has no such <c>it</c>.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class PlaywrightHistoryProbeTests
{
    [Theory]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public Task Back_to_a_document_that_answers_long_after_a_replaceState_is_not_taken_for_a_missing_entry(
        BrowserName name
    ) => WithAttemptAsync(name, async (app, browser, _) =>
        {
            var url = app.Url.TrimEnd('/');
            await browser.RouteAsync("**/form", async route =>
            {
                await Task.Delay(1500);
                await route.FulfillAsync(
                    new RouteFulfillResponse { ContentType = "text/html", Body = "<title>Slow form</title>" }
                );
            });
            await browser.GotoAsync("/form");
            await browser.GotoAsync("/");
            await KeepReplacingStateAsync(browser);
            await browser.BackAsync();
            Assert.Equal("Slow form", await PollAsync(() => browser.TitleAsync(), "Slow form"));
            Assert.Equal(url + "/form", await browser.UrlAsync());
        });

    [Theory]
    [InlineData(BrowserName.Firefox, false)]
    [InlineData(BrowserName.Firefox, true)]
    [InlineData(BrowserName.Webkit, false)]
    [InlineData(BrowserName.Webkit, true)]
    public Task A_move_that_supersedes_a_pending_navigation_fails_when_its_target_gets_no_document(
        BrowserName name,
        bool download
    ) => WithAttemptAsync(name, async (app, browser, _) =>
        {
            var url = app.Url.TrimEnd('/');
            await browser.GotoAsync("/");
            await browser.GotoAsync("/form");
            await browser.BackAsync();
            var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await browser.RouteAsync("**/slow", async route =>
            {
                arrived.TrySetResult();
                await released.Task;
                await route.ContinueAsync();
            });
            await AnswerWithNoDocumentAsync(browser, "**/form", download);
            try
            {
                await InPageAsync(browser, "location.href = '/slow'");
                await arrived.Task.WaitAsync(TimeSpan.FromSeconds(10));
                var error = await FailureOfAsync(() => browser.ForwardAsync());
                Assert.Equal("ACTION_FAILED", error.Code);
                Assert.Contains("net::ERR_ABORTED", error.Message, StringComparison.Ordinal);
                Assert.Equal(url + "/", await browser.UrlAsync());
            }
            finally
            {
                released.TrySetResult();
            }
        });

    private static Task AnswerWithNoDocumentAsync(Browser browser, string pattern, bool download) =>
        browser.RouteAsync(pattern, route => route.FulfillAsync(
                download
                    ? new RouteFulfillResponse
                    {
                        Headers = new Dictionary<string, string>
                        {
                            ["content-disposition"] = "attachment; filename=\"file.csv\"",
                        },
                        Body = "a,b",
                    }
                    : new RouteFulfillResponse { Status = 204 }
            ));
}
