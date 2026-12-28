// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.State;

namespace E2E.MobileExperimental;

/// <summary>What the doctor is given: the project root, the signal and the line sink. Upstream's <c>DoctorInfo</c>.</summary>
internal sealed record DoctorInfo(string ProjectRoot, CancellationToken Signal, Action<string> Log);

/// <summary>Upstream's <c>doctor.ts</c>.</summary>
internal static partial class Doctor
{
    /// <summary>Upstream's <c>DOCTOR_MS</c>.</summary>
    private const double DoctorMs = 120_000;

    /// <summary>Upstream's <c>PLIST_MS</c>.</summary>
    private const double PlistMs = 5_000;

    /// <summary>Upstream's <c>DEVICE_CHECKS</c>.</summary>
    private static readonly HashSet<string> s_deviceChecks = new(StringComparer.Ordinal)
    {
        "device",
        "lock",
        "android-device",
        "simulator",
        "screen",
        "accessibility",
        "input",
        "signing",
    };

    /// <summary>Upstream's <c>SIMULATOR_SDK</c>.</summary>
    private static readonly Dictionary<string, string> s_simulatorSdk = new(StringComparer.Ordinal)
    {
        ["iPhoneOS"] = "iphonesimulator",
        ["AppleTVOS"] = "appletvsimulator",
        ["XROS"] = "xrsimulator",
    };

    public static async Task<IReadOnlyList<EngineDoctorCheck>> MobileDoctor(MobileRuntime runtime, DoctorInfo info)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentNullException.ThrowIfNull(info);
        var options = runtime.Options;
        var app = runtime.App;
        var platform = options.Platform;
        var driver = runtime.Pool.Access.Driver;
        IReadOnlyList<string> named =
            Pool.ChosenDevice() is { } chosen ? [chosen]
            : options.Device is { } devices ? devices
            : [];
        DeviceList? list = null;
        var checks = new List<EngineDoctorCheck>();
        if (named.Count == 0 || !named.All(Bindings.IsApksimId))
        {
            try
            {
                list = await Pool.ListDevices(driver, platform, info.Signal).ConfigureAwait(false);
                foreach (var warning in list.Warnings)
                {
                    checks.Add(new EngineDoctorCheck("devices", EngineDoctorStatus.Warn, warning));
                }
            }
            catch (Exception cause)
            {
                if (info.Signal.IsCancellationRequested)
                {
                    throw;
                }

                checks.Add(new EngineDoctorCheck("devices", EngineDoctorStatus.Fail, Errors.Message(cause)));
            }
        }

        var stateRunner = runtime.StateRunner ?? DefaultStateCommandRunner.Instance;
        var listed = list is null ? null : list.Devices.Select(PoolDevice.From).ToList();
        checks.AddRange(
            await BuildCheck(platform, app, info, TargetKinds(named, listed), stateRunner).ConfigureAwait(false)
        );
        var targets = new List<DoctorTarget>();
        foreach (var name in named)
        {
            var id = listed is null ? null : Pool.FindDevice(name, listed)?.Id;
            if (id is null && list is not null && !Bindings.ReadsAsDeviceId(name))
            {
                checks.Add(
                    new EngineDoctorCheck("device", EngineDoctorStatus.Fail, Pool.NoSuchDevice(platform, name, list))
                );
            }
            else
            {
                targets.Add(new DoctorTarget(name, id ?? name));
            }
        }

        var reported = new HashSet<string>(StringComparer.Ordinal);
        IEnumerable<DoctorTarget?> targetsToCheck =
            targets.Count == 0 ? new DoctorTarget?[] { null } : targets.Cast<DoctorTarget?>();
        foreach (var target in targetsToCheck)
        {
            foreach (var check in await DriverChecks(driver, platform, target, info).ConfigureAwait(false))
            {
                var key = JsonSerializer.Serialize(new[] { check.Id, check.Message });
                if (reported.Add(key))
                {
                    checks.Add(check);
                }
            }
        }

        return checks;
    }

    private static async Task<IReadOnlyList<EngineDoctorCheck>> DriverChecks(
        IMobileDriver driver,
        Platform platform,
        DoctorTarget? device,
        DoctorInfo info
    )
    {
        info.Log(
            $"checking the {StateCodec.WireName(platform)} driver{(device is null ? "" : $" for \"{device.Name}\"")}"
        );
        var report = await Errors
            .RunCommand(
                "doctor",
                async () =>
                    Errors.Answered(
                        await driver
                            .Doctor(platform, device?.Id, new DriverCall(DoctorMs, info.Signal))
                            .ConfigureAwait(false)
                    ),
                info.Signal
            )
            .ConfigureAwait(false);
        return [.. report.Checks.Select(check => EngineCheck(check, device?.Name))];
    }

    private static EngineDoctorCheck EngineCheck(DoctorCheck check, string? device)
    {
        var id = TrailingDash().Replace(NonAlnum().Replace(check.Name.ToLowerInvariant(), "-"), "");
        var text =
            check.Status == DoctorStatus.Pass || check.Hint is null
                ? check.Detail
                : $"{TrailingPunctuation().Replace(check.Detail, "")}. {check.Hint}";
        return new EngineDoctorCheck(
            id,
            check.Status switch
            {
                DoctorStatus.Pass => EngineDoctorStatus.Pass,
                DoctorStatus.Warn => EngineDoctorStatus.Warn,
                _ => EngineDoctorStatus.Fail,
            },
            device is null || !s_deviceChecks.Contains(id) ? text : $"\"{device}\": {text}"
        );
    }

    private static IReadOnlyList<IosTargetKind> TargetKinds(
        IReadOnlyList<string> named,
        IReadOnlyList<PoolDevice>? listed
    )
    {
        if (listed is null)
        {
            return [];
        }

        var booted = listed.Where(device => device.Booted).ToList();
        var targets =
            named.Count > 0
                ? named.Select(name => Pool.FindDevice(name, listed)).ToList()
                : booted.Select(device => (PoolDevice?)device).ToList();
        if (targets.Count == 0)
        {
            return [IosTargetKind.Simulator];
        }

        if (targets.Any(device => device is null))
        {
            return [];
        }

        var kinds = targets
            .Select(device => device!.Kind == DeviceKind.Device ? IosTargetKind.Device : IosTargetKind.Simulator)
            .Distinct()
            .ToList();
        return kinds.Count == 1 || named.Count > 0 ? kinds : [];
    }

    private static async Task<IReadOnlyList<EngineDoctorCheck>> BuildCheck(
        Platform platform,
        NamedMobileApp app,
        DoctorInfo info,
        IReadOnlyList<IosTargetKind> kinds,
        IStateCommandRunner runner
    )
    {
        if (app.AppPath is null)
        {
            return [];
        }

        var build = Path.GetFullPath(app.AppPath, info.ProjectRoot);
        IReadOnlyList<EngineDoctorCheck> Answer(string? problem) =>
            problem is null
                ? [new EngineDoctorCheck("app-path", EngineDoctorStatus.Pass, build)]
                : [new EngineDoctorCheck("app-path", EngineDoctorStatus.Fail, $"app.appPath {build} {problem}")];
        if (!(File.Exists(build) || Directory.Exists(build)))
        {
            return Answer("does not exist; build the app or fix the path");
        }

        if (platform != Platform.Ios || !build.ToLowerInvariant().EndsWith(".app", StringComparison.Ordinal))
        {
            return Answer(null);
        }

        AppInfo appInfo;
        try
        {
            appInfo = await ReadAppInfo(build, runner, info.Signal).ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            if (info.Signal.IsCancellationRequested)
            {
                throw;
            }

            return
            [
                new EngineDoctorCheck(
                    "app-path",
                    EngineDoctorStatus.Warn,
                    $"app.appPath {build} was not checked against the target: plutil could not read its Info.plist ({Errors.Message(cause)})"
                ),
            ];
        }

        return Answer(SdkProblem(appInfo, kinds) ?? NameProblem(appInfo, app.BundleId?.Trim()));
    }

    private static async Task<AppInfo> ReadAppInfo(string app, IStateCommandRunner runner, CancellationToken signal)
    {
        if (runner.HostPlatform != "darwin")
        {
            return new AppInfo(null, null, null, null);
        }

        using var bounded = CancellationTokenSource.CreateLinkedTokenSource(signal);
        bounded.CancelAfter(TimeSpan.FromMilliseconds(PlistMs));
        var env = Environment
            .GetEnvironmentVariables()
            .Keys.Cast<string>()
            .ToDictionary(key => key, key => (string?)Environment.GetEnvironmentVariable(key), StringComparer.Ordinal);

        async Task<string?> Read(string key, string format)
        {
            var args = new List<string> { "-extract", key, format };
            if (format == "raw")
            {
                args.AddRange(["-expect", "string"]);
            }

            args.AddRange(["-o", "-", "--", Path.Combine(app, "Info.plist")]);
            var result = await runner
                .ExecTextAsync("/usr/bin/plutil", args, new CommandExecOptions { Env = env, Signal = bounded.Token })
                .ConfigureAwait(false);
            var text = result.Stdout.EndsWith('\n') ? result.Stdout[..^1] : result.Stdout;
            return result.ExitCode == 0 && text != "" ? text : null;
        }

        var values = await Task.WhenAll(
                Read("CFBundleIdentifier", "raw"),
                Read("CFBundleDisplayName", "raw"),
                Read("CFBundleName", "raw"),
                Read("CFBundleSupportedPlatforms", "json")
            )
            .ConfigureAwait(false);
        return new AppInfo(values[0], values[1], values[2], PlatformsIn(values[3]));
    }

    private static IReadOnlyList<string>? PlatformsIn(string? json)
    {
        if (json is null)
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            return
            [
                .. document
                    .RootElement.EnumerateArray()
                    .Where(entry => entry.ValueKind == JsonValueKind.String)
                    .Select(entry => entry.GetString()!),
            ];
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? SdkProblem(AppInfo info, IReadOnlyList<IosTargetKind> kinds)
    {
        if (info.Platforms is not { } platforms)
        {
            return null;
        }

        static bool IsSimulator(string name) => name.EndsWith("Simulator", StringComparison.Ordinal);
        if (kinds.Contains(IosTargetKind.Simulator) && !platforms.Any(IsSimulator))
        {
            var sdk = platforms
                .Select(name => s_simulatorSdk.GetValueOrDefault(name))
                .FirstOrDefault(entry => entry is not null)
                ?? "iphonesimulator";
            var detail =
                platforms.Count > 0
                    ? $"is a device build ({string.Join(", ", platforms)})"
                    : "is not a simulator build (CFBundleSupportedPlatforms names no simulator)";
            return $"{detail}; build for the simulator (-sdk {sdk}) or point app.appPath at a Debug-{sdk} build";
        }

        var first = platforms.Count > 0 ? platforms[0] : null;
        if (kinds.Contains(IosTargetKind.Device) && first is not null && platforms.All(IsSimulator))
        {
            var sdk = first.ToLowerInvariant().Replace("simulator", "os", StringComparison.Ordinal);
            return $"is a simulator build ({string.Join(", ", platforms)}); build for the device (-sdk {sdk}) or point app.appPath at a Debug-{sdk} build";
        }

        return null;
    }

    private static string? NameProblem(AppInfo info, string? target)
    {
        if (string.IsNullOrEmpty(target))
        {
            return null;
        }

        if (target.Contains('.'))
        {
            return info.BundleId is null || info.BundleId == target
                ? null
                : $"has CFBundleIdentifier {info.BundleId}, but app.bundleId is {target}";
        }

        var name = info.DisplayName ?? info.BundleName;
        if (name is null || name.ToLowerInvariant() == target.ToLowerInvariant())
        {
            return null;
        }

        return $"has {(info.DisplayName is null ? "CFBundleName" : "CFBundleDisplayName")} {name}, but app.bundleId is {target}";
    }

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex NonAlnum();

    [GeneratedRegex(@"^-+|-+\z")]
    private static partial Regex TrailingDash();

    [GeneratedRegex(@"[.\s]+\z")]
    private static partial Regex TrailingPunctuation();

    private enum IosTargetKind
    {
        Simulator,
        Device,
    }

    private sealed record DoctorTarget(string Name, string Id);

    private sealed record AppInfo(
        string? BundleId,
        string? DisplayName,
        string? BundleName,
        IReadOnlyList<string>? Platforms
    );
}
