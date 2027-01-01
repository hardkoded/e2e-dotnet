// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.CrashedPage;

/// <summary>Upstream's <c>describe('a crashed tab')</c> (<c>packages/web/tests/integration/crashed-page.test.ts</c>).</summary>
[Collection(BrowserCollection.Name)]
public sealed class ACrashedTabTests
{
    private static readonly TimeSpan Call = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task Fails_calls_at_once_until_a_navigation_or_a_reload_recovers_it()
    {
        using var site = await StartSiteAsync();
        await using var session = await StartAsync(site.Url);
        var page = await OpenAsync(session, "/analytics");
        var button = Assert.Single(await LocateAsync(session, "button", "Export everything"));
        var browser = new Browser(
            E2E.Engine.EngineSession.Unwrap(session) as IBrowserSession,
            "web",
            site.Url,
            Directory.GetCurrentDirectory(),
            Call,
            Call,
            () => CancellationToken.None,
            () => { },
            new SoftFailures()
        );
        await browser.RouteAsync("**/report", route => route.AbortAsync());
        await CrashAsync(page);

        AssertCrashed(
            await Record.ExceptionAsync(() =>
                ((IBrowserSession)session).EvaluateAsync("1", null, false, CancellationToken.None)
            )
        );
        AssertCrashed(
            await Record.ExceptionAsync(() => ((IBrowserSession)session).GetTitleAsync(CancellationToken.None))
        );
        AssertCrashed(await Record.ExceptionAsync(() => LocateAsync(session, "heading", "Analytics")));
        AssertCrashed(
            await Record.ExceptionAsync(() =>
                session.PerformAsync(button, new LocatorAction.Tap(), CancellationToken.None)
            )
        );
        AssertCrashed(
            await Record.ExceptionAsync(() =>
                ((IBrowserSession)session).KeyboardPressAsync("Tab", CancellationToken.None)
            )
        );
        AssertCrashed(
            await Record.ExceptionAsync(() => ((IBrowserSession)session).MouseMoveAsync(1, 1, CancellationToken.None))
        );
        AssertCrashed(await Record.ExceptionAsync(() => browser.RouteAsync("**/export", route => route.AbortAsync())));
        AssertCrashed(await Record.ExceptionAsync(() => browser.UnrouteAsync("**/report")));
        AssertCrashed(await Record.ExceptionAsync(() => browser.UnrouteAllAsync()));
        AssertCrashed(
            await Record.ExceptionAsync(() =>
                browser.EmulateMediaAsync(new WebMedia { ColorScheme = WebColorScheme.Dark })
            )
        );
        AssertCrashed(await Record.ExceptionAsync(() => browser.AddInitScriptAsync("window.seen = true")));
        AssertCrashed(await Record.ExceptionAsync(() => browser.Clock.InstallAsync()));
        AssertCrashed(await Record.ExceptionAsync(() => browser.SetNetworkAsync(WebNetworkState.Offline)));
        AssertCrashed(await Record.ExceptionAsync(() => session.CaptureStateAsync(CancellationToken.None)));

        await session.OpenAsync("/tickets", CancellationToken.None);
        Assert.Single(await LocateAsync(session, "heading", "Tickets"));

        await CrashAsync(await WebEngineAdapter.EnsurePageAsync(session));
        await ((IBrowserSession)session).ReloadAsync(CancellationToken.None);
        Assert.Single(await LocateAsync(session, "heading", "Tickets"));
    }

    [Fact]
    public async Task Fails_a_tap_whose_click_the_renderer_crashes_in_as_one_that_may_have_reached_the_app()
    {
        using var site = await StartSiteAsync();
        await using var session = await StartAsync(site.Url);
        var page = await OpenAsync(session, "/analytics");
        var button = Assert.Single(await LocateAsync(session, "button", "Export everything"));

        // Attached first: a renderer busy in its loop answers no new session.
        var devtools = await page.Context.NewCDPSessionAsync(page);
        var tap = session.PerformAsync(button, new LocatorAction.Tap(), CancellationToken.None);
        await Task.Delay(TimeSpan.FromSeconds(1));
        await CrashAsync(page, devtools);

        var failure = Assert.IsType<EngineException>(await Record.ExceptionAsync(() => tap));
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, failure.Code);
        Assert.Contains("the page crashed", failure.Message, StringComparison.Ordinal);
    }

    // .NET-only: the port rebuilds the history on the page that replaces the crashed one, where upstream's CDP page keeps it.
    [Fact]
    public async Task Recovers_it_with_back_and_forward_and_keeps_its_history()
    {
        var requests = new System.Collections.Concurrent.ConcurrentQueue<string>();
        using var site = await StartSiteAsync(requests);
        await using var session = await StartAsync(site.Url);
        var browser = (IBrowserSession)session;
        await session.OpenAsync("/analytics", CancellationToken.None);
        await session.OpenAsync("/tickets", CancellationToken.None);
        await browser.EvaluateAsync("history.pushState(null, '', '/pushed')", null, false, CancellationToken.None);
        // A second entry with the URL of the one before it.
        await browser.EvaluateAsync("history.pushState(null, '')", null, false, CancellationToken.None);
        await session.OpenAsync("/reports#first", CancellationToken.None);
        await session.OpenAsync("/reports#second", CancellationToken.None);
        await session.OpenAsync("/settings", CancellationToken.None);
        await browser.BackAsync(CancellationToken.None);

        await CrashAsync(await WebEngineAdapter.EnsurePageAsync(session));
        requests.Clear();
        var seen = browser.WaitForRequestAsync(
            request => Task.FromResult(request.Url.EndsWith("/analytics", StringComparison.Ordinal)),
            TimeSpan.FromSeconds(3),
            CancellationToken.None
        );
        await browser.BackAsync(CancellationToken.None);
        await AssertShownAsync(session, "/reports#first", "Reports");
        // The entries the move does not land on are restored without asking the app, and without a request the test sees.
        Assert.DoesNotContain("/analytics", requests);
        Assert.IsType<EngineException>(await Record.ExceptionAsync(() => seen));

        // Between two fragments of one document, where a move requests nothing.
        await CrashAsync(await WebEngineAdapter.EnsurePageAsync(session));
        await browser.ForwardAsync(CancellationToken.None);
        await AssertShownAsync(session, "/reports#second", "Reports");

        await CrashAsync(await WebEngineAdapter.EnsurePageAsync(session));
        await browser.ForwardAsync(CancellationToken.None);
        await AssertShownAsync(session, "/settings", "Settings");

        // A reload keeps the history too, down to the about:blank the tab started on.
        await CrashAsync(await WebEngineAdapter.EnsurePageAsync(session));
        await browser.ReloadAsync(CancellationToken.None);
        await AssertShownAsync(session, "/settings", "Settings");
        string[] earlier = ["/reports#second", "/reports#first", "/pushed", "/pushed", "/tickets", "/analytics"];
        foreach (var path in earlier)
        {
            await browser.BackAsync(CancellationToken.None);
            Assert.Equal(site.Url.TrimEnd('/') + path, await UrlAsync(session));
        }

        await browser.BackAsync(CancellationToken.None);
        Assert.Equal("about:blank", await UrlAsync(session));
    }

    // .NET-only, as above.
    [Fact]
    public async Task Keeps_the_history_of_a_tab_the_app_opened()
    {
        using var site = await StartSiteAsync();
        await using var session = await StartAsync(site.Url);
        var browser = (IBrowserSession)session;
        await session.OpenAsync("/analytics", CancellationToken.None);
        var popup = await browser.WaitForPopupAsync(
            () => browser.EvaluateAsync("window.open('/tickets') && null", null, false, CancellationToken.None),
            Call,
            CancellationToken.None
        );
        await browser.ActivateTabAsync(popup, CancellationToken.None);
        await session.OpenAsync("/reports", CancellationToken.None);

        await CrashAsync(await WebEngineAdapter.EnsurePageAsync(session));
        await browser.BackAsync(CancellationToken.None);
        await AssertShownAsync(session, "/tickets", "Tickets");

        var failure = Assert.IsType<EngineException>(
            await Record.ExceptionAsync(() => browser.BackAsync(CancellationToken.None))
        );
        Assert.Equal(EngineErrorCodes.NotActionable, failure.Code);
    }

    // .NET-only, as above.
    [Fact]
    public async Task Fails_a_move_with_no_page_to_go_to_and_stays_crashed()
    {
        using var site = await StartSiteAsync();
        await using var session = await StartAsync(site.Url);
        var page = await OpenAsync(session, "/analytics");
        await CrashAsync(page);

        var failure = Assert.IsType<EngineException>(
            await Record.ExceptionAsync(() => ((IBrowserSession)session).ForwardAsync(CancellationToken.None))
        );
        Assert.Equal(EngineErrorCodes.NotActionable, failure.Code);
        Assert.Contains("the tab has no page to go forward to", failure.Message, StringComparison.Ordinal);
        AssertCrashed(
            await Record.ExceptionAsync(() => ((IBrowserSession)session).GetTitleAsync(CancellationToken.None))
        );
    }

    // .NET-only, as above: upstream's CDP page keeps the tab's session storage.
    [Fact]
    public async Task Keeps_the_session_storage_of_each_origin()
    {
        var requests = new System.Collections.Concurrent.ConcurrentQueue<string>();
        using var site = await StartSiteAsync(requests);
        using var other = await StartSiteAsync(requests);
        await using var session = await StartAsync(site.Url);
        var browser = (IBrowserSession)session;
        Task<System.Text.Json.JsonElement?> RunAsync(string script) =>
            browser.EvaluateAsync(script, null, false, CancellationToken.None);
        async Task<string?> StoredAsync() =>
            (await RunAsync("JSON.stringify(Object.entries(sessionStorage).sort())"))?.ToString();

        await session.OpenAsync(other.Url + "settings", CancellationToken.None);
        await RunAsync("sessionStorage.setItem('other', 'kept')");
        await session.OpenAsync("/analytics", CancellationToken.None);
        await RunAsync("sessionStorage.setItem('draft', 'unsaved'), sessionStorage.setItem('clicks', '1')");
        // Half of a surrogate pair, as a cut text leaves.
        await RunAsync("sessionStorage.setItem('cut', '\\ud83d')");
        await session.OpenAsync("/tickets", CancellationToken.None);

        await CrashAsync(await WebEngineAdapter.EnsurePageAsync(session));
        requests.Clear();
        await browser.ReloadAsync(CancellationToken.None);

        Assert.Equal("""[["clicks","1"],["cut","\ud83d"],["draft","unsaved"]]""", await StoredAsync());
        Assert.Equal(["/tickets"], requests.Where(path => path != "/favicon.ico"));
        await browser.BackAsync(CancellationToken.None);
        await browser.BackAsync(CancellationToken.None);
        await AssertShownAsync(session, "/settings", "Settings");
        Assert.Equal("""[["other","kept"]]""", await StoredAsync());
    }

    // .NET-only, as above: a cross-origin iframe's storage.
    [Fact]
    public async Task Keeps_the_session_storage_of_a_cross_origin_iframe()
    {
        var requests = new System.Collections.Concurrent.ConcurrentQueue<string>();
        // The other site, whose /form stores a sessionStorage item.
        var other = await TinySite.StartAsync(context =>
        {
            requests.Enqueue(context.Request.Url!.AbsolutePath);
            return TinySite.RespondAsync(
                context,
                context.Request.Url!.AbsolutePath switch
                {
                    "/form" =>
                        "<!doctype html><title>Form</title><script>sessionStorage.setItem('frame', 'kept')</script>",
                    _ => "<!doctype html><title>Other</title>",
                }
            );
        });
        // The site, whose root has an iframe to the other's /form.
        var site = await TinySite.StartAsync(context =>
            TinySite.RespondAsync(
                context,
                "<!doctype html><title>Frame host</title><iframe src='" + other.Url + "/form'></iframe>"
            )
        );
        await using var session = await StartAsync(site.Url);
        var browser = (IBrowserSession)session;
        Task<System.Text.Json.JsonElement?> RunAsync(string script) =>
            browser.EvaluateAsync(script, null, false, CancellationToken.None);
        async Task<string?> StoredAsync() =>
            (await RunAsync("JSON.stringify(Object.entries(sessionStorage).sort())"))?.ToString();

        // Open the root, with the iframe; the iframe's document stores its origin's item.
        await session.OpenAsync("/", CancellationToken.None);
        await CrashAsync(await WebEngineAdapter.EnsurePageAsync(session));
        await browser.ReloadAsync(CancellationToken.None);
        // Go to the iframe origin's /form.
        await session.OpenAsync(other.Url + "form", CancellationToken.None);
        Assert.Equal("""[["frame","kept"]]""", await StoredAsync());
    }

    private static Task<string> UrlAsync(IEngineSession session) =>
        ((IBrowserSession)session).GetUrlAsync(CancellationToken.None);

    private static async Task AssertShownAsync(IEngineSession session, string path, string heading)
    {
        Assert.EndsWith(path, await UrlAsync(session), StringComparison.Ordinal);
        Assert.Single(await LocateAsync(session, "heading", heading));
    }

    private static Task<TinySite> StartSiteAsync(
        System.Collections.Concurrent.ConcurrentQueue<string>? requests = null
    ) =>
        TinySite.StartAsync(context =>
        {
            requests?.Enqueue(context.Request.Url!.AbsolutePath);
            return TinySite.RespondAsync(
                context,
                context.Request.Url!.AbsolutePath switch
                {
                    "/analytics" =>
                        "<!doctype html><title>Analytics</title><h1>Analytics</h1><button onclick=\"while (true) {}\">Export everything</button>",
                    "/tickets" => "<!doctype html><title>Tickets</title><h1>Tickets</h1>",
                    "/reports" => "<!doctype html><title>Reports</title><h1>Reports</h1>",
                    "/settings" => "<!doctype html><title>Settings</title><h1>Settings</h1>",
                    _ => "<!doctype html>",
                }
            );
        });

    private static Task<IEngineSession> StartAsync(string baseUrl) =>
        new WebEngineAdapter(headless: true).StartAsync(
            new EngineStartOptions { BaseUrl = baseUrl, ActionTimeout = Call },
            CancellationToken.None
        );

    private static async Task<IPage> OpenAsync(IEngineSession session, string path)
    {
        await session.OpenAsync(path, CancellationToken.None);
        return await WebEngineAdapter.EnsurePageAsync(session);
    }

    private static Task<IReadOnlyList<SemanticNode>> LocateAsync(IEngineSession session, string role, string name) =>
        session.LocateAsync(
            LocatorExpression.ForRole(role, name, new RoleOptions { Exact = true }),
            Call,
            CancellationToken.None
        );

    private static async Task CrashAsync(IPage page, ICDPSession? devtools = null)
    {
        devtools ??= await page.Context.NewCDPSessionAsync(page);
        var crashed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        page.Crash += (_, _) => crashed.TrySetResult();
        _ = devtools.SendAsync("Page.crash").ContinueWith(static task => task.Exception, TaskScheduler.Default);
        await crashed.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    private static void AssertCrashed(Exception? failure)
    {
        var engine = Assert.IsType<EngineException>(failure);
        Assert.Equal(EngineErrorCodes.EngineFailure, engine.Code);
        Assert.Contains("the page crashed", engine.Message, StringComparison.Ordinal);
    }
}
