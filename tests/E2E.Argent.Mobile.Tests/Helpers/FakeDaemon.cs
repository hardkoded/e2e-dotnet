// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Globalization;

namespace E2E.Argent.Mobile.Tests;

/// <summary>
/// Ports <c>tests/unit/fake-daemon.ts</c>: a stand-in agent-device daemon of a state directory, started for it as agent-device starts one,
/// and leading its own process group as it does, with a child in that group. With <see cref="When.Now"/> the child starts with it, as a
/// recorder the daemon left does; with <see cref="When.OnSigterm"/> the daemon starts it as it exits on SIGTERM, so no process of the
/// group but the leader ran while the daemon was identified.
/// </summary>
internal sealed class FakeDaemon : IDisposable
{
    public enum When
    {
        Now,
        OnSigterm,
    }

    private readonly string _childFile;

    private FakeDaemon(int pid, string childFile)
    {
        Pid = pid;
        _childFile = childFile;
    }

    public int Pid { get; }

    /// <summary>The pid of the daemon's child, once it started.</summary>
    public async Task<int> ChildAsync()
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (
                File.Exists(_childFile)
                && int.TryParse(File.ReadAllText(_childFile), CultureInfo.InvariantCulture, out var pid)
            )
            {
                return pid;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException("the fake daemon started no child");
    }

    public static async Task<FakeDaemon> StartAsync(string root, When when, string stateDir)
    {
        var script = Path.Combine(root, "agent-device-daemon.cjs");
        var childFile = Path.Combine(root, "child.pid");
        await File.WriteAllTextAsync(
            script,
            $$"""
            const { spawn } = require('node:child_process');
            const fs = require('node:fs');
            const child = () => fs.writeFileSync({{Quote(
                childFile
            )}}, String(spawn(process.execPath, ['-e', 'setInterval(() => {}, 1000)'], { stdio: 'ignore' }).pid));
            if ({{Quote(when == When.Now ? "now" : "on-sigterm")}} === 'now') child();
            else process.on('SIGTERM', () => { child(); process.exit(0); });
            setInterval(() => {}, 1000);
            process.send('ready');
            """
        );

        // Node starts it detached, so it leads its own process group. This launcher preserves its pid before readiness (so a
        // timed-out launch still has something to kill) and prints it once it is up.
        var pidFile = Path.Combine(root, "fake-daemon.pid");
        var launcher =
            "const fs=require('node:fs');const c=require('node:child_process').spawn(process.execPath,[process.argv[1]],{detached:true,stdio:['ignore','ignore','ignore','ipc'],env:{...process.env,AGENT_DEVICE_STATE_DIR:process.argv[2]}});"
            + "if(!c.pid){process.stderr.write('spawn failed\\n');process.exit(1);}"
            + "try{fs.writeFileSync(process.argv[3],String(c.pid));}catch(error){"
            + "try{process.kill(-c.pid,'SIGKILL');}catch{}try{c.kill('SIGKILL');}catch{}"
            + "process.stderr.write(String(error)+'\\n');process.exit(1);}"
            + "c.once('message',()=>{process.stdout.write(String(c.pid));c.disconnect();c.unref();process.exit(0)});";
        var start = new ProcessStartInfo("node") { RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var argument in new[] { "-e", launcher, script, stateDir, pidFile })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        string pidText;
        try
        {
            pidText = await process.StandardOutput.ReadToEndAsync(bound.Token);
            await process.WaitForExitAsync(bound.Token);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    try
                    {
                        await process.WaitForExitAsync(stop.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        throw new TimeoutException("the fake daemon launcher did not exit after being killed");
                    }
                }
            }
            finally
            {
                KillStartedDaemon(pidFile);
            }

            throw new TimeoutException("the fake daemon did not report ready within 30 s");
        }

        try
        {
            return new FakeDaemon(int.Parse(pidText, CultureInfo.InvariantCulture), childFile);
        }
        catch (FormatException)
        {
            KillStartedDaemon(pidFile);
            throw;
        }
    }

    private static string Quote(string text) => System.Text.Json.JsonSerializer.Serialize(text);

    private static void KillStartedDaemon(string pidFile)
    {
        if (!File.Exists(pidFile))
        {
            return;
        }

        try
        {
            if (int.TryParse(File.ReadAllText(pidFile), CultureInfo.InvariantCulture, out var pid))
            {
                // The daemon leads its own process group, so its child (When.Now) goes with it.
                Posix.Kill(-pid, Posix.Sigkill);
                Posix.Kill(pid, Posix.Sigkill);
            }
        }
        catch (IOException)
        {
            return;
        }
    }

    public static bool Running(int pid) => Posix.Exists(pid) && !IsZombie(pid);

    private static bool IsZombie(int pid)
    {
        try
        {
            var stat = File.ReadAllText($"/proc/{pid}/stat");
            return stat[(stat.LastIndexOf(')') + 2)..].StartsWith('Z');
        }
        catch (IOException)
        {
            return false;
        }
    }

    public void Kill()
    {
        Posix.Kill(Pid, Posix.Sigkill);
    }

    /// <summary>Stops the daemon's child if it started: cleanup for a test that failed before reading its pid.</summary>
    public void KillChildIfStarted()
    {
        if (!File.Exists(_childFile))
        {
            return;
        }

        try
        {
            if (int.TryParse(File.ReadAllText(_childFile), CultureInfo.InvariantCulture, out var pid))
            {
                Posix.Kill(pid, Posix.Sigkill);
            }
        }
        catch (IOException)
        {
            return;
        }
    }

    public void Dispose() => Kill();
}
