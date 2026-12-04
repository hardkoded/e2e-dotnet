// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.Electron.Tests.Support;

namespace E2E.Electron.Tests.InstallLock;

/// <summary>
/// Ported from <c>describe('holdInstallLock')</c> in upstream's <c>packages/electron/tests/unit/install-lock.test.ts</c>. Where upstream
/// mocks <c>statSync</c> and fakes the timers, these tests set <c>InstallLock.ModifiedOverride</c> and move a <c>CountingTimeProvider</c>.
/// </summary>
public sealed class HoldInstallLockTests : IDisposable
{
    private readonly List<string> _dirs = [];

    public void Dispose()
    {
        InstallLockHooks.ModifiedOverride = null;
        foreach (var dir in _dirs)
        {
            Directory.Delete(dir, true);
        }
    }

    /// <summary>This host and pid namespace, as a lock names them.</summary>
    private static string Host
    {
        get
        {
            var target = File.Exists("/proc/self/ns/pid") ? new FileInfo("/proc/self/ns/pid").LinkTarget : null;
            return target is null ? Environment.MachineName : $"{Environment.MachineName}/{target}";
        }
    }

    /// <summary>What a lock held by <paramref name="pid"/> on this host holds.</summary>
    private static string HeldBy(int pid) => $"{Host} {pid} other";

    /// <summary>The pid of a process that has exited.</summary>
    private static int ExitedPid()
    {
        using var process = Process.Start(new ProcessStartInfo("node", ["-e", ""]) { UseShellExecute = false })!;
        process.WaitForExit();
        return process.Id;
    }

    /// <summary>Sets the file's times <paramref name="seconds"/> from now.</summary>
    private static void Age(string file, double seconds) =>
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddSeconds(seconds));

    /// <summary>A lock path in a fresh directory.</summary>
    private string TempLock()
    {
        var dir = Path.Combine(Path.GetTempPath(), "e2e-electron-lock-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        _dirs.Add(dir);
        return Path.Combine(dir, ".e2e-install.lock");
    }

    /// <summary>Whether the lock is taken within 300 ms, and how often the wait was announced; <c>Released</c> settles once it was taken and released.</summary>
    private static async Task<(bool Taken, int Waits, Task Released)> TakesAtOnce(string lockPath)
    {
        var taken = false;
        var waits = 0;
        var released = Task.Run(async () =>
        {
            var release = await E2E.Electron.InstallLock.HoldInstallLockAsync(lockPath, () =>
                Interlocked.Increment(ref waits)
            );
            Volatile.Write(ref taken, true);
            release();
        });
        await Task.Delay(300);
        return (Volatile.Read(ref taken), Volatile.Read(ref waits), released);
    }

    /// <summary>A waiter for the lock on a clock the test moves: <c>Taken</c> says whether it holds the lock, <c>Leave</c> ends it once it does.</summary>
    private static (CountingTimeProvider Clock, Func<bool> Taken, Func<Task> Leave) WaiterOnFakeClock(string lockPath)
    {
        var clock = new CountingTimeProvider();
        var taken = false;
        var held = E2E
            .Electron.InstallLock.HoldInstallLockAsync(lockPath, () => { }, CancellationToken.None, clock)
            .ContinueWith(
                release =>
                {
                    Volatile.Write(ref taken, true);
                    return release.Result;
                },
                TaskScheduler.Default
            );
        return (clock, () => Volatile.Read(ref taken), async () => (await held)());
    }

    [Fact]
    public async Task Names_its_holder_in_the_lock_and_removes_it_on_release()
    {
        var lockPath = TempLock();
        var waits = 0;
        var release = await E2E.Electron.InstallLock.HoldInstallLockAsync(lockPath, () => waits++);
        Assert.Equal([Host, Environment.ProcessId.ToString()], File.ReadAllText(lockPath).Split(' ')[..2]);
        release();
        Assert.False(File.Exists(lockPath));
        Assert.Equal(0, waits);
    }

    [Theory]
    [InlineData("a running process")]
    [InlineData("another host")]
    // Windows has no pid 1. Run as root, pid 1 can be signalled, so this checks a running process instead.
    [InlineData("a process of another user")]
    public async Task Waits_for_a_fresh_lock_held_by_a_holder_and_says_so_once(string holder)
    {
        if (holder == "a process of another user" && OperatingSystem.IsWindows())
        {
            return;
        }

        var lockPath = TempLock();
        File.WriteAllText(
            lockPath,
            holder switch
            {
                "a running process" => HeldBy(Environment.ProcessId),
                "another host" => $"elsewhere.example {ExitedPid()} other",
                _ => HeldBy(1),
            }
        );
        var (taken, waits, released) = await TakesAtOnce(lockPath);
        Assert.False(taken);
        Assert.Equal(1, waits);
        File.Delete(lockPath);
        await released;
        Assert.False(File.Exists(lockPath));
    }

    [Fact]
    public async Task Takes_over_at_once_a_lock_whose_holder_exited()
    {
        var lockPath = TempLock();
        File.WriteAllText(lockPath, HeldBy(ExitedPid()));
        var (taken, waits, _) = await TakesAtOnce(lockPath);
        Assert.True(taken);
        Assert.Equal(0, waits);
    }

    [Fact]
    public async Task Takes_over_a_lock_it_has_watched_go_untouched_for_ten_seconds_whoever_it_names()
    {
        var lockPath = TempLock();
        // Another host's holder that died, or a pid another program now has.
        File.WriteAllText(lockPath, HeldBy(Environment.ProcessId));
        var (clock, taken, leave) = WaiterOnFakeClock(lockPath);
        await clock.AdvanceAsync(TimeSpan.FromSeconds(9));
        Assert.False(taken());
        await clock.AdvanceAsync(TimeSpan.FromSeconds(2), taken);
        await WaitFor(taken);
        Assert.True(taken());
        await leave();
    }

    [Fact]
    public async Task Waits_for_a_holder_that_keeps_touching_its_lock_however_old_the_clock_says_the_lock_is()
    {
        var lockPath = TempLock();
        File.WriteAllText(lockPath, HeldBy(Environment.ProcessId));
        // What a waiter reads after the machine slept, or from a host whose clock is behind.
        Age(lockPath, -60);
        var (clock, taken, leave) = WaiterOnFakeClock(lockPath);
        foreach (var seconds in new[] { -50, -40, -30 })
        {
            await clock.AdvanceAsync(TimeSpan.FromSeconds(9));
            Age(lockPath, seconds);
        }

        Assert.False(taken());
        File.Delete(lockPath);
        await clock.AdvanceAsync(TimeSpan.FromMilliseconds(100), taken);
        await WaitFor(taken);
        await leave();
    }

    [Fact]
    public async Task Leaves_a_lock_another_process_created_after_the_waiter_looked()
    {
        var lockPath = TempLock();
        File.WriteAllText(lockPath, HeldBy(ExitedPid()));
        // Between this waiter's look at the lock and its takeover turn, another waiter takes the lock over and holds a fresh one.
        var once = 0;
        InstallLockHooks.ModifiedOverride = target =>
        {
            var stats = ModifiedTicks(target);
            if (Interlocked.Increment(ref once) == 1)
            {
                File.Delete(lockPath);
                File.WriteAllText(lockPath, HeldBy(Environment.ProcessId));
            }

            return stats;
        };
        var (taken, _, released) = await TakesAtOnce(lockPath);
        Assert.False(taken);
        Assert.Equal(HeldBy(Environment.ProcessId), File.ReadAllText(lockPath));
        File.Delete(lockPath);
        await released;
    }

    [Fact]
    public async Task Takes_over_the_takeover_turn_of_a_waiter_that_exited_during_it()
    {
        var lockPath = TempLock();
        File.WriteAllText(lockPath, HeldBy(ExitedPid()));
        File.WriteAllText($"{lockPath}.break", HeldBy(ExitedPid()));
        Assert.True((await TakesAtOnce(lockPath)).Taken);
        Assert.False(File.Exists($"{lockPath}.break"));
    }

    [Fact]
    public async Task Takes_over_a_takeover_turn_it_has_watched_for_ten_seconds_whoever_it_names_and_whatever_the_clock_says()
    {
        var lockPath = TempLock();
        File.WriteAllText(lockPath, HeldBy(ExitedPid()));
        // Left by a waiter on another host, whose clock is an hour ahead.
        File.WriteAllText($"{lockPath}.break", "elsewhere.example 1 other");
        Age($"{lockPath}.break", 3_600);
        var (clock, taken, leave) = WaiterOnFakeClock(lockPath);
        await clock.AdvanceAsync(TimeSpan.FromSeconds(9));
        Assert.False(taken());
        await clock.AdvanceAsync(TimeSpan.FromSeconds(2), taken);
        await WaitFor(taken);
        Assert.True(taken());
        Assert.False(File.Exists($"{lockPath}.break"));
        await leave();
    }

    [Fact]
    public async Task Leaves_a_takeover_turn_another_waiter_began_after_this_one_looked()
    {
        var lockPath = TempLock();
        File.WriteAllText(lockPath, HeldBy(ExitedPid()));
        File.WriteAllText($"{lockPath}.break", HeldBy(ExitedPid()));
        // Between this waiter's look at the turn a dead waiter left and its removal, another waiter removes it and begins its own.
        var calls = 0;
        InstallLockHooks.ModifiedOverride = target =>
        {
            var stats = ModifiedTicks(target);
            if (Interlocked.Increment(ref calls) == 2)
            {
                File.Delete($"{lockPath}.break");
                File.WriteAllText($"{lockPath}.break", HeldBy(Environment.ProcessId));
            }

            return stats;
        };
        var (taken, _, released) = await TakesAtOnce(lockPath);
        Assert.False(taken);
        Assert.Equal(HeldBy(Environment.ProcessId), File.ReadAllText($"{lockPath}.break"));
        File.Delete($"{lockPath}.break");
        await released;
    }

    [Fact]
    public async Task Leaves_the_takeover_turn_of_a_waiter_that_is_in_it()
    {
        var lockPath = TempLock();
        File.WriteAllText(lockPath, HeldBy(ExitedPid()));
        File.WriteAllText($"{lockPath}.break", HeldBy(Environment.ProcessId));
        var (taken, _, released) = await TakesAtOnce(lockPath);
        Assert.False(taken);
        Assert.Equal(HeldBy(Environment.ProcessId), File.ReadAllText($"{lockPath}.break"));
        File.Delete($"{lockPath}.break");
        await released;
    }

    [Fact]
    public async Task Neither_touches_nor_removes_a_lock_a_waiter_took_over_from_it()
    {
        var lockPath = TempLock();
        var clock = new CountingTimeProvider();
        var release = await E2E.Electron.InstallLock.HoldInstallLockAsync(
            lockPath,
            () => { },
            CancellationToken.None,
            clock
        );
        // What a holder stopped past the stale bound finds when it runs again: the lock names the waiter that took it over.
        File.WriteAllText(lockPath, HeldBy(ExitedPid()));
        Age(lockPath, -60);
        clock.Advance(TimeSpan.FromSeconds(3));
        Assert.True(File.GetLastWriteTimeUtc(lockPath) < DateTime.UtcNow.AddSeconds(-50));
        release();
        Assert.True(File.Exists(lockPath));
    }

    [Fact]
    public async Task Keeps_a_held_lock_fresh_so_waiters_never_see_it_go_untouched()
    {
        var lockPath = TempLock();
        var clock = new CountingTimeProvider();
        var release = await E2E.Electron.InstallLock.HoldInstallLockAsync(
            lockPath,
            () => { },
            CancellationToken.None,
            clock
        );
        Age(lockPath, -60);
        // A holder touches its lock several times within the stale bound.
        clock.Advance(TimeSpan.FromSeconds(3));
        Assert.True(File.GetLastWriteTimeUtc(lockPath) > DateTime.UtcNow.AddSeconds(-5));
        release();
        Assert.Equal(0, clock.Live);
    }

    private static long ModifiedTicks(string path)
    {
        var info = new FileInfo(path);
        return info.Exists ? info.LastWriteTimeUtc.Ticks : throw new FileNotFoundException(null, path);
    }

    /// <summary>.NET-only: lets what a timer woke finish, since the waiter's continuation runs on the thread pool.</summary>
    private static async Task WaitFor(Func<bool> condition)
    {
        for (var spin = 0; spin < 500 && !condition(); spin++)
        {
            await Task.Delay(10);
        }
    }
}
