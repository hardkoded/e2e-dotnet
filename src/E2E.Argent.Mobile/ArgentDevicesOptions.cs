// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Argent.Mobile;

/// <summary>What <see cref="ArgentDevices"/> takes (upstream's <c>ArgentOptions</c>).</summary>
public sealed record ArgentDevicesOptions
{
    /// <summary>Simulator to lease by name, such as <c>iPhone 17 Pro</c>. Defaults to a booted iPhone, else the first iPhone on the newest iOS.</summary>
    public string? Device { get; init; }

    /// <summary>Seconds to wait for a free machine. Defaults to 600.</summary>
    public int? AcquireTimeout { get; init; }

    /// <summary>Local ports the simulator reaches on this machine, such as a Metro dev server's <c>8081</c>.</summary>
    public IReadOnlyList<int>? ReversePorts { get; init; }

    /// <summary>
    /// Path to an <c>argent-cloud</c> executable, resolved against the project root. Defaults to <c>ARGENT_CLOUD_BIN</c> in the run
    /// environment, then the <c>argent-cloud</c> npm package this provider installs into its cache. Upstream's <c>argentCloud</c>.
    /// </summary>
    public string? ArgentCloud { get; init; }
}
