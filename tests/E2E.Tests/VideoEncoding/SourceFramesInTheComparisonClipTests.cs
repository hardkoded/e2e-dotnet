// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using E2E.Experimental.VideoReview;

namespace E2E.Tests.VideoEncoding;

/// <summary><c>describe('source frames in the comparison clip')</c> of upstream <c>tests/unit/video-encoding.test.ts</c>.</summary>
public sealed class SourceFramesInTheComparisonClipTests(SourceFramesInTheComparisonClipTests.Recordings recordings)
    : IClassFixture<SourceFramesInTheComparisonClipTests.Recordings>
{
    public sealed class Recordings : IDisposable
    {
        private const int FlashMs = 200;

        public Recordings()
        {
            if (!VideoTools.Supported)
            {
                return;
            }

            Plain = Record("plain");
            Flash = Record(
                "flash",
                FormattableString.Invariant($",drawbox=color=black:t=fill:enable='eq(n,{FlashMs / 40})'")
            );
            Gap = Record("gap", ",select='not(between(n,2,3))'");
        }

        public string Dir { get; } = Directory.CreateTempSubdirectory("e2e-frames-").FullName;

        public string Plain { get; } = "";

        public string Flash { get; } = "";

        public string Gap { get; } = "";

        public string Record(string name, string filter = "", int rate = 25)
        {
            var file = Path.Combine(Dir, name + ".webm");
            VideoTools.Run(
                VideoTools.Ffmpeg,
                [
                    "-v",
                    "error",
                    "-f",
                    "lavfi",
                    "-i",
                    FormattableString.Invariant($"color=white:size=200x120:rate={rate}:duration=1{filter}"),
                    "-c:v",
                    "libvpx-vp9",
                    "-speed",
                    "8",
                    "-threads",
                    "1",
                    file,
                ]
            );
            return file;
        }

        public void Dispose() => Directory.Delete(Dir, recursive: true);
    }

    private static VideoWindow Side(string file, int start) => VideoEncodingTests.Side(file, start);

    private static (string Reference, string Candidate, long[] Times) Read(PreparedVideo video)
    {
        var gray = VideoTools.Run(
            VideoTools.Ffmpeg,
            ["-v", "error", "-i", "pipe:0", "-pix_fmt", "gray", "-f", "rawvideo", "pipe:1"],
            video.Bytes
        );
        string Shades(int x) =>
            string.Concat(
                Enumerable
                    .Range(0, gray.Length / (400 * 120))
                    .Select(frame => gray[(frame * 400 * 120) + (60 * 400) + x] > 128 ? 'W' : 'B')
            );
        using var probe = JsonDocument.Parse(
            VideoTools.Run(
                VideoTools.Ffprobe,
                ["-v", "error", "-show_entries", "frame=best_effort_timestamp_time", "-of", "json", "pipe:0"],
                video.Bytes
            )
        );
        var times = probe
            .RootElement.GetProperty("frames")
            .EnumerateArray()
            .Select(frame =>
                (long)
                    Math.Round(
                        double.Parse(
                            frame.GetProperty("best_effort_timestamp_time").GetString()!,
                            CultureInfo.InvariantCulture
                        ) * 1000
                    )
            )
            .ToArray();
        return (Shades(100), Shades(300), times);
    }

    [Theory]
    [InlineData(0, "WWWWW")]
    [InlineData(39, "WWWWB")]
    [InlineData(40, "WWWWB")]
    [InlineData(201, "WWWWW")]
    public async Task Keeps_exactly_the_frames_recorded_until_the_window_ends(int start, string shades)
    {
        if (!VideoTools.Supported)
        {
            return;
        }

        long[] times = [0, 40, 80, 120, 160];
        var first = Read(await VideoEncodingTests.Prepare(Side(recordings.Plain, 0), Side(recordings.Flash, start)));
        Assert.Equal(("WWWWW", shades), (first.Reference, first.Candidate));
        Assert.Equal(times, first.Times);
        var second = Read(await VideoEncodingTests.Prepare(Side(recordings.Flash, start), Side(recordings.Plain, 0)));
        Assert.Equal((shades, "WWWWW"), (second.Reference, second.Candidate));
        Assert.Equal(times, second.Times);
    }

    [Fact]
    public async Task Refuses_a_recording_with_missing_frames_instead_of_repeating_the_last_one()
    {
        if (!VideoTools.Supported)
        {
            return;
        }

        const string Message = "the recording has 0 from 80 to 120 ms";
        foreach (
            var (reference, candidate) in new[]
            {
                (recordings.Plain, recordings.Gap),
                (recordings.Gap, recordings.Plain),
            }
        )
        {
            var error = await Assert.ThrowsAsync<TestException>(() =>
                VideoEncodingTests.Prepare(Side(reference, 0), Side(candidate, 0))
            );
            Assert.Contains(Message, error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Reviews_a_24_fps_recording_only_in_a_window_where_every_40_ms_has_a_frame()
    {
        if (!VideoTools.Supported)
        {
            return;
        }

        var hosted = Side(recordings.Record("hosted", "", 24), 0);
        Assert.Equal(new long[] { 0, 40, 80, 120, 160 }, Read(await VideoEncodingTests.Prepare(hosted, hosted)).Times);
        var error = await Assert.ThrowsAsync<TestException>(() => VideoEncodingTests.Prepare(hosted, hosted, 1000));
        Assert.Contains(
            "needs a 25 fps recording, one frame every 40 ms of each window, and the recording has 0 from 960 to 1000 ms",
            error.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Accepts_missing_frames_outside_the_window()
    {
        if (!VideoTools.Supported)
        {
            return;
        }

        var read = Read(await VideoEncodingTests.Prepare(Side(recordings.Gap, 160), Side(recordings.Plain, 39)));
        Assert.Equal(("WWWWW", "WWWWW"), (read.Reference, read.Candidate));
    }
}
