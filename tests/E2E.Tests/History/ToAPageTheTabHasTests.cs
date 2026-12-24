// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.History;

/// <summary><c>describe('to a page the tab has')</c>, inside <c>describe('history moves in $name')</c> of upstream's <c>history.test.ts</c>, on Chromium. Its other <c>it</c>s are issue #4389.</summary>
[Collection(BrowserCollection.Name)]
public sealed class ToAPageTheTabHasTests
{
    [Fact]
    public async Task Navigate_to_a_fragment_of_the_current_page_supersedes_a_pending_slow_navigation_and_lands_on_the_fragment()
    {
        using var app = await FixtureApp.StartAsync();
        await using var session = await new WebEngineAdapter(headless: true).StartAsync(
            new EngineStartOptions { BaseUrl = app.Url, ActionTimeout = TimeSpan.FromSeconds(30) },
            CancellationToken.None
        );
        var browser = new Browser(
            E2E.Engine.EngineSession.Unwrap(session) as IBrowserSession,
            "web",
            app.Url,
            Directory.GetCurrentDirectory(),
            TimeSpan.FromSeconds(30),
            TimeSpan.FromSeconds(1),
            () => CancellationToken.None,
            () => { },
            new SoftFailures()
        );
        await session.OpenAsync(app.Url, CancellationToken.None);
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
            await browser.EvaluateAsync<object>("() => { location.href = '/slow'; }");
            await arrived.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await session.OpenAsync(app.Url + "#settings", CancellationToken.None);
            Assert.Equal(app.Url + "#settings", await browser.UrlAsync());
        }
        finally
        {
            released.TrySetResult();
        }
    }
}
