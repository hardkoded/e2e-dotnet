// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Electron.Cdp;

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
        var recorder = new Recorder(encoder, directory, "video.webm", _ => true);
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
        // No frame listener is left on the window: a frame it sends is not acknowledged.
        two.Emit("Page.screencastFrame", new JsonObject { ["data"] = "AAAA", ["sessionId"] = 1 });
        await Task.Delay(100);
        Assert.DoesNotContain("Page.screencastFrameAck", two.Sent);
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
            Page = new PageTarget("target", new Cdp.Connection(_transport).Root, "file:///app/index.html");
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

        public void Emit(string method, JsonNode parameters) =>
            _transport.Receive(new JsonObject { ["method"] = method, ["params"] = parameters }.ToJsonString());

        private static string AnswerOf(string method) =>
            method switch
            {
                "Page.getLayoutMetrics" => """{"cssVisualViewport":{"clientWidth":100,"clientHeight":100}}""",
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

            public void Receive(string message) => _onMessage(message);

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
