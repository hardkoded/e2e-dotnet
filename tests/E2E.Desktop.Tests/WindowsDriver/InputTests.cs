// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;
using System.Text;
using E2E.Desktop.Win;

namespace E2E.Desktop.Tests.WindowsDriver;

/// <summary>Ported from the <c>tests</c> module of <c>crates/e2e-desktop-napi/src/win/input.rs</c>.</summary>
[SupportedOSPlatform("windows")]
public sealed class InputTests
{
    private const ushort VkReturn = 0x0D;
    private const ushort VkDelete = 0x2E;
    private const ushort VkF1 = 0x70;

    [WindowsOnlyFact]
    public void Reads_modifiers_and_a_key()
    {
        var combo = Win.Input.ParseCombo("ctrl+shift+a");
        Assert.Equal([Modifier.Control, Modifier.Shift], combo.Modifiers);
        Assert.Equal((ushort)'A', combo.Key);
        Assert.Null(combo.Character);
        Assert.Equal(VkDelete, Win.Input.ParseCombo("forwarddelete").Key);
        Assert.Equal(VkReturn, Win.Input.ParseCombo("return").Key);
        Assert.Equal(VkF1 + 11, Win.Input.ParseCombo("f12").Key);
        Assert.Throws<Failure>(() => Win.Input.ParseCombo("f13"));
        Assert.Throws<Failure>(() => Win.Input.ParseCombo("hyper+a"));
    }

    [WindowsOnlyFact]
    public void Adds_shift_to_a_lone_capital_only()
    {
        var capital = Win.Input.ParseCombo("A");
        Assert.Equal([Modifier.Shift], capital.Modifiers);
        Assert.Equal(new Rune('A'), capital.Character);
        Assert.False(capital.Held(), "a capital goes as the character");
        Assert.True(Win.Input.ParseCombo("shift+tab").Held());
        // Under Control a capital is its key alone, as on the web.
        Assert.Equal([Modifier.Control], Win.Input.ParseCombo("ctrl+A").Modifiers);
        Assert.Equal(new Rune('a'), Win.Input.ParseCombo("a").Character);
    }

    [WindowsOnlyFact]
    public void Refuses_the_shortcuts_that_close_or_lock_the_session()
    {
        static string Refused(string combo) => Assert.Throws<Failure>(() => Win.Input.ParseCombo(combo)).Code;
        Assert.Equal(Codes.PolicyDenied, Refused("alt+f4"));
        Assert.Equal(Codes.PolicyDenied, Refused("win+l"));
        Assert.Equal(Codes.PolicyDenied, Refused("ctrl+alt+forwarddelete"));
        foreach (
            var combo in new[]
            {
                "win+d",
                "win+r",
                "win+m",
                "win+shift+s",
                "alt+tab",
                "alt+shift+tab",
                "alt+escape",
                "ctrl+shift+escape",
            }
        )
        {
            Assert.Equal(Codes.PolicyDenied, Refused(combo));
        }

        _ = Win.Input.ParseCombo("alt+f");
        _ = Win.Input.ParseCombo("ctrl+tab");
        _ = Win.Input.ParseCombo("ctrl+escape");
    }

    [WindowsOnlyFact]
    public void Types_a_windows_line_break_as_one_return()
    {
        static Piece Char(string text) => new Piece.Char(Rune.GetRuneAt(text, 0));
        Assert.Equal(
            [Char("a"), new Piece.Return(), Char("b"), new Piece.Tab(), Char("c")],
            Win.Input.Pieces("a\r\nb\tc")
        );
        // A character outside the basic plane is one piece, though it goes as two UTF-16 units.
        Assert.Equal([Char("x"), Char("\U0001F600")], Win.Input.Pieces("x\U0001F600"));
    }
}
