// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using E2E.Internal;

namespace E2E.Desktop.Win;

/// <summary>A window's pixels, top row first, four bytes (blue, green, red, unused) a pixel.</summary>
internal sealed record Capture(int Width, int Height, byte[] Pixels);

/// <summary>
/// What the system says about the session (whether it is locked), and a window's capture: the window draws itself into a bitmap
/// (<c>PrintWindow</c>), so another window over it is never in the image, and the image is cut to the frame the window shows,
/// which a snapshot measures its nodes from. Rust's <c>win/system.rs</c>.
/// </summary>
[SupportedOSPlatform("windows")]
internal static unsafe class SystemInfo
{
    private const uint ReadObjects = 0x0001;
    private const int UserObjectName = 2;
    private const int AccessDenied = 5;
    private const uint RenderFullContent = 0x0000_0002;

    /// <summary>Whether the session is locked: the desktop that takes input is the sign-in screen's, not the user's. Null when that cannot be told.</summary>
    public static bool? ScreenLocked()
    {
        var desktop = Native.OpenInputDesktop(0, false, ReadObjects);
        if (desktop == 0)
        {
            // Only the sign-in screen's desktop refuses this user.
            return Marshal.GetLastPInvokeError() == AccessDenied ? true : null;
        }

        var name = stackalloc char[64];
        uint needed = 0;
        bool read;
        try
        {
            read = Native.GetUserObjectInformation(desktop, UserObjectName, name, 64 * sizeof(char), &needed);
        }
        finally
        {
            _ = Native.CloseDesktop(desktop);
        }

        return read
            ? !Mod.FromWide(new ReadOnlySpan<char>(name, 64)).Equals("Default", StringComparison.OrdinalIgnoreCase)
            : null;
    }

    /// <summary>Has the window draw itself, whole, into a bitmap of its full rectangle.</summary>
    private static Capture Print(nint window, int width, int height)
    {
        static Failure Failed(string what) =>
            Failure.Refused(Codes.ActionFailed, $"the window could not be captured: {what}");

        var screen = Native.GetDC(0);
        if (screen == 0)
        {
            throw Failed("no screen device context");
        }

        nint memory = 0;
        nint bitmap = 0;
        try
        {
            memory = Native.CreateCompatibleDC(screen);
            bitmap = Native.CreateCompatibleBitmap(screen, width, height);
            var previous = Native.SelectObject(memory, bitmap);
            var printed = Native.PrintWindow(window, memory, RenderFullContent);
            _ = Native.SelectObject(memory, previous);
            var info = new BitmapInfo
            {
                // The header alone, without the color table's first entry.
                Size = 40,
                Width = width,
                // Negative: rows top first.
                Height = -height,
                Planes = 1,
                BitCount = 32,
            };
            var pixels = new byte[(long)width * height * 4];
            var rows = 0;
            if (printed)
            {
                fixed (byte* bits = pixels)
                {
                    rows = Native.GetDIBits(memory, bitmap, 0, (uint)height, bits, &info, 0);
                }
            }

            if (!printed)
            {
                throw Failed("the window did not draw itself");
            }

            return rows == height ? new Capture(width, height, pixels) : throw Failed("its pixels could not be read");
        }
        finally
        {
            _ = Native.DeleteObject(bitmap);
            _ = Native.DeleteDC(memory);
            _ = Native.ReleaseDC(0, screen);
        }
    }

    /// <summary>
    /// The part of a capture inside <paramref name="frame"/>, which is measured on screen as the capture's <paramref name="outer"/>
    /// rectangle is, as RGBA; null when the two do not overlap, as when the window moved between the two reads.
    /// </summary>
    internal static RgbaImage? Cut(Capture capture, Rect outer, Rect frame)
    {
        static (int From, int Length)? Span(double start, double length, int size)
        {
            var from = (int)Math.Min(Math.Max(start, 0.0), size);
            var to = (int)Math.Min(Math.Max(start + length, 0.0), size);
            return to > from ? (from, to - from) : null;
        }

        if (
            Span(frame.X - outer.X, frame.Width, capture.Width) is not var (left, width)
            || Span(frame.Y - outer.Y, frame.Height, capture.Height) is not var (top, height)
        )
        {
            return null;
        }

        var data = new byte[width * height * 4];
        var at = 0;
        for (var row = top; row < top + height; row++)
        {
            var start = (row * capture.Width + left) * 4;
            for (var pixel = start; pixel < start + width * 4; pixel += 4)
            {
                data[at++] = capture.Pixels[pixel + 2];
                data[at++] = capture.Pixels[pixel + 1];
                data[at++] = capture.Pixels[pixel];
                // The bitmap's fourth byte is not alpha: a window is opaque.
                data[at++] = 255;
            }
        }

        return new RgbaImage(width, height, data);
    }

    private static void WritePng(string path, RgbaImage image)
    {
        try
        {
            File.WriteAllBytes(path, ImageOps.EncodePng(image));
        }
        catch (Exception error)
        {
            throw Failure.Refused(Codes.Internal, $"the capture could not be written: {error.Message}");
        }
    }

    /// <summary>Captures a window into a PNG file, cut to the frame it shows; answers the image's scale, which is 1: snapshots measure in the same physical pixels.</summary>
    public static double Screenshot(uint window, string path, Instant deadline)
    {
        var handle = WindowList.Handle(window);
        if (window == 0 || !Native.IsWindow(handle))
        {
            throw Failure.Refused(Codes.WindowNotFound, $"no window {window} is open");
        }

        if (Native.IsIconic(handle))
        {
            throw Failure.Refused(Codes.ActionFailed, "the window is minimized, so it shows nothing to capture");
        }

        var rect = default(NativeRect);
        if (!Native.GetWindowRect(handle, &rect))
        {
            throw Failure.Refused(
                Codes.WindowNotFound,
                System.Runtime.InteropServices.Marshal.GetLastPInvokeErrorMessage()
            );
        }

        var outer = WindowList.FromRect(rect);
        var frame = WindowList.Frame(handle) ?? outer;
        if (outer.Width < 1.0 || outer.Height < 1.0)
        {
            throw Failure.Refused(Codes.ActionFailed, "the window has no area to capture");
        }

        if (Instant.Now >= deadline)
        {
            throw Failure.TimedOut("the capture");
        }

        // `PrintWindow` waits for the window to draw itself, with no time limit: a window Windows already reads as not
        // responding is not asked, and one that stops responding during the call is waited for until the deadline only. The
        // call then still runs, holding its bitmap, and no other capture of the window waits on it meanwhile.
        if (Native.IsHungAppWindow(handle))
        {
            throw Hang.Unresponsive("the window is not responding, so it cannot draw itself for a capture");
        }

        var (width, height) = ((int)outer.Width, (int)outer.Height);
        // The helper thread may start once the deadline has passed; the window is then not asked to draw.
        var capture = Hang.Bounded(Kind.Capture, handle, deadline.Remaining, () =>
            Instant.Now >= deadline ? throw Failure.TimedOut("the capture") : Print(handle, width, height)
        ) switch
        {
            Bounded<Capture>.Done done => done.Answer,
            Bounded<Capture>.Busy => throw Hang.Unresponsive(
                "an earlier capture of the window still waits for it to draw itself"
            ),
            _ => throw Hang.Unresponsive("the window did not draw itself for the capture in time"),
        };
        var image = Cut(capture, outer, frame)
            ?? throw Failure.Refused(Codes.ActionFailed, "the window moved while it was captured");
        WritePng(path, image);
        return 1.0;
    }
}
