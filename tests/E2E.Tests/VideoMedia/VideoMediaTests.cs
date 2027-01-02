// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using E2E.Experimental.VideoReview;
using Pairs = E2E.Experimental.VideoReview.VideoMedia;

namespace E2E.Tests.VideoMedia;

/// <summary>The <c>it</c>s of upstream <c>tests/unit/video-media.test.ts</c>, over a stand-in for the processes and files it mocks.</summary>
public sealed class VideoMediaTests
{
    private static readonly VideoWindow Reference = new([], TimeSpan.Zero);
    private static readonly VideoWindow Candidate = new(
        Array.AsReadOnly<RecordedVideo>([]),
        TimeSpan.FromMilliseconds(40)
    );
    private static readonly string Tools = Path.GetFullPath("trusted tools");
    private static readonly string Ffmpeg = Path.Combine(Tools, OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg");
    private static readonly string Ffprobe = Path.Combine(
        Tools,
        OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe"
    );
    private static readonly TimeSpan Duration = TimeSpan.FromMilliseconds(200);
    private static readonly RecordedVideoInfo Left = new("/left.webm", 400, false);
    private static readonly RecordedVideoInfo Right = new("/right.webm", 400, false);
    private const string Clip = "silent clip";

    private sealed record Call(string Program, IReadOnlyList<string> Args, CancellationToken Signal);

    private readonly List<Call> _calls = [];
    private readonly Queue<object> _results = new();
    private readonly List<IReadOnlyList<RecordedVideo>> _eligible = [];
    private readonly List<string> _encoders = [];
    private string? _ffmpeg = Ffmpeg;
    private Func<Call, byte[]>? _execute;
    private TaskCompletionSource? _held;

    private Func<IReadOnlyList<RecordedVideo>, RecordedVideoInfo?> _info = videos =>
        ReferenceEquals(videos, Reference.Videos) ? Left : Right;

    private Func<string, Task<long?>> _size = _ => Task.FromResult<long?>(1);
    private Func<string, Task<bool>> _isFile = _ => Task.FromResult(true);

    private VideoMediaHost Host =>
        new()
        {
            EnvironmentVariable = name => name == "E2E_FFMPEG_PATH" ? _ffmpeg : null,
            Execute = (program, args, signal) =>
            {
                var call = new Call(program, args, signal);
                _calls.Add(call);
                if (_held is { } held)
                {
                    // Answers only once the test lets it, so what the test changes meanwhile is changed during preparation.
                    var answer = _results.Dequeue();
                    return held.Task.ContinueWith(_ => Encoding.UTF8.GetBytes((string)answer), TaskScheduler.Default);
                }

                if (_execute is { } execute)
                {
                    return Task.FromResult(execute(call));
                }

                var next = _results.Dequeue();
                return next is Exception error
                    ? Task.FromException<byte[]>(error)
                    : Task.FromResult(Encoding.UTF8.GetBytes((string)next));
            },
            IsFile = path =>
            {
                _encoders.Add(path);
                return _isFile(path);
            },
            RecordingSize = path => _size(path),
            RecordedVideoInfo = videos =>
            {
                _eligible.Add(videos);
                return _info(videos);
            },
        };

    private Task<PreparedVideo> Prepare(
        VideoWindow reference,
        VideoWindow candidate,
        TimeSpan? duration = null,
        CancellationToken signal = default
    ) => Pairs.PreparePairAsync(reference, candidate, duration ?? Duration, signal, Host);

    private static string Probe(long[]? times = null, int width = 800, int height = 480) =>
        new JsonObject
        {
            ["streams"] = new JsonArray(new JsonObject { ["width"] = width, ["height"] = height }),
            ["frames"] = new JsonArray([
                .. (times ?? [0, 40, 80, 120, 160, 200, 240]).Select(ms => new JsonObject
                {
                    ["best_effort_timestamp_time"] = (ms / 1000.0).ToString(CultureInfo.InvariantCulture),
                }),
            ]),
        }.ToJsonString();

    private void Outputs(params object[] results)
    {
        _results.Clear();
        foreach (var result in results)
        {
            _results.Enqueue(result);
        }
    }

    private static string Text(PreparedVideo video) => Encoding.UTF8.GetString(video.Bytes);

    [Theory]
    [InlineData("ffprobe")]
    [InlineData("ffmpeg")]
    public async Task Cancels_the_tool_when_the_video_assertion_ends(string tool)
    {
        var target = tool == "ffprobe" ? Ffprobe : Ffmpeg;
        using var controller = new CancellationTokenSource();
        var seen = new List<CancellationToken>();
        _execute = call =>
        {
            Assert.False(call.Signal.IsCancellationRequested);
            if (call.Program != target)
            {
                return Encoding.UTF8.GetBytes(Probe());
            }

            controller.Cancel();
            seen.Add(call.Signal);
            throw new MediaToolException(MediaToolFailure.Failed);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Prepare(Reference, Candidate, signal: controller.Token)
        );

        Assert.NotEmpty(seen);
        Assert.All(seen, signal => Assert.True(signal.IsCancellationRequested));
        Assert.Equal(target, _calls[^1].Program);
    }

    [Fact]
    public async Task Never_starts_a_media_tool_if_the_phase_ends_during_file_checks()
    {
        using var controller = new CancellationTokenSource();
        _size = _ =>
        {
            controller.Cancel();
            return Task.FromResult<long?>(1);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Prepare(Reference, Candidate, signal: controller.Token)
        );

        Assert.Empty(_calls);
    }

    [Fact]
    public async Task Requires_an_explicit_installation_before_starting_any_tool()
    {
        List<string?> invalid = [null, "", "ffmpeg", Path.Combine("bin", "ffmpeg")];
        if (OperatingSystem.IsWindows())
        {
            invalid.AddRange(["C:ffmpeg.exe", "\\bin\\ffmpeg.exe"]);
        }

        foreach (var value in invalid)
        {
            _ffmpeg = value;
            var error = await Assert.ThrowsAsync<ConfigurationException>(() => Prepare(Reference, Candidate));
            Assert.Contains("E2E_FFMPEG_PATH", error.Message, StringComparison.Ordinal);
            Assert.Empty(_encoders);
            Assert.Empty(_calls);
        }
    }

    [Fact]
    public async Task Rejects_a_directory_or_missing_encoder_before_selecting_a_probe()
    {
        var answers = new Queue<Func<bool>>([() => false, () => throw new IOException("private path")]);
        _isFile = _ => Task.FromResult(answers.Dequeue()());
        foreach (var value in new[] { Tools + Path.DirectorySeparatorChar, Ffmpeg })
        {
            _ffmpeg = value;
            var error = await Assert.ThrowsAsync<ConfigurationException>(() => Prepare(Reference, Candidate));
            Assert.Equal(
                "Video review: set E2E_FFMPEG_PATH to the absolute path of an ffmpeg executable with ffprobe in the same directory.",
                error.Message
            );
            Assert.Empty(_calls);
        }
    }

    [Fact]
    public async Task Uses_only_the_selected_installation_even_if_PATH_or_the_setting_changes()
    {
        Outputs(Probe(), Probe(), Clip);
        var held = _held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = Prepare(Reference, Candidate);
        Assert.Single(_calls);
        _ffmpeg = Path.GetFullPath(Path.Combine("other tools", "ffmpeg"));
        held.SetResult();

        Assert.Equal(Clip, Text(await pending));

        Assert.Equal([Ffmpeg], _encoders);
        Assert.Equal([Ffprobe, Ffprobe, Ffmpeg], _calls.Select(call => call.Program));
        var start = Pairs.StartInfo(Ffmpeg, ["-version"]);
        Assert.Equal(
            Environment.GetEnvironmentVariable("SystemRoot") is null ? [] : ["SystemRoot"],
            start.Environment.Keys
        );
    }

    [Fact]
    public async Task Selects_the_two_requested_windows_and_removes_audio_and_metadata_from_native_review()
    {
        Outputs(Probe(), Probe(), "silent");

        var video = await Prepare(Reference, Candidate);

        Assert.Equal(("silent", 1600, 480), (Text(video), video.Width, video.Height));
        var encode = _calls[2];
        Assert.Equal(Ffmpeg, encode.Program);
        foreach (var argument in new[] { "-an", "-map_metadata", "-1", "libx264", "mp4", "/left.webm", "/right.webm" })
        {
            Assert.Contains(argument, encode.Args);
        }

        Assert.Contains(_eligible, videos => ReferenceEquals(videos, Reference.Videos));
        Assert.False(Pairs.StartInfo(Ffmpeg, encode.Args).UseShellExecute);
    }

    [Theory]
    [InlineData("late start", new long[] { 40, 80, 120, 160, 200 }, "0 from 0 to 40 ms")]
    [InlineData("truncated end", new long[] { 0, 40, 80, 120 }, "0 from 160 to 200 ms")]
    [InlineData("single missing frame", new long[] { 0, 40, 120, 160, 200 }, "0 from 80 to 120 ms")]
    [InlineData("extra frame", new long[] { 0, 40, 60, 80, 120, 160, 200 }, "2 from 40 to 80 ms")]
    public async Task Refuses_a_window_before_encoding(string kind, long[] times, string found)
    {
        Outputs(Probe(times));

        var error = await Assert.ThrowsAsync<TestException>(() => Prepare(Reference, Candidate));

        Assert.NotEmpty(kind);
        Assert.Equal("INVALID_ARGUMENT", error.Code);
        Assert.Contains($"the recording has {found}", error.Message, StringComparison.Ordinal);
        Assert.Single(_calls);
    }

    [Theory]
    [InlineData("backwards", new long[] { 0, 40, 35, 120, 160, 200 })]
    [InlineData("repeated", new long[] { 0, 40, 40, 120, 160, 200 })]
    public async Task Refuses_frame_times(string kind, long[] times)
    {
        Outputs(Probe(times));

        var error = await Assert.ThrowsAsync<TestException>(() => Prepare(Reference, Candidate));

        Assert.NotEmpty(kind);
        Assert.Contains("frame times that do not increase", error.Message, StringComparison.Ordinal);
        Assert.Single(_calls);
    }

    [Fact]
    public async Task Checks_each_window_against_the_unpadded_span_including_its_offset()
    {
        // Upstream's NaN case has no C# form: the captured time is a whole number.
        foreach (var capturedMs in new long[] { -1, 239 })
        {
            _info = _ => Right with { CapturedMs = capturedMs };
            var error = await Assert.ThrowsAsync<TestException>(() => Prepare(Candidate, Candidate));
            Assert.Contains("continuous coverage", error.Message, StringComparison.Ordinal);
            Assert.Empty(_calls);
        }

        _info = _ => Right with { CapturedMs = 240 };
        Outputs(Probe(), Probe(), Clip);
        Assert.Equal(Clip, Text(await Prepare(Candidate, Candidate)));
    }

    [Fact]
    public async Task Checks_dimensions_before_combining_recordings()
    {
        Outputs(Probe(), Probe(width: 801));

        var error = await Assert.ThrowsAsync<TestException>(() => Prepare(Reference, Candidate));

        Assert.Contains("equal recording dimensions", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(
        1281,
        480,
        7,
        "up to 1280x720, and this one is 1281x480. Record a smaller size with web({ screencast: { size } })"
    )]
    [InlineData(390, 844, 7, "this one is 390x844")]
    [InlineData(800, 480, 501, "up to 500 frames, about 19 seconds, and this one has 501")]
    public async Task Says_which_recording_limit_was_passed(int width, int height, int frames, string message)
    {
        Outputs(Probe([.. Enumerable.Range(0, frames).Select(i => i * 40L)], width, height));

        var error = await Assert.ThrowsAsync<TestException>(() => Prepare(Reference, Candidate));

        Assert.Equal("INVALID_ARGUMENT", error.Code);
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Hides_the_path_of_a_recording_that_disappears()
    {
        _size = _ => throw new FileNotFoundException("ENOENT: '/private/recording.webm'");

        var error = await Assert.ThrowsAsync<TestException>(() => Prepare(Reference, Candidate));

        Assert.Equal("Video review requires a regular WebM up to 32 MiB.", error.Message);
    }

    [Fact]
    public async Task Rejects_a_recording_replaced_while_FFmpeg_reads_it()
    {
        var answers = new Queue<RecordedVideoInfo?>([Left, Right, null]);
        _info = _ => answers.Dequeue();
        Outputs(Probe(), Probe(), "changed");

        var error = await Assert.ThrowsAsync<TestException>(() => Prepare(Reference, Candidate));

        Assert.Contains("altered recording", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Checks_the_candidate_for_newly_known_secrets_after_encoding()
    {
        var answers = new Queue<RecordedVideoInfo>([Left, Right, Left, Right with { HasAppSecrets = true }]);
        _info = _ => answers.Dequeue();
        Outputs(Probe(), Probe(), "encoded");

        var error = await Assert.ThrowsAsync<AgentException>(() => Prepare(Reference, Candidate));

        Assert.Contains("process with known app secrets", error.Message, StringComparison.Ordinal);
        Assert.Equal(3, _calls.Count);
    }

    [Fact]
    public async Task Keeps_malformed_probe_output_out_of_the_error()
    {
        Outputs("""{"frames": private diagnostic""");

        var error = await Assert.ThrowsAsync<TestException>(() => Prepare(Reference, Candidate));

        Assert.Equal("Video review: ffprobe returned invalid JSON.", error.Message);
    }

    [Fact]
    public async Task Identifies_a_missing_executable_without_disclosing_its_path()
    {
        var missing = new MediaToolException(MediaToolFailure.NotFound);
        Outputs(missing);
        var probe = await Assert.ThrowsAsync<ConfigurationException>(() => Prepare(Reference, Candidate));
        Assert.Equal("Video review: ffprobe was not found.", probe.Message);

        Outputs(Probe(), Probe(), missing);
        var encode = await Assert.ThrowsAsync<ConfigurationException>(() => Prepare(Reference, Candidate));
        Assert.Equal("Video review: ffmpeg was not found.", encode.Message);

        // .NET-only: what starting a program that is not there gives.
        var started = await Assert.ThrowsAsync<MediaToolException>(() =>
            Pairs.ExecuteAsync(Path.Combine(Tools, "absent"), [], CancellationToken.None)
        );
        Assert.Equal(MediaToolFailure.NotFound, started.Failure);
    }

    [Theory]
    [InlineData((int)MediaToolFailure.TimedOut, "timed out after 15 seconds")]
    [InlineData((int)MediaToolFailure.OutputLimit, "exceeded the output limit")]
    public async Task Distinguishes_subprocess_limits_without_exposing_diagnostics(int failure, string reason)
    {
        Outputs(Probe(), Probe(), new MediaToolException((MediaToolFailure)failure));

        var error = await Assert.ThrowsAsync<TestException>(() => Prepare(Reference, Candidate));

        Assert.Equal(("ACTION_FAILED", $"Video review: ffmpeg {reason}."), (error.Code, error.Message));
    }

    [Fact]
    public async Task Does_not_expose_subprocess_diagnostics_or_accept_empty_output()
    {
        Outputs(Probe(), Probe(), new MediaToolException(MediaToolFailure.Failed));
        var failed = await Assert.ThrowsAsync<TestException>(() => Prepare(Reference, Candidate));
        Assert.Equal(
            "Video review: ffmpeg failed. Use an ffmpeg build with libx264 and libvpx-vp9, and check the recording.",
            failed.Message
        );

        Outputs(Probe(), Probe(), "");
        var empty = await Assert.ThrowsAsync<TestException>(() => Prepare(Reference, Candidate));
        Assert.Contains("ffmpeg returned no video", empty.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(160)]
    [InlineData(201)]
    [InlineData(200.5)]
    [InlineData(10_040)]
    public async Task Refuses_an_invalid_duration_without_reading_a_file(double duration)
    {
        var error = await Assert.ThrowsAsync<TestException>(() =>
            Prepare(Reference, Candidate, TimeSpan.FromMilliseconds(duration))
        );

        Assert.Contains("duration", error.Message, StringComparison.Ordinal);
        Assert.Empty(_eligible);
    }

    [Fact]
    public async Task Rejects_a_file_or_clock_outside_the_supported_recording_bounds()
    {
        foreach (var start in new[] { 0.5, -1 })
        {
            var error = await Assert.ThrowsAsync<TestException>(() =>
                Prepare(Reference with { Start = TimeSpan.FromMilliseconds(start) }, Candidate)
            );
            Assert.Contains("start", error.Message, StringComparison.Ordinal);
        }

        _info = _ => Left with { File = "/video.mp4" };
        var file = await Assert.ThrowsAsync<TestException>(() => Prepare(Reference, Candidate));
        Assert.Contains("from an HTTP(S) app", file.Message, StringComparison.Ordinal);

        _info = _ => Left;
        _size = _ => Task.FromResult<long?>((32 * 1024 * 1024) + 1);
        var big = await Assert.ThrowsAsync<TestException>(() => Prepare(Reference, Candidate));
        Assert.Contains("32 MiB", big.Message, StringComparison.Ordinal);
        Assert.Empty(_calls);

        _size = _ => Task.FromResult<long?>(32 * 1024 * 1024);
        Outputs(Probe(), Probe(), "ok");
        var video = await Prepare(Reference, Candidate);
        Assert.Equal(("ok", 1600, 480), (Text(video), video.Width, video.Height));
    }

    [Fact]
    public async Task Ignores_missing_frames_outside_the_requested_window()
    {
        var offset = Reference with { Start = TimeSpan.FromMilliseconds(200) };
        var metadata = Probe([0, 200, 240, 280, 320, 360, 560]);
        Outputs(metadata, metadata, "native");

        var video = await Prepare(offset, offset);

        Assert.Equal(("native", 1600, 480), (Text(video), video.Width, video.Height));
    }
}
