// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E;
using E2E.Engine;
using static E2E.Tests.WebTouch.TouchPage;

namespace E2E.Tests.WebTouch;

/// <summary>
/// Upstream's <c>describe('a touch swipe split into drags')</c> of <c>touch.test.ts</c>: a directional swipe gives every drag its share of
/// the timeout, sends nothing when the timeout has no room for every drag, and reports a later drag that no longer fits or is cut short as
/// input that may have reached the page.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ATouchSwipeSplitIntoDragsTests
{
    private static async Task WithSwipeListAsync(
        string content,
        double distance,
        int durationMs,
        int timeoutMs,
        Func<Exception?, IEngineSession, Task> body
    )
    {
        using var site = await TinySite.StartAsync(content);
        await using var session = await new WebEngineAdapter(
            new WebEngineOptions { Headless = true, Touchscreen = true }
        ).StartAsync(new EngineStartOptions(), CancellationToken.None);
        await session.OpenAsync(site.Url, CancellationToken.None);
        var rows = Named((await session.ObserveAsync(CancellationToken.None)).Roots, "Rows");
        Assert.NotNull(rows);
        Exception? error = null;
        try
        {
            await session.PerformAsync(
                rows!,
                new LocatorAction.Swipe(ScrollDirection.Down, distance, TimeSpan.FromMilliseconds(durationMs)),
                OperationContext.Test with
                {
                    Timeout = TimeSpan.FromMilliseconds(timeoutMs),
                },
                CancellationToken.None
            );
        }
        catch (Exception ex)
        {
            error = ex;
        }

        await body(error, session);
    }

    [Fact]
    public Task Sends_no_drag_when_its_timeout_has_no_room_for_every_drag() =>
        WithSwipeListAsync(ListPage(0, 0), 1, 2000, 3000, async (error, session) =>
        {
            var engineError = Assert.IsType<EngineException>(error);
            Assert.Equal("OPERATION_TIMEOUT", engineError.Code);
            Assert.Equal("OPERATION_TIMEOUT", Assert.IsType<EngineException>(engineError.InnerException).Code);
            Assert.Empty(await EngineEvalAsync<string[]>(session, "window.touches") ?? []);
        });

    [Fact]
    public Task Starts_no_later_drag_once_its_timeout_has_no_room_for_it_and_reports_the_swipe_as_possibly_committed() =>
        WithSwipeListAsync(
            // The first touch holds the page long enough that the first drag ends with less time left than a drag takes, and
            // seconds before the call's end, so a slow machine cannot cut the first drag short.
            ListPage(1, 2500),
            1,
            3000,
            8000,
            async (error, session) =>
            {
                var engineError = Assert.IsType<EngineException>(error);
                Assert.Equal("ACTION_MAY_HAVE_COMMITTED", engineError.Code);
                Assert.Equal("OPERATION_TIMEOUT", Assert.IsType<EngineException>(engineError.InnerException).Code);
                // Chromium sends the touchend of a touch that scrolls without waiting for the page, so the page can read it later.
                var touches = await PollAsync(
                    () => EngineEvalAsync<string[]>(session, "window.touches"),
                    value => value is not null && value.SequenceEqual(new[] { "touchstart", "touchend" })
                );
                Assert.Equal(new[] { "touchstart", "touchend" }, touches);
            }
        );

    [Fact]
    public Task Reports_a_later_drag_cut_short_by_its_timeout_as_possibly_committed() =>
        WithSwipeListAsync(
            // The second touch holds the page past the call's end.
            ListPage(2, 3000),
            1,
            300,
            2000,
            async (error, session) =>
            {
                var engineError = Assert.IsType<EngineException>(error);
                Assert.Equal("ACTION_MAY_HAVE_COMMITTED", engineError.Code);
                Assert.Equal("OPERATION_TIMEOUT", Assert.IsType<EngineException>(engineError.InnerException).Code);
                var expected = new[] { "touchstart", "touchend", "touchstart", "touchcancel" };
                var touches = await PollAsync(
                    () => EngineEvalAsync<string[]>(session, "window.touches"),
                    value => value is not null && value.SequenceEqual(expected),
                    TimeSpan.FromSeconds(5)
                );
                Assert.Equal(expected, touches);
            }
        );

    [Fact]
    public Task Keeps_a_drag_near_its_duration_on_a_page_slow_to_answer_each_move() =>
        WithSwipeListAsync(
            """<div role="list" aria-label="Rows" style="height:400px;overflow:auto"><div style="height:4000px">Rows</div></div><script> window.times = []; const rows = document.querySelector('[role=list]'); rows.addEventListener('touchstart', () => window.times.push(performance.now()), { passive: false }); rows.addEventListener('touchmove', () => { const end = performance.now() + 60; while (performance.now() < end); }, { passive: false }); rows.addEventListener('touchend', () => window.times.push(performance.now()), { passive: false }); </script>""",
            0.5,
            400,
            10_000,
            async (error, session) =>
            {
                Assert.Null(error);
                // Chromium sends the touchend of a touch that scrolls without waiting for the page, so the page can read it later.
                var times = await PollAsync(
                    () => EngineEvalAsync<JsonElement>(session, "window.times"),
                    value => value is { ValueKind: JsonValueKind.Array } array && array.GetArrayLength() == 2
                );
                // Each of the drag's 25 moves takes the page 60 ms, so moves that each waited for their answer would take 1.5 s.
                var numbers = Numbers(times);
                Assert.True(numbers[1] - numbers[0] > 0);
                Assert.True(numbers[1] - numbers[0] < 1000);
            }
        );
}
