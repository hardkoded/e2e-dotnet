// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;

namespace DesktopTestbed.E2ETests.Fixtures;

/// <summary>The system clipboard as <c>pbpaste</c> reads it, for a test that checks a session left it alone (upstream's <c>execFileSync('pbpaste')</c>).</summary>
public static class Pasteboard
{
    /// <summary>What the clipboard holds as text. A test compares it, never prints it: it can hold a password.</summary>
    public static string Text()
    {
        var start = new ProcessStartInfo("pbpaste") { RedirectStandardOutput = true, UseShellExecute = false };
        using var process = Process.Start(start) ?? throw new InvalidOperationException("pbpaste did not start");
        var output = process.StandardOutput.ReadToEnd();
        if (!process.WaitForExit(10_000))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("pbpaste did not answer");
        }

        return output;
    }
}
