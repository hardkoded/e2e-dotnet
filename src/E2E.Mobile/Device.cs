// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile;

/// <summary>Orientations <see cref="Device.SetOrientationAsync"/> accepts.</summary>
public enum DeviceOrientation
{
    Portrait,
    PortraitUpsideDown,
    LandscapeLeft,
    LandscapeRight,
}

/// <summary>The biometric sensors a simulator or emulator can simulate.</summary>
public enum BiometricSensor
{
    FaceId,
    TouchId,
    Fingerprint,
}

/// <summary>The state <see cref="Device.SetNetworkAsync"/> puts the device's Wi-Fi in.</summary>
public enum NetworkState
{
    Online,
    Offline,
}

/// <summary>The system appearance <see cref="Device.SetAppearanceAsync"/> sets.</summary>
public enum Appearance
{
    Light,
    Dark,
}

/// <summary>What <see cref="Device.AlertAsync"/> does with the visible system alert.</summary>
public enum AlertAction
{
    Accept,
    Dismiss,
}

/// <summary>The outcome of one simulated biometric attempt.</summary>
public enum BiometricResult
{
    Match,
    NonMatch,
}

/// <summary>The app the session is on.</summary>
/// <param name="Name">The app's name, or its package on Android.</param>
/// <param name="BundleId">The bundle id or package, when the device reported one.</param>
public sealed record ForegroundApp(string Name, string? BundleId = null);

/// <summary>
/// The raw driver session behind <c>device</c>; see <see cref="Device.UnstableRaw"/>. Upstream's <c>MobileSurface</c> interface
/// (<c>device.ts</c>). .NET-only name: the port's <see cref="MobileSurface"/> is the surface (upstream's <c>AgentDeviceSurface</c>), so the
/// interface cannot take its name.
/// </summary>
public sealed class RawDeviceSession
{
    private readonly MobileSurface _session;

    internal RawDeviceSession(MobileSurface session, BoundDevice bound)
    {
        _session = session;
        Session = bound.Session;
        DeviceId = bound.DeviceId;
        DeviceName = bound.DeviceName;
    }

    /// <summary>The platform the target drives.</summary>
    public MobilePlatform Platform => _session.Options.Platform;

    /// <summary>The raw driver session name: <c>e2e-&lt;target&gt;-&lt;worker slot&gt;</c> (<c>e2e-&lt;target&gt;-&lt;hostId&gt;-&lt;worker slot&gt;</c> for a <c>Launch.LaunchAsync</c> host), or <c>&lt;session&gt;-&lt;worker slot&gt;</c> with the <c>Session</c> option.</summary>
    public string Session { get; }

    /// <summary>The device id: a simulator UDID or an Android serial.</summary>
    public string DeviceId { get; }

    /// <summary>The device's name.</summary>
    public string DeviceName { get; }

    /// <summary>The device selection the engine passes commands; <see cref="DeviceSelection.ToArgs"/> it into a call that can run before <c>app.open()</c>.</summary>
    public DeviceSelection Selection => _session.Selection;

    /// <summary>The raw driver client, bound to this session. <c>INVALID_STATE</c> once the worker disposed the session.</summary>
    public IDeviceClient Client => _session.Client;
}

/// <summary>A simulated location.</summary>
public readonly record struct Coordinates(double Latitude, double Longitude);

/// <summary>The names agent-device knows the fixture's arguments by.</summary>
internal static class DeviceFixtureNames
{
    public static string WireName(this DeviceOrientation orientation) =>
        orientation switch
        {
            DeviceOrientation.Portrait => "portrait",
            DeviceOrientation.PortraitUpsideDown => "portrait-upside-down",
            DeviceOrientation.LandscapeLeft => "landscape-left",
            DeviceOrientation.LandscapeRight => "landscape-right",
            _ => throw new ArgumentOutOfRangeException(nameof(orientation), orientation, "Unknown orientation."),
        };

    public static string WireName(this BiometricSensor sensor) =>
        sensor switch
        {
            BiometricSensor.FaceId => "faceid",
            BiometricSensor.TouchId => "touchid",
            BiometricSensor.Fingerprint => "fingerprint",
            _ => throw new ArgumentOutOfRangeException(nameof(sensor), sensor, "Unknown biometric sensor."),
        };
}

/// <summary>
/// What <c>context.Metadata</c> names about the device a mobile context drives. Upstream's <c>MobileMetadata</c> (<c>mobile/device.ts</c>).
/// </summary>
/// <param name="DeviceId">The device id: a simulator UDID or an Android serial.</param>
/// <param name="DeviceName">The device's name, such as <c>iPhone 16</c>.</param>
/// <param name="Session">The raw driver session name.</param>
public sealed record MobileMetadata(string DeviceId, string DeviceName, string Session);

/// <summary>
/// The device members a mobile context adds: deterministic device management this engine contributes, read as
/// <c>context.Members&lt;Device&gt;()</c> and as the deprecated <c>device</c> alias. It is not an agent tool. A test calls these directly
/// to arrange or assert device state. Every method reads the cancellation token of its own call, so a fixture follows a harness from
/// the test body into its teardown, and records a step through <see cref="EngineStepFactory"/> when the extension built it.
/// Upstream's <c>MobileContextMembers</c> (<c>mobile/device.ts</c>).
/// </summary>
public sealed class Device
{
    // Why iOS refuses to take the device offline, before any device command: agent-device's iOS wifi and airplane
    // settings only override a simulator's status bar, and a physical iPhone takes no settings at all. A success would
    // let a test read the repainted indicator as the app going offline.
    private const string IosOffline =
        "on iOS agent-device can only repaint a simulator's status bar, since the simulator shares the Mac's network, and cannot switch an iPhone's radios, so the app would stay online";

    private readonly MobileSurface _own;
    private readonly RevocableHandle<MobileSurface>? _held;
    private readonly EngineStepFactory? _step;
    private readonly Screen? _screen;

    /// <summary>The surface this device drives. Fails with <c>INVALID_STATE</c> once the attempt's handle was disposed (upstream's <c>held.value</c>).</summary>
    internal MobileSurface Session => _held?.Value ?? _own;

    internal Device(
        MobileSurface session,
        RevocableHandle<MobileSurface>? held = null,
        EngineStepFactory? step = null,
        Screen? screen = null
    )
    {
        _own = session;
        _held = held;
        _step = step;
        _screen = screen;
    }

    /// <summary>
    /// The raw driver session this test drives, for what the methods here do not cover (upstream's <c>unstable_raw</c>). Calls through
    /// <see cref="RawDeviceSession.Client"/> bypass e2e: they are not steps, so the report and trace leave them out, the agent's cache does
    /// not replay them, their arguments reach the driver unredacted, and nothing waits for the screen to settle after one. Unstable: it
    /// may change or go away in any release. After the worker disposes the session, reading it, or its <c>Client</c>, throws <c>INVALID_STATE</c>.
    /// </summary>
    public RawDeviceSession UnstableRaw => RawSession(Session);

    /// <summary>The raw driver session a surface is bound to: <see cref="UnstableRaw"/>, and what <see cref="MobileTools.UnstableDeviceSession"/> hands a custom tool (upstream's <c>rawSession</c>).</summary>
    internal static RawDeviceSession RawSession(MobileSurface session) => new(session, session.BoundDevice);

    /// <summary>
    /// A locator from an agent-device selector (<c>"id=SW_VERSION_SPECIFIER"</c>, <c>"role=text label=\"26.2\""</c>), for nodes the closed
    /// <c>screen</c> query vocabulary cannot name. Same polling and strictness as any locator. A selector agent-device cannot parse fails
    /// when the locator resolves, as <c>ENGINE_FAILURE</c>. .NET-only: upstream has <c>screen.locator</c> only.
    /// </summary>
    internal Locator Locator(string selector)
    {
        ArgumentNullException.ThrowIfNull(selector);
        var screen = _screen
            ?? throw DeviceSupport.InvalidState(
                "screen.locator needs the attempt's test session: start the engine through a test, not on its own"
            );
        return EngineExtend.CustomLocator(screen, DeviceLocator.SelectorExpression(selector));
    }

    /// <summary>
    /// Switches an Android device's Wi-Fi. Cellular data stays on, so an emulator hands the app over to its cellular
    /// link; <see cref="SetAirplaneModeAsync"/> with <c>true</c> cuts both. On iOS <see cref="NetworkState.Offline"/> is
    /// <c>UNSUPPORTED_CAPABILITY</c>, since a simulator shares the Mac's network and simctl can only repaint its status
    /// bar; <see cref="NetworkState.Online"/> sends nothing there, so a cleanup hook shared with Android passes.
    /// </summary>
    public Task SetNetworkAsync(NetworkState state, CancellationToken cancellationToken = default) =>
        RunAsync(
            "context.setNetwork",
            state == NetworkState.Offline ? "offline" : "online",
            (call, token) =>
            {
                if (Session.Options.Platform == MobilePlatform.Ios)
                {
                    return state == NetworkState.Offline
                        ? Task.FromException(
                            DeviceSupport.Unsupported(
                                $"context.setNetwork('offline') turns off an Android device's Wi-Fi; {IosOffline}"
                            )
                        )
                        : Task.CompletedTask;
                }

                return Setting("context.setNetwork", "wifi", state == NetworkState.Offline ? "off" : "on", token);
            },
            cancellationToken
        );

    /// <summary>
    /// Switches an Android device's airplane mode, Wi-Fi and cellular together; Android 11 or newer. On iOS, as for
    /// <see cref="SetNetworkAsync"/>, <c>true</c> is <c>UNSUPPORTED_CAPABILITY</c> and <c>false</c> sends nothing.
    /// </summary>
    public Task SetAirplaneModeAsync(bool enabled, CancellationToken cancellationToken = default) =>
        RunAsync(
            "context.setAirplaneMode",
            "",
            (call, token) =>
            {
                if (Session.Options.Platform == MobilePlatform.Ios)
                {
                    return enabled
                        ? Task.FromException(
                            DeviceSupport.Unsupported(
                                $"context.setAirplaneMode(true) cuts an Android device's radios; {IosOffline}"
                            )
                        )
                        : Task.CompletedTask;
                }

                return Setting("context.setAirplaneMode", "airplane", enabled ? "on" : "off", token);
            },
            cancellationToken
        );

    /// <summary>
    /// Grants, denies, or resets one permission for the pinned app, which need not be running. A change terminates a
    /// running app on iOS, a revoke one on Android, so it goes before the <c>app.open()</c> a test starts with.
    /// </summary>
    public Task SetPermissionAsync(
        DevicePermission permission,
        PermissionState state,
        CancellationToken cancellationToken = default
    ) =>
        RunAsync(
            "context.setPermission",
            Enum.IsDefined(permission) ? permission.WireName() : permission.ToString(),
            (call, token) => Session.SetPermissionAsync(permission, state, token),
            cancellationToken
        );

    /// <summary>
    /// The name form of <see cref="SetPermissionAsync(DevicePermission, PermissionState, CancellationToken)"/>, for a name read from
    /// outside the code. A name or state agent-device does not set is refused before any device command, a misspelled name with the
    /// name it means (<c>"camra"</c> names <c>"camera"</c>), and a <c>null</c> name or state as <c>undefined</c>.
    /// </summary>
    /// <remarks>
    /// The step records the name only when it is one agent-device sets; any other text is recorded as <c>unknown</c>. The refusal
    /// messages echo the name as given, as upstream's do.
    /// </remarks>
    /// <exception cref="TestException"><c>INVALID_ARGUMENT</c>: a name or state that is not one of the wire names.</exception>
    public Task SetPermissionAsync(string? permission, string? state, CancellationToken cancellationToken = default) =>
        RunAsync(
            "context.setPermission",
            permission is null ? "undefined"
                : MobileSurface.PermissionWireNames.Contains(permission) ? permission
                : "unknown",
            (call, token) => Session.SetPermissionAsync(permission, state, token),
            cancellationToken
        );

    /// <summary>
    /// Sets the simulated location, switching location services on first on Android. A latitude outside -90 to 90, a
    /// longitude outside -180 to 180, or either one not a finite number is <c>INVALID_ARGUMENT</c>, before any device
    /// command.
    /// </summary>
    public Task SetLocationAsync(Coordinates coordinates, CancellationToken cancellationToken = default) =>
        RunAsync(
            "context.setLocation",
            "",
            (call, token) => SetLocationCoreAsync(coordinates, token),
            cancellationToken
        );

    /// <summary>Throws <c>INVALID_ARGUMENT</c> naming the coordinate of <c>context.setLocation</c> that is out of range.</summary>
    private static void RequireCoordinates(Coordinates coordinates)
    {
        Coordinate(coordinates.Latitude, "latitude", 90);
        Coordinate(coordinates.Longitude, "longitude", 180);
    }

    /// <summary>One coordinate within ±<paramref name="limit"/>, or <c>INVALID_ARGUMENT</c> showing what was given.</summary>
    private static void Coordinate(double value, string name, int limit)
    {
        if (double.IsFinite(value) && Math.Abs(value) <= limit)
        {
            return;
        }

        throw new TestException(
            "INVALID_ARGUMENT",
            $"context.setLocation: {name} must be a finite number from -{limit} to {limit}, got {FormatNumber(value)}"
        );
    }

    private static string FormatNumber(double value) =>
        double.IsNaN(value) ? "NaN"
        : double.IsPositiveInfinity(value) ? "Infinity"
        : double.IsNegativeInfinity(value) ? "-Infinity"
        : value
            .ToString("R", System.Globalization.CultureInfo.InvariantCulture)
            .Replace("E+", "e+")
            .Replace("E-", "e-");

    private async Task SetLocationCoreAsync(Coordinates coordinates, CancellationToken cancellationToken)
    {
        RequireCoordinates(coordinates);

        // Android reads a fix only while location services are on, and ClearLocation switched them off for good on the
        // emulator (the setting outlives the app). iOS has no such switch.
        if (Session.Options.Platform == MobilePlatform.Android)
        {
            await Setting("context.setLocation", "location", "on", cancellationToken).ConfigureAwait(false);
        }

        await Setting(
                "context.setLocation",
                "location",
                "set",
                cancellationToken,
                ("latitude", JsonValue.Create(coordinates.Latitude)),
                ("longitude", JsonValue.Create(coordinates.Longitude))
            )
            .ConfigureAwait(false);
    }

    /// <summary>Turns simulated location off. On Android that is location services off, until the next <see cref="SetLocationAsync"/>.</summary>
    public Task ClearLocationAsync(CancellationToken cancellationToken = default) =>
        RunAsync(
            "context.clearLocation",
            "",
            (call, token) => Setting("context.clearLocation", "location", "off", token),
            cancellationToken
        );

    /// <summary>Sets the system appearance.</summary>
    public Task SetAppearanceAsync(Appearance appearance, CancellationToken cancellationToken = default) =>
        RunAsync(
            "context.setAppearance",
            appearance == Appearance.Dark ? "dark" : "light",
            (call, token) =>
                Setting("context.setAppearance", "appearance", appearance == Appearance.Dark ? "dark" : "light", token),
            cancellationToken
        );

    /// <summary>
    /// Sets the device's language and region from a BCP 47 tag of a language, an optional script, and an optional region
    /// (<c>"fr-FR"</c>, <c>"ja"</c>, <c>"zh-Hans-CN"</c>); any other value is <c>INVALID_ARGUMENT</c> before any device command. It changes
    /// the whole device, every app on it: an iOS simulator's <c>AppleLanguages</c> and <c>AppleLocale</c>, an Android 8.0 or newer
    /// device's system locale list. An iOS app reads its locale at launch, so call it before <c>App.OpenAsync()</c>, or relaunch; Android
    /// applies it to running apps at once. When the attempt ends (a serial group's whole attempt), the engine puts back the locale the
    /// device had before its first <c>SetLocaleAsync</c>. A physical iPhone, and any device agent-device cannot change the locale of, is
    /// <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    public Task SetLocaleAsync(string locale, CancellationToken cancellationToken = default) =>
        RunAsync(
            "context.setLocale",
            locale ?? "undefined",
            (call, token) => Session.SetLocaleAsync(locale, token),
            cancellationToken
        );

    /// <summary>Rotates the device.</summary>
    public Task SetOrientationAsync(DeviceOrientation orientation, CancellationToken cancellationToken = default) =>
        RunAsync(
            "context.setOrientation",
            orientation.WireName(),
            (call, token) =>
                Session.DeviceScreenCommandAsync(
                    "context.setOrientation",
                    (client, inner) =>
                        client.CallAsync(
                            DeviceMethods.CommandOrientation,
                            Session.Selection.ToArgs(("orientation", JsonValue.Create(orientation.WireName()))),
                            inner
                        ),
                    token
                ),
            cancellationToken
        );

    /// <summary>
    /// Reads the screen size in the coordinate space of screen taps. Each call takes a fresh snapshot, but a snapshot without bounds
    /// (a landscape tree, say) returns the size this session already learned, or the logical size a screenshot reports.
    /// <c>ENGINE_FAILURE</c> only when no size can be determined. .NET-only: upstream has <c>screen.viewport</c> only.
    /// </summary>
    internal Task<ViewportSize> ViewportAsync(CancellationToken cancellationToken = default) =>
        RunAsync(
            "context.viewport",
            "",
            async (call, token) =>
            {
                if (token.IsCancellationRequested)
                {
                    throw DeviceSupport.Cancelled("context.viewport cancelled");
                }

                return await Session.ViewportAsync(call.Timeout, token).ConfigureAwait(false);
            },
            cancellationToken
        );

    /// <summary>
    /// Puts a foldable simulator or emulator in a hinge pose. On the iPhone Duo it resolves once agent-device reads the
    /// angle back from CoreDevice at that pose, typically 10 to 16 seconds later. <see cref="FoldPose.Closed"/> lights
    /// the outer display, <see cref="FoldPose.HalfOpen"/> (a 130 degree book there) and <see cref="FoldPose.Open"/>
    /// light the inner one. On a foldable Android emulator (a Pixel Fold profile, or the generic "7.6in Foldable") it
    /// sets the emulator console posture and resolves once the guest commits the matching device state, within a few
    /// seconds. <see cref="FoldPose.HalfOpen"/> is the profile's own angle there (90 degrees on the Pixel folds), and a
    /// fold to the cover display dismisses the "Swipe up to continue" lock screen the emulator raises. Either way the app
    /// window changes size, so the next observation reads a new screen. Any device without a hinge is
    /// <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    public Task FoldAsync(FoldPose pose, CancellationToken cancellationToken = default) =>
        RunAsync(
            "context.fold",
            pose switch
            {
                FoldPose.Closed => "closed",
                FoldPose.HalfOpen => "half-open",
                _ => "open",
            },
            (call, token) => Session.FoldAsync(pose, token),
            cancellationToken
        );

    /// <summary>
    /// Simulates one biometric attempt on the open app. <c>faceid</c> and <c>touchid</c> work on an iOS simulator;
    /// <c>fingerprint</c> works on an Android emulator and on a phone that exposes <c>cmd fingerprint</c>. Any other
    /// pair is <c>UNSUPPORTED_CAPABILITY</c>. An Android app's prompt reads the touch only once the device has a
    /// screen lock and an enrolled fingerprint, which <see cref="EnrollBiometricsAsync"/> cannot set up.
    /// </summary>
    public Task SetBiometricsAsync(
        BiometricSensor sensor,
        BiometricResult result,
        CancellationToken cancellationToken = default
    ) =>
        RunAsync(
            "context.setBiometrics",
            "",
            (call, token) =>
                Setting(
                    "context.setBiometrics",
                    sensor.WireName(),
                    result == BiometricResult.Match ? "match" : "nonmatch",
                    token
                ),
            cancellationToken
        );

    /// <summary>
    /// Enrolls or unenrolls the simulator's Face ID or Touch ID. On Android or a physical iOS device it is
    /// <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    public Task EnrollBiometricsAsync(
        BiometricSensor sensor,
        bool enrolled,
        CancellationToken cancellationToken = default
    ) =>
        RunAsync(
            "context.enrollBiometrics",
            "",
            (call, token) =>
                sensor == BiometricSensor.Fingerprint
                    ? Task.FromException(
                        new TestException(
                            "INVALID_ARGUMENT",
                            "enrollBiometrics takes the simulator's Face ID or Touch ID"
                        )
                    )
                    : Setting("context.enrollBiometrics", sensor.WireName(), enrolled ? "enroll" : "unenroll", token),
            cancellationToken
        );

    /// <summary>
    /// Installs an iOS <c>.app</c> bundle or Android <c>.apk</c> on the device. Relative paths resolve against the
    /// project root. With no path, installs the target's <c>AppPath</c>. With a remote agent-device daemon from a device
    /// provider, a path absolute on the runner can also name a build on that daemon. It reports the install error if
    /// the build is missing. The engine installs nothing on its own, so call this once per device in a fixture or test.
    /// <see cref="InstallAppOptions.Reinstall"/> removes the app first so it starts with no data. A plain install replaces
    /// the binary and keeps its data. Resolves to the identity to <see cref="OpenAppAsync"/> it by, which becomes the app
    /// <c>app.open()</c> launches when the target's build is installed and no bundle id is pinned. Fails with
    /// <c>INVALID_STATE</c> (a test's fixture reports it as <c>APP_NOT_OPEN</c>) when no path is passed and the target has
    /// no <c>AppPath</c>, or when <see cref="InstallAppOptions.Reinstall"/> is set with no
    /// <see cref="InstallAppOptions.App"/> and no app pinned (no <c>BundleId</c>, build not installed yet). Fails with
    /// <c>INVALID_ARGUMENT</c>, before any device command, when the explicit path is empty or blank, or a required
    /// runner-side build is missing.
    /// </summary>
    internal Task<InstalledApp> InstallAppAsync(
        string? appPath = null,
        InstallAppOptions? options = null,
        CancellationToken cancellationToken = default
    ) =>
        RunAsync(
            "context.installApp",
            appPath ?? Session.Options.App.AppPath ?? "appPath",
            (call, token) => Session.InstallAppAsync(appPath, options, token),
            cancellationToken
        );

    /// <summary>
    /// Removes an app, by bundle id or package, from the device; without one, the pinned app. Resolves to whether it was
    /// installed, so removing an app id that is not there passes. Without <c>AppBundleId</c> on the target, removing the
    /// build <see cref="InstallAppAsync"/> pinned unpins it: <c>app.open()</c> then needs another install.
    /// </summary>
    internal Task<bool> UninstallAppAsync(string? app = null, CancellationToken cancellationToken = default) =>
        RunAsync(
            "context.uninstallApp",
            DeviceLinks.AppLabel(app ?? Session.PinnedApp ?? "app"),
            (call, token) => Session.UninstallAppAsync(app, token),
            cancellationToken
        );

    /// <summary>
    /// Whether an app, by bundle id or package, is on the device, system apps included (Android: launchable apps only);
    /// without one, the pinned app.
    /// </summary>
    internal Task<bool> IsAppInstalledAsync(string? app = null, CancellationToken cancellationToken = default) =>
        RunAsync(
            "context.isAppInstalled",
            DeviceLinks.AppLabel(app ?? Session.PinnedApp ?? "app"),
            (call, token) => Session.IsAppInstalledAsync(app, token),
            cancellationToken
        );

    /// <summary>
    /// Brings an app to the foreground. <see cref="OpenAppOptions.Relaunch"/> restarts it fresh. Its launch arguments and
    /// permissions apply to this launch alone. The target's own apply to a relaunch of the pinned app, and to no
    /// foreground-only open.
    /// </summary>
    internal Task OpenAppAsync(
        string app,
        OpenAppOptions? options = null,
        CancellationToken cancellationToken = default
    ) =>
        RunAsync(
            "context.openApp",
            DeviceLinks.AppLabel(app),
            (call, token) => Session.OpenAppAsync(app, options, token),
            cancellationToken
        );

    /// <summary>
    /// Opens a deep link (<c>myapp://orders/42</c>) or a web link (<c>https://...</c>) into <paramref name="app"/> (default:
    /// the pinned app), which the session observes afterwards. iOS launches the app for a web link and then opens the URL.
    /// A web link the app does not claim goes to Safari, and the next observation brings the app back. Android starts the
    /// link on that package. Without an app, Android lets the OS route the link. iOS needs one (<c>INVALID_ARGUMENT</c>
    /// without). <c>file:</c>, <c>data:</c>, <c>javascript:</c>, <c>view-source:</c>, <c>blob:</c>, and <c>filesystem:</c>
    /// links are <c>POLICY_DENIED</c>. The report shows the link without its userinfo (<c>user:password@</c> or <c>token@</c>),
    /// query, or fragment, where a login or a magic link's token rides. A string that does not parse shows as <c>&lt;link&gt;</c>, never as typed.
    /// </summary>
    internal Task OpenLinkAsync(string url, string? app = null, CancellationToken cancellationToken = default) =>
        RunAsync(
            "context.openLink",
            DeviceLinks.LinkLabel(url),
            (call, token) => Session.OpenLinkAsync(DeviceLinks.LinkTarget(url), app, token),
            cancellationToken
        );

    /// <summary>
    /// Terminates the session's app and ends the session, so the next <see cref="OpenAppAsync"/> launches it fresh. Until
    /// then the screen is unobservable.
    /// </summary>
    internal Task CloseAppAsync(CancellationToken cancellationToken = default) =>
        RunAsync("context.closeApp", "", (call, token) => Session.CloseAppAsync(token), cancellationToken);

    /// <summary>
    /// Resets the simulator's keychain, every app's, since simctl has no per-app reset: what <c>context.storage.clear()</c>
    /// leaves behind (a session token, a Firebase sign-in). iOS simulator only. Android is <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    public Task ClearKeychainAsync(CancellationToken cancellationToken = default) =>
        RunAsync("context.clearKeychain", "", (call, token) => Session.ClearKeychainAsync(token), cancellationToken);

    /// <summary>
    /// The app the session is on. iOS answers from the session, not the device, so it names the app the session opened
    /// even after <see cref="HomeAsync"/>. Android reads the device's foreground activity.
    /// </summary>
    public Task<ForegroundApp> ForegroundAppAsync(CancellationToken cancellationToken = default) =>
        RunAsync("context.foregroundApp", "", (call, token) => ForegroundAppCoreAsync(token), cancellationToken);

    private async Task<ForegroundApp> ForegroundAppCoreAsync(CancellationToken cancellationToken)
    {
        var state = await Session.ForegroundAppAsync(cancellationToken).ConfigureAwait(false);
        if (Text(state?["package"]) is { } package)
        {
            return new ForegroundApp(package, package);
        }

        return new ForegroundApp(Text(state?["appName"]) ?? "", Text(state?["appBundleId"]));
    }

    /// <summary>Sends the device to its home screen.</summary>
    public Task HomeAsync(CancellationToken cancellationToken = default) =>
        RunAsync(
            "context.home",
            "",
            (call, token) =>
                Session.DeviceScreenCommandAsync(
                    "context.home",
                    (client, inner) => client.CallAsync(DeviceMethods.CommandHome, Session.Selection.ToArgs(), inner),
                    token
                ),
            cancellationToken
        );

    /// <summary>
    /// Presses one hardware button: <see cref="HardwareButton.VolumeUp"/>, <see cref="HardwareButton.VolumeDown"/>, or
    /// <see cref="HardwareButton.Power"/>. An Android emulator or phone takes all three, and a physical iPhone or iPad the volume
    /// buttons; an iOS simulator, an Android TV, and any other device or button is <c>UNSUPPORTED_CAPABILITY</c>. A value outside
    /// the enum is <c>INVALID_ARGUMENT</c>. It completes once the press is sent, with no volume level or screen state, so assert on
    /// what the screen shows next.
    /// </summary>
    /// <exception cref="TestException"><c>INVALID_ARGUMENT</c>: a value that is not one of the three buttons. Nothing is sent to the device.</exception>
    public Task PressButtonAsync(HardwareButton button, CancellationToken cancellationToken = default) =>
        RunAsync(
            "context.pressButton",
            Enum.IsDefined(button) ? button.WireName() : button.ToString(),
            (call, token) =>
            {
                Buttons.RequireHardwareButton(button);
                var input = Session.InputBudget("context.pressButton", token);
                return Session.DeviceScreenCommandAsync(
                    "context.pressButton",
                    (client, inner) =>
                        input.SendAsync(
                            signal => Buttons.PressButtonAsync(client, button, Session.Selection, signal),
                            inner
                        ),
                    token
                );
            },
            cancellationToken
        );

    /// <summary>
    /// Presses one TV remote button: the D-pad's <see cref="RemoteKey.Up"/>, <see cref="RemoteKey.Down"/>, <see cref="RemoteKey.Left"/>
    /// and <see cref="RemoteKey.Right"/>, <see cref="RemoteKey.Select"/> to activate what is focused, <see cref="RemoteKey.Back"/>,
    /// <see cref="RemoteKey.Menu"/> and <see cref="RemoteKey.Home"/>, and the media keys. On an Apple TV, <see cref="RemoteKey.Back"/>
    /// and <see cref="RemoteKey.Menu"/> press the same Siri Remote button; any other button or device is
    /// <c>UNSUPPORTED_CAPABILITY</c>: agent-device serves a remote on Android TV and tvOS targets only, and an Apple TV has no media
    /// buttons. A value outside the enum is <c>INVALID_ARGUMENT</c>. It completes once the press is sent, so assert on what the
    /// screen shows next.
    /// </summary>
    /// <exception cref="TestException"><c>INVALID_ARGUMENT</c>: a value that is not one of the remote keys. Nothing is sent to the device.</exception>
    public Task PressRemoteAsync(RemoteKey key, CancellationToken cancellationToken = default) =>
        RunAsync(
            "context.pressRemote",
            Enum.IsDefined(key) ? key.WireName() : key.ToString(),
            (call, token) =>
            {
                Remote.RequireRemoteKey(key);
                var input = Session.InputBudget("context.pressRemote", token);
                return Session.DeviceScreenCommandAsync(
                    "context.pressRemote",
                    (client, inner) =>
                        input.SendAsync(
                            signal => Remote.PressRemoteAsync(client, key, Session.Selection, signal),
                            inner
                        ),
                    token
                );
            },
            cancellationToken
        );

    /// <summary>
    /// Shakes the device once: the simulator's shake gesture on an iPhone or iPad simulator, the emulator console's accelerometer
    /// shake on an Android emulator. A physical device, a TV or watch target, and a device a provider drives through its own
    /// backend are <c>UNSUPPORTED_CAPABILITY</c>. It completes once the shake is sent, so assert on what the app shows next: a
    /// React Native dev build opens its dev menu, and an app with a shake handler runs it.
    /// </summary>
    public Task ShakeAsync(CancellationToken cancellationToken = default) =>
        RunAsync(
            "context.shake",
            "",
            (call, token) =>
                Session.DeviceScreenCommandAsync(
                    "context.shake",
                    (client, inner) => client.CallAsync(DeviceMethods.CommandShake, Session.Selection.ToArgs(), inner),
                    token
                ),
            cancellationToken
        );

    /// <summary>Navigates back once (in-app back). It settles as <see cref="MobileOptions.Settle"/> and <see cref="MobileOptions.SettleMilliseconds"/> say, which a test's own steps do not.</summary>
    internal Task BackAsync(CancellationToken cancellationToken = default) =>
        RunAsync(
            "context.back",
            "",
            (call, token) =>
                Session.ScreenCommandAsync(
                    "context.back",
                    (client, inner) => client.CallAsync(DeviceMethods.CommandBack, Session.SettleArgs(), inner),
                    token
                ),
            cancellationToken
        );

    /// <summary>
    /// Locks the screen and completes once the device reports it locked: the sleep key on an Android phone or tablet, the
    /// lock button on an iPhone or iPad simulator. A screen that is already locked stays locked. A lock that asks for a PIN,
    /// pattern, password, or passcode is locked too, but <see cref="UnlockAsync"/> refuses it, so the device stays locked
    /// until someone unlocks it by hand: use Swipe on Android and no passcode on iOS. <c>UNSUPPORTED_CAPABILITY</c> on a
    /// device agent-device cannot lock (a physical iPhone or iPad, a TV, a device a provider drives through a backend that
    /// has no lock command), and on an Android device whose screen lock is set to None, which has no lock screen to show.
    /// Android 11 to 15 do not report that setting, so there the sleep key is sent, the display turns off, and the lock
    /// fails with <c>ENGINE_FAILURE</c> after about 5 seconds. Android 10 and older do not report the lock type either, so
    /// a lock or an unlock that would change the state fails with <c>ENGINE_FAILURE</c> before any key is sent.
    /// </summary>
    public Task LockAsync(CancellationToken cancellationToken = default) =>
        RunAsync(
            "context.lock",
            "",
            (call, token) => LockScreenAsync("context.lock", "lock", token),
            cancellationToken
        );

    /// <summary>
    /// Unlocks the screen and completes once the device reports it unlocked. Nothing brings an app to the front: check the
    /// screen you expect next. Android wakes the screen and dismisses the keyguard, an iOS simulator swipes up from the
    /// bottom edge. A display that is off turns on even when the screen is not locked (Android always sends its wake key);
    /// an unlocked screen that is on stays as it is. The exception is an iPhone simulator with an always-on display, such
    /// as the iPhone 17 Pro: the unlock can leave its display off, and on iOS 26.5 the text a later fill types does not
    /// reach the app. It never enters a PIN, pattern, password, or passcode: a lock that asks for one is
    /// <c>UNSUPPORTED_CAPABILITY</c>, and so is a device agent-device cannot lock (a physical iPhone or iPad, a TV, a
    /// device a provider drives through a backend that has no lock command).
    /// </summary>
    public Task UnlockAsync(CancellationToken cancellationToken = default) =>
        RunAsync(
            "context.unlock",
            "",
            (call, token) => LockScreenAsync("context.unlock", "unlock", token),
            cancellationToken
        );

    private Task LockScreenAsync(string label, string action, CancellationToken cancellationToken) =>
        Session.DeviceScreenCommandAsync(
            label,
            (client, token) =>
                client.CallAsync(
                    DeviceMethods.CommandLockScreen,
                    Session.Selection.ToArgs(("action", JsonValue.Create(action))),
                    token
                ),
            cancellationToken
        );

    /// <summary>
    /// Whether the screen is currently locked, read directly from the device without changing anything on it: Android's
    /// keyguard state on a phone or tablet, SpringBoard's lock state on an iPhone or iPad simulator (the same state
    /// <see cref="LockAsync"/> and <see cref="UnlockAsync"/> wait for). Reads <c>false</c> when no lock screen is up,
    /// including an Android device whose screen lock is set to None or an iOS simulator whose display turned off without
    /// locking. Does not count as an action for the transition budget. <c>UNSUPPORTED_CAPABILITY</c> on a device
    /// agent-device cannot lock (a physical iPhone or iPad, a TV, a device a provider drives through a backend with no
    /// lock-screen status support, or a daemon older than agent-device 0.21.47), <c>ENGINE_FAILURE</c> when the device
    /// cannot report its lock state or reports an unexpected value. Runs on the app session: after
    /// <see cref="CloseAppAsync"/> it fails with <c>APP_NOT_OPEN</c> until <see cref="OpenAppAsync"/> opens an app.
    /// </summary>
    public Task<bool> IsLockedAsync(CancellationToken cancellationToken = default) =>
        RunAsync("context.isLocked", "", (call, token) => IsLockedCoreAsync(token), cancellationToken);

    private Task<bool> IsLockedCoreAsync(CancellationToken cancellationToken) =>
        Session.DeviceCommandAsync(
            "context.isLocked",
            (client, token) => LockState.ReadLockedAsync(client, Session.Selection, token),
            cancellationToken
        );

    /// <summary>Accepts or dismisses the visible system alert.</summary>
    public Task AlertAsync(AlertAction action, CancellationToken cancellationToken = default) =>
        RunAsync(
            "context.alert",
            action == AlertAction.Accept ? "accept" : "dismiss",
            (call, token) =>
                Session.DeviceScreenCommandAsync(
                    "context.alert",
                    (client, inner) =>
                        client.CallAsync(
                            DeviceMethods.CommandAlert,
                            Session.Selection.ToArgs(
                                ("action", JsonValue.Create(action == AlertAction.Accept ? "accept" : "dismiss"))
                            ),
                            inner
                        ),
                    token
                ),
            cancellationToken
        );

    /// <summary>
    /// Dismisses the soft keyboard: the keyboard's own dismiss key where it has one (Android, iPad), else the way a user
    /// does it on an iPhone, a short drag that a scroll view turns into a dismissal, horizontal first and vertical
    /// second, stopping as soon as the keyboard is gone. Each drag starts at the point nearest the centre of the screen
    /// that no control in the captured accessibility tree covers, inside a scroll view when the screen has one, to avoid
    /// pressing a button or toggling a checkbox. A control the tree leaves out, such as pressable text, can still be hit.
    /// The simulator's "Speed up your typing" tip goes through its Continue button first. A screen with no clear point
    /// above the keyboard, a keyboard reported up with no frame and no keyboard element on screen (so no point is known to be
    /// above it), or a keyboard that outlives both drags, fails with <c>UNSUPPORTED_CAPABILITY</c>; the message names the
    /// alternatives (the app's own Done or close control, or pressing Enter on the field).
    /// </summary>
    internal Task DismissKeyboardAsync(CancellationToken cancellationToken = default) =>
        RunAsync(
            "context.dismissKeyboard",
            "",
            (call, token) => Session.DismissKeyboardAsync(token),
            cancellationToken
        );

    /// <summary>
    /// Whether the soft keyboard is on screen, from a capture (taken again, within the action timeout, while the keyboard is
    /// still moving): what agent-device reported for it (a visibility probe, a measured or derived keyboard frame, or proof
    /// that there is none), else the keyboard or a key drawn on screen in the accessibility tree (the suggestion strip alone,
    /// as with a hardware keyboard, is not one). Only agent-device's proof answers <c>false</c>. Fails when the capture cannot
    /// answer: <c>ENGINE_FAILURE</c> while the keyboard is moving or the tree is still incomplete,
    /// <c>UNSUPPORTED_CAPABILITY</c> when agent-device did not prove the keyboard absent and the tree lists none. It reads the
    /// screen as it is now, so right after an action that opens or closes the keyboard, poll it with <c>Expect.Poll</c>. A
    /// poll reads again after any error: an <c>ENGINE_FAILURE</c> clears once the keyboard settles, while an
    /// <c>UNSUPPORTED_CAPABILITY</c> that lasts (a provider that cannot read the keyboard at all) makes the poll wait out its
    /// whole timeout before it fails. Changes nothing on the device.
    /// </summary>
    internal Task<bool> IsKeyboardShownAsync(CancellationToken cancellationToken = default) =>
        RunAsync("context.isKeyboardShown", "", (call, token) => Session.KeyboardShownAsync(token), cancellationToken);

    /// <summary>
    /// Input to whatever field holds focus, with no locator, as a person types on the soft keyboard once a field has it. Prefer
    /// <c>FillAsync</c> and <c>PressAsync</c> on the field's locator when the tree lists it; these are for a field it leaves out, or for
    /// input after the app moved focus on its own. .NET-only: upstream has <c>screen.keyboard</c> only.
    /// </summary>
    internal DeviceKeyboard Keyboard => _keyboard ??= new DeviceKeyboard(this);

    private DeviceKeyboard? _keyboard;

    /// <summary>
    /// Reads the clipboard. Fails with <c>UNSUPPORTED_CAPABILITY</c> on an Android build with no shell command for the
    /// clipboard service (the Android 16 emulator is one); paste into a field and read the field back instead.
    /// </summary>
    public Task<string> ClipboardAsync(CancellationToken cancellationToken = default) =>
        RunAsync("context.clipboard", "", (call, token) => ClipboardCoreAsync(token), cancellationToken);

    private async Task<string> ClipboardCoreAsync(CancellationToken cancellationToken)
    {
        var result = await Session
            .DeviceCommandAsync(
                "context.clipboard",
                (client, token) =>
                    client.CallAsync(
                        DeviceMethods.CommandClipboard,
                        Session.Selection.ToArgs(("action", JsonValue.Create("read"))),
                        token
                    ),
                cancellationToken
            )
            .ConfigureAwait(false);
        return Text(result?["action"]) == "read" ? Text(result?["text"]) ?? "" : "";
    }

    /// <summary>
    /// Writes the clipboard. Fails with <c>UNSUPPORTED_CAPABILITY</c> on an Android build with no shell command for the
    /// clipboard service (the Android 16 emulator is one).
    /// </summary>
    public Task SetClipboardAsync(string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        return RunAsync(
            "context.setClipboard",
            text.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + " chars",
            (call, token) =>
                Session.DeviceCommandAsync(
                    "context.setClipboard",
                    (client, inner) =>
                        client.CallAsync(
                            DeviceMethods.CommandClipboard,
                            Session.Selection.ToArgs(
                                ("action", JsonValue.Create("write")),
                                ("text", JsonValue.Create(text))
                            ),
                            inner
                        ),
                    token
                ),
            cancellationToken
        );
    }

    /// <summary>Runs one device member as a recorded <c>resource</c> step of the attempt, over its step factory and screen, or unrecorded for a surface no extension built.</summary>
    internal Task RunAsync(
        string api,
        string label,
        Func<EngineCall, CancellationToken, Task> body,
        CancellationToken cancellationToken = default
    ) =>
        RunAsync(
            api,
            label,
            async (call, token) =>
            {
                await body(call, token).ConfigureAwait(false);
                return true;
            },
            cancellationToken
        );

    private Task<T> RunAsync<T>(
        string api,
        string label,
        Func<EngineCall, CancellationToken, Task<T>> body,
        CancellationToken cancellationToken = default
    )
    {
        if (_step is null)
        {
            var call = new EngineCall(cancellationToken, Session.ActionTimeout, OperationOrigin.Test);
            return body(call, cancellationToken);
        }

        var step = _step.Step<CancellationToken, T>(
            new EngineStepOptions { Name = api, Label = _ => label },
            (call, token) => InCallAsync(call, token, body)
        );
        return step(cancellationToken);
    }

    /// <summary>
    /// Runs <paramref name="body"/> under the call's signal and the caller's token, like upstream's <c>step(...)</c> run: the step's own
    /// timeout is left to the step factory, as the engine's own budget handles it (upstream's <c>withTimeout</c>).
    /// </summary>
    private static async Task<T> InCallAsync<T>(
        EngineCall call,
        CancellationToken cancellationToken,
        Func<EngineCall, CancellationToken, Task<T>> body
    )
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var signal = call.Signal.Register(() =>
        {
            if (!call.TimeoutSignal.IsCancellationRequested)
            {
                linked.Cancel();
            }
        });
        return await body(call, linked.Token).ConfigureAwait(false);
    }

    private Task Setting(
        string label,
        string setting,
        string state,
        CancellationToken cancellationToken,
        params (string Key, JsonNode? Value)[] more
    )
    {
        (string Key, JsonNode? Value)[] fields =
        [
            ("setting", JsonValue.Create(setting)),
            ("state", JsonValue.Create(state)),
            .. more,
        ];
        return Session.DeviceCommandAsync(
            label,
            (client, token) => client.CallAsync(DeviceMethods.SettingsUpdate, Session.Selection.ToArgs(fields), token),
            cancellationToken
        );
    }

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}

/// <summary>
/// <see cref="Device.Keyboard"/>: input to the focused field. Each call is a recorded step labelled without the typed text, so typed
/// input never reaches the report.
/// </summary>
internal sealed class DeviceKeyboard
{
    private readonly Device _device;

    internal DeviceKeyboard(Device device) => _device = device;

    /// <summary>
    /// Types plain text into the focused field through the device's text input. A <c>Secret</c> is never typed here: fill it into its
    /// field with <c>FillAsync</c> on the locator.
    /// </summary>
    public Task TypeAsync(string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        return _device.RunAsync(
            "context.keyboard.type",
            $"{text.Length} chars",
            (call, token) => _device.Session.TypeTextAsync(text, false, "context.keyboard.type", token),
            cancellationToken
        );
    }

    /// <summary>
    /// Presses one key on the focused field: <c>Enter</c> presses the soft keyboard's return key, <c>Backspace</c> deletes the
    /// character before the cursor, and <c>Space</c> or one character is typed. Any other named key and any modifier is
    /// <c>UNSUPPORTED_CAPABILITY</c>, since agent-device sends no other key event; a string outside the key grammar is
    /// <c>INVALID_ARGUMENT</c>. On an Android device leased from BrowserStack, TestMu AI, or Revyl, Backspace is
    /// <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    public Task PressAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _device.RunAsync(
            "context.keyboard.press",
            PressLabel(key),
            async (call, token) =>
            {
                if (KeyGrammar.ParseKey(key) is null)
                {
                    throw new TestException(
                        "INVALID_ARGUMENT",
                        $"context.keyboard.press(a string of {key.Length} chars): not a key; press Enter, Space, Backspace, or one character"
                    );
                }

                await _device.Session.PressFocusedKeyAsync(key, token).ConfigureAwait(false);
            },
            cancellationToken
        );
    }

    /// <summary>
    /// The step label of <see cref="PressAsync"/>: a named key as written, since it says nothing of what was typed; a character, or a
    /// string that is no key, by its length only, like <see cref="TypeAsync"/>, so a run of single presses never spells a value into the
    /// report. Upstream's <c>pressLabel</c>.
    /// </summary>
    private static string PressLabel(string key) =>
        KeyGrammar.ParseKey(key) is { Name: not null } ? key : $"{key.Length} chars";
}
