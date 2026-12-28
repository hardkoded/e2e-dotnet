// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using E2E.Engine;

namespace E2E.MobileExperimental.State;

/// <summary>Saves, restores and resets a simulator's keychain database. Upstream's <c>state/ios-keychain.ts</c>.</summary>
internal static class IosKeychain
{
    private static string IosSimulatorDataRoot(string containerPath, string udid)
    {
        var separator = Path.DirectorySeparatorChar;
        var marker = $"{separator}Containers{separator}Data{separator}Application{separator}";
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

    /// <summary>The keychain database of the simulator a data container is on. Upstream's <c>simulatorKeychainPath</c>.</summary>
    public static string SimulatorKeychainPath(string containerPath, string udid) =>
        Path.Combine(IosSimulatorDataRoot(containerPath, udid), "Library", "Keychains", "keychain-2-debug.db");

    /// <summary>A consistent copy of the keychain database, or nothing where there is none. Upstream's <c>captureIosKeychain</c>.</summary>
    public static async Task<byte[]?> CaptureIosKeychainAsync(
        string udid,
        string containerPath,
        IStateCommandRunner runner,
        CommandExecOptions options,
        long? maxUncompressedBytes = null,
        Action<long>? onUncompressedBytes = null
    )
    {
        var keychainPath = SimulatorKeychainPath(containerPath, udid);
        if (!Path.Exists(keychainPath))
        {
            return null;
        }

        var maxUncompressed = maxUncompressedBytes ?? StateCodec.MaxStateUncompressedBytes;
        var backup = await runner
            .BackupSqliteAsync(keychainPath, options with { MaxBytes = Math.Max(0, maxUncompressed) })
            .ConfigureAwait(false)
            ?? throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"could not back up iOS simulator keychain database on simulator {udid}",
                retryable: false
            );
        onUncompressedBytes?.Invoke(backup.Length);
        return backup;
    }

    /// <summary>Replaces the keychain database, or resets the keychain where the saved session has none. Upstream's <c>restoreIosKeychain</c>.</summary>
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
            const UnixFileMode ownerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            if (OperatingSystem.IsWindows())
            {
                Directory.CreateDirectory(keychainsDir);
            }
            else
            {
                Directory.CreateDirectory(keychainsDir, ownerOnly);
            }

            var suffix = Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();
            var stagingPath = Path.Combine(keychainsDir, $"keychain-2-debug.db.e2e-{suffix}");
            try
            {
                using (var stream = new FileStream(stagingPath, FileMode.CreateNew, FileAccess.Write))
                {
                    if (!OperatingSystem.IsWindows())
                    {
                        File.SetUnixFileMode(stagingPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                    }

                    stream.Write(keychainDb);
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
        else if (Path.Exists(keychainPath))
        {
            await ResetIosKeychainAsync(udid, runner, options).ConfigureAwait(false);
        }
    }

    /// <summary>Upstream's <c>resetIosKeychain</c>.</summary>
    public static async Task ResetIosKeychainAsync(string udid, IStateCommandRunner runner, CommandExecOptions options)
    {
        var result = await runner
            .ExecTextAsync("xcrun", ["simctl", "keychain", udid, "reset"], options)
            .ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw StateRunner.CommandFailure(
                $"could not reset iOS simulator keychain on simulator {udid}",
                result.Stderr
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

        var detail = sys.Stderr.Trim();
        throw StateRunner.CommandFailure(
            $"could not restart iOS simulator service \"{service}\" on simulator {udid}",
            detail.Length == 0 ? fg.Stderr : detail
        );
    }
}
