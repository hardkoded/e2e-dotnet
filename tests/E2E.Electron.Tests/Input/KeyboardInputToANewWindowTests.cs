// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.Support;

namespace E2E.Electron.Tests.Input;

/// <summary>Upstream's <c>describe('keyboard input to a new window')</c> of <c>integration/input.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class KeyboardInputToANewWindowTests
{
    [Fact]
    public async Task Types_into_the_autofocused_field_right_after_open()
    {
        await using var app = await PublicApp.OneWindowAsync(
            "<title>Login</title><input autofocus aria-label=\"Login\">"
        );

        await app.Screen.Keyboard.TypeAsync("abc");

        await Expect.That(app.Screen.GetByRole("textbox")).ToHaveValueAsync("abc");
    }
}
