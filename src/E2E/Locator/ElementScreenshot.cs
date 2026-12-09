// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary><c>locator.ScreenshotAsync()</c>: the engine's screenshot of the screen, cut to one match's box. Upstream's <c>locator/element-screenshot.ts</c>.</summary>
internal static class ElementScreenshots
{
    private const string Api = "locator.screenshot()";

    /// <summary>
    /// Captures exactly one match and returns the file's path relative to <paramref name="artifactsDir"/>, as the engine named it. The match is
    /// scrolled into view when the engine can, then the engine's screenshot of the screen is cut to the part of the match's box inside the
    /// viewport, at the screenshot's own pixel density. The box and the viewport are read before and after the capture, and a capture either
    /// changed during is thrown away and taken again, so the file never shows the wrong part of the screen. A match a layout shift pushed out of
    /// the viewport is scrolled back. No capture is taken of a match with nothing inside the viewport, and none outlives a round that did not
    /// keep it. The engine's screenshot has to be a PNG of the viewport. Upstream's <c>captureMatch</c>.
    /// </summary>
    public static async Task<string> CaptureMatchAsync(
        LocatorEngine engine,
        string artifactsDir,
        LocatorExpression expression,
        string? label,
        CancellationToken token
    )
    {
        var started = engine.Clock.GetTimestamp();
        var deadline = engine.DeadlineFor();
        var scrolls = engine.Supports("scrollIntoView");
        if (scrolls)
        {
            await engine
                .PerformUntilAsync(expression, new LocatorAction.ScrollIntoView(), deadline, token)
                .ConfigureAwait(false);
        }

        var shown = expression.Describe();
        string? kept = null;
        var missing = $"locator did not become visible with a box to capture: {shown}";

        async Task<BoundingBox?> BoxOf(ReadWindow reads)
        {
            var (node, _, _) = await engine.TryReadAsync(expression, token, reads).ConfigureAwait(false);
            return LocatorEngine.IsNodeVisible(node) ? node!.Rect : null;
        }

        async Task<TraceViewport> ViewportOf(ReadWindow reads)
        {
            var observation = await reads
                .ReadAsync(timeout => engine.ObserveAsync(timeout, token))
                .ConfigureAwait(false);
            return observation.Viewport ?? new TraceViewport(0, 0);
        }

        await Time.PollReadsAsync(
                new PollReadsOptions
                {
                    Deadline = deadline,
                    Reads = engine.Reads(deadline),
                    Clock = engine.Clock,
                    Token = token,
                    Negated = false,
                    Interval = engine.PollInterval,
                    Evaluate = async reads =>
                    {
                        // A round started at the deadline could not finish: skip it so the wait ends with the reason it has.
                        if (deadline.Expired(engine.Clock.GetUtcNow()))
                        {
                            return false;
                        }

                        string? file = null;
                        try
                        {
                            if (await BoxOf(reads).ConfigureAwait(false) is not { } before)
                            {
                                return false;
                            }

                            var viewport = await ViewportOf(reads).ConfigureAwait(false);
                            if (VisiblePart(before, viewport) is null)
                            {
                                missing = $"locator is outside the viewport, so it has no pixels to capture: {shown}";

                                // The page moved the match out after the first scroll, as a banner arriving above it does.
                                if (scrolls && !deadline.Expired(engine.Clock.GetUtcNow()))
                                {
                                    await engine
                                        .PerformUntilAsync(
                                            expression,
                                            new LocatorAction.ScrollIntoView(),
                                            deadline,
                                            token
                                        )
                                        .ConfigureAwait(false);
                                }

                                return false;
                            }

                            if (deadline.Expired(engine.Clock.GetUtcNow()))
                            {
                                return false;
                            }

                            var relative = await engine
                                .ScreenshotArtifactAsync(label, engine.OperationWithin(deadline), token)
                                .ConfigureAwait(false);
                            file = ArtifactPaths.ArtifactFile(artifactsDir, relative);
                            var after = await BoxOf(reads).ConfigureAwait(false);
                            var settled = await ViewportOf(reads).ConfigureAwait(false);
                            if (after is not { } box || before != box || settled != viewport)
                            {
                                missing =
                                    $"locator or the viewport kept moving while its screenshot was taken: {shown}";
                                return false;
                            }

                            if (
                                VisiblePart(box, viewport) is not { } visible
                                || !ScreenshotRegions.CutScreenshotFile(file, viewport.Width, visible, Api)
                            )
                            {
                                missing =
                                    $"locator is outside the screenshot the engine took, so it has no pixels to capture: {shown}";
                                return false;
                            }

                            // The engine's own spelling, with `/`: the report takes no other separator.
                            kept = relative;
                            return true;
                        }
                        catch (EngineException ex)
                            when (ex.Retryable
                                && !token.IsCancellationRequested
                                && !deadline.Expired(engine.Clock.GetUtcNow())
                            )
                        {
                            // A document replaced mid-round is read again on the next one, as a stale node is.
                            return false;
                        }
                        catch (Exception ex) when (!token.IsCancellationRequested)
                        {
                            var translated = LocatorEngine.TranslateLocatorError(ex, expression);
                            if (ReferenceEquals(translated, ex))
                            {
                                throw;
                            }

                            throw translated;
                        }
                        finally
                        {
                            if (file is not null && kept is null)
                            {
                                File.Delete(file);
                            }
                        }
                    },
                    OnTimeout = cause =>
                        cause is null
                            ? new TestException("LOCATOR_NOT_FOUND", missing)
                            {
                                Details = LocatorEngine.LocatorDetails(
                                    expression,
                                    engine.Clock.GetElapsedTime(started)
                                ),
                            }
                            : new TestException("LOCATOR_NOT_FOUND", missing, cause)
                            {
                                Details = LocatorEngine.LocatorDetails(
                                    expression,
                                    engine.Clock.GetElapsedTime(started)
                                ),
                            },
                }
            )
            .ConfigureAwait(false);

        // PollReadsAsync returns only once `Evaluate` answered true, which set `kept`.
        return kept!;
    }

    /// <summary>The part of <paramref name="box"/> inside a viewport of <paramref name="size"/>, in the viewport's units; null when none of it is. Upstream's <c>visiblePart</c>.</summary>
    private static BoundingBox? VisiblePart(BoundingBox box, TraceViewport size)
    {
        var x = Math.Max(0, box.X);
        var y = Math.Max(0, box.Y);
        var width = Math.Min(size.Width, box.X + box.Width) - x;
        var height = Math.Min(size.Height, box.Y + box.Height) - y;
        return width > 0 && height > 0 ? new BoundingBox(x, y, width, height) : null;
    }
}
