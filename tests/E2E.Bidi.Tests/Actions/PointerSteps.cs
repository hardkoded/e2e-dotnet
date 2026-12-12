// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;

namespace E2E.Bidi.Tests.Actions;

/// <summary>Helpers of upstream's <c>actions.test.ts</c> that read the input a tab's browser received.</summary>
internal static class PointerSteps
{
    /// <summary>What the pointer did, in order: each button press and release, and each move with where it went. Upstream's <c>pointer</c>.</summary>
    public static string[] Pointer(IEnumerable<JsonElement> inputs) =>
        inputs
            .SelectMany(input => input.GetProperty("actions").EnumerateArray())
            .SelectMany(source => source.GetProperty("actions").EnumerateArray())
            .Where(each => each.GetProperty("type").GetString()!.StartsWith("pointer", StringComparison.Ordinal))
            .Select(each =>
                each.GetProperty("type").GetString() == "pointerMove"
                    ? string.Create(
                        CultureInfo.InvariantCulture,
                        $"move {each.GetProperty("x").GetDouble()},{each.GetProperty("y").GetDouble()}"
                    )
                    : each.GetProperty("type").GetString()!
            )
            .ToArray();

    /// <summary>The answers of a page whose node is ready for a click, with the box that <c>stableBox</c> reads each time it is asked. Upstream's <c>boxes</c>.</summary>
    public static Func<string, PageAnswer> Boxes(
        Func<(double X, double Y, bool Moving)> next,
        Func<bool>? enabled = null
    ) =>
        name =>
        {
            if (name == "stableBox")
            {
                var (x, y, moving) = next();
                return PageAnswer.Value(
                    new
                    {
                        box = new
                        {
                            x,
                            y,
                            width = 20,
                            height = 20,
                        },
                        moving,
                    }
                );
            }

            if (name == "checkEnabled")
            {
                return PageAnswer.Value(
                    enabled is null || enabled()
                        ? new { ok = true, reason = (string?)null }
                        : new { ok = false, reason = (string?)"it is disabled" }
                );
            }

            return name switch
            {
                "metrics" => PageAnswer.Value(new { width = 800, height = 600 }),
                "hitTest" => PageAnswer.Value(new { ok = true }),
                _ => PageAnswer.Value(null),
            };
        };
}
