// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.RegularExpressions;
using ElectronTestbed.E2ETests.Fixtures;

#pragma warning disable CS0618 // The window members stay on the deprecated alias only (tester-army/e2e#2830).

namespace ElectronTestbed.E2ETests.Menu;

/// <summary>Upstream's <c>describe('context.menu')</c> of <c>apps/electron-testbed/tests/menu.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ElectronMenuTests : TestbedTest
{
    /// <summary>The main process's menu counts.</summary>
    private async Task<int> MenuCountsAsync()
    {
        var state = await ElectronContext.EvaluateAsync("() => ({ menuCounts: globalThis.testbedState.menuCounts })");
        return ((JsonElement)state!).GetProperty("menuCounts").GetInt32();
    }

    /// <summary>The item a path of labels names in a menu bar, or null.</summary>
    private static ElectronMenuItem? ItemAt(IReadOnlyList<ElectronMenuItem> items, params string[] path)
    {
        IReadOnlyList<ElectronMenuItem>? level = items;
        ElectronMenuItem? found = null;
        foreach (var label in path)
        {
            found = level?.FirstOrDefault(item => item.Label == label);
            level = found?.Submenu;
        }

        return found;
    }

    [FactSkipOffMacOS]
    public async Task Reads_the_menu_bar_with_each_items_state_and_accelerator()
    {
        await App.OpenAsync();
        var items = await ElectronContext.Menu.ItemsAsync();
        foreach (var label in new[] { "Edit", "Testbed", "Window" })
        {
            Assert.Contains(items, item => item.Label == label);
        }

        var count = ItemAt(items, "Testbed", "Count");
        Assert.NotNull(count);
        Assert.Equal("Count", count!.Label);
        Assert.True(count.Enabled);
        Assert.False(count.Checked);
        Assert.Equal("Shift+Meta+K", count.Shortcut);
        Assert.Null(count.Submenu);
        Assert.False(ItemAt(items, "Testbed", "Unavailable")!.Enabled);
        Assert.Equal("Alt+Meta+K", ItemAt(items, "Testbed", "Advanced", "Count Twice")!.Shortcut);
        Assert.Equal("Meta+A", ItemAt(items, "Edit", "Select All")!.Shortcut);
        // A native press refuses Meta+Q, so Quit lists no shortcut.
        var quit = items[0].Submenu?.FirstOrDefault(item => item.Label.StartsWith("Quit", StringComparison.Ordinal));
        Assert.NotNull(quit);
        Assert.Null(quit!.Shortcut);
        // A separator and a hidden item are no items.
        Assert.Equal(
            ["Count", "Open Settings…", "Unavailable", "Remember Me", "Advanced"],
            ItemAt(items, "Testbed")!.Submenu!.Select(item => item.Label)
        );
    }

    [FactSkipOffMacOS]
    public async Task Clicks_an_item_by_its_path_a_string_or_a_RegExp_per_level_with_the_window_hidden()
    {
        await App.OpenAsync();
        await ElectronContext.Menu.ClickAsync(["Testbed", "Count"]);
        await ElectronContext.Menu.ClickAsync([
            new Regex("^Test"),
            "Advanced",
            new Regex("twice", RegexOptions.IgnoreCase),
        ]);
        Assert.Equal(3, await MenuCountsAsync());
        await ElectronContext.Menu.ClickAsync(["Testbed", "Remember Me"]);
        // Electron updates the mark a moment after the click.
        await Expect
            .Poll(async () => ItemAt(await ElectronContext.Menu.ItemsAsync(), "Testbed", "Remember Me")?.Checked)
            .ToBeAsync(true);
        var opened = await Electron.WaitForWindowAsync(() =>
            ElectronContext.Menu.ClickAsync(["Testbed", new Regex("^Open Settings")])
        );
        Assert.Equal("Settings", await opened.TitleAsync());
    }

    [FactSkipOffMacOS]
    public async Task Refuses_an_item_that_is_missing_disabled_opens_a_submenu_or_is_not_named_one_way()
    {
        await App.OpenAsync();
        var disabled = await RefusedAsync(() =>
            ElectronContext.Menu.ClickAsync(["Testbed", "Unavailable"], TimeSpan.FromMilliseconds(500))
        );
        Assert.Equal("ACTION_FAILED", disabled.Code);
        Assert.Contains("is disabled", disabled.Message, StringComparison.Ordinal);
        var missing = await RefusedAsync(() =>
            ElectronContext.Menu.ClickAsync(["Testbed", "Nowhere"], TimeSpan.FromMilliseconds(500))
        );
        Assert.Equal("ACTION_FAILED", missing.Code);
        Assert.Contains("has no item", missing.Message, StringComparison.Ordinal);
        var hidden = await RefusedAsync(() =>
            ElectronContext.Menu.ClickAsync(["Testbed", "Hidden"], TimeSpan.FromMilliseconds(500))
        );
        Assert.Equal("ACTION_FAILED", hidden.Code);
        Assert.Contains("has no item", hidden.Message, StringComparison.Ordinal);
        var submenu = await RefusedAsync(() =>
            ElectronContext.Menu.ClickAsync(["Testbed", "Advanced"], TimeSpan.FromMilliseconds(500))
        );
        Assert.Equal("ACTION_FAILED", submenu.Code);
        Assert.Contains("opens a submenu", submenu.Message, StringComparison.Ordinal);
        var ambiguous = await RefusedAsync(() =>
            ElectronContext.Menu.ClickAsync(["Testbed", new Regex("Count|Settings")])
        );
        Assert.Equal("INVALID_ARGUMENT", ambiguous.Code);
        Assert.Contains("matches 2 items", ambiguous.Message, StringComparison.Ordinal);
        Assert.Equal("INVALID_ARGUMENT", (await RefusedAsync(() => ElectronContext.Menu.ClickAsync([]))).Code);
        var holed = new TextMatch[] { "Testbed", null! };
        Assert.Equal("INVALID_ARGUMENT", (await RefusedAsync(() => ElectronContext.Menu.ClickAsync(holed))).Code);
        Assert.Equal(0, await MenuCountsAsync());
    }
}

#pragma warning restore CS0618
