// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;
using E2E.Desktop.Win;

namespace E2E.Desktop.Tests.WindowsDriver;

/// <summary>Ported from the <c>tests</c> module of <c>crates/e2e-desktop-napi/src/win/snapshot.rs</c>.</summary>
[SupportedOSPlatform("windows")]
public sealed class SnapshotTests
{
    [WindowsOnlyFact]
    public void Prints_a_whole_number_without_a_fraction()
    {
        Assert.Equal("5", Win.Snapshot.FormatNumber(5.0));
        Assert.Equal("2.5", Win.Snapshot.FormatNumber(2.5));
        Assert.Equal("-3", Win.Snapshot.FormatNumber(-3.0));
    }

    [WindowsOnlyFact]
    public void Tells_a_rectangle_out_of_its_clip()
    {
        var clip = new Rect(0.0, 0.0, 100.0, 100.0);
        Assert.True(Win.Snapshot.Outside(new Rect(100.0, 10.0, 10.0, 10.0), clip));
        Assert.False(Win.Snapshot.Outside(new Rect(95.0, 10.0, 10.0, 10.0), clip));
        Assert.True(Win.Snapshot.Outside(new Rect(10.0, -20.0, 10.0, 20.0), clip));
    }
}
