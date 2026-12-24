// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E;
using E2E.Engine;
using static E2E.Tests.WebTouch.TouchPage;

namespace E2E.Tests.WebTouch;

/// <summary>
/// Upstream's <c>describe('a touch gesture on an observed element that left the page')</c> of <c>touch.test.ts</c>: a gesture on a stale
/// observed node fails as a retryable <c>NODE_STALE</c> at once, before any touch reaches the page.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ATouchGestureOnAnObservedElementThatLeftThePageTests
{
    [Theory]
    [InlineData("doubleTap")]
    [InlineData("swipe")]
    public async Task Is_a_retryable_stale_node_at_once_with_no_touch(string kind)
    {
        using var site = await TinySite.StartAsync(
            """<button id="go" style="width:120px;height:60px">Go</button>""" + Listen
        );
        await using var session = await new WebEngineAdapter(
            new WebEngineOptions { Headless = true, Touchscreen = true }
        ).StartAsync(new EngineStartOptions(), CancellationToken.None);
        await session.OpenAsync(site.Url, CancellationToken.None);
        var go = Named((await session.ObserveAsync(CancellationToken.None)).Roots, "Go");
        Assert.NotNull(go);
        await ((IBrowserSession)session).EvaluateAsync(
            "document.getElementById('go').remove()",
            null,
            hasArg: false,
            CancellationToken.None
        );
        LocatorAction action = kind switch
        {
            "doubleTap" => new LocatorAction.DoubleTap(),
            _ => new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
        };
        var startedAt = System.Diagnostics.Stopwatch.StartNew();
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(
                go!,
                action,
                OperationContext.Test with
                {
                    Timeout = TimeSpan.FromSeconds(5),
                },
                CancellationToken.None
            )
        );
        Assert.Equal("NODE_STALE", error.Code);
        Assert.True(error.Retryable);
        Assert.True(startedAt.ElapsedMilliseconds < 1000, "took " + startedAt.ElapsedMilliseconds + " ms");
        Assert.Empty(await EngineEvalAsync<string[]>(session, "window.events") ?? []);
    }
}
