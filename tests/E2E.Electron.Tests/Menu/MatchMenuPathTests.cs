// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Desktop;

namespace E2E.Electron.Tests.Menu;

/// <summary>Ported from <c>describe('matchMenuPath')</c> in upstream's <c>packages/electron/tests/unit/menu.test.ts</c>.</summary>
public sealed class MatchMenuPathTests
{
    /// <summary>The items of the menu <paramref name="labels"/> open in <paramref name="bar"/>, as the driver reads one level, or null when no such menu.</summary>
    internal static IReadOnlyList<RawMenuLevelItem>? LevelOf(
        IReadOnlyList<RawMenuItem> bar,
        IReadOnlyList<string> labels
    )
    {
        IReadOnlyList<RawMenuItem>? level = bar;
        foreach (var label in labels)
        {
            level = level?.FirstOrDefault(item => item.Title == label)?.Submenu;
        }

        return level?.Select(item => new RawMenuLevelItem(item.Title, item.Enabled, item.Submenu is not null)).ToList();
    }

    /// <summary>A reader of <paramref name="bar"/>'s levels for <see cref="global::E2E.Electron.Menu.MatchMenuPathAsync"/>.</summary>
    private static Func<IReadOnlyList<string>, Task<IReadOnlyList<RawMenuLevelItem>>> Levels(
        IReadOnlyList<RawMenuItem> bar
    ) => labels => Task.FromResult(LevelOf(bar, labels) ?? []);

    private static async Task<global::E2E.Electron.MenuMatch> Match(
        IReadOnlyList<RawMenuItem> bar,
        params TextMatch[] path
    ) => await global::E2E.Electron.Menu.MatchMenuPathAsync(Levels(bar), path);

    [Fact]
    public async Task Matches_a_string_exactly_and_a_regular_expression_anywhere_level_by_level()
    {
        // With the labels of each level as read, which the driver checks before it presses.
        var exact = await Match(MenuItemsTests.Bar, "File", "Open…");
        var item = Assert.IsType<global::E2E.Electron.MenuMatch.Item>(exact);
        Assert.Equal(["File", "Open…"], item.Labels);
        Assert.Equal(["Electron", "File"], item.Titles[0]);
        Assert.Equal(["Open…", "Open Recent", "Save", "Autosave"], item.Titles[1]);
        var patterned = Assert.IsType<global::E2E.Electron.MenuMatch.Item>(
            await Match(MenuItemsTests.Bar, new Regex("^Fi"), "Open Recent", new Regex(@"\.txt\z"))
        );
        Assert.Equal(["File", "Open Recent", "notes.txt"], patterned.Labels);
        // Upstream's global RegExp keeps no `lastIndex` between matches. .NET regular expressions carry no
        // match state at all, so the same pattern matches the same every time, as the copy upstream makes does.
        var global = new Regex("File");
        var onlyFile = MenuItemsTests.Bar.Where(item => item.Title == "File").ToList();
        Assert.IsType<global::E2E.Electron.MenuMatch.Item>(await Match(onlyFile, global, "Autosave"));
        Assert.IsType<global::E2E.Electron.MenuMatch.Item>(await Match(onlyFile, global, "Autosave"));
        // Upstream's sticky RegExp matches only at the start of the label: `/ave/y` finds nothing in "Save"
        // and `/Auto/y` finds "Autosave". .NET has no sticky flag; `\A` is its anchored form, used here.
        var stickyMiss = await Match(MenuItemsTests.Bar, "File", new Regex(@"\Aave"));
        Assert.IsType<global::E2E.Electron.MenuMatch.None>(stickyMiss);
        var stickyHit = Assert.IsType<global::E2E.Electron.MenuMatch.Item>(
            await Match(MenuItemsTests.Bar, "File", new Regex(@"\AAuto"))
        );
        Assert.Equal(["File", "Autosave"], stickyHit.Labels);
    }

    [Fact]
    public async Task Says_why_nothing_can_be_pressed_yet_a_missing_disabled_or_submenu_item()
    {
        Assert.Equal(
            new global::E2E.Electron.MenuMatch.None("the menu has no item \"File\" > \"Open\""),
            await Match(MenuItemsTests.Bar, "File", "Open")
        );
        Assert.Equal(
            new global::E2E.Electron.MenuMatch.None("\"File\" > \"Save\" is disabled"),
            await Match(MenuItemsTests.Bar, "File", "Save")
        );
        Assert.Equal(
            new global::E2E.Electron.MenuMatch.None("\"File\" > \"Open Recent\" opens a submenu: name an item in it"),
            await Match(MenuItemsTests.Bar, "File", "Open Recent")
        );
        Assert.Equal(
            new global::E2E.Electron.MenuMatch.None("\"File\" > \"Autosave\" opens no submenu"),
            await Match(MenuItemsTests.Bar, "File", "Autosave", "More")
        );
    }

    [Fact]
    public async Task Refuses_a_level_that_matches_more_than_one_item()
    {
        Assert.Equal(
            new global::E2E.Electron.MenuMatch.Ambiguous(
                "\"File\" > \"/^Open/\" matches 2 items (\"Open…\", \"Open Recent\"): name one exactly"
            ),
            await Match(MenuItemsTests.Bar, "File", new Regex("^Open"))
        );
    }
}
