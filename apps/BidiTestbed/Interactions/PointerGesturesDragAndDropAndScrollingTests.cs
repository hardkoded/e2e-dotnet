// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using BidiTestbed.E2ETests.Fixtures;
using E2E.Engine;

namespace BidiTestbed.E2ETests.Interactions;

/// <summary>Upstream's <c>describe('pointer gestures, drag-and-drop, and scrolling')</c> of <c>apps/bidi-testbed/tests/interactions.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Bidi")]
public sealed class PointerGesturesDragAndDropAndScrollingTests : TestbedTest
{
    private sealed record Box(int X, int Y, int Width, int Height);

    private sealed record Point2(int X, int Y);

    // The test.beforeEach of the describe.
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await Screen.NavigateAsync("/interactions");
    }

    [Fact]
    public async Task Performs_tap_doubleTap_multi_tap_modifier_tap_secondaryTap_hover_and_longPress()
    {
        var gestureBtn = Screen.GetByRole("button", "Gesture target");
        var gestureLog = Screen.GetByRole("status", "Gesture status");
        await gestureBtn.TapAsync();
        await Expect.That(gestureLog).ToHaveTextAsync("tapped");
        await gestureBtn.DoubleTapAsync();
        await Expect.That(gestureLog).ToHaveTextAsync("double-tapped");

        await Screen.GetByRole("button", "Multi-tap target").TapAsync(new TapOptions { Count = 3 });
        await Expect.That(Screen.GetByRole("status", "Multi-tap count")).ToHaveTextAsync("3");

        await Screen
            .GetByRole("button", "Modifier target")
            .TapAsync(new TapOptions { Modifiers = [KeyModifier.Shift] });
        await Expect.That(Screen.GetByRole("status", "Modifier status")).ToHaveTextAsync("Shift");

        await Screen
            .GetByRole("button", "Hold target")
            .LongPressAsync(new LongPressOptions { Duration = TimeSpan.FromMilliseconds(500) });
        await Expect.That(Screen.GetByRole("status", "Hold status")).ToHaveTextAsync("long-pressed");

        var menu = Screen.GetByRole("menu", "File actions");
        await Expect.That(menu).ToBeHiddenAsync();
        await Screen.GetByText("report.pdf", true).SecondaryTapAsync();
        await Expect.That(menu).ToBeVisibleAsync();
        await menu.GetByRole("menuitem", "Rename").TapAsync();
        await Expect.That(Screen.GetByRole("status", "Context status")).ToHaveTextAsync("renamed");

        await Expect.That(Screen.GetByText("Tooltip visible")).ToBeHiddenAsync();
        await Screen.GetByText("Hover here", true).HoverAsync();
        await Expect.That(Screen.GetByText("Tooltip visible")).ToBeVisibleAsync();

        var covered = await RefusedAsync(() =>
            Screen
                .GetByRole("button", "Covered button")
                .TapAsync(new ActionOptions { Timeout = TimeSpan.FromMilliseconds(400) })
        );
        Assert.Equal("ACTION_FAILED", covered.Code);
        Assert.Contains("another element", covered.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Supports_pointer_driven_dragTo_and_HTML5_draggable_dragTo()
    {
        await Screen.GetByTestId("pointer-card").DragToAsync(Screen.GetByLabel("Pointer drop zone"));
        await Expect.That(Screen.GetByRole("status", "Pointer drag status")).ToHaveTextAsync("dropped");

        await Screen.GetByTestId("html-card").DragToAsync(Screen.GetByLabel("HTML drop zone"));
        await Expect.That(Screen.GetByRole("status", "HTML drag status")).ToHaveTextAsync("dropped:html-card");
    }

    [Fact]
    public async Task Dispatches_viewport_point_actions_tapAt_doubleTapAt_swipe_path_and_context_mouse()
    {
        var pad = Screen.GetByTestId("point-pad");
        await pad.ScrollIntoViewAsync();

        var box = await EvaluateAsync<Box>(
            """
            () => {
              const rect = document.getElementById('point-pad').getBoundingClientRect();
              return { x: Math.round(rect.left), y: Math.round(rect.top), width: Math.round(rect.width), height: Math.round(rect.height) };
            }
            """
        );

        var cx = box.X + (int)Math.Round(box.Width / 2.0, MidpointRounding.AwayFromZero);
        var cy = box.Y + (int)Math.Round(box.Height / 2.0, MidpointRounding.AwayFromZero);
        var pointLog = Screen.GetByRole("status", "Point pad status");

        await Screen.TapAtAsync(new ScreenPoint(cx, cy));
        await Expect.That(pointLog).ToHaveTextAsync("tap");

        await Screen.DoubleTapAtAsync(new ScreenPoint(cx, cy));
        await Expect.That(pointLog).ToHaveTextAsync("doubleTap");

        await Screen.SwipeAsync(
            new SwipePathOptions
            {
                From = new ScreenPoint(box.X + 30, cy),
                To = new ScreenPoint(box.X + box.Width - 30, cy),
                Duration = TimeSpan.FromMilliseconds(150),
            }
        );
        await Expect.That(pointLog).ToHaveTextAsync("dragged:right");

        await BidiContext.Mouse.MoveAsync(box.X + box.Width - 30, cy);
        await BidiContext.Mouse.DownAsync();
        await BidiContext.Mouse.MoveAsync(box.X + 30, cy);
        await BidiContext.Mouse.UpAsync();
        await Expect.That(pointLog).ToHaveTextAsync("dragged:left");
    }

    [Fact]
    public async Task Scrolls_containers_with_scrollTo_mouse_wheel_and_tracks_toBeInViewport()
    {
        var footnote = Screen.GetByText("Reached bottom footnote");
        await Expect.That(footnote).Not.ToBeInViewportAsync();

        async Task<double> ScrollPosition() =>
            double.Parse(
                await Screen.GetByRole("status", "Scroll position").TextContentAsync() ?? "NaN",
                System.Globalization.CultureInfo.InvariantCulture
            );

        var pane = Screen.GetByRole("list", "Scrollable list");
        await pane.ScrollToAsync(ScrollEdge.Bottom);
        await Expect.Poll(ScrollPosition).ToBeGreaterThanAsync(100);

        await pane.ScrollToAsync(ScrollEdge.Top);
        await Expect.That(Screen.GetByRole("status", "Scroll position")).ToHaveTextAsync("0");

        await pane.ScrollIntoViewAsync();
        var paneBox = await EvaluateAsync<Point2>(
            """
            () => {
              const rect = document.getElementById('scroll-pane').getBoundingClientRect();
              return { x: Math.round(rect.left + rect.width / 2), y: Math.round(rect.top + rect.height / 2) };
            }
            """
        );
        await BidiContext.Mouse.MoveAsync(paneBox.X, paneBox.Y);
        await BidiContext.Mouse.WheelAsync(0, 240);
        await Expect.Poll(ScrollPosition).ToBeGreaterThanAsync(0);

        var horizontal = Screen.GetByLabel("Horizontal strip");
        await horizontal.ScrollToAsync(ScrollEdge.Right);
        var scrollLeft = await EvaluateAsync<double>("() => document.getElementById('h-scroll-pane').scrollLeft");
        Assert.True(scrollLeft > 100);

        await Screen.ScrollToAsync(ScrollEdge.Bottom);
        await Expect.That(footnote).ToBeInViewportAsync(ratio: 1);
    }

    [Fact]
    public async Task Dispatches_mouse_wheel_even_when_the_page_pauses_requestAnimationFrame_and_setTimeout()
    {
        var pane = Screen.GetByRole("list", "Scrollable list");
        await pane.ScrollIntoViewAsync();
        var paneBox = await EvaluateAsync<Point2>(
            """
            () => {
              const rect = document.getElementById('scroll-pane').getBoundingClientRect();
              Object.assign(window, { requestAnimationFrame: () => 0, setTimeout: () => 0 });
              return { x: Math.round(rect.left + rect.width / 2), y: Math.round(rect.top + rect.height / 2) };
            }
            """
        );
        await BidiContext.Mouse.MoveAsync(paneBox.X, paneBox.Y);
        await BidiContext.Mouse.WheelAsync(0, 240);
        await Expect
            .Poll(async () =>
                double.Parse(
                    await Screen.GetByRole("status", "Scroll position").TextContentAsync() ?? "NaN",
                    System.Globalization.CultureInfo.InvariantCulture
                )
            )
            .ToBeGreaterThanAsync(0);
    }
}
