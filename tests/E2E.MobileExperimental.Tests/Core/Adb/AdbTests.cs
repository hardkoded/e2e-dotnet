// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.Android;
using static E2E.MobileExperimental.Tests.Core.Adb.FakeAdb;
using CoreAdb = E2E.MobileExperimental.Core.Android.Adb;
using CoreCall = E2E.MobileExperimental.Core.Call;
using Socket = System.Net.Sockets.Socket;

namespace E2E.MobileExperimental.Tests.Core.Adb;

/// <summary>Upstream's <c>android/adb/tests.rs</c>.</summary>
public sealed class AdbTests
{
    [Fact]
    public void The_device_list_keeps_devices_that_cannot_be_used()
    {
        const string List =
            "emulator-5554          device product:sdk_gphone64 model:sdk_gphone64_arm64 device:emu64a transport_id:2\n"
            + "R58M123                unauthorized usb:1-1 transport_id:3\n"
            + "10.0.0.2:5555          offline\n"
            + "8XV7N18\tno permissions (missing udev rules?); see [http://developer.android.com/tools/device.html]\n";
        var listed = CoreAdb.ParseDevices(List);
        var read = listed.Select(device => (device.Serial, device.State, device.Model, device.IsReady()));
        Assert.Equal(
            [
                ("emulator-5554", "device", "sdk gphone64 arm64", true),
                ("R58M123", "unauthorized", null, false),
                ("10.0.0.2:5555", "offline", null, false),
                ("8XV7N18", "no", null, false),
            ],
            read
        );
    }

    [Fact]
    public void Only_an_address_nobody_chose_may_have_a_server_started()
    {
        static (string, bool, bool) Choose(string? host, ushort? port, string? envHost, string? envPort)
        {
            var server = Server.Choose(host, port, null, envHost, envPort);
            return (server.Address(), server.MayStart, server.IsLocal());
        }

        Assert.Equal(("127.0.0.1:5037", true, true), Choose(null, null, null, null));
        Assert.Equal(("10.1.2.3:6000", false, false), Choose("10.1.2.3", 6000, "other", "7000"));
        Assert.Equal(("sandbox.example:7000", false, false), Choose(null, null, "sandbox.example", "7000"));
        Assert.Equal(("127.0.0.1:5037", false, true), Choose("127.0.0.1", null, null, null));
        Assert.Equal(("127.0.0.1:5038", false, true), Choose(null, 5038, null, null));
    }

    [Fact]
    public void The_socket_of_adb_goes_before_its_other_variables_and_after_a_named_server()
    {
        static (string, bool) Choose(string? host, ushort? port, string socket)
        {
            var server = Server.Choose(host, port, socket, "other", "7000");
            return (server.Address(), server.MayStart);
        }

        Assert.Equal(("sandbox.example:6000", false), Choose(null, null, "tcp:sandbox.example:6000"));
        Assert.Equal(("::1:6000", false), Choose(null, null, "tcp:[::1]:6000"));
        Assert.Equal(("127.0.0.1:6000", false), Choose(null, null, "tcp:6000"));
        Assert.Equal(("127.0.0.1:5037", true), Choose(null, null, "tcp:5037"));
        Assert.Equal(("10.1.2.3:7000", false), Choose("10.1.2.3", null, "tcp:6000"));
        Assert.Equal(("other:5038", false), Choose(null, 5038, "tcp:6000"));
        foreach (var spec in new[] { "localfilesystem:/tmp/adb.sock", "tcp:sandbox.example" })
        {
            var (address, mayStart) = Choose(null, null, spec);
            // The usual server is not the one that was asked for.
            Assert.StartsWith(spec, address, StringComparison.Ordinal);
            Assert.False(mayStart, address);
        }
    }

    [Fact]
    public void A_server_is_claimed_by_where_it_is_and_not_by_what_named_it()
    {
        static List<string> Qualifiers(string? host, ushort? port, string? envHost, string? envPort) =>
            Server.Choose(host, port, null, envHost, envPort).Qualifiers();
        (string?, ushort?)[] usual =
        [
            (null, null),
            ("localhost", null),
            ("LOCALHOST", 5037),
            ("127.0.0.1", null),
            ("::1", null),
        ];
        foreach (var (host, port) in usual)
        {
            Assert.Empty(Qualifiers(host, port, null, null));
            Assert.Empty(Qualifiers(null, null, host, port is null ? null : "5037"));
        }

        // The same one, once through the environment and once by its name.
        Assert.Equal(["sandbox.example", "7000"], Qualifiers(null, null, "Sandbox.example", "7000"));
        Assert.Equal(["sandbox.example", "7000"], Qualifiers("sandbox.example", 7000, null, null));
        Assert.Empty(Qualifiers("127.0.0.1", 5037, "sandbox.example", "7000"));
    }

    [Fact]
    public void The_server_pushes_device_changes_until_the_wanted_one_comes()
    {
        using var adb = new FakeAdb(
            (_, stream) =>
            {
                foreach (var list in new[] { "", "emulator-5554\toffline\n", "emulator-5554\tdevice\n" })
                {
                    Write(stream, $"{list.Length:x4}{list}");
                }
            }
        );
        var lists = 0;
        var found = adb.Server.TrackDevices(Call(5000), devices =>
        {
            lists += 1;
            return devices.FirstOrDefault(device => device.IsReady())?.Serial;
        });
        Assert.Equal(("emulator-5554", 3), (found, lists));
    }

    [Fact]
    public void A_refusal_of_the_server_says_what_to_do_and_changed_nothing()
    {
        static DriverFailure Refused(string reason)
        {
            using var adb = FakeAdb.Refusing(
                service => service.StartsWith("abb_exec", StringComparison.Ordinal) ? reason : null,
                (_, _) => { }
            );
            var device = adb.Device();
            return Failure(() => device.Cmd(["package", "clear", "app"], Call(5000)));
        }

        var offline = Refused("device offline");
        Assert.Equal(
            (DriverErrorCode.EngineFailure, true, false),
            (offline.Code, offline.Retryable, offline.Delivered)
        );
        Assert.Contains("device offline", offline.Message, StringComparison.Ordinal);
        Assert.Contains("Allow USB debugging", Refused("device unauthorized.").Hint!, StringComparison.Ordinal);
    }

    [Fact]
    public void Arguments_reach_a_service_as_they_are()
    {
        using var adb = new FakeAdb((_, stream) => Write(stream, " done \n"));
        var device = adb.Device();
        Assert.Equal("done", device.Ask(["activity", "it's; rm -rf $HOME"], Call(5000)));
        // Without `abb_exec` a shell reads the words.
        var old = device with { Abb = false };
        old.Ask(["activity", "it's; rm -rf $HOME"], Call(5000));
        Assert.Equal(
            ["abb_exec:activity\0it's; rm -rf $HOME", @"exec:cmd 'activity' 'it'\''s; rm -rf $HOME' 2>&1"],
            adb.Services()
        );
        Assert.Equal(DriverErrorCode.InvalidArgument, Failure(() => old.Ask(["a\0b"], Call(5000))).Code);
    }

    [Fact]
    public void A_shell_command_is_unpacked_however_its_packets_arrive()
    {
        using var adb = new FakeAdb(
            (_, stream) =>
            {
                // `kIdCloseStdin` of AOSP's `shell_service.h`, next to 3 for `kIdExit`.
                Assert.Equal([4, 0, 0, 0, 0], ReadExact(stream, 5));
                byte[] packets =
                [
                    .. Packet(1, "pid=42\nou"u8),
                    .. Packet(2, "oops"u8),
                    .. Packet(1, "t"u8),
                    .. Packet(3, [7]),
                ];
                foreach (var piece in packets.Chunk(3))
                {
                    Write(stream, piece);
                }
            }
        );
        var device = adb.Device();
        Assert.Equal(new Output("pid=42\nout"u8, "oops"u8, 7), device.Shell("run", Call(5000)));
        using var shell = device.Start("run", Call(5000));
        Assert.Equal("42", shell.LineAfter("pid=", Call(5000)));
        var ended = Failure(() => shell.LineAfter("never=", Call(5000)));
        Assert.Contains("oops", ended.Message, StringComparison.Ordinal);
        Assert.Equal(7, shell.WaitEnd(Call(5000)).Code);
    }

    [Fact]
    public void A_file_is_pushed_in_chunks_a_device_takes()
    {
        var data = Enumerable.Range(0, CoreAdb.SyncChunk + 10).Select(at => (byte)at).ToArray();
        List<(string Id, byte[] Chunk)> sent = [];
        using var adb = new FakeAdb(
            (service, stream) =>
            {
                Assert.Equal("sync:", service);
                List<(string, byte[])> packets = [];
                while (true)
                {
                    var header = ReadExact(stream, 8);
                    var length = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4));
                    var id = Encoding.ASCII.GetString(header, 0, 4);
                    if (id == "DONE")
                    {
                        break;
                    }

                    packets.Add((id, ReadExact(stream, length)));
                }

                lock (sent)
                {
                    sent.AddRange(packets);
                }

                Write(stream, "OKAY\0\0\0\0"u8);
            }
        );
        var device = adb.Device();
        using var files = device.Sync(Call(5000));
        // 0o644
        Assert.Null(files.Push(data, "/data/local/tmp/x.dex", 420, Call(5000)));
        lock (sent)
        {
            Assert.Equal("SEND", sent[0].Id);
            Assert.Equal("/data/local/tmp/x.dex,33188"u8.ToArray(), sent[0].Chunk);
            Assert.Equal(
                [("DATA", CoreAdb.SyncChunk), ("DATA", 10)],
                sent.Skip(1).Select(packet => (packet.Id, packet.Chunk.Length))
            );
            Assert.Equal(data, sent.Skip(1).SelectMany(packet => packet.Chunk));
        }
    }

    [Fact]
    public void A_file_is_measured_and_pulled_and_a_missing_one_says_so()
    {
        using var adb = new FakeAdb(
            (_, stream) =>
            {
                while (true)
                {
                    var header = ReadExact(stream, 8);
                    if (header.All(value => value == 0))
                    {
                        return;
                    }

                    var path = Encoding.ASCII.GetString(
                        ReadExact(stream, BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4)))
                    );
                    byte[] answer = (Encoding.ASCII.GetString(header, 0, 4), path) switch
                    {
                        // Mode 0o100_644 and size 5.
                        ("STAT", "/there") => [.. "STAT"u8, 0xa4, 0x81, 0, 0, 5, 0, 0, 0, 0, 0, 0, 0],
                        ("STAT", _) => [.. "STAT"u8, .. new byte[12]],
                        (_, "/there") => [.. "DATA\x03\0\0\0abc"u8, .. "DATA\x02\0\0\0de"u8, .. "DONE\0\0\0\0"u8],
                        _ => "FAIL\x07\0\0\0no file"u8.ToArray(),
                    };
                    Write(stream, answer);
                }
            }
        );
        var to = Path.Combine(Path.GetTempPath(), $"e2e-adb-pull-{Environment.ProcessId}");
        var device = adb.Device();
        using var files = device.Sync(Call(5000));
        Assert.Equal(5u, files.Size("/there", Call(5000)));
        Assert.Null(files.Size("/gone", Call(5000)));
        files.Pull("/there", to, Call(5000));
        Assert.Equal("abcde"u8.ToArray(), File.ReadAllBytes(to));
        Assert.Contains(
            "no file",
            Assert.Throws<DriverFailureException>(() => files.Pull("/gone", to, Call(5000))).Message,
            StringComparison.Ordinal
        );
        File.Delete(to);
    }

    [Fact]
    public void An_install_that_ends_before_it_read_the_file_says_why()
    {
        using var adb = new FakeAdb(
            (_, stream) =>
            {
                ReadExact(stream, 10);
                Write(stream, "Failure [INSTALL_FAILED_INSUFFICIENT_STORAGE]");
                // Leaves the rest unread for a moment, as a command that gave up does.
                stream.Shutdown(SocketShutdown.Send);
                Drain(stream);
            }
        );
        const int Size = 1 << 20;
        using var ones = new MemoryStream(Enumerable.Repeat((byte)1, Size).ToArray());
        var device = adb.Device();
        var answer = device.CmdWithFile(["package", "install", "-S", "1048576"], ones, Size, Call(5000));
        Assert.Equal("Failure [INSTALL_FAILED_INSUFFICIENT_STORAGE]", answer);
        using var abc = new MemoryStream("abc"u8.ToArray());
        var shorter = Failure(() => device.CmdWithFile(["package", "install"], abc, 10, Call(5000)));
        Assert.Contains("got shorter", shorter.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_device_that_never_answers_holds_no_call_past_its_end()
    {
        using var adb = new FakeAdb(Hang);
        var device = adb.Device();
        // Upstream gives 60 ms. A loaded macOS runner can take longer than that to reach the device, and the command
        // then does not count as delivered.
        var late = Failure(() => device.Ask(["wifi", "status"], Call(2000)));
        Assert.Equal((DriverErrorCode.Timeout, false), (late.Code, late.Delivered));
        var changed = Failure(() => device.Cmd(["wifi", "set-wifi-enabled", "enabled"], Call(2000)));
        Assert.Equal((DriverErrorCode.Timeout, true), (changed.Code, changed.Delivered));

        var token = new CancelToken();
        var cancelled = new CoreCall("test", TimeSpan.FromSeconds(60), token);
        DriverFailure? failure = null;
        var asking = new Thread(() => failure = Failure(() => device.Shell("sleep 100", cancelled)));
        asking.Start();
        token.Cancel();
        Assert.True(asking.Join(TimeSpan.FromSeconds(30)));
        Assert.Equal(DriverErrorCode.Cancelled, failure?.Code);
    }

    [Fact]
    public void A_connection_that_is_lost_is_made_anew_and_one_that_is_refused_is_not()
    {
        static (List<int>, SocketError?) Tries(params SocketError?[] outcomes)
        {
            List<int> limits = [];
            try
            {
                CoreAdb.ConnectPersistently(limit =>
                {
                    limits.Add((int)limit.TotalSeconds);
                    return outcomes[limits.Count - 1] is { } kind ? throw new SocketException((int)kind) : true;
                });
                return (limits, null);
            }
            catch (SocketException error)
            {
                return (limits, error.SocketErrorCode);
            }
        }

        SocketError? lost = SocketError.TimedOut;
        var (limits, last) = Tries(lost, lost, null);
        Assert.Equal([1, 1, 2], limits);
        Assert.Null(last);
        (limits, last) = Tries(SocketError.ConnectionRefused);
        Assert.Equal([1], limits);
        Assert.Equal(SocketError.ConnectionRefused, last);
        (limits, last) = Tries(lost, lost, lost, lost);
        Assert.Equal([1, 1, 2, 4], limits);
        Assert.Equal(SocketError.TimedOut, last);
    }

    [Fact]
    public void A_port_with_something_else_on_it_is_no_adb_server()
    {
        var (listener, server) = Listen();
        using var listening = listener;
        Serve(listener, stream =>
        {
            Write(stream, "HTTP/1.1 400 Bad Request\r\n\r\n");
            Finish(stream);
        });
        Assert.Contains("adbPort", Failure(() => server.Version(Call(5000))).Hint!, StringComparison.Ordinal);
    }

    [FactUnix]
    public void A_connection_that_is_reset_is_no_answer_and_a_change_may_have_happened()
    {
        foreach (var acknowledges in new[] { false, true })
        {
            var (listener, server) = Listen();
            using var listening = listener;
            var device = Resetting(listener, server, acknowledges);
            var change = Failure(() => device.Cmd(["package", "clear", "dev.app"], Call(5000)));
            Assert.Equal(
                (DriverErrorCode.EngineFailure, true, false, acknowledges),
                (change.Code, change.Delivered, change.Retryable, acknowledges)
            );
            var shell = Failure(() => device.ShellChange("svc wifi enable", Call(5000)));
            Assert.True(shell.Delivered);
            var read = Failure(() => device.Ask(["wifi", "status"], Call(5000)));
            Assert.Equal((false, true, acknowledges), (read.Delivered, read.Retryable, acknowledges));
        }
    }

    [Fact]
    public void A_cancel_ends_a_file_whose_every_chunk_is_taken()
    {
        using var adb = new FakeAdb(Hang);
        var token = new CancelToken();
        var cancelled = new CoreCall("installApp", TimeSpan.FromSeconds(60), token);
        var device = adb.Device();
        using var file = new Cancelled(token);
        var failure = Failure(() => device.CmdWithFile(["package", "install"], file, 1 << 30, cancelled));
        // A part of an APK installs nothing.
        Assert.Equal((DriverErrorCode.Cancelled, false), (failure.Code, failure.Delivered));
    }

    private static CoreCall Call(int ms) => FakeAdb.Call(ms);

    private static DriverFailure Failure(Func<object?> act) => Assert.Throws<DriverFailureException>(act).Failure;

    /// <summary>Takes a request and never answers it, until the driver goes away.</summary>
    private static void Hang(string service, Socket stream) => Drain(stream);

    /// <summary>A server that takes a command and resets the connection, before or after its <c>OKAY</c>.</summary>
    private static E2E.MobileExperimental.Core.Android.Device Resetting(
        Socket listener,
        Server server,
        bool acknowledges
    )
    {
        Serve(listener, stream =>
        {
            AskOf(stream);
            Write(stream, "OKAY");
            AskOf(stream);
            if (acknowledges)
            {
                Write(stream, "OKAYSucc");
            }

            Reset(stream);
        });
        return new E2E.MobileExperimental.Core.Android.Device(server, "emulator-5554", abb: true);
    }

    /// <summary>A file that the engine cancels while it is read for the second time.</summary>
    private sealed class Cancelled(CancelToken token) : Stream
    {
        private int _reads;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            Assert.False(token.IsCancelled, "a cancelled call sends no more");
            _reads += 1;
            if (_reads == 2)
            {
                token.Cancel();
            }

            return count;
        }

        public override void Flush() { }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
