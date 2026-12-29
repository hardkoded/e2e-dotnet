// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using E2E.Engine;
using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental;

/// <summary>Orientations <c>context.setOrientation()</c> accepts. Upstream's <c>DeviceOrientation</c>.</summary>
public enum DeviceOrientation
{
    Portrait,
    PortraitUpsideDown,
    LandscapeLeft,
    LandscapeRight,
}

/// <summary>The state <c>context.setNetwork()</c> puts Wi-Fi in. Upstream's <c>'online' | 'offline'</c>.</summary>
public enum NetworkState
{
    Online,
    Offline,
}

/// <summary>A simulated location. Upstream's <c>setLocation</c> coordinates.</summary>
public readonly record struct Coordinates(double Latitude, double Longitude);

/// <summary>The app in front. Upstream's <c>ForegroundApp</c>.</summary>
/// <param name="Name">The app's name, or its bundle id when the platform reported none.</param>
/// <param name="BundleId">The bundle id or package, when the device reported one.</param>
public sealed record ForegroundApp(string Name, string? BundleId = null);

/// <summary>
/// The driver session behind a mobile context, read through <c>context.unstable_raw</c>. Upstream's <c>DeviceSession</c>.
/// </summary>
public sealed class DeviceSession
{
    internal DeviceSession(
        Platform platform,
        string session,
        string deviceId,
        string deviceName,
        IOpenMobileDriver driver
    )
    {
        Platform = platform;
        Session = session;
        DeviceId = deviceId;
        DeviceName = deviceName;
        Driver = driver;
    }

    /// <summary>The platform the target drives.</summary>
    public Platform Platform { get; }

    /// <summary>The session's name: <c>&lt;session&gt;-&lt;run id&gt;-t&lt;target hash&gt;-&lt;n&gt;</c> for worker <c>n</c>, where <c>&lt;session&gt;</c> is the <c>session</c> option, <c>e2e</c> by default. A second context has <c>-ctx-&lt;id&gt;</c> after it.</summary>
    public string Session { get; }

    /// <summary>The device id: a simulator UDID or an Android serial.</summary>
    public string DeviceId { get; }

    /// <summary>The device's name, such as <c>iPhone 16</c>.</summary>
    public string DeviceName { get; }

    /// <summary>The open driver: each operation takes its parameters and a <c>{ timeoutMs, signal }</c>, and answers <c>{ ok, value }</c> or <c>{ ok, error }</c>.</summary>
    public IOpenMobileDriver Driver { get; }
}

/// <summary>
/// What <c>context.Metadata</c> names about the device a mobile context drives. Upstream's <c>MobileMetadata</c>. The properties read the
/// handle's open device on each access, so a fact the engine learns late is current.
/// </summary>
public sealed class MobileMetadata
{
    private readonly HeldSurface _held;

    internal MobileMetadata(HeldSurface held) => _held = held;

    /// <summary>The device id: a simulator UDID or an Android serial.</summary>
    public string DeviceId => _held.Value.BoundDevice.DeviceId;

    /// <summary>The device's name, such as <c>iPhone 16</c>.</summary>
    public string DeviceName => _held.Value.BoundDevice.DeviceName;

    /// <summary>The raw driver session name.</summary>
    public string Session => _held.Value.BoundDevice.Session;
}

/// <summary>
/// The device members a mobile context adds: deterministic device management this engine contributes, read as
/// <c>context.Members&lt;Device&gt;()</c>. Every method reads the cancellation token of its own call and records a step through
/// <see cref="EngineStepFactory"/> when the extension built it. Upstream's <c>MobileContextMembers</c> (<c>device.ts</c>).
/// </summary>
public sealed class Device
{
    private const string IosOffline =
        "an iOS simulator shares the Mac's network, and nothing can switch an iPhone's radios, so the app would stay online";

    private readonly HeldSurface _held;
    private readonly EngineStepFactory _step;

    internal Device(HeldSurface held, EngineStepFactory step)
    {
        _held = held;
        _step = step;
    }

    private NativeMobileSurface Surface => _held.Value;

    /// <summary>Upstream's <c>contextMembers</c>.</summary>
    internal static Device ContextMembers(HeldSurface held, EngineStepFactory step) => new(held, step);

    /// <summary>Upstream's <c>deviceMetadata</c>.</summary>
    internal static MobileMetadata DeviceMetadata(HeldSurface held) => new(held);

    /// <summary>Upstream's <c>rawSession</c>.</summary>
    internal static DeviceSession RawSession(NativeMobileSurface surface)
    {
        ArgumentNullException.ThrowIfNull(surface);
        var bound = surface.BoundDevice;
        return new DeviceSession(
            surface.Options.Platform,
            bound.Session,
            bound.DeviceId,
            bound.DeviceName,
            surface.RequireDriver()
        );
    }

    /// <summary>
    /// The raw driver session this test drives, for what the methods here do not cover. Calls through <see cref="DeviceSession.Driver"/>
    /// bypass e2e: they are not steps, so the report and trace leave them out, the agent's cache does not replay them, their arguments reach
    /// the driver unredacted, and nothing waits for the screen to settle after one. Unstable: it may change or go away in any release.
    /// Upstream's <c>unstable_raw</c>.
    /// </summary>
    public DeviceSession UnstableRaw => RawSession(Surface);

    /// <summary>
    /// Switches an Android device's Wi-Fi. On iOS <see cref="NetworkState.Offline"/> is <c>UNSUPPORTED_CAPABILITY</c>, since a simulator
    /// shares the Mac's network; <see cref="NetworkState.Online"/> sends nothing there, so a cleanup hook shared with Android passes.
    /// </summary>
    public Task SetNetworkAsync(NetworkState state) =>
        RunAsync("setNetwork", state == NetworkState.Offline ? "offline" : "online", async call =>
        {
            var surface = Surface;
            if (surface.Options.Platform == Platform.Android)
            {
                await surface
                    .Command(
                        "context.setNetwork",
                        (driver, bounded) => driver.SetWifi(state != NetworkState.Offline, bounded),
                        call
                    )
                    .ConfigureAwait(false);
            }
            else if (state == NetworkState.Offline)
            {
                throw Support.Unsupported(
                    $"context.setNetwork('offline') turns off an Android device's Wi-Fi; {IosOffline}"
                );
            }
        });

    /// <summary>
    /// Switches an Android device's airplane mode, Wi-Fi and cellular together. On iOS, as for <see cref="SetNetworkAsync"/>, <c>true</c>
    /// is <c>UNSUPPORTED_CAPABILITY</c> and <c>false</c> sends nothing.
    /// </summary>
    public Task SetAirplaneModeAsync(bool enabled) => RunAsync("setAirplaneMode", null, async call =>
        {
            var surface = Surface;
            if (surface.Options.Platform == Platform.Android)
            {
                await surface
                    .Command(
                        "context.setAirplaneMode",
                        (driver, bounded) => driver.SetAirplaneMode(enabled, bounded),
                        call
                    )
                    .ConfigureAwait(false);
            }
            else if (enabled)
            {
                throw Support.Unsupported(
                    $"context.setAirplaneMode(true) cuts an Android device's radios; {IosOffline}"
                );
            }
        });

    /// <summary>
    /// Grants, denies, or resets one permission for the pinned app, which need not be running. A change terminates a running app on iOS, a
    /// revoke one on Android, so it goes before the <c>app.open()</c> a test starts with.
    /// </summary>
    public Task SetPermissionAsync(Permission permission, PermissionState state) =>
        RunAsync(
            "setPermission",
            Enum.IsDefined(permission)
                ? PermissionName(permission)
                : ((int)permission).ToString(CultureInfo.InvariantCulture),
            call => Surface.SetPermission(permission, state, call)
        );

    /// <summary>
    /// Sets the simulated location, switching location services on first on Android. A latitude outside -90 to 90, a longitude outside -180
    /// to 180, or either one not a finite number is <c>INVALID_ARGUMENT</c>, before any device command.
    /// </summary>
    public Task SetLocationAsync(Coordinates coordinates) => RunAsync("setLocation", null, call =>
        {
            var (latitude, longitude) = RequireCoordinates(coordinates);
            return Surface.Command(
                "context.setLocation",
                (driver, bounded) =>
                    driver.SetLocation(new LocationParams { Latitude = latitude, Longitude = longitude }, bounded),
                call
            );
        });

    private static (double Latitude, double Longitude) RequireCoordinates(Coordinates coordinates)
    {
        Coordinate(coordinates.Latitude, "latitude", 90);
        Coordinate(coordinates.Longitude, "longitude", 180);
        return (coordinates.Latitude, coordinates.Longitude);
    }

    private static void Coordinate(double value, string name, double limit)
    {
        if (double.IsFinite(value) && Math.Abs(value) <= limit)
        {
            return;
        }

        throw new TestException(
            "INVALID_ARGUMENT",
            $"context.setLocation: {name} must be a finite number from -{limit.ToString(CultureInfo.InvariantCulture)} to {limit.ToString(CultureInfo.InvariantCulture)}, got {NumberLabel(value)}"
        );
    }

    private static string NumberLabel(double value) =>
        double.IsNaN(value) ? "NaN"
        : double.IsPositiveInfinity(value) ? "Infinity"
        : double.IsNegativeInfinity(value) ? "-Infinity"
        : value
            .ToString("R", CultureInfo.InvariantCulture)
            .Replace("E+", "e+", StringComparison.Ordinal)
            .Replace("E-", "e-", StringComparison.Ordinal);

    /// <summary>Turns simulated location off; on Android that is location services off, until the next <see cref="SetLocationAsync"/>.</summary>
    public Task ClearLocationAsync() =>
        RunAsync("clearLocation", null, call =>
            Surface.Command("context.clearLocation", (driver, bounded) => driver.ClearLocation(bounded), call)
        );

    /// <summary>Sets the system appearance.</summary>
    public Task SetAppearanceAsync(Appearance appearance) =>
        RunAsync(
            "setAppearance",
            Enum.IsDefined(appearance)
                ? WireName(appearance)
                : ((int)appearance).ToString(CultureInfo.InvariantCulture),
            call =>
                Surface.Command(
                    "context.setAppearance",
                    (driver, bounded) => driver.SetAppearance(appearance, bounded),
                    call
                )
        );

    /// <summary>
    /// Sets the device's language and region from a BCP 47 tag of a language, an optional script, and an optional region
    /// (<c>'fr-FR'</c>, <c>'ja'</c>, <c>'zh-Hans-CN'</c>); any other value is <c>INVALID_ARGUMENT</c> before any device command. When the
    /// attempt ends, the engine puts back the locale the device had before its first <c>setLocale</c>.
    /// </summary>
    public Task SetLocaleAsync(string locale) =>
        RunStepWithLabelAsync("setLocale", LocaleLabel, call => Surface.SetLocale(locale, call));

    /// <summary>Rotates the device.</summary>
    public Task SetOrientationAsync(DeviceOrientation orientation) =>
        RunAsync(
            "setOrientation",
            Enum.IsDefined(orientation)
                ? OrientationName(orientation)
                : ((int)orientation).ToString(CultureInfo.InvariantCulture),
            call =>
                Surface.ScreenCommand(
                    "context.setOrientation",
                    (driver, bounded) => driver.SetOrientation(ToOrientation(orientation), bounded),
                    call
                )
        );

    /// <summary>Puts a foldable simulator or emulator in a hinge pose.</summary>
    public Task FoldAsync(FoldPose pose) =>
        RunAsync(
            "fold",
            Enum.IsDefined(pose) ? WireName(pose) : ((int)pose).ToString(CultureInfo.InvariantCulture),
            call => Surface.ScreenCommand("context.fold", (driver, bounded) => driver.Fold(pose, bounded), call)
        );

    /// <summary>Simulates one biometric attempt on the open app.</summary>
    public Task SetBiometricsAsync(BiometricSensor sensor, BiometricMatch result) =>
        RunAsync("setBiometrics", null, call =>
            Surface.Command(
                "context.setBiometrics",
                (driver, bounded) =>
                    driver.Biometric(new BiometricParams { Sensor = sensor, Result = result }, bounded),
                call
            )
        );

    /// <summary>Enrolls or unenrolls the simulator's Face ID or Touch ID. On Android or a physical iOS device it is <c>UNSUPPORTED_CAPABILITY</c>.</summary>
    public Task EnrollBiometricsAsync(BiometricSensor sensor, bool enrolled) =>
        RunAsync("enrollBiometrics", null, call =>
            Surface.Command(
                "context.enrollBiometrics",
                (driver, bounded) =>
                    driver.EnrollBiometric(new EnrollBiometricParams { Sensor = sensor, Enrolled = enrolled }, bounded),
                call
            )
        );

    /// <summary>Resets the simulator's keychain, every app's. iOS simulator only; Android is <c>UNSUPPORTED_CAPABILITY</c>.</summary>
    public Task ClearKeychainAsync() => RunAsync("clearKeychain", null, async call =>
        {
            var surface = Surface;
            if (surface.Options.Platform == Platform.Android)
            {
                throw Support.Unsupported(
                    "context.clearKeychain resets an iOS simulator keychain; Android has none to reset"
                );
            }

            await surface
                .Command("context.clearKeychain", (driver, bounded) => driver.ClearKeychain(bounded), call)
                .ConfigureAwait(false);
        });

    /// <summary>The app in front, read from the device. <c>APP_NOT_OPEN</c> when no app is.</summary>
    public Task<ForegroundApp> ForegroundAppAsync() => RunAsync("foregroundApp", null, async call =>
        {
            var app = await Surface
                .Command("context.foregroundApp", (driver, bounded) => driver.ForegroundApp(bounded), call)
                .ConfigureAwait(false);
            if (app is null)
            {
                throw Support.InvalidState("context.foregroundApp failed: no app is in front; call app.open() first");
            }

            return new ForegroundApp(app.Name ?? app.BundleId, app.BundleId);
        });

    /// <summary>Sends the device to its home screen.</summary>
    public Task HomeAsync() =>
        RunAsync("home", null, call =>
            Surface.ScreenCommand("context.home", (driver, bounded) => driver.Home(bounded), call)
        );

    /// <summary>Presses one TV remote button.</summary>
    public Task PressRemoteAsync(RemoteKey key) =>
        RunAsync(
            "pressRemote",
            Enum.IsDefined(key) ? WireName(key) : ((int)key).ToString(CultureInfo.InvariantCulture),
            call =>
            {
                Remote.RequireRemoteKey(key);
                return Surface.PressOnDevice(
                    "context.pressRemote",
                    (driver, bounded) => driver.PressRemote(key, bounded),
                    call
                );
            }
        );

    /// <summary>Presses one hardware button: volume up, volume down, or power.</summary>
    public Task PressButtonAsync(HardwareButton button) =>
        RunAsync(
            "pressButton",
            Enum.IsDefined(button) ? Buttons.WireName(button) : ((int)button).ToString(CultureInfo.InvariantCulture),
            call =>
            {
                Buttons.RequireHardwareButton(button);
                return Surface.PressOnDevice(
                    "context.pressButton",
                    (driver, bounded) => driver.PressButton(button, bounded),
                    call
                );
            }
        );

    /// <summary>Shakes the device once.</summary>
    public Task ShakeAsync() =>
        RunAsync("shake", null, call =>
            Surface.ScreenCommand("context.shake", (driver, bounded) => driver.Shake(bounded), call)
        );

    /// <summary>Locks the screen and resolves once the device reports it locked.</summary>
    public Task LockAsync() =>
        RunAsync("lock", null, call =>
            Surface.ScreenCommand("context.lock", (driver, bounded) => driver.Lock(bounded), call)
        );

    /// <summary>Unlocks the screen and resolves once the device reports it unlocked.</summary>
    public Task UnlockAsync() =>
        RunAsync("unlock", null, call =>
            Surface.ScreenCommand("context.unlock", (driver, bounded) => driver.Unlock(bounded), call)
        );

    /// <summary>Whether the screen is currently locked, read directly from the device without changing anything on it.</summary>
    public Task<bool> IsLockedAsync() =>
        RunAsync("isLocked", null, call =>
            Surface.Command("context.isLocked", (driver, bounded) => driver.IsLocked(bounded), call)
        );

    /// <summary>Accepts or dismisses the visible system alert.</summary>
    public Task AlertAsync(AlertAction action) =>
        RunAsync(
            "alert",
            Enum.IsDefined(action) ? WireName(action) : ((int)action).ToString(CultureInfo.InvariantCulture),
            call => Surface.ScreenCommand("context.alert", (driver, bounded) => driver.Alert(action, bounded), call)
        );

    /// <summary>Reads the clipboard.</summary>
    public Task<string> ClipboardAsync() =>
        RunAsync("clipboard", null, call =>
            Surface.Command("context.clipboard", (driver, bounded) => driver.ReadClipboard(bounded), call)
        );

    /// <summary>Writes the clipboard.</summary>
    public Task SetClipboardAsync(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return RunAsync("setClipboard", $"{text.Length.ToString(CultureInfo.InvariantCulture)} chars", call =>
            Surface.Command("context.setClipboard", (driver, bounded) => driver.WriteClipboard(text, bounded), call)
        );
    }

    private Task RunAsync(string name, string? label, Func<EngineCall, Task> run) =>
        RunStepAsync(name, label, async call =>
        {
            await run(call).ConfigureAwait(false);
            return true;
        });

    private Task<T> RunAsync<T>(string name, string? label, Func<EngineCall, Task<T>> run) =>
        RunStepAsync(name, label, run);

    private async Task<T> RunStepAsync<T>(string name, string? label, Func<EngineCall, Task<T>> run)
    {
        var options = new EngineStepOptions { Name = $"context.{name}" };
        if (label is not null)
        {
            options = options with { Label = _ => label };
        }

        var step = _step.Step<T>(options, call => run(call));
        return await step().ConfigureAwait(false);
    }

    private Task RunStepWithLabelAsync(string name, Func<object?[], string> label, Func<EngineCall, Task> run) =>
        RunStepWithLabelAsync(name, label, async call =>
        {
            await run(call).ConfigureAwait(false);
            return true;
        });

    private async Task<T> RunStepWithLabelAsync<T>(
        string name,
        Func<object?[], string> label,
        Func<EngineCall, Task<T>> run
    )
    {
        var options = new EngineStepOptions { Name = $"context.{name}", Label = label };
        var step = _step.Step<T>(options, call => run(call));
        return await step().ConfigureAwait(false);
    }

    private static string LocaleLabel(object?[] args)
    {
        if (args.Length == 0)
        {
            return "undefined";
        }

        return args[0] switch
        {
            string text => text,
            null => "object",
            bool => "boolean",
            sbyte or byte or short or ushort or int or uint or long or ulong or float or double or decimal => "number",
            _ => "object",
        };
    }

    private static string WireName<T>(T value)
        where T : struct, Enum => JsonNamingPolicy.KebabCaseLower.ConvertName(value.ToString());

    private static string PermissionName(Permission permission) =>
        JsonNamingPolicy.KebabCaseLower.ConvertName(permission.ToString());

    private static string OrientationName(DeviceOrientation orientation) =>
        orientation switch
        {
            DeviceOrientation.Portrait => "portrait",
            DeviceOrientation.PortraitUpsideDown => "portrait-upside-down",
            DeviceOrientation.LandscapeLeft => "landscape-left",
            DeviceOrientation.LandscapeRight => "landscape-right",
            _ => ((int)orientation).ToString(CultureInfo.InvariantCulture),
        };

    private static Orientation ToOrientation(DeviceOrientation orientation) =>
        orientation switch
        {
            DeviceOrientation.Portrait => Orientation.Portrait,
            DeviceOrientation.PortraitUpsideDown => Orientation.PortraitUpsideDown,
            DeviceOrientation.LandscapeLeft => Orientation.LandscapeLeft,
            DeviceOrientation.LandscapeRight => Orientation.LandscapeRight,
            _ => throw new TestException(
                "INVALID_ARGUMENT",
                $"context.setOrientation({((int)orientation).ToString(CultureInfo.InvariantCulture)}): not an orientation; use portrait, portrait-upside-down, landscape-left, or landscape-right"
            ),
        };
}
