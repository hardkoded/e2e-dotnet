// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.Clock;

/// <summary>
/// Upstream's <c>describe('clock replay script')</c> (<c>packages/web/tests/unit/clock.test.ts</c>, e2e-inc/e2e#3286). The port has no
/// in-page clock script of its own (Playwright's clock runs the page), so these check the same behavior through a browser attempt: a
/// replayed <c>install</c> and <c>pauseAt</c>, and a fixed time cleared when <c>pauseAt</c> pauses later.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ClockReplayScriptTests
{
    private const long T0 = 1_706_860_800_000; // 2024-02-02T08:00:00Z
    private const long Hour = 3_600_000;

    private static readonly CancellationToken None = CancellationToken.None;

    private static OperationContext Operation() => OperationContext.Test with { Timeout = TimeSpan.FromSeconds(30) };

    private static async Task InAttemptAsync(Func<IEngineSession, TinySite, BrowserClock, Task> body)
    {
        using var app = await FixtureApp.StartAsync();
        await using var session = await new WebEngineAdapter(headless: true).StartAsync(
            new EngineStartOptions { BaseUrl = app.Url, ActionTimeout = TimeSpan.FromSeconds(30) },
            None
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
        await body(session, app, browser.Clock);
    }

    private static Task OpenAsync(IEngineSession session, TinySite app) =>
        session.OpenAsync(app.Url + "clock", Operation(), None);

    private static async Task<long> ReadNowAsync(IEngineSession session) =>
        await WebEngineAdapter.SurfaceOf(session)!.Page().EvaluateAsync<long>("() => Date.now()");

    [Fact]
    public async Task Keeps_pauseAt_paused_at_the_exact_target_time_even_when_performance_now_ticks_between_calls()
    {
        await InAttemptAsync(
            async (session, app, clock) =>
            {
                await clock.InstallAsync(new BrowserClockInstallOptions { Time = T0 });
                await clock.PauseAtAsync(T0 + Hour);
                await OpenAsync(session, app);
                // Repeated reads must stay frozen at T0 + HOUR even though native performance.now() keeps advancing.
                Assert.Equal(T0 + Hour, await ReadNowAsync(session));
                Assert.Equal(T0 + Hour, await ReadNowAsync(session));
                await clock.RunForAsync(500);
                Assert.Equal(T0 + Hour + 500, await ReadNowAsync(session));
            }
        );
    }

    [Fact]
    public async Task Fires_a_fractional_interval_tick_whose_summed_delays_land_on_the_end_of_runFor_as_Playwright_does()
    {
        await InAttemptAsync(
            async (session, app, clock) =>
            {
                // No install, as upstream: after one, the clock moves on by the real milliseconds until the pause, and from some of
                // those starts ten summed 0.1 ms delays end past the end of runFor.
                await clock.PauseAtAsync(T0);
                await OpenAsync(session, app);
                var page = WebEngineAdapter.SurfaceOf(session)!.Page();
                await page.EvaluateAsync(
                    "() => { globalThis.firings = 0; globalThis.fine = setInterval(() => { firings += 1; }, 0.1); }"
                );
                await clock.RunForAsync(1);
                Assert.Equal(10, await page.EvaluateAsync<int>("() => globalThis.firings"));
                await page.EvaluateAsync(
                    "() => { clearInterval(fine); globalThis.frames_ = 0; setInterval(() => { frames_ += 1; }, 1000 / 60); }"
                );
                await clock.RunForAsync(250);
                Assert.Equal(15, await page.EvaluateAsync<int>("() => globalThis.frames_"));
            }
        );
    }

    [Fact]
    public async Task Clears_a_prior_fixed_time_when_pauseAt_pauses_at_a_later_time()
    {
        await InAttemptAsync(
            async (session, app, clock) =>
            {
                await clock.SetFixedTimeAsync(T0);
                await clock.PauseAtAsync(T0 + Hour);
                // The new document replays the two calls, as upstream's replay script does.
                await OpenAsync(session, app);
                Assert.Equal(T0 + Hour, await ReadNowAsync(session));
                await clock.RunForAsync(250);
                Assert.Equal(T0 + Hour + 250, await ReadNowAsync(session));
            }
        );
    }
}
