// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Cdp;
using E2E.Electron.Tests.Support;

namespace E2E.Electron.Tests.Input;

/// <summary>Ported from <c>describe('the held input of the launch')</c> in upstream's <c>packages/electron/tests/unit/input.test.ts</c>.</summary>
public sealed class TheHeldInputOfTheLaunchTests
{
    /// <summary>
    /// Partial: upstream's keyboard and mouse have a <c>HeldInput</c> parameter that TypeScript's <c>@ts-expect-error</c> shows to be
    /// required, and a call without it fails on first use. C# refuses a missing constructor argument at compile time, so the test checks
    /// what is left: a <c>null</c> one fails on first use instead of holding input for the window alone.
    /// </summary>
    [Fact]
    public async Task Partial_Has_no_default_a_keyboard_or_mouse_built_without_it_fails_on_first_use_instead_of_holding_input_for_its_own_window()
    {
        var target = new InputRecorder();
        var keyboard = new E2E.Electron.Cdp.Keyboard(target, null!);
        await Assert.ThrowsAsync<NullReferenceException>(() => keyboard.DownAsync("Shift"));
        var withHeld = new E2E.Electron.Cdp.Keyboard(target, new HeldInput());
        var mouse = new Mouse(target, withHeld, null!);
        await Assert.ThrowsAsync<NullReferenceException>(() => mouse.DownAsync());
    }
}
