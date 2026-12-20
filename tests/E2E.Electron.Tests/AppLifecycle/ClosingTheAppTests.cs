// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.Support;

namespace E2E.Electron.Tests.AppLifecycle;

/// <summary>Upstream's <c>describe('closing the app')</c> of <c>integration/app-lifecycle.test.ts</c>: what a quit leaves.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class ClosingTheAppTests
{
    private static readonly string s_loaded =
        $"new BrowserWindow({{ show: false }}).loadURL({PublicApp.Literal(PublicApp.DataUrl("<title>Loaded</title><h1>Loaded</h1>"))})";

    [Fact]
    public async Task Quits_an_app_that_cancels_its_own_quit()
    {
        // The app refuses every quit, so a run stopped before app.close() would leave it running: it exits on its own after a while.
        await using var app = await PublicApp.LaunchAsync(
            $$"""setTimeout(() => app.exit(), 25_000); app.on('before-quit', (event) => event.preventDefault()); app.whenReady().then(() => { {{s_loaded}}; });"""
        );
        await app.App.OpenAsync();

        var started = DateTime.UtcNow;
        await app.App.CloseAsync();

        // The app gets a few seconds to quit on its own before it is killed.
        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(10));
        Assert.True(await LaunchApp.GoneAsync(app.UserDataDir));
    }
}
