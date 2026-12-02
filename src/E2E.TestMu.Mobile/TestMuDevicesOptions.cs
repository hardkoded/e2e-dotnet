// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.TestMu.Mobile;

/// <summary>Whether TestMu AI leases an emulator or simulator, or a real device (upstream's <c>deviceType</c>).</summary>
public enum TestMuDeviceType
{
    /// <summary>An Android emulator or iOS simulator. The default.</summary>
    Virtual,

    /// <summary>A real device.</summary>
    Real,
}

/// <summary>The orientation a TestMu AI device starts in.</summary>
public enum TestMuOrientation
{
    Portrait,
    Landscape,
}

/// <summary>
/// What <see cref="TestMuDevices"/> takes (upstream's <c>TestmuOptions</c>): the device, its OS version, and the app TestMu AI installs on
/// it.
/// </summary>
public sealed record TestMuDevicesOptions
{
    /// <summary>Device name exactly as TestMu AI's catalog lists it: <c>Galaxy S22 Ultra 5G</c>, <c>iPhone 16</c>.</summary>
    public required string Device { get; init; }

    /// <summary>OS version exactly as the catalog lists it for that device: <c>14</c> on Android, <c>18.0</c> on a virtual iOS device, <c>18</c> on a real one.</summary>
    public required string OsVersion { get; init; }

    /// <summary>
    /// The build TestMu AI installs on every session: an <c>lt://</c> app id, an <c>https</c> URL, or a local path, resolved against the
    /// project root and uploaded when the lease is allocated.
    /// </summary>
    public required string App { get; init; }

    /// <summary><see cref="TestMuDeviceType.Virtual"/> (default) for an emulator or simulator, <see cref="TestMuDeviceType.Real"/> for a real device.</summary>
    public TestMuDeviceType? DeviceType { get; init; }

    /// <summary>Dashboard project the sessions are grouped under. Defaults to <c>e2e</c>.</summary>
    public string? Project { get; init; }

    /// <summary>Dashboard build the sessions are grouped under. Defaults to the run id.</summary>
    public string? Build { get; init; }

    /// <summary>
    /// Name of every session on the dashboard, with <c>-&lt;slot&gt;</c> appended when the target leases more than one device, so each
    /// slot's session has its own. Defaults to <c>e2e-&lt;run id&gt;-&lt;target&gt;-&lt;slot&gt;</c>. Slots count from 1.
    /// </summary>
    public string? SessionName { get; init; }

    /// <summary>Orientation the device starts in; absent, the device's default.</summary>
    public TestMuOrientation? Orientation { get; init; }

    /// <summary>Country the device's IP geolocates to, as a code TestMu AI takes: <c>US</c>, <c>FR</c>.</summary>
    public string? GeoLocation { get; init; }

    /// <summary>The device's time zone, as TestMu AI takes it: <c>UTC+05:30</c>.</summary>
    public string? Timezone { get; init; }

    /// <summary>The device's language, as a language code: <c>fr</c>.</summary>
    public string? Language { get; init; }

    /// <summary>The device's locale: <c>fr_FR</c>.</summary>
    public string? Locale { get; init; }

    /// <summary>Appium version TestMu AI starts for the session; absent, its default for the device.</summary>
    public string? AppiumVersion { get; init; }
}
