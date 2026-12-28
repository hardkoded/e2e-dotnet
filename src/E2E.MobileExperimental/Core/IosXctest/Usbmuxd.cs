// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Globalization;
using System.Net.Sockets;
using System.Security;
using System.Text;

namespace E2E.MobileExperimental.Core.IosXctest;

// Reaches a phone on a cable, through the daemon that every Mac runs for it. Upstream's `ios_xctest/usbmuxd.rs`.
//
// macOS's `usbmuxd` has a socket that any user may open. It speaks property lists: one request lists the devices, and
// another turns its own socket into a TCP stream to a port on one of them, with no helper, no tunnel, and no root.

/// <summary>A refusal of <c>usbmuxd</c>, with its kind. .NET-only: Rust's <c>io::Error</c>.</summary>
internal sealed class UsbmuxdException(SocketError kind, string message) : IOException(message)
{
    public SocketError Kind { get; } = kind;
}

internal sealed class Usbmuxd
{
    /// <summary><c>usbmuxd</c> answers at once, or not at all when it hangs.</summary>
    public static readonly TimeSpan Answer = TimeSpan.FromSeconds(3);

    private const int Head = 16;
    private const int Largest = 4 << 20;

    private readonly string _socket;

    private Usbmuxd(string socket)
    {
        _socket = socket;
    }

    public static Usbmuxd System() => At("/var/run/usbmuxd");

    internal static Usbmuxd At(string socket) => new(socket);

    public bool Has(string udid)
    {
        try
        {
            return Cabled(udid, Answer) is not null;
        }
        catch (Exception error) when (error is IOException or SocketException)
        {
            return false;
        }
    }

    /// <summary>A stream to a port of the phone, which sees it come from its own loopback. No answer may take longer than <paramref name="limit"/>.</summary>
    /// <exception cref="UsbmuxdException">There is no such connection.</exception>
    public Socket Connect(string udid, ushort port, TimeSpan limit)
    {
        var device = Cabled(udid, limit)
            ?? throw new UsbmuxdException(SocketError.NotConnected, "the device is not on a cable");
        var socket = Open(limit);
        try
        {
            // The two bytes of the port are in network order, inside a number that is not.
            var swapped = BitConverter.IsLittleEndian ? BinaryPrimitives.ReverseEndianness(port) : port;
            var answer = Exchange(
                socket,
                "Connect",
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"<key>DeviceID</key><integer>{device.Id}</integer><key>PortNumber</key><integer>{swapped}</integer>"
                )
            );
            var (kind, why) = answer.GetValueOrDefault("Number") switch
            {
                0d => (SocketError.Success, ""),
                2d => (SocketError.NotConnected, "the device was unplugged"),
                3d => (SocketError.ConnectionRefused, "nothing listens on that port of the device"),
                _ => (SocketError.SocketError, "usbmuxd refused the connection"),
            };
            return kind == SocketError.Success ? socket : throw new UsbmuxdException(kind, why);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>
    /// A message is its whole length, the protocol's version, its kind (8 is a property list), and a tag, in little-endian
    /// words, then the property list, whose dictionary has <paramref name="entries"/>.
    /// </summary>
    internal static byte[] Message(string entries)
    {
        var xml = Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><plist version=\"1.0\"><dict>" + entries + "</dict></plist>"
        );
        var message = new byte[Head + xml.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(message, (uint)message.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(message.AsSpan(4), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(message.AsSpan(8), 8);
        BinaryPrimitives.WriteUInt32LittleEndian(message.AsSpan(12), 1);
        xml.CopyTo(message, Head);
        return message;
    }

    /// <summary>A key and its text, as an entry of a message.</summary>
    internal static string Entry(string key, string value) =>
        $"<key>{SecurityElement.Escape(key)}</key><string>{SecurityElement.Escape(value)}</string>";

    internal static Dictionary<string, object> Receive(Socket socket)
    {
        var head = new byte[Head];
        ReadExact(socket, head);
        var length = BinaryPrimitives.ReadUInt32LittleEndian(head);
        if (length is < Head or > Largest)
        {
            throw new IOException(
                string.Create(CultureInfo.InvariantCulture, $"usbmuxd sent a message of {length} bytes")
            );
        }

        var body = new byte[length - Head];
        ReadExact(socket, body);
        return PropertyList.Read(body) as Dictionary<string, object>
            ?? throw new IOException("usbmuxd sent no dictionary");
    }

    private static void ReadExact(Socket socket, byte[] buffer)
    {
        for (var read = 0; read < buffer.Length; )
        {
            var count = socket.Receive(buffer, read, buffer.Length - read, SocketFlags.None);
            read += count > 0 ? count : throw new IOException("usbmuxd closed the connection");
        }
    }

    private static Dictionary<string, object> Exchange(Socket socket, string kind, string entries)
    {
        var request =
            entries
            + Entry("MessageType", kind)
            + Entry("ProgName", "e2e")
            + Entry("ClientVersionString", "e2e")
            + "<key>kLibUSBMuxVersion</key><integer>3</integer>";
        var message = Message(request);
        for (var sent = 0; sent < message.Length; )
        {
            sent += socket.Send(message, sent, message.Length - sent, SocketFlags.None);
        }

        return Receive(socket);
    }

    private Socket Open(TimeSpan limit)
    {
        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            socket.Connect(new UnixDomainSocketEndPoint(_socket));
            var clamped =
                limit < TimeSpan.FromMilliseconds(1) ? TimeSpan.FromMilliseconds(1)
                : limit > Answer ? Answer
                : limit;
            socket.ReceiveTimeout = (int)clamped.TotalMilliseconds;
            socket.SendTimeout = (int)clamped.TotalMilliseconds;
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private List<Attached> List(TimeSpan limit)
    {
        using var socket = Open(limit);
        var answer = Exchange(socket, "ListDevices", "");
        var attached = new List<Attached>();
        foreach (var listed in answer.GetValueOrDefault("DeviceList") as List<object> ?? [])
        {
            if (
                listed is Dictionary<string, object> device
                && device.GetValueOrDefault("Properties") is Dictionary<string, object> properties
                && device.GetValueOrDefault("DeviceID") is double id
                && properties.GetValueOrDefault("SerialNumber") is string udid
            )
            {
                var connection = properties.GetValueOrDefault("ConnectionType") as string ?? "";
                attached.Add(new Attached((ulong)id, udid, connection));
            }
        }

        return attached;
    }

    private Attached? Cabled(string udid, TimeSpan limit)
    {
        // Older phones have an id with no hyphen, and newer ones lose theirs here.
        static string Plain(string udid) => udid.Replace("-", "", StringComparison.Ordinal).ToUpperInvariant();
        return List(limit).Find(device => device.Connection == "USB" && Plain(device.Udid) == Plain(udid));
    }

    /// <summary>Upstream's <c>Attached</c>.</summary>
    /// <param name="Id">The daemon's number for the device.</param>
    /// <param name="Udid">The device's own id.</param>
    /// <param name="Connection"><c>USB</c>, or <c>Network</c> for a phone that only syncs over Wi-Fi, which takes no connection to the runner.</param>
    private sealed record Attached(ulong Id, string Udid, string Connection);
}
