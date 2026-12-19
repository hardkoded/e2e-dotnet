// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Xunit;

namespace E2E.Tests.BlobFile;

/// <summary><c>writeBlob</c>: a Blob or chunks streamed into a file, and what it leaves behind when the write stops part-way (upstream's <c>blob.test.ts</c>).</summary>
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
        var cancelled = false;
        IEnumerable<ReadOnlyMemory<byte>> Chunks()
        {
            try
            {
                for (var sent = 1; ; sent++)
                {
                    // The second chunk is made once the first is written: abort between them.
                    if (sent == 2)
                    {
                        controller.Cancel();
                    }

                    yield return Enumerable.Repeat((byte)sent, 1024).ToArray();
                }
            }
            finally
            {
                cancelled = true;
            }
        }

        var file = Path.Combine(dir, "aborted.webm");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            E2E.Internal.BlobFile.WriteBlobAsync(file, Chunks(), cancellationToken: controller.Token)
        );
        Assert.False(File.Exists(file));
        Assert.True(cancelled);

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
}
