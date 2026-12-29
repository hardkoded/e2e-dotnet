// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosSim;
using E2E.MobileExperimental.Tests.Core.IosXctest;
using SkiaSharp;
using CoreHid = E2E.MobileExperimental.Core.IosSim.Hid;
using CoreObjC = E2E.MobileExperimental.Core.IosSim.ObjC;

namespace E2E.MobileExperimental.Tests.Core.IosSim.Screen;

/// <summary>Upstream's <c>ios_sim/screen.rs</c> tests.</summary>
public sealed class ScreenTests
{
    /// <summary>Two wide and three high, each pixel's blue its number: 0 1 / 2 3 / 4 5.</summary>
    private static Frame SampleFrame() =>
        new(2, 3, Enumerable.Range(0, 6).SelectMany(at => new byte[] { (byte)at, 100, 200, 255 }).ToArray());

    [FactMac]
    public void a_panic_while_the_screen_is_read_leaves_it_unlocked()
    {
        CoreObjC.Load(IoSurface.FrameworkPath);
        var properties = CoreObjC.Send(CoreObjC.Class("NSMutableDictionary"), "dictionary").Id!;
        foreach (
            var (key, value) in new (string, int)[]
            {
                ("IOSurfaceWidth", 8),
                ("IOSurfaceHeight", 8),
                ("IOSurfaceBytesPerElement", 4),
            }
        )
        {
            CoreObjC.Send(properties, "setObject:forKey:", CoreObjC.Number(value), CoreObjC.Ns(key));
        }

        var allocated = CoreObjC.Send(CoreObjC.Class("IOSurface"), "alloc").Object;
        var surface = Id.Own(CoreObjC.Send(allocated, "initWithProperties:", properties).Object)!;
        var raw = surface.Handle;
        var read = false;
        try
        {
            using var locked = Locked.New(raw) ?? throw new InvalidOperationException("nothing else holds it");
            throw new InvalidOperationException("a bug in what reads it");
        }
        catch (InvalidOperationException)
        {
            read = true;
        }

        Assert.True(read);
        Assert.NotEqual(0, IoSurface.Unlock(raw, Locked.ReadOnly, 0));
        // One that is still held can be unlocked.
        var held = Locked.New(raw);
        Assert.NotNull(held);
        Assert.Equal(0, IoSurface.Unlock(raw, Locked.ReadOnly, 0));
        GC.KeepAlive(surface);
    }

    [Fact]
    public void a_turned_picture_reads_as_the_user_holds_it()
    {
        (int Width, int Height) Size(Orientation orientation)
        {
            var turned = SampleFrame().Turned(orientation);
            return (turned.Width, turned.Height);
        }

        int[] Blue(Orientation orientation)
        {
            var turned = SampleFrame().Turned(orientation);
            return Enumerable.Range(0, turned.Data.Length / 4).Select(at => (int)turned.Data[at * 4]).ToArray();
        }

        Assert.Equal((2, 3), Size(Orientation.Portrait));
        Assert.Equal([0, 1, 2, 3, 4, 5], Blue(Orientation.Portrait));
        Assert.Equal((2, 3), Size(Orientation.PortraitUpsideDown));
        Assert.Equal([5, 4, 3, 2, 1, 0], Blue(Orientation.PortraitUpsideDown));
        Assert.Equal((3, 2), Size(Orientation.LandscapeLeft));
        Assert.Equal([1, 3, 5, 0, 2, 4], Blue(Orientation.LandscapeLeft));
        Assert.Equal((3, 2), Size(Orientation.LandscapeRight));
        Assert.Equal([4, 2, 0, 5, 3, 1], Blue(Orientation.LandscapeRight));
    }

    [Fact]
    public void a_picture_turns_the_way_a_touch_does()
    {
        // The pixel under a touch is the one the touch lands on, in every orientation.
        var size = new ViewportSize(2.0, 3.0);
        foreach (
            var orientation in (Orientation[])
                [Orientation.PortraitUpsideDown, Orientation.LandscapeLeft, Orientation.LandscapeRight]
        )
        {
            var turned = SampleFrame().Turned(orientation);
            for (var at = 0; at < turned.Data.Length / 4; at++)
            {
                var seen = new Point((at % turned.Width) + 0.5, (at / turned.Width) + 0.5);
                var touched = CoreHid.Upright(seen, orientation, size);
                Assert.Equal(turned.Data[at * 4], (byte)(((int)touched.Y * 2) + (int)touched.X));
            }
        }
    }

    [Fact]
    public void both_formats_hold_the_colors_of_the_screen()
    {
        var red = new Frame(
            16,
            8,
            Enumerable.Repeat(new byte[] { 0, 0, 255, 255 }, 16 * 8).SelectMany(at => at).ToArray()
        );

        using var pngData = SKData.CreateCopy(red.Png());
        using var png = SKCodec.Create(pngData)!;
        var pngInfo = new SKImageInfo(png.Info.Width, png.Info.Height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        using var pngBitmap = new SKBitmap(pngInfo);
        Assert.Equal(SKCodecResult.Success, png.GetPixels(pngInfo, pngBitmap.GetPixels()));
        Assert.Equal((16, 8), (png.Info.Width, png.Info.Height));
        Assert.Equal([255, 0, 0], pngBitmap.GetPixelSpan()[..3].ToArray());

        using var jpegData = SKData.CreateCopy(red.Jpeg(90));
        using var jpeg = SKCodec.Create(jpegData)!;
        var jpegInfo = new SKImageInfo(jpeg.Info.Width, jpeg.Info.Height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        using var jpegBitmap = new SKBitmap(jpegInfo);
        Assert.Equal(SKCodecResult.Success, jpeg.GetPixels(jpegInfo, jpegBitmap.GetPixels()));
        var pixels = jpegBitmap.GetPixelSpan();
        Assert.Equal((16, 8), (jpeg.Info.Width, jpeg.Info.Height));
        Assert.True(pixels[0] > 240 && pixels[1] < 15 && pixels[2] < 15, $"{pixels[0]}, {pixels[1]}, {pixels[2]}");
    }
}
