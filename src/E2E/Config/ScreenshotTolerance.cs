// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Internal;

namespace E2E;

/// <summary>Upstream's <c>config/screenshot-tolerance.ts</c>: the <c>expect.toHaveScreenshot</c> config key, the tolerance every call starts from.</summary>
internal static class ScreenshotTolerance
{
    private static readonly string[] Keys = ["threshold", "maxDiffPixels", "maxDiffPixelRatio"];

    /// <summary>Upstream's <c>DEFAULT_TOLERANCE</c>.</summary>
    internal static readonly ImageTolerance Default = new(0.2, null, null);

    /// <summary>Upstream's <c>resolveScreenshotTolerance</c>: validates the <c>expect.toHaveScreenshot</c> config and resolves its defaults before any test runs.</summary>
    internal static ImageTolerance Resolve(JsonElement? value)
    {
        if (value is not { } raw)
        {
            return Default;
        }

        if (raw.ValueKind != JsonValueKind.Object)
        {
            throw Invalid("expect.toHaveScreenshot must be an object, got " + Command.DescribeValue(raw));
        }

        foreach (var member in raw.EnumerateObject())
        {
            if (!Keys.Contains(member.Name, StringComparer.Ordinal))
            {
                var hint = Suggestions.DidYouMean(member.Name, Keys);
                throw Invalid(
                    "expect.toHaveScreenshot has unknown key \""
                        + member.Name
                        + "\""
                        + (hint.Length == 0 ? "; expected one of " + string.Join(", ", Keys) : hint)
                );
            }
        }

        int? maxDiffPixels = null;
        if (raw.TryGetProperty("maxDiffPixels", out var pixels))
        {
            if (!IsPixelCount(pixels))
            {
                throw Invalid(
                    "expect.toHaveScreenshot.maxDiffPixels must be a whole number of pixels, 0 or more, got "
                        + Command.DescribeValue(pixels)
                );
            }

            maxDiffPixels = (int)Math.Min(pixels.GetDouble(), int.MaxValue);
        }

        return new ImageTolerance(
            Fraction("threshold", raw) ?? Default.Threshold,
            maxDiffPixels,
            Fraction("maxDiffPixelRatio", raw)
        );
    }

    /// <summary>Upstream's <c>isPixelCount</c>: whether <paramref name="value"/> is a <c>maxDiffPixels</c>, a whole number of pixels, 0 or more.</summary>
    internal static bool IsPixelCount(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number
        && value.TryGetDouble(out var number)
        && Math.Floor(number) == number
        && number >= 0;

    /// <summary>Upstream's <c>isFraction</c>: whether <paramref name="value"/> is a <c>threshold</c> or a <c>maxDiffPixelRatio</c>, a number from 0 to 1.</summary>
    internal static bool IsFraction(double value) => value is >= 0 and <= 1;

    /// <summary>A number key from 0 to 1.</summary>
    private static double? Fraction(string key, JsonElement parent)
    {
        if (!parent.TryGetProperty(key, out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) && IsFraction(number))
        {
            return number;
        }

        throw Invalid(
            "expect.toHaveScreenshot." + key + " must be a number from 0 to 1, got " + Command.DescribeValue(value)
        );
    }

    private static ConfigurationException Invalid(string message) => new("INVALID_CONFIG", message);
}
