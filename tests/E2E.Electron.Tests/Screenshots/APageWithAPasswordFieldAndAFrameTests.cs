// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.IntegrationLaunch;
using static E2E.Electron.Tests.Screenshots.ScreenshotsHelpers;
using ElectronCapture = E2E.Electron.Capture;
using ElectronReading = E2E.Electron.Tests.IntegrationLaunch.Reading;

namespace E2E.Electron.Tests.Screenshots;

/// <summary>Ported from <c>describe('a page with a password field and a frame')</c> in upstream's <c>packages/electron/tests/integration/screenshots.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
[Collection("Electron apps")]
public sealed class APageWithAPasswordFieldAndAFrameTests : IAsyncLifetime
{
    private readonly LaunchApp _apps = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _apps.DisposeAsync();

    [Fact]
    public async Task Draws_both_in_each_of_several_screenshots_taken_at_once()
    {
        var page = $"<body style=\"margin:0\">{Password}{RedFrame}</body>";
        var launched = _apps.AppWith(
            $"app.whenReady().then(() => new BrowserWindow({{ show: {s_shown}, width: 300, height: 200 }}).loadURL({ElectronReading.DataUrl(page)}));"
        );
        await launched.LaunchAsync();
        var window = launched.Windows.Require();
        var shots = await Task.WhenAll(
            Enumerable.Range(1, 3).Select(_ => ElectronCapture.ScreenshotBytesAsync(window))
        );
        foreach (var shot in shots)
        {
            var image = Inspect(shot);
            Assert.Equal([255, 0, 0], image.At(150, 20));
            Assert.Equal([255, 0, 0], image.At(100, 90));
        }
    }
}
