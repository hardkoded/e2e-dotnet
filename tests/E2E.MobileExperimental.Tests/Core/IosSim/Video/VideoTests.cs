// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosSim;
using CoreCall = E2E.MobileExperimental.Core.Call;
using CoreRecording = E2E.MobileExperimental.Core.IosSim.Recording;

namespace E2E.MobileExperimental.Tests.Core.IosSim.Video;

/// <summary>Upstream's <c>ios_sim/video.rs</c> tests.</summary>
public sealed class VideoTests
{
    private static CoreCall Call(string label, int milliseconds) =>
        new(label, TimeSpan.FromMilliseconds(milliseconds), new CancelToken());

    [Fact]
    public void a_recording_that_ends_after_its_call_is_there_for_the_next_one()
    {
        var (end, ended) = Mpsc.Channel<VideoEnd>(1);
        using var keptEnd = end;
        CoreRecording? running = new CoreRecording("/tmp/a.mp4", null, ended);
        DriverFailureException? failure = null;
        try
        {
            _ = CoreRecording.End(ref running, Call("stopVideo", 0));
        }
        catch (DriverFailureException caught)
        {
            failure = caught;
        }

        Assert.NotNull(failure);
        Assert.Equal(
            (DriverErrorCode.Timeout, false, true),
            (failure.Failure.Code, failure.Failure.Delivered, running is not null)
        );
        end.Send(VideoEnd.Ok(TimeSpan.FromMilliseconds(1200)));
        var result = CoreRecording.End(ref running, Call("stopVideo", 60_000));
        Assert.Equal(("/tmp/a.mp4", 1200.0), (result.Path, result.DurationMs));
        Assert.Null(running);
    }

    [Fact]
    public async Task a_session_that_ends_waits_for_a_file_whose_stop_ran_out_of_time()
    {
        var (end, ended) = Mpsc.Channel<VideoEnd>(0);
        var recording = new CoreRecording("/tmp/a.mp4", null, ended);
        var finishing = Task.Run(() => end.Send(VideoEnd.Ok(TimeSpan.Zero)));
        recording.Dispose();
        await finishing.WaitAsync(TimeSpan.FromSeconds(5));
        end.Dispose();
    }

    [Fact]
    public void a_recording_that_failed_is_over_and_its_failure_says_so()
    {
        var call = Call("stopVideo", 60_000);
        foreach (
            var outcome in new VideoEnd?[] { new VideoEnd(default, DriverFailure.Engine("the disk is full")), null }
        )
        {
            var (end, ended) = Mpsc.Channel<VideoEnd>(1);
            if (outcome is not null)
            {
                end.Send(outcome);
            }

            end.Dispose();
            CoreRecording? running = new CoreRecording("/tmp/a.mp4", null, ended);
            DriverFailureException? failure = null;
            try
            {
                _ = CoreRecording.End(ref running, call);
            }
            catch (DriverFailureException caught)
            {
                failure = caught;
            }

            Assert.NotNull(failure);
            Assert.Equal(
                (DriverErrorCode.EngineFailure, true, true),
                (failure.Failure.Code, failure.Failure.Delivered, running is null)
            );
        }
    }

    [Fact]
    public void a_transform_puts_each_corner_where_the_turned_picture_has_it()
    {
        static (double X, double Y) Corner(Orientation to, double x, double y)
        {
            var transform = CoreRecording.Transform.Turning(to, 100.0, 200.0);
            return (transform.A * x + transform.C * y + transform.Tx, transform.B * x + transform.D * y + transform.Ty);
        }

        static ((double, double), (double, double)) Corners(Orientation to) =>
            (Corner(to, 0.0, 0.0), Corner(to, 0.0, 200.0));

        Assert.Equal(((0.0, 0.0), (0.0, 200.0)), Corners(Orientation.Portrait));
        Assert.Equal(((100.0, 200.0), (100.0, 0.0)), Corners(Orientation.PortraitUpsideDown));
        Assert.Equal(((0.0, 100.0), (200.0, 100.0)), Corners(Orientation.LandscapeLeft));
        Assert.Equal(((200.0, 0.0), (0.0, 0.0)), Corners(Orientation.LandscapeRight));
    }

    [Fact]
    public void a_mark_at_the_edge_stays_in_the_picture()
    {
        var stride = 40 * 4;
        var pixels = new byte[stride * 40];
        var pinned = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            CoreRecording.DrawMark(pinned.AddrOfPinnedObject(), stride, 40, new Point(39.0, 0.0), 10.0);
        }
        finally
        {
            pinned.Free();
        }

        byte At(int x, int y) => pixels[(y * stride) + (x * 4)];
        Assert.True(At(38, 1) > 0 && At(20, 20) == 0 && At(0, 1) == 0, "it does not wrap to the next row");
    }
}
