// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace E2E.Revyl;

/// <summary>
/// The Revyl web sessions a run holds open, one marker file per session under the system temp directory (upstream
/// <c>web/ledger.ts</c>). Revyl sessions carry no tags to find a run's by, but the runner and its workers share one machine:
/// a worker writes a marker before it starts a session and removes it once the session is stopped, so the markers left at the
/// end of the run name the sessions of workers that died.
/// </summary>
internal static partial class RevylLedger
{
    /// <summary>Records that the run is starting <paramref name="sessionId"/> for <paramref name="targetName"/>, before it asks Revyl for the session. Throws when the marker cannot be written.</summary>
    public static async Task RememberAsync(string runId, string targetName, string sessionId)
    {
        var marker = MarkerFor(runId, targetName, sessionId);
        var dir = Path.GetDirectoryName(marker)!;
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        else
        {
            Directory.CreateDirectory(dir);
        }

        await File.WriteAllTextAsync(marker, "").ConfigureAwait(false);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(marker, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    /// <summary>Records that <paramref name="sessionId"/> was stopped; called only after Revyl confirmed it.</summary>
    public static Task ForgetAsync(string runId, string targetName, string sessionId)
    {
        // A run that recorded nothing has no directory, and nothing to forget.
        if (Directory.Exists(DirFor(runId, targetName)))
        {
            File.Delete(MarkerFor(runId, targetName, sessionId));
        }

        return Task.CompletedTask;
    }

    /// <summary>The sessions the run started for <paramref name="targetName"/> and never recorded as stopped. Throws on any read error but a missing directory.</summary>
    public static Task<IReadOnlyList<string>> RememberedAsync(string runId, string targetName)
    {
        var dir = DirFor(runId, targetName);
        IReadOnlyList<string> found = Directory.Exists(dir)
            ?
            [
                .. Directory
                    .EnumerateFiles(dir)
                    .Select(file => Path.GetFileName(file))
                    .Where(name => SessionId().IsMatch(name)),
            ]
            : [];
        return Task.FromResult(found);
    }

    /// <summary>Removes the target's directory and then the run's, each only once empty, so a marker kept for a failed stop survives.</summary>
    public static Task PruneAsync(string runId, string targetName)
    {
        var dir = DirFor(runId, targetName);
        foreach (var empty in new[] { dir, Path.GetDirectoryName(dir)! })
        {
            if (Directory.Exists(empty) && !Directory.EnumerateFileSystemEntries(empty).Any())
            {
                try
                {
                    Directory.Delete(empty);
                }
                catch (IOException) when (Directory.EnumerateFileSystemEntries(empty).Any())
                {
                    // A marker arrived meanwhile: keep the directory.
                    break;
                }
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>The run's markers for one target: a path built from ids, never trusted as one.</summary>
    internal static string DirFor(string runId, string targetName)
    {
        var run = NotIdCharacter().Replace(runId, "_");
        var target = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(targetName))).ToLowerInvariant()[..16];
        return Path.Combine(Path.GetTempPath(), "e2e-revyl", run, target);
    }

    /// <summary>The marker of one session; an id the provider would not pick is refused rather than written.</summary>
    private static string MarkerFor(string runId, string targetName, string sessionId) =>
        SessionId().IsMatch(sessionId)
            ? Path.Combine(DirFor(runId, targetName), sessionId)
            : throw new InvalidOperationException($"session id \"{sessionId}\" is not one the provider picks");

    /// <summary>A session id as a file name: the UUID the provider picks, never anything that could leave the run's directory.</summary>
    [GeneratedRegex(@"\A[A-Za-z0-9-]{1,128}\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SessionId();

    [GeneratedRegex("[^A-Za-z0-9_-]", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NotIdCharacter();
}
