// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.Bidi.Launch;

namespace E2E.Bidi.Tests.Watchdog;

/// <summary>
/// Ported from <c>describe.skipIf(process.platform === 'win32')('the browser watchdog')</c> in upstream's
/// <c>packages/bidi/tests/unit/watchdog.test.ts</c>. Upstream starts a stand-in worker process and kills it with SIGKILL; here the test is the
/// worker, and a worker killed outright is the watchdog's pipe closing without a word, which is all the watchdog sees of it.
/// </summary>
public sealed class TheBrowserWatchdogTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("e2e-bidi-watchdog-").FullName;
    private readonly List<int> _spawned = [];

    public void Dispose()
    {
        foreach (var pid in _spawned)
        {
            _ = Kill(-pid, 9);
        }

        Directory.Delete(_root, true);
    }

    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "kill", SetLastError = true)]
    private static extern int Kill(int pid, int signal);

    private static bool Alive(int pid)
    {
        if (OperatingSystem.IsLinux())
        {
            // A killed process nobody reaped is a zombie, which is not alive.
            try
            {
                var stat = File.ReadAllText($"/proc/{pid}/stat");
                return stat[(stat.LastIndexOf(')') + 2)..][0] != 'Z';
            }
            catch (IOException)
            {
                return false;
            }
        }

        return Kill(pid, 0) == 0;
    }

    private string ProfileDir(string name)
    {
        var dir = Path.Combine(_root, name);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "Local State"), "{}");
        return dir;
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "the condition did not hold within 10s");
            await Task.Delay(50);
        }
    }

    /// <summary>
    /// A stand-in browser leading a process group of its own with a helper in it, and that browser's watchdog. Upstream's <c>worker</c>,
    /// which is a stand-in worker process starting both.
    /// </summary>
    private async Task<(Process Watchdog, int Browser, int Helper)> Worker(
        string profile,
        string browserCommand = "sleep 300 & echo $!; wait"
    )
    {
        // The browser's process group: the stand-in browser starts through the same launcher the engine's browsers do.
        using var browser = Launcher.Start(
            new ProcessStartInfo("/bin/sh")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                ArgumentList = { "-c", browserCommand },
            },
            ownGroup: true
        );
        _spawned.Add(browser.Id);
        var helper = int.Parse((await browser.StandardOutput.ReadLineAsync())!.Trim());
        var watchdog = E2E.Bidi.Launch.Watchdog.Spawn(browser.Id, profile)
            ?? throw new InvalidOperationException("no watchdog: the script did not start");
        return (watchdog, browser.Id, helper);
    }

    [Fact]
    public async Task Kills_the_browser_and_its_helpers_and_removes_the_profile_once_the_worker_is_killed_outright()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var profile = ProfileDir("killed");
        var (watchdog, browser, helper) = await Worker(profile);
        using var _ = watchdog;
        Assert.True(Alive(browser));
        watchdog.StandardInput.Close();
        await WaitFor(() => !Alive(browser) && !Alive(helper) && !Directory.Exists(profile));
    }

    [Fact]
    public async Task Kills_the_helpers_an_exited_browser_left_in_its_group_and_removes_the_profile()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var profile = ProfileDir("exited");
        // The stand-in browser starts a helper in its group and exits at once, before the worker can say so.
        var (watchdog, browser, helper) = await Worker(profile, "sleep 300 & echo $!; exit 0");
        using var _ = watchdog;
        await WaitFor(() => !Alive(browser));
        Assert.True(Alive(helper));
        watchdog.StandardInput.Close();
        await WaitFor(() => !Alive(helper) && !Directory.Exists(profile));
    }

    [Fact]
    public async Task Leaves_everything_alone_once_the_worker_released_it()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var profile = ProfileDir("released");
        var (watchdog, browser, _) = await Worker(profile);
        using var __ = watchdog;
        await watchdog.StandardInput.WriteAsync("released\n");
        watchdog.StandardInput.Close();
        await WaitFor(() => watchdog.HasExited);
        await Task.Delay(500);
        Assert.True(Alive(browser));
        Assert.True(Directory.Exists(profile));
    }
}
