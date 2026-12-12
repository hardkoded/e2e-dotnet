// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;
using E2E.Desktop.Win;

namespace E2E.Desktop.Tests.WindowsDriver;

/// <summary>Ported from the <c>tests</c> module of <c>crates/e2e-desktop-napi/src/win/process.rs</c>.</summary>
[SupportedOSPlatform("windows")]
public sealed class ProcessTests
{
    [WindowsOnlyFact]
    public void Reads_the_parent_a_process_records_for_itself()
    {
        var start = new System.Diagnostics.ProcessStartInfo("cmd.exe") { CreateNoWindow = true };
        foreach (var argument in new[] { "/d", "/c", "ping -n 3 127.0.0.1 >nul" })
        {
            start.ArgumentList.Add(argument);
        }

        using var child = System.Diagnostics.Process.Start(start)!;
        int? parent;
        try
        {
            using var process = ProcessHandle.Open(child.Id, ProcessInfo.QueryLimitedInformation);
            Assert.NotNull(process);
            parent = process.Parent();
        }
        finally
        {
            child.Kill(entireProcessTree: true);
            Assert.True(child.WaitForExit(TimeSpan.FromSeconds(10)));
        }

        Assert.Equal(Environment.ProcessId, parent);
    }

    [WindowsOnlyFact]
    public void Reads_an_environment_block_up_to_its_empty_entry()
    {
        Assert.Equal(["A=1", "Path=C:\\x"], ProcessInfo.ParseEnvironment("A=1\0Path=C:\\x\0\0junk\0"));
        Assert.Empty(ProcessInfo.ParseEnvironment("\0\0"));
    }

    [WindowsOnlyFact]
    public void Matches_a_token_by_its_name_in_any_case_and_its_value_exactly()
    {
        Assert.True(ProcessInfo.SameEntry("e2e_desktop_launch=abc", "E2E_DESKTOP_LAUNCH=abc"));
        Assert.False(ProcessInfo.SameEntry("E2E_DESKTOP_LAUNCH=abcd", "E2E_DESKTOP_LAUNCH=abc"));
        Assert.False(ProcessInfo.SameEntry("E2E_DESKTOP_LAUNCH=ABC", "E2E_DESKTOP_LAUNCH=abc"));
        Assert.False(ProcessInfo.SameEntry("=C:=C:\\", "E2E_DESKTOP_LAUNCH=abc"));
    }

    [WindowsOnlyFact]
    public void Counts_a_start_time_from_the_unix_epoch()
    {
        // 2026-01-01T00:00:00Z.
        var ticks = (1_767_225_600UL + 11_644_473_600UL) * 10_000_000UL;
        var time = new FileTime { Low = unchecked((uint)ticks), High = (uint)(ticks >> 32) };
        Assert.Equal(1_767_225_600_000_000L, ProcessInfo.FiletimeMicros(time));
    }
}
