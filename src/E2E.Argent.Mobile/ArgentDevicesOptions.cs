// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Argent.Mobile;

/// <summary>What <see cref="ArgentDevices"/> takes (upstream's <c>ArgentOptions</c>).</summary>
public sealed record ArgentDevicesOptions
{
    /// <summary>
    /// Device to lease. On iOS, a simulator name, such as <c>iPhone 17 Pro</c>; on Android, a preset id, such as <c>pixel_tablet</c>.
    /// Defaults to a booted iOS simulator, else the first iOS on the newest iOS; on Android, Argent Cloud's default phone.
    /// </summary>
    public string? Device { get; init; }

    /// <summary>Android API level to lease, such as <c>36</c>. Android only. Defaults to Argent Cloud's default level for the device.</summary>
    public int? ApiLevel { get; init; }

    /// <summary>Seconds to wait for a free device. Defaults to 600.</summary>
    public int? AcquireTimeout { get; init; }

    /// <summary>Local ports the device reaches on this machine, such as a Metro dev server's <c>8081</c>.</summary>
    public IReadOnlyList<int>? ReversePorts { get; init; }

    /// <summary>
    /// Path to an <c>argent-cloud</c> executable, resolved against the project root. Defaults to <c>ARGENT_CLOUD_BIN</c> in the run
    /// environment, then the <c>argent-cloud</c> npm package this provider installs into its cache. Upstream's <c>argentCloud</c>.
    /// </summary>
    public string? ArgentCloud { get; init; }
}
