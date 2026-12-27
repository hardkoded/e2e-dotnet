// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Electron;
using ElectronTestbed.E2ETests.Fixtures;

namespace ElectronTestbed.E2ETests.SignIn;

/// <summary>Upstream's <c>describe('windows')</c> of <c>apps/electron-testbed/tests/sign-in.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class WindowsTests : TestbedTest
{
    // Partial: leaves out the invalid matchers the C# types refuse (`null`, a number, a non-string title or URL) and the `RegExp` of another
    // realm, which .NET does not have.
    [Fact]
    public async Task Partial_Drives_a_second_window_the_app_opens()
    {
        await App.OpenAsync();
        var settings = await ScreenContext.WaitForScreenAsync(() =>
            Screen.GetByRole("button", "Open settings").TapAsync()
        );
        Assert.Equal("Settings", await settings.TitleAsync());
        Assert.False(await settings.IsActiveAsync());
        await settings.ActivateAsync();
        var settingsScreen = await ScreenContext.WaitForScreenAsync(new ScreenMatcher { Title = "Settings" });
        Assert.Same(
            settingsScreen,
            (await ScreenContext.ScreensAsync(new ScreenMatcher { Url = new Regex("settings") }))[0]
        );
        var active = new[] { await ScreenContext.Screen.IsActiveAsync(), await settingsScreen.IsActiveAsync() };
        Assert.Equal(new[] { false, true }, active);
        await settingsScreen.GetByRole("switch", "Dark mode").CheckAsync();
        await Expect.That(settingsScreen.GetByTestId("theme")).ToHaveTextAsync("Theme: dark");
        // A reload of the screen starts its document over, and leaves the first window as it was.
        await settingsScreen.Members<ElectronScreenMembers>().ReloadAsync();
        await Expect.That(settingsScreen.GetByTestId("theme")).ToHaveTextAsync("Theme: light");
        await settingsScreen.GetByRole("switch", "Dark mode").CheckAsync();
        await Expect.That(settingsScreen.GetByTestId("theme")).ToHaveTextAsync("Theme: dark");
        var main = ScreenContext.Screen;
        Assert.Equal("Sign In", await main.TitleAsync());
        Assert.False(await main.IsActiveAsync());
        await main.ActivateAsync();
        Assert.False(await settings.IsActiveAsync());
        await Expect.That(Screen.GetByTestId("status")).ToHaveTextAsync("Not signed in");
        var missing = await RefusedAsync(() =>
            ScreenContext.WaitForScreenAsync(
                new ScreenMatcher { Title = "Preferences" },
                new ActionOptions { Timeout = TimeSpan.FromSeconds(1) }
            )
        );
        Assert.Contains(
            "no screen with title \"Preferences\" was open in time; open: \"Sign In\", \"Settings\"",
            missing.Message,
            StringComparison.Ordinal
        );
        var none = await RefusedAsync(() =>
            ScreenContext.WaitForScreenAsync(
                () => Task.CompletedTask,
                new ActionOptions { Timeout = TimeSpan.FromMilliseconds(500) }
            )
        );
        Assert.Equal("ACTION_FAILED", none.Code);
        Assert.Contains("no new screen was open in time", none.Message, StringComparison.Ordinal);
        Assert.Equal("1", Json(await ElectronApp.EvaluateAsync("() => globalThis.testbedState.settingsOpened")));
        var failed = new InvalidOperationException("trigger failed");
        var reason = await Assert.ThrowsAnyAsync<Exception>(() =>
            ScreenContext.WaitForScreenAsync(() => Task.FromException(failed))
        );
        Assert.Same(failed, reason);
        Assert.True(await main.IsActiveAsync());
    }

    [Fact]
    public async Task Partial_Gives_a_window_with_no_document_title_the_OS_windows_which_is_a_title_it_is_found_by()
    {
        await App.OpenAsync();
        await ElectronApp.EvaluateAsync(
            """
            ({ BrowserWindow }) => {
              const untitled = new BrowserWindow({ show: false, title: 'Inspector' });
              untitled.on('page-title-updated', (event) => event.preventDefault());
              void untitled.loadURL('data:text/html,<h1>No title</h1>');
            }
            """
        );
        var untitled = await ScreenContext.WaitForScreenAsync(new ScreenMatcher { Title = "Inspector" });
        Assert.Equal("Inspector", await untitled.TitleAsync());
        Assert.Equal("Sign In", await (await ScreenContext.ScreensAsync())[0].TitleAsync());
    }

    [Fact]
    public async Task Partial_Closes_a_window_from_its_handle_and_the_one_active_before_it_is_active_again()
    {
        await App.OpenAsync();
        var settings = await ScreenContext.WaitForScreenAsync(() =>
            Screen.GetByRole("button", "Open settings").TapAsync()
        );
        await settings.CloseAsync();
        Assert.True(await settings.IsClosedAsync());
        var remaining = await ScreenContext.ScreensAsync();
        Assert.Single(remaining);
        Assert.True(await remaining[0].IsActiveAsync());
        await Expect.That(Screen.GetByTestId("status")).ToHaveTextAsync("Not signed in");
        Assert.Equal("ACTION_FAILED", (await RefusedAsync(() => settings.ActivateAsync())).Code);
        // A trigger that does not return its promise, as JavaScript allows: the window it opens is still waited for.
        var unreturned = await ScreenContext.WaitForScreenAsync(() =>
        {
            _ = Screen.GetByRole("button", "Open settings").TapAsync();
            return Task.CompletedTask;
        });
        Assert.Equal("Settings", await unreturned.TitleAsync());
    }

    [Fact]
    public async Task Types_into_a_field_inside_a_closed_shadow_root()
    {
        await App.OpenAsync();
        var settings = await ScreenContext.WaitForScreenAsync(() =>
            Screen.GetByRole("button", "Open settings").TapAsync()
        );
        var note = settings.GetByRole("textbox", "Vault note");
        await note.PressSequentiallyAsync("kept");
        await Expect.That(note).ToHaveValueAsync("kept");
    }
}
