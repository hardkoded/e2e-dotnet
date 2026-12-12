// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;

namespace E2E.Bidi.Launch;

/// <summary>
/// Starts a child process, on POSIX as the leader of a process group of its own. .NET-only: Node's <c>spawn({ detached: true })</c> does
/// that itself, and .NET cannot call <c>setpgid</c> between fork and exec, so the child starts through <c>sh</c>, which runs
/// <c>setsid</c> (or perl's <c>POSIX::setsid</c> where there is none, as on macOS) and executes it in place: the process id stays the child's.
/// </summary>
internal static class Launcher
{
    private const string Wrapper =
        "if command -v setsid >/dev/null 2>&1; then exec setsid \"$@\"; elif command -v perl >/dev/null 2>&1; then exec perl -MPOSIX -e 'setsid(); exec @ARGV or die $!' \"$@\"; else exec \"$@\"; fi";

    /// <summary>Starts <paramref name="info"/>, as the leader of a group of its own when <paramref name="ownGroup"/> and the host is not Windows.</summary>
    public static Process Start(ProcessStartInfo info, bool ownGroup)
    {
        if (ownGroup && !OperatingSystem.IsWindows())
        {
            var wrapped = new ProcessStartInfo("/bin/sh")
            {
                RedirectStandardInput = info.RedirectStandardInput,
                RedirectStandardOutput = info.RedirectStandardOutput,
                RedirectStandardError = info.RedirectStandardError,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            wrapped.ArgumentList.Add("-c");
            wrapped.ArgumentList.Add(Wrapper);
            wrapped.ArgumentList.Add("sh");
            wrapped.ArgumentList.Add(info.FileName);
            foreach (var argument in info.ArgumentList)
            {
                wrapped.ArgumentList.Add(argument);
            }

            foreach (var key in wrapped.Environment.Keys.ToList())
            {
                wrapped.Environment.Remove(key);
            }

            foreach (var (key, value) in info.Environment)
            {
                wrapped.Environment[key] = value;
            }

            info = wrapped;
        }

        return Process.Start(info) ?? throw new InvalidOperationException($"could not start {info.FileName}");
    }
}
