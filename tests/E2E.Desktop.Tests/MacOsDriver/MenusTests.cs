// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Desktop.MacOs;

namespace E2E.Desktop.Tests.MacOsDriver;

/// <summary>Ported from the <c>tests</c> module of <c>crates/e2e-desktop-napi/src/actions/menus.rs</c>.</summary>
public sealed class MenusTests
{
    private const long NoCommand = 8;

    private static bool Listed(string? character, long modifiers, char key, long wanted) =>
        Menus.Matches(character, modifiers, new Rune(key), wanted);

    [Fact]
    public void Matches_a_shortcut_by_its_character_without_case_and_its_exact_modifiers()
    {
        Assert.True(Listed("B", 0, 'b', 0));
        Assert.True(Listed("T", Input.MenuShift, 't', Input.MenuShift));
        Assert.True(Listed("W", Input.MenuOption, 'w', Input.MenuOption));
        Assert.False(Listed("W", Input.MenuOption, 'w', 0));
        Assert.False(Listed("W", 0, 'w', Input.MenuOption));
        Assert.False(Listed("S", Input.MenuShift | Input.MenuOption, 's', Input.MenuShift));
    }

    [Fact]
    public void Ignores_an_item_with_no_shortcut_or_one_without_command()
    {
        Assert.False(Listed(null, 0, 'b', 0));
        Assert.False(Listed("", 0, 'b', 0));
        Assert.False(Listed("B", NoCommand, 'b', 0));
        Assert.False(Listed("AB", 0, 'a', 0));
    }
}
