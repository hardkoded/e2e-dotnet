// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>Pixel density of a <c>ToHaveScreenshotAsync</c> capture: <see cref="Css"/> for one image pixel per CSS pixel or coordinate unit, <see cref="Device"/> for native device pixels.</summary>
public enum ScreenshotScale
{
    /// <summary>One image pixel per CSS pixel or coordinate unit.</summary>
    Css,

    /// <summary>Native device pixels, without downscaling.</summary>
    Device,
}

/// <summary>Options of <c>ToHaveScreenshotAsync</c>.</summary>
public sealed class ScreenshotOptions
{
    /// <summary>How far one pixel's color may drift and still count as the same, from 0 (exact) to 1. Default <c>expect.toHaveScreenshot.threshold</c> of the config, else 0.2.</summary>
    public double? Threshold { get; init; }

    /// <summary>How many pixels may differ. Default 0, or the config's <c>expect.toHaveScreenshot.maxDiffPixels</c> when the call sets no <see cref="MaxDiffPixelRatio"/> either.</summary>
    public int? MaxDiffPixels { get; init; }

    /// <summary>What share of the pixels may differ, from 0 to 1. Default 0, or the config's <c>expect.toHaveScreenshot.maxDiffPixelRatio</c> when the call sets no <see cref="MaxDiffPixels"/> either. With <see cref="MaxDiffPixels"/> also set, the smaller count wins.</summary>
    public double? MaxDiffPixelRatio { get; init; }

    /// <summary>
    /// Locators painted over before comparing, for content that changes from run to run. On the web and Electron, a hidden match that keeps
    /// its box is painted over too, unless it is inside a frame.
    /// </summary>
    public IReadOnlyList<Locator>? Mask { get; init; }

    /// <summary>
    /// Rectangles painted over before comparing, for content no locator reaches, such as a part of a canvas. Measured as <c>Clip</c> is:
    /// in CSS pixels from the viewport's top-left corner, or the page's with <c>FullPage</c>, never from the clip's or the locator's box.
    /// Painted beside <see cref="Mask"/>'s boxes, after the engine masks secure fields; the part outside the screenshot is left out.
    /// </summary>
    public IReadOnlyList<ScreenshotClip>? MaskRegions { get; init; }

    /// <summary>Color of the <see cref="Mask"/> boxes and <see cref="MaskRegions"/>, written <c>#rrggbb</c>. Default <c>#ff00ff</c>.</summary>
    public string? MaskColor { get; init; }

    /// <summary>Assertion budget. Defaults to the assertion timeout. Zero sets no deadline of its own: the test timeout bounds it. A negative value is <c>INVALID_ARGUMENT</c>.</summary>
    public TimeSpan? Timeout { get; init; }

    /// <summary>Pixel density of the captured image: <see cref="ScreenshotScale.Css"/> captures one image pixel per CSS pixel or coordinate unit, <see cref="ScreenshotScale.Device"/> keeps native device pixels without downscaling. Default <see cref="ScreenshotScale.Css"/>.</summary>
    public ScreenshotScale? Scale { get; init; }
}

/// <summary>A rectangle of a screenshot, in CSS pixels from its top-left corner: the part <c>Clip</c> keeps, or one of <c>MaskRegions</c>. Upstream's <c>ScreenshotClip</c>.</summary>
/// <param name="X">Distance from the left edge.</param>
/// <param name="Y">Distance from the top edge.</param>
/// <param name="Width">Width, above 0.</param>
/// <param name="Height">Height, above 0.</param>
public sealed record ScreenshotClip(double X, double Y, double Width, double Height);

/// <summary>The part of the screen <c>Screen.ScreenshotAsync</c> takes. Upstream's <c>AppScreenshotOptions</c>.</summary>
public sealed class AppScreenshotOptions
{
    /// <summary>
    /// The whole scrollable page rather than the viewport. An engine that cannot capture beyond the viewport, such as the mobile
    /// and desktop engines, fails with <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    public bool? FullPage { get; init; }

    /// <summary>
    /// Only this rectangle, measured from the viewport's top-left corner, or from the page's with <see cref="FullPage"/>. The part outside the
    /// screenshot is left out. Without <see cref="FullPage"/>, one with nothing of the viewport inside it fails with <c>INVALID_ARGUMENT</c>.
    /// With <see cref="FullPage"/>, one past the end of the page fails the same way in <c>ScreenshotAsync</c>, while
    /// <c>ToHaveScreenshotAsync</c> waits for the page to grow to it.
    /// </summary>
    public ScreenshotClip? Clip { get; init; }
}

/// <summary>
/// Options of <c>Expect.That(screen).ToHaveScreenshotAsync</c>: those of a locator's (<see cref="ScreenshotOptions"/>, which converts to this
/// type), and the part of the screen <c>Screen.ScreenshotAsync</c> takes. Upstream's <c>ScreenScreenshotOptions</c>.
/// </summary>
public sealed class ScreenScreenshotOptions
{
    /// <inheritdoc cref="ScreenshotOptions.Threshold"/>
    public double? Threshold { get; init; }

    /// <inheritdoc cref="ScreenshotOptions.MaxDiffPixels"/>
    public int? MaxDiffPixels { get; init; }

    /// <inheritdoc cref="ScreenshotOptions.MaxDiffPixelRatio"/>
    public double? MaxDiffPixelRatio { get; init; }

    /// <inheritdoc cref="ScreenshotOptions.Mask"/>
    public IReadOnlyList<Locator>? Mask { get; init; }

    /// <inheritdoc cref="ScreenshotOptions.MaskRegions"/>
    public IReadOnlyList<ScreenshotClip>? MaskRegions { get; init; }

    /// <inheritdoc cref="ScreenshotOptions.MaskColor"/>
    public string? MaskColor { get; init; }

    /// <inheritdoc cref="ScreenshotOptions.Timeout"/>
    public TimeSpan? Timeout { get; init; }

    /// <inheritdoc cref="ScreenshotOptions.Scale"/>
    public ScreenshotScale? Scale { get; init; }

    /// <inheritdoc cref="AppScreenshotOptions.FullPage"/>
    public bool? FullPage { get; init; }

    /// <inheritdoc cref="AppScreenshotOptions.Clip"/>
    public ScreenshotClip? Clip { get; init; }

    /// <summary>A locator's options are a screen's without a region.</summary>
    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(options))]
    public static implicit operator ScreenScreenshotOptions?(ScreenshotOptions? options) =>
        options is null
            ? null
            : new ScreenScreenshotOptions
            {
                Threshold = options.Threshold,
                MaxDiffPixels = options.MaxDiffPixels,
                MaxDiffPixelRatio = options.MaxDiffPixelRatio,
                Mask = options.Mask,
                MaskRegions = options.MaskRegions,
                MaskColor = options.MaskColor,
                Timeout = options.Timeout,
                Scale = options.Scale,
            };
}
