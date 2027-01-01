// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosXctest;
using CoreCall = E2E.MobileExperimental.Core.Call;
using CoreClient = E2E.MobileExperimental.Core.IosXctest.Client;
using CoreProtocol = E2E.MobileExperimental.Core.IosXctest.Protocol;
using CoreSession = E2E.MobileExperimental.Core.IosXctest.Session;

namespace E2E.MobileExperimental.Tests.Core.IosXctest;

/// <summary>Upstream's <c>ios_xctest/tests.rs</c>: the client and the session against a runner that a test scripts.</summary>
public sealed class IosXctestTests : IDisposable
{
    private const string Token = "0123456789abcdef";
    private const string Shop = "com.example.shop";
    private const string Hint = "you@example.com";
    private const string Springboard = "com.apple.springboard";

    private readonly List<IDisposable> _open = [];

    public void Dispose()
    {
        foreach (var open in Enumerable.Reverse(_open))
        {
            open.Dispose();
        }
    }

    private abstract record Answer
    {
        internal sealed record Json(string Value) : Answer;

        internal sealed record Bytes(byte[] Value) : Answer;

        internal sealed record Refuse(string Code, bool Delivered) : Answer;

        /// <summary>Closes the connection with no answer.</summary>
        internal sealed record Hang : Answer;

        /// <summary>Leaves the request without an answer, and the connection open.</summary>
        internal sealed record Silence : Answer;
    }

    private static Answer Null() => new Answer.Json("null");

    private static Answer Json(JsonNode node) => new Answer.Json(node.ToJsonString());

    private static string Op(JsonObject request) => (string?)request["op"] ?? "";

    private static TcpListener Listener()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return listener;
    }

    private static Link LinkTo(TcpListener listener) =>
        new(new Route.Tcp("127.0.0.1", (ushort)((IPEndPoint)listener.LocalEndpoint).Port), Token);

    /// <summary>A port that nothing listens on.</summary>
    private static Link Gone()
    {
        using var listener = Listener();
        return LinkTo(listener);
    }

    private static bool Read(NetworkStream stream, byte[] buffer)
    {
        try
        {
            return stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false) == buffer.Length;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static void Serve(
        TcpClient client,
        BlockingCollection<JsonObject> seen,
        ref int count,
        Func<JsonObject, int, Answer> answer
    )
    {
        using var owned = client;
        var stream = client.GetStream();
        var first = new byte[4];
        while (Read(stream, first))
        {
            var body = new byte[BinaryPrimitives.ReadUInt32BigEndian(first)];
            Assert.True(Read(stream, body));
            var request = JsonNode.Parse(body)!.AsObject();
            var token = (string?)request["token"];
            request.Remove("token");
            if (Op(request) == "hello")
            {
                Assert.Null(token);
                var proof = new JsonObject { ["proof"] = CoreProtocol.Prove(Token, (string)request["nonce"]!) };
                stream.Write(Fakes.ReplyFrame(true, proof.ToJsonString()));
                continue;
            }

            Assert.Equal(Token, token);
            seen.Add((JsonObject)request.DeepClone());
            var frame = answer(request, count) switch
            {
                Answer.Json json => Fakes.ReplyFrame(true, json.Value),
                Answer.Bytes bytes => Fakes.ReplyFrame(true, "null", bytes.Value),
                Answer.Refuse refuse => Fakes.ReplyFrame(
                    false,
                    new JsonObject
                    {
                        ["code"] = refuse.Code,
                        ["message"] = "no",
                        ["delivered"] = refuse.Delivered,
                    }.ToJsonString()
                ),
                var unanswered => unanswered is Answer.Hang ? null : [],
            };
            count++;
            if (frame is null)
            {
                return;
            }

            try
            {
                stream.Write(frame);
            }
            catch (IOException)
            {
                return;
            }
        }
    }

    private sealed class Runner : IDisposable
    {
        private readonly TcpListener _listener = Listener();
        private readonly BlockingCollection<JsonObject> _seen = [];

        // What failed on the runner's thread, which would end the test host if it were thrown there.
        private volatile Exception? _failure;

        private readonly Thread _serving;
        private readonly Lock _turn = new();
        private Socket? _client;
        private bool _closed;

        /// <summary>Serves one client after another. <paramref name="answer"/> gets each request and how many came before it.</summary>
        public Runner(Func<JsonObject, int, Answer> answer)
        {
            _serving = new Thread(() =>
            {
                var count = 0;
                while (true)
                {
                    TcpClient client;
                    try
                    {
                        client = _listener.AcceptTcpClient();
                    }
                    catch (Exception)
                    {
                        // Stopping the listener while this thread is about to accept
                        // throws from inside the accept, and no client will ever
                        // arrive, so the thread ends.
                        return;
                    }

                    lock (_turn)
                    {
                        if (_closed)
                        {
                            client.Dispose();
                            return;
                        }

                        _client = client.Client;
                    }

                    try
                    {
                        Serve(client, _seen, ref count, answer);
                    }
#pragma warning disable CA1031 // Whatever it is, it goes to the test's thread.
                    catch (Exception error)
#pragma warning restore CA1031
                    {
                        _failure ??= error;
                    }
                }
            })
            {
                IsBackground = true,
            };
            _serving.Start();
        }

        public Link Link() => LinkTo(_listener);

        public CoreClient Client() => new(Link(), restart: null);

        public CoreSession Session() =>
            new(Link(), 3.0, new Mac(), _ =>
                throw new DriverFailureException(DriverFailure.Engine("it stays gone").AsRetryable())
            );

        /// <summary>The next request, once it came.</summary>
        public JsonObject Next()
        {
            var came = _seen.TryTake(out var request, TimeSpan.FromSeconds(30));
            Assert.True(came, $"no request came: {_failure}");
            return request!;
        }

        /// <summary>The requests so far, without their token.</summary>
        public List<JsonObject> Requests()
        {
            var requests = new List<JsonObject>();
            while (_seen.TryTake(out var request))
            {
                requests.Add(request);
            }

            return requests;
        }

        public List<string> Ops() => Requests().Select(Op).ToList();

        [SlopwatchSuppress("SW003", "A client that is gone already has nothing left to shut down")]
        public void Dispose()
        {
            lock (_turn)
            {
                _closed = true;
                try
                {
                    // Its next read ends, so the thread does too, and has said what failed by then.
                    _client?.Shutdown(SocketShutdown.Both);
                }
                catch (Exception error) when (error is SocketException or ObjectDisposedException)
                {
                    // That client is gone already.
                }
            }

            _listener.Dispose();
            Assert.True(_serving.Join(TimeSpan.FromSeconds(30)), "the runner did not stop");
            Assert.True(_failure is null, $"the runner failed: {_failure}");
        }
    }

    private Runner Start(Func<JsonObject, int, Answer> answer)
    {
        var runner = new Runner(answer);
        _open.Add(runner);
        return runner;
    }

    private CoreClient Own(CoreClient client)
    {
        _open.Add(client);
        return client;
    }

    private CoreClient ClientOf(Runner runner) => Own(runner.Client());

    private CoreSession SessionOf(Runner runner)
    {
        var session = runner.Session();
        _open.Add(session);
        return session;
    }

    private static CoreCall Call(int milliseconds) => Fakes.Call("tap", milliseconds);

    private static JsonObject TapRequest() =>
        new()
        {
            ["op"] = "tap",
            ["x"] = 1,
            ["y"] = 2,
        };

    [Fact]
    public void A_read_whose_answer_was_lost_is_asked_again()
    {
        var runner = Start((_, count) => count == 0 ? new Answer.Hang() : new Answer.Json("true"));
        var reply = ClientOf(runner).Send(Effect.Read, new JsonObject { ["op"] = "ping" }, Call(5000));
        Assert.True(reply.Read<bool>());
        Assert.Equal(["ping", "ping"], runner.Ops());
    }

    [Fact]
    public void Input_whose_answer_was_lost_is_delivered_and_never_sent_twice()
    {
        var runner = Start((_, _) => new Answer.Hang());
        var failure = Fakes.Fails(() => ClientOf(runner).Send(Effect.Act, TapRequest(), Call(5000)));
        Assert.Equal(
            (DriverErrorCode.EngineFailure, true, false),
            (failure.Code, failure.Delivered, failure.Retryable)
        );
        Assert.Equal(["tap"], runner.Ops());
    }

    [Fact]
    public void Input_still_out_when_the_time_ends_is_delivered_and_a_read_is_not()
    {
        var runner = Start((_, _) => new Answer.Silence());
        DriverFailure Failure(Effect effect)
        {
            // The runner serves one client after another, so this one must be gone before the next.
            using var client = runner.Client();
            return Fakes.Fails(() => client.Send(effect, TapRequest(), Call(120)));
        }

        var (act, read) = (Failure(Effect.Act), Failure(Effect.Read));
        Assert.Equal((DriverErrorCode.Timeout, true), (act.Code, act.Delivered));
        Assert.Equal((DriverErrorCode.Timeout, false), (read.Code, read.Delivered));
    }

    [Fact]
    public async Task A_cancel_ends_a_request_that_is_still_out()
    {
        var runner = Start((_, _) => new Answer.Silence());
        var token = new CancelToken();
        var cancelled = new CoreCall("tap", TimeSpan.FromSeconds(60), token);
        var client = ClientOf(runner);
        var started = Stopwatch.StartNew();
        var sending = Task.Run(() => Fakes.Fails(() => client.Send(Effect.Act, TapRequest(), cancelled)));
        runner.Next();
        token.Cancel();
        var failure = await sending;
        Assert.Equal((DriverErrorCode.Cancelled, true), (failure.Code, failure.Delivered));
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(30));
    }

    [Fact]
    public async Task A_busy_runner_is_waited_for_and_then_gets_the_input_once()
    {
        var runner = Start((_, count) => count < 3 ? new Answer.Refuse("BUSY", false) : Null());
        ClientOf(runner).Send(Effect.Act, TapRequest(), Call(5000));
        Assert.Equal(4, runner.Ops().Count);

        // The first request finds it busy, and from then on nothing answers, so the time ends before the input is sent again.
        using var listener = Listener();
        using var seen = new BlockingCollection<JsonObject>();
        // A thread of its own, as upstream's: a pool thread can be slower to start than the call's time.
        var taken = Task.Factory.StartNew(
            () =>
            {
                var count = 0;
                Serve(listener.AcceptTcpClient(), seen, ref count, (_, _) => new Answer.Refuse("BUSY", false));
            },
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default
        );
        using var client = new CoreClient(LinkTo(listener), restart: null);
        var failure = Fakes.Fails(() => client.Send(Effect.Act, TapRequest(), Call(1500)));
        Assert.Equal((DriverErrorCode.Timeout, false), (failure.Code, failure.Delivered));
        Assert.Contains("another client", failure.Message, StringComparison.Ordinal);
        await taken;
        Assert.Single(seen);
    }

    [Fact]
    public void A_runner_that_is_gone_is_started_again_before_the_input()
    {
        var runner = Start((_, _) => Null());
        var link = Gone();
        var failure = Fakes.Fails(() =>
            Own(new CoreClient(link, restart: null)).Send(Effect.Act, TapRequest(), Call(5000))
        );
        Assert.Equal((false, true), (failure.Delivered, failure.Retryable));
        var started = runner.Link();
        Own(new CoreClient(link, (_, _) => started)).Send(Effect.Act, TapRequest(), Call(5000));
        Assert.Equal(["tap"], runner.Ops());
    }

    [Fact]
    public void Input_is_not_out_when_the_app_does_not_come_back_with_its_runner()
    {
        var client = Own(
            new CoreClient(Gone(), (_, _) =>
                throw new DriverFailureException(DriverFailure.Engine("the app did not start").AsDelivered())
            )
        );
        var failure = Fakes.Fails(() => client.Send(Effect.Act, TapRequest(), Call(5000)));
        Assert.Equal(("the app did not start", false), (failure.Message, failure.Delivered));
    }

    [Fact]
    public void A_screenshot_comes_whole_with_the_scale_the_session_opened_with()
    {
        var png = new byte[24 + 300_000];
        ((ReadOnlySpan<byte>)[0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10, 0, 0, 0, 13]).CopyTo(png);
        "IHDR"u8.CopyTo(png.AsSpan(12));
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(16), 1206);
        BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(20), 2622);
        png.AsSpan(24).Fill(7);
        var runner = Start((_, _) => new Answer.Bytes(png));
        // As a phone, whose status bar stays as it is.
        var parameters = new ScreenshotParams { Format = ImageFormat.Png, NormalizeStatusBar = true };
        var taken = SessionOf(runner).Screenshot(parameters, Call(5000));
        Assert.Equal((1206u, 2622u, 3.0), (taken.Width, taken.Height, taken.Scale));
        Assert.Equal(png, taken.Data);
        Assert.Equal(["screenshot"], runner.Ops());
    }

    /// <summary>A node's row. <paramref name="texts"/> are its identifier, label, value, and placeholder.</summary>
    private static JsonArray Row(
        int depth,
        int kind,
        int flags,
        int x,
        int y,
        int width,
        int height,
        params string[] texts
    ) => new([depth, kind, flags, x, y, width, height, .. texts.Select(text => (JsonNode?)text)]);

    /// <summary>A screen of one window with these rows in it.</summary>
    private static Answer Screen(string app, params JsonArray[] rows)
    {
        var nodes = new JsonArray(Row(0, 2, 0, 0, 0, 400, 800, "", "Shop"), Row(1, 4, 0, 0, 0, 400, 800));
        foreach (var row in rows)
        {
            nodes.Add(row.DeepClone());
        }

        return Json(
            new JsonObject
            {
                ["app"] = app,
                ["orientation"] = 1,
                ["scale"] = 3.0,
                ["screen"] = new JsonArray(400, 800),
                ["truncated"] = false,
                ["nodes"] = nodes,
            }
        );
    }

    private static Answer Front(string bundleId, int pid) =>
        Json(new JsonObject { ["bundleId"] = bundleId, ["pid"] = pid });

    private static JsonArray Field(string value, bool focused) =>
        Row(2, 49, focused ? 4 : 0, 20, 100, 360, 40, "email", "", value, Hint);

    private static FillParams Fill(string text) =>
        new()
        {
            Point = new Point(200, 120),
            Text = text,
            Sensitive = false,
        };

    private static SnapshotParams Whole() => new() { InteractiveOnly = false };

    private static AppOpenParams Open(string app) =>
        new()
        {
            BundleId = app,
            Relaunch = false,
            Arguments = [],
            Environment = new Dictionary<string, string>(),
        };

    /// <summary>A field that a tap focuses and that takes keys at its end, or after <paramref name="caret"/> characters.</summary>
    private Runner Typing(string value, bool focused, int? caret) =>
        TypingInto((text, has) => Field(text.Length == 0 ? Hint : text, has), value, focused, caret).Runner;

    /// <summary>The same for a password field, with what is really in it.</summary>
    private (Runner Runner, StringBuilder Content) TypingASecret(string value, int? caret)
    {
        static JsonArray Secret(string text, bool focused)
        {
            var shown = text.Length == 0 ? "Password" : new string('\u2022', text.Length);
            return Row(2, 50, focused ? 4 : 0, 20, 100, 360, 40, "password", "", shown, "Password");
        }

        return TypingInto(Secret, value, false, caret);
    }

    private (Runner Runner, StringBuilder Content) TypingInto(
        Func<string, bool, JsonArray> row,
        string value,
        bool focused,
        int? caret
    )
    {
        var content = new StringBuilder(value);
        var selected = false;
        var runner = Start(
            (request, _) =>
            {
                lock (content)
                {
                    switch (Op(request))
                    {
                        case "snapshot":
                            return Screen(Shop, row(content.ToString(), focused));
                        case "tap":
                            focused = true;
                            break;
                        case "multi_tap":
                            selected = true;
                            break;
                        case "type_text":
                            foreach (var key in (string)request["text"]!)
                            {
                                if (selected)
                                {
                                    selected = false;
                                    content.Clear();
                                    caret = null;
                                    if (key == '\b')
                                    {
                                        continue;
                                    }
                                }

                                var at = caret ?? content.Length;
                                if (key == '\b')
                                {
                                    if (at > 0)
                                    {
                                        content.Remove(at - 1, 1);
                                        caret -= 1;
                                    }
                                }
                                else
                                {
                                    content.Insert(at, key);
                                    caret += 1;
                                }
                            }

                            break;
                    }

                    return Null();
                }
            }
        );
        return (runner, content);
    }

    private static string Content(StringBuilder content)
    {
        lock (content)
        {
            return content.ToString();
        }
    }

    private static (string?, List<string>) ValueAfter(Runner runner, CoreSession session)
    {
        var ops = runner.Ops().Where(op => op != "snapshot").ToList();
        var snapshot = session.Snapshot(Whole(), Call(5000));
        var field = snapshot.Nodes.First(node => node.Role == "TextField");
        return (field.HintShowing ? null : field.Value, ops);
    }

    private static List<JsonObject> Typed(Runner runner) =>
        runner.Requests().Where(request => Op(request) == "type_text").ToList();

    [Fact]
    public void A_fill_replaces_what_the_field_holds()
    {
        var runner = Typing("old", false, null);
        var session = SessionOf(runner);
        session.Fill(Fill("new"), Call(5000));
        var (value, ops) = ValueAfter(runner, session);
        Assert.Equal("new", value);
        Assert.Equal(["tap", "type_text"], ops);
        // It has the focus now, and a tap would only move the caret.
        runner.Requests();
        session.Fill(Fill(""), Call(5000));
        (value, ops) = ValueAfter(runner, session);
        Assert.Null(value);
        Assert.Equal(["type_text"], ops);
    }

    [Fact]
    public void Text_that_is_the_same_as_the_placeholder_is_replaced_too()
    {
        static JsonArray Shown(string text, bool focused) => Field(text.Length == 0 ? Hint : text, focused);
        foreach (var caret in new int?[] { null, 3 })
        {
            foreach (var text in new[] { "ada", Hint, "" })
            {
                var (typed, held) = TypingInto(Shown, Hint, false, text.Length == 0 ? null : caret);
                using var session = typed.Session();
                session.Fill(Fill(text), Call(20_000));
                Assert.True(Content(held) == text, $"the caret at {caret}: {Content(held)}");
            }
        }

        // An empty field looks the same, and an app may leave it on a backspace.
        var (runner, content) = TypingInto(Shown, "", false, null);
        using (var empty = runner.Session())
        {
            empty.Fill(Fill("ada"), Call(20_000));
        }

        Assert.Equal("ada", Content(content));
        Assert.Equal(["ada"], Typed(runner).Select(request => (string)request["text"]!));

        static JsonArray Dots(string text, bool focused)
        {
            var shown = new string('\u2022', text.Length == 0 ? 3 : text.Length);
            return Row(2, 50, focused ? 4 : 0, 20, 100, 360, 40, "password", "", shown, "\u2022\u2022\u2022");
        }

        var (secret, password) = TypingInto(Dots, "abc", false, null);
        SessionOf(secret).Fill(Fill("secret") with { Sensitive = true }, Call(20_000));
        Assert.Equal("secret", Content(password));
    }

    [Fact]
    public void A_fill_with_the_caret_inside_the_old_text_leaves_none_of_it()
    {
        var runner = Typing("old text", false, 3);
        var session = SessionOf(runner);
        session.Fill(Fill("new"), Call(5000));
        var (value, ops) = ValueAfter(runner, session);
        Assert.Equal("new", value);
        Assert.Equal(["tap", "type_text", "multi_tap", "type_text", "type_text"], ops);
    }

    [Fact]
    public void Text_that_lost_a_key_is_typed_again_slowly()
    {
        foreach (var secret in new[] { false, true })
        {
            var content = new StringBuilder();
            var typed = 0;
            var runner = Start(
                (request, _) =>
                {
                    lock (content)
                    {
                        switch (Op(request))
                        {
                            case "snapshot" when secret:
                                return Screen(
                                    Shop,
                                    Row(
                                        2,
                                        50,
                                        4,
                                        20,
                                        100,
                                        360,
                                        40,
                                        "password",
                                        "",
                                        new string('\u2022', content.Length),
                                        "Password"
                                    )
                                );
                            case "snapshot":
                                return Screen(Shop, Field(content.Length == 0 ? Hint : content.ToString(), true));
                            case "type_text":
                                var keys = (string)request["text"]!;
                                if (keys.StartsWith('\b'))
                                {
                                    content.Clear();
                                }
                                else
                                {
                                    var at = ++typed == 1 ? keys.IndexOf('e', StringComparison.Ordinal) : -1;
                                    content.Append(at < 0 ? keys : keys.Remove(at, 1));
                                }

                                break;
                        }

                        return Null();
                    }
                }
            );
            SessionOf(runner).Fill(Fill("tester"), Call(5000));
            Assert.Equal("tester", Content(content));
            var rates = Typed(runner)
                .Where(request => (string)request["text"]! == "tester")
                .Select(request => request["rate"]!.GetValue<int>())
                .ToList();
            Assert.True(rates.Count == 2 && rates[1] < rates[0], string.Join(',', rates));
        }
    }

    /// <summary>What a form holds, and which of its fields has the focus.</summary>
    private sealed class Form(int kind, string[] values)
    {
        public int Kind => kind;

        public List<string> Values { get; } = [.. values];

        public int Focused { get; set; }
    }

    /// <summary>A form of unnamed fields, one below the other, that hands each request's keys to <paramref name="takes"/>. A
    /// backspace erases a character.</summary>
    private (Runner Runner, Form Form) FormOf(int kind, string[] values, Action<Form, string> takes)
    {
        var form = new Form(kind, values);
        var runner = Start(
            (request, _) =>
            {
                lock (form)
                {
                    switch (Op(request))
                    {
                        case "snapshot":
                            var rows = form.Values.Select(
                                (value, at) =>
                                    Row(
                                        2,
                                        form.Kind,
                                        form.Focused == at ? 4 : 0,
                                        20,
                                        100 + (100 * at),
                                        360,
                                        40,
                                        "",
                                        "",
                                        value
                                    )
                            );
                            return Screen(Shop, [.. rows]);
                        case "type_text":
                            var keys = (string)request["text"]!;
                            var text = keys.TrimStart('\b');
                            var focused = form.Focused;
                            var held = form.Values[focused];
                            form.Values[focused] = held[..Math.Max(held.Length - (keys.Length - text.Length), 0)];
                            if (text.Length != 0)
                            {
                                takes(form, text);
                            }

                            break;
                    }

                    return Null();
                }
            }
        );
        return (runner, form);
    }

    private static List<string> Values(Form form)
    {
        lock (form)
        {
            return [.. form.Values];
        }
    }

    /// <summary>The texts that went out, each without the backspaces before it.</summary>
    private static List<string> TypedInto(Runner runner) =>
        Typed(runner)
            .Select(request => ((string)request["text"]!).TrimStart('\b'))
            .Where(text => text.Length != 0)
            .ToList();

    [Fact]
    public void A_field_that_the_app_moves_on_to_is_neither_erased_nor_typed_into()
    {
        // A code that goes on after its last digit, and a line break that goes on to the next field.
        foreach (var (kind, text, next) in new[] { (49, "1234", "1"), (49, "anna\n", "ann"), (50, "1234", "1") })
        {
            var (runner, form) = FormOf(kind, ["", next], (form, keys) =>
            {
                form.Values[0] += keys.TrimEnd();
                form.Focused = 1;
            });
            using var session = runner.Session();
            session.Fill(Fill(text), Call(20_000));
            Assert.Equal([text.TrimEnd(), next], Values(form));
            Assert.Equal([text], TypedInto(runner));
        }
    }

    [Fact]
    public void A_long_text_stops_at_the_part_after_which_the_app_moved_on()
    {
        foreach (var kind in new[] { 49, 50 })
        {
            var (runner, form) = FormOf(kind, ["", ""], (form, keys) =>
            {
                form.Values[form.Focused] += keys;
                form.Focused = 1;
            });
            using var session = runner.Session();
            var slow = Fill("1234567890123") with { KeyDelayMs = 80 };
            var failure = Fakes.Fails(() => session.Fill(slow, Call(20_000)));
            Assert.Equal((DriverErrorCode.ElementNotActionable, true), (failure.Code, failure.Delivered));
            Assert.Equal(["123456789012", ""], Values(form));
        }
    }

    [Fact]
    public void A_field_that_only_the_last_erase_empties_is_filled()
    {
        foreach (var (paragraphs, filled) in new[] { (12, true), (13, false) })
        {
            var held = Enumerable.Repeat(new string('x', 20), paragraphs).ToList();
            var selected = false;
            var runner = Start(
                (request, _) =>
                {
                    switch (Op(request))
                    {
                        case "snapshot":
                            return Screen(Shop, Row(2, 52, 4, 20, 100, 360, 40, "note", "", string.Join('\n', held)));
                        case "multi_tap":
                            selected = true;
                            break;
                        case "type_text" when selected:
                            selected = false;
                            if (held.Count > 0)
                            {
                                held.RemoveAt(held.Count - 1);
                            }

                            break;
                        case "type_text":
                            held.Add((string)request["text"]!);
                            break;
                    }

                    return Null();
                }
            );
            using var session = runner.Session();
            DriverErrorCode? outcome = null;
            try
            {
                session.Fill(Fill("new"), Call(20_000));
            }
            catch (DriverFailureException failure)
            {
                outcome = failure.Failure.Code;
            }

            Assert.Equal(filled ? null : DriverErrorCode.ElementNotActionable, outcome);
            Assert.Equal(filled ? ["new"] : [], TypedInto(runner));
        }
    }

    [Fact]
    public void A_full_field_keeps_what_it_has_and_one_that_lost_its_last_keys_gets_them()
    {
        foreach (var kind in new[] { 49, 50 })
        {
            var (full, held) = FormOf(kind, [""], (form, keys) =>
            {
                var all = form.Values[0] + keys;
                form.Values[0] = all[..Math.Min(all.Length, 4)];
            });
            using var session = full.Session();
            session.Fill(Fill("123456"), Call(20_000));
            Assert.Equal(["1234"], Values(held));
            // The text is not typed twice.
            Assert.Equal(["123456", "5"], TypedInto(full));
        }

        var first = true;
        var (runner, form) = FormOf(49, [""], (form, keys) =>
        {
            form.Values[0] += first ? "1234" : keys;
            first = false;
        });
        SessionOf(runner).Fill(Fill("123456"), Call(20_000));
        Assert.Equal(["123456"], Values(form));
        Assert.Equal(["123456", "5", "6"], TypedInto(runner));
    }

    [Fact]
    public void Text_that_loses_a_key_twice_is_a_failure_and_not_typed_a_third_time()
    {
        foreach (var kind in new[] { 49, 50 })
        {
            var (runner, _) = FormOf(kind, [""], (form, keys) =>
            {
                var at = keys.IndexOf('2', StringComparison.Ordinal);
                form.Values[0] += at < 0 ? keys : keys.Remove(at, 1);
            });
            using var session = runner.Session();
            var failure = Fakes.Fails(() => session.Fill(Fill("1234"), Call(20_000)));
            Assert.True(
                failure.Delivered && !failure.Message.Contains("124", StringComparison.Ordinal),
                failure.Message
            );
            Assert.Equal(2, TypedInto(runner).Count(text => text == "1234"));
        }
    }

    [Fact]
    public void A_field_that_drops_every_key_is_a_failure()
    {
        var (runner, _) = FormOf(49, [""], (form, keys) =>
            form.Values[0] += string.Concat(keys.Where(char.IsAsciiDigit))
        );
        var failure = Fakes.Fails(() => SessionOf(runner).Fill(Fill("abc"), Call(20_000)));
        Assert.Equal((DriverErrorCode.ElementNotActionable, true), (failure.Code, failure.Delivered));
        Assert.Equal(["abc"], TypedInto(runner));
    }

    [Fact]
    public void A_fill_of_something_that_takes_no_focus_fails_and_types_nothing()
    {
        var runner = Start(
            (request, _) => Op(request) == "snapshot" ? Screen(Shop, Row(2, 9, 0, 20, 100, 360, 40, "", "Buy")) : Null()
        );
        var failure = Fakes.Fails(() => SessionOf(runner).Fill(Fill("new"), Call(20_000)));
        Assert.Equal((DriverErrorCode.ElementNotActionable, true), (failure.Code, failure.Delivered));
        Assert.DoesNotContain("type_text", runner.Ops());
    }

    [Fact]
    public void Text_is_typed_only_into_something_that_has_the_focus()
    {
        var runner = Typing("", false, null);
        var session = SessionOf(runner);
        var hello = new TypeParams { Text = "hello", Sensitive = true };
        Assert.Equal(DriverErrorCode.ElementNotActionable, Fakes.Fails(() => session.TypeText(hello, Call(5000))).Code);
        session.Tap(new TapParams { Point = new Point(200, 120) }, Call(5000));
        runner.Requests();
        session.TypeText(hello, Call(5000));
        var typed = runner.Requests()[^1];
        Assert.Equal(
            ("type_text", "hello", true),
            ((string)typed["op"]!, (string)typed["text"]!, (bool)typed["sensitive"]!)
        );
    }

    /// <summary>The home screen's own icons are in SpringBoard's tree behind its alert.</summary>
    private static JsonArray[] Prompt() =>
        [
            Row(2, 44, 0, 20, 500, 60, 60, "", "Maps"),
            Row(2, 7, 0, 60, 300, 280, 180, "", "Allow \u201cShop\u201d to use the microphone?"),
            Row(3, 9, 0, 70, 430, 120, 40, "", "Don\u2019t Allow"),
            Row(3, 9, 0, 210, 430, 120, 40, "", "Allow"),
        ];

    [Fact]
    public void A_system_alert_is_shown_over_the_app_and_answered_by_its_labels()
    {
        var up = true;
        var runner = Start(
            (request, _) =>
            {
                var app = Row(2, 9, 0, 20, 100, 360, 40, "", "Record");
                switch (Op(request))
                {
                    case "snapshot" when up && request["app"] is null:
                        return Screen(Springboard, Prompt());
                    case "snapshot":
                        return Screen(Shop, app);
                    case "foreground_app" when up && request["app"] is null:
                        return Front(Springboard, 1);
                    case "foreground_app":
                        return Front(Shop, 42);
                    case "tap":
                        // The left button refuses.
                        Assert.True(request["x"]!.GetValue<double>() < 200);
                        up = false;
                        return Null();
                    default:
                        return Null();
                }
            }
        );
        var session = SessionOf(runner);
        Assert.Equal(42u, session.OpenApp(Open(Shop), Call(10_000)).Pid);
        var shown = session.Snapshot(Whole(), Call(5000));
        Assert.Equal(Shop, shown.AppBundleId);
        Assert.Equal(
            [("Alert", Springboard), ("Button", Springboard), ("Button", Springboard)],
            shown.Nodes.Where(node => node.Hittable).Select(node => (node.Role, node.BundleId!))
        );
        Assert.DoesNotContain(shown.Nodes, node => node.Label == "Maps");
        Assert.Equal(Shop, session.ForegroundApp(Call(5000))!.BundleId);
        session.Alert(AlertAction.Dismiss, Call(5000));
        Assert.Equal(
            DriverErrorCode.ElementNotFound,
            Fakes.Fails(() => session.Alert(AlertAction.Accept, Call(5000))).Code
        );
    }

    [Fact]
    public void A_tap_goes_where_the_element_is_once_it_holds_still()
    {
        var runner = Start(
            (request, count) =>
                // It slides up for the first reads.
                Op(request) == "snapshot"
                    ? Screen(Shop, Row(2, 9, 0, 0, 700 - (100 * Math.Min(count, 4)), 400, 40, "buy", "Buy"))
                    : Null()
        );
        var target = new NodeTarget
        {
            Role = "Button",
            Identifier = "buy",
            Label = "Buy",
            Rect = new Rect(0, 700, 400, 40),
        };
        SessionOf(runner).Tap(new TapParams { Point = new Point(200, 720), Target = target }, Call(5000));
        var expected = new JsonObject
        {
            ["op"] = "tap",
            ["x"] = 200.0,
            ["y"] = 320.0,
        };
        var sent = runner.Requests()[^1];
        Assert.True(JsonNode.DeepEquals(expected, sent), sent.ToJsonString());
    }

    [Fact]
    [SlopwatchSuppress("SW003", "The client hanging up ends what the impostor reads")]
    public void A_program_that_took_the_runners_port_never_sees_the_token()
    {
        using var listener = Listener();
        using var heard = new BlockingCollection<string>();
        // It answers every client that comes, as the second one below does too.
        _ = Task.Run(async () =>
        {
            while (true)
            {
                using var client = await listener.AcceptTcpClientAsync();
                var stream = client.GetStream();
                var length = new byte[4];
                await stream.ReadExactlyAsync(length);
                var all = new byte[BinaryPrimitives.ReadUInt32BigEndian(length)];
                await stream.ReadExactlyAsync(all);
                await stream.WriteAsync(Fakes.ReplyFrame(true, """{"proof":"00"}"""));
                using var rest = new MemoryStream();
                try
                {
                    await stream.CopyToAsync(rest);
                }
                catch (IOException)
                {
                    // The client hung up.
                }

                heard.Add(Encoding.UTF8.GetString([.. all, .. rest.ToArray()]));
            }
        });
        var link = LinkTo(listener);
        var failure = Fakes.Fails(() =>
            Own(new CoreClient(link, restart: null)).Send(Effect.Act, TapRequest(), Call(5000))
        );
        Assert.Equal((DriverErrorCode.InvalidConfig, false), (failure.Code, failure.Delivered));
        Assert.True(heard.TryTake(out var said, TimeSpan.FromSeconds(30)), "the impostor heard nothing");
        Assert.Contains("hello", said, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, said, StringComparison.Ordinal);
        Assert.DoesNotContain("tap", said, StringComparison.Ordinal);
        // This machine's own runner is started again, and gets the input.
        var runner = Start((_, _) => Null());
        var started = runner.Link();
        Own(new CoreClient(link, (_, _) => started)).Send(Effect.Act, TapRequest(), Call(5000));
        Assert.Equal(["tap"], runner.Ops());
    }

    [Fact]
    public void A_read_that_the_runner_calls_delivered_changed_nothing_and_can_be_tried_again()
    {
        var runner = Start((_, _) => new Answer.Refuse("ENGINE_FAILURE", true));
        var client = ClientOf(runner);
        DriverFailure Refused(Effect effect) => Fakes.Fails(() => client.Send(effect, TapRequest(), Call(5000)));
        var (read, act) = (Refused(Effect.Read), Refused(Effect.Act));
        Assert.Equal((false, true), (read.Delivered, read.Retryable));
        Assert.Equal((true, false), (act.Delivered, act.Retryable));
    }

    [Fact]
    public void Input_cancelled_while_its_runner_starts_is_never_sent()
    {
        var runner = Start((_, _) => Null());
        var token = new CancelToken();
        var cancelled = new CoreCall("tap", TimeSpan.FromSeconds(60), token);
        var started = runner.Link();
        var client = Own(new CoreClient(Gone(), (_, _) =>
            {
                token.Cancel();
                return started;
            }));
        var failure = Fakes.Fails(() => client.Send(Effect.Act, TapRequest(), cancelled));
        Assert.Equal((DriverErrorCode.Cancelled, false), (failure.Code, failure.Delivered));
        Assert.Empty(runner.Ops());
    }

    private static NodeTarget Target(string role, string identifier, Rect rect) =>
        new()
        {
            Role = role,
            Identifier = identifier,
            Rect = rect,
        };

    [Fact]
    public void A_tap_at_an_element_that_is_covered_or_disabled_goes_nowhere()
    {
        JsonArray[] covered =
        [
            Row(2, 9, 0, 0, 380, 400, 40, "submit", ""),
            Row(2, 7, 0, 60, 300, 280, 180, "", "Are you sure?"),
            Row(3, 9, 0, 70, 380, 260, 40, "", "OK"),
        ];
        JsonArray[] disabled = [Row(2, 9, 1, 0, 380, 400, 40, "submit", "")];
        foreach (
            var (rows, why) in new[]
            {
                (covered, "something covers the element"),
                (disabled, "the element is disabled"),
            }
        )
        {
            var runner = Start((_, _) => Screen(Shop, rows));
            var tap = new TapParams
            {
                Point = new Point(200, 400),
                Target = Target("Button", "submit", new Rect(0, 380, 400, 40)),
            };
            using var session = runner.Session();
            // Upstream gives 200 ms. A loaded macOS runner can take longer than that for the first snapshot,
            // and the tap then says Timeout, as it has seen nothing.
            var failure = Fakes.Fails(() => session.Tap(tap, Call(2000)));
            Assert.Equal((DriverErrorCode.ElementNotActionable, false), (failure.Code, failure.Delivered));
            Assert.Contains(why, failure.Message, StringComparison.Ordinal);
            Assert.All(runner.Ops(), op => Assert.Equal("snapshot", op));
        }
    }

    /// <summary>Under a system alert one look takes several reads, so the time ends inside one of them.</summary>
    [Fact]
    public void A_tap_whose_time_ends_inside_a_read_still_says_what_was_in_its_way()
    {
        var runner = Start(
            (_, count) =>
                count < 4
                    ? Screen(
                        Shop,
                        Row(2, 9, 0, 0, 380, 400, 40, "submit", ""),
                        Row(2, 7, 0, 60, 300, 280, 180, "", "Are you sure?")
                    )
                    : new Answer.Silence()
        );
        var tap = new TapParams
        {
            Point = new Point(200, 400),
            Target = Target("Button", "submit", new Rect(0, 380, 400, 40)),
        };
        var failure = Fakes.Fails(() => SessionOf(runner).Tap(tap, Call(400)));
        Assert.Equal((DriverErrorCode.ElementNotActionable, false), (failure.Code, failure.Delivered));
        Assert.Equal("tap: something covers the element", failure.Message);
    }

    /// <summary>Two fields with no names, the first with the focus. A tap gives it to whatever <paramref name="moves"/> says, if anything.</summary>
    private Runner TwoFields(int? moves)
    {
        var focused = 0;
        return Start(
            (request, _) =>
            {
                if (Op(request) == "tap")
                {
                    focused = moves ?? focused;
                }

                if (Op(request) != "snapshot")
                {
                    return Null();
                }

                // Everything moves up for the keyboard.
                int Top(int at) => (focused == 0 ? 100 : 40) + (100 * at);
                JsonArray Shown(int at, string value) =>
                    Row(2, 49, focused == at ? 4 : 0, 20, Top(at), 360, 40, "", "", value);
                return Screen(Shop, Shown(0, "old"), Shown(1, ""), Shown(2, ""));
            }
        );
    }

    [Fact]
    [SlopwatchSuppress("SW003", "As upstream: the runner types nothing, so the fill may fail")]
    public void A_fill_never_types_into_the_field_that_kept_the_focus()
    {
        static FillParams Second() => Fill("new") with { Point = new Point(200, 220) };
        var ignored = TwoFields(null);
        using (var session = ignored.Session())
        {
            var failure = Fakes.Fails(() => session.Fill(Second(), Call(400)));
            Assert.True(failure.Delivered, "the tap went out");
        }

        Assert.DoesNotContain("type_text", ignored.Ops());
        // The field itself, though it moved, and another one that the app hands the focus to.
        foreach (var focused in new[] { 1, 2 })
        {
            var runner = TwoFields(focused);
            using var session = runner.Session();
            try
            {
                session.Fill(Second(), Call(2000));
            }
            catch (DriverFailureException)
            {
                // The runner types nothing, so the fill may fail.
            }

            // Nothing of the first field's text is erased.
            Assert.Equal("new", (string)Typed(runner)[0]["text"]!);
        }
    }

    [Fact]
    [SlopwatchSuppress("SW003", "As upstream: the runner types nothing, so the fill may fail")]
    public void A_secret_never_goes_to_a_field_that_took_the_focus_from_its_own()
    {
        static FillParams Secret() => Fill("1234") with { Point = new Point(200, 220), Sensitive = true };
        var runner = TwoFields(2);
        using (var session = runner.Session())
        {
            var failure = Fakes.Fails(() => session.Fill(Secret(), Call(5000)));
            Assert.Equal((DriverErrorCode.ElementNotActionable, true), (failure.Code, failure.Delivered));
        }

        Assert.DoesNotContain("type_text", runner.Ops());
        // Its own field moves with the keyboard, and gets it.
        var own = TwoFields(1);
        try
        {
            SessionOf(own).Fill(Secret(), Call(2000));
        }
        catch (DriverFailureException)
        {
            // The runner types nothing, so the fill may fail.
        }

        Assert.Contains("type_text", own.Ops());
    }

    [Fact]
    public void A_secret_is_typed_only_while_its_own_field_is_there_and_hides_it()
    {
        static JsonArray Password(int kind, string identifier) => Row(2, kind, 4, 20, 100, 360, 40, identifier, "");
        foreach (
            var (after, isTyped) in new[]
            {
                (Password(50, "password"), true),
                (Password(49, "password"), false),
                (Password(50, "confirm"), false),
            }
        )
        {
            // The field changes after it was seen to hold still.
            var runner = Start(
                (request, count) =>
                    Op(request) == "snapshot" ? Screen(Shop, count < 2 ? Password(50, "password") : after) : Null()
            );
            var secret = Fill("1234") with
            {
                Target = Target("SecureTextField", "password", new Rect(20, 100, 360, 40)),
                Sensitive = true,
            };
            using var session = runner.Session();
            (DriverErrorCode, bool)? outcome = null;
            try
            {
                session.Fill(secret, Call(20_000));
            }
            catch (DriverFailureException failure)
            {
                outcome = (failure.Failure.Code, failure.Failure.Delivered);
            }

            Assert.Equal(isTyped, runner.Ops().Contains("type_text"));
            Assert.Equal(isTyped ? null : (DriverErrorCode.ElementNotActionable, false), outcome);
        }
    }

    /// <summary>Counts how often an app was started.</summary>
    private sealed class Mac : IHost
    {
        private int _starts;

        public int Starts => Volatile.Read(ref _starts);

        public void Launch(AppOpenParams parameters, string bundleId, CoreCall call) =>
            Interlocked.Increment(ref _starts);

        public void Terminate(string bundleId, CoreCall call) { }

        public InstalledAppInfo Install(AppInstallParams parameters, CoreCall call) =>
            throw new DriverFailureException(DriverFailure.Engine("no test installs one"));

        public bool Uninstall(string bundleId, CoreCall call) => true;

        public IReadOnlyList<InstalledAppInfo> ListApps(CoreCall call) => [];

        public void ClearAppData(string bundleId, CoreCall call) { }
    }

    [Fact]
    public void A_runner_that_is_started_again_brings_back_only_an_app_that_was_not_left()
    {
        static Answer Shows(JsonObject request, bool home) =>
            Op(request) switch
            {
                "snapshot" => Screen(Shop),
                "foreground_app" when home => Front(Springboard, 1),
                "foreground_app" => Front(Shop, 42),
                _ => Null(),
            };
        (Action<CoreSession> Leave, int Starts)[] leaves =
        [
            (_ => { }, 2),
            (session => session.Home(Call(5000)), 1),
            (session => session.UninstallApp(Shop, Call(5000)), 1),
            (session => session.ClearAppData(Shop, Call(5000)), 1),
        ];
        for (var at = 0; at < leaves.Length; at++)
        {
            var (leave, starts) = leaves[at];
            using var listener = Listener();
            using var seen = new BlockingCollection<JsonObject>();
            var gone = Task.Run(() =>
            {
                var home = false;
                var count = 0;
                // This runner is gone once a request has no answer.
                Serve(listener.AcceptTcpClient(), seen, ref count, (request, _) =>
                {
                    home |= Op(request) == "home";
                    return Op(request) == "set_location" ? new Answer.Hang() : Shows(request, home);
                });
                listener.Stop();
            });
            var next = Start((request, _) => Shows(request, false));
            var mac = new Mac();
            var started = next.Link();
            using var session = new CoreSession(LinkTo(listener), 3.0, mac, _ => started);
            session.OpenApp(Open(Shop), Call(5000));
            leave(session);
            Fakes.Fails(() => session.SetLocation(new LocationParams { Latitude = 1, Longitude = 2 }, Call(5000)));
            session.ForegroundApp(Call(5000));
            Assert.True(mac.Starts == starts, $"case {at}: {mac.Starts}");
        }
    }

    [Fact]
    public void A_password_is_replaced_whole_however_long_it_is_and_wherever_the_caret_is()
    {
        foreach (var (length, caret) in new (int, int?)[] { (80, null), (80, 30), (250, null), (5, 0) })
        {
            var (filled, held) = TypingASecret(new string('x', length), caret);
            using var session = filled.Session();
            session.Fill(Fill("new") with { Sensitive = true }, Call(20_000));
            Assert.True(Content(held) == "new", $"{length} characters, the caret at {caret}: {Content(held)}");
        }

        var (runner, content) = TypingASecret("", null);
        SessionOf(runner).Fill(Fill("new"), Call(20_000));
        Assert.Equal("new", Content(content));
        // An empty one is not erased.
        Assert.Single(Typed(runner));
    }

    [Fact]
    public void A_password_that_stays_in_its_field_is_a_failure_and_nothing_is_typed_after_it()
    {
        var runner = Start(
            (request, _) =>
                Op(request) == "snapshot"
                    ? Screen(Shop, Row(2, 50, 4, 20, 100, 360, 40, "password", "", "\u2022\u2022"))
                    : Null()
        );
        // Upstream gives 300 ms. A loaded macOS runner can run out of that before anything is sent.
        var failure = Fakes.Fails(() => SessionOf(runner).Fill(Fill("new"), Call(2000)));
        Assert.True(failure.Delivered && !failure.Message.Contains("new", StringComparison.Ordinal));
        Assert.All(runner.Requests(), request =>
            Assert.DoesNotContain("new", (string?)request["text"] ?? "", StringComparison.Ordinal)
        );
    }

    [Fact]
    public void Erasing_a_paragraph_is_no_secret_to_a_runner_that_would_log_one()
    {
        var runner = Typing("old text", false, 3);
        SessionOf(runner).Fill(Fill("new"), Call(5000));
        Assert.Equal([false, false, false], Typed(runner).Select(request => (bool)request["sensitive"]!));
    }

    [Fact]
    public void A_screen_lost_before_a_long_field_is_touched_leaves_the_fill_undelivered()
    {
        (bool, bool) LostAt(int lost)
        {
            var looks = 0;
            var runner = Start(
                (request, _) =>
                {
                    if (Op(request) != "snapshot")
                    {
                        return Null();
                    }

                    return ++looks == lost
                        ? new Answer.Refuse("ENGINE_FAILURE", false)
                        : Screen(Shop, Field(new string('x', 300), true));
                }
            );
            using var session = runner.Session();
            var failure = Fakes.Fails(() => session.Fill(Fill("new"), Call(10_000)));
            return (failure.Delivered, runner.Ops().Exists(op => op != "snapshot"));
        }

        Assert.Equal([(false, false), (true, true)], [LostAt(2), LostAt(3)]);
    }

    [Fact]
    public void A_cancel_ends_a_long_text_after_the_part_that_is_out()
    {
        var token = new CancelToken();
        var runner = Start(
            (request, _) =>
            {
                if (Op(request) == "type_text")
                {
                    token.Cancel();
                }

                return Screen(Shop, Field("", true));
            }
        );
        var text = string.Concat(Enumerable.Repeat("word ", 100));
        var parameters = new TypeParams { Text = text, Sensitive = false };
        var call = new CoreCall("typeText", TimeSpan.FromSeconds(60), token);
        var failure = Fakes.Fails(() => SessionOf(runner).TypeText(parameters, call));
        Assert.Equal((DriverErrorCode.Cancelled, true), (failure.Code, failure.Delivered));
        var typed = Assert.Single(Typed(runner));
        // A second of keys at most.
        Assert.True(((string)typed["text"]!).Length <= typed["rate"]!.GetValue<int>());
    }

    [Fact]
    public void Four_taps_that_select_a_text_are_input_that_is_out()
    {
        var runner = Start(
            (request, _) =>
                Op(request) == "type_text"
                    ? new Answer.Refuse("ENGINE_FAILURE", false)
                    : Screen(Shop, Field(Hint, true))
        );
        Assert.True(Fakes.Fails(() => SessionOf(runner).Fill(Fill(""), Call(20_000))).Delivered);
        Assert.Equal(["multi_tap", "type_text"], runner.Ops().Skip(1));
    }

    [Fact]
    public void A_keyboard_that_nothing_can_hide_had_no_input()
    {
        var keyboard = Row(1, 19, 0, 0, 500, 400, 300, "", "");
        var runner = Start(
            (request, _) =>
                Op(request) == "snapshot" ? Screen(Shop, keyboard) : new Answer.Refuse("UNSUPPORTED_CAPABILITY", false)
        );
        var failure = Fakes.Fails(() => SessionOf(runner).DismissKeyboard(Call(5000)));
        Assert.Equal((DriverErrorCode.ElementNotActionable, false), (failure.Code, failure.Delivered));
        Assert.Equal(["snapshot", "toggle_keyboard"], runner.Ops());
    }

    [Fact]
    public void A_home_press_that_leaves_the_app_in_front_is_a_failure()
    {
        var runner = Start((request, _) => Op(request) == "foreground_app" ? Front(Shop, 42) : Null());
        var failure = Fakes.Fails(() => SessionOf(runner).Home(Call(20_000)));
        Assert.Equal((DriverErrorCode.EngineFailure, true), (failure.Code, failure.Delivered));
    }

    [Fact]
    public void A_home_press_that_a_system_alert_swallows_is_a_failure()
    {
        var runner = Start(
            (request, _) =>
                Op(request) switch
                {
                    "snapshot" when request["app"] is null => Screen(Springboard, Prompt()),
                    "snapshot" => Screen(Shop),
                    "foreground_app" when request["app"] is null => Front(Springboard, 1),
                    "foreground_app" => Front(Shop, 42),
                    _ => Null(),
                }
        );
        var session = SessionOf(runner);
        session.OpenApp(Open(Shop), Call(10_000));
        var failure = Fakes.Fails(() => session.Home(Call(20_000)));
        Assert.Equal((DriverErrorCode.EngineFailure, true), (failure.Code, failure.Delivered));
    }

    [Fact]
    public void A_field_inside_the_one_with_the_focus_is_filled_without_a_tap()
    {
        var held = "";
        var runner = Start(
            (request, _) =>
            {
                if (Op(request) == "snapshot")
                {
                    return Screen(
                        "com.apple.mobilesafari",
                        Row(2, 49, 4, 20, 100, 360, 40, "outer", "Address", held),
                        Row(3, 49, 0, 20, 100, 360, 40, "inner", "Address")
                    );
                }

                held += (string?)request["text"] ?? "";
                return Null();
            }
        );
        SessionOf(runner).Fill(Fill("new"), Call(20_000));
        var ops = runner.Ops();
        Assert.Contains("type_text", ops);
        Assert.DoesNotContain("tap", ops);
    }

    [Fact]
    public void An_alert_that_the_app_has_only_just_asked_for_is_waited_for()
    {
        var answered = false;
        var runner = Start(
            (request, count) =>
            {
                answered |= Op(request) == "tap";
                return count >= 5 && !answered
                    ? Screen(
                        Shop,
                        Row(2, 7, 0, 60, 300, 280, 180, "", "Delete?"),
                        Row(3, 9, 0, 70, 430, 120, 40, "", "OK")
                    )
                    : Screen(Shop);
            }
        );
        SessionOf(runner).Alert(AlertAction.Accept, Call(20_000));
    }

    [Fact]
    public void An_alert_is_answered_only_once_it_is_gone_or_another_one_is_up()
    {
        // iOS drops the taps on an alert that has just come up.
        (DriverFailure?, int) Answered(string? next, int dropped)
        {
            var taps = 0;
            var message = "Delete the first file?";
            var runner = Start(
                (request, _) =>
                {
                    if (Op(request) == "tap")
                    {
                        taps++;
                        message = taps > dropped ? next ?? message : message;
                        return Null();
                    }

                    return Screen(
                        Shop,
                        Row(2, 7, 0, 60, 300, 280, 180, "", "Shop"),
                        Row(3, 48, 0, 70, 340, 260, 40, "", message),
                        Row(3, 9, 0, 70, 430, 120, 40, "", "Cancel"),
                        Row(3, 9, 0, 210, 430, 120, 40, "", "Delete")
                    );
                }
            );
            using var session = runner.Session();
            DriverFailure? outcome = null;
            try
            {
                session.Alert(AlertAction.Accept, Call(20_000));
            }
            catch (DriverFailureException failure)
            {
                outcome = failure.Failure;
            }

            return (outcome, runner.Ops().Count(op => op == "tap"));
        }

        foreach (var dropped in new[] { 0, 1 })
        {
            var (answer, count) = Answered("Delete the second file?", dropped);
            Assert.Null(answer);
            // The next alert is not answered too.
            Assert.Equal(dropped + 1, count);
        }

        var (failed, sent) = Answered(null, 0);
        Assert.Equal(2, sent);
        Assert.Equal((DriverErrorCode.EngineFailure, true), (failed!.Code, failed.Delivered));
        Assert.Equal("tap: the alert stayed after a tap on \"Delete\"", failed.Message);
    }

    [Fact]
    public void An_alert_that_took_the_place_of_the_one_that_was_read_is_not_answered()
    {
        var runner = Start(
            (_, count) =>
                Screen(
                    Shop,
                    Row(2, 7, 0, 60, 300, 280, 180, "", "Shop"),
                    Row(3, 48, 0, 70, 340, 260, 40, "", count == 0 ? "Save the file?" : "Delete the file?"),
                    Row(3, 9, 0, 70, 430, 120, 40, "", "OK")
                )
        );
        var failure = Fakes.Fails(() => SessionOf(runner).Alert(AlertAction.Accept, Call(20_000)));
        Assert.Equal((DriverErrorCode.ElementNotFound, false), (failure.Code, failure.Delivered));
        Assert.DoesNotContain("tap", runner.Ops());
    }

    [Fact]
    public void A_system_alert_whose_underlying_app_was_not_read_is_marked_truncated()
    {
        var runner = Start(
            (request, _) =>
                Op(request) == "foreground_app"
                    ? Front(Springboard, 1)
                    : Screen(
                        Springboard,
                        Row(2, 7, 0, 60, 300, 280, 180, "", "Allow?"),
                        Row(3, 9, 0, 70, 430, 120, 40, "", "Allow")
                    )
        );
        var shown = SessionOf(runner).Snapshot(Whole(), Call(5000));
        Assert.True(shown.Truncated);
        Assert.Contains(shown.Warnings, warning =>
            warning.Contains("own elements were not read", StringComparison.Ordinal)
        );
    }
}
