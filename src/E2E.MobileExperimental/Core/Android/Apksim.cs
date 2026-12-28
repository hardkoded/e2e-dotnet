// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.MobileExperimental.Core.Android;

/// <summary>
/// Upstream's <c>android/apksim</c>. Only the ids are ported here, which pick the backend; the backend comes with #4650.
/// </summary>
internal static class Apksim
{
    private const string Prefix = "apksim:";

    /// <summary>The instance a device id names, and null for an ADB serial.</summary>
    public static string? InstanceOf(string deviceId) =>
        deviceId.StartsWith(Prefix, StringComparison.Ordinal) ? deviceId[Prefix.Length..] : null;

    /// <summary>The device id of an instance.</summary>
    public static string IdOf(string instance) => $"{Prefix}{instance}";
}
