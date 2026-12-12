// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Bidi.Tests.Keys;

/// <summary>Ported from <c>describe('parseChord')</c> in upstream's <c>packages/bidi/tests/unit/keys.test.ts</c>.</summary>
public sealed class ParseChordTests
{
    private static void Chord(string chord, string key, params string[] modifiers)
    {
        var parsed = Input.ParseChord(chord);
        Assert.NotNull(parsed);
        Assert.Equal(key, parsed.Key);
        Assert.Equal(modifiers, parsed.Modifiers);
    }

    [Fact]
    public void Reads_a_key_alone_and_after_modifiers()
    {
        Chord("Enter", "Enter");
        Chord("Control+Shift+ArrowLeft", "ArrowLeft", "Control", "Shift");
    }

    [Fact]
    public void Reads_the_plus_key_alone_and_after_a_modifier()
    {
        Chord("+", "+");
        Chord("Shift++", "+", "Shift");
    }

    [Fact]
    public void Turns_a_code_key_into_the_character_it_types_shifted_when_Shift_is_held()
    {
        Chord("KeyA", "a");
        Chord("Shift+KeyA", "A", "Shift");
        Chord("Shift+Digit1", "!", "Shift");
    }

    [Fact]
    public void Refuses_an_empty_chord_a_trailing_plus_an_unknown_key_and_a_repeated_modifier()
    {
        Assert.Null(Input.ParseChord(""));
        Assert.Null(Input.ParseChord("Shift+"));
        Assert.Null(Input.ParseChord("a+"));
        Assert.Null(Input.ParseChord("NoSuchKey"));
        Assert.Null(Input.ParseChord("Shift+Shift+a"));
        Assert.Null(Input.ParseChord("a+b"));
    }

    [Fact]
    public void Refuses_a_name_every_object_inherits_which_is_no_key()
    {
        foreach (var key in new[] { "constructor", "toString", "__proto__", "hasOwnProperty" })
        {
            Assert.False(Input.HasKey(key));
            Assert.Null(Input.ParseChord(key));
            Assert.Null(Input.ParseChord($"Shift+{key}"));
        }
    }

    [Fact]
    public void Knows_the_numpad_and_the_sided_modifiers()
    {
        foreach (var key in new[] { "NumpadEnter", "NumpadDecimal", "Numpad0", "ShiftLeft", "ControlRight", "Meta" })
        {
            Assert.True(Input.HasKey(key));
        }
    }

    [Fact]
    public void Refuses_a_control_or_private_use_character_which_the_protocol_would_read_as_a_raw_key_code()
    {
        foreach (var key in new[] { "", "", "\u0007", "​" })
        {
            Assert.False(Input.HasKey(key));
        }

        foreach (var key in new[] { "a", "é", "+", "\n", "\r" })
        {
            Assert.True(Input.HasKey(key));
        }

        Assert.Null(Input.ParseChord("Shift+"));
    }
}
