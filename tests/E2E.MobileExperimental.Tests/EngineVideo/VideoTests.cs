// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Reflection;
using System.Text;
using E2E;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;

namespace E2E.MobileExperimental.Tests.EngineVideo;

/// <summary>
/// Upstream's <c>describe('video')</c> of <c>packages/mobile-experimental/tests/unit/engine-video.test.ts</c>.
/// </summary>
public sealed class VideoTests : HarnessTestBase
{
    private const string RecordingFile = @"e2e-mobile-video-[^\\/]+[\\/]video-[0-9a-f]{8}\.mp4\z";

    private static string Requested(Harness h) =>
        Assert.IsType<VideoStartParams>(h.Fake.LastArgs("startVideo")![0]).Path;

    private static List<string> VideoCalls(Harness h) =>
        [.. h.Fake.Methods().Where(method => method is "startVideo" or "stopVideo")];

    private static int Stops(Harness h) => h.Fake.Of("stopVideo").Count;

    private static Recording? RecordingOf(Harness h)
    {
        var videos = typeof(NativeMobileSurface)
            .GetField("_videos", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(h.Surface);
        return (Recording?)
            typeof(VideoRecorder)
                .GetField("_recording", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(videos);
    }

    private static VideoStopResult Finish(Harness h)
    {
        File.WriteAllText(Requested(h), "mp4 bytes");
        return new VideoStopResult { Path = Requested(h), DurationMs = 1200 };
    }

    private static void Recorder(Harness h) => h.Fake.Respond("stopVideo", () => Finish(h));

    private static VideoFile AssertFileSegment(IReadOnlyList<VideoSegment> segments)
    {
        var segment = Assert.IsType<VideoFile>(Assert.Single(segments));
        Assert.NotNull(segment.Data);
        Assert.NotNull(segment.StartedAt);
        return segment;
    }

    private static async Task<string> ReadAsync(VideoFile segment) =>
        Encoding.UTF8.GetString(await segment.Data.ToArrayAsync(CancellationToken.None));

    private static async Task WaitFor(Func<bool> condition, int timeoutMs = 10_000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (!condition())
        {
            if (Environment.TickCount64 >= deadline)
            {
                throw new TimeoutException("condition not reached");
            }

            await Task.Delay(5);
        }
    }

    private static void FailingFirstStart(Harness h, bool delivered, bool began)
    {
        var recording = false;
        var starts = 0;
        h.Fake.Respond("startVideo", () =>
        {
            starts += 1;
            recording = starts > 1 || began;
            if (starts == 1)
            {
                throw new Refusal(DriverErrorCode.EngineFailure, "the recorder did not answer", delivered: delivered);
            }

            return null;
        });
        h.Fake.Respond("stopVideo", () =>
        {
            if (!recording)
            {
                throw new Refusal(DriverErrorCode.InvalidArgument, "no video is recording");
            }

            recording = false;
            return Finish(h);
        });
    }

    [Fact]
    public async Task Starts_and_stops_the_device_recorder_into_a_file_of_the_handles_own_returns_it_as_a_Blob_and_removes_it_with_the_handle()
    {
        var h = NewHarness();
        Recorder(h);
        await h.OpenHandleAsync();
        Assert.Empty(await h.Handle.Artifacts!.StopVideo!(Harness.Operation()));
        Assert.Empty(VideoCalls(h));
        await h.Handle.Artifacts!.StartVideo!(Harness.Operation());
        var start = Assert.IsType<VideoStartParams>(h.Fake.LastArgs("startVideo")![0]);
        Assert.Matches(RecordingFile, start.Path);
        Assert.False(start.ShowTouches);
        var segments = await h.Handle.Artifacts!.StopVideo!(Harness.Operation());
        var segment = AssertFileSegment(segments);
        Assert.True(
            DateTime.TryParse(segment.StartedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _)
        );
        Assert.Equal("video/mp4", segment.Data.Type);
        Assert.Equal("mp4 bytes", await ReadAsync(segment));
        Assert.True(File.Exists(Requested(h)));
        await h.Handle.Dispose!(Harness.Cleanup());
        Assert.Equal(["startVideo", "stopVideo"], VideoCalls(h));
        Assert.False(Directory.Exists(Path.GetDirectoryName(Requested(h))!));
    }

    [Fact]
    public async Task Records_again_on_the_same_handle_into_a_file_of_its_own()
    {
        var h = NewHarness();
        Recorder(h);
        await h.OpenHandleAsync();
        var files = new List<string>();
        for (var recording = 0; recording < 2; recording++)
        {
            await h.Handle.Artifacts!.StartVideo!(Harness.Operation());
            AssertFileSegment(await h.Handle.Artifacts!.StopVideo!(Harness.Operation()));
            files.Add(Requested(h));
        }

        Assert.Equal(2, files.Distinct().Count());
        Assert.Equal(
            files.Select(file => Path.GetFileName(file)!).Order(StringComparer.Ordinal),
            Directory
                .GetFiles(Path.GetDirectoryName(files[0])!)
                .Select(file => Path.GetFileName(file)!)
                .Order(StringComparer.Ordinal)
        );
        await h.Handle.Dispose!(Harness.Cleanup());
        Assert.Equal(4, VideoCalls(h).Count);
    }

    [Fact]
    public async Task Records_on_a_handle_whose_app_is_not_open()
    {
        var h = NewHarness();
        Recorder(h);
        await h.OpenHandleAsync();
        await h.Surface.CloseApp(Harness.Operation());
        await h.Handle.Dispose!(Harness.Cleanup());
        await h.OpenAsync();
        await h.Handle.Artifacts!.StartVideo!(Harness.Operation());
        AssertFileSegment(await h.Handle.Artifacts!.StopVideo!(Harness.Operation()));
    }

    [Fact]
    public async Task Forgets_a_start_the_device_refused_with_no_stop_spent_on_it_and_starts_a_later_recording()
    {
        var h = NewHarness();
        FailingFirstStart(h, delivered: false, began: false);
        await h.OpenHandleAsync();
        var refused = await Assert.ThrowsAnyAsync<E2EException>(() =>
            h.Handle.Artifacts!.StartVideo!(Harness.Operation())
        );
        Assert.Equal("ENGINE_FAILURE", refused.Code);
        Assert.Contains("the recorder did not answer", refused.Message, StringComparison.Ordinal);
        Assert.Empty(await h.Handle.Artifacts!.StopVideo!(Harness.Operation()));
        Assert.Equal(0, Stops(h));
        await h.Handle.Artifacts!.StartVideo!(Harness.Operation());
        AssertFileSegment(await h.Handle.Artifacts!.StopVideo!(Harness.Operation()));
        await h.Handle.Dispose!(Harness.Cleanup());
        Assert.Equal(1, Stops(h));
    }

    [Fact]
    public async Task Stops_a_recording_that_a_start_which_failed_after_it_was_sent_may_have_begun()
    {
        var h = NewHarness();
        FailingFirstStart(h, delivered: true, began: true);
        await h.OpenHandleAsync();
        var first = await Assert.ThrowsAnyAsync<E2EException>(() =>
            h.Handle.Artifacts!.StartVideo!(Harness.Operation())
        );
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", first.Code);
        var second = await Assert.ThrowsAnyAsync<E2EException>(() =>
            h.Handle.Artifacts!.StartVideo!(Harness.Operation())
        );
        Assert.Equal("INVALID_STATE", second.Code);
        AssertFileSegment(await h.Handle.Artifacts!.StopVideo!(Harness.Operation()));
        await h.Handle.Artifacts!.StartVideo!(Harness.Operation());
        AssertFileSegment(await h.Handle.Artifacts!.StopVideo!(Harness.Operation()));

        var closed = NewHarness();
        FailingFirstStart(closed, delivered: true, began: true);
        await closed.OpenHandleAsync();
        var rejected = await Assert.ThrowsAnyAsync<E2EException>(() =>
            closed.Handle.Artifacts!.StartVideo!(Harness.Operation())
        );
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", rejected.Code);
        await closed.Handle.Dispose!(Harness.Cleanup());
        Assert.Equal(1, Stops(closed));
    }

    [Fact]
    public async Task Removes_the_old_video_if_reopening_fails_and_can_retry_on_the_next_handle()
    {
        var h = NewHarness();
        FailingFirstStart(h, delivered: true, began: false);
        await h.OpenHandleAsync();
        var first = await Assert.ThrowsAnyAsync<E2EException>(() =>
            h.Handle.Artifacts!.StartVideo!(Harness.Operation())
        );
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", first.Code);
        var directory = Path.GetDirectoryName(Requested(h))!;
        var stop = await Assert.ThrowsAnyAsync<E2EException>(() => h.Handle.Artifacts!.StopVideo!(Harness.Operation()));
        Assert.Contains("no video is recording", stop.Message, StringComparison.Ordinal);
        var again = await Assert.ThrowsAnyAsync<E2EException>(() =>
            h.Handle.Artifacts!.StartVideo!(Harness.Operation())
        );
        Assert.Equal("INVALID_STATE", again.Code);
        await h.Handle.Dispose!(Harness.Cleanup());
        Assert.Equal(2, Stops(h));
        h.Fake.Respond(
            "openSession",
            new Func<object?>(() => throw new Refusal(DriverErrorCode.EngineFailure, "the device could not reopen"))
        );
        var before = h.Fake.Calls.Count;
        var reopen = await Assert.ThrowsAnyAsync<E2EException>(() => h.OpenAsync());
        Assert.Contains("the device could not reopen", reopen.Message, StringComparison.Ordinal);
        Assert.Equal(["close", "openSession"], h.Fake.Methods(before).TakeLast(2).ToArray());
        Assert.False(Directory.Exists(directory));
        h.Fake.Respond("openSession", () => null);
        await h.OpenAsync();
        var config = Assert.IsType<DeviceSessionConfig>(h.Fake.LastArgs("openSession")![0]);
        Assert.Equal(Platform.Ios, config.Platform);
        Assert.Equal(FakeDriver.IPhoneId, config.DeviceId);
        await h.Handle.Artifacts!.StartVideo!(Harness.Operation());
    }

    [Fact]
    public async Task Forgets_a_start_whose_signal_was_already_aborted()
    {
        var h = NewHarness();
        Recorder(h);
        await h.OpenHandleAsync();
        var cancelled = await Assert.ThrowsAnyAsync<E2EException>(() =>
            h.Handle.Artifacts!.StartVideo!(Harness.Operation(new CancellationToken(canceled: true)))
        );
        Assert.Equal("CANCELLED", cancelled.Code);
        Assert.Empty(VideoCalls(h));
        await h.Handle.Artifacts!.StartVideo!(Harness.Operation());
        AssertFileSegment(await h.Handle.Artifacts!.StopVideo!(Harness.Operation()));
    }

    [Fact]
    public async Task Draws_the_touch_indicator_only_when_videoTouches_is_true()
    {
        var h = NewHarness(new HarnessOptions { VideoTouches = true });
        Recorder(h);
        await h.OpenHandleAsync();
        await h.Handle.Artifacts!.StartVideo!(Harness.Operation());
        var start = Assert.IsType<VideoStartParams>(h.Fake.LastArgs("startVideo")![0]);
        Assert.Matches(RecordingFile, start.Path);
        Assert.True(start.ShowTouches);
    }

    [Fact]
    public async Task Shares_a_pending_recording_stop_with_another_caller_and_the_handles_close_after_cancellation()
    {
        var h = NewHarness();
        var written = new Deferred();
        h.Fake.RespondAsync("stopVideo", async () =>
        {
            await written.Promise;
            return Finish(h);
        });
        await h.OpenHandleAsync();
        await h.Handle.Artifacts!.StartVideo!(Harness.Operation());
        using var controller = new CancellationTokenSource();
        var first = h.Handle.Artifacts!.StopVideo!(Harness.Operation(controller.Token));
        await WaitFor(() => Stops(h) == 1);
        await controller.CancelAsync();
        var cancelled = await Assert.ThrowsAnyAsync<E2EException>(() => first);
        Assert.Equal("CANCELLED", cancelled.Code);

        var second = h.Handle.Artifacts!.StopVideo!(Harness.Operation());
        var ending = h.Handle.Dispose!(Harness.Cleanup());
        written.Resolve();
        AssertFileSegment(await second);
        await ending;
        Assert.Equal(1, Stops(h));

        await h.OpenAsync();
        Assert.DoesNotContain("close", h.Fake.Methods());
        await h.Handle.Artifacts!.StartVideo!(Harness.Operation());
    }

    [Fact]
    public async Task Removes_the_file_of_a_stop_every_caller_gave_up_on_once_it_settles_after_the_handle_closed()
    {
        var h = NewHarness();
        var written = new Deferred();
        h.Fake.Respond("startVideo", args =>
        {
            File.WriteAllText(args.Arg<VideoStartParams>(0).Path, "mp4 header");
            return null;
        });
        h.Fake.RespondAsync("stopVideo", async () =>
        {
            await written.Promise;
            File.AppendAllText(Requested(h), "mp4 bytes");
            return new VideoStopResult { Path = Requested(h), DurationMs = 1 };
        });
        await h.OpenHandleAsync();
        await h.Handle.Artifacts!.StartVideo!(Harness.Operation());
        using var budget = new CancellationTokenSource();
        var stopping = h.Handle.Artifacts!.StopVideo!(Harness.Operation(budget.Token));
        await WaitFor(() => Stops(h) == 1);
        await budget.CancelAsync();
        var cancelled = await Assert.ThrowsAnyAsync<E2EException>(() => stopping);
        Assert.Equal("CANCELLED", cancelled.Code);
        await h.Handle.Dispose!(new EngineDisposeOptions { Signal = new CancellationToken(canceled: true) });
        var directory = Path.GetDirectoryName(Requested(h))!;
        written.Resolve();
        await WaitFor(() => !Directory.Exists(directory));
    }

    [Fact]
    public async Task Removes_the_file_of_a_recording_whose_stop_failed_on_the_device_once_the_handles_close_stops_it()
    {
        var h = NewHarness();
        h.Fake.Respond("startVideo", args =>
        {
            File.WriteAllText(args.Arg<VideoStartParams>(0).Path, "mp4 header");
            return null;
        });
        h.Fake.Respond("stopVideo", () =>
        {
            if (Stops(h) == 1)
            {
                throw new Refusal(DriverErrorCode.EngineFailure, "recorder busy");
            }

            return Finish(h);
        });
        await h.OpenHandleAsync();
        await h.Handle.Artifacts!.StartVideo!(Harness.Operation());
        await Assert.ThrowsAnyAsync<E2EException>(() => h.Handle.Artifacts!.StopVideo!(Harness.Operation()));
        await h.Handle.Dispose!(Harness.Cleanup());
        Assert.Equal(2, Stops(h));
        Assert.False(Directory.Exists(Path.GetDirectoryName(Requested(h))!));
    }

    [Fact]
    public async Task Keeps_the_destination_for_the_next_handle_when_the_recorder_times_out_during_close()
    {
        var h = NewHarness(new HarnessOptions { Platform = E2E.MobileExperimental.Core.Platform.Android });
        h.Fake.Respond("stopVideo", () =>
        {
            if (Stops(h) < 3)
            {
                throw new Refusal(DriverErrorCode.Timeout, "the recorder is still finishing");
            }

            return Finish(h);
        });
        await h.OpenHandleAsync();
        await h.Handle.Artifacts!.StartVideo!(Harness.Operation());
        var directory = Path.GetDirectoryName(Requested(h))!;
        var timeout = await Assert.ThrowsAnyAsync<E2EException>(() =>
            h.Handle.Artifacts!.StopVideo!(Harness.Operation())
        );
        Assert.Equal("OPERATION_TIMEOUT", timeout.Code);
        await h.Handle.Dispose!(Harness.Cleanup());
        Assert.True(Directory.Exists(directory));

        await h.OpenAsync();
        Assert.DoesNotContain("close", h.Fake.Methods());
        Assert.False(Directory.Exists(directory));
        await h.Handle.Artifacts!.StartVideo!(Harness.Operation());
        AssertFileSegment(await h.Handle.Artifacts!.StopVideo!(Harness.Operation()));
    }

    [Fact]
    public async Task Records_again_after_a_stop_that_lost_the_recording_for_good()
    {
        var h = NewHarness();
        h.Fake.Respond("stopVideo", () =>
        {
            if (Stops(h) == 1)
            {
                throw new Refusal(DriverErrorCode.EngineFailure, "the recording has no index", delivered: true);
            }

            return Finish(h);
        });
        await h.OpenHandleAsync();
        await h.Handle.Artifacts!.StartVideo!(Harness.Operation());
        var lost = await Assert.ThrowsAnyAsync<E2EException>(() => h.Handle.Artifacts!.StopVideo!(Harness.Operation()));
        Assert.Contains("the recording has no index", lost.Message, StringComparison.Ordinal);
        await h.Handle.Artifacts!.StartVideo!(Harness.Operation());
        AssertFileSegment(await h.Handle.Artifacts!.StopVideo!(Harness.Operation()));
    }

    /// <summary>
    /// Partial: the port awaits the rejected stop before disposing to mirror upstream core's handle teardown order,
    /// so cleanup overlapping a still-pending rejection is not exercised.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task Partial_Retries_a_stop_that_rejects_promise_turns_before_cleanup_after_its_first_caller_cancels(
        int turns
    )
    {
        var h = NewHarness();
        var busy = new Deferred();
        h.Fake.RespondAsync("stopVideo", async () =>
        {
            if (Stops(h) > 1)
            {
                return Finish(h);
            }

            await busy.Promise;
            throw new Refusal(DriverErrorCode.EngineFailure, "recorder busy");
        });
        await h.OpenHandleAsync();
        await h.Handle.Artifacts!.StartVideo!(Harness.Operation());
        using var controller = new CancellationTokenSource();
        var first = h.Handle.Artifacts!.StopVideo!(Harness.Operation(controller.Token));
        await WaitFor(() => Stops(h) == 1);
        await controller.CancelAsync();
        var cancelled = await Assert.ThrowsAnyAsync<E2EException>(() => first);
        Assert.Equal("CANCELLED", cancelled.Code);

        busy.Resolve();
        if (RecordingOf(h)?.Stopping is { } stopping)
        {
            _ = await Record.ExceptionAsync(() => stopping);
        }

        for (var i = 0; i < turns; i++)
        {
            await Task.Yield();
        }

        await h.Handle.Dispose!(Harness.Cleanup());
        Assert.Equal(2, Stops(h));
    }

    [Fact]
    public async Task Does_not_send_a_new_recording_stop_for_a_caller_that_was_already_cancelled()
    {
        var h = NewHarness();
        Recorder(h);
        await h.OpenHandleAsync();
        await h.Handle.Artifacts!.StartVideo!(Harness.Operation());
        var cancelled = await Assert.ThrowsAnyAsync<E2EException>(() =>
            h.Handle.Artifacts!.StopVideo!(Harness.Operation(new CancellationToken(canceled: true)))
        );
        Assert.Equal("CANCELLED", cancelled.Code);
        Assert.Equal(0, Stops(h));
        Assert.Single(await h.Handle.Artifacts!.StopVideo!(Harness.Operation()));
        Assert.Equal(1, Stops(h));
    }

    [Fact]
    public async Task Stops_a_start_that_outlived_its_budget_when_the_handle_closes()
    {
        var h = NewHarness();
        var begun = new Deferred();
        h.Fake.RespondAsync("startVideo", async () =>
        {
            await begun.Promise;
            return null;
        });
        Recorder(h);
        await h.OpenHandleAsync();
        using var budget = new CancellationTokenSource();
        var starting = h.Handle.Artifacts!.StartVideo!(Harness.Operation(budget.Token));
        await budget.CancelAsync();
        await Assert.ThrowsAnyAsync<E2EException>(() => starting);
        begun.Resolve();
        await h.Handle.Dispose!(Harness.Cleanup());
        Assert.Equal(1, Stops(h));
    }

    [Fact]
    public async Task Closes_the_device_within_the_cleanup_budget_when_the_recorder_never_finishes_its_stop()
    {
        var clock = new TestClock { ManualTimers = true };
        var h = NewHarness(new HarnessOptions { Time = clock });
        h.Fake.RespondAsync("stopVideo", () => new TaskCompletionSource<object?>().Task);
        await h.OpenHandleAsync();
        await h.Handle.Artifacts!.StartVideo!(Harness.Operation());
        var directory = Path.GetDirectoryName(Requested(h))!;
        var before = h.Fake.Calls.Count;
        var disposing = h.Worker.Dispose(Harness.Cleanup() with { Timeout = TimeSpan.FromMilliseconds(20) });
        await WaitFor(() => h.Fake.Of("stopVideo").Count > 0);
        clock.Advance(10);
        await WaitFor(() => h.Fake.Of("close").Count > 0);
        await WaitFor(() => !Directory.Exists(directory));
        clock.Advance(10);
        await disposing;
        Assert.Equal(["stopVideo", "close"], h.Fake.Methods(before));
        Assert.False(Directory.Exists(directory));
    }

    [Fact]
    public async Task Removes_the_video_directory_when_stop_times_out_and_native_close_fails()
    {
        var h = NewHarness();
        h.Fake.Respond(
            "stopVideo",
            new Func<object?>(() => throw new Refusal(DriverErrorCode.Timeout, "the recorder is still finishing"))
        );
        h.Fake.Respond(
            "close",
            new Func<object?>(() =>
                throw new Refusal(DriverErrorCode.EngineFailure, "the keyboard could not be restored")
            )
        );
        await h.OpenHandleAsync();
        await h.Handle.Artifacts!.StartVideo!(Harness.Operation());
        var directory = Path.GetDirectoryName(Requested(h))!;
        await h.Worker.Dispose(Harness.Cleanup() with { Timeout = TimeSpan.FromMilliseconds(2_000) });
        Assert.False(Directory.Exists(directory));
    }
}
