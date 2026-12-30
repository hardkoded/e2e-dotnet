// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;

namespace E2E.MobileExperimental.Core.Android;

// What a machine, and one device, need before a session can open. Upstream's `android/doctor.rs`.

internal static class Doctor
{
    /// <summary>The oldest Android the server runs on: 9.</summary>
    private const uint OldestSdk = 28;

    private static readonly TimeSpan DeviceLimit = TimeSpan.FromSeconds(10);

    public static DoctorCheck Check(string name, DoctorStatus status, string detail, string? hint) =>
        new()
        {
            Name = name,
            Status = status,
            Detail = detail,
            Hint = hint,
        };

    private static bool IsFound(string tool) =>
        Path.IsPathFullyQualified(tool)
        || (
            Environment.GetEnvironmentVariable("PATH") is { } path
            && path.Split(Path.PathSeparator).Any(directory => File.Exists(Path.Combine(directory, tool)))
        );

    /// <summary>The devices a session could open on. With none of them, and none to boot, no test can run.</summary>
    public static DoctorCheck Pool(IReadOnlyList<Listed> devices, bool canBoot)
    {
        var ready = devices.Count(device => device.IsReady());
        if (ready == 0 && devices.Count == 0)
        {
            return Check(
                "android devices",
                canBoot ? DoctorStatus.Warn : DoctorStatus.Fail,
                "none is connected",
                "boot an emulator, or connect a phone with USB debugging on"
            );
        }

        if (ready < devices.Count)
        {
            var refused = devices
                .Where(device => !device.IsReady())
                .Select(device => $"{device.Serial} is {device.State}");
            return Check(
                "android devices",
                DoctorStatus.Warn,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{ready} of {devices.Count} are ready: {string.Join(", ", refused)}"
                ),
                "unlock the phone and accept its debugging prompt, or reconnect it"
            );
        }

        return Check(
            "android devices",
            DoctorStatus.Pass,
            string.Create(CultureInfo.InvariantCulture, $"ready: {ready}"),
            null
        );
    }

    public static List<DoctorCheck> Examine(Server server, string? serial, Call call)
    {
        var checks = new List<DoctorCheck>();
        var adb = Adb.AdbBinary();
        checks.Add(
            IsFound(adb)
                ? Check("android sdk", DoctorStatus.Pass, $"adb is {adb}", null)
                : Check(
                    "android sdk",
                    DoctorStatus.Warn,
                    "adb is not installed, so a missing ADB server cannot be started",
                    "install Android's platform-tools and set ANDROID_HOME"
                )
        );
        var avds = Emulator.Avds();
        var hasEmulator = IsFound(Adb.SdkTool("emulator", "emulator"));
        checks.Add(
            (hasEmulator, avds.Count) switch
            {
                (true, 0) => Check(
                    "android emulator",
                    DoctorStatus.Warn,
                    "no virtual device is set up",
                    "create one in Android Studio's device manager, or connect a phone"
                ),
                (true, var count) => Check(
                    "android emulator",
                    DoctorStatus.Pass,
                    string.Create(CultureInfo.InvariantCulture, $"virtual devices: {count}"),
                    null
                ),
                _ => Check(
                    "android emulator",
                    DoctorStatus.Warn,
                    "the emulator is not installed, so only connected devices can be used",
                    null
                ),
            }
        );
        try
        {
            var version = server.Version(call);
            version = uint.TryParse(
                version,
                NumberStyles.AllowHexSpecifier,
                CultureInfo.InvariantCulture,
                out var number
            )
                ? number.ToString(CultureInfo.InvariantCulture)
                : version;
            checks.Add(
                Check("adb server", DoctorStatus.Pass, $"version {version} answers at {server.Address()}", null)
            );
        }
        catch (DriverFailureException failure)
        {
            call.Check();
            checks.Add(Check("adb server", DoctorStatus.Fail, failure.Failure.Message, failure.Failure.Hint));
            return checks;
        }

        var devices = AndroidBackend.AndroidDevices(server, call);
        if (serial is null)
        {
            checks.Add(Pool(devices, hasEmulator && server.IsLocal() && avds.Count > 0));
            return checks;
        }

        var found = devices.FirstOrDefault(device => device.Serial == serial);
        checks.Add(
            (
                found switch
                {
                    null when avds.Any(avd => avd.Name == serial) => Check(
                        "android device",
                        DoctorStatus.Pass,
                        $"{serial} is a virtual device that is not running",
                        "boot it first"
                    ),
                    null => Check(
                        "android device",
                        DoctorStatus.Fail,
                        $"{serial} is not connected",
                        "list the connected devices with `adb devices`"
                    ),
                    _ when !found.IsReady() => Check(
                        "android device",
                        DoctorStatus.Fail,
                        $"{serial} is {found.State}",
                        "unlock the device and accept its debugging prompt, or reconnect it"
                    ),
                    _ => Answering(server, serial, call),
                }
            ) with
            {
                OnDevice = true,
            }
        );
        return checks;
    }

    // .NET-only: the arm of upstream's `examine` that asks a ready device.
    private static DoctorCheck Answering(Server server, string serial, Call call)
    {
        var limited = call.Capped(DeviceLimit);
        string answer;
        try
        {
            answer = server
                .Device(serial, limited)
                .Shell("getprop ro.build.version.sdk; getprop sys.boot_completed", limited)
                .Text();
        }
        catch (DriverFailureException failure)
        {
            call.Check();
            return Check("android device", DoctorStatus.Fail, failure.Failure.Message, failure.Failure.Hint);
        }

        var lines = AndroidBackend.Lines(answer).ToList();
        uint.TryParse(
            lines.Count > 0 ? lines[0].Trim() : "",
            NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture,
            out var sdk
        );
        if (sdk < OldestSdk)
        {
            return Check(
                "android device",
                DoctorStatus.Fail,
                string.Create(CultureInfo.InvariantCulture, $"{serial} runs API {sdk}"),
                "use Android 9 (API 28) or later"
            );
        }

        return lines.Count < 2 || lines[1].Trim() != "1"
            ? Check(
                "android device",
                DoctorStatus.Fail,
                $"{serial} is still booting",
                "wait for it to reach the home screen"
            )
            : Check(
                "android device",
                DoctorStatus.Pass,
                string.Create(CultureInfo.InvariantCulture, $"{serial} is ready and runs API {sdk}"),
                null
            );
    }
}
