// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.Android;
using CoreCall = E2E.MobileExperimental.Core.Call;
using Socket = System.Net.Sockets.Socket;

namespace E2E.MobileExperimental.Tests.Core.Adb;

/// <summary>
/// An ADB server that answers from a script: upstream's <c>FakeAdb</c> and the helpers next to it in
/// <c>android/adb/tests.rs</c>. <c>answer</c> gets each service a connection asks for, after its <c>OKAY</c> was sent.
/// </summary>
internal sealed class FakeAdb : IDisposable
{
    private readonly Socket _listener;
    private readonly List<string> _asked = [];

    public FakeAdb(Action<string, Socket> answer)
        : this(_ => null, answer) { }

    private FakeAdb(Func<string, string?> refuse, Action<string, Socket> answer)
    {
        (_listener, Server) = Listen();
        Serve(_listener, stream =>
        {
            while (AskOf(stream) is { } service)
            {
                lock (_asked)
                {
                    _asked.Add(service);
                }

                if (refuse(service) is { } reason)
                {
                    Write(stream, string.Create(CultureInfo.InvariantCulture, $"FAIL{reason.Length:x4}{reason}"));
                    Finish(stream);
                    return;
                }

                Write(stream, "OKAY");
                if (!service.StartsWith("host:transport:", StringComparison.Ordinal))
                {
                    if (service.EndsWith(":features", StringComparison.Ordinal))
                    {
                        Write(stream, "0011shell_v2,abb_exec");
                    }
                    else
                    {
                        answer(service, stream);
                    }

                    Finish(stream);
                    return;
                }
            }
        });
    }

    public Server Server { get; }

    /// <summary>The same, but a service that <paramref name="refuse"/> has a reason for gets <c>FAIL</c> instead.</summary>
    public static FakeAdb Refusing(Func<string, string?> refuse, Action<string, Socket> answer) => new(refuse, answer);

    public E2E.MobileExperimental.Core.Android.Device Device() => Server.Device("emulator-5554", Call(5000));

    /// <summary>The services asked for, without the ones that only reach a device.</summary>
    public List<string> Services()
    {
        lock (_asked)
        {
            return [.. _asked.Where(service => !service.StartsWith("host", StringComparison.Ordinal))];
        }
    }

    public void Dispose() => _listener.Dispose();

    public static CoreCall Call(int ms) => new("test", TimeSpan.FromMilliseconds(ms), new CancelToken());

    /// <summary>A listener on a free port of this machine, and the server that names it.</summary>
    public static (Socket Listener, Server Server) Listen()
    {
        var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        listener.Listen();
        var port = (ushort)((IPEndPoint)listener.LocalEndPoint!).Port;
        return (listener, new Server("127.0.0.1", port, mayStart: false));
    }

    /// <summary>Handles every connection on a thread of its own, until the listener is disposed.</summary>
    [SlopwatchSuppress("SW003", "As a panic of an upstream server thread: the connection drops and the call fails")]
    public static void Serve(Socket listener, Action<Socket> handle)
    {
        Background(() =>
        {
            while (true)
            {
                Socket stream;
                try
                {
                    stream = listener.Accept();
                }
                catch (Exception error) when (error is SocketException or ObjectDisposedException)
                {
                    return;
                }

                Background(() =>
                {
                    using (stream)
                    {
                        try
                        {
                            handle(stream);
                        }
#pragma warning disable CA1031 // As a panic of an upstream server thread: the connection drops, and the call fails.
                        catch (Exception)
#pragma warning restore CA1031
                        {
                            // The test sees the dropped connection.
                        }
                    }
                });
            }
        });
    }

    /// <summary>That many bytes, or zeros when the other end sends fewer.</summary>
    public static byte[] ReadExact(Socket stream, int count)
    {
        var bytes = new byte[count];
        var filled = 0;
        while (filled < count)
        {
            var read = stream.Receive(bytes.AsSpan(filled), SocketFlags.None, out var error);
            if (error != SocketError.Success || read == 0)
            {
                return new byte[count];
            }

            filled += read;
        }

        return bytes;
    }

    /// <summary>The next request, or null when none comes.</summary>
    public static string? AskOf(Socket stream)
    {
        var digits = Encoding.ASCII.GetString(ReadExact(stream, 4));
        return int.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var length)
            ? Encoding.UTF8.GetString(ReadExact(stream, length))
            : null;
    }

    public static void Write(Socket stream, ReadOnlySpan<byte> bytes)
    {
        while (!bytes.IsEmpty)
        {
            var sent = stream.Send(bytes, SocketFlags.None, out var error);
            if (error != SocketError.Success)
            {
                return;
            }

            bytes = bytes[sent..];
        }
    }

    public static void Write(Socket stream, string text) => Write(stream, Encoding.UTF8.GetBytes(text));

    public static void Finish(Socket stream)
    {
        // Winsock resets a socket dropped with unread bytes or right after a write, discarding what the server already sent.
        // On Unix a few tests set SO_LINGER=0 on the stream to force a reset on drop, so leave Unix drop untouched.
        if (OperatingSystem.IsWindows())
        {
            stream.Shutdown(SocketShutdown.Send);
            stream.ReceiveTimeout = 1000;
            Drain(stream);
        }
    }

    /// <summary>Reads until the other end goes away.</summary>
    public static void Drain(Socket stream)
    {
        var buffer = new byte[64 * 1024];
        while (stream.Receive(buffer, SocketFlags.None, out var error) > 0 && error == SocketError.Success) { }
    }

    public static byte[] Packet(byte channel, ReadOnlySpan<byte> data)
    {
        var packet = new byte[5 + data.Length];
        packet[0] = channel;
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(1), (uint)data.Length);
        data.CopyTo(packet.AsSpan(5));
        return packet;
    }

    /// <summary>Makes the socket end with a reset instead of an end once it is dropped.</summary>
    public static void Reset(Socket stream) => stream.LingerState = new LingerOption(true, 0);

    private static void Background(ThreadStart run) => new Thread(run) { IsBackground = true }.Start();
}
