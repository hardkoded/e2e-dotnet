// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.Electron.Tests.Support;
using E2E.Engine;
using WindowReading = E2E.Electron.Tests.IntegrationLaunch.Reading;

namespace E2E.Electron.Tests.Touch;

/// <summary>
/// Ported from <c>describe('electron({ touchscreen: true })')</c> in upstream's
/// <c>packages/electron/tests/integration/touch.test.ts</c>: a real Electron app, what the page reads of the device, and which input each action
/// reaches it as.
/// </summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ElectronTouchscreenTrueTests : IAsyncDisposable
{
    private const string DeviceFunction =
        "() => ({ points: navigator.maxTouchPoints, events: 'ontouchstart' in window, coarse: matchMedia('(pointer: coarse)').matches, noHover: matchMedia('(hover: none)').matches })";

    private readonly LaunchApp _apps = new();

    public ValueTask DisposeAsync() => _apps.DisposeAsync();

    private Task<TouchRunning> LaunchAsync(bool touchscreen = true, string? main = null) =>
        TouchIntegration.LaunchAsync(_apps, touchscreen, main);

    private static bool Inside(TouchRecord touch, TouchRect box) =>
        touch.X >= box.Left && touch.X <= box.Right && touch.Y >= box.Top && touch.Y <= box.Bottom;

    [Fact]
    public async Task Gives_every_window_touch_events_from_its_first_script_and_a_touchscreen_one_the_app_opens_later_from_its_first_script()
    {
        var app = await LaunchAsync();
        var first = await app.WindowIdAsync(1, 0);
        Assert.True(await app.EvaluateOnAsync<bool>(first, "() => window.first.events"));
        Assert.Equal(
            new TouchDevice(1, true, true, true),
            await app.EvaluateOnAsync<TouchDevice>(first, DeviceFunction)
        );
        await app.ScreenshotFullPageAsync(first);
        Assert.Equal(
            new TouchDevice(1, true, true, true),
            await app.EvaluateOnAsync<TouchDevice>(first, DeviceFunction)
        );
        var later =
            "data:text/html," + Uri.EscapeDataString($"<title>Later</title><script>{TouchIntegration.Record}</script>");
        await app.MainEvaluateAsync(
            "({ BrowserWindow }, url) => void new BrowserWindow({ show: false }).loadURL(url)",
            later
        );
        var second = await app.WindowIdAsync(2, 1);
        Assert.Equal(new TouchFirst(1, true), await app.EvaluateOnAsync<TouchFirst>(second, "() => window.first"));
        Assert.Equal(
            new TouchDevice(1, true, true, true),
            await app.EvaluateOnAsync<TouchDevice>(second, DeviceFunction)
        );
    }

    [Fact]
    public async Task Makes_a_frame_of_another_site_read_as_a_touchscreen_before_its_first_script_runs()
    {
        var app = await LaunchAsync(main: TouchIntegration.FramedMain);
        var first = await app.WindowIdAsync(1, 0);
        await TouchIntegration.PollAsync(
            async () => WindowReading.Json<int?>(await app.Members(first).EvaluateAsync("() => window.framePoints")),
            value => value == 1,
            TimeSpan.FromSeconds(10)
        );
    }

    [Fact]
    public async Task Taps_with_a_finger_and_clicks_with_the_mouse_when_the_test_asks_for_a_click()
    {
        var app = await LaunchAsync();
        var button = await app.FindAsync("button", "Tap");
        await app.PerformAsync(button, new LocatorAction.Tap());
        await TouchIntegration.PollStringsAsync(
            app.HeardAsync,
            ["pointerdown:touch:tap", "touchstart::tap", "touchend::tap", "click:touch:tap"]
        );
        await app.PerformAsync(button, new LocatorAction.Tap(null, TapPointer.Mouse));
        await TouchIntegration.PollStringsAsync(
            async () => [.. (await app.HeardAsync()).Skip(4)],
            ["pointerdown:mouse:tap", "click:mouse:tap"]
        );
    }

    [Fact]
    public async Task Checks_a_box_with_a_finger()
    {
        var app = await LaunchAsync();
        await app.PerformAsync(await app.FindAsync("checkbox"), new LocatorAction.Check());
        Assert.Contains("pointerdown:touch:box", await app.HeardAsync());
        await app.PerformAsync(await app.FindAsync("checkbox"), new LocatorAction.Check());
    }

    [Fact]
    public async Task Swipes_a_list_whose_touch_takes_the_window_to_another_document_and_is_done()
    {
        var app = await LaunchAsync();
        await app.EvaluateAsync<object?>(
            "() => document.getElementById('list')?.addEventListener('touchend', () => { location.href = 'about:blank'; })"
        );
        await app.PerformAsync(
            await app.FindAsync("list", "Items"),
            new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400))
        );
        await TouchIntegration.PollAsync(
            () => app.EvaluateAsync<string>("() => location.href"),
            href => href == "about:blank"
        );
    }

    [Theory]
    [InlineData(0.5, 1)]
    [InlineData(1, 2)]
    public async Task Swipes_a_list_with_a_finger_at_least_of_the_list_in_equal_drags_of_at_most_0_65_of_it(
        double distance,
        int drags
    )
    {
        var app = await LaunchAsync();
        await app.PerformAsync(
            await app.FindAsync("list", "Items"),
            new LocatorAction.Swipe(ScrollDirection.Down, distance, TimeSpan.FromMilliseconds(400))
        );
        // Each drag moves the finger as far as its share of the list's 150px, and further by the few pixels Chromium waits before a touch pans.
        var travel = 150 * distance / drags;
        var recorded = await app.TouchesAsync();
        var starts = recorded.Where(touch => touch.Type == "touchstart").ToArray();
        var ends = recorded.Where(touch => touch.Type == "touchend").ToArray();
        Assert.Equal(drags, starts.Length);
        Assert.Equal(drags, ends.Length);
        for (var index = 0; index < starts.Length; index++)
        {
            var moved = starts[index].Y - ends[index].Y;
            Assert.True(moved >= travel, $"the finger moved {moved}px, less than {travel}px");
            Assert.True(moved <= travel + 20, $"the finger moved {moved}px, more than {travel + 20}px");
        }

        // Each drag scrolls its share rounded to a whole pixel, and the list may coast on past that.
        await TouchIntegration.PollAsync(
            () => app.EvaluateAsync<double>("() => document.getElementById('list')?.scrollTop ?? -1"),
            top => top >= Math.Floor(150 * distance)
        );
    }

    [Fact]
    public async Task Scrolls_a_list_further_on_a_shorter_swipe_which_lifts_the_finger_faster()
    {
        var slowApp = await LaunchAsync();
        await slowApp.PerformAsync(
            await slowApp.FindAsync("list", "Items"),
            new LocatorAction.Swipe(ScrollDirection.Down, 0.65, TimeSpan.FromMilliseconds(2_000))
        );
        await Task.Delay(500);
        var slow = await slowApp.EvaluateAsync<double>("() => document.getElementById('list')?.scrollTop ?? -1");
        Assert.True(slow >= Math.Floor(150 * 0.65));

        var fastApp = await LaunchAsync();
        await fastApp.PerformAsync(
            await fastApp.FindAsync("list", "Items"),
            new LocatorAction.Swipe(ScrollDirection.Down, 0.65, TimeSpan.FromMilliseconds(100))
        );
        await TouchIntegration.PollAsync(
            () => fastApp.EvaluateAsync<double>("() => document.getElementById('list')?.scrollTop ?? -1"),
            top => top > slow,
            TimeSpan.FromSeconds(3)
        );
    }

    [Fact]
    public async Task Lets_a_list_coast_after_a_short_swipe_while_the_test_process_is_too_busy_to_send_each_move_on_time()
    {
        var app = await LaunchAsync();
        var list = await app.FindAsync("list", "Items");
        await app.EvaluateAsync<object?>(
            "() => { const items = document.getElementById('list'); items?.addEventListener('scrollend', () => { items.dataset['restedAt'] = String(items.scrollTop); }); }"
        );
        Task<double> RestedAtAsync() =>
            app.EvaluateAsync<double>("() => Number(document.getElementById('list')?.dataset['restedAt'] ?? -1)");
        using var busy = new CancellationTokenSource();
        // Upstream blocks its event loop 50 ms at a time. Here the thread pool, which runs the gesture's pacing, is kept busy the same way.
        void Spin(object? state)
        {
            var until = Stopwatch.GetTimestamp() + (Stopwatch.Frequency / 20);
            while (Stopwatch.GetTimestamp() < until) { }

            if (!busy.IsCancellationRequested)
            {
                ThreadPool.UnsafeQueueUserWorkItem(Spin, null);
            }
        }

        for (var index = 0; index < Environment.ProcessorCount * 2; index++)
        {
            ThreadPool.UnsafeQueueUserWorkItem(Spin, null);
        }

        try
        {
            await app.PerformAsync(
                list,
                new LocatorAction.Swipe(ScrollDirection.Down, 0.65, TimeSpan.FromMilliseconds(100))
            );
        }
        finally
        {
            await busy.CancelAsync();
        }

        await TouchIntegration.PollAsync(RestedAtAsync, top => top > 200, TimeSpan.FromSeconds(5));
        Assert.True(await RestedAtAsync() < 600);
    }

    [Fact]
    public async Task Sends_no_drag_of_a_split_swipe_when_its_timeout_has_no_room_for_every_drag()
    {
        var app = await LaunchAsync();
        var list = await app.FindAsync("list", "Items");
        await TouchIntegration.RejectsAsync(
            () =>
                app.PerformAsync(
                    list,
                    new LocatorAction.Swipe(ScrollDirection.Down, 1, TimeSpan.FromMilliseconds(2_000)),
                    timeoutMs: 3_000
                ),
            "OPERATION_TIMEOUT",
            innerCode: "OPERATION_TIMEOUT"
        );
        Assert.Empty(await app.HeardAsync());
    }

    [Fact]
    public async Task Starts_no_later_drag_of_a_split_swipe_once_its_timeout_has_no_room_for_it_and_reports_the_swipe_as_possibly_committed()
    {
        var app = await LaunchAsync();
        // The first touch holds the page long enough that the first drag ends with less time left than a drag takes, and
        // seconds before the call's end, so a hidden window's slow frames cannot cut the first drag short.
        await app.EvaluateAsync<object?>(
            """
            () => {
              let touches = 0;
              document.getElementById('list')?.addEventListener('touchstart', () => {
                touches += 1;
                if (touches === 1) {
                  const end = Date.now() + 2_500;
                  while (Date.now() < end);
                }
              }, { passive: false });
            }
            """
        );
        var list = await app.FindAsync("list", "Items");
        await TouchIntegration.RejectsAsync(
            () =>
                app.PerformAsync(
                    list,
                    new LocatorAction.Swipe(ScrollDirection.Down, 1, TimeSpan.FromMilliseconds(3_000)),
                    timeoutMs: 8_000
                ),
            "ACTION_MAY_HAVE_COMMITTED",
            innerCode: "OPERATION_TIMEOUT"
        );
        // Chromium sends the touchend of a touch that scrolls without waiting for the page, so the page can read it later.
        await TouchIntegration.PollStringsAsync(
            async () =>
                [.. (await app.HeardAsync()).Where(entry => entry.StartsWith("touch", StringComparison.Ordinal))],
            ["touchstart::list", "touchend::list"]
        );
    }

    [Fact]
    public async Task Reports_a_split_swipe_whose_later_drag_is_cut_short_by_its_timeout_as_possibly_committed()
    {
        var app = await LaunchAsync();
        // The second touch holds the page past the call's end. The call leaves the second drag room to start even when a
        // hidden window's slow frames hold the first drag's lift for a second or two.
        await app.EvaluateAsync<object?>(
            """
            () => {
              let touches = 0;
              document.getElementById('list')?.addEventListener('touchstart', () => {
                touches += 1;
                if (touches === 2) {
                  const end = Date.now() + 4_000;
                  while (Date.now() < end);
                }
              }, { passive: false });
            }
            """
        );
        var list = await app.FindAsync("list", "Items");
        await TouchIntegration.RejectsAsync(
            () =>
                app.PerformAsync(
                    list,
                    new LocatorAction.Swipe(ScrollDirection.Down, 1, TimeSpan.FromMilliseconds(300)),
                    timeoutMs: 4_000
                ),
            "ACTION_MAY_HAVE_COMMITTED",
            innerCode: "OPERATION_TIMEOUT"
        );
        await TouchIntegration.PollStringsAsync(
            async () =>
                [.. (await app.HeardAsync()).Where(entry => entry.StartsWith("touch", StringComparison.Ordinal))],
            ["touchstart::list", "touchend::list", "touchstart::list", "touchcancel::list"],
            TimeSpan.FromSeconds(8)
        );
    }

    [Fact]
    public async Task Starts_a_swipe_on_the_part_of_a_list_its_wrapper_leaves_in_view()
    {
        var app = await LaunchAsync(main: TouchIntegration.MainOf(TouchIntegration.ClippedPage));
        await app.PerformAsync(
            await app.FindAsync("list", "Feed"),
            new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400))
        );
        Assert.Equal(["pointerdown:touch:feed", "touchstart::feed", "touchend::feed"], await app.HeardAsync());
        // Half the list's 300px height, and further as the list coasts on.
        Assert.True(await app.EvaluateAsync<double>("() => document.getElementById('feed')?.scrollTop ?? -1") >= 150);
    }

    public static TheoryData<string, string> Wrappers =>
        new()
        {
            { "an inline wrapper", "<span style=\"overflow: hidden\">LIST</span>" },
            { "a display: contents wrapper", "<div style=\"display: contents; overflow: hidden\">LIST</div>" },
            {
                "a wrapper scaled up past where it would clip unscaled",
                "<div style=\"transform: scale(2); transform-origin: 0 0; overflow: clip; width: 200px; height: 200px\"><div style=\"height: 120px\"></div>LIST</div>"
            },
        };

    [Theory]
    [MemberData(nameof(Wrappers))]
    public async Task Swipes_a_list_inside_a_wrapper_from_the_part_of_it_in_view(string name, string wrapper)
    {
        Assert.NotEmpty(name);
        var list =
            "<div id=\"feed\" role=\"list\" aria-label=\"Feed\" style=\"height: 150px; overflow: auto\"><div style=\"height: 2000px\">Rows</div></div>";
        var page =
            $"<title>Wrapped</title><style>body {{ margin: 0 }}</style>{wrapper.Replace("LIST", list, StringComparison.Ordinal)}";
        var app = await LaunchAsync(main: TouchIntegration.MainOf(page));
        await app.PerformAsync(
            await app.FindAsync("list", "Feed"),
            new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400))
        );
        Assert.True(await app.EvaluateAsync<double>("() => document.getElementById('feed')?.scrollTop ?? -1") > 0);
    }

    [Fact]
    public async Task Swipes_between_two_points_on_its_pace_within_a_short_step_timeout_in_a_hidden_window()
    {
        var app = await LaunchAsync();
        var box = await app.EvaluateAsync<TouchBox>(
            """
            () => {
              const { x, y, width, height } = document.getElementById('list')?.getBoundingClientRect() ?? new DOMRect();
              return { x, y, width, height };
            }
            """
        );
        var from = new Point(box.X + box.Width / 2, box.Y + box.Height - 10);
        // FIXME: a hidden window on Linux draws about once a second, and the moves that scroll are answered together a frame
        // or two later, so the swipe takes about two seconds there. A swipe whose moves each waited for an answer would take
        // a frame per move, about 19 seconds for these, which the timeout still fails.
        await app.PerformAtAsync(
            from,
            new PointerAction.SwipeTo(new Point(from.X, box.Y + 10), TimeSpan.FromMilliseconds(300)),
            timeoutMs: 6_000
        );
        Assert.True(await app.EvaluateAsync<double>("() => document.getElementById('list')?.scrollTop ?? -1") > 0);
    }

    [Fact]
    public async Task Keeps_a_screen_swipe_on_the_container_under_center_when_a_nested_scroller_covers_its_lower_edge()
    {
        const string page = """
            <title>Nested scroller</title>
            <style>body { margin: 0 } #main { width: 500px; height: 400px; overflow: auto; position: relative } #nested { position: fixed; bottom: 0; left: 0; width: 500px; height: 140px; overflow: auto }</style>
            <div id="main"><div style="height: 2000px">Main</div></div>
            <div id="nested"><div style="height: 2000px">Nested</div></div>
            """;
        var app = await LaunchAsync(main: TouchIntegration.MainOf(page));
        await app.PerformSwipeWindowAsync(ScrollDirection.Down, 0.5, 400);
        var scroll = await app.EvaluateAsync<Dictionary<string, double>>(
            """
            () => ({ main: document.getElementById('main')?.scrollTop ?? -1, nested: document.getElementById('nested')?.scrollTop ?? -1 })
            """
        );
        Assert.True(scroll.ContainsKey("main"));
        Assert.Equal(0, scroll["nested"]);
        Assert.True(await app.EvaluateAsync<double>("() => document.getElementById('main')?.scrollTop ?? 0") > 0);
    }

    [Fact]
    public async Task Starts_a_screen_swipe_off_a_touch_action_that_stops_the_pan_on_one_that_allows_it_and_anywhere_on_a_widget_that_takes_every_touch()
    {
        // A band in the lower part of a scroller, where a swipe down puts the finger first, below the window's centre at 200px.
        var page = $$"""
            <title>Pan</title>
            <style>body { margin: 0 } #main { height: 400px; overflow: auto } #band { height: 190px }</style>
            <div id="main"><div style="height: 210px"></div><div id="band"></div><div style="height: 3000px"></div></div>
            <script>{{TouchIntegration.Record}}</script>
            """;
        var app = await LaunchAsync(main: TouchIntegration.MainOf(page));
        var screen = await app.WindowIdAsync(1, 0);

        async Task<(TouchRecord Start, TouchRecord End, int Starts, double Scrolled)> SwipeAsync(
            string main,
            string band,
            string? overflow = null,
            double distance = 0.5
        )
        {
            // The last swipe's scroll coasts to a stop before the scroller goes back to the top. Chromium reads a new
            // `touch-action` with the frame that draws it, so the swipe waits for two frames.
            await app.EvaluateOnAsync<object?>(
                screen,
                """
                async (touchActions) => {
                  const main = document.getElementById('main');
                  const band = document.getElementById('band');
                  if (main === null || band === null) throw new Error('the page lost its scroller');
                  const frame = () => new Promise((resolve) => requestAnimationFrame(resolve));
                  for (let last = -1; main.scrollTop !== last; await frame()) last = main.scrollTop;
                  main.style.overflow = touchActions.overflow ?? 'auto';
                  main.style.touchAction = touchActions.main;
                  band.style.touchAction = touchActions.band;
                  main.scrollTop = 0;
                  window.touches.length = 0;
                  await frame();
                  await frame();
                }
                """,
                new Dictionary<string, object?>
                {
                    ["main"] = main,
                    ["band"] = band,
                    ["overflow"] = overflow,
                }
            );
            await app.PerformSwipeWindowAsync(ScrollDirection.Down, distance, 400);
            var recorded = await app.EvaluateOnAsync<TouchRecord[]>(screen, "() => window.touches");
            return (
                TouchIntegration.NotNull(recorded.FirstOrDefault(touch => touch.Type == "touchstart")),
                TouchIntegration.NotNull(recorded.FirstOrDefault(touch => touch.Type == "touchend")),
                recorded.Count(touch => touch.Type == "touchstart"),
                await app.EvaluateOnAsync<double>(screen, "() => document.getElementById('main')?.scrollTop ?? -1")
            );
        }

        // The whole scroller takes every touch itself and scrolls nothing: the finger still travels the whole path on it.
        var widget = await SwipeAsync("none", "");
        Assert.True(widget.Start.Y >= 210);
        Assert.True(widget.Start.Y - widget.End.Y >= 200);
        Assert.Equal(0, widget.Scrolled);
        // A full-page non-scrollable widget with `touch-action: none` still receives every drag of a split swipe.
        var splitWidget = await SwipeAsync("none", "", overflow: "hidden", distance: 1);
        Assert.Equal(2, splitWidget.Starts);
        // `pan-up` lets content move up only, so a swipe down starts above the band.
        var blocked = await SwipeAsync("", "pan-up");
        Assert.True(blocked.Start.Y < 210);
        Assert.True(blocked.Scrolled > 0);
        var allowed = await SwipeAsync("", "pan-down");
        Assert.True(allowed.Start.Y >= 210);
        Assert.True(allowed.Scrolled > 0);
    }

    [Fact]
    public async Task Starts_a_screen_swipe_off_a_frame_over_where_it_would_start_on_the_container_under_the_centre()
    {
        // A frame in the lower part of a scroller, where a swipe down puts the finger first, below the window's centre at 200px.
        var page = $$"""
            <title>Frame</title>
            <style>body { margin: 0 } #main { height: 400px; overflow: auto } iframe { display: block; width: 100%; height: 190px; border: 0 }</style>
            <div id="main"><div style="height: 210px"></div><iframe srcdoc="Frame"></iframe><div style="height: 3000px"></div></div>
            <script>{{TouchIntegration.Record}}</script>
            """;
        var app = await LaunchAsync(main: TouchIntegration.MainOf(page));
        await app.PerformSwipeWindowAsync(ScrollDirection.Down, 0.5, 400);
        // The frame takes a touch that starts on it for its own document: the page hears the touch only when it starts above.
        var start = TouchIntegration.NotNull(
            (await app.TouchesAsync()).FirstOrDefault(touch => touch.Type == "touchstart")
        );
        Assert.True(start.Y < 210);
        Assert.True(await app.EvaluateAsync<double>("() => document.getElementById('main')?.scrollTop ?? -1") > 0);
    }

    [Fact]
    public async Task Refuses_a_swipe_that_would_start_where_another_element_covers_the_list_before_the_finger_goes_down()
    {
        var app = await LaunchAsync(main: TouchIntegration.MainOf(TouchIntegration.CoveredPage));
        var feed = await app.FindAsync("list", "Feed");
        await TouchIntegration.RejectsAsync(
            () =>
                app.PerformAsync(
                    feed,
                    new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
                    timeoutMs: 2_000
                ),
            "NOT_ACTIONABLE"
        );
        Assert.Empty(await app.HeardAsync());
    }

    [Fact]
    public async Task Scrolls_a_list_whose_lower_part_a_fixed_footer_covers_to_the_window_centre_then_swipes_it()
    {
        var app = await LaunchAsync(main: TouchIntegration.MainOf(TouchIntegration.FooterPage));
        await app.PerformAsync(
            await app.FindAsync("list", "Feed"),
            new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400))
        );
        Assert.True(await app.EvaluateAsync<double>("() => document.getElementById('feed')?.scrollTop ?? -1") > 0);
    }

    [Fact]
    public async Task Holds_a_long_press_for_its_duration_at_one_point()
    {
        var app = await LaunchAsync();
        await app.PerformAsync(
            await app.FindAsync("button", "Card"),
            new LocatorAction.LongPress(TimeSpan.FromMilliseconds(300))
        );
        var recorded = await app.TouchesAsync();
        Assert.Equal(["touchstart", "touchend"], recorded.Select(touch => touch.Type));
        var start = TouchIntegration.NotNull(recorded.FirstOrDefault());
        var end = TouchIntegration.NotNull(recorded.LastOrDefault());
        Assert.True(end.At - start.At >= 290);
        Assert.Equal((start.X, start.Y), (end.X, end.Y));
    }

    [Fact]
    public async Task Drags_with_a_finger_holds_the_source_moves_into_the_target_and_lifts_there()
    {
        var app = await LaunchAsync();
        await app.PerformAsync(
            await app.FindAsync("button", "Card"),
            new LocatorAction.DragTo(await app.FindAsync("region", "Zone"))
        );
        var zone = await app.EvaluateAsync<TouchRect>(
            """
            () => {
              const { left, top, right, bottom } = document.getElementById('zone')?.getBoundingClientRect() ?? new DOMRect();
              return { left, top, right, bottom };
            }
            """
        );
        var card = await app.EvaluateAsync<TouchRect>(
            """
            () => {
              const { left, top, right, bottom } = document.getElementById('card')?.getBoundingClientRect() ?? new DOMRect();
              return { left, top, right, bottom };
            }
            """
        );
        var recorded = await app.TouchesAsync();
        var start = TouchIntegration.NotNull(recorded.FirstOrDefault());
        var last = TouchIntegration.NotNull(recorded.LastOrDefault());
        var moves = recorded.Where(touch => touch.Type == "touchmove").ToArray();
        Assert.Equal("touchstart", start.Type);
        Assert.True(Inside(start, card));
        Assert.Contains(moves, touch => Inside(touch, zone));
        Assert.True(moves.Length > 0 && moves[0].At - start.At >= 45);
        Assert.Equal("touchend", last.Type);
        Assert.True(Inside(last, zone));
    }

    [Fact]
    public async Task Fails_a_drag_onto_a_covered_target_before_the_finger_goes_down()
    {
        var app = await LaunchAsync(main: TouchIntegration.MainOf(TouchIntegration.CoveredDropPage));
        var card = await app.FindAsync("button", "Card");
        var zone = await app.FindAsync("region", "Zone");
        await TouchIntegration.RejectsAsync(
            () => app.PerformAsync(card, new LocatorAction.DragTo(zone), timeoutMs: 1_500),
            "NOT_ACTIONABLE",
            "banner"
        );
        Assert.Empty(await app.TouchesAsync());
    }

    [Fact]
    public async Task Fails_a_drag_onto_a_checkbox_whose_label_is_out_of_view_and_scrolls_nothing_to_measure_it()
    {
        var app = await LaunchAsync(main: TouchIntegration.MainOf(TouchIntegration.FarDropPage));
        var card = await app.FindAsync("button", "Card");
        var checkbox = await app.FindAsync("checkbox", "Far");
        await TouchIntegration.RejectsAsync(
            () => app.PerformAsync(card, new LocatorAction.DragTo(checkbox), timeoutMs: 1_500),
            "NOT_ACTIONABLE"
        );
        Assert.Equal(0, await app.EvaluateAsync<double>("() => document.getElementById('list')?.scrollTop ?? -1"));
        Assert.Empty(await app.TouchesAsync());
    }

    [Fact]
    public async Task Holds_the_modifiers_before_it_reads_where_to_tap()
    {
        var app = await LaunchAsync(main: TouchIntegration.MainOf(TouchIntegration.ShiftPage));
        var button = await app.FindAsync("button", "Tap");
        await app.PerformAsync(button, new LocatorAction.Tap([KeyModifier.Shift]));
        await TouchIntegration.PollStringsAsync(
            app.HeardAsync,
            ["pointerdown:touch:tap", "touchstart::tap", "touchend::tap", "click:touch:tap"]
        );
        Assert.Equal([true, true], (await app.TouchesAsync()).Select(touch => touch.Shift));
    }

    [Fact]
    public async Task Double_taps_and_taps_three_times_with_a_finger()
    {
        var app = await LaunchAsync();
        var button = await app.FindAsync("button", "Tap");
        await app.PerformAsync(button, new LocatorAction.DoubleTap());
        await TouchIntegration.PollStringsAsync(
            async () =>
                [
                    .. (await app.HeardAsync()).Where(entry =>
                        !entry.StartsWith("pointerdown", StringComparison.Ordinal)
                    ),
                ],
            [
                "touchstart::tap",
                "touchend::tap",
                "click:touch:tap",
                "touchstart::tap",
                "touchend::tap",
                "click:touch:tap",
                "dblclick::tap",
            ]
        );
        await Task.Delay(500);
        var before = (await app.HeardAsync()).Length;
        await app.PerformAsync(button, new LocatorAction.MultiTap(3));
        await TouchIntegration.PollStringsAsync(
            async () =>
                [
                    .. (await app.HeardAsync())
                        .Skip(before)
                        .Where(entry => entry.StartsWith("touchstart", StringComparison.Ordinal)),
                ],
            ["touchstart::tap", "touchstart::tap", "touchstart::tap"]
        );
    }

    public static TheoryData<string, string, string, string> ClosingGestures =>
        new()
        {
            { "tap", "button", "Close", "tap" },
            { "tap with Shift", "button", "Close", "tapShift" },
            { "doubleTap", "button", "Close", "doubleTap" },
            { "longPress", "button", "Close", "longPress" },
            { "swipe", "list", "Items", "swipe" },
            { "swipe of two drags", "list", "Items", "swipeTwoDrags" },
            { "dragTo", "button", "Close", "dragTo" },
        };

    // Each gesture, on the role and name it acts on; `dragTo` drops on the page's Drop region.
    [Theory]
    [MemberData(nameof(ClosingGestures))]
    public async Task Succeeds_at_a_gesture_whose_window_closes_as_its_finger_or_modifier_goes_down(
        string name,
        string role,
        string label,
        string kind
    )
    {
        Assert.NotEmpty(name);
        var app = await LaunchAsync();
        await app.MainEvaluateAsync(
            "({ BrowserWindow }, page) => void new BrowserWindow({ show: false, width: 500, height: 400, useContentSize: true }).loadURL('data:text/html,' + encodeURIComponent(page))",
            TouchIntegration.ClosingPage
        );
        var closing = await app.WindowIdAsync(2, 1);

        async Task<NodeRef> LocateAsync(string roleName, string text)
        {
            var nodes = await app.Surface.LocateAsync(TouchIntegration.Role(roleName, text), app.Call(closing));
            return nodes.Count > 0 ? nodes[0].Ref : throw new InvalidOperationException($"no {roleName} in the window");
        }

        LocatorAction action;
        switch (kind)
        {
            case "tap":
                action = new LocatorAction.Tap();
                break;
            case "tapShift":
                action = new LocatorAction.Tap([KeyModifier.Shift]);
                break;
            case "doubleTap":
                action = new LocatorAction.DoubleTap();
                break;
            case "longPress":
                action = new LocatorAction.LongPress(TimeSpan.FromMilliseconds(300));
                break;
            case "swipe":
                action = new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400));
                break;
            case "swipeTwoDrags":
                action = new LocatorAction.Swipe(ScrollDirection.Down, 1, TimeSpan.FromMilliseconds(400));
                break;
            case "dragTo":
                action = new LocatorAction.DragTo(await LocateAsync("region", "Drop"));
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "unknown gesture");
        }

        await app.PerformAsync(await LocateAsync(role, label), action, closing);
        await app.ScreensAsync(1);
    }

    [Fact]
    public async Task Succeeds_at_a_check_whose_change_closes_its_window_and_fails_one_whose_box_refuses_the_tap_as_it_closes_it()
    {
        foreach (
            var (name, closes) in new (string Name, bool Closes)[]
            {
                ("CloseOnChange", true),
                ("RefuseAndClose", false),
            }
        )
        {
            var app = await LaunchAsync();
            await app.MainEvaluateAsync(
                "({ BrowserWindow }, page) => void new BrowserWindow({ show: false, width: 500, height: 400, useContentSize: true }).loadURL('data:text/html,' + encodeURIComponent(page))",
                TouchIntegration.CheckingPage
            );
            var checking = await app.WindowIdAsync(2, 1);
            var nodes = await app.Surface.LocateAsync(TouchIntegration.Role("checkbox", name), app.Call(checking));
            var node = nodes[0].Ref;
            if (closes)
            {
                await app.PerformAsync(node, new LocatorAction.Check(), checking);
            }
            else
            {
                await TouchIntegration.RejectsAsync(
                    () => app.PerformAsync(node, new LocatorAction.Check(), checking),
                    "NOT_ACTIONABLE"
                );
            }

            await app.ScreensAsync(1);
        }
    }

    [Fact]
    public async Task Opens_a_file_chooser_with_a_finger()
    {
        var app = await LaunchAsync(main: TouchIntegration.MainOf(TouchIntegration.ChooserPage));
        var note = new LocatorAction.SetInputFilePayloads([
            new E2E.FilePayload("note.txt", "text/plain", System.Text.Encoding.UTF8.GetBytes("note")),
        ]);
        await app.PerformAsync(await app.FindAsync("button", "Pick"), note);
        await TouchIntegration.PollAsync(
            () => app.EvaluateAsync<string>("() => document.title"),
            title => title == "note.txt"
        );
        Assert.Contains("touchstart::pick", await app.HeardAsync());
    }

    [Theory]
    [InlineData("tap", 0)]
    [InlineData("longPress", 1_500)]
    public async Task Fails_a_gesture_whose_app_quits_as_its_finger_goes_down(string name, int durationMs)
    {
        Assert.NotEmpty(name);
        var app = await LaunchAsync();
        await app.MainEvaluateAsync(
            """
            ({ app, BrowserWindow }, page) => {
              const window = new BrowserWindow({ show: false, width: 500, height: 400, useContentSize: true });
              window.webContents.on('page-title-updated', (_event, title) => title === 'Quit' && app.quit());
              void window.loadURL('data:text/html,' + encodeURIComponent(page));
            }
            """,
            TouchIntegration.QuittingPage
        );
        var quitting = await app.WindowIdAsync(2, 1);
        var nodes = await app.Surface.LocateAsync(TouchIntegration.Role("button", "Quit"), app.Call(quitting));
        var node = nodes[0].Ref;
        LocatorAction action =
            durationMs == 0
                ? new LocatorAction.Tap()
                : new LocatorAction.LongPress(TimeSpan.FromMilliseconds(durationMs));
        await TouchIntegration.RejectsAsync(
            () => app.PerformAsync(node, action, quitting),
            "ACTION_MAY_HAVE_COMMITTED"
        );
    }

    [Fact]
    public async Task Keeps_hover_and_secondary_taps_on_the_mouse()
    {
        var app = await LaunchAsync();
        await app.EvaluateAsync<object?>(
            "() => document.addEventListener('pointermove', (event) => window.log.push('pointermove:' + event.pointerType), { once: true })"
        );
        var button = await app.FindAsync("button", "Tap");
        await app.PerformAsync(button, new LocatorAction.Hover());
        await TouchIntegration.PollStringsAsync(app.HeardAsync, ["pointermove:mouse"]);
        await app.PerformAsync(button, new LocatorAction.SecondaryTap());
        await TouchIntegration.PollStringsAsync(
            app.HeardAsync,
            ["pointermove:mouse", "pointerdown:mouse:tap", "contextmenu:mouse:tap"]
        );
    }

    [Fact]
    public async Task Leaves_a_target_with_no_touchscreen_on_the_mouse()
    {
        var app = await LaunchAsync(false);
        var first = await app.WindowIdAsync(1, 0);
        Assert.Equal(
            new TouchDevice(0, false, false, false),
            await app.EvaluateOnAsync<TouchDevice>(first, DeviceFunction)
        );
        await app.PerformAsync(await app.FindAsync("button", "Tap"), new LocatorAction.Tap());
        await TouchIntegration.PollStringsAsync(app.HeardAsync, ["pointerdown:mouse:tap", "click:mouse:tap"]);
    }
}
