// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using DesktopTestbed.E2ETests.Fixtures;
using E2E;

namespace DesktopTestbed.E2ETests.Physical;

/// <summary>
/// Upstream's <c>describe('physical input')</c> of <c>tests-physical/physical.e2e.ts</c>: double-click, hover, and a tap at a point, which need the
/// real pointer. It moves your pointer and brings the app forward, so run it by hand, with nothing else to do on the Mac for a few seconds.
/// </summary>
public sealed class PhysicalInputTests : TestbedTest
{
    /// <summary>Upstream's <c>e2e.physical.config.ts</c>: <c>desktop({ physicalInput: true })</c>.</summary>
    protected override DesktopOptions CreateDesktopOptions() => new() { PhysicalInput = true };

    /// <summary>The Controls window as a screen: <c>Screen</c> stays on the Sign In window. Upstream's <c>controls</c> fixture.</summary>
    private WindowScreen Controls { get; set; } = null!;

    /// <summary>Upstream's <c>controls</c> fixture, which is <c>auto</c>: the Controls window open and active in every test, and that window as a screen.</summary>
    [SetUp]
    public async Task OpenTheControlsWindow()
    {
        await App.OpenAsync();
        // Through `desktop`, which makes the window active: the real pointer and keyboard go to the active window.
        await WindowContext.WaitForScreenAsync(() => Screen.GetByRole("button", "Controls…").TapAsync());
        Controls = (await ScreenContext.ScreensAsync(new ScreenMatcher { Title = "Controls" }))[0];
    }

    [Test]
    public async Task Double_clicks_a_control_with_the_real_pointer()
    {
        await Controls.GetByRole("button", "Double-click me").DoubleTapAsync();
        await Expect.That(Controls.GetByTestId("controls-status")).ToHaveTextAsync("Double-clicked");
    }

    [Test]
    public async Task Refuses_to_double_click_a_disabled_control()
    {
        // AppKit takes the clicks and ignores them: the gesture waits for the button to be enabled, then fails.
        var refused = await RefusedAsync(() =>
            Controls
                .GetByRole("button", "Disabled")
                .DoubleTapAsync(new ActionOptions { Timeout = TimeSpan.FromSeconds(1) })
        );
        Assert.That(refused.ToString(), Does.Match("disabled"));
    }

    [Test]
    public async Task Hovers_a_view_with_the_real_pointer()
    {
        await Controls.GetByTestId("hover").HoverAsync();
        await Expect.That(Controls.GetByTestId("hover-status")).ToHaveTextAsync("Hovered");
    }

    [Test]
    public async Task Presses_a_key_into_a_field_of_a_window_another_holds_the_keyboard_from()
    {
        // The Controls window holds the keyboard; the Sign In window is made active, and the press must bring it forward first.
        var signIn = await WindowContext.WaitForScreenAsync(new ScreenMatcher { Title = "Sign In" });
        await signIn.ActivateAsync();
        await Screen.GetByTestId("username").PressAsync("x");
        await Expect.That(Screen.GetByTestId("username")).ToHaveValueAsync("x");
    }

    [Test]
    public async Task Taps_a_point_in_the_window_and_types_through_the_real_keyboard()
    {
        var note = Controls.GetByRole("textbox", "Note");
        var box = await note.BoundingBoxAsync();
        Assert.That(box, Is.Not.Null);
        await Controls.TapAtAsync(new ScreenPoint(box!.X + box.Width / 2, box.Y + box.Height / 2));
        // The tap put focus in the field: typing below would focus it by itself, and pass whether the tap landed or not.
        await Expect.That(note).ToBeFocusedAsync();
        await note.PressSequentiallyAsync("by hand");
        await note.PressAsync("Enter");
        await Expect.That(Controls.GetByTestId("controls-status")).ToHaveTextAsync("Submitted: by hand");
    }

    [Test]
    public async Task Pauses_a_drag_midway_while_keeping_the_mouse_button_down_inspects_the_preview_then_releases_to_commit()
    {
        var timeline = Controls.GetByTestId("timeline");
        var box = await timeline.BoundingBoxAsync();
        Assert.That(box, Is.Not.Null);
        var y = box!.Y + box.Height / 2;
        var mouse = Controls.Members<DesktopScreenMembers>().Mouse;
        await mouse.MoveAsync(box.X + box.Width * 0.25, y);
        await mouse.DownAsync();
        await mouse.MoveAsync(box.X + box.Width * 0.5, y);
        await Expect.That(Controls.GetByTestId("timeline-preview")).ToHaveTextAsync("Preview 50%");
        await Expect.That(Controls.GetByTestId("timeline-committed")).ToHaveTextAsync("Uncommitted");
        await mouse.MoveAsync(box.X + box.Width * 0.75, y);
        await Expect.That(Controls.GetByTestId("timeline-preview")).ToHaveTextAsync("Preview 75%");
        await Expect.That(Controls.GetByTestId("timeline-committed")).ToHaveTextAsync("Uncommitted");
        await mouse.UpAsync();
        await Expect.That(Controls.GetByTestId("timeline-committed")).ToHaveTextAsync("Committed 75%");
        await Expect.That(Controls.GetByTestId("timeline-preview")).ToHaveTextAsync("Idle");
    }
}
