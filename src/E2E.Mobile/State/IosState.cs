// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Mobile.State;

/// <summary>An iOS app's data as a saved session holds it. Upstream's <c>IosAppStateData</c>.</summary>
internal sealed record IosAppStateData
{
    public required string AppId { get; init; }

    public required byte[] ContainerTar { get; init; }

    public required IReadOnlyDictionary<string, byte[]> Preferences { get; init; }

    public required IReadOnlyDictionary<string, byte[]> AppGroups { get; init; }

    public required IReadOnlyDictionary<string, IReadOnlyDictionary<string, byte[]>> AppGroupPreferences { get; init; }

    public byte[]? KeychainDb { get; init; }
}

/// <summary>Saves, restores, and clears an app's data on an iOS simulator. Upstream's <c>state/ios.ts</c>.</summary>
internal static partial class IosState
{
    private static readonly IReadOnlySet<string> IosDataExcludes = new HashSet<string>(StringComparer.Ordinal)
    {
        ".com.apple.mobile_container_manager.metadata.plist",
        "SystemData",
        "tmp",
        "Library/Caches",
        "Library/Preferences",
    };

    private static readonly IReadOnlySet<string> IosDataPreserve = new HashSet<string>(StringComparer.Ordinal)
    {
        ".com.apple.mobile_container_manager.metadata.plist",
        "SystemData",
    };

    private static readonly IReadOnlySet<string> IosDataProtected = new HashSet<string>(
        IosDataPreserve,
        StringComparer.Ordinal
    )
    {
        "Library/Preferences",
    };

    private static readonly string[] IosDataClearDirs = ["tmp"];
    private static readonly string[] IosDataEnsureDirs =
    [
        "Documents",
        "Library",
        "Library/Preferences",
        "Library/Caches",
        "tmp",
    ];

    private static readonly IReadOnlySet<string> IosGroupExcludes = new HashSet<string>(StringComparer.Ordinal)
    {
        ".com.apple.mobile_container_manager.metadata.plist",
        "tmp",
        "Library/Caches",
        "Library/Preferences",
    };

    private static readonly IReadOnlySet<string> IosGroupPreserve = new HashSet<string>(StringComparer.Ordinal)
    {
        ".com.apple.mobile_container_manager.metadata.plist",
    };

    private static readonly IReadOnlySet<string> IosGroupProtected = new HashSet<string>(
        IosGroupPreserve,
        StringComparer.Ordinal
    )
    {
        "Library/Preferences",
    };

    private static readonly string[] IosGroupClearDirs = ["tmp"];

    [GeneratedRegex(
        @"no such file|not found|not installed|found nothing",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex NotInstalled();

    [GeneratedRegex(
        @"no such file|not found|no groups|found nothing",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex NoGroups();

    [GeneratedRegex(
        @"found nothing to terminate|not running|no matching",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex NotRunning();

    [GeneratedRegex(
        @"^(.+)/([^/]+)/data/Containers/Data/Application/[^/]+\z",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex SimulatorAppContainer();

    private static void AssertIosSimulator(MobileStateContext context, IStateCommandRunner runner)
    {
        if (runner.HostPlatform != "darwin")
        {
            throw DeviceSupport.Unsupported("mobile session state on iOS requires a local iOS simulator on macOS");
        }

        if (context.DeviceKind == "device")
        {
            throw DeviceSupport.Unsupported(
                "mobile session state on iOS is supported on local simulators only, not physical devices"
            );
        }
    }

    private static EngineException Failure(string message) =>
        new(EngineErrorCodes.EngineFailure, message, retryable: false);

    /// <summary>Reads the app's container, preferences, App Groups, and keychain as a saved session. Upstream's <c>captureIosState</c>.</summary>
    public static async Task<EngineStorageData> CaptureIosStateAsync(
        MobileStateContext context,
        IStateCommandRunner runner,
        CancellationToken signal,
        SnapshotLimits? limits = null
    )
    {
        AssertIosSimulator(context, runner);
        var execOpts = new CommandExecOptions { Env = context.Env, Signal = signal };
        long remaining = limits?.MaxUncompressedBytes ?? StateCodec.MaxStateUncompressedBytes;

        void Consume(long bytes)
        {
            remaining -= bytes;
            if (remaining < 0)
            {
                throw Failure("iOS session state exceeds the session state limit");
            }
        }

        var dataDir = await ResolveIosDataContainerAsync(context.DeviceId, context.AppId, runner, execOpts, false)
            .ConfigureAwait(false);
        context.OnMutate?.Invoke();
        var groups = await ResolveIosAppGroupsAsync(context.DeviceId, context.AppId, runner, execOpts)
            .ConfigureAwait(false);

        async Task<byte[]?> SnapshotSqlite(string filePath, long remainingBytes)
        {
            var backup = await runner
                .BackupSqliteAsync(filePath, execOpts with { MaxBytes = Math.Max(0, remainingBytes) })
                .ConfigureAwait(false);
            if (backup is null && File.Exists(filePath))
            {
                throw Failure($"could not back up SQLite database \"{Path.GetFileName(filePath)}\"");
            }

            return backup;
        }

        var containerTar = await StateArchive
            .PackDirectoryAsync(
                dataDir,
                new PackDirectoryOptions
                {
                    Exclude = IosDataExcludes,
                    SnapshotSqlite = SnapshotSqlite,
                    MaxUncompressedBytes = remaining,
                    OnUncompressedBytes = Consume,
                }
            )
            .ConfigureAwait(false);

        var preferences = await IosPrefs
            .ExportIosContainerPreferencesAsync(
                context.DeviceId,
                dataDir,
                $"{context.AppId}.plist",
                runner,
                execOpts,
                new StateLimits { MaxUncompressedBytes = remaining, OnUncompressedBytes = Consume }
            )
            .ConfigureAwait(false);

        var files = new List<SnapshotFile> { new("container.tar", containerTar) };
        foreach (var (name, plist) in preferences)
        {
            files.Add(new SnapshotFile($"preferences/{name}", plist));
        }

        foreach (var (groupId, groupDir) in groups)
        {
            if (!Directory.Exists(groupDir))
            {
                continue;
            }

            var groupTar = await StateArchive
                .PackDirectoryAsync(
                    groupDir,
                    new PackDirectoryOptions
                    {
                        Exclude = IosGroupExcludes,
                        SnapshotSqlite = SnapshotSqlite,
                        MaxUncompressedBytes = remaining,
                        OnUncompressedBytes = Consume,
                    }
                )
                .ConfigureAwait(false);
            files.Add(new SnapshotFile($"app-groups/{groupId}/container.tar", groupTar));
            var groupPrefs = await IosPrefs
                .ExportIosContainerPreferencesAsync(
                    context.DeviceId,
                    groupDir,
                    $"{groupId}.plist",
                    runner,
                    execOpts,
                    new StateLimits { MaxUncompressedBytes = remaining, OnUncompressedBytes = Consume }
                )
                .ConfigureAwait(false);
            foreach (var (name, plist) in groupPrefs)
            {
                files.Add(new SnapshotFile($"app-groups/{groupId}/preferences/{name}", plist));
            }
        }

        var keychainDb = await IosKeychain
            .CaptureIosKeychainAsync(
                context.DeviceId,
                dataDir,
                runner,
                execOpts,
                new StateLimits { MaxUncompressedBytes = remaining, OnUncompressedBytes = Consume }
            )
            .ConfigureAwait(false);
        if (keychainDb is not null)
        {
            files.Add(new SnapshotFile("keychain.db", keychainDb));
        }

        return StateCodec.PackMobileStateBlob(MobilePlatform.Ios, context.AppId, files, limits);
    }

    /// <summary>Replaces the app's container, preferences, App Groups, and keychain with a saved session's. Upstream's <c>restoreIosState</c>.</summary>
    public static async Task RestoreIosStateAsync(
        IosAppStateData data,
        MobileStateContext context,
        IStateCommandRunner runner,
        CancellationToken signal,
        SnapshotLimits? limits = null
    )
    {
        AssertIosSimulator(context, runner);
        var execOpts = new CommandExecOptions { Env = context.Env, Signal = signal };
        long remaining = limits?.MaxUncompressedBytes ?? StateCodec.MaxStateUncompressedBytes;

        void Consume(long bytes)
        {
            remaining -= bytes;
            if (remaining < 0)
            {
                throw DeviceSupport.InvalidState("iOS session state exceeds the session state limit");
            }
        }

        await StateArchive.ValidateTarBuffer(
            data.ContainerTar,
            new ValidateTarOptions
            {
                ProtectedPaths = IosDataProtected,
                RequireDirs = new HashSet<string>(IosDataEnsureDirs, StringComparer.Ordinal),
                MaxUncompressedBytes = remaining,
            }
        );
        Consume(data.ContainerTar.Length);
        foreach (var buf in data.Preferences.Values)
        {
            Consume(buf.Length);
        }

        foreach (var groupTar in data.AppGroups.Values)
        {
            await StateArchive.ValidateTarBuffer(
                groupTar,
                new ValidateTarOptions
                {
                    ProtectedPaths = IosGroupProtected,
                    RequireDirs = new HashSet<string>(["Library", .. IosGroupClearDirs], StringComparer.Ordinal),
                    MaxUncompressedBytes = remaining,
                }
            );
            Consume(groupTar.Length);
        }

        foreach (var prefsMap in data.AppGroupPreferences.Values)
        {
            foreach (var buf in prefsMap.Values)
            {
                Consume(buf.Length);
            }
        }

        if (data.KeychainDb is { } keychain)
        {
            Consume(keychain.Length);
            if (!StateCodec.IsValidSqliteDatabase(keychain))
            {
                throw DeviceSupport.InvalidState("iOS simulator keychain snapshot is not a valid SQLite database");
            }
        }

        await IosPrefs
            .ValidatePlistMapAsync(data.Preferences, "iOS preferences", runner, execOpts)
            .ConfigureAwait(false);
        foreach (var (groupId, prefs) in data.AppGroupPreferences)
        {
            await IosPrefs
                .ValidatePlistMapAsync(prefs, $"iOS App Group preferences ({groupId})", runner, execOpts)
                .ConfigureAwait(false);
        }

        var dataDir = await ResolveIosDataContainerAsync(
                context.DeviceId,
                context.AppId,
                runner,
                execOpts,
                context.HasAppPath
            )
            .ConfigureAwait(false);
        var destGroups = await ResolveIosAppGroupsAsync(context.DeviceId, context.AppId, runner, execOpts)
            .ConfigureAwait(false);

        foreach (
            var groupId in data.AppGroups.Keys.Concat(data.AppGroupPreferences.Keys).Distinct(StringComparer.Ordinal)
        )
        {
            if (!destGroups.TryGetValue(groupId, out var destDir) || !Directory.Exists(destDir))
            {
                throw DeviceSupport.InvalidState(
                    $"saved session includes App Group \"{groupId}\", which is not configured for \"{context.AppId}\" on simulator {context.DeviceId}"
                );
            }
        }

        signal.ThrowIfCancellationRequested();

        await TerminateIosAppAsync(context.DeviceId, context.AppId, runner, execOpts).ConfigureAwait(false);
        context.OnAppStopped?.Invoke(context.AppId);
        signal.ThrowIfCancellationRequested();

        context.OnMutate?.Invoke();
        await IosPrefs
            .ClearIosContainerPreferencesAsync(context.DeviceId, dataDir, $"{context.AppId}.plist", runner, execOpts)
            .ConfigureAwait(false);
        await StateArchive.UnpackDirectory(
            dataDir,
            data.ContainerTar,
            new UnpackDirectoryOptions
            {
                Preserve = IosDataPreserve,
                ClearDirs = IosDataClearDirs,
                EnsureDirs = IosDataEnsureDirs,
            }
        );
        await IosPrefs
            .ImportIosContainerPreferencesAsync(context.DeviceId, dataDir, data.Preferences, runner, execOpts)
            .ConfigureAwait(false);

        foreach (var (groupId, groupDir) in destGroups)
        {
            if (!Directory.Exists(groupDir))
            {
                continue;
            }

            data.AppGroupPreferences.TryGetValue(groupId, out var preferences);
            await IosPrefs
                .ClearIosContainerPreferencesAsync(context.DeviceId, groupDir, $"{groupId}.plist", runner, execOpts)
                .ConfigureAwait(false);
            data.AppGroups.TryGetValue(groupId, out var groupTar);
            await StateArchive.UnpackDirectory(
                groupDir,
                groupTar,
                new UnpackDirectoryOptions { Preserve = IosGroupPreserve, ClearDirs = IosGroupClearDirs }
            );
            if (preferences is not null)
            {
                await IosPrefs
                    .ImportIosContainerPreferencesAsync(context.DeviceId, groupDir, preferences, runner, execOpts)
                    .ConfigureAwait(false);
            }
        }

        await IosKeychain
            .RestoreIosKeychainAsync(context.DeviceId, dataDir, data.KeychainDb, runner, execOpts)
            .ConfigureAwait(false);
    }

    /// <summary>Wipes the app's container, preferences, App Groups, and keychain so the next handle starts clean. Upstream's <c>clearIosState</c>.</summary>
    public static async Task ClearIosStateAsync(
        MobileStateContext context,
        IStateCommandRunner runner,
        CancellationToken signal
    )
    {
        AssertIosSimulator(context, runner);
        var execOpts = new CommandExecOptions { Env = context.Env, Signal = signal };
        string dataDir;
        try
        {
            dataDir = await ResolveIosDataContainerAsync(context.DeviceId, context.AppId, runner, execOpts, false)
                .ConfigureAwait(false);
        }
        catch (EngineException cause) when (cause.Code == EngineErrorCodes.InvalidState)
        {
            await IosKeychain.ResetIosKeychainAsync(context.DeviceId, runner, execOpts).ConfigureAwait(false);
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"cannot verify App Group cleanup for uninstalled app \"{context.AppId}\" on simulator {context.DeviceId}; reinstall the same build before retrying cleanup",
                retryable: false,
                cause
            );
        }

        var destGroups = await ResolveIosAppGroupsAsync(context.DeviceId, context.AppId, runner, execOpts)
            .ConfigureAwait(false);
        await TerminateIosAppAsync(context.DeviceId, context.AppId, runner, execOpts).ConfigureAwait(false);

        await IosPrefs
            .ClearIosContainerPreferencesAsync(context.DeviceId, dataDir, $"{context.AppId}.plist", runner, execOpts)
            .ConfigureAwait(false);
        await StateArchive.UnpackDirectory(
            dataDir,
            null,
            new UnpackDirectoryOptions
            {
                Preserve = IosDataPreserve,
                ClearDirs = IosDataClearDirs,
                EnsureDirs = IosDataEnsureDirs,
            }
        );

        await EmptyAppGroupsAsync(context.DeviceId, destGroups, runner, execOpts).ConfigureAwait(false);

        if (File.Exists(IosKeychain.SimulatorKeychainPath(dataDir, context.DeviceId)))
        {
            await IosKeychain.ResetIosKeychainAsync(context.DeviceId, runner, execOpts).ConfigureAwait(false);
        }
    }

    private static async Task EmptyAppGroupsAsync(
        string udid,
        IReadOnlyDictionary<string, string> groups,
        IStateCommandRunner runner,
        CommandExecOptions options
    )
    {
        foreach (var (groupId, groupDir) in groups)
        {
            if (!Directory.Exists(groupDir))
            {
                continue;
            }

            await IosPrefs
                .ClearIosContainerPreferencesAsync(udid, groupDir, $"{groupId}.plist", runner, options)
                .ConfigureAwait(false);
            await StateArchive.UnpackDirectory(
                groupDir,
                null,
                new UnpackDirectoryOptions { Preserve = IosGroupPreserve, ClearDirs = IosGroupClearDirs }
            );
        }
    }

    /// <summary>
    /// Empties the preferences and App Groups of the app agent-device just cleared, on a local simulator: <paramref name="cleared"/> is that
    /// command's answer, whose data container names the simulator set and device. Does nothing for a container this host
    /// does not hold. Upstream's <c>clearIosPreferencesAndAppGroups</c>.
    /// </summary>
    public static async Task ClearIosPreferencesAndAppGroupsAsync(
        JsonNode? cleared,
        CommandExecOptions options,
        IStateCommandRunner? runner = null
    )
    {
        if (
            cleared?["bundleId"] is not JsonValue bundleValue
            || !bundleValue.TryGetValue(out string? bundleId)
            || cleared["containerPath"] is not JsonValue pathValue
            || !pathValue.TryGetValue(out string? containerPath)
        )
        {
            return;
        }

        var match = SimulatorAppContainer().Match(containerPath);
        if (!match.Success || !Directory.Exists(containerPath))
        {
            return;
        }

        var udid = match.Groups[2].Value;
        var inSet = new SimulatorSetRunner(runner ?? DefaultStateCommandRunner.Instance, match.Groups[1].Value);
        await IosPrefs
            .ClearIosContainerPreferencesAsync(udid, containerPath, $"{bundleId}.plist", inSet, options)
            .ConfigureAwait(false);
        var groups = await ResolveIosAppGroupsAsync(udid, bundleId, inSet, options).ConfigureAwait(false);
        await EmptyAppGroupsAsync(udid, groups, inSet, options).ConfigureAwait(false);
    }

    /// <summary>Runs <c>simctl</c> against one simulator set. Upstream's <c>inSet</c> runner of <c>clearIosPreferencesAndAppGroups</c>.</summary>
    private sealed class SimulatorSetRunner(IStateCommandRunner runner, string set) : IStateCommandRunner
    {
        public string HostPlatform => runner.HostPlatform;

        public Task<CommandTextResult> ExecTextAsync(
            string file,
            IReadOnlyList<string> args,
            CommandExecOptions options
        ) =>
            runner.ExecTextAsync(
                file,
                args is ["simctl", ..] ? ["simctl", "--set", set, .. args.Skip(1)] : args,
                options
            );

        public Task<CommandBufferResult> ExecBufferAsync(
            string file,
            IReadOnlyList<string> args,
            CommandExecOptions options
        ) => runner.ExecBufferAsync(file, args, options);

        public Task<CommandTextResult> ExecWithStdinAsync(
            string file,
            IReadOnlyList<string> args,
            byte[] stdin,
            CommandExecOptions options
        ) => runner.ExecWithStdinAsync(file, args, stdin, options);

        public Task<byte[]?> BackupSqliteAsync(string dbPath, CommandExecOptions options) =>
            runner.BackupSqliteAsync(dbPath, options);
    }

    private static async Task<string> ResolveIosDataContainerAsync(
        string udid,
        string appId,
        IStateCommandRunner runner,
        CommandExecOptions options,
        bool? hasAppPath
    )
    {
        var result = await runner
            .ExecTextAsync("xcrun", ["simctl", "get_app_container", udid, appId, "data"], options)
            .ConfigureAwait(false);
        var containerPath = result.Stdout.Trim();
        if (result.ExitCode != 0 || containerPath.Length == 0 || !Directory.Exists(containerPath))
        {
            var detail = result.Stderr.Trim();
            if (NotInstalled().IsMatch(detail))
            {
                throw DeviceSupport.InvalidState(
                    $"app \"{appId}\" is not installed on iOS simulator {udid}{StateRunner.InstallBeforeRestoreHint(hasAppPath)}"
                );
            }

            throw Failure(
                $"could not locate iOS data container for \"{appId}\" on simulator {udid}{(detail.Length == 0 ? "" : ": " + detail)}"
            );
        }

        return containerPath;
    }

    private static async Task<Dictionary<string, string>> ResolveIosAppGroupsAsync(
        string udid,
        string appId,
        IStateCommandRunner runner,
        CommandExecOptions options
    )
    {
        var result = await runner
            .ExecTextAsync("xcrun", ["simctl", "get_app_container", udid, appId, "groups"], options)
            .ConfigureAwait(false);
        var groups = new Dictionary<string, string>(StringComparer.Ordinal);
        if (result.ExitCode != 0)
        {
            var detail = result.Stderr.Trim();
            if (NoGroups().IsMatch(detail))
            {
                return groups;
            }

            throw Failure(
                $"could not inspect App Groups for \"{appId}\" on simulator {udid}{(detail.Length == 0 ? "" : ": " + detail)}"
            );
        }

        foreach (var line in result.Stdout.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            var tab = trimmed.IndexOf('\t', StringComparison.Ordinal);
            if (tab == -1)
            {
                continue;
            }

            var groupId = trimmed[..tab].Trim();
            var groupPath = trimmed[(tab + 1)..].Trim();
            if (StateCodec.IsValidGroupId(groupId) && groupPath.Length > 0)
            {
                groups[groupId] = groupPath;
            }
        }

        return groups;
    }

    private static async Task TerminateIosAppAsync(
        string udid,
        string appId,
        IStateCommandRunner runner,
        CommandExecOptions options
    )
    {
        var result = await runner
            .ExecTextAsync("xcrun", ["simctl", "terminate", udid, appId], options)
            .ConfigureAwait(false);
        if (result.ExitCode is 0 or 3)
        {
            return;
        }

        var detail = result.Stderr.Trim();
        if (NotRunning().IsMatch(detail))
        {
            return;
        }

        throw Failure(
            $"could not terminate iOS app \"{appId}\" on simulator {udid}{(detail.Length == 0 ? "" : ": " + detail)}"
        );
    }
}
