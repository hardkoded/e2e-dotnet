// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Xunit;

namespace E2E.Tests.BlobFile;

/// <summary><c>writeBlob</c>: a Blob streamed into a file, and what it leaves behind when the write stops part-way (upstream's <c>blob.test.ts</c>).</summary>
public sealed class WriteBlobTests : IDisposable
{
    private readonly List<string> _dirs = [];

    public void Dispose()
    {
        foreach (var dir in _dirs)
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task Writes_every_chunk_of_a_blob()
    {
        var file = Path.Combine(Scratch(), "video.webm");
        var parts = Enumerable
            .Range(0, 64)
            .Select(index => Enumerable.Repeat((byte)index, 64 * 1024).ToArray())
            .ToList();
        var all = parts.SelectMany(part => part).ToArray();
        await E2E.Internal.BlobFile.WriteBlobAsync(file, E2E.Engine.Blob.FromBytes(all));
        Assert.Equal(all, await File.ReadAllBytesAsync(file));
    }

    [Fact]
    public async Task Removes_what_it_wrote_when_the_signal_aborts_and_opens_nothing_on_one_aborted_already()
    {
        var dir = Scratch();
        using var controller = new CancellationTokenSource();
        var sent = 0;
        var stream = new ChunkStream(() =>
        {
            sent++;

            // The second chunk is read once the first is written: abort between them.
            if (sent == 2)
            {
                controller.Cancel();
            }

            return Enumerable.Repeat((byte)sent, 1024).ToArray();
        });
        var blob = E2E.Engine.Blob.FromSource(() => stream, 1024 * 100);
        var file = Path.Combine(dir, "aborted.webm");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            E2E.Internal.BlobFile.WriteBlobAsync(file, blob, cancellationToken: controller.Token)
        );
        Assert.False(File.Exists(file));
        Assert.True(stream.Disposed);

        var never = Path.Combine(dir, "never.webm");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            E2E.Internal.BlobFile.WriteBlobAsync(
                never,
                E2E.Engine.Blob.FromBytes([(byte)'x']),
                cancellationToken: controller.Token
            )
        );
        Assert.False(File.Exists(never));
    }

    [Fact]
    public async Task Leaves_a_file_already_there_alone_when_exclusive()
    {
        var file = Path.Combine(Scratch(), "taken.bin");
        await File.WriteAllTextAsync(file, "kept");
        await Assert.ThrowsAsync<IOException>(() =>
            E2E.Internal.BlobFile.WriteBlobAsync(file, E2E.Engine.Blob.FromBytes("new"u8.ToArray()), exclusive: true)
        );
        Assert.Equal("kept", await File.ReadAllTextAsync(file));
    }

    private string Scratch()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-blob-").FullName;
        _dirs.Add(dir);
        return dir;
    }

    /// <summary>A stream that makes a chunk per read, the way a source that is read as it is written does.</summary>
    private sealed class ChunkStream(Func<byte[]> next) : Stream
    {
        public bool Disposed { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var chunk = next();
            var taken = Math.Min(count, chunk.Length);
            Array.Copy(chunk, 0, buffer, offset, taken);
            return taken;
        }

        public override void Flush() { }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }
}
