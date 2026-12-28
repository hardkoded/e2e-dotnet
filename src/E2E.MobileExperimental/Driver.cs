// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental;

// Upstream's `driver.ts`. Its `DriverOperation` and `OPERATIONS` list the methods to build a proxy from, which an interface
// does here.

/// <summary>What every driver call carries: when to give up, and the signal that stops it.</summary>
/// <param name="TimeoutMs">The call answers <c>TIMEOUT</c> after this long.</param>
/// <param name="Signal">Stops the call: it sends no input from then on, though what it sent stays sent.</param>
internal record DriverCall(double TimeoutMs, CancellationToken Signal)
{
    /// <summary>The time the call has when it is read, so a call that bounds several operations gives each what is left.</summary>
    public virtual double TimeoutMs { get; init; } = TimeoutMs;
}

/// <summary>
/// Every operation on an open device. A call never rejects: it answers <c>{ ok: true, value }</c>, or <c>{ ok: false, error }</c>,
/// where <c>error.delivered</c> says that input may have reached the device. The engine never sends such a call again.
/// </summary>
internal interface IMobileDriverOperations
{
    Task<Envelope<ForegroundAppInfo>> OpenApp(AppOpenParams parameters, DriverCall call);

    Task<Envelope<object?>> CloseApp(string bundleId, DriverCall call);

    Task<Envelope<InstalledAppInfo>> InstallApp(AppInstallParams parameters, DriverCall call);

    Task<Envelope<bool>> UninstallApp(string bundleId, DriverCall call);

    Task<Envelope<IReadOnlyList<InstalledAppInfo>>> ListApps(DriverCall call);

    Task<Envelope<object?>> ClearAppData(string bundleId, DriverCall call);

    Task<Envelope<ForegroundAppInfo?>> ForegroundApp(DriverCall call);

    Task<Envelope<RawSnapshot>> Snapshot(SnapshotParams parameters, DriverCall call);

    Task<Envelope<ScreenshotResult>> Screenshot(ScreenshotParams parameters, DriverCall call);

    Task<Envelope<SettleResult>> Settle(SettleParams parameters, DriverCall call);

    Task<Envelope<object?>> Tap(TapParams parameters, DriverCall call);

    Task<Envelope<object?>> MultiTap(MultiTapParams parameters, DriverCall call);

    Task<Envelope<object?>> LongPress(LongPressParams parameters, DriverCall call);

    Task<Envelope<object?>> Hover(Point point, DriverCall call);

    Task<Envelope<object?>> Swipe(SwipeParams parameters, DriverCall call);

    Task<Envelope<object?>> Drag(DragParams parameters, DriverCall call);

    Task<Envelope<object?>> Fill(FillParams parameters, DriverCall call);

    Task<Envelope<object?>> TypeText(TypeParams parameters, DriverCall call);

    Task<Envelope<object?>> PressKey(PressKeyParams parameters, DriverCall call);

    Task<Envelope<object?>> DismissKeyboard(DriverCall call);

    Task<Envelope<object?>> Back(DriverCall call);

    Task<Envelope<object?>> Home(DriverCall call);

    Task<Envelope<object?>> PressButton(HardwareButton button, DriverCall call);

    Task<Envelope<object?>> PressRemote(RemoteKey key, DriverCall call);

    Task<Envelope<object?>> Alert(AlertAction action, DriverCall call);

    Task<Envelope<object?>> Shake(DriverCall call);

    Task<Envelope<object?>> Lock(DriverCall call);

    Task<Envelope<object?>> Unlock(DriverCall call);

    Task<Envelope<bool>> IsLocked(DriverCall call);

    Task<Envelope<object?>> SetPermission(PermissionParams parameters, DriverCall call);

    Task<Envelope<object?>> SetLocation(LocationParams parameters, DriverCall call);

    Task<Envelope<object?>> ClearLocation(DriverCall call);

    Task<Envelope<object?>> SetAppearance(Appearance appearance, DriverCall call);

    Task<Envelope<LocaleChange>> SetLocale(string? locale, DriverCall call);

    Task<Envelope<object?>> SetOrientation(Orientation orientation, DriverCall call);

    Task<Envelope<object?>> SetWifi(bool enabled, DriverCall call);

    Task<Envelope<object?>> SetAirplaneMode(bool enabled, DriverCall call);

    Task<Envelope<object?>> Fold(FoldPose pose, DriverCall call);

    Task<Envelope<object?>> Biometric(BiometricParams parameters, DriverCall call);

    Task<Envelope<object?>> EnrollBiometric(EnrollBiometricParams parameters, DriverCall call);

    Task<Envelope<object?>> ClearKeychain(DriverCall call);

    Task<Envelope<string>> ReadClipboard(DriverCall call);

    Task<Envelope<object?>> WriteClipboard(string text, DriverCall call);

    Task<Envelope<object?>> StartVideo(VideoStartParams parameters, DriverCall call);

    Task<Envelope<VideoStopResult>> StopVideo(DriverCall call);
}

/// <summary>The device a driver has open, and the unit it measures in.</summary>
internal sealed record DriverSessionInfo
{
    public required string SessionId { get; init; }

    /// <summary>What points and frames are measured in.</summary>
    public required CoordinateUnit Unit { get; init; }

    /// <summary>Pixels per unit.</summary>
    public required double Scale { get; init; }

    public required DeviceInfo Device { get; init; }
}

/// <summary>One open device. <see cref="Close"/> ends this connection alone: the device and its app stay as they are.</summary>
internal interface IOpenMobileDriver : IMobileDriverOperations
{
    DriverSessionInfo Session { get; }

    Task<Envelope<object?>> Close(DriverCall call);
}

internal interface IMobileDriver
{
    Task<Envelope<DeviceList>> ListDevices(Platform platform, DriverCall call);

    Task<Envelope<DeviceInfo>> BootDevice(Platform platform, string deviceId, DriverCall call);

    Task<Envelope<DoctorReport>> Doctor(Platform platform, string? deviceId, DriverCall call);

    Task<Envelope<object?>> ReserveDevice(Platform platform, string deviceId, string? bootedFrom, DriverCall call);

    void ReleaseDevice(Platform platform, string deviceId);

    Task<Envelope<IOpenMobileDriver>> OpenSession(DeviceSessionConfig config, DriverCall call);
}

internal static class Drivers
{
    /// <summary>Upstream's <c>refused</c>.</summary>
    public static Envelope<T> Refused<T>(DriverErrorCode code, string message) =>
        Envelope<T>.Failed(new DriverFailure(code, message));
}
