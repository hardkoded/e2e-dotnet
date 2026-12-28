// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using SkiaSharp;

namespace E2E.MobileExperimental.Core;

// Telling from its frames when the screen has stopped moving, for the backends whose device cannot tell by itself. Upstream's
// `frames.rs`; its `Thumbnail::from_jpeg`, which only the simulator backend calls, comes with that backend (#4734).
//
// Frames are compared as small brightness maps, an eighth of the screen on each side, which one core reads in well under a
// millisecond. A blinking caret or a spinner never stops, so a change that small does not count as motion.

internal enum PixelOrder
{
    Bgra,
    Rgba,
}

/// <summary>The pixels of a screen, four bytes each. <paramref name="Stride"/> is the bytes from one row to the next, which a display often pads.</summary>
internal readonly record struct Pixels(
    ReadOnlyMemory<byte> Data,
    long Width,
    long Height,
    long Stride,
    PixelOrder Order
);

/// <summary>How two thumbnails of one size differ.</summary>
/// <param name="Changed">The share of cells that changed, from 0 to 1.</param>
/// <param name="Mean">The mean change of a cell, from 0 to 255.</param>
internal readonly record struct Difference(double Changed, double Mean)
{
    /// <summary>Whether it is no more than a caret or a spinner.</summary>
    public bool IsStill() => Changed <= Frames.StillShare && Mean <= Frames.StillMean;
}

/// <summary>A screen's brightness, one byte per cell.</summary>
internal sealed class Thumbnail
{
    internal Thumbnail(int width, int height, byte[] cells)
    {
        Width = width;
        Height = height;
        Cells = cells;
    }

    public int Width { get; }

    public int Height { get; }

    public byte[] Cells { get; }

    /// <summary>
    /// Averages four pixels of each cell, which sees a moving edge as well as all 64 do. A partial cell at the right or bottom
    /// edge is left out.
    /// </summary>
    public static Thumbnail FromPixels(Pixels pixels)
    {
        var (data, width, height, stride, order) = pixels;
        // Written with divisions, so sizes that would overflow are refused too.
        var fits =
            width >= Frames.Cell
            && height >= Frames.Cell
            && stride > 0
            && width <= stride / 4
            && width <= data.Length / 4
            && height - 1 <= (data.Length - (width * 4)) / stride;
        if (!fits)
        {
            throw new DriverFailureException(
                DriverFailure.Engine(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"a frame of {width}x{height} pixels does not fit its {data.Length} bytes"
                    )
                )
            );
        }

        var span = data.Span;
        var columns = (int)(width / Frames.Cell);
        var rows = (int)(height / Frames.Cell);
        var (near, far) = (Frames.Cell / 4, Frames.Cell * 3 / 4);
        var cells = new byte[columns * rows];
        for (var row = 0; row < rows; row++)
        {
            var y = row * Frames.Cell;
            for (var column = 0; column < columns; column++)
            {
                var x = column * Frames.Cell;
                var sum =
                    Sample(span, x + near, y + near)
                    + Sample(span, x + far, y + near)
                    + Sample(span, x + near, y + far)
                    + Sample(span, x + far, y + far);
                cells[(row * columns) + column] = (byte)(sum / 4);
            }
        }

        return new Thumbnail(columns, rows, cells);

        int Sample(ReadOnlySpan<byte> bytes, int x, int y)
        {
            var at = (int)((y * stride) + (x * 4L));
            return order == PixelOrder.Bgra
                ? Frames.Brightness(bytes[at + 2], bytes[at + 1], bytes[at])
                : Frames.Brightness(bytes[at], bytes[at + 1], bytes[at + 2]);
        }
    }

    /// <summary>Reads a JPEG at an eighth of its size, which skips most of the decoding: a block's average is stored on its own.</summary>
    public static Thumbnail FromJpeg(byte[] data)
    {
        using var encoded = new SKMemoryStream(data);
        using var codec = SKCodec.Create(encoded);
        if (codec is not { EncodedFormat: SKEncodedImageFormat.Jpeg })
        {
            throw Unreadable("it has no header");
        }

        static int Eighth(int size) => (size + Frames.Cell - 1) / Frames.Cell;
        var (width, height) = (Eighth(codec.Info.Width), Eighth(codec.Info.Height));
        var scaled = codec.GetScaledDimensions(1f / Frames.Cell);
        var gray = codec.Info.ColorType == SKColorType.Gray8;
        using var bitmap = new SKBitmap(
            new SKImageInfo(
                scaled.Width,
                scaled.Height,
                gray ? SKColorType.Gray8 : SKColorType.Rgba8888,
                SKAlphaType.Opaque
            )
        );
        // Anything else is a frame that was cut short or broken.
        var decoded = codec.GetPixels(bitmap.Info, bitmap.GetPixels());
        if (decoded != SKCodecResult.Success)
        {
            throw Unreadable(decoded.ToString());
        }

        var pixels = bitmap.GetPixelSpan();
        var size = gray ? 1 : 4;
        var cells = new byte[width * height];
        for (var row = 0; row < height; row++)
        {
            for (var column = 0; column < width; column++)
            {
                var at =
                    (Math.Min(row, scaled.Height - 1) * bitmap.RowBytes) + (Math.Min(column, scaled.Width - 1) * size);
                cells[(row * width) + column] = gray
                    ? pixels[at]
                    : (byte)Frames.Brightness(pixels[at], pixels[at + 1], pixels[at + 2]);
            }
        }

        return new Thumbnail(width, height, cells);

        static DriverFailureException Unreadable(string why) =>
            new(DriverFailure.Engine($"a JPEG frame could not be read: {why}"));
    }

    /// <summary>Thumbnails of different sizes, as after a rotation, differ everywhere.</summary>
    public Difference Difference(Thumbnail other)
    {
        if (Width != other.Width || Height != other.Height)
        {
            return new Difference(1.0, 255.0);
        }

        var (changed, total) = (0, 0L);
        for (var i = 0; i < Cells.Length; i++)
        {
            var change = Math.Abs(Cells[i] - other.Cells[i]);
            changed += change > Frames.CellChange ? 1 : 0;
            total += change;
        }

        double cells = Math.Max(Cells.Length, 1);
        return new Difference(changed / cells, total / cells);
    }
}

/// <summary>
/// Decides, frame by frame, whether the screen has held still for long enough.
///
/// Each frame is compared with the first one of the current still stretch, not with the last one, so a slow fade that changes
/// little per frame still counts as motion.
/// </summary>
internal sealed class FrameTracker(TimeSpan quiet)
{
    private (Thumbnail Frame, TimeSpan Since)? _still;

    /// <summary>
    /// Takes the next frame, and says whether the screen has settled. One that took from <paramref name="began"/> to
    /// <paramref name="ended"/> to capture can show the screen of any moment in between, so only the time between two captures
    /// counts as quiet.
    /// </summary>
    public bool Observe(Thumbnail frame, TimeSpan began, TimeSpan ended)
    {
        if (_still is { } still && still.Frame.Difference(frame).IsStill())
        {
            return began - still.Since >= quiet;
        }

        _still = (frame, ended);
        return quiet == TimeSpan.Zero;
    }
}

internal static class Frames
{
    /// <summary>How many screen pixels each side of a thumbnail's cell covers.</summary>
    internal const int Cell = 8;

    /// <summary>How much brighter or darker a cell must get to count as changed, out of 255. JPEG noise stays under it.</summary>
    internal const int CellChange = 12;

    /// <summary>
    /// The share of cells that may change on a screen that holds still: a caret is about 0.03% of a phone's screen, and a spinner
    /// 0.4%.
    /// </summary>
    internal const double StillShare = 0.005;

    /// <summary>
    /// The mean change of a cell on a screen that holds still, out of 255. A spinner alone stays under it; a dim over the whole
    /// screen passes it while each cell still changes little.
    /// </summary>
    internal const double StillMean = 2.0;

    /// <summary>How long the loop waits between two frames: one at 60 Hz.</summary>
    private static readonly TimeSpan s_frame = TimeSpan.FromMilliseconds(16);

    internal static int Brightness(byte red, byte green, byte blue) => ((red * 77) + (green * 150) + (blue * 29)) >> 8;

    /// <summary>
    /// Captures frames until the screen holds still, or until <c>params.timeoutMs</c>, which is an answer: some screens never
    /// stop. The call's own deadline and a cancel are failures.
    /// </summary>
    public static SettleResult WaitUntilStill(SettleParams parameters, Call call, Func<Thumbnail> capture)
    {
        var started = Call.Now;
        var limit = TimeSpan.FromMilliseconds(parameters.TimeoutMs);
        var tracker = new FrameTracker(TimeSpan.FromMilliseconds(parameters.QuietMs));
        uint frames = 0;
        while (true)
        {
            call.Check();
            var taken = Call.Now;
            var frame = capture();
            var settled = tracker.Observe(frame, taken, Call.Now);
            frames++;
            var waited = Call.Now - started;
            if (settled || waited >= limit)
            {
                return new SettleResult
                {
                    Settled = settled,
                    WaitedMs = waited.TotalMilliseconds,
                    Frames = frames,
                };
            }

            var pause = s_frame - (Call.Now - taken);
            call.Wait(pause < limit - waited ? pause : limit - waited);
        }
    }
}
