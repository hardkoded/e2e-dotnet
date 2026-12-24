// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E.Cli;

/// <summary>Upstream's <c>cli/run-output.ts</c>.</summary>
internal static class RunOutput
{
    /// <summary>
    /// After an interrupted command (exit code 130): kills the app process trees still running, waits for the stops in flight
    /// (<see cref="ManagedProcess.StopsSettled"/>), flushes <paramref name="stdout"/> and <paramref name="stderr"/>, then calls
    /// <paramref name="exit"/>. Does nothing for any other exit code.
    /// </summary>
    /// <param name="exitCode">The command's exit code.</param>
    /// <param name="stdout">The command's standard output.</param>
    /// <param name="stderr">The command's standard error.</param>
    /// <param name="exit">Ends the process.</param>
    /// <param name="killManagedProcessGroups">A test seam; <see cref="ManagedProcess.KillManagedProcessGroups"/> by default.</param>
    public static async Task ExitIfStopped(
        int exitCode,
        TextWriter stdout,
        TextWriter stderr,
        Action exit,
        Action? killManagedProcessGroups = null
    )
    {
        if (exitCode != 130)
        {
            return;
        }

        (killManagedProcessGroups ?? ManagedProcess.KillManagedProcessGroups)();
        await ManagedProcess.StopsSettled().ConfigureAwait(false);
        await Task.WhenAll(stdout.FlushAsync(), stderr.FlushAsync()).ConfigureAwait(false);
        exit();
    }
}
