// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using E2E.Internal;
using E2E.Reports;

namespace E2E;

/// <summary>
/// What a run says about the runner and the machine, shared by <c>run-started</c> and the report so a live reader and the finished document
/// agree (upstream's <c>report/run-context.ts</c>).
/// </summary>
internal static class RunContext
{
    /// <summary>The e2e version running (upstream's <c>runnerInfo</c>).</summary>
    public static ReportRunner RunnerInfo() => new() { Name = "e2e", Version = ModelHttp.PackageVersion() };

    /// <summary>The machine and runtime the run executes on (upstream's <c>machineInfo</c>).</summary>
    public static MachineInfo MachineInfo() =>
        new(OperatingSystemName() + " " + OsRelease(), ArchitectureName(), RuntimeInformation.FrameworkDescription);

    private static string OsRelease()
    {
        var version = Environment.OSVersion.Version;
        return version.Major + "." + version.Minor + "." + Math.Max(0, version.Build);
    }

    private static string OperatingSystemName() => ScreenshotContext.OperatingSystemName();

    // Node's os.arch() spelling.
    private static string ArchitectureName() =>
        RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => "x64",
            Architecture.X86 => "ia32",
            Architecture.Arm64 => "arm64",
            Architecture.Arm => "arm",
            var other => other.ToString().ToLowerInvariant(),
        };
}
