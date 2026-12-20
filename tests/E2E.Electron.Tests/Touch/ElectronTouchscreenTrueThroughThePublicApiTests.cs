// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron.Tests.Touch;

/// <summary>
/// Ported from <c>describe('electron({ touchscreen: true }) through the public API')</c> in upstream's
/// <c>packages/electron/tests/integration/touch.test.ts</c>: the same touch behavior through the public <c>Launch.LaunchAsync</c>, its
/// <c>Screen</c> and locators, the keyboard, mouse, dialogs, and the main process.
/// </summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ElectronTouchscreenTrueThroughThePublicApiTests : IAsyncDisposable
{
    private const string ParagraphText = "The quick brown fox jumps over the lazy dog.";

    private readonly List<TouchPublicApp> _sessions = [];

    public async ValueTask DisposeAsync()
    {
        foreach (var session in _sessions)
        {
            await session.DisposeAsync();
        }

        _sessions.Clear();
    }

    private async Task<TouchPublicApp> OpenOnAsync(string route)
    {
        var session = await TouchPublic.OpenOnAsync(route);
        _sessions.Add(session);
        return session;
    }

    [Fact]
    public async Task Taps_a_viewport_point_and_a_locator_position_measured_from_inside_the_border_at_the_requested_coordinates()
    {
        var app = await OpenOnAsync("/go");
        await app.Screen.TapAtAsync(new Point(50, 30));
        await app.Screen.GetByRole("button", "Go").TapAsync(new TapOptions { Position = new Point(12, 18) });
        var points = await app.EvaluateAsync<double[][]>("() => window.points");
        Assert.Equal(new double[][] { [50, 30], [16, 22] }, points);
    }

    [Fact]
    public async Task Reports_the_keys_the_test_holds_on_every_touch_pointer_and_click_event_as_a_real_device_does()
    {
        var app = await OpenOnAsync("/held-keys");
        // FIXME: on Linux under xvfb, a window that was never shown missed a key sent before anything in its page had focus,
        // while the keys after it reached the page. Focus is given first, so the test reads the keys touches report, not that.
        // Chromium also drops a key that reaches a page before the page commits its first frame, which a busy machine
        // delays past the load: the page draws two frames before the first key.
        await app.Screen.GetByRole("button", "Go").FocusAsync();
        await app.EvaluateRawAsync(
            "() => new Promise((resolve) => requestAnimationFrame(() => requestAnimationFrame(() => resolve(null))))"
        );
        await app.Keyboard.DownAsync("Shift");
        await app.Screen.GetByRole("button", "Go").TapAsync();
        await app
            .Screen.GetByRole("button", "Go")
            .LongPressAsync(new LongPressOptions { Duration = TimeSpan.FromMilliseconds(100) });
        await app.Screen.TapAtAsync(new Point(50, 30));
        await app.Keyboard.UpAsync("Shift");
        var seen = await app.EvaluateAsync<string[]>("() => window.seen");
        Assert.Equal(
            ["keydown:Shift+shift", "keyup:Shift"],
            seen.Where(entry => entry.StartsWith("key", StringComparison.Ordinal))
        );
        var pointing = seen.Where(entry => !entry.StartsWith("key", StringComparison.Ordinal)).ToArray();
        Assert.Equal(3, pointing.Count(entry => entry.StartsWith("touchstart", StringComparison.Ordinal)));
        Assert.Contains("pointerdown+shift", pointing);
        Assert.Contains("click+shift", pointing);
        Assert.DoesNotContain(pointing, entry => !entry.EndsWith("+shift", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Leaves_a_key_the_test_holds_down_when_a_tap_asks_for_it_too_and_adds_the_keys_it_does_not_hold()
    {
        var app = await OpenOnAsync("/held-keys");
        // FIXME: focus is given, and two frames drawn, first for the reasons the test above gives.
        await app.Screen.GetByRole("button", "Go").FocusAsync();
        await app.EvaluateRawAsync(
            "() => new Promise((resolve) => requestAnimationFrame(() => requestAnimationFrame(() => resolve(null))))"
        );
        await app.Keyboard.DownAsync("Shift");
        await app.Screen.GetByRole("button", "Go").TapAsync(new TapOptions { Modifiers = [KeyModifier.Shift] });
        await app
            .Screen.GetByRole("button", "Go")
            .TapAsync(new TapOptions { Modifiers = [KeyModifier.Shift, KeyModifier.Alt] });
        await app.Screen.GetByRole("button", "Go").ClickAsync();
        await app.Keyboard.UpAsync("Shift");
        var seen = await app.EvaluateAsync<string[]>("() => window.seen");
        Assert.Equal(
            ["keydown:Shift+shift", "keydown:Alt+shift+alt", "keyup:Alt+shift", "keyup:Shift"],
            seen.Where(entry => entry.StartsWith("key", StringComparison.Ordinal))
        );
        Assert.Equal(
            ["click+shift", "click+shift+alt", "click+shift"],
            seen.Where(entry => entry.StartsWith("click", StringComparison.Ordinal))
        );
    }

    [Fact]
    public async Task Locates_a_tap_again_when_the_page_replaces_its_button_while_the_tap_waits_for_it_the_modifier_it_asks_for_already_held()
    {
        var app = await OpenOnAsync("/replaced");
        await app.Keyboard.DownAsync("Shift");
        await app.EvaluateRawAsync(
            """
            () => {
              setTimeout(() => {
                const next = document.createElement('button');
                next.textContent = 'Go';
                document.getElementById('go')?.replaceWith(next);
              }, 150);
            }
            """
        );
        await app
            .Screen.GetByRole("button", "Go")
            .TapAsync(new TapOptions { Modifiers = [KeyModifier.Shift], Timeout = TimeSpan.FromMilliseconds(2_000) });
        await app.Keyboard.UpAsync("Shift");
        Assert.Equal(["touchstart+shift"], await app.EvaluateAsync<string[]>("() => window.seen"));
    }

    [Fact]
    public async Task Checks_a_box_whose_label_draws_it_only_once_the_label_stops_moving_and_refuses_one_that_never_stops()
    {
        var app = await OpenOnAsync("/sliding-label");
        var box = app.Screen.GetByRole("checkbox", "Agree");
        // The reason says it is still moving, or, in a window that draws too few frames to tell, that it was never seen to hold still.
        var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
            box.CheckAsync(new ActionOptions { Timeout = TimeSpan.FromMilliseconds(1_100) })
        );
        Assert.Equal("ACTION_FAILED", error.Code);
        Assert.Contains("it is not stable", error.Message, StringComparison.Ordinal);
        Assert.Empty(await app.EvaluateAsync<string[]>("() => window.seen"));
        await app.EvaluateRawAsync("() => document.querySelector('label')?.style.setProperty('animation', 'none')");
        await box.CheckAsync();
        Assert.Equal(["LABEL"], await app.EvaluateAsync<string[]>("() => window.seen"));
        Assert.True(await box.IsCheckedAsync());
    }

    [Fact]
    public async Task Starts_a_window_swipe_on_the_scroll_container_under_the_windows_centre_sized_by_it_when_the_container_ends_just_past_the_centre()
    {
        var app = await OpenOnAsync("/pane-past-centre");
        await app.Screen.SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down });
        var height = await app.EvaluateAsync<double>(
            "() => document.querySelector('[role=\"list\"]')?.clientHeight ?? 0"
        );
        await TouchIntegration.PollAsync(
            () => app.EvaluateAsync<double>("() => document.querySelector('[role=\"list\"]')?.scrollTop ?? -1"),
            top => top >= Math.Floor(height * 0.5)
        );
        Assert.Equal(0, await app.EvaluateAsync<double>("() => window.scrollY"));
    }

    [Fact]
    public async Task Has_the_page_count_the_lift_of_a_tap_long_press_drag_and_swipe_between_two_points_by_the_time_each_step_returns()
    {
        var app = await OpenOnAsync("/lift");
        var card = app.Screen.GetByRole("button", "Card");
        await card.TapAsync();
        Assert.Equal(1, await app.EvaluateAsync<double>("() => window.lifts"));
        await card.LongPressAsync(new LongPressOptions { Duration = TimeSpan.FromMilliseconds(100) });
        Assert.Equal(2, await app.EvaluateAsync<double>("() => window.lifts"));
        await card.DragToAsync(app.Screen.GetByRole("region", "Drop"));
        Assert.Equal(3, await app.EvaluateAsync<double>("() => window.lifts"));
        await app.Screen.SwipeAsync(
            new SwipePathOptions
            {
                From = new Point(40, 120),
                To = new Point(240, 120),
                Duration = TimeSpan.FromMilliseconds(100),
            }
        );
        Assert.Equal(4, await app.EvaluateAsync<double>("() => window.lifts"));
    }

    [Fact]
    public async Task Completes_a_drag_within_its_timeout_when_its_lift_opens_an_alert_the_dialog_handler_answers_only_after_that_timeout()
    {
        var app = await OpenOnAsync("/lift-alert");
        var types = new List<DialogType>();
        await app.OnDialogAsync(async dialog =>
        {
            types.Add(dialog.Type);
            await Task.Delay(5_000);
            await dialog.AcceptAsync();
        });
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        await app
            .Screen.GetByRole("button", "Card")
            .DragToAsync(
                app.Screen.GetByRole("region", "Drop"),
                new ActionOptions { Timeout = TimeSpan.FromMilliseconds(2_000) }
            );
        Assert.True(System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds < 2_000);
        Assert.Equal([DialogType.Alert], types);
    }

    [Fact]
    public async Task Taps_and_swipes_inside_a_frame_of_another_site()
    {
        var app = await OpenOnAsync("/framed");
        Task<string[]> Heard() => app.EvaluateAsync<string[]>("() => window.frame");
        // FIXME: Chromium can route input to a frame of another site only some time after the frame's script runs. A tap
        // sent before then lost its touch events, or all of its events, on a busy machine. The frame says it is ready on
        // the first mouse move that reaches it at the point of the tap. The mouse moves 1px each time, so each move is new.
        var x = 60;
        await TouchIntegration.PollAsync(
            async () =>
            {
                x = x == 60 ? 61 : 60;
                await app.Mouse.MoveAsync(x, 20);
                return await Heard();
            },
            entries => entries.Contains("ready"),
            TimeSpan.FromSeconds(10)
        );
        await app.Screen.TapAtAsync(new Point(60, 20));
        await TouchIntegration.PollStringsAsync(Heard, ["ready", "touchstart:tap", "touchend:tap", "click:tap"]);
        await app.Screen.SwipeAsync(new SwipePathOptions { From = new Point(60, 170), To = new Point(60, 60) });
        // The frame fires its scroll event when it next draws, which can come after the touch ends.
        await TouchIntegration.PollAsync(Heard, entries => entries.Length == 7);
        var swiped = (await Heard())[4..];
        Assert.Contains("scrolled", swiped);
        Assert.Equal(["touchstart:list", "touchend:list"], swiped.Where(entry => entry != "scrolled"));
    }

    [Fact]
    public async Task Taps_an_element_that_slides_into_place_where_it_comes_to_rest_not_what_was_under_it_on_the_way()
    {
        var app = await OpenOnAsync("/sliding");
        await app.EvaluateRawAsync("() => document.getElementById('panel')?.classList.add('open')");
        await app.Screen.GetByRole("button", "Toggle").TapAsync();
        Assert.Equal(["touchstart:panel", "click:panel"], await app.EvaluateAsync<string[]>("() => window.taps"));
    }

    [Theory]
    [InlineData("Go")]
    [InlineData("AriaGo")]
    public async Task Refuses_a_button_the_page_disables_as_it_scrolls_into_view_rather_than_touch_it_once_it_rests(
        string name
    )
    {
        var app = await OpenOnAsync("/disabled-on-scroll");
        var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
            app
                .Screen.GetByRole("button", name)
                .TapAsync(new ActionOptions { Timeout = TimeSpan.FromMilliseconds(1_500) })
        );
        Assert.Equal("ACTION_FAILED", error.Code);
        Assert.Contains("it is disabled", error.Message, StringComparison.Ordinal);
        Assert.Empty(await app.EvaluateAsync<string[]>("() => window.taps"));
    }

    [Fact]
    public async Task Refuses_a_drag_whose_source_the_page_disables_while_the_drag_waits_for_its_covered_target()
    {
        var app = await OpenOnAsync("/drag-source-disabled");
        var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
            app
                .Screen.GetByRole("button", "Card")
                .DragToAsync(
                    app.Screen.GetByRole("region", "Drop"),
                    new ActionOptions { Timeout = TimeSpan.FromMilliseconds(3_000) }
                )
        );
        Assert.Equal("ACTION_FAILED", error.Code);
        Assert.Contains("it is disabled", error.Message, StringComparison.Ordinal);
        Assert.Empty(await app.EvaluateAsync<string[]>("() => window.taps"));
    }

    [Fact]
    public async Task Refuses_to_check_a_box_whose_label_the_page_disables_it_for_as_the_label_scrolls_into_view()
    {
        var app = await OpenOnAsync("/label-disabled-on-scroll");
        var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
            app.Locator("#lbl").CheckAsync(new ActionOptions { Timeout = TimeSpan.FromMilliseconds(1_500) })
        );
        Assert.Equal("ACTION_FAILED", error.Code);
        Assert.Contains("disabled", error.Message, StringComparison.Ordinal);
        Assert.Empty(await app.EvaluateAsync<string[]>("() => window.taps"));
        Assert.False(await app.Locator("#box").IsCheckedAsync());
    }

    [Fact]
    public async Task Checks_a_box_whose_label_scrolls_into_view_only_once_the_box_disabled_by_the_scroll_takes_the_touch_again()
    {
        var app = await OpenOnAsync("/label-enabled-after-scroll");
        var box = app.Screen.GetByRole("checkbox", "Agree");
        await box.CheckAsync(new ActionOptions { Timeout = TimeSpan.FromMilliseconds(5_000) });
        Assert.Equal(["touchstart:enabled"], await app.EvaluateAsync<string[]>("() => window.taps"));
        Assert.True(await app.Screen.GetByRole("checkbox", "Agree").IsCheckedAsync());
    }

    [Fact]
    public async Task Drags_onto_a_target_only_once_a_toast_covering_it_leaves()
    {
        var app = await OpenOnAsync("/flickering-drop");
        await app
            .Screen.GetByRole("button", "Card")
            .DragToAsync(
                app.Screen.GetByRole("region", "Drop"),
                new ActionOptions { Timeout = TimeSpan.FromMilliseconds(3_000) }
            );
        Assert.Equal(["cleared", "touchend:drop"], await app.EvaluateAsync<string[]>("() => window.taps"));
    }

    [Fact]
    public async Task Drags_onto_a_target_a_scrolling_container_shows_only_the_top_of_into_the_part_in_view()
    {
        var app = await OpenOnAsync("/clipped-drop");
        await app
            .Screen.GetByRole("button", "Card")
            .DragToAsync(
                app.Screen.GetByRole("region", "Drop"),
                new ActionOptions { Timeout = TimeSpan.FromMilliseconds(3_000) }
            );
        var last = await app.EvaluateAsync<string?>(
            """
            () => {
              const [x = -1, y = -1] = window.points.at(-1) ?? [];
              return document.elementFromPoint(x, y)?.id;
            }
            """
        );
        Assert.Equal("drop", last);
    }

    [Fact]
    public async Task Refuses_a_drag_whose_source_starts_to_move_while_the_drag_waits_for_its_covered_target()
    {
        var app = await OpenOnAsync("/drag-source-moves");
        var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
            app
                .Screen.GetByRole("button", "Card")
                .DragToAsync(
                    app.Screen.GetByRole("region", "Drop"),
                    new ActionOptions { Timeout = TimeSpan.FromMilliseconds(3_000) }
                )
        );
        Assert.Equal("ACTION_FAILED", error.Code);
        Assert.Contains("not stable", error.Message, StringComparison.Ordinal);
        Assert.Empty(await app.EvaluateAsync<string[]>("() => window.taps"));
    }

    [Fact]
    public async Task Waits_for_an_element_with_no_box_of_its_own_display_contents_to_stop_moving_and_swipes_the_list_it_wraps()
    {
        var app = await OpenOnAsync("/contents");
        var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
            app.Locator("#sliding").TapAsync(new ActionOptions { Timeout = TimeSpan.FromMilliseconds(2_000) })
        );
        Assert.Equal("ACTION_FAILED", error.Code);
        Assert.Contains("it is not stable", error.Message, StringComparison.Ordinal);
        Assert.Empty(await app.EvaluateAsync<string[]>("() => window.taps"));
        await app.Locator("#wrap").SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down });
        Assert.True(await app.EvaluateAsync<double>("() => document.getElementById('feed')?.scrollTop ?? -1") > 0);
    }

    [Fact]
    public async Task Refuses_a_touch_swipe_too_short_to_pan_at_the_page_zoom_rather_than_tap_what_is_under_it()
    {
        var app = await OpenOnAsync("/swipe-button");
        var width = await app.EvaluateAsync<double>("() => innerWidth");
        await app.MainEvaluateAsync(
            "({ webContents }) => { for (const contents of webContents.getAllWebContents()) contents.setZoomFactor(0.75); }"
        );
        await TouchIntegration.PollAsync(
            () => app.EvaluateAsync<double>("() => innerWidth"),
            innerWidth => innerWidth > width
        );
        var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
            app.Screen.SwipeAsync(
                new SwipePathOptions
                {
                    From = new Point(80, 120),
                    To = new Point(80, 100),
                    Duration = TimeSpan.FromMilliseconds(180),
                }
            )
        );
        Assert.Equal("ACTION_FAILED", error.Code);
        Assert.Contains("too short", error.Message, StringComparison.Ordinal);
        Assert.Empty(await app.EvaluateAsync<string[]>("() => window.taps"));
    }

    [Fact]
    public async Task Follows_a_link_a_touch_tap_opens_so_the_next_step_reads_the_new_page()
    {
        var app = await OpenOnAsync("/nav");
        await app.Screen.GetByRole("link", "Next").TapAsync();
        Assert.Equal("Next", await app.Screen.GetByRole("heading", "Next").TextContentAsync());
        Assert.Equal("/next", await app.EvaluateAsync<string>("() => location.pathname"));
    }

    [Fact]
    public async Task Drags_a_draggable_element_with_touch_events_and_starts_no_HTML_drag_and_drop()
    {
        var app = await OpenOnAsync("/draggable");
        await app.Screen.GetByRole("button", "Card").DragToAsync(app.Screen.GetByRole("region", "Drop"));
        Assert.Equal(["touchstart", "touchend"], await app.EvaluateAsync<string[]>("() => window.seen"));
    }

    [Fact]
    public async Task Selects_no_text_with_a_triple_tap_where_a_triple_click_selects_the_paragraph()
    {
        var app = await OpenOnAsync("/paragraph");
        var paragraph = app.Screen.GetByText(ParagraphText);
        await paragraph.TapAsync(new TapOptions { Count = 3 });
        Assert.Equal("", await app.EvaluateAsync<string?>("() => getSelection()?.toString()"));
        await paragraph.ClickAsync(new TapOptions { Count = 3 });
        Assert.Equal(ParagraphText, (await app.EvaluateAsync<string?>("() => getSelection()?.toString()"))?.Trim());
    }
}
