// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.Bidi.Install;

namespace E2E.Bidi.Tests.InstallDownload;

/// <summary>Ported from <c>describe('install lock')</c> in upstream's <c>packages/bidi/tests/unit/install-download.test.ts</c>.</summary>
public sealed class InstallLockTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("e2e-bidi-download-").FullName;

    public void Dispose() => Directory.Delete(_root, true);

    /// <summary>A fresh cache root for one test. Upstream's <c>cache</c>.</summary>
    private string Cache(string name)
    {
        var dir = Path.Combine(_root, name);
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public async Task Makes_a_second_holder_wait_saying_so_once_until_the_first_releases()
    {
        var lockPath = Path.Combine(Cache("lock"), ".test.lock");
        var release = await InstallLock.HoldInstallLockAsync(lockPath, () => { });
        var waits = 0;
        var acquired = false;
        var second = Task.Run(async () =>
        {
            var releaseSecond = await InstallLock.HoldInstallLockAsync(lockPath, () =>
                Interlocked.Increment(ref waits)
            );
            acquired = true;
            return releaseSecond;
        });
        await Task.Delay(300);
        Assert.False(acquired);
        Assert.Equal(1, Volatile.Read(ref waits));
        release();
        (await second)();
        Assert.Equal(1, Volatile.Read(ref waits));
        Assert.False(File.Exists(lockPath));
    }

    [Fact]
    public async Task Takes_over_a_lock_whose_holder_on_this_host_has_exited()
    {
        var lockPath = Path.Combine(Cache("dead-lock"), ".test.lock");
        var start = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("cmd", ["/c", "exit"])
            : new ProcessStartInfo("sh", ["-c", "true"]);
        start.UseShellExecute = false;
        using var child = Process.Start(start)!;
        var exited = child.Id;
        await child.WaitForExitAsync();
        File.WriteAllText(lockPath, $"{InstallLock.HolderHost()} {exited} dead");
        var release = await InstallLock.HoldInstallLockAsync(lockPath, () => { });
        Assert.Contains(
            Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            File.ReadAllText(lockPath)
        );
        release();
    }

    [Fact]
    public async Task Stops_waiting_when_its_signal_aborts()
    {
        var lockPath = Path.Combine(Cache("abort-lock"), ".test.lock");
        var release = await InstallLock.HoldInstallLockAsync(lockPath, () => { });
        using var controller = new CancellationTokenSource();
        var waiting = InstallLock.HoldInstallLockAsync(lockPath, () => controller.Cancel(), controller.Token);
        var error = await Assert.ThrowsAsync<EngineException>(() => waiting);
        Assert.Equal("CANCELLED", error.Code);
        release();
    }
}
