// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.Support;
using E2E.Engine;
using ElectronLocate = E2E.Electron.Locate;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Ported from <c>describe('node boxes')</c> in upstream's <c>packages/electron/tests/integration/screenshots.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
[Collection("Electron apps")]
public sealed class NodeBoxesTests : IAsyncLifetime
{
    private readonly LaunchApp _apps = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _apps.DisposeAsync();

    [Fact]
    public async Task Are_where_the_page_draws_them_under_a_page_zoom_far_down_the_document()
    {
        var page =
            "<body style=\"margin:0\"><div style=\"height:30000px\"></div><button id=\"far\" style=\"height:12px\">Far</button></body>";
        var launched = _apps.AppWith(
            $"app.whenReady().then(() => new BrowserWindow({{ show: false, width: 800, height: 600, webPreferences: {{ zoomFactor: 1.5 }} }}).loadURL({Reading.DataUrl(page)}));"
        );
        await launched.LaunchAsync();
        var window = launched.Windows.Require();
        var drawn = Reading.Json<double>(
            await window.Page.EvaluateInPageAsync(
                "() => { const far = document.getElementById('far'); far.scrollIntoView(); return far.getBoundingClientRect().y; }",
                null
            )
        );
        var root = (
            await ElectronLocate.ReadWindowAsync(new DevTools(), window, ReadMode.Tree, Reading.Context(window))
        ).Root;
        var far = Reading.Walk(root).FirstOrDefault(node => node.Role == "button");
        Assert.True(Math.Abs((far?.Rect?.Y ?? double.NaN) - drawn) < 1);
    }
}
