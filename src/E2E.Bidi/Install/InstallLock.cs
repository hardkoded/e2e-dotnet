// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using E2E.Internal;

namespace E2E.Bidi.Install;

/// <summary>
/// The lock a process holds while it installs one pinned browser build into the shared cache, so two processes never download and
/// extract the same build at once. A file that names its holder, kept fresh by a heartbeat and taken over when its holder has exited or
/// stopped touching it. Port of upstream's <c>packages/bidi/src/install/lock.ts</c>, adapted from <c>E2E.Electron</c>'s install lock,
/// which an engine cannot import. .NET-only holder name: C# has no free functions.
/// </summary>
internal static partial class InstallLock
{
    private static readonly TimeSpan s_retry = TimeSpan.FromMilliseconds(50);

    /// <summary>How long a waiter watches a lock go untouched before it takes it over, whoever it names. Upstream's <c>STALE_MS</c>.</summary>
    private static readonly TimeSpan s_stale = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Waits for the lock at <paramref name="lockPath"/> and returns its release. <paramref name="onWait"/> is called once, when another
    /// holder has it. Throws <c>CANCELLED</c> when <paramref name="cancellationToken"/> is cancelled while waiting. Upstream's <c>holdInstallLock</c>.
    /// </summary>
    public static async Task<Action> HoldInstallLockAsync(
        string lockPath,
        Action onWait,
        CancellationToken cancellationToken = default
    )
    {
        var token = $"{HolderHost()} {Environment.ProcessId} {Guid.NewGuid()}";
        var lockWatch = new Watched("", 0);
        var turn = new Watched("", 0);
        var waited = false;
        for (; ; )
        {
            if (Claim(lockPath, token))
            {
                var heartbeat = new Timer(
                    _ =>
                    {
                        if (ReadLock(lockPath) == token)
                        {
                            Touch(lockPath);
                        }
                    },
                    null,
                    s_stale / 4,
                    s_stale / 4
                );
                return () =>
                {
                    heartbeat.Dispose();
                    if (ReadLock(lockPath) == token)
                    {
                        Remove(lockPath);
                    }
                };
            }

            lockWatch = Watch(lockWatch, lockPath);
            turn = Watch(turn, $"{lockPath}.break");
            if (Abandoned(lockWatch) && BreakAbandoned(lockPath, lockWatch, turn))
            {
                continue;
            }

            if (!waited)
            {
                onWait();
            }

            waited = true;
            await Time.Sleep(s_retry, TimeProvider.System, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>What a waiter has seen of the file at <paramref name="file"/> after one more look. Upstream's <c>watch</c>.</summary>
    private static Watched Watch(Watched seen, string file)
    {
        var state = LockState(file);
        return new Watched(state, state == seen.State ? seen.Polls + 1 : 0);
    }

    /// <summary>
    /// True when the file's holder ran on this host and has exited, or the waiter has watched the file go unchanged for the stale bound.
    /// The bound is counted in the waiter's own polls, never read off a clock: a laptop can sleep through a download, and hosts that share a
    /// directory need not agree on the time. Upstream's <c>abandoned</c>.
    /// </summary>
    private static bool Abandoned(Watched seen) =>
        HolderExited(seen.State) || seen.Polls * s_retry.TotalMilliseconds >= s_stale.TotalMilliseconds;

    /// <summary>Whether a create failed because the file exists: <c>EEXIST</c> (17) on Unix, <c>ERROR_FILE_EXISTS</c> (80) or <c>ERROR_ALREADY_EXISTS</c> (183) on Windows. .NET-only: .NET has no <c>error.code</c>.</summary>
    private static bool AlreadyExists(IOException error) => (error.HResult & 0xFFFF) is 17 or 80 or 183;

    /// <summary>Creates <paramref name="lockPath"/> holding <paramref name="token"/>, false when it exists; a lock whose write failed is removed. Upstream's <c>claim</c>.</summary>
    private static bool Claim(string lockPath, string token)
    {
        FileStream stream;
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
        };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        try
        {
            stream = new FileStream(lockPath, options);
        }
        catch (IOException error) when (AlreadyExists(error) || File.Exists(lockPath))
        {
            // Upstream's `EEXIST`: the file was there when the create failed, even if its holder has released it since.
            return false;
        }

        try
        {
            using (stream)
            {
                var bytes = new UTF8Encoding(false).GetBytes(token);
                stream.Write(bytes, 0, bytes.Length);
            }
        }
        catch
        {
            File.Delete(lockPath);
            throw;
        }

        return true;
    }

    /// <summary>This host and, where the system has them, its pid namespace: a container on the same host sees none of the pids outside it. Upstream's <c>holderHost</c>.</summary>
    internal static string HolderHost()
    {
        try
        {
            var target = new FileInfo("/proc/self/ns/pid").LinkTarget;
            return target is null ? Environment.MachineName : $"{Environment.MachineName}/{target}";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Environment.MachineName;
        }
    }

    /// <summary>Removes a file, quietly when it is gone or a waiter has it open. Upstream's <c>rmSync(..., { force: true })</c>.</summary>
    private static void Remove(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Gone already, or held open by a waiter reading it.
            return;
        }
    }

    /// <summary>Marks the lock as held now. Upstream's <c>touch</c>.</summary>
    private static void Touch(string lockPath)
    {
        try
        {
            File.SetLastWriteTimeUtc(lockPath, DateTime.UtcNow);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Released meanwhile.
            return;
        }
    }

    /// <summary>The lock's holder token, null when there is no lock. Upstream's <c>readLock</c>.</summary>
    private static string? ReadLock(string lockPath)
    {
        try
        {
            return File.ReadAllText(lockPath, Encoding.UTF8);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The lock's holder token and when the holder last touched it, empty when there is no lock. Upstream's <c>lockState</c>.</summary>
    private static string LockState(string lockPath)
    {
        try
        {
            var token = ReadLock(lockPath) ?? "";
            var info = new FileInfo(lockPath);
            if (!info.Exists)
            {
                return "";
            }

            return $"{token} {info.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture)}";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    /// <summary>True when the holder a lock names ran on this host and pid namespace and has exited. Upstream's <c>holderExited</c>.</summary>
    private static bool HolderExited(string state)
    {
        var parts = state.Split(' ');
        return parts[0] == HolderHost()
            && parts.Length > 1
            && DigitsOnly().IsMatch(parts[1])
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var pid)
            && !Running(pid);
    }

    /// <summary>True while <paramref name="pid"/> exists, whoever owns it. Upstream's <c>running</c>.</summary>
    private static bool Running(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // The process exists but belongs to another user.
            return true;
        }
    }

    /// <summary>
    /// Removes the lock a waiter found abandoned, false when another waiter is removing one. Waiters take turns through a second file, and
    /// a waiter removes the lock only if it is still the one it watched. A turn lasts microseconds, so one left behind is abandoned by the
    /// lock's own rule. Upstream's <c>breakAbandoned</c>.
    /// </summary>
    private static bool BreakAbandoned(string lockPath, Watched lockWatch, Watched turn)
    {
        var breaker = $"{lockPath}.break";
        if (!Claim(breaker, $"{HolderHost()} {Environment.ProcessId} {Guid.NewGuid()}"))
        {
            if (Abandoned(turn) && LockState(breaker) == turn.State)
            {
                Remove(breaker);
            }

            return false;
        }

        try
        {
            if (LockState(lockPath) == lockWatch.State)
            {
                Remove(lockPath);
            }

            return true;
        }
        finally
        {
            Remove(breaker);
        }
    }

    [GeneratedRegex(@"^\d+\z", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex DigitsOnly();

    /// <summary>A lock file as a waiter last saw it, and for how many of its polls in a row it has looked the same. Upstream's <c>Watched</c>.</summary>
    private sealed record Watched(string State, int Polls);
}
