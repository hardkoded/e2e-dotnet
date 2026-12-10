// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Cdp;
using E2E.Electron.Tests.Support;

namespace E2E.Electron.Tests.Input;

/// <summary>Ported from <c>describe('Mouse')</c> in upstream's <c>packages/electron/tests/unit/input.test.ts</c>.</summary>
public sealed class MouseTests
{
    [Fact]
    public async Task Clicks_as_a_move_a_press_and_a_release_at_the_point_once_per_click_with_the_held_modifiers()
    {
        var target = new InputRecorder();
        var held = new HeldInput();
        var keyboard = new E2E.Electron.Cdp.Keyboard(target, held);
        var mouse = new Mouse(target, keyboard, held);
        await keyboard.DownAsync("Shift");
        await mouse.ClickAsync(10, 20, MouseButton.Left, 2);
        var events = target.Events.Skip(1).ToList();
        Assert.Equal(5, events.Count);
        Subset.AssertMatches(events[0], """{"type":"mouseMoved","x":10,"y":20,"modifiers":8,"buttons":0}""");
        Subset.AssertMatches(
            events[1],
            """{"type":"mousePressed","button":"left","clickCount":1,"buttons":1,"x":10,"y":20,"modifiers":8}"""
        );
        Subset.AssertMatches(events[2], """{"type":"mouseReleased","button":"left","clickCount":1,"buttons":0}""");
        Subset.AssertMatches(events[3], """{"type":"mousePressed","clickCount":2}""");
        Subset.AssertMatches(events[4], """{"type":"mouseReleased","clickCount":2}""");
    }

    [Fact]
    public async Task Moves_with_the_button_held_and_releases_where_the_pointer_went()
    {
        var target = new InputRecorder();
        var held = new HeldInput();
        var mouse = new Mouse(target, new E2E.Electron.Cdp.Keyboard(target, held), held);
        await mouse.MoveAsync(1, 1);
        await mouse.DownAsync();
        await mouse.MoveAsync(50, 60);
        await mouse.UpAsync();
        var events = target.Events;
        Assert.Equal(
            ["mouseMoved", "mousePressed", "mouseMoved", "mouseReleased"],
            events.Select(e => e["type"]!.GetValue<string>())
        );
        Subset.AssertMatches(events[2], """{"x":50,"y":60,"button":"left","buttons":1}""");
        Subset.AssertMatches(events[3], """{"x":50,"y":60,"buttons":0}""");
    }

    [Fact]
    public async Task Sends_held_buttons_and_modifiers_on_wheel_events()
    {
        var page = new ControlledPage("1");
        await page.Keyboard.DownAsync("Shift");
        await page.Mouse.DownAsync(MouseButton.Left);
        await page.Mouse.WheelAsync(0, 120);
        Subset.AssertMatches(
            page.Events[^1],
            """{"type":"mouseWheel","buttons":1,"modifiers":8,"deltaX":0,"deltaY":120}"""
        );
    }
}
