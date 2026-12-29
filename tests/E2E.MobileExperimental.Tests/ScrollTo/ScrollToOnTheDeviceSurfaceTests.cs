// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.ScrollTo.ScrollToHelpers;
using CoreRect = E2E.MobileExperimental.Core.Rect;
using EnginePoint = E2E.Engine.Point;

namespace E2E.MobileExperimental.Tests.ScrollTo;

/// <summary>Upstream's <c>describe('scrollTo on the device surface')</c> of <c>scroll-to.test.ts</c>.</summary>
public sealed class ScrollToOnTheDeviceSurfaceTests : HarnessTestBase
{
    private static EngineCall Operation(int timeoutMs = 30_000) => Harness.TestCall(timeoutMs: timeoutMs);

    private static async Task<(Harness H, TestClock Clock)> OpenedAsync(Platform platform = Platform.Ios)
    {
        var clock = new TestClock();
        var h = Harness.Create(
            new HarnessOptions
            {
                Platform = platform,
                Transition = 0,
                Time = clock,
            }
        );
        await h.OpenHandleAsync();
        clock.ManualTimers = true;
        return (h, clock);
    }

    [Fact]
    public async Task Reports_every_swipe_it_sends_edge_drags_one_by_one_in_debug_output()
    {
        var clock = new TestClock();
        var h = NewHarness(new HarnessOptions { Transition = 0, Time = clock });
        var phases = new List<string>();
        await h.StartAsync();
        await h.OpenAsync(onTiming: (phase, _) => phases.Add(phase));
        await h.Handle.OpenApp!(new MobileAppOpenOptions { Restart = true }, Operation());
        clock.ManualTimers = true;
        try
        {
            var point = new EnginePoint(100, 300);
            var target = new EnginePoint(100, 100);
            var first = Perform(h, point, new PointerAction.SwipeTo(target));
            await DriveUntil(first, clock, maxMs: 5_000);
            await first;
            var second = Perform(h, point, new PointerAction.SwipeTo(target, TimeSpan.FromMilliseconds(400)));
            await DriveUntil(second, clock, maxMs: 5_000);
            await second;
            var root = (await h.Handle.Observe!(new ObserveOptions(), Operation())).Root;
            Screens(h, Scrolled(0), Scrolled(300), Scrolled(600), Scrolled(600));
            var scrolling = h.Handle.Perform!(root.Ref, new LocatorAction.ScrollTo(ScrollEdge.Bottom), Operation());
            await DriveUntil(scrolling, clock, maxMs: 30_000);
            await scrolling;
            Assert.Equal(8, phases.Count(phase => phase == "mobile.swipe"));
            Assert.DoesNotContain("mobile.input", phases);
        }
        finally
        {
            clock.ManualTimers = false;
        }
    }

    private static Task Perform(Harness h, EnginePoint point, PointerAction action) =>
        h.Handle.PerformAt!(point, action, Operation());

    [Theory]
    [InlineData("ios", 60)]
    [InlineData("android", 32)]
    public async Task Drags_the_screen_until_a_drag_moves_nothing_sending_more_drags_per_read_while_it_moves(
        string platformName,
        int durationMs
    )
    {
        var platform = platformName == "ios" ? Platform.Ios : Platform.Android;
        var (h, clock) = await OpenedAsync(platform);
        Track(h);
        try
        {
            var root = (await h.Handle.Observe!(new ObserveOptions(), Operation())).Root;
            Screens(h, Scrolled(0), Scrolled(300), Scrolled(600), Scrolled(600));
            var before = h.Fake.Calls.Count;
            var scrolling = h.Handle.Perform!(root.Ref, new LocatorAction.ScrollTo(ScrollEdge.Bottom), Operation());
            await DriveUntil(scrolling, clock, maxMs: 30_000);
            await scrolling;
            var calls = h
                .Fake.Calls.Skip(before)
                .Where(call => call.Method is not ("screenshot" or "settle"))
                .Select(call => call.Method);
            Assert.Equal(
                [
                    "snapshot",
                    "swipe",
                    "snapshot",
                    "swipe",
                    "swipe",
                    "snapshot",
                    "swipe",
                    "swipe",
                    "swipe",
                    "snapshot",
                    "snapshot",
                ],
                calls
            );
            var swipes = h.Fake.Of("swipe", before).Select(args => (SwipeParams)args[0]!).ToList();
            Assert.NotEmpty(swipes);
            foreach (var swipe in swipes)
            {
                Assert.Equal(195, swipe.From.X);
                Assert.Equal(633, swipe.From.Y);
                Assert.Equal(195, swipe.To.X);
                Assert.Equal(211, swipe.To.Y);
                Assert.Equal((uint)durationMs, swipe.DurationMs);
            }
        }
        finally
        {
            clock.ManualTimers = false;
        }
    }

    [Fact]
    public async Task Waits_out_the_bounce_at_the_edge_so_reads_that_catch_it_at_different_heights_still_end_the_scroll()
    {
        var (h, clock) = await OpenedTrackedAsync();
        try
        {
            var root = (await h.Handle.Observe!(new ObserveOptions(), Operation())).Root;
            var drags = 0;
            var bounce = new List<int>();
            int Shift()
            {
                if (bounce.Count == 0)
                {
                    return 0;
                }

                var first = bounce[0];
                bounce.RemoveAt(0);
                return first;
            }
            h.Fake.Respond("swipe", () =>
            {
                drags += 1;
                bounce = [120 + (drags * 7), 40];
                return null;
            });
            h.Fake.Respond("snapshot", () => Scrolled(600 + (bounce.Count > 0 ? Shift() : 0)));
            var scrolling = h.Handle.Perform!(
                root.Ref,
                new LocatorAction.ScrollTo(ScrollEdge.Bottom),
                Operation(5_000)
            );
            await DriveUntil(scrolling, clock, maxMs: 10_000);
            await scrolling;
            Assert.Equal(1, drags);
        }
        finally
        {
            clock.ManualTimers = false;
        }
    }

    [Fact]
    public async Task Reads_an_Android_fling_as_a_fling_while_the_list_reports_more_rows_and_confirms_the_edge_on_a_screen_at_rest()
    {
        var (h, clock) = await OpenedTrackedAsync(Platform.Android);
        try
        {
            var root = (await h.Handle.Observe!(new ObserveOptions(), Operation())).Root;
            var atRest = false;
            var reads = 0;
            var waitsAfterRead = new List<int>();
            h.Fake.Respond("swipe", () =>
            {
                atRest = false;
                return null;
            });
            h.Fake.Respond("settle", () =>
            {
                waitsAfterRead.Add(reads);
                atRest = true;
                return new SettleResult
                {
                    Settled = true,
                    WaitedMs = 0,
                    Frames = 0,
                };
            });
            h.Fake.Respond("snapshot", () =>
            {
                reads += 1;
                if (reads <= 3)
                {
                    return ListAt(reads * 40, true);
                }

                return ListAt(atRest && reads > 4 ? 200 : 160, false);
            });
            var scrolling = h.Handle.Perform!(root.Ref, new LocatorAction.ScrollTo(ScrollEdge.Bottom), Operation());
            await DriveUntil(scrolling, clock, maxMs: 30_000);
            await scrolling;
            Assert.Equal(4, waitsAfterRead[0]);
            Assert.True(atRest);
            var settles = h.Fake.Of("settle");
            Assert.NotEmpty(settles);
            foreach (var args in settles)
            {
                Assert.Equal(300u, ((SettleParams)args[0]!).QuietMs);
            }
        }
        finally
        {
            clock.ManualTimers = false;
        }
    }

    [Fact]
    public async Task Drags_once_more_when_a_drag_moved_nothing_while_the_list_still_reports_rows_past_the_edge()
    {
        var (h, clock) = await OpenedTrackedAsync();
        try
        {
            var root = (await h.Handle.Observe!(new ObserveOptions(), Operation())).Root;
            Screens(h, ListAt(0, true), ListAt(0, true), ListAt(0, true), ListAt(90, false));
            var before = h.Fake.Calls.Count;
            var scrolling = h.Handle.Perform!(root.Ref, new LocatorAction.ScrollTo(ScrollEdge.Bottom), Operation());
            await DriveUntil(scrolling, clock, maxMs: 30_000);
            await scrolling;
            Assert.Equal(5, h.Fake.Of("swipe", before).Count);
        }
        finally
        {
            clock.ManualTimers = false;
        }
    }

    [Fact]
    public async Task Reads_again_when_the_screen_does_not_come_to_rest_so_a_tree_from_before_the_drag_does_not_end_the_scroll()
    {
        var (h, clock) = await OpenedTrackedAsync();
        try
        {
            var root = (await h.Handle.Observe!(new ObserveOptions(), Operation())).Root;
            Screens(h, Scrolled(0), Scrolled(0), Scrolled(300), Scrolled(300), Scrolled(300));
            var before = h.Fake.Calls.Count;
            var scrolling = h.Handle.Perform!(root.Ref, new LocatorAction.ScrollTo(ScrollEdge.Bottom), Operation());
            await DriveUntil(scrolling, clock, maxMs: 30_000);
            await scrolling;
            Assert.Equal(3, h.Fake.Of("swipe", before).Count);
        }
        finally
        {
            clock.ManualTimers = false;
        }
    }

    [Fact]
    public async Task Never_reads_a_truncated_capture_as_unchanged_so_a_capped_tree_does_not_end_the_scroll()
    {
        var (h, clock) = await OpenedTrackedAsync();
        try
        {
            var root = (await h.Handle.Observe!(new ObserveOptions(), Operation())).Root;
            var cut = Scrolled(0) with { Truncated = true };
            Screens(h, Scrolled(0), cut, cut, cut, Scrolled(0), Scrolled(0));
            var before = h.Fake.Calls.Count;
            var scrolling = h.Handle.Perform!(root.Ref, new LocatorAction.ScrollTo(ScrollEdge.Bottom), Operation());
            await DriveUntil(scrolling, clock, maxMs: 30_000);
            await scrolling;
            Assert.Equal(9, h.Fake.Calls.Skip(before).Count(call => call.Method == "swipe"));
        }
        finally
        {
            clock.ManualTimers = false;
        }
    }

    [Fact]
    public async Task Drags_inside_a_node_s_own_box_and_stops_after_one_drag_when_it_is_at_its_edge_already()
    {
        var (h, clock) = await OpenedTrackedAsync();
        try
        {
            var root = (await h.Handle.Observe!(new ObserveOptions(), Operation())).Root;
            var scroller = EngineHelpers.Named(root, "Scroller");
            var scrolling = h.Handle.Perform!(scroller.Ref, new LocatorAction.ScrollTo(ScrollEdge.Top), Operation());
            await DriveUntil(scrolling, clock, maxMs: 30_000);
            await scrolling;
            var swipes = h.Fake.Of("swipe").Select(args => (SwipeParams)args[0]!).ToList();
            var swipe = Assert.Single(swipes);
            Assert.Equal(195, swipe.From.X);
            Assert.Equal(420, swipe.From.Y);
            Assert.Equal(195, swipe.To.X);
            Assert.Equal(620, swipe.To.Y);
            Assert.Equal(60u, swipe.DurationMs);
        }
        finally
        {
            clock.ManualTimers = false;
        }
    }

    [Fact]
    public async Task Keeps_dragging_the_box_it_measured_when_the_node_s_own_label_changes_as_it_scrolls()
    {
        var (h, clock) = await OpenedTrackedAsync();
        try
        {
            var root = (await h.Handle.Observe!(new ObserveOptions(), Operation())).Root;
            var scroller = EngineHelpers.Named(root, "Scroller");
            var reads = 0;
            h.Fake.Respond("snapshot", () =>
            {
                reads += 1;
                var baseScreen = Scrolled(0);
                var label = reads <= 1 ? "Scroller" : "Scroller, row 20";
                return baseScreen with
                {
                    Nodes =
                    [
                        .. baseScreen.Nodes.Select(node =>
                            node.Label == "Scroller" ? node with { Label = label } : node
                        ),
                    ],
                };
            });
            var scrolling = h.Handle.Perform!(scroller.Ref, new LocatorAction.ScrollTo(ScrollEdge.Bottom), Operation());
            await DriveUntil(scrolling, clock, maxMs: 30_000);
            await scrolling;
            var swipes = h.Fake.Of("swipe").Select(args => (SwipeParams)args[0]!).ToList();
            Assert.NotEmpty(swipes);
            foreach (var swipe in swipes)
            {
                Assert.Equal(195, swipe.From.X);
                Assert.Equal(620, swipe.From.Y);
            }
        }
        finally
        {
            clock.ManualTimers = false;
        }
    }

    [Fact]
    public async Task Refuses_a_node_with_no_area_on_screen_as_having_no_bounds_not_as_covered_by_a_keyboard()
    {
        var (h, clock) = await OpenedTrackedAsync();
        try
        {
            var root = (await h.Handle.Observe!(new ObserveOptions(), Operation())).Root;
            var hidden = EngineHelpers.Named(root, "Hidden");
            var refused = await Assert.ThrowsAsync<EngineException>(() =>
                h.Handle.Perform!(hidden.Ref, new LocatorAction.ScrollTo(ScrollEdge.Bottom), Operation())
            );
            Assert.Equal("NOT_ACTIONABLE", refused.Code);
            Assert.Contains("has no bounds on screen", refused.Message, StringComparison.Ordinal);
        }
        finally
        {
            clock.ManualTimers = false;
        }
    }

    [Fact]
    public async Task Starts_no_pass_the_budget_cannot_finish_so_it_fails_with_its_own_reason_within_the_budget()
    {
        var (h, clock) = await OpenedTrackedAsync();
        try
        {
            var root = (await h.Handle.Observe!(new ObserveOptions(), Operation())).Root;
            var loaded = 0;
            h.Fake.RespondAsync("swipe", async () =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100), clock, CancellationToken.None);
                return null;
            });
            h.Fake.RespondAsync("snapshot", async () =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(10), clock, CancellationToken.None);
                var baseScreen = Scrolled(0);
                return baseScreen with
                {
                    Nodes =
                    [
                        .. baseScreen.Nodes.Select(node =>
                            node.Label == "About" ? node with { Label = $"About {++loaded}" } : node
                        ),
                    ],
                };
            });
            var started = clock.GetUtcNow();
            var scrolling = h.Handle.Perform!(root.Ref, new LocatorAction.ScrollTo(ScrollEdge.Bottom), Operation(900));
            var failure = CaptureFailure(scrolling);
            await DriveUntil(failure, clock, maxMs: 5_000);
            var error = await failure;
            Assert.NotNull(error);
            var engineError = Assert.IsType<EngineException>(error);
            Assert.Equal("OPERATION_TIMEOUT", engineError.Code);
            Assert.Matches(
                @"^the content was still moving after 3 drags when the budget ran out$",
                engineError.Message
            );
            Assert.True(clock.GetUtcNow() - started <= TimeSpan.FromMilliseconds(900));
        }
        finally
        {
            clock.ManualTimers = false;
        }
    }

    [Fact]
    public async Task Counts_every_drag_it_sent_in_its_timeout_message_not_the_reads_between_them()
    {
        var (h, clock) = await OpenedTrackedAsync();
        try
        {
            var root = (await h.Handle.Observe!(new ObserveOptions(), Operation())).Root;
            var loaded = 0;
            h.Fake.RespondAsync("snapshot", async () =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(60), clock, CancellationToken.None);
                var baseScreen = Scrolled(0);
                return baseScreen with
                {
                    Nodes =
                    [
                        .. baseScreen.Nodes.Select(node =>
                            node.Label == "About" ? node with { Label = $"About {++loaded}" } : node
                        ),
                    ],
                };
            });
            var before = h.Fake.Calls.Count;
            var scrolling = h.Handle.Perform!(
                root.Ref,
                new LocatorAction.ScrollTo(ScrollEdge.Bottom),
                Operation(1_500)
            );
            var failure = CaptureFailure(scrolling);
            await DriveUntil(failure, clock, maxMs: 5_000);
            var error = Assert.IsType<EngineException>(await failure);
            var drags = h.Fake.Of("swipe", before).Count;
            Assert.True(drags > 3);
            Assert.Equal("OPERATION_TIMEOUT", error.Code);
            Assert.Equal($"the content was still moving after {drags} drags when the budget ran out", error.Message);
        }
        finally
        {
            clock.ManualTimers = false;
        }
    }

    [Fact]
    public async Task Says_the_screen_could_not_be_read_whole_when_every_capture_is_truncated()
    {
        var (h, clock) = await OpenedTrackedAsync();
        try
        {
            var root = (await h.Handle.Observe!(new ObserveOptions(), Operation())).Root;
            h.Fake.RespondAsync("snapshot", async () =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(60), clock, CancellationToken.None);
                return Scrolled(0) with { Truncated = true };
            });
            var scrolling = h.Handle.Perform!(root.Ref, new LocatorAction.ScrollTo(ScrollEdge.Bottom), Operation(600));
            var failure = CaptureFailure(scrolling);
            await DriveUntil(failure, clock, maxMs: 5_000);
            var error = Assert.IsType<EngineException>(await failure);
            Assert.Equal("OPERATION_TIMEOUT", error.Code);
            Assert.Contains("read with nodes left out (the tree was cut)", error.Message, StringComparison.Ordinal);
        }
        finally
        {
            clock.ManualTimers = false;
        }
    }

    private async Task<(Harness H, TestClock Clock)> OpenedTrackedAsync(Platform platform = Platform.Ios)
    {
        var opened = await OpenedAsync(platform);
        Track(opened.H);
        return opened;
    }
}
