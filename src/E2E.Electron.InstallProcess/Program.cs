// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

// Runs the `electron` package's `install.js`, named in args[0], while it holds that package's install lock. The writer holds the lock, so a
// run that is killed leaves no unlocked writer behind. `install.js` leaves at once when the binary is in place: the check a process that
// waited needs. Port of upstream's `install-process.ts`; .NET-only: `install.js` is a Node script, so it runs in a `node` child of this
// process, which holds the lock for it.
using System.Diagnostics;
using System.Runtime.InteropServices;
using E2E.Electron;

if (args.Length != 1)
{
    Console.Error.WriteLine("usage: E2E.Electron.InstallProcess <path to the electron package's install.js>");
    return 2;
}

var script = Path.GetFullPath(args[0]);
var directory = Path.GetDirectoryName(script)!;

// .NET-only: unlike upstream, where the process that writes is this one, `install.js` runs in a child that this process must end and reap
// when a cancelled run asks it to stop (SIGTERM), so no half-dead writer is left under the lock. A SIGKILL leaves the writer running.
using var stopped = new CancellationTokenSource();
Process? node = null;
using var stop = OperatingSystem.IsWindows() ? null : PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
    {
        context.Cancel = true;
        stopped.Cancel();
        try
        {
            node?.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // Exited meanwhile.
            node = null;
        }
    });
Action release;
try
{
    release = await InstallLock.HoldInstallLockAsync(
        InstallLock.InstallLockPath(directory),
        () => Console.WriteLine("waiting for another run that is downloading the Electron binary"),
        stopped.Token
    );
}
catch (OperationCanceledException)
{
    // Stopped while waiting for another run's download: nothing was written.
    return 143;
}

var code = 1;
try
{
    // No signal handler: a cancelled run's signal ends this process at once, and its lock is taken over only once it is gone.
    var incomplete = Path.Combine(directory, InstallLock.IncompleteInstall);
    var pathFile = Path.Combine(directory, "path.txt");
    // `install.js` writes `path.txt` last. One left by an earlier download would call this one's binary ready while it is still being written.
    var name = File.Exists(pathFile) ? File.ReadAllText(pathFile).Trim() : "";
    var dist = Path.Combine(directory, "dist");
    if (name.Length == 0 || !File.Exists(Path.Combine(dist, name)))
    {
        // Linked overrides can resolve the destination while install.js is still fetching the archive.
        Directory.CreateDirectory(dist);
        File.WriteAllText(incomplete, "");
        File.Delete(pathFile);
    }

    var info = new ProcessStartInfo("node") { WorkingDirectory = directory, UseShellExecute = false };
    info.ArgumentList.Add(script);
    try
    {
        if (stopped.IsCancellationRequested)
        {
            return 143;
        }

        node = Process.Start(info) ?? throw new InvalidOperationException("node did not start");
        await node.WaitForExitAsync();
        code = node.ExitCode;
    }
    catch (System.ComponentModel.Win32Exception error)
    {
        Console.Error.WriteLine(
            $"node did not start: {error.Message}. The electron package's install.js needs Node.js on the PATH"
        );
    }

    if (code == 0 && File.Exists(pathFile))
    {
        File.Delete(incomplete);
    }
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException)
{
    Console.Error.WriteLine($"could not prepare the Electron distribution: {error.Message}");
}
finally
{
    release();
}

return code;
