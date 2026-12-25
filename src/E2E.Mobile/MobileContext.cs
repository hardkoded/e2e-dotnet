// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Mobile;

/// <summary>
/// The context a <see cref="MobileEngineAdapter"/> builds for a mobile target: the app on one device, with the deterministic device management of
/// that device flat on it: <c>context.SetLocaleAsync(...)</c>, <c>context.HomeAsync()</c>. <see cref="Metadata"/> names the device. Each call is a
/// <c>context.&lt;method&gt;</c> step. The app's builds are <c>app.Members&lt;MobileApp&gt;()</c>, the screen's viewport and selector are
/// <c>screen.Members&lt;MobileScreenMembers&gt;()</c>, the keyboard is <c>screen.Keyboard</c>, and app lifecycle is <c>App.OpenAsync()</c> and
/// <c>App.CloseAsync()</c>. Upstream's <c>MobileContext</c> (<c>mobile/fixtures.ts</c>). A contract-v2 mobile handle returns the core
/// <c>Context</c>, whose same device members are <see cref="Device"/> via <c>context.Members&lt;Device&gt;()</c> and the deprecated <c>device</c> alias.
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

    internal Device Device => Members<Device>();

    /// <inheritdoc cref="Device.UnstableRaw"/>
    public RawDeviceSession UnstableRaw => Device.UnstableRaw;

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

    /// <inheritdoc cref="Device.LockAsync"/>
    public Task LockAsync(CancellationToken cancellationToken = default) => Device.LockAsync(cancellationToken);

    /// <inheritdoc cref="Device.UnlockAsync"/>
    public Task UnlockAsync(CancellationToken cancellationToken = default) => Device.UnlockAsync(cancellationToken);

    /// <inheritdoc cref="Device.IsLockedAsync"/>
    public Task<bool> IsLockedAsync(CancellationToken cancellationToken = default) =>
        Device.IsLockedAsync(cancellationToken);

    /// <inheritdoc cref="Device.AlertAsync"/>
    public Task AlertAsync(AlertAction action, CancellationToken cancellationToken = default) =>
        Device.AlertAsync(action, cancellationToken);

    /// <inheritdoc cref="Device.ClipboardAsync"/>
    public Task<string> ClipboardAsync(CancellationToken cancellationToken = default) =>
        Device.ClipboardAsync(cancellationToken);

    /// <inheritdoc cref="Device.SetClipboardAsync"/>
    public Task SetClipboardAsync(string text, CancellationToken cancellationToken = default) =>
        Device.SetClipboardAsync(text, cancellationToken);
}
