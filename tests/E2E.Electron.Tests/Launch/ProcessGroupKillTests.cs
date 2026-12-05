// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Tests.Launch;

/// <summary>.NET-only (no upstream <c>it</c>): the kill takes the app's process group, as upstream's <c>process.kill(-pid, 'SIGKILL')</c> does.</summary>
public sealed class ProcessGroupKillTests
{
    [Fact]
    public async Task Kills_a_helper_that_outlives_the_main_process()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var dir = Directory.CreateTempSubdirectory("e2e-group-kill");
        try
        {
            var pidFile = Path.Combine(dir.FullName, "helper.pid");
            var script = Path.Combine(dir.FullName, "app.sh");
            // A helper that is reparented when the main process exits at once.
            await File.WriteAllTextAsync(
                script,
                $"#!/bin/sh\nsleep 300 </dev/null >/dev/null 2>&1 &\necho $! > '{pidFile}'\nexit 0\n"
            );
            File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

            var process = new ElectronProcess(
                new LaunchCommand(
                    script,
                    [],
                    dir.FullName,
                    new Dictionary<string, string> { ["PATH"] = Environment.GetEnvironmentVariable("PATH") ?? "/bin" }
                )
            );
            await process.Exited.WaitAsync(TimeSpan.FromSeconds(30));

            var helper = int.Parse((await File.ReadAllTextAsync(pidFile)).Trim());
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (DateTime.UtcNow < deadline && IsRunning(helper))
            {
                await Task.Delay(50);
            }

            Assert.False(IsRunning(helper));
        }
        finally
        {
            dir.Delete(true);
        }
    }

    private static bool IsRunning(int pid)
    {
        // A killed process that nobody reaped is a zombie: its state in /proc is Z, which is not running.
        var stat = $"/proc/{pid}/stat";
        if (File.Exists(stat))
        {
            var text = File.ReadAllText(stat);
            return text[(text.LastIndexOf(')') + 2)..][0] != 'Z';
        }

        try
        {
            using var other = System.Diagnostics.Process.GetProcessById(pid);
            return !other.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
