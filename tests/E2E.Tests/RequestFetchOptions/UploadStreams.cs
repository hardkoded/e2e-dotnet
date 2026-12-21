// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace E2E.Tests.RequestFetchOptions;

/// <summary>A stream that yields its chunks as they are read, one per read call, so a split UTF-8 character crosses reads.</summary>
internal sealed class ChunkedBytesStream(IReadOnlyList<byte[]> chunks) : Stream
{
    private int _index;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException("The fixture reads streams asynchronously");

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (_index >= chunks.Count)
        {
            return ValueTask.FromResult(0);
        }

        var chunk = chunks[_index++];
        chunk.CopyTo(buffer);
        return ValueTask.FromResult(chunk.Length);
    }

    public override void Flush() { }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}

/// <summary>
/// A stream whose first read yields <c>first</c>, whose second waits for <see cref="Resume"/> before it yields <c>last</c>, and whose third
/// is the end: an upload the test can hold open after the first chunk.
/// </summary>
internal sealed class GateStream(string first, string last) : Stream
{
    private int _reads;

    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException("The fixture reads streams asynchronously");

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        switch (_reads++)
        {
            case 0:
                Started.TrySetResult();
                return Copy(Encoding.UTF8.GetBytes(first), buffer);
            case 1:
                await Resume.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
                return Copy(Encoding.UTF8.GetBytes(last), buffer);
            default:
                return 0;
        }
    }

    private static int Copy(byte[] bytes, Memory<byte> buffer)
    {
        bytes.CopyTo(buffer);
        return bytes.Length;
    }

    public override void Flush() { }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}

/// <summary>A stream that yields <c>first</c> when given one, then never finishes a read, even when the fixture cancels it.</summary>
internal sealed class StalledStream(bool throwOnDispose = false, string? first = null) : Stream
{
    private readonly TaskCompletionSource<int> _pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _disposed;
    private int _reads;

    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public int DisposeCount => Volatile.Read(ref _disposed);

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        throw new NotSupportedException("The fixture reads streams asynchronously");

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (first is not null && Interlocked.Increment(ref _reads) == 1)
        {
            var bytes = Encoding.UTF8.GetBytes(first);
            bytes.CopyTo(buffer);
            return ValueTask.FromResult(bytes.Length);
        }

        Started.TrySetResult();
        return new ValueTask<int>(_pending.Task);
    }

    public override void Flush() { }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        Interlocked.Increment(ref _disposed);
        if (disposing && throwOnDispose)
        {
            throw new InvalidOperationException("cleanup never settles");
        }

        base.Dispose(disposing);
    }
}

/// <summary>A stream whose every read fails with <see cref="Reason"/>.</summary>
internal sealed class ThrowingStream(Exception reason) : Stream
{
    private int _disposed;

    public Exception Reason { get; } = reason;

    public int DisposeCount => Volatile.Read(ref _disposed);

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) => throw Reason;

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        ValueTask.FromException<int>(Reason);

    public override void Flush() { }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        Interlocked.Increment(ref _disposed);
        base.Dispose(disposing);
    }
}

/// <summary>A loopback server that accepts requests and keeps the connection open without answering, for stalled-upload tests.</summary>
internal sealed class SilentServer : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _accepting;
    private readonly ConcurrentDictionary<TcpClient, byte> _clients = new();
    private readonly bool _redirectOnData;

    public SilentServer(bool redirectOnData = false)
    {
        _redirectOnData = redirectOnData;
        _listener.Start();
        Url =
            "http://127.0.0.1:"
            + ((IPEndPoint)_listener.LocalEndpoint).Port.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + "/upload";
        _accepting = Task.Run(AcceptAsync);
    }

    public string Url { get; }

    [SlopwatchSuppress("SW003", "Best-effort loopback test server cleanup: the listener stopping ends the accept loop")]
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        _listener.Stop();
        foreach (var client in _clients.Keys)
        {
            client.Dispose();
        }

        try
        {
            await _accepting.ConfigureAwait(false);
        }
        catch (Exception)
        {
            // The listener stopping ends the accept loop.
        }

        _stop.Dispose();
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
            }
            catch (Exception)
            {
                return;
            }

            _clients[client] = 0;
            _ = Task.Run(() => DrainAsync(client), CancellationToken.None);
        }
    }

    [SlopwatchSuppress(
        "SW003",
        "The loopback test server drains the client until it closes or cancels the upload; the test checks the client's outcome"
    )]
    private async Task DrainAsync(TcpClient client)
    {
        try
        {
            var buffer = new byte[4096];
            var answered = false;
            while (await client.GetStream().ReadAsync(buffer).ConfigureAwait(false) > 0)
            {
                if (_redirectOnData && !answered)
                {
                    answered = true;
                    await client
                        .GetStream()
                        .WriteAsync(
                            Encoding.ASCII.GetBytes(
                                "HTTP/1.1 302 Found\r\nLocation: /next\r\nContent-Length: 10\r\n\r\n"
                            )
                        )
                        .ConfigureAwait(false);
                }
            }
        }
        catch (Exception)
        {
            // The client closed or cancelled.
        }
        finally
        {
            _clients.TryRemove(client, out _);
            client.Dispose();
        }
    }
}
