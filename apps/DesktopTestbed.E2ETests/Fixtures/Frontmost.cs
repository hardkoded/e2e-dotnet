// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Text.RegularExpressions;

namespace DesktopTestbed.E2ETests.Fixtures;

/// <summary>The port of upstream's <c>tests/frontmost.ts</c>.</summary>
public static partial class Frontmost
{
    /// <summary>The testbed app's bundle id.</summary>
    public const string TestbedApp = "dev.e2e.desktop-testbed.sign-in";

    /// <summary>The bundle id of the app in front, from <c>lsappinfo</c>, which needs no Automation permission; null when none is.</summary>
    public static string? Bundle()
    {
        var front = Run("front").Trim();
        var info = Run("info", "-only", "bundleid", front);
        var match = BundleId().Match(info);
        return match.Success ? match.Groups[1].Value : null;
    }

    private static string Run(params string[] arguments)
    {
        var start = new ProcessStartInfo("lsappinfo") { RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("lsappinfo did not start");
        var output = process.StandardOutput.ReadToEnd();
        if (!process.WaitForExit(10_000))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("lsappinfo did not answer");
        }

        return output;
    }

    [GeneratedRegex("bundleID=\"([^\"]+)\"", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex BundleId();
}
