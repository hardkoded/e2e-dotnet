// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Cdp;
using E2E.Electron.Tests.Support;

namespace E2E.Electron.Tests.Input;

/// <summary>Ported from <c>describe('Keyboard')</c> in upstream's <c>packages/electron/tests/unit/input.test.ts</c>.</summary>
public sealed class KeyboardTests
{
    private static readonly bool s_isMac = OperatingSystem.IsMacOS();

    [Fact]
    public async Task Presses_a_character_as_a_key_down_that_types_it_and_a_key_up()
    {
        var target = new InputRecorder();
        await new E2E.Electron.Cdp.Keyboard(target, new HeldInput()).PressAsync("a");
        var events = target.Events;
        Assert.Equal(2, events.Count);
        Subset.AssertMatches(
            events[0],
            """{"method":"Input.dispatchKeyEvent","type":"keyDown","key":"a","code":"KeyA","text":"a","windowsVirtualKeyCode":65,"modifiers":0}"""
        );
        Subset.AssertMatches(
            events[1],
            """{"method":"Input.dispatchKeyEvent","type":"keyUp","key":"a","code":"KeyA","modifiers":0}"""
        );
    }

    [Fact]
    public async Task Holds_the_modifiers_around_the_key_and_types_nothing_with_Control_held()
    {
        var target = new InputRecorder();
        var keyboard = new E2E.Electron.Cdp.Keyboard(target, new HeldInput());
        await keyboard.DownAsync("Shift");
        await keyboard.PressAsync("Tab");
        await keyboard.UpAsync("Shift");
        await keyboard.DownAsync("Control");
        await keyboard.PressAsync("A");
        await keyboard.UpAsync("Control");
        var downs = target.Events.Where(e => e["type"]!.GetValue<string>() != "keyUp").ToList();
        Assert.Equal(4, downs.Count);
        Subset.AssertMatches(downs[0], """{"key":"Shift","code":"ShiftLeft","modifiers":8,"type":"rawKeyDown"}""");
        Subset.AssertMatches(downs[1], """{"key":"Tab","code":"Tab","modifiers":8,"type":"rawKeyDown"}""");
        Subset.AssertMatches(downs[2], """{"key":"Control","code":"ControlLeft","modifiers":2}""");
        Subset.AssertMatches(downs[3], """{"key":"A","code":"KeyA","text":"","modifiers":2,"type":"rawKeyDown"}""");
        Assert.Empty(keyboard.Modifiers());
    }

    [Fact]
    public async Task Presses_ControlOrMeta_as_the_platforms_own_modifier_with_the_editing_command_macOS_needs_named()
    {
        var target = new InputRecorder();
        var keyboard = new E2E.Electron.Cdp.Keyboard(target, new HeldInput());
        await keyboard.DownAsync("ControlOrMeta");
        await keyboard.PressAsync("A");
        var events = target.Events;
        Subset.AssertMatches(events[0], $"{{\"key\":\"{(s_isMac ? "Meta" : "Control")}\"}}");
        Subset.AssertMatches(
            events[1],
            $"{{\"code\":\"KeyA\",\"modifiers\":{(s_isMac ? 4 : 2)},\"commands\":{(s_isMac ? "[\"selectAll\"]" : "[]")}}}"
        );
    }

    [Fact]
    public async Task Refuses_a_key_the_layout_does_not_have()
    {
        var target = new InputRecorder();
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new E2E.Electron.Cdp.Keyboard(target, new HeldInput()).PressAsync("é")
        );
        Assert.Contains("no key \"é\"", error.Message);
        Assert.Empty(target.Events);
    }

    [Fact]
    public async Task Types_a_character_the_layout_has_no_key_for_as_inserted_text()
    {
        var target = new InputRecorder();
        var keyboard = new E2E.Electron.Cdp.Keyboard(target, new HeldInput());
        await keyboard.TypeAsync("é");
        await keyboard.TypeAsync("x");
        var events = target.Events;
        Assert.Equal(
            ["Input.insertText", "Input.dispatchKeyEvent", "Input.dispatchKeyEvent"],
            events.Select(e => e["method"]!.GetValue<string>())
        );
        Subset.AssertMatches(events[0], """{"text":"é"}""");
    }
}
