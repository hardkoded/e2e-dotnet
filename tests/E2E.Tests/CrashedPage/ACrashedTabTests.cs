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

    private static Task<TinySite> StartSiteAsync() =>
        TinySite.StartAsync(context =>
            TinySite.RespondAsync(
                context,
                context.Request.Url!.AbsolutePath switch
                {
                    "/analytics" =>
                        "<!doctype html><title>Analytics</title><h1>Analytics</h1><button onclick=\"while (true) {}\">Export everything</button>",
                    "/tickets" => "<!doctype html><title>Tickets</title><h1>Tickets</h1>",
                    _ => "<!doctype html>",
                }
            )
        );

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
