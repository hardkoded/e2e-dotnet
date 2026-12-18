// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>How a <c>toHaveScreenshot</c> call captures the screen or one locator's box on it.</summary>
internal static partial class ScreenshotAssertion
{
    /// <summary>One capture, or why there is none yet.</summary>
    private readonly record struct Capture(RgbaImage? Image, string? Missing);

    // --- capturing ---

    /// <summary>
    /// Captures for one call: the engine's viewport, or the whole page, at one image pixel per CSS pixel, so a
    /// screenshot is the same size on every device density, cut to the subject's box or the clip when there is one,
    /// the masks painted over. A locator's match is scrolled into view once, the first time it is found; a match
    /// that is not there yet is a capture still missing, so the call's poll keeps waiting and fails as an assertion. A capture the deadline cut short throws,
    /// and the poll judges it as it judges any read it cut off.
    /// </summary>
    private sealed class Capturer(
        Screen screen,
        ScreenshotContext store,
        string api,
        Locator? subject,
        ScreenshotCall call,
        ReadWindow reads
    )
    {
        private bool _scrolled = !store.ScrollsIntoView;

        /// <summary>
        /// One engine read on the window's budget, which the read is given and the token also ends: a read that ends on that is the
        /// engine's <c>OPERATION_TIMEOUT</c>, reported as <c>ACTION_FAILED</c>.
        /// </summary>
        private Task<T> ReadAsync<T>(
            Func<TimeSpan, CancellationToken, Task<T>> read,
            CancellationToken cancellationToken
        ) =>
            reads.ReadAsync(async budget =>
            {
                using var bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                bounded.CancelAfter(budget);
                try
                {
                    return await read(budget, bounded.Token).ConfigureAwait(false);
                }
                catch (Exception ex)
                    when (bounded.IsCancellationRequested
                        && !cancellationToken.IsCancellationRequested
                        && (
                            ex is OperationCanceledException
                            || ex
                                is EngineException
                                {
                                    Code: EngineErrorCodes.OperationTimeout or EngineErrorCodes.Cancelled
                                }
                            || ex.InnerException is OperationCanceledException
                        )
                    )
                {
                    throw LocatorEngine.TranslateLocatorError(
                        new EngineException(
                            EngineErrorCodes.OperationTimeout,
                            "the screenshot outlived its budget",
                            retryable: false,
                            ex
                        )
                    );
                }
                catch (EngineException ex) when (ex.Code == EngineErrorCodes.OperationTimeout)
                {
                    throw LocatorEngine.TranslateLocatorError(ex);
                }
            });

        public async Task<Capture> CaptureAsync(CancellationToken cancellationToken)
        {
            var cut = subject is not null
                ? await MatchCutAsync(subject, cancellationToken).ConfigureAwait(false)
                : RegionCut(call.Region!);
            if (cut.Missing is not null)
            {
                return new Capture(null, cut.Missing);
            }

            var observation = await ReadAsync(
                    (budget, token) =>
                    {
                        var options = new ObserveOptions
                        {
                            Pixels = true,
                            Comparable = true,
                            FullPage = cut.FullPage,
                            // Upstream: `...(request.scale === 'device' ? { scale: 'device' } : {})`.
                            Scale = call.Scale == ScreenshotScale.Device ? ScreenshotScale.Device : null,
                        };
                        return screen.Engine.Screen is { } named && store.ObserveScreen is { } observeScreen
                            ? observeScreen(named, options, budget, token)
                            : store.Observe(options, budget, token);
                    },
                    cancellationToken
                )
                .ConfigureAwait(false);

            // Upstream's `pixelsWithheld` check: the session kept no image because it could not prove every secure field on screen masked.
            if (observation.PixelsWithheld is not null)
            {
                throw new ConfigurationException(
                    "POLICY_DENIED",
                    api + " could not prove every secure field on screen was masked, so the screenshot is not kept"
                );
            }

            // No screenshot, with nothing withheld: the poll takes another.
            if (observation.Pixels is not { } shot)
            {
                return new Capture(null, "the engine returned no screenshot");
            }

            var raw = ImageOps.DecodePng(shot.Png);
            var pixelScale = shot.Scale > 0 ? shot.Scale : 1;
            // scale 'device' keeps the engine's native pixels; 'css' (the default) captures one image pixel per CSS pixel.
            var native = call.Scale == ScreenshotScale.Device || pixelScale == 1;
            var boxScale = call.Scale == ScreenshotScale.Device ? pixelScale : 1;
            RgbaImage image;
            if (native)
            {
                image = raw;
            }
            else
            {
                image = ImageOps.ResampleImage(
                    raw,
                    Math.Max(1, (int)Math.Round(raw.Width / pixelScale)),
                    Math.Max(1, (int)Math.Round(raw.Height / pixelScale))
                );
            }

            // How far the page is scrolled on a full page: where the viewport, and every node rect, sits in the image.
            var scroll = shot.Scroll ?? new Point(0, 0);

            // The engine covers secure fields in the pixels; painting the observed ones as well covers a field the engine's selector missed.
            var secure = LocatorResolver
                .Walk(observation.Roots)
                .Where(node => node.States?.Secure == true && node.States?.Hidden != true && node.Rect is not null)
                .Select(node => ScaleBox(Shift(node.Rect!, scroll), boxScale));
            image = ImageOps.FillBoxes(image, secure, (0, 0, 0));
            if (call.Masks.Count > 0)
            {
                var masks = new List<BoundingBox>();
                foreach (var mask in call.Masks)
                {
                    masks.AddRange(
                        (
                            await screen
                                .Engine.ReadAllNowAsync(mask.Query, cancellationToken, reads)
                                .ConfigureAwait(false)
                        )
                            .Where(node => node.States?.Hidden is not true && node.Rect is not null)
                            .Select(node => ScaleBox(Shift(node.Rect!, scroll), boxScale))
                    );
                }

                image = ImageOps.FillBoxes(image, masks, call.MaskColor);
            }

            if (cut.Keep is not { } keep)
            {
                return new Capture(image, null);
            }

            return ImageOps.ClipBox(image.Width, image.Height, ScaleBox(keep.Box, boxScale)) is { } clipped
                ? new Capture(ImageOps.CropImage(image, clipped), null)
                : keep.Outside(image);
        }

        private static BoundingBox Shift(BoundingBox rect, Point scroll) =>
            rect with
            {
                X = rect.X + scroll.X,
                Y = rect.Y + scroll.Y,
            };

        /// <summary>A box already in image pixels, scaled from logical coordinate units by <paramref name="factor"/> image pixels per logical unit.</summary>
        private static BoundingBox ScaleBox(BoundingBox rect, double factor) =>
            factor == 1
                ? rect
                : new BoundingBox(rect.X * factor, rect.Y * factor, rect.Width * factor, rect.Height * factor);

        /// <summary>
        /// The cut of a region of the screen. A clip with nothing of the viewport inside it fails at once, since the viewport does not grow while
        /// the call waits; one past the end of a page is missing, since the page may still. Upstream's <c>regionCut</c>.
        /// </summary>
        private Cut RegionCut(ScreenshotRegion region)
        {
            var (fullPage, clip) = region;
            if (clip is not { } box)
            {
                return new Cut(fullPage, null, null);
            }

            return new Cut(
                fullPage,
                new Keep(box, image =>
                    fullPage
                        ? new Capture(
                            null,
                            $"clip {ScreenshotRegions.DescribeClip(box)} is outside the {image.Width}x{image.Height} page"
                        )
                        : throw ScreenshotRegions.ClipOutsideViewport(api, box, image.Width, image.Height)
                ),
                null
            );
        }

        /// <summary>The cut of a locator's one match, scrolled into view the first time it is found; missing while it is not there or not visible. Upstream's <c>matchCut</c>.</summary>
        private async Task<Cut> MatchCutAsync(Locator match, CancellationToken cancellationToken)
        {
            var shown = Subject(match);
            var (node, _) = await screen
                .Engine.TryReadAsync(match.Query, cancellationToken, reads)
                .ConfigureAwait(false);
            if (node is not null && !_scrolled)
            {
                try
                {
                    await screen
                        .Engine.PerformUntilAsync(
                            match.Query,
                            new LocatorAction.ScrollIntoView(),
                            reads.Deadline,
                            cancellationToken
                        )
                        .ConfigureAwait(false);
                }
                catch (TestException ex) when (ex.Code == "LOCATOR_NOT_FOUND")
                {
                    // The node left before the scroll; the read below finds out.
                    _scrolled = true;
                }

                _scrolled = true;
                (node, _) = await screen
                    .Engine.TryReadAsync(match.Query, cancellationToken, reads)
                    .ConfigureAwait(false);
            }

            if (node is null)
            {
                return Cut.Absent("no node matches " + shown);
            }

            if (node.States?.Hidden is true || node.Rect is null)
            {
                return Cut.Absent(shown + " is not visible");
            }

            return new Cut(
                false,
                new Keep(node.Rect, _ => new Capture(null, shown + " is outside the viewport")),
                null
            );
        }
    }

    /// <summary>What one capture keeps: the viewport or the whole page, cut to a box when there is one; or why there is nothing to capture yet.</summary>
    private sealed record Cut(bool FullPage, Keep? Keep, string? Missing)
    {
        public static Cut Absent(string reason) => new(false, null, reason);
    }

    /// <summary>A box to cut, in the image's CSS pixels, and what a box with nothing in the image comes to.</summary>
    private sealed record Keep(BoundingBox Box, Func<RgbaImage, Capture> Outside);
}
