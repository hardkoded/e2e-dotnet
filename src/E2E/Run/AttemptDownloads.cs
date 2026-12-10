// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E;

/// <summary>
/// The files an app downloads, as an attempt keeps them (upstream's <c>run/downloads.ts</c>; named apart from <c>E2E.Decision</c>'s <c>Downloads</c>): each one is copied under the attempt's
/// <c>downloads</c> folder and registered there. The sink redacts a text download against the session's secret ledger.
/// </summary>
internal static class AttemptDownloads
{
    /// <summary>
    /// The extensions a download keeps, so its media type (and whether it is text to scan) reads off its name. Only these: the page chose
    /// the suggested name, and an extension of its own (<c>report.sk_live_...</c>) would carry what the page put there into a report path.
    /// Any other keeps no extension (upstream's <c>KEPT_EXTENSIONS</c>).
    /// </summary>
    private static readonly HashSet<string> KeptExtensions = new(StringComparer.Ordinal)
    {
        ".7z",
        ".avif",
        ".bin",
        ".bmp",
        ".bz2",
        ".css",
        ".csv",
        ".doc",
        ".docx",
        ".epub",
        ".gif",
        ".gz",
        ".htm",
        ".html",
        ".ics",
        ".jpeg",
        ".jpg",
        ".js",
        ".json",
        ".jsonl",
        ".log",
        ".md",
        ".mov",
        ".mp3",
        ".mp4",
        ".ndjson",
        ".odp",
        ".ods",
        ".odt",
        ".ogg",
        ".pdf",
        ".png",
        ".ppt",
        ".pptx",
        ".rtf",
        ".svg",
        ".tar",
        ".tgz",
        ".tif",
        ".tiff",
        ".tsv",
        ".txt",
        ".vcf",
        ".wav",
        ".webm",
        ".webp",
        ".xls",
        ".xlsx",
        ".xml",
        ".xz",
        ".yaml",
        ".yml",
        ".zip",
    };

    /// <summary>
    /// Copies <paramref name="download"/> to the next free <c>downloads/NNN.ext</c> under <paramref name="artifactsDir"/> (upstream's
    /// <c>routeDownloads</c>), and returns the path relative to it, for the sink to register. The name is the attempt's own: the page chose
    /// the suggested one, and a report path must never carry what the page put there.
    /// </summary>
    public static async Task<string> KeepAsync(
        string artifactsDir,
        BrowserDownload download,
        CancellationToken cancellationToken
    )
    {
        var name = await WriteNumberedAsync(
                Path.Combine(artifactsDir, "downloads"),
                DownloadExtension(download.SuggestedFilename),
                download.AbsolutePath,
                cancellationToken
            )
            .ConfigureAwait(false);
        return "downloads/" + name;
    }

    /// <summary>
    /// The extension a download keeps: one on the allowlist, in lower case, else none. A name that is only an allowlisted extension
    /// (<c>.txt</c>) keeps it too: a text download stored without one would skip the secret scan (upstream's <c>downloadExtension</c>).
    /// </summary>
    internal static string DownloadExtension(string suggested)
    {
        var name = suggested.Replace('\\', '/');
        var baseName = name[(name.LastIndexOf('/') + 1)..].ToLowerInvariant();
        if (KeptExtensions.Contains(baseName))
        {
            return baseName;
        }

        var dot = baseName.LastIndexOf('.');
        // A name with no dot, or only a leading one, has no extension.
        var extension = dot > 0 ? baseName[dot..] : "";
        return KeptExtensions.Contains(extension) ? extension : "";
    }

    /// <summary>
    /// Copies <paramref name="source"/> to the next free <c>NNN.ext</c> in <paramref name="directory"/>, exclusively: one past the highest
    /// number there, and further while a name is taken, so two writers of one directory never share a name (upstream's
    /// <c>writeNumbered</c>).
    /// </summary>
    internal static async Task<string> WriteNumberedAsync(
        string directory,
        string extension,
        string source,
        CancellationToken cancellationToken
    )
    {
        Directory.CreateDirectory(directory);
        var highest = Directory
            .EnumerateFileSystemEntries(directory)
            .Select(entry => LeadingNumber(Path.GetFileName(entry)))
            .Aggregate(0L, (most, number) => number is { } value && value > most ? value : most);
        for (var index = highest + 1; ; index++)
        {
            var name = index.ToString("D3", System.Globalization.CultureInfo.InvariantCulture) + extension;
            FileStream destination;
            try
            {
                destination = new FileStream(
                    Path.Combine(directory, name),
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    81920,
                    useAsync: true
                );
            }
            catch (IOException) when (File.Exists(Path.Combine(directory, name)))
            {
                // Taken by another writer between the listing and the open: the next number.
                continue;
            }

            var kept = false;
            try
            {
                await using (destination.ConfigureAwait(false))
                {
                    var input = new FileStream(
                        source,
                        FileMode.Open,
                        FileAccess.Read,
                        FileShare.ReadWrite | FileShare.Delete,
                        81920,
                        useAsync: true
                    );
                    await using (input.ConfigureAwait(false))
                    {
                        try
                        {
                            await input.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
                        }
                        catch
                        {
                            // Empty the file before the delete below, so a delete that fails leaves no unredacted bytes in the report.
                            Truncate(destination);
                            throw;
                        }
                    }
                }

                kept = true;
            }
            finally
            {
                // A partial copy is never registered, so the sink would never redact it: only this call's own file goes.
                if (!kept)
                {
                    TryDelete(Path.Combine(directory, name));
                }
            }

            return name;
        }
    }

    private static void Truncate(FileStream file)
    {
        try
        {
            file.SetLength(0);
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or ObjectDisposedException)
        {
            // The delete that follows is the next attempt.
            _ = ex;
        }
    }

    private static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nothing more to do: the original failure is the one the caller sees.
            _ = ex;
        }
    }

    // `Number.parseInt` of upstream: the digits a name starts with.
    private static long? LeadingNumber(string name)
    {
        var length = 0;
        while (length < name.Length && name[length] is >= '0' and <= '9')
        {
            length++;
        }

        return
            length > 0
            && long.TryParse(
                name[..length],
                System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,
                out var number
            )
            ? number
            : null;
    }
}
