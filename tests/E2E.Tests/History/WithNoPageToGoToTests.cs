// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Tests.History.HistoryMoves;

namespace E2E.Tests.History;

/// <summary><c>describe('with no page to go to')</c>, inside <c>describe('history moves')</c> of upstream's <c>history.test.ts</c>, on each browser the port drives.</summary>
[Collection(BrowserCollection.Name)]
public sealed class WithNoPageToGoToTests
{
    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public Task Back_on_the_first_entry_of_a_fresh_tab_fails_and_leaves_the_URL(BrowserName name) =>
        WithAttemptAsync(name, async (app, browser, _) =>
        {
            var first = await AtFirstEntryAsync(browser);
            AssertNoPage(await FailureOfAsync(() => browser.BackAsync()), "back");
            Assert.Equal(first, await browser.UrlAsync());
        });

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public Task Screen_back_on_the_first_entry_of_a_fresh_tab_fails_and_leaves_the_URL(BrowserName name) =>
        WithAttemptAsync(name, async (app, browser, session) =>
        {
            var first = await AtFirstEntryAsync(browser);
            AssertNoPage(await FailureOfAsync(() => session.BackAsync(Operation, CancellationToken.None)), "back");
            Assert.Equal(first, await browser.UrlAsync());
        });

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public Task Forward_at_the_end_of_history_after_goto_fails_and_leaves_the_URL(BrowserName name) =>
        WithAttemptAsync(name, async (app, browser, _) =>
        {
            var url = app.Url.TrimEnd('/');
            await browser.GotoAsync("/");
            await browser.GotoAsync("/form");
            AssertNoPage(await FailureOfAsync(() => browser.ForwardAsync()), "forward");
            Assert.Equal(url + "/form", await browser.UrlAsync());
        });

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public Task Forward_after_pushState_fails_and_leaves_the_pushed_URL(BrowserName name) =>
        WithAttemptAsync(name, async (app, browser, _) =>
        {
            var url = app.Url.TrimEnd('/');
            await browser.GotoAsync("/");
            await InPageAsync(browser, "history.pushState({}, '', '/next')");
            AssertNoPage(await FailureOfAsync(() => browser.ForwardAsync()), "forward");
            Assert.Equal(url + "/next", await browser.UrlAsync());
        });

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public Task Back_in_a_tab_a_target_blank_link_opened_fails_and_leaves_the_URL(BrowserName name) =>
        WithAttemptAsync(name, async (app, browser, session) =>
        {
            var url = app.Url.TrimEnd('/');
            await browser.GotoAsync("/");
            await FocusOpenedAsync(session, () =>
                InPageAsync(
                    browser,
                    "Object.assign(document.body.appendChild(document.createElement('a')), { href: '/form', target: '_blank' }).click()"
                )
            );
            AssertNoPage(await FailureOfAsync(() => browser.BackAsync()), "back");
            Assert.Equal(url + "/form", await browser.UrlAsync());
        });

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public Task Back_in_a_tab_window_open_url_opened_fails_and_leaves_the_URL(BrowserName name) =>
        WithAttemptAsync(name, async (app, browser, session) =>
        {
            var url = app.Url.TrimEnd('/');
            await browser.GotoAsync("/");
            await FocusOpenedAsync(session, () => InPageAsync(browser, "window.open('/form')"));
            AssertNoPage(await FailureOfAsync(() => browser.BackAsync()), "back");
            Assert.Equal(url + "/form", await browser.UrlAsync());
        });

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public Task Forward_fails_every_time_while_the_page_keeps_calling_replaceState(BrowserName name) =>
        WithAttemptAsync(name, async (app, browser, _) =>
        {
            var url = app.Url.TrimEnd('/');
            await browser.GotoAsync("/");
            await KeepReplacingStateAsync(browser);
            for (var round = 0; round < 50; round += 1)
            {
                AssertNoPage(await FailureOfAsync(() => browser.ForwardAsync()), "forward");
            }
            Assert.Equal(url + "/", await browser.UrlAsync());
        });

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public Task Forward_fails_every_time_while_the_page_keeps_calling_pushState(BrowserName name) =>
        WithAttemptAsync(name, async (app, browser, _) =>
        {
            await browser.GotoAsync("/");
            await InPageAsync(
                browser,
                "let count = 0; setInterval(() => history.pushState({}, '', '/pushed-' + (count += 1)), 1)"
            );
            for (var round = 0; round < 50; round += 1)
            {
                AssertNoPage(await FailureOfAsync(() => browser.ForwardAsync()), "forward");
            }
        });
}
