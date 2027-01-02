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

    [Fact]
    public async Task Scrolls_the_list_under_the_window_centre_by_the_share_of_the_list_not_of_the_window()
    {
        const string page = """
            <body style="margin:0;height:100vh;display:grid;place-items:center"><div id="list" style="width:200px;height:100px;overflow:auto"><div style="height:2000px"></div></div></body>
            """;
        await using var app = await PublicApp.OneWindowAsync(page);

        await app.Screen.SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down, Distance = 0.5 });

        await DomReads.PollUntilAsync(
            () => app.ScreenEvaluateAsync<double>("() => document.getElementById('list').scrollTop"),
            top => top == 50
        );
    }

    [Fact]
    public async Task Scrolls_the_window_by_its_own_share_past_a_reversed_list_under_the_centre_that_already_sits_at_its_end()
    {
        const string page = """
            <body style="margin:0"><div style="height:250px"></div><div style="height:100px;overflow:auto;display:flex;flex-direction:column-reverse"><div style="flex:none;height:2000px"></div></div><div style="height:5000px"></div></body>
            """;
        await using var app = await PublicApp.OneWindowAsync(page);

        await app.Screen.SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down, Distance = 0.5 });

        await DomReads.PollUntilAsync(
            () => app.ScreenEvaluateAsync<double>("() => Math.round((scrollY / innerHeight) * 10) / 10"),
            share => share == 0.5
        );
    }

    [Fact]
    public async Task Scrolls_the_swiped_list_itself_when_a_nested_pane_covers_its_centre()
    {
        const string page = """
            <body style="margin:0"><div id="feed" role="region" aria-label="Feed" style="width:320px;height:400px;overflow:auto">
              <div style="height:80px">first post</div>
              <div id="code" style="height:240px;overflow:auto"><div style="height:60000px">a long build log</div></div>
              <div style="height:800px"></div>
            </div></body>
            """;
        await using var app = await PublicApp.OneWindowAsync(page);

        await app
            .Screen.GetByRole("region", "Feed")
            .SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Down, Distance = 0.5 });

        await DomReads.PollUntilAsync(
            () =>
                app.ScreenEvaluateAsync<string>(
                    "() => document.getElementById('feed').scrollTop + ',' + document.getElementById('code').scrollTop"
                ),
            offsets => offsets == "200,0"
        );
    }
}
