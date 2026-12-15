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

    /// <summary>The answers of a page whose node is ready for a click, with the box that <c>probeActionable</c> reads each time it is asked. Upstream's <c>boxes</c>.</summary>
    public static Func<string, PageAnswer> Boxes(
        Func<(double X, double Y, bool Moving)> next,
        Func<bool>? enabled = null
    ) =>
        name =>
        {
            if (name != "probeActionable")
            {
                return PageAnswer.Value(null);
            }

            if (enabled is not null && !enabled())
            {
                return PageAnswer.Value(new { ok = false, reason = "it is disabled" });
            }

            var (x, y, moving) = next();
            if (moving)
            {
                return PageAnswer.Value(new { ok = false, reason = "it is still moving" });
            }

            return PageAnswer.Value(
                new
                {
                    ok = true,
                    point = new { x = x + 10, y = y + 10 },
                    ownBox = new
                    {
                        x,
                        y,
                        width = 20,
                        height = 20,
                    },
                }
            );
        };
}
