// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;
using E2E.Desktop.Win;

namespace E2E.Desktop.Tests.WindowsDriver;

/// <summary>Ported from the <c>tests</c> module of <c>crates/e2e-desktop-napi/src/win/system.rs</c>.</summary>
[SupportedOSPlatform("windows")]
public sealed class SystemTests
{
    /// <summary>A 4x3 capture whose pixels are numbered in their blue byte.</summary>
    private static Capture Numbered() =>
        new(4, 3, [.. Enumerable.Range(0, 12).SelectMany(index => new byte[] { (byte)index, 0, 0, 0 })]);

    private static byte[] Blues(byte[] rgba) => [.. rgba.Chunk(4).Select(pixel => pixel[2])];

    [WindowsOnlyFact]
    public void Cuts_the_invisible_borders_off_a_capture()
    {
        // The frame leaves out a one-pixel border left, right, and bottom.
        var outer = new Rect(10.0, 20.0, 4.0, 3.0);
        var frame = new Rect(11.0, 20.0, 2.0, 2.0);
        var image = SystemInfo.Cut(Numbered(), outer, frame);
        Assert.NotNull(image);
        Assert.Equal((2, 2), (image.Width, image.Height));
        // The blue byte moves to the third place, and alpha is opaque.
        Assert.Equal([1, 2, 5, 6], Blues(image.Data));
        Assert.All(image.Data.Chunk(4), pixel => Assert.Equal(255, pixel[3]));
    }

    [WindowsOnlyFact]
    public void Keeps_only_the_part_of_a_frame_inside_the_capture()
    {
        var outer = new Rect(10.0, 20.0, 4.0, 3.0);
        // The frame starts one pixel left of and above the capture.
        var frame = new Rect(9.0, 19.0, 3.0, 3.0);
        var image = SystemInfo.Cut(Numbered(), outer, frame);
        Assert.NotNull(image);
        Assert.Equal((2, 2), (image.Width, image.Height));
        Assert.Equal([0, 1, 4, 5], Blues(image.Data));
    }

    [WindowsOnlyFact]
    public void Refuses_a_frame_outside_the_capture()
    {
        var outer = new Rect(10.0, 20.0, 4.0, 3.0);
        // The window moved right between the two reads: the frame starts past the capture's right edge.
        Assert.Null(SystemInfo.Cut(Numbered(), outer, new Rect(20.0, 20.0, 4.0, 3.0)));
        Assert.Null(SystemInfo.Cut(Numbered(), outer, new Rect(10.0, 30.0, 4.0, 3.0)));
        Assert.Null(SystemInfo.Cut(Numbered(), outer, new Rect(2.0, 20.0, 4.0, 3.0)));
    }
}
