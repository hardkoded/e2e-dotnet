// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Playwright;
using static E2E.Tests.BrowserInfo.BrowserInfoHarness;

namespace E2E.Tests.Network;

/// <summary>
/// <c>describe.each(browsers)('context.setNetwork in $name')</c> of upstream's <c>packages/web/tests/integration/network.test.ts</c>
/// (e2e-inc/e2e#2245). Firefox and WebKit run where Playwright's builds are installed; without one the test returns at once, as
/// upstream's <c>it.skipIf(!installed)</c> skips it.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ContextSetNetworkInTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    private static readonly Reading Online = new(true, true);
    private static readonly Reading Offline = new(false, false);

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Fails_requests_and_navigations_offline_on_the_open_page_at_once_and_restores_them_online(
        BrowserName name
    )
    {
        if (!await InstalledAsync(name))
        {
            return;
        }

        using var app = await FixtureApp.StartAsync();
        await using var engine = new WebEngineAdapter(new WebEngineOptions { BrowserName = name, Headless = true });
        await AttemptAsync(engine, app, async (browser, session) =>
        {
            await browser.GotoAsync("/");
            Assert.Equal(Online, await ReadingAsync(session));
            var page = WebEngineAdapter.SurfaceOf(session)!.Page();
            await page.EvaluateAsync(
                """
                () => {
                  const heard = [];
                  Object.assign(window, { heard });
                  for (const type of ['offline', 'online']) addEventListener(type, () => { heard.push(type); });
                }
                """
            );
            await browser.SetNetworkAsync(WebNetworkState.Offline);
            Assert.Equal(Offline, await ReadingAsync(session));
            Assert.Equal(["offline"], await page.EvaluateAsync<string[]>("() => window.heard"));
            // Whether a route still fulfills a request offline is the browser's own: Firefox fails it.
            await browser.RouteAsync("**/mocked", route =>
                route.FulfillAsync(new RouteFulfillResponse { Body = "mocked" })
            );
            Assert.Equal(
                name == BrowserName.Firefox ? "failed" : "mocked",
                await page.EvaluateAsync<string>(
                    "() => fetch('/mocked').then((response) => response.text(), () => 'failed')"
                )
            );
            var failure = await Assert.ThrowsAsync<TestException>(() => browser.GotoAsync("/form"));
            Assert.Equal("ACTION_FAILED", failure.Code);
            Assert.Contains(
                "navigation failed: the browser is offline (context.setNetwork('offline'))",
                failure.Message,
                StringComparison.Ordinal
            );
            if (name == BrowserName.Chromium)
            {
                await browser.ReloadAsync();
                Assert.Equal("chrome-error://chromewebdata/", await browser.UrlAsync());
                await browser.SetNetworkAsync(WebNetworkState.Online);
                await browser.RouteAsync("**/form", route => route.AbortAsync());
                var aborted = await Assert.ThrowsAsync<TestException>(() => browser.ReloadAsync());
                Assert.Equal("ACTION_FAILED", aborted.Code);
                Assert.Contains("a route aborted the request", aborted.Message, StringComparison.Ordinal);
                await browser.UnrouteAsync("**/form");
            }
            else
            {
                await browser.SetNetworkAsync(WebNetworkState.Online);
            }

            await GotoOnceTheErrorPageSettlesAsync(browser, "/form");
            Assert.Equal("Fixture Form", await browser.TitleAsync());
            Assert.Equal(Online, await ReadingAsync(session));
        });
    }

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Leaves_the_HTTP_cache_to_the_browser_Chromium_answers_from_a_fresh_entry_Firefox_from_any_WebKit_from_none(
        BrowserName name
    )
    {
        if (!await InstalledAsync(name))
        {
            return;
        }

        using var app = await FixtureApp.StartAsync();
        await using var engine = new WebEngineAdapter(new WebEngineOptions { BrowserName = name, Headless = true });
        await AttemptAsync(engine, app, async (browser, session) =>
        {
            await browser.GotoAsync("/");
            var page = WebEngineAdapter.SurfaceOf(session)!.Page();
            Task<bool> Answered(string target) =>
                page.EvaluateAsync<bool>(
                    "(target) => fetch(target).then((response) => response.ok, () => false)",
                    target
                );
            Assert.True(await Answered("/fresh"));
            await browser.SetNetworkAsync(WebNetworkState.Offline);
            Assert.Equal(
                (name != BrowserName.Webkit, name == BrowserName.Firefox),
                (await Answered("/fresh"), await Answered("/"))
            );
        });
    }

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Leaves_a_connection_that_is_already_open_alone_an_event_stream_keeps_delivering(BrowserName name)
    {
        if (!await InstalledAsync(name))
        {
            return;
        }

        using var app = await FixtureApp.StartAsync();
        await using var engine = new WebEngineAdapter(new WebEngineOptions { BrowserName = name, Headless = true });
        await AttemptAsync(engine, app, async (browser, session) =>
        {
            await browser.GotoAsync("/");
            var page = WebEngineAdapter.SurfaceOf(session)!.Page();
            await page.EvaluateAsync(
                """
                () => new Promise((resolve, reject) => {
                  const ticks = { count: 0 };
                  Object.assign(window, { ticks });
                  const timer = setTimeout(() => reject(new Error('the event stream sent no message')), 10000);
                  new EventSource('/events').addEventListener('message', () => {
                    ticks.count += 1;
                    clearTimeout(timer);
                    resolve();
                  });
                })
                """
            );
            await browser.SetNetworkAsync(WebNetworkState.Offline);
            var before = await page.EvaluateAsync<int>("() => window.ticks.count");
            await page.WaitForFunctionAsync(
                "(seen) => window.ticks.count > seen + 2",
                before,
                new PageWaitForFunctionOptions { Timeout = 10_000 }
            );
            Assert.Equal(Offline, await ReadingAsync(session));
        });
    }

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Loads_a_document_its_service_worker_cached_where_the_workers_own_request_fails_too(
        BrowserName name
    )
    {
        if (!await InstalledAsync(name))
        {
            return;
        }

        using var app = await FixtureApp.StartAsync();
        await using var engine = new WebEngineAdapter(new WebEngineOptions { BrowserName = name, Headless = true });
        await AttemptAsync(engine, app, async (browser, session) =>
        {
            await browser.GotoAsync("/pwa");
            var page = WebEngineAdapter.SurfaceOf(session)!.Page();
            await page.EvaluateAsync<bool>("() => window.controlled");
            await browser.SetNetworkAsync(WebNetworkState.Offline);
            await browser.ReloadAsync();
            Assert.Equal("Fixture PWA", await browser.TitleAsync());
            Assert.Equal(Offline, await ReadingAsync(session));
        });
    }

    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Holds_through_a_restart_a_context_reset_and_on_a_tab_opened_after_for_the_rest_of_the_handle(
        BrowserName name
    )
    {
        if (!await InstalledAsync(name))
        {
            return;
        }

        using var app = await FixtureApp.StartAsync();
        await using var engine = new WebEngineAdapter(new WebEngineOptions { BrowserName = name, Headless = true });
        await AttemptAsync(engine, app, async (browser, session) =>
        {
            // Before the first page: the page that opens next is offline from its first request.
            await browser.SetNetworkAsync(WebNetworkState.Offline);
            await AssertOfflineNavigationAsync(() => browser.GotoAsync("/"));
            await session.RestartAsync(None);
            // RestartAsync opens a blank page; navigating the app back, as an app restart does, fails while offline.
            await AssertOfflineNavigationAsync(() => session.OpenAsync(app.Url, None));
            await AssertOfflineNavigationAsync(() => browser.GotoAsync("/"));
            await session.ClearStateAsync(None);
            await AssertOfflineNavigationAsync(() => browser.GotoAsync("/"));
            await browser.GotoAsync("about:blank");
            await ((IBrowserSession)session).NewTabAsync(None);
            await AssertOfflineNavigationAsync(() => browser.GotoAsync("/"));
            await browser.SetNetworkAsync(WebNetworkState.Online);
            await browser.GotoAsync("/");
            Assert.Equal(Online, await ReadingAsync(session));
            await browser.SetNetworkAsync(WebNetworkState.Offline);
        });
        // The handle above closed offline; the next one starts online.
        await AttemptAsync(engine, app, async (browser, session) =>
        {
            await browser.GotoAsync("/");
            Assert.Equal(Online, await ReadingAsync(session));
        });
    }

    /// <summary>
    /// Partial: a C# <see cref="WebNetworkState"/> is an enum, so a string other than <c>online</c> or <c>offline</c>, a boolean, and
    /// <c>null</c> cannot be passed (upstream's <c>'slow-3g'</c>, <c>true</c>, and <c>undefined</c>); only a cast value is refused.
    /// </summary>
    [Theory]
    [InlineData(BrowserName.Chromium)]
    [InlineData(BrowserName.Firefox)]
    [InlineData(BrowserName.Webkit)]
    public async Task Partial_Refuses_a_state_other_than_online_and_offline_changing_nothing(BrowserName name)
    {
        if (!await InstalledAsync(name))
        {
            return;
        }

        using var app = await FixtureApp.StartAsync();
        await using var engine = new WebEngineAdapter(new WebEngineOptions { BrowserName = name, Headless = true });
        await AttemptAsync(engine, app, async (browser, session) =>
        {
            await browser.GotoAsync("/");
            var refused = await Assert.ThrowsAsync<TestException>(() => browser.SetNetworkAsync((WebNetworkState)42));
            Assert.Equal("INVALID_ARGUMENT", refused.Code);
            Assert.Equal("context.setNetwork takes Online or Offline, got 42", refused.Message);
            Assert.Equal(Online, await ReadingAsync(session));
        });
    }

    private static async Task AttemptAsync(
        WebEngineAdapter engine,
        TinySite app,
        Func<Browser, IEngineSession, Task> body
    )
    {
        await using var session = await engine.StartAsync(
            new EngineStartOptions { BaseUrl = app.Url, ActionTimeout = TimeSpan.FromSeconds(30) },
            None
        );
        await body(FixtureOf(session, app.Url, None), session);
    }

    /// <summary>
    /// What the open page sees of the network: <c>navigator.onLine</c>, and whether a request to the app is answered. The request
    /// skips the HTTP cache, which answers offline in some browsers.
    /// </summary>
    // Back online, the browser may still be loading its error page, or reloading it by itself, and that navigation interrupts a goto made at
    // the same moment (seen on CI in Chromium and Firefox). Only that interruption is tried again.
    private static async Task GotoOnceTheErrorPageSettlesAsync(Browser browser, string url)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await browser.GotoAsync(url);
                return;
            }
            catch (EngineException ex)
                when (attempt < 5
                    && ex.Message.Contains("is interrupted by another navigation", StringComparison.Ordinal)
                )
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100 * attempt));
            }
        }
    }

    private static async Task<Reading> ReadingAsync(IEngineSession session)
    {
        var value = await ((IBrowserSession)session).EvaluateAsync(
            """
            async () => ({
              onLine: navigator.onLine,
              answered: await fetch('/form', { cache: 'no-store' }).then((response) => response.ok, () => false),
            })
            """,
            null,
            hasArg: false,
            None
        ) ?? throw new InvalidOperationException("the page returned no network reading");

        return new Reading(value.GetProperty("onLine").GetBoolean(), value.GetProperty("answered").GetBoolean());
    }

    private static async Task AssertOfflineNavigationAsync(Func<Task> navigate)
    {
        var failure = await Assert.ThrowsAsync<TestException>(navigate);
        Assert.Equal("ACTION_FAILED", failure.Code);
    }

    private static async Task<bool> InstalledAsync(BrowserName name)
    {
        using var playwright = await Playwright.CreateAsync();
        return name switch
        {
            BrowserName.Firefox => File.Exists(playwright.Firefox.ExecutablePath),
            BrowserName.Webkit => File.Exists(playwright.Webkit.ExecutablePath),
            _ => true,
        };
    }

    private sealed record Reading(bool OnLine, bool Answered);
}
