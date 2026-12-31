// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using E2E.Internal;
using ElectronCapture = E2E.Electron.Capture;
using ElectronLocate = E2E.Electron.Locate;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Ported from <c>describe('pixels')</c> in upstream's <c>packages/electron/tests/integration/screenshots.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
[Collection("Electron apps")]
public sealed class PixelsTests : IAsyncLifetime
{
    private const string RedFrame =
        "<iframe style=\"border:0;width:200px;height:100px\" srcdoc=\"<body style=margin:0;background:red>\"></iframe>";

    private const string Password =
        "<input type=\"password\" value=\"hunter2\" style=\"display:block;border:0;width:200px;height:40px;background:red\">";

    private static readonly string s_shown = LaunchApp.Shown ? "true" : "false";

    private readonly LaunchApp _apps = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _apps.DisposeAsync();

    /// <summary>
    /// An app whose one window shows <paramref name="page"/>, at <paramref name="scale"/> device pixels per CSS pixel. The page is a file beside
    /// the main script, so none of its text becomes part of the script's code. It has no menu bar: on Linux one arrives after the page loads and
    /// resizes the window, which can blank part of a whole-page capture. Upstream's <c>pageApp</c>.
    /// </summary>
    private LaunchApp.Launched PageApp(string page, int width, int height, int scale)
    {
        var launched = _apps.AppWith(
            $"require('electron').Menu.setApplicationMenu(null);\napp.whenReady().then(() => new BrowserWindow({{ show: {s_shown}, width: {width}, height: {height} }}).loadFile(require('node:path').join(__dirname, 'page.html')));",
            [$"--force-device-scale-factor={scale}"]
        );
        File.WriteAllText(Path.Combine(launched.Directory, "page.html"), page);
        return launched;
    }

    private static async Task<ObservationPixels?> PixelsAsync(
        AppWindow window,
        bool fullPage = false,
        EngineSnapshot? snapshot = null
    )
    {
        var devtools = new DevTools();
        var result = await ElectronCapture.WithPixelsAsync(
            await ElectronLocate.ReadWindowAsync(devtools, window, ReadMode.Tree, Reading.Context(window)),
            snapshot ?? Reading.WindowSnapshot,
            fullPage
        );
        return result.Pixels;
    }

    private static Reading.Image Inspect(byte[] png) => new(png);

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

    [Fact]
    public async Task Draws_both_in_each_of_several_screenshots_taken_at_once()
    {
        var page = $"<body style=\"margin:0\">{Password}{RedFrame}</body>";
        var launched = _apps.AppWith(
            $"app.whenReady().then(() => new BrowserWindow({{ show: {s_shown}, width: 300, height: 200 }}).loadURL({Reading.DataUrl(page)}));"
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

    [Fact]
    public async Task Captures_the_part_of_the_document_the_window_shows_one_image_pixel_per_CSS_pixel_on_a_dense_display()
    {
        var page =
            "<body style=\"margin:0\"><div style=\"height:2000px;background:rgb(255,0,0)\"></div><div style=\"height:2000px;background:rgb(0,128,0)\"></div></body>";
        // Shown where it can be without taking the screen: a window never shown draws no frame under xvfb, and a capture waits seconds for one.
        var launched = PageApp(page, 400, 300, 2);
        await launched.LaunchAsync();
        var window = launched.Windows.Require();
        Assert.Equal(2, await window.Page.EvaluateAsync<double>("() => devicePixelRatio"));
        await window.Page.EvaluateAsync<object>("() => scrollTo(0, 2500)");
        var pixels = await PixelsAsync(window);
        var size = (await window.Page.EvaluateAsync<JsonElement>("() => ({ width: innerWidth, height: innerHeight })"));
        var width = size.GetProperty("width").GetInt32();
        var height = size.GetProperty("height").GetInt32();
        Assert.Equal((width, height, 1.0), (pixels!.Width, pixels.Height, pixels.Scale));
        // Scrolled into the green half: the document's top, which a clip that ignored the scroll would show, is red.
        Assert.Equal([0, 128, 0], new Reading.Image(pixels.Data).At(width / 2, height / 2));
    }

    [Fact]
    public async Task Captures_a_window_the_app_showed_and_then_hid_and_one_it_opens_and_hides_later()
    {
        var launched = _apps.AppWith(
            $$"""
            const page = (colour) => 'data:text/html,<body style="margin:0;background:' + colour + '"></body>';
                  const open = async (url) => { const window = new BrowserWindow({ show: {{s_shown}}, width: 400, height: 300 }); await window.loadURL(url); await new Promise((resolve) => setTimeout(resolve, {{(int)
                LaunchApp.ShownTime.TotalMilliseconds}})); window.hide(); };
                  app.whenReady().then(() => open(page('rgb(0,128,0)')));
                  globalThis.openSecond = () => setTimeout(() => open(page('rgb(0,0,255)')));
            """
        );
        await launched.LaunchAsync();
        async Task<string> Hidden() =>
            string.Join(
                ",",
                Reading.Json<bool[]>(
                    await launched.App.EvaluateAsync(
                        "({ BrowserWindow }) => BrowserWindow.getAllWindows().map((window) => window.isVisible())",
                        null
                    )
                )!
            );
        async Task<int[]> Corner(AppWindow window)
        {
            var pixels = await PixelsAsync(window);
            return new Reading.Image(pixels!.Data).At(0, 0);
        }

        var first = launched.Windows.Require();
        await Reading.PollAsync(Hidden, "False", TimeSpan.FromSeconds(10));
        Assert.Equal(new[] { 0, 128, 0 }, await Corner(first));
        await launched.App.EvaluateAsync("() => void globalThis.openSecond()", null);
        await Reading.PollAsync(() => Task.FromResult(launched.Windows.Open().Count), 2, TimeSpan.FromSeconds(10));
        await Reading.PollAsync(Hidden, "False,False", TimeSpan.FromSeconds(10));
        Assert.Equal(new[] { 0, 0, 255 }, await Corner(launched.Windows.Open().First(window => window != first)));
    }

    [Fact]
    public async Task Captures_the_whole_page_one_image_pixel_per_CSS_pixel_on_a_dense_display_and_says_how_far_it_is_scrolled()
    {
        var page =
            "<body style=\"margin:0;overflow-x:hidden\"><div style=\"height:2000px;background:rgb(255,0,0)\"></div><div style=\"height:2000px;background:rgb(0,128,0)\"></div></body>";
        var launched = PageApp(page, 400, 300, 2);
        await launched.LaunchAsync();
        var window = launched.Windows.Require();
        await window.Page.EvaluateAsync<object>("() => scrollTo(0, 2500)");
        var pixels = await PixelsAsync(window, fullPage: true);
        Assert.Equal(
            (4000, 1.0, 0.0, 2500.0),
            (pixels!.Height, pixels.Scale, pixels.Scroll!.Value.X, pixels.Scroll.Value.Y)
        );
        var image = new Reading.Image(pixels.Data);
        Assert.Equal([255, 0, 0], image.At(0, 10));
        Assert.Equal([0, 128, 0], image.At(0, 3990));
        // The capture paints past the viewport without moving it.
        Assert.Equal(2500, await window.Page.EvaluateAsync<double>("() => scrollY"));
    }

    [Fact]
    public async Task Draws_password_fields_above_and_below_a_scrolled_window_in_a_whole_page_screenshot()
    {
        var page =
            $"<body style=\"margin:0;background:white\"><div style=\"height:100px\"></div>{Password}<div style=\"height:900px\"></div>{Password}<div style=\"height:300px\"></div></body>";
        var launched = PageApp(page, 300, 200, 1);
        await launched.LaunchAsync();
        var window = launched.Windows.Require();
        await window.Page.EvaluateAsync<object>("() => scrollTo(0, 500)");
        var png = await ElectronCapture.ScreenshotBytesAsync(window, new EngineScreenshotOptions(true));
        var image = Inspect(png);
        Assert.Equal([255, 0, 0], image.At(150, 120));
        Assert.Equal([255, 0, 0], image.At(150, 1060));
        Assert.Equal(500, await window.Page.EvaluateAsync<double>("() => scrollY"));
    }

    [Fact]
    public async Task Captures_the_whole_page_and_its_clip_at_the_windows_zoom_and_reads_the_pixels_back_at_one_per_CSS_pixel()
    {
        var page =
            $"<body style=\"margin:0;background:white\"><div style=\"height:900px\"></div>{Password}<div style=\"height:640px\"></div></body>";
        var launched = PageApp(page, 300, 200, 1);
        await launched.LaunchAsync();
        await launched.App.EvaluateAsync(
            "({ BrowserWindow }) => BrowserWindow.getAllWindows()[0].webContents.setZoomFactor(1.5)",
            null
        );
        var window = launched.Windows.Require();
        await Reading.PollAsync(() => window.Page.EvaluateAsync<double>("() => devicePixelRatio"), 1.5);
        var whole = Inspect(await ElectronCapture.ScreenshotBytesAsync(window, new EngineScreenshotOptions(true)));
        // 200 CSS pixels wide and 1580 tall, at 1.5 image pixels each.
        Assert.Equal((300, 2370), (whole.Width, whole.Height));
        Assert.Equal([255, 0, 0], whole.At(200, 1380));
        var clipped = Inspect(
            await ElectronCapture.ScreenshotBytesAsync(
                window,
                new EngineScreenshotOptions(true, new BoundingBox(100, 900, 100, 40))
            )
        );
        Assert.Equal((150, 60), (clipped.Width, clipped.Height));
        Assert.Equal([255, 0, 0], clipped.At(75, 30));
        var pixels = await PixelsAsync(window, fullPage: true);
        Assert.Equal((200, 1580, 1.0), (pixels!.Width, pixels.Height, pixels.Scale));
    }

    [Fact]
    public async Task Refuses_a_whole_page_capture_past_the_pixels_Electron_paints_in_one_screenshot_and_takes_a_clip_of_it()
    {
        var page = "<body style=\"margin:0;background:white\"><div style=\"height:20000px\"></div></body>";
        var launched = PageApp(page, 300, 200, 1);
        await launched.LaunchAsync();
        var window = launched.Windows.Require();
        var refused = await Assert.ThrowsAnyAsync<E2EException>(() =>
            ElectronCapture.ScreenshotBytesAsync(window, new EngineScreenshotOptions(true))
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
        Assert.Contains("past the 16384 pixels", refused.Message);
        var clipped = Inspect(
            await ElectronCapture.ScreenshotBytesAsync(
                window,
                new EngineScreenshotOptions(true, new BoundingBox(0, 18000, 100, 100))
            )
        );
        Assert.Equal((100, 100), (clipped.Width, clipped.Height));
    }

    [Fact]
    public async Task Cuts_a_whole_page_screenshot_to_a_clip_in_the_page_and_refuses_one_with_nothing_of_the_page_inside_it()
    {
        var page =
            "<body style=\"margin:0;overflow-x:hidden\"><div style=\"height:1000px;background:rgb(255,0,0)\"></div><div style=\"height:1000px;background:rgb(0,128,0)\"></div></body>";
        var launched = PageApp(page, 300, 200, 1);
        await launched.LaunchAsync();
        var window = launched.Windows.Require();
        var png = await ElectronCapture.ScreenshotBytesAsync(
            window,
            new EngineScreenshotOptions(true, new BoundingBox(10, 1500, 50, 40))
        );
        var image = Inspect(png);
        Assert.Equal((50, 40), (image.Width, image.Height));
        Assert.Equal([0, 128, 0], image.At(0, 0));
        var outside = await Assert.ThrowsAnyAsync<E2EException>(() =>
            ElectronCapture.ScreenshotBytesAsync(
                window,
                new EngineScreenshotOptions(true, new BoundingBox(0, 5000, 10, 10))
            )
        );
        Assert.Equal("INVALID_ARGUMENT", outside.Code);
        Assert.Contains("is outside the", outside.Message);
    }
}
