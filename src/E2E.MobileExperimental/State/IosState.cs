// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental.State;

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

/// <summary>Saves, restores and clears an app's data on a local iOS simulator. Upstream's <c>state/ios.ts</c>.</summary>
internal static partial class IosState
{
    private const string Metadata = ".com.apple.mobile_container_manager.metadata.plist";

    private static readonly IReadOnlySet<string> IosDataExcludes = new HashSet<string>(StringComparer.Ordinal)
    {
        Metadata,
        "SystemData",
        "tmp",
        "Library/Caches",
        "Library/Preferences",
    };

    private static readonly IReadOnlySet<string> IosDataPreserve = new HashSet<string>(StringComparer.Ordinal)
    {
        Metadata,
        "SystemData",
    };

    private static readonly IReadOnlySet<string> IosDataProtected = new HashSet<string>(StringComparer.Ordinal)
    {
        Metadata,
        "SystemData",
        "Library/Preferences",
    };

    private static readonly IReadOnlyList<string> IosDataClearDirs = ["tmp"];

    private static readonly IReadOnlyList<string> IosDataEnsureDirs =
    [
        "Documents",
        "Library",
        "Library/Preferences",
        "Library/Caches",
        "tmp",
    ];

    private static readonly IReadOnlySet<string> IosGroupExcludes = new HashSet<string>(StringComparer.Ordinal)
    {
        Metadata,
        "tmp",
        "Library/Caches",
        "Library/Preferences",
    };

    private static readonly IReadOnlySet<string> IosGroupPreserve = new HashSet<string>(StringComparer.Ordinal)
    {
        Metadata,
    };

    private static readonly IReadOnlySet<string> IosGroupProtected = new HashSet<string>(StringComparer.Ordinal)
    {
        Metadata,
        "Library/Preferences",
    };

    private static readonly IReadOnlyList<string> IosGroupClearDirs = ["tmp"];

    [GeneratedRegex(
        "no such file|not found|not installed|found nothing",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex NotInstalled();

    [GeneratedRegex(
        "no such file|not found|no groups|found nothing",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex NoAppGroups();

    [GeneratedRegex(
        "found nothing to terminate|not running|no matching",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex NothingToTerminate();

    private static void AssertIosSimulator(MobileStateContext context, IStateCommandRunner runner)
    {
        if (runner.HostPlatform != "darwin")
        {
            throw Support.Unsupported("mobile session state on iOS requires a local iOS simulator on macOS");
        }

        if (context.DeviceKind == "device")
        {
            throw Support.Unsupported(
                "mobile session state on iOS is supported on local simulators only, not physical devices"
            );
        }
    }

    /// <summary>Upstream's <c>captureIosState</c>.</summary>
    public static async Task<EngineStorageData> CaptureIosStateAsync(
        MobileStateContext context,
        IStateCommandRunner runner,
        CancellationToken signal,
        SnapshotLimits? limits = null
    )
    {
        AssertIosSimulator(context, runner);
        var execOpts = new CommandExecOptions { Env = context.Env, Signal = signal };
        long remainingUncompressed = limits?.MaxUncompressedBytes ?? StateCodec.MaxStateUncompressedBytes;
        void ConsumeUncompressed(long bytes)
        {
            remainingUncompressed -= bytes;
            if (remainingUncompressed < 0)
            {
                throw new EngineException(
                    EngineErrorCodes.EngineFailure,
                    "iOS session state exceeds the session state limit",
                    retryable: false
                );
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
            if (backup is null && Path.Exists(filePath))
            {
                throw new EngineException(
                    EngineErrorCodes.EngineFailure,
                    $"could not back up SQLite database \"{Path.GetFileName(filePath)}\"",
                    retryable: false
                );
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
                    MaxUncompressedBytes = remainingUncompressed,
                    OnUncompressedBytes = ConsumeUncompressed,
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
                remainingUncompressed,
                ConsumeUncompressed
            )
            .ConfigureAwait(false);

        List<SnapshotFile> files = [new SnapshotFile("container.tar", containerTar)];
        foreach (var (name, plist) in preferences)
        {
            files.Add(new SnapshotFile($"preferences/{name}", plist));
        }

        foreach (var (groupId, groupDir) in groups)
        {
            if (!Path.Exists(groupDir))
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
                        MaxUncompressedBytes = remainingUncompressed,
                        OnUncompressedBytes = ConsumeUncompressed,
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
                    remainingUncompressed,
                    ConsumeUncompressed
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
                remainingUncompressed,
                ConsumeUncompressed
            )
            .ConfigureAwait(false);
        if (keychainDb is not null)
        {
            files.Add(new SnapshotFile("keychain.db", keychainDb));
        }

        return StateCodec.PackMobileStateBlob(Platform.Ios, context.AppId, files, limits);
    }

    /// <summary>Upstream's <c>restoreIosState</c>.</summary>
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
        long remainingUncompressed = limits?.MaxUncompressedBytes ?? StateCodec.MaxStateUncompressedBytes;
        void ConsumeRestore(long bytes)
        {
            remainingUncompressed -= bytes;
            if (remainingUncompressed < 0)
            {
                throw Support.InvalidState("iOS session state exceeds the session state limit");
            }
        }

        await StateArchive
            .ValidateTarBuffer(
                data.ContainerTar,
                new ValidateTarOptions
                {
                    ProtectedPaths = IosDataProtected,
                    RequireDirs = new HashSet<string>(IosDataEnsureDirs, StringComparer.Ordinal),
                    MaxUncompressedBytes = remainingUncompressed,
                }
            )
            .ConfigureAwait(false);
        ConsumeRestore(data.ContainerTar.Length);
        foreach (var buffer in data.Preferences.Values)
        {
            ConsumeRestore(buffer.Length);
        }

        foreach (var groupTar in data.AppGroups.Values)
        {
            await StateArchive
                .ValidateTarBuffer(
                    groupTar,
                    new ValidateTarOptions
                    {
                        ProtectedPaths = IosGroupProtected,
                        RequireDirs = new HashSet<string>(["Library", .. IosGroupClearDirs], StringComparer.Ordinal),
                        MaxUncompressedBytes = remainingUncompressed,
                    }
                )
                .ConfigureAwait(false);
            ConsumeRestore(groupTar.Length);
        }

        foreach (var buffer in data.AppGroupPreferences.Values.SelectMany(prefs => prefs.Values))
        {
            ConsumeRestore(buffer.Length);
        }

        if (data.KeychainDb is not null)
        {
            ConsumeRestore(data.KeychainDb.Length);
            if (!StateCodec.IsValidSqliteDatabase(data.KeychainDb))
            {
                throw Support.InvalidState("iOS simulator keychain snapshot is not a valid SQLite database");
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

        foreach (var groupId in data.AppGroups.Keys.Union(data.AppGroupPreferences.Keys, StringComparer.Ordinal))
        {
            if (!destGroups.TryGetValue(groupId, out var destDir) || !Path.Exists(destDir))
            {
                throw Support.InvalidState(
                    $"saved session includes App Group \"{groupId}\", which is not configured for \"{context.AppId}\" on simulator {context.DeviceId}"
                );
            }
        }

        if (signal.IsCancellationRequested)
        {
            throw Errors.Cancelled("restoring mobile session state cancelled");
        }

        await TerminateIosAppAsync(context.DeviceId, context.AppId, runner, execOpts).ConfigureAwait(false);
        context.OnAppStopped?.Invoke(context.AppId);
        if (signal.IsCancellationRequested)
        {
            throw Errors.Cancelled("restoring mobile session state cancelled");
        }

        context.OnMutate?.Invoke();
        await IosPrefs
            .ClearIosContainerPreferencesAsync(context.DeviceId, dataDir, $"{context.AppId}.plist", runner, execOpts)
            .ConfigureAwait(false);
        await StateArchive
            .UnpackDirectory(
                dataDir,
                data.ContainerTar,
                new UnpackDirectoryOptions
                {
                    Preserve = IosDataPreserve,
                    ClearDirs = IosDataClearDirs,
                    EnsureDirs = IosDataEnsureDirs,
                }
            )
            .ConfigureAwait(false);
        await IosPrefs
            .ImportIosContainerPreferencesAsync(context.DeviceId, dataDir, data.Preferences, runner, execOpts)
            .ConfigureAwait(false);

        foreach (var (groupId, groupDir) in destGroups)
        {
            if (!Path.Exists(groupDir))
            {
                continue;
            }

            await IosPrefs
                .ClearIosContainerPreferencesAsync(context.DeviceId, groupDir, $"{groupId}.plist", runner, execOpts)
                .ConfigureAwait(false);
            await StateArchive
                .UnpackDirectory(
                    groupDir,
                    data.AppGroups.GetValueOrDefault(groupId),
                    new UnpackDirectoryOptions { Preserve = IosGroupPreserve, ClearDirs = IosGroupClearDirs }
                )
                .ConfigureAwait(false);
            if (data.AppGroupPreferences.TryGetValue(groupId, out var preferences))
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

    /// <summary>Upstream's <c>clearIosState</c>.</summary>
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
        await StateArchive
            .UnpackDirectory(
                dataDir,
                null,
                new UnpackDirectoryOptions
                {
                    Preserve = IosDataPreserve,
                    ClearDirs = IosDataClearDirs,
                    EnsureDirs = IosDataEnsureDirs,
                }
            )
            .ConfigureAwait(false);

        foreach (var (groupId, groupDir) in destGroups)
        {
            if (!Path.Exists(groupDir))
            {
                continue;
            }

            await IosPrefs
                .ClearIosContainerPreferencesAsync(context.DeviceId, groupDir, $"{groupId}.plist", runner, execOpts)
                .ConfigureAwait(false);
            await StateArchive
                .UnpackDirectory(
                    groupDir,
                    null,
                    new UnpackDirectoryOptions { Preserve = IosGroupPreserve, ClearDirs = IosGroupClearDirs }
                )
                .ConfigureAwait(false);
        }

        if (Path.Exists(IosKeychain.SimulatorKeychainPath(dataDir, context.DeviceId)))
        {
            await IosKeychain.ResetIosKeychainAsync(context.DeviceId, runner, execOpts).ConfigureAwait(false);
        }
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
        if (result.ExitCode != 0 || containerPath.Length == 0 || !Path.Exists(containerPath))
        {
            if (NotInstalled().IsMatch(result.Stderr.Trim()))
            {
                throw Support.InvalidState(
                    $"app \"{appId}\" is not installed on iOS simulator {udid}{StateRunner.InstallBeforeRestoreHint(hasAppPath)}"
                );
            }

            throw StateRunner.CommandFailure(
                $"could not locate iOS data container for \"{appId}\" on simulator {udid}",
                result.Stderr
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
            if (NoAppGroups().IsMatch(result.Stderr.Trim()))
            {
                return groups;
            }

            throw StateRunner.CommandFailure(
                $"could not inspect App Groups for \"{appId}\" on simulator {udid}",
                result.Stderr
            );
        }

        foreach (var line in result.Stdout.Split('\n'))
        {
            var trimmed = line.Trim();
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
        if (result.ExitCode is 0 or 3 || NothingToTerminate().IsMatch(result.Stderr.Trim()))
        {
            return;
        }

        throw StateRunner.CommandFailure($"could not terminate iOS app \"{appId}\" on simulator {udid}", result.Stderr);
    }
}
