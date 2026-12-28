// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental;

/// <summary>
/// The settle and transition budgets and the screenshot and video flags a surface runs with. Upstream's <c>SurfaceSettings</c>;
/// <see cref="From"/> is its <c>surfaceSettings</c>, renamed because a member cannot share its type's name.
/// </summary>
internal sealed record SurfaceSettings(
    double? SettleQuietMs,
    double TransitionMs,
    bool InteractiveSnapshots,
    bool ShowTouches
)
{
    /// <summary>Upstream's <c>DEFAULT_TRANSITION_MS</c>.</summary>
    public const double DefaultTransitionMs = 500;

    /// <summary>Upstream's <c>DEFAULT_SETTLE_QUIET_MS</c>.</summary>
    private const double DefaultSettleQuietMs = 150;

    /// <summary>
    /// Reads the settings of <paramref name="options"/>, refusing a budget that cannot work. Upstream's <c>surfaceSettings</c>;
    /// its <c>rejectUnknownKeys</c> has no counterpart, because a typed <see cref="MobileOptions"/> holds no unknown keys.
    /// </summary>
    public static SurfaceSettings From(MobileOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        CheckCoordinates(options);
        return new SurfaceSettings(
            SettleQuietMsOf(options),
            TransitionMsOf(options),
            InteractiveSnapshotsOf(options),
            options.VideoTouches
        );
    }

    private static double TransitionMsOf(MobileOptions options)
    {
        var budget = options.Transition ?? DefaultTransitionMs;
        if (budget < 0)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "mobile: `transition` must be a non-negative integer of milliseconds"
            );
        }

        return budget;
    }

    private static double? SettleQuietMsOf(MobileOptions options)
    {
        if (options.SkipSettle)
        {
            return null;
        }

        var quietMs = options.Settle ?? DefaultSettleQuietMs;
        if (quietMs < 0)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "mobile: `settle` must be a non-negative integer of milliseconds, or false"
            );
        }

        return quietMs;
    }

    private static bool InteractiveSnapshotsOf(MobileOptions options)
    {
        if (!Enum.IsDefined(options.Snapshot))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"mobile: `snapshot` must be 'full' or 'interactive', got {((int)options.Snapshot).ToString(CultureInfo.InvariantCulture)}"
            );
        }

        return options.Snapshot == SnapshotMode.Interactive;
    }

    private static void CheckCoordinates(MobileOptions options)
    {
        if (options.Coordinates is not { } coordinates)
        {
            return;
        }

        if (options.Platform != Platform.Android)
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                "mobile: `coordinates` is Android only; iOS always uses points, so leave it out"
            );
        }

        if (!Enum.IsDefined(coordinates))
        {
            throw new ConfigurationException(
                "INVALID_CONFIG",
                $"mobile: `coordinates` must be 'dp' or 'px', got {((int)coordinates).ToString(CultureInfo.InvariantCulture)}"
            );
        }
    }
}
