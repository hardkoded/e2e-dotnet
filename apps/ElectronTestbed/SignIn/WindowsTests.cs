// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Electron;
using ElectronTestbed.E2ETests.Fixtures;

#pragma warning disable CS0618 // The window members stay on the deprecated alias only (tester-army/e2e#2830).

namespace ElectronTestbed.E2ETests.SignIn;

/// <summary>Upstream's <c>describe('windows')</c> of <c>apps/electron-testbed/tests/sign-in.e2e.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class WindowsTests : TestbedTest
{
    [Fact]
    public async Task Drives_a_second_window_the_app_opens()
    {
        await App.OpenAsync();
        var settings = await Electron.WaitForWindowAsync(() => Screen.GetByRole("button", "Open settings").TapAsync());
        Assert.Equal("Settings", await settings.TitleAsync());
        Assert.True(settings.IsActive);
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
        var windows = Electron.Windows();
        var main = windows[0];
        // The same window is the same object, however a test came by it.
        Assert.Same(settings, windows[1]);
        Assert.Same(settings, await Electron.WindowAsync(new WindowMatcher { Title = "Settings" }));
        Assert.Equal("Sign In", await main.TitleAsync());
        Assert.False(main.IsActive);
        await main.ActivateAsync();
        Assert.False(settings.IsActive);
        await Expect.That(Screen.GetByTestId("status")).ToHaveTextAsync("Not signed in");
        var missing = await RefusedAsync(() =>
            Electron.WindowAsync(new WindowMatcher { Title = "Preferences" }, TimeSpan.FromSeconds(1))
        );
        Assert.Contains(
            "no window matches title Preferences; open: \"Sign In\", \"Settings\"",
            missing.ToString(),
            StringComparison.Ordinal
        );
        // Left out: a null matcher, a number for waitForWindow, a title or url that is no string or RegExp, a title whose toString is
        // null, and a RegExp made in another realm. C# types refuse each at compile time. An empty matcher is refused:
        var empty = await RefusedAsync(() => Electron.WindowAsync(new WindowMatcher()));
        Assert.Equal("INVALID_ARGUMENT", empty.Code);
        Assert.Equal(
            "Settings",
            await (await Electron.WindowAsync(new WindowMatcher { Title = new Regex("^Settings$") })).TitleAsync()
        );
        var none = await RefusedAsync(() =>
            Electron.WaitForWindowAsync(() => Task.CompletedTask, TimeSpan.FromMilliseconds(500))
        );
        Assert.Equal("ACTION_FAILED", none.Code);
        Assert.Matches(@"no window opened within 500ms", none.Message);
        Assert.Equal("1", Json(await ElectronContext.EvaluateAsync("() => globalThis.testbedState.settingsOpened")));
        // The wait includes the trigger's own time: a trigger still running when it ran out fails the wait, and the window
        // it opened before then is not taken.
        var late = await RefusedAsync(() =>
            Electron.WaitForWindowAsync(
                async () =>
                {
                    await Screen.GetByRole("button", "Open settings").TapAsync();
                    await Task.Delay(800);
                },
                TimeSpan.FromMilliseconds(500)
            )
        );
        Assert.Equal("ACTION_FAILED", late.Code);
        Assert.Equal("electron.waitForWindow exceeded its timeout of 500ms while its trigger ran", late.Message);
        Assert.True(main.IsActive);
    }

    [Fact]
    public async Task Gives_a_window_with_no_document_title_the_OS_windows_which_is_a_title_it_is_found_by()
    {
        await App.OpenAsync();
        await ElectronContext.EvaluateAsync(
            """
            ({ BrowserWindow }) => {
              const untitled = new BrowserWindow({ show: false, title: 'Inspector' });
              untitled.on('page-title-updated', (event) => event.preventDefault());
              void untitled.loadURL('data:text/html,<h1>No title</h1>');
            }
            """
        );
        var untitled = await Electron.WindowAsync(new WindowMatcher { Title = "Inspector" });
        Assert.Equal("Inspector", await untitled.TitleAsync());
        Assert.Equal("Sign In", await Electron.Windows()[0].TitleAsync());
    }

    [Fact]
    public async Task Closes_a_window_from_its_handle_and_the_one_active_before_it_is_active_again()
    {
        await App.OpenAsync();
        var settings = await Electron.WaitForWindowAsync(() => Screen.GetByRole("button", "Open settings").TapAsync());
        await settings.CloseAsync();
        Assert.True(settings.IsClosed);
        Assert.Single(Electron.Windows());
        Assert.True(Electron.Windows()[0].IsActive);
        await Expect.That(Screen.GetByTestId("status")).ToHaveTextAsync("Not signed in");
        Assert.Equal("ACTION_FAILED", (await RefusedAsync(() => settings.ActivateAsync())).Code);
        // A trigger that does not return its promise, as JavaScript allows: the window it opens is still waited for.
        var unreturned = await Electron.WaitForWindowAsync(() =>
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

#pragma warning restore CS0618
