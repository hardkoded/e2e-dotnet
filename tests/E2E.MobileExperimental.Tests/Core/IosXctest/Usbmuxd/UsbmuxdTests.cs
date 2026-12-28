// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using E2E.MobileExperimental.Core.IosXctest;
using E2E.MobileExperimental.Tests.Core.Adb;
using CoreUsbmuxd = E2E.MobileExperimental.Core.IosXctest.Usbmuxd;

namespace E2E.MobileExperimental.Tests.Core.IosXctest.Usbmuxd;

/// <summary>Upstream's <c>ios_xctest/usbmuxd.rs</c> tests.</summary>
public sealed class UsbmuxdTests : IDisposable
{
    private const string Udid = "00008150-00AB12CD";

    private readonly List<IDisposable> _open = [];

    public void Dispose()
    {
        foreach (var open in _open)
        {
            open.Dispose();
        }
    }

    /// <summary>A path that is short enough for a socket, which one in <c>TMPDIR</c> may not be.</summary>
    private static string SocketPath(string name)
    {
        var path = $"/tmp/e2e-mux-{name}-{Environment.ProcessId}";
        File.Delete(path);
        return path;
    }

    private Socket Listen(string path)
    {
        var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        _open.Add(listener);
        listener.Bind(new UnixDomainSocketEndPoint(path));
        listener.Listen(8);
        return listener;
    }

    /// <summary>A <c>usbmuxd</c> with one phone, whose ports are this machine's.</summary>
    private CoreUsbmuxd StandIn(string name, string connection)
    {
        var path = SocketPath(name);
        var listener = Listen(path);
        _ = Task.Run(async () =>
        {
            while (true)
            {
                var client = await listener.AcceptAsync();
                _ = Task.Run(() => Serve(client, connection));
            }
        });
        return CoreUsbmuxd.At(path);
    }

    private static async Task Serve(Socket client, string connection)
    {
        using var owned = client;
        var request = CoreUsbmuxd.Receive(client);
        if (request.GetValueOrDefault("MessageType") as string == "ListDevices")
        {
            client.Send(
                CoreUsbmuxd.Message(
                    "<key>DeviceList</key><array><dict><key>DeviceID</key><integer>7</integer><key>Properties</key><dict>"
                        + CoreUsbmuxd.Entry("SerialNumber", "0000815000AB12CD")
                        + CoreUsbmuxd.Entry("ConnectionType", connection)
                        + "</dict></dict></array>"
                )
            );
            return;
        }

        Assert.Equal(7d, request["DeviceID"]);
        var port = BinaryPrimitives.ReverseEndianness((ushort)(double)request["PortNumber"]);
        using var device = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        var opened = true;
        try
        {
            await device.ConnectAsync(IPAddress.Loopback, port);
        }
        catch (SocketException)
        {
            opened = false;
        }

        client.Send(CoreUsbmuxd.Message($"<key>Number</key><integer>{(opened ? 0 : 3)}</integer>"));
        if (opened)
        {
            await using var from = new NetworkStream(client);
            await using var to = new NetworkStream(device);
            await Task.WhenAny(from.CopyToAsync(to), to.CopyToAsync(from));
        }
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    [FactUnix]
    public void A_connection_carries_bytes_both_ways_to_the_port_on_the_phone()
    {
        using var echo = new TcpListener(IPAddress.Loopback, 0);
        echo.Start();
        var port = (ushort)((IPEndPoint)echo.LocalEndpoint).Port;
        _ = Task.Run(async () =>
        {
            using var client = await echo.AcceptTcpClientAsync();
            var stream = client.GetStream();
            await stream.CopyToAsync(stream);
        });
        using var socket = StandIn("echo", "USB").Connect(Udid, port, CoreUsbmuxd.Answer);
        socket.Send("hello"u8);
        using var heard = new NetworkStream(socket);
        var bytes = new byte[5];
        heard.ReadExactly(bytes);
        Assert.Equal("hello", Encoding.ASCII.GetString(bytes));
    }

    [FactUnix]
    public void A_port_nobody_listens_on_and_a_phone_on_wifi_are_told_apart()
    {
        var free = (ushort)FreePort();
        var cabled = StandIn("closed", "USB");
        var refused = Assert.Throws<UsbmuxdException>(() => cabled.Connect(Udid, free, CoreUsbmuxd.Answer));
        Assert.Equal(SocketError.ConnectionRefused, refused.Kind);
        var wifi = StandIn("wifi", "Network");
        Assert.False(wifi.Has(Udid));
        var away = Assert.Throws<UsbmuxdException>(() => wifi.Connect(Udid, free, CoreUsbmuxd.Answer));
        Assert.Equal(SocketError.NotConnected, away.Kind);
    }

    [FactUnix]
    public void A_daemon_that_never_answers_takes_no_longer_than_the_call_has()
    {
        var path = SocketPath("silent");
        Listen(path);
        var failure = Assert.Throws<SocketException>(() =>
            CoreUsbmuxd.At(path).Connect(Udid, 1, TimeSpan.FromMilliseconds(20))
        );
        Assert.True(
            failure.SocketErrorCode is SocketError.WouldBlock or SocketError.TimedOut,
            failure.SocketErrorCode.ToString()
        );
    }

    [Fact]
    public void A_message_starts_with_its_length_and_its_kind_in_little_endian_words()
    {
        var sent = CoreUsbmuxd.Message("");
        Assert.Equal((uint)sent.Length, BinaryPrimitives.ReadUInt32LittleEndian(sent));
        Assert.Equal<byte>([1, 0, 0, 0, 8, 0, 0, 0, 1, 0, 0, 0], sent[4..16]);
        Assert.StartsWith("<?xml", Encoding.UTF8.GetString(sent[16..]), StringComparison.Ordinal);
    }
}
