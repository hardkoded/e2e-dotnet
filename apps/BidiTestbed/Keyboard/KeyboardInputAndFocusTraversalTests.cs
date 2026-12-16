// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using BidiTestbed.E2ETests.Fixtures;

namespace BidiTestbed.E2ETests.Keyboard;

/// <summary>Upstream's <c>describe('keyboard input and focus traversal')</c> of <c>apps/bidi-testbed/tests/keyboard.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Bidi")]
public sealed class KeyboardInputAndFocusTraversalTests : TestbedTest
{
    // The test.beforeEach of the describe.
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await Screen.NavigateAsync("/keyboard");
    }

    [Fact]
    public async Task Dispatches_locator_press_chords_and_context_keyboard_press_down_up_type()
    {
        var keyInput = Screen.GetByLabel("Key target");
        var lastKey = Screen.GetByRole("status", "Last key");

        await keyInput.PressAsync("Shift+ArrowLeft");
        await Expect.That(lastKey).ToHaveTextAsync("Shift+ArrowLeft");

        await keyInput.PressAsync("Control+a");
        await Expect.That(lastKey).ToHaveTextAsync("Control+a");

        await keyInput.PressAsync("Escape");
        await Expect.That(lastKey).ToHaveTextAsync("Escape");

        await keyInput.FocusAsync();
        await BidiContext.Keyboard.DownAsync("Shift");
        await BidiContext.Keyboard.PressAsync("ArrowRight");
        await BidiContext.Keyboard.UpAsync("Shift");
        await Expect.That(lastKey).ToHaveTextAsync("Shift+ArrowRight");

        await keyInput.ClearAsync();
        await keyInput.FocusAsync();
        await BidiContext.Keyboard.TypeAsync("BiDi keys");
        await Expect.That(keyInput).ToHaveValueAsync("BiDi keys");
    }

    [Fact]
    public async Task Moves_focus_with_Tab_Shift_Tab_and_types_into_contenteditable_via_screen_keyboard()
    {
        var first = Screen.GetByLabel("First field");
        var second = Screen.GetByLabel("Second field");

        await first.FocusAsync();
        await Expect.That(first).ToBeFocusedAsync();
        await Screen.Keyboard.PressAsync("Tab");
        await Expect.That(second).ToBeFocusedAsync();
        await Screen.Keyboard.TypeAsync("typed via screen");
        await Expect.That(second).ToHaveValueAsync("typed via screen");

        await Screen.Keyboard.PressAsync("Shift+Tab");
        await Expect.That(first).ToBeFocusedAsync();

        var editor = Screen.GetByRole("textbox", "Rich editor");
        await editor.FillAsync("Updated rich text");
        await Expect.That(editor).ToHaveTextAsync("Updated rich text");
    }
}
