// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Net;

namespace E2E.MobileExperimental.Core.Android;

/// <summary>
/// An ADB server: upstream's <c>Server</c>, <c>android/adb.rs</c>. Only its address is ported here, which names a claim; the
/// connection to it comes with the Android backend (#4647).
/// </summary>
internal sealed record Server
{
    public const ushort DefaultPort = 5037;

    private readonly string _host;
    private readonly ushort _port;

    private Server(string host, ushort port, bool mayStart)
    {
        _host = host;
        _port = port;
        MayStart = mayStart;
    }

    /// <summary>Nobody chose the address, so a server may be started there.</summary>
    public bool MayStart { get; }

    /// <summary>The server a session names, or else the one <c>adb</c> itself would use.</summary>
    public static Server New(string? host, ushort? port)
    {
        static string? Variable(string name) =>
            Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : null;
        return Choose(
            host,
            port,
            Variable("ADB_SERVER_SOCKET"),
            Variable("ANDROID_ADB_SERVER_ADDRESS"),
            Variable("ANDROID_ADB_SERVER_PORT")
        );
    }

    /// <summary><c>adb</c> ignores <c>ADB_SERVER_SOCKET</c> once a host or a port is named, and prefers it to the other two variables.</summary>
    internal static Server Choose(string? host, ushort? port, string? socket, string? envHost, string? envPort)
    {
        string? named;
        ushort? numbered;
        if (host is null && port is null && socket is not null)
        {
            // A server that cannot be reached this way fails as what it is called, and never becomes the usual one.
            (named, numbered) = TcpAddress(socket) is { } address
                ? (address.Host, address.Port)
                : (socket, (ushort?)null);
        }
        else
        {
            named = host ?? envHost;
            numbered = port ?? Port(envPort);
        }

        return new Server(
            named ?? "127.0.0.1",
            numbered ?? DefaultPort,
            named is null && (numbered ?? DefaultPort) == DefaultPort
        );
    }

    public string Address() => string.Create(CultureInfo.InvariantCulture, $"{_host}:{_port}");

    /// <summary>What tells this server from the usual one, so nothing for that. The names of this machine are all one.</summary>
    public List<string> Qualifiers()
    {
        var qualifiers = new List<string>();
        if (!IsLocal())
        {
#pragma warning disable CA1308 // The claim's file name is upstream's, in lower case.
            qualifiers.Add(_host.ToLowerInvariant());
#pragma warning restore CA1308
        }

        if (_port != DefaultPort)
        {
            qualifiers.Add(_port.ToString(CultureInfo.InvariantCulture));
        }

        return qualifiers;
    }

    /// <summary>Whether the server runs on this machine, and so its emulators do.</summary>
    public bool IsLocal() =>
        string.Equals(_host, "localhost", StringComparison.OrdinalIgnoreCase)
        // Only the written-out forms: `IPAddress` reads "127.1" as an address too, which Rust does not.
        || (
            IPAddress.TryParse(_host, out var ip)
            && IPAddress.IsLoopback(ip)
            && (_host.Contains(':', StringComparison.Ordinal) || _host.Split('.').Length == 4)
        );

    private static ushort? Port(string? text) =>
        ushort.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var port) ? port : null;

    /// <summary>The host, when it names one, and the port of <c>tcp:&lt;port&gt;</c> or <c>tcp:&lt;host&gt;:&lt;port&gt;</c>.</summary>
    private static (string? Host, ushort Port)? TcpAddress(string spec)
    {
        if (!spec.StartsWith("tcp:", StringComparison.Ordinal))
        {
            return null;
        }

        var address = spec[4..];
        if (Port(address) is { } only)
        {
            return (null, only);
        }

        var colon = address.LastIndexOf(':');
        if (colon < 0 || Port(address[(colon + 1)..]) is not { } port)
        {
            return null;
        }

        var host = address[..colon];
        if (host is ['[', .., ']'])
        {
            host = host[1..^1];
        }

        return (host.Length == 0 ? null : host, port);
    }
}
