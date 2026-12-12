// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;

namespace DesktopTestbed.Windows.E2ETests.Fixtures;

/// <summary>The port of upstream's <c>tests-windows/frontmost.ts</c>.</summary>
public static class Frontmost
{
    /// <summary>The testbed app's process name on Windows.</summary>
    public const string TestbedApp = "SignInForm";

    private const string Script =
        "Add-Type -Namespace E2E -Name Front -MemberDefinition '"
        + "[DllImport(\"user32.dll\")] public static extern System.IntPtr GetForegroundWindow();"
        + "[DllImport(\"user32.dll\")] public static extern int GetWindowThreadProcessId(System.IntPtr window, out int pid);"
        + "'; $id = 0; "
        + "[void][E2E.Front]::GetWindowThreadProcessId([E2E.Front]::GetForegroundWindow(), [ref]$id); "
        + "if ($id -ne 0) { (Get-Process -Id $id).ProcessName }";

    /// <summary>The process name of the window in front, from <c>GetForegroundWindow</c>; null when no window is.</summary>
    public static string? Bundle()
    {
        var start = new ProcessStartInfo("powershell.exe")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-Command", Script })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("powershell.exe did not start");
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(30_000))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("powershell.exe did not answer");
        }

        var name = output.GetAwaiter().GetResult().Trim();
        var message = error.GetAwaiter().GetResult();
        // As upstream's `execFileSync`, which throws: a failed read must not pass for "something else is in front".
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"powershell.exe exited with {process.ExitCode}: {message.Trim()}");
        }

        return name.Length == 0 ? null : name;
    }
}
