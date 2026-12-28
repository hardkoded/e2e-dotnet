// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Mobile.State;

namespace E2E.Mobile;

/// <summary>
/// The checks of <c>e2e doctor</c> for a mobile target: agent-device's own doctor (its install, the platform toolchain, the device, the
/// app) for each device the target names, and the build <c>appPath</c> points at. Upstream's <c>mobile/doctor.ts</c>
/// (<c>mobileDoctor</c>), reached through the engine's <c>doctor</c> hook.
/// </summary>
internal sealed partial class MobileRuntime
{
    /// <summary>Checks that apply to the whole machine, reported once however many devices the target names.</summary>
    private static readonly HashSet<string> MachineChecks = new(
        ["agent-device", "toolchain", "ios-runner-cache"],
        StringComparer.Ordinal
    );

    /// <summary>
    /// Checks e2e drops: <c>metro</c> because only the app knows whether it loads its bundle from a dev server, <c>target-app-device</c>
    /// because it only says the app check had no single booted device to run on, which a run boots.
    /// </summary>
    private static readonly HashSet<string> DroppedChecks = new(["metro", "target-app-device"], StringComparer.Ordinal);

    /// <summary>
    /// Runs agent-device's doctor once per device the target names (once with no device, for the booted one a run picks) and checks the
    /// build <c>AppPath</c> names. A provider's devices are not on this machine, and the provider reads <c>AppPath</c> its own way, so
    /// neither is checked for one. When the target attaches to an open session (<c>AGENT_DEVICE_SESSION</c>, or a <c>session</c> that is
    /// open), the session is checked instead, agent-device's doctor runs on its device, and the daemon that holds it is left alone.
    /// </summary>
    public async Task<IReadOnlyList<EngineDoctorCheck>> DoctorAsync(
        EngineDoctorInfo info,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(info);
        if (Options.Provider is { } provider)
        {
            return
            [
                new EngineDoctorCheck(
                    "device",
                    EngineDoctorStatus.Skip,
                    $"devices and the build come from the \"{provider.Name}\" provider"
                ),
            ];
        }

        IReadOnlyList<string?> devices = Options.Devices is { } pool ? [.. pool] : [Options.Device];
        var targetApp = info.App.AppPath is null ? info.App.BundleId : null;
        AttachedSession? found;
        try
        {
            found = await MobileAttach.AttachTargetAsync(this, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception cause) when (!cancellationToken.IsCancellationRequested)
        {
            var failed = await BuildCheckAsync(
                    devices,
                    info,
                    () => Task.FromResult(IosTargetKind.Unknown),
                    cancellationToken
                )
                .ConfigureAwait(false);
            return [AttachFailure(cause), .. failed];
        }

        if (found is null)
        {
            try
            {
                await EnsureDaemonAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception cause) when (VersionConflict(cause) is { } conflict)
            {
                var build = await BuildCheckAsync(
                        devices,
                        info,
                        () => Task.FromResult(IosTargetKind.Unknown),
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                return
                [
                    new EngineDoctorCheck(
                        "daemon-version",
                        EngineDoctorStatus.Fail,
                        $"{conflict} Set AGENT_DEVICE_STATE_DIR to a separate directory for e2e doctor and your test run."
                    ),
                    .. build,
                ];
            }
            catch (Exception cause) when (!cancellationToken.IsCancellationRequested && !IsDaemonIncompatible(cause))
            {
                var build = await BuildCheckAsync(
                        devices,
                        info,
                        () => Task.FromResult(IosTargetKind.Unknown),
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                return
                [
                    new EngineDoctorCheck(
                        "agent-device",
                        EngineDoctorStatus.Fail,
                        DaemonFailureMessage(Options.Platform, cause)
                    ),
                    .. build,
                ];
            }
        }

        // The daemon that holds an attached session is the user's: the check reaches it only when it runs, and never starts one.
        var client = found is not null
            ? CreateClient("e2e-doctor", new DeviceConnection { AttachOnly = true, ReadEnvironment = ReadEnvironment })
            : CreateClient(Options.Session ?? "e2e-doctor", null);
        var checks = new List<EngineDoctorCheck>();
        if (found is not null)
        {
            checks.Add(
                new EngineDoctorCheck(
                    "attach-session",
                    EngineDoctorStatus.Pass,
                    $"agent-device session \"{found.Requested}\" is open on {found.DeviceName}"
                )
            );
        }

        checks.AddRange(
            await BuildCheckAsync(
                    devices,
                    info,
                    found is null
                        ? () => ClassifyIosTargetAsync(devices, client, cancellationToken)
                        : () =>
                            Task.FromResult(
                                found.Kind switch
                                {
                                    "simulator" => IosTargetKind.Simulator,
                                    "device" => IosTargetKind.Device,
                                    _ => IosTargetKind.Unknown,
                                }
                            ),
                    cancellationToken
                )
                .ConfigureAwait(false)
        );
        IReadOnlyList<(string? Name, SlotBinding? Binding)> targets = found is null
            ?
            [
                .. (await DoctorBindingsAsync(devices, client, cancellationToken).ConfigureAwait(false)).Select(
                    (binding, index) => (devices[index], binding)
                ),
            ]
            : [(found.DeviceName, new SlotBinding { DeviceId = found.DeviceId })];
        var reported = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, binding) in targets)
        {
            info.OnEvent(
                new EngineEvent.Notice(name is null ? "agent-device doctor" : $"agent-device doctor for \"{name}\"")
            );
            var where = DevicePool.DeviceSelectionFor(Options.Platform, binding);
            var result = await DeviceErrors
                .RunCommandAsync(
                    "doctor",
                    token =>
                        client.CallAsync(
                            DeviceMethods.CommandDoctor,
                            where.ToArgs(("targetApp", targetApp is null ? null : JsonValue.Create(targetApp))),
                            token
                        ),
                    cancellationToken
                )
                .ConfigureAwait(false);
            foreach (var reportedCheck in (result?["checks"] as JsonArray) ?? [])
            {
                var id = Text(reportedCheck?["id"]);
                var status = StatusOf(Text(reportedCheck?["status"]));
                var summary = Text(reportedCheck?["summary"]);
                if (
                    id is null
                    || summary is null
                    || status is null
                    || DroppedChecks.Contains(id)
                    || !CheckId().IsMatch(id)
                )
                {
                    continue;
                }

                var machine = MachineChecks.Contains(id);
                if (machine && !reported.Add(id))
                {
                    continue;
                }

                var hint = Text(reportedCheck?["hint"]);
                var message = status == EngineDoctorStatus.Pass || hint is null ? summary : $"{summary} {hint}";
                if (
                    Options.Platform == MobilePlatform.Ios
                    && HostPlatform != "darwin"
                    && id == "toolchain"
                    && status == EngineDoctorStatus.Fail
                )
                {
                    message +=
                        "; local iOS simulators require macOS - use a cloud device provider or run \"e2e doctor --target <name>\"";
                }

                checks.Add(
                    new EngineDoctorCheck(
                        id,
                        status.Value,
                        name is null || machine ? message : $"\"{name}\": {message}"
                    )
                );
            }
        }

        return checks;
    }

    /// <summary>The OS as agent-device names it; the state commands' runner is the seam tests answer through.</summary>
    private string HostPlatform => (StateRunner ?? DefaultStateCommandRunner.Instance).HostPlatform;

    /// <summary>The <c>agent-device</c> check's message for a daemon that did not start. Upstream's <c>daemonFailureMessage</c>.</summary>
    private string DaemonFailureMessage(MobilePlatform platform, Exception cause)
    {
        if (platform == MobilePlatform.Ios && HostPlatform != "darwin")
        {
            return $"local iOS simulators require macOS (this machine is {HostPlatform}); run on macOS, use a cloud device provider, or run \"e2e doctor --target <name>\" ({cause.Message})";
        }

        return $"agent-device daemon failed to start: {cause.Message}; try \"npx agent-device daemon stop\" and re-run \"e2e doctor\"";
    }

    /// <summary>Whether agent-device refused a daemon of another version or protocol, which stays an error of its own.</summary>
    private static bool IsDaemonIncompatible(Exception cause) =>
        (cause as AgentDeviceError ?? cause.InnerException as AgentDeviceError)?.Details?.GetValueOrDefault("reason")
            is "daemon-incompatible";

    /// <summary>A daemon's or client's version, when the error reports one. Upstream's <c>reportedVersion</c>.</summary>
    private static string? ReportedVersion(object? identity)
    {
        var version = identity switch
        {
            IReadOnlyDictionary<string, object?> fields => fields.GetValueOrDefault("version") as string,
            JsonObject fields => Text(fields["version"]),
            _ => null,
        };
        return version is not null && SemanticVersion().IsMatch(version) ? version : null;
    }

    /// <summary>
    /// What to report when the running daemon is of another version than the client, or null for any other failure. The port's client
    /// wraps agent-device's error in the <see cref="ConfigurationException"/> it throws. Upstream's <c>versionConflict</c>.
    /// </summary>
    private static string? VersionConflict(Exception? cause)
    {
        if (
            (cause as AgentDeviceError ?? cause?.InnerException as AgentDeviceError)?.Details is not { } details
            || details.GetValueOrDefault("reason") is not "daemon-incompatible"
            || ReportedVersion(details.GetValueOrDefault("daemon")) is not { } daemon
            || ReportedVersion(details.GetValueOrDefault("client")) is not { } client
            || daemon == client
        )
        {
            return null;
        }

        return $"The running agent-device daemon ({daemon}) cannot serve the client used by e2e ({client}).";
    }

    /// <summary>The <c>attach-session</c> check of a session that could not be reached. Upstream's <c>attachFailure</c>.</summary>
    private static EngineDoctorCheck AttachFailure(Exception cause) =>
        new(
            "attach-session",
            EngineDoctorStatus.Fail,
            VersionConflict(cause.InnerException) is { } conflict
                ? $"{conflict} Leave it running to keep its sessions. To use a separate daemon, unset AGENT_DEVICE_SESSION and set AGENT_DEVICE_STATE_DIR to a separate directory for e2e doctor and your test run."
                : cause.Message
        );

    /// <summary>
    /// The binding each configured device is checked under, resolved the way <c>prepare</c> resolves it, so a phone's UDID or
    /// adb serial reaches agent-device as an id and not as a name. A listing that fails leaves every entry a name: agent-device's
    /// doctor then reports the toolchain or device it could not reach, which is the finding, instead of the run ending on the error.
    /// </summary>
    private async Task<IReadOnlyList<SlotBinding?>> DoctorBindingsAsync(
        IReadOnlyList<string?> devices,
        IDeviceClient client,
        CancellationToken cancellationToken
    )
    {
        var named = devices.OfType<string>().ToList();
        if (named.Count == 0)
        {
            return [.. devices.Select(_ => (SlotBinding?)null)];
        }

        IReadOnlyList<SlotBinding> bound;
        try
        {
            bound = await DevicePool
                .BindConfiguredDevicesAsync(named, Options.Platform, () =>
                    DevicePool.ListDevicesAsync(client, Options.Platform, cancellationToken)
                )
                .ConfigureAwait(false);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            bound = [.. named.Select(device => new SlotBinding { Device = device })];
        }

        var next = 0;
        return [.. devices.Select(device => device is null ? null : (SlotBinding?)bound[next++])];
    }

    /// <summary>agent-device's status as an e2e one; <c>info</c> is evidence, not a finding, so it reports nothing.</summary>
    private static EngineDoctorStatus? StatusOf(string? status) =>
        status switch
        {
            "pass" => EngineDoctorStatus.Pass,
            "warn" => EngineDoctorStatus.Warn,
            "fail" => EngineDoctorStatus.Fail,
            _ => null,
        };

    /// <summary>
    /// Whether the target drives simulators or physical devices, from agent-device's inventory alone, which reports each entry's
    /// <c>kind</c>: a configured device the inventory does not list, or an inventory that cannot be read, is <c>Unknown</c>, and the build
    /// check then trusts the build. With no device configured the engine drives the booted ones, or boots a simulator. Upstream's
    /// <c>classifyIosTarget</c>; its <c>IosTargetKind</c> union is an enum here (.NET-only).
    /// </summary>
    private async Task<IosTargetKind> ClassifyIosTargetAsync(
        IReadOnlyList<string?> devices,
        IDeviceClient client,
        CancellationToken cancellationToken
    )
    {
        var configured = devices.OfType<string>().ToList();
        JsonNode? inventory;
        try
        {
            inventory = await DeviceErrors
                .RunCommandAsync(
                    "devices",
                    token =>
                        client.CallAsync(
                            DeviceMethods.DevicesList,
                            DeviceArgs.Of(("platform", JsonValue.Create("ios"))),
                            token
                        ),
                    cancellationToken
                )
                .ConfigureAwait(false);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return IosTargetKind.Unknown;
        }

        if (inventory is not JsonArray array)
        {
            return IosTargetKind.Unknown;
        }

        var entries = array.OfType<JsonObject>().ToList();
        if (configured.Count > 0)
        {
            var matched = new List<JsonObject>();
            foreach (var target in configured)
            {
                var normalized = NormalizeDeviceName(target);
                var entry = entries.FirstOrDefault(candidate =>
                    Text(candidate["id"]) == target
                    || (Text(candidate["name"]) is { } name && NormalizeDeviceName(name) == normalized)
                );
                if (entry is null)
                {
                    return IosTargetKind.Unknown;
                }

                matched.Add(entry);
            }

            // One simulator in the configured pool is enough: the build has to install there too.
            if (matched.Any(entry => Text(entry["kind"]) == "simulator"))
            {
                return IosTargetKind.Simulator;
            }

            return matched.All(entry => Text(entry["kind"]) == "device") ? IosTargetKind.Device : IosTargetKind.Unknown;
        }

        var booted = entries
            .Where(entry =>
                Text(entry["platform"]) == "ios"
                && entry["booted"] is JsonValue value
                && value.TryGetValue<bool>(out var isBooted)
                && isBooted
            )
            .ToList();
        if (booted.Count == 0)
        {
            return IosTargetKind.Simulator;
        }

        // Every run names sessions after its own run id, so a claimed device is another run's.
        var free = booted
            .Where(entry =>
                (entry["claimedBy"] as JsonObject)?["session"] is not JsonValue claim
                || !claim.TryGetValue<string>(out _)
            )
            .ToList();
        if (free.Count == 0)
        {
            return IosTargetKind.Unknown;
        }

        if (free.All(entry => Text(entry["kind"]) == "simulator"))
        {
            return IosTargetKind.Simulator;
        }

        return free.All(entry => Text(entry["kind"]) == "device") ? IosTargetKind.Device : IosTargetKind.Unknown;
    }

    private static string NormalizeDeviceName(string name) =>
        SpaceOrUnderscore().Replace(name.Trim().ToLowerInvariant(), " ");

    /// <summary>
    /// The simulator SDK for a device platform <c>CFBundleSupportedPlatforms</c> names: an iOS simulator target also drives tvOS and
    /// visionOS simulators, each built with its own SDK.
    /// </summary>
    private static readonly Dictionary<string, string> SimulatorSdk = new(StringComparer.Ordinal)
    {
        ["iPhoneOS"] = "iphonesimulator",
        ["AppleTVOS"] = "appletvsimulator",
        ["XROS"] = "xrsimulator",
    };

    /// <summary>
    /// Whether the build <c>AppPath</c> names is on disk, and for an iOS <c>.app</c> bundle whether its <c>Info.plist</c> is a simulator
    /// build matching the app's <c>BundleId</c>; <c>classify</c> tells whether the target drives simulators, read only for a device build.
    /// Upstream's <c>buildCheck</c>.
    /// </summary>
    private async Task<EngineDoctorCheck[]> BuildCheckAsync(
        IReadOnlyList<string?> devices,
        EngineDoctorInfo info,
        Func<Task<IosTargetKind>> classify,
        CancellationToken cancellationToken
    )
    {
        if (info.App.AppPath is not { } appPath)
        {
            return [];
        }

        var resolved = Path.GetFullPath(appPath, info.ProjectRoot);
        if (!File.Exists(resolved) && !Directory.Exists(resolved))
        {
            return
            [
                new EngineDoctorCheck(
                    "app-path",
                    EngineDoctorStatus.Fail,
                    $"app.appPath {resolved} does not exist; build the app or fix the path"
                ),
            ];
        }

        EngineDoctorCheck[] Pass() => [new EngineDoctorCheck("app-path", EngineDoctorStatus.Pass, resolved)];
        EngineDoctorCheck[] Fail(string message) =>
            [new EngineDoctorCheck("app-path", EngineDoctorStatus.Fail, message)];

        if (Options.Platform != MobilePlatform.Ios || !resolved.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
        {
            return Pass();
        }

        byte[] plistBytes;
        try
        {
            plistBytes = await File.ReadAllBytesAsync(Path.Combine(resolved, "Info.plist"), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            return Pass();
        }

        if (Plist.ParsePlistDict(plistBytes) is not { } plist)
        {
            return Pass();
        }

        var platforms = plist.GetValueOrDefault("CFBundleSupportedPlatforms") is List<object> raw
            ? raw.OfType<string>().ToList()
            : null;
        // iPhoneSimulator, AppleTVSimulator, XRSimulator: any simulator platform is a simulator build.
        if (
            platforms is not null
            && !platforms.Any(platform => platform.EndsWith("Simulator", StringComparison.Ordinal))
        )
        {
            var targetKind = await classify().ConfigureAwait(false);
            if (targetKind == IosTargetKind.Simulator)
            {
                var sdk = platforms
                    .Select(platform => SimulatorSdk.GetValueOrDefault(platform))
                    .FirstOrDefault(entry => entry is not null)
                    ?? "iphonesimulator";
                var detail =
                    platforms.Count > 0
                        ? $"is a device build ({string.Join(", ", platforms)})"
                        : "is not a simulator build (CFBundleSupportedPlatforms names no simulator)";
                return Fail(
                    $"app.appPath {resolved} {detail}; build for the simulator (-sdk {sdk}) or point app.appPath at a Debug-{sdk} build"
                );
            }
        }

        var bundleId = NonEmpty(plist, "CFBundleIdentifier");
        var displayName = NonEmpty(plist, "CFBundleDisplayName");
        var bundleName = NonEmpty(plist, "CFBundleName");
        var targetBundleId = info.App.BundleId?.Trim();
        if (!string.IsNullOrEmpty(targetBundleId))
        {
            if (targetBundleId.Contains('.', StringComparison.Ordinal))
            {
                if (bundleId is not null && bundleId != targetBundleId)
                {
                    return Fail(
                        $"app.appPath {resolved} has CFBundleIdentifier {bundleId}, but app.bundleId is {targetBundleId}"
                    );
                }
            }
            else
            {
                var appName = displayName ?? bundleName;
                if (appName is not null && !string.Equals(appName, targetBundleId, StringComparison.OrdinalIgnoreCase))
                {
                    var label = displayName is not null ? "CFBundleDisplayName" : "CFBundleName";
                    return Fail($"app.appPath {resolved} has {label} {appName}, but app.bundleId is {targetBundleId}");
                }
            }
        }

        return Pass();
    }

    private static string? NonEmpty(Dictionary<string, object> plist, string key) =>
        plist.GetValueOrDefault(key) is string { Length: > 0 } text ? text : null;

    /// <summary>Whether the target drives simulators or physical devices. Upstream's <c>IosTargetKind</c> union of strings, an enum here (.NET-only).</summary>
    private enum IosTargetKind
    {
        Simulator,
        Device,
        Unknown,
    }

    [GeneratedRegex(@"[\s_]+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SpaceOrUnderscore();

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    [GeneratedRegex(
        @"\A[0-9]+\.[0-9]+\.[0-9]+(?:[-+][a-zA-Z0-9.+-]+)?\z",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex SemanticVersion();

    [GeneratedRegex(@"\A[a-z][a-z0-9-]*\z")]
    private static partial Regex CheckId();
}
