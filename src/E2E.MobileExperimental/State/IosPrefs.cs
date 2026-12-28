// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental.State;

/// <summary>Exports, imports and clears a container's preference domains through the simulator's <c>defaults</c>. Upstream's <c>state/ios-prefs.ts</c>.</summary>
internal static partial class IosPrefs
{
    private const UnixFileMode OwnerAll = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private const string UnsafePreferences = "iOS container Library/Preferences is not a safe directory";

    [GeneratedRegex(@"<dict\s*/>\s*</plist>", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex EmptyPlist();

    [GeneratedRegex(
        "does not exist|not found",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex MissingDomain();

    /// <summary>.NET-only: what <c>lstat</c> found at a path; upstream reads a <c>Stats</c> and an <c>ENOENT</c>.</summary>
    private enum Kind
    {
        Missing,
        Link,
        Directory,
        Other,
    }

    /// <summary>.NET-only: upstream's <c>lstatSync</c>. Throws where the path cannot be read.</summary>
    private static Kind Lstat(string path)
    {
        FileAttributes attributes;
        try
        {
            attributes = File.GetAttributes(path);
        }
        catch (Exception cause) when (cause is FileNotFoundException or DirectoryNotFoundException)
        {
            return Kind.Missing;
        }

        return attributes.HasFlag(FileAttributes.ReparsePoint) ? Kind.Link
            : attributes.HasFlag(FileAttributes.Directory) ? Kind.Directory
            : Kind.Other;
    }

    private static (string PrefsDir, bool Exists)? ResolveSafeIosPrefsDir(string containerDir)
    {
        try
        {
            if (!Directory.Exists(containerDir))
            {
                return null;
            }

            var canonicalRoot = StateArchive.RealPath(containerDir);
            var current = canonicalRoot;
            var exists = true;
            foreach (var segment in (string[])["Library", "Preferences"])
            {
                var next = Path.Combine(current, segment);
                if (exists)
                {
                    var kind = Lstat(next);
                    if (kind == Kind.Missing)
                    {
                        exists = false;
                    }
                    else if (kind != Kind.Directory)
                    {
                        return null;
                    }
                }

                current = next;
            }

            if (!exists)
            {
                return (current, false);
            }

            var canonicalPrefs = StateArchive.RealPath(current);
            return canonicalPrefs.StartsWith(canonicalRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                ? (canonicalPrefs, true)
                : null;
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool IsSafeIosPlistFile(string plistPath)
    {
        try
        {
            var kind = Lstat(plistPath);
            // A FIFO or a socket is as empty as an empty file; only those are asked for their type.
            return kind == Kind.Missing
                || (
                    kind == Kind.Other && (new FileInfo(plistPath).Length > 0 || StateArchive.IsRegularFile(plistPath))
                );
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static List<string> ListContainerPlists(string containerDir, string primaryPlistName)
    {
        var names = new List<string>();
        if (ResolveSafeIosPrefsDir(containerDir) is not var (prefsDir, exists))
        {
            return names;
        }

        if (IsSafeIosPlistFile(Path.Combine(prefsDir, primaryPlistName)))
        {
            names.Add(primaryPlistName);
        }

        if (!exists)
        {
            return names;
        }

        foreach (
            var name in Directory
                .EnumerateFileSystemEntries(prefsDir)
                .Select(Path.GetFileName)
                .OfType<string>()
                .Order(StringComparer.Ordinal)
        )
        {
            if (
                StateCodec.IsValidPlistName(name)
                && !names.Contains(name, StringComparer.Ordinal)
                && IsSafeIosPlistFile(Path.Combine(prefsDir, name))
            )
            {
                names.Add(name);
            }
        }

        return names;
    }

    /// <summary>Refuses a saved preference file <c>plutil</c> cannot read. Upstream's <c>validatePlistMap</c>.</summary>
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
                throw Support.InvalidState($"{label} ({name}) is empty");
            }

            var lint = await runner
                .ExecWithStdinAsync("plutil", ["-lint", "-s", "-"], plist, options)
                .ConfigureAwait(false);
            if (lint.ExitCode != 0)
            {
                throw Support.InvalidState($"{label} ({name}) is not a valid plist");
            }
        }
    }

    /// <summary>The live value of each preference domain of a container, by file name. Upstream's <c>exportIosContainerPreferences</c>.</summary>
    public static async Task<Dictionary<string, byte[]>> ExportIosContainerPreferencesAsync(
        string udid,
        string containerDir,
        string primaryPlistName,
        IStateCommandRunner runner,
        CommandExecOptions options,
        long? maxUncompressedBytes = null,
        Action<long>? onUncompressedBytes = null
    )
    {
        var exported = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        if (ResolveSafeIosPrefsDir(containerDir) is not var (prefsDir, _))
        {
            return exported;
        }

        var remaining = maxUncompressedBytes ?? StateCodec.MaxStateUncompressedBytes;
        long exportedBytes = 0;
        foreach (var name in ListContainerPlists(containerDir, primaryPlistName))
        {
            var plistPath = Path.Combine(prefsDir, name);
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
                if (MissingDomain().IsMatch(result.Stderr.Trim()))
                {
                    continue;
                }

                throw StateRunner.CommandFailure(
                    $"could not export iOS preferences \"{name}\" on simulator {udid}",
                    result.Stderr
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

        onUncompressedBytes?.Invoke(exportedBytes);
        return exported;
    }

    /// <summary>Imports saved preference domains into a container. Upstream's <c>importIosContainerPreferences</c>.</summary>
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

        if (ResolveSafeIosPrefsDir(containerDir) is not var (prefsDir, exists))
        {
            throw Support.InvalidState(UnsafePreferences);
        }

        if (!exists)
        {
            var current = StateArchive.RealPath(containerDir);
            (string Dir, UnixFileMode Mode)? restoredLibMode = null;
            try
            {
                foreach (var segment in (string[])["Library", "Preferences"])
                {
                    var next = Path.Combine(current, segment);
                    var kind = Lstat(next);
                    if (kind == Kind.Missing)
                    {
                        if (OperatingSystem.IsWindows())
                        {
                            Directory.CreateDirectory(next);
                        }
                        else
                        {
                            Directory.CreateDirectory(
                                next,
                                OwnerAll
                                    | UnixFileMode.GroupRead
                                    | UnixFileMode.GroupExecute
                                    | UnixFileMode.OtherRead
                                    | UnixFileMode.OtherExecute
                            );
                        }

                        current = next;
                        continue;
                    }

                    if (kind != Kind.Directory)
                    {
                        throw Support.InvalidState(UnsafePreferences);
                    }

                    if (segment == "Library" && !OperatingSystem.IsWindows())
                    {
                        var mode = File.GetUnixFileMode(next);
                        if ((mode & OwnerAll) != OwnerAll)
                        {
                            restoredLibMode = (next, mode);
                            File.SetUnixFileMode(next, mode | OwnerAll);
                        }
                    }

                    current = next;
                }
            }
            finally
            {
                if (restoredLibMode is var (dir, mode) && !OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(dir, mode);
                }
            }

            if (ResolveSafeIosPrefsDir(containerDir) is not (var created, true))
            {
                throw Support.InvalidState(UnsafePreferences);
            }

            prefsDir = created;
        }

        foreach (var (name, plist) in capturedPlists)
        {
            var plistPath = Path.Combine(prefsDir, name);
            if (!IsSafeIosPlistFile(plistPath))
            {
                throw Support.InvalidState($"iOS preference target \"{name}\" is not a regular file");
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
                throw StateRunner.CommandFailure(
                    $"could not restore iOS preferences \"{name}\" on simulator {udid}",
                    imported.Stderr
                );
            }
        }
    }

    /// <summary>Deletes every preference domain of a container through <c>defaults</c>. Upstream's <c>clearIosContainerPreferences</c>.</summary>
    public static async Task ClearIosContainerPreferencesAsync(
        string udid,
        string containerDir,
        string primaryPlistName,
        IStateCommandRunner runner,
        CommandExecOptions options
    )
    {
        if (ResolveSafeIosPrefsDir(containerDir) is not var (prefsDir, _))
        {
            return;
        }

        foreach (var staleName in ListContainerPlists(containerDir, primaryPlistName))
        {
            var plistPath = Path.Combine(prefsDir, staleName);
            if (!IsSafeIosPlistFile(plistPath))
            {
                throw Support.InvalidState($"iOS preference target \"{staleName}\" is not a regular file");
            }

            var deleted = await runner
                .ExecTextAsync("xcrun", ["simctl", "spawn", udid, "defaults", "delete", plistPath], options)
                .ConfigureAwait(false);
            if (deleted.ExitCode != 0 && !MissingDomain().IsMatch(deleted.Stderr))
            {
                throw StateRunner.CommandFailure(
                    $"could not clear stale iOS preferences \"{staleName}\" on simulator {udid}",
                    deleted.Stderr
                );
            }
        }
    }
}
