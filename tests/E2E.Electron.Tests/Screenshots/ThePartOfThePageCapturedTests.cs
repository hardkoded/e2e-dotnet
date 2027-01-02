// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Electron.Tests.IntegrationLaunch;
using E2E.Electron.Tests.Support;
using E2E.Engine;
using static E2E.Electron.Tests.Screenshots.ScreenshotsHelpers;
using Core = E2E;
using ElectronReading = E2E.Electron.Tests.IntegrationLaunch.Reading;

namespace E2E.Electron.Tests.Screenshots;

/// <summary>Ported from <c>describe('the part of the page captured')</c> in upstream's <c>packages/electron/tests/integration/screenshots.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
[Collection("Electron apps")]
public sealed class ThePartOfThePageCapturedTests : IAsyncLifetime
{
    private readonly LaunchApp _apps = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _apps.DisposeAsync();

    [Fact]
    public async Task Captures_the_part_of_the_document_the_window_shows_one_image_pixel_per_CSS_pixel_on_a_dense_display()
    {
        var page =
            "<body style=\"margin:0\"><div style=\"height:2000px;background:rgb(255,0,0)\"></div><div style=\"height:2000px;background:rgb(0,128,0)\"></div></body>";
        // Shown where it can be without taking the screen: a window never shown draws no frame under xvfb, and a capture waits seconds for one.
        var launched = PageApp(_apps, page, 400, 300, 2);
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
        Assert.Equal([0, 128, 0], new ElectronReading.Image(pixels.Data).At(width / 2, height / 2));
    }

    [Fact]
    public async Task Shows_the_agent_the_part_of_a_right_to_left_page_that_overflows_to_the_left_that_a_scrolled_zoomed_window_shows_one_image_pixel_per_CSS_pixel_on_a_dense_display()
    {
        var images = new List<ModelImage>();
        var calls = 0;
        var model = new ScriptedModel(request =>
        {
            if (calls++ == 0)
            {
                return ModelResponses.Call("screenshot", new { });
            }

            // The image a tool result answered with, which the port sends in the user turn after it; not one the step opened with.
            images.AddRange(
                request
                    .Messages.Where(message =>
                        message.Content?.Contains("attached to the result of screenshot", StringComparison.Ordinal)
                        == true
                    )
                    .SelectMany(message => message.Images ?? [])
            );
            return ModelResponses.Done("passed", "Looked at the window.");
        });
        var page =
            "<html dir=\"rtl\"><body style=\"margin:0;width:3000px\"><div style=\"height:2000px;background:rgb(255,0,0)\"></div><div style=\"height:2000px;background:linear-gradient(to left, rgb(0,128,0) 400px, rgb(0,0,255) 400px)\"></div></body></html>";
        await using var app = await PublicApp.LaunchAsync(
            $$"""
            require('electron').Menu.setApplicationMenu(null);
            app.whenReady().then(() => new BrowserWindow({ show: {{s_shown}}, width: 400, height: 300 }).loadURL({{PublicApp.Literal(
                PublicApp.DataUrl(page)
            )}}));
            """,
            new Core.LaunchOptions
            {
                App = new Core.LaunchApp { LaunchArguments = ["--force-device-scale-factor=2"] },
                Agents = new Dictionary<string, AgentOptions> { ["default"] = new() { Model = model } },
            }
        );
        await app.App.OpenAsync();

        await app.ElectronApp.EvaluateAsync(
            "({ BrowserWindow }) => BrowserWindow.getAllWindows()[0]?.webContents.setZoomFactor(2)"
        );
        await DomReads.PollUntilAsync(
            () => app.ScreenEvaluateAsync<double>("() => devicePixelRatio"),
            ratio => ratio == 4
        );
        await app.ScreenEvaluateAsync<object>("() => scrollTo(0, 2500)");
        var width = await app.ScreenEvaluateAsync<int>("() => innerWidth");
        var height = await app.ScreenEvaluateAsync<int>("() => innerHeight");
        await app.Context.Agent.ActAsync("Look at the window");

        var image = Assert.Single(images);
        var decoded = new ElectronReading.Image(image.Data);
        Assert.Equal((width, height), (image.Width, image.Height));
        Assert.Equal([0, 128, 0], decoded.At(width / 2, height / 2));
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
                ElectronReading.Json<bool[]>(
                    await launched.App.EvaluateAsync(
                        "({ BrowserWindow }) => BrowserWindow.getAllWindows().map((window) => window.isVisible())",
                        null
                    )
                )!
            );
        async Task<int[]> Corner(AppWindow window)
        {
            var pixels = await PixelsAsync(window);
            return new ElectronReading.Image(pixels!.Data).At(0, 0);
        }

        var first = launched.Windows.Require();
        await ElectronReading.PollAsync(Hidden, "False", TimeSpan.FromSeconds(10));
        Assert.Equal(new[] { 0, 128, 0 }, await Corner(first));
        await launched.App.EvaluateAsync("() => void globalThis.openSecond()", null);
        await ElectronReading.PollAsync(
            () => Task.FromResult(launched.Windows.Open().Count),
            2,
            TimeSpan.FromSeconds(10)
        );
        await ElectronReading.PollAsync(Hidden, "False,False", TimeSpan.FromSeconds(10));
        Assert.Equal(new[] { 0, 0, 255 }, await Corner(launched.Windows.Open().First(window => window != first)));
    }

    [Fact]
    public async Task Captures_the_whole_page_one_image_pixel_per_CSS_pixel_on_a_dense_display_and_says_how_far_it_is_scrolled()
    {
        var page =
            "<body style=\"margin:0;overflow-x:hidden\"><div style=\"height:2000px;background:rgb(255,0,0)\"></div><div style=\"height:2000px;background:rgb(0,128,0)\"></div></body>";
        var launched = PageApp(_apps, page, 400, 300, 2);
        await launched.LaunchAsync();
        var window = launched.Windows.Require();
        await window.Page.EvaluateAsync<object>("() => scrollTo(0, 2500)");
        var pixels = await PixelsAsync(window, fullPage: true);
        Assert.Equal(
            (4000, 1.0, 0.0, 2500.0),
            (pixels!.Height, pixels.Scale, pixels.Scroll!.Value.X, pixels.Scroll.Value.Y)
        );
        var image = new ElectronReading.Image(pixels.Data);
        Assert.Equal([255, 0, 0], image.At(0, 10));
        Assert.Equal([0, 128, 0], image.At(0, 3990));
        // The capture paints past the viewport without moving it.
        Assert.Equal(2500, await window.Page.EvaluateAsync<double>("() => scrollY"));
    }
}
