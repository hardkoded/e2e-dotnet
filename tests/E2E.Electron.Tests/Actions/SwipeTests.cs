// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.IntegrationLaunch;
using E2E.Electron.Tests.Support;
using E2E.Engine;

namespace E2E.Electron.Tests.Actions;

/// <summary>Upstream's <c>describe('swipe()')</c> of <c>integration/actions.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
public sealed class SwipeTests
{
    [Fact]
    public async Task Scrolls_a_zoomed_window_by_the_share_of_its_viewport_that_the_swipe_asks_for()
    {
        const string page = "<body style=\"margin:0\"><div style=\"height:20000px\"></div></body>";
        await using var app = await PublicApp.LaunchAsync(
            $$"""app.whenReady().then(() => new BrowserWindow({ show: false, width: 800, height: 600, autoHideMenuBar: true, webPreferences: { zoomFactor: 2 } }).loadURL({{PublicApp.Literal(PublicApp.DataUrl(page))}}));"""
        );
        await app.App.OpenAsync();

        await app.Screen.SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down, Distance = 1 });

        await DomReads.PollUntilAsync(
            () => app.ScreenEvaluateAsync<double>("() => Math.round((scrollY / innerHeight) * 10) / 10"),
            share => share == 1
        );
    }
}
