// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using E2E.Internal;
using ElectronLocate = E2E.Electron.Locate;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Ported from <c>describe('pixels')</c> in upstream's <c>packages/electron/tests/integration/launch.test.ts</c>.</summary>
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

    /// <summary>Runs <paramref name="reaction"/> in the page the moment the masks are placed. Upstream's <c>onMasks</c>.</summary>
    private static string OnMasks(string reaction) =>
        $"<script>new MutationObserver((records) => {{ for (const record of records) for (const node of record.addedNodes) if (node.popover) {{ {reaction} }} }}).observe(document.documentElement, {{ childList: true }});</script>";

    /// <summary>
    /// An app whose one window shows <paramref name="page"/>, at <paramref name="scale"/> device pixels per CSS pixel. The page is a file beside
    /// the main script, so none of its text becomes part of the script's code. Upstream's <c>pageApp</c>.
    /// </summary>
    private LaunchApp.Launched PageApp(string page, int width, int height, int scale)
    {
        var launched = _apps.AppWith(
            $"app.whenReady().then(() => new BrowserWindow({{ show: {s_shown}, width: {width}, height: {height} }}).loadFile(require('node:path').join(__dirname, 'page.html')));",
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
        var result = await Capture.WithPixelsAsync(
            devtools,
            await ElectronLocate.ReadWindowAsync(devtools, window, ReadMode.Tree, Reading.Context(window)),
            snapshot ?? Reading.WindowSnapshot,
            fullPage
        );
        return result.Pixels;
    }

    private static Reading.Image Inspect(string path) => new(File.ReadAllBytes(path));

    /// <summary>An observation with pixels of a window showing <paramref name="page"/>, and how many of its pixels are red. Upstream's <c>observed</c>.</summary>
    private async Task<(bool Pixels, int Red, int? Masked)> ObservedAsync(string page)
    {
        var launched = _apps.AppWith(
            $"app.whenReady().then(() => new BrowserWindow({{ show: {s_shown}, width: 300, height: 200 }}).loadURL({Reading.DataUrl(page)}));"
        );
        await launched.LaunchAsync();
        var window = launched.Windows.Require();
        var devtools = new DevTools();
        var result = await Capture.WithPixelsAsync(
            devtools,
            await ElectronLocate.ReadWindowAsync(devtools, window, ReadMode.Tree, Reading.Context(window)),
            Reading.WindowSnapshot
        );
        if (result.Pixels is null)
        {
            return (false, 0, result.MaskedRegionCount);
        }

        return (true, new Reading.Image(result.Pixels.Data).Red, result.MaskedRegionCount);
    }

    [Fact]
    public async Task Withholds_the_pixels_when_the_page_takes_the_masks_away()
    {
        var page =
            "<body style=\"margin:0\"><iframe style=\"border:0;width:300px;height:200px\" srcdoc=\"<body style=margin:0;background:red>\"></iframe><script>new MutationObserver((records) => { for (const record of records) for (const node of record.addedNodes) if (node.popover) node.remove(); }).observe(document.documentElement, { childList: true });</script></body>";
        var launched = _apps.AppWith(
            $"app.whenReady().then(() => new BrowserWindow({{ show: {s_shown}, width: 300, height: 200 }}).loadURL({Reading.DataUrl(page)}));"
        );
        await launched.LaunchAsync();
        var window = launched.Windows.Require();
        var devtools = new DevTools();
        var result = await Capture.WithPixelsAsync(
            devtools,
            await ElectronLocate.ReadWindowAsync(devtools, window, ReadMode.Tree, Reading.Context(window)),
            Reading.WindowSnapshot
        );
        Assert.Null(result.Pixels);
        Assert.Equal(1, result.MaskedRegionCount);
    }

    [Fact]
    public async Task Masks_a_nested_document_in_a_page_its_root_zooms()
    {
        var page =
            "<html style=\"zoom:2\"><body style=\"margin:0\"><div style=\"height:20px\"></div><iframe style=\"border:0;margin-left:30px;width:100px;height:50px\" srcdoc=\"<body style=margin:0;background:red>\"></iframe></body></html>";
        var launched = _apps.AppWith(
            $"app.whenReady().then(() => new BrowserWindow({{ show: {s_shown}, width: 400, height: 300 }}).loadURL({Reading.DataUrl(page)}));"
        );
        await launched.LaunchAsync();
        var pixels = await PixelsAsync(launched.Windows.Require());
        Assert.Equal(0, new Reading.Image(pixels!.Data).Red);
    }

    [Fact]
    public async Task Paints_its_masks_over_the_apps_own_important_styles()
    {
        foreach (
            var rule in new[]
            {
                "[popover]{opacity:0 !important}",
                "div{opacity:0 !important}",
                "div{background:transparent !important}",
                "div{visibility:hidden !important}",
            }
        )
        {
            Assert.True(
                (true, 0, (int?)1)
                    == await ObservedAsync($"<style>{rule}</style><body style=\"margin:0\">{RedFrame}</body>"),
                rule
            );
        }
    }

    [Fact]
    public async Task Refuses_a_screenshot_when_a_password_field_appears_or_a_masked_element_moves_after_the_masks_are_placed()
    {
        async Task<string> Refusal(string reaction)
        {
            var page = $"<body style=\"margin:0\">{RedFrame}{OnMasks(reaction)}</body>";
            var launched = _apps.AppWith(
                $"app.whenReady().then(() => new BrowserWindow({{ show: {s_shown}, width: 300, height: 200 }}).loadURL({Reading.DataUrl(page)}));"
            );
            await launched.LaunchAsync();
            try
            {
                await Capture.ScreenshotFileAsync(
                    new DevTools(),
                    launched.Windows.Require(),
                    launched.Directory,
                    "shot.png",
                    () => null
                );
                return "taken";
            }
            catch (Exception error)
            {
                return error.ToString();
            }
        }

        Assert.Matches(
            "appeared while the screenshot was taken",
            await Refusal(
                "const field = document.createElement('input'); field.type = 'password'; document.body.append(field);"
            )
        );
        Assert.Matches(
            "moved while the screenshot was taken",
            await Refusal("document.querySelector('iframe').style.marginLeft = '60px';")
        );
    }

    [Fact]
    public async Task Writes_no_screenshot_of_a_window_that_left_the_app_while_it_was_captured()
    {
        var show = OperatingSystem.IsLinux() ? "true" : "false";
        var launched = _apps.AppWith(
            $"app.whenReady().then(() => new BrowserWindow({{ show: {show}, width: 300, height: 200 }}).loadURL('data:text/html,<title>Loaded</title>'));"
        );
        await launched.LaunchAsync();
        // In the app when the screenshot is asked for, gone from it once the capture is done.
        var answers = new Queue<string?>([null, "the window left the app"]);
        var refused = await Assert.ThrowsAnyAsync<E2EException>(() =>
            Capture.ScreenshotFileAsync(
                new DevTools(),
                launched.Windows.Require(),
                launched.Directory,
                "left.png",
                () => answers.Count > 0 ? answers.Dequeue() : null
            )
        );
        Assert.Equal("POLICY_DENIED", refused.Code);
        Assert.Matches("left the app", refused.Message);
        Assert.False(File.Exists(Path.Combine(launched.Directory, "screenshots", "left.png")));
    }

    [Fact]
    public async Task Writes_no_screenshot_when_the_window_loaded_another_document_while_it_was_captured()
    {
        var show = OperatingSystem.IsLinux() ? "true" : "false";
        var launched = _apps.AppWith(
            $"app.whenReady().then(() => new BrowserWindow({{ show: {show}, width: 300, height: 200 }}).loadURL('data:text/html,<title>Loaded</title>'));"
        );
        await launched.LaunchAsync();
        var window = launched.Windows.Require();
        // In the app at both checks, with another document loaded in between, as two navigations would leave it.
        var refused = await Assert.ThrowsAnyAsync<E2EException>(() =>
            Capture.ScreenshotFileAsync(new DevTools(), window, launched.Directory, "swapped.png", () =>
            {
                _ = Task.Run(async () =>
                {
                    await Task.Delay(0);
                    window.Page.DocumentChanged();
                });
                return null;
            })
        );
        Assert.Equal("POLICY_DENIED", refused.Code);
        Assert.Matches("loaded another document", refused.Message);
        Assert.False(File.Exists(Path.Combine(launched.Directory, "screenshots", "swapped.png")));
    }

    [Fact]
    public async Task Gives_each_of_two_captures_taken_at_once_its_own_masks()
    {
        var launched = _apps.AppWith(
            $"app.whenReady().then(() => new BrowserWindow({{ show: {s_shown}, width: 300, height: 200 }}).loadURL('data:text/html,<body style=\"margin:0\"><iframe style=\"border:0;width:300px;height:200px\" srcdoc=\"<body style=margin:0;background:red>\"></iframe></body>'));"
        );
        await launched.LaunchAsync();
        var window = launched.Windows.Require();
        var devtools = new DevTools();
        var raw = await ElectronLocate.ReadWindowAsync(devtools, window, ReadMode.Tree, Reading.Context(window));
        var captures = await Task.WhenAll(
            Enumerable.Range(1, 3).Select(_ => Capture.WithPixelsAsync(devtools, raw, Reading.WindowSnapshot))
        );
        foreach (var capture in captures)
        {
            Assert.Equal([0, 0, 0], new Reading.Image(capture.Pixels!.Data).At(0, 0));
        }
    }

    [Fact]
    public async Task Captures_the_part_of_the_document_the_window_shows_one_image_pixel_per_CSS_pixel_on_a_dense_display()
    {
        var page =
            "<body style=\"margin:0\"><div style=\"height:2000px;background:rgb(255,0,0)\"></div><div style=\"height:2000px;background:rgb(0,128,0)\"></div></body>";
        // Shown where it can be without taking the screen: a window never shown draws no frame under xvfb, and a capture waits seconds for one.
        // The menu bar is hidden because on Linux it arrives tens of milliseconds after the page loads, and shrinks the viewport between the capture and the size read below.
        var launched = _apps.AppWith(
            $"app.whenReady().then(() => new BrowserWindow({{ show: {s_shown}, width: 400, height: 300, autoHideMenuBar: true }}).loadURL('data:text/html,{page}'));",
            ["--force-device-scale-factor=2"]
        );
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
    public async Task Masks_a_password_field_and_a_nested_document_below_the_viewport_in_a_whole_page_screenshot()
    {
        var page =
            $"<body style=\"margin:0;background:white\"><div style=\"height:900px\"></div>{Password}<div style=\"height:200px\"></div>{RedFrame}<div style=\"height:200px\"></div></body>";
        // One image pixel per CSS pixel, so the field's place in the page is its place in the file.
        var launched = PageApp(page, 300, 200, 1);
        await launched.LaunchAsync();
        var relative = await Capture.ScreenshotFileAsync(
            new DevTools(),
            launched.Windows.Require(),
            launched.Directory,
            "page.png",
            () => null,
            new EngineScreenshotOptions()
        );
        var image = Inspect(Path.Combine(launched.Directory, relative));
        Assert.True(image.Height > 1300);
        Assert.Equal(0, image.Red);
        Assert.Equal([0, 0, 0], image.At(100, 920));
    }

    // The masks are fixed boxes measured at the current scroll: this holds only while the capture paints them where they show.
    [Fact]
    public async Task Masks_fields_above_below_and_fixed_to_the_bottom_of_a_scrolled_window_in_a_whole_page_screenshot()
    {
        var fixedField =
            "<input type=\"password\" value=\"pinned\" style=\"position:fixed;bottom:0;left:0;border:0;width:200px;height:30px;background:red\">";
        var page =
            $"<body style=\"margin:0;background:white\"><div style=\"height:100px\"></div>{Password}<div style=\"height:900px\"></div>{Password}<div style=\"height:300px\"></div>{fixedField}</body>";
        var launched = PageApp(page, 300, 200, 1);
        await launched.LaunchAsync();
        var window = launched.Windows.Require();
        await window.Page.EvaluateAsync<object>("() => scrollTo(0, 500)");
        var relative = await Capture.ScreenshotFileAsync(
            new DevTools(),
            window,
            launched.Directory,
            "scrolled.png",
            () => null,
            new EngineScreenshotOptions()
        );
        var image = Inspect(Path.Combine(launched.Directory, relative));
        Assert.Equal(0, image.Red);
        Assert.Equal([0, 0, 0], image.At(100, 120));
        Assert.Equal([0, 0, 0], image.At(100, 1060));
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
        var whole = Inspect(
            Path.Combine(
                launched.Directory,
                await Capture.ScreenshotFileAsync(
                    new DevTools(),
                    window,
                    launched.Directory,
                    "zoomed.png",
                    () => null,
                    new EngineScreenshotOptions()
                )
            )
        );
        // 200 CSS pixels wide and 1580 tall, at 1.5 image pixels each.
        Assert.Equal((300, 2370, 0), (whole.Width, whole.Height, whole.Red));
        var clipped = Inspect(
            Path.Combine(
                launched.Directory,
                await Capture.ScreenshotFileAsync(
                    new DevTools(),
                    window,
                    launched.Directory,
                    "zoomed-clip.png",
                    () => null,
                    new EngineScreenshotOptions(new BoundingBox(0, 900, 100, 40))
                )
            )
        );
        Assert.Equal((150, 60), (clipped.Width, clipped.Height));
        Assert.Equal([0, 0, 0], clipped.At(10, 10));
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
            Capture.ScreenshotFileAsync(
                new DevTools(),
                window,
                launched.Directory,
                "tall.png",
                () => null,
                new EngineScreenshotOptions()
            )
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
        Assert.Contains("past the 16384 pixels", refused.Message);
        var clipped = Inspect(
            Path.Combine(
                launched.Directory,
                await Capture.ScreenshotFileAsync(
                    new DevTools(),
                    window,
                    launched.Directory,
                    "tall-clip.png",
                    () => null,
                    new EngineScreenshotOptions(new BoundingBox(0, 18000, 100, 100))
                )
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
        var relative = await Capture.ScreenshotFileAsync(
            new DevTools(),
            window,
            launched.Directory,
            "clip.png",
            () => null,
            new EngineScreenshotOptions(new BoundingBox(10, 1500, 50, 40))
        );
        var image = Inspect(Path.Combine(launched.Directory, relative));
        Assert.Equal((50, 40), (image.Width, image.Height));
        Assert.Equal([0, 128, 0], image.At(0, 0));
        var outside = await Assert.ThrowsAnyAsync<E2EException>(() =>
            Capture.ScreenshotFileAsync(
                new DevTools(),
                window,
                launched.Directory,
                "far.png",
                () => null,
                new EngineScreenshotOptions(new BoundingBox(0, 5000, 10, 10))
            )
        );
        Assert.Equal("INVALID_ARGUMENT", outside.Code);
        Assert.Contains("is outside the", outside.Message);
    }
}
