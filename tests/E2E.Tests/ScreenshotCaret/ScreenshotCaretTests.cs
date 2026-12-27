// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Text.Json;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.ScreenshotCaret;

/// <summary>
/// A screenshot must not edit the form elements a server-rendered app hydrates (upstream <c>screenshot-caret.test.ts</c>). Upstream
/// spies on the page's capture to run a sample at the moment the screenshot is taken; the port runs it through the <c>capture</c>
/// seam of <c>WebObserve.CapturePixelsAsync</c> instead. The caret colors are read in the engine's world, where upstream's
/// <c>cdp.callFunction</c> runs and where the closed-root record lives on Chromium (e2e-inc/e2e#3954).
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ScreenshotCaretTests
{
    private const int Width = 320;
    private const int Height = 200;
    private const string Hidden = "rgba(0, 0, 0, 0)";

    private static readonly string[] Ids =
    [
        "plain",
        "notes",
        "secret",
        "editor",
        "leaf",
        "shadowed",
        "nested",
        "framed",
    ];

    private const string CaretColors = """
        () => {
          const tracked = globalThis[Symbol.for('e2e.closedShadowRoots')];
          const closed = tracked.get(document.getElementById('caret-host'));
          if (closed === undefined) throw new Error('the fixture closed root was not recorded');
          const nested = closed.getElementById('inner-host').shadowRoot;
          const framed = document.querySelector('iframe').contentDocument;
          const colorIn = (root, id) => getComputedStyle(root.getElementById(id)).caretColor;
          return {
            colors: {
              ...Object.fromEntries(['plain', 'notes', 'secret', 'editor', 'leaf'].map((id) => [id, colorIn(document, id)])),
              shadowed: colorIn(closed, 'shadowed'),
              nested: colorIn(nested, 'nested'),
              framed: colorIn(framed, 'framed'),
            },
            adopted: [document, closed, nested, framed].map((root) => root.adoptedStyleSheets.length),
          };
        }
        """;

    /// <summary>The caret color of every field, and the sheets the main document, closed root, nested root and iframe hold.</summary>
    private sealed record Sample(SortedDictionary<string, string> Colors, int[] Adopted)
    {
        public bool SameAs(Sample other) => Colors.SequenceEqual(other.Colors) && Adopted.SequenceEqual(other.Adopted);
    }

    private static SortedDictionary<string, string> Visible() =>
        new()
        {
            ["plain"] = "rgb(0, 0, 0)",
            ["notes"] = "rgb(0, 0, 0)",
            ["secret"] = "rgb(0, 0, 0)",
            ["editor"] = "rgb(0, 0, 0)",
            ["leaf"] = "rgb(255, 0, 0)",
            ["shadowed"] = "rgb(255, 0, 0)",
            ["nested"] = "rgb(0, 0, 0)",
            ["framed"] = "rgb(0, 0, 0)",
        };

    private static SortedDictionary<string, string> AllHidden()
    {
        var colors = new SortedDictionary<string, string>();
        foreach (var id in Ids)
        {
            colors[id] = Hidden;
        }

        return colors;
    }

    private static async Task<Sample> CaretColorsAsync(IPage page)
    {
        var sample = await PageWorld.FrameEvaluateAsync<JsonElement>(page.MainFrame, CaretColors);
        var colors = new SortedDictionary<string, string>();
        foreach (var color in sample.GetProperty("colors").EnumerateObject())
        {
            colors[color.Name] = color.Value.GetString()!;
        }

        var adopted = sample.GetProperty("adopted").EnumerateArray().Select(count => count.GetInt32()).ToArray();
        return new Sample(colors, adopted);
    }

    private static async Task<(IEngineSession Session, IPage Page)> OpenAsync(string url)
    {
        var session = await new WebEngineAdapter(new WebEngineOptions()).StartAsync(
            new EngineStartOptions { BaseUrl = url, ActionTimeout = TimeSpan.FromSeconds(30) },
            CancellationToken.None
        );
        try
        {
            await session.OpenAsync(url, CancellationToken.None);
            var page = WebEngineAdapter.SurfaceOf(session)!.Page();
            await page.SetViewportSizeAsync(Width, Height);
            return (session, page);
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }
    }

    /// <summary>Upstream's capture of one screenshot, with <paramref name="record"/> run at the moment the capture is taken.</summary>
    private static Task<PixelCapture> CapturePixelsAsync(IPage page, Func<Task>? record = null) =>
        WebObserve.CapturePixelsAsync(
            page,
            new OperationBudget(TimeSpan.FromSeconds(5), "observe", CancellationToken.None),
            new ViewportSize { Width = Width, Height = Height },
            capture: async (target, options) =>
            {
                if (record is not null)
                {
                    await record();
                }

                return await target.ScreenshotAsync(options);
            }
        );

    [Fact]
    public async Task Hides_the_caret_in_the_page_its_shadow_roots_and_its_frames_during_a_screenshot_and_restores_each_after()
    {
        using var site = await FixtureApp.StartAsync();
        var (session, page) = await OpenAsync(site.Url + "caret");
        await using var _ = session;
        var before = await CaretColorsAsync(page);
        Assert.Equal(Visible(), before.Colors);
        Assert.Equal([0, 0, 0, 0], before.Adopted);
        Sample? during = null;

        var capture = await CapturePixelsAsync(page, async () => during = await CaretColorsAsync(page));

        Assert.Equal(Width, BinaryPrimitives.ReadInt32BigEndian(capture.Pixels.Png.AsSpan(16, 4)));
        Assert.True(capture.MaskedRegionCount > 0);
        Assert.True(capture.MaskingProven);
        Assert.Equal(AllHidden(), during?.Colors);
        Assert.True((await CaretColorsAsync(page)).SameAs(before));
    }

    [Fact]
    public async Task Restores_the_caret_everywhere_when_the_screenshot_fails()
    {
        using var site = await FixtureApp.StartAsync();
        var (session, page) = await OpenAsync(site.Url + "caret");
        await using var _ = session;
        var before = await CaretColorsAsync(page);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            WebObserve.CapturePixelsAsync(
                page,
                new OperationBudget(TimeSpan.FromSeconds(5), "observe", CancellationToken.None),
                new ViewportSize { Width = Width, Height = Height },
                capture: (_, _) => Task.FromException<byte[]>(new InvalidOperationException("capture failed"))
            )
        );

        Assert.Equal("capture failed", error.Message);
        Assert.True((await CaretColorsAsync(page)).SameAs(before));
    }

    [Fact]
    public async Task Hides_the_caret_on_a_page_whose_style_src_policy_blocks_style_elements()
    {
        using var site = await FixtureApp.StartAsync();
        var (session, page) = await OpenAsync(site.Url + "caret-csp");
        await using var _ = session;
        Task<string> CaretColor() =>
            page.EvaluateAsync<string>("() => getComputedStyle(document.getElementById('plain')).caretColor");
        // The policy is real: a style element does not apply.
        Assert.Equal(
            "rgb(0, 0, 0)",
            await page.EvaluateAsync<string>(
                """
                () => {
                  const style = document.createElement('style');
                  style.textContent = 'input { caret-color: transparent !important; }';
                  document.head.append(style);
                  return getComputedStyle(document.getElementById('plain')).caretColor;
                }
                """
            )
        );
        await page.FocusAsync("#plain");
        var during = new List<string>();

        await CapturePixelsAsync(page, async () => during.Add(await CaretColor()));

        Assert.Equal([Hidden], during);
        Assert.Equal("rgb(0, 0, 0)", await CaretColor());
        Assert.Equal(0, await page.EvaluateAsync<int>("() => document.adoptedStyleSheets.length"));
    }
}
