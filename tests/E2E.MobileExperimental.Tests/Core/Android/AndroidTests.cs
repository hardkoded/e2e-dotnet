// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.Android;
using E2E.MobileExperimental.Tests.Core.Adb;
using E2E.MobileExperimental.Tests.Core.Agent;
using E2E.MobileExperimental.Tests.Core.Protocol;
using static E2E.MobileExperimental.Tests.Core.Adb.FakeAdb;
using CoreCall = E2E.MobileExperimental.Core.Call;
using CoreTree = E2E.MobileExperimental.Core.Android.Tree;
using Socket = System.Net.Sockets.Socket;

namespace E2E.MobileExperimental.Tests.Core.Android;

/// <summary>Upstream's <c>android/tests.rs</c>.</summary>
public sealed class AndroidTests
{
    private delegate byte[] Serve(Operation operation, byte[] arguments);

    private delegate bool Service(string asked, Socket stream);

    /// <summary>A session on a fake ADB server, and whatever else has to go with them.</summary>
    private sealed record Rig(FakeAdb Adb, AndroidSession Session) : IDisposable
    {
        public void Dispose()
        {
            Session.Dispose();
            Adb.Dispose();
        }
    }

    private static CoreCall Call(int ms) => FakeAdb.Call(ms);

    private static DeviceSessionConfig Config(string serial) =>
        new() { Platform = Platform.Android, DeviceId = serial };

    private static DriverFailure Failure(Action act) => Assert.Throws<DriverFailureException>(act).Failure;

    private static DriverFailure? Failed(Action act)
    {
        try
        {
            act();
            return null;
        }
        catch (DriverFailureException failure)
        {
            return failure.Failure;
        }
    }

    [Fact]
    public void The_kind_of_a_device_comes_from_what_it_says_it_is()
    {
        (string Serial, string Characteristics, bool Virtual)[] kinds =
        [
            ("emulator-5554", "emulator", true),
            ("10.0.0.2:5555", "nosdcard", true),
            ("R58M123", "phone", false),
            ("emulator-5556", "tv,emulator", true),
        ];
        Assert.Equal(
            [DeviceKind.Emulator, DeviceKind.Emulator, DeviceKind.Device, DeviceKind.Tv],
            kinds.Select(kind => AndroidBackend.KindOf(kind.Serial, kind.Characteristics, kind.Virtual))
        );
    }

    [Fact]
    public void A_device_that_cannot_be_asked_keeps_the_name_adb_has()
    {
        using var adb = new FakeAdb(
            (_, stream) => Write(stream, (byte[])[.. Packet(1, "=16\n=emulator\n=Pixel_9\n=1\n"u8), .. Packet(3, [0])])
        );
        static Listed Device(string state) => new("emulator-5554", state, "sdk gphone64");
        var ready = AndroidBackend.Describe(adb.Server, Device("device"), Call(5000));
        Assert.Equal(("Pixel 9", "16", true), (ready.Name, ready.OsVersion, ready.Booted));
        var offline = AndroidBackend.Describe(adb.Server, Device("offline"), Call(5000));
        Assert.Equal(("sdk gphone64", null, false), (offline.Name, offline.OsVersion, offline.Booted));
    }

    [Fact]
    public void Virtual_devices_are_listed_with_the_reason_why_no_other_is()
    {
        using var adb = FakeAdb.Refusing(_ => "protocol fault", (_, _) => { });
        var avd = new Avd("Pixel_9", null);
        var list = AndroidBackend.ListAll(adb.Server, [avd], Call(5000));
        Assert.Equal(["Pixel_9"], list.Devices.Select(device => device.Id));
        var warning = Assert.Single(list.Warnings);
        Assert.Contains("protocol fault", warning, StringComparison.Ordinal);
        Assert.Equal(
            DriverErrorCode.EngineFailure,
            Failure(() => AndroidBackend.ListAll(adb.Server, [], Call(5000))).Code
        );
    }

    [Fact]
    public void Droidsim_behind_adb_is_no_device_of_this_backend()
    {
        using var adb = new FakeAdb(
            (asked, stream) =>
            {
                const string List =
                    "emulator-5554 device model:sdk_gphone64_arm64\n127.0.0.1:5600 device product:droidsim model:droidsim device:droidsim\n";
                if (asked == "host:devices-l")
                {
                    Write(stream, string.Create(CultureInfo.InvariantCulture, $"{List.Length:x4}{List}"));
                }
                else
                {
                    Write(stream, (byte[])[.. Packet(1, "demo\n"u8), .. Packet(3, [0])]);
                }
            }
        );
        var listed = AndroidBackend.AndroidDevices(adb.Server, Call(5000));
        Assert.Equal(["emulator-5554"], listed.Select(device => device.Serial));
        var config = Config("127.0.0.1:5600");
        var path = Path.Combine(Path.GetTempPath(), $"e2e-nothing-{Guid.NewGuid():N}.lock");
        using var claim = new Claim(LockedFile.TryLock(path)!, adb.Server);
        var refused = Failure(() => new AndroidBackend().Open(config, claim, Call(5000)));
        Assert.Equal(
            (DriverErrorCode.UnsupportedCapability, "name it as apksim:demo instead"),
            (refused.Code, refused.Hint)
        );
        claim.Dispose();
        File.Delete(path);
    }

    /// <summary>The words of a system service's command.</summary>
    private static string? Words(string service) =>
        service.StartsWith("abb_exec:", StringComparison.Ordinal)
            ? service["abb_exec:".Length..].Replace('\0', ' ')
            : null;

    /// <summary>
    /// A phone that takes every command. <paramref name="service"/> answers one, and says whether it did;
    /// <paramref name="serve"/> answers the server's operations.
    /// </summary>
    private static Rig Phone(Service service, Serve serve) => Device("R58M123", service, serve);

    /// <summary>The same with a serial of its own, which tells an emulator from a phone.</summary>
    private static Rig Device(string serial, Service service, Serve serve) =>
        Served(serial, service, (operation, arguments) => (serve(operation, arguments), 0));

    /// <summary>The same with a server that answers, or refuses with a status.</summary>
    private static Rig Served(
        string serial,
        Service service,
        Func<Operation, byte[], (byte[] Answer, byte Status)> serve
    )
    {
        var adb = new FakeAdb(
            (asked, stream) =>
            {
                if (asked.Contains("app_process", StringComparison.Ordinal))
                {
                    AgentTests.HostUntilClosed(stream);
                }
                else if (asked.StartsWith("localabstract:", StringComparison.Ordinal))
                {
                    while (AgentTests.Request(stream) is var (id, operation, arguments))
                    {
                        var (answer, status) =
                            operation == Operation.Hello ? (AgentTests.Hello(), (byte)0) : serve(operation, arguments);
                        if (status != 0)
                        {
                            answer = [];
                        }
                        else if (operation == Operation.LockState && answer.Length == 0)
                        {
                            answer = [0, 1, 0];
                        }

                        AgentTests.Answer(stream, id, status, false, answer);
                    }
                }
                else if (service(asked, stream)) { }
                else if (asked == "sync:")
                {
                    AgentTests.TakePush(stream);
                }
                else if (asked.StartsWith("shell", StringComparison.Ordinal))
                {
                    Write(stream, Packet(3, [0]));
                }
            }
        );
        return new Rig(adb, AndroidSession.Open(adb.Server, Config(serial), Call(5000)));
    }

    /// <summary>A phone whose commands print what <paramref name="print"/> says, or nothing.</summary>
    private static Rig Printing(Func<string, string?> print) =>
        Phone(
            (asked, stream) =>
            {
                if (Words(asked) is not { } words || print(words) is not { } text)
                {
                    return false;
                }

                Write(stream, text);
                return true;
            },
            (_, _) => []
        );

    /// <summary>The commands that ran, as words.</summary>
    private static List<string> Commands(FakeAdb adb) => adb.Services().Select(Words).OfType<string>().ToList();

    /// <summary>A window of one app: its root, then buttons in it, the later over the earlier.</summary>
    private static byte[] Screen(int density, params (string Text, int[] Bounds)[] buttons) =>
        WindowOf(
            density,
            [.. buttons.Select(button => (Bits.Clickable, "android.widget.Button", button.Text, button.Bounds))]
        );

    /// <summary>The same with the bits and the class of each element. All are visible and enabled, and those bits turn it off.</summary>
    private static byte[] WindowOf(
        int density,
        params (uint Bits, string Class, string Text, int[] Bounds)[] elements
    ) => WindowUnder(null, density, elements);

    /// <summary>The same with a keyboard over it, which takes the touches in its box.</summary>
    private static byte[] WindowUnder(
        int[]? keyboard,
        int density,
        params (uint Bits, string Class, string Text, int[] Bounds)[] elements
    )
    {
        const ushort Null = Reader.Null;
        int[] whole = [0, 0, 1080, 2400];
        var wire = new Wire()
            .Ints(1080, 2400, density, 0)
            .Int(1000)
            .Int(-1)
            .Byte(0)
            .Short((ushort)(keyboard is null ? 1 : 2));
        wire.Int(1).Byte(1).Byte(1).Int(1).Ints(whole).Ints(whole).Text("App").Byte(1);
        void Node(uint bits, int view, int[] bounds) =>
            wire.Int((int)(bits ^ (Bits.Visible | Bits.Enabled))).Int(view).Ints(bounds).Short((ushort)view);
        Node(0, 0, whole);
        wire.Text("android.view.View").Text("dev.app").Short(Null).Short(Null).Short(Null).Short(Null);
        wire.Short((ushort)elements.Length);
        foreach (var (at, (bits, name, text, bounds)) in elements.Index())
        {
            Node(bits, at + 1, bounds);
            wire.Text(name).Text("dev.app").Short(Null).Text(text).Short(Null).Short(Null).Short(0);
        }

        if (keyboard is not null)
        {
            wire.Int(2).Byte(2).Byte(0).Int(2).Ints(whole).Ints(keyboard).Text("Keys").Byte(0);
        }

        return wire.Bytes;
    }

    private static AppOpenParams Relaunch() =>
        new()
        {
            BundleId = "dev.app",
            Relaunch = true,
            Arguments = [],
            Environment = new Dictionary<string, string>(),
        };

    [Fact]
    public void A_relaunch_that_ended_the_app_and_did_not_start_it_is_delivered()
    {
        using var rig = Printing(command =>
            command switch
            {
                "activity get-current-user" => "0",
                _ when command.StartsWith("package resolve-activity", StringComparison.Ordinal) => "dev.app/.Main",
                _ when command.StartsWith("activity start-activity", StringComparison.Ordinal) =>
                    "Error: Activity not started",
                _ => null,
            }
        );
        var failure = Failure(() => rig.Session.OpenApp(Relaunch(), Call(5000)));
        Assert.Equal((DriverErrorCode.EngineFailure, true), (failure.Code, failure.Delivered));
        Assert.Contains("activity force-stop dev.app", Commands(rig.Adb));
        var bringBack = Relaunch() with { Relaunch = false };
        // Nothing was ended.
        Assert.False(Failure(() => rig.Session.OpenApp(bringBack, Call(5000))).Delivered);
    }

    /// <summary>What the server says is in front.</summary>
    private static byte[] Front(string package, int pid, bool home) =>
        new Wire().Text(package).Text(package).Int(pid).Byte(home ? (byte)1 : (byte)0).Bytes;

    /// <summary>A phone on which every app starts, and which then has <paramref name="shown"/> in front.</summary>
    private static Rig ShowsAfterAStart(bool locked, Func<int, byte[]> shown)
    {
        var looks = 0;
        return Phone(
            (asked, stream) =>
            {
                if (Words(asked)?.StartsWith("package resolve-activity", StringComparison.Ordinal) != true)
                {
                    return false;
                }

                Write(stream, "dev.app/.Main");
                return true;
            },
            (operation, _) =>
                operation switch
                {
                    Operation.Foreground => shown(Interlocked.Increment(ref looks) - 1),
                    Operation.LockState => [locked ? (byte)1 : (byte)0, 1, 0],
                    _ => [],
                }
        );
    }

    [Fact]
    public void An_app_is_open_once_it_is_in_front_or_under_a_prompt()
    {
        using (
            var rig = ShowsAfterAStart(false, look =>
                look < 2 ? Front("dev.launcher", 5, true) : Front("dev.app", 7, false)
            )
        )
        {
            var opened = rig.Session.OpenApp(Relaunch(), Call(5000));
            Assert.Equal(("dev.app", 7u), (opened.BundleId, opened.Pid!.Value));
        }

        using (var rig = ShowsAfterAStart(false, _ => Front("com.google.android.permissioncontroller", 9, false)))
        {
            var opened = rig.Session.OpenApp(Relaunch(), Call(5000));
            Assert.Equal(("dev.app", null), (opened.BundleId, opened.Pid));
        }

        using (var rig = ShowsAfterAStart(false, _ => Front("dev.launcher", 5, true)))
        {
            var failure = Failure(() => rig.Session.OpenApp(Relaunch(), Call(60_000)));
            Assert.Equal((DriverErrorCode.AppNotOpen, true), (failure.Code, failure.Delivered));
            Assert.Contains("dev.launcher", failure.Message, StringComparison.Ordinal);
            // No app was opened.
            Assert.Null(rig.Session.ForegroundApp(Call(5000)));
        }
    }

    [Fact]
    public void A_locked_screen_refuses_an_app_relaunch_before_stopping_the_app()
    {
        using var rig = ShowsAfterAStart(true, _ => Front("dev.app", 7, false));
        var failure = Failure(() => rig.Session.OpenApp(Relaunch(), Call(5000)));
        Assert.Equal((DriverErrorCode.AppNotOpen, false), (failure.Code, failure.Delivered));
        Assert.Contains("unlock", failure.Hint!, StringComparison.Ordinal);
        Assert.DoesNotContain(Commands(rig.Adb), command =>
            command.StartsWith("activity force-stop ", StringComparison.Ordinal)
            || command.StartsWith("activity start-activity ", StringComparison.Ordinal)
        );
    }

    [Fact]
    public void An_app_with_two_launcher_activities_starts_with_the_first_one()
    {
        foreach (
            var category in (string[])["android.intent.category.LAUNCHER", "android.intent.category.LEANBACK_LAUNCHER"]
        )
        {
            using var rig = Phone(
                (asked, stream) =>
                {
                    var command = Words(asked);
                    if (command?.Contains($"-c {category} ", StringComparison.Ordinal) != true)
                    {
                        return false;
                    }

                    string? answer =
                        command.StartsWith("package resolve-activity", StringComparison.Ordinal)
                            ? "priority=0 preferredOrder=0 match=0x0 specificIndex=-1 isDefault=false\nandroid/com.android.internal.app.ResolverActivity\n"
                        : command.StartsWith("package query-activities", StringComparison.Ordinal)
                            ? "2 activities found:\n  Activity #0:\n    priority=0 preferredOrder=0 match=0x108000 specificIndex=-1 isDefault=false\n    dev.app/.First\n  "
                                + "Activity #1:\n    priority=0 preferredOrder=0 match=0x108000 specificIndex=-1 isDefault=false\n    dev.app/.Second\n"
                        : null;
                    if (answer is null)
                    {
                        return false;
                    }

                    Write(stream, answer);
                    return true;
                },
                (operation, _) => operation == Operation.Foreground ? Front("dev.app", 7, false) : []
            );
            rig.Session.OpenApp(Relaunch(), Call(5000));
            Assert.Equal(
                $"activity start-activity -W -a android.intent.action.MAIN -c {category} -f 0x10208000 -n dev.app/.First",
                Commands(rig.Adb)[^1]
            );
        }
    }

    private sealed class Counter
    {
        private int _count;

        public int Count => Volatile.Read(ref _count);

        public int Next() => Interlocked.Increment(ref _count) - 1;
    }

    /// <summary>A device whose lock screen shows what <paramref name="look"/> says after so many looks and dismissals: locked, awake, and with a credential.</summary>
    private static (Counter Looks, Counter Dismissals, Rig Rig) Locks(string serial, Func<int, int, bool[]> look)
    {
        var (looks, dismissals) = (new Counter(), new Counter());
        var rig = Device(
            serial,
            (asked, stream) =>
            {
                string? answer = null;
                switch (Words(asked))
                {
                    case "window dismiss-keyguard":
                        dismissals.Next();
                        answer = "";
                        break;
                    case "device_state print-states":
                        answer =
                            "DeviceState{identifier=0, name='CLOSED'},\nDeviceState{identifier=2, name='OPENED'},\n";
                        break;
                    case "device_state print-state":
                        answer = "0";
                        break;
                }

                if (answer is null)
                {
                    return false;
                }

                Write(stream, answer);
                return true;
            },
            (operation, _) =>
            {
                if (operation != Operation.LockState)
                {
                    return [];
                }

                var seen = looks.Next();
                return [.. look(seen, dismissals.Count).Select(flag => flag ? (byte)1 : (byte)0)];
            }
        );
        return (looks, dismissals, rig);
    }

    /// <summary>Android drops one that comes while the display still turns on.</summary>
    [Fact]
    public void A_dismissal_that_the_lock_screen_missed_is_sent_again()
    {
        var (_, dismissals, rig) = Locks("R58M123", (_, dismissals) => [dismissals < 3, dismissals > 0, false]);
        using (rig)
        {
            rig.Session.Unlock(Call(5000));
            Assert.Equal(3, dismissals.Count);
        }

        var (_, asked, pin) = Locks("R58M123", (_, _) => [true, true, true]);
        using (pin)
        {
            Assert.Equal(DriverErrorCode.UnsupportedCapability, Failure(() => pin.Session.Unlock(Call(5000))).Code);
            // A PIN is asked for.
            Assert.Equal(0, asked.Count);
        }
    }

    /// <summary>An emulator's serial, whose console says that it has a hinge.</summary>
    private static (string Serial, IDisposable Console) Foldable()
    {
        var (console, port, _) = EmulatorConsole(line =>
            line == "sensor status" ? "hinge-angle0: enabled.\r\nOK" : "OK"
        );
        return (port, console);
    }

    /// <summary>A console that takes every connection, and notes when each line came.</summary>
    private static (Socket Listener, string Serial, ConcurrentQueue<(string Line, TimeSpan At)> Heard) EmulatorConsole(
        Func<string, string> answer
    )
    {
        var (listener, _) = Listen();
        var port = ((IPEndPoint)listener.LocalEndPoint!).Port;
        var heard = new ConcurrentQueue<(string, TimeSpan)>();
        FakeAdb.Serve(listener, stream =>
        {
            Write(stream, "OK\r\n"u8);
            using var network = new NetworkStream(stream);
            using var lines = new StreamReader(network, Encoding.UTF8);
            while (lines.ReadLine() is { } line)
            {
                heard.Enqueue((line, CoreCall.Now));
                Write(stream, $"{answer(line)}\r\n");
            }
        });
        return (listener, string.Create(CultureInfo.InvariantCulture, $"emulator-{port}"), heard);
    }

    [Fact]
    public void A_fold_ends_only_after_the_lock_screen_that_comes_late()
    {
        var (serial, console) = Foldable();
        using (console)
        {
            var (looks, dismissals, rig) = Locks(serial, (looks, dismissals) =>
                [looks >= 2 && dismissals == 0, true, false]
            );
            using (rig)
            {
                rig.Session.Fold(FoldPose.Closed, Call(20_000));
                // Clear twice, locked, then clear three times.
                Assert.Equal((6, 1), (looks.Count, dismissals.Count));
            }
        }

        var (other, second) = Foldable();
        using (second)
        {
            var (_, _, rig) = Locks(other, (_, _) => [true, true, true]);
            using (rig)
            {
                var failure = Failure(() => rig.Session.Fold(FoldPose.Closed, Call(60_000)));
                // A lock screen that stays.
                Assert.Equal((DriverErrorCode.EngineFailure, true), (failure.Code, failure.Delivered));
            }
        }
    }

    /// <summary>A tree of one window with no node, which is what comes when the app does not answer.</summary>
    private static byte[] SilentScreen()
    {
        int[] whole = [0, 0, 1080, 2400];
        return new Wire()
            .Ints(1080, 2400, 420, 0)
            .Int(1000)
            .Int(-1)
            .Byte(0)
            .Short(1)
            .Int(1)
            .Byte(1)
            .Byte(1)
            .Int(1)
            .Ints(whole)
            .Ints(whole)
            .Text("App")
            .Byte(0)
            .Bytes;
    }

    private static byte[] AppNamed() => new Wire().Text("dev.app").Text("App").Text("1").Byte(0).Bytes;

    [Fact]
    public void A_screen_no_window_answers_for_is_a_failure_to_retry_and_an_empty_one_is_not()
    {
        var parameters = new SnapshotParams { InteractiveOnly = true };
        using (var rig = Phone((_, _) => false, (operation, _) => operation == Operation.Tree ? SilentScreen() : []))
        {
            var failure = Failure(() => rig.Session.Snapshot(parameters, Call(5000)));
            Assert.Equal(
                (DriverErrorCode.EngineFailure, false, true),
                (failure.Code, failure.Delivered, failure.Retryable)
            );
        }

        using var app = Phone(
            (_, _) => false,
            (operation, _) =>
                operation switch
                {
                    Operation.Tree => Screen(420),
                    Operation.App => AppNamed(),
                    _ => [],
                }
        );
        var empty = app.Session.Snapshot(parameters, Call(5000));
        Assert.Empty(empty.Nodes);
        Assert.False(empty.Truncated);
    }

    [Fact]
    public void A_read_that_a_change_of_the_screen_tore_is_done_again_and_a_gap_that_stays_is_told()
    {
        var parameters = new SnapshotParams { InteractiveOnly = false };
        foreach (var (torn, truncated, expected) in new[] { (1, false, 2), (int.MaxValue, true, 2) })
        {
            var reads = new Counter();
            using var rig = Phone(
                (_, _) => false,
                (operation, _) =>
                    operation switch
                    {
                        Operation.Tree => WindowOf(
                            420,
                            (
                                reads.Next() < torn ? Bits.Partial : 0,
                                "android.widget.FrameLayout",
                                "Row",
                                [0, 0, 1080, 200]
                            )
                        ),
                        Operation.App => AppNamed(),
                        _ => [],
                    }
            );
            var read = rig.Session.Snapshot(parameters, Call(5000));
            Assert.Equal((truncated, expected), (read.Truncated, reads.Count));
        }
    }

    /// <summary>A phone that notes the requests that fill a field, and answers each with a status.</summary>
    private static (ConcurrentQueue<(Operation Operation, byte[] Arguments)> Sent, Rig Rig) Fills(
        Func<Operation, byte> status
    )
    {
        var sent = new ConcurrentQueue<(Operation, byte[])>();
        var rig = Served(
            "R58M123",
            (_, _) => false,
            (operation, arguments) =>
            {
                sent.Enqueue((operation, arguments));
                return ([], status(operation));
            }
        );
        return (sent, rig);
    }

    private static FillParams Fill(string text, bool sensitive, uint? keyDelayMs = null) =>
        new()
        {
            Point = new Point(100, 200),
            Text = text,
            Sensitive = sensitive,
            KeyDelayMs = keyDelayMs,
        };

    private static string Entry(Operation operation, ReadOnlySpan<byte> arguments) =>
        $"{operation} {Convert.ToHexString(arguments)}";

    private static string Flagged(Operation operation, byte flag, string text) =>
        Entry(operation, [flag, .. Encoding.UTF8.GetBytes(text)]);

    [Fact]
    public void A_secret_is_bound_to_its_field_and_never_goes_out_key_by_key_unchecked()
    {
        foreach (var sensitive in (bool[])[true, false])
        {
            var flag = sensitive ? (byte)1 : (byte)0;
            var (sent, rig) = Fills(_ => 0);
            using (rig)
            {
                rig.Session.Fill(Fill("hunter2", sensitive), Call(5000));
                rig.Session.Fill(Fill("hunter2", sensitive, 1), Call(5000));
                var focuses = sent.Where(entry => entry.Operation == Operation.Focus).ToList();
                Assert.Equal(2, focuses.Count);
                Assert.All(focuses, entry => Assert.Equal((13, flag), (entry.Arguments.Length, entry.Arguments[12])));
                // What a plain field holds is read, and what a secret's does is not.
                var texts = sent.Where(entry =>
                        entry.Operation != Operation.Focus && (sensitive || entry.Operation != Operation.Tree)
                    )
                    .Select(entry => Entry(entry.Operation, entry.Arguments));
                IEnumerable<string> expected =
                [
                    Flagged(Operation.SetText, flag, "hunter2"),
                    Flagged(Operation.SetText, flag, ""),
                    .. "hunter2".Select(key => Flagged(Operation.Type, flag, key.ToString())),
                ];
                Assert.Equal(expected, texts);
            }
        }

        // `Refusal.TEXT_REFUSED`: a field that takes only what a keyboard sends.
        static byte Refuses(Operation operation) => operation == Operation.SetText ? (byte)4 : (byte)0;
        var (secret, refused) = Fills(Refuses);
        using (refused)
        {
            var failure = Failure(() => refused.Session.Fill(Fill("hunter2", true), Call(5000)));
            Assert.Equal((DriverErrorCode.ElementNotActionable, true), (failure.Code, failure.Delivered));
            Assert.Equal([Operation.Focus, Operation.SetText], secret.Select(entry => entry.Operation));
        }

        var (plain, typed) = Fills(Refuses);
        using (typed)
        {
            typed.Session.Fill(Fill("hunter2", false), Call(5000));
            // A text that is no secret is typed.
            Assert.Equal(Operation.Type, plain.Last().Operation);
        }

        var (unnamed, rest) = Fills(_ => 0);
        using (rest)
        {
            var failure = Failure(() =>
                rest.Session.TypeText(new TypeParams { Text = "hunter2", Sensitive = true }, Call(5000))
            );
            Assert.Equal((DriverErrorCode.UnsupportedCapability, false), (failure.Code, failure.Delivered));
            // No field was named for it.
            Assert.Empty(unnamed);
        }
    }

    [Fact]
    public void A_text_and_backspace_go_only_where_a_field_or_its_keyboard_takes_them()
    {
        var text = new TypeParams { Text = "hello", Sensitive = false };
        foreach (
            var (focused, keyboard, takesKeys) in new[]
            {
                (false, false, false),
                (true, false, true),
                (false, true, true),
            }
        )
        {
            var typed = new Counter();
            using var rig = Phone(
                (_, _) => false,
                (operation, _) =>
                {
                    switch (operation)
                    {
                        case Operation.Keyboard:
                            return [keyboard ? (byte)1 : (byte)0];
                        case Operation.Tree:
                            return focused ? Form(0, "") : Screen(420);
                        case Operation.Type or Operation.Key:
                            typed.Next();
                            return [];
                        default:
                            return [];
                    }
                }
            );
            (DriverErrorCode, bool)? refused = takesKeys ? null : (DriverErrorCode.ElementNotActionable, false);
            static (DriverErrorCode, bool)? Told(DriverFailure? failure) =>
                failure is null ? null : (failure.Code, failure.Delivered);
            Assert.Equal(refused, Told(Failed(() => rig.Session.TypeText(text, Call(5000)))));
            Assert.Equal(
                refused,
                Told(Failed(() => rig.Session.PressKey(new PressKeyParams { Key = Key.Backspace }, Call(5000))))
            );
            Assert.Equal(takesKeys ? 2 : 0, typed.Count);
            // A button takes this one, and so may the app.
            rig.Session.PressKey(new PressKeyParams { Key = Key.Enter }, Call(5000));
        }
    }

    /// <summary>A screen with one field in it, which has the focus.</summary>
    private static byte[] Form(uint bits, string text) =>
        WindowOf(420, (Bits.Editable | Bits.Focused | bits, "android.widget.EditText", text, [0, 200, 1080, 300]));

    private static RawNode FirstChild(AndroidSession session)
    {
        var tree = session.Agent.Tree(null, null, false, Call(5000));
        return CoreTree.Nodes(tree, session.Geometry)[1];
    }

    private static NodeTarget Target(RawNode node, bool? secure = null) =>
        new()
        {
            Role = node.Role,
            Identifier = node.Identifier,
            Label = node.Label,
            Rect = node.Rect,
            Secure = secure ?? node.Secure,
        };

    private static bool Fills(Operation operation) =>
        operation is Operation.Touch or Operation.Focus or Operation.Bind or Operation.SetText;

    /// <summary>The device decides, since the focus may have moved on after the tree was read. Without it, only a tap says where a text goes.</summary>
    [Fact]
    public void A_field_under_the_keyboard_takes_a_text_only_where_the_device_finds_the_focus_in_it()
    {
        // Android calls a field that is all under the keyboard invisible.
        static (uint, string, string, int[]) Field(uint bits) =>
            (Bits.Editable | Bits.Password | bits, "android.widget.EditText", "", [0, 1000, 1080, 1100]);
        // What is on the screen, whether the device finds the focus in the field, and what goes to the device then.
        Operation[] bound = [Operation.Bind, Operation.SetText];
        var cases = new ((uint, string, string, int[])[] Fields, bool HasFocus, Operation[] Expected)[]
        {
            ([Field(Bits.Focused)], true, bound),
            ([Field(Bits.Focused | Bits.Visible)], true, bound),
            ([Field(Bits.Focused | Bits.Visible)], false, bound[..1]),
            ([Field(Bits.Focused | Bits.Enabled)], true, []),
            ([Field(0)], true, []),
            ([Field(0), Field(Bits.Focused)], true, []),
        };
        foreach (var (fields, hasFocus, expected) in cases)
        {
            var shown = WindowUnder([0, 900, 1080, 2400], 420, fields);
            var sent = new ConcurrentQueue<(Operation Operation, byte[] Arguments)>();
            using var rig = Served(
                "R58M123",
                (_, _) => false,
                (operation, arguments) =>
                {
                    var answer = operation == Operation.Tree ? shown : [];
                    if (Fills(operation))
                    {
                        sent.Enqueue((operation, arguments));
                    }

                    // `Refusal.NO_FIELD`
                    return operation == Operation.Bind && !hasFocus ? ([], (byte)3) : (answer, (byte)0);
                }
            );
            var node = FirstChild(rig.Session);
            var fill = new FillParams
            {
                Point = node.Rect.Center(),
                Target = Target(node),
                Text = "hunter2",
                Sensitive = true,
            };
            var outcome = Failed(() => rig.Session.Fill(fill, Call(expected.Length == 2 ? 5000 : 1000)));
            Assert.Equal(expected, sent.Select(entry => entry.Operation));
            Assert.Equal(expected.Length == 2, outcome is null);
            if (sent.TryPeek(out var first))
            {
                var named = new byte[13];
                BinaryPrimitives.WriteInt32BigEndian(named, 1);
                BinaryPrimitives.WriteSingleBigEndian(named.AsSpan(4), 540);
                BinaryPrimitives.WriteSingleBigEndian(named.AsSpan(8), 1050);
                named[12] = 1;
                // The view, its center, and that it is a secret.
                Assert.Equal(named, first.Arguments);
            }
        }
    }

    [Fact]
    public void A_focused_field_takes_no_text_behind_an_overlay_or_under_another_parent()
    {
        (uint, string, string, int[]) field = (
            Bits.Editable | Bits.Focused,
            "android.widget.EditText",
            "",
            [0, 1000, 1080, 1100]
        );
        (uint, string, string, int[]) overlay = (Bits.Clickable, "android.view.View", "Saving", [0, 0, 1080, 2400]);
        var covered = true;
        var sent = new ConcurrentQueue<Operation>();
        using var rig = Phone(
            (_, _) => false,
            (operation, _) =>
            {
                if (operation == Operation.Tree)
                {
                    return WindowUnder(
                        [0, 900, 1080, 2400],
                        420,
                        Volatile.Read(ref covered) ? [field, overlay] : [field]
                    );
                }

                if (Fills(operation))
                {
                    sent.Enqueue(operation);
                }

                return [];
            }
        );
        var node = FirstChild(rig.Session);
        var target = Target(node, secure: false);
        var fill = new FillParams
        {
            Point = node.Rect.Center(),
            Target = target,
            Text = "",
            Sensitive = true,
        };
        var failure = Failure(() => rig.Session.Fill(fill, Call(300)));
        Assert.Equal(
            (DriverErrorCode.ElementNotActionable, false, "test: something covers the element"),
            (failure.Code, failure.Delivered, failure.Message)
        );
        Assert.Empty(sent);

        Volatile.Write(ref covered, false);
        var elsewhere = target with { Parent = new NodeTargetParent { Role = "Form" } };
        failure = Failure(() => rig.Session.Fill(fill with { Target = elsewhere }, Call(5000)));
        Assert.Equal((DriverErrorCode.ElementNotFound, false), (failure.Code, failure.Delivered));
        Assert.Empty(sent);

        rig.Session.Fill(fill, Call(5000));
        Assert.Equal([Operation.Bind, Operation.SetText], sent);
    }

    [Fact]
    public void A_secret_for_a_password_field_stays_out_of_a_plain_one_in_its_place()
    {
        foreach (var focused in (uint[])[Bits.Focused, 0])
        {
            var sent = new ConcurrentQueue<Operation>();
            var plain = false;
            using var rig = Phone(
                (_, _) => false,
                (operation, _) =>
                {
                    if (operation == Operation.Tree)
                    {
                        var hides = Volatile.Read(ref plain) ? 0 : Bits.Password;
                        return WindowOf(
                            420,
                            (Bits.Editable | focused | hides, "android.widget.EditText", "", [0, 200, 1080, 300])
                        );
                    }

                    if (Fills(operation))
                    {
                        sent.Enqueue(operation);
                    }

                    return operation == Operation.Settle ? new Wire().Byte(1).Int(1).Bytes : [];
                }
            );
            var node = FirstChild(rig.Session);
            var fill = new FillParams
            {
                Point = node.Rect.Center(),
                Target = Target(node),
                Text = "hunter2",
                Sensitive = true,
            };
            Volatile.Write(ref plain, true);
            var failure = Failure(() => rig.Session.Fill(fill, Call(5000)));
            Assert.Equal((DriverErrorCode.ElementNotFound, false), (failure.Code, failure.Delivered));
            Assert.Empty(sent);
            Volatile.Write(ref plain, false);
            rig.Session.Fill(fill, Call(5000));
            var way = focused == 0 ? Operation.Focus : Operation.Bind;
            Assert.Equal([way, Operation.SetText], sent);
        }
    }

    [Fact]
    public void A_text_that_the_app_drops_or_takes_back_is_a_failure()
    {
        // What the field shows, the text, and what it shows then.
        ((uint, string) Before, string Text, (uint, string) After)[] kept =
        [
            ((0, ""), "5551234", (0, "555-1234")),
            ((0, ""), "123456", (0, "1234")),
            ((0, "ADA"), "ada", (0, "ADA")),
            ((0, ""), "sent\n", (0, "")),
            ((0, "old"), "", (Bits.HintShowing, "Name")),
            ((0, ""), "a password that is not said to be one", (Bits.Password, "")),
        ];
        ((uint, string) Before, string Text, (uint, string) After)[] lost =
        [
            ((0, ""), "abc", (0, "")),
            ((Bits.HintShowing, "Name"), "abc", (Bits.HintShowing, "Name")),
            ((0, "old"), "new", (0, "old")),
            ((0, "12"), "123", (0, "12")),
        ];
        var cases = kept.Select(entry => (entry, true)).Concat(lost.Select(entry => (entry, false)));
        foreach (var (((bitsBefore, shownBefore), text, (bitsAfter, shownAfter)), isKept) in cases)
        {
            var isSet = false;
            using var rig = Phone(
                (_, _) => false,
                (operation, _) =>
                {
                    if (operation == Operation.SetText)
                    {
                        Volatile.Write(ref isSet, true);
                    }

                    var (bits, shown) = Volatile.Read(ref isSet) ? (bitsAfter, shownAfter) : (bitsBefore, shownBefore);
                    return operation == Operation.Tree ? Form(bits, shown) : [];
                }
            );
            var fill = new FillParams
            {
                Point = new Point(100, 95),
                Text = text,
                Sensitive = false,
            };
            var failure = Failed(() => rig.Session.Fill(fill, Call(5000)));
            Assert.True(isKept == (failure is null), $"{text} over {shownBefore} shows as {shownAfter}");
            if (failure is not null)
            {
                Assert.Equal((DriverErrorCode.ElementNotActionable, true), (failure.Code, failure.Delivered));
                Assert.True(
                    (
                        !failure.Message.Contains(text, StringComparison.Ordinal)
                        && !failure.Message.Contains(shownBefore, StringComparison.Ordinal)
                    )
                        || shownBefore.Length == 0,
                    failure.Message
                );
            }
        }
    }

    [Fact]
    public void A_reinstall_from_something_that_is_no_file_removes_nothing()
    {
        using var rig = Printing(command =>
            command.StartsWith("package path", StringComparison.Ordinal) ? "package:/data/app/base.apk" : null
        );
        var install = new AppInstallParams
        {
            Path = Path.GetTempPath(),
            BundleId = "dev.app",
            Reinstall = true,
        };
        var failure = Failure(() => rig.Session.InstallApp(install, Call(5000)));
        Assert.Equal((DriverErrorCode.InvalidArgument, false), (failure.Code, failure.Delivered));
        Assert.DoesNotContain(Commands(rig.Adb), command =>
            command.StartsWith("package uninstall", StringComparison.Ordinal)
        );
    }

    [Fact]
    public void A_reinstall_that_removed_the_app_and_failed_is_delivered()
    {
        var apk = Path.Combine(Path.GetTempPath(), $"e2e-reinstall-{Guid.NewGuid():N}.apk");
        File.WriteAllText(apk, "apk");
        foreach (var there in (bool[])[true, false])
        {
            using var rig = Phone(
                (asked, stream) =>
                {
                    if (Words(asked) is not { } command)
                    {
                        return false;
                    }

                    string answer;
                    if (command.StartsWith("package path", StringComparison.Ordinal) && there)
                    {
                        answer = "package:/data/app/base.apk";
                    }
                    else if (command.StartsWith("package uninstall", StringComparison.Ordinal))
                    {
                        answer = "Success";
                    }
                    else if (command.StartsWith("package install", StringComparison.Ordinal))
                    {
                        ReadExact(stream, 3);
                        answer = "Failure [INSTALL_FAILED_INSUFFICIENT_STORAGE]";
                    }
                    else
                    {
                        return false;
                    }

                    Write(stream, answer);
                    return true;
                },
                (_, _) => []
            );
            var install = new AppInstallParams
            {
                Path = apk,
                BundleId = "dev.app",
                Reinstall = true,
            };
            var failure = Failure(() => rig.Session.InstallApp(install, Call(5000)));
            Assert.Contains("INSUFFICIENT_STORAGE", failure.Message, StringComparison.Ordinal);
            Assert.Equal(there, failure.Delivered);
        }

        File.Delete(apk);
    }

    [Fact]
    public void A_tap_at_a_covered_element_waits_until_it_is_uncovered()
    {
        var covered = true;
        var touches = new Counter();
        var submit = ("Submit", new[] { 0, 1000, 1080, 1100 });
        using var rig = Phone(
            (_, _) => false,
            (operation, _) =>
            {
                switch (operation)
                {
                    case Operation.Tree:
                        return Volatile.Read(ref covered)
                            ? Screen(420, submit, ("OK", [0, 900, 1080, 1200]))
                            : Screen(420, submit);
                    case Operation.Settle:
                        return new Wire().Byte(1).Int(1).Bytes;
                    case Operation.Touch:
                        touches.Next();
                        return [];
                    default:
                        return [];
                }
            }
        );
        var tree = rig.Session.Agent.Tree(null, null, false, Call(5000));
        var node = CoreTree
            .Nodes(tree, rig.Session.Geometry)
            .First(node => node.Label == "Submit" || node.Value == "Submit");
        var tap = new TapParams { Point = node.Rect.Center(), Target = Target(node, secure: false) };
        var failure = Failure(() => rig.Session.Tap(tap, Call(200)));
        Assert.Equal((DriverErrorCode.ElementNotActionable, false), (failure.Code, failure.Delivered));
        Assert.Contains("something covers the element", failure.Message, StringComparison.Ordinal);
        Assert.Equal(0, touches.Count);
        Volatile.Write(ref covered, false);
        rig.Session.Tap(tap, Call(5000));
        Assert.Equal(1, touches.Count);

        var renamed = tap.Target! with { Label = "Send" };
        var patient = Call(120_000);
        failure = Failure(() => rig.Session.Tap(tap with { Target = renamed }, patient));
        Assert.Equal((DriverErrorCode.ElementNotFound, false), (failure.Code, failure.Delivered));
        Assert.True(patient.Remaining > TimeSpan.FromSeconds(60), "the engine needs time to look for the element anew");
        Assert.Equal(1, touches.Count);
    }

    /// <summary>An app that came up goes on drawing frames nobody can tell apart, and so does one that is about to show another screen.</summary>
    [Fact]
    public void Frames_that_look_the_same_hold_a_tap_only_until_the_last_change_showed()
    {
        var waits = new Counter();
        using var rig = Phone(
            (_, _) => false,
            (operation, _) =>
            {
                switch (operation)
                {
                    case Operation.Tree:
                        var tree = Screen(420, ("Submit", [0, 1000, 1080, 1100]));
                        BinaryPrimitives.WriteInt32BigEndian(tree.AsSpan(16), 0);
                        BinaryPrimitives.WriteInt32BigEndian(tree.AsSpan(20), 900);
                        return tree;
                    case Operation.Settle:
                        waits.Next();
                        return new Wire().Byte(1).Int(1).Bytes;
                    default:
                        return [];
                }
            }
        );
        var tree = rig.Session.Agent.Tree(null, null, false, Call(5000));
        var node = CoreTree.Nodes(tree, rig.Session.Geometry).First(node => node.Label == "Submit");
        var tap = new TapParams { Point = node.Rect.Center(), Target = Target(node, secure: false) };
        rig.Session.ChangedAt = CoreCall.Now - TimeSpan.FromSeconds(60);
        rig.Session.Tap(tap, Call(5000));
        // The change showed, and nothing moved since.
        Assert.Equal(0, waits.Count);
        rig.Session.Tap(tap, Call(5000));
        // What the first tap leads to did not show yet.
        Assert.Equal(1, waits.Count);
    }

    [Fact]
    public void A_point_after_a_fold_is_measured_on_the_display_that_came_on()
    {
        var seen = new ConcurrentQueue<(Operation Operation, byte[] Arguments)>();
        using var rig = Phone(
            (_, _) => false,
            (operation, arguments) =>
            {
                seen.Enqueue((operation, arguments));
                return operation == Operation.Tree ? Screen(320) : [];
            }
        );
        var tap = new TapParams { Point = new Point(100, 200) };
        rig.Session.Tap(tap, Call(5000));
        rig.Session.DisplaySwitched = true;
        rig.Session.Tap(tap, Call(5000));
        rig.Session.Tap(tap, Call(5000));
        var touches = seen.Where(entry => entry.Operation == Operation.Touch)
            .Select(entry =>
                (
                    BinaryPrimitives.ReadSingleBigEndian(entry.Arguments),
                    BinaryPrimitives.ReadSingleBigEndian(entry.Arguments.AsSpan(4))
                )
            );
        Assert.Equal([(262.5f, 525f), (200f, 400f), (200f, 400f)], touches);
        // One look at the new display does.
        Assert.Single(seen, entry => entry.Operation == Operation.Tree);
    }

    [Fact]
    public void Only_the_first_slice_of_a_wait_starts_to_look_anew()
    {
        var anew = new ConcurrentQueue<byte>();
        using var rig = Phone(
            (_, _) => false,
            (_, arguments) =>
            {
                anew.Enqueue(arguments[^1]);
                return new Wire().Byte(anew.Count % 3 == 0 ? (byte)1 : (byte)0).Int(1).Bytes;
            }
        );
        var parameters = new SettleParams { QuietMs = 100, TimeoutMs = 60_000 };
        for (var time = 0; time < 2; time++)
        {
            Assert.Equal(3u, rig.Session.Settle(parameters, Call(5000)).Frames);
        }

        Assert.Equal(new byte[] { 1, 0, 0, 1, 0, 0 }, anew);
    }

    private static PermissionParams Permit(Permission permission, PermissionState state) =>
        new()
        {
            BundleId = "dev.app",
            Permission = permission,
            State = state,
        };

    [Fact]
    public void A_denied_permission_is_denied_for_good_and_a_reset_one_may_be_asked_for()
    {
        using var rig = Phone(
            (_, _) => false,
            (operation, _) =>
                operation == Operation.Permissions ? new Wire().Int(1).Text("android.permission.CAMERA").Bytes : []
        );
        string Flags(PermissionState state)
        {
            rig.Session.SetPermission(Permit(Permission.Camera, state), Call(5000));
            return Commands(rig.Adb)[^1];
        }

        Assert.Equal(
            "package set-permission-flags --user 0 dev.app android.permission.CAMERA user-set user-fixed",
            Flags(PermissionState.Deny)
        );
        Assert.Equal(
            "package clear-permission-flags --user 0 dev.app android.permission.CAMERA user-set user-fixed",
            Flags(PermissionState.Reset)
        );
        Assert.Equal("package grant --user 0 dev.app android.permission.CAMERA", Flags(PermissionState.Grant));
    }

    /// <summary>Android 11 leaves an already revoked permission as it is, so another revoke would not make it ask again.</summary>
    [Fact]
    public void An_older_android_resets_no_permission_that_was_denied_for_good()
    {
        var declared = new Wire()
            .Int(2)
            .Text("android.permission.CAMERA")
            .Text("android.permission.RECORD_AUDIO")
            .Bytes;
        using var rig = Phone(
            (asked, stream) =>
            {
                var dump =
                    "Packages:\n  Package [dev.app] (1a2b3c):\n    User 0: installed=true\n      runtime permissions:\n        "
                    + "android.permission.CAMERA: granted=true, flags=[ USER_SET|USER_SENSITIVE_WHEN_GRANTED]\n        "
                    + "android.permission.RECORD_AUDIO: granted=false, flags=[ USER_SET|USER_FIXED|USER_SENSITIVE_WHEN_GRANTED]\n    "
                    + "User 10: installed=true\n      runtime permissions:\n        android.permission.CAMERA: granted=false, flags=[ USER_FIXED]\n";
                if (!asked.Contains("dumpsys package 'dev.app'", StringComparison.Ordinal))
                {
                    return false;
                }

                Write(stream, (byte[])[.. Packet(1, Encoding.UTF8.GetBytes(dump)), .. Packet(3, [0])]);
                return true;
            },
            (operation, _) => operation == Operation.Permissions ? declared : []
        );
        rig.Session.Hello = rig.Session.Hello with { Sdk = 30 };
        (DriverErrorCode, bool)? Reset(Permission permission)
        {
            var failure = Failed(() =>
                rig.Session.SetPermission(Permit(permission, PermissionState.Reset), Call(5000))
            );
            return failure is null ? null : (failure.Code, failure.Delivered);
        }

        (DriverErrorCode, bool)? refused = (DriverErrorCode.UnsupportedCapability, false);
        Assert.Equal([refused, refused], new[] { Reset(Permission.Microphone), Reset(Permission.All) });
        // All of it is refused before anything changes.
        Assert.DoesNotContain(Commands(rig.Adb), command =>
            command.StartsWith("package revoke", StringComparison.Ordinal)
        );
        Assert.Null(Reset(Permission.Camera));
        Assert.Equal("package revoke --user 0 dev.app android.permission.CAMERA", Commands(rig.Adb)[^1]);
    }

    [Fact]
    public void What_a_device_cannot_do_is_a_failure_and_no_silent_success()
    {
        using var rig = Phone(
            (_, _) => false,
            (_, _) => new Wire().Int(1).Text("android.permission.POST_NOTIFICATIONS").Bytes
        );
        rig.Session.Hello = rig.Session.Hello with { Sdk = 32 };
        var before = Commands(rig.Adb).Count;
        Action[] refused =
        [
            () => rig.Session.SetPermission(Permit(Permission.Notifications, PermissionState.Deny), Call(5000)),
            () =>
                rig.Session.Biometric(
                    new BiometricParams { Sensor = BiometricSensor.Fingerprint, Result = BiometricMatch.Match },
                    Call(5000)
                ),
        ];
        Assert.Equal(
            [DriverErrorCode.UnsupportedCapability, DriverErrorCode.UnsupportedCapability],
            refused.Select(act => Failure(act).Code)
        );
        rig.Session.SetPermission(Permit(Permission.All, PermissionState.Deny), Call(5000));
        // The permission of a later Android is none here.
        Assert.Equal(before, Commands(rig.Adb).Count);
    }

    /// <summary>Each command from the version on that has it, in AOSP's own sources of its shell commands.</summary>
    [Fact]
    public void An_older_android_gets_only_commands_it_has()
    {
        const string Flags = "permission-flags";
        static string? Location(uint sdk, string command) =>
            (sdk, command) switch
            {
                (>= 31, "location is-location-enabled") => "false\n",
                (_, "location is-location-enabled") => "Unknown command: is-location-enabled",
                (29 or 30, "settings get secure location_mode") => "0",
                (28, "settings get secure location_providers_allowed") => "\n",
                (30, "window user-rotation lock 0") => "Unknown command: user-rotation",
                _ => null,
            };
        (uint Sdk, string TurnsOn, string Turns)[] versions =
        [
            (28, "settings put secure location_providers_allowed +gps,+network", "settings put system user_rotation 0"),
            (29, "settings put secure location_mode 3", "settings put system user_rotation 0"),
            (30, "location set-location-enabled true", "window set-user-rotation lock 0"),
            (31, "location set-location-enabled true", "window user-rotation lock 0"),
            (32, "location set-location-enabled true", "window user-rotation lock 0"),
        ];
        foreach (var (sdk, turnsOn, turns) in versions)
        {
            var (serial, console) = Foldable();
            using var listening = console;
            using var rig = Device(
                serial,
                (asked, stream) =>
                {
                    if (asked.Contains("dumpsys package 'dev.app'", StringComparison.Ordinal))
                    {
                        Write(
                            stream,
                            (byte[])[.. Packet(1, "Packages:\n  Package [dev.app] (1a2b3c):\n"u8), .. Packet(3, [0])]
                        );
                        return true;
                    }

                    if (Words(asked) is not { } words || Location(sdk, words) is not { } text)
                    {
                        return false;
                    }

                    Write(stream, text);
                    return true;
                },
                (operation, _) =>
                    operation switch
                    {
                        Operation.Permissions => new Wire().Int(1).Text("android.permission.CAMERA").Bytes,
                        Operation.Tree => Screen(420),
                        _ => [],
                    }
            );
            rig.Session.Hello = rig.Session.Hello with { Sdk = sdk };
            foreach (var state in (PermissionState[])[PermissionState.Deny, PermissionState.Reset])
            {
                rig.Session.SetPermission(Permit(Permission.Camera, state), Call(5000));
            }

            rig.Session.SetLocation(new LocationParams { Latitude = 1.0, Longitude = 2.0 }, Call(5000));
            rig.Session.SetOrientation(Orientation.Portrait, Call(5000));
            var commands = Commands(rig.Adb);
            Assert.DoesNotContain(commands, command => command.Contains(Flags, StringComparison.Ordinal));
            Assert.Contains(turnsOn, commands);
            Assert.Contains(turns, commands);
        }
    }

    [Fact]
    public void A_place_that_could_not_be_set_up_leaves_the_phone_as_it_was()
    {
        (string Mode, string SetBack, string Enabled)[] cases =
        [
            ("No operations.\nDefault mode: deny\n", "default", "true\n"),
            ("Uid mode: MOCK_LOCATION: deny\nMOCK_LOCATION: allow; time=+1m2s ago\n", "allow", "false\n"),
        ];
        foreach (var (mode, setBack, enabled) in cases)
        {
            using var rig = Printing(command =>
                command switch
                {
                    "location is-location-enabled" => enabled,
                    "appops get com.android.shell android:mock_location" => mode,
                    "location providers add-test-provider network" => "Exception: no provider",
                    _ => null,
                }
            );
            Assert.True(Failure(() => rig.Session.PlaceByProvider(1.0, 2.0, Call(5000))).Delivered);
            var commands = Commands(rig.Adb);
            var takenBack = commands.FindIndex(command =>
                command.StartsWith("location providers remove-test-provider", StringComparison.Ordinal)
            );
            List<string> expected =
            [
                "location providers remove-test-provider gps",
                "location providers remove-test-provider network",
                $"appops set com.android.shell android:mock_location {setBack}",
            ];
            if (enabled == "false\n")
            {
                expected.Add("location set-location-enabled false");
            }

            Assert.Equal(expected, commands[takenBack..]);
            var (allowed, providers) = rig.Session.StandIn.Left();
            Assert.False(allowed);
            Assert.Empty(providers);
        }
    }

    [Fact]
    public void A_part_of_a_place_that_stays_is_taken_back_the_next_time()
    {
        var stuck = true;
        using var rig = Printing(command =>
            command switch
            {
                "location is-location-enabled" => "false\n",
                "location providers add-test-provider network" => "Exception: no provider",
                "location providers remove-test-provider gps"
                or "location set-location-enabled false" when Volatile.Read(ref stuck) => "Exception: busy",
                _ => null,
            }
        );
        Failure(() => rig.Session.PlaceByProvider(1.0, 2.0, Call(5000)));
        var (allowed, providers) = rig.Session.StandIn.Left();
        Assert.False(allowed);
        // The rest is taken back all the same.
        Assert.Equal(["gps"], providers);
        Volatile.Write(ref stuck, false);
        var before = Commands(rig.Adb).Count;
        rig.Session.Close(Call(5000));
        Assert.Equal(
            ["location providers remove-test-provider gps", "location set-location-enabled false"],
            Commands(rig.Adb)[before..]
        );
    }

    /// <summary>Its GPS drops a place that comes before it runs.</summary>
    [Fact]
    public void A_place_is_sent_again_when_location_was_off_until_then()
    {
        var (console, serial, heard) = EmulatorConsole(_ => "OK");
        using var listening = console;
        var on = true;
        using var rig = Device(
            serial,
            (asked, stream) =>
            {
                var command = Words(asked);
                string answer;
                if (command == "location is-location-enabled")
                {
                    answer = Volatile.Read(ref on) ? "true" : "false";
                }
                else if (command?.StartsWith("location set-location-enabled", StringComparison.Ordinal) == true)
                {
                    Volatile.Write(ref on, command.EndsWith("true", StringComparison.Ordinal));
                    answer = "";
                }
                else
                {
                    return false;
                }

                Write(stream, answer);
                return true;
            },
            (_, _) => []
        );
        List<(string Line, TimeSpan At)> Fixes()
        {
            rig.Session.SetLocation(new LocationParams { Latitude = 1.0, Longitude = 2.0 }, Call(5000));
            var sent = new List<(string, TimeSpan)>();
            while (heard.TryDequeue(out var line))
            {
                sent.Add(line);
            }

            return sent;
        }

        // Its GPS ran all along.
        Assert.Equal(["geo fix 2 1"], Fixes().Select(entry => entry.Line));
        Volatile.Write(ref on, false);
        var again = Fixes();
        Assert.Equal(["geo fix 2 1", "geo fix 2 1"], again.Select(entry => entry.Line));
        Assert.True(again[1].At - again[0].At >= TimeSpan.FromMilliseconds(200));
        Assert.True(Volatile.Read(ref on));
        rig.Session.ClearLocation(Call(5000));
        Assert.False(Volatile.Read(ref on));
    }

    [Fact]
    public void The_locale_is_put_back_with_every_language_the_device_had()
    {
        var languages = "en-US,pl-PL";
        var ignored = false;
        using var rig = Phone(
            (_, _) => false,
            (operation, arguments) =>
            {
                if (operation == Operation.WriteLocale)
                {
                    var wanted = Encoding.UTF8.GetString(arguments);
                    // A device that takes only what it had.
                    Volatile.Write(
                        ref languages,
                        Volatile.Read(ref ignored) && wanted != "en-US,pl-PL" ? "de-DE" : wanted
                    );
                    return [];
                }

                return new Wire().Text(Volatile.Read(ref languages)).Bytes;
            }
        );
        var previous = rig.Session.SetLocale("fr-FR", Call(5000)).Previous;
        Assert.Equal(("en-US,pl-PL", "fr-FR"), (previous, Volatile.Read(ref languages)));
        rig.Session.SetLocale(previous, Call(5000));
        Assert.Equal("en-US,pl-PL", Volatile.Read(ref languages));
        // Its first language is that already, and the others are no reason to touch it.
        rig.Session.SetLocale("en-US", Call(5000));
        Assert.Equal("en-US,pl-PL", Volatile.Read(ref languages));
        Volatile.Write(ref ignored, true);
        Assert.True(Failure(() => rig.Session.SetLocale("fr-FR", Call(300))).Delivered);
        // A change that did not show is taken back.
        Assert.Equal("en-US,pl-PL", Volatile.Read(ref languages));
    }

    [Fact]
    public void A_lost_locale_write_reply_still_restores_all_languages_on_close()
    {
        var languages = "en-US,pl-PL";
        var writes = new Counter();
        using var adb = new FakeAdb(
            (asked, stream) =>
            {
                if (asked.Contains("app_process", StringComparison.Ordinal))
                {
                    AgentTests.HostUntilClosed(stream);
                }
                else if (asked.StartsWith("localabstract:", StringComparison.Ordinal))
                {
                    while (AgentTests.Request(stream) is var (id, operation, arguments))
                    {
                        if (operation == Operation.Hello)
                        {
                            AgentTests.Answer(stream, id, 0, false, AgentTests.Hello());
                        }
                        else if (operation == Operation.ReadLocale)
                        {
                            var body = new Wire().Text(Volatile.Read(ref languages)).Bytes;
                            AgentTests.Answer(stream, id, 0, false, body);
                        }
                        else if (operation == Operation.WriteLocale)
                        {
                            var wanted = Encoding.UTF8.GetString(arguments);
                            var seen = writes.Next();
                            if (seen == 0)
                            {
                                // First write applies fr-FR then drops the link before answering.
                                Volatile.Write(ref languages, wanted);
                                return;
                            }

                            if (seen == 1)
                            {
                                // Immediate rollback also fails so close() must finish the restore.
                                AgentTests.Answer(stream, id, 1, false, "busy"u8);
                                continue;
                            }

                            Volatile.Write(ref languages, wanted);
                            AgentTests.Answer(stream, id, 0, false, []);
                        }
                        else
                        {
                            AgentTests.Answer(stream, id, 0, false, []);
                        }
                    }
                }
                else if (asked == "sync:")
                {
                    AgentTests.TakePush(stream);
                }
                else if (asked.StartsWith("shell", StringComparison.Ordinal))
                {
                    Write(stream, Packet(3, [0]));
                }
            }
        );
        using var session = AndroidSession.Open(adb.Server, Config("R58M123"), Call(5000));
        var failure = Failure(() => session.SetLocale("fr-FR", Call(5000)));
        Assert.True(failure.Delivered);
        Assert.Contains("restoring the previous locale also failed", failure.Hint!, StringComparison.Ordinal);
        Assert.Equal("fr-FR", Volatile.Read(ref languages));
        session.Close(Call(5000));
        Assert.Equal("en-US,pl-PL", Volatile.Read(ref languages));
    }

    /// <summary>What a phone's radios are, and what its Wi-Fi does by itself.</summary>
    private sealed class Radios
    {
        public volatile bool Airplane;
        public volatile bool WifiOff;

        /// <summary>Wi-Fi is on in airplane mode, since the user once turned it on there.</summary>
        public bool KeepsWifi { get; init; }

        /// <summary>How many times Wi-Fi still says that it is on after airplane mode came on.</summary>
        public int Lags;

        /// <summary>What Wi-Fi answers in place of its status.</summary>
        public string? Broken { get; init; }
    }

    private static (Radios State, Rig Rig) WithRadios(Radios state)
    {
        var rig = Printing(command =>
        {
            switch (command)
            {
                case "connectivity airplane-mode enable":
                    state.Airplane = true;
                    return "";
                case "connectivity airplane-mode disable":
                    state.Airplane = false;
                    return "";
                case "settings get global airplane_mode_on":
                    return state.Airplane ? "1" : "0";
                case "wifi set-wifi-enabled enabled":
                    state.WifiOff = false;
                    return "";
                case "wifi set-wifi-enabled disabled":
                    state.WifiOff = true;
                    return "";
                case "wifi status" when state.Broken is not null:
                    return state.Broken;
                case "wifi status":
                    var follows = false;
                    if (state.Airplane && !state.KeepsWifi)
                    {
                        if (state.Lags > 0)
                        {
                            Interlocked.Decrement(ref state.Lags);
                        }
                        else
                        {
                            follows = true;
                        }
                    }

                    return follows || state.WifiOff ? "Wifi is disabled" : "Wifi is enabled";
                default:
                    return null;
            }
        });
        return (state, rig);
    }

    private static List<string> WifiSwitches(FakeAdb adb) =>
        Commands(adb)
            .Where(command => command.StartsWith("wifi set-wifi-enabled ", StringComparison.Ordinal))
            .Select(command => command["wifi set-wifi-enabled ".Length..])
            .ToList();

    [Fact]
    public void Airplane_mode_leaves_wifi_to_android_when_it_follows_a_moment_later()
    {
        var (_, rig) = WithRadios(new Radios { Lags = 1 });
        using (rig)
        {
            rig.Session.SetAirplaneMode(true, Call(20_000));
            rig.Session.SetAirplaneMode(false, Call(20_000));
            rig.Session.Dispose();
            Assert.Contains("settings put secure wifi_apm_state 0", Commands(rig.Adb));
            Assert.Empty(WifiSwitches(rig.Adb));
        }
    }

    [Fact]
    public void Wifi_that_airplane_mode_left_on_is_cut_and_comes_back_afterwards()
    {
        static (Radios State, Rig Rig) Kept() => WithRadios(new Radios { KeepsWifi = true });
        var (state, rig) = Kept();
        using (rig)
        {
            rig.Session.SetAirplaneMode(true, Call(20_000));
            Assert.True(state.WifiOff);
            rig.Session.SetAirplaneMode(false, Call(20_000));
            rig.Session.Dispose();
            Assert.Equal(["disabled", "enabled"], WifiSwitches(rig.Adb));
        }

        // A session that ends in airplane mode does not leave it off either.
        var (_, ended) = Kept();
        using (ended)
        {
            ended.Session.SetAirplaneMode(true, Call(20_000));
            ended.Session.Dispose();
            Assert.Equal(["disabled", "enabled"], WifiSwitches(ended.Adb));
        }

        // The test's own choice stands.
        var (chosen, own) = Kept();
        using (own)
        {
            own.Session.SetAirplaneMode(true, Call(20_000));
            own.Session.SetWifi(false, Call(20_000));
            own.Session.SetAirplaneMode(false, Call(20_000));
            own.Session.Dispose();
            Assert.True(chosen.WifiOff);
        }
    }

    [Fact]
    public void Airplane_mode_fails_as_delivered_when_wifi_does_not_say_whether_it_is_off()
    {
        foreach (var broken in (string[])["", "Exception occurred while executing 'status'"])
        {
            var (state, rig) = WithRadios(new Radios { Broken = broken });
            using (rig)
            {
                var failure = Failure(() => rig.Session.SetAirplaneMode(true, Call(20_000)));
                Assert.Equal((DriverErrorCode.EngineFailure, true), (failure.Code, failure.Delivered));
                Assert.True(state.Airplane);
                Assert.Empty(WifiSwitches(rig.Adb));
            }
        }
    }

    private static VideoStartParams Video(string name, bool showTouches) =>
        new()
        {
            Path = Path.Combine(Path.GetTempPath(), $"e2e-video-{name}-{Guid.NewGuid():N}.mp4"),
            ShowTouches = showTouches,
        };

    private sealed class Interrupted
    {
        public volatile bool Value;
    }

    /// <summary>
    /// A recorder that ends at once when it is interrupted, with a word of it or not, and whose file is sent as
    /// <paramref name="sends"/> says: nothing is a lost connection.
    /// </summary>
    private static bool Recorder(
        string asked,
        Socket stream,
        Interrupted interrupted,
        byte[] lastWord,
        Func<byte[]> sends
    )
    {
        if (asked.Contains("exec screenrecord", StringComparison.Ordinal))
        {
            ReadExact(stream, 5);
            interrupted.Value = false;
            Write(stream, Packet(1, "e2e-pid=42:180\n"u8));
            SpinWait.SpinUntil(() => interrupted.Value, TimeSpan.FromSeconds(30));
            Write(stream, lastWord);
            return true;
        }

        if (asked.Contains("kill -INT 42", StringComparison.Ordinal))
        {
            interrupted.Value = true;
            return false;
        }

        if (asked != "sync:")
        {
            return false;
        }

        var kind = new byte[4];
        while (true)
        {
            var peeked = stream.Receive(kind, SocketFlags.Peek, out var error);
            if (error != SocketError.Success || peeked == 0 || (peeked == 4 && kind.AsSpan().SequenceEqual("SEND"u8)))
            {
                return false;
            }

            if (peeked == 4)
            {
                break;
            }

            Thread.Yield();
        }

        while (true)
        {
            var header = ReadExact(stream, 8);
            // Zeros are what a connection that ended reads as.
            if (!header.AsSpan().ContainsAnyExcept((byte)0))
            {
                return true;
            }

            var path = ReadExact(stream, (int)BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4)));
            // Another machine's recording is not this one's.
            if (Encoding.UTF8.GetString(path) != "/data/local/tmp/e2e-video-42.mp4")
            {
                return true;
            }

            byte[] answer;
            if (header.AsSpan(0, 4).SequenceEqual("STAT"u8))
            {
                answer = new byte[16];
                "STAT"u8.CopyTo(answer);
                BinaryPrimitives.WriteUInt32LittleEndian(answer.AsSpan(4), 0x81a4);
                BinaryPrimitives.WriteUInt32LittleEndian(answer.AsSpan(8), 5);
            }
            else
            {
                answer = sends();
            }

            Write(stream, answer);
            if (answer.Length == 0)
            {
                return true;
            }
        }
    }

    [Fact]
    public void A_recording_that_is_lost_fails_once_and_the_next_one_starts()
    {
        (byte[] LastWord, string Reason)[] cases = [(Packet(3, [0]), "no index"), ([], "ADB closed the connection")];
        foreach (var (lastWord, reason) in cases)
        {
            var interrupted = new Interrupted();
            using var rig = Phone(
                (asked, stream) =>
                {
                    if (Words(asked) == "settings get system show_touches")
                    {
                        Write(stream, "0");
                        return true;
                    }

                    return Recorder(asked, stream, interrupted, lastWord, () =>
                        [.. "DATA\u0008\0\0\0\0\0\0\u0008ftypDONE\0\0\0\0"u8]
                    );
                },
                (_, _) => []
            );
            var parameters = Video("lost", true);
            rig.Session.StartVideo(parameters, Call(5000));
            var failure = Failure(() => rig.Session.StopVideo(Call(5000)));
            Assert.Contains(reason, failure.Message, StringComparison.Ordinal);
            // The recording is gone.
            Assert.Equal((true, false), (failure.Delivered, failure.Retryable));
            Assert.Equal("settings put system show_touches 0", Commands(rig.Adb)[^1]);
            // It is over.
            Assert.Equal(DriverErrorCode.InvalidArgument, Failure(() => rig.Session.StopVideo(Call(5000))).Code);
            rig.Session.StartVideo(parameters, Call(5000));
            rig.Session.Dispose();
            File.Delete(parameters.Path);
        }
    }

    private static byte[] Movie()
    {
        static byte[] Word(uint value)
        {
            var bytes = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
            return bytes;
        }

        return [.. Word(36), .. "moov"u8, .. Word(28), .. "mvhd"u8, .. new byte[12], .. Word(1000), .. Word(2500)];
    }

    private static byte[] Sent(byte[] file)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(length, (uint)file.Length);
        return [.. "DATA"u8, .. length, .. file, .. "DONE\0\0\0\0"u8];
    }

    [Fact]
    public void A_recording_that_android_cut_off_is_a_failure()
    {
        var whole = Sent(Movie());
        foreach (var (limit, isWhole) in new[] { ("180", false), ("0", true) })
        {
            var interrupted = new Interrupted { Value = true };
            using var rig = Phone(
                (asked, stream) =>
                {
                    if (asked.Contains("exec screenrecord", StringComparison.Ordinal))
                    {
                        ReadExact(stream, 5);
                        Write(
                            stream,
                            (byte[])[.. Packet(1, Encoding.UTF8.GetBytes($"e2e-pid=42:{limit}\n")), .. Packet(3, [0])]
                        );
                        return true;
                    }

                    return Recorder(asked, stream, interrupted, [], () => whole);
                },
                (_, _) => []
            );
            var parameters = Video($"limit-{limit}", false);
            rig.Session.StartVideo(parameters, Call(5000));
            VideoStopResult? stopped = null;
            var failure = Failed(() => stopped = rig.Session.StopVideo(Call(5000)));
            Assert.Equal(isWhole ? 2500.0 : (double?)null, stopped?.DurationMs);
            if (failure is not null)
            {
                Assert.True(failure.Delivered);
                Assert.Contains("3 minutes", failure.Message, StringComparison.Ordinal);
            }

            // Its process id may be another's by now.
            Assert.DoesNotContain(rig.Adb.Services(), service => service.Contains("kill", StringComparison.Ordinal));
            File.Delete(parameters.Path);
        }
    }

    [Fact]
    public void A_recording_whose_transfer_failed_is_brought_here_by_the_next_stop()
    {
        var interrupted = new Interrupted();
        var transfers = new Counter();
        var whole = Sent(Movie());
        using var rig = Phone(
            (asked, stream) =>
                Recorder(asked, stream, interrupted, Packet(3, [0]), () => transfers.Next() == 0 ? [] : whole),
            (_, _) => []
        );
        var parameters = Video("transfer", false);
        rig.Session.StartVideo(parameters, Call(5000));
        var failure = Failure(() => rig.Session.StopVideo(Call(5000)));
        Assert.Equal((false, true), (failure.Delivered, failure.Retryable));
        Assert.Equal(2500.0, rig.Session.StopVideo(Call(5000)).DurationMs);
        Assert.EndsWith("rm -f /data/local/tmp/e2e-video-42.mp4", rig.Adb.Services()[^1], StringComparison.Ordinal);
        File.Delete(parameters.Path);
    }

    [FactUnix]
    public void The_touch_setting_comes_back_although_the_answer_to_its_change_was_lost()
    {
        var failures = new Counter();
        using var rig = Phone(
            (asked, stream) =>
            {
                switch (Words(asked))
                {
                    case "settings get system show_touches":
                        Write(stream, "null");
                        return true;
                    case "settings put system show_touches 1":
                        Reset(stream);
                        return true;
                    // The first try to put it back fails too.
                    case "settings delete system show_touches" when failures.Next() == 0:
                        Reset(stream);
                        return true;
                    default:
                        return false;
                }
            },
            (_, _) => []
        );
        Assert.True(Failure(() => rig.Session.StartVideo(Video("touches", true), Call(5000))).Delivered);
        rig.Session.Dispose();
        // The end of the session tries again.
        Assert.Equal(2, Commands(rig.Adb).Count(command => command == "settings delete system show_touches"));
    }

    [FactUnix]
    public void The_demo_setting_comes_back_although_the_answer_to_its_change_was_lost()
    {
        using var rig = Phone(
            (asked, stream) =>
            {
                switch (Words(asked))
                {
                    case "settings get global sysui_demo_allowed":
                        Write(stream, "null");
                        return true;
                    case "settings put global sysui_demo_allowed 1":
                        Reset(stream);
                        return true;
                    default:
                        return false;
                }
            },
            (_, _) => []
        );
        var parameters = new ScreenshotParams { Format = ImageFormat.Png, NormalizeStatusBar = true };
        Failure(() => rig.Session.Screenshot(parameters, Call(5000)));
        Assert.Equal("settings delete global sysui_demo_allowed", Commands(rig.Adb)[^1]);
    }

    /// <summary>Android stays with the app for a while after the home key, and the launcher is what is left once the app was closed.</summary>
    [Fact]
    public void Home_waits_for_the_launcher_which_is_in_front_only_while_an_app_is_open()
    {
        var looks = new Counter();
        using var rig = Phone(
            (asked, stream) =>
            {
                if (Words(asked)?.StartsWith("package resolve-activity", StringComparison.Ordinal) != true)
                {
                    return false;
                }

                Write(stream, "dev.app/.Main");
                return true;
            },
            (operation, _) =>
            {
                if (operation != Operation.Foreground)
                {
                    return [];
                }

                return looks.Next() < 3 ? Front("dev.app", 7, false) : Front("dev.launcher", 7, true);
            }
        );
        Assert.Equal(7u, rig.Session.OpenApp(Relaunch(), Call(5000)).Pid);
        rig.Session.Home(Call(5000));
        Assert.Equal("dev.launcher", rig.Session.ForegroundApp(Call(5000))?.BundleId);
        rig.Session.CloseApp("dev.app", Call(5000));
        Assert.Null(rig.Session.ForegroundApp(Call(5000)));
    }

    [Fact]
    public void A_keyboard_on_its_way_in_is_waited_for_and_closed()
    {
        foreach (var requested in (bool[])[true, false])
        {
            var (looks, keys) = (new Counter(), new Counter());
            using var rig = Phone(
                (asked, stream) =>
                {
                    if (!asked.Contains("dumpsys input_method", StringComparison.Ordinal))
                    {
                        return false;
                    }

                    Write(
                        stream,
                        requested ? (byte[])[.. Packet(1, "mInputShown=true\n"u8), .. Packet(3, [0])] : Packet(3, [1])
                    );
                    return true;
                },
                (operation, _) =>
                {
                    switch (operation)
                    {
                        case Operation.Keyboard:
                            var up = looks.Next() >= 2 && keys.Count == 0;
                            return [up ? (byte)1 : (byte)0];
                        case Operation.Key:
                            keys.Next();
                            return [];
                        default:
                            return [];
                    }
                }
            );
            rig.Session.DismissKeyboard(Call(5000));
            // Going back with no keyboard would leave the screen.
            Assert.Equal(requested ? 1 : 0, keys.Count);
        }
    }
}
