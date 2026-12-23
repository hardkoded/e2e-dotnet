// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.Json;
using E2E.Electron.Tests.Support;
using E2E.Engine;
using AppWindows = E2E.Electron.Windows;

namespace E2E.Electron.Tests.IntegrationLaunch;

/// <summary>Ported from <c>describe('video')</c> in upstream's <c>packages/electron/tests/integration/video.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
[Collection("Electron apps")]
public sealed class VideoTests : IAsyncLifetime
{
    private static readonly string s_shown = LaunchApp.Shown ? "true" : "false";

    private static readonly string s_twoWindows = $$"""
        app.whenReady().then(async () => {
            await new BrowserWindow({ show: {{s_shown}}, width: 300, height: 200 }).loadURL({{Page(
            "One",
            "rgb(255,0,0)"
        )}});
            await new BrowserWindow({ show: {{s_shown}}, width: 300, height: 200 }).loadURL({{Page(
            "Two",
            "rgb(0,0,255)"
        )}});
          });
        """;

    private readonly LaunchApp _apps = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _apps.DisposeAsync();

    private static string Page(string title, string colour) =>
        Reading.DataUrl($"<title>{title}</title><body style=\"margin:0;background:{colour}\">");

    private static Task Delay(int milliseconds) => Task.Delay(milliseconds);

    private static Task<string> Ffmpeg() =>
        E2E.Electron.Ffmpeg.EnsureFfmpegAsync(
            new Dictionary<string, string?>(
                Environment
                    .GetEnvironmentVariables()
                    .Cast<System.Collections.DictionaryEntry>()
                    .Select(entry => new KeyValuePair<string, string?>((string)entry.Key, entry.Value as string))
            ),
            CancellationToken.None
        );

    /// <summary>Each frame of a video as one averaged colour. Upstream's <c>frameColours</c>.</summary>
    private static List<(int Red, int Green, int Blue)> FrameColours(string ffmpeg, string file)
    {
        var info = new ProcessStartInfo(ffmpeg)
        {
            ArgumentList =
            {
                "-v",
                "error",
                "-i",
                file,
                "-vf",
                "scale=1:1",
                "-f",
                "rawvideo",
                "-pix_fmt",
                "rgb24",
                "pipe:1",
            },
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        using var process = Process.Start(info)!;
        using var output = new MemoryStream();
        process.StandardOutput.BaseStream.CopyTo(output);
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
        var bytes = output.ToArray();
        var frames = new List<(int, int, int)>();
        for (var at = 0; at + 2 < bytes.Length; at += 3)
        {
            frames.Add((bytes[at], bytes[at + 1], bytes[at + 2]));
        }

        return frames;
    }

    private async Task<(AppProcess App, AppWindows Windows, string Directory, string Ffmpeg)> TwoWindowsAsync()
    {
        var launched = _apps.AppWith(s_twoWindows);
        await launched.LaunchAsync();
        await Reading.PollAsync(() => Task.FromResult(launched.Windows.Open().Count), 2);
        return (launched.App, launched.Windows, launched.Directory, await Ffmpeg());
    }

    private static void Fire(Task task) => _ = task.ContinueWith(_ => { }, TaskScheduler.Default);

    [Fact]
    public async Task Records_the_shown_window_and_the_next_one_shown_into_one_file()
    {
        var (_, windows, directory, ffmpeg) = await TwoWindowsAsync();
        var open = windows.Open();
        var recorder = new Recorder(ffmpeg, directory, "video/video.webm", _ => true);
        recorder.Follow(open[0].Page);
        await Delay(400);
        recorder.Follow(open[1].Page);
        await Delay(400);
        var segments = await recorder.StopAsync();
        var segment = Assert.Single(segments);
        Assert.Equal("video/webm", segment.Data.Type);
        Assert.False(string.IsNullOrEmpty(segment.StartedAt));
        var frames = FrameColours(ffmpeg, Path.Combine(directory, "video", "video.webm"));
        Assert.True(frames.Count > 20);
        Assert.True(frames[0].Red > 180);
        Assert.True(frames[0].Blue < 80);
        var last = frames[^1];
        Assert.True(last.Red < 80);
        Assert.True(last.Blue > 180);
    }

    [Fact]
    public async Task Records_a_window_the_app_hid()
    {
        var launched = _apps.AppWith(
            $$"""
            const blinking = '<body style="margin:0;background:rgb(255,0,0)"><script>let blue = false; setInterval(() => { blue = !blue; document.body.style.background = blue ? "rgb(0,0,255)" : "rgb(255,0,0)"; }, 100)</script>';
                  app.whenReady().then(() => new BrowserWindow({ show: {{s_shown}}, width: 300, height: 200 }).loadURL('data:text/html,' + encodeURIComponent(blinking)));
            """
        );
        await launched.LaunchAsync();
        var ffmpeg = await Ffmpeg();
        await Task.Delay(LaunchApp.ShownTime);
        await launched.App.EvaluateAsync("({ BrowserWindow }) => BrowserWindow.getAllWindows()[0]?.hide()", null);
        var recorder = new Recorder(ffmpeg, launched.Directory, "video/hidden.webm", _ => true);
        recorder.Follow(launched.Windows.Require().Page);
        await Delay(1500);
        Assert.Single(await recorder.StopAsync());
        // The page turns blue and back while it is hidden: a recording of a window that stopped drawing would hold one colour.
        var frames = FrameColours(ffmpeg, Path.Combine(launched.Directory, "video", "hidden.webm"));
        Assert.Contains(frames, frame => frame.Red > 180 && frame.Blue < 80);
        Assert.Contains(frames, frame => frame.Red < 80 && frame.Blue > 180);
    }

    [FactSkipOnWindows]
    [UnsupportedOSPlatform("windows")]
    public async Task Fails_and_keeps_no_file_when_the_encoder_fails_before_it_writes_any_video()
    {
        var (_, windows, directory, _) = await TwoWindowsAsync();
        // An encoder that opens its output, as ffmpeg does before it reads a frame, and then fails.
        var failing = Path.Combine(directory, "failing-ffmpeg.sh");
        await File.WriteAllTextAsync(
            failing,
            "#!/bin/sh\nfor output; do :; done\n: > \"$output\"\ncat > /dev/null\nexit 23\n"
        );
        File.SetUnixFileMode(failing, (UnixFileMode)0b111_101_101);
        var recorder = new Recorder(failing, directory, "video/failed.webm", _ => true);
        recorder.Follow(windows.Open()[0].Page);
        await Delay(300);
        var error = await Assert.ThrowsAnyAsync<E2EException>(() => recorder.StopAsync());
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Contains("exited with 23", error.Message);
        Assert.False(File.Exists(Path.Combine(directory, "video", "failed.webm")));
    }

    [FactSkipOnWindows]
    [UnsupportedOSPlatform("windows")]
    public async Task Ends_in_its_close_time_a_recording_whose_encoder_stopped_reading()
    {
        // Noise, redrawn every frame: each JPEG is large, so the encoder's input pipe fills in a moment.
        var launched = _apps.AppWith(
            $$"""
            const noise = '<body style="margin:0"><canvas width="600" height="400"></canvas><script>const c = document.querySelector("canvas").getContext("2d"); const image = c.createImageData(600, 400); setInterval(() => { for (let i = 0; i < image.data.length; i += 1) image.data[i] = Math.random() * 256; c.putImageData(image, 0, 0); }, 30)</script>';
                  app.whenReady().then(() => new BrowserWindow({ show: {{s_shown}}, width: 600, height: 400 }).loadURL('data:text/html,' + encodeURIComponent(noise)));
            """
        );
        await launched.LaunchAsync();
        // An encoder that never reads a frame: its input pipe fills, and a write waits on it for good.
        var stuck = Path.Combine(launched.Directory, "stuck-ffmpeg.sh");
        await File.WriteAllTextAsync(stuck, "#!/bin/sh\nexec sleep 60\n");
        File.SetUnixFileMode(stuck, (UnixFileMode)0b111_101_101);
        var recorder = new Recorder(stuck, launched.Directory, "video/stuck.webm", _ => true);
        recorder.Follow(launched.Windows.Require().Page);
        await Delay(2000);
        var started = Stopwatch.StartNew();
        var error = await Assert.ThrowsAnyAsync<E2EException>(() => recorder.StopAsync());
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.True(started.Elapsed < TimeSpan.FromMilliseconds(14_000));
    }

    [Fact]
    public async Task Ends_a_recording_whose_window_never_answers_the_start_of_its_screencast()
    {
        var (_, windows, directory, ffmpeg) = await TwoWindowsAsync();
        var busy = windows.Open()[0].Page;
        // A page that never yields: the window answers no DevTools call its renderer handles.
        Fire(busy.Session.SendAsync("Runtime.evaluate", new { expression = "while (true) {}" }));
        var recorder = new Recorder(ffmpeg, directory, "video/busy.webm", _ => true);
        recorder.Follow(busy);
        await Delay(300);
        var started = Stopwatch.StartNew();
        Assert.Empty(await recorder.StopAsync());
        Assert.True(started.Elapsed < TimeSpan.FromMilliseconds(5000));
        Assert.False(File.Exists(Path.Combine(directory, "video", "busy.webm")));
    }

    [Fact]
    public async Task Stops_a_recording_within_seconds_and_keeps_its_video_while_the_main_process_is_busy()
    {
        var output = Directory.CreateTempSubdirectory("e2e-electron-video-").FullName;
        // Path.GetTempPath reads TMP on Windows and TMPDIR elsewhere. The assembly runs one test at a time.
        var temp = OperatingSystem.IsWindows() ? "TMP" : "TMPDIR";
        var previous = Environment.GetEnvironmentVariable(temp);
        try
        {
            var marker = Path.Combine(output, "busy");
            await using var context = await PublicApp.LaunchAsync(
                $$"""
                {{s_twoWindows}}
                app.on('block', (marker) => {
                    const fs = require('node:fs');
                    fs.writeFileSync(marker, 'busy');
                    const end = Date.now() + 15_000;
                    while (Date.now() < end);
                    fs.writeFileSync(marker, 'done');
                });
                """
            );
            await context.App.OpenAsync();

            await context.ScreenEvaluateAsync<object>(
                "() => { document.documentElement.animate({ backgroundColor: ['red', 'blue'] }, { duration: 500, iterations: Infinity }); }"
            );

            Environment.SetEnvironmentVariable(temp, output);
            await context.Screen.StartRecordingAsync();
            await Reading.PollAsync(
                () => Task.FromResult(Directory.GetFiles(output, "*.webm", SearchOption.AllDirectories).Length),
                1,
                TimeSpan.FromSeconds(10)
            );
            Environment.SetEnvironmentVariable(temp, previous);

            Fire(context.EvaluateAsync<object>("({ app }, file) => { app.emit('block', file); }", marker));
            await Reading.PollAsync(() => Task.FromResult(File.Exists(marker)), true);
            var started = Stopwatch.StartNew();

            var videos = await context.Screen.StopRecordingAsync();
            Assert.True(started.Elapsed < TimeSpan.FromMilliseconds(8000));
            var file = Assert.IsType<RecordedVideoFile>(Assert.Single(videos)).Path;
            Assert.Equal("busy", await File.ReadAllTextAsync(marker));
            Assert.EndsWith(".webm", file, StringComparison.Ordinal);
            Assert.NotEmpty(FrameColours(await Ffmpeg(), file));
        }
        finally
        {
            Environment.SetEnvironmentVariable(temp, previous);
            LaunchApp.RemoveDirectory(output);
        }
    }

    [Fact]
    public async Task Keeps_no_frame_of_a_window_it_may_not_show_and_writes_no_file_for_a_recording_with_none()
    {
        var (_, windows, directory, ffmpeg) = await TwoWindowsAsync();
        var open = windows.Open();
        var (one, two) = (open[0], open[1]);
        var partial = new Recorder(ffmpeg, directory, "video/partial.webm", shown => shown == one.Page);
        partial.Follow(one.Page);
        await Delay(300);
        partial.Follow(two.Page);
        await Delay(300);
        Assert.Single(await partial.StopAsync());
        foreach (var frame in FrameColours(ffmpeg, Path.Combine(directory, "video", "partial.webm")))
        {
            Assert.True(frame.Red > 180);
            Assert.True(frame.Blue < 80);
        }

        var none = new Recorder(ffmpeg, directory, "video/none.webm", _ => false);
        none.Follow(one.Page);
        await Delay(300);
        Assert.Empty(await none.StopAsync());
        Assert.False(File.Exists(Path.Combine(directory, "video", "none.webm")));
    }
}
