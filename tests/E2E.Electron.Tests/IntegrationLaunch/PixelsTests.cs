// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using ElectronCapture = E2E.Electron.Capture;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Ports on a real window the refusal upstream's <c>capture.test.ts</c> checks of a window that loaded another document.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
[Collection("Electron apps")]
public sealed class PixelsTests : IAsyncLifetime
{
    private readonly LaunchApp _apps = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _apps.DisposeAsync();

    [Fact]
    public async Task Gives_no_screenshot_when_the_window_loaded_another_document_while_it_was_captured()
    {
        var show = OperatingSystem.IsLinux() ? "true" : "false";
        var launched = _apps.AppWith(
            $"app.whenReady().then(() => new BrowserWindow({{ show: {show}, width: 300, height: 200 }}).loadURL('data:text/html,<title>Loaded</title>'));"
        );
        await launched.LaunchAsync();
        var window = launched.Windows.Require();
        var capture = ElectronCapture.ScreenshotBytesAsync(window);
        window.Page.DocumentChanged();
        var refused = await Assert.ThrowsAnyAsync<E2EException>(() => capture);
        Assert.Equal("POLICY_DENIED", refused.Code);
        Assert.Matches("loaded another document", refused.Message);
    }
}
