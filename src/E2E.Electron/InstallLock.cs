// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace E2E.Electron;

/// <summary>
/// The lock a process holds while it writes a project's Electron binary, so two never extract into one <c>electron</c> package at once. A
/// file that names its holder. Port of upstream's <c>install-lock.ts</c>. .NET-only holder name: C# has no free functions. This file is
/// also compiled into <c>E2E.Electron.InstallProcess</c>, the process that holds the lock (upstream's <c>install-process.ts</c>), so it
/// uses nothing of the rest of the engine.
/// </summary>
internal static partial class InstallLock
{
    /// <summary>Beside install.js while its dist is incomplete, including after an interrupted extraction. Upstream's <c>INCOMPLETE_INSTALL</c>.</summary>
    public const string IncompleteInstall = ".e2e-install.incomplete";

    private static readonly TimeSpan s_retry = TimeSpan.FromMilliseconds(50);

    /// <summary>How long a waiter watches a lock go untouched before it takes it over, whoever it names. Upstream's <c>STALE_MS</c>.</summary>
    private static readonly TimeSpan s_stale = TimeSpan.FromSeconds(10);

    private static readonly AsyncLocal<Func<string, long>?> s_modified = new();

    /// <summary>
    /// .NET-only test seam: what <c>statSync(path).mtimeMs</c> reads, where a test stands in for another process acting between this
    /// one's look at a lock and its takeover. Flows with the asynchronous call that sets it.
    /// </summary>
    internal static Func<string, long>? ModifiedOverride
    {
        get => s_modified.Value;
        set => s_modified.Value = value;
    }

    /// <summary>Where the lock of the <c>electron</c> package at <paramref name="directory"/> is: beside its <c>install.js</c>, so projects that link to one package share one lock. Upstream's <c>installLockPath</c>.</summary>
    public static string InstallLockPath(string directory) => Path.Combine(directory, ".e2e-install.lock");

    /// <summary>
    /// Waits for the lock at <paramref name="lockPath"/> and returns its release. <paramref name="onWait"/> is called once, when another
    /// process holds it. Upstream's <c>holdInstallLock</c>. <paramref name="timeProvider"/> is .NET-only: the clock the waits and the
    /// heartbeat run on, which a test moves.
    /// </summary>
    public static async Task<Action> HoldInstallLockAsync(
        string lockPath,
        Action onWait,
        CancellationToken cancellationToken = default,
        TimeProvider? timeProvider = null
    )
    {
        timeProvider ??= TimeProvider.System;
        var token = $"{HolderHost()} {Environment.ProcessId} {Guid.NewGuid()}";
        var lockWatch = new Watched("", 0);
        var turn = new Watched("", 0);
        var waited = false;
        for (; ; )
        {
            if (Claim(lockPath, token))
            {
                var heartbeat = timeProvider.CreateTimer(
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
                        File.Delete(lockPath);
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
            await Task.Delay(s_retry, timeProvider, cancellationToken).ConfigureAwait(false);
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
    private static string HolderHost()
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
            var modified = s_modified.Value?.Invoke(lockPath) ?? Modified(lockPath);
            return $"{token} {modified.ToString(CultureInfo.InvariantCulture)}";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    /// <summary>When the file was last written, in ticks; throws when there is none, as <c>statSync</c> does.</summary>
    private static long Modified(string path)
    {
        var info = new FileInfo(path);
        return info.Exists ? info.LastWriteTimeUtc.Ticks : throw new FileNotFoundException(null, path);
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
                File.Delete(breaker);
            }

            return false;
        }

        try
        {
            if (LockState(lockPath) == lockWatch.State)
            {
                File.Delete(lockPath);
            }

            return true;
        }
        finally
        {
            File.Delete(breaker);
        }
    }

    [GeneratedRegex(@"^\d+\z", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex DigitsOnly();

    /// <summary>A lock file as a waiter last saw it, and for how many of its polls in a row it has looked the same. Upstream's <c>Watched</c>.</summary>
    private sealed record Watched(string State, int Polls);
}
