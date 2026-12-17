// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.Bidi.Install;
using E2E.Bidi.Launch;

namespace E2E.Bidi.Tests.LaunchCancel;

/// <summary>Ported from <c>describe.skipIf(process.platform === 'win32')('a launch whose signal has already aborted')</c> in upstream's <c>packages/bidi/tests/unit/launch-cancel.test.ts</c>.</summary>
public sealed class ALaunchWhoseSignalHasAlreadyAbortedTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("e2e-bidi-launch-cancel-").FullName;

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public async Task Fails_with_CANCELLED_and_leaves_no_rejection_unobserved_when_the_browser_it_started_is_killed()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var executable = Path.Combine(_root, "firefox");
        var pidFile = Path.Combine(_root, "pid");
        // A sleep length no other process has, so the stand-in browser is found by its command line even when the launch killed it
        // before it wrote its process id.
        var marker = $"31.{Random.Shared.Next(100000, 999999)}";
        File.WriteAllText(executable, $"#!/bin/sh\necho $$ > \"{pidFile}\"\nexec sleep {marker}\n");
        File.SetUnixFileMode(executable, (UnixFileMode)0b111_101_101);
        var unhandled = new List<Exception>();
        // The event is process-wide, and tests run side by side: a task another test left faulted must not count against this launch.
        void Record(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            if (
                e
                    .Exception.Flatten()
                    .InnerExceptions.Any(inner =>
                        inner.ToString().Contains("E2E.Bidi.Launch", StringComparison.Ordinal)
                        || inner.ToString().Contains(_root, StringComparison.Ordinal)
                    )
            )
            {
                unhandled.Add(e.Exception);
            }
        }
        TaskScheduler.UnobservedTaskException += Record;
        try
        {
            using var cancelled = new CancellationTokenSource();
            await cancelled.CancelAsync();
            var error = await Assert.ThrowsAsync<EngineException>(() =>
                BrowserLauncher.LaunchBrowserAsync(
                    new E2E.Bidi.Launch.LaunchOptions(
                        BrowserName.Firefox,
                        executable,
                        false,
                        [],
                        new Dictionary<string, string?> { ["PATH"] = Environment.GetEnvironmentVariable("PATH") },
                        TimeSpan.FromSeconds(10)
                    ),
                    cancelled.Token
                )
            );
            Assert.Equal("CANCELLED", error.Code);
            // The browser it started is killed.
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (DateTime.UtcNow < deadline && Running(marker))
            {
                await Task.Delay(25);
            }

            Assert.False(Running(marker));
            if (File.Exists(pidFile))
            {
                var pid = int.Parse(File.ReadAllText(pidFile).Trim());
                while (DateTime.UtcNow < deadline && Alive(pid))
                {
                    await Task.Delay(25);
                }

                Assert.False(Alive(pid));
            }

            await Task.Delay(50);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            await Task.Delay(50);
            Assert.Empty(unhandled);
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= Record;
        }
    }

    private static bool Running(string marker)
    {
        using var pgrep = Process.Start(
            new ProcessStartInfo("pgrep")
            {
                ArgumentList = { "-f", $"sleep {marker}" },
                RedirectStandardOutput = true,
                UseShellExecute = false,
            }
        )!;
        _ = pgrep.StandardOutput.ReadToEnd();
        pgrep.WaitForExit();
        return pgrep.ExitCode == 0;
    }

    private static bool Alive(int pid)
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
    }
}
