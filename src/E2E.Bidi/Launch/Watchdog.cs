// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.Bidi.Install;

namespace E2E.Bidi.Launch;

/// <summary>What the worker tells the watchdog of one browser. Upstream's <c>Watchdog</c> interface.</summary>
internal interface IWatchdog
{
    /// <summary>The browser exited on its own; the watchdog no longer kills its process id. Upstream's <c>exited</c>.</summary>
    void Exited();

    /// <summary>The worker closed the browser and removed its profile; the watchdog exits. Upstream's <c>release</c>.</summary>
    void Release();
}

/// <summary>
/// Ends a browser its worker can no longer end. The browser leads a process group of its own and is driven over a debugging port, so
/// nothing ties its life to the worker's: a worker the runner kills with SIGKILL runs no exit hook, and the browser, its helpers, and its
/// profile would stay behind. The watchdog is a shell script (<c>watchdog.sh</c>, upstream's <c>watch</c>; <c>watchdog.ps1</c> on Windows) that holds
/// a pipe from the worker on its stdin. When the pipe closes without a word, the worker is gone: it kills the browser's process group and removes the
/// profile. Port of upstream's <c>packages/bidi/src/launch/watchdog.ts</c> (<c>startWatchdog</c>). .NET-only: the script needs no Node, only the
/// host's shell, so every launch has a watchdog.
/// </summary>
internal sealed class Watchdog : IWatchdog
{
    /// <summary>Said by the worker once it closed the browser and removed the profile: nothing is left to do.</summary>
    private const string Released = "released";

    /// <summary>Said by the worker when the browser exited on its own: its process id may name another process later, so only the profile is left to remove.</summary>
    private const string ExitedWord = "exited";

    private readonly Process _child;

    private Watchdog(Process child) => _child = child;

    /// <summary>Starts the watchdog of the browser at <paramref name="pid"/>, whose profile is <paramref name="profile"/>. Upstream's <c>startWatchdog</c>; null when the script cannot start.</summary>
    public static Watchdog? Start(int pid, string profile) =>
        Spawn(pid, profile) is { } child ? new Watchdog(child) : null;

    /// <summary>
    /// Spawns the watchdog process and returns it, its stdin the pipe the worker holds. .NET-only: <see cref="Start"/> wraps it, and a test
    /// closes that pipe without a word to stand for a worker killed outright.
    /// </summary>
    internal static Process? Spawn(int pid, string profile)
    {
        var windows = OperatingSystem.IsWindows();
        var info = new ProcessStartInfo(windows ? "powershell.exe" : "/bin/sh")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        if (windows)
        {
            foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File" })
            {
                info.ArgumentList.Add(argument);
            }
        }

        info.ArgumentList.Add(MapperProcess.ScriptPath(windows ? "watchdog.ps1" : "watchdog.sh"));
        info.ArgumentList.Add(pid.ToString(System.Globalization.CultureInfo.InvariantCulture));
        info.ArgumentList.Add(profile);
        try
        {
            // A group of its own on POSIX, so a runner that kills the worker's group does not take the watchdog with it.
            var child = Launcher.Start(info, ownGroup: true);
            child.OutputDataReceived += static (_, _) => { };
            child.ErrorDataReceived += static (_, _) => { };
            child.BeginOutputReadLine();
            child.BeginErrorReadLine();
            return child;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public void Exited() => Say(ExitedWord);

    /// <inheritdoc />
    public void Release()
    {
        Say(Released);
        try
        {
            _child.StandardInput.Close();
        }
        catch (Exception e) when (e is IOException or InvalidOperationException)
        {
            // Gone already.
            Debug.WriteLine(e.Message);
        }
    }

    private void Say(string word)
    {
        try
        {
            _child.StandardInput.Write($"{word}\n");
            _child.StandardInput.Flush();
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or ObjectDisposedException)
        {
            // The watchdog is gone.
            Debug.WriteLine(e.Message);
        }
    }
}
