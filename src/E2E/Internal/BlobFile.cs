// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Internal;

/// <summary>Writes a <see cref="Blob"/> to disk (upstream's <c>internal/blob.ts</c>).</summary>
internal static class BlobFile
{
    /// <summary>
    /// Streams <paramref name="blob"/> into a new file at <paramref name="file"/>, chunk by chunk, so a large one (a video) is never
    /// held in memory whole. With <paramref name="exclusive"/> a file already there is an <see cref="IOException"/> and left alone.
    /// A write that fails part-way, or that <paramref name="cancellationToken"/> cancels, removes what it wrote. Upstream's <c>writeBlob</c>.
    /// </summary>
    public static async Task WriteBlobAsync(
        string file,
        Blob blob,
        bool exclusive = false,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var target = new FileStream(
            file,
            exclusive ? FileMode.CreateNew : FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            bufferSize: 81920,
            useAsync: true
        );
        try
        {
            var source = blob.OpenRead();
            await using (source.ConfigureAwait(false))
            {
                await source.CopyToAsync(target, 81920, cancellationToken).ConfigureAwait(false);
            }

            await target.FlushAsync(cancellationToken).ConfigureAwait(false);
            await target.DisposeAsync().ConfigureAwait(false);
        }
        catch
        {
            try
            {
                await target.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The buffered bytes could not be flushed; the file is removed below and the original failure rethrown.
                System.Diagnostics.Debug.WriteLine(ex.Message);
            }

            try
            {
                File.Delete(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The write failure is what the caller needs; a file that cannot be removed is left.
                System.Diagnostics.Debug.WriteLine(ex.Message);
            }

            throw;
        }
    }

    /// <summary>The base media type of <paramref name="blob"/>, lower case and without parameters: <c>video/webm</c> for <c>video/webm;codecs=vp9</c>. Upstream's <c>baseMediaType</c>.</summary>
    public static string BaseMediaType(Blob blob) => blob.Type.Split(';')[0].Trim().ToLowerInvariant();
}
