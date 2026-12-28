// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental;

/// <summary>Upstream's <c>buttons.ts</c>.</summary>
internal static class Buttons
{
    /// <summary>Upstream's <c>HARDWARE_BUTTONS</c>.</summary>
    private static readonly HardwareButton[] s_hardwareButtons =
    [
        HardwareButton.VolumeUp,
        HardwareButton.VolumeDown,
        HardwareButton.Power,
    ];

    /// <summary>The name the wire and the docs know a hardware button by.</summary>
    public static string WireName(this HardwareButton button) =>
        button switch
        {
            HardwareButton.VolumeUp => "volume-up",
            HardwareButton.VolumeDown => "volume-down",
            HardwareButton.Power => "power",
            _ => throw new ArgumentOutOfRangeException(nameof(button), button, "Unknown hardware button."),
        };

    /// <summary>Throws <c>INVALID_ARGUMENT</c> unless <paramref name="button"/> is one of the hardware buttons. Upstream's <c>requireHardwareButton</c>.</summary>
    public static void RequireHardwareButton(HardwareButton button)
    {
        if (Array.IndexOf(s_hardwareButtons, button) >= 0)
        {
            return;
        }

        throw new TestException(
            "INVALID_ARGUMENT",
            $"context.pressButton({(int)button}): not a hardware button; press one of {string.Join(", ", s_hardwareButtons.Select(WireName))}"
        );
    }
}
