// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.MobileExperimental.Core.IosSim;

// Upstream's `ios_sim/hid.rs`. Sending input is not ported yet: only where a point is on the upright screen is here.

internal static class Hid
{
    /// <summary>
    /// A point of the interface as the user sees it, on the screen held upright, which is how touches are reported however
    /// the device is turned. <paramref name="size"/> is the upright screen.
    /// </summary>
    public static Point Upright(Point point, Orientation orientation, ViewportSize size)
    {
        var (x, y) = point;
        return orientation switch
        {
            Orientation.PortraitUpsideDown => new Point(size.Width - x, size.Height - y),
            Orientation.LandscapeLeft => new Point(size.Width - y, x),
            Orientation.LandscapeRight => new Point(y, size.Height - x),
            _ => point,
        };
    }
}
