// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;
using E2E.Desktop.Win;

namespace E2E.Desktop.Tests.WindowsDriver;

/// <summary>Ported from the <c>tests</c> module of <c>crates/e2e-desktop-napi/src/win/launch.rs</c>.</summary>
[SupportedOSPlatform("windows")]
public sealed class LaunchTests
{
    [WindowsOnlyFact]
    public void Quotes_an_argument_the_way_the_c_runtime_reads_it_back()
    {
        Assert.Equal("plain", Win.Launch.Quote("plain"));
        Assert.Equal("\"\"", Win.Launch.Quote(""));
        Assert.Equal("\"two words\"", Win.Launch.Quote("two words"));
        Assert.Equal("\"say \\\"hi\\\"\"", Win.Launch.Quote("say \"hi\""));
        Assert.Equal("\"C:\\dir with space\\\\\"", Win.Launch.Quote("C:\\dir with space\\"));
        Assert.Equal(
            "\"C:\\Program Files\\App\\app.exe\" --flag \"a b\"",
            Win.Launch.CommandLine("C:\\Program Files\\App\\app.exe", ["--flag", "a b"])
        );
    }

    [WindowsOnlyFact]
    public void Writes_one_entry_per_name_and_the_token()
    {
        var block = Win.Launch.EnvironmentBlock(
            [new("Path", "C:\\x"), new("PATH", "C:\\y"), new("e2e_desktop_launch", "old")],
            "new"
        );
        Assert.Equal("E2E_DESKTOP_LAUNCH=new\0Path=C:\\x\0\0", block);
    }

    [WindowsOnlyFact]
    public void Refuses_an_entry_that_would_end_early_or_split()
    {
        foreach (var (name, value) in new[] { ("A\0B", "x"), ("A=B", "x"), ("A", "x\0B=y"), ("A", "x\0\0") })
        {
            var refused = Assert.Throws<Failure>(() => Win.Launch.EnvironmentBlock([new(name, value)], "token"));
            Assert.Equal(Codes.InvalidArgs, refused.Code);
        }
    }
}
