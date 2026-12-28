// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental;

/// <summary>
/// The in-process driver over the managed core: upstream's <c>nativeDriver</c> (<c>addon.ts</c>) together with what its NAPI
/// binding does (<c>e2e-mobile-napi</c>), which puts each call on a thread of its own and answers an envelope. There is no
/// native library to load, so upstream's <c>loadNativeDriver</c> has no counterpart.
/// </summary>
internal sealed class NativeDriver : IMobileDriver, IDisposable
{
    private const double LongestCallMs = 24.0 * 60.0 * 60.0 * 1000.0;

    private static readonly TimeSpan s_closeLateSession = TimeSpan.FromSeconds(10);

    // The sessions of every driver of the process, which share its claims.
    private static readonly Lazy<SessionManager> s_sessions = new(() =>
        new SessionManager(Backends.Default(), SessionManager.Claims())
    );

    private readonly SessionManager _sessions;

    // Who this driver's sessions are for.
    private readonly Owner _owner = new();

    public NativeDriver(SessionManager? sessions = null)
    {
        _sessions = sessions ?? s_sessions.Value;
    }

    /// <summary>The whole milliseconds a call crosses with, one at least: upstream's <c>wireTimeout</c>.</summary>
    internal static int WireTimeout(double timeoutMs) =>
        // Not a number is no time at all, as it is for upstream's binding.
        double.IsNaN(timeoutMs)
            ? 1
            : (int)Math.Clamp(Math.Ceiling(timeoutMs), 1, int.MaxValue);

    /// <summary>.NET-only seam for upstream's fake addon: runs when the core has opened a session, before the driver hands it out.</summary>
    internal Action? SessionOpened { get; set; }

    public Task<Envelope<DeviceList>> ListDevices(Platform platform, DriverCall call) =>
        Cancellable("listDevices", null, call, ticket => _sessions.ListDevices(platform, ticket));

    public Task<Envelope<DeviceInfo>> BootDevice(Platform platform, string deviceId, DriverCall call) =>
        Cancellable("bootDevice", null, call, ticket => _sessions.BootDevice(platform, deviceId, ticket));

    public Task<Envelope<DoctorReport>> Doctor(Platform platform, string? deviceId, DriverCall call) =>
        Cancellable("doctor", null, call, ticket => _sessions.Doctor(platform, deviceId, ticket));

    public Task<Envelope<object?>> ReserveDevice(
        Platform platform,
        string deviceId,
        string? bootedFrom,
        DriverCall call
    ) => Cancellable<object?>("reserveDevice", null, call, ticket =>
        {
            _sessions.ReserveDevice(platform, deviceId, bootedFrom, ticket);
            return null;
        });

    public void ReleaseDevice(Platform platform, string deviceId) =>
        _sessions.ReleaseDevice(platform, deviceId, _owner);

    public async Task<Envelope<IOpenMobileDriver>> OpenSession(DeviceSessionConfig config, DriverCall call)
    {
        var opened = await Cancellable("openSession", null, call, ticket => _sessions.OpenSession(config, ticket))
            .ConfigureAwait(false);
        if (opened.Value is not { } session)
        {
            return Envelope<IOpenMobileDriver>.Failed(opened.Error!);
        }

        SessionOpened?.Invoke();
        if (!call.Signal.IsCancellationRequested)
        {
            return Envelope<IOpenMobileDriver>.Success(new OpenDriver(this, session));
        }

        await CloseSession(
                session.SessionId,
                new DriverCall(s_closeLateSession.TotalMilliseconds, CancellationToken.None)
            )
            .ConfigureAwait(false);
        return Drivers.Refused<IOpenMobileDriver>(
            DriverErrorCode.Cancelled,
            "the call was cancelled while the session opened"
        );
    }

    /// <summary>Ends every session and reservation of this driver, as upstream does when a JavaScript environment ends.</summary>
    public void Dispose() => _sessions.Retire(_owner);

    private Task<Envelope<object?>> CloseSession(string sessionId, DriverCall call) =>
        Cancellable<object?>("closeSession", sessionId, call, ticket =>
        {
            _sessions.CloseSession(sessionId, ticket);
            return null;
        });

    private async Task<Envelope<T>> Cancellable<T>(
        string label,
        string? sessionId,
        DriverCall call,
        Func<Ticket, T> work
    )
    {
        if (call.Signal.IsCancellationRequested)
        {
            return Drivers.Refused<T>(DriverErrorCode.Cancelled, "the call was cancelled before it was sent");
        }

        var requestId = Guid.NewGuid().ToString();
        var timeout = TimeSpan.FromMilliseconds(Math.Min(WireTimeout(call.TimeoutMs), LongestCallMs));
        try
        {
            // Registered before the work starts, so a cancel that follows at once reaches it.
            using var ticket = _sessions.Begin(label, sessionId, requestId, timeout).OwnedBy(_owner);
            await using var cancel = call
                .Signal.Register(() => _sessions.Cancel(sessionId, requestId))
                .ConfigureAwait(false);
            // A call blocks while it waits for the device, so it takes no thread of the pool.
            var value = await Task
                .Factory.StartNew(
                    () => work(ticket),
                    CancellationToken.None,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default
                )
                .ConfigureAwait(false);
            return Envelope<T>.Success(value);
        }
        catch (DriverFailureException failure)
        {
            return Envelope<T>.Failed(failure.Failure);
        }
#pragma warning disable CA1031 // A driver call never rejects.
        catch (Exception error)
        {
            return Envelope<T>.Failed(
                DriverFailure.Engine($"{label}: the native call failed: {error.Message}").AsDelivered()
            );
        }
#pragma warning restore CA1031
    }

    private sealed class OpenDriver(NativeDriver driver, SessionInfo info) : IOpenMobileDriver
    {
        public DriverSessionInfo Session { get; } =
            new()
            {
                SessionId = info.SessionId,
                Unit = info.Unit,
                Scale = info.Scale,
                Device = info.Device,
            };

        public Task<Envelope<object?>> Close(DriverCall call) => driver.CloseSession(info.SessionId, call);

        public Task<Envelope<ForegroundAppInfo>> OpenApp(AppOpenParams parameters, DriverCall call) =>
            Run("openApp", call, (s, c) => s.OpenApp(parameters, c));

        public Task<Envelope<object?>> CloseApp(string bundleId, DriverCall call) =>
            Act("closeApp", call, (s, c) => s.CloseApp(bundleId, c));

        public Task<Envelope<InstalledAppInfo>> InstallApp(AppInstallParams parameters, DriverCall call) =>
            Run("installApp", call, (s, c) => s.InstallApp(parameters, c));

        public Task<Envelope<bool>> UninstallApp(string bundleId, DriverCall call) =>
            Run("uninstallApp", call, (s, c) => s.UninstallApp(bundleId, c));

        public Task<Envelope<IReadOnlyList<InstalledAppInfo>>> ListApps(DriverCall call) =>
            Run("listApps", call, (s, c) => s.ListApps(c));

        public Task<Envelope<object?>> ClearAppData(string bundleId, DriverCall call) =>
            Act("clearAppData", call, (s, c) => s.ClearAppData(bundleId, c));

        public Task<Envelope<ForegroundAppInfo?>> ForegroundApp(DriverCall call) =>
            Run("foregroundApp", call, (s, c) => s.ForegroundApp(c));

        public Task<Envelope<RawSnapshot>> Snapshot(SnapshotParams parameters, DriverCall call) =>
            Run("snapshot", call, (s, c) => s.Snapshot(parameters, c));

        public Task<Envelope<ScreenshotResult>> Screenshot(ScreenshotParams parameters, DriverCall call) =>
            Run("screenshot", call, (s, c) => s.Screenshot(parameters, c));

        public Task<Envelope<SettleResult>> Settle(SettleParams parameters, DriverCall call) =>
            Run("settle", call, (s, c) => s.Settle(parameters, c));

        public Task<Envelope<object?>> Tap(TapParams parameters, DriverCall call) =>
            Act("tap", call, (s, c) => s.Tap(parameters, c));

        public Task<Envelope<object?>> MultiTap(MultiTapParams parameters, DriverCall call) =>
            Act("multiTap", call, (s, c) => s.MultiTap(parameters, c));

        public Task<Envelope<object?>> LongPress(LongPressParams parameters, DriverCall call) =>
            Act("longPress", call, (s, c) => s.LongPress(parameters, c));

        public Task<Envelope<object?>> Hover(Point point, DriverCall call) =>
            Act("hover", call, (s, c) => s.Hover(point, c));

        public Task<Envelope<object?>> Swipe(SwipeParams parameters, DriverCall call) =>
            Act("swipe", call, (s, c) => s.Swipe(parameters, c));

        public Task<Envelope<object?>> Drag(DragParams parameters, DriverCall call) =>
            Act("drag", call, (s, c) => s.Drag(parameters, c));

        public Task<Envelope<object?>> Fill(FillParams parameters, DriverCall call) =>
            Act("fill", call, (s, c) => s.Fill(parameters, c));

        public Task<Envelope<object?>> TypeText(TypeParams parameters, DriverCall call) =>
            Act("typeText", call, (s, c) => s.TypeText(parameters, c));

        public Task<Envelope<object?>> PressKey(PressKeyParams parameters, DriverCall call) =>
            Act("pressKey", call, (s, c) => s.PressKey(parameters, c));

        public Task<Envelope<object?>> DismissKeyboard(DriverCall call) =>
            Act("dismissKeyboard", call, (s, c) => s.DismissKeyboard(c));

        public Task<Envelope<object?>> Back(DriverCall call) => Act("back", call, (s, c) => s.Back(c));

        public Task<Envelope<object?>> Home(DriverCall call) => Act("home", call, (s, c) => s.Home(c));

        public Task<Envelope<object?>> PressButton(HardwareButton button, DriverCall call) =>
            Act("pressButton", call, (s, c) => s.PressButton(button, c));

        public Task<Envelope<object?>> PressRemote(RemoteKey key, DriverCall call) =>
            Act("pressRemote", call, (s, c) => s.PressRemote(key, c));

        public Task<Envelope<object?>> Alert(AlertAction action, DriverCall call) =>
            Act("alert", call, (s, c) => s.Alert(action, c));

        public Task<Envelope<object?>> Shake(DriverCall call) => Act("shake", call, (s, c) => s.Shake(c));

        public Task<Envelope<object?>> Lock(DriverCall call) => Act("lock", call, (s, c) => s.Lock(c));

        public Task<Envelope<object?>> Unlock(DriverCall call) => Act("unlock", call, (s, c) => s.Unlock(c));

        public Task<Envelope<bool>> IsLocked(DriverCall call) => Run("isLocked", call, (s, c) => s.IsLocked(c));

        public Task<Envelope<object?>> SetPermission(PermissionParams parameters, DriverCall call) =>
            Act("setPermission", call, (s, c) => s.SetPermission(parameters, c));

        public Task<Envelope<object?>> SetLocation(LocationParams parameters, DriverCall call) =>
            Act("setLocation", call, (s, c) => s.SetLocation(parameters, c));

        public Task<Envelope<object?>> ClearLocation(DriverCall call) =>
            Act("clearLocation", call, (s, c) => s.ClearLocation(c));

        public Task<Envelope<object?>> SetAppearance(Appearance appearance, DriverCall call) =>
            Act("setAppearance", call, (s, c) => s.SetAppearance(appearance, c));

        public Task<Envelope<LocaleChange>> SetLocale(string? locale, DriverCall call) =>
            Run("setLocale", call, (s, c) => s.SetLocale(locale, c));

        public Task<Envelope<object?>> SetOrientation(Orientation orientation, DriverCall call) =>
            Act("setOrientation", call, (s, c) => s.SetOrientation(orientation, c));

        public Task<Envelope<object?>> SetWifi(bool enabled, DriverCall call) =>
            Act("setWifi", call, (s, c) => s.SetWifi(enabled, c));

        public Task<Envelope<object?>> SetAirplaneMode(bool enabled, DriverCall call) =>
            Act("setAirplaneMode", call, (s, c) => s.SetAirplaneMode(enabled, c));

        public Task<Envelope<object?>> Fold(FoldPose pose, DriverCall call) =>
            Act("fold", call, (s, c) => s.Fold(pose, c));

        public Task<Envelope<object?>> Biometric(BiometricParams parameters, DriverCall call) =>
            Act("biometric", call, (s, c) => s.Biometric(parameters, c));

        public Task<Envelope<object?>> EnrollBiometric(EnrollBiometricParams parameters, DriverCall call) =>
            Act("enrollBiometric", call, (s, c) => s.EnrollBiometric(parameters, c));

        public Task<Envelope<object?>> ClearKeychain(DriverCall call) =>
            Act("clearKeychain", call, (s, c) => s.ClearKeychain(c));

        public Task<Envelope<string>> ReadClipboard(DriverCall call) =>
            Run("readClipboard", call, (s, c) => s.ReadClipboard(c));

        public Task<Envelope<object?>> WriteClipboard(string text, DriverCall call) =>
            Act("writeClipboard", call, (s, c) => s.WriteClipboard(text, c));

        public Task<Envelope<object?>> StartVideo(VideoStartParams parameters, DriverCall call) =>
            Act("startVideo", call, (s, c) => s.StartVideo(parameters, c));

        public Task<Envelope<VideoStopResult>> StopVideo(DriverCall call) =>
            Run("stopVideo", call, (s, c) => s.StopVideo(c));

        private Task<Envelope<T>> Run<T>(string label, DriverCall call, Func<MobileSession, Call, T> operation) =>
            driver.Cancellable(label, info.SessionId, call, ticket =>
                driver._sessions.Run(info.SessionId, ticket, operation)
            );

        private Task<Envelope<object?>> Act(string label, DriverCall call, Action<MobileSession, Call> operation) =>
            Run<object?>(label, call, (session, c) =>
            {
                operation(session, c);
                return null;
            });
    }
}
