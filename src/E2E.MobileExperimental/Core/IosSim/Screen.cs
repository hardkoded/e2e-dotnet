// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.InteropServices;
using SkiaSharp;
using CoreFrames = E2E.MobileExperimental.Core.Frames;

namespace E2E.MobileExperimental.Core.IosSim;

// The screen: its pixels, when they last changed, and which way the interface is turned. Upstream's `ios_sim/screen.rs`.
//
// The simulator draws into a surface that this process maps, so reading it takes no request, no encoder, and no file.

/// <summary>The pixel surface of CoreSimulator's display, bound by hand. .NET-only: Rust's <c>#[link(name = "IOSurface")]</c>.</summary>
internal static class IoSurface
{
    internal const string FrameworkPath = "/System/Library/Frameworks/IOSurface.framework/IOSurface";

    public static int Lock(nint surface, uint options, nint seed) => IOSurfaceLock(surface, options, seed);

    public static int Unlock(nint surface, uint options, nint seed) => IOSurfaceUnlock(surface, options, seed);

    public static nint BaseAddress(nint surface) => IOSurfaceGetBaseAddress(surface);

    public static nuint BytesPerRow(nint surface) => IOSurfaceGetBytesPerRow(surface);

    public static nuint Width(nint surface) => IOSurfaceGetWidth(surface);

    public static nuint Height(nint surface) => IOSurfaceGetHeight(surface);

    public static uint PixelFormat(nint surface) => IOSurfaceGetPixelFormat(surface);

    public static nint CopyMemory(nint destination, nint source, nuint size) => memcpy(destination, source, size);

#pragma warning disable SYSLIB1054 // A plain import: LibraryImport would need unsafe blocks in the whole project.
    [DllImport(FrameworkPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int IOSurfaceLock(nint surface, uint options, nint seed);

    [DllImport(FrameworkPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int IOSurfaceUnlock(nint surface, uint options, nint seed);

    [DllImport(FrameworkPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern nint IOSurfaceGetBaseAddress(nint surface);

    [DllImport(FrameworkPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern nuint IOSurfaceGetBytesPerRow(nint surface);

    [DllImport(FrameworkPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern nuint IOSurfaceGetWidth(nint surface);

    [DllImport(FrameworkPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern nuint IOSurfaceGetHeight(nint surface);

    [DllImport(FrameworkPath)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern uint IOSurfaceGetPixelFormat(nint surface);

    [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "memcpy")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern nint memcpy(nint destination, nint source, nuint size);
#pragma warning restore SYSLIB1054
}

/// <summary>A surface that may be read until this is disposed, by an exception too.</summary>
internal sealed class Locked(nint surface) : IDisposable
{
    public const uint ReadOnly = 1;

    private bool _disposed;

    public static Locked? New(nint surface) => IoSurface.Lock(surface, ReadOnly, 0) == 0 ? new Locked(surface) : null;

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            _ = IoSurface.Unlock(surface, ReadOnly, 0);
        }
    }
}

internal sealed class Screen : IDisposable
{
    /// <summary>Between two looks at whether the screen changed: a frame at 60 Hz.</summary>
    private static readonly TimeSpan s_frame = TimeSpan.FromMilliseconds(16);

    /// <summary>CoreSimulator's screen pixels, in the order blue, green, red, alpha.</summary>
    private const uint Bgra = 0x42475241;

    private readonly Id _display;
    private readonly Id _callback;
    private long _drawn;
    private long _frames;
    private bool _disposed;

    private Screen(Id display, Id callback)
    {
        _display = display;
        _callback = callback;
        _drawn = (long)ObjC.UptimeNs();
    }

    public static Screen Connect(Device device, Call call)
    {
        Id display;
        while (true)
        {
            if (MainDisplay(device) is { } found)
            {
                display = found;
                break;
            }

            // A device that just booted has no surface until its first frame.
            call.Wait(TimeSpan.FromMilliseconds(50));
        }

        var callback = ObjC.Send(ObjC.Class("NSUUID"), "UUID").Id!;
        var screen = new Screen(display, callback);
        using var onFrame = new Block((nint _) => screen.OnFrame());
        ObjC.Guard("watching the screen", () =>
        {
            ObjC.Send(display, "registerCallbackWithUUID:damageRectanglesCallback:", callback, onFrame.Handle);
        });
        return screen;
    }

    private void OnFrame()
    {
        Volatile.Write(ref _drawn, (long)ObjC.UptimeNs());
        Interlocked.Increment(ref _frames);
    }

    private delegate T Reader<out T>(nint baseAddress, long width, long height, long stride);

    private T Pixels<T>(Reader<T> read) => ObjC.Guard("reading the screen", () =>
        {
            var surface = ObjC.Send(_display, "framebufferSurface").Id
                ?? throw new DriverFailureException(
                    DriverFailure.Engine("the simulator's screen has no picture").AsRetryable()
                );
            try
            {
                var raw = surface.Handle;
                var format = IoSurface.PixelFormat(raw);
                if (format != Bgra)
                {
                    throw new DriverFailureException(
                        DriverFailure.Engine(
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"the simulator's screen has pixels of an unknown format, 0x{format:x}"
                            )
                        )
                    );
                }

                var locked = Locked.New(raw)
                    ?? throw new DriverFailureException(
                        DriverFailure.Engine("the simulator's screen could not be locked").AsRetryable()
                    );
                try
                {
                    var width = (long)IoSurface.Width(raw);
                    var height = (long)IoSurface.Height(raw);
                    var stride = (long)IoSurface.BytesPerRow(raw);
                    var baseAddress = IoSurface.BaseAddress(raw);
                    if (baseAddress == 0 || stride < width * 4)
                    {
                        throw new DriverFailureException(
                            DriverFailure.Engine("the simulator's screen could not be read").AsRetryable()
                        );
                    }

                    return read(baseAddress, width, height, stride);
                }
                finally
                {
                    locked.Dispose();
                }
            }
            finally
            {
                GC.KeepAlive(surface);
            }
        });

    public Frame CaptureFrame() =>
        Pixels(
            (baseAddress, width, height, stride) =>
            {
                var rowBytes = (int)(width * 4);
                var data = new byte[checked((int)(width * height * 4))];
                for (long row = 0; row < height; row++)
                {
                    Marshal.Copy(baseAddress + (nint)(row * stride), data, (int)(row * rowBytes), rowBytes);
                }

                return new Frame((int)width, (int)height, data);
            }
        );

    /// <summary>Copies the screen into rows of another length.</summary>
    public void CopyTo(nint target, long targetStride, long targetHeight) =>
        _ = Pixels(
            (baseAddress, width, height, stride) =>
            {
                var rows = Math.Min(height, targetHeight);
                var bytes = (nuint)Math.Min(width * 4, targetStride);
                for (long row = 0; row < rows; row++)
                {
                    IoSurface.CopyMemory(
                        target + (nint)(row * targetStride),
                        baseAddress + (nint)(row * stride),
                        bytes
                    );
                }

                return true;
            }
        );

    public (int Width, int Height) Size() => Pixels((_, width, height, _) => ((int)width, (int)height));

    public Thumbnail CaptureThumbnail() =>
        Pixels(
            (baseAddress, width, height, stride) =>
            {
                var length = stride * height;
                var fits =
                    width >= CoreFrames.Cell
                    && height >= CoreFrames.Cell
                    && stride > 0
                    && width <= stride / 4
                    && width <= length / 4
                    && height - 1 <= (length - (width * 4)) / stride;
                if (!fits)
                {
                    throw new DriverFailureException(
                        DriverFailure.Engine(
                            string.Create(
                                CultureInfo.InvariantCulture,
                                $"a frame of {width}x{height} pixels does not fit its {length} bytes"
                            )
                        )
                    );
                }

                var columns = (int)(width / CoreFrames.Cell);
                var rows = (int)(height / CoreFrames.Cell);
                var (near, far) = (CoreFrames.Cell / 4, (CoreFrames.Cell * 3) / 4);
                var cells = new byte[columns * rows];
                for (var row = 0; row < rows; row++)
                {
                    var y = row * CoreFrames.Cell;
                    for (var column = 0; column < columns; column++)
                    {
                        var x = column * CoreFrames.Cell;
                        var sum =
                            Sample(x + near, y + near)
                            + Sample(x + far, y + near)
                            + Sample(x + near, y + far)
                            + Sample(x + far, y + far);
                        cells[(row * columns) + column] = (byte)(sum / 4);
                    }
                }

                return new Thumbnail(columns, rows, cells);

                int Sample(int x, int y)
                {
                    var at = ((long)y * stride) + ((long)x * 4);
                    return CoreFrames.Brightness(
                        Marshal.ReadByte(baseAddress, (int)(at + 2)),
                        Marshal.ReadByte(baseAddress, (int)(at + 1)),
                        Marshal.ReadByte(baseAddress, (int)at)
                    );
                }
            }
        );

    /// <summary>The frames drawn since this was connected.</summary>
    public ulong Frames => (ulong)Interlocked.Read(ref _frames);

    /// <summary>How long nothing was drawn.</summary>
    public TimeSpan QuietFor()
    {
        var now = (long)ObjC.UptimeNs();
        var drawn = Interlocked.Read(ref _drawn);
        return TimeSpan.FromTicks(now > drawn ? (now - drawn) / 100 : 0);
    }

    /// <summary>Waits until the screen holds still for <c>quiet_ms</c>. <paramref name="still"/> is how long it is known to have done so already.</summary>
    public SettleResult Settle(SettleParams parameters, TimeSpan still, Call call) =>
        SettleUnless(parameters, still, () => TimeSpan.Zero, call);

    /// <summary>The same, but starts over, with that much more time, whenever <paramref name="heldUp"/> tells how long nothing could be drawn.</summary>
    public SettleResult SettleUnless(SettleParams parameters, TimeSpan still, Func<TimeSpan> heldUp, Call call)
    {
        var started = Call.Now;
        var quiet = TimeSpan.FromMilliseconds(parameters.QuietMs);
        var limit = TimeSpan.FromMilliseconds(parameters.TimeoutMs);
        SettleResult Answer(bool settled, uint frames) =>
            new()
            {
                Settled = settled,
                WaitedMs = (Call.Now - started).TotalMilliseconds,
                Frames = frames,
            };
        call.Check();
        if (still >= quiet)
        {
            return Answer(true, 0);
        }

        var tracker = new FrameTracker(quiet);
        var taken = started - still;
        if (taken < TimeSpan.Zero)
        {
            taken = started;
        }

        // The simulator says when it draws, so a screen that did not change is not read again.
        (ulong Seen, Thumbnail Thumbnail)? last = null;
        var frames = 0u;
        while (true)
        {
            var drawn = Frames;
            var thumbnail = last is { } seen && seen.Seen == drawn ? seen.Thumbnail : CaptureThumbnail();
            last = (drawn, thumbnail);
            var settled = tracker.Observe(thumbnail, taken, taken);
            frames++;
            var waited = Call.Now - started;
            if (settled || waited >= limit)
            {
                return Answer(settled, frames);
            }

            var pause = s_frame < limit - waited ? s_frame : limit - waited;
            call.Wait(pause);
            var held = heldUp();
            if (held != TimeSpan.Zero)
            {
                limit += held;
                tracker = new FrameTracker(quiet);
            }

            taken = Call.Now;
        }
    }

    /// <summary>Which way the interface is turned. An app that does not turn with the device keeps its own way up.</summary>
    public Orientation InterfaceOrientation()
    {
        // `UIInterfaceOrientation`, whose landscapes are named the other way around from the device's.
        return Property(_display, "uiOrientation") switch
        {
            2 => Orientation.PortraitUpsideDown,
            3 => Orientation.LandscapeRight,
            4 => Orientation.LandscapeLeft,
            _ => Orientation.Portrait,
        };
    }

    [SlopwatchSuppress("SW003", "As upstream: a screen that cannot be let go of is left behind")]
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            ObjC.Guard("letting go of the screen", () =>
                ObjC.Send(_display, "unregisterDamageRectanglesCallbackWithUUID:", _callback)
            );
        }
        catch (DriverFailureException)
        {
            // Nothing more can be done with it.
        }
    }

    /// <summary>One of the numbers CoreSimulator keeps about a screen. Each comes as a proxy's copy of the moment it is asked for.</summary>
    private static uint? Property(Id display, string name) =>
        ObjC.Guarded<uint?>(() =>
        {
            var screen = ObjC.Send(display, "screenProperties").Id;
            if (screen is null || !ObjC.Responds(screen, name))
            {
                return null;
            }

            return ObjC.Send(screen, name).UInt;
        });

    /// <summary>The device's own screen, and not one plugged into it: that is of type 0. Null until it has a picture.</summary>
    private static Id? MainDisplay(Device device)
    {
        (ulong Area, Id Display)? largest = null;
        foreach (var display in device.IoDescriptors())
        {
            if (
                !ObjC.Responds(display, "framebufferSurface")
                || !ObjC.Responds(display, "registerCallbackWithUUID:damageRectanglesCallback:")
            )
            {
                continue;
            }

            var surface = ObjC.Guard("the simulator's screen", () => ObjC.Send(display, "framebufferSurface").Id);
            if (surface is null)
            {
                continue;
            }

            if (ObjC.Responds(display, "screenProperties") && Property(display, "screenType") is { } kind && kind != 0)
            {
                continue;
            }

            var area = (ulong)IoSurface.Width(surface.Handle) * IoSurface.Height(surface.Handle);
            if (largest is null || area > largest.Value.Area)
            {
                largest = (area, display);
            }
        }

        return largest?.Display;
    }
}

/// <summary>The pixels of the screen held upright, four bytes each in the order blue, green, red, alpha, with no padding.</summary>
internal sealed record Frame(int Width, int Height, byte[] Data)
{
    /// <summary>The picture as the user sees it.</summary>
    public Frame Turned(Orientation orientation)
    {
        if (orientation == Orientation.Portrait)
        {
            return this;
        }

        var (width, height) = (Width, Height);
        return orientation switch
        {
            Orientation.PortraitUpsideDown => Turn(width, height, (x, y) =>
                (((height - 1 - y) * width) + (width - 1 - x))
            ),
            Orientation.LandscapeLeft => Turn(height, width, (x, y) => (x * width) + (width - 1 - y)),
            Orientation.LandscapeRight => Turn(height, width, (x, y) => ((height - 1 - x) * width) + y),
            _ => this,
        };

        Frame Turn(int turnedWidth, int turnedHeight, Func<int, int, int> from)
        {
            var data = new byte[Data.Length];
            var at = 0;
            for (var y = 0; y < turnedHeight; y++)
            {
                for (var x = 0; x < turnedWidth; x++)
                {
                    Buffer.BlockCopy(Data, from(x, y) * 4, data, at, 4);
                    at += 4;
                }
            }

            return new Frame(turnedWidth, turnedHeight, data);
        }
    }

    public byte[] Png()
    {
        using var bitmap = Bitmap();
        using var encoded = bitmap.Encode(SKEncodedImageFormat.Png, 100)
            ?? throw new DriverFailureException(DriverFailure.Engine("the screenshot could not be written as PNG"));
        return encoded.ToArray();
    }

    /// <summary><paramref name="quality"/> is from 1 to 100.</summary>
    public byte[] Jpeg(byte quality)
    {
        using var bitmap = Bitmap();
        using var encoded = bitmap.Encode(SKEncodedImageFormat.Jpeg, Math.Clamp((int)quality, 1, 100))
            ?? throw new DriverFailureException(DriverFailure.Engine("the screenshot could not be written as JPEG"));
        return encoded.ToArray();
    }

    private SKBitmap Bitmap()
    {
        var bitmap = new SKBitmap(new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Opaque));
        Marshal.Copy(Data, 0, bitmap.GetPixels(), Data.Length);
        return bitmap;
    }
}
