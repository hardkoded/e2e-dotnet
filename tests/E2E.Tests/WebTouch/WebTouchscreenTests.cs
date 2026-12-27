// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E;
using E2E.Engine;
using E2E.Tests.AgentAct;
using static E2E.Tests.AgentAct.ExecutorKit;
using static E2E.Tests.WebTouch.TouchPage;

namespace E2E.Tests.WebTouch;

/// <summary>
/// Upstream's <c>describe('web({ touchscreen })')</c> (<c>packages/web/tests/integration/touch.test.ts</c>): touchscreen emulation
/// through the public <c>web({ touchscreen })</c> options, in Chromium. Every test opens the upstream route on a TinySite server
/// and drives the session through the screen the agent and the test use.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class WebTouchscreenTests : IAsyncLifetime
{
    private TouchSite _site = null!;

    public async Task InitializeAsync() => _site = await StartSiteAsync();

    public Task DisposeAsync()
    {
        _site.Dispose();
        return Task.CompletedTask;
    }

    private Task WithAsync(
        Func<E2ESession, Task> body,
        bool touchscreen = true,
        TimeSpan? actionTimeout = null,
        TimeSpan? testTimeout = null,
        IReadOnlyDictionary<string, AgentOptions>? agents = null
    ) =>
        TouchPage.WithSessionAsync(
            _site,
            "web({ touchscreen })",
            body,
            touchscreen,
            actionTimeout,
            testTimeout,
            agents
        );

    private Task<string[]> RunTouchAsync(string route, Func<E2ESession, Task> act, TimeSpan? actionTimeout = null) =>
        TouchPage.RunTouchAsync(_site, route, act, actionTimeout: actionTimeout);

    private static IStepExecutor TapGo() => new TestExecutor("tap-go", async (context, token) =>
        {
            var observation = await context.ObserveAsync(cancellationToken: token);
            var match = Regex.Match(observation.Text, "#(\\S+) button \"Go\"");
            if (!match.Success)
            {
                return Failed("no Go button on the screen", "STEP_NO_CONCLUSION");
            }

            await context.Actions.TapAsync(new ExecutorTarget(match.Groups[1].Value), token);
            return Passed("tapped Go");
        });

    private static IStepExecutor ScrollDown() => new TestExecutor("scroll-down", async (context, token) =>
        {
            await context.ObserveAsync(cancellationToken: token);
            await context.Actions.ScrollAsync(null, ScrollDirection.Down, cancellationToken: token);
            return Passed("scrolled down");
        });

    [Fact]
    public async Task Taps_a_node_with_touch_events_followed_by_click()
    {
        var events = await RunTouchAsync("/", async session =>
        {
            await session.Screen.GetByRole("button", "Go").TapAsync();
        });
        Assert.Equal(new[] { "touchstart", "touchend", "click" }, events);
    }

    [Fact]
    public async Task Uses_touch_events_for_tap_check_and_uncheck_on_a_label_backed_checkbox()
    {
        var events = await RunTouchAsync("/labelled", async session =>
        {
            var checkbox = session.Screen.GetByRole("checkbox", "Accept");
            await checkbox.CheckAsync();
            Assert.True(await checkbox.IsCheckedAsync());
            await checkbox.UncheckAsync();
            Assert.False(await checkbox.IsCheckedAsync());
        });
        Assert.Equal(2, events.Count(each => each == "touchstart"));
        Assert.Equal(2, events.Count(each => each == "touchend"));
    }

    [Fact]
    public async Task Holds_the_requested_modifiers_for_touch_taps_and_multi_taps_and_releases_them_after()
    {
        var events = await RunTouchAsync("/", async session =>
        {
            await session
                .Screen.GetByRole("button", "Go")
                .TapAsync(new ClickOptions { Modifiers = [KeyModifier.Shift] });
            await session
                .Screen.GetByRole("button", "Go")
                .DoubleTapAsync(new ClickOptions { Modifiers = [KeyModifier.Shift] });
            await session.Screen.TapAtAsync(new Point(50, 30));
        });
        Assert.Equal(3, events.Count(each => each == "touchstart+shift"));
        Assert.Equal(3, events.Count(each => each == "click+shift"));
        Assert.Equal(new[] { "touchstart", "touchend", "click" }, events.TakeLast(3));
    }

    [Fact]
    public async Task Taps_a_backdrop_and_an_option_that_the_page_removes_in_its_own_pointerup_or_pointerdown_handler_as_Playwright_does()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/removes-on-press");
            await session.Screen.GetByTestId("backdrop").TapAsync();
            await session.Screen.GetByRole("option", "120 Market Street").TapAsync();
            var state = await EvalAsync<JsonElement>(
                session.Screen,
                "[document.querySelector('#out').textContent, document.querySelector('#address').value]"
            );
            Assert.Equal(["closed", "120 Market Street"], Texts(state));
        });
    }

    [Fact]
    public async Task Taps_a_viewport_point_and_a_locator_position_at_the_requested_coordinates()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/");
            await EvalAsync<object>(
                session.Screen,
                "window.exact = [], addEventListener('touchstart', (event) => exact.push([event.touches[0].clientX, event.touches[0].clientY]))"
            );
            await session.Screen.TapAtAsync(new Point(49.5, 30.25));
            await session.Screen.GetByRole("button", "Go").TapAsync(new TapOptions { Position = new Point(12, 18) });
            Assert.Equal(
                new[] { "touchstart", "touchend", "click", "touchstart", "touchend", "click" },
                Texts(await EvalAsync<JsonElement>(session.Screen, "window.events"))
            );
            var exact = await EvalAsync<JsonElement>(session.Screen, "window.exact");
            Assert.Equal(
                new[] { new[] { 49.5, 30.25 }, new[] { 12d, 18d } },
                exact
                    .EnumerateArray()
                    .Select(point => point.EnumerateArray().Select(each => each.GetDouble()).ToArray())
            );
        });
    }

    [Fact]
    public async Task Keeps_emulating_touch_after_context_storage_clear()
    {
        var events = await RunTouchAsync("/", async session =>
        {
            await session.Context.Storage.ClearAsync();
            await session.Screen.NavigateAsync("/");
            await session.Screen.GetByRole("button", "Go").TapAsync();
        });
        Assert.Equal(new[] { "touchstart", "touchend", "click" }, events);
    }

    [Fact]
    public async Task Sends_touch_swipes_for_element_and_viewport_swipes_without_moving_the_mouse()
    {
        var events = await RunTouchAsync("/list", async session =>
        {
            var screen = session.Screen;
            await screen.Members<WebScreenMembers>().Mouse.MoveAsync(10, 10);
            await EvalAsync(screen, "window.mousePoints = []");
            await screen.GetByRole("list").SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down });
            var read = await EvalAsync<JsonElement>(screen, "[" + ListTop + ", window.scrollY, window.mousePoints]");
            var listTop = NumberAt(read, 0);
            var pageTopBefore = NumberAt(read, 1);
            var movesAfterList = Points(read[2]);
            Assert.True(listTop > 0);
            Assert.Equal(0, pageTopBefore);
            // Blink can synthesize a hover-refresh mousemove at the existing pointer position during scroll,
            // but the pointer itself must never move away from (10, 10) toward the swiped list.
            Assert.All(movesAfterList, move => Assert.Equal(new[] { 10, 10 }, move));

            // The list is under the viewport's centre, so a viewport swipe scrolls it further, by at least half its height.
            var settledTop = await SettledAsync(session, ListTop);
            await EvalAsync(screen, "window.events = []");
            await screen.SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down });
            Assert.True(await SettledAsync(session, ListTop) >= settledTop + 100);
            var movesAfterPage = Points(await EvalAsync<JsonElement>(screen, "window.mousePoints"));
            Assert.All(movesAfterPage, move => Assert.Equal(new[] { 10, 10 }, move));
        });
        Assert.Contains("touchstart", events);
        Assert.Contains("touchmove", events);
        Assert.Contains("touchend", events);
    }

    [Fact]
    public async Task Refuses_a_touch_swipe_when_an_overlay_covers_the_element_or_there_is_not_enough_room_to_pan()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/blocked-list");
            await AssertActionFailedAsync(
                () =>
                    session
                        .Screen.GetByRole("list")
                        .SwipeAsync(
                            new SwipeOptions
                            {
                                Direction = ScrollDirection.Down,
                                Timeout = TimeSpan.FromMilliseconds(1500),
                            }
                        ),
                contains: "would receive the click"
            );

            await session.Screen.NavigateAsync("/blocked-swipe-start");
            await AssertActionFailedAsync(
                () =>
                    session
                        .Screen.GetByRole("list")
                        .SwipeAsync(
                            new SwipeOptions
                            {
                                Direction = ScrollDirection.Down,
                                Timeout = TimeSpan.FromMilliseconds(1500),
                            }
                        ),
                contains: "would receive the click"
            );

            await session.Screen.NavigateAsync("/tiny");
            await AssertActionFailedAsync(
                () =>
                    session
                        .Screen.GetByRole("button", "Tiny")
                        .SwipeAsync(
                            new SwipeOptions
                            {
                                Direction = ScrollDirection.Down,
                                Timeout = TimeSpan.FromMilliseconds(600),
                            }
                        ),
                contains: "not enough visible room"
            );
            Assert.Empty(Texts(await EvalAsync<JsonElement>(session.Screen, "window.events")));

            await session.Screen.NavigateAsync("/");
            await AssertActionFailedAsync(
                () =>
                    session.Screen.SwipeAsync(
                        new SwipePathOptions
                        {
                            From = new Point(50, 50),
                            To = new Point(64, 50),
                            Duration = TimeSpan.FromMilliseconds(100),
                        }
                    ),
                contains: "too short"
            );
            Assert.Empty(Texts(await EvalAsync<JsonElement>(session.Screen, "window.events")));
        });
    }

    [Fact]
    public async Task Sends_repeated_touch_taps_and_dblclick_for_doubleTap_tap_count_and_screen_doubleTapAt_with_accurate_click_details()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/");
            await session.Screen.GetByRole("button", "Go").DoubleTapAsync();
            var doubleEvents = Texts(await EvalAsync<JsonElement>(session.Screen, "window.events"));
            Assert.Contains("dblclick", doubleEvents);
            Assert.Equal(2, doubleEvents.Count(each => each == "touchstart"));
            Assert.Equal(2, doubleEvents.Count(each => each == "touchend"));
            Assert.Equal(new[] { 1, 2 }, Ints(await EvalAsync<JsonElement>(session.Screen, "window.clickDetails")));
        });

        var tripleEvents = await RunTouchAsync("/", async session =>
        {
            await session.Screen.GetByRole("button", "Go").TapAsync(new TapOptions { Count = 3 });
        });
        Assert.Equal(3, tripleEvents.Count(each => each == "touchstart"));
        Assert.Equal(3, tripleEvents.Count(each => each == "touchend"));

        var pointEvents = await RunTouchAsync("/", async session =>
        {
            await session.Screen.DoubleTapAtAsync(new Point(50, 30));
        });
        Assert.Contains("dblclick", pointEvents);
        Assert.Equal(2, pointEvents.Count(each => each == "touchstart"));
    }

    [Fact]
    public async Task Touches_the_point_tap_touches_for_doubleTap_and_longPress_on_an_element_taller_than_the_viewport()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/tall");
            var button = session.Screen.GetByRole("button", "Tall");
            await button.TapAsync();
            await button.DoubleTapAsync();
            await button.LongPressAsync(new LongPressOptions { Duration = TimeSpan.FromMilliseconds(100) });
            var points = Points(await EvalAsync<JsonElement>(session.Screen, "window.touchPoints"));
            Assert.Equal(4, points.Length);
            var tapped = points[0];
            Assert.All(points.Skip(1), point => Assert.Equal(tapped, point));
            Assert.Contains("dblclick", Texts(await EvalAsync<JsonElement>(session.Screen, "window.events")));
        });
    }

    [Fact]
    public async Task Waits_for_an_element_and_its_frame_as_a_click_does_refuses_a_disabled_element_before_it_presses_the_modifiers_a_covered_frame_and_a_frame_that_never_stops_moving()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/aria-disabled");
            await AssertActionFailedAsync(
                () =>
                    session
                        .Screen.GetByRole("button", "Direct")
                        .TapAsync(
                            new ClickOptions
                            {
                                Modifiers = [KeyModifier.Shift],
                                Timeout = TimeSpan.FromMilliseconds(1500),
                            }
                        ),
                contains: "is disabled"
            );
            await AssertActionFailedAsync(
                () =>
                    session
                        .Screen.GetByRole("button", "Direct")
                        .LongPressAsync(
                            new LongPressOptions
                            {
                                Duration = TimeSpan.FromMilliseconds(100),
                                Timeout = TimeSpan.FromMilliseconds(1500),
                            }
                        ),
                contains: "is disabled"
            );
            Assert.Empty(Texts(await EvalAsync<JsonElement>(session.Screen, "window.events")));

            await session.Screen.NavigateAsync("/iframe-blocked");
            await AssertActionFailedAsync(
                () =>
                    FrameLocator(session.Screen, "iframe")
                        .GetByRole("button", "Inside")
                        .TapAsync(new ActionOptions { Timeout = TimeSpan.FromMilliseconds(800) }),
                contains: "something covers the frame"
            );
            Assert.Empty(
                Texts(
                    await EvalAsync<JsonElement>(
                        session.Screen,
                        "document.querySelector(\"iframe\").contentWindow.events"
                    )
                )
            );

            await session.Screen.NavigateAsync("/frame-slid");
            await FrameLocator(session.Screen, "iframe").GetByRole("button", "Inside").TapAsync();
            Assert.Equal(new[] { 1 }, Ints(await EvalAsync<JsonElement>(session.Screen, "window.heard")));

            await session.Screen.NavigateAsync("/frame-sliding");
            await AssertActionFailedAsync(
                () =>
                    FrameLocator(session.Screen, "iframe")
                        .GetByRole("button", "Inside")
                        .TapAsync(new ActionOptions { Timeout = TimeSpan.FromMilliseconds(800) }),
                contains: "still moving"
            );
            Assert.Empty(Ints(await EvalAsync<JsonElement>(session.Screen, "window.heard")));
        });
    }

    [Fact]
    public async Task Does_not_retry_or_chase_a_control_that_re_renders_or_moves_during_doubleTap_multiTap()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/rerender");
            await session.Screen.GetByLabel("Like").DoubleTapAsync();
            Assert.Equal(2, await EvalAsync<int>(session.Screen, "window.clicks"));

            await session.Screen.NavigateAsync("/moving");
            await session.Screen.GetByRole("button", "Move").TapAsync(new TapOptions { Count = 3 });
            Assert.Equal(
                new[] { new[] { 40, 20 }, new[] { 40, 20 }, new[] { 40, 20 } },
                Points(await EvalAsync<JsonElement>(session.Screen, "window.touchPoints"))
            );
        });
    }

    [Fact]
    public async Task Dispatches_touch_hold_for_longPress_without_advancing_click_detail()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/");
            await session
                .Screen.GetByRole("button", "Go")
                .LongPressAsync(new LongPressOptions { Duration = TimeSpan.FromMilliseconds(250) });
            var times = TimedLog(await EvalAsync<JsonElement>(session.Screen, "window.touchTimes"));
            Assert.Equal(new[] { "touchstart", "touchend" }, times.Select(entry => entry.Type));
            Assert.True(times[1].At - times[0].At >= 220);
            var events = Texts(await EvalAsync<JsonElement>(session.Screen, "window.events"));
            Assert.Equal(new[] { "touchstart", "touchend" }, events.Take(2));
            Assert.DoesNotContain("dblclick", events);
        });
    }

    [Fact]
    public async Task Cancels_a_long_press_the_step_timeout_cuts_short_just_before_the_step_ends()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/");
            await EvalAsync(
                session.Screen,
                "addEventListener('touchcancel', () => { window.cancelledAt = performance.timeOrigin + performance.now(); })"
            );
            var startedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            await Assert.ThrowsAnyAsync<Exception>(() =>
                session
                    .Screen.GetByRole("button", "Go")
                    .LongPressAsync(
                        new LongPressOptions
                        {
                            Duration = TimeSpan.FromMilliseconds(5000),
                            Timeout = TimeSpan.FromMilliseconds(1200),
                        }
                    )
            );
            Assert.Equal(
                new[] { "touchstart", "touchcancel" },
                Texts(await EvalAsync<JsonElement>(session.Screen, "window.events"))
            );
            // The hold ends 100 ms before the step's timeout, which leaves the cancel the time it takes to reach the page.
            var held = (await EvalAsync<double>(session.Screen, "window.cancelledAt")) - startedAt;
            Assert.True(held > 900, "held " + held + " ms");
            Assert.True(held < 1200, "held " + held + " ms");
        });
    }

    [Fact]
    public async Task Drags_with_a_touch_that_holds_the_source_moves_onto_the_destination_and_lifts()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/drag");
            await session.Screen.GetByRole("button", "Card").DragToAsync(session.Screen.GetByRole("region", "Drop"));
            var dragLog = TouchLog(await EvalAsync<JsonElement>(session.Screen, "window.drag"));
            Assert.Equal(("touchstart", 60d, 40d), dragLog[0]);
            Assert.Equal(("touchend", 260d, 40d), dragLog[^1]);
            Assert.Contains(dragLog, entry =>
                entry.Type == "touchmove" && entry.X >= 220 && entry.X < 300 && entry.Y >= 20 && entry.Y < 60
            );
            var times = TimedLog(await EvalAsync<JsonElement>(session.Screen, "window.dragTimes"));
            var down = times[0].At;
            var moved = times.First(entry => entry.Type == "touchmove").At;
            Assert.True(moved - down >= 50);

            await EvalAsync(session.Screen, "window.drag = []");
            await session.Screen.SwipeAsync(
                new SwipePathOptions
                {
                    From = new Point(40, 120),
                    To = new Point(240, 120),
                    Duration = TimeSpan.FromMilliseconds(100),
                }
            );
            var swipeLog = TouchLog(await EvalAsync<JsonElement>(session.Screen, "window.drag"));
            Assert.Equal(("touchstart", 40d, 120d), swipeLog[0]);
            Assert.Equal(("touchend", 240d, 120d), swipeLog[^1]);
            Assert.Contains(swipeLog, entry => entry.Type == "touchmove");
        });
    }

    [Fact]
    public async Task Has_the_page_count_the_lift_of_a_tap_long_press_drag_and_swipe_between_two_points_by_the_time_each_step_returns()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/lift");
            var card = session.Screen.GetByRole("button", "Card");
            await card.TapAsync();
            Assert.Equal(1, await EvalAsync<int>(session.Screen, "window.lifts"));
            await card.LongPressAsync(new LongPressOptions { Duration = TimeSpan.FromMilliseconds(100) });
            Assert.Equal(2, await EvalAsync<int>(session.Screen, "window.lifts"));
            await card.DragToAsync(session.Screen.GetByRole("region", "Drop"));
            Assert.Equal(3, await EvalAsync<int>(session.Screen, "window.lifts"));
            await session.Screen.SwipeAsync(
                new SwipePathOptions
                {
                    From = new Point(40, 120),
                    To = new Point(240, 120),
                    Duration = TimeSpan.FromMilliseconds(100),
                }
            );
            Assert.Equal(4, await EvalAsync<int>(session.Screen, "window.lifts"));
        });
    }

    [Fact]
    public async Task Completes_a_tap_drag_or_directional_swipe_within_its_timeout_when_its_lift_opens_an_alert_the_dialog_handler_answers_only_after_that_timeout()
    {
        Func<E2ESession, Task>[] runs =
        [
            session =>
                session
                    .Screen.GetByRole("button", "Card")
                    .TapAsync(new ClickOptions { Timeout = TimeSpan.FromMilliseconds(1200) }),
            session =>
                session
                    .Screen.GetByRole("button", "Card")
                    .DragToAsync(
                        session.Screen.GetByRole("region", "Drop"),
                        new ActionOptions { Timeout = TimeSpan.FromMilliseconds(1200) }
                    ),
            session =>
                session
                    .Screen.GetByRole("list")
                    .SwipeAsync(
                        new SwipeOptions
                        {
                            Direction = ScrollDirection.Down,
                            Duration = TimeSpan.FromMilliseconds(100),
                            Timeout = TimeSpan.FromMilliseconds(1200),
                        }
                    ),
        ];
        foreach (var (run, index) in runs.Select((each, index) => (each, index)))
        {
            await WithAsync(async session =>
            {
                await session.Screen.NavigateAsync("/lift-alert");
                var types = new ConcurrentQueue<DialogType>();
                var started = Stopwatch.StartNew();
                await session
                    .Web()
                    .OnDialogAsync(async dialog =>
                    {
                        types.Enqueue(dialog.Type);
                        // A handler slower than the step's timeout.
                        await Task.Delay(1600);
                        await dialog.AcceptAsync();
                    });
                await run(session);
                Assert.True(
                    started.ElapsedMilliseconds < 1200,
                    "run " + index + " took " + started.ElapsedMilliseconds + " ms"
                );
                // .NET-only: the handler is dispatched on its own task, so it can start a moment after the call returns.
                await PollAsync(() => Task.FromResult(types.Count), count => count > 0);
                Assert.Equal(new[] { DialogType.Alert }, types.ToArray());
            });
        }
    }

    [Fact]
    public async Task Taps_a_control_the_page_remounts_as_the_touch_presses_it_and_the_remounted_control_gets_the_click()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/remount");
            await session.Screen.GetByRole("button", "Pay").TapAsync();
            await session.Screen.GetByRole("button", "Pay").TapAsync();
            Assert.Equal(new[] { "pressed", "pressed" }, await EvalAsync<string[]>(session.Screen, "window.paid"));
        });
    }

    [Fact]
    public async Task Lifts_the_finger_of_a_tap_whose_touch_the_page_holds_past_its_timeout_before_a_later_tap_so_the_later_tap_lands()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/blocking-touch");
            await Assert.ThrowsAnyAsync<Exception>(() =>
                session
                    .Screen.GetByRole("button", "Block")
                    .TapAsync(new ActionOptions { Timeout = TimeSpan.FromMilliseconds(500) })
            );
            await session.Screen.TapAtAsync(new Point(100, 150));
            Assert.Equal(new[] { "Other" }, Texts(await EvalAsync<JsonElement>(session.Screen, "window.heard")));
        });
    }

    [Fact]
    public async Task Fails_a_swipe_whose_touch_the_page_holds_past_its_timeout_as_a_touch_cut_short_and_lifts_its_finger()
    {
        await WithAsync(
            async session =>
            {
                await session.Screen.NavigateAsync("/briefly-blocking-touch");
                await AssertActionFailedAsync(
                    () =>
                        session.Screen.SwipeAsync(
                            new SwipePathOptions { From = new Point(100, 80), To = new Point(100, 20) }
                        ),
                    contains: "the touch was cancelled before it ended"
                );
                await session.Screen.TapAtAsync(new Point(100, 150));
                Assert.Equal(new[] { "Other" }, Texts(await EvalAsync<JsonElement>(session.Screen, "window.heard")));
            },
            actionTimeout: TimeSpan.FromMilliseconds(500)
        );
    }

    [Fact]
    public async Task Taps_a_point_with_a_timeout_of_a_tenth_of_a_second()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/blocking-touch");
            await session.Screen.TapAtAsync(
                new Point(100, 150),
                new ActionOptions { Timeout = TimeSpan.FromMilliseconds(100) }
            );
            Assert.Equal(new[] { "Other" }, Texts(await EvalAsync<JsonElement>(session.Screen, "window.heard")));
        });
    }

    [Fact]
    public async Task Fails_a_paced_swipe_that_outlasts_the_step_timeout_as_a_timeout_with_the_finger_lifted()
    {
        await WithAsync(
            async session =>
            {
                await session.Screen.NavigateAsync("/drag");
                await AssertActionFailedAsync(
                    () =>
                        session.Screen.SwipeAsync(
                            new SwipePathOptions
                            {
                                From = new Point(40, 120),
                                To = new Point(240, 120),
                                Duration = TimeSpan.FromMilliseconds(10_000),
                            }
                        ),
                    contains: "timed out"
                );
                var dragLog = TouchLog(await EvalAsync<JsonElement>(session.Screen, "window.drag"));
                Assert.Equal("touchcancel", dragLog[^1].Type);
            },
            actionTimeout: TimeSpan.FromMilliseconds(4_000)
        );
    }

    [Fact]
    public async Task Refuses_a_touch_drag_onto_a_covered_destination_before_any_touch()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/blocked-drag");
            // The source's checks and the destination's come out of one timeout, and the cover is found only once the destination
            // is hit-tested: on a slow runner, 500 ms ran out on the source's checks first.
            await AssertActionFailedAsync(
                () =>
                    session
                        .Screen.GetByRole("button", "Card")
                        .DragToAsync(
                            session.Screen.GetByRole("region", "Drop"),
                            new ActionOptions { Timeout = TimeSpan.FromMilliseconds(1500) }
                        ),
                contains: "would receive the click"
            );
            Assert.Empty(Texts(await EvalAsync<JsonElement>(session.Screen, "window.events")));
        });
    }

    [Fact]
    public async Task Refuses_a_touch_drag_whose_source_something_covers_while_it_waits_for_the_destination()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/cover-source");
            await AssertActionFailedAsync(
                () =>
                    session
                        .Screen.GetByRole("button", "Card")
                        .DragToAsync(
                            session.Screen.GetByRole("region", "Drop"),
                            new ActionOptions { Timeout = TimeSpan.FromMilliseconds(3000) }
                        ),
                contains: "would receive the click"
            );
            Assert.Empty(Texts(await EvalAsync<JsonElement>(session.Screen, "window.touched")));
        });
    }

    [Fact]
    public async Task Fails_a_touch_drag_whose_drop_target_its_touch_covers_as_input_that_may_have_reached_the_page()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/cover-on-touch");
            await AssertActionFailedAsync(
                () =>
                    session
                        .Screen.GetByRole("button", "Card")
                        .DragToAsync(
                            session.Screen.GetByRole("region", "Drop"),
                            new ActionOptions { Timeout = TimeSpan.FromMilliseconds(1000) }
                        ),
                matches: @"the drop target .*would receive the click, and the source was already pressed"
            );
            Assert.Equal(
                new[] { "touchstart", "touchcancel" },
                Texts(await EvalAsync<JsonElement>(session.Screen, "window.events"))
            );
        });
    }

    [Fact]
    public async Task Drags_a_draggable_element_with_touch_events_and_starts_no_HTML_drag_and_drop()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/draggable");
            await session.Screen.GetByRole("button", "Card").DragToAsync(session.Screen.GetByRole("region", "Drop"));
            Assert.Equal(
                new[] { "touchstart", "touchend" },
                Texts(await EvalAsync<JsonElement>(session.Screen, "window.seen"))
            );
        });
    }

    [Fact]
    public async Task Taps_a_custom_file_chooser_button_with_touch_events_during_setInputFiles()
    {
        var events = await RunTouchAsync("/upload", async session =>
        {
            await session
                .Screen.GetByRole("button", "Upload")
                .SetInputFilesAsync(new FilePayload("note.txt", "text/plain", "hello"u8.ToArray()));
            Assert.Equal("note.txt", await EvalAsync<string>(session.Screen, "window.uploaded"));
        });
        Assert.Equal(new[] { "touchstart", "touchend", "click" }, events.Take(3));
    }

    [Fact]
    public async Task Keeps_click_dblclick_hover_and_secondaryTap_on_the_mouse_with_no_touch_events()
    {
        var clickEvents = await RunTouchAsync("/", async session =>
        {
            await session.Screen.GetByRole("button", "Go").ClickAsync();
        });
        Assert.Equal(new[] { "click" }, clickEvents);

        var dblclickEvents = await RunTouchAsync("/", async session =>
        {
            await session.Screen.GetByRole("button", "Go").DblClickAsync();
        });
        Assert.Equal(new[] { "click", "click", "dblclick" }, dblclickEvents);

        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/");
            var go = session.Screen.GetByRole("button", "Go");
            await go.HoverAsync();
            Assert.True(await EvalAsync<int>(session.Screen, "window.mousePoints.length") > 0);
            await EvalAsync(
                session.Screen,
                "(window.menus = [], document.addEventListener(\"contextmenu\", (event) => { event.preventDefault(); window.menus.push(event.button); }))"
            );
            await go.SecondaryTapAsync();
            Assert.Equal(new[] { 2 }, Ints(await EvalAsync<JsonElement>(session.Screen, "window.menus")));
            Assert.Empty(Texts(await EvalAsync<JsonElement>(session.Screen, "window.events")));
        });
    }

    [Fact]
    public async Task Moves_the_mouse_back_onto_an_element_it_hovered_before_a_touch_tap_elsewhere_before_it_clicks_it()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/hover-moves");
            await session.Screen.GetByRole("button", "Go").HoverAsync();
            await session.Screen.GetByRole("button", "Other").TapAsync();
            await EvalAsync(session.Screen, "window.armed = true");
            await session.Screen.GetByRole("button", "Go").ClickAsync();
            Assert.Equal(new[] { "other", "go" }, Texts(await EvalAsync<JsonElement>(session.Screen, "window.hits")));
            Assert.Equal(
                "600px",
                await EvalAsync<string>(session.Screen, "document.getElementById(\"go\").style.left")
            );
        });
    }

    [Fact]
    public async Task Scrolls_the_page_from_a_control_shorter_than_the_pan_slop_instead_of_clicking_it()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/short-swipe");
            await session
                .Screen.GetByRole("button", "Short")
                .SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down });
            Assert.True(await EvalAsync<double>(session.Screen, "window.scrollY") >= 12);
            Assert.Equal(0, await EvalAsync<int>(session.Screen, "window.clicks"));
        });
    }

    [Fact]
    public async Task Treats_touch_gestures_that_close_their_own_popup_tab_as_succeeded_at_whatever_point_the_tab_closes()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/popup-opener");
            Func<WindowScreen, Task>[] gestures =
            [
                popup => popup.GetByRole("button", "CloseClick").TapAsync(),
                popup => popup.GetByRole("button", "CloseDown").DoubleTapAsync(),
                popup => popup.GetByRole("button", "CloseDown").TapAsync(new TapOptions { Count = 3 }),
                popup =>
                    popup
                        .GetByRole("button", "CloseDown")
                        .LongPressAsync(new LongPressOptions { Duration = TimeSpan.FromMilliseconds(200) }),
                popup => popup.GetByRole("button", "CloseDown").DragToAsync(popup.GetByRole("region", "Drop")),
                popup => popup.GetByRole("list").SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down }),
                async popup =>
                {
                    await EvalAsync(popup, "document.addEventListener(\"touchstart\", () => window.close())");
                    await popup.SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down });
                },
            ];
            foreach (var gesture in gestures)
            {
                var popup = await ((WindowContext)session.Context.Context!).WaitForScreenAsync(() =>
                    session.Screen.GetByRole("button", "Open").TapAsync()
                );
                await gesture(popup);
            }
        });
    }

    [Fact]
    public async Task Swipes_a_list_whose_touch_takes_the_page_to_another_document_and_is_done()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/swipe-leaves");
            await session.Screen.GetByRole("list").SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down });
            var path = await PollAsync(
                () => EvalAsync<string>(session.Screen, "location.pathname"),
                current => current == "/"
            );
            Assert.Equal("/", path);
        });
    }

    [Fact]
    public async Task Taps_the_element_where_a_held_modifier_moves_it()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/shift-moves");
            await session
                .Screen.GetByRole("button", "Go")
                .DoubleTapAsync(new ClickOptions { Modifiers = [KeyModifier.Shift] });
            Assert.Equal(
                new[] { "go+shift", "go+shift" },
                Texts(await EvalAsync<JsonElement>(session.Screen, "window.hits"))
            );
        });
    }

    [Fact]
    public async Task Leaves_a_key_the_test_holds_down_when_a_tap_asks_for_it_too_temporarily_replaces_other_held_modifiers_and_restores_them_afterward()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/held-keys");
            await session.Web().Keyboard.DownAsync("Shift");
            await session
                .Screen.GetByRole("button", "Go")
                .TapAsync(new ClickOptions { Modifiers = [KeyModifier.Shift] });
            await session
                .Screen.GetByRole("button", "Go")
                .TapAsync(new ClickOptions { Modifiers = [KeyModifier.Shift, KeyModifier.Alt] });
            await session.Screen.GetByRole("button", "Go").TapAsync(new ClickOptions { Modifiers = [KeyModifier.Alt] });
            await session.Screen.GetByRole("button", "Go").ClickAsync();
            await session.Web().Keyboard.UpAsync("Shift");
            var seen = Texts(await EvalAsync<JsonElement>(session.Screen, "window.seen"));
            Assert.Equal(
                new[]
                {
                    "keydown:Shift+shift",
                    "keydown:Alt+shift+alt",
                    "keyup:Alt+shift",
                    "keyup:Shift",
                    "keydown:Alt+alt",
                    "keyup:Alt",
                    "keydown:Shift+shift",
                    "keyup:Shift",
                },
                seen.Where(entry => entry.StartsWith("key", StringComparison.Ordinal))
            );
            Assert.Equal(
                new[] { "click+shift", "click+shift+alt", "click+alt", "click+shift" },
                seen.Where(entry => entry.StartsWith("click", StringComparison.Ordinal))
            );
        });
    }

    [Fact]
    public async Task Swipes_a_page_at_least_its_distance_of_the_viewport_whether_or_not_its_touch_listeners_block_scrolling()
    {
        foreach (var route in new[] { "/scroll-passive", "/scroll-blocking" })
        {
            foreach (var distance in new[] { 0.5, 0.75 })
            {
                await WithAsync(async session =>
                {
                    await session.Screen.NavigateAsync(route);
                    await session.Screen.SwipeAsync(
                        new SwipeOptions { Direction = ScrollDirection.Down, Distance = distance }
                    );
                    var height = await EvalAsync<double>(session.Screen, "window.innerHeight");
                    var scrolled = await SettledAsync(session, "window.scrollY");
                    Assert.True(scrolled >= Math.Round(height * distance), route + " " + distance);
                });
            }
        }
    }

    [Fact]
    public async Task Swipes_a_list_taller_than_the_viewport_its_whole_distance_in_more_drags_once_the_viewport_cuts_a_drag_short()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/tall-list");
            await session
                .Screen.GetByRole("list")
                .SwipeAsync(
                    new SwipeOptions
                    {
                        Direction = ScrollDirection.Down,
                        Distance = 0.65,
                        Duration = TimeSpan.FromMilliseconds(2000),
                        Timeout = TimeSpan.FromMilliseconds(10_000),
                    }
                );
            Assert.True(await SettledAsync(session, ListTop) >= 0.65 * 1400);
        });
    }

    [Fact]
    public async Task Swipes_an_element_a_fixed_footer_covers_where_the_swipe_would_start_once_the_element_is_clear_of_it()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/footer-list");
            await session.Screen.GetByRole("list").SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down });
            Assert.True(await EvalAsync<double>(session.Screen, ListTop) >= 150);
        });
    }

    [Fact]
    public async Task Scrolls_a_list_that_peeks_in_at_the_edge_of_the_viewport_into_view_before_it_swipes_it()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/peeking-list");
            await session.Screen.GetByRole("list").SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Up });
            Assert.True(await EvalAsync<double>(session.Screen, ListTop) <= 400);
        });
    }

    [Fact]
    public async Task Swipes_a_list_in_a_drawer_once_the_drawer_has_slid_into_place()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/drawer");
            await EvalAsync(session.Screen, "document.getElementById(\"drawer\").classList.add(\"open\")");
            await session.Screen.GetByRole("list").SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down });
            Assert.True(await EvalAsync<double>(session.Screen, ListTop) >= 200);
        });
    }

    [Fact]
    public async Task Refuses_to_swipe_a_list_that_only_touches_the_edge_of_the_viewport_and_touches_nothing()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/list-at-edge");
            await AssertActionFailedAsync(
                () =>
                    session
                        .Screen.GetByRole("list")
                        .SwipeAsync(
                            new SwipeOptions
                            {
                                Direction = ScrollDirection.Down,
                                Timeout = TimeSpan.FromMilliseconds(800),
                            }
                        ),
                contains: "outside the viewport"
            );
            Assert.False(await EvalAsync<bool>(session.Screen, "window.touched ?? false"));
        });
    }

    [Theory]
    [InlineData("/hidden-list-below")]
    [InlineData("/empty-list-below")]
    public async Task Refuses_to_swipe_a_list_below_the_fold_that_shows_nothing_without_scrolling_the_page_to_it(
        string route
    )
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync(route);
            await AssertActionFailedAsync(() =>
                CssLocator(session.Screen, "[role=\"list\"]")
                    .SwipeAsync(
                        new SwipeOptions { Direction = ScrollDirection.Down, Timeout = TimeSpan.FromMilliseconds(800) }
                    )
            );
            Assert.Equal(0, await EvalAsync<double>(session.Screen, "window.scrollY"));
        });
    }

    [Fact]
    public async Task Swipes_a_list_in_a_frame_once_the_frame_has_slid_into_place()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/frame-drawer");
            await EvalAsync(session.Screen, "document.querySelector(\"iframe\").classList.add(\"open\")");
            await FrameLocator(session.Screen, "iframe")
                .GetByRole("list")
                .SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down });
            Assert.Equal(0, await EvalAsync<double>(session.Screen, "window.frameAt"));
            Assert.True(await EvalAsync<double>(session.Screen, FrameListTop) >= 200);
        });
    }

    // Partial: upstream also swipes a list in a frame sandboxed without scripts. The port's in-page probes run in the page's world, where nothing
    // calls back in such a frame, so that route is left out (#4362).
    [Fact]
    public async Task Partial_Swipes_a_list_in_a_mirrored_frame_and_in_a_frame_the_page_covers_where_the_swipe_would_start_until_the_frame_scrolls_clear()
    {
        await WithAsync(async session =>
        {
            foreach (var route in new[] { "/mirrored-list", "/covered-frame-list" })
            {
                await session.Screen.NavigateAsync(route);
                await FrameLocator(session.Screen, "iframe")
                    .GetByRole("list")
                    .SwipeAsync(
                        new SwipeOptions { Direction = ScrollDirection.Down, Timeout = TimeSpan.FromMilliseconds(3000) }
                    );
                Assert.True(await EvalAsync<double>(session.Screen, FrameListTop) >= 150, route);
            }
        });
    }

    [Fact]
    public async Task Scrolls_a_cross_origin_frame_below_the_fold_into_view_and_swipes_the_list_inside_it()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/list-below-fold");
            await FrameLocator(session.Screen, "iframe")
                .GetByRole("list")
                .SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down });
            var top = await PollAsync(() => EvalAsync<double>(session.Screen, "window.listTop"), value => value >= 200);
            Assert.True(top >= 200);
        });
    }

    [Fact]
    public async Task Swipes_an_element_and_the_list_under_the_viewport_centre_at_least_their_distance_of_the_list_in_equal_drags_of_at_most_0_65_of_it()
    {
        await WithAsync(async session =>
        {
            (double Distance, int Drags)[] cases = [(0.5, 1), (0.65, 1), (0.6501, 2), (0.75, 2), (1, 2)];
            foreach (var (distance, drags) in cases)
            {
                var label = distance.ToString(System.Globalization.CultureInfo.InvariantCulture);
                // Each drag moves the finger as far as its share of the scroll, and further by the few pixels Chromium waits before a touch pans.
                var travel = 200 * distance / drags;
                async Task ExpectDragsAsync()
                {
                    var moved = await StrokesAsync(session);
                    Assert.Equal(drags, moved.Length);
                    foreach (var each in moved)
                    {
                        Assert.True(each >= travel, label + ": " + each + " < " + travel);
                        Assert.True(each <= travel + 20, label + ": " + each + " > " + (travel + 20));
                    }
                }

                await session.Screen.NavigateAsync("/list");
                await session
                    .Screen.GetByRole("list")
                    .SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down, Distance = distance });
                await ExpectDragsAsync();
                var first = await SettledAsync(session, ListTop);
                Assert.True(first >= 200 * distance, label);

                // A viewport swipe is sized by the list under the viewport's centre, which it scrolls.
                await EvalAsync(session.Screen, "window.strokes = []");
                await session.Screen.SwipeAsync(
                    new SwipeOptions { Direction = ScrollDirection.Down, Distance = distance }
                );
                await ExpectDragsAsync();
                Assert.True(await SettledAsync(session, ListTop) >= first + 200 * distance, label);
                Assert.True(await EvalAsync<double>(session.Screen, "window.scrollY") == 0, label);
            }
        });
    }

    [Fact]
    public async Task Ends_a_swipe_of_two_drags_whose_first_drag_takes_the_page_to_another_document_and_sends_that_document_no_drag()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/swipe-navigates");
            await session
                .Screen.GetByRole("list")
                .SwipeAsync(
                    new SwipeOptions
                    {
                        Direction = ScrollDirection.Down,
                        Distance = 1,
                        Duration = TimeSpan.FromMilliseconds(1000),
                    }
                );
            var path = await PollAsync(
                () => EvalAsync<string>(session.Screen, "location.pathname"),
                current => current == "/swiped"
            );
            Assert.Equal("/swiped", path);
            Assert.Equal(0, await EvalAsync<int>(session.Screen, "window.touches"));
        });
    }

    [Fact]
    public async Task Ends_a_swipe_of_two_drags_on_a_list_in_a_frame_whose_first_drag_takes_the_frame_to_another_document_and_sends_that_document_no_drag()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/frame-swipe-navigates");
            await FrameLocator(session.Screen, "iframe")
                .GetByRole("list")
                .SwipeAsync(
                    new SwipeOptions
                    {
                        Direction = ScrollDirection.Down,
                        Distance = 1,
                        Duration = TimeSpan.FromMilliseconds(1000),
                    }
                );
            var path = await PollAsync(
                () =>
                    EvalAsync<string>(
                        session.Screen,
                        "document.querySelector(\"iframe\").contentWindow.location.pathname"
                    ),
                current => current == "/swiped"
            );
            Assert.Equal("/swiped", path);
            Assert.Equal(
                0,
                await EvalAsync<int>(session.Screen, "document.querySelector(\"iframe\").contentWindow.touches")
            );
        });
    }

    [Fact]
    public async Task Starts_a_viewport_swipe_on_the_scroll_container_under_the_viewport_centre_when_the_container_ends_just_past_the_centre()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/pane-past-centre");
            await session.Screen.SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down });
            var height = await EvalAsync<double>(
                session.Screen,
                "document.querySelector('[role=\"list\"]').clientHeight"
            );
            Assert.True(await SettledAsync(session, ListTop) >= height * 0.5);
            Assert.Equal(0, await EvalAsync<double>(session.Screen, "window.scrollY"));
        });
    }

    [Fact]
    public async Task Keeps_a_viewport_swipe_on_the_measured_viewport_when_a_nested_scroller_covers_the_bottom_edge()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/viewport-nested-bottom");
            await session.Screen.SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down });
            Assert.True(await SettledAsync(session, "window.scrollY") > 0);
            Assert.Equal(0, await EvalAsync<double>(session.Screen, "document.getElementById(\"nested\").scrollTop"));

            // The band and the frame start 280 px above the 720 px viewport's bottom edge.
            foreach (var route in new[] { "/pan-up-bottom", "/no-pan-bottom", "/frame-bottom" })
            {
                await session.Screen.NavigateAsync(route);
                await session.Screen.SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down });
                var points = Points(await EvalAsync<JsonElement>(session.Screen, "window.touchPoints"));
                Assert.True(points[0][1] < 440, route);
                Assert.True(await SettledAsync(session, "window.scrollY") > 0, route);
            }
        });
    }

    [Fact]
    public async Task Swipes_the_viewport_its_whole_distance_when_its_first_drag_brings_a_pane_under_the_centre_or_when_an_iframe_fills_the_viewport()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/pane-on-scroll");
            await session.Screen.SwipeAsync(
                new SwipeOptions
                {
                    Direction = ScrollDirection.Down,
                    Distance = 1,
                    Duration = TimeSpan.FromMilliseconds(1000),
                }
            );
            Assert.Equal(2, (await StrokesAsync(session)).Length);
            Assert.True(await SettledAsync(session, "window.scrollY") >= 720);
            Assert.Equal(0, await EvalAsync<double>(session.Screen, "document.getElementById(\"pane\").scrollTop"));

            await session.Screen.NavigateAsync("/full-frame");
            await session.Screen.SwipeAsync(
                new SwipeOptions
                {
                    Direction = ScrollDirection.Down,
                    Distance = 1,
                    Duration = TimeSpan.FromMilliseconds(1000),
                }
            );
            Assert.Equal(
                2,
                await EvalAsync<int>(session.Screen, "document.querySelector(\"iframe\").contentWindow.strokes.length")
            );
            Assert.True(await SettledAsync(session, "document.querySelector(\"iframe\").contentWindow.scrollY") >= 720);
        });
    }

    [Fact]
    public async Task Ends_a_swipe_of_two_drags_as_done_when_its_first_drag_closes_the_drawer_the_list_is_in_or_removes_the_list()
    {
        await WithAsync(async session =>
        {
            foreach (var route in new[] { "/drawer-closes", "/list-leaves" })
            {
                await session.Screen.NavigateAsync(route);
                await session
                    .Screen.GetByRole("list")
                    .SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down, Distance = 1 });
                Assert.Single(await StrokesAsync(session));
                Assert.True(await SettledAsync(session, "window.scrollY") == 0, route);
            }
        });
    }

    [Fact]
    public async Task Scrolls_a_list_further_on_a_shorter_swipe_which_lifts_the_finger_faster()
    {
        await WithAsync(async session =>
        {
            var scrolled = new List<double>();
            foreach (var duration in new[] { 2000, 100 })
            {
                await session.Screen.NavigateAsync("/list");
                await session
                    .Screen.GetByRole("list")
                    .SwipeAsync(
                        new SwipeOptions
                        {
                            Direction = ScrollDirection.Down,
                            Duration = TimeSpan.FromMilliseconds(duration),
                        }
                    );
                scrolled.Add(await SettledAsync(session, ListTop));
            }

            Assert.True(scrolled[0] >= 100);
            Assert.True(scrolled[1] > scrolled[0]);
        });
    }

    [Fact]
    public async Task Lets_a_list_coast_after_a_short_swipe_while_the_test_process_is_too_busy_to_send_each_move_on_time()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/list");
            var list = session.Screen.GetByRole("list");
            using var busy = new CancellationTokenSource();
            // Upstream blocks its event loop 50 ms at a time. Here the thread pool, which runs the gesture's pacing, is blocked the
            // same way: one work item per core, so each continuation waits about 50 ms for a thread. The items sleep instead of
            // spinning, so they take no CPU from the browser or from the tests that run in parallel.
            void Block(object? state)
            {
                Thread.Sleep(50);
                if (!busy.IsCancellationRequested)
                {
                    ThreadPool.UnsafeQueueUserWorkItem(Block, null);
                }
            }

            for (var index = 0; index < Environment.ProcessorCount; index++)
            {
                ThreadPool.UnsafeQueueUserWorkItem(Block, null);
            }

            try
            {
                await list.SwipeAsync(
                    new SwipeOptions
                    {
                        Direction = ScrollDirection.Down,
                        Distance = 0.5,
                        Duration = TimeSpan.FromMilliseconds(100),
                    }
                );
            }
            finally
            {
                await busy.CancelAsync();
            }

            var scrolled = await SettledAsync(session, ListTop);
            Assert.True(scrolled > 200, $"scrolled {scrolled}");
            Assert.True(scrolled < 600, $"scrolled {scrolled}");
        });
    }

    [Fact]
    public async Task Swipes_and_drags_inside_inline_display_contents_svg_scaled_up_and_zoomed_ancestors_that_clip_their_overflow()
    {
        await WithAsync(async session =>
        {
            foreach (
                var route in new[]
                {
                    "/wrapped-inline",
                    "/wrapped-contents",
                    "/wrapped-svg",
                    "/wrapped-scaled",
                    "/wrapped-zoomed",
                }
            )
            {
                await session.Screen.NavigateAsync(route);
                await session
                    .Screen.GetByRole("list")
                    .SwipeAsync(
                        new SwipeOptions { Direction = ScrollDirection.Down, Timeout = TimeSpan.FromMilliseconds(3000) }
                    );
                Assert.True(await EvalAsync<double>(session.Screen, ListTop) > 0, route);
                await EvalAsync(session.Screen, "window.events = []");
                await session
                    .Screen.GetByRole("button", "Card")
                    .DragToAsync(
                        session.Screen.GetByRole("region", "Drop"),
                        new ActionOptions { Timeout = TimeSpan.FromMilliseconds(3000) }
                    );
                var events = Texts(await EvalAsync<JsonElement>(session.Screen, "window.events"));
                Assert.Contains("touchstart", events);
                Assert.Contains("touchmove", events);
                Assert.Contains("touchend", events);
            }
        });
    }

    [Fact]
    public async Task Starts_an_element_swipe_on_the_part_a_clipping_ancestor_or_the_parent_viewport_leaves_on_screen()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/clipped-list");
            await session.Screen.GetByRole("list").SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down });
            var points = Points(await EvalAsync<JsonElement>(session.Screen, "window.touchPoints"));
            Assert.True(points[0][1] >= 300);
            Assert.True(points[0][1] < 500);
            Assert.True(await EvalAsync<double>(session.Screen, ListTop) > 200);
        });
    }

    [Fact]
    public async Task Scrolls_a_list_inside_a_frame_with_a_swipe_and_leaves_the_page_around_the_frame_where_it_was()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/iframe-list");
            await FrameLocator(session.Screen, "iframe")
                .GetByRole("list")
                .SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down });
            Assert.Equal(0, await EvalAsync<double>(session.Screen, "window.scrollY"));
            Assert.True(await EvalAsync<double>(session.Screen, FrameListTop) > 0);
        });
    }

    [Fact]
    public async Task Follows_a_link_a_touch_tap_opens_so_the_next_step_reads_the_new_page()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/nav");
            await session.Screen.GetByRole("link", "Next").TapAsync();
            Assert.Equal(_site.Origin + "/slow", await UrlAsync(session.Screen));
            Assert.Equal("Next", await session.Screen.GetByRole("heading", "Next").TextContentAsync());
        });
    }

    [Fact]
    public async Task Selects_no_text_with_a_triple_tap_where_a_triple_click_selects_the_paragraph()
    {
        await WithAsync(async session =>
        {
            await session.Screen.NavigateAsync("/paragraph");
            var paragraph = session.Screen.GetByText("The quick brown fox jumps over the lazy dog.");
            await paragraph.TapAsync(new TapOptions { Count = 3 });
            Assert.Equal("", await EvalAsync<string>(session.Screen, "getSelection().toString()"));
            await paragraph.ClickAsync(new TapOptions { Count = 3 });
            Assert.Equal(
                "The quick brown fox jumps over the lazy dog.",
                (await EvalAsync<string>(session.Screen, "getSelection().toString()"))?.Trim()
            );
        });
    }

    [Fact]
    public async Task Sends_the_agents_tap_to_the_page_as_a_touch()
    {
        await WithAsync(
            async session =>
            {
                await session.Screen.NavigateAsync("/agent");
                await session.Agent.ActAsync("tap Go");
                Assert.Equal(
                    new[] { "pointerdown:touch", "touchstart" },
                    Texts(await EvalAsync<JsonElement>(session.Screen, "window.heard"))
                );
            },
            agents: new Dictionary<string, AgentOptions> { ["default"] = new AgentOptions { Executor = TapGo() } }
        );
    }

    [Fact]
    public async Task Scrolls_the_page_with_a_touch_swipe_when_the_agent_scrolls_at_least_as_far_as_a_wheel_swipe_scrolls()
    {
        await WithAsync(
            async session =>
            {
                await session.Screen.NavigateAsync("/agent");
                await session.Agent.ActAsync("scroll down", new ActOptions { Agent = "scroll" });
                var read = await EvalAsync<JsonElement>(session.Screen, "[window.scrollY, window.innerHeight]");
                var scrolled = NumberAt(read, 0);
                var height = NumberAt(read, 1);
                // The agent scrolls half the viewport, and the page coasts on once the finger lifts.
                Assert.True(scrolled >= Math.Round(height * 0.5));
                Assert.Equal(
                    new[] { "pointerdown:touch", "touchstart" },
                    Texts(await EvalAsync<JsonElement>(session.Screen, "window.heard"))
                );
            },
            agents: new Dictionary<string, AgentOptions>
            {
                ["default"] = new AgentOptions { Executor = TapGo() },
                ["scroll"] = new AgentOptions { Executor = ScrollDown() },
            }
        );
    }

    [Fact]
    public async Task Reports_a_touch_screen_and_touch_media_queries_to_the_page_including_after_a_full_page_screenshot()
    {
        foreach (var expected in new[] { true, false })
        {
            await WithAsync(
                async session =>
                {
                    await session.Screen.NavigateAsync("/");
                    const string readExpression =
                        "({ maxTouchPoints: navigator.maxTouchPoints > 0, onTouchStart: 'ontouchstart' in window, coarse: matchMedia('(pointer: coarse)').matches, noHover: matchMedia('(hover: none)').matches })";
                    async Task<JsonElement?> ReadAsync() =>
                        await EvalAsync<JsonElement>(session.Screen, readExpression);

                    var read = await ReadAsync();
                    foreach (var flag in new[] { "maxTouchPoints", "onTouchStart", "coarse", "noHover" })
                    {
                        Assert.Equal(expected, FlagAt(read, flag));
                    }

                    if (expected)
                    {
                        // Taller than the 720 px viewport, so the screenshot captures beyond it.
                        await EvalAsync(session.Screen, "document.body.style.height = '2000px'");
                        await session.Screen.ScreenshotAsync(new AppScreenshotOptions { FullPage = true });
                        var after = await ReadAsync();
                        foreach (var flag in new[] { "maxTouchPoints", "onTouchStart", "coarse", "noHover" })
                        {
                            Assert.True(FlagAt(after, flag), flag);
                        }

                        await session.Screen.GetByRole("button", "Go").TapAsync();
                        Assert.Equal(
                            new[] { "touchstart", "touchend", "click" },
                            Texts(await EvalAsync<JsonElement>(session.Screen, "window.events"))
                        );
                    }
                },
                touchscreen: expected
            );
        }
    }
}
