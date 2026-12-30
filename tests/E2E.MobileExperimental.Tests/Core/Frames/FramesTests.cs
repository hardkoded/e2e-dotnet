// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using CoreCall = E2E.MobileExperimental.Core.Call;
using CoreFrames = E2E.MobileExperimental.Core.Frames;
using CorePixels = E2E.MobileExperimental.Core.Pixels;

namespace E2E.MobileExperimental.Tests.Core.Frames;

/// <summary>Upstream's <c>frames/tests.rs</c>.</summary>
public sealed class FramesTests
{
    private const int Width = 400;
    private const int Height = 800;

    private static TimeSpan At(int ms) => TimeSpan.FromMilliseconds(ms);

    /// <summary>A screen of one grey, with rectangles of other greys painted over it.</summary>
    private static Thumbnail Screen(
        byte background,
        params (int Left, int Top, int Width, int Height, byte Grey)[] painted
    )
    {
        var data = new byte[Width * Height * 4];
        data.AsSpan().Fill(background);
        foreach (var (left, top, width, height, grey) in painted)
        {
            for (var y = top; y < top + height; y++)
            {
                data.AsSpan(((y * Width) + left) * 4, width * 4).Fill(grey);
            }
        }

        return Thumbnail.FromPixels(new CorePixels(data, Width, Height, Width * 4, PixelOrder.Bgra));
    }

    [Fact]
    public void A_jpeg_reads_at_an_eighth_of_its_size()
    {
        // 20x12, black on the left half and white on the right, so a partial block ends each row and column.
        using var stream = typeof(FramesTests).Assembly.GetManifestResourceStream("frames.half.jpg")!;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        var jpeg = bytes.ToArray();
        var thumbnail = Thumbnail.FromJpeg(jpeg);
        Assert.Equal((3, 2, 6), (thumbnail.Width, thumbnail.Height, thumbnail.Cells.Length));
        Assert.True(thumbnail.Cells[0] < 20 && thumbnail.Cells[2] > 235, string.Join(',', thumbnail.Cells));
        var failure = Assert.Throws<DriverFailureException>(() => Thumbnail.FromJpeg(jpeg[..(jpeg.Length / 4)]));
        Assert.Equal(DriverErrorCode.EngineFailure, failure.Failure.Code);
    }

    [Fact]
    public void Both_byte_orders_and_padded_rows_give_the_same_brightness()
    {
        const int width = 16;
        const int height = 8;
        const int stride = (16 * 4) + 12;
        static byte[] Paint(byte[] pixel)
        {
            var data = new byte[stride * height];
            data.AsSpan().Fill(255);
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    pixel.CopyTo(data.AsSpan((y * stride) + (x * 4), 4));
                }
            }

            return data;
        }

        static void Orange(byte[] data, PixelOrder order)
        {
            var thumbnail = Thumbnail.FromPixels(new CorePixels(data, width, height, stride, order));
            Assert.Equal((2, 1), (thumbnail.Width, thumbnail.Height));
            Assert.Equal([161, 161], thumbnail.Cells);
        }

        Orange(Paint([0, 145, 255, 255]), PixelOrder.Bgra);
        Orange(Paint([255, 145, 0, 255]), PixelOrder.Rgba);
    }

    [Fact]
    public void A_frame_shorter_than_its_size_says_is_refused()
    {
        var data = new byte[16 * 16 * 4];
        static CorePixels Of(ReadOnlyMemory<byte> data, long width, long height, long stride) =>
            new(data, width, height, stride, PixelOrder.Rgba);
        // The last row may stop where its pixels do, without its padding.
        Thumbnail.FromPixels(Of(data.AsMemory(0, (15 * 64) + 32), 8, 16, 64));
        foreach (
            var bad in new[]
            {
                Of(data.AsMemory(0, 1000), 16, 16, 64),
                Of(data, 16, 16, 60),
                Of(data, 0, 0, 0),
                Of(data, long.MaxValue, 16, 64),
            }
        )
        {
            var failure = Assert.Throws<DriverFailureException>(() => Thumbnail.FromPixels(bad)).Failure;
            Assert.Equal(DriverErrorCode.EngineFailure, failure.Code);
        }
    }

    [Fact]
    public void A_caret_and_a_spinner_are_not_motion_but_a_row_a_dim_and_a_rotation_are()
    {
        var still = Screen(240);
        Assert.True(still.Difference(Screen(240, (100, 300, 2, 24, 0))).IsStill(), "a caret");
        Assert.True(still.Difference(Screen(240, (190, 390, 24, 24, 90))).IsStill(), "a spinner");
        Assert.False(still.Difference(Screen(240, (0, 300, Width, 44, 200))).IsStill(), "a row");
        Assert.False(still.Difference(Screen(235)).IsStill(), "a dim over the whole screen");
        var turned = new Thumbnail(still.Height, still.Width, [.. still.Cells]);
        Assert.False(still.Difference(turned).IsStill(), "a rotation");
    }

    [Fact]
    public void A_screen_settles_once_it_held_still_for_the_quiet_time()
    {
        var tracker = new FrameTracker(At(50));
        Assert.False(tracker.Observe(Screen(240), At(0), At(0)));
        // It moved, so the quiet time starts over.
        Assert.False(tracker.Observe(Screen(240, (0, 0, Width, 100, 0)), At(60), At(60)));
        Assert.False(tracker.Observe(Screen(240, (0, 0, Width, 100, 0)), At(100), At(100)));
        Assert.True(tracker.Observe(Screen(240, (0, 0, Width, 100, 0)), At(110), At(110)));
        // No quiet time asked for.
        Assert.True(new FrameTracker(TimeSpan.Zero).Observe(Screen(240), At(0), At(0)));
    }

    [Fact]
    public void The_time_a_capture_takes_is_no_quiet_time()
    {
        var frames = new FrameTracker(At(50));
        Assert.False(frames.Observe(Screen(240), At(0), At(100)));
        Assert.False(frames.Observe(Screen(240), At(116), At(216)));
        Assert.True(frames.Observe(Screen(240), At(150), At(250)));
    }

    [Fact]
    public void A_fade_too_slow_to_see_between_two_frames_is_still_motion()
    {
        var tracker = new FrameTracker(At(100));
        for (var step = 0; step < 20; step++)
        {
            var at = At(step * 16);
            Assert.False(tracker.Observe(Screen((byte)(240 - step)), at, at), $"frame {step}");
        }
    }

    [Fact]
    public void Waiting_ends_with_an_answer_at_its_timeout_and_with_a_failure_at_the_calls()
    {
        static CoreCall CallWith(int ms) => new("settle", At(ms), new CancelToken());
        byte grey = 0;
        Thumbnail Moving() => Screen(grey = unchecked((byte)(grey + 60)));
        var result = CoreFrames.WaitUntilStill(
            new SettleParams { QuietMs = 1000, TimeoutMs = 40 },
            CallWith(60_000),
            Moving
        );
        Assert.False(result.Settled);
        Assert.True(result.WaitedMs >= 40.0 && result.Frames > 0, result.ToString());
        var parameters = new SettleParams { QuietMs = 1000, TimeoutMs = 60_000 };
        var failure = Assert
            .Throws<DriverFailureException>(() => CoreFrames.WaitUntilStill(parameters, CallWith(20), Moving))
            .Failure;
        Assert.Equal((DriverErrorCode.Timeout, false), (failure.Code, failure.Delivered));
        var settled = CoreFrames.WaitUntilStill(
            new SettleParams { QuietMs = 20, TimeoutMs = 60_000 },
            CallWith(60_000),
            () => Screen(9)
        );
        Assert.True(settled.Settled && settled.Frames >= 2, settled.ToString());
    }
}
