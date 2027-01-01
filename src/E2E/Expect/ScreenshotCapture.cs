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
    /// the masks and mask regions painted over. A locator's match is scrolled into view before every capture, and one larger than the
    /// viewport is compared on a full-page capture where the engine takes one; a match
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
        private bool _scrolled;

        /// <summary>Null until a locator's match is measured against the viewport; then whether it is compared on a full-page capture.</summary>
        private bool? _wholePage;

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
            var first = subject is not null
                ? await MatchCutAsync(subject, cancellationToken).ConfigureAwait(false)
                : RegionCut(call.Region!);
            if (first.Missing is not null)
            {
                return new Capture(null, first.Missing);
            }

            var cut = first;
            Observation observation;
            try
            {
                observation = await ObservePixelsAsync(cut.FullPage, cancellationToken).ConfigureAwait(false);
            }
            catch (E2EException ex) when (cut.FullPage && subject is not null && Refused(ex))
            {
                _wholePage = false;
                return await CaptureAsync(cancellationToken).ConfigureAwait(false);
            }

            if (
                subject is not null
                && _wholePage is null
                && cut.Keep is { } measured
                && observation.Viewport is { } viewport
                && Exceeds(measured.Box, viewport)
            )
            {
                _wholePage = true;
                var whole = await MatchCutAsync(subject, cancellationToken).ConfigureAwait(false);
                if (whole.Missing is not null)
                {
                    return new Capture(null, whole.Missing);
                }

                try
                {
                    observation = await ObservePixelsAsync(true, cancellationToken).ConfigureAwait(false);
                    cut = whole;
                }
                catch (E2EException ex) when (Refused(ex))
                {
                    // The engine captures the viewport only, or the page is past its capture size: keep the part on screen.
                    _wholePage = false;
                }
            }

            // No screenshot: the poll takes another.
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

            // Upstream cuts the image to the keep before the masks and mask regions are painted, and takes
            // the mask and region boxes relative to that cut: `corner` is its clipped box in image pixels.
            var corner = new Point(0, 0);
            if (cut.Keep is { } keep)
            {
                var cutBox = ScaleBox(ScrolledBox(keep.Box, keep.Scrolls, scroll), boxScale);
                if (ImageOps.ClipBox(image.Width, image.Height, cutBox) is { } clipped)
                {
                    image = ImageOps.CropImage(image, clipped);
                    corner = new Point(clipped.X, clipped.Y);
                }
                else
                {
                    return keep.Outside(image);
                }
            }

            if (call.Masks.Count > 0)
            {
                var masks = new List<BoundingBox>();
                foreach (var mask in call.Masks)
                {
                    var hiddenKeepBox = store.DomClasses && !InNestedDocument(mask.Query);
                    masks.AddRange(
                        (
                            await screen
                                .Engine.ReadAllNowAsync(mask.Query, cancellationToken, reads)
                                .ConfigureAwait(false)
                        )
                            .Where(node =>
                                node.Rect is not null && (hiddenKeepBox || LocatorEngine.IsNodeVisible(node))
                            )
                            .Select(node =>
                            {
                                // Upstream's `paintedSpan`: the [first, last] image pixel span the browser paints
                                // for the node's rect, then relative to the cut.
                                var rect = node.Rect!;
                                var (left, right) = PaintedSpan(
                                    rect.X + scroll.X,
                                    rect.Width,
                                    boxScale,
                                    store.DomClasses
                                );
                                var (top, bottom) = PaintedSpan(
                                    rect.Y + scroll.Y,
                                    rect.Height,
                                    boxScale,
                                    store.DomClasses
                                );
                                return new BoundingBox(left - corner.X, top - corner.Y, right - left, bottom - top);
                            })
                    );
                }

                image = ImageOps.FillBoxes(image, masks, call.MaskColor);
            }

            // Painted on the cut image, so a region falls on the same pixels whatever the call keeps.
            if (call.MaskRegions.Count > 0)
            {
                var regionsScroll = cut.Keep?.Scrolls == true;
                image = ImageOps.FillBoxes(
                    image,
                    call.MaskRegions.Select(region =>
                    {
                        var box = ScaleBox(ScrolledBox(region, regionsScroll, scroll), boxScale);
                        return new BoundingBox(box.X - corner.X, box.Y - corner.Y, box.Width, box.Height);
                    }),
                    call.MaskColor
                );
            }

            return new Capture(image, null);
        }

        /// <summary>One observation with its pixels, within the window. Upstream's <c>observePixels</c>.</summary>
        private Task<Observation> ObservePixelsAsync(bool fullPage, CancellationToken cancellationToken) =>
            ReadAsync(
                (budget, token) =>
                {
                    var options = new ObserveOptions
                    {
                        Pixels = true,
                        Comparable = true,
                        FullPage = fullPage,
                        // Upstream: `...(request.scale === 'device' ? { scale: 'device' } : {})`.
                        Scale = call.Scale == ScreenshotScale.Device ? ScreenshotScale.Device : null,
                    };
                    return screen.Engine.Screen is { } named && store.ObserveScreen is { } observeScreen
                        ? observeScreen(named, options, budget, token)
                        : store.Observe(options, budget, token);
                },
                cancellationToken
            );

        /// <summary>Whether the engine refused the capture, as it does a full page it cannot take. Upstream's <c>refused</c>.</summary>
        private static bool Refused(E2EException cause) => cause.Code == EngineErrorCodes.UnsupportedCapability;

        private static bool Exceeds(BoundingBox box, TraceViewport viewport) =>
            box.Width > viewport.Width || box.Height > viewport.Height;

        /// <summary>A box relative to the viewport (<paramref name="scrolls"/>) moves on a full page by how far the page is scrolled. Upstream's <c>scrolledBox</c>.</summary>
        private static BoundingBox ScrolledBox(BoundingBox box, bool scrolls, Point scroll) =>
            scrolls ? Shift(box, scroll) : box;

        /// <summary>
        /// Whether the expression reaches into a nested document (an engine's <c>custom</c> node with a source, such as a frame), whose hidden
        /// frame hides what is under it. Upstream's <c>inNestedDocument</c>.
        /// </summary>
        private static bool InNestedDocument(LocatorExpression expression) =>
            expression.Kind switch
            {
                "custom" => expression.Source is not null
                    || (expression.Parent is { } owner && InNestedDocument(owner)),
                "filter" or "index" => InNestedDocument(expression.Source!),
                "union" => InNestedDocument(expression.Left!) || InNestedDocument(expression.Right!),
                _ => expression.Parent is { } parent && InNestedDocument(parent),
            };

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
        /// The [first, last] image pixel span that covers every device pixel the browser paints for a rect of
        /// <paramref name="length"/> starting at <paramref name="start"/>: first is the rounded start times
        /// <paramref name="scale"/>, last is the rounded end times <paramref name="scale"/>; with
        /// <paramref name="snapsToLogicalPixels"/> the span is widened to the whole logical pixels around
        /// start and end. A zero length gives [0, 0]. Upstream's <c>paintedSpan</c>.
        /// </summary>
        private static (int First, int Last) PaintedSpan(
            double start,
            double length,
            double scale,
            bool snapsToLogicalPixels
        )
        {
            if (length == 0)
            {
                return (0, 0);
            }

            var end = start + length;
            var first = RoundToInt(start * scale);
            var last = RoundToInt(end * scale);
            if (!snapsToLogicalPixels)
            {
                return (first, last);
            }

            var left = Math.Min(first, FloorToInt(RoundToInt(start) * scale));
            var right = Math.Max(last, CeilingToInt(RoundToInt(end) * scale));
            return (left, right);
        }

        /// <summary><c>Math.round</c>: round half up, like JavaScript.</summary>
        private static int RoundToInt(double value) => (int)Math.Floor(value + 0.5);

        /// <summary><c>Math.floor</c> to an <see cref="int"/>.</summary>
        private static int FloorToInt(double value) => (int)Math.Floor(value);

        /// <summary><c>Math.ceil</c> to an <see cref="int"/>.</summary>
        private static int CeilingToInt(double value) => (int)Math.Ceiling(value);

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
                new Keep(box, false, image =>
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

        /// <summary>The cut of a locator's one match, scrolled into view before every capture; missing while it is not there or not visible. Upstream's <c>matchCut</c>.</summary>
        private async Task<Cut> MatchCutAsync(Locator match, CancellationToken cancellationToken)
        {
            var shown = Subject(match);
            var (node, _) = await screen
                .Engine.TryReadAsync(match.Query, cancellationToken, reads, MissingFrame.Empty)
                .ConfigureAwait(false);
            if (node is not null && store.ScrollsIntoView && !_scrolled)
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
                    .Engine.TryReadAsync(match.Query, cancellationToken, reads, MissingFrame.Empty)
                    .ConfigureAwait(false);
            }
            else if (node is not null && store.ScrollsIntoView && !reads.Deadline.Expired(screen.Clock.GetUtcNow()))
            {
                // Later content can push the match out of view again.
                try
                {
                    var remaining = reads.Deadline.Remaining(screen.Clock.GetUtcNow());
                    await screen
                        .Engine.SessionPerformAsync(
                            node,
                            new LocatorAction.ScrollIntoView(),
                            new Deadline(
                                remaining < Swipe.ScrollIntoViewLimit ? remaining : Swipe.ScrollIntoViewLimit,
                                screen.Clock
                            ),
                            cancellationToken
                        )
                        .ConfigureAwait(false);
                }
                catch (Exception cause) when (!cancellationToken.IsCancellationRequested)
                {
                    if (
                        cause is not EngineException { Code: EngineErrorCodes.NodeStale }
                        && !Swipe.ScrollIntoViewGaveUp(cause)
                    )
                    {
                        throw LocatorEngine.TranslateLocatorError(cause, match.Query);
                    }
                }

                (node, _) = await screen
                    .Engine.TryReadAsync(match.Query, cancellationToken, reads, MissingFrame.Empty)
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

            var wholePage = _wholePage == true;
            var outside = shown + " is outside the " + (wholePage ? "page" : "viewport");
            return new Cut(wholePage, new Keep(node.Rect, wholePage, _ => new Capture(null, outside)), null);
        }
    }

    /// <summary>What one capture keeps: the viewport or the whole page, cut to a box when there is one; or why there is nothing to capture yet.</summary>
    private sealed record Cut(bool FullPage, Keep? Keep, string? Missing)
    {
        public static Cut Absent(string reason) => new(false, null, reason);
    }

    /// <summary>
    /// A box to cut, in CSS pixels, whether it is relative to the viewport on a full-page image (<paramref name="Scrolls"/>), and what a box
    /// with nothing in the image comes to.
    /// </summary>
    private sealed record Keep(BoundingBox Box, bool Scrolls, Func<RgbaImage, Capture> Outside);
}
