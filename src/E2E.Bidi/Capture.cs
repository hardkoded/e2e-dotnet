// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.CompilerServices;
using E2E.Engine;
using WebDriverBiDi;
using WebDriverBiDi.BrowsingContext;

namespace E2E.Bidi;

/// <summary>
/// Pixels: screenshots of the viewport or the whole page with every password field painted over, in the tab's document and in each of its
/// frames', as <c>@e2e-dev/electron</c> paints them. A capture whose masks did not hold (a navigation under it, a field that appeared or
/// moved) is withheld. Port of upstream's <c>packages/bidi/src/capture.ts</c>. .NET-only holder name: C# has no free functions.
/// </summary>
internal static class Capture
{
    /// <summary>One capture of a tab at a time: the masks are the page's, and a second capture would take the first one's away. Upstream's <c>captures</c>.</summary>
    private static readonly ConditionalWeakTable<Tab, Turns> s_captures = new();

    /// <summary>
    /// Adds the pixels of the viewport, or with <paramref name="fullPage"/> of the whole page, to an observation, or leaves them out when they
    /// are withheld. Upstream's <c>withPixels</c>.
    /// </summary>
    public static async Task<EngineSnapshot> WithPixelsAsync(
        Tab tab,
        EngineSnapshot snapshot,
        bool fullPage,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(tab);
        ArgumentNullException.ThrowIfNull(snapshot);
        var capture = await MaskedCaptureAsync(
                tab,
                fullPage ? new EngineScreenshotOptions(true) : null,
                cancellationToken
            )
            .ConfigureAwait(false);
        if (capture.Withheld is not null)
        {
            return snapshot with { MaskedRegionCount = capture.Masked };
        }

        var shot = capture.Shot!;

        // .NET-only: the contract's pixels carry the image size and its scale, where upstream's carry the width in logical units.
        var size = Pixels.ReadPngSize(shot.Image)
            ?? throw new InvalidOperationException("the tab capture is not a PNG");
        var pixels = new ObservationPixels(
            shot.Image,
            "image/png",
            size.Width,
            size.Height,
            shot.LogicalWidth > 0 ? size.Width / shot.LogicalWidth : 1,
            shot.Scroll
        );
        return snapshot with { Pixels = pixels, MaskedRegionCount = capture.Masked };
    }

    /// <summary>
    /// <c>artifacts.screenshot</c>: the viewport, or the whole page the region asks for, with its masks painted over, as PNG bytes the harness
    /// writes. Refused with <c>POLICY_DENIED</c> when the capture is withheld. Upstream's <c>screenshotPng</c>.
    /// </summary>
    public static async Task<byte[]> ScreenshotPngAsync(
        Tab tab,
        EngineScreenshotOptions? region = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(tab);
        var capture = await MaskedCaptureAsync(tab, region, cancellationToken).ConfigureAwait(false);
        return capture.Withheld is not null
            ? throw new ConfigurationException("POLICY_DENIED", capture.Withheld)
            : capture.Shot!.Image;
    }

    /// <summary>Every browsing context of the tab: its own and each frame's, nested ones too. Upstream's <c>documentsOf</c>.</summary>
    private static async Task<List<string>> DocumentsOfAsync(Tab tab, CancellationToken cancellationToken)
    {
        var tree = await tab
            .Driver.BrowsingContext.GetTreeAsync(
                new GetTreeCommandParameters { RootBrowsingContextId = tab.Context },
                null,
                cancellationToken
            )
            .ConfigureAwait(false);
        List<string> found = [];
        foreach (var info in tree.ContextTree)
        {
            Walk(info, found);
        }

        return found;
    }

    private static void Walk(BrowsingContextInfo info, List<string> found)
    {
        found.Add(info.BrowsingContextId);
        foreach (var child in info.Children ?? [])
        {
            Walk(child, found);
        }
    }

    private static Task<MaskedCapture> MaskedCaptureAsync(
        Tab tab,
        EngineScreenshotOptions? region,
        CancellationToken cancellationToken
    )
    {
        var turns = s_captures.GetOrCreateValue(tab);
        lock (turns)
        {
            var turn = turns
                .Last.ContinueWith(
                    _ => CaptureUnderMasksAsync(tab, region, cancellationToken),
                    CancellationToken.None,
                    TaskContinuationOptions.None,
                    TaskScheduler.Default
                )
                .Unwrap();
            turns.Last = turn.ContinueWith(
                static _ => { },
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default
            );
            return turn;
        }
    }

    private static async Task<MaskedCapture> CaptureUnderMasksAsync(
        Tab tab,
        EngineScreenshotOptions? region,
        CancellationToken cancellationToken
    )
    {
        var documents = await DocumentsOfAsync(tab, cancellationToken).ConfigureAwait(false);
        List<MaskState> placed = [];

        // Frames that took no masks: harmless only when they are gone by the time the pixels are taken.
        HashSet<string> unmasked = new(StringComparer.Ordinal);
        Shot shot;
        List<string>? frames;
        MaskState?[] after = [];
        Task<MaskState[]>? placing = null;
        try
        {
            placing = Task.WhenAll(
                documents.Select(async context =>
                {
                    var state = await QuietlyAsync(
                            () =>
                                PageLib.PageCallAsync<MaskState>(
                                    tab.Driver,
                                    context,
                                    "placeMasks",
                                    [ReadNode.SecureFieldSelector],
                                    cancellationToken
                                ),
                            cancellationToken
                        )
                        .ConfigureAwait(false);
                    if (state is null)
                    {
                        lock (unmasked)
                        {
                            unmasked.Add(context);
                        }

                        state = new MaskState
                        {
                            Count = 0,
                            Boxes = "",
                            Placed = context != tab.Context,
                        };
                    }

                    return state;
                })
            );
            var metricsTask = tab.CallAsync<PageMetrics>("metrics", [], cancellationToken);
            await Task.WhenAll(placing, metricsTask).ConfigureAwait(false);
            placed = [.. placing.Result];
            var metrics = metricsTask.Result!;
            shot = region is not ({ FullPage: true } or { Clip: not null })
                ? await CaptureViewportAsync(tab, metrics, cancellationToken).ConfigureAwait(false)
                : await CapturePageAsync(tab, region, metrics, cancellationToken).ConfigureAwait(false);
            frames = await QuietlyAsync(
                    async () => await DocumentsOfAsync(tab, cancellationToken).ConfigureAwait(false),
                    cancellationToken
                )
                .ConfigureAwait(false);
        }
        finally
        {
            // Wait for every in-flight placeMasks call to settle so a failed metrics read cannot remove masks before a late frame places one.
            await SettleAsync(placing).ConfigureAwait(false);

            // The masks never outlive the capture, whatever became of it, and a caller that stopped waiting does not keep them on the page.
            after = await Task.WhenAll(
                    documents.Select(context =>
                        QuietlyAsync(
                            () => RemoveMasksAsync(tab, context, CancellationToken.None),
                            CancellationToken.None
                        )
                    )
                )
                .ConfigureAwait(false);
        }

        var masked = placed.Sum(state => state.Count);
        if (placed.Exists(state => !state.Placed))
        {
            return Withheld(
                masked,
                "a mask did not cover the password field it was placed over, so the screenshot is withheld"
            );
        }

        if (frames is null)
        {
            return Withheld(masked, "the tab's frames could not be read after the screenshot, so it is withheld");
        }

        if (frames.Exists(unmasked.Contains))
        {
            return Withheld(
                masked,
                "a frame that could not be masked was still on the page, so the screenshot is withheld"
            );
        }

        var appeared = frames.Where(frame => !documents.Contains(frame)).ToList();
        if (appeared.Count > 0)
        {
            // A frame that appeared during the capture had no masks: its pixels are safe only when it has no password field.
            var checkedFrames = await Task.WhenAll(
                    appeared.Select(context =>
                        QuietlyAsync(() => RemoveMasksAsync(tab, context, cancellationToken), cancellationToken)
                    )
                )
                .ConfigureAwait(false);
            if (checkedFrames.Any(fields => fields is null || fields.Count > 0))
            {
                return Withheld(
                    masked,
                    "a frame appeared while the screenshot was taken, with no mask on it, so the screenshot is withheld"
                );
            }
        }

        for (var index = 0; index < documents.Count; index += 1)
        {
            var before = placed[index];
            var now = after[index];
            if (now is null)
            {
                if (before.Count > 0)
                {
                    return Withheld(
                        masked,
                        "a document with a masked password field could not be read after the screenshot, so it is withheld"
                    );
                }

                // A document still on the page that cannot be read may be another one, loaded under the capture with no masks.
                if (frames.Contains(documents[index]))
                {
                    return Withheld(
                        masked,
                        "a document on the page could not be read after the screenshot, so it is withheld"
                    );
                }

                continue;
            }

            // Lost masks mean another document was loaded under the capture, whether or not the first one had a password field.
            if (!now.Placed)
            {
                return Withheld(
                    masked,
                    "the masks did not last through the screenshot (the page loaded another document, or removed them), so the screenshot is withheld"
                );
            }

            if (now.Count > before.Count)
            {
                return Withheld(
                    masked,
                    "a password field appeared while the screenshot was taken, after its masks were placed, so the screenshot is withheld"
                );
            }

            if (now.Boxes != before.Boxes)
            {
                return Withheld(
                    masked,
                    "a password field moved while the screenshot was taken, out from under its mask, so the screenshot is withheld"
                );
            }
        }

        return new MaskedCapture(masked, shot, null);
    }

    /// <summary>Waits for <paramref name="work"/> to end, however it ends: the failure is the caller's to see elsewhere. .NET-only.</summary>
    private static async Task SettleAsync(Task? work)
    {
        if (work is null)
        {
            return;
        }

        try
        {
            await work.ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Only the wait matters here; the same failure surfaces from the capture itself.
        catch (Exception)
#pragma warning restore CA1031
        {
            // Settled.
        }
    }

    private static MaskedCapture Withheld(int masked, string reason) => new(masked, null, reason);

    private static Task<MaskState?> RemoveMasksAsync(Tab tab, string context, CancellationToken cancellationToken) =>
        PageLib.PageCallAsync<MaskState>(
            tab.Driver,
            context,
            "removeMasks",
            [ReadNode.SecureFieldSelector],
            cancellationToken
        );

    /// <summary>
    /// What <paramref name="work"/> answers, or null when it fails: upstream's <c>.catch(() =&gt; undefined)</c>. .NET-only: a cancel of
    /// <paramref name="cancellationToken"/> still surfaces as a cancel.
    /// </summary>
    private static async Task<T?> QuietlyAsync<T>(Func<Task<T?>> work, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            return await work().ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Upstream's catch takes any failure: what the page could not say is unknown.
        catch (Exception cause)
            when (cause is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    private static async Task<Shot> CaptureViewportAsync(
        Tab tab,
        PageMetrics metrics,
        CancellationToken cancellationToken
    )
    {
        var answer = await tab
            .Driver.BrowsingContext.CaptureScreenshotAsync(
                new CaptureScreenshotCommandParameters(tab.Context)
                {
                    Origin = ScreenshotOrigin.Viewport,
                    Format = new ImageFormat { Type = "image/png" },
                },
                null,
                cancellationToken
            )
            .ConfigureAwait(false);
        return new Shot(Convert.FromBase64String(answer.Data), metrics.Width, null);
    }

    /// <summary>The whole page, cut to the region's clip. Upstream's <c>capturePage</c>.</summary>
    private static async Task<Shot> CapturePageAsync(
        Tab tab,
        EngineScreenshotOptions region,
        PageMetrics metrics,
        CancellationToken cancellationToken
    )
    {
        var whole = new BoundingBox(0, 0, Math.Ceiling(metrics.PageWidth), Math.Ceiling(metrics.PageHeight));
        var kept = whole;
        if (region.Clip is { } clip)
        {
            var inside = Overlap(clip, whole);
            if (inside is null)
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"screenshot clip {{ x: {clip.X}, y: {clip.Y}, width: {clip.Width}, height: {clip.Height} }} is outside the page ({whole.Width}x{whole.Height})"
                    )
                );
            }

            kept = inside;
        }

        var answer = await tab
            .Driver.BrowsingContext.CaptureScreenshotAsync(
                new CaptureScreenshotCommandParameters(tab.Context)
                {
                    Origin = ScreenshotOrigin.Document,
                    Format = new ImageFormat { Type = "image/png" },
                    Clip = new BoxClipRectangle
                    {
                        X = kept.X,
                        Y = kept.Y,
                        Width = kept.Width,
                        Height = kept.Height,
                    },
                },
                null,
                cancellationToken
            )
            .ConfigureAwait(false);
        return new Shot(Convert.FromBase64String(answer.Data), kept.Width, new Point(metrics.ScrollX, metrics.ScrollY));
    }

    /// <summary>The part of <paramref name="box"/> inside <paramref name="bounds"/>; null when none of it is. Upstream's <c>overlap</c>.</summary>
    private static BoundingBox? Overlap(BoundingBox box, BoundingBox bounds)
    {
        var x = Math.Max(box.X, bounds.X);
        var y = Math.Max(box.Y, bounds.Y);
        var width = Math.Min(box.X + box.Width, bounds.X + bounds.Width) - x;
        var height = Math.Min(box.Y + box.Height, bounds.Y + bounds.Height) - y;
        return width > 0 && height > 0 ? new BoundingBox(x, y, width, height) : null;
    }

    private sealed class Turns
    {
        public Task Last = Task.CompletedTask;
    }

    /// <summary>A capture's pixels, how many logical units wide they span, and how far a whole-page capture is scrolled. Upstream's <c>Shot</c>.</summary>
    private sealed record Shot(byte[] Image, double LogicalWidth, Point? Scroll);

    /// <summary>A capture with its masks painted over, or why it is withheld; <c>Masked</c> says how many regions the masks cover either way. Upstream's <c>MaskedCapture</c>.</summary>
    private sealed record MaskedCapture(int Masked, Shot? Shot, string? Withheld);
}
