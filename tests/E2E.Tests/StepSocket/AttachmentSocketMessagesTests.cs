// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Run;

namespace E2E.Tests.StepSocket;

/// <summary>Upstream's <c>describe('attachment socket messages')</c> of <c>step-socket.test.ts</c>.</summary>
public sealed class AttachmentSocketMessagesTests
{
    [Fact]
    public async Task Reads_complete_messages_when_a_socket_splits_or_joins_lines()
    {
        using var socket = new ChunkStream(
            "{\"type\":\"",
            "detach\"}\n{\"action\":\"next\"}\n{\"action\":\"stop\"}\n",
            "{\"action\":\"rest\"}\n"
        );
        var lines = new List<string>();
        await E2E.Run.StepSocket.ReadSocketLinesAsync(
            socket,
            line =>
            {
                lines.Add(line);
                return lines.Count < 2;
            }
        );
        Assert.Equal(["{\"type\":\"detach\"}", "{\"action\":\"next\"}"], lines);
    }

    private sealed class ChunkStream(params string[] chunks) : Stream
    {
        private int _next;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_next >= chunks.Length)
            {
                return new ValueTask<int>(0);
            }

            var bytes = Encoding.UTF8.GetBytes(chunks[_next++]);
            bytes.CopyTo(buffer);
            return new ValueTask<int>(bytes.Length);
        }

        public override void Flush() { }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
