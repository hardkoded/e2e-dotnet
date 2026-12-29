// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Desktop;

namespace E2E.Desktop.Tests.Driver;

/// <summary>Ported from the <c>tests</c> module of <c>crates/e2e-desktop-napi/src/mouse.rs</c>.</summary>
public sealed class MouseTests
{
    [Fact]
    public void Parses_mouse_buttons_and_rejects_unknown_names()
    {
        Assert.Equal(MouseButton.Left, Mouse.ParseButton("left"));
        Assert.Equal(MouseButton.Right, Mouse.ParseButton("right"));
        Assert.Equal(MouseButton.Middle, Mouse.ParseButton("middle"));
        Assert.Equal(Codes.InvalidArgs, Assert.Throws<Failure>(() => Mouse.ParseButton("side")).Code);
    }

    [Fact]
    public void Tracks_held_buttons_in_lifo_order_isolated_per_holder()
    {
        var tracker = new MouseTracker();
        var n1 = tracker.AllocEventNumber();
        var n2 = tracker.AllocEventNumber();
        Assert.Equal((1L, 2L), (n1, n2));

        tracker.Press(10, MouseButton.Left, n1, (100.0, 50.0));
        tracker.Press(10, MouseButton.Right, n2, (120.0, 50.0));
        tracker.Press(20, MouseButton.Middle, 3, (300.0, 400.0));

        Assert.True(tracker.IsHeld(10, MouseButton.Left));
        Assert.True(tracker.IsHeld(10, MouseButton.Right));
        Assert.False(tracker.IsHeld(10, MouseButton.Middle));
        Assert.Equal(new HeldButton(MouseButton.Right, n2), tracker.ActiveDrag(10));
        Assert.Equal((120.0, 50.0), tracker.LastPoint(10));

        // Releasing right leaves left as the active drag button.
        Assert.Equal(new HeldButton(MouseButton.Right, n2), tracker.ReleaseOne(10, MouseButton.Right, (130.0, 55.0)));
        Assert.Equal(new HeldButton(MouseButton.Left, n1), tracker.ActiveDrag(10));
        Assert.Equal((130.0, 55.0), tracker.LastPoint(10));

        // Pressing right again and reading HeldAll returns LIFO order without disturbing holder 20.
        var n3 = tracker.AllocEventNumber();
        tracker.Press(10, MouseButton.Right, n3, (140.0, 60.0));
        var (all, last) = tracker.HeldAll(10);
        Assert.Equal([new HeldButton(MouseButton.Right, n3), new HeldButton(MouseButton.Left, n1)], all);
        Assert.Equal((140.0, 60.0), last);

        tracker.ClearHolder(10);
        Assert.False(tracker.IsHeld(10, MouseButton.Left));
        Assert.True(tracker.IsHeld(20, MouseButton.Middle));
    }

    [Fact]
    public void Interpolates_waypoints_for_drags_and_explicit_steps()
    {
        // Plain move defaults to one step directly to target.
        Assert.Equal([(100.0, 0.0)], Mouse.Waypoints((0.0, 0.0), (100.0, 0.0), null, false));
        // Dragging interpolates between 2 and 10 steps ending at exact destination.
        var short_ = Mouse.Waypoints((0.0, 0.0), (10.0, 0.0), null, true);
        Assert.Equal(2, short_.Count);
        Assert.Equal((10.0, 0.0), short_[^1]);
        var long_ = Mouse.Waypoints((0.0, 0.0), (500.0, 0.0), null, true);
        Assert.Equal(10, long_.Count);
        Assert.Equal((500.0, 0.0), long_[^1]);
        // Zero-distance drag sends one event.
        Assert.Equal([(50.0, 50.0)], Mouse.Waypoints((50.0, 50.0), (50.0, 50.0), null, true));
        // Explicit steps override default, including steps = 1 while dragging.
        Assert.Equal([(100.0, 0.0)], Mouse.Waypoints((0.0, 0.0), (100.0, 0.0), 1, true));
        Assert.Equal(
            [(25.0, 5.0), (50.0, 10.0), (75.0, 15.0), (100.0, 20.0)],
            Mouse.Waypoints((0.0, 0.0), (100.0, 20.0), 4, false)
        );
        // steps = 0 and steps > MaxSteps are refused; missing origin jumps directly to target.
        Assert.Equal([(100.0, 20.0)], Mouse.Waypoints(null, (100.0, 20.0), 4, false));
        Assert.Equal(
            Codes.InvalidArgs,
            Assert.Throws<Failure>(() => Mouse.Waypoints((0.0, 0.0), (10.0, 10.0), 0, false)).Code
        );
        Assert.Equal(
            Codes.InvalidArgs,
            Assert.Throws<Failure>(() => Mouse.Waypoints((0.0, 0.0), (10.0, 10.0), Mouse.MaxSteps + 1, false)).Code
        );
        Assert.Equal(Codes.InvalidArgs, Assert.Throws<Failure>(() => Mouse.FinitePoint(double.NaN, 0.0)).Code);
    }
}
