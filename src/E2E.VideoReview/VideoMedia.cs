// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace E2E.Experimental.VideoReview;

/// <summary>The side-by-side clip (what upstream's <c>preparePair</c> returns).</summary>
internal sealed record PreparedVideo(byte[] Bytes, int Width, int Height);

/// <summary>How a media tool failed, without its diagnostics (what upstream reads off the <c>execFile</c> error).</summary>
internal enum MediaToolFailure
{
    Failed,
    NotFound,
    OutputLimit,
    TimedOut,
}

internal sealed class MediaToolException(MediaToolFailure failure) : Exception("the media tool failed")
{
    public MediaToolFailure Failure { get; } = failure;
}

/// <summary>What <see cref="VideoMedia"/> reads from the machine (.NET-only: upstream's tests mock <c>node:child_process</c> and <c>node:fs</c>).</summary>
internal sealed record VideoMediaHost
{
    public Func<string, string?> EnvironmentVariable { get; init; } = Environment.GetEnvironmentVariable;

    public Func<string, IReadOnlyList<string>, CancellationToken, Task<byte[]>> Execute { get; init; } =
        VideoMedia.ExecuteAsync;

    /// <summary>Whether the path names a file, following links (upstream's <c>stat</c>).</summary>
    public Func<string, Task<bool>> IsFile { get; init; } = path => Task.FromResult(File.Exists(path));

    /// <summary>The size of a regular file that is not a link, else null (upstream's <c>lstat</c>).</summary>
    public Func<string, Task<long?>> RecordingSize { get; init; } =
        path =>
        {
            var info = new FileInfo(path);
            return Task.FromResult<long?>(info.Exists && info.LinkTarget is null ? info.Length : null);
        };

    public Func<IReadOnlyList<RecordedVideo>, RecordedVideoInfo?> RecordedVideoInfo { get; init; } =
        Recordings.RecordedVideoInfo;
}

/// <summary>Cuts the two windows out of their recordings and joins them side by side (upstream's <c>expect/video-media.ts</c>).</summary>
internal static class VideoMedia
{
    private const int MaxFrames = 500;

    private const int FrameMs = 40;

    private const int MaxOutputBytes = 36_000_000;

    private static readonly TimeSpan ToolTimeout = TimeSpan.FromSeconds(15);

    private sealed record SourceWindow(IReadOnlyList<RecordedVideo> Videos, string File, long Start, long End);

    private sealed record Side(
        IReadOnlyList<RecordedVideo> Videos,
        string File,
        int First,
        int End,
        int Width,
        int Height
    );

    public static async Task<PreparedVideo> PreparePairAsync(
        VideoWindow reference,
        VideoWindow candidate,
        TimeSpan duration,
        CancellationToken signal = default,
        VideoMediaHost? host = null
    )
    {
        host ??= new VideoMediaHost();
        var durationMs = WholeMilliseconds(duration);
        if (durationMs is not (>= 200 and <= 10_000) || durationMs % FrameMs != 0)
        {
            throw Invalid("needs a duration of 200 to 10000 ms in 40 ms steps.");
        }

        var before = SourceWindowOf(reference, durationMs.Value, host);
        var after = SourceWindowOf(candidate, durationMs.Value, host);
        var (ffmpeg, ffprobe) = await EncoderToolsAsync(host).ConfigureAwait(false);
        var left = await InspectAsync(before, ffprobe, host, signal).ConfigureAwait(false);
        var right = await InspectAsync(after, ffprobe, host, signal).ConfigureAwait(false);
        if (left.Width != right.Width || left.Height != right.Height)
        {
            throw Invalid("requires equal recording dimensions.");
        }

        List<string> filter =
        [
            .. new[] { left, right }.Select(
                (side, i) =>
                    FormattableString.Invariant(
                        $"[{i}:v]trim=start_frame={side.First}:end_frame={side.End},settb=1/25,setpts=N,setsar=1[v{i}]"
                    )
            ),
        ];
        var oddHeight = left.Height % 2;
        var evenHeightPadding = oddHeight == 1 ? ",format=yuv444p,pad=iw:ih+1" : "";
        filter.Add($"[v0][v1]hstack=shortest=1{evenHeightPadding}[pair]");
        var bytes = await RunAsync(
                "ffmpeg",
                ffmpeg,
                [
                    "-v",
                    "error",
                    "-nostdin",
                    "-xerror",
                    "-copyts",
                    .. Input(left.File),
                    .. Input(right.File),
                    "-filter_complex_threads",
                    "1",
                    "-filter_complex",
                    string.Join(';', filter),
                    "-map",
                    "[pair]",
                    "-an",
                    "-map_metadata",
                    "-1",
                    "-map_chapters",
                    "-1",
                    "-threads",
                    "2",
                    "-r",
                    "25",
                    "-frames:v",
                    (durationMs.Value / FrameMs).ToString(CultureInfo.InvariantCulture),
                    "-c:v",
                    "libx264",
                    "-crf",
                    "18",
                    "-bf",
                    "0",
                    "-preset",
                    "superfast",
                    "-maxrate",
                    "24M",
                    "-bufsize",
                    "12M",
                    "-pix_fmt",
                    "yuv420p",
                    "-movflags",
                    "frag_keyframe+empty_moov+default_base_moof",
                    "-f",
                    "mp4",
                    "pipe:1",
                ],
                host,
                signal
            )
            .ConfigureAwait(false);
        if (new[] { left, right }.Any(side => UploadableRecording(side.Videos, host)?.File != side.File))
        {
            throw Invalid("cannot use an altered recording.");
        }

        return bytes.Length == 0
            ? throw new TestException("ACTION_FAILED", "Video review: ffmpeg returned no video.")
            : new PreparedVideo(bytes, left.Width * 2, left.Height + oddHeight);
    }

    private static long? WholeMilliseconds(TimeSpan value) =>
        value.Ticks % TimeSpan.TicksPerMillisecond == 0 ? value.Ticks / TimeSpan.TicksPerMillisecond : null;

    private static TestException Invalid(string message) => new("INVALID_ARGUMENT", "Video review " + message);

    private static Exception ToolFailure(string tool, MediaToolFailure failure) =>
        failure switch
        {
            MediaToolFailure.NotFound => new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                $"Video review: {tool} was not found."
            ),
            MediaToolFailure.OutputLimit => new TestException(
                "ACTION_FAILED",
                $"Video review: {tool} exceeded the output limit."
            ),
            MediaToolFailure.TimedOut => new TestException(
                "ACTION_FAILED",
                FormattableString.Invariant($"Video review: {tool} timed out after {ToolTimeout.TotalSeconds} seconds.")
            ),
            _ => new TestException(
                "ACTION_FAILED",
                $"Video review: {tool} failed. Use an ffmpeg build with libx264 and libvpx-vp9, and check the recording."
            ),
        };

    private static async Task<byte[]> RunAsync(
        string tool,
        string program,
        IReadOnlyList<string> args,
        VideoMediaHost host,
        CancellationToken signal
    )
    {
        signal.ThrowIfCancellationRequested();
        try
        {
            var output = await host.Execute(program, args, signal).ConfigureAwait(false);
            signal.ThrowIfCancellationRequested();
            return output;
        }
        catch (MediaToolException error)
        {
            signal.ThrowIfCancellationRequested();
            throw ToolFailure(tool, error.Failure);
        }
    }

    /// <summary>How a tool is started: no shell, no inherited environment but what Windows needs to start it.</summary>
    internal static ProcessStartInfo StartInfo(string program, IReadOnlyList<string> args)
    {
        var start = new ProcessStartInfo(program)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in args)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment.Clear();
        if (Environment.GetEnvironmentVariable("SystemRoot") is { } systemRoot)
        {
            start.Environment["SystemRoot"] = systemRoot;
        }

        return start;
    }

    internal static async Task<byte[]> ExecuteAsync(
        string program,
        IReadOnlyList<string> args,
        CancellationToken signal
    )
    {
        using var process = new Process { StartInfo = StartInfo(program, args) };
        try
        {
            process.Start();
        }
        catch (Win32Exception)
        {
            // Its message names the path. ENOENT is 2 on Windows and Unix alike.
            throw new MediaToolException(File.Exists(program) ? MediaToolFailure.Failed : MediaToolFailure.NotFound);
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(signal);
        limit.CancelAfter(ToolTimeout);
        var exited = false;
        try
        {
            process.StandardInput.Close();
            var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null, limit.Token);
            using var output = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while (
                (read = await process.StandardOutput.BaseStream.ReadAsync(chunk, limit.Token).ConfigureAwait(false)) > 0
            )
            {
                if (output.Length + read > MaxOutputBytes)
                {
                    throw new MediaToolException(MediaToolFailure.OutputLimit);
                }

                output.Write(chunk, 0, read);
            }

            await errors.ConfigureAwait(false);
            await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
            exited = true;
            return process.ExitCode == 0 ? output.ToArray() : throw new MediaToolException(MediaToolFailure.Failed);
        }
        catch (OperationCanceledException) when (!signal.IsCancellationRequested)
        {
            throw new MediaToolException(MediaToolFailure.TimedOut);
        }
        catch (IOException)
        {
            throw new MediaToolException(MediaToolFailure.Failed);
        }
        finally
        {
            if (!exited)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
                {
                    // It ended on its own between the failure and the kill.
                    Debug.WriteLine(ex.Message);
                }
            }
        }
    }

    private static string[] Input(string file) =>
        ["-protocol_whitelist", "file", "-f", "matroska,webm", "-threads", "1", "-i", file];

    private static RecordedVideoInfo? UploadableRecording(IReadOnlyList<RecordedVideo> videos, VideoMediaHost host)
    {
        var recording = host.RecordedVideoInfo(videos);
        return recording?.HasAppSecrets == true
            ? throw new AgentException(
                "POLICY_DENIED",
                "Video review cannot upload video from a process with known app secrets. Run this test on its own, with a config that has no secrets or app password."
            )
            : recording;
    }

    private static SourceWindow SourceWindowOf(VideoWindow window, long durationMs, VideoMediaHost host)
    {
        if (WholeMilliseconds(window.Start) is not { } start || start < 0)
        {
            throw Invalid("needs a nonnegative integer start, in milliseconds.");
        }

        var recording = UploadableRecording(window.Videos, host);
        if (recording is null || !recording.File.EndsWith(".webm", StringComparison.Ordinal))
        {
            throw Invalid(
                "requires the unchanged array screen.stopRecording() returned, with one WebM the web engine recorded from an HTTP(S) app."
            );
        }

        // Without an overflow for a start no recording reaches.
        if (recording.CapturedMs < durationMs || start > recording.CapturedMs - durationMs)
        {
            throw Invalid("needs continuous coverage up to the end of each window. Keep recording until then.");
        }

        return new SourceWindow(window.Videos, recording.File, start, start + durationMs);
    }

    private static (int First, int End) FramesInWindow(IReadOnlyList<long> times, long start, long end)
    {
        for (var i = 1; i < times.Count; i++)
        {
            if (times[i] <= times[i - 1])
            {
                throw Invalid("cannot use a recording with frame times that do not increase.");
            }
        }

        for (var from = start; from < end; from += FrameMs)
        {
            var found = times.Count(time => time >= from && time < from + FrameMs);
            if (found != 1)
            {
                throw Invalid(
                    FormattableString.Invariant(
                        $"needs a 25 fps recording, one frame every {FrameMs} ms of each window, and the recording has {found} from {from} to {from + FrameMs} ms."
                    )
                );
            }
        }

        var first = 0;
        while (times[first] < start)
        {
            first++;
        }

        return (first, first + (int)((end - start) / FrameMs));
    }

    private static async Task<Side> InspectAsync(
        SourceWindow window,
        string ffprobe,
        VideoMediaHost host,
        CancellationToken signal
    )
    {
        long? size;
        try
        {
            size = await host.RecordingSize(window.File).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Whatever the file system says names the path, which the message leaves out.
        catch (Exception)
#pragma warning restore CA1031
        {
            size = null;
        }

        if (size is not <= 32 * 1024 * 1024)
        {
            throw Invalid("requires a regular WebM up to 32 MiB.");
        }

        var bytes = await RunAsync(
                "ffprobe",
                ffprobe,
                [
                    "-v",
                    "error",
                    "-select_streams",
                    "v",
                    "-show_entries",
                    "frame=best_effort_timestamp_time:stream=width,height",
                    "-of",
                    "json",
                    .. Input(window.File),
                ],
                host,
                signal
            )
            .ConfigureAwait(false);
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(bytes);
        }
        catch (JsonException)
        {
            throw new TestException("ACTION_FAILED", "Video review: ffprobe returned invalid JSON.");
        }

        using (document)
        {
            var (width, height, times) = Metadata(document.RootElement);
            if (width > 1280 || height > 720)
            {
                throw Invalid(
                    FormattableString.Invariant(
                        $"accepts recordings up to 1280x720, and this one is {width}x{height}. Record a smaller size with web({{ screencast: {{ size }} }})."
                    )
                );
            }

            if (times.Count > MaxFrames)
            {
                throw Invalid(
                    FormattableString.Invariant(
                        $"accepts recordings up to {MaxFrames} frames, about 19 seconds, and this one has {times.Count}. Start recording just before the action."
                    )
                );
            }

            var (first, end) = FramesInWindow(times, window.Start, window.End);
            return new Side(window.Videos, window.File, first, end, width, height);
        }
    }

    // One video stream and at least two frames, their times in whole milliseconds.
    private static (int Width, int Height, List<long> Times) Metadata(JsonElement probe)
    {
        const string Unreadable = "requires one readable video stream with at least two frames.";
        if (
            probe.ValueKind != JsonValueKind.Object
            || !probe.TryGetProperty("streams", out var streams)
            || streams.ValueKind != JsonValueKind.Array
            || streams.GetArrayLength() != 1
            || !probe.TryGetProperty("frames", out var frames)
            || frames.ValueKind != JsonValueKind.Array
            || frames.GetArrayLength() < 2
        )
        {
            throw Invalid(Unreadable);
        }

        var times = new List<long>();
        foreach (var frame in frames.EnumerateArray())
        {
            if (
                frame.ValueKind != JsonValueKind.Object
                || !frame.TryGetProperty("best_effort_timestamp_time", out var time)
                || time.ValueKind != JsonValueKind.String
                || !double.TryParse(time.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
                || !double.IsFinite(seconds)
                || seconds < 0
            )
            {
                throw Invalid(Unreadable);
            }

            times.Add((long)Math.Floor((seconds * 1000) + 0.5));
        }

        return (Dimension(streams[0], "width"), Dimension(streams[0], "height"), times);

        static int Dimension(JsonElement stream, string name) =>
            stream.ValueKind == JsonValueKind.Object
            && stream.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.Number
            && value.TryGetInt32(out var size)
            && size > 0
                ? size
                : throw Invalid(Unreadable);
    }

    private static async Task<(string Ffmpeg, string Ffprobe)> EncoderToolsAsync(VideoMediaHost host)
    {
        var ffmpeg = host.EnvironmentVariable("E2E_FFMPEG_PATH") ?? "";
        // Fully qualified, so Windows takes no drive-relative or rooted-without-a-drive path.
        var isFile = Path.IsPathFullyQualified(ffmpeg) && await IsFileOrFalseAsync(host, ffmpeg).ConfigureAwait(false);
        if (!isFile)
        {
            throw new ConfigurationException(
                "UNSUPPORTED_CAPABILITY",
                "Video review: set E2E_FFMPEG_PATH to the absolute path of an ffmpeg executable with ffprobe in the same directory."
            );
        }

        var ffprobe = Path.Combine(
            Path.GetDirectoryName(ffmpeg)!,
            OperatingSystem.IsWindows() ? "ffprobe.exe" : "ffprobe"
        );
        return (ffmpeg, ffprobe);
    }

    private static async Task<bool> IsFileOrFalseAsync(VideoMediaHost host, string path)
    {
        try
        {
            return await host.IsFile(path).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A path that cannot be read is no encoder.
        catch (Exception)
#pragma warning restore CA1031
        {
            return false;
        }
    }
}
