// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>
/// Binary data an engine hands over with a media type and no file path: the .NET equivalent of the <c>Blob</c> upstream's engine
/// contract uses for screenshots, video segments, and saved state. Backed by bytes in memory, or by a file the harness streams
/// without reading it whole (upstream's <c>openAsBlob</c>); an engine keeps such a file until its handle is disposed.
/// </summary>
public sealed class Blob
{
    private readonly byte[]? _bytes;
    private readonly string? _file;
    private readonly Func<Stream>? _open;

    private Blob(byte[]? bytes, string? file, long size, string type, Func<Stream>? open = null)
    {
        _bytes = bytes;
        _file = file;
        _open = open;
        Size = size;
        Type = type;
    }

    /// <summary>The media type, as the engine gave it: <c>video/webm</c>, or <c>video/webm;codecs=vp9</c>.</summary>
    public string Type { get; }

    /// <summary>The length in bytes, as it was when the blob was made.</summary>
    public long Size { get; }

    /// <summary>A blob over a copy of <paramref name="bytes"/>, as upstream's <c>Blob</c> takes its parts.</summary>
    public static Blob FromBytes(byte[] bytes, string type = "")
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return new Blob([.. bytes], null, bytes.Length, type ?? "");
    }

    /// <summary>A blob over the file at <paramref name="file"/>, read when it is streamed (upstream's <c>openAsBlob</c>).</summary>
    public static Blob OpenAsBlob(string file, string type = "")
    {
        ArgumentException.ThrowIfNullOrEmpty(file);
        return new Blob(null, file, new FileInfo(file).Length, type ?? "");
    }

    /// <summary>A blob over a stream opened on demand. For tests, which stand in a source that stops part-way.</summary>
    internal static Blob FromSource(Func<Stream> open, long size, string type = "") =>
        new(null, null, size, type, open);

    /// <summary>The file a blob made by <see cref="OpenAsBlob"/> reads; null for one over bytes. For tests, which place where an engine wrote.</summary>
    internal string? SourceFile => _file;

    /// <summary>A stream over the blob's bytes, which the caller disposes.</summary>
    public Stream OpenRead() =>
        _open is not null ? _open()
        : _bytes is not null ? new MemoryStream(_bytes, writable: false)
        : new FileStream(
            _file!,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete,
            bufferSize: 81920,
            useAsync: true
        );

    /// <summary>A copy of every byte of the blob, read into memory.</summary>
    public async Task<byte[]> ToArrayAsync(CancellationToken cancellationToken = default)
    {
        if (_bytes is not null && _open is null)
        {
            return [.. _bytes];
        }

        var stream = OpenRead();
        await using (stream.ConfigureAwait(false))
        {
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory, cancellationToken).ConfigureAwait(false);
            return memory.ToArray();
        }
    }
}
