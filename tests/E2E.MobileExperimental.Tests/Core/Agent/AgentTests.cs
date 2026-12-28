// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Text;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.Android;
using E2E.MobileExperimental.Tests.Core.Adb;
using E2E.MobileExperimental.Tests.Core.Protocol;
using static E2E.MobileExperimental.Tests.Core.Adb.FakeAdb;
using CoreAgent = E2E.MobileExperimental.Core.Android.Agent;
using CoreArtifacts = E2E.MobileExperimental.Core.Android.Artifacts;
using CoreCall = E2E.MobileExperimental.Core.Call;
using Socket = System.Net.Sockets.Socket;

namespace E2E.MobileExperimental.Tests.Core.Agent;

/// <summary>Upstream's <c>android/agent/tests.rs</c>.</summary>
public sealed class AgentTests
{
    internal static byte[] Hello()
    {
        var wire = new Wire().Int(36);
        foreach (var text in (string[])["16", "Pixel", "emulator", "osk", "en-US", "app_process"])
        {
            wire.Text(text);
        }

        return wire.Ints(1080, 2400, 420, 0).Bytes;
    }

    internal static void Answer(Socket stream, uint id, byte status, bool delivered, ReadOnlySpan<byte> body)
    {
        var frame = new byte[10 + body.Length];
        BinaryPrimitives.WriteUInt32BigEndian(frame, (uint)body.Length + 6);
        BinaryPrimitives.WriteUInt32BigEndian(frame.AsSpan(4), id);
        frame[8] = status;
        frame[9] = delivered ? (byte)1 : (byte)0;
        body.CopyTo(frame.AsSpan(10));
        Write(stream, frame);
    }

    /// <summary>Reads one request: its id, its operation, and its arguments.</summary>
    internal static (uint Id, Operation Operation, byte[] Arguments)? Request(Socket stream)
    {
        var length = new byte[4];
        for (var filled = 0; filled < length.Length; )
        {
            var read = stream.Receive(length.AsSpan(filled), SocketFlags.None, out var error);
            if (error != SocketError.Success || read == 0)
            {
                return null;
            }

            filled += read;
        }

        var frame = ReadExact(stream, (int)BinaryPrimitives.ReadUInt32BigEndian(length));
        return (BinaryPrimitives.ReadUInt32BigEndian(frame), (Operation)frame[4], frame[5..]);
    }

    /// <summary>Takes a pushed file and says <c>OKAY</c>.</summary>
    internal static void TakePush(Socket stream)
    {
        while (true)
        {
            var header = ReadExact(stream, 8);
            if (header.AsSpan(0, 4).SequenceEqual("DONE"u8))
            {
                Write(stream, "OKAY\0\0\0\0"u8);
                return;
            }

            // Zeros are what a connection that ended reads as.
            if (!header.AsSpan().ContainsAnyExcept((byte)0))
            {
                return;
            }

            ReadExact(stream, (int)BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4)));
        }
    }

    internal static void HostUntilClosed(Socket stream)
    {
        Write(stream, Packet(1, "INSTRUMENTATION_STATUS: e2e-ready=true\n"u8));
        Drain(stream);
    }

    /// <summary>A device whose server answers with <paramref name="serve"/>, once it said hello.</summary>
    private static FakeAdb Device(Action<Socket, uint, Operation, byte[]> serve) =>
        new(
            (service, stream) =>
            {
                if (service == "sync:")
                {
                    TakePush(stream);
                }
                else if (service.StartsWith("shell", StringComparison.Ordinal))
                {
                    HostUntilClosed(stream);
                }
                else if (service.StartsWith("localabstract:", StringComparison.Ordinal))
                {
                    while (Request(stream) is var (id, operation, arguments))
                    {
                        if (operation == Operation.Hello)
                        {
                            Answer(stream, id, 0, false, Hello());
                        }
                        else
                        {
                            serve(stream, id, operation, arguments);
                        }
                    }
                }
            }
        );

    private static void SayHello(Socket stream)
    {
        while (Request(stream) is var (id, _, _))
        {
            Answer(stream, id, 0, false, Hello());
        }
    }

    private static DriverFailure Failure(Func<object?> act) => Assert.Throws<DriverFailureException>(act).Failure;

    private static CoreCall Call(int ms) => FakeAdb.Call(ms);

    [Fact]
    public void A_device_that_refuses_the_dex_runs_the_apk()
    {
        var sentTheApk = false;
        using var adb = new FakeAdb(
            (service, stream) =>
            {
                if (service == "sync:")
                {
                    ReadExact(stream, 8);
                    Write(stream, "FAIL\u0009\0\0\0read-only"u8);
                }
                else if (service.StartsWith("abb_exec:package\0list", StringComparison.Ordinal))
                {
                    Write(stream, $"package:{CoreArtifacts.Package} versionCode:1");
                }
                else if (service.StartsWith("abb_exec:package\0install", StringComparison.Ordinal))
                {
                    sentTheApk = ReadExact(stream, CoreArtifacts.Apk.Length)
                        .AsSpan()
                        .SequenceEqual(CoreArtifacts.Apk.Span);
                    Write(stream, "Success");
                }
                else if (service.StartsWith("shell", StringComparison.Ordinal))
                {
                    HostUntilClosed(stream);
                }
                else if (service.StartsWith("localabstract:", StringComparison.Ordinal))
                {
                    SayHello(stream);
                }
            }
        );
        var (agent, hello) = CoreAgent.Start(adb.Device(), Call(5000));
        using var started = agent;
        Assert.Equal((Hosting.Instrumentation, "Pixel", "osk"), (agent.Hosting, hello.Model, hello.Avd));
        Assert.True(sentTheApk);
        // The other version is removed first, since it cannot be replaced when it is newer.
        var steps = adb.Services().Select(service => string.Join(' ', service.Split('\0', ' ').Take(2)));
        Assert.Equal(
            [
                "sync:",
                "abb_exec:package list",
                "abb_exec:package uninstall",
                "abb_exec:package install",
                "shell,v2,raw:am instrument",
            ],
            steps.Take(5)
        );
    }

    [Fact]
    public void A_device_that_refuses_both_says_what_each_said()
    {
        using var adb = new FakeAdb(
            (service, stream) =>
            {
                if (service == "sync:")
                {
                    TakePush(stream);
                }
                else if (service.StartsWith("shell", StringComparison.Ordinal))
                {
                    Write(stream, (byte[])[.. Packet(1, "Killed by the vendor\n"u8), .. Packet(3, [137])]);
                }
                else if (!service.StartsWith("abb_exec:package\0list", StringComparison.Ordinal))
                {
                    Write(stream, "Failure [INSTALL_FAILED_USER_RESTRICTED]");
                    stream.Shutdown(SocketShutdown.Send);
                    Drain(stream);
                }
            }
        );
        var message = Failure(() => CoreAgent.Start(adb.Device(), Call(5000))).Message;
        Assert.Contains("Killed by the vendor", message, StringComparison.Ordinal);
        Assert.Contains("INSTALL_FAILED_USER_RESTRICTED", message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_start_that_was_slow_or_lost_its_connection_installs_nothing()
    {
        Assert.True(
            CoreAgent.DidNotStart(new DriverFailure(DriverErrorCode.Timeout, "openSession ran out of time")).Retryable
        );
        using var adb = new FakeAdb(
            (service, stream) =>
            {
                if (service == "sync:")
                {
                    TakePush(stream);
                }
            }
        );
        var failure = Failure(() => CoreAgent.Start(adb.Device(), Call(5000)));
        Assert.Equal((DriverErrorCode.EngineFailure, true), (failure.Code, failure.Retryable));
        Assert.DoesNotContain(adb.Services(), service =>
            service.StartsWith("abb_exec:package", StringComparison.Ordinal)
        );
    }

    [Fact]
    public void A_server_that_came_up_and_cannot_be_reached_installs_nothing()
    {
        using var adb = FakeAdb.Refusing(
            service => service.StartsWith("localabstract:", StringComparison.Ordinal) ? "closed" : null,
            (service, stream) =>
            {
                if (service == "sync:")
                {
                    TakePush(stream);
                }
                else
                {
                    HostUntilClosed(stream);
                }
            }
        );
        var failure = Failure(() => CoreAgent.Start(adb.Device(), Call(5000)));
        Assert.Equal((DriverErrorCode.EngineFailure, "test: ADB refused: closed"), (failure.Code, failure.Message));
        Assert.DoesNotContain(adb.Services(), service =>
            service.StartsWith("abb_exec:package", StringComparison.Ordinal)
        );
    }

    [Fact]
    public void A_taken_uiautomation_place_is_waited_for()
    {
        var starts = 0;
        using var adb = new FakeAdb(
            (service, stream) =>
            {
                if (service == "sync:")
                {
                    TakePush(stream);
                }
                else if (service.StartsWith("shell", StringComparison.Ordinal))
                {
                    if (Interlocked.Increment(ref starts) <= 2)
                    {
                        Write(
                            stream,
                            (byte[])[.. Packet(1, "UiAutomationService already registered!\n"u8), .. Packet(3, [1])]
                        );
                    }
                    else
                    {
                        HostUntilClosed(stream);
                    }
                }
                else
                {
                    SayHello(stream);
                }
            }
        );
        var (agent, _) = CoreAgent.Start(adb.Device(), Call(5000));
        using var started = agent;
        Assert.Equal(Hosting.AppProcess, agent.Hosting);
    }

    [Fact]
    public void A_reply_that_comes_after_its_call_ended_answers_no_other()
    {
        using var release = new SemaphoreSlim(0);
        using var adb = Device(
            (stream, id, operation, _) =>
            {
                if (operation == Operation.ReadClipboard)
                {
                    release.Wait(TimeSpan.FromSeconds(30));
                }

                Answer(stream, id, 0, false, operation == Operation.ReadClipboard ? "late"u8 : "now"u8);
            }
        );
        var (agent, _) = CoreAgent.Start(adb.Device(), Call(5000));
        using var started = agent;
        var none = new Arguments();
        Assert.Equal(
            DriverErrorCode.Timeout,
            Failure(() => agent.Request(Operation.ReadClipboard, none, Call(60))).Code
        );
        release.Release();
        Assert.Equal("now", Encoding.UTF8.GetString(agent.Request(Operation.Foreground, none, Call(5000))));
    }

    [Fact]
    public void A_gesture_whose_time_ends_behind_an_earlier_one_is_never_sent()
    {
        using var release = new SemaphoreSlim(0);
        var gestures = new ConcurrentQueue<Operation>();
        using var adb = Device(
            (stream, id, operation, _) =>
            {
                gestures.Enqueue(operation);
                if (operation == Operation.Drag)
                {
                    release.Wait(TimeSpan.FromSeconds(30));
                }

                Answer(stream, id, 0, true, []);
            }
        );
        var (agent, _) = CoreAgent.Start(adb.Device(), Call(5000));
        using var started = agent;
        var none = new Arguments();
        var first = Failure(() => agent.Request(Operation.Drag, none, Call(60)));
        var second = Failure(() => agent.Request(Operation.Touch, none, Call(60)));
        Assert.Equal(
            [(DriverErrorCode.Timeout, true), (DriverErrorCode.Timeout, false)],
            new[] { first, second }.Select(failure => (failure.Code, failure.Delivered))
        );
        release.Release();
        agent.Request(Operation.Key, none, Call(5000));
        Assert.Equal([Operation.Drag, Operation.Key], gestures);
        // It was slow, not gone.
        Assert.Single(adb.Services(), service => service.Contains("app_process", StringComparison.Ordinal));
    }

    [Fact]
    public void A_lost_change_counts_as_delivered_and_the_next_call_starts_the_server_again()
    {
        using var adb = Device(
            (stream, id, operation, _) =>
            {
                if (operation == Operation.Key)
                {
                    stream.Shutdown(SocketShutdown.Both);
                }
                else
                {
                    Answer(stream, id, 0, false, "back"u8);
                }
            }
        );
        var (agent, _) = CoreAgent.Start(adb.Device(), Call(5000));
        using var started = agent;
        var lost = Assert.Throws<DriverFailureException>(() => agent.Key(4, 0, Call(5000))).Failure;
        Assert.Equal((DriverErrorCode.EngineFailure, true), (lost.Code, lost.Delivered));
        Assert.Equal("back", Encoding.UTF8.GetString(agent.Request(Operation.Foreground, new Arguments(), Call(5000))));
        Assert.Equal(2, adb.Services().Count(service => service.Contains("app_process", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_read_the_server_died_on_is_asked_again_once()
    {
        var deaths = 0;
        using var adb = Device(
            (stream, id, operation, _) =>
            {
                if (operation == Operation.Apps || Interlocked.Increment(ref deaths) == 1)
                {
                    stream.Shutdown(SocketShutdown.Both);
                }
                else
                {
                    Answer(stream, id, 0, false, "back"u8);
                }
            }
        );
        var (agent, _) = CoreAgent.Start(adb.Device(), Call(5000));
        using var started = agent;
        var none = new Arguments();
        Assert.Equal("back", Encoding.UTF8.GetString(agent.Request(Operation.Foreground, none, Call(5000))));
        // One that kills it each time is given up.
        Assert.True(Failure(() => agent.Request(Operation.Apps, none, Call(5000))).Retryable);
    }

    [Fact]
    public void A_refusal_keeps_its_meaning_and_whether_input_went_out()
    {
        using var adb = Device((stream, id, _, _) => Answer(stream, id, 3, true, "no text field has the focus"u8));
        var (agent, _) = CoreAgent.Start(adb.Device(), Call(5000));
        using var started = agent;
        var failure = Failure(() => agent.Request(Operation.Focus, new Arguments(), Call(5000)));
        Assert.Equal((DriverErrorCode.ElementNotActionable, true), (failure.Code, failure.Delivered));
        Assert.Equal("test: no text field has the focus", failure.Message);
    }
}
