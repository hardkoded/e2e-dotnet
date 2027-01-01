// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.IntegrationLaunch;
using E2E.Electron.Tests.Support;
using Core = E2E;

namespace E2E.Electron.Tests.Input;

/// <summary>Upstream's <c>describe('input to a crashed window')</c> of <c>integration/input.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class InputToACrashedWindowTests
{
    [Fact]
    public async Task Fails_keyboard_and_mouse_input_once_the_renderer_crashes_and_back_still_recovers_the_window()
    {
        static string Page(string title) =>
            PublicApp.Literal(PublicApp.DataUrl($"<title>{title}</title><input aria-label=\"Name\">"));
        await using var app = await PublicApp.LaunchAsync(
            $$"""
            app.whenReady().then(async () => {
              const window = new BrowserWindow({ show: false });
              await window.loadURL({{Page("First")}});
              await window.loadURL({{Page("Second")}});
            });
            """
        );
        await app.App.OpenAsync();
        var screen = app.Screen;
        await Core.Expect.That(screen).ToHaveTitleAsync("Second");

        await app.ElectronApp.EvaluateAsync(
            "({ BrowserWindow }) => BrowserWindow.getAllWindows()[0]?.webContents.forcefullyCrashRenderer()"
        );
        await DomReads.PollUntilAsync(
            async () => (await app.App.Errors.SnapshotAsync()).Select(error => error.Name).ToList(),
            names => names is ["Crash"]
        );

        var press = await Assert.ThrowsAnyAsync<E2EException>(() => screen.Keyboard.PressAsync("Enter"));
        Assert.Equal("APP_NOT_OPEN", press.Code);
        var move = await Assert.ThrowsAnyAsync<E2EException>(() =>
            screen.Members<ElectronScreenMembers>().Mouse.MoveAsync(10, 10)
        );
        Assert.Equal("APP_NOT_OPEN", move.Code);

        await screen.BackAsync();
        await Core.Expect.That(screen).ToHaveTitleAsync("First");
    }
}
