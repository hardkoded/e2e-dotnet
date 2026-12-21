// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers;
using System.IO.Pipes;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace E2E.Internal;

/// <summary>Result of probing a local socket or named pipe (upstream's <c>SocketProbe</c>).</summary>
internal enum SocketProbe
{
    Listening,
    Absent,
    Error,
}

/// <summary>A claim failed because another listener already holds the address or the lock (upstream maps it to <c>RUNNER_BUSY</c>).</summary>
internal sealed class LocalSocketBusyException(Exception? inner = null) : Exception("busy", inner);

/// <summary>Shared local-IPC primitives for background processes (upstream's <c>internal/local-socket.ts</c>).</summary>
internal static class LocalSocket
{
    /// <summary>A claim lock older than this was left by a process killed mid-claim.</summary>
    public static readonly TimeSpan StaleLock = TimeSpan.FromSeconds(10);

    /// <summary>How long a socket reachability probe waits before treating the peer as unresponsive.</summary>
    public static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(2);

    /// <summary>Default ceiling on one buffered IPC line (64 MiB), enough for screenshots while capping memory.</summary>
    public const int DefaultMaxLineBytes = 64 * 1024 * 1024;

    /// <summary>True while <paramref name="lockPath"/> exists and is younger than <see cref="StaleLock"/> (a peer is actively claiming).</summary>
    public static bool IsLockFresh(string lockPath)
    {
        try
        {
            var info = new FileInfo(lockPath);
            return info.Exists && DateTime.UtcNow - info.LastWriteTimeUtc < StaleLock;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>
    /// Ensures <paramref name="dir"/> exists with mode <c>0700</c> and, on POSIX, verifies it is a real directory owned by the
    /// current user with no group/other permissions.
    /// </summary>
    public static string EnsurePrivateDir(string dir, string? envVar = null)
    {
        var envHint = envVar is null ? "" : ", or set " + envVar + " to a private path";
        var full = Path.GetFullPath(dir);
        if (File.Exists(full))
        {
            throw new ConfigurationException(
                "POLICY_DENIED",
                full + " must be a directory, and a file is in the way; remove it" + envHint + " and run again"
            );
        }

        for (var parent = Path.GetDirectoryName(full); parent is not null; parent = Path.GetDirectoryName(parent))
        {
            if (File.Exists(parent))
            {
                throw new ConfigurationException(
                    "POLICY_DENIED",
                    full + " must be a directory, and a file is in the way; remove it" + envHint + " and run again"
                );
            }
        }

        try
        {
            if (OperatingSystem.IsWindows())
            {
                Directory.CreateDirectory(full);
            }
            else
            {
                Directory.CreateDirectory(
                    full,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                );
            }
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            throw new ConfigurationException(
                "POLICY_DENIED",
                full + " must be a directory, and a file is in the way; remove it" + envHint + " and run again",
                cause
            );
        }

        if (!OperatingSystem.IsWindows())
        {
            var info = new DirectoryInfo(full);
            if (
                info.LinkTarget is not null
                || !info.Exists
                || !OwnedByCurrentUser(full)
                || (File.GetUnixFileMode(full) & UnixGroupAndOther) != 0
            )
            {
                throw new ConfigurationException(
                    "POLICY_DENIED",
                    full
                        + " must be a directory only you can open (mode 0700); remove it, fix its permissions"
                        + envHint
                        + " and run again"
                );
            }
        }

        return full;
    }

    private const UnixFileMode UnixGroupAndOther =
        UnixFileMode.GroupRead
        | UnixFileMode.GroupWrite
        | UnixFileMode.GroupExecute
        | UnixFileMode.OtherRead
        | UnixFileMode.OtherWrite
        | UnixFileMode.OtherExecute;

    private static bool OwnedByCurrentUser(string path)
    {
        try
        {
            var buffer = new byte[256];
            if (LStat(path, buffer) != 0)
            {
                return false;
            }

            // st_uid: 4 bytes at offset 16 on macOS; 28 on Linux x64 and 24 on Linux arm64.
            var uid =
                OperatingSystem.IsMacOS() ? BitConverter.ToUInt32(buffer[16..])
                : RuntimeInformation.ProcessArchitecture == Architecture.X64 ? BitConverter.ToUInt32(buffer[28..])
                : BitConverter.ToUInt32(buffer[24..]);
            return uid == GetEffectiveUserId();
        }
        catch (Exception cause) when (cause is DllNotFoundException or EntryPointNotFoundException)
        {
            return true;
        }
    }

    /// <summary>
    /// Probes <paramref name="socket"/> within <paramref name="timeout"/>: <see cref="SocketProbe.Listening"/> when a peer accepts,
    /// <see cref="SocketProbe.Absent"/> only on <c>ENOENT</c> or <c>ECONNREFUSED</c>, and <see cref="SocketProbe.Error"/> on timeouts or
    /// indeterminate errors. Always disposes the probe connection immediately so a wedged peer cannot hold it open.
    /// </summary>
    public static async Task<SocketProbe> ProbeSocketAsync(
        string socket,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    )
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return SocketProbe.Error;
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout ?? ProbeTimeout);
        try
        {
            using var connection = await ConnectLocalSocketAsync(socket, limit.Token).ConfigureAwait(false);
            return SocketProbe.Listening;
        }
        catch (OperationCanceledException)
        {
            return SocketProbe.Error;
        }
        catch (Exception cause) when (IsAbsent(cause))
        {
            return SocketProbe.Absent;
        }
        catch (Exception)
        {
            return SocketProbe.Error;
        }
    }

    /// <summary>Probes whether a process is currently listening on <paramref name="socket"/>.</summary>
    public static async Task<bool> IsSocketListeningAsync(
        string socket,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default
    ) => await ProbeSocketAsync(socket, timeout, cancellationToken).ConfigureAwait(false) == SocketProbe.Listening;

    /// <summary>Whether <paramref name="cause"/> means no peer is listening at the socket (<c>ENOENT</c> or <c>ECONNREFUSED</c>).</summary>
    public static bool IsAbsent(Exception cause)
    {
        if (cause is SocketException socket)
        {
            return socket.SocketErrorCode is SocketError.AddressNotAvailable or SocketError.ConnectionRefused
                || socket.NativeErrorCode is 2 or 61 or 111;
        }

        if (cause is IOException io)
        {
            return io.HResult is 2 or 3 or 61 or 111;
        }

        return false;
    }

    /// <summary>Opens a client connection to a Unix socket or Windows named pipe.</summary>
    public static async Task<Stream> ConnectLocalSocketAsync(string socket, CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsWindows())
        {
            var name = socket.StartsWith(@"\\.\pipe\", StringComparison.Ordinal)
                ? socket[@"\\.\pipe\".Length..]
                : socket;
            var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            try
            {
                await pipe.ConnectAsync(cancellationToken).ConfigureAwait(false);
                return pipe;
            }
            catch
            {
                pipe.Dispose();
                throw;
            }
        }

        var client = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            await client.ConnectAsync(new UnixDomainSocketEndPoint(socket), cancellationToken).ConfigureAwait(false);
            return new NetworkStream(client, ownsSocket: true);
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    /// <summary>A local listener for one socket path or named pipe, owning cleanup of the socket file on POSIX.</summary>
    public abstract class Listener : IAsyncDisposable
    {
        public abstract bool IsListening { get; }

        public abstract Task StartAsync(CancellationToken cancellationToken = default);

        public abstract Task<Stream> AcceptAsync(CancellationToken cancellationToken = default);

        public abstract ValueTask DisposeAsync();
    }

    /// <summary>Creates the listener for <paramref name="socketPath"/>: a Unix domain socket, or a named pipe on Windows.</summary>
    public static Listener CreateListener(string socketPath) =>
        OperatingSystem.IsWindows() ? new PipeListener(socketPath) : new UnixListener(socketPath);

    /// <summary>
    /// Listens on <paramref name="socket"/> under an exclusive <paramref name="lockPath"/> file so two processes starting
    /// concurrently over a dead socket cannot race. Removes the socket on process exit if the server is still listening;
    /// otherwise disposal unlinks it.
    /// </summary>
    public static async Task ClaimSocketAsync(
        Listener server,
        string socket,
        string lockPath,
        string busy,
        Func<string, string> staleLock,
        Func<Task<bool>>? occupied = null,
        Action? claimed = null,
        CancellationToken cancellationToken = default
    )
    {
        FileStream held;
        try
        {
            held = CreateLockFile(lockPath);
        }
        catch (IOException cause) when (File.Exists(lockPath))
        {
            // Never removed here: two starters that both found it stale could both take it.
            if (IsLockFresh(lockPath))
            {
                throw new ConfigurationException("RUNNER_BUSY", busy, cause);
            }

            throw new ConfigurationException("RUNNER_BUSY", staleLock(lockPath), cause);
        }

        try
        {
            if (occupied is not null && await occupied().ConfigureAwait(false))
            {
                throw new ConfigurationException("RUNNER_BUSY", busy);
            }

            try
            {
                await server.StartAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (LocalSocketBusyException cause)
            {
                throw new ConfigurationException("RUNNER_BUSY", busy, cause);
            }

            claimed?.Invoke();
        }
        finally
        {
            held.Dispose();
            TryDelete(lockPath);
        }
    }

    private static FileStream CreateLockFile(string lockPath)
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
        };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        return new FileStream(lockPath, options);
    }

    [SlopwatchSuppress("SW003", "Best-effort cleanup racing another process deleting the same file")]
    internal static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            // A race with another process cleaning up its own file.
        }
    }

    /// <summary>One JSON message <paramref name="read"/> accepts, or null when the line is not one.</summary>
    public static T? ParseLine<T>(string line, Func<JsonElement, T?> read)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(read);
        try
        {
            using var document = JsonDocument.Parse(line);
            return read(document.RootElement);
        }
        catch (Exception cause)
            when (cause is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// Delivers complete lines even when split across chunks. Return false from <paramref name="receive"/> to stop reading.
    /// Disposes <paramref name="socket"/> if a single buffered line exceeds <paramref name="maxBytes"/>.
    /// </summary>
    public static async Task ReadSocketLinesAsync(
        Stream socket,
        Func<string, bool> receive,
        int maxBytes = DefaultMaxLineBytes,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(socket);
        ArgumentNullException.ThrowIfNull(receive);
        var chunk = ArrayPool<byte>.Shared.Rent(8192);
        var pending = new List<byte>();
        try
        {
            while (true)
            {
                int read;
                try
                {
                    read = await socket
                        .ReadAsync(chunk.AsMemory(0, chunk.Length), cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (Exception cause)
                    when (cause is IOException or ObjectDisposedException or OperationCanceledException)
                {
                    return;
                }

                if (read == 0)
                {
                    return;
                }

                var offset = 0;
                while (offset < read)
                {
                    var newline = Array.IndexOf(chunk, (byte)'\n', offset, read - offset);
                    if (newline == -1)
                    {
                        var rest = read - offset;
                        if (pending.Count + rest > maxBytes)
                        {
                            DisposeQuietly(socket);
                            return;
                        }

                        for (var index = offset; index < read; index++)
                        {
                            pending.Add(chunk[index]);
                        }

                        break;
                    }

                    var part = newline - offset;
                    if (pending.Count + part > maxBytes)
                    {
                        DisposeQuietly(socket);
                        return;
                    }

                    var lineBytes = new byte[pending.Count + part];
                    pending.CopyTo(lineBytes, 0);
                    Array.Copy(chunk, offset, lineBytes, pending.Count, part);
                    pending.Clear();
                    offset = newline + 1;
                    var line = Encoding.UTF8.GetString(lineBytes);
                    if (!receive(line))
                    {
                        return;
                    }
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(chunk);
        }
    }

    [SlopwatchSuppress("SW003", "Best-effort stream disposal after the connection is already closed")]
    private static void DisposeQuietly(Stream stream)
    {
        try
        {
            stream.Dispose();
        }
        catch (Exception cause) when (cause is IOException or ObjectDisposedException)
        {
            // Already closed.
        }
    }

    private sealed class UnixListener(string socketPath) : Listener
    {
        private Socket? _socket;
        private bool _started;
        private EventHandler? _removeOnExit;

        public override bool IsListening => _socket is not null && _started;

        public override async Task StartAsync(CancellationToken cancellationToken = default)
        {
            await StartCoreAsync(allowStaleRetry: true).ConfigureAwait(false);
            _removeOnExit = (_, _) =>
            {
                if (_socket is not null)
                {
                    TryDelete(socketPath);
                }
            };
            AppDomain.CurrentDomain.ProcessExit += _removeOnExit;
        }

        private async Task StartCoreAsync(bool allowStaleRetry)
        {
            var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            try
            {
                socket.Bind(new UnixDomainSocketEndPoint(socketPath));
                socket.Listen(64);
                _socket = socket;
                _started = true;
            }
            catch (SocketException cause) when (cause.SocketErrorCode == SocketError.AddressAlreadyInUse)
            {
                socket.Dispose();
                if (allowStaleRetry && await ProbeSocketAsync(socketPath).ConfigureAwait(false) == SocketProbe.Absent)
                {
                    TryDelete(socketPath);
                    await StartCoreAsync(allowStaleRetry: false).ConfigureAwait(false);
                    return;
                }

                throw new LocalSocketBusyException(cause);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        public override async Task<Stream> AcceptAsync(CancellationToken cancellationToken = default)
        {
            var socket = _socket ?? throw new InvalidOperationException("the listener is not started");
            var accepted = await socket.AcceptAsync(cancellationToken).ConfigureAwait(false);
            return new NetworkStream(accepted, ownsSocket: true);
        }

        public override ValueTask DisposeAsync()
        {
            if (_removeOnExit is not null)
            {
                AppDomain.CurrentDomain.ProcessExit -= _removeOnExit;
                _removeOnExit = null;
            }

            if (_socket is not null)
            {
                _socket.Dispose();
                _socket = null;
                TryDelete(socketPath);
            }

            _started = false;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class PipeListener(string socketPath) : Listener
    {
        private readonly string _name = socketPath.StartsWith(@"\\.\pipe\", StringComparison.Ordinal)
            ? socketPath[@"\\.\pipe\".Length..]
            : socketPath;
        private NamedPipeServerStream? _next;
        private bool _started;

        public override bool IsListening => _started;

        public override Task StartAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                _next = CreatePipe();
                _started = true;
                return Task.CompletedTask;
            }
            catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
            {
                throw new LocalSocketBusyException(cause);
            }
        }

        private NamedPipeServerStream CreatePipe() =>
            new(
                _name,
                PipeDirection.InOut,
                NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous
            );

        public override async Task<Stream> AcceptAsync(CancellationToken cancellationToken = default)
        {
            var current = _next ?? throw new InvalidOperationException("the listener is not started");
            try
            {
                await current.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                current.Dispose();
                throw;
            }

            try
            {
                _next = CreatePipe();
            }
            catch (Exception)
            {
                _next = null;
            }

            return current;
        }

        public override ValueTask DisposeAsync()
        {
            _next?.Dispose();
            _next = null;
            _started = false;
            return ValueTask.CompletedTask;
        }
    }

    [DllImport("libc", EntryPoint = "geteuid")]
    private static extern uint GetEffectiveUserId();

    [DllImport("libc", EntryPoint = "lstat", SetLastError = true)]
    private static extern int LStat([MarshalAs(UnmanagedType.LPUTF8Str)] string path, byte[] buffer);
}
