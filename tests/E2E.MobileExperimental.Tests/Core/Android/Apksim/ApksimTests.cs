// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.Android;
using E2E.MobileExperimental.Core.Android.Apksim;
using E2E.MobileExperimental.Tests.Core.Adb;
using SkiaSharp;
using static E2E.MobileExperimental.Tests.Core.Android.Apksim.ApksimFakes;
using CoreCall = E2E.MobileExperimental.Core.Call;
using Node = E2E.MobileExperimental.Core.Android.Node;
using Range = System.Range;
using Socket = System.Net.Sockets.Socket;

namespace E2E.MobileExperimental.Tests.Core.Android.Apksim;

/// <summary>Upstream's <c>android/apksim/tests.rs</c>.</summary>
[UnsupportedOSPlatform("windows")]
public sealed class ApksimTests
{
    private static CoreCall Call(int ms) => FakeAdb.Call(ms);

    private const uint Plain = 0x1;
    private const uint Secret = 0x81;

    /// <summary>How long the keyboard's side of a focus that the app moved stays behind.</summary>
    private static readonly TimeSpan s_lags = TimeSpan.FromMilliseconds(30);

    private static readonly SnapshotParams s_whole = new() { InteractiveOnly = false };

    private static List<Node> Found(Views views, Func<Node, bool> matches) =>
        views.Tree.Windows.SelectMany(window => window.Nodes).Where(matches).ToList();

    private static Node NamedNode(Views views, string id) => Assert.Single(Found(views, node => node.ResourceId == id));

    private static Views ViewsOf(string reply) => ViewTree.Read(Payload(Fixture(reply)), default, Call(5000));

    private static string Texts(RawSnapshot snapshot) => JsonSerializer.Serialize(snapshot.Nodes);

    private static DriverFailure Failure(Action act) => Assert.Throws<DriverFailureException>(act).Failure;

    private static (DriverErrorCode, bool) Refusal(Action act)
    {
        var failure = Failure(act);
        return (failure.Code, failure.Delivered);
    }

    [FactUnix]
    public void An_answer_is_read_whole_however_it_is_cut()
    {
        var image = Enumerable.Range(0, 200_000).SelectMany(at => BitConverter.GetBytes((uint)at)).ToArray();
        using var engine = new FakeEngine(
            (_, stream) =>
            {
                var reply = Ok(image);
                foreach (var part in (Range[])[new Range(0, 1), 1..5, 5..12, 12..])
                {
                    FakeEngine.Send(stream, reply[part]);
                }

                // What follows the payload is no part of it.
                FakeEngine.Send(stream, "more"u8.ToArray());
                return false;
            }
        );
        Assert.Equal(image, engine.Control().Read("screenshot", Call(5000)));
    }

    [FactUnix]
    public void An_answer_that_cannot_be_used_says_whether_the_command_may_have_run()
    {
        static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
        static byte[] Refused(string reason) => Bytes($"ERR {reason}\n");
        (byte[] Reply, DriverErrorCode Code, bool Delivered)[] cases =
        [
            ([], DriverErrorCode.AppNotOpen, true),
            (Bytes("OK 10\nshort"), DriverErrorCode.AppNotOpen, true),
            (Bytes("OK many\n"), DriverErrorCode.EngineFailure, true),
            (Bytes("OK 99999999999\n"), DriverErrorCode.EngineFailure, true),
            (Bytes(new string('x', 4096)), DriverErrorCode.EngineFailure, true),
            (Refused("point is off the display"), DriverErrorCode.EngineFailure, true),
            (Refused("no app process in this instance"), DriverErrorCode.AppNotOpen, false),
        ];
        foreach (var (reply, code, delivered) in cases)
        {
            using var engine = FakeEngine.Replying(_ => reply);
            Assert.Equal((code, delivered), Refusal(() => engine.Control().Act("input tap 1 1", Call(5000))));
        }

        using var unknown = FakeEngine.Replying(_ => Fixture("comp-bogus"));
        var failure = Failure(() => unknown.Control().Read("bogus", Call(5000)));
        Assert.Equal("test: the apksim engine refused `bogus`: unknown command 'bogus' (try help)", failure.Message);
    }

    [FactUnix]
    public void An_engine_that_is_not_there_was_sent_nothing()
    {
        using var home = new Home();
        var instance = home.Create("demo");
        Assert.Equal((DriverErrorCode.AppNotOpen, false), Refusal(() => instance.Control().Act("back", Call(5000))));
        // The socket of an engine that was killed stays on the disk. .NET removes the one it closes, so it is moved away.
        var path = Path.Combine(instance.Directory, "control.sock");
        using (var listener = Listen(path))
        {
            File.Move(path, path + ".kept");
        }

        File.Move(path + ".kept", path);
        Assert.Equal((DriverErrorCode.AppNotOpen, false), Refusal(() => instance.Control().Act("back", Call(5000))));
    }

    [FactUnix]
    public void A_text_that_a_field_refuses_fails_and_is_not_repeated()
    {
        const string Command = "input text \"hunter2\"";
        static DriverFailure NoField() => DriverFailure.Engine("no field takes it");
        byte[][] replies =
        [
            Ok("editor=TextField inputType=0x81 text=\"hunter2\" FAILED\n"),
            Encoding.UTF8.GetBytes("ERR bad argument: \"hunter2\"\n"),
        ];
        foreach (var reply in replies)
        {
            using var engine = FakeEngine.Replying(_ => reply);
            var failure = Failure(() => engine.Control().Deliver(Command, NoField, Call(5000)));
            Assert.True(failure.Delivered);
            Assert.DoesNotContain("hunter2", failure.ToString(), StringComparison.Ordinal);
        }

        using var taken = FakeEngine.Replying(_ => Ok("text=\"FAILED\" inputType=0x1 ok\n"));
        // Only the last word is the verdict.
        taken.Control().Deliver(Command, NoField, Call(5000));
    }

    [FactUnix]
    public void A_command_is_one_line()
    {
        using var engine = FakeEngine.Replying(_ => Ok("ok"));
        Assert.Equal(
            (DriverErrorCode.InvalidArgument, false),
            Refusal(() => engine.Control().Act("input key ENTER\nquit", Call(5000)))
        );
        Assert.Empty(engine.Changes());
    }

    [FactUnix]
    public void An_engine_that_hangs_holds_no_call_past_its_cancel_or_deadline()
    {
        var token = new CancelToken();
        using var engine = new FakeEngine(
            (command, _) =>
            {
                if (command == "back")
                {
                    token.Cancel();
                }

                return true;
            }
        );
        var lasting = new CoreCall("test", TimeSpan.FromSeconds(60), token);
        Assert.Equal((DriverErrorCode.Cancelled, true), Refusal(() => engine.Control().Act("back", lasting)));
        Assert.Equal((DriverErrorCode.Timeout, true), Refusal(() => engine.Control().Act("input tap 1 1", Call(50))));
        var asked = CoreCall.Now;
        Assert.False(engine.Control().Answers(Call(60_000)));
        Assert.True(CoreCall.Now - asked < TimeSpan.FromSeconds(30), "a ping has a limit of its own");
    }

    [FactUnix]
    public void An_engine_that_takes_no_connection_holds_no_call()
    {
        using var home = new Home();
        var instance = home.Create("demo");
        using var listener = Listen(Path.Combine(instance.Directory, "control.sock"), queue: 1);
        var control = instance.Control();
        // Each leaves a connection behind that nobody takes, until the queue is full and the command does not go out.
        var linux = OperatingSystem.IsLinux();
        var budget = linux ? 50 : 1_000;
        var full = Enumerable
            .Range(0, 50)
            .Select(_ => Failure(() => control.Act("back", Call(budget))))
            .First(failure => !failure.Delivered);
        Assert.Equal(linux ? DriverErrorCode.Timeout : DriverErrorCode.AppNotOpen, full.Code);
        Assert.False(control.Answers(Call(60_000)));
        // macOS does not tell a full queue from no engine at all.
        Assert.Equal(linux, control.Listens());

        var token = new CancelToken();
        token.Cancel();
        var cancelled = new CoreCall("test", TimeSpan.FromSeconds(60), token);
        Assert.Equal((DriverErrorCode.Cancelled, false), Refusal(() => control.Act("back", cancelled)));

        var (engine, _) = CliTests.Started(Path.Combine(home.Root, "cli"));
        var asked = CoreCall.Now;
        engine.Stop(instance, Call(60_000));
        Assert.True(CoreCall.Now - asked < TimeSpan.FromSeconds(30), "an engine that takes no `quit` is killed");
    }

    [FactUnix]
    public void A_session_ends_its_own_app_and_none_that_took_its_place()
    {
        using var app = new BlockingCollection<int>();
        using var engine = FakeEngine.Replying(command =>
        {
            if (command == "quit")
            {
                CliTests.Kill(app.Take());
            }

            return Ok("ok\n");
        });
        (ApksimSession Session, int Pid) Session(string directory)
        {
            var (own, pid) = CliTests.Started(Path.Combine(engine.Home.Root, directory));
            var session = engine.Session();
            session.Engine = own;
            return (session, pid);
        }

        var (replaced, dead) = Session("replaced");
        using (replaced)
        {
            CliTests.Kill(dead);
            var waiting = Call(30_000);
            while (!replaced.Engine!.HasEnded())
            {
                waiting.Wait(TimeSpan.FromMilliseconds(5));
            }

            replaced.Close(Call(5000));
        }

        Assert.Empty(engine.Changes());

        var (running, alive) = Session("running");
        using (running)
        {
            app.Add(alive);
            running.Close(Call(5000));
        }

        Assert.Equal(["quit"], engine.Changes());
    }

    [FactUnix]
    public void A_call_that_is_over_ends_no_app()
    {
        using var engine = FakeEngine.Replying(_ => Ok("ok\n"));
        using var session = engine.Session();
        var (own, _) = CliTests.Started(Path.Combine(engine.Home.Root, "cli"));
        using (own)
        {
            session.Engine = own;
            Assert.Equal((DriverErrorCode.Timeout, false), Refusal(() => session.Stop(Call(0))));
            Assert.Empty(engine.Changes());
            Assert.False(session.Engine?.HasEnded());
            session.Engine = null;
        }
    }

    [FactUnix]
    public void Instances_are_found_by_their_sockets_and_only_where_no_other_user_writes()
    {
        using var engine = FakeEngine.Replying(_ => Ok("pong\n"));
        var home = engine.Home;
        home.Create("off");
        foreach (var odd in (string[])[".hidden", "-rf", "123"])
        {
            Directory.CreateDirectory(Path.Combine(home.Root, "run", odd));
        }

        Directory.CreateSymbolicLink(Path.Combine(home.Root, "run", "linked"), Path.Combine(home.Root, "run", "demo"));
        const UnixFileMode Own =
            UnixFileMode.UserRead
            | UnixFileMode.UserWrite
            | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead
            | UnixFileMode.GroupExecute
            | UnixFileMode.OtherRead
            | UnixFileMode.OtherExecute;
        File.SetUnixFileMode(home.Create("open").Directory, Own | UnixFileMode.OtherWrite);
        File.SetUnixFileMode(home.Create("shared").Directory, Own | UnixFileMode.GroupWrite);
        Assert.Equal([("demo", true), ("off", false)], home.Instances().Found(Call(5000)));
        foreach (var refused in (string[])["linked", "open", "shared"])
        {
            Assert.Equal(
                DriverErrorCode.InvalidConfig,
                Failure(() => home.Instances().Instance(refused, Call(5000))).Code
            );
        }
    }

    [FactUnix]
    public void A_device_id_leads_to_no_directory_but_an_instance()
    {
        foreach (
            var id in (string[])["apksim:", "apksim:../demo", "apksim:a/b", "apksim:-rf", "apksim:42", "apksim:a b"]
        )
        {
            Assert.Equal(DriverErrorCode.InvalidConfig, Failure(() => ApksimBackend.Named(id, Call(5000))).Code);
        }

        Assert.Equal("demo-2.x", ApksimBackend.Named("apksim:demo-2.x", Call(5000)));
    }

    [FactUnix]
    public void The_reason_of_a_crash_is_told_and_its_log_is_not()
    {
        using var home = new Home();
        var instance = home.Create("demo");
        var before = instance.LastReport();
        File.WriteAllText(
            instance.CrashReport(),
            "package: dev.app\nreason: SIGSEGV at 0x2b8\n----- log -----\nreason: typed hunter2\n"
        );
        Assert.NotEqual(before, instance.LastReport());
        Assert.Equal("SIGSEGV at 0x2b8", instance.CrashReason());
        File.WriteAllText(instance.CrashReport(), "package: dev.app\n----- log -----\nreason: typed hunter2\n");
        Assert.Null(instance.CrashReason());
    }

    [FactUnix]
    public void Clearing_an_app_removes_links_and_not_what_they_lead_to()
    {
        using var home = new Home();
        var instance = home.Create("demo");
        var data = Path.Combine(instance.Directory, "data", "data", "dev.app");
        Directory.CreateDirectory(Path.Combine(data, "files"));
        var outside = Path.Combine(home.Root, "outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "kept"), "");
        Directory.CreateSymbolicLink(Path.Combine(data, "link"), outside);
        instance.ClearData("dev.app");
        Assert.Empty(Directory.EnumerateFileSystemEntries(data));
        // The app's own directory can be a link too.
        Directory.CreateSymbolicLink(Path.Combine(instance.Directory, "data", "data", "dev.linked"), outside);
        Assert.Throws<IOException>(() => instance.ClearData("dev.linked"));
        Assert.True(File.Exists(Path.Combine(outside, "kept")));
    }

    [FactUnix]
    public void A_compose_screen_becomes_the_tree_of_a_device()
    {
        using var engine = FakeEngine.Replying(command =>
            command switch
            {
                "ping" => Ok("pong\n"),
                "dump-views" => Fixture("comp-dump-views"),
                "layers" => Fixture("comp-layers"),
                _ => Fixture("secure-input_ime"),
            }
        );
        using var session = ApksimSession.Open(engine.Home.Create("demo"), AndroidCoordinates.Dp, Call(5000));
        var screen = session.Snapshot(s_whole, Call(5000));
        RawNode Node(string id) => screen.Nodes.First(node => node.Identifier == id);
        Assert.Equal(
            ("dev.e2e.examples.compose", 2.625, CoordinateUnit.Dp),
            (screen.AppBundleId, screen.Scale, screen.Unit)
        );
        Assert.Equal(
            ("android.widget.EditText", new Rect(24.0, 733.0 / 2.625, 954.0 / 2.625, 56.0)),
            (Node("name").Role, Node("name").Rect)
        );
        Assert.Equal(
            ("android.widget.Button", new Point(540.0 / 2.625, 985.0 / 2.625)),
            (Node("greet").Role, Node("greet").Rect.Center())
        );
        // An empty field holds nothing back.
        Assert.Empty(screen.Warnings);
    }

    [FactUnix]
    public void A_view_with_no_name_has_no_id_and_a_library_class_is_the_one_it_extends()
    {
        var views = ViewsOf("login-dump-views");
        Assert.Empty(Found(views, node => node.ResourceId?.StartsWith('#') == true));
        var submit = Found(views, node => node.Text == "Submit");
        Assert.Equal(["android.widget.TextView"], submit.Select(node => node.Class));
        // The number still tells one field from another.
        Assert.Equal(
            [new FieldId.Named("#0xcc"), new FieldId.Named("#0xd2"), new FieldId.Named("#0xe2")],
            views.Fields.Select(field => field.Key?.Id)
        );
    }

    [FactUnix]
    public void A_web_view_whose_page_is_unknown_is_partial()
    {
        var views = ViewsOf("web-dump-views");
        var page = Found(views, node => node.Class == "android.webkit.WebView");
        Assert.Equal([true], page.Select(node => node.Has(Bits.Partial)));
        Assert.Single(views.Warnings);
    }

    [FactUnix]
    public void A_dialog_covers_the_screen_and_compose_repeats_nothing()
    {
        var views = ViewsOf("alert-dump-views");
        NamedNode(views, "agree");
        var tree = ViewTree.Cover(views.Tree, ViewTree.Listed(Payload(Fixture("alert-windows")), Call(5000)));
        var dialog = tree.Windows[1];
        Assert.Equal((28, 1052), (dialog.Bounds.Left, dialog.Bounds.Right));
        Assert.Equal(new Bounds(0, 0, 1080, 2400), dialog.Touchable);
    }

    private static JsonNode Dump(string reply) => JsonNode.Parse(Payload(Fixture(reply)))!;

    private static Views ReadViews(JsonNode dump) =>
        ViewTree.Read(Encoding.UTF8.GetBytes(dump.ToJsonString()), default, Call(5000));

    [FactUnix]
    public void A_field_after_a_compose_button_is_still_found_in_the_tree()
    {
        static void Turn(JsonNode view)
        {
            if (view["children"] is JsonArray children)
            {
                var turned = children.ToArray();
                children.Clear();
                foreach (var child in turned.Reverse())
                {
                    Turn(child!);
                    children.Add(child);
                }
            }
        }

        var dump = Dump("comp-dump-views");
        Turn(dump["windows"]![0]!["root"]!);
        var views = ReadViews(dump);
        Assert.Equal(["name"], views.Fields.Select(field => views.Node(field).ResourceId));
    }

    [FactUnix]
    public void A_compose_switch_has_its_role_and_other_controls_keep_theirs()
    {
        static JsonObject Element(long id, string type, bool? isChecked, params JsonNode[] children)
        {
            var element = new JsonObject
            {
                ["class"] = type,
                ["virtualId"] = id,
                ["bounds"] = new JsonArray(0, 0, 100, 100),
                ["shown"] = true,
                ["enabled"] = true,
                ["children"] = new JsonArray(children),
            };
            if (isChecked is { } value)
            {
                element["checked"] = value;
            }

            return element;
        }

        static JsonObject Named(long id, string type, bool? isChecked) =>
            Element(id, "android.view.View", isChecked, Element(id + 1_000_000_000, type, null));
        var root = Element(
            1,
            "android.view.ViewGroup",
            null,
            Named(2, "android.view.View", true),
            Named(3, "android.widget.CheckBox", false),
            Named(4, "android.view.View", null),
            Element(5, "android.view.View", true, Element(6, "android.view.View", null))
        );
        var dump = JsonNode.Parse(
            """
            {"display":{"width":1080,"height":2400,"densityDpi":420,"rotation":0},
             "windows":[{"type":1,"frame":[0,0,1080,2400],"appDisplay":{"width":1080,"height":2400,"densityDpi":420,"rotation":0}}]}
            """
        )!;
        dump["windows"]![0]!["root"] = root;
        var roles = ReadViews(dump).Tree.Windows[0].Nodes.Skip(1).Select(node => (node.Class, node.RoleDescription));
        (string?, string?) view = ("android.view.View", null);
        Assert.Equal(
            [("android.view.View", "Switch"), ("android.widget.CheckBox", null), view, view, view, view],
            roles
        );
    }

    [FactUnix]
    public void A_window_that_has_no_place_yet_is_no_part_of_the_screen()
    {
        var dump = Dump("comp-dump-views");
        var popup = JsonNode.Parse(
            """{"name":"PopupDecorView@1","title":"PopupWindow:1","type":1002,"root":{"class":"android.view.View","shown":true}}"""
        );
        dump["windows"]!.AsArray().Insert(0, popup);
        Assert.Single(ReadViews(dump).Tree.Windows);
    }

    [FactUnix]
    public void A_deep_tree_is_read_and_an_endless_one_refused()
    {
        static int Nested(int depth)
        {
            var dump = new StringBuilder(
                """{"display":{"width":1080,"height":2400,"rotation":0},"windows":[{"type":1,"frame":[0,0,1080,2400],"root":"""
            );
            dump.Insert(dump.Length, """{"shown":true,"children":[""", depth);
            dump.Insert(dump.Length, "]}", depth);
            dump.Append("}]}");
            var bytes = Encoding.UTF8.GetBytes(dump.ToString());
            return ViewTree.Read(bytes, default, Call(60_000)).Tree.Windows[0].Nodes.Count;
        }

        Assert.Equal(1_500, Nested(1_500));
        Assert.Equal(DriverErrorCode.EngineFailure, Failure(() => Nested(100_000)).Code);
    }

    [FactUnix]
    public void A_screen_is_read_again_until_the_app_followed_a_turn()
    {
        var looks = 0;
        using var engine = FakeEngine.Replying(command =>
        {
            switch (command)
            {
                case "ping":
                    return Ok("pong\n");
                case "dump-views":
                    looks++;
                    var dump = Dump("comp-dump-views");
                    JsonNode Turned() =>
                        JsonNode.Parse("""{"width":2400,"height":1080,"densityDpi":420,"rotation":90}""")!;
                    dump["display"] = Turned();
                    if (looks > 2)
                    {
                        dump["windows"]![0]!["appDisplay"] = Turned();
                        dump["windows"]![0]!["title"] = "dev.turned/dev.turned.Main";
                    }

                    return Ok(dump.ToJsonString());
                case "layers":
                    return Fixture("comp-layers");
                default:
                    return Fixture("secure-input_ime");
            }
        });
        using var session = engine.Session();
        var screen = session.Snapshot(s_whole, Call(5000));
        Assert.Equal(("dev.turned", Orientation.LandscapeLeft), (screen.AppBundleId, screen.Orientation));
    }

    /// <summary>A field of the app that <see cref="Form"/> runs.</summary>
    private sealed class FormField(string text, uint kind)
    {
        public string Text { get; set; } = text;

        public uint Kind { get; } = kind;

        /// <summary>What it takes at most.</summary>
        public int Most { get; init; } = 100;

        /// <summary>The end of the text that a tap selects.</summary>
        public string Selected { get; init; } = "";

        /// <summary>The command that makes the app give the focus to the next field: <c>delete</c>, <c>text</c>, or the name of a key.</summary>
        public string MovesOn { get; init; } = "";
    }

    /// <summary>A Compose app with a column of fields, each 100 pixels high.</summary>
    private static FakeEngine Form(params FormField[] fields)
    {
        int? focus = null;
        var (starts, frame) = (1, 1);
        TimeSpan? moved = null;
        return FakeEngine.Replying(command =>
        {
            var words = command.Split(' ', 3);
            switch (words)
            {
                case ["ping"]:
                    return Ok("pong\n");
                case ["layers"]:
                    return Ok("""{"root":{"id":0,"children":[{"id":3,"buffer":{"frame":""" + frame + "}}]}}");
                case ["input", "ime"]:
                    var lags = moved is { } at && CoreCall.Now - at < s_lags ? 1 : 0;
                    var kind = focus is { } on ? fields[on - lags].Kind : 0;
                    var started = starts - lags;
                    var start =
                        $"reason=START_INPUT editor{{inputType=0x{kind:x} fieldId=0xffffffff package=dev.form}} connection=true";
                    return Ok(
                        $$$"""{"startInputs":{{{started}}},"lastStartInput":"{{{start}}}","editorInputType":"0x{{{kind:x}}}"}"""
                    );
                case ["dump-views"]:
                    var display = """{"width":1080,"height":2400,"densityDpi":420,"rotation":0}""";
                    var rows = string.Join(
                        ',',
                        fields.Select(
                            (field, row) =>
                                $$$"""{"class":"android.widget.EditText","virtualId":{{{row + 1}}},"id":"field{{{row}}}","shown":true,"enabled":true,"clickable":true,"selection":[0,0],"text":{{{JsonSerializer.Serialize(field.Text)}}},"focused":{{{(focus == row ? "true" : "false")}}},"bounds":[0,{{{row * 100}}},1080,{{{(row * 100) + 100}}}]}"""
                        )
                    );
                    var root =
                        $$$"""{"class":"android.widget.FrameLayout","shown":true,"enabled":true,"bounds":[0,0,1080,2400],"children":[{{{rows}}}]}""";
                    var window =
                        """{"name":"ViewRootImpl@1","title":"dev.form/dev.form.Main","type":1,"frame":[0,0,1080,2400],"focused":true,"appDisplay":"""
                        + display
                        + ",\"root\":"
                        + root
                        + "}";
                    return Ok("""{"display":""" + display + ",\"windows\":[" + window + "]}");
            }

            frame++;
            var was = focus;
            var answer = Ok("FAILED\n");
            if (words[1] == "tap")
            {
                var row = int.Parse(words[2].Split(' ')[^1], CultureInfo.InvariantCulture) / 100;
                if (row < fields.Length && focus != row)
                {
                    (focus, starts, moved) = (row, starts + 1, null);
                }

                answer = Ok("ok\n");
            }
            else if (focus is { } on)
            {
                var field = fields[on];
                if (words[1] == "delete")
                {
                    field.Text = field.Selected;
                    answer = Ok("ok\n");
                }
                else if (words[1] == "key")
                {
                    if (words[2] == "DEL")
                    {
                        field.Text = "";
                    }

                    answer = Ok("ok\n");
                }
                else if (words[1] == "text")
                {
                    var typed = JsonSerializer.Deserialize<string>(words[2])!;
                    var all = field.Text + typed;
                    field.Text = all[..Math.Min(all.Length, field.Most)];
                    answer = Ok(
                        $"text={JsonSerializer.Serialize(typed)} connection=RecordingInputConnection inputType=0x{field.Kind:x}\n"
                    );
                }
            }

            if (was is { } before && (words[1] == fields[before].MovesOn || words[2] == fields[before].MovesOn))
            {
                (focus, starts, moved) = (before + 1, starts + 1, CoreCall.Now);
            }

            return answer;
        });
    }

    private static FillParams Fill(int row, string text, bool sensitive) =>
        new()
        {
            Point = new Point(500.0, (row * 100.0) + 50.0),
            Text = text,
            Sensitive = sensitive,
        };

    private static TypeParams Typed(string text, uint? keyDelayMs = null) =>
        new()
        {
            Text = text,
            Sensitive = false,
            KeyDelayMs = keyDelayMs,
        };

    [FactUnix]
    public void A_fill_replaces_the_text_of_the_field_under_the_point()
    {
        using var engine = Form(new FormField("", Plain), new FormField("old", Plain));
        using var session = engine.Session();
        session.Fill(Fill(1, "a \"b\"\U0001f44b", false), Call(10_000));
        Assert.Equal(
            ["input tap 500 150", "input delete 1000000 1000000", "input text \"a \\\"b\\\"\U0001f44b\""],
            engine.Changes()
        );
    }

    [FactUnix]
    public void A_fill_removes_the_word_a_tap_selected()
    {
        using var engine = Form(new FormField("Ada 12", Plain) { Selected = "12" });
        using var session = engine.Session();
        session.Fill(Fill(0, "Eve", false), Call(10_000));
        Assert.Equal(
            ["input tap 500 50", "input delete 1000000 1000000", "input key DEL", "input text \"Eve\""],
            engine.Changes()
        );
    }

    [FactUnix]
    public void A_fill_whose_field_loses_the_focus_once_it_is_emptied_leaves_the_next_one_alone()
    {
        using var engine = Form(new FormField("old", Plain) { MovesOn = "delete" }, new FormField("kept", Plain));
        using var session = engine.Session();
        Assert.Equal(
            (DriverErrorCode.ElementNotActionable, true),
            Refusal(() => session.Fill(Fill(0, "new", false), Call(10_000)))
        );
        Assert.Equal(["input tap 500 50", "input delete 1000000 1000000"], engine.Changes());
    }

    [FactUnix]
    public void The_rest_of_a_fill_stays_out_of_the_field_that_the_focus_moved_on_to()
    {
        (uint Next, string Text, uint? Delay, string MovesOn, string[] Sent)[] cases =
        [
            (Secret, "a\nbc", null, "ENTER", ["input text \"a\"", "input key ENTER"]),
            (Plain, "a\nbc", null, "ENTER", ["input text \"a\"", "input key ENTER"]),
            (Secret, "abc", 1, "text", ["input text \"a\""]),
        ];
        foreach (var (next, text, delay, movesOn, sent) in cases)
        {
            using var engine = Form(new FormField("", Plain) { MovesOn = movesOn }, new FormField("", next));
            using var session = engine.Session();
            Assert.Equal(
                (DriverErrorCode.ElementNotActionable, true),
                Refusal(() => session.Fill(Fill(0, text, false) with { KeyDelayMs = delay }, Call(10_000)))
            );
            Assert.Equal(sent, engine.Changes().Skip(1));
        }
    }

    [FactUnix]
    public void Typing_follows_the_focus_to_the_next_field_unless_that_is_a_password()
    {
        static (FakeEngine Engine, ApksimSession Session) Onto(uint next, string movesOn)
        {
            var engine = Form(new FormField("", Plain) { MovesOn = movesOn }, new FormField("", next));
            var session = engine.Session();
            session.Tap(new TapParams { Point = Fill(0, "", false).Point }, Call(10_000));
            return (engine, session);
        }

        (TypeParams Params, string MovesOn, string[] Sent)[] cases =
        [
            (Typed("a\nbc"), "ENTER", ["input text \"a\"", "input key ENTER"]),
            (Typed("abc", 1), "text", ["input text \"a\""]),
        ];
        foreach (var (typed, movesOn, sent) in cases)
        {
            var (engine, session) = Onto(Secret, movesOn);
            using (engine)
            using (session)
            {
                Assert.Equal(
                    (DriverErrorCode.UnsupportedCapability, true),
                    Refusal(() => session.TypeText(typed, Call(10_000)))
                );
                Assert.Equal(sent, engine.Changes().Skip(1));
            }
        }

        var (plain, open) = Onto(Plain, "ENTER");
        using (plain)
        using (open)
        {
            open.TypeText(Typed("a\nbc"), Call(10_000));
            Assert.Equal(["input text \"a\"", "input key ENTER", "input text \"bc\""], plain.Changes().Skip(1));
        }
    }

    [FactUnix]
    public void Typing_waits_until_the_keyboard_knows_the_field_that_just_got_the_focus()
    {
        foreach (var (next, sent) in ((uint, bool)[])[(Secret, false), (Plain, true)])
        {
            using var engine = Form(new FormField("", Plain) { MovesOn = "ENTER" }, new FormField("", next));
            using var session = engine.Session();
            session.Fill(Fill(0, "ada", false), Call(10_000));
            // The keyboard still has the type of the first field when this returns.
            session.PressKey(new PressKeyParams { Key = Key.Enter }, Call(10_000));
            DriverErrorCode? failed = null;
            try
            {
                session.TypeText(Typed("hunter2"), Call(10_000));
            }
            catch (DriverFailureException failure)
            {
                failed = failure.Failure.Code;
            }

            Assert.Equal(sent ? null : DriverErrorCode.UnsupportedCapability, failed);
            Assert.Equal(sent, engine.Changes().Any(change => change.Contains("hunter2", StringComparison.Ordinal)));
        }
    }

    [FactUnix]
    public void A_fill_that_the_field_cuts_short_fails_and_repeats_no_text()
    {
        using var engine = Form(new FormField("", Plain) { Most = 3 });
        using var session = engine.Session();
        var failure = Failure(() => session.Fill(Fill(0, "hunter2", false), Call(10_000)));
        Assert.Equal((DriverErrorCode.EngineFailure, true), (failure.Code, failure.Delivered));
        Assert.DoesNotContain("hun", failure.ToString(), StringComparison.Ordinal);
    }

    [FactUnix]
    public void A_fill_where_no_field_is_types_nothing()
    {
        using var engine = Form(new FormField("", Plain));
        using var session = engine.Session();
        Assert.Equal(
            DriverErrorCode.ElementNotActionable,
            Failure(() => session.Fill(Fill(9, "lost", false), Call(10_000))).Code
        );
        Assert.Equal(["input tap 500 950"], engine.Changes());
    }

    [FactUnix]
    public void A_text_shows_only_once_its_field_is_known_to_be_no_password()
    {
        using var engine = Form(
            new FormField("ada", Plain),
            new FormField("s3cret", Secret),
            new FormField("later", Plain)
        );
        using var session = engine.Session();
        var screen = session.Snapshot(s_whole, Call(5000));
        Assert.All((string[])["ada", "s3cret", "later"], text =>
            Assert.DoesNotContain(text, Texts(screen), StringComparison.Ordinal)
        );
        Assert.Contains("3 field(s)", Assert.Single(screen.Warnings), StringComparison.Ordinal);

        session.Fill(Fill(0, "grace", false), Call(10_000));
        Assert.Equal(
            DriverErrorCode.UnsupportedCapability,
            Failure(() => session.Fill(Fill(1, "hunter2", false), Call(10_000))).Code
        );
        screen = session.Snapshot(s_whole, Call(5000));
        Assert.Contains("grace", Texts(screen), StringComparison.Ordinal);
        Assert.DoesNotContain("s3cret", Texts(screen), StringComparison.Ordinal);
        Assert.DoesNotContain("later", Texts(screen), StringComparison.Ordinal);
        Assert.Contains("1 field(s)", Assert.Single(screen.Warnings), StringComparison.Ordinal);
    }

    [FactUnix]
    public void A_password_that_shows_only_with_the_focus_gets_no_text_and_can_be_cleared()
    {
        using var engine = Form(new FormField("s3cret", Secret), new FormField("ada", Plain));
        using var session = engine.Session();
        DriverFailure[] failures =
        [
            Failure(() => session.Fill(Fill(0, "hunter2", false), Call(10_000))),
            Failure(() => session.TypeText(Typed("hunter2"), Call(10_000))),
        ];
        Assert.All(failures, failure =>
        {
            Assert.Equal(DriverErrorCode.UnsupportedCapability, failure.Code);
            Assert.Contains("crash reports", failure.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("hunter2", failure.ToString(), StringComparison.Ordinal);
        });
        Assert.Equal(["input tap 500 50"], engine.Changes());
        session.Fill(Fill(0, "", true), Call(10_000));
        Assert.Equal(["input tap 500 50", "input tap 500 50", "input delete 1000000 1000000"], engine.Changes());
        session.Fill(Fill(1, "grace", false), Call(10_000));
        session.TypeText(Typed("!"), Call(10_000));
    }

    [FactUnix]
    public void No_app_gets_a_sensitive_text_and_one_the_session_did_not_start_outlives_it()
    {
        using var engine = Form(new FormField("", Secret));
        using var session = engine.Session();
        var typed = Typed("hunter2") with { Sensitive = true };
        var (own, _) = CliTests.Started(Path.Combine(engine.Home.Root, "cli"));
        using (own)
        {
            foreach (var current in (Cli.Engine?[])[own, null])
            {
                // One that is replaced ends unasked.
                session.Engine = current;
                DriverFailure[] failures =
                [
                    Failure(() => session.Fill(Fill(0, "hunter2", true), Call(5000))),
                    Failure(() => session.TypeText(typed, Call(5000))),
                ];
                Assert.All(failures, failure =>
                {
                    Assert.Equal((DriverErrorCode.UnsupportedCapability, false), (failure.Code, failure.Delivered));
                    Assert.Contains("crash reports", failure.Message, StringComparison.Ordinal);
                    Assert.DoesNotContain("hunter2", failure.ToString(), StringComparison.Ordinal);
                });
            }
        }

        session.Close(Call(5000));
        session.Dispose();
        Assert.Empty(engine.Changes());
    }

    [FactUnix]
    public void A_keyboard_that_stays_after_the_focus_moved_is_a_failure_that_changed_something()
    {
        foreach (var (tabsThatWork, delivered) in ((int, bool)[])[(0, false), (1, true)])
        {
            var tabs = 0;
            using var engine = FakeEngine.Replying(command =>
                command switch
                {
                    "ping" => "ERR no\n"u8.ToArray(),
                    "input ime" => Ok("""{"startInputs":1,"editorInputType":"0x1","imeRequestedVisible":true}"""),
                    _ => ++tabs > tabsThatWork ? "ERR no app process in this instance\n"u8.ToArray() : Ok("ok\n"),
                }
            );
            using var session = engine.Session();
            Assert.Equal((DriverErrorCode.AppNotOpen, delivered), Refusal(() => session.DismissKeyboard(Call(5000))));
        }
    }

    private static Ime KeyboardOf(int starts, uint kind) =>
        Ime.Read(
            Encoding.UTF8.GetBytes(
                $$$"""{"startInputs":{{{starts}}},"editorInputType":"0x{{{kind:x}}}","lastStartInput":"editor{fieldId=0xffffffff}"}"""
            ),
            Call(5000)
        );

    /// <summary>The captured screen, whose secure field has the focus and shows its text.</summary>
    private static string?[] Hidden(E2E.MobileExperimental.Core.Android.Apksim.Secrets secrets)
    {
        var views = ViewsOf("alert-dump-views");
        secrets.Hide(views);
        return [NamedNode(views, "secure").Text, NamedNode(views, "oldSecure").Text];
    }

    /// <summary>The same screen while the secure field does not have the focus.</summary>
    private static Views Unfocused()
    {
        var views = ViewsOf("alert-dump-views");
        var field = views.Fields.First(field => field.Key?.Id == new FieldId.Virtual(5));
        var node = views.Node(field);
        views.Replace(field, node with { Bits = node.Bits & ~Bits.Focused });
        return views;
    }

    [FactUnix]
    public void A_field_is_plain_once_the_keyboard_said_so_twice()
    {
        var started = CoreCall.Now;
        var soon = started + TimeSpan.FromMilliseconds(20);
        var later = started + TimeSpan.FromMilliseconds(200);
        var secrets = new E2E.MobileExperimental.Core.Android.Apksim.Secrets();
        foreach (var (at, shown) in ((TimeSpan, string?)[])[(started, null), (soon, null), (later, "s3cret9")])
        {
            secrets.Look(ViewsOf("alert-dump-views"), KeyboardOf(7, Plain), true, at);
            // Bullets are a password whatever the type.
            Assert.Equal(new List<string?> { shown, null }, Hidden(secrets));
        }

        // The app makes the field a secure one.
        secrets.Look(ViewsOf("alert-dump-views"), KeyboardOf(8, Secret), true, later);
        Assert.Null(Hidden(secrets)[0]);
        secrets.Look(Unfocused(), KeyboardOf(9, Plain), true, later);
        // It stays hidden when the focus moves on at once.
        Assert.Null(Hidden(secrets)[0]);
    }

    [FactUnix]
    public void A_new_focus_is_not_judged_by_the_type_of_the_last_field()
    {
        var started = CoreCall.Now;
        var secrets = new E2E.MobileExperimental.Core.Android.Apksim.Secrets();
        secrets.Look(Unfocused(), KeyboardOf(7, Plain), true, started);
        foreach (var later in (int[])[100, 300, 500])
        {
            var at = started + TimeSpan.FromMilliseconds(later);
            secrets.Look(ViewsOf("alert-dump-views"), KeyboardOf(7, Plain), true, at);
            // The keyboard did not start anew since the field had no focus.
            Assert.Null(Hidden(secrets)[0]);
        }
    }

    [FactUnix]
    public void The_captured_keyboard_of_a_secure_field_keeps_it_hidden()
    {
        var started = CoreCall.Now;
        var secure = Ime.Read(Payload(Fixture("secure-input_ime")), Call(5000));
        var secrets = new E2E.MobileExperimental.Core.Android.Apksim.Secrets();
        foreach (var later in (int[])[0, 200, 400])
        {
            var at = started + TimeSpan.FromMilliseconds(later);
            secrets.Look(ViewsOf("alert-dump-views"), secure, true, at);
        }

        Assert.Equal(new List<string?> { null, null }, Hidden(secrets));
    }

    [FactUnix]
    public void A_field_that_was_plain_is_judged_anew_after_a_screen_with_no_fields()
    {
        using var engine = FakeEngine.Replying(command =>
            command switch
            {
                "ping" => Ok("pong\n"),
                "dump-views" => Fixture("web-dump-views"),
                _ => Fixture("comp-layers"),
            }
        );
        using var session = engine.Session();
        var views = ViewsOf("alert-dump-views");
        var key = views.Fields.First(field => field.Key?.Id == new FieldId.Virtual(5)).Key!.Value;
        session.Secrets.Learn(key, Plain);
        Assert.Equal("s3cret9", Hidden(session.Secrets)[0]);
        session.Snapshot(s_whole with { MaxDepth = 1 }, Call(5000));
        // A part of the screen does not tell which fields are gone.
        Assert.NotNull(Hidden(session.Secrets)[0]);
        session.Snapshot(s_whole, Call(5000));
        Assert.Null(Hidden(session.Secrets)[0]);
    }

    [FactUnix]
    public void Only_layers_that_show_count_as_frames()
    {
        static LayerFrames Layers(int frame, bool hidden, int pending) =>
            LayerFrames.Read(
                Encoding.UTF8.GetBytes(
                    """{"pending":"""
                        + pending
                        + ""","root":{"id":0,"children":[{"id":3,"buffer":{"frame":5}},{"id":4,"hidden":"""
                        + (hidden ? "true" : "false")
                        + ",\"buffer\":{\"frame\":"
                        + frame
                        + "}}]}}"
                ),
                Call(5000)
            );
        Assert.Equal(2UL, Layers(9, false, 0).Since(Layers(7, false, 0)));
        Assert.Equal(Layers(7, true, 0), Layers(9, true, 0));
        // Another layer came up.
        Assert.Null(Layers(9, false, 0).Since(Layers(9, true, 0)));
        Assert.True(Layers(9, false, 1).Pending);
    }

    /// <summary>A screen of one gray, as the engine sends a picture.</summary>
    private static byte[] Picture(byte gray)
    {
        using var bitmap = new SKBitmap(64, 64, SKColorType.Rgba8888, SKAlphaType.Opaque);
        bitmap.Erase(new SKColor(gray, gray, gray));
        using var encoded = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return encoded.ToArray();
    }

    /// <summary>An app that draws a frame each time it is asked, and looks like <paramref name="gray"/> says of the frame.</summary>
    private static FakeEngine Drawing(Func<int, byte> gray)
    {
        var frame = 0;
        return FakeEngine.Replying(command =>
        {
            switch (command)
            {
                case "ping":
                    return Ok("pong\n");
                case "dump-views":
                    return Fixture("web-dump-views");
                case "screenshot":
                    return Ok(Picture(gray(frame)));
                default:
                    frame++;
                    return Ok("""{"root":{"id":0,"buffer":{"frame":""" + frame + "}}}");
            }
        });
    }

    [FactUnix]
    public void A_screen_that_never_stops_drawing_settles_once_it_looks_the_same()
    {
        static SettleResult Settle(Func<int, byte> gray, uint timeoutMs)
        {
            using var engine = Drawing(gray);
            using var session = engine.Session();
            return session.Settle(new SettleParams { QuietMs = 100, TimeoutMs = timeoutMs }, Call(60_000));
        }

        var still = Settle(_ => 200, 30_000);
        Assert.True(still.Settled && still.Frames > 0);
        Assert.False(Settle(frame => frame % 2 == 0 ? (byte)0 : (byte)255, 1_000).Settled);
    }

    [FactUnix]
    public void The_time_an_engine_takes_to_answer_is_no_quiet_time()
    {
        var frame = 0;
        using var engine = FakeEngine.Replying(command =>
        {
            switch (command)
            {
                case "ping":
                    return Ok("pong\n");
                case "dump-views":
                    return Fixture("web-dump-views");
                default:
                    // The one that `settle` asks for first shows a new frame, and comes late.
                    frame++;
                    Thread.Sleep(frame == 2 ? 200 : 0);
                    return Ok("""{"root":{"id":0,"buffer":{"frame":""" + Math.Min(frame, 2) + "}}}");
            }
        });
        using var session = engine.Session();
        var settled = session.Settle(new SettleParams { QuietMs = 100, TimeoutMs = 30_000 }, Call(60_000));
        Assert.True(settled.Settled && settled.WaitedMs >= 300.0, $"{settled.WaitedMs}");
    }

    [FactUnix]
    public void The_time_a_picture_takes_is_no_quiet_time()
    {
        var frame = 0;
        using var engine = FakeEngine.Replying(command =>
        {
            switch (command)
            {
                case "ping":
                    return Ok("pong\n");
                case "dump-views":
                    return Fixture("web-dump-views");
                case "screenshot":
                    Thread.Sleep(300);
                    return Ok(Picture(200));
                default:
                    frame++;
                    return Ok("""{"root":{"id":0,"buffer":{"frame":""" + frame + "}}}");
            }
        });
        using var session = engine.Session();
        Assert.True(session.Settle(new SettleParams { QuietMs = 250, TimeoutMs = 30_000 }, Call(60_000)).Settled);
        // Two pictures in a row say nothing of the time before the first was done.
        Assert.True(engine.Asked().Count(command => command == "screenshot") > 2);
    }

    [FactUnix]
    public void A_finger_that_cannot_finish_is_lifted_off()
    {
        using var engine = FakeEngine.Replying(command =>
            command switch
            {
                "ping" => "ERR no\n"u8.ToArray(),
                _ when command.StartsWith("input move", StringComparison.Ordinal) => "ERR lost\n"u8.ToArray(),
                _ => Ok("ok\n"),
            }
        );
        using var session = engine.Session();
        var swipe = new SwipeParams
        {
            From = new Point(10.0, 900.0),
            To = new Point(10.0, 100.0),
            DurationMs = 0,
        };
        Assert.True(Failure(() => session.Swipe(swipe, Call(5000))).Delivered);
        Assert.Equal(["input down 10 900", "input move 10 100", "input cancel 10 900"], engine.Changes());
    }

    [FactUnix]
    public void An_alert_is_answered_by_the_button_of_its_dialog()
    {
        using var engine = FakeEngine.Replying(command =>
            command switch
            {
                "ping" => Ok("pong\n"),
                "dump-views" => Fixture("alert-dump-views"),
                "windows" => Fixture("alert-windows"),
                "layers" => Fixture("comp-layers"),
                "input ime" => Fixture("secure-input_ime"),
                _ => Ok("ok\n"),
            }
        );
        using var session = engine.Session();
        session.Alert(AlertAction.Accept, Call(10_000));
        Assert.Equal(["input tap 874 1259"], engine.Changes());
    }
}
