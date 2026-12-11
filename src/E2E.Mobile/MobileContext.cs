// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Mobile;

/// <summary>
/// What <see cref="MobileContext.Metadata"/> names about the device a mobile context drives. Upstream's <c>MobileMetadata</c> (<c>mobile/device.ts</c>).
/// </summary>
/// <param name="DeviceId">The device id: a simulator UDID or an Android serial.</param>
/// <param name="DeviceName">The device's name, such as <c>iPhone 16</c>.</param>
/// <param name="Session">The raw driver session name.</param>
public sealed record MobileMetadata(string DeviceId, string DeviceName, string Session);

/// <summary>
/// The context of a mobile target: the app on one device, with its one screen and the deterministic device management of that device flat on it:
/// <c>context.SetLocaleAsync(...)</c>, <c>context.InstallAppAsync()</c>. <see cref="Metadata"/> names the device. Each call but <see cref="Locator"/> is a
/// <c>context.&lt;method&gt;</c> step. Upstream's <c>MobileContext</c> (<c>mobile/fixtures.ts</c>). The <see cref="Device"/> fixture is the deprecated alias of the
/// members here: the same object.
/// </summary>
public sealed class MobileContext : Context
{
    internal MobileContext(ContextInit init)
        : base(init) { }

    /// <summary>The engine's <see cref="EngineMembersSpec.ContextFactory"/>: what the harness builds a mobile target's context with.</summary>
    internal static Context Create(ContextInit init) => new MobileContext(init);

    /// <summary>The device the context drives, read from its bound device on each access. Fails with <c>INVALID_STATE</c> once the attempt has ended.</summary>
    public override MobileMetadata Metadata
    {
        get
        {
            var bound = Device.Session.BoundDevice;
            return new MobileMetadata(bound.DeviceId, bound.DeviceName, bound.Session);
        }
    }

    /// <summary>The deprecated alias of this context's members: the same calls, kept for tests written before the members moved onto the context.</summary>
    public Device Device => Members<Device>();

    /// <inheritdoc cref="Device.UnstableRaw"/>
    public RawDeviceSession UnstableRaw => Device.UnstableRaw;

    /// <inheritdoc cref="Device.Locator"/>
    public Locator Locator(string selector) => Device.Locator(selector);

    /// <inheritdoc cref="Device.Keyboard"/>
    public DeviceKeyboard Keyboard => Device.Keyboard;

    /// <inheritdoc cref="Device.SetNetworkAsync"/>
    public Task SetNetworkAsync(NetworkState state, CancellationToken cancellationToken = default) =>
        Device.SetNetworkAsync(state, cancellationToken);

    /// <inheritdoc cref="Device.SetAirplaneModeAsync"/>
    public Task SetAirplaneModeAsync(bool enabled, CancellationToken cancellationToken = default) =>
        Device.SetAirplaneModeAsync(enabled, cancellationToken);

    /// <inheritdoc cref="Device.SetPermissionAsync(DevicePermission, PermissionState, CancellationToken)"/>
    public Task SetPermissionAsync(
        DevicePermission permission,
        PermissionState state,
        CancellationToken cancellationToken = default
    ) => Device.SetPermissionAsync(permission, state, cancellationToken);

    /// <inheritdoc cref="Device.SetPermissionAsync(string?, string?, CancellationToken)"/>
    public Task SetPermissionAsync(string? permission, string? state, CancellationToken cancellationToken = default) =>
        Device.SetPermissionAsync(permission, state, cancellationToken);

    /// <inheritdoc cref="Device.SetLocationAsync"/>
    public Task SetLocationAsync(Coordinates coordinates, CancellationToken cancellationToken = default) =>
        Device.SetLocationAsync(coordinates, cancellationToken);

    /// <inheritdoc cref="Device.ClearLocationAsync"/>
    public Task ClearLocationAsync(CancellationToken cancellationToken = default) =>
        Device.ClearLocationAsync(cancellationToken);

    /// <inheritdoc cref="Device.SetAppearanceAsync"/>
    public Task SetAppearanceAsync(Appearance appearance, CancellationToken cancellationToken = default) =>
        Device.SetAppearanceAsync(appearance, cancellationToken);

    /// <inheritdoc cref="Device.SetLocaleAsync"/>
    public Task SetLocaleAsync(string locale, CancellationToken cancellationToken = default) =>
        Device.SetLocaleAsync(locale, cancellationToken);

    /// <inheritdoc cref="Device.SetOrientationAsync"/>
    public Task SetOrientationAsync(DeviceOrientation orientation, CancellationToken cancellationToken = default) =>
        Device.SetOrientationAsync(orientation, cancellationToken);

    /// <inheritdoc cref="Device.ViewportAsync"/>
    public Task<ViewportSize> ViewportAsync(CancellationToken cancellationToken = default) =>
        Device.ViewportAsync(cancellationToken);

    /// <inheritdoc cref="Device.FoldAsync"/>
    public Task FoldAsync(FoldPose pose, CancellationToken cancellationToken = default) =>
        Device.FoldAsync(pose, cancellationToken);

    /// <inheritdoc cref="Device.SetBiometricsAsync"/>
    public Task SetBiometricsAsync(
        BiometricSensor sensor,
        BiometricResult result,
        CancellationToken cancellationToken = default
    ) => Device.SetBiometricsAsync(sensor, result, cancellationToken);

    /// <inheritdoc cref="Device.EnrollBiometricsAsync"/>
    public Task EnrollBiometricsAsync(
        BiometricSensor sensor,
        bool enrolled,
        CancellationToken cancellationToken = default
    ) => Device.EnrollBiometricsAsync(sensor, enrolled, cancellationToken);

    /// <inheritdoc cref="Device.InstallAppAsync"/>
    public Task<InstalledApp> InstallAppAsync(
        string? appPath = null,
        InstallAppOptions? options = null,
        CancellationToken cancellationToken = default
    ) => Device.InstallAppAsync(appPath, options, cancellationToken);

    /// <inheritdoc cref="Device.UninstallAppAsync"/>
    public Task<bool> UninstallAppAsync(string? app = null, CancellationToken cancellationToken = default) =>
        Device.UninstallAppAsync(app, cancellationToken);

    /// <inheritdoc cref="Device.IsAppInstalledAsync"/>
    public Task<bool> IsAppInstalledAsync(string? app = null, CancellationToken cancellationToken = default) =>
        Device.IsAppInstalledAsync(app, cancellationToken);

    /// <inheritdoc cref="Device.OpenAppAsync"/>
    public Task OpenAppAsync(
        string app,
        OpenAppOptions? options = null,
        CancellationToken cancellationToken = default
    ) => Device.OpenAppAsync(app, options, cancellationToken);

    /// <inheritdoc cref="Device.OpenLinkAsync"/>
    public Task OpenLinkAsync(string url, string? app = null, CancellationToken cancellationToken = default) =>
        Device.OpenLinkAsync(url, app, cancellationToken);

    /// <inheritdoc cref="Device.CloseAppAsync"/>
    public Task CloseAppAsync(CancellationToken cancellationToken = default) => Device.CloseAppAsync(cancellationToken);

    /// <inheritdoc cref="Device.ClearKeychainAsync"/>
    public Task ClearKeychainAsync(CancellationToken cancellationToken = default) =>
        Device.ClearKeychainAsync(cancellationToken);

    /// <inheritdoc cref="Device.ForegroundAppAsync"/>
    public Task<ForegroundApp> ForegroundAppAsync(CancellationToken cancellationToken = default) =>
        Device.ForegroundAppAsync(cancellationToken);

    /// <inheritdoc cref="Device.HomeAsync"/>
    public Task HomeAsync(CancellationToken cancellationToken = default) => Device.HomeAsync(cancellationToken);

    /// <inheritdoc cref="Device.PressButtonAsync"/>
    public Task PressButtonAsync(HardwareButton button, CancellationToken cancellationToken = default) =>
        Device.PressButtonAsync(button, cancellationToken);

    /// <inheritdoc cref="Device.PressRemoteAsync"/>
    public Task PressRemoteAsync(RemoteKey key, CancellationToken cancellationToken = default) =>
        Device.PressRemoteAsync(key, cancellationToken);

    /// <inheritdoc cref="Device.ShakeAsync"/>
    public Task ShakeAsync(CancellationToken cancellationToken = default) => Device.ShakeAsync(cancellationToken);

    /// <inheritdoc cref="Device.BackAsync"/>
    public Task BackAsync(CancellationToken cancellationToken = default) => Device.BackAsync(cancellationToken);

    /// <inheritdoc cref="Device.LockAsync"/>
    public Task LockAsync(CancellationToken cancellationToken = default) => Device.LockAsync(cancellationToken);

    /// <inheritdoc cref="Device.UnlockAsync"/>
    public Task UnlockAsync(CancellationToken cancellationToken = default) => Device.UnlockAsync(cancellationToken);

    /// <inheritdoc cref="Device.AlertAsync"/>
    public Task AlertAsync(AlertAction action, CancellationToken cancellationToken = default) =>
        Device.AlertAsync(action, cancellationToken);

    /// <inheritdoc cref="Device.DismissKeyboardAsync"/>
    public Task DismissKeyboardAsync(CancellationToken cancellationToken = default) =>
        Device.DismissKeyboardAsync(cancellationToken);

    /// <inheritdoc cref="Device.IsKeyboardShownAsync"/>
    public Task<bool> IsKeyboardShownAsync(CancellationToken cancellationToken = default) =>
        Device.IsKeyboardShownAsync(cancellationToken);

    /// <inheritdoc cref="Device.ClipboardAsync"/>
    public Task<string> ClipboardAsync(CancellationToken cancellationToken = default) =>
        Device.ClipboardAsync(cancellationToken);

    /// <inheritdoc cref="Device.SetClipboardAsync"/>
    public Task SetClipboardAsync(string text, CancellationToken cancellationToken = default) =>
        Device.SetClipboardAsync(text, cancellationToken);
}
