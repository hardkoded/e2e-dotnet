// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental.Core;
using CorePoint = E2E.MobileExperimental.Core.Point;

namespace E2E.MobileExperimental;

/// <summary>Upstream's <c>actions.ts</c>.</summary>
internal static class Actions
{
    /// <summary>Upstream's <c>DEFAULT_LONG_PRESS_MS</c>.</summary>
    public const double DefaultLongPressMs = 1_000;

    /// <summary>Upstream's <c>DEFAULT_SWIPE_MS</c>.</summary>
    private const double DefaultSwipeMs = 300;

    /// <summary>Upstream's <c>MAX_TAP_COUNT</c>.</summary>
    public const int MaxTapCount = 200;

    /// <summary>Upstream's <c>DEVICE_ACTIONS</c>.</summary>
    public static IReadOnlyList<string> DeviceActions { get; } =
    [
        "tap",
        "doubleTap",
        "multiTap",
        "longPress",
        "fill",
        "clear",
        "press",
        "check",
        "uncheck",
        "focus",
        "hover",
        "dragTo",
        "swipe",
        "scrollTo",
        "scrollIntoView",
    ];

    /// <summary>Upstream's <c>DEVICE_POINTER_ACTIONS</c>.</summary>
    public static IReadOnlyList<string> DevicePointerActions { get; } = ["tap", "doubleTap", "longPress", "swipeTo"];

    public static Task<object?> PointerInteraction(
        IOpenMobileDriver driver,
        E2E.Engine.Point at,
        PointerAction action,
        InputBudget input
    )
    {
        ArgumentNullException.ThrowIfNull(driver);
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(input);
        var point = new CorePoint(at.X, at.Y);
        return action switch
        {
            PointerAction.Tap => input.Send(call => driver.Tap(new TapParams { Point = point }, call)),
            PointerAction.DoubleTap => input.Send(call =>
                driver.MultiTap(new MultiTapParams { Point = point, Count = 2 }, call)
            ),
            PointerAction.LongPress longPress => LongPress(longPress),
            PointerAction.SwipeTo swipeTo => SwipeTo(swipeTo),
            _ => throw Support.Unsupported(
                $"a device surface cannot perform \"{EngineActionKinds.Of(action)}\" at a bare point"
            ),
        };

        Task<object?> LongPress(PointerAction.LongPress longPress)
        {
            var durationMs = longPress.Duration?.TotalMilliseconds ?? DefaultLongPressMs;
            return input.Send(
                call => driver.LongPress(new LongPressParams { Point = point, DurationMs = (uint)durationMs }, call),
                durationMs
            );
        }

        Task<object?> SwipeTo(PointerAction.SwipeTo swipeTo)
        {
            var durationMs = swipeTo.Duration?.TotalMilliseconds ?? DefaultSwipeMs;
            var to = new CorePoint(swipeTo.Target.X, swipeTo.Target.Y);
            return input.Swipe(
                call =>
                    driver.Swipe(
                        new SwipeParams
                        {
                            From = point,
                            To = to,
                            DurationMs = (uint)durationMs,
                        },
                        call
                    ),
                durationMs
            );
        }
    }
}
