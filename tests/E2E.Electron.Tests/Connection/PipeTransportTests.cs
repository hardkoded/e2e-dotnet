// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Electron.Cdp;

namespace E2E.Electron.Tests.Connection;

/// <summary>Ported from <c>describe('pipeTransport')</c> in upstream's <c>packages/electron/tests/unit/connection.test.ts</c>.</summary>
public sealed class PipeTransportTests
{
    [Fact]
    public async Task Ends_each_message_with_a_NUL_and_reads_messages_split_or_joined_across_chunks()
    {
        using var toBrowser = new MemoryStream();
        using var fromBrowser = new BlockingChunkStream();
        var transport = Transports.PipeTransport(toBrowser, fromBrowser);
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
        transport.Send("{\"id\":1}");
        Assert.Equal("{\"id\":1}\0", Encoding.UTF8.GetString(toBrowser.ToArray()));
        fromBrowser.Push(Encoding.UTF8.GetBytes("{\"a\":1}\0{\"b\":"));
        fromBrowser.Push(Encoding.UTF8.GetBytes("\"é\"}\0"));
        // Ending the input waits for the reader to finish both chunks, so a duplicate frame would show in the list.
        fromBrowser.Complete();
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(["{\"a\":1}", "{\"b\":\"é\"}"], received);
        transport.Close();
    }

    /// <summary>A read end that hands out the chunks the test pushes, one per read.</summary>
    private sealed class BlockingChunkStream : Stream
    {
        private readonly System.Threading.Channels.Channel<byte[]> _chunks =
            System.Threading.Channels.Channel.CreateUnbounded<byte[]>();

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
            catch (System.Threading.Channels.ChannelClosedException)
            {
                return 0;
            }
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            _chunks.Writer.TryComplete();
            base.Dispose(disposing);
        }
    }
}
