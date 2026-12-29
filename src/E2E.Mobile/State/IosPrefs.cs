// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Mobile.State;

/// <summary>Exports, imports, and clears an iOS container's preference domains. Upstream's <c>state/ios-prefs.ts</c>.</summary>
internal static partial class IosPrefs
{
    [GeneratedRegex(@"<dict\s*/>\s*</plist>", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex EmptyPlist();

    [GeneratedRegex(
        @"does not exist|not found",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex Missing();

    private static (string PrefsDir, bool Exists)? ResolveSafeIosPrefsDir(string containerDir)
    {
        string canonicalRoot;
        try
        {
            canonicalRoot = StateArchiveRealPath(containerDir);
        }
        catch (IOException)
        {
            return null;
        }

        var current = canonicalRoot;
        var exists = true;
        foreach (var segment in new[] { "Library", "Preferences" })
        {
            var next = Path.Combine(current, segment);
            if (exists)
            {
                var info = new DirectoryInfo(next);
                var link = info.LinkTarget is not null;
                if (!info.Exists && !link)
                {
                    exists = false;
                    current = next;
                    continue;
                }

                if (link || !info.Exists)
                {
                    return null;
                }
            }

            current = next;
        }

        if (exists)
        {
            string canonicalPrefs;
            try
            {
                canonicalPrefs = StateArchiveRealPath(current);
            }
            catch (IOException)
            {
                return null;
            }

            return canonicalPrefs.StartsWith(canonicalRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                ? (canonicalPrefs, true)
                : null;
        }

        return (current, false);
    }

    private static string StateArchiveRealPath(string path) => StateArchive.RealPath(path);

    private static bool IsSafeIosPlistFile(string plistPath)
    {
        var info = new FileInfo(plistPath);
        if (info.LinkTarget is not null)
        {
            return false;
        }

        return info.Exists ? info.Length > 0 || StateArchive.IsRegularFile(plistPath) : !Directory.Exists(plistPath);
    }

    private static HashSet<string> ListContainerPlists(string containerDir, string primaryPlistName)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (ResolveSafeIosPrefsDir(containerDir) is not { } resolved)
        {
            return names;
        }

        var primaryPath = Path.Combine(resolved.PrefsDir, primaryPlistName);
        if (IsSafeIosPlistFile(primaryPath))
        {
            names.Add(primaryPlistName);
        }

        if (!resolved.Exists)
        {
            return names;
        }

        foreach (var path in Directory.EnumerateFileSystemEntries(resolved.PrefsDir).Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(path);
            if (StateCodec.IsValidPlistName(name) && IsSafeIosPlistFile(path))
            {
                names.Add(name);
            }
        }

        return names;
    }

    public static async Task ValidatePlistMapAsync(
        IReadOnlyDictionary<string, byte[]> plists,
        string label,
        IStateCommandRunner runner,
        CommandExecOptions options
    )
    {
        foreach (var (name, plist) in plists)
        {
            if (plist.Length == 0)
            {
                throw DeviceSupport.InvalidState($"{label} ({name}) is empty");
            }

            var lint = await runner
                .ExecWithStdinAsync("plutil", ["-lint", "-s", "-"], plist, options)
                .ConfigureAwait(false);
            if (lint.ExitCode != 0)
            {
                throw DeviceSupport.InvalidState($"{label} ({name}) is not a valid plist");
            }
        }
    }

    public static async Task<Dictionary<string, byte[]>> ExportIosContainerPreferencesAsync(
        string udid,
        string containerDir,
        string primaryPlistName,
        IStateCommandRunner runner,
        CommandExecOptions options,
        StateLimits? limits = null
    )
    {
        var exported = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        if (ResolveSafeIosPrefsDir(containerDir) is not { } resolved)
        {
            return exported;
        }

        var names = ListContainerPlists(containerDir, primaryPlistName);
        var remaining = limits?.MaxUncompressedBytes ?? StateCodec.MaxStateUncompressedBytes;
        long exportedBytes = 0;
        foreach (var name in names)
        {
            var plistPath = Path.Combine(resolved.PrefsDir, name);
            if (!IsSafeIosPlistFile(plistPath))
            {
                continue;
            }

            var result = await runner
                .ExecBufferAsync(
                    "xcrun",
                    ["simctl", "spawn", udid, "defaults", "export", plistPath, "-"],
                    options with
                    {
                        MaxBytes = Math.Max(1024, remaining),
                    }
                )
                .ConfigureAwait(false);
            if (result.ExitCode != 0)
            {
                var detail = result.Stderr.Trim();
                if (Missing().IsMatch(detail))
                {
                    continue;
                }

                throw new EngineException(
                    EngineErrorCodes.EngineFailure,
                    $"could not export iOS preferences \"{name}\" on simulator {udid}{(detail.Length == 0 ? "" : ": " + detail)}",
                    retryable: false
                );
            }

            if (result.Stdout.Length == 0 || EmptyPlist().IsMatch(Encoding.UTF8.GetString(result.Stdout)))
            {
                continue;
            }

            if (result.Stdout.Length > remaining)
            {
                throw new EngineException(
                    EngineErrorCodes.EngineFailure,
                    $"iOS preferences ({name}) exceeds the session state limit",
                    retryable: false
                );
            }

            exported[name] = result.Stdout;
            remaining -= result.Stdout.Length;
            exportedBytes += result.Stdout.Length;
        }

        limits?.OnUncompressedBytes?.Invoke(exportedBytes);
        return exported;
    }

    public static async Task ImportIosContainerPreferencesAsync(
        string udid,
        string containerDir,
        IReadOnlyDictionary<string, byte[]> capturedPlists,
        IStateCommandRunner runner,
        CommandExecOptions options
    )
    {
        if (capturedPlists.Count == 0)
        {
            return;
        }

        var resolved = ResolveSafeIosPrefsDir(containerDir)
            ?? throw DeviceSupport.InvalidState("iOS container Library/Preferences is not a safe directory");
        if (!resolved.Exists)
        {
            var current = StateArchiveRealPath(containerDir);
            (string Dir, UnixFileMode Mode)? restoredLibMode = null;
            try
            {
                foreach (var segment in new[] { "Library", "Preferences" })
                {
                    var next = Path.Combine(current, segment);
                    var info = new DirectoryInfo(next);
                    if (info.LinkTarget is null && !info.Exists)
                    {
                        Directory.CreateDirectory(next);
                        if (!OperatingSystem.IsWindows())
                        {
                            File.SetUnixFileMode(next, (UnixFileMode)0x1ed);
                        }

                        current = next;
                        continue;
                    }

                    if (info.LinkTarget is not null || !info.Exists)
                    {
                        throw DeviceSupport.InvalidState("iOS container Library/Preferences is not a safe directory");
                    }

                    if (segment == "Library" && !OperatingSystem.IsWindows())
                    {
                        var mode = File.GetUnixFileMode(next);
                        if (
                            (mode & UnixFileMode.UserRead) == 0
                            || (mode & UnixFileMode.UserWrite) == 0
                            || (mode & UnixFileMode.UserExecute) == 0
                        )
                        {
                            restoredLibMode = (next, mode);
                            File.SetUnixFileMode(
                                next,
                                mode | UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                            );
                        }
                    }

                    current = next;
                }
            }
            finally
            {
                if (restoredLibMode is { } restore && !OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(restore.Dir, restore.Mode);
                }
            }

            resolved = ResolveSafeIosPrefsDir(containerDir) is { Exists: true } again
                ? again
                : throw DeviceSupport.InvalidState("iOS container Library/Preferences is not a safe directory");
        }

        foreach (var (name, plist) in capturedPlists)
        {
            var plistPath = Path.Combine(resolved.PrefsDir, name);
            if (!IsSafeIosPlistFile(plistPath))
            {
                throw DeviceSupport.InvalidState($"iOS preference target \"{name}\" is not a regular file");
            }

            var imported = await runner
                .ExecWithStdinAsync(
                    "xcrun",
                    ["simctl", "spawn", udid, "defaults", "import", plistPath, "-"],
                    plist,
                    options
                )
                .ConfigureAwait(false);
            if (imported.ExitCode != 0)
            {
                var detail = imported.Stderr.Trim();
                throw new EngineException(
                    EngineErrorCodes.EngineFailure,
                    $"could not restore iOS preferences \"{name}\" on simulator {udid}{(detail.Length == 0 ? "" : ": " + detail)}",
                    retryable: false
                );
            }
        }
    }

    public static async Task ClearIosContainerPreferencesAsync(
        string udid,
        string containerDir,
        string primaryPlistName,
        IStateCommandRunner runner,
        CommandExecOptions options
    )
    {
        if (ResolveSafeIosPrefsDir(containerDir) is not { } resolved)
        {
            return;
        }

        foreach (var staleName in ListContainerPlists(containerDir, primaryPlistName))
        {
            var plistPath = Path.Combine(resolved.PrefsDir, staleName);
            if (!IsSafeIosPlistFile(plistPath))
            {
                throw DeviceSupport.InvalidState($"iOS preference target \"{staleName}\" is not a regular file");
            }

            var deleted = await runner
                .ExecTextAsync("xcrun", ["simctl", "spawn", udid, "defaults", "delete", plistPath], options)
                .ConfigureAwait(false);
            if (deleted.ExitCode != 0 && !Missing().IsMatch(deleted.Stderr))
            {
                var detail = deleted.Stderr.Trim();
                throw new EngineException(
                    EngineErrorCodes.EngineFailure,
                    $"could not clear stale iOS preferences \"{staleName}\" on simulator {udid}{(detail.Length == 0 ? "" : ": " + detail)}",
                    retryable: false
                );
            }
        }
    }
}
