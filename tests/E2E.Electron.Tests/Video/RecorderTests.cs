// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine.Cdp;
using Microsoft.Extensions.Time.Testing;

namespace E2E.Electron.Tests.Video;

/// <summary>Ported from <c>describe.skipIf(process.platform === 'win32')('Recorder')</c> in upstream's <c>packages/electron/tests/unit/video.test.ts</c>.</summary>
public sealed class RecorderTests : IDisposable
{
    private readonly List<string> _directories = [];

    public void Dispose()
    {
        foreach (var directory in _directories)
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Starts_no_screencast_for_a_window_switch_that_the_end_of_the_recording_left_waiting()
    {
        // upstream: describe.skipIf(process.platform === 'win32'); the encoder below is a shell script.
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var directory = Directory.CreateTempSubdirectory("e2e-electron-video-").FullName;
        _directories.Add(directory);
        // An encoder that takes every frame and writes nothing.
        var encoder = Path.Combine(directory, "ffmpeg.sh");
        await File.WriteAllTextAsync(encoder, "#!/bin/sh\ncat > /dev/null\n");
        File.SetUnixFileMode(encoder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var one = new FakePage();
        var two = new FakePage();
        var startOne = one.Hold("Page.startScreencast");
        var recorder = new Recorder(encoder, directory, "video.webm");
        recorder.Follow(one.Page);
        recorder.Follow(two.Page);
        var stopping = recorder.StopAsync();
        // The switch to the first window ends a second into the two the recording's end waits; the switch to the second then waits on the first's stop past them.
        var stopOne = one.Hold("Page.stopScreencast");
        await Task.Delay(1000);
        startOne.Answer();
        await stopping;
        stopOne.Answer();
        await Task.Delay(100);
        Assert.DoesNotContain("Page.startScreencast", two.Sent);
        Assert.False(two.Page.Recording);
        Assert.Equal(0, two.Page.Session.ListenerCount("Page.screencastFrame"));
    }

    [Fact]
    public async Task Goes_on_to_the_next_window_when_a_window_never_answers_with_its_size()
    {
        // upstream: describe.skipIf(process.platform === 'win32'); the encoder below is a shell script.
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var directory = Directory.CreateTempSubdirectory("e2e-electron-video-").FullName;
        _directories.Add(directory);
        var encoder = Path.Combine(directory, "ffmpeg.sh");
        await File.WriteAllTextAsync(encoder, "#!/bin/sh\ncat > /dev/null\n");
        File.SetUnixFileMode(encoder, (UnixFileMode)0b111_101_101);
        var one = new FakePage();
        var busy = new FakePage();
        busy.Hold("Runtime.evaluate");
        var recorder = new Recorder(encoder, directory, "video.webm");
        try
        {
            recorder.Follow(one.Page);
            recorder.Follow(busy.Page);
            recorder.Follow(one.Page);
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (one.Sent.Count(method => method == "Page.startScreencast") < 2)
            {
                Assert.True(DateTime.UtcNow < deadline, "the recording never went back to the first window");
                await Task.Delay(20);
            }
        }
        finally
        {
            await recorder.AbandonAsync();
        }
    }

    [Fact]
    public async Task Kills_an_encoder_that_is_still_closing_when_the_recording_runs_out_of_close_time()
    {
        // upstream: describe.skipIf(process.platform === 'win32'); the encoder below is a shell script.
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var directory = Directory.CreateTempSubdirectory("e2e-electron-video-").FullName;
        _directories.Add(directory);
        var encoder = Path.Combine(directory, "ffmpeg.sh");
        await File.WriteAllTextAsync(encoder, "#!/bin/sh\nexec sleep 60\n");
        File.SetUnixFileMode(encoder, (UnixFileMode)0b111_101_101);
        var page = new FakePage();
        async Task SentAsync(string method)
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (!page.Sent.Contains(method))
            {
                Assert.True(DateTime.UtcNow < deadline, $"{method} was never sent");
                await Task.Delay(10);
            }
        }

        var recorder = new Recorder(encoder, directory, "video.webm");
        try
        {
            recorder.Follow(page.Page);
            await SentAsync("Page.captureScreenshot");
            page.Hold("Page.stopScreencast");
            var stopping = System.Diagnostics.Stopwatch.StartNew();
            var failed = await Assert.ThrowsAsync<EngineException>(() => recorder.StopAsync());
            Assert.Contains("ffmpeg was killed", failed.Message, StringComparison.Ordinal);
            // The stop's own deadline killed it: an encoder's own, started after the held screencast stop, would end later.
            Assert.True(stopping.Elapsed < TimeSpan.FromSeconds(11.5), $"stopped after {stopping.Elapsed}");
        }
        finally
        {
            await recorder.AbandonAsync();
        }
    }

    [Fact]
    public async Task Encodes_the_repeats_of_a_still_window_as_it_stays_still_not_all_at_once_when_the_recording_stops()
    {
        // upstream: describe.skipIf(process.platform === 'win32'); the encoder below is a shell script.
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var directory = Directory.CreateTempSubdirectory("e2e-electron-video-").FullName;
        _directories.Add(directory);
        var encoder = Path.Combine(directory, "ffmpeg.sh");
        await File.WriteAllTextAsync(encoder, "#!/bin/sh\nfor output; do :; done\ncat > \"$output\"\n");
        File.SetUnixFileMode(encoder, (UnixFileMode)0b111_101_101);
        var output = Path.Combine(directory, "video.webm");
        double Frames() => (File.Exists(output) ? new FileInfo(output).Length : 0) / 3.0;
        async Task Until(double count)
        {
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (Frames() < count)
            {
                if (DateTime.UtcNow > deadline)
                {
                    throw new InvalidOperationException(
                        FormattableString.Invariant($"the encoder took {Frames()} frames, expected {count}")
                    );
                }

                await Task.Delay(20);
            }
        }

        var clock = new FakeTimeProvider();
        var recorder = new Recorder(encoder, directory, "video.webm", clock);
        try
        {
            recorder.Follow(new FakePage().Page);
            await Until(1);
            clock.Advance(TimeSpan.FromSeconds(1));
            await Until(25);
            Assert.Equal(25.0, Frames());
            Assert.Single(await recorder.StopAsync());
        }
        finally
        {
            await recorder.AbandonAsync();
        }
    }

    /// <summary>A call the test answers when it chooses.</summary>
    private sealed class Held
    {
        public Action Answer { get; set; } = () => { };
    }

    /// <summary>
    /// The part of a page target a recording drives: its DevTools session, which answers every call at once unless the test holds that
    /// method, and whether a screencast runs on it. .NET-only: a real <see cref="PageTarget"/> over a scripted transport, where upstream
    /// casts a hand-made object.
    /// </summary>
    private sealed class FakePage
    {
        private readonly object _gate = new();
        private readonly Dictionary<string, Queue<Held>> _holds = [];
        private readonly HoldingTransport _transport;

        public FakePage()
        {
            _transport = new HoldingTransport(Answer);
            Page = new PageTarget("target", new E2E.Engine.Cdp.Connection(_transport).Root, "file:///app/index.html");
        }

        public PageTarget Page { get; }

        public List<string> Sent { get; } = [];

        /// <summary>Holds the next call of <paramref name="method"/> until the returned <c>Answer</c> is called.</summary>
        public Held Hold(string method)
        {
            var held = new Held();
            lock (_gate)
            {
                if (!_holds.TryGetValue(method, out var queue))
                {
                    _holds[method] = queue = new Queue<Held>();
                }

                queue.Enqueue(held);
            }

            return held;
        }

        private static string AnswerOf(string method) =>
            method switch
            {
                "Runtime.evaluate" => """{"result":{"value":[100,100]}}""",
                "Page.captureScreenshot" => """{"data":"AAAA"}""",
                _ => "{}",
            };

        private string? Answer(long id, string method, Action<string> reply)
        {
            lock (_gate)
            {
                Sent.Add(method);
                if (_holds.TryGetValue(method, out var queue) && queue.TryDequeue(out var held))
                {
                    held.Answer = () => reply(AnswerOf(method));
                    return null;
                }
            }

            return AnswerOf(method);
        }

        private sealed class HoldingTransport(Func<long, string, Action<string>, string?> answer) : ITransport
        {
            private Action<string> _onMessage = _ => { };

            public void Send(string message)
            {
                var sent = JsonNode.Parse(message)!.AsObject();
                var id = sent["id"]!.GetValue<long>();
                var result = answer(id, sent["method"]!.GetValue<string>(), body =>
                    _onMessage($"{{\"id\":{id},\"result\":{body}}}")
                );
                if (result is not null)
                {
                    _onMessage($"{{\"id\":{id},\"result\":{result}}}");
                }
            }

            public void OnMessage(Action<string> handler) => _onMessage = handler;

            public void OnClose(Action handler) { }

            public void Close() { }
        }
    }
}
