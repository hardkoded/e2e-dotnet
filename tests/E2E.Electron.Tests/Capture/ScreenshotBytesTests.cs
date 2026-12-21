// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Electron.Cdp;
using E2E.Electron.InPage;
using E2E.Electron.Tests.Support;
using E2E.Engine;
using ElectronCapture = E2E.Electron.Capture;

namespace E2E.Electron.Tests.Capture;

/// <summary>Ported from <c>describe('screenshotBytes')</c> in upstream's <c>packages/electron/tests/unit/capture.test.ts</c>.</summary>
public sealed class ScreenshotBytesTests
{
    /// <summary>What the window's protocol session answers each command with: a document with nothing to mask, masks that stay placed, and an empty image.</summary>
    private static JsonNode Answer(string method) =>
        method switch
        {
            "DOMSnapshot.captureSnapshot" => JsonNode.Parse(
                """{"documents":[{"nodes":{},"layout":{"nodeIndex":[]}}],"strings":[]}"""
            )!,
            "Page.getFrameTree" => JsonNode.Parse("""{"frameTree":{"frame":{"id":"F"}}}""")!,
            "Page.createIsolatedWorld" => JsonNode.Parse("""{"executionContextId":1}""")!,
            "Page.getLayoutMetrics" => JsonNode.Parse(
                """{"cssContentSize":{"width":400,"height":800},"cssVisualViewport":{"pageX":0,"pageY":0,"zoom":1}}"""
            )!,
            "Runtime.evaluate" => JsonNode.Parse("""{"result":{"value":{"count":0,"boxes":"","placed":true}}}""")!,
            "Page.captureScreenshot" => JsonNode.Parse("""{"data":""}""")!,
            _ => new JsonObject(),
        };

    /// <summary>A window whose protocol session answers at once, and runs <paramref name="onCapture"/> on its page as the screenshot is taken. The <paramref name="refused"/> commands fail.</summary>
    private static AppWindow WindowWith(
        Action<PageTarget> onCapture,
        bool emulatesTouch = false,
        List<string>? methods = null,
        IReadOnlyList<string>? refused = null
    )
    {
        PageTarget? page = null;
        page = new PageTarget(
            "1",
            AnsweringSession.Create(method =>
            {
                methods?.Add(method);
                if (refused?.Contains(method) == true)
                {
                    throw new Exception("Internal error");
                }

                if (method == "Page.captureScreenshot")
                {
                    onCapture(page!);
                }

                return Answer(method);
            }),
            "file:///1.html",
            null,
            null,
            emulatesTouch
        );
        page.EvaluateHook = (function, _) =>
            Task.FromResult<object?>(
                function switch
                {
                    NodeOps.ViewportSize => new E2E.Electron.Size { Width = 400, Height = 300 },
                    Masks.PixelRatio => 1d,
                    _ => new MaskState
                    {
                        Count = 0,
                        Boxes = "",
                        Placed = true,
                    },
                }
            );
        return new AppWindow(page, 1);
    }

    [Fact]
    public async Task Withholds_the_screenshot_when_a_window_leaves_the_app_during_capture()
    {
        var left = false;
        var window = WindowWith(_ => left = true);

        var denied = await Assert.ThrowsAsync<ConfigurationException>(() =>
            ElectronCapture.ScreenshotBytesAsync(new DevTools(), window, () => left ? "the window left the app" : null)
        );

        Assert.Equal("POLICY_DENIED", denied.Code);
        Assert.Equal("the window left the app", denied.Message);
    }

    [Fact]
    public async Task Withholds_the_screenshot_when_a_window_loads_another_document_during_capture()
    {
        var window = WindowWith(page => page.DocumentChanged());

        var denied = await Assert.ThrowsAsync<ConfigurationException>(() =>
            ElectronCapture.ScreenshotBytesAsync(new DevTools(), window, () => null)
        );

        Assert.Equal("POLICY_DENIED", denied.Code);
        Assert.Equal(
            "the window loaded another document while the screenshot was taken, so the screenshot is withheld",
            denied.Message
        );
    }

    [Fact]
    public async Task Re_applies_touch_emulation_after_a_full_page_screenshot_when_touchscreen_emulation_is_enabled()
    {
        var fullPageMethods = new List<string>();
        var touchWindow = WindowWith(_ => { }, emulatesTouch: true, methods: fullPageMethods);
        await ElectronCapture.ScreenshotBytesAsync(
            new DevTools(),
            touchWindow,
            () => null,
            new EngineScreenshotOptions(FullPage: true)
        );
        Assert.True(
            fullPageMethods.LastIndexOf("Emulation.setTouchEmulationEnabled")
                > fullPageMethods.IndexOf("Page.captureScreenshot")
        );

        var viewportMethods = new List<string>();
        var viewportWindow = WindowWith(_ => { }, emulatesTouch: true, methods: viewportMethods);
        await ElectronCapture.ScreenshotBytesAsync(new DevTools(), viewportWindow, () => null);
        Assert.DoesNotContain("Emulation.setTouchEmulationEnabled", viewportMethods);

        var mouseMethods = new List<string>();
        var mouseWindow = WindowWith(_ => { }, emulatesTouch: false, methods: mouseMethods);
        await ElectronCapture.ScreenshotBytesAsync(
            new DevTools(),
            mouseWindow,
            () => null,
            new EngineScreenshotOptions(FullPage: true)
        );
        Assert.DoesNotContain("Emulation.setTouchEmulationEnabled", mouseMethods);
    }

    [Fact]
    public async Task Keeps_a_full_page_screenshot_when_the_window_then_refuses_to_emulate_a_touchscreen_and_fails_the_window_closed()
    {
        var refusing = WindowWith(_ => { }, emulatesTouch: true, refused: ["Emulation.setTouchEmulationEnabled"]);
        await ElectronCapture.ScreenshotBytesAsync(
            new DevTools(),
            refusing,
            () => null,
            new EngineScreenshotOptions(FullPage: true)
        );
        Assert.NotNull(refusing.Page.TouchEmulationError);
        Assert.Equal("ENGINE_FAILURE", refusing.Page.TouchEmulationError.Code);
        Assert.Contains(
            "touchscreen emulation failed",
            refusing.Page.TouchEmulationError.Message,
            StringComparison.Ordinal
        );

        var failing = WindowWith(
            _ => { },
            emulatesTouch: true,
            refused: ["Page.captureScreenshot", "Emulation.setTouchEmulationEnabled"]
        );
        var error = await Assert.ThrowsAsync<ProtocolError>(() =>
            ElectronCapture.ScreenshotBytesAsync(
                new DevTools(),
                failing,
                () => null,
                new EngineScreenshotOptions(FullPage: true)
            )
        );
        Assert.Contains("Page.captureScreenshot: Internal error", error.Message, StringComparison.Ordinal);
    }
}
