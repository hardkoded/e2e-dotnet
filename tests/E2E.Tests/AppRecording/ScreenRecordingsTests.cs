// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Reflection;
using E2E.Engine;
using E2E.Reports;
using E2E.Tests.ScreenPinning;
using Microsoft.Extensions.Time.Testing;

namespace E2E.Tests.AppRecording;

/// <summary>
/// <c>describe('screen recordings')</c> of upstream <c>tests/unit/app-recording.test.ts</c>: <c>screen.startRecording</c> /
/// <c>screen.stopRecording</c> over the engine's one recorder, with spans moved into <c>recordings/</c>, the attempt's video and a span
/// never sharing it, and a failed start leaving nothing held.
/// </summary>
public sealed class ScreenRecordingsTests : IDisposable
{
    private const string StartedAt = "2026-10-27T10:00:00.000Z";

    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-app-recording-").FullName;
    private readonly List<string> _calls = [];
    private readonly List<(ArtifactKind Kind, string Path, DateTimeOffset? StartedAt)> _registered = [];
    private readonly List<string> _linked = [];

    // What the next stopVideo writes into the attempt directory and returns; an https URL is a provider's link.
    private IReadOnlyList<string> _written = ["video/video.webm"];
    private bool _failStart;

    // When set, a stopVideo waits for it before answering, as a slow engine stop does.
    private TaskCompletionSource? _stopGate;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private SessionRecordings Recordings(bool video = true, string target = "web") =>
        E2E.Recordings.SessionRecordings(Session(video), target);

    /// <summary>The target session, whose <c>artifacts</c> has the video hooks when <paramref name="video"/>; upstream's <c>startVideo</c> and <c>stopVideo</c> are absent without them.</summary>
    private ITargetSession Session(bool video)
    {
        var session = DispatchProxy.Create<ITargetSession, SessionProxy>();
        ((SessionProxy)(object)session).Artifacts = new FakeArtifacts(this, video);
        return session;
    }

    private FakeSink Sink() => new(this);

    [Fact]
    public async Task Moves_each_span_into_recordings_numbered_per_session_and_returns_absolute_paths()
    {
        var recordings = Recordings();
        await recordings.StartSpanAsync("dialog opens", default);
        Assert.True(recordings.SpanRunning);
        var first = await recordings.StopSpanAsync(Sink(), default);
        Assert.Equal(
            [
                new RecordedVideoFile
                {
                    Path = Path.Combine(_dir, "recordings", "001-dialog_opens.webm"),
                    StartedAt = StartedAt,
                },
            ],
            first.Videos
        );
        Assert.False(File.Exists(Path.Combine(_dir, "video", "video.webm")));

        _written = ["video/video-part2.webm", "video/video-part3.webm"];
        await recordings.StartSpanAsync(null, default);
        var second = await recordings.StopSpanAsync(Sink(), default);
        Assert.Equal(
            [Path.Combine("recordings", "002-recording.webm"), Path.Combine("recordings", "002-recording-part2.webm")],
            second.Videos.Select(video =>
                video is RecordedVideoFile file ? Path.GetRelativePath(_dir, file.Path) : ((RecordedVideoLink)video).Url
            )
        );
        Assert.Equal(["artifact-2", "artifact-3"], second.Ids);
        Assert.Equal(
            [ArtifactKind.Video, ArtifactKind.Video, ArtifactKind.Video],
            _registered.Select(artifact => artifact.Kind)
        );
        Assert.Equal("2", File.ReadAllText(Path.Combine(_dir, "recordings", "001-dialog_opens.webm")));
        Assert.Equal(["start", "stop", "start", "stop"], _calls);
        Assert.False(recordings.SpanRunning);
    }

    [Fact]
    public async Task Returns_a_provider_link_as_a_url_and_registers_it_as_a_link()
    {
        _written = ["https://videos.example.com/lease/1.mp4"];
        var recordings = Recordings();
        await recordings.StartSpanAsync("hosted", default);
        var stopped = await recordings.StopSpanAsync(Sink(), default);
        Assert.Equal(
            [
                new RecordedVideoLink
                {
                    Url = "https://videos.example.com/lease/1.mp4",
                    MediaType = "video/mp4",
                    StartedAt = StartedAt,
                },
            ],
            stopped.Videos
        );
        Assert.Equal(["link-1"], stopped.Ids);
        Assert.Empty(_registered);
    }

    [Fact]
    public async Task Refuses_a_span_with_a_file_outside_the_attempt_directory_before_moving_any_of_its_files()
    {
        // Climbs out of the attempt directory and back in: the file is inside, the path is not.
        _written = ["video/video.webm", $"../{Path.GetFileName(_dir)}/video/video-part2.webm"];
        var recordings = Recordings();
        await recordings.StartSpanAsync("escape", default);

        var refused = await Assert.ThrowsAsync<EngineException>(() => recordings.StopSpanAsync(Sink(), default));

        Assert.Equal("ENGINE_FAILURE", refused.Code);
        Assert.True(File.Exists(Path.Combine(_dir, "video", "video.webm")));
        Assert.False(Directory.Exists(Path.Combine(_dir, "recordings")));
        Assert.Empty(_registered);
    }

    [Fact]
    public async Task Refuses_a_span_while_the_attempts_video_holds_the_recorder_and_leaves_the_attempts_video_alone()
    {
        var recordings = Recordings();
        await recordings.StartAttemptVideoAsync(default, default);
        var refused = await Assert.ThrowsAsync<ConfigurationException>(() => recordings.StartSpanAsync("x", default));
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
        Assert.Contains("video: 'off'", refused.Message, StringComparison.Ordinal);
        var nothing = await Assert.ThrowsAsync<TestException>(() => recordings.StopSpanAsync(Sink(), default));
        Assert.Equal("INVALID_ARGUMENT", nothing.Code);
        Assert.Equal(["start"], _calls);
        Assert.Equal(
            [new SessionVideoSegmentFile { Path = "video/video.webm", StartedAt = StartedAt }],
            await recordings.StopAttemptVideoAsync(default, default)
        );
        await recordings.StartSpanAsync("after", default);
        Assert.Equal(["start", "stop", "start"], _calls);
    }

    [Fact]
    public async Task Refuses_a_second_span_also_while_the_first_one_stops_and_a_stop_with_nothing_running()
    {
        var recordings = Recordings();
        var stop = await Assert.ThrowsAsync<TestException>(() => recordings.StopSpanAsync(Sink(), default));
        Assert.Equal("INVALID_ARGUMENT", stop.Code);
        Assert.Contains("screen.startRecording()", stop.Message, StringComparison.Ordinal);
        await recordings.StartSpanAsync("one", default);
        var second = await Assert.ThrowsAsync<TestException>(() => recordings.StartSpanAsync("two", default));
        Assert.Equal("INVALID_ARGUMENT", second.Code);
        Assert.Contains("already running", second.Message, StringComparison.Ordinal);
        _stopGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopping = recordings.StopSpanAsync(Sink(), default);
        var third = await Assert.ThrowsAsync<TestException>(() => recordings.StartSpanAsync("three", default));
        Assert.Equal("INVALID_ARGUMENT", third.Code);
        Assert.Contains("already running", third.Message, StringComparison.Ordinal);
        _stopGate.SetResult();
        await stopping;
        Assert.Equal(["start", "stop"], _calls);
    }

    [Fact]
    public async Task Refuses_on_an_engine_without_video()
    {
        var refused = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Recordings(video: false, target: "phone").StartSpanAsync("x", default)
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
        Assert.Contains("target \"phone\"", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stops_a_start_that_failed_so_the_next_start_begins_from_nothing()
    {
        var recordings = Recordings();
        _failStart = true;
        var failed = await Assert.ThrowsAsync<InvalidOperationException>(() => recordings.StartSpanAsync("x", default));
        Assert.Equal("device refused to record", failed.Message);
        Assert.False(recordings.SpanRunning);
        Assert.Equal(["start", "stop"], _calls);
        _failStart = false;
        await recordings.StartSpanAsync("y", default);
        var stopped = await recordings.StopSpanAsync(Sink(), default);
        Assert.Equal("001-y.webm", Path.GetFileName(Assert.IsType<RecordedVideoFile>(stopped.Videos[0]).Path));
    }

    [Fact]
    public async Task Fails_a_stop_whose_engine_wrote_no_video()
    {
        _written = [];
        var recordings = Recordings();
        await recordings.StartSpanAsync(null, default);
        var failed = await Assert.ThrowsAsync<TestException>(() => recordings.StopSpanAsync(Sink(), default));
        Assert.Equal("ACTION_FAILED", failed.Code);
        Assert.Equal("nothing was shown while recording", failed.Message);
        Assert.False(recordings.SpanRunning);
    }

    /// <summary>A recorder of an HTTP app, on a clock the test moves, and the time its videos start.</summary>
    private (ITargetSession Session, SessionRecordings Recordings, FakeTimeProvider Clock) Recorded()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.Parse(StartedAt, CultureInfo.InvariantCulture));
        var session = Session(video: true);
        var recordings = E2E.Recordings.SessionRecordings(session, "web");
        recordings.BaseUrl = "http://127.0.0.1/";
        recordings.Clock = clock;
        return (session, recordings, clock);
    }

    private static DateTimeOffset At(int milliseconds) =>
        DateTimeOffset.Parse(StartedAt, CultureInfo.InvariantCulture).AddMilliseconds(milliseconds);

    [Theory]
    [InlineData("before the video starts", new[] { -200 }, 2000)]
    [InlineData("as the video starts", new[] { 0 }, 0)]
    [InlineData("before and after the video starts", new[] { -200, 700, 900 }, 700)]
    public async Task Measures_coverage_with_a_page_closed(string when, int[] closes, long capturedMs)
    {
        var (session, recordings, clock) = Recorded();
        await recordings.StartSpanAsync("early", default);
        foreach (var at in closes)
        {
            // A fake clock only moves forward, and these closes are told in order from before the start.
            recordings.Clock = new FakeTimeProvider(At(at));
            E2E.Recordings.RecordedPageEnding(session);
        }

        clock.SetUtcNow(At(2000));
        recordings.Clock = clock;
        var stopped = await recordings.StopSpanAsync(Sink(), default);

        Assert.NotEmpty(when);
        Assert.Equal(capturedMs, E2E.Recordings.RecordedVideoInfo(stopped.Videos)?.CapturedMs);
    }

    [Theory]
    [InlineData("keeps coverage when the engine rejects the saved storage", "set", "SESSION_INVALID", 2000, false)]
    [InlineData("ends coverage before a rejected restore that lost the page", "set", "SESSION_INVALID", 700, true)]
    [InlineData("ends coverage before a restore that may have closed the page", "set", "OPERATION_TIMEOUT", 700, false)]
    [InlineData("ends coverage before a restore that replaces the page", "set", null, 700, false)]
    [InlineData("keeps coverage when the engine cannot clear storage", "clear", "UNSUPPORTED_CAPABILITY", 2000, false)]
    [InlineData("ends coverage before a clear that may have closed the page", "clear", "OPERATION_TIMEOUT", 700, false)]
    public async Task Measures_coverage_around_a_storage_call(
        string name,
        string method,
        string? failure,
        long capturedMs,
        bool losesPage
    )
    {
        var clock = new FakeTimeProvider(At(0));
        var started = At(0);
        FakeScreensEngine fake = null!;
        void ReplacePage()
        {
            clock.SetUtcNow(started.AddMilliseconds(1500));
            if (losesPage)
            {
                fake.Windows!.Relist(_ => []);
            }

            if (failure is not null)
            {
                // Upstream's InfrastructureError for a restore that timed out, its ConfigurationError for a refused one.
                throw failure == "OPERATION_TIMEOUT"
                    ? new InfrastructureException(failure, "timed out")
                    : new ConfigurationException(failure, "rejected");
            }
        }

        fake = new FakeScreensEngine(
            new FakeEngineBehavior
            {
                Screens = true,
                Navigation = true,
                Storage = true,
                Video = true,
                OnRestore = ReplacePage,
                OnReset = ReplacePage,
            }
        );
        await using var session = await ScreenPinningSession.StartAsync(fake.Engine);
        session.App.Recordings!.Clock = clock;
        var context = session.Windows();
        var saved = await context.Storage.GetAsync();
        await session.Screen.StartRecordingAsync();
        // The fake engine stamps the video with the real time, so the clock starts from there.
        started = DateTimeOffset.UtcNow;
        clock.SetUtcNow(started.AddMilliseconds(700));
        var error = await Record.ExceptionAsync(() =>
            method == "set" ? context.Storage.SetAsync(saved) : context.Storage.ClearAsync()
        );
        Assert.Equal(failure, (error as E2EException)?.Code);
        clock.SetUtcNow(started.AddMilliseconds(2000));

        var recorded = await session.Screen.StopRecordingAsync();

        Assert.NotEmpty(name);
        var covered = E2E.Recordings.RecordedVideoInfo(recorded)!.CapturedMs;
        // What was covered ends capturedMs after the time the clock started from, whenever the engine said the video began.
        var startedAt = DateTimeOffset.Parse(recorded[0].StartedAt, CultureInfo.InvariantCulture);
        Assert.Equal(started.ToUnixTimeMilliseconds() + capturedMs, startedAt.ToUnixTimeMilliseconds() + covered);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Fails_storage_set_with_a_queued_engine_error_instead_of_losing_it(bool recording)
    {
        var fake = new FakeScreensEngine(
            new FakeEngineBehavior
            {
                Screens = true,
                Storage = true,
                Video = true,
            }
        );
        await using var session = await ScreenPinningSession.StartAsync(fake.Engine);
        var context = session.Windows();
        var saved = await context.Storage.GetAsync();
        if (recording)
        {
            await session.Screen.StartRecordingAsync();
        }

        fake.Emit(0, new EngineEvent.Failure(new InvalidOperationException("a route handler threw")));

        var error = await Assert.ThrowsAnyAsync<Exception>(() => context.Storage.SetAsync(saved));
        Assert.Contains("a route handler threw", error.Message, StringComparison.Ordinal);
        Assert.Empty(fake.RestoredStates);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Restores_storage_while_screens_cannot_be_listed(bool recording)
    {
        var fake = new FakeScreensEngine(
            new FakeEngineBehavior
            {
                Screens = true,
                Storage = true,
                Video = true,
            }
        );
        await using var session = await ScreenPinningSession.StartAsync(fake.Engine);
        var context = session.Windows();
        var saved = await context.Storage.GetAsync();
        if (recording)
        {
            await session.Screen.StartRecordingAsync();
        }

        var listings = 0;
        fake.Windows!.Relist(_ =>
        {
            listings++;
            throw new EngineException("FRAME_NOT_FOUND", "the page is navigating", retryable: true);
        });

        await context.Storage.SetAsync(saved);

        var restore = Assert.Single(fake.Operations, operation => operation.Method == "storage.set");
        Assert.False(restore.Timeout <= TimeSpan.FromMilliseconds(1500));
        Assert.Equal(recording, listings > 0);
    }

    private sealed class FakeSink(ScreenRecordingsTests owner) : IArtifactSink
    {
        public string Dir => owner._dir;

        public string Register(ArtifactKind kind, string relativePath, ArtifactRegistration? registration = null)
        {
            owner._registered.Add((kind, relativePath, registration?.StartedAt));
            return "artifact-" + owner._registered.Count;
        }

        public string Link(string url, ArtifactLink link)
        {
            owner._linked.Add(url);
            return "link-" + owner._linked.Count;
        }
    }

    public class SessionProxy : DispatchProxy
    {
        internal ISessionArtifacts Artifacts { get; set; } = null!;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod?.Name == "get_" + nameof(ITargetSession.Artifacts) ? Artifacts : null;
    }

    private sealed class FakeArtifacts(ScreenRecordingsTests owner, bool video) : ISessionArtifacts
    {
        public Task<string> ScreenshotAsync(
            string? label,
            OperationContext operation,
            EngineScreenshotOptions? options = null
        ) => throw new NotSupportedException();

        public Func<OperationContext, Task>? StartVideo =>
            video
                ? _ =>
                {
                    owner._calls.Add("start");
                    return owner._failStart
                        ? Task.FromException(new InvalidOperationException("device refused to record"))
                        : Task.CompletedTask;
                }
                : null;

        public Func<OperationContext, Task<IReadOnlyList<SessionVideoSegment>>>? StopVideo =>
            video
                ? async _ =>
                {
                    owner._calls.Add("stop");
                    if (owner._stopGate is { } gate)
                    {
                        await gate.Task.ConfigureAwait(false);
                    }

                    IReadOnlyList<SessionVideoSegment> segments =
                    [
                        .. owner._written.Select(relative =>
                        {
                            if (relative.StartsWith("https://", StringComparison.Ordinal))
                            {
                                return (SessionVideoSegment)
                                    new SessionVideoSegmentLink
                                    {
                                        Url = relative,
                                        MediaType = "video/mp4",
                                        StartedAt = StartedAt,
                                    };
                            }

                            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(owner._dir, relative))!);
                            File.WriteAllText(
                                Path.Combine(owner._dir, relative),
                                owner._calls.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                            );
                            return new SessionVideoSegmentFile { Path = relative, StartedAt = StartedAt };
                        }),
                    ];
                    return segments;
                }
                : null;
    }
}
