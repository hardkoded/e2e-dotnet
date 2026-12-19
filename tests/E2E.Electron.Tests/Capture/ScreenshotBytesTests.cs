// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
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

    /// <summary>A window whose protocol session answers at once, and runs <paramref name="onCapture"/> on its page as the screenshot is taken.</summary>
    private static AppWindow WindowWith(Action<PageTarget> onCapture)
    {
        PageTarget? page = null;
        page = new PageTarget(
            "1",
            AnsweringSession.Create(method =>
            {
                if (method == "Page.captureScreenshot")
                {
                    onCapture(page!);
                }

                return Answer(method);
            }),
            "file:///1.html"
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
}
