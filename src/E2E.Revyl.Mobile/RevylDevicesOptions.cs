// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Revyl.Mobile;

/// <summary>What <see cref="RevylDevices"/> takes (upstream's <c>RevylOptions</c>): the build Revyl installs, and the device model it runs on.</summary>
public sealed record RevylDevicesOptions
{
    /// <summary>
    /// <c>https</c> URL Revyl downloads the build from when it starts each device: an iOS simulator build (<c>.app</c> zipped) or an
    /// Android <c>.apk</c>. A local path is refused, since Revyl cannot read it; name a local build with the target's
    /// <c>App.AppPath</c> instead. Null, the device starts with no app, and the target's <c>App.AppPath</c>, when it has one, is
    /// installed on it.
    /// </summary>
    public string? App { get; init; }

    /// <summary>Device model as Revyl lists it: <c>iPhone 17 Pro Max</c>, <c>Pixel 7</c>.</summary>
    public required string Device { get; init; }

    /// <summary>OS version as Revyl lists it for that model: <c>iOS 27.0</c>, <c>Android 14</c>. Null, Revyl's default for the model.</summary>
    public string? OsVersion { get; init; }
}
