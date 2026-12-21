// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Playwright;

namespace E2E.Engine;

/// <summary>The part of the page an artifact screenshot keeps, as Playwright takes it, and Playwright's refusal of a clip that keeps nothing. Upstream's <c>web/src/screenshot-region.ts</c>.</summary>
internal static class WebScreenshotRegion
{
    /// <summary>How Playwright refuses a clip with nothing of the page inside it; the testbed's full-page clip test fails if an upgrade rewords it.</summary>
    private const string ClipOutside = "Clipped area is either empty or outside";

    /// <summary>Playwright's options for <paramref name="options"/>: the viewport when they ask for neither the whole page nor a clip, else the whole page, cut to the clip when there is one. Upstream's <c>regionOptions</c>.</summary>
    public static PageScreenshotOptions Apply(PageScreenshotOptions target, EngineScreenshotOptions? options)
    {
        if (options is not ({ FullPage: true } or { Clip: not null }))
        {
            return target;
        }

        target.FullPage = true;
        if (options.Clip is { } clip)
        {
            target.Clip = new Clip
            {
                X = (float)clip.X,
                Y = (float)clip.Y,
                Width = (float)clip.Width,
                Height = (float)clip.Height,
            };
        }

        return target;
    }

    /// <summary>Playwright's refusal of a clip with nothing of the page inside it, as the contract's <c>INVALID_ARGUMENT</c>; null for any other failure. Upstream's <c>clipOutsidePage</c>.</summary>
    public static TestException? ClipOutsidePage(Exception cause, EngineScreenshotOptions? options)
    {
        if (options?.Clip is not { } clip || !cause.Message.Contains(ClipOutside, StringComparison.Ordinal))
        {
            return null;
        }

        return OutsidePage(clip, cause);
    }

    /// <summary>The contract's refusal of <paramref name="clip"/> when nothing of the page is inside it.</summary>
    public static TestException OutsidePage(BoundingBox clip, Exception? cause = null)
    {
        var message =
            $"screenshot clip {{ x: {Format(clip.X)}, y: {Format(clip.Y)}, width: {Format(clip.Width)}, height: {Format(clip.Height)} }} is outside the page";
        return cause is null
            ? new TestException("INVALID_ARGUMENT", message)
            : new TestException("INVALID_ARGUMENT", message, cause);
    }

    private static string Format(double value) =>
        value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
}
