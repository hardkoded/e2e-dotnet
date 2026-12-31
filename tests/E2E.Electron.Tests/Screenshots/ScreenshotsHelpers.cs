// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.IntegrationLaunch;
using E2E.Engine;
using E2E.Internal;
using ElectronCapture = E2E.Electron.Capture;
using ElectronLocate = E2E.Electron.Locate;
using ElectronReading = E2E.Electron.Tests.IntegrationLaunch.Reading;

namespace E2E.Electron.Tests.Screenshots;

/// <summary>The top-level helpers of upstream's <c>screenshots.test.ts</c>.</summary>
internal static class ScreenshotsHelpers
{
    internal const string RedFrame =
        "<iframe style=\"border:0;width:200px;height:100px\" srcdoc=\"<body style=margin:0;background:red>\"></iframe>";

    internal const string Password =
        "<input type=\"password\" value=\"hunter2\" style=\"display:block;border:0;width:200px;height:40px;background:red\">";

    internal static readonly string s_shown = LaunchApp.Shown ? "true" : "false";

    /// <summary>
    /// An app whose one window shows <paramref name="page"/>, at <paramref name="scale"/> device pixels per CSS pixel. The page is a file beside
    /// the main script, so none of its text becomes part of the script's code. It has no menu bar: on Linux one arrives after the page loads and
    /// resizes the window, which can blank part of a whole-page capture. Upstream's <c>pageApp</c>.
    /// </summary>
    internal static LaunchApp.Launched PageApp(LaunchApp apps, string page, int width, int height, int scale)
    {
        var launched = apps.AppWith(
            $"require('electron').Menu.setApplicationMenu(null);\napp.whenReady().then(() => new BrowserWindow({{ show: {s_shown}, width: {width}, height: {height} }}).loadFile(require('node:path').join(__dirname, 'page.html')));",
            [$"--force-device-scale-factor={scale}"]
        );
        File.WriteAllText(Path.Combine(launched.Directory, "page.html"), page);
        return launched;
    }

    internal static async Task<ObservationPixels?> PixelsAsync(
        AppWindow window,
        bool fullPage = false,
        EngineSnapshot? snapshot = null
    )
    {
        var devtools = new DevTools();
        var result = await ElectronCapture.WithPixelsAsync(
            await ElectronLocate.ReadWindowAsync(devtools, window, ReadMode.Tree, ElectronReading.Context(window)),
            snapshot ?? ElectronReading.WindowSnapshot,
            fullPage
        );
        return result.Pixels;
    }

    internal static ElectronReading.Image Inspect(byte[] png) => new(png);
}
