// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;

namespace E2E.MobileExperimental.Core.IosXctest;

// What this Mac, and the phone when one is named, lack for a session. Upstream's `ios_xctest/doctor.rs`.

internal static class Doctor
{
    private const int RenewDays = 14;

    public static IReadOnlyList<DoctorCheck> Check(string? deviceId, Call call)
    {
        var checks = new List<DoctorCheck>();
        try
        {
            var (version, build) = Tool.XcodeVersion();
            checks.Add(CheckOf("Xcode", DoctorStatus.Pass, $"Xcode {version} ({build})", null));
        }
        // Nothing below can be asked without it.
        catch (DriverFailureException failure)
        {
            return [Problem("Xcode", failure.Failure)];
        }

        try
        {
            var phones = Devicectl.List(call);
            checks.Add(
                CheckOf(
                    "devicectl",
                    DoctorStatus.Pass,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{phones.Count(phone => phone.Reachable())} of {phones.Count} known devices can be reached"
                    ),
                    null
                )
            );
            checks.Add(SigningCheck(deviceId, new ThisMac(call)) with { OnDevice = deviceId is not null });
            // It tells of a keychain that was not read in time as of one with no team in it.
            call.Check();
            if (deviceId is null)
            {
                checks.AddRange(
                    phones
                        .Where(phone => phone.Reachable())
                        .Select(phone => phone.Obstacle())
                        .OfType<DriverFailure>()
                        .Select(failure => Warning("device", failure))
                );
            }
            else if (
                phones.FirstOrDefault(phone =>
                    string.Equals(phone.Udid, deviceId, StringComparison.OrdinalIgnoreCase)
                ) is
                { } phone
            )
            {
                checks.AddRange(StateOf(phone, call).Select(check => check with { OnDevice = true }));
            }
            else
            {
                checks.Add(
                    CheckOf(
                        "device",
                        DoctorStatus.Fail,
                        $"this Mac knows no iPhone or iPad {deviceId}",
                        "connect it with a cable and trust this Mac"
                    ) with
                    {
                        OnDevice = true,
                    }
                );
            }
        }
        catch (DriverFailureException failure)
        {
            call.Check();
            checks.Add(
                deviceId is null ? Warning("devicectl", failure.Failure) : Problem("devicectl", failure.Failure)
            );
        }

        return checks;
    }

    private static DoctorCheck CheckOf(string name, DoctorStatus status, string detail, string? hint) =>
        new()
        {
            Name = name,
            Status = status,
            Detail = detail,
            Hint = hint,
        };

    private static DoctorCheck Problem(string name, DriverFailure failure) =>
        CheckOf(name, DoctorStatus.Fail, failure.Message, failure.Hint);

    /// <summary>A phone that nobody asked about does not fail the machine.</summary>
    private static DoctorCheck Warning(string name, DriverFailure failure) =>
        CheckOf(name, DoctorStatus.Warn, failure.Message, failure.Hint);

    private static List<DoctorCheck> StateOf(Phone phone, Call call)
    {
        var name = $"{phone.Name} ({phone.Model}, iOS {phone.OsVersion ?? "unknown"})";
        if (phone.Obstacle() is { } obstacle)
        {
            return [Problem("device", obstacle)];
        }

        List<DoctorCheck> checks =
        [
            CheckOf("device", DoctorStatus.Pass, $"{name} is paired and in Developer Mode", null),
        ];
        if (phone.DeveloperServices == false)
        {
            checks.Add(
                CheckOf(
                    "developer disk image",
                    DoctorStatus.Warn,
                    "its services do not run yet; the first session starts them",
                    "if that fails, open Xcode's Devices window with the device connected, or update Xcode"
                )
            );
        }

        try
        {
            checks.Add(
                Devicectl.IsLockedPhone(phone.Udid, call)
                    ? CheckOf("lock", DoctorStatus.Fail, "the device is locked", "unlock it, and turn Auto-Lock off")
                    : CheckOf("lock", DoctorStatus.Pass, "the device is unlocked", null)
            );
        }
        catch (DriverFailureException failure)
        {
            call.Check();
            checks.Add(Warning("lock", failure.Failure));
        }

        return checks;
    }

    /// <summary>Which team signs the runner, and for how long its profile does. Upstream's <c>signing</c>.</summary>
    private static DoctorCheck SigningCheck(string? udid, IKeys keys)
    {
        const string Name = "signing";
        const string Renew = "renew it in Xcode, or set E2E_IOS_ALLOW_PROVISIONING_UPDATES=1 to let Xcode do so";
        Signing signing;
        try
        {
            signing = Signing.Resolve(udid, keys);
        }
        catch (DriverFailureException failure)
        {
            return udid is null ? Warning(Name, failure.Failure) : Problem(Name, failure.Failure);
        }

        // Only a session on a phone needs a profile, and Xcode may be allowed to create it.
        var missing = udid is not null && !signing.UpdateProfiles ? DoctorStatus.Fail : DoctorStatus.Warn;
        var best = keys.Profiles()
            .Where(profile =>
                profile.Team == signing.Team && profile.CoversApp(signing.RunnerId()) && profile.SignsTestsOn(udid)
            )
            // The last of equals, as `max_by_key` takes.
            .OrderBy(profile => profile.Expires)
            .LastOrDefault();
        if (best is null)
        {
            var device = udid is null ? "" : " that includes this device";
            return CheckOf(
                Name,
                missing,
                $"the team {signing.Team} signs, and this Mac has no profile of it for {signing.RunnerId()}{device}",
                "set E2E_IOS_ALLOW_PROVISIONING_UPDATES=1 to let Xcode create one, E2E_IOS_BUNDLE_PREFIX to an app id that a profile covers, or E2E_IOS_TEAM_ID to another team"
            );
        }

        var days = Math.Max((long)(best.Expires - DateTime.UtcNow).TotalSeconds, 0) / 86_400;
        var profile = $"\"{best.Name}\" of the team {best.Team} ({best.TeamName})";
        if (best.HasExpired())
        {
            return CheckOf(Name, missing, $"{profile} has expired", Renew);
        }

        return CheckOf(
            Name,
            days < RenewDays ? DoctorStatus.Warn : DoctorStatus.Pass,
            string.Create(CultureInfo.InvariantCulture, $"{profile} is good for {days} more days"),
            days < RenewDays ? Renew : null
        );
    }
}
