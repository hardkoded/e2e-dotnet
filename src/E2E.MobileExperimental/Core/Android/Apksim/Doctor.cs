// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;

namespace E2E.MobileExperimental.Core.Android.Apksim;

// What this machine, and one instance, need before a session can open. Upstream's `android/apksim/doctor.rs`.

[UnsupportedOSPlatform("windows")]
internal static class ApksimDoctor
{
    /// <summary>
    /// The commands this driver sends. The protocol has no version and Google describes it nowhere, so another engine is known
    /// by what it misses.
    /// </summary>
    private static readonly string[] s_commands =
    [
        "ping",
        "dump-views",
        "windows",
        "screenshot",
        "layers",
        "back",
        "input",
        "rotate",
        "night",
        "location",
        "am",
        "dumpsys",
        "quit",
    ];

    internal static List<string> Misses(string help)
    {
        var known = AndroidBackend
            .Lines(help)
            .Select(line => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault())
            .ToHashSet(StringComparer.Ordinal);
        return s_commands.Where(command => !known.Contains(command)).ToList();
    }

    private static DoctorCheck Check(string name, DoctorStatus status, string detail, string? hint) =>
        Android.Doctor.Check(name, status, detail, hint);

    private static DoctorCheck Refused(string name, DriverFailure failure) =>
        Check(name, DoctorStatus.Fail, failure.Message, failure.Hint);

    private static DoctorCheck Command(string? deviceId, Call call)
    {
        try
        {
            return Check("android apksim", DoctorStatus.Pass, Cli.Find(call).Describe(), null);
        }
        catch (DriverFailureException failure) when (deviceId is not null)
        {
            return Refused("android apksim", failure.Failure);
        }
        // Nobody has to have apksim, so its lack is no more than a note unless an instance is named.
        catch (DriverFailureException)
        {
            return Check(
                "android apksim",
                DoctorStatus.Pass,
                "not set up, which only a target on apksim:<instance> needs",
                null
            );
        }
    }

    private static DoctorCheck Device(string deviceId, Call call)
    {
        Instance instance;
        try
        {
            instance = Instances.OfUser().Instance(ApksimBackend.Named(deviceId, call), call);
        }
        catch (DriverFailureException failure)
        {
            return Refused("android device", failure.Failure);
        }

        DoctorCheck Ready(string detail) => Check("android device", DoctorStatus.Pass, detail, null);
        if (!Directory.Exists(instance.Directory))
        {
            return Ready($"{deviceId} does not exist yet, and the first install creates it");
        }

        if (!instance.Control().Answers(call))
        {
            return instance.Control().Listens()
                ? Check(
                    "android device",
                    DoctorStatus.Fail,
                    $"the engine of {deviceId} is unresponsive: it takes connections and does not answer",
                    "end the engine's process, and open the app again"
                )
                : Ready($"{deviceId} is ready, and no app runs in it");
        }

        try
        {
            var missing = Misses(instance.Control().ReadText("help", call));
            return missing.Count == 0
                ? Ready($"{deviceId} is ready, and an app runs in it")
                : Check(
                    "android device",
                    DoctorStatus.Fail,
                    $"the engine of {deviceId} does not know {string.Join(", ", missing)}",
                    "this driver was made for apksim 1.1: update the Android CLI, or E2E.MobileExperimental"
                );
        }
        catch (DriverFailureException failure)
        {
            return Refused("android device", failure.Failure);
        }
    }

    public static IReadOnlyList<DoctorCheck> Examine(string? deviceId, Call call) =>
        deviceId is null
            ? [Command(null, call)]
            : [Command(deviceId, call), Device(deviceId, call) with { OnDevice = true }];
}
