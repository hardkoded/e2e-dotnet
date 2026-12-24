// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Text.Json;
using E2E.Engine;
using Microsoft.Playwright;

namespace E2E.Tests.ScreenshotCaret;

/// <summary>
/// A screenshot must not edit the form elements a server-rendered app hydrates (upstream
/// <c>screenshot-caret.test.ts</c>). Upstream spies on <c>page.screenshot</c> to run a sample at the moment the capture
/// is taken; the port runs it through the <c>capture</c> seam of <c>WebObserve.CapturePixelsAsync</c> in its place.
/// </summary>
[Collection(BrowserCollection.Name)]
public sealed class ScreenshotCaretTests
{
    private const int Width = 320;
    private const int Height = 200;

    private static readonly string[] Editables = ["plain", "notes", "secret", "editor", "shadowed", "nested", "framed"];

    private static readonly string[] PageFields = ["plain", "notes", "secret", "editor", "leaf"];

    private const string FixtureRoots = """
        () => {
          const tracker = globalThis[Symbol.for('e2e.closedShadowRoots')];
          const closed = tracker?.get(document.getElementById('caret-host'));
          if (closed === undefined) throw new Error('the fixture closed root was not recorded');
          return [document, closed, closed.getElementById('inner-host').shadowRoot];
        }
        """;

    private static readonly string SampleScript = $$"""
        (() => {
          const roots = ({{FixtureRoots}})();
          const colors = {};
          for (const id of ['plain', 'notes', 'secret', 'editor', 'leaf']) colors[id] = getComputedStyle(roots[0].getElementById(id)).caretColor;
          colors.shadowed = getComputedStyle(roots[1].getElementById('shadowed')).caretColor;
          colors.nested = getComputedStyle(roots[2].getElementById('nested')).caretColor;
          return { colors, adopted: roots.map((root) => root.adoptedStyleSheets.length) };
        })()
        """;

    private const string WatchStyleWrites = """
        () => {
          const into = [];
          window.styleMutations = into;
          new MutationObserver((records) => {
            for (const record of records) {
              if (record.type === 'attributes' && record.attributeName === 'style') into.push(record.target.id);
            }
          }).observe(document.documentElement, { subtree: true, attributes: true, attributeFilter: ['style'] });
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
            ["shadowed"] = "rgb(255, 0, 0)",
            ["nested"] = "rgb(0, 0, 0)",
            ["framed"] = "rgb(0, 0, 0)",
            ["leaf"] = "rgb(255, 0, 0)",
        };

    private static SortedDictionary<string, string> Hidden(string id)
    {
        var colors = Visible();
        colors[id] = "rgba(0, 0, 0, 0)";
        return colors;
    }

    private static int RootOf(string editable) =>
        editable switch
        {
            "shadowed" => 1,
            "nested" => 2,
            "framed" => 3,
            _ => 0,
        };

    public static TheoryData<string> EditableIds => new(Editables);

    private static IFrame FixtureFrame(IPage page) =>
        page.Frames.FirstOrDefault(candidate => candidate != page.MainFrame)
        ?? throw new InvalidOperationException("the fixture iframe is missing");

    private static async Task<Sample> SampleAsync(IPage page)
    {
        var main = await page.EvaluateAsync<JsonElement>(SampleScript);
        var colors = new SortedDictionary<string, string>();
        foreach (var color in main.GetProperty("colors").EnumerateObject().Where(property => property.Name != "$id"))
        {
            colors[color.Name] = color.Value.GetString()!;
        }

        var frame = FixtureFrame(page);
        colors["framed"] = await frame.EvaluateAsync<string>(
            "() => getComputedStyle(document.getElementById('framed')).caretColor"
        );
        var framedAdopted = await frame.EvaluateAsync<int>("() => document.adoptedStyleSheets.length");
        var adopted = main.GetProperty("adopted")
            .EnumerateArray()
            .Select(count => count.GetInt32())
            .Append(framedAdopted)
            .ToArray();
        return new Sample(colors, adopted);
    }

    /// <summary>Focuses one fixture editable, inside whichever root or frame holds it.</summary>
    private static async Task FocusAsync(IPage page, string editable)
    {
        if (editable == "framed")
        {
            await FixtureFrame(page).EvaluateAsync("() => document.getElementById('framed').focus()");
            return;
        }

        await page.EvaluateAsync(
            $$"""
            (() => {
              const roots = ({{FixtureRoots}})();
              const holder = roots.find((root) => root.getElementById({{JsonSerializer.Serialize(editable)}}) !== null);
              holder.getElementById({{JsonSerializer.Serialize(editable)}}).focus();
            })()
            """
        );
    }

    /// <summary>Records every <c>style</c> attribute write in the page and its iframe.</summary>
    private static async Task<Func<Task<string[]>>> WatchStyleWritesAsync(IPage page)
    {
        await page.EvaluateAsync(WatchStyleWrites);
        await FixtureFrame(page).EvaluateAsync(WatchStyleWrites);
        return async () =>
            [
                .. await page.EvaluateAsync<string[]>("() => window.styleMutations"),
                .. await FixtureFrame(page).EvaluateAsync<string[]>("() => window.styleMutations"),
            ];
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

    /// <summary>Upstream's <c>capturePixels</c>, with <paramref name="record"/> run at the moment the capture is taken.</summary>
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

    [Theory]
    [MemberData(nameof(EditableIds))]
    public async Task hides_the_caret_of_a_focused_editable_and_restores_its_root_afterwards(string editable)
    {
        using var site = await FixtureApp.StartAsync();
        var (session, page) = await OpenAsync(site.Url + "caret");
        await using var _ = session;
        await FocusAsync(page, editable);
        var styleWrites = await WatchStyleWritesAsync(page);
        var before = await SampleAsync(page);
        Assert.Equal(Visible(), before.Colors);
        Assert.Equal([0, 0, 0, 0], before.Adopted);
        var during = new List<Sample>();

        var capture = await CapturePixelsAsync(page, async () => during.Add(await SampleAsync(page)));

        // The PNG's IHDR width: one image pixel per CSS pixel.
        Assert.Equal(Width, BinaryPrimitives.ReadInt32BigEndian(capture.Pixels.Png.AsSpan(16, 4)));
        Assert.True(capture.MaskedRegionCount > 0);
        Assert.True(capture.MaskingProven);
        Assert.Empty(await styleWrites());
        var adopted = new int[4];
        adopted[RootOf(editable)] = 1;
        var only = Assert.Single(during);
        Assert.Equal(Hidden(editable), only.Colors);
        Assert.Equal(adopted, only.Adopted);
        Assert.True((await SampleAsync(page)).SameAs(before));
    }

    [Fact]
    public async Task adopts_no_stylesheet_when_no_editable_is_focused()
    {
        using var site = await FixtureApp.StartAsync();
        var (session, page) = await OpenAsync(site.Url + "caret");
        await using var _ = session;
        var styleWrites = await WatchStyleWritesAsync(page);
        var during = new List<Sample>();

        await CapturePixelsAsync(page, async () => during.Add(await SampleAsync(page)));

        var only = Assert.Single(during);
        Assert.Equal(Visible(), only.Colors);
        Assert.Equal([0, 0, 0, 0], only.Adopted);
        Assert.Empty(await styleWrites());
        var after = await SampleAsync(page);
        Assert.Equal(Visible(), after.Colors);
        Assert.Equal([0, 0, 0, 0], after.Adopted);
    }

    [Fact]
    public async Task hides_the_caret_of_an_editable_focused_while_the_capture_runs_and_stops_following_focus_afterwards()
    {
        using var site = await FixtureApp.StartAsync();
        var (session, page) = await OpenAsync(site.Url + "caret");
        await using var _ = session;
        await FocusAsync(page, "plain");
        var during = new List<Sample>();

        await CapturePixelsAsync(page, async () =>
        {
            await FocusAsync(page, "nested");
            during.Add(await SampleAsync(page));
        });

        var only = Assert.Single(during);
        Assert.Equal(Hidden("nested"), only.Colors);
        Assert.Equal([1, 0, 1, 0], only.Adopted);
        await FocusAsync(page, "shadowed");
        var after = await SampleAsync(page);
        Assert.Equal(Visible(), after.Colors);
        Assert.Equal([0, 0, 0, 0], after.Adopted);
    }

    [Fact]
    public async Task hides_the_caret_of_focus_that_moves_within_a_closed_shadow_root_during_the_capture()
    {
        using var site = await FixtureApp.StartAsync();
        var (session, page) = await OpenAsync(site.Url + "caret");
        await using var _ = session;
        await FocusAsync(page, "shadowed");
        var during = new List<Sample>();

        await CapturePixelsAsync(page, async () =>
        {
            // Focus moving inside the closed root sends no focusin past its host.
            await FocusAsync(page, "nested");
            during.Add(await SampleAsync(page));
        });

        var only = Assert.Single(during);
        Assert.Equal(Hidden("nested"), only.Colors);
        Assert.Equal([0, 1, 1, 0], only.Adopted);
        await FocusAsync(page, "shadowed");
        await FocusAsync(page, "nested");
        var after = await SampleAsync(page);
        Assert.Equal(Visible(), after.Colors);
        Assert.Equal([0, 0, 0, 0], after.Adopted);
    }

    [Fact]
    public async Task hides_the_caret_inside_a_nested_contenteditable_that_sets_its_own_caret_color()
    {
        using var site = await FixtureApp.StartAsync();
        var (session, page) = await OpenAsync(site.Url + "caret");
        await using var _ = session;
        await page.EvaluateAsync(
            """
            () => {
              const leaf = document.getElementById('leaf');
              document.getElementById('outer').focus();
              getSelection().collapse(leaf.firstChild, 1);
            }
            """
        );
        Assert.Equal("outer", await page.EvaluateAsync<string>("() => document.activeElement?.id"));
        var before = await SampleAsync(page);
        Assert.Equal(Visible(), before.Colors);
        Assert.Equal([0, 0, 0, 0], before.Adopted);
        var during = new List<Sample>();

        await CapturePixelsAsync(page, async () => during.Add(await SampleAsync(page)));

        var only = Assert.Single(during);
        Assert.Equal(Hidden("leaf"), only.Colors);
        Assert.Equal([1, 0, 0, 0], only.Adopted);
        Assert.True((await SampleAsync(page)).SameAs(before));
    }

    [Fact]
    public async Task restores_every_root_when_the_screenshot_fails()
    {
        using var site = await FixtureApp.StartAsync();
        var (session, page) = await OpenAsync(site.Url + "caret");
        await using var _ = session;
        await FocusAsync(page, "shadowed");
        var before = await SampleAsync(page);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            WebObserve.CapturePixelsAsync(
                page,
                new OperationBudget(TimeSpan.FromSeconds(5), "observe", CancellationToken.None),
                new ViewportSize { Width = Width, Height = Height },
                capture: (_, _) => Task.FromException<byte[]>(new InvalidOperationException("capture failed"))
            )
        );

        Assert.Equal("capture failed", error.Message);
        Assert.True((await SampleAsync(page)).SameAs(before));
    }

    [Fact]
    public async Task hides_the_caret_on_a_page_whose_style_src_policy_blocks_style_elements()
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

        Assert.Equal(["rgba(0, 0, 0, 0)"], during);
        Assert.Equal("rgb(0, 0, 0)", await CaretColor());
        Assert.Equal(0, await page.EvaluateAsync<int>("() => document.adoptedStyleSheets.length"));
    }
}
