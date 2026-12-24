// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.Support;
using E2E.Engine;
using static E2E.Electron.Tests.IntegrationLaunch.LaunchTestHelpers;

namespace E2E.Electron.Tests.LaunchExit;

/// <summary>
/// Ported from the tests outside any <c>describe</c> in upstream's <c>packages/electron/tests/unit/launch-exit.test.ts</c>. Upstream mocks
/// <c>spawn</c> and its clock; the port starts a shell script in the binary's place, whose helper holds stderr open outside the app's
/// process group for as long as upstream's stream stays open.
/// </summary>
public sealed class LaunchExitTests
{
    [TheoryOnLinux]
    [InlineData(3_000, "0.25", "license failure", @"exit code 3[\s\S]*license failure\z")]
    [InlineData(
        3_000,
        "3",
        "1\n2\n3\n4\n5\n6\n7\n8\n9\n10\nlicense failure",
        @"exit code 3[\s\S]*:\n1\n2\n3\n4\n5\n6\n7\n8\n9\n10\n\(unfinished last line of 15 characters not shown\)\z"
    )]
    [InlineData(
        400,
        "3",
        "license failure",
        @"exit code 3[\s\S]*:\n\(unfinished last line of 15 characters not shown\)\z"
    )]
    public async Task Reports_an_early_exit_when_stderr_closes_after_closeAfterMs_ms_with_a_timeoutMs_ms_launch_budget(
        int timeoutMs,
        string holdSeconds,
        string written,
        string message
    )
    {
        var directory = Path.Combine(Path.GetTempPath(), "e2e-electron-exit-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "written"), written);
            var executable = Path.Combine(directory, "electron");
            // The helper leaves the app's process group before the app exits, or the group's kill would take it too.
            File.WriteAllText(
                executable,
                $"#!/bin/sh\ncd '{directory}'\ncat written >&2\nsetsid sh -c ': > held; exec sleep {holdSeconds}' &\n"
                    + "while [ ! -f held ]; do sleep 0.01; done\nexit 3\n"
            );
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(executable, (UnixFileMode)0b111_101_101);
            }

            var app = new AppProcess(
                ElectronOptionsResolver.Resolve(null),
                new E2E.Electron.Windows(),
                new DialogRouter()
            );
            var setup = new LaunchSetup(
                executable,
                directory,
                new EngineAppInfo(),
                new Dictionary<string, string?> { ["PATH"] = Environment.GetEnvironmentVariable("PATH") },
                Path.Combine(directory, "data"),
                new EngineAttemptContext
                {
                    AttemptId = "attempt",
                    ArtifactsDir = Path.Combine(directory, "artifacts"),
                    ResolveSecret = (_, _) => throw new InvalidOperationException("no secrets in these tests"),
                    AppLog = _ => { },
                    Navigation = _ => { },
                    Environment = _ => { },
                }
            );

            var failure = await FailureOfAsync(() =>
                app.LaunchAsync(setup, Operation(TimeSpan.FromMilliseconds(timeoutMs)))
            );

            Assert.Equal("INVALID_STATE", Assert.IsAssignableFrom<E2EException>(failure).Code);
            Assert.Matches(message, failure!.Message);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
