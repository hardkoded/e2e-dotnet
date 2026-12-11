// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
using E2E.Reports;

namespace E2E;

/// <summary>
/// The files an app downloads, as an attempt keeps them (upstream's <c>run/downloads.ts</c>; named apart from <c>E2E.Decision</c>'s <c>Downloads</c>): each one the engine reported is copied under the attempt's
/// <c>downloads</c> folder and registered there, a text download redacted against the session's secret ledger before it is written, so the sink never scans it again.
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
    /// Sends every download <paramref name="route"/> hands it to <paramref name="sink"/>: written to <c>downloads/NNN.ext</c>, then
    /// registered, then the captured step given its artifact id (upstream's <c>routeDownloads</c>). The name is the attempt's own:
    /// the page chose the suggested one, and a report path must never carry what the page put there. <c>NNN</c> follows the highest
    /// number already in the directory, so the members of a serial group, which share it, never write over one another's.
    /// <paramref name="ledger"/> is the session's, read as each download is written. In the port the session's route is the
    /// <see cref="EngineAttemptContext.Download"/> callback the engine awaits (.NET-only shape: upstream's <c>session.downloads.route</c>
    /// over a <c>Blob</c>), and an <see cref="EngineDownload"/> names the engine's own copy instead.
    /// </summary>
    public static void RouteDownloads(
        Action<Func<EngineDownload, Task>> route,
        IArtifactSink sink,
        Func<CapturedAttachment> captureAttach,
        Func<Redactor?> ledger
    )
    {
        ArgumentNullException.ThrowIfNull(route);
        ArgumentNullException.ThrowIfNull(sink);
        ArgumentNullException.ThrowIfNull(captureAttach);
        ArgumentNullException.ThrowIfNull(ledger);
        route(download =>
        {
            // Capture the active step synchronously when the download event fires, before the async copy lets the wait return.
            var captured = captureAttach();
            return RouteDownloadAsync(sink, captured, ledger, download);
        });
    }

    /// <summary>
    /// Writes one download the engine reported to <paramref name="sink"/> and registers it, under the step <paramref name="captured"/>
    /// caught when the event fired. A text download is scanned against <paramref name="ledger"/> before it is written, and the sink is
    /// handed the label that scan earned, so it never scans the written file again (upstream's <c>redactDownloadBlob</c> over the
    /// file the engine saved, in place of its <c>Blob</c>). The label is absent when nothing was scanned, which leaves it to the sink.
    /// </summary>
    internal static async Task RouteDownloadAsync(
        IArtifactSink sink,
        CapturedAttachment captured,
        Func<Redactor?> ledger,
        EngineDownload download
    )
    {
        var extension = DownloadExtension(download.SuggestedFilename);
        var name = await WriteNumberedAsync(
                Path.Combine(sink.Dir, "downloads"),
                extension,
                download.Path,
                CancellationToken.None
            )
            .ConfigureAwait(false);
        var relative = "downloads/" + name;

        // Named by its extension alone, which is all that says whether it is text to scan.
        ArtifactRedaction? redaction = null;
        var redactor = ledger();
        if (
            redactor is not null
            && Secrecy.RedactsDownloads(redactor)
            && ArtifactPaths.IsTextLike(ArtifactPaths.MediaTypeFor("download" + extension))
        )
        {
            redaction = ArtifactPaths.RedactDownload(Path.Combine(sink.Dir, relative), redactor);
        }

        captured.Attach(
            sink.Register(
                ArtifactKind.Download,
                relative,
                new ArtifactRegistration { StepId = captured.StepId, Redaction = redaction }
            )
        );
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
            var target = Path.Combine(directory, name);
            try
            {
                // Reserves the number with an empty file, so two writers never share one.
                using var reserved = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            }
            catch (IOException) when (File.Exists(target))
            {
                // Taken by another writer between the listing and the open: the next number.
                continue;
            }

            // The bytes are copied beside the source, outside the report, and move in only once whole: a failed copy leaves nothing
            // unredacted in the results directory, where the sink would never scan it.
            var staged = Path.Combine(
                Path.GetDirectoryName(Path.GetFullPath(source))!,
                "." + Guid.NewGuid().ToString("N") + ".copy"
            );
            var kept = false;
            try
            {
                var output = new FileStream(
                    staged,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    81920,
                    useAsync: true
                );
                await using (output.ConfigureAwait(false))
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
                        await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
                    }
                }

                File.Move(staged, target, overwrite: true);
                kept = true;
            }
            finally
            {
                TryDelete(staged);
                if (!kept)
                {
                    // The reservation is empty unless the move fell back to a copy across file systems and failed part way.
                    RemovePartial(target);
                }
            }

            return name;
        }
    }

    /// <summary>
    /// Removes what a failed call left at <paramref name="file"/>, which the sink never redacts. When it cannot be deleted its bytes are
    /// emptied by reopening it; when neither works the call fails, since an unredacted file would stay in the report.
    /// </summary>
    private static void RemovePartial(string file)
    {
        try
        {
            File.Delete(file);
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Emptied below.
            _ = ex;
        }

        try
        {
            using var emptied = new FileStream(
                file,
                FileMode.Truncate,
                FileAccess.Write,
                FileShare.ReadWrite | FileShare.Delete
            );
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new IOException($"the partial copy of a download could not be removed or emptied: {file}", ex);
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
            // Best effort: a staged file lives beside the source and goes with the session; an empty reservation holds no bytes.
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
