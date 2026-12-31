// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Threading.Channels;
using E2E.Engine.Cdp;

namespace E2E.Electron.Tests.CdpConnection;

/// <summary>
/// Ported from <c>describe('debugging pipe')</c> in upstream's <c>packages/dom/tests/unit/cdp-connection.test.ts</c>. Not ported: the CBOR
/// <c>it</c>s and <c>resumes writes in order when the browser drains its pipe</c>, since the Electron engine writes JSON and writes it at once.
/// </summary>
public sealed class DebuggingPipeTests
{
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task Rejects_pending_work_once_on_input_failure()
    {
        using var input = new ChunkStream();
        using var output = new MemoryStream();
        var connection = new E2E.Engine.Cdp.Connection(Transports.PipeTransport(output, input));
        var closed = 0;
        connection.OnClose(() => Interlocked.Increment(ref closed));
        var pending = connection.Root.SendAsync("Browser.getVersion");
        input.Fail(new IOException("pipe failed"));
        await RejectsClosed(pending);
        await input.Disposed.WaitAsync(Bound);
        Assert.False(output.CanWrite);
        Assert.Equal(1, closed);
    }

    // Partial: upstream sends the command, then destroys the writer while the reply is pending. A .NET stream reports a broken writer only
    // when it is written to, so this test breaks the writer before the send.
    [Fact]
    public async Task Partial_Rejects_pending_work_once_on_output_failure()
    {
        using var input = new ChunkStream();
        using var output = new BrokenWriteStream();
        var connection = new E2E.Engine.Cdp.Connection(Transports.PipeTransport(output, input));
        var closed = 0;
        connection.OnClose(() => Interlocked.Increment(ref closed));
        var pending = connection.Root.SendAsync("Browser.getVersion");
        await RejectsClosed(pending);
        await input.Disposed.WaitAsync(Bound);
        Assert.False(output.CanWrite);
        Assert.Equal(1, closed);
    }

    [Fact]
    public async Task Ends_each_JSON_message_with_a_NUL_and_reads_messages_split_or_joined_across_chunks()
    {
        using var input = new ChunkStream();
        using var output = new MemoryStream();
        var transport = Transports.PipeTransport(output, input);
        var received = new List<string>();
        var closed = new TaskCompletionSource();
        transport.OnClose(() => closed.TrySetResult());
        transport.OnMessage(message =>
        {
            lock (received)
            {
                received.Add(message);
            }
        });
        transport.Send("""{"id":1,"method":"Browser.getVersion","params":{}}""");
        Assert.Equal(
            "{\"id\":1,\"method\":\"Browser.getVersion\",\"params\":{}}\0",
            Encoding.UTF8.GetString(output.ToArray())
        );
        input.Push(Encoding.UTF8.GetBytes("{\"a\":1}\0{\"b\":"));
        input.Push(Encoding.UTF8.GetBytes("\"é\"}\0"));
        // Ending the input waits for the reader to finish both chunks, so a duplicate frame would show in the list.
        input.Complete();
        await closed.Task.WaitAsync(Bound);
        Assert.Equal(["{\"a\":1}", "{\"b\":\"é\"}"], received);
        transport.Close();
    }

    [Theory]
    [InlineData("{\"id\":1,\"result\"\0")]
    [InlineData("{\"id\":1,\"error\":{\"message\":{\"toString\":1}}}\0")]
    public async Task Closes_the_connection_on_a_JSON_frame_that_does_not_parse_or_has_a_message_no_string(string frame)
    {
        using var input = new ChunkStream();
        using var output = new MemoryStream();
        var connection = new E2E.Engine.Cdp.Connection(Transports.PipeTransport(output, input));
        var pending = connection.Root.SendAsync("Browser.getVersion");
        input.Push(Encoding.UTF8.GetBytes(frame));
        await RejectsClosed(pending);
        Assert.True(connection.IsClosed);
    }

    private static async Task RejectsClosed(Task pending)
    {
        var failure = await Assert.ThrowsAsync<ProtocolError>(() => pending.WaitAsync(Bound));
        Assert.Contains("connection closed", failure.Message);
    }

    /// <summary>A read end that hands out the chunks the test pushes, one per read.</summary>
    private sealed class ChunkStream : Stream
    {
        private readonly Channel<byte[]> _chunks = Channel.CreateUnbounded<byte[]>();
        private readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Disposed => _disposed.Task;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public void Complete() => _chunks.Writer.TryComplete();

        public void Fail(Exception error) => _chunks.Writer.TryComplete(error);

        public void Push(byte[] chunk) => _chunks.Writer.TryWrite(chunk);

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default
        )
        {
            try
            {
                var chunk = await _chunks.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                chunk.CopyTo(buffer);
                return chunk.Length;
            }
            catch (ChannelClosedException closed)
            {
                if (closed.InnerException is IOException failure)
                {
                    throw failure;
                }

                return 0;
            }
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            _chunks.Writer.TryComplete();
            _disposed.TrySetResult();
            base.Dispose(disposing);
        }
    }

    /// <summary>A write end whose reader is gone: upstream's <c>output.destroy(new Error('pipe failed'))</c>.</summary>
    private sealed class BrokenWriteStream : Stream
    {
        private bool _disposed;

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => !_disposed;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() { }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new IOException("pipe failed");

        protected override void Dispose(bool disposing)
        {
            _disposed = true;
            base.Dispose(disposing);
        }
    }
}
