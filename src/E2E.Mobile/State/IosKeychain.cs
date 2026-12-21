// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using E2E.Engine;

namespace E2E.Mobile.State;

/// <summary>Byte accounting a capture shares across its parts. Upstream's anonymous <c>limits</c> object.</summary>
internal sealed record StateLimits
{
    public long? MaxUncompressedBytes { get; init; }

    public Action<long>? OnUncompressedBytes { get; init; }
}

/// <summary>Saves, restores, and resets an iOS simulator's keychain. Upstream's <c>state/ios-keychain.ts</c>.</summary>
internal static class IosKeychain
{
    private static string IosSimulatorDataRoot(string containerPath, string udid)
    {
        var marker =
            $"{Path.DirectorySeparatorChar}Containers{Path.DirectorySeparatorChar}Data{Path.DirectorySeparatorChar}Application{Path.DirectorySeparatorChar}";
        var index = containerPath.IndexOf(marker, StringComparison.Ordinal);
        return index > 0
            ? containerPath[..index]
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Library",
                "Developer",
                "CoreSimulator",
                "Devices",
                udid,
                "data"
            );
    }

    /// <summary>Where the simulator keeps its keychain database. Upstream's <c>simulatorKeychainPath</c>.</summary>
    public static string SimulatorKeychainPath(string containerPath, string udid) =>
        Path.Combine(IosSimulatorDataRoot(containerPath, udid), "Library", "Keychains", "keychain-2-debug.db");

    public static async Task<byte[]?> CaptureIosKeychainAsync(
        string udid,
        string containerPath,
        IStateCommandRunner runner,
        CommandExecOptions options,
        StateLimits? limits = null
    )
    {
        var keychainPath = SimulatorKeychainPath(containerPath, udid);
        if (!File.Exists(keychainPath))
        {
            return null;
        }

        var maxUncompressed = limits?.MaxUncompressedBytes ?? StateCodec.MaxStateUncompressedBytes;
        var backup = await runner
            .BackupSqliteAsync(keychainPath, options with { MaxBytes = Math.Max(0, maxUncompressed) })
            .ConfigureAwait(false);
        if (backup is null)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"could not back up iOS simulator keychain database on simulator {udid}",
                retryable: false
            );
        }

        limits?.OnUncompressedBytes?.Invoke(backup.Length);
        return backup;
    }

    public static async Task RestoreIosKeychainAsync(
        string udid,
        string containerPath,
        byte[]? keychainDb,
        IStateCommandRunner runner,
        CommandExecOptions options
    )
    {
        var keychainPath = SimulatorKeychainPath(containerPath, udid);
        var keychainsDir = Path.GetDirectoryName(keychainPath)!;
        if (keychainDb is not null)
        {
            Directory.CreateDirectory(keychainsDir);
            var stagingPath = Path.Combine(
                keychainsDir,
                $"keychain-2-debug.db.e2e-{Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant()}"
            );
            try
            {
                await File.WriteAllBytesAsync(stagingPath, keychainDb, CancellationToken.None).ConfigureAwait(false);
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(stagingPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                }

                File.Move(stagingPath, keychainPath, overwrite: true);
            }
            catch
            {
                File.Delete(stagingPath);
                throw;
            }

            File.Delete($"{keychainPath}-wal");
            File.Delete($"{keychainPath}-shm");
            await KickstartIosServiceAsync(udid, "com.apple.securityd", runner, options).ConfigureAwait(false);
        }
        else if (File.Exists(keychainPath))
        {
            await ResetIosKeychainAsync(udid, runner, options).ConfigureAwait(false);
        }
    }

    public static async Task ResetIosKeychainAsync(string udid, IStateCommandRunner runner, CommandExecOptions options)
    {
        var result = await runner
            .ExecTextAsync("xcrun", ["simctl", "keychain", udid, "reset"], options)
            .ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            var detail = result.Stderr.Trim();
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"could not reset iOS simulator keychain on simulator {udid}{(detail.Length == 0 ? "" : ": " + detail)}",
                retryable: false
            );
        }
    }

    private static async Task KickstartIosServiceAsync(
        string udid,
        string service,
        IStateCommandRunner runner,
        CommandExecOptions options
    )
    {
        var fg = await runner
            .ExecTextAsync(
                "xcrun",
                ["simctl", "spawn", udid, "launchctl", "kickstart", "-k", $"user/foreground/{service}"],
                options
            )
            .ConfigureAwait(false);
        if (fg.ExitCode == 0)
        {
            return;
        }

        var sys = await runner
            .ExecTextAsync(
                "xcrun",
                ["simctl", "spawn", udid, "launchctl", "kickstart", "-k", $"system/{service}"],
                options
            )
            .ConfigureAwait(false);
        if (sys.ExitCode == 0)
        {
            return;
        }

        var detail = sys.Stderr.Trim().Length > 0 ? sys.Stderr.Trim() : fg.Stderr.Trim();
        throw new EngineException(
            EngineErrorCodes.EngineFailure,
            $"could not restart iOS simulator service \"{service}\" on simulator {udid}{(detail.Length == 0 ? "" : ": " + detail)}",
            retryable: false
        );
    }
}
