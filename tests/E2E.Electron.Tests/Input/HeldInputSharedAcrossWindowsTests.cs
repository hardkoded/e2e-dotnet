// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Cdp;
using E2E.Electron.Tests.Support;

namespace E2E.Electron.Tests.Input;

/// <summary>Ported from <c>describe('held input shared across windows')</c> in upstream's <c>packages/electron/tests/unit/input.test.ts</c>.</summary>
public sealed class HeldInputSharedAcrossWindowsTests
{
    private static ControlledPage Closing(string id, ControlledPage opener) => new(id, opener, _ => Reply.Reject);

    private static ControlledPage Pending(string id, ControlledPage opener) => new(id, opener, _ => Reply.Hold);

    [Fact]
    public async Task Keeps_a_newer_press_button_when_an_older_press_on_a_closing_window_rejects()
    {
        var one = new ControlledPage("1");
        var doomed = Pending("doomed", one);
        var stale = ControlledPage.Settled(doomed.Mouse.DownAsync(MouseButton.Left));
        await one.Mouse.DownAsync(MouseButton.Right);
        doomed.Transport.RejectAll();
        Assert.Equal("rejected", await stale);
        one.Events.Clear();
        await one.Mouse.MoveAsync(5, 5);
        Subset.AssertMatches(one.Events[0], """{"type":"mouseMoved","button":"right","buttons":2}""");
    }

    [Fact]
    public async Task Restores_the_last_button_after_a_rejected_press_of_a_button_another_window_still_holds()
    {
        var one = new ControlledPage("1");
        var doomed = Closing("doomed", one);
        await one.Mouse.DownAsync(MouseButton.Left);
        await one.Mouse.DownAsync(MouseButton.Right);
        await ControlledPage.Closed(doomed.Mouse.DownAsync(MouseButton.Left));
        one.Events.Clear();
        await one.Mouse.MoveAsync(5, 5);
        Subset.AssertMatches(one.Events[0], """{"type":"mouseMoved","button":"right","buttons":3}""");
    }

    [Theory]
    [InlineData("press")]
    [InlineData("release")]
    public async Task Keeps_a_newer_press_of_the_same_button_and_a_newer_release_when_an_older_press_rejects(
        string later
    )
    {
        var one = new ControlledPage("1");
        var three = new ControlledPage("3", one);
        var doomed = Pending("doomed", one);
        // A rollback here would put `right` back as the last button: it is still held.
        await one.Mouse.DownAsync(later == "press" ? MouseButton.Right : MouseButton.Left);
        await one.Mouse.DownAsync(MouseButton.Right);
        var stale = ControlledPage.Settled(doomed.Mouse.DownAsync(MouseButton.Middle));
        if (later == "press")
        {
            await three.Mouse.DownAsync(MouseButton.Middle);
        }
        else
        {
            await one.Mouse.UpAsync(MouseButton.Left);
        }

        doomed.Transport.RejectAll();
        Assert.Equal("rejected", await stale);
        one.Events.Clear();
        await one.Mouse.MoveAsync(5, 5);
        Subset.AssertMatches(
            one.Events[0],
            later == "press"
                ? """{"type":"mouseMoved","button":"middle","buttons":6}"""
                : """{"type":"mouseMoved","button":"none","buttons":2}"""
        );
    }

    [Fact]
    public async Task Rolls_a_rejected_press_back_to_none_when_a_closed_window_let_go_of_the_previous_last_button_meanwhile()
    {
        var one = new ControlledPage("1");
        var two = new ControlledPage("2", one);
        var doomed = Pending("doomed", one);
        await two.Mouse.DownAsync(MouseButton.Right);
        var stale = ControlledPage.Settled(doomed.Mouse.DownAsync(MouseButton.Middle));
        two.Page.Emit(PageEvent.Close);
        doomed.Transport.RejectAll();
        Assert.Equal("rejected", await stale);
        one.Events.Clear();
        await one.Mouse.MoveAsync(5, 5);
        Subset.AssertMatches(one.Events[0], """{"type":"mouseMoved","button":"none","buttons":0}""");
    }

    [Fact]
    public async Task Keeps_a_window_own_hold_when_its_repeated_press_of_that_button_fails()
    {
        var one = new ControlledPage("1");
        var failing = false;
        var two = new ControlledPage("2", one, _ => failing ? Reply.Reject : Reply.Answer);
        await two.Mouse.DownAsync(MouseButton.Left);
        failing = true;
        await ControlledPage.Closed(two.Mouse.DownAsync(MouseButton.Left));
        one.Events.Clear();
        await one.Mouse.MoveAsync(5, 5);
        Subset.AssertMatches(one.Events[0], """{"type":"mouseMoved","button":"left","buttons":1}""");
    }

    [Fact]
    public async Task Commits_a_release_on_a_closing_window_at_once_keeping_a_newer_press_button()
    {
        var one = new ControlledPage("1");
        var three = new ControlledPage("3", one);
        var doomed = Pending("doomed", one);
        await one.Mouse.DownAsync(MouseButton.Left);
        var stale = ControlledPage.Settled(doomed.Mouse.UpAsync(MouseButton.Left));
        await three.Mouse.DownAsync(MouseButton.Right);
        doomed.Transport.RejectAll();
        Assert.Equal("rejected", await stale);
        one.Events.Clear();
        await one.Mouse.MoveAsync(5, 5);
        Subset.AssertMatches(one.Events[0], """{"type":"mouseMoved","button":"right","buttons":2}""");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Releases_a_held_button_the_same_way_for_a_failed_single_and_double_click_in_a_closing_window(
        int clickCount
    )
    {
        var one = new ControlledPage("1");
        var doomed = Closing("doomed", one);
        await one.Mouse.DownAsync(MouseButton.Left);
        await ControlledPage.Closed(doomed.Mouse.ClickAsync(5, 5, MouseButton.Left, clickCount));
        one.Events.Clear();
        await one.Mouse.MoveAsync(6, 6);
        Subset.AssertMatches(one.Events[0], """{"type":"mouseMoved","button":"none","buttons":0}""");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Releases_a_held_key_the_same_way_for_one_and_two_overlapping_failed_releases(int releases)
    {
        var one = new ControlledPage("1");
        await one.Keyboard.DownAsync("Shift");
        var doomed = Enumerable.Range(0, releases).Select(n => Pending($"doomed{n}", one)).ToArray();
        // Every release is in flight before any of them is rejected.
        var pending = doomed.Select(page => ControlledPage.Settled(page.Keyboard.UpAsync("Shift"))).ToArray();
        foreach (var page in doomed)
        {
            page.Transport.RejectAll();
        }

        Assert.Equal(Enumerable.Repeat("rejected", releases), await Task.WhenAll(pending));
        Assert.False(one.Keyboard.Holds("Shift"));
    }

    [Fact]
    public async Task Releases_a_held_button_at_a_gesture_release_as_a_tap_does()
    {
        var one = new ControlledPage("1");
        await one.Mouse.DownAsync(MouseButton.Left);
        await one.Mouse.DownAsync(MouseButton.Left, 1, local: true);
        one.Events.Clear();
        await one.Mouse.UpAsync(MouseButton.Left, 1, local: true);
        await one.Mouse.MoveAsync(6, 6);
        Subset.AssertMatches(
            one.EventArray,
            """[{"type":"mouseReleased","button":"left","buttons":0},{"type":"mouseMoved","button":"none","buttons":0}]"""
        );
    }

    [Fact]
    public async Task Keeps_Shift_while_another_Shift_key_is_held_and_releases_both_by_the_plain_name()
    {
        var one = new ControlledPage("1");
        var two = new ControlledPage("2", one);
        await one.Keyboard.DownAsync("ShiftRight");
        await two.Keyboard.DownAsync("ShiftLeft");
        await two.Keyboard.UpAsync("ShiftLeft");
        one.Events.Clear();
        await one.Mouse.MoveAsync(6, 6);
        Subset.AssertMatches(one.Events[0], """{"type":"mouseMoved","modifiers":8}""");
        // `two` let go of its own Shift key: closing `one` releases Shift.
        one.Page.Emit(PageEvent.Close);
        Assert.False(two.Keyboard.Holds("Shift"));

        var three = new ControlledPage("3");
        await three.Keyboard.DownAsync("ShiftRight");
        await three.Keyboard.UpAsync("Shift");
        Assert.False(three.Keyboard.Holds("Shift"));
        three.Events.Clear();
        await three.Keyboard.DownAsync("ShiftRight");
        Subset.AssertMatches(three.Events[0], """{"type":"rawKeyDown","code":"ShiftRight","autoRepeat":false}""");
    }

    [Fact]
    public async Task Releases_a_key_held_in_one_window_when_another_window_presses_it_as_one_keyboard_does()
    {
        var one = new ControlledPage("1");
        var two = new ControlledPage("2", one);
        await one.Keyboard.DownAsync("Shift");
        Assert.True(two.Keyboard.Holds("Shift"));
        await two.Keyboard.PressAsync("Shift");
        Assert.False(one.Keyboard.Holds("Shift"));
    }

    [Fact]
    public async Task Releases_a_button_held_in_one_window_when_another_window_clicks_with_it_as_one_mouse_does()
    {
        var one = new ControlledPage("1");
        var two = new ControlledPage("2", one);
        await one.Mouse.DownAsync(MouseButton.Left);
        await two.Mouse.ClickAsync(5, 5, MouseButton.Right);
        one.Events.Clear();
        await one.Mouse.MoveAsync(6, 6);
        Subset.AssertMatches(one.Events[0], """{"type":"mouseMoved","button":"none","buttons":1}""");
        await two.Mouse.ClickAsync(5, 5);
        one.Events.Clear();
        await one.Mouse.MoveAsync(7, 7);
        Subset.AssertMatches(one.Events[0], """{"type":"mouseMoved","button":"none","buttons":0}""");
    }

    [Fact]
    public async Task Sends_a_first_press_for_a_key_whose_only_holder_closed_or_whose_press_was_rejected_and_a_repeat_for_one_another_window_still_holds()
    {
        var one = new ControlledPage("1");
        var closing = new ControlledPage("2", one);
        var rejecting = Closing("3", one);
        await one.Keyboard.DownAsync("z");
        await closing.Keyboard.DownAsync("z");
        await closing.Keyboard.DownAsync("x");
        closing.Page.Emit(PageEvent.Close);
        await ControlledPage.Closed(rejecting.Keyboard.DownAsync("z"));
        await ControlledPage.Closed(rejecting.Keyboard.DownAsync("y"));
        one.Events.Clear();
        foreach (var key in new[] { "x", "y", "z" })
        {
            await one.Keyboard.DownAsync(key);
        }

        Subset.AssertMatches(
            one.EventArray,
            """[{"key":"x","autoRepeat":false},{"key":"y","autoRepeat":false},{"key":"z","autoRepeat":true}]"""
        );
    }

    [Fact]
    public async Task Forgets_a_held_key_that_a_native_press_released_sending_nothing()
    {
        var target = new InputRecorder();
        var keyboard = new E2E.Electron.Cdp.Keyboard(target, new HeldInput());
        await keyboard.DownAsync("a");
        keyboard.Forget("a");
        Assert.Single(target.Events);
        await keyboard.DownAsync("a");
        Subset.AssertMatches(target.Events[1], """{"type":"keyDown","key":"a","autoRepeat":false}""");
    }

    [Fact]
    public async Task Names_a_gesture_own_button_on_its_window_moves_while_the_test_holds_another()
    {
        var page = new ControlledPage("1");
        await page.Mouse.DownAsync(MouseButton.Right);
        await page.Mouse.DownAsync(MouseButton.Left, 1, local: true);
        await page.Mouse.MoveAsync(5, 5);
        Subset.AssertMatches(page.Events[^1], """{"type":"mouseMoved","button":"left","buttons":3}""");
    }
}
