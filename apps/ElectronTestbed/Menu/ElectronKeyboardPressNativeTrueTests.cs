// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using ElectronTestbed.E2ETests.Fixtures;

namespace ElectronTestbed.E2ETests.Menu;

/// <summary>Upstream's <c>describe('context.keyboard.press({ native: true })')</c> of <c>apps/electron-testbed/tests/menu.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ElectronKeyboardPressNativeTrueTests : TestbedTest
{
    /// <summary>The main process's menu counts.</summary>
    private async Task<int> MenuCountsAsync()
    {
        var state = await ElectronApp.EvaluateAsync("() => ({ menuCounts: globalThis.testbedState.menuCounts })");
        return ((JsonElement)state!).GetProperty("menuCounts").GetInt32();
    }

    /// <summary>Launches the app with its windows shown or hidden, as upstream's <c>app.open({ env })</c> does.</summary>
    private Task LaunchAsync(string hidden) =>
        App.OpenAsync(
            new ElectronAppOpenOptions { Env = new Dictionary<string, string> { ["E2E_ELECTRON_HIDDEN"] = hidden } }
        );

    [FactSkipOffMacOS]
    public async Task Reaches_the_menus_accelerator_which_a_key_sent_to_the_page_does_not()
    {
        // A native key goes to an OS window, so the window must be on screen.
        await LaunchAsync("0");
        await KeyboardOf(Screen).PressAsync("ControlOrMeta+Shift+K");
        Assert.Equal(0, await MenuCountsAsync());
        await KeyboardOf(Screen).PressAsync("ControlOrMeta+Shift+K", new ElectronPressOptions { Native = true });
        await KeyboardOf(Screen).PressAsync("Alt+Meta+K", new ElectronPressOptions { Native = true });
        await Expect.Poll(MenuCountsAsync).ToBeAsync(3);
        // A modifier held with keyboard.down goes with the native key, as it goes with a key sent to the page.
        await KeyboardOf(Screen).DownAsync("Meta");
        await KeyboardOf(Screen).PressAsync("Shift+K", new ElectronPressOptions { Native = true });
        await KeyboardOf(Screen).UpAsync("Meta");
        await Expect.Poll(MenuCountsAsync).ToBeAsync(4);
        // Also when the press is called before the hold has gone through: it takes its turn after it.
        await Task.WhenAll(
            KeyboardOf(Screen).DownAsync("Meta"),
            KeyboardOf(Screen).PressAsync("Shift+K", new ElectronPressOptions { Native = true })
        );
        await KeyboardOf(Screen).UpAsync("Meta");
        await Expect.Poll(MenuCountsAsync).ToBeAsync(5);
    }

    [FactSkipOffMacOS]
    public async Task Partial_Refuses_a_hidden_window_and_a_shortcut_that_would_quit()
    {
        // Hidden even in a headed run (E2E_ELECTRON_HEADED=1), which shows the windows.
        await LaunchAsync("1");
        var hidden = await RefusedAsync(() =>
            KeyboardOf(Screen).PressAsync("Meta+Shift+K", new ElectronPressOptions { Native = true })
        );
        Assert.Equal("ACTION_FAILED", hidden.Code);
        Assert.Contains("not on screen", hidden.Message, StringComparison.Ordinal);
        Assert.Equal(
            "UNSUPPORTED_CAPABILITY",
            (
                await RefusedAsync(() =>
                    KeyboardOf(Screen).PressAsync("Meta+Q", new ElectronPressOptions { Native = true })
                )
            ).Code
        );
        // Upstream also refuses a non-boolean `native` here; a `bool` parameter cannot be passed one.
        Assert.Equal(0, await MenuCountsAsync());
    }

    [FactSkipOnMacOS]
    public async Task Is_refused_off_macOS_as_the_menu_bar_is()
    {
        await App.OpenAsync();
        Assert.Equal(
            "UNSUPPORTED_CAPABILITY",
            (
                await RefusedAsync(() =>
                    KeyboardOf(Screen).PressAsync("ControlOrMeta+Shift+K", new ElectronPressOptions { Native = true })
                )
            ).Code
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", (await RefusedAsync(() => ElectronApp.Menu.ItemsAsync())).Code);
    }
}
