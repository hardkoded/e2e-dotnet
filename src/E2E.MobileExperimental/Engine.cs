// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.MobileExperimental;

/// <summary>Select one local device by name, simulator UDID or Android serial for this launch. Upstream's <c>MobileLaunchOptions</c>.</summary>
internal sealed record MobileLaunchOptions
{
    /// <summary>The device name, UDID, or serial.</summary>
    public required string Device { get; init; }
}
