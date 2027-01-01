// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Engine;
using Microsoft.Playwright;
using static E2E.Tests.History.HistoryMoves;

namespace E2E.Tests.History;

/// <summary><c>describe('to a page the tab has')</c>, inside <c>describe('history moves')</c> of upstream's <c>history.test.ts</c>, on Chromium, and on Firefox and WebKit where the port moves the history through Playwright. Firefox keeps no <c>about:blank</c> behind the first page of a new tab.</summary>
[Collection(BrowserCollection.Name)]
public sealed class ToAPageTheTabHasTests
{
    [Fact]
    public Task Navigate_to_a_fragment_of_the_current_page_supersedes_a_pending_slow_navigation_and_lands_on_the_fragment() =>
        WithAttemptAsync(
            async (app, browser, session) =>
            {
                await session.OpenAsync(app.Url, OperationContext.Test, CancellationToken.None);
                var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                await browser.RouteAsync("**/slow", async route =>
                {
                    arrived.TrySetResult();
                    await released.Task;
                    await route.ContinueAsync();
                });
                try
                {
                    await InPageAsync(browser, "location.href = '/slow'");
                    await arrived.Task.WaitAsync(TimeSpan.FromSeconds(10));
                    await session.OpenAsync(app.Url + "#settings", OperationContext.Test, CancellationToken.None);
                    Assert.Equal(app.Url + "#settings", await browser.UrlAsync());
                }
                finally
                {
                    released.TrySetResult();
                }
            }
        );

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Webkit)]
    public Task Back_from_the_first_page_a_fresh_tab_loads_goes_to_the_about_blank_it_started_on(BrowserName name) =>
        WithAttemptAsync(name, async (app, browser, _) =>
        {
            var url = app.Url.TrimEnd('/');
            await browser.GotoAsync("/");
            await browser.BackAsync();
            Assert.Equal("about:blank", await browser.UrlAsync());
            await browser.ForwardAsync();
            Assert.Equal(url + "/", await browser.UrlAsync());
        });

    [Fact]
    public Task Back_and_forward_land_on_the_previous_and_next_document() =>
        WithAttemptAsync(
            async (app, browser, session) =>
            {
                var url = app.Url.TrimEnd('/');
                await browser.GotoAsync("/");
                await browser.GotoAsync("/form");
                await browser.BackAsync();
                Assert.Equal(url + "/", await browser.UrlAsync());
                await browser.ForwardAsync();
                Assert.Equal(url + "/form", await browser.UrlAsync());
                await session.BackAsync(Operation, CancellationToken.None);
                Assert.Equal(url + "/", await browser.UrlAsync());
            }
        );

    [Fact]
    public Task Back_and_forward_land_on_entries_pushState_added() =>
        WithAttemptAsync(
            async (app, browser, _) =>
            {
                var url = app.Url.TrimEnd('/');
                await browser.GotoAsync("/");
                await InPageAsync(browser, "history.pushState({}, '', '/next')");
                await browser.BackAsync();
                Assert.Equal(url + "/", await browser.UrlAsync());
                await browser.ForwardAsync();
                Assert.Equal(url + "/next", await browser.UrlAsync());
            }
        );

    [Fact]
    public Task Back_to_the_entry_before_a_pushState_waits_for_the_load_the_page_still_owes() =>
        WithAttemptAsync(
            async (app, browser, session) =>
            {
                var url = app.Url.TrimEnd('/');
                var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                await browser.RouteAsync("/gallery", route =>
                    route.FulfillAsync(
                        new RouteFulfillResponse { ContentType = "text/html", Body = "<img src=\"/cover.svg\">" }
                    )
                );
                await browser.RouteAsync("/cover.svg", async route =>
                {
                    await released.Task;
                    await route.FulfillAsync(
                        new RouteFulfillResponse
                        {
                            ContentType = "image/svg+xml",
                            Body = "<svg xmlns=\"http://www.w3.org/2000/svg\"/>",
                        }
                    );
                });
                try
                {
                    await session.OpenAsync(
                        "/gallery",
                        Operation,
                        GotoWaitUntil.DomContentLoaded,
                        CancellationToken.None
                    );
                    await InPageAsync(browser, "history.pushState({}, '', '/gallery?photo=1')");
                    var error = await FailureOfAsync(() =>
                        session.BackAsync(
                            OperationContext.Test with
                            {
                                Timeout = TimeSpan.FromSeconds(2),
                            },
                            CancellationToken.None
                        )
                    );
                    Assert.Equal("OPERATION_TIMEOUT", error.Code);
                    Assert.Equal(url + "/gallery", await browser.UrlAsync());
                }
                finally
                {
                    released.TrySetResult();
                    await browser.UnrouteAllAsync();
                }
            }
        );

    [Fact]
    public Task Back_and_forward_land_on_an_entry_pushState_added_at_the_same_URL() =>
        WithAttemptAsync(
            async (app, browser, _) =>
            {
                var url = app.Url.TrimEnd('/');
                await browser.GotoAsync("/");
                await InPageAsync(browser, "history.pushState({ copy: true }, '', location.href)");
                await browser.BackAsync();
                Assert.Null(await browser.EvaluateAsync<Dictionary<string, bool>?>("() => history.state"));
                await browser.ForwardAsync();
                Assert.Equal(
                    new Dictionary<string, bool> { ["copy"] = true },
                    await browser.EvaluateAsync<Dictionary<string, bool>>("() => history.state")
                );
                Assert.Equal(url + "/", await browser.UrlAsync());
            }
        );

    [Fact]
    public Task Back_and_forward_land_on_fragment_entries() =>
        WithAttemptAsync(
            async (app, browser, _) =>
            {
                var url = app.Url.TrimEnd('/');
                await browser.GotoAsync("/");
                await InPageAsync(browser, "location.hash = 'section'");
                await browser.BackAsync();
                Assert.Equal(url + "/", await browser.UrlAsync());
                await browser.ForwardAsync();
                Assert.Equal(url + "/#section", await browser.UrlAsync());
            }
        );

    [Fact]
    public Task Back_and_forward_that_move_only_an_iframe_wait_for_that_iframe_to_load_while_other_frames_commit_and_replace_state() =>
        WithAttemptAsync(
            async (app, browser, _) =>
            {
                await browser.RouteAsync(new Regex(@"/(form|login)$"), async route =>
                {
                    await Task.Delay(300);
                    await route.FulfillAsync(
                        new RouteFulfillResponse
                        {
                            ContentType = "text/html",
                            Body =
                                "<script>setInterval(() => history.replaceState(null, ''), 16)</script><img src=\"/late-font?ms=300\">",
                        }
                    );
                });
                // The image that keeps each iframe document loading after it commits, until the gate opens.
                var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var requested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                gate.SetResult();
                await browser.RouteAsync("**/late-font*", async route =>
                {
                    requested.TrySetResult();
                    await gate.Task;
                    await route.FulfillAsync(new RouteFulfillResponse { ContentType = "image/png", Body = "" });
                });
                await browser.GotoAsync("/");
                await browser.EvaluateAsync<JsonElement?>(
                    """
                    () => new Promise((resolve) => {
                      const frame = document.createElement('iframe');
                      frame.id = 'moving';
                      frame.src = '/form';
                      frame.addEventListener('load', () => {
                        frame.addEventListener('load', () => resolve(true), { once: true });
                        setTimeout(() => frame.contentWindow.location.assign('/login'), 0);
                      }, { once: true });
                      document.body.append(frame);
                    })
                    """
                );
                await InPageAsync(
                    browser,
                    "setInterval(() => document.body.append(Object.assign(document.createElement('iframe'), { src: '/fresh' })), 20)"
                );
                Task<string?> FrameStateAsync() =>
                    browser.EvaluateAsync<string?>(
                        "() => { const frame = document.getElementById('moving').contentWindow; return frame === null ? null : `${frame.location.pathname} ${frame.document.readyState}`; }"
                    );
                async Task MoveAsync(Func<Task> move)
                {
                    gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    requested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    var moving = move();
                    await requested.Task.WaitAsync(TimeSpan.FromSeconds(10));
                    await Task.Delay(500);
                    Assert.False(moving.IsCompleted, "the move ended while the iframe was still loading");
                    gate.SetResult();
                    await moving;
                }

                await MoveAsync(() => browser.BackAsync());
                Assert.Equal("/form complete", await FrameStateAsync());
                await MoveAsync(() => browser.ForwardAsync());
                Assert.Equal("/login complete", await FrameStateAsync());
                Assert.Equal(app.Url.TrimEnd('/') + "/", await browser.UrlAsync());
            }
        );

    [Fact]
    public async Task Back_lands_on_the_page_a_redirect_led_to()
    {
        var redirects = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
        using var app = await FixtureApp.StartAsync(redirects);
        await WithAttemptAsync(app, async (app, browser, _) =>
        {
            var url = app.Url.TrimEnd('/');
            redirects["/moved"] = "/form";
            await browser.GotoAsync("/moved");
            await browser.GotoAsync("/");
            await browser.BackAsync();
            Assert.Equal(url + "/form", await browser.UrlAsync());
        });
    }

    [Fact]
    public Task Back_to_an_entry_whose_popstate_handler_redirects_passes_and_ends_on_the_redirect() =>
        WithAttemptAsync(
            async (app, browser, _) =>
            {
                var url = app.Url.TrimEnd('/');
                await browser.GotoAsync("/");
                await InPageAsync(
                    browser,
                    "history.pushState({}, '', '/next'); addEventListener('popstate', () => location.replace('/form'))"
                );
                await browser.BackAsync();
                Assert.Equal(url + "/form", await PollAsync(() => browser.UrlAsync(), url + "/form"));
            }
        );

    [Fact]
    public Task Back_to_an_entry_whose_popstate_handler_pushes_a_new_entry_passes_and_ends_on_the_pushed_entry() =>
        WithAttemptAsync(
            async (app, browser, session) =>
            {
                var url = app.Url.TrimEnd('/');
                await browser.GotoAsync("/");
                await InPageAsync(
                    browser,
                    "history.pushState({}, '', '/next'); addEventListener('popstate', () => history.pushState({}, '', '#redirect'))"
                );
                await session.BackAsync(
                    OperationContext.Test with
                    {
                        Timeout = TimeSpan.FromSeconds(5),
                    },
                    CancellationToken.None
                );
                Assert.Equal(url + "/#redirect", await PollAsync(() => browser.UrlAsync(), url + "/#redirect"));
            }
        );

    [Fact]
    public Task Back_and_forward_between_entries_of_one_document_pass_every_time_while_the_page_keeps_calling_replaceState() =>
        WithAttemptAsync(
            async (app, browser, _) =>
            {
                var url = app.Url.TrimEnd('/');
                await browser.GotoAsync("/");
                await InPageAsync(browser, "history.pushState({}, '', '/next')");
                await KeepReplacingStateAsync(browser);
                for (var round = 0; round < 10; round += 1)
                {
                    await browser.BackAsync();
                    Assert.Equal(url + "/", await PollAsync(() => browser.UrlAsync(), url + "/"));
                    await browser.ForwardAsync();
                    Assert.Equal(url + "/next", await PollAsync(() => browser.UrlAsync(), url + "/next"));
                }
            }
        );

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public Task Back_to_another_document_that_answers_slowly_passes_while_the_page_keeps_calling_replaceState(
        BrowserName name
    ) => WithAttemptAsync(name, async (app, browser, _) =>
        {
            var url = app.Url.TrimEnd('/');
            await browser.RouteAsync("**/form", async route =>
            {
                await Task.Delay(80);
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
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public Task Forward_supersedes_a_pending_slow_navigation(BrowserName name) =>
        WithAttemptAsync(name, async (app, browser, _) =>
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
            try
            {
                await InPageAsync(browser, "location.href = '/slow'");
                await arrived.Task.WaitAsync(TimeSpan.FromSeconds(10));
                await browser.ForwardAsync();
                Assert.Equal(url + "/form", await PollAsync(() => browser.UrlAsync(), url + "/form"));
            }
            finally
            {
                released.TrySetResult();
            }
        });

    [Fact]
    public Task Back_with_a_budget_too_small_to_finish_fails_with_OPERATION_TIMEOUT() =>
        WithAttemptAsync(
            async (app, browser, session) =>
            {
                await browser.GotoAsync("/");
                await browser.GotoAsync("/form");
                var error = await FailureOfAsync(() =>
                    session.BackAsync(
                        OperationContext.Test with
                        {
                            Timeout = TimeSpan.FromMilliseconds(1),
                        },
                        CancellationToken.None
                    )
                );
                Assert.Equal("OPERATION_TIMEOUT", error.Code);
            }
        );

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public Task Back_and_forward_to_an_entry_that_now_answers_204_or_a_download_fail_at_once_and_stay(
        BrowserName name
    ) => WithAttemptAsync(name, async (app, browser, session) =>
        {
            var url = app.Url.TrimEnd('/');
            await browser.GotoAsync("/values");
            await browser.GotoAsync("/form");
            await browser.GotoAsync("/login");
            await browser.BackAsync();
            await browser.RouteAsync("**/values", route =>
                route.FulfillAsync(new RouteFulfillResponse { Status = 204 })
            );
            await browser.RouteAsync("**/login", route => route.FulfillAsync(
                    new RouteFulfillResponse
                    {
                        Headers = new Dictionary<string, string>
                        {
                            ["content-disposition"] = "attachment; filename=\"login.csv\"",
                        },
                        Body = "a,b",
                    }
                ));
            var back = await FailureOfAsync(() =>
                session.BackAsync(
                    OperationContext.Test with
                    {
                        Timeout = TimeSpan.FromSeconds(10),
                    },
                    CancellationToken.None
                )
            );
            Assert.Equal("ACTION_FAILED", back.Code);
            Assert.Contains("net::ERR_ABORTED", back.Message, StringComparison.Ordinal);
            Assert.Equal(url + "/form", await browser.UrlAsync());
            if (name != BrowserName.Chromium)
            {
                // Firefox and WebKit leave their history position on the entry that failed: move it back to the shown page's.
                await browser.ForwardAsync();
                Assert.Equal(url + "/form", await browser.UrlAsync());
            }
            var forward = await FailureOfAsync(() => browser.ForwardAsync());
            Assert.Equal("ACTION_FAILED", forward.Code);
            Assert.Contains("net::ERR_ABORTED", forward.Message, StringComparison.Ordinal);
            Assert.Equal(url + "/form", await browser.UrlAsync());
        });

    [Fact]
    public Task Back_reaches_a_pushState_entry_after_an_iframe_navigation_shifted_joint_history() =>
        WithAttemptAsync(
            async (app, browser, _) =>
            {
                var url = app.Url.TrimEnd('/');
                await browser.GotoAsync("/");
                await InPageAsync(
                    browser,
                    """
                    return new Promise((resolve) => {
                      const frame = document.createElement('iframe');
                      frame.src = '/form';
                      frame.addEventListener('load', () => {
                        frame.addEventListener('load', () => resolve(true), { once: true });
                        setTimeout(() => frame.contentWindow.location.assign('/login'), 0);
                      }, { once: true });
                      document.body.append(frame);
                    })
                    """
                );
                await InPageAsync(
                    browser,
                    "history.pushState(null, '', '#step-1'); history.pushState(null, '', '#step-2');"
                );
                await browser.BackAsync();
                Assert.Equal(url + "/#step-1", await browser.UrlAsync());
            }
        );
}
