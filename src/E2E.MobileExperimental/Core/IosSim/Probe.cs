// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.MobileExperimental.Core.IosXctest;

namespace E2E.MobileExperimental.Core.IosSim;

// What a simulator needs from this Mac, checked one part at a time. Upstream's `ios_sim/probe.rs`.

internal static class Probe
{
    private const string Info = "/Library/Developer/PrivateFrameworks/CoreSimulator.framework/Resources/Info.plist";

    public static IReadOnlyList<DoctorCheck> Run(string? deviceId, Call call)
    {
        var checks = new List<DoctorCheck> { Xcode() };
        Simulators simulators;
        try
        {
            simulators = Simulators.Connect();
        }
        catch (DriverFailureException failure)
        {
            checks.Add(FromFailure("CoreSimulator", failure.Failure));
            return checks;
        }

        checks.Add(CoreSimulator());
        try
        {
            var devices = simulators.Devices();
            if (devices.Count == 0)
            {
                checks.Add(
                    Check("Simulators", DoctorStatus.Warn, "no simulator with an installed runtime") with
                    {
                        Hint =
                            "add one in Xcode > Window > Devices and Simulators, or run `xcodebuild -downloadPlatform iOS`",
                    }
                );
            }
            else
            {
                var booted = devices.Count(device => device.IsBooted());
                checks.Add(
                    Check(
                        "Simulators",
                        DoctorStatus.Pass,
                        string.Create(CultureInfo.InvariantCulture, $"{devices.Count} available, {booted} booted")
                    )
                );
            }
        }
        catch (DriverFailureException failure)
        {
            checks.Add(FromFailure("Simulators", failure.Failure));
        }

        if (deviceId is not null)
        {
            Device device;
            try
            {
                device = simulators.Find(deviceId);
            }
            catch (DriverFailureException failure)
            {
                checks.Add(FromFailure("Device", failure.Failure) with { OnDevice = true });
                return checks;
            }

            var found = new List<DoctorCheck>();
            DeviceChecks(device, call, found);
            checks.AddRange(found.Select(check => check with { OnDevice = true }));
        }

        return checks;
    }

    private static DoctorCheck Check(string name, DoctorStatus status, string detail) =>
        new()
        {
            Name = name,
            Status = status,
            Detail = detail,
        };

    private static DoctorCheck FromFailure(string name, DriverFailure failure) =>
        Check(name, DoctorStatus.Fail, failure.Message) with
        {
            Hint = failure.Hint,
        };

    private static string? PlistText(string path, string key) =>
        PropertyList.ReadFile(path) is Dictionary<string, object> plist ? plist.GetValueOrDefault(key) as string : null;

    private static DoctorCheck Xcode()
    {
        var directory = Tool.DeveloperDir();
        var version = PlistText(
            Path.Combine(Path.GetDirectoryName(directory.TrimEnd('/')) ?? directory, "version.plist"),
            "CFBundleShortVersionString"
        );
        return version is not null
            ? Check("Xcode", DoctorStatus.Pass, $"{version} at {directory}")
            : Check("Xcode", DoctorStatus.Fail, $"no Xcode at {directory}") with
            {
                Hint = "install Xcode, and select it with `sudo xcode-select -s /Applications/Xcode.app`",
            };
    }

    private static DoctorCheck CoreSimulator()
    {
        var version = PlistText(Info, "CFBundleVersion") ?? "an unknown version";
        // Private methods come and go with Xcode, and each is needed for what it is named after.
        (string What, string Selector)[] needed =
        [
            ("starting apps", "launchApplicationWithID:options:pid:error:"),
            ("reading the screen's elements", "sendAccessibilityRequestAsync:completionQueue:completionHandler:"),
            ("finding input and the screen", "io"),
            ("permissions", "setPrivacyAccessForService:bundleID:granted:error:"),
            ("typing", "setHardwareKeyboardEnabled:keyboardType:error:"),
            ("biometrics and the lock", "darwinNotificationSetState:name:error:"),
            ("the locale", "spawnWithPath:options:terminationQueue:terminationHandler:pid:error:"),
        ];
        List<string> missing;
        try
        {
            var device = ObjC.Class("SimDevice");
            missing = needed
                .Where(method => !ObjC.HasInstanceMethod(device, method.Selector))
                .Select(method => method.What)
                .ToList();
        }
        catch (DriverFailureException failure)
        {
            return FromFailure("CoreSimulator", failure.Failure);
        }

        return missing.Count == 0
            ? Check("CoreSimulator", DoctorStatus.Pass, version)
            : Check(
                "CoreSimulator",
                DoctorStatus.Fail,
                $"{version} has no method for {string.Join(", ", missing)}"
            ) with
            {
                Hint = "use an Xcode version this driver supports, or report it",
            };
    }

    private static void DeviceChecks(Device device, Call call, List<DoctorCheck> checks)
    {
        var name = $"{device.Name()}, {device.RuntimeName()}";
        if (!device.IsBooted())
        {
            checks.Add(
                Check("Device", DoctorStatus.Warn, $"{name}, is not booted") with
                {
                    Hint = $"boot it with `xcrun simctl boot {device.Udid()}`",
                }
            );
            return;
        }

        checks.Add(Check("Device", DoctorStatus.Pass, name));
        Add("Accessibility", () =>
        {
            var started = Call.Now;
            var step = call.Capped(TimeSpan.FromSeconds(10));
            var accessibility = Accessibility.Connect(device);
            var app = accessibility.Front(step);
            var elements = accessibility.ElementsOf(app, null, step)
                ?? throw new DriverFailureException(DriverFailure.Engine("the app in front did not answer"));
            var root = elements.List.Count > 0 ? Tree.Name(elements.List[0].Kind) : "nothing";
            var took = (Call.Now - started).TotalMilliseconds;
            return string.Create(
                CultureInfo.InvariantCulture,
                $"read {elements.List.Count} elements under {root} in {took:F0} ms"
            );
        });
        Add("Screen", () =>
        {
            var started = Call.Now;
            using var screen = Screen.Connect(device, call.Capped(TimeSpan.FromSeconds(10)));
            var frame = screen.CaptureFrame();
            var took = (Call.Now - started).TotalMilliseconds;
            return string.Create(CultureInfo.InvariantCulture, $"{frame.Width}x{frame.Height} in {took:F0} ms");
        });
        try
        {
            // Only a session tests it, since that shows on the screen.
            checks.Add(
                Hid.IsSuspect(device, call.Capped(TimeSpan.FromSeconds(10)))
                    ? FromFailure("Input", Hid.TakenOver(device)) with
                    {
                        Status = DoctorStatus.Warn,
                    }
                    : Check("Input", DoctorStatus.Pass, "ready")
            );
        }
        catch (DriverFailureException failure)
        {
            checks.Add(FromFailure("Input", failure.Failure));
        }

        void Add(string checkName, Func<string> step)
        {
            string? detail = null;
            DriverFailure? failure = null;
            try
            {
                detail = step();
            }
            catch (DriverFailureException raised)
            {
                failure = raised.Failure;
            }

            call.Check();
            checks.Add(
                failure is not null ? FromFailure(checkName, failure) : Check(checkName, DoctorStatus.Pass, detail!)
            );
        }
    }
}
