// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Desktop;

namespace E2E.Electron.Tests.Menu;

/// <summary>Ported from <c>describe('menuItems')</c> in upstream's <c>packages/electron/tests/unit/menu.test.ts</c>.</summary>
public sealed class MenuItemsTests
{
    internal static readonly RawMenuItem[] Bar =
    [
        new("Electron", true, false, Submenu: [new RawMenuItem("Quit Electron", true, false, "Meta+Q")]),
        new(
            "File",
            true,
            false,
            Submenu:
            [
                new RawMenuItem("Open…", true, false, "Meta+O"),
                new RawMenuItem("Open Recent", true, false, Submenu: [new RawMenuItem("notes.txt", true, false)]),
                new RawMenuItem("Save", false, false, "Meta+S"),
                new RawMenuItem("Autosave", true, true),
            ]
        ),
    ];

    private static void AssertItem(
        ElectronMenuItem item,
        string label,
        bool enabled,
        bool checked_ = false,
        string? shortcut = null,
        bool hasSubmenu = false
    )
    {
        Assert.Equal(label, item.Label);
        Assert.Equal(enabled, item.Enabled);
        Assert.Equal(checked_, item.Checked);
        Assert.Equal(shortcut, item.Shortcut);
        Assert.Equal(hasSubmenu, item.Submenu is not null);
    }

    [Fact]
    public void Names_each_item_as_Electron_does_and_leaves_out_what_an_item_does_not_have()
    {
        var items = global::E2E.Electron.Menu.MenuItems(Bar);
        var file = items[1].Submenu!;
        AssertItem(file[0], "Open…", true, shortcut: "Meta+O");
        AssertItem(file[1], "Open Recent", true, hasSubmenu: true);
        AssertItem(file[1].Submenu![0], "notes.txt", true);
        // A native press refuses Meta+Q, so Quit lists none.
        AssertItem(items[0].Submenu![0], "Quit Electron", true);
    }
}
