// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Desktop.MacOs;

namespace E2E.Desktop.Tests.MacOsDriver;

/// <summary>Ported from the <c>tests</c> module of <c>crates/e2e-desktop-napi/src/menu.rs</c>.</summary>
public sealed class MenuTests
{
    /// <summary>A layout with a key for every character.</summary>
    private static bool AnyKey(Rune character, bool command) => true;

    [Fact]
    public void Names_a_key_equivalent_in_the_press_grammar()
    {
        Assert.Equal("Meta+K", Menu.Shortcut("K", null, 0, AnyKey));
        Assert.Equal("Shift+Meta+D", Menu.Shortcut("D", null, 1, AnyKey));
        Assert.Equal("Control+Alt+Meta+F", Menu.Shortcut("F", null, 4 | 2, AnyKey));
        Assert.Equal("x", Menu.Shortcut("x", null, 8, AnyKey));
        Assert.Equal("x", Menu.Shortcut("X", null, 8, AnyKey));
        Assert.Equal("Shift+x", Menu.Shortcut("X", null, 8 | 1, AnyKey));
        Assert.Equal("Meta+/", Menu.Shortcut("/", null, 0, AnyKey));
        Assert.Equal("Alt+Meta+ArrowUp", Menu.Shortcut("\uf700", null, 2, AnyKey));
        Assert.Equal("Meta+F5", Menu.Shortcut(null, 0x6F + 4, 0, AnyKey));
        Assert.Equal("Escape", Menu.Shortcut(null, 0x1B, 8, AnyKey));
        // `+` is the grammar's separator, and a key this reader cannot name is left out rather than guessed.
        Assert.Null(Menu.Shortcut("+", null, 0, AnyKey));
        // Shifted punctuation has no key of its own in a native press, and Fn (0x10, Toggle Full Screen's) has no name.
        Assert.Null(Menu.Shortcut("?", null, 0, AnyKey));
        Assert.Null(Menu.Shortcut("F", null, 0x10 | 8, AnyKey));
        Assert.Null(Menu.Shortcut(null, 0x14, 0, AnyKey));
        Assert.Null(Menu.Shortcut(null, null, 0, AnyKey));
        // A layout with no unshifted key for the character (AZERTY's `2`) has no shortcut a native press can press; a
        // key equivalent without Command, Control, or Alt is typed, not looked up.
        static bool Azerty(Rune character, bool command) => character.Value != '2';
        Assert.Null(Menu.Shortcut("2", null, 4 | 8, Azerty));
        Assert.Null(Menu.Shortcut("2", null, 0, Azerty));
        Assert.Equal("Meta+K", Menu.Shortcut("K", null, 0, Azerty));
        Assert.Equal("2", Menu.Shortcut("2", null, 8, Azerty));
        Assert.Equal("Meta+Escape", Menu.Shortcut(null, 0x1B, 0, static (_, _) => false));
    }
}
