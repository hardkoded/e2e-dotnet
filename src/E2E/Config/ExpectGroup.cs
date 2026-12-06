// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Internal;

namespace E2E;

/// <summary>Upstream's <c>config/expect-group.ts</c>: the <c>expect</c> config key, the defaults of the matchers.</summary>
internal static class ExpectGroup
{
    private static readonly string[] Keys = ["toHaveScreenshot"];

    /// <summary>Upstream's <c>resolveExpectConfig</c>: validates the <c>expect</c> config and resolves its defaults before any test runs. Returns the <c>toHaveScreenshot</c> tolerance.</summary>
    internal static ImageTolerance ResolveExpectConfig(JsonElement? value)
    {
        if (value is not { } raw)
        {
            return ScreenshotTolerance.Resolve(null);
        }

        if (raw.ValueKind != JsonValueKind.Object)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "expect must be an object, got " + Command.DescribeValue(raw)
            );
        }

        foreach (var member in raw.EnumerateObject())
        {
            if (!Keys.Contains(member.Name, StringComparer.Ordinal))
            {
                var hint = Suggestions.DidYouMean(member.Name, Keys);
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    "expect has unknown key \""
                        + member.Name
                        + "\""
                        + (hint.Length == 0 ? "; expected one of " + string.Join(", ", Keys) : hint)
                );
            }
        }

        return ScreenshotTolerance.Resolve(
            raw.TryGetProperty("toHaveScreenshot", out var tolerance) ? tolerance : null
        );
    }
}
