// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Internal;

/// <summary>Helpers for building and validating engine swipe actions. Upstream's <c>internal/swipe.ts</c>.</summary>
internal static class Swipe
{
    /// <summary>Default swipe distance: half the container, matching Maestro's default. Upstream's <c>SWIPE.distance</c>.</summary>
    public const double DefaultDistance = 0.5;

    /// <summary>Default touch drag duration: 400 ms, matching Maestro's default. Upstream's <c>SWIPE.durationMs</c>.</summary>
    public static readonly TimeSpan DefaultDuration = TimeSpan.FromMilliseconds(400);

    /// <summary>
    /// Cap on the best-effort <c>scrollIntoView</c> at the end of a search. Ten seconds leaves room for a device to wait out a transition,
    /// confirm the screen has stopped moving, run one or two 800 ms drags, and settle. Upstream's <c>SCROLL_INTO_VIEW_LIMIT_MS</c>.
    /// </summary>
    public static readonly TimeSpan ScrollIntoViewLimit = TimeSpan.FromMilliseconds(10_000);

    /// <summary>
    /// Builds a validated <see cref="LocatorAction.Swipe"/>, filling unset <paramref name="distance"/> and <paramref name="duration"/> fields
    /// from the defaults. Throws <c>INVALID_ARGUMENT</c> naming <paramref name="api"/> when any field is out of range. Upstream's
    /// <c>swipeAction</c>.
    /// </summary>
    public static LocatorAction.Swipe Action(
        string api,
        ScrollDirection direction,
        double? distance,
        TimeSpan? duration,
        double defaultDistance,
        TimeSpan defaultDuration
    )
    {
        if (!Enum.IsDefined(direction))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                $"{api} direction must be 'up', 'down', 'left', or 'right', got {(int)direction}"
            );
        }

        var chosen = distance ?? defaultDistance;
        if (!double.IsFinite(chosen) || !(chosen > 0 && chosen <= 1))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                $"{api} distance must be a number above 0 and at most 1, got {Text(chosen)}"
            );
        }

        return new LocatorAction.Swipe(direction, chosen, ValidateSwipeDuration(api, duration) ?? defaultDuration);
    }

    /// <summary>
    /// Validates a swipe <paramref name="duration"/> from 16 to 10000 ms, or returns null when unset. Upstream's
    /// <c>validateSwipeDuration</c>.
    /// </summary>
    public static TimeSpan? ValidateSwipeDuration(string api, TimeSpan? duration)
    {
        if (duration is not { } length)
        {
            return null;
        }

        var milliseconds = length.TotalMilliseconds;
        return milliseconds != Math.Floor(milliseconds) || milliseconds < 16 || milliseconds > 10_000
            ? throw new TestException(
                "INVALID_ARGUMENT",
                $"{api} duration must be an integer from 16 through 10000, got "
                    + milliseconds.ToString(System.Globalization.CultureInfo.InvariantCulture)
            )
            : length;
    }

    /// <summary>
    /// Reports whether <c>scrollIntoView</c> failed for a soft reason, so the search should re-check visibility instead of failing: either
    /// its budget ran out or the engine rejected it as <c>NOT_ACTIONABLE</c>, such as on a moving node. Upstream's
    /// <c>scrollIntoViewGaveUp</c>.
    /// </summary>
    public static bool ScrollIntoViewGaveUp(Exception cause) =>
        Time.IsOperationTimeout(cause)
        || Time.IsInputBudgetTimeout(cause)
        || cause is EngineException { Code: EngineErrorCodes.NotActionable };

    private static string Text(double value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
