// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Mobile.Tests.Screens;

namespace E2E.Mobile.Tests.Engine;

/// <remarks>
/// Upstream's <c>describe('video')</c> of <c>engine-video.test.ts</c>. The port's session is one attempt, so the harness's
/// <c>endAttempt</c> is the session's <c>DisposeAsync</c>, and an upstream "next attempt" is a session booted again. The engine's own
/// directory is <c>&lt;artifacts&gt;/engine</c> where upstream's handle makes a temp directory, so a recording's file is
/// <c>engine/&lt;8 hex&gt;/video.mp4</c> where upstream's is <c>e2e-agent-device-video-*/video-&lt;8 hex&gt;.mp4</c>.
/// </remarks>
public sealed class VideoTests : IDisposable
{
    private readonly string _artifactsDir = Directory.CreateTempSubdirectory("e2e-mobile-video-").FullName;

    public void Dispose() => Directory.Delete(_artifactsDir, recursive: true);

    /// <summary>The file the last recording start asked the device to write.</summary>
    private static string Requested(Harness h) =>
        h
            .Fake.Calls.FindLast(call =>
                call.Method == DeviceMethods.RecordingRecord && call.Args!["action"]!.GetValue<string>() == "start"
            )!
            .Args!["path"]!.GetValue<string>();

    private string EngineDir => Path.Combine(_artifactsDir, "engine");

    private static JsonObject Selection(string json) => (JsonObject)JsonNode.Parse(json)!;

    private static void Recorder(Harness h, string? finalizeAt = null)
    {
        string? requested = null;
        h.Fake.Respond(DeviceMethods.RecordingRecord, options =>
        {
            if (options!["action"]!.GetValue<string>() == "start")
            {
                requested = options["path"]!.GetValue<string>();
                return new JsonObject
                {
                    ["recording"] = "started",
                    ["outPath"] = finalizeAt ?? requested,
                    ["sessionStateDir"] = "/tmp",
                    ["showTouches"] = true,
                };
            }

            var written = finalizeAt ?? requested!;
            File.WriteAllText(written, "mp4 bytes");
            return new JsonObject
            {
                ["recording"] = "stopped",
                ["outPath"] = written,
                ["artifacts"] = new JsonArray(),
                ["durationMs"] = 1200,
                ["showTouches"] = true,
            };
        });
    }

    private static int Records(Harness h) => h.Fake.Methods().Count(method => method == DeviceMethods.RecordingRecord);

    private void AssertStart(Harness h, string selection, bool hideTouches = true)
    {
        var expected = Selection(selection);
        expected["action"] = "start";
        expected["path"] = Requested(h);
        expected["quality"] = "medium";
        expected["recordingScope"] = "device";
        if (hideTouches)
        {
            expected["hideTouches"] = true;
        }

        Assert.True(
            JsonNode.DeepEquals(expected, h.Fake.LastArgs(DeviceMethods.RecordingRecord)),
            h.Fake.LastArgs(DeviceMethods.RecordingRecord)?.ToJsonString()
        );

        // A file of the recording's own, in a directory of its own below the engine's.
        Assert.Matches(
            @"[\\/]engine[\\/][0-9a-f]{8}[\\/]video\.mp4\z",
            h.Fake.LastArgs(DeviceMethods.RecordingRecord)!["path"]!.GetValue<string>()
        );
    }

    private static void AssertStop(Harness h, string selection)
    {
        var expected = Selection(selection);
        expected["action"] = "stop";
        Assert.True(
            JsonNode.DeepEquals(expected, h.Fake.LastArgs(DeviceMethods.RecordingRecord)),
            h.Fake.LastArgs(DeviceMethods.RecordingRecord)?.ToJsonString()
        );
    }

    [Fact]
    public async Task Starts_and_stops_the_device_recorder_into_a_file_of_the_handles_own_returns_it_as_a_Blob_and_removes_it_with_the_handle()
    {
        var h = Harness.Create();
        Recorder(h);
        var session = await OpenAttempt(h, _artifactsDir);

        // Nothing recording yet: nothing to stop, and no device command spent on it.
        Assert.Empty(await session.StopVideoAsync(CancellationToken.None));
        Assert.Equal(0, Records(h));
        await session.StartVideoAsync(CancellationToken.None);
        AssertStart(h, """{"platform":"ios"}""");
        var segments = await session.StopVideoAsync(CancellationToken.None);
        AssertStop(h, """{"platform":"ios"}""");
        var segment = Assert.IsType<VideoFile>(Assert.Single(segments));
        Assert.Equal("video/mp4", segment.Data.Type);
        Assert.True(
            DateTime.TryParse(segment.StartedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _)
        );
        Assert.Equal("mp4 bytes", await ReadAsync(segment));

        // The file stays for the session to stream out until the attempt ends, and goes with the recording's directory.
        Assert.True(File.Exists(Requested(h)));
        await session.DisposeAsync();
        Assert.Equal(2, Records(h));
        Assert.False(Directory.Exists(Path.GetDirectoryName(Requested(h))));
    }

    [Theory]
    [InlineData(
        true,
        """{"recording":"stopped","outPath":"/missing.mp4","artifacts":[],"durationMs":1,"showTouches":true,"recordOnlySession":true}""",
        "NODE_STALE"
    )]
    [InlineData(
        true,
        """{"recording":"stopped","reason":"boot-ended","recorder":"confirmed","artifactStatus":"unavailable","artifacts":[],"warning":"rebooted"}""",
        "NODE_STALE"
    )]
    [InlineData(
        false,
        """{"recording":"stopped","reason":"boot-ended","recorder":"confirmed","artifactStatus":"unavailable","artifacts":[],"warning":"rebooted"}""",
        null
    )]
    public async Task Refs_are_stale_only_when_the_start_made_a_record_only_session(
        bool recordOnlySession,
        string stoppedJson,
        string? code
    )
    {
        var h = Harness.Create();
        h.Fake.Respond(DeviceMethods.RecordingRecord, options => options!["action"]!.GetValue<string>() == "start"
                ? new JsonObject
                {
                    ["recording"] = "started",
                    ["outPath"] = "/missing.mp4",
                    ["showTouches"] = true,
                    ["recordOnlySession"] = JsonValue.Create(recordOnlySession),
                }
                : Selection(stoppedJson));
        var session = await OpenAttempt(h, _artifactsDir);
        var about = await Observed(session, "About");
        await session.StartVideoAsync(CancellationToken.None);
        Assert.Empty(await session.StopVideoAsync(CancellationToken.None));
        Func<Task> tap = () => session.PerformAsync(about, new LocatorAction.Tap(), CancellationToken.None);
        if (code is null)
        {
            await tap();
        }
        else
        {
            var stale = await Assert.ThrowsAsync<EngineException>(tap);
            Assert.Equal(code, stale.Code);
        }
    }

    [Fact]
    public async Task Records_again_on_the_same_handle_into_a_file_of_its_own()
    {
        var h = Harness.Create();
        Recorder(h);
        var session = await OpenAttempt(h, _artifactsDir);
        var files = new List<string>();
        for (var recording = 0; recording < 2; recording++)
        {
            await session.StartVideoAsync(CancellationToken.None);
            var segment = Assert.IsType<VideoFile>(Assert.Single(await session.StopVideoAsync(CancellationToken.None)));
            Assert.Equal("video/mp4", segment.Data.Type);
            Assert.True(
                DateTime.TryParse(segment.StartedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _)
            );
            files.Add(Requested(h));
        }

        // Each recording gets a file of its own, in a directory of its own below the engine's.
        Assert.Equal(2, files.Distinct().Count());
        Assert.Equal(
            files.Select(file => Path.GetDirectoryName(file)!).Order(StringComparer.Ordinal),
            Directory.GetDirectories(EngineDir).Order(StringComparer.Ordinal)
        );
        Assert.All(files, file => Assert.True(File.Exists(file)));
        Assert.Equal(4, Records(h));

        // Nothing is left recording for the attempt's end to stop.
        await session.DisposeAsync();
        Assert.Equal(4, Records(h));
    }

    [Theory]
    [InlineData(
        MobilePlatform.Ios,
        "73329AAC-8EB6-4AAD-B33C-8A8E911CD2A6",
        """{"platform":"ios","udid":"73329AAC-8EB6-4AAD-B33C-8A8E911CD2A6"}"""
    )]
    [InlineData(MobilePlatform.Android, "emulator-5554", """{"platform":"android","serial":"emulator-5554"}""")]
    [InlineData(MobilePlatform.Ios, "iPhone 17 Pro", """{"platform":"ios","device":"iPhone 17 Pro"}""")]
    public async Task Records_and_stops_on_the_pinned_platform_device_after_closeApp_ends_the_previous_session(
        MobilePlatform platform,
        string device,
        string selection
    )
    {
        var h = Harness.Create(options => options with { Platform = platform, Device = device });
        Recorder(h);
        var first = await OpenAttempt(h, _artifactsDir);
        await first.Surface.CloseAppAsync(CancellationToken.None);
        await first.DisposeAsync();
        var second = await OpenAttempt(h, _artifactsDir);
        await second.StartVideoAsync(CancellationToken.None);
        AssertStart(h, selection);
        await second.StopVideoAsync(CancellationToken.None);
        AssertStop(h, selection);
    }

    /// <summary>How agent-device's daemon answers a stop when the session holds no recording.</summary>
    private static AgentDeviceError NoActiveRecording() => new("INVALID_ARGS", "no active recording");

    /// <summary>The client's transport gave up on a request it had sent: the daemon never answered, and may still be starting the recorder.</summary>
    private static AgentDeviceError TimedOutAfterSend() =>
        new(
            "COMMAND_FAILED",
            "Daemon request timed out",
            new Dictionary<string, object?> { ["reason"] = "daemon_transport_timeout", ["daemonRequestSent"] = true }
        );

    /// <summary>
    /// Failures agent-device 0.22.0 raises for a request it had sent, with no <c>daemonRequestSent</c> on them: a reply it could not read or
    /// parse, which it stamps <c>dispatched: 'no'</c> for a <c>record</c>, and a request it cancelled after writing it.
    /// </summary>
    private static AgentDeviceError ReplyUnread() =>
        new(
            "COMMAND_FAILED",
            "Failed to read daemon response",
            new Dictionary<string, object?> { ["reason"] = "daemon_response_read_failure", ["dispatched"] = "no" }
        );

    private static AgentDeviceError ReplyInvalid() =>
        new(
            "COMMAND_FAILED",
            "Invalid daemon response",
            new Dictionary<string, object?> { ["reason"] = "daemon_response_invalid", ["dispatched"] = "no" }
        );

    private static AgentDeviceError CancelledAfterSend() =>
        new(
            "COMMAND_FAILED",
            "request canceled",
            new Dictionary<string, object?> { ["reason"] = "request_canceled", ["dispatched"] = "unknown" }
        );

    /// <summary>
    /// A device whose first start fails with <paramref name="failure"/>, recording or not as <paramref name="adopted"/> says, and whose later
    /// starts succeed. A stop answers as the daemon does: the file when it holds a recording, a refusal when not.
    /// </summary>
    private static void FailingFirstStart(Harness h, Func<AgentDeviceError> failure, bool adopted)
    {
        var live = false;
        var failStart = true;
        h.Fake.Respond(DeviceMethods.RecordingRecord, options =>
        {
            if (options!["action"]!.GetValue<string>() == "stop")
            {
                if (!live)
                {
                    throw NoActiveRecording();
                }

                live = false;
                File.WriteAllText(Requested(h), "mp4 bytes");
                return new JsonObject
                {
                    ["recording"] = "stopped",
                    ["outPath"] = Requested(h),
                    ["artifacts"] = new JsonArray(),
                    ["durationMs"] = 1,
                    ["showTouches"] = true,
                };
            }

            if (failStart)
            {
                failStart = false;
                live = adopted;
                throw failure();
            }

            live = true;
            return new JsonObject
            {
                ["recording"] = "started",
                ["outPath"] = options["path"]!.GetValue<string>(),
                ["sessionStateDir"] = "/tmp",
                ["showTouches"] = true,
            };
        });
    }

    private static int StopCalls(Harness h) =>
        h.Fake.Calls.Count(call =>
            call.Method == DeviceMethods.RecordingRecord && call.Args!["action"]!.GetValue<string>() == "stop"
        );

    private static async Task<VideoFile> OnlySegment(Task<IReadOnlyList<VideoSegment>> stopping) =>
        Assert.IsType<VideoFile>(Assert.Single(await stopping));

    [Fact]
    public async Task Forgets_a_start_the_device_refused_once_a_stop_finds_nothing_recording_and_starts_a_later_recording()
    {
        var h = Harness.Create();
        FailingFirstStart(h, () => new AgentDeviceError("COMMAND_FAILED", "recorder unavailable"), adopted: false);
        var session = await OpenAttempt(h, _artifactsDir);
        var refused = await Assert.ThrowsAsync<EngineException>(() => session.StartVideoAsync(CancellationToken.None));
        Assert.Contains("recorder unavailable", refused.Message, StringComparison.Ordinal);

        // The stop core sends after a failed start asks the device, which confirms the refusal.
        Assert.Empty(await session.StopVideoAsync(CancellationToken.None));
        Assert.Equal(1, StopCalls(h));
        await session.StartVideoAsync(CancellationToken.None);
        await OnlySegment(session.StopVideoAsync(CancellationToken.None));
        Assert.Equal(4, Records(h));

        // Nothing is left marked for the handle's close to stop.
        await session.DisposeAsync();
        Assert.Equal(4, Records(h));
    }

    [Fact]
    public async Task Forgets_a_start_whose_request_never_left_the_client_with_no_stop_spent_on_it()
    {
        var h = Harness.Create();
        FailingFirstStart(
            h,
            () =>
                new AgentDeviceError(
                    "COMMAND_FAILED",
                    "Failed to communicate with daemon",
                    new Dictionary<string, object?>
                    {
                        ["reason"] = "daemon_transport_failure",
                        ["daemonRequestSent"] = false,
                    }
                ),
            adopted: false
        );
        var session = await OpenAttempt(h, _artifactsDir);
        var failure = await Assert.ThrowsAsync<EngineException>(() => session.StartVideoAsync(CancellationToken.None));
        Assert.Contains("Failed to communicate with daemon", failure.Message, StringComparison.Ordinal);
        Assert.Empty(await session.StopVideoAsync(CancellationToken.None));
        Assert.Equal(0, StopCalls(h));
        await session.StartVideoAsync(CancellationToken.None);
        await OnlySegment(session.StopVideoAsync(CancellationToken.None));
    }

    public static TheoryData<string, Func<AgentDeviceError>> AdoptedFailures =>
        new()
        {
            {
                "the daemon failed after it adopted the recording",
                () =>
                    new AgentDeviceError(
                        "COMMAND_FAILED",
                        "ENOENT: no such file or directory, mkdir '/state/sessions/default'"
                    )
            },
            { "the request timed out after it was sent", TimedOutAfterSend },
            { "the reply to a sent request could not be read", ReplyUnread },
        };

    [Theory]
    [MemberData(nameof(AdoptedFailures))]
    public async Task Stops_a_recording_the_device_began_when_its_start_failed_with_a_live_signal(
        string why,
        Func<AgentDeviceError> failure
    )
    {
        _ = why;
        var h = Harness.Create();
        FailingFirstStart(h, failure, adopted: true);
        var session = await OpenAttempt(h, _artifactsDir);
        var failed = await Assert.ThrowsAsync<EngineException>(() => session.StartVideoAsync(CancellationToken.None));
        Assert.Equal(EngineErrorCodes.EngineFailure, failed.Code);

        // Still marked: a second recording cannot start over the one the device may hold.
        var second = await Assert.ThrowsAsync<EngineException>(() => session.StartVideoAsync(CancellationToken.None));
        Assert.Equal(EngineErrorCodes.InvalidState, second.Code);
        await OnlySegment(session.StopVideoAsync(CancellationToken.None));
        AssertStop(h, """{"platform":"ios"}""");

        // Stopped, so the recorder is free again.
        await session.StartVideoAsync(CancellationToken.None);
        await OnlySegment(session.StopVideoAsync(CancellationToken.None));

        // The handle's close stops one no caller stopped.
        var closed = Harness.Create();
        FailingFirstStart(closed, failure, adopted: true);
        var closing = await OpenAttempt(closed, _artifactsDir);
        var closedFailure = await Assert.ThrowsAsync<EngineException>(() =>
            closing.StartVideoAsync(CancellationToken.None)
        );
        Assert.Equal(EngineErrorCodes.EngineFailure, closedFailure.Code);
        await closing.DisposeAsync();
        Assert.Equal(1, StopCalls(closed));
    }

    public static TheoryData<string, Func<AgentDeviceError>, string> UnansweredFailures =>
        new()
        {
            { "the request timed out", TimedOutAfterSend, "Daemon request timed out" },
            { "the reply could not be read", ReplyUnread, "Failed to read daemon response" },
            { "the reply was not valid", ReplyInvalid, "Invalid daemon response" },
            { "the request was cancelled after it was written", CancelledAfterSend, "request canceled" },
        };

    [Theory]
    [MemberData(nameof(UnansweredFailures))]
    public async Task Keeps_a_start_left_unanswered_after_it_was_sent_marked_while_a_stop_finds_nothing_recording_yet(
        string why,
        Func<AgentDeviceError> failure,
        string message
    )
    {
        _ = why;
        var h = Harness.Create();
        FailingFirstStart(h, failure, adopted: false);
        var session = await OpenAttempt(h, _artifactsDir);
        var failed = await Assert.ThrowsAsync<EngineException>(() => session.StartVideoAsync(CancellationToken.None));
        Assert.Contains(message, failed.Message, StringComparison.Ordinal);

        // The daemon never answered the start, so it may land after this stop: the stop proves nothing.
        var stop = await Assert.ThrowsAsync<EngineException>(() => session.StopVideoAsync(CancellationToken.None));
        Assert.Contains("no active recording", stop.Message, StringComparison.Ordinal);
        var again = await Assert.ThrowsAsync<EngineException>(() => session.StartVideoAsync(CancellationToken.None));
        Assert.Equal(EngineErrorCodes.InvalidState, again.Code);
        await h.Engine.EndAttemptAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        Assert.Equal(2, StopCalls(h));

        // Still unconfirmed at close, so the next handle resets the session before it opens.
        var closes = h.Fake.Methods().Count(method => method == DeviceMethods.SessionsClose);
        await OpenAttempt(h, _artifactsDir);
        Assert.Equal(closes + 1, h.Fake.Methods().Count(method => method == DeviceMethods.SessionsClose));
    }

    [Fact]
    public async Task Forgets_a_start_whose_signal_was_already_aborted()
    {
        var h = Harness.Create();
        Recorder(h);
        var session = await OpenAttempt(h, _artifactsDir);
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();
        var failure = await Assert.ThrowsAsync<EngineException>(() => session.StartVideoAsync(aborted.Token));
        Assert.Equal(EngineErrorCodes.Cancelled, failure.Code);
        Assert.Equal(0, Records(h));
        await session.StartVideoAsync(CancellationToken.None);
        await OnlySegment(session.StopVideoAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Draws_the_touch_indicator_only_when_videoTouches_is_true()
    {
        var h = Harness.Create(options => options with { VideoTouches = true });
        Recorder(h);
        var session = await OpenAttempt(h, _artifactsDir);
        await session.StartVideoAsync(CancellationToken.None);
        AssertStart(h, """{"platform":"ios"}""", hideTouches: false);
    }

    [Fact]
    public async Task Moves_a_recording_the_device_finalized_elsewhere_into_place_and_stops_a_dangling_one_when_the_handle_closes()
    {
        var h = Harness.Create();
        var elsewhere = Path.Combine(_artifactsDir, "elsewhere.mp4");
        Recorder(h, elsewhere);
        var session = await OpenAttempt(h, _artifactsDir);
        await session.StartVideoAsync(CancellationToken.None);
        var segments = await session.StopVideoAsync(CancellationToken.None);
        Assert.Equal("video/mp4", Assert.IsType<VideoFile>(Assert.Single(segments)).Data.Type);
        Assert.True(File.Exists(Requested(h)));
        Assert.False(File.Exists(elsewhere));
        await session.DisposeAsync();

        // A recording still running when the attempt ends is stopped, best-effort.
        var next = await OpenAttempt(h, _artifactsDir);
        await next.StartVideoAsync(CancellationToken.None);
        var before = Records(h);
        await next.DisposeAsync();
        Assert.Equal(before + 1, Records(h));
        AssertStop(h, """{"platform":"ios"}""");
    }

    [Fact]
    public async Task Shares_a_pending_recording_stop_with_another_caller_and_the_handles_close_after_cancellation()
    {
        var h = Harness.Create();
        var finalizing = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Fake.RespondAsync(DeviceMethods.RecordingRecord, (options, _) =>
            options!["action"]!.GetValue<string>() == "start"
                ? Task.FromResult<JsonNode?>(new JsonObject { ["recording"] = "started" })
                : finalizing.Task
        );
        var session = await OpenAttempt(h, _artifactsDir);
        await session.StartVideoAsync(CancellationToken.None);
        using var controller = new CancellationTokenSource();
        var first = session.StopVideoAsync(controller.Token);
        await WaitFor(() => Records(h) == 2);
        await controller.CancelAsync();
        var cancelled = await Assert.ThrowsAsync<EngineException>(() => first);
        Assert.Equal(EngineErrorCodes.Cancelled, cancelled.Code);

        var second = session.StopVideoAsync(CancellationToken.None);
        var ending = session.DisposeAsync().AsTask();
        File.WriteAllText(Requested(h), "mp4 bytes");
        finalizing.SetResult(new JsonObject { ["recording"] = "stopped", ["recordOnlySession"] = true });
        var segment = Assert.IsType<VideoFile>(Assert.Single(await second));
        Assert.Equal("video/mp4", segment.Data.Type);
        Assert.False(string.IsNullOrEmpty(segment.StartedAt));
        await ending;
        Assert.Equal(2, Records(h));

        // A confirmed stop leaves nothing for the next attempt to stop.
        var next = await OpenAttempt(h, _artifactsDir);
        await next.StartVideoAsync(CancellationToken.None);
        await next.DisposeAsync();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task Retries_a_stop_that_rejects_promise_turns_before_cleanup_after_its_first_caller_cancels(int turns)
    {
        var h = Harness.Create();
        var failing = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stops = 0;
        h.Fake.RespondAsync(DeviceMethods.RecordingRecord, (options, _) =>
        {
            if (options!["action"]!.GetValue<string>() == "start")
            {
                return Task.FromResult<JsonNode?>(new JsonObject { ["recording"] = "started" });
            }

            return Interlocked.Increment(ref stops) == 1
                ? failing.Task
                : Task.FromResult<JsonNode?>(
                    new JsonObject { ["recording"] = "stopped", ["recordOnlySession"] = true }
                );
        });
        var session = await OpenAttempt(h, _artifactsDir);
        await session.StartVideoAsync(CancellationToken.None);
        using var controller = new CancellationTokenSource();
        var first = session.StopVideoAsync(controller.Token);
        await WaitFor(() => Volatile.Read(ref stops) == 1);
        await controller.CancelAsync();
        var cancelled = await Assert.ThrowsAsync<EngineException>(() => first);
        Assert.Equal(EngineErrorCodes.Cancelled, cancelled.Code);

        failing.SetException(new InvalidOperationException("recorder busy"));

        // Cleanup may start after the device rejects, before the session processes it.
        for (var i = 0; i < turns; i++)
        {
            await Task.Yield();
        }

        await session.DisposeAsync();
        Assert.Equal(2, Volatile.Read(ref stops));
    }

    [Fact]
    public async Task Does_not_send_a_new_recording_stop_for_a_caller_that_was_already_cancelled()
    {
        var h = Harness.Create();
        Recorder(h);
        var session = await OpenAttempt(h, _artifactsDir);
        await session.StartVideoAsync(CancellationToken.None);
        using var controller = new CancellationTokenSource();
        await controller.CancelAsync();
        var cancelled = await Assert.ThrowsAsync<EngineException>(() => session.StopVideoAsync(controller.Token));
        Assert.Equal(EngineErrorCodes.Cancelled, cancelled.Code);
        Assert.Equal(1, Records(h));
        Assert.Single(await session.StopVideoAsync(CancellationToken.None));
        Assert.Equal(2, Records(h));
    }

    [Fact]
    public async Task Removes_the_file_of_a_stop_every_caller_gave_up_on_once_it_settles_after_the_handle_closed()
    {
        var h = Harness.Create();
        var release = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Fake.RespondAsync(DeviceMethods.RecordingRecord, (options, _) =>
        {
            // The recorder writes its file as it records, so the directory is not empty when the handle closes.
            if (options!["action"]!.GetValue<string>() == "start")
            {
                File.WriteAllText(options["path"]!.GetValue<string>(), "mp4 header");
                return Task.FromResult<JsonNode?>(new JsonObject { ["recording"] = "started" });
            }

            stopRequested.TrySetResult();
            return release.Task;
        });
        var session = await OpenAttempt(h, _artifactsDir);
        await session.StartVideoAsync(CancellationToken.None);
        using var budget = new CancellationTokenSource();
        var stopping = session.StopVideoAsync(budget.Token);
        await stopRequested.Task;
        await budget.CancelAsync();
        Assert.Equal(EngineErrorCodes.Cancelled, (await Assert.ThrowsAsync<EngineException>(() => stopping)).Code);

        // The cleanup budget expires while the stop is still finalizing.
        await session.Surface.CloseAsync(TimeSpan.FromMilliseconds(50), CancellationToken.None);
        File.AppendAllText(Requested(h), "mp4 bytes");
        release.SetResult(new JsonObject { ["recording"] = "stopped" });
        await WaitFor(() => !Directory.Exists(Path.GetDirectoryName(Requested(h))));
    }

    [Fact]
    public async Task Keeps_the_files_for_a_second_caller_that_reads_the_Blob_after_the_cleanup_budget_expired()
    {
        var h = Harness.Create();
        var release = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Fake.RespondAsync(DeviceMethods.RecordingRecord, (options, _) =>
        {
            if (options!["action"]!.GetValue<string>() == "start")
            {
                return Task.FromResult<JsonNode?>(new JsonObject { ["recording"] = "started" });
            }

            stopRequested.TrySetResult();
            return release.Task;
        });
        var session = await OpenAttempt(h, _artifactsDir);
        await session.StartVideoAsync(CancellationToken.None);
        using var budget = new CancellationTokenSource();
        var first = session.StopVideoAsync(budget.Token);
        await stopRequested.Task;
        await budget.CancelAsync();
        Assert.Equal(EngineErrorCodes.Cancelled, (await Assert.ThrowsAsync<EngineException>(() => first)).Code);

        // The attempt ends and its cleanup budget runs out while the stop is still finalizing.
        var second = session.StopVideoAsync(CancellationToken.None);
        await session.Surface.CloseAsync(TimeSpan.FromMilliseconds(50), CancellationToken.None);
        File.WriteAllText(Requested(h), "mp4 bytes");
        release.SetResult(new JsonObject { ["recording"] = "stopped" });
        var segment = Assert.IsType<VideoFile>(Assert.Single(await second));
        Assert.Equal("mp4 bytes", await ReadAsync(segment));
    }

    [Fact]
    public async Task Removes_a_delivered_file_and_the_dangling_one_beside_it_when_the_handle_closes()
    {
        var h = Harness.Create();
        Recorder(h);
        var session = await OpenAttempt(h, _artifactsDir);
        await session.StartVideoAsync(CancellationToken.None);
        await session.StopVideoAsync(CancellationToken.None);
        var delivered = Requested(h);
        await session.StartVideoAsync(CancellationToken.None);
        var dangling = Requested(h);
        await session.DisposeAsync();
        Assert.False(File.Exists(delivered));
        Assert.False(File.Exists(dangling));
    }

    [Fact]
    public async Task Removes_the_file_of_a_recording_whose_stop_failed_on_the_device_once_the_handles_close_stops_it()
    {
        var h = Harness.Create();
        var failNextStop = true;
        h.Fake.Respond(DeviceMethods.RecordingRecord, options =>
        {
            if (options!["action"]!.GetValue<string>() == "start")
            {
                File.WriteAllText(options["path"]!.GetValue<string>(), "mp4 header");
                return new JsonObject { ["recording"] = "started" };
            }

            if (failNextStop)
            {
                failNextStop = false;
                throw new InvalidOperationException("recorder busy");
            }

            File.AppendAllText(Requested(h), "mp4 bytes");
            return new JsonObject { ["recording"] = "stopped" };
        });
        var session = await OpenAttempt(h, _artifactsDir);
        await session.StartVideoAsync(CancellationToken.None);

        // The call fails while its token is still live: it takes no file.
        await Assert.ThrowsAnyAsync<Exception>(() => session.StopVideoAsync(CancellationToken.None));
        await session.DisposeAsync();
        Assert.Equal(3, Records(h));
        Assert.False(Directory.Exists(Path.GetDirectoryName(Requested(h))));
    }

    [Fact]
    public async Task Closes_the_handle_and_leaves_alone_a_file_the_device_wrote_outside_the_handles_directory()
    {
        var h = Harness.Create();

        // The device names a directory of its own as the file it wrote.
        var unremovable = Directory.CreateTempSubdirectory("e2e-written-").FullName;
        try
        {
            h.Fake.Respond(DeviceMethods.RecordingRecord, options =>
                options!["action"]!.GetValue<string>() == "start"
                    ? new JsonObject { ["recording"] = "started" }
                    : new JsonObject { ["recording"] = "stopped", ["outPath"] = unremovable }
            );
            var session = await OpenAttempt(h, _artifactsDir);
            await session.StartVideoAsync(CancellationToken.None);
            await session.DisposeAsync();
            Assert.True(Directory.Exists(unremovable));
        }
        finally
        {
            Directory.Delete(unremovable, recursive: true);
        }
    }

    private static async Task<string> ReadAsync(VideoFile segment) =>
        System.Text.Encoding.UTF8.GetString(await segment.Data.ToArrayAsync(CancellationToken.None));

    private static async Task WaitFor(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "condition not reached");
            await Task.Delay(5);
        }
    }

    [Fact]
    public async Task Stops_a_start_that_outlived_its_budget_and_keeps_a_recording_whose_stop_failed_for_the_handles_close()
    {
        var h = Harness.Create();
        var release = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stops = 0;
        var failNextStop = false;
        h.Fake.RespondAsync(DeviceMethods.RecordingRecord, (options, _) =>
        {
            if (options!["action"]!.GetValue<string>() == "start")
            {
                reached.TrySetResult();
                return release.Task;
            }

            stops++;
            if (failNextStop)
            {
                failNextStop = false;
                throw new InvalidOperationException("recorder busy");
            }

            return Task.FromResult<JsonNode?>(
                new JsonObject
                {
                    ["recording"] = "stopped",
                    ["artifacts"] = new JsonArray(),
                    ["durationMs"] = 0,
                    ["showTouches"] = true,
                }
            );
        });
        var session = await OpenAttempt(h, _artifactsDir);

        // The launch budget expires while the device is still starting the recorder; the recorder comes up anyway, and ending the attempt must stop it.
        using var budget = new CancellationTokenSource();
        var starting = session.StartVideoAsync(budget.Token);
        await reached.Task;
        await budget.CancelAsync();
        await Assert.ThrowsAnyAsync<Exception>(() => starting);
        release.SetResult(
            new JsonObject
            {
                ["recording"] = "started",
                ["outPath"] = Requested(h),
                ["sessionStateDir"] = "/tmp",
                ["showTouches"] = true,
            }
        );
        await session.DisposeAsync();
        Assert.Equal(1, stops);

        // A stop that fails keeps the recording marked, so ending the attempt stops it again.
        var next = await OpenAttempt(h, _artifactsDir);
        await next.StartVideoAsync(CancellationToken.None);
        failNextStop = true;
        await Assert.ThrowsAnyAsync<Exception>(() => next.StopVideoAsync(CancellationToken.None));
        Assert.Equal(2, stops);
        await next.DisposeAsync();
        Assert.Equal(3, stops);
        AssertStop(h, """{"platform":"ios"}""");
    }
}
