// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.Tests.ManagedProcess;

namespace E2E.Tests.ConsoleLock;

/// <summary>.NET-only: the console locks of the runtime, which Node has none of.</summary>
public sealed class ConsoleLockTests
{
    [Fact]
    public async Task A_stray_warning_does_not_deadlock_against_a_change_of_the_console_encoding()
    {
        var start = new ProcessStartInfo(AppProgram.Executable)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add("warn-while-encoding");
        using var process = Process.Start(start)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var errors = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);

            Assert.Equal("done", (await output).Trim());
            Assert.Contains("e2e: [warning] a warning", await errors);
            Assert.Equal(0, process.ExitCode);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
    }
}
