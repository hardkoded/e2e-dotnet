// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace E2E.Argent.Mobile;

/// <summary>
/// The lock a process holds while it publishes agent-device's runner into the shared cache, so two processes never replace it at once.
/// A file that names its holder, kept fresh by a heartbeat and taken over when its holder has exited or stopped touching it
/// (upstream's <c>lock.ts</c>; <c>holdLock</c> is <see cref="HoldAsync"/>).
/// </summary>
internal static partial class CacheLock
{
    private static readonly TimeSpan Retry = TimeSpan.FromMilliseconds(50);

    /// <summary>How long a waiter watches a lock go untouched before it takes it over, whoever it names.</summary>
    private static readonly TimeSpan Stale = TimeSpan.FromSeconds(10);

    /// <summary>A lock file as a waiter last saw it, and for how many of its polls in a row it has looked the same.</summary>
    private sealed record Watched(string State, int Polls);

    /// <summary>Waits for the lock at <paramref name="lockPath"/> and returns its release.</summary>
    public static async Task<IDisposable> HoldAsync(string lockPath, CancellationToken cancellationToken = default)
    {
        var token = $"{HolderHost()} {Environment.ProcessId} {Guid.NewGuid()}";
        var lockSeen = new Watched("", 0);
        var turn = new Watched("", 0);
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Claim(lockPath, token))
            {
                return new Held(lockPath, token);
            }

            lockSeen = Watch(lockSeen, lockPath);
            turn = Watch(turn, $"{lockPath}.break");
            if (Abandoned(lockSeen) && BreakAbandoned(lockPath, lockSeen, turn))
            {
                continue;
            }

            await Task.Delay(Retry, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>What a waiter has seen of the file at <paramref name="file"/> after one more look.</summary>
    private static Watched Watch(Watched seen, string file)
    {
        var state = LockState(file);
        return new Watched(state, state == seen.State ? seen.Polls + 1 : 0);
    }

    /// <summary>
    /// True when the file's holder ran on this host and has exited, or the waiter has watched the file go unchanged for the stale
    /// bound. The bound is counted in the waiter's own polls, never read off a clock: a laptop can sleep through a download, and
    /// hosts that share a directory need not agree on the time.
    /// </summary>
    private static bool Abandoned(Watched seen) => HolderExited(seen.State) || seen.Polls * Retry >= Stale;

    /// <summary>Creates <paramref name="lockPath"/> holding <paramref name="token"/>, false when it exists; a lock whose write failed is removed.</summary>
    private static bool Claim(string lockPath, string token)
    {
        FileStream stream;
        try
        {
            stream = new FileStream(
                lockPath,
                new FileStreamOptions
                {
                    Mode = FileMode.CreateNew,
                    Access = FileAccess.Write,
                    Share = FileShare.ReadWrite,
                    UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
                }
            );
        }
        catch (IOException) when (File.Exists(lockPath))
        {
            return false;
        }

        try
        {
            using (stream)
            {
                var bytes = System.Text.Encoding.UTF8.GetBytes(token);
                stream.Write(bytes, 0, bytes.Length);
            }
        }
        catch
        {
            TryDelete(lockPath);
            throw;
        }

        return true;
    }

    /// <summary>This host and, where the system has them, its pid namespace: a container on the same host sees none of the pids outside it.</summary>
    private static string HolderHost()
    {
        try
        {
            return $"{Dns.GetHostName()}/{File.ResolveLinkTarget("/proc/self/ns/pid", returnFinalTarget: false)?.FullName ?? throw new IOException()}";
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            return Dns.GetHostName();
        }
    }

    /// <summary>The lock's holder token, null when there is no lock.</summary>
    private static string? ReadLock(string lockPath)
    {
        try
        {
            return File.ReadAllText(lockPath);
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The lock's holder token and when the holder last touched it, empty when there is no lock.</summary>
    private static string LockState(string lockPath)
    {
        try
        {
            return $"{ReadLock(lockPath) ?? ""} {new DateTimeOffset(File.GetLastWriteTimeUtc(lockPath)).ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture)}";
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    /// <summary>True when the holder a lock names ran on this host and pid namespace and has exited.</summary>
    private static bool HolderExited(string state)
    {
        var parts = state.Split(' ');
        if (parts.Length < 2)
        {
            return false;
        }

        var host = parts[0];
        var pid = parts[1];
        return host == HolderHost()
            && PidPattern().IsMatch(pid)
            && int.TryParse(pid, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && !Posix.Exists(number);
    }

    /// <summary>
    /// Removes the lock a waiter found abandoned, false when another waiter is removing one. Waiters take turns through a second file,
    /// and a waiter removes the lock only if it is still the one it watched. A turn lasts microseconds, so one left behind is abandoned
    /// by the lock's own rule.
    /// </summary>
    private static bool BreakAbandoned(string lockPath, Watched lockSeen, Watched turn)
    {
        var breaker = $"{lockPath}.break";
        if (!Claim(breaker, $"{HolderHost()} {Environment.ProcessId} {Guid.NewGuid()}"))
        {
            if (Abandoned(turn) && LockState(breaker) == turn.State)
            {
                TryDelete(breaker);
            }

            return false;
        }

        try
        {
            if (LockState(lockPath) == lockSeen.State)
            {
                TryDelete(lockPath);
            }

            return true;
        }
        finally
        {
            TryDelete(breaker);
        }
    }

    [SlopwatchSuppress(
        "SW003",
        "Best-effort cleanup or probe: a failure of it is secondary to the caller's own outcome"
    )]
    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            // Gone meanwhile, or not ours to remove.
            System.Diagnostics.Debug.WriteLine(cause.Message);
        }
    }

    /// <summary>The held lock: a heartbeat keeps it fresh until it is disposed, which removes it if it is still ours.</summary>
    private sealed class Held : IDisposable
    {
        private readonly string _path;
        private readonly string _token;
        private readonly Timer _heartbeat;

        [SlopwatchSuppress(
            "SW003",
            "Best-effort cleanup or probe: a failure of it is secondary to the caller's own outcome"
        )]
        public Held(string path, string token)
        {
            _path = path;
            _token = token;
            _heartbeat = new Timer(
                _ =>
                {
                    if (ReadLock(_path) != _token)
                    {
                        return;
                    }

                    try
                    {
                        File.SetLastWriteTimeUtc(_path, DateTime.UtcNow);
                    }
                    catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
                    {
                        // Released meanwhile.
                        System.Diagnostics.Debug.WriteLine(cause.Message);
                    }
                },
                null,
                Stale / 4,
                Stale / 4
            );
        }

        public void Dispose()
        {
            _heartbeat.Dispose();
            if (ReadLock(_path) == _token)
            {
                TryDelete(_path);
            }
        }
    }

    [GeneratedRegex(@"^\d+\z", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PidPattern();
}
