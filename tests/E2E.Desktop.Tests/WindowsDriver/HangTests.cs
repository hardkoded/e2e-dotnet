// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;
using E2E.Desktop.Win;

namespace E2E.Desktop.Tests.WindowsDriver;

/// <summary>Ported from the <c>tests</c> module of <c>crates/e2e-desktop-napi/src/win/hang.rs</c>.</summary>
[SupportedOSPlatform("windows")]
public sealed class HangTests
{
    [WindowsOnlyFact]
    public void Makes_no_second_call_while_the_first_still_runs()
    {
        using var release = new ManualResetEventSlim();
        var first = Hang.Bounded(Kind.Capture, -1, TimeSpan.FromMilliseconds(20), () =>
            release.Wait(TimeSpan.FromSeconds(30))
        );
        Assert.IsType<Bounded<bool>.TimedOut>(first);
        Assert.IsType<Bounded<int>.Busy>(Hang.Bounded(Kind.Capture, -1, TimeSpan.FromMilliseconds(20), () => 0));
        // Another key, or another kind, is not held.
        Assert.Equal(new Bounded<int>.Done(7), Hang.Bounded(Kind.Capture, -2, TimeSpan.FromSeconds(5), () => 7));
        Assert.Equal(new Bounded<int>.Done(8), Hang.Bounded(Kind.Focus, -1, TimeSpan.FromSeconds(5), () => 8));
        release.Set();
        // Once the first call ends, its key is free again.
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (Hang.Bounded(Kind.Capture, -1, TimeSpan.FromSeconds(5), () => 9) is not Bounded<int>.Done { Answer: 9 })
        {
            Assert.True(DateTime.UtcNow < deadline, "the key stayed held after the call ended");
            Thread.Sleep(10);
        }
    }

    [WindowsOnlyFact]
    public void Frees_the_key_before_the_caller_has_the_answer()
    {
        for (var round = 0; round < 200; round++)
        {
            Assert.Equal(new Bounded<int>.Done(1), Hang.Bounded(Kind.Capture, -3, TimeSpan.FromSeconds(5), () => 1));
            Assert.Equal(new Bounded<int>.Done(2), Hang.Bounded(Kind.Capture, -3, TimeSpan.FromSeconds(5), () => 2));
        }
    }
}
