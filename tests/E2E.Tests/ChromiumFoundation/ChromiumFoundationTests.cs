// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Text.Json;
using E2E.Engine;

namespace E2E.Tests.ChromiumFoundation;

/// <summary>Upstream's tests outside any <c>describe</c> in <c>packages/web/tests/unit/chromium-foundation.test.ts</c>.</summary>
[Collection(BrowserCollection.Name)]
public sealed class ChromiumFoundationTests
{
    [Fact]
    public async Task Reports_history_changes_during_script_startup_after_the_engine_navigation_committed()
    {
        using var site = await TinySite.StartAsync(async context =>
        {
            if (context.Request.Url!.AbsolutePath == "/script.js")
            {
                context.Response.ContentType = "text/javascript";
                context.Response.ContentLength64 = 0;
                context.Response.Close();
                return;
            }

            await TinySite.RespondAsync(
                context,
                """
                <script async src="/script.js"></script>
                      <script>window.onload = () => history.replaceState({}, '', '/ready');</script>
                """
            );
        });
        var origin = site.Url.TrimEnd('/');
        var events = new ConcurrentQueue<string>();
        await using var session = await new WebEngineAdapter(headless: true).StartAsync(
            new EngineStartOptions { BaseUrl = site.Url, Navigation = events.Enqueue },
            CancellationToken.None
        );
        await session.OpenAsync(origin, CancellationToken.None);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (events.IsEmpty && DateTime.UtcNow < deadline)
        {
            await Task.Delay(25);
        }

        Assert.Equal([$"navigated to {origin}/ready"], events);
    }
}
