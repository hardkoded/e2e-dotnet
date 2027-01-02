// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.Json;
using E2E.Electron.Tests.IntegrationLaunch;
using E2E.Electron.Tests.Support;

namespace E2E.Electron.Tests.Video;

/// <summary>Ported from <c>describe('video')</c> in upstream's <c>packages/electron/tests/integration/video.test.ts</c>.</summary>
[Trait("TestCategory", "RealModel")]
[Trait("TestCategory", "Electron")]
[Collection("Electron apps")]
public sealed class VideoTests : IDisposable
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

    private readonly List<string> _directories = [];

    // Upstream's `vi.unstubAllEnvs`. The assembly runs one test at a time.
    private readonly Dictionary<string, string?> _environment = [];

    public void Dispose()
    {
        UnstubEnvironment();
        foreach (var directory in _directories)
        {
            LaunchApp.RemoveDirectory(directory);
        }
    }

    private static string Page(string title, string colour) =>
        PublicApp.Literal(PublicApp.DataUrl($"<title>{title}</title><body style=\"margin:0;background:{colour}\">"));

    private static Task RecordAsync(int milliseconds) => Task.Delay(milliseconds);

    private static Task<string> FfmpegAsync() =>
        E2E.Electron.Ffmpeg.EnsureFfmpegAsync(
            new Dictionary<string, string?>(
                Environment
                    .GetEnvironmentVariables()
                    .Cast<System.Collections.DictionaryEntry>()
                    .Select(entry => new KeyValuePair<string, string?>((string)entry.Key, entry.Value as string))
            ),
            CancellationToken.None
        );

    private void StubEnvironment(string name, string value)
    {
        _environment.TryAdd(name, Environment.GetEnvironmentVariable(name));
        Environment.SetEnvironmentVariable(name, value);
    }

    private void UnstubEnvironment()
    {
        foreach (var (name, value) in _environment)
        {
            Environment.SetEnvironmentVariable(name, value);
        }

        _environment.Clear();
    }

    private string TempFolder()
    {
        var directory = Directory.CreateTempSubdirectory("e2e-electron-video-").FullName;
        _directories.Add(directory);
        return directory;
    }

    private static string FileOf(IReadOnlyList<RecordedVideo> videos) =>
        Assert.IsType<RecordedVideoFile>(Assert.Single(videos)).Path;

    /// <summary>A shell script in place of ffmpeg that writes the path of its output to <c>PathFile</c>. Upstream's <c>encoder</c>.</summary>
    [UnsupportedOSPlatform("windows")]
    private (string Script, string PathFile) Encoder(string body)
    {
        var folder = TempFolder();
        var pathFile = Path.Combine(folder, "output");
        var script = Path.Combine(folder, "ffmpeg.sh");
        File.WriteAllText(
            script,
            $"#!/bin/sh\nfor output; do :; done\nprintf '%s' \"$output\" > {PublicApp.Literal(pathFile)}\n: > \"$output\"\n{body}\n"
        );
        File.SetUnixFileMode(script, (UnixFileMode)0b111_101_101);
        return (script, pathFile);
    }

    private static string RecordedOutput(string pathFile)
    {
        Assert.True(File.Exists(pathFile));
        var output = File.ReadAllText(pathFile);
        Assert.EndsWith(".webm", output, StringComparison.Ordinal);
        return output;
    }

    /// <summary>Each frame of a video as one averaged colour. Upstream's <c>frameColours</c>.</summary>
    private static async Task<List<(int Red, int Green, int Blue)>> FrameColoursAsync(string ffmpeg, string file)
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
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        using var process = Process.Start(info)!;
        using var output = new MemoryStream();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        string stderr;
        try
        {
            var copy = process.StandardOutput.BaseStream.CopyToAsync(output, deadline.Token);
            var errors = process.StandardError.ReadToEndAsync(deadline.Token);
            await Task.WhenAll(copy, errors, process.WaitForExitAsync(deadline.Token));
            stderr = await errors;
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }

        Assert.True(process.ExitCode == 0, $"{ffmpeg} could not decode {file}: {stderr}");
        var bytes = output.ToArray();
        var frames = new List<(int, int, int)>();
        for (var at = 0; at + 2 < bytes.Length; at += 3)
        {
            frames.Add((bytes[at], bytes[at + 1], bytes[at + 2]));
        }

        return frames;
    }

    private static void Fire(Task task) => _ = task.ContinueWith(failed => failed.Exception, TaskScheduler.Default);

    private static async Task AssertNothingShownAsync(PublicApp context)
    {
        var error = await Assert.ThrowsAnyAsync<E2EException>(() => context.Screen.StopRecordingAsync());
        Assert.Contains("nothing was shown while recording", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Records_the_active_window_and_the_next_one_made_active_into_one_video()
    {
        await using var context = await PublicApp.LaunchAsync(s_twoWindows);
        await context.App.OpenAsync();
        var two = await context.Context.WaitForScreenAsync(new ScreenMatcher { Title = "Two" });

        await context.Screen.StartRecordingAsync();
        await RecordAsync(400);
        await two.ActivateAsync();
        await RecordAsync(400);
        var file = FileOf(await context.Screen.StopRecordingAsync());
        var frames = await FrameColoursAsync(await FfmpegAsync(), file);

        Assert.True(frames.Count > 20);
        Assert.True(frames[0].Red > 180);
        Assert.True(frames[0].Blue < 80);
        Assert.True(frames[^1].Red < 80);
        Assert.True(frames[^1].Blue > 180);
    }

    [Fact]
    public async Task Records_a_window_larger_than_the_first_one_as_a_new_video_at_its_own_size()
    {
        await using var context = await PublicApp.LaunchAsync(
            $$"""
            require('electron').Menu.setApplicationMenu(null);
            app.whenReady().then(async () => {
              await new BrowserWindow({ show: {{s_shown}}, width: 200, height: 120, useContentSize: true }).loadURL({{Page(
                "Small",
                "rgb(255,0,0)"
            )}});
              await new BrowserWindow({ show: {{s_shown}}, width: 400, height: 300, useContentSize: true }).loadURL({{Page(
                "Large",
                "rgb(0,0,255)"
            )}});
            });
            """
        );
        await context.App.OpenAsync();
        var large = await context.Context.WaitForScreenAsync(new ScreenMatcher { Title = "Large" });

        await context.Screen.StartRecordingAsync();
        await RecordAsync(400);
        await large.ActivateAsync();
        await RecordAsync(400);
        var videos = await context.Screen.StopRecordingAsync();
        var ffmpeg = await FfmpegAsync();
        var sizes = new List<string>();
        foreach (var video in videos)
        {
            sizes.Add(await SizeOfAsync(ffmpeg, Assert.IsType<RecordedVideoFile>(video).Path));
        }

        Assert.Equal(["200x120", "400x300"], sizes);
    }

    [Fact]
    public async Task Keeps_one_video_when_the_next_window_is_only_a_little_larger()
    {
        await using var context = await PublicApp.LaunchAsync(
            $$"""
            require('electron').Menu.setApplicationMenu(null);
            app.whenReady().then(async () => {
              await new BrowserWindow({ show: {{s_shown}}, width: 400, height: 300, useContentSize: true }).loadURL({{Page(
                "First",
                "rgb(255,0,0)"
            )}});
              await new BrowserWindow({ show: {{s_shown}}, width: 440, height: 330, useContentSize: true }).loadURL({{Page(
                "Second",
                "rgb(0,0,255)"
            )}});
            });
            """
        );
        await context.App.OpenAsync();
        var second = await context.Context.WaitForScreenAsync(new ScreenMatcher { Title = "Second" });

        await context.Screen.StartRecordingAsync();
        await RecordAsync(400);
        await second.ActivateAsync();
        await RecordAsync(400);

        Assert.Single(await context.Screen.StopRecordingAsync());
    }

    /// <summary>The size of a video's picture, as ffmpeg reports it.</summary>
    private static async Task<string> SizeOfAsync(string ffmpeg, string file)
    {
        var info = new ProcessStartInfo(ffmpeg)
        {
            ArgumentList = { "-i", file },
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        using var process = Process.Start(info)!;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            var stderr = await process.StandardError.ReadToEndAsync(deadline.Token);
            await process.WaitForExitAsync(deadline.Token);
            return System.Text.RegularExpressions.Regex.Match(stderr, @"Video:.*?, (\d+x\d+)").Groups[1].Value;
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
    }

    /// <summary>Upstream names it "records a window the app never showed" where no window is shown (macOS).</summary>
    [Fact]
    public async Task Records_a_window_the_app_showed_and_then_hid()
    {
        const string Blinking =
            "<body style=\"margin:0;background:rgb(255,0,0)\"><script>let blue = false; setInterval(() => { blue = !blue; document.body.style.background = blue ? \"rgb(0,0,255)\" : \"rgb(255,0,0)\"; }, 100)</script>";
        await using var context = await PublicApp.LaunchAsync(
            $$"""
            app.whenReady().then(async () => {
              const window = new BrowserWindow({ show: {{s_shown}}, width: 300, height: 200 });
              await window.loadURL({{PublicApp.Literal(PublicApp.DataUrl(Blinking))}});
              setTimeout(() => window.hide(), {{(int)LaunchApp.ShownTime.TotalMilliseconds}});
            });
            """
        );
        await context.App.OpenAsync();

        await LaunchTestHelpers.PollAsync(
            async () =>
                string.Join(
                    ',',
                    await context.EvaluateAsync<bool[]>(
                        "({ BrowserWindow }) => BrowserWindow.getAllWindows().map((window) => window.isVisible())"
                    ) ?? []
                ),
            "False",
            TimeSpan.FromSeconds(10)
        );

        await context.Screen.StartRecordingAsync();
        await RecordAsync(1500);
        var file = FileOf(await context.Screen.StopRecordingAsync());
        var frames = await FrameColoursAsync(await FfmpegAsync(), file);

        Assert.Contains(frames, frame => frame.Red > 180 && frame.Blue < 80);
        Assert.Contains(frames, frame => frame.Red < 80 && frame.Blue > 180);
    }

    [FactSkipOnWindows]
    [UnsupportedOSPlatform("windows")]
    public async Task Fails_a_recording_and_keeps_no_file_when_the_encoder_fails_before_writing_video()
    {
        var failing = Encoder("cat > /dev/null\nexit 23");
        StubEnvironment("E2E_FFMPEG_PATH", failing.Script);

        await using var context = await PublicApp.LaunchAsync(s_twoWindows);
        await context.App.OpenAsync();

        await context.Screen.StartRecordingAsync();
        await RecordAsync(300);

        var error = await Assert.ThrowsAnyAsync<E2EException>(() => context.Screen.StopRecordingAsync());
        Assert.Contains("exited with 23", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(RecordedOutput(failing.PathFile)));
    }

    [FactSkipOnWindows]
    [UnsupportedOSPlatform("windows")]
    public async Task Fails_a_recording_within_seconds_when_the_encoder_stops_reading_its_frames()
    {
        // Noise, redrawn every frame: each JPEG is large, so the encoder's input pipe fills in a moment.
        const string Noise =
            "<body style=\"margin:0\"><canvas width=\"600\" height=\"400\"></canvas><script>const c = document.querySelector(\"canvas\").getContext(\"2d\"); const image = c.createImageData(600, 400); setInterval(() => { for (let i = 0; i < image.data.length; i += 1) image.data[i] = Math.random() * 256; c.putImageData(image, 0, 0); }, 30)</script>";
        var stuck = Encoder("exec sleep 60");
        StubEnvironment("E2E_FFMPEG_PATH", stuck.Script);

        await using var context = await PublicApp.LaunchAsync(
            $$"""app.whenReady().then(() => new BrowserWindow({ show: {{s_shown}}, width: 600, height: 400 }).loadURL({{PublicApp.Literal(
                PublicApp.DataUrl(Noise)
            )}}));"""
        );
        await context.App.OpenAsync();

        await context.Screen.StartRecordingAsync();
        await RecordAsync(2000);
        var started = Stopwatch.StartNew();

        var error = await Assert.ThrowsAnyAsync<E2EException>(() => context.Screen.StopRecordingAsync());
        Assert.Contains("could not be finalized: ffmpeg was killed", error.Message, StringComparison.Ordinal);
        Assert.True(started.Elapsed < TimeSpan.FromMilliseconds(14_000));
        Assert.False(File.Exists(RecordedOutput(stuck.PathFile)));
    }

    [Fact]
    public async Task Ends_a_recording_with_no_video_when_the_windows_page_never_yields()
    {
        await using var context = await PublicApp.LaunchAsync(s_twoWindows);
        await context.App.OpenAsync();

        Fire(context.ScreenEvaluateAsync<object>("() => { console.log('busy'); while (true) {} }"));
        await LaunchTestHelpers.PollAsync(
            async () => (await context.App.Logs.SnapshotAsync()).Any(entry => entry.Text == "busy"),
            true
        );

        await context.Screen.StartRecordingAsync();
        await RecordAsync(300);
        var started = Stopwatch.StartNew();

        await AssertNothingShownAsync(context);
        Assert.True(started.Elapsed < TimeSpan.FromMilliseconds(5000));
    }

    [Fact]
    public async Task Stops_a_recording_within_seconds_and_keeps_its_video_while_the_main_process_is_busy()
    {
        var output = TempFolder();
        // Path.GetTempPath reads TMP on Windows and TMPDIR elsewhere.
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

        StubEnvironment(OperatingSystem.IsWindows() ? "TMP" : "TMPDIR", output);
        await context.Screen.StartRecordingAsync();
        await LaunchTestHelpers.PollAsync(
            () => Task.FromResult(Directory.GetFiles(output, "*.webm", SearchOption.AllDirectories).Length),
            1,
            TimeSpan.FromSeconds(10)
        );
        UnstubEnvironment();

        Fire(context.EvaluateAsync<object>("({ app }, file) => { app.emit('block', file); }", marker));
        await LaunchTestHelpers.PollAsync(() => Task.FromResult(File.Exists(marker)), true);
        var started = Stopwatch.StartNew();

        var file = FileOf(await context.Screen.StopRecordingAsync());
        Assert.True(started.Elapsed < TimeSpan.FromMilliseconds(8000));
        Assert.Equal("busy", await File.ReadAllTextAsync(marker));
        Assert.EndsWith(".webm", file, StringComparison.Ordinal);
        Assert.NotEmpty(await FrameColoursAsync(await FfmpegAsync(), file));
    }
}
