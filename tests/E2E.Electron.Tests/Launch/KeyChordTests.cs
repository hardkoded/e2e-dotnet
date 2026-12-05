// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests.Launch;

/// <summary>Ported from <c>describe('keyChord')</c> in upstream's <c>packages/electron/tests/unit/launch.test.ts</c>.</summary>
public sealed class KeyChordTests
{
    [Fact]
    public void Splits_a_key_of_the_contract_grammar_into_the_key_and_the_modifiers_held_with_it()
    {
        AssertChord("Enter", "Enter", []);
        AssertChord("Space", "Space", []);
        AssertChord("Shift+Space", "Space", ["Shift"]);
        AssertChord("ControlOrMeta+A", "A", ["ControlOrMeta"]);
        AssertChord("Shift++", "+", ["Shift"]);
    }

    [Fact]
    public void Refuses_a_key_the_keyboard_has_none_for()
    {
        Assert.Contains(
            "cannot press",
            Assert.Throws<EngineException>(() => E2E.Electron.Actions.KeyChordOf("é")).Message
        );
        Assert.Contains(
            "not a key of the contract grammar",
            Assert.Throws<EngineException>(() => E2E.Electron.Actions.KeyChordOf("Not+A+Key+At+All")).Message
        );
    }

    private static void AssertChord(string input, string key, string[] modifiers)
    {
        var chord = E2E.Electron.Actions.KeyChordOf(input);
        Assert.Equal(key, chord.Key);
        Assert.Equal(modifiers, chord.Modifiers.Select(modifier => modifier.ToString()));
    }
}
