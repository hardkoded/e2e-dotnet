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
/// profile would stay behind. The watchdog is a Node process (<c>watchdog.mjs</c>, upstream's <c>watch</c>) that holds a pipe from the
/// worker on its stdin. When the pipe closes without a word, the worker is gone: it kills the browser's process group and removes the
/// profile. Port of upstream's <c>packages/bidi/src/launch/watchdog.ts</c> (<c>startWatchdog</c>). .NET-only: with no <c>node</c> on the
/// path there is no watchdog, and only the worker's own exit hook ends the browser.
/// </summary>
internal sealed class Watchdog : IWatchdog
{
    /// <summary>Said by the worker once it closed the browser and removed the profile: nothing is left to do.</summary>
    private const string Released = "released";

    /// <summary>Said by the worker when the browser exited on its own: its process id may name another process later, so only the profile is left to remove.</summary>
    private const string ExitedWord = "exited";

    private readonly Process _child;

    private Watchdog(Process child) => _child = child;

    /// <summary>Starts the watchdog of the browser at <paramref name="pid"/>, whose profile is <paramref name="profile"/>. Upstream's <c>startWatchdog</c>; null when there is no <c>node</c> to run it.</summary>
    public static Watchdog? Start(int pid, string profile) =>
        Spawn(pid, profile) is { } child ? new Watchdog(child) : null;

    /// <summary>
    /// Spawns the watchdog process and returns it, its stdin the pipe the worker holds. .NET-only: <see cref="Start"/> wraps it, and a test
    /// closes that pipe without a word to stand for a worker killed outright.
    /// </summary>
    internal static Process? Spawn(int pid, string profile)
    {
        if (MapperProcess.FindNode() is not { } node)
        {
            return null;
        }

        var info = new ProcessStartInfo(node)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        info.ArgumentList.Add(MapperProcess.ScriptPath("watchdog.mjs"));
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
