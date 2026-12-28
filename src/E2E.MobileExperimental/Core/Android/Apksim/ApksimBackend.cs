// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.MobileExperimental.Core.Android.Apksim;

// Google's droidsim, which the Android CLI runs as `apksim`: one APK as a process of this machine, with no emulator.
// Upstream's `android/apksim/mod.rs`.
//
// `Control` speaks to a running engine, `Cli` starts one and installs apps, and `Instance` is what an engine keeps on disk.
// `ViewTree` turns the engine's views into the tree of a device, so the Android `Tree` means the same for both, and `Secrets`
// keeps back what a password field shows, which the engine hands out as it is. The rest of `ApksimSession` is the operations.
//
// An app here runs as the user, with nothing between it and the user's files. So an instance is listed and never chosen: a
// session names it.

/// <summary>Upstream's <c>Apksim</c>, which cannot be called so here: it is the name of the namespace.</summary>
internal sealed class ApksimBackend : IMobileBackend
{
    private const string Prefix = "apksim:";

    /// <summary>The instance a device id names, when it is one of this backend.</summary>
    public static string? InstanceOf(string deviceId) =>
        deviceId.StartsWith(Prefix, StringComparison.Ordinal) ? deviceId[Prefix.Length..] : null;

    /// <summary>The device id of an instance.</summary>
    public static string IdOf(string instance) => $"{Prefix}{instance}";

    /// <summary>The name in a device id, refused when no instance can have it.</summary>
    internal static string Named(string deviceId, Call call)
    {
        var name = InstanceOf(deviceId) ?? "";
        return Instances.IsName(name)
            ? name
            : throw new DriverFailureException(
                DriverFailure
                    .InvalidConfig($"{call.Label}: \"{deviceId}\" names no apksim instance")
                    .WithHint(
                        "write apksim:<instance>, with letters, digits, `_`, `-`, and `.` in the name and at least one that is not a digit"
                    )
            );
    }

    private static DeviceInfo Info(string name, bool booted) =>
        new()
        {
            Id = IdOf(name),
            // A bare name is easily an emulator's too.
            Name = IdOf(name),
            Platform = Platform.Android,
            Kind = DeviceKind.Simulator,
            Backend = DeviceBackend.Apksim,
            Booted = booted,
        };

    /// <summary>Asks the sockets of the instances on disk. The CLI is never run for this: it creates the instance it is asked about.</summary>
    public DeviceList ListDevices(Call call)
    {
        // Google ships droidsim for macOS and Linux, and its socket is a Unix one.
        if (OperatingSystem.IsWindows())
        {
            return new DeviceList { Devices = [] };
        }

        var instances = Instances.OfUser().Found(call);
        call.Check();
        return new DeviceList { Devices = instances.Select(found => Info(found.Name, found.Runs)).ToList() };
    }

    /// <summary>Nothing boots before an app does, so this only finds out whether one could.</summary>
    public DeviceInfo Boot(string deviceId, Call call)
    {
        if (OperatingSystem.IsWindows())
        {
            throw NotHere(deviceId, call);
        }

        var name = Named(deviceId, call);
        var instance = Instances.OfUser().Instance(name, call);
        Cli.Find(call);
        return Info(name, instance.Control().Answers(call));
    }

    public OpenedSession Open(DeviceSessionConfig config, Claim claim, Call call)
    {
        if (OperatingSystem.IsWindows())
        {
            throw NotHere(config.DeviceId, call);
        }

        var name = Named(config.DeviceId, call);
        var instance = Instances.OfUser().Instance(name, call);
        var session = ApksimSession.Open(instance, config.Coordinates ?? AndroidCoordinates.Dp, call);
        var (unit, scale) = session.Measures();
        return new OpenedSession
        {
            Device = Info(name, true),
            Unit = unit,
            Scale = scale,
            Session = session,
        };
    }

    public IReadOnlyList<DoctorCheck> Doctor(string? deviceId, Call call)
    {
        if (OperatingSystem.IsWindows())
        {
            return deviceId is null ? [] : throw NotHere(deviceId, call);
        }

        return ApksimDoctor.Examine(deviceId, call);
    }

    private static DriverFailureException NotHere(string deviceId, Call call) =>
        new(
            DriverFailure
                .Unsupported($"{call.Label}: {deviceId} needs apksim, which runs on macOS and Linux only")
                .WithHint("name an emulator or a connected phone")
        );
}
