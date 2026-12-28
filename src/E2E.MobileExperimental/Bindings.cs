// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental;

/// <summary>The local device one worker slot drives.</summary>
/// <param name="Device">The device's name.</param>
/// <param name="DeviceId">The device's id: a simulator or iPhone's UDID, an Android serial, or an <c>apksim:</c> instance.</param>
internal sealed record SlotBinding(string Device, string DeviceId);

/// <summary>One device a worker drives. JSON only, since a worker can start in a different process.</summary>
/// <param name="Binding">The device.</param>
/// <param name="Session">The session's name, made from the run and the slot.</param>
/// <param name="ReceiptDir">Shared by replacement workers even if their temporary directories differ.</param>
internal sealed record MobileResource(SlotBinding Binding, string Session, string? ReceiptDir = null);

/// <summary>Upstream's `bindings.ts`.</summary>
internal static partial class Bindings
{
    public static string ReservationId(Platform platform, string id) =>
        platform == Platform.Ios ? id.ToUpperInvariant() : id;

    public static bool IsEmulatorSerial(string id) => EmulatorSerial().IsMatch(id);

    public static bool IsApksimId(string id) => id.StartsWith("apksim:", StringComparison.Ordinal);

    public static bool ReadsAsDeviceId(string device) =>
        Udid().IsMatch(device) || IsEmulatorSerial(device) || IsApksimId(device);

    [GeneratedRegex(
        @"^[0-9A-F]{8}-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{12}\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex Udid();

    [GeneratedRegex(@"^emulator-[0-9]+\z")]
    private static partial Regex EmulatorSerial();
}
