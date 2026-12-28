// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;

namespace E2E.MobileExperimental.Core.Android;

/// <summary>
/// The ADB server's client protocol, spoken straight over TCP: upstream's <c>android/adb.rs</c>. No <c>adb</c> process runs
/// per operation: one is started at most when no server runs yet on this machine.
///
/// Rust's inner failures of <c>Outcome</c> are a thrown <see cref="SocketException"/> where the inner error is an I/O one,
/// and a returned <see cref="DriverFailure"/> where it is a driver one.
/// </summary>
internal static class Adb
{
    public const ushort DefaultPort = 5037;

    /// <summary>The largest <c>DATA</c> chunk a sync session takes.</summary>
    public const int SyncChunk = 64 * 1024;

    /// <summary>More than any reason or text answer is, so a stream that is not ADB's cannot ask for gigabytes.</summary>
    public const int MostReason = 1 << 20;

    /// <summary>How long one read or write blocks before the call's token and deadline are looked at again.</summary>
    public static readonly TimeSpan Slice = TimeSpan.FromMilliseconds(20);

    /// <summary>
    /// How long each try to connect may take. A server on this machine takes under a millisecond and one behind a tunnel a
    /// few hundred, but a container's way to its host loses about one connection in 300: that one never comes up, and the
    /// next does at once. Nothing was sent yet, so trying again repeats nothing.
    /// </summary>
    private static readonly TimeSpan[] ConnectTries =
    [
        TimeSpan.FromSeconds(1),
        TimeSpan.FromSeconds(1),
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(4),
    ];

    /// <summary>How long the first try to connect may take.</summary>
    public static TimeSpan FirstConnectTry => ConnectTries[0];

    public static DriverFailure Closed(string what) =>
        DriverFailure
            .Engine($"{what}: ADB closed the connection")
            .WithHint("check that the device is still connected with `adb devices`")
            .AsRetryable();

    /// <summary>Connects anew while tries are lost. Any other failure is an answer.</summary>
    [SlopwatchSuppress("SW003", "As upstream: a lost connection is made again with a longer limit")]
    public static T ConnectPersistently<T>(Func<TimeSpan, T> connect)
    {
        for (var at = 0; ; at++)
        {
            try
            {
                return connect(ConnectTries[at]);
            }
            catch (SocketException error)
                when (error.SocketErrorCode == SocketError.TimedOut && at + 1 < ConnectTries.Length)
            {
                // Lost: the next try.
            }
        }
    }

    /// <summary>Whether a read or a write only has to be tried again.</summary>
    public static bool IsSliceOver(SocketError error) =>
        error is SocketError.WouldBlock or SocketError.TimedOut or SocketError.Interrupted;

    /// <summary>Gives a <c>FAIL</c> of the ADB server the advice that fits it. The request never reached the device, so nothing changed.</summary>
    public static DriverFailure Refused(string reason, Call call)
    {
        var failure = DriverFailure.Engine($"{call.Label}: ADB refused: {reason}");
        if (reason.Contains("unauthorized", StringComparison.Ordinal))
        {
            return failure.WithHint("unlock the device and accept its \"Allow USB debugging\" prompt");
        }

        if (reason.Contains("offline", StringComparison.Ordinal))
        {
            return failure
                .WithHint("the device is offline: reconnect its cable, or restart its emulator")
                .AsRetryable();
        }

        return reason.Contains("not found", StringComparison.Ordinal)
            ? failure.WithHint("list the connected devices with `adb devices`")
            : failure;
    }

    /// <summary>The host, when it names one, and the port of <c>tcp:&lt;port&gt;</c> or <c>tcp:&lt;host&gt;:&lt;port&gt;</c>.</summary>
    public static (string? Host, ushort Port)? TcpAddress(string spec)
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

    /// <summary>A port number as Rust parses a <c>u16</c>. .NET-only.</summary>
    public static ushort? Port(string? text) =>
        ushort.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var port) ? port : null;

    /// <summary>
    /// A process with nothing attached to it, so it neither holds a stream of this one nor writes on its terminal. Start it
    /// with <see cref="Spawn"/>.
    /// </summary>
    public static ProcessStartInfo Quiet(string program) =>
        new(program)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

    /// <summary>
    /// Starts a <see cref="Quiet"/> process: closes its input and drains both its pipes. A bare name is looked up in
    /// <c>PATH</c> only, as Rust does: .NET would look beside this program and in the current directory first. .NET-only.
    /// </summary>
    /// <exception cref="Win32Exception">The program could not be run.</exception>
    public static Process Spawn(ProcessStartInfo command)
    {
        if (Path.GetFileName(command.FileName) == command.FileName)
        {
            command.FileName = OnPath(command.FileName);
        }

        var child = new Process { StartInfo = command };
        try
        {
            child.Start();
            child.StandardInput.Close();
            child.BeginOutputReadLine();
            child.BeginErrorReadLine();
            return child;
        }
        catch
        {
            child.Dispose();
            throw;
        }
    }

    /// <summary>The Android SDKs this machine may have, the ones its environment names first.</summary>
    public static List<string> SdkRoots()
    {
        var roots = new List<string>();
        foreach (var name in (string[])["ANDROID_HOME", "ANDROID_SDK_ROOT"])
        {
            if (Environment.GetEnvironmentVariable(name) is { Length: > 0 } root)
            {
                roots.Add(root);
            }
        }

        if (OperatingSystem.IsWindows())
        {
            if (Environment.GetEnvironmentVariable("LOCALAPPDATA") is { } local)
            {
                roots.Add(Path.Combine(local, "Android", "Sdk"));
            }
        }
        else
        {
            var home = Environment.GetFolderPath(
                Environment.SpecialFolder.UserProfile,
                Environment.SpecialFolderOption.DoNotVerify
            );
            if (home.Length > 0)
            {
                roots.Add(Path.Combine(home, OperatingSystem.IsMacOS() ? "Library/Android/sdk" : "Android/Sdk"));
            }
        }

        return roots;
    }

    /// <summary>A tool of the SDK, or its bare name for <c>PATH</c> to find.</summary>
    public static string SdkTool(string directory, string name)
    {
        var file = OperatingSystem.IsWindows() ? $"{name}.exe" : name;
        return SdkRoots().Select(root => Path.Combine(root, directory, file)).FirstOrDefault(File.Exists) ?? file;
    }

    public static string AdbBinary() => SdkTool("platform-tools", "adb");

    public static List<Listed> ParseDevices(string list)
    {
        var devices = new List<Listed>();
        foreach (var line in list.Split('\n'))
        {
            var words = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            // `no permissions (...)` is a state of several words, and `host:track-devices` ends a line after the state.
            if (words.Length < 2)
            {
                continue;
            }

            var model = words.Skip(2).FirstOrDefault(word => word.StartsWith("model:", StringComparison.Ordinal));
            devices.Add(new Listed(words[0], words[1], model?["model:".Length..].Replace('_', ' ')));
        }

        return devices;
    }

    /// <summary>Makes one word of a shell command out of any text.</summary>
    public static string Quote(string word) => $"'{word.Replace("'", @"'\''", StringComparison.Ordinal)}'";

    /// <summary>A failure of the device's own command, with what it said.</summary>
    public static DriverFailure Said(Call call, string what, string text) =>
        new(DriverErrorCode.EngineFailure, $"{call.Label}: {what}: {(text.Length == 0 ? "it gave no reason" : text)}");

    internal static string OnPath(string name)
    {
        var file = OperatingSystem.IsWindows() && !Path.HasExtension(name) ? $"{name}.exe" : name;
        return (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(Path.IsPathFullyQualified)
            .Select(directory => Path.Combine(directory, file))
            .FirstOrDefault(File.Exists)
            ?? throw new Win32Exception($"{name} is not in PATH");
    }
}

/// <summary>A socket that keeps to a call: it stops when the call is cancelled or out of time, wherever it is in a frame.</summary>
internal sealed class Socket : IDisposable
{
    // Never blocks: every wait is a poll of one slice.
    private readonly System.Net.Sockets.Socket _stream;

    private Socket(System.Net.Sockets.Socket stream) => _stream = stream;

    /// <exception cref="SocketException">No connection came up, which is Rust's inner <c>io::Error</c>.</exception>
    public static Socket Connect(IPEndPoint address, TimeSpan limit, Call call)
    {
        call.Check();
        var left = call.Remaining < limit ? call.Remaining : limit;
        var stream = new System.Net.Sockets.Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            using var expiry = new CancellationTokenSource(
                left > TimeSpan.FromMilliseconds(1) ? left : TimeSpan.FromMilliseconds(1)
            );
            try
            {
                stream.ConnectAsync(address, expiry.Token).AsTask().GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                throw new SocketException((int)SocketError.TimedOut);
            }

            stream.NoDelay = true;
            stream.Blocking = false;
            return new Socket(stream);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <summary>Reads what is there, waiting for the first byte. Zero is the end of the stream.</summary>
    public int ReadSome(Span<byte> buffer, Call call)
    {
        while (true)
        {
            call.Check();
            if (!_stream.Poll(Adb.Slice, SelectMode.SelectRead))
            {
                continue;
            }

            var count = _stream.Receive(buffer, SocketFlags.None, out var error);
            if (error == SocketError.Success)
            {
                if (count == 0)
                {
                    call.Check();
                }

                return count;
            }

            if (Adb.IsSliceOver(error))
            {
                continue;
            }

            // Not an end: whatever ran at the other side may or may not have finished.
            if (error is SocketError.ConnectionReset or SocketError.ConnectionAborted)
            {
                call.Check();
                throw new DriverFailureException(Adb.Closed(call.Label));
            }

            throw new DriverFailureException(
                DriverFailure.Engine($"{call.Label}: reading from ADB failed: {Described(error)}")
            );
        }
    }

    public void ReadExact(Span<byte> buffer, Call call)
    {
        var filled = 0;
        while (filled < buffer.Length)
        {
            var count = ReadSome(buffer[filled..], call);
            if (count == 0)
            {
                throw new DriverFailureException(Adb.Closed(call.Label));
            }

            filled += count;
        }
    }

    /// <summary>That many bytes. Also Rust's <c>array</c>.</summary>
    public byte[] Vec(int length, Call call)
    {
        var bytes = new byte[length];
        ReadExact(bytes, call);
        return bytes;
    }

    public byte[] ReadToEnd(Call call)
    {
        using var bytes = new MemoryStream();
        var chunk = new byte[16 * 1024];
        while (true)
        {
            var count = ReadSome(chunk, call);
            if (count == 0)
            {
                return bytes.ToArray();
            }

            bytes.Write(chunk, 0, count);
        }
    }

    public void WriteAll(ReadOnlySpan<byte> bytes, Call call)
    {
        while (!bytes.IsEmpty)
        {
            call.Check();
            var count = _stream.Send(bytes, SocketFlags.None, out var error);
            if (error == SocketError.Success)
            {
                if (count == 0)
                {
                    throw new DriverFailureException(Adb.Closed(call.Label));
                }

                bytes = bytes[count..];
            }
            else if (Adb.IsSliceOver(error))
            {
                _stream.Poll(Adb.Slice, SelectMode.SelectWrite);
            }
            else if (error is SocketError.Shutdown or SocketError.ConnectionReset or SocketError.ConnectionAborted)
            {
                // `Shutdown` is a broken pipe.
                throw new DriverFailureException(Adb.Closed(call.Label));
            }
            else
            {
                throw new DriverFailureException(
                    DriverFailure.Engine($"{call.Label}: writing to ADB failed: {Described(error)}")
                );
            }
        }
    }

    /// <summary>Whether the other end is still there, without waiting.</summary>
    public bool IsOpen()
    {
        Span<byte> one = stackalloc byte[1];
        var count = _stream.Receive(one, SocketFlags.Peek, out var error);
        return error == SocketError.Success ? count > 0 : error == SocketError.WouldBlock;
    }

    /// <summary>Takes what arrived, without waiting. .NET-only: the non-blocking read of Rust's <c>Shell::has_ended</c>.</summary>
    internal int ReadArrived(Span<byte> buffer, out SocketError error) =>
        _stream.Receive(buffer, SocketFlags.None, out error);

    /// <summary>One request of the smart socket: four hex digits of length, the payload, then <c>OKAY</c> or <c>FAIL</c> and a reason.</summary>
    public void Request(string payload, Call call)
    {
        if (Dispatch(payload, call) is { } failure)
        {
            throw new DriverFailureException(failure);
        }
    }

    /// <summary>
    /// The same, with a request that never ran, which is returned, kept apart from one whose fate is unknown, which is thrown.
    /// </summary>
    public DriverFailure? Dispatch(string payload, Call call)
    {
        var bytes = Encoding.UTF8.GetBytes(payload);
        if (bytes.Length > 0xffff)
        {
            return DriverFailure.InvalidArgument(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{call.Label}: ADB takes a command of at most 65535 bytes, not {bytes.Length}"
                )
            );
        }

        // The server runs nothing it got a part of.
        try
        {
            var digits = bytes.Length.ToString("x4", CultureInfo.InvariantCulture);
            WriteAll([.. Encoding.ASCII.GetBytes(digits), .. bytes], call);
        }
        catch (DriverFailureException unsent)
        {
            return unsent.Failure;
        }

        var answer = Vec(4, call);
        if (answer.AsSpan().SequenceEqual("OKAY"u8))
        {
            return null;
        }

        if (answer.AsSpan().SequenceEqual("FAIL"u8))
        {
            try
            {
                return Adb.Refused(Counted(call), call);
            }
            catch (DriverFailureException failure)
            {
                return failure.Failure;
            }
        }

        throw new DriverFailureException(
            DriverFailure
                .Engine($"{call.Label}: the ADB server answered {Debugged(Encoding.UTF8.GetString(answer))}")
                .WithHint("check that adbHost and adbPort name an ADB server, not a device")
        );
    }

    /// <summary>Four hex digits of length, then the text.</summary>
    public string Counted(Call call)
    {
        var digits = Encoding.Latin1.GetString(Vec(4, call));
        if (!int.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var length))
        {
            throw new DriverFailureException(DriverFailure.Engine($"{call.Label}: the ADB server sent no length"));
        }

        return Encoding.UTF8.GetString(Vec(length, call));
    }

    public void Dispose() => _stream.Dispose();

    private static string Described(SocketError error) => new SocketException((int)error).Message;

    /// <summary>.NET-only: Rust's <c>{:?}</c> of a string.</summary>
    private static string Debugged(string text)
    {
        var debugged = new StringBuilder("\"");
        foreach (var character in text)
        {
            _ = character switch
            {
                '"' => debugged.Append("\\\""),
                '\\' => debugged.Append(@"\\"),
                '\r' => debugged.Append(@"\r"),
                '\n' => debugged.Append(@"\n"),
                '\t' => debugged.Append(@"\t"),
                '\0' => debugged.Append(@"\0"),
                _ when char.IsControl(character) => debugged.Append(
                    CultureInfo.InvariantCulture,
                    $"\\u{{{(int)character:x}}}"
                ),
                _ => debugged.Append(character),
            };
        }

        return debugged.Append('"').ToString();
    }
}

/// <summary>An ADB server: upstream's <c>Server</c>.</summary>
internal sealed record Server
{
    // Sessions that find the server missing at the same time start it once.
    private static readonly SemaphoreSlim Starting = new(1, 1);

    private readonly string _host;
    private readonly ushort _port;

    internal Server(string host, ushort port, bool mayStart)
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
            (named, numbered) = Adb.TcpAddress(socket) is { } address
                ? (address.Host, address.Port)
                : (socket, (ushort?)null);
        }
        else
        {
            named = host ?? envHost;
            numbered = port ?? Adb.Port(envPort);
        }

        return new Server(
            named ?? "127.0.0.1",
            numbered ?? Adb.DefaultPort,
            named is null && (numbered ?? Adb.DefaultPort) == Adb.DefaultPort
        );
    }

    public string Address() => string.Create(CultureInfo.InvariantCulture, $"{_host}:{_port}");

    /// <summary>What tells this server from the usual one, so nothing for that. The names of this machine are all one.</summary>
    public List<string> Qualifiers()
    {
        var qualifiers = new List<string>();
        if (!IsLocal())
        {
            // Only the ASCII letters, as Rust's `to_ascii_lowercase` has it.
            qualifiers.Add(string.Concat(_host.Select(at => char.IsAsciiLetterUpper(at) ? (char)(at | 0x20) : at)));
        }

        if (_port != Adb.DefaultPort)
        {
            qualifiers.Add(_port.ToString(CultureInfo.InvariantCulture));
        }

        return qualifiers;
    }

    /// <summary>Whether the server runs on this machine, and so its emulators do.</summary>
    public bool IsLocal()
    {
        if (Ascii.EqualsIgnoreCase(_host, "localhost"))
        {
            return true;
        }

        if (!IPAddress.TryParse(_host, out var ip))
        {
            return false;
        }

        // As Rust's `IpAddr` reads and judges it: `IPAddress` also takes "127.1", "127.0.0.01", "[::1]" and a zone, and
        // counts an IPv4-mapped loopback.
        return ip.AddressFamily == AddressFamily.InterNetwork
            ? IPAddress.IsLoopback(ip) && ip.ToString() == _host
            : ip.Equals(IPAddress.IPv6Loopback)
                && !_host.StartsWith('[')
                && !_host.Contains('%', StringComparison.Ordinal);
    }

    public Socket Connect(Call call)
    {
        try
        {
            return TryConnect(call);
        }
        catch (SocketException error)
            when (MayStart
                && (
                    error.SocketErrorCode == SocketError.ConnectionRefused
                    || (OperatingSystem.IsWindows() && error.SocketErrorCode == SocketError.TimedOut)
                )
            )
        {
            return Start(call);
        }
        catch (SocketException error)
        {
            call.Check();
            throw new DriverFailureException(Unreachable(call, error.Message));
        }
    }

    /// <summary>The protocol version of the server, in hex.</summary>
    public string Version(Call call) => Query("host:version", call);

    public List<Listed> Devices(Call call) => Adb.ParseDevices(Query("host:devices-l", call));

    /// <summary>
    /// Hands every change of the device list to <paramref name="seen"/>, the present one first, until it answers. The server
    /// pushes them, so nothing polls.
    /// </summary>
    public T TrackDevices<T>(Call call, Func<List<Listed>, T?> seen)
        where T : class
    {
        using var socket = Connect(call);
        socket.Request("host:track-devices", call);
        while (true)
        {
            if (seen(Adb.ParseDevices(socket.Counted(call))) is { } found)
            {
                return found;
            }
        }
    }

    public Device Device(string serial, Call call)
    {
        var features = Query($"host-serial:{serial}:features", call);
        return new Device(this, serial, features.Split(',').Any(feature => feature.Trim() == "abb_exec"));
    }

    private DriverFailure Unreachable(Call call, string error)
    {
        var hint = MayStart
            ? "install Android's platform-tools, then run `adb start-server`"
            : "start the ADB server there, or check adbHost, adbPort, and ADB_SERVER_SOCKET";
        return DriverFailure
            .Engine($"{call.Label}: no ADB server answers at {Address()}: {error}")
            .WithHint(hint)
            .AsRetryable();
    }

    private Socket TryConnect(Call call)
    {
        // Windows drops a connection to a closed port of its own instead of refusing it, so one try tells that no server runs.
        return MayStart && OperatingSystem.IsWindows()
            ? ConnectOnce(Adb.FirstConnectTry, call)
            : Adb.ConnectPersistently(limit => ConnectOnce(limit, call));
    }

    private Socket ConnectOnce(TimeSpan limit, Call call)
    {
        SocketException last = new((int)SocketError.HostNotFound, "the host has no address");
        foreach (var address in Resolve(call))
        {
            try
            {
                return Socket.Connect(new IPEndPoint(address, _port), limit, call);
            }
            catch (SocketException error)
            {
                last = error;
            }
        }

        throw last;
    }

    private IPAddress[] Resolve(Call call)
    {
        call.Check();
        // `Dns` refuses the unspecified addresses, which `adb` and Rust connect to.
        if (IPAddress.TryParse(_host, out var literal))
        {
            return [literal];
        }

        try
        {
            return Dns.GetHostAddressesAsync(_host).WaitAsync(call.Remaining).GetAwaiter().GetResult();
        }
        catch (TimeoutException)
        {
            throw new SocketException((int)SocketError.TimedOut);
        }
        catch (ArgumentException error)
        {
            // Not a host name, such as what `ADB_SERVER_SOCKET` holds when it is no TCP address.
            throw new SocketException((int)SocketError.HostNotFound, error.Message);
        }
    }

    /// <summary>Starts the server. Sessions that find it missing at the same time start it once.</summary>
    [SlopwatchSuppress("SW003", "As upstream: a server that is not up yet is started right after")]
    private Socket Start(Call call)
    {
        while (!Starting.Wait(0))
        {
            call.Wait(Adb.Slice);
        }

        try
        {
            try
            {
                return TryConnect(call);
            }
            catch (SocketException)
            {
                // Still missing.
            }

            RunStartServer(call);
            try
            {
                return TryConnect(call);
            }
            catch (SocketException error)
            {
                throw new DriverFailureException(Unreachable(call, error.Message));
            }
        }
        finally
        {
            Starting.Release();
        }
    }

    private void RunStartServer(Call call)
    {
        var adb = Adb.AdbBinary();
        var command = Adb.Quiet(adb);
        command.ArgumentList.Add("start-server");
        Process child;
        try
        {
            child = Adb.Spawn(command);
        }
        catch (Win32Exception error)
        {
            throw new DriverFailureException(
                DriverFailure
                    .Engine($"{call.Label}: could not run {adb}: {error.Message}")
                    .WithHint("install Android's platform-tools and set ANDROID_HOME to the SDK that has them")
            );
        }

        using (child)
        {
            // `HasExited` and not `WaitForExit`, which would also wait for the server it leaves behind to close the pipes.
            while (!child.HasExited)
            {
                try
                {
                    call.Wait(Adb.Slice);
                }
                catch (DriverFailureException)
                {
                    child.Kill(entireProcessTree: true);
                    child.WaitForExit(TimeSpan.FromSeconds(5));
                    throw;
                }
            }

            if (child.ExitCode != 0)
            {
                throw new DriverFailureException(
                    Unreachable(
                        call,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"`adb start-server` ended with exit status: {child.ExitCode}"
                        )
                    )
                );
            }
        }
    }

    private string Query(string query, Call call)
    {
        using var socket = Connect(call);
        socket.Request(query, call);
        return socket.Counted(call);
    }
}

/// <summary>One line of the device list.</summary>
/// <param name="Serial">The serial.</param>
/// <param name="State"><c>device</c> when it can be used; otherwise <c>offline</c>, <c>unauthorized</c>, and so on.</param>
/// <param name="Model">The model, when the list names one.</param>
internal sealed record Listed(string Serial, string State, string? Model)
{
    public bool IsReady() => State == "device";
}

/// <summary>What a shell command wrote, and its exit code.</summary>
internal sealed class Output : IEquatable<Output>
{
    public Output() { }

    public Output(ReadOnlySpan<byte> stdout, ReadOnlySpan<byte> stderr, byte code)
    {
        Stdout.AddRange(stdout);
        Stderr.AddRange(stderr);
        Code = code;
    }

    public List<byte> Stdout { get; } = [];

    public List<byte> Stderr { get; } = [];

    public byte Code { get; set; }

    /// <summary>Both streams as text, which is how a command reports what went wrong.</summary>
    public string Text()
    {
        var stdout = Encoding.UTF8.GetString(CollectionsMarshal.AsSpan(Stdout)).Trim();
        var stderr = Encoding.UTF8.GetString(CollectionsMarshal.AsSpan(Stderr)).Trim();
        return $"{stdout}\n{stderr}".Trim();
    }

    public bool Equals(Output? other) =>
        other is not null
        && Code == other.Code
        && Stdout.SequenceEqual(other.Stdout)
        && Stderr.SequenceEqual(other.Stderr);

    public override bool Equals(object? obj) => Equals(obj as Output);

    public override int GetHashCode() => HashCode.Combine(Stdout.Count, Stderr.Count, Code);
}

/// <summary>A device an ADB server reaches.</summary>
internal sealed record Device
{
    internal Device(Server server, string serial, bool abb)
    {
        Server = server;
        Serial = serial;
        Abb = abb;
    }

    public string Serial { get; }

    public Server Server { get; }

    /// <summary>adbd runs a system service's command itself, with no shell and no process. Android 11 and later.</summary>
    public bool Abb { get; init; }

    /// <summary>Opens a service of the device, and answers with its stream.</summary>
    public Socket Open(string service, Call call)
    {
        var socket = Reach(call);
        try
        {
            socket.Request(service, call);
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>Runs a shell command, and answers with its output and its exit code.</summary>
    public Output Shell(string command, Call call)
    {
        using var shell = Start(command, call);
        return shell.Wait(call);
    }

    /// <summary>Runs a shell command that changes something, so a failure once it was sent is a delivered one.</summary>
    public Output ShellChange(string command, Call call)
    {
        using var socket = Reach(call);
        if (Delivered(() => socket.Dispatch($"shell,v2,raw:{command}", call)) is { } failure)
        {
            throw new DriverFailureException(failure);
        }

        return Delivered(() =>
        {
            socket.WriteAll(Android.Shell.CloseStdin, call);
            return new Shell(socket).Wait(call);
        });
    }

    /// <summary>Starts a shell command that runs until it is done or signalled.</summary>
    public Shell Start(string command, Call call)
    {
        var socket = Open($"shell,v2,raw:{command}", call);
        try
        {
            socket.WriteAll(Android.Shell.CloseStdin, call);
            return new Shell(socket);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Runs a system service's command that reads something, as <c>cmd</c> does, and answers with its text. The exit code is
    /// not to be had this way: adbd reports the same one for a success and a failure.
    /// </summary>
    public string Ask(IReadOnlyList<string> arguments, Call call)
    {
        using var socket = Open(CmdService(arguments, call), call);
        return Encoding.UTF8.GetString(socket.ReadToEnd(call)).Trim();
    }

    /// <summary>Runs one that changes something, so a failure once it was sent is a delivered one.</summary>
    public string Cmd(IReadOnlyList<string> arguments, Call call)
    {
        var service = CmdService(arguments, call);
        using var socket = Reach(call);
        if (Delivered(() => socket.Dispatch(service, call)) is { } failure)
        {
            throw new DriverFailureException(failure);
        }

        return Encoding.UTF8.GetString(Delivered(() => socket.ReadToEnd(call))).Trim();
    }

    /// <summary>Runs a command that reads a file from its input, such as an install that streams its APK.</summary>
    [SlopwatchSuppress("SW003", "As upstream: a refusal without a readable reason keeps the generic one")]
    public string CmdWithFile(IReadOnlyList<string> arguments, Stream file, long size, Call call)
    {
        using var socket = Open(CmdService(arguments, call), call);
        var chunk = new byte[Adb.SyncChunk];
        var left = size;
        while (left > 0)
        {
            call.Check();
            int count;
            try
            {
                count = file.Read(chunk, 0, (int)Math.Min(chunk.Length, left));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                throw new DriverFailureException(
                    DriverFailure.Engine($"{call.Label}: could not read the file: {error.Message}")
                );
            }

            if (count == 0)
            {
                throw new DriverFailureException(
                    DriverFailure.Engine($"{call.Label}: the file got shorter while it was read")
                );
            }

            try
            {
                socket.WriteAll(chunk.AsSpan(0, count), call);
            }
            catch (DriverFailureException failure)
            {
                // The command ended before it read everything, and says why.
                call.Check();
                var reason = "";
                try
                {
                    reason = Encoding.UTF8.GetString(socket.ReadToEnd(call)).Trim();
                }
                catch (DriverFailureException)
                {
                    // No reason to be had.
                }

                if (reason.Length > 0)
                {
                    return reason;
                }

                // It cannot have used a file it did not get to the end of.
                var unknown = left == count;
                throw new DriverFailureException(unknown ? failure.Failure.AsDelivered() : failure.Failure);
            }

            left -= count;
        }

        return Encoding.UTF8.GetString(Delivered(() => socket.ReadToEnd(call))).Trim();
    }

    public Sync Sync(Call call) => new(Open("sync:", call));

    private static T Delivered<T>(Func<T> act)
    {
        try
        {
            return act();
        }
        catch (DriverFailureException failure)
        {
            throw new DriverFailureException(failure.Failure.AsDelivered());
        }
    }

    private Socket Reach(Call call)
    {
        var socket = Server.Connect(call);
        try
        {
            socket.Request($"host:transport:{Serial}", call);
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private string CmdService(IReadOnlyList<string> arguments, Call call)
    {
        if (arguments.Any(argument => argument.Contains('\0', StringComparison.Ordinal)))
        {
            throw new DriverFailureException(
                DriverFailure.InvalidArgument($"{call.Label}: an argument holds a NUL character")
            );
        }

        return Abb
            ? $"abb_exec:{string.Join('\0', arguments)}"
            : $"exec:cmd {string.Join(' ', arguments.Select(Adb.Quote))} 2>&1";
    }
}

/// <summary>A running shell command. Its stream is packets: a channel, a little-endian length, and data.</summary>
internal sealed class Shell : IDisposable
{
    private const byte Stdout = 1;
    private const byte Stderr = 2;
    private const byte Exit = 3;

    private readonly Socket _socket;
    private readonly Output _output = new();

    // The part of a packet that arrived.
    private readonly List<byte> _pending = [];
    private bool _ended;

    internal Shell(Socket socket) => _socket = socket;

    /// <summary>A packet of no bytes on the channel that ends the command's input.</summary>
    public static ReadOnlySpan<byte> CloseStdin => [4, 0, 0, 0, 0];

    /// <summary>
    /// Waits for a line with <paramref name="marker"/> in it, and answers with what follows the marker. A command that ends
    /// before it prints one fails with what it said.
    /// </summary>
    public string LineAfter(string marker, Call call)
    {
        while (true)
        {
            var lines = Encoding.UTF8.GetString(CollectionsMarshal.AsSpan(_output.Stdout)).Split('\n');
            // The last piece has no line end yet.
            foreach (var line in lines.AsSpan(0, lines.Length - 1))
            {
                // The line end is part of the line, as Rust's `split_inclusive` has it.
                var whole = $"{line}\n";
                var at = whole.IndexOf(marker, StringComparison.Ordinal);
                if (at >= 0)
                {
                    return whole[(at + marker.Length)..].Trim();
                }
            }

            if (_ended)
            {
                throw new DriverFailureException(
                    DriverFailure.Engine($"{call.Label}: the command on the device ended: {_output.Text()}")
                );
            }

            Advance(call);
        }
    }

    /// <summary>Whether the command was seen to end, which a lost connection does not tell.</summary>
    public bool HasExited() => _ended;

    /// <summary>Whether the command ended, without waiting for it.</summary>
    public bool HasEnded()
    {
        if (_ended)
        {
            return true;
        }

        var chunk = new byte[4096];
        var count = _socket.ReadArrived(chunk, out var error);
        if (error != SocketError.Success)
        {
            return error != SocketError.WouldBlock;
        }

        if (count == 0)
        {
            return true;
        }

        _pending.AddRange(chunk.AsSpan(0, count));
        return Unpack();
    }

    /// <summary>Waits for the end, and answers with what the command wrote.</summary>
    internal Output Wait(Call call) => WaitEnd(call);

    /// <summary>Waits for the end, and can be asked again when the call runs out first.</summary>
    public Output WaitEnd(Call call)
    {
        while (!Advance(call)) { }

        return _output;
    }

    public void Dispose() => _socket.Dispose();

    // Takes in what arrived, waiting for something. True once the command ended.
    private bool Advance(Call call)
    {
        if (_ended)
        {
            return true;
        }

        var chunk = new byte[16 * 1024];
        var count = _socket.ReadSome(chunk, call);
        if (count == 0)
        {
            throw new DriverFailureException(Adb.Closed(call.Label));
        }

        _pending.AddRange(chunk.AsSpan(0, count));
        return Unpack();
    }

    private bool Unpack()
    {
        var at = 0;
        var pending = CollectionsMarshal.AsSpan(_pending);
        while (pending.Length - at >= 5)
        {
            var length = BinaryPrimitives.ReadUInt32LittleEndian(pending[(at + 1)..]);
            if (length > pending.Length - at - 5)
            {
                break;
            }

            var data = pending.Slice(at + 5, (int)length);
            switch (pending[at])
            {
                case Stdout:
                    _output.Stdout.AddRange(data);
                    break;
                case Stderr:
                    _output.Stderr.AddRange(data);
                    break;
                case Exit:
                    _output.Code = data.IsEmpty ? byte.MaxValue : data[0];
                    _ended = true;
                    break;
            }

            at += 5 + (int)length;
        }

        _pending.RemoveRange(0, at);
        return _ended;
    }
}

/// <summary>A file transfer session, good for any number of files.</summary>
internal sealed class Sync : IDisposable
{
    private readonly Socket _socket;

    internal Sync(Socket socket) => _socket = socket;

    /// <summary>The size of a file, or null when it is not there. Files past 4 GB wrap.</summary>
    public uint? Size(string path, Call call)
    {
        _socket.WriteAll(Packet("STAT"u8, Encoding.UTF8.GetBytes(path)), call);
        // The id, the mode, the size and the time.
        var answer = _socket.Vec(16, call);
        return answer.AsSpan(4, 4).ContainsAnyExcept((byte)0)
            ? BinaryPrimitives.ReadUInt32LittleEndian(answer.AsSpan(8))
            : null;
    }

    /// <summary>
    /// Copies a file to the device, whose refusal is returned, kept apart from a transfer that got lost, which is thrown.
    /// </summary>
    public DriverFailure? Push(ReadOnlySpan<byte> data, string path, uint mode, Call call)
    {
        const uint RegularFile = 0x8000; // 0o100_000
        using var frames = new MemoryStream();
        frames.Write(
            Packet(
                "SEND"u8,
                Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{path},{RegularFile | mode}"))
            )
        );
        for (var at = 0; at < data.Length; at += Adb.SyncChunk)
        {
            frames.Write(Packet("DATA"u8, data.Slice(at, Math.Min(Adb.SyncChunk, data.Length - at))));
        }

        var done = new byte[8];
        "DONE"u8.CopyTo(done);
        BinaryPrimitives.WriteUInt32LittleEndian(done.AsSpan(4), (uint)DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        frames.Write(done);
        _socket.WriteAll(frames.ToArray(), call);
        var (id, length) = Header(call);
        return id == "OKAY" ? null : Refusal(id, length, call);
    }

    /// <summary>Copies a file of the device to this machine.</summary>
    public void Pull(string path, string to, Call call)
    {
        DriverFailureException Unwritable(Exception error) =>
            new(DriverFailure.Engine($"{call.Label}: could not write {to}: {error.Message}"));

        T Written<T>(Func<T> write)
        {
            try
            {
                return write();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                throw Unwritable(error);
            }
        }

        // Unbuffered, as Rust's `File` is: closing after a failed write must not write again, and throw over the failure.
        using var file = Written(() => new FileStream(to, FileMode.Create, FileAccess.Write, FileShare.None, 0));
        _socket.WriteAll(Packet("RECV"u8, Encoding.UTF8.GetBytes(path)), call);
        while (true)
        {
            var (id, length) = Header(call);
            if (id == "DATA" && length <= Adb.SyncChunk)
            {
                var data = _socket.Vec((int)length, call);
                Written(() =>
                {
                    file.Write(data);
                    return true;
                });
            }
            else if (id == "DONE")
            {
                Written(() =>
                {
                    file.Flush();
                    return true;
                });
                return;
            }
            else
            {
                throw new DriverFailureException(Refusal(id, length, call));
            }
        }
    }

    public void Dispose() => _socket.Dispose();

    private static byte[] Packet(ReadOnlySpan<byte> id, ReadOnlySpan<byte> payload)
    {
        var packet = new byte[8 + payload.Length];
        id.CopyTo(packet);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(4), (uint)payload.Length);
        payload.CopyTo(packet.AsSpan(8));
        return packet;
    }

    private (string Id, uint Length) Header(Call call)
    {
        var header = _socket.Vec(8, call);
        return (Encoding.Latin1.GetString(header, 0, 4), BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4)));
    }

    // What the device says against a transfer, as long as it says something.
    private DriverFailure Refusal(string id, uint length, Call call)
    {
        if (id != "FAIL" || length > Adb.MostReason)
        {
            throw new DriverFailureException(DriverFailure.Engine($"{call.Label}: the file transfer lost its place"));
        }

        var reason = _socket.Vec((int)length, call);
        return DriverFailure.Engine($"{call.Label}: {Encoding.UTF8.GetString(reason)}");
    }
}
