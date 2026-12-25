// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>The arguments of a <c>toHaveScreenshot</c> call, checked, and the name its screenshot is kept under.</summary>
internal static partial class ScreenshotAssertion
{
    /// <summary>
    /// UTF-8 bytes a name may take. A file name holds 255 bytes on every common file system; the target and
    /// system suffix, an attachment's <c>-expected</c>, and a temporary suffix take the rest.
    /// </summary>
    private const int MaxNameBytes = 150;

    /// <summary>UTF-8 bytes of a test title an unnamed screenshot keeps; a longer title is cut and a hash of the whole added.</summary>
    private const int MaxTitleNameBytes = 100;

    /// <summary>One checked call.</summary>
    internal sealed record ScreenshotCall(
        string Stem,
        ImageTolerance Tolerance,
        ScreenshotScale Scale,
        IReadOnlyList<Locator> Masks,
        IReadOnlyList<BoundingBox> MaskRegions,
        (byte R, byte G, byte B) MaskColor,
        TimeSpan? Timeout,
        ScreenshotRegion? Region
    );

    // --- arguments ---

    /// <summary>
    /// Checks a call's arguments and names its screenshot; <c>INVALID_ARGUMENT</c> before the screen is read. <paramref name="subject"/> is the
    /// locator of a locator's call, which compares the match's box and so takes no <c>FullPage</c> or <c>Clip</c>.
    /// </summary>
    internal static ScreenshotCall ParseScreenshotCall(
        string api,
        Screen screen,
        ScreenshotContext store,
        Locator? subject,
        string? name,
        ScreenScreenshotOptions? options
    )
    {
        if (subject is not null && (options?.FullPage is not null || options?.Clip is not null))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                api
                    + " on a locator compares the match's box and takes no "
                    + (options.FullPage is null ? "clip" : "fullPage")
                    + "; call it on screen for the whole page or a part of it"
            );
        }

        if (options?.MaxDiffPixels is < 0)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                api + " option maxDiffPixels must be a whole number of pixels, 0 or more"
            );
        }

        Time.CheckStepTimeout(options?.Timeout, api + " option");

        var stem = name is null ? UnnamedStem(store) : NamedStem(api, name);
        // A call's own scale wins, else the config's scale, else 'css'.
        var scale = options?.Scale ?? store.Scale;
        var maxDiffPixelRatio = Fraction(api, "maxDiffPixelRatio", options?.MaxDiffPixelRatio);
        // The two budgets combine as the smaller, so a call that sets either sets both: the config's other one would cap it.
        var budget =
            options?.MaxDiffPixels is null && maxDiffPixelRatio is null
                ? store.Tolerance
                : new ImageTolerance(0, options?.MaxDiffPixels, maxDiffPixelRatio);
        var tolerance = new ImageTolerance(
            Fraction(api, "threshold", options?.Threshold) ?? store.Tolerance.Threshold,
            budget.MaxDiffPixels,
            budget.MaxDiffPixelRatio
        );
        var masks = options?.Mask ?? [];
        if (masks.Any(mask => mask is null))
        {
            throw new TestException("INVALID_ARGUMENT", api + " option mask must be an array of locators");
        }

        // A mask resolves on the screen the screenshot is of, so one another screen made would cover the wrong element.
        foreach (var mask in masks)
        {
            screen.OwnLocator(mask, api + " option mask");
        }

        var maskRegions = ScreenshotRegions.ParseMaskRegions(api, options?.MaskRegions);
        var color = options?.MaskColor is { } written
            ? ParseColor(api, written)
            : (R: (byte)255, G: (byte)0, B: (byte)255);
        return new ScreenshotCall(
            stem,
            tolerance,
            scale,
            masks,
            maskRegions,
            color,
            options?.Timeout,
            subject is null ? ScreenshotRegions.ParseScreenshotRegion(api, options?.FullPage, options?.Clip) : null
        );
    }

    private static double? Fraction(string api, string option, double? value)
    {
        if (value is null)
        {
            return null;
        }

        if (ScreenshotTolerance.IsFraction(value.Value))
        {
            return value;
        }

        throw new TestException("INVALID_ARGUMENT", api + " option " + option + " must be a number from 0 to 1");
    }

    /// <summary>The stem of a name the test gave: <c>.png</c> dropped, anything that could leave the directory refused.</summary>
    private static string NamedStem(string api, string name)
    {
        var stem = name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? name[..^".png".Length] : name;
        if (string.IsNullOrWhiteSpace(stem) || stem is "." or ".." || UnsafeName().IsMatch(stem))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                api
                    + " name must be a file name with no path separators, got "
                    + System.Text.Json.JsonSerializer.Serialize(name)
            );
        }

        var bytes = Encoding.UTF8.GetByteCount(stem);
        if (bytes > MaxNameBytes)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                api + " name must take at most " + Number(MaxNameBytes) + " bytes, got " + Number(bytes)
            );
        }

        return stem;
    }

    /// <summary>
    /// A name for an unnamed call: the test's title, lowercase so titles that differ only in case never share a
    /// file on a case-insensitive disk, and a count, <c>checkout-pays-by-card-1</c>. A title cut to fit keeps a hash of the whole.
    /// A context <c>context.CreateAsync()</c> made adds its key: <c>checkout-pays-by-card--alice-1</c>, and <c>checkout-pays-by-card--alice~2-1</c> for the
    /// second context of the name.
    /// </summary>
    private static string UnnamedStem(ScreenshotContext store)
    {
        var count = store.NextUnnamed();
        // A dashed title holds no `--` (only one cut right before a dash does, ahead of its hash), so a made context's key after one is no name the test's
        // own context, or another test, gives.
        var context = store.Context is null ? "" : "--" + store.Context.ToLowerInvariant();
        return Slug(store.Title, MaxTitleNameBytes, "screenshot") + context + "-" + Number(count);
    }

    /// <summary>A lowercase, dash-separated form of <paramref name="text"/> within <paramref name="maxBytes"/>; a cut one ends in a hash of the whole.</summary>
    internal static string Slug(string text, int maxBytes, string empty)
    {
        var title = NonWord().Replace(text.ToLowerInvariant(), "-").Trim('-');
        var cut = CutToBytes(title, maxBytes);
        var fitted =
            cut == title
                ? title
                : cut
                    + "-"
                    + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..8].ToLowerInvariant();
        return fitted.Length == 0 ? empty : fitted;
    }

    /// <summary>The longest start of <paramref name="text"/> that takes at most <paramref name="maxBytes"/> UTF-8 bytes, cut between code points.</summary>
    private static string CutToBytes(string text, int maxBytes)
    {
        var bytes = 0;
        var end = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            bytes += rune.Utf8SequenceLength;
            if (bytes > maxBytes)
            {
                break;
            }

            end += rune.Utf16SequenceLength;
        }

        return text[..end];
    }

    /// <summary><c>#rrggbb</c> as its three channels.</summary>
    private static (byte R, byte G, byte B) ParseColor(string api, string color)
    {
        if (!HexColor().IsMatch(color))
        {
            throw new TestException("INVALID_ARGUMENT", api + " option maskColor must be a color written #rrggbb");
        }

        return (
            byte.Parse(color.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(color.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(color.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture)
        );
    }

    /// <summary>Characters a stored screenshot's name may not hold: path separators, controls, and what Windows refuses in a file name.</summary>
    [GeneratedRegex("[\\\\/<>:\"|?*\\p{Cc}]")]
    private static partial Regex UnsafeName();

    [GeneratedRegex("[^\\p{L}\\p{N}]+")]
    private static partial Regex NonWord();

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex HexColor();
}
