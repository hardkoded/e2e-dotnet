// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using E2E.Experimental.VideoReview;
using Pairs = E2E.Experimental.VideoReview.VideoMedia;

namespace E2E.Tests.VideoEncoding;

/// <summary>
/// An ffmpeg with <c>libvpx-vp9</c> and <c>libx264</c>, and its ffprobe. Without one the tests return early (xunit 2 has no runtime skip), unless
/// <c>E2E_REQUIRE_VIDEO_TOOLS=1</c>, as upstream has it.
/// </summary>
internal static class VideoTools
{
    private static readonly string Suffix = OperatingSystem.IsWindows() ? ".exe" : "";

    public static readonly string Ffmpeg = Environment.GetEnvironmentVariable("E2E_FFMPEG_PATH") is { Length: > 0 } set
        ? set
        : (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator)
            .Where(Path.IsPathFullyQualified)
            .Select(directory => Path.Combine(directory, "ffmpeg" + Suffix))
            .FirstOrDefault(File.Exists)
            ?? "";

    public static readonly string Ffprobe = Path.Combine(Path.GetDirectoryName(Ffmpeg) ?? "", "ffprobe" + Suffix);

    private static readonly bool Found = Detect();

    public static bool Supported =>
        Found || Environment.GetEnvironmentVariable("E2E_REQUIRE_VIDEO_TOOLS") != "1"
            ? Found
            : throw new InvalidOperationException(
                "Media tests require FFmpeg with libvpx-vp9 and libx264, and ffprobe."
            );

    private static bool Detect()
    {
        if (!Path.IsPathFullyQualified(Ffmpeg) || !File.Exists(Ffprobe))
        {
            return false;
        }

        var encoders = Encoding.UTF8.GetString(Run(Ffmpeg, ["-v", "error", "-encoders"]));
        return encoders.Contains("libvpx-vp9", StringComparison.Ordinal)
            && encoders.Contains("libx264", StringComparison.Ordinal);
    }

    public static byte[] Run(string program, IReadOnlyList<string> args, byte[]? input = null)
    {
        var start = new ProcessStartInfo(program)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in args)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        using var output = new MemoryStream();
        var reading = process.StandardOutput.BaseStream.CopyToAsync(output);
        var errors = process.StandardError.ReadToEndAsync();
        try
        {
            process.StandardInput.BaseStream.Write(input ?? []);
            process.StandardInput.Close();
        }
        catch (IOException error)
        {
            // The tool stopped reading; its exit code says whether that was a failure.
            System.Diagnostics.Debug.WriteLine(error.Message);
        }

        if (!process.WaitForExit(TimeSpan.FromSeconds(60)))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException(program + " did not end");
        }

        reading.GetAwaiter().GetResult();
        return process.ExitCode == 0
            ? output.ToArray()
            : throw new InvalidOperationException(errors.GetAwaiter().GetResult());
    }
}

/// <summary>The <c>it</c>s of upstream <c>tests/unit/video-encoding.test.ts</c> outside its <c>describe</c>.</summary>
public sealed class VideoEncodingTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-encode-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    internal static VideoMediaHost Host =>
        new()
        {
            EnvironmentVariable = name => name == "E2E_FFMPEG_PATH" ? VideoTools.Ffmpeg : null,
            RecordedVideoInfo = videos => new RecordedVideoInfo(
                Assert.IsType<RecordedVideoFile>(videos[0]).Path,
                1000,
                false
            ),
        };

    internal static VideoWindow Side(string file, int start) =>
        new(
            [new RecordedVideoFile { Path = file, StartedAt = "1970-01-01T00:00:00.000Z" }],
            TimeSpan.FromMilliseconds(start)
        );

    internal static Task<PreparedVideo> Prepare(VideoWindow reference, VideoWindow candidate, int duration = 200) =>
        Pairs.PreparePairAsync(reference, candidate, TimeSpan.FromMilliseconds(duration), default, Host);

    [Theory]
    [InlineData(120)]
    [InlineData(119)]
    public async Task Omits_out_of_window_chapters_and_encodes_a_pair(int height)
    {
        if (!VideoTools.Supported)
        {
            return;
        }

        var file = Path.Combine(_dir, "recording.webm");
        const string Title = "outside-the-window";
        VideoTools.Run(
            VideoTools.Ffmpeg,
            [
                "-v",
                "error",
                "-f",
                "lavfi",
                "-i",
                FormattableString.Invariant(
                    $"testsrc=size=200x{height}:rate=25:duration=1,format=yuv420p,lutyuv=y=235:u=128:v=128"
                ),
                "-f",
                "ffmetadata",
                "-i",
                "pipe:0",
                "-map",
                "0:v",
                "-map_chapters",
                "1",
                "-c:v",
                "libvpx-vp9",
                "-speed",
                "8",
                "-threads",
                "1",
                file,
            ],
            Encoding.UTF8.GetBytes($";FFMETADATA1\n[CHAPTER]\nTIMEBASE=1/1000\nSTART=620\nEND=800\ntitle={Title}\n")
        );
        JsonElement Inspect(string input, byte[]? bytes = null)
        {
            using var document = JsonDocument.Parse(
                VideoTools.Run(
                    VideoTools.Ffprobe,
                    [
                        "-v",
                        "error",
                        "-count_frames",
                        "-show_entries",
                        "stream=width,height,nb_read_frames:chapter_tags=title",
                        "-of",
                        "json",
                        input,
                    ],
                    bytes
                )
            );
            return document.RootElement.Clone();
        }

        var source = Inspect(file);
        Assert.Equal(200, source.GetProperty("streams")[0].GetProperty("width").GetInt32());
        Assert.Equal(height, source.GetProperty("streams")[0].GetProperty("height").GetInt32());
        Assert.Equal(Title, source.GetProperty("chapters")[0].GetProperty("tags").GetProperty("title").GetString());

        var side = Side(file, 0);
        var clip = await Prepare(side, side);

        Assert.Equal((400, 120), (clip.Width, clip.Height));
        Assert.Equal(-1, clip.Bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(Title)));
        var encoded = Inspect("pipe:0", clip.Bytes);
        var stream = encoded.GetProperty("streams")[0];
        Assert.Equal(
            (400, 120, "5"),
            (
                stream.GetProperty("width").GetInt32(),
                stream.GetProperty("height").GetInt32(),
                stream.GetProperty("nb_read_frames").GetString()
            )
        );
        Assert.Equal(0, encoded.GetProperty("chapters").GetArrayLength());
        var gray = VideoTools.Run(
            VideoTools.Ffmpeg,
            ["-v", "error", "-i", "pipe:0", "-frames:v", "1", "-pix_fmt", "gray", "-f", "rawvideo", "pipe:1"],
            clip.Bytes
        );
        Assert.Equal(400 * 120, gray.Length);
        Assert.All(gray.Take(400 * height), pixel => Assert.True(pixel > 220));
        Assert.All(gray.Skip(400 * height), pixel => Assert.True(pixel < 30));
    }

    [Fact]
    public async Task Puts_the_reference_on_the_left_and_starts_each_side_at_its_own_time()
    {
        if (!VideoTools.Supported)
        {
            return;
        }

        VideoWindow TurnsBlackAt(double seconds, int start)
        {
            var file = Path.Combine(_dir, start.ToString(CultureInfo.InvariantCulture) + ".webm");
            VideoTools.Run(
                VideoTools.Ffmpeg,
                [
                    "-v",
                    "error",
                    "-f",
                    "lavfi",
                    "-i",
                    FormattableString.Invariant(
                        $"color=white:size=200x120:rate=25:duration=1,drawbox=color=black:t=fill:enable='gte(t,{seconds})'"
                    ),
                    "-c:v",
                    "libvpx-vp9",
                    "-speed",
                    "8",
                    "-threads",
                    "1",
                    file,
                ]
            );
            return Side(file, start);
        }

        var clip = await Prepare(TurnsBlackAt(0.4, 320), TurnsBlackAt(0.6, 480));

        var gray = VideoTools.Run(
            VideoTools.Ffmpeg,
            ["-v", "error", "-i", "pipe:0", "-pix_fmt", "gray", "-f", "rawvideo", "pipe:1"],
            clip.Bytes
        );
        char Shade(int frame, int x) => gray[(frame * 400 * 120) + (60 * 400) + x] > 128 ? 'W' : 'b';
        Assert.Equal(
            ["WW", "WW", "bW", "bb", "bb"],
            Enumerable.Range(0, 5).Select(frame => $"{Shade(frame, 100)}{Shade(frame, 300)}")
        );
    }
}
