// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;

namespace E2E.Argent.Mobile;

/// <summary>
/// What <see cref="LeaseTeardown"/> reads of the machine's processes and signals it sends: <c>/proc</c> on Linux, <c>ps</c> elsewhere.
/// .NET-only: upstream's <c>teardown.ts</c> reads <c>/proc</c> and the real <c>process.kill</c> directly, and its tests replace the
/// reads by mocking <c>node:fs/promises</c> and <c>process.platform</c>. A test derives from this class to do the same.
/// </summary>
internal class ProcessTable
{
    public static ProcessTable Default { get; } = new();

    /// <summary>Whether process facts come from <c>/proc</c> (upstream's <c>process.platform === 'linux'</c>).</summary>
    public virtual bool IsLinux => OperatingSystem.IsLinux();

    /// <summary>The text of a file, such as <c>/proc/1/stat</c>. Throws when it does not exist.</summary>
    public virtual string ReadText(string path) => File.ReadAllText(path);

    /// <summary>The entries of <c>/proc</c>.</summary>
    public virtual IEnumerable<string> ProcEntries() =>
        Directory.EnumerateFileSystemEntries("/proc").Select(static entry => Path.GetFileName(entry));

    /// <summary>Sends a signal to a process, or to the group <c>-pid</c>. False when it could not be sent.</summary>
    public virtual bool Signal(int pid, int signal) => Posix.Kill(pid, signal);

    /// <summary>Whether <paramref name="pid"/> exists, whoever owns it.</summary>
    public virtual bool Exists(int pid) => Posix.Exists(pid);

    /// <summary>Runs <c>ps</c> in the C locale and returns what it printed. Throws when it fails.</summary>
    public virtual async Task<string> PsAsync(IEnumerable<string> arguments, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo("ps")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["LC_ALL"] = "C";
        using var process = Process.Start(start) ?? throw new InvalidOperationException("ps did not start");
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        await error.ConfigureAwait(false);
        return process.ExitCode == 0
            ? await output.ConfigureAwait(false)
            : throw new InvalidOperationException($"ps exited with {process.ExitCode}");
    }
}
