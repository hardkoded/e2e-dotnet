// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental;

// Upstream's `options.ts`. Its `MobilePlatform` is the core's `Platform`, and its `DevicePermission` the core's `Permission` without `All`.

/// <summary>What an observation captures. Upstream's <c>snapshot</c>, <c>'full' | 'interactive'</c>.</summary>
internal enum SnapshotMode
{
    Full,
    Interactive,
}

/// <summary>
/// The app a mobile target tests: an installed app by <see cref="BundleId"/>, or a build by <see cref="AppPath"/>. Upstream's
/// <c>MobileAppOptions</c>.
/// </summary>
internal record MobileAppOptions
{
    public string? BundleId { get; init; }

    public string? AppPath { get; init; }

    /// <summary>Upstream's <c>launchArguments</c> in its list form; at most one of this and <see cref="LaunchArgumentValues"/> is set.</summary>
    public IReadOnlyList<string>? LaunchArguments { get; init; }

    /// <summary>Upstream's <c>launchArguments</c> in its object form.</summary>
    public IReadOnlyDictionary<string, LaunchArgumentValue?>? LaunchArgumentValues { get; init; }

    public LaunchPermissions? Permissions { get; init; }

    public string? LinkBase { get; init; }
}

/// <summary>
/// Permissions an app holds when it launches, by name, or every one the platform can grant. Upstream's <c>LaunchPermissions</c>: on
/// Android <see cref="All"/> is each runtime permission the app declares, and on an iOS simulator each privacy service the runtime
/// can set, location <c>always</c> included.
/// </summary>
internal sealed class LaunchPermissions
{
    private LaunchPermissions(IReadOnlyDictionary<Permission, PermissionState>? named) => Named = named;

    /// <summary>Upstream's <c>'all'</c>.</summary>
    public static LaunchPermissions All { get; } = new(null);

    /// <summary>The permissions by name, or null for <see cref="All"/>.</summary>
    public IReadOnlyDictionary<Permission, PermissionState>? Named { get; }

    public static LaunchPermissions Of(IReadOnlyDictionary<Permission, PermissionState> named)
    {
        ArgumentNullException.ThrowIfNull(named);
        return new LaunchPermissions(named);
    }
}

/// <summary>Settings for the app and the device. Upstream's <c>MobileOptions</c>.</summary>
internal sealed record MobileOptions
{
    /// <summary>Upstream's <c>DEVICE_PERMISSIONS</c>: every permission the engine can grant, deny, or reset on an app.</summary>
    public static IReadOnlyList<Permission> DevicePermissions { get; } =
    [.. Enum.GetValues<Permission>().Where(permission => permission != Permission.All)];

    public required MobileAppOptions App { get; init; }

    /// <summary>Platform the target's device runs.</summary>
    public required Platform Platform { get; init; }

    /// <summary>
    /// Devices to use, each a simulator or emulator by name, simulator UDID, emulator serial (<c>emulator-5554</c>), or a connected
    /// phone by name, by its UDID on iOS or its adb serial on Android; <c>apksim:&lt;instance&gt;</c> runs the APK as an unsandboxed
    /// process of this computer, and is only ever used when it is named. A list is a pool: at most one worker per entry.
    /// <c>E2E_DEVICE</c> names one device in place of this option. Null uses every booted device of the platform. Upstream's
    /// <c>device</c>, a string or a list of them: one string is a list of one.
    /// </summary>
    public IReadOnlyList<string>? Device { get; init; }

    /// <summary>Prefix of the session's name, <c>e2e</c> by default.</summary>
    public string? Session { get; init; }

    /// <summary>
    /// What an observation captures. <c>Full</c> (the default) includes static text, so judgments can read values; <c>Interactive</c>
    /// keeps only actionable nodes and is cheaper on screens with long lists.
    /// </summary>
    public SnapshotMode Snapshot { get; init; } = SnapshotMode.Full;

    /// <summary>
    /// The unit of element boxes, the viewport, and points on Android, <c>Dp</c> when null. Android only: iOS always uses points,
    /// and an iOS target that sets it fails with <c>INVALID_CONFIG</c>.
    /// </summary>
    public AndroidCoordinates? Coordinates { get; init; }

    /// <summary>
    /// How long, in milliseconds, the UI must hold still after a tap, fill, screen scroll, or back before the agent observes again;
    /// null is the default of 150. Upstream's <c>settle</c> as a number.
    /// </summary>
    public int? Settle { get; init; }

    /// <summary>.NET-only: upstream's <c>settle: false</c>, which skips the wait. C# has no union type.</summary>
    public bool SkipSettle { get; init; }

    /// <summary>
    /// Milliseconds a test step may wait after the last action for the screen to finish changing before acting on a control; null is
    /// the default of 500, and 0 turns transition waits off.
    /// </summary>
    public int? Transition { get; init; }

    /// <summary>Whether a video the engine records marks where a finger touches the screen.</summary>
    public bool VideoTouches { get; init; }
}
