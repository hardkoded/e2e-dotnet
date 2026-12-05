// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Cdp;
using E2E.Electron.Tests.Support;

namespace E2E.Electron.Tests.Input;

/// <summary>Ported from <c>describe('HeldInput across windows')</c> in upstream's <c>packages/electron/tests/unit/input.test.ts</c>.</summary>
public sealed class HeldInputAcrossWindowsTests
{
    [Fact]
    public async Task Carries_held_keys_and_buttons_across_windows_preserves_prior_owners_on_repeat_and_ignores_closed_or_rejected_presses()
    {
        var first = new ControlledPage("1");
        var second = new ControlledPage("2", first);
        var one = first;
        var two = second;

        await one.Keyboard.DownAsync("Shift");
        await one.Mouse.DownAsync(MouseButton.Left);
        Assert.True(two.Keyboard.Holds("Shift"));
        await two.Keyboard.PressAsync("Tab");
        await two.Mouse.WheelAsync(0, 60);
        Subset.AssertMatches(second.Events[0], """{"type":"rawKeyDown","key":"Tab","modifiers":8}""");
        Subset.AssertMatches(second.Events[2], """{"type":"mouseWheel","buttons":1,"modifiers":8}""");
        await two.Keyboard.UpAsync("Shift");
        await two.Mouse.UpAsync(MouseButton.Left);

        first.Events.Clear();
        await one.Keyboard.PressAsync("Tab");
        await one.Mouse.MoveAsync(10, 10);
        Subset.AssertMatches(first.Events[0], """{"type":"rawKeyDown","key":"Tab","modifiers":0}""");
        Subset.AssertMatches(first.Events[2], """{"type":"mouseMoved","button":"none","buttons":0,"modifiers":0}""");

        // `up('Shift')` clears a `ShiftRight` hold as on `main`, and `press('Shift')` clears an existing `Shift` hold.
        await one.Keyboard.DownAsync("ShiftRight");
        await two.Keyboard.UpAsync("Shift");
        Assert.False(one.Keyboard.Holds("Shift"));
        await one.Keyboard.DownAsync("Shift");
        await one.Keyboard.PressAsync("Shift");
        Assert.False(one.Keyboard.Holds("Shift"));

        // Releasing one of two held buttons sets `mouseMoved.button` to `'none'`, matching `main`.
        await one.Mouse.DownAsync(MouseButton.Left);
        await one.Mouse.DownAsync(MouseButton.Right);
        await one.Mouse.UpAsync(MouseButton.Right);
        first.Events.Clear();
        await one.Mouse.MoveAsync(11, 11);
        Subset.AssertMatches(first.Events[0], """{"type":"mouseMoved","button":"none","buttons":1}""");
        await one.Mouse.UpAsync(MouseButton.Left);

        // Repeating `down` in `two` keeps `one` as an owner when `two` closes, while releasing what only `two` pressed.
        await one.Keyboard.DownAsync("Shift");
        await one.Mouse.DownAsync(MouseButton.Left);
        second.Events.Clear();
        await two.Keyboard.DownAsync("Shift");
        await two.Mouse.DownAsync(MouseButton.Left);
        Subset.AssertMatches(second.Events[0], """{"key":"Shift","autoRepeat":true}""");
        await two.Keyboard.DownAsync("Meta");
        await two.Mouse.DownAsync(MouseButton.Right);
        two.Page.Emit(PageEvent.Close);
        first.Events.Clear();
        await one.Mouse.MoveAsync(12, 12);
        Subset.AssertMatches(first.Events[0], """{"type":"mouseMoved","button":"none","buttons":1,"modifiers":8}""");
        await one.Keyboard.UpAsync("Shift");
        await one.Mouse.UpAsync(MouseButton.Left);

        // Rejected `down` (shared or local) and rejected `up` on another window leave surviving state intact.
        var failOnThree = true;
        var three = new ControlledPage("3", one, _ => failOnThree ? Reply.Reject : Reply.Answer);
        await ControlledPage.Closed(three.Keyboard.DownAsync("Shift"));
        await ControlledPage.Closed(three.Mouse.DownAsync(MouseButton.Left));
        await ControlledPage.Closed(three.Keyboard.DownAsync("Alt", local: true));
        await ControlledPage.Closed(three.Mouse.DownAsync(MouseButton.Middle, 1, local: true));
        failOnThree = false;
        three.Events.Clear();
        await three.Mouse.MoveAsync(1, 1);
        Subset.AssertMatches(three.Events[0], """{"type":"mouseMoved","button":"none","buttons":0,"modifiers":0}""");
        failOnThree = true;
        first.Events.Clear();
        await one.Mouse.MoveAsync(13, 13);
        Subset.AssertMatches(first.Events[0], """{"type":"mouseMoved","button":"none","buttons":0,"modifiers":0}""");

        // A rejected `up` on another window still releases, as one that lands does.
        await one.Keyboard.DownAsync("Shift");
        await one.Mouse.DownAsync(MouseButton.Left);
        await ControlledPage.Closed(three.Keyboard.UpAsync("Shift"));
        await ControlledPage.Closed(three.Mouse.UpAsync(MouseButton.Left));
        first.Events.Clear();
        await one.Mouse.MoveAsync(15, 15);
        Subset.AssertMatches(first.Events[0], """{"type":"mouseMoved","button":"none","buttons":0,"modifiers":0}""");

        // A rejected `up` never revives an owner that closed while `up` was in flight.
        var doomed = new ControlledPage("doomed", one, _ => Reply.Hold);
        var transientOwner = new ControlledPage("transient", one);
        await transientOwner.Keyboard.DownAsync("Shift");
        await transientOwner.Mouse.DownAsync(MouseButton.Left);
        var inFlightKeyUp = ControlledPage.Settled(doomed.Keyboard.UpAsync("Shift"));
        var inFlightMouseUp = ControlledPage.Settled(doomed.Mouse.UpAsync(MouseButton.Left));
        transientOwner.Page.Emit(PageEvent.Close);
        doomed.Transport.RejectAll();
        Assert.Equal(["rejected", "rejected"], await Task.WhenAll(inFlightKeyUp, inFlightMouseUp));
        first.Events.Clear();
        await one.Mouse.MoveAsync(16, 16);
        Subset.AssertMatches(first.Events[0], """{"type":"mouseMoved","button":"none","buttons":0,"modifiers":0}""");

        // Nor does it undo a newer successful `up`.
        await one.Keyboard.DownAsync("Shift");
        await one.Mouse.DownAsync(MouseButton.Left);
        var staleKeyUp = ControlledPage.Settled(doomed.Keyboard.UpAsync("Shift"));
        var staleMouseUp = ControlledPage.Settled(doomed.Mouse.UpAsync(MouseButton.Left));
        await one.Keyboard.DownAsync("Shift");
        await one.Mouse.DownAsync(MouseButton.Left);
        await one.Keyboard.UpAsync("Shift");
        await one.Mouse.UpAsync(MouseButton.Left);
        doomed.Transport.RejectAll();
        await Task.WhenAll(staleKeyUp, staleMouseUp);
        first.Events.Clear();
        await one.Mouse.MoveAsync(17, 17);
        Subset.AssertMatches(first.Events[0], """{"type":"mouseMoved","button":"none","buttons":0,"modifiers":0}""");

        // Crashing a page clears its local key presses, pinned chord modifiers, and local button presses.
        var hangOne = true;
        var crashing = new ControlledPage("4", one, _ => hangOne ? Reply.Never : Reply.Answer);
        _ = crashing.Keyboard.PressAsync("Shift");
        crashing.Keyboard.PinModifier("Alt");
        _ = crashing.Mouse.DownAsync(MouseButton.Middle, 1, local: true);
        await Task.Delay(2);
        hangOne = false;
        crashing.Page.Crashed();
        crashing.Events.Clear();
        await crashing.Mouse.MoveAsync(14, 14);
        Subset.AssertMatches(crashing.Events[0], """{"type":"mouseMoved","button":"none","buttons":0,"modifiers":0}""");
    }
}
