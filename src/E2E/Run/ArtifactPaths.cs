// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using E2E.Internal;
using E2E.Reports;

namespace E2E;

/// <summary>The names a run's files go by on disk (upstream's <c>run/artifacts.ts</c>, the part a trace page needs).</summary>
internal static partial class ArtifactPaths
{
    /// <summary>
    /// Where an artifact at <paramref name="relativePath"/> under the attempt artifact directory <paramref name="dir"/> lives. A path that
    /// is absolute or climbs out of <paramref name="dir"/> is refused with <c>ENGINE_FAILURE</c> before anything reads, moves, or deletes
    /// it: the paths here are the ones an engine reported (upstream's <c>artifactFile</c>).
    /// </summary>
    public static string ArtifactFile(string dir, string relativePath) =>
        Paths.JoinInside(dir, relativePath) is { } absolute
            ? Path.GetFullPath(absolute)
            : throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"artifact path is outside the attempt's artifact directory: {JsonQuote.Of(relativePath)}",
                retryable: false
            );

    /// <summary>Characters of the test file's name a result's segment keeps.</summary>
    private const int MaxFileSlugChars = 40;

    /// <summary>Cap on the extra scan enabled by provider keys alone. Upstream's <c>MAX_PROVIDER_KEY_DOWNLOAD_BYTES</c>.</summary>
    private const int MaxProviderKeyDownloadBytes = 16 * 1024 * 1024;

    /// <summary>Characters of the title's first words a result's segment keeps.</summary>
    private const int MaxTitleSlugChars = 32;

    /// <summary>
    /// Hex characters of the result id a result's segment ends in. Results whose file and first title words agree differ only in it,
    /// and 32 bits collide within a short search, so it keeps 64.
    /// </summary>
    private const int ResultDigestChars = 16;

    /// <summary>Latin letters NFKD leaves whole, spelled the way a slug reads them.</summary>
    private static readonly Dictionary<char, string> LatinLetters = new()
    {
        ['æ'] = "ae",
        ['ð'] = "d",
        ['đ'] = "d",
        ['ı'] = "i",
        ['ł'] = "l",
        ['ø'] = "o",
        ['œ'] = "oe",
        ['ß'] = "ss",
        ['þ'] = "th",
    };

    [GeneratedRegex(@"(\.e2e)?\.([cm]?[jt]sx?|cs)\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex SourceExtension();

    [GeneratedRegex(@"[^a-z0-9]+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex NotAlphanumeric();

    /// <summary>Characters of a label a screenshot's file name keeps, well inside a file system's 255-byte name limit (upstream's <c>MAX_LABEL_CHARS</c>).</summary>
    private const int MaxLabelChars = 100;

    [GeneratedRegex(@"[^A-Za-z0-9_-]+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex UnsafeInLabel();

    [GeneratedRegex(
        @"^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])\z",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 2000
    )]
    private static partial Regex WindowsDeviceName();

    /// <summary>
    /// Upstream's <c>writeNumberedArtifact</c>: writes <paramref name="bytes"/> into an artifact directory at <paramref name="relative"/>, a
    /// path under it, and returns the path it took: <paramref name="relative"/> itself, or the first free <c>-2</c>, <c>-3</c>, ... before the
    /// extension when that is taken. Each name is created exclusively, so a file an earlier artifact record names is never replaced, even by a
    /// write racing this one across an await.
    /// </summary>
    internal static async Task<string> WriteNumberedArtifactAsync(
        string dir,
        string relative,
        byte[] bytes,
        CancellationToken cancellationToken = default
    )
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(dir, relative))!);
        for (var copy = 1; ; copy++)
        {
            var taken = NumberedName(relative, copy);
            var stream = CreateExclusive(Path.Combine(dir, taken));
            if (stream is null)
            {
                continue;
            }

            try
            {
                await using (stream.ConfigureAwait(false))
                {
                    await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
                }
            }
            catch
            {
                // A write that does not finish leaves no empty or cut file holding the name.
                File.Delete(Path.Combine(dir, taken));
                throw;
            }

            return taken;
        }
    }

    /// <summary><see cref="WriteNumberedArtifactAsync"/> for a caller that cannot await.</summary>
    internal static string WriteNumberedArtifact(string dir, string relative, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(dir, relative))!);
        for (var copy = 1; ; copy++)
        {
            var taken = NumberedName(relative, copy);
            var stream = CreateExclusive(Path.Combine(dir, taken));
            if (stream is null)
            {
                continue;
            }

            using (stream)
            {
                stream.Write(bytes, 0, bytes.Length);
            }

            return taken;
        }
    }

    /// <summary>
    /// Upstream's <c>writeScreenshot</c>: writes a screenshot an executor or tool attaches into an artifact directory as
    /// <c>&lt;label&gt;.png</c>, the label cut to file-name characters and to <see cref="MaxLabelChars"/>, numbered when the name is taken
    /// (<see cref="WriteNumberedArtifactAsync"/>). Returns the file's name.
    /// </summary>
    internal static Task<string> WriteScreenshotAsync(
        string dir,
        string label,
        byte[] bytes,
        CancellationToken cancellationToken = default
    )
    {
        var name = UnsafeInLabel().Replace(label, "-");
        if (name.Length > MaxLabelChars)
        {
            name = name[..MaxLabelChars];
        }

        // Windows creates no file under a device name such as CON or LPT1; the .NET-only dash keeps the stem a file's.
        if (WindowsDeviceName().IsMatch(name))
        {
            name += "-";
        }

        return WriteNumberedArtifactAsync(dir, name + ".png", bytes, cancellationToken);
    }

    /// <summary>
    /// Writes <paramref name="lines"/>, redacted already, as <c>logs/&lt;name&gt;.jsonl</c> under the sink's directory, one JSON object per line, and
    /// registers it with <paramref name="registration"/>. The name is claimed exclusively, so a file already there, one a test wrote say, is never
    /// replaced: the first free <c>&lt;name&gt;~copy2.jsonl</c>, <c>&lt;name&gt;~copy3.jsonl</c>, ... is taken instead. <c>~copy&lt;n&gt;</c> never matches a
    /// context's file name, which has <c>~</c> only first or last. No lines write no file. Upstream's <c>writeAppLogFile</c>.
    /// </summary>
    internal static async Task WriteAppLogFileAsync(
        IArtifactSink sink,
        string name,
        IReadOnlyList<AppLogLine> lines,
        ArtifactRegistration? registration = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(sink);
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count == 0)
        {
            return;
        }

        _ = Directory.CreateDirectory(Path.Combine(sink.Dir, "logs"));
        for (var copy = 1; ; copy++)
        {
            var relative =
                $"logs/{name}{(copy == 1 ? "" : "~copy" + copy.ToString(CultureInfo.InvariantCulture))}.jsonl";
            try
            {
                await BlobFile
                    .WriteBlobAsync(
                        Path.Combine(sink.Dir, relative),
                        JsonLines(lines),
                        exclusive: true,
                        cancellationToken
                    )
                    .ConfigureAwait(false);
            }
            catch (IOException)
                when (File.Exists(Path.Combine(sink.Dir, relative))
                    || Directory.Exists(Path.Combine(sink.Dir, relative))
                )
            {
                continue;
            }
            catch (UnauthorizedAccessException) when (Directory.Exists(Path.Combine(sink.Dir, relative)))
            {
                // Windows refuses a directory at the name as an access error.
                continue;
            }

            _ = sink.Register(ArtifactKind.Log, relative, registration);
            return;
        }
    }

    // Each of `lines` as one line of JSON, made only as the file takes it: a context keeps up to 1,500 entries of up to three 65,536-character
    // fields, and escaping can make a field six times longer, too much to hold whole beside the entries.
    private static IEnumerable<ReadOnlyMemory<byte>> JsonLines(IReadOnlyList<AppLogLine> lines) =>
        lines.Select(line => (ReadOnlyMemory<byte>)JsonLine(line));

    private static byte[] JsonLine(AppLogLine line)
    {
        using var buffer = new MemoryStream();
        using (
            var json = new System.Text.Json.Utf8JsonWriter(
                buffer,
                new System.Text.Json.JsonWriterOptions
                {
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                }
            )
        )
        {
            json.WriteStartObject();
            switch (line)
            {
                case LoggedLine { Entry: var entry }:
                    json.WriteString("kind", "log");
                    json.WriteString("at", At(entry.At));
                    json.WriteString("level", entry.Level.ToString().ToLowerInvariant());
                    json.WriteString("text", WellFormed(entry.Text));
                    if (entry.Location is { } location)
                    {
                        json.WriteStartObject("location");
                        json.WriteString("url", WellFormed(location.Url));
                        if (location.Line is { } row)
                        {
                            json.WriteNumber("line", row);
                        }

                        if (location.Column is { } column)
                        {
                            json.WriteNumber("column", column);
                        }

                        json.WriteEndObject();
                    }

                    break;
                case ErroredLine { Error: var error }:
                    json.WriteString("kind", "error");
                    json.WriteString("at", At(error.At));
                    json.WriteString("name", WellFormed(error.Name));
                    json.WriteString("message", WellFormed(error.Message));
                    json.WriteString("stack", WellFormed(error.Stack));
                    break;
                default:
                    throw new ArgumentException("Not an app log line.", nameof(line));
            }

            json.WriteEndObject();
        }

        buffer.WriteByte((byte)'\n');
        return buffer.ToArray();
    }

    // App text can hold a half of a surrogate pair, which JSON written as UTF-8 cannot carry: it becomes U+FFFD, as a UTF-8 encoder writes it.
    private static string WellFormed(string text)
    {
        for (var index = 0; index < text.Length; index++)
        {
            var current = text[index];
            if (char.IsHighSurrogate(current) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
            {
                index++;
            }
            else if (char.IsSurrogate(current))
            {
                return string.Concat(
                    text.Select(
                        (each, at) =>
                            char.IsSurrogate(each)
                            && !(
                                char.IsHighSurrogate(each) && at + 1 < text.Length && char.IsLowSurrogate(text[at + 1])
                                || char.IsLowSurrogate(each) && at > 0 && char.IsHighSurrogate(text[at - 1])
                            )
                                ? '\uFFFD'
                                : each
                    )
                );
            }
        }

        return text;
    }

    private static string At(DateTimeOffset at) =>
        at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    private static string NumberedName(string relative, int copy)
    {
        if (copy == 1)
        {
            return relative;
        }

        var extension = Path.GetExtension(relative);
        return relative[..^extension.Length] + "-" + copy.ToString(CultureInfo.InvariantCulture) + extension;
    }

    // The new file, or null when the name is taken.
    private static FileStream? CreateExclusive(string path)
    {
        try
        {
            return new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync: true);
        }
        catch (IOException) when (File.Exists(path))
        {
            return null;
        }
    }

    /// <summary>What a <c>--last-failed</c> rerun's attempt directory is called, <c>rerun-&lt;n&gt;</c>, numbered from 1 (upstream's <c>RERUN_DIR</c>).</summary>
    [GeneratedRegex(@"^rerun-([1-9][0-9]*)\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex RerunDir();

    /// <summary>
    /// Empties an artifact tree down to the files <paramref name="keep"/> names, by their report paths, and removes the directories left empty. A
    /// <c>--last-failed</c> rerun starts this way rather than from an empty tree: the evidence the report it reruns names stays, since that report's
    /// results fold into the rerun's and its carried tests are not run again. Upstream's <c>pruneArtifacts</c>.
    /// </summary>
    public static async Task PruneArtifactsAsync(
        string root,
        IReadOnlySet<string> keep,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(keep);
        await Task.Run(() => Prune(root, "", keep, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    // Whether the directory is empty once pruned; a directory that is not there counts as empty.
    private static bool Prune(
        string directory,
        string relative,
        IReadOnlySet<string> keep,
        CancellationToken cancellationToken
    )
    {
        if (!Directory.Exists(directory))
        {
            return true;
        }

        var empty = true;
        foreach (var entry in new DirectoryInfo(directory).EnumerateFileSystemInfos())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var reportPath = relative.Length == 0 ? entry.Name : relative + "/" + entry.Name;
            if (entry.Attributes.HasFlag(FileAttributes.Directory) && entry.LinkTarget is null)
            {
                if (Prune(entry.FullName, reportPath, keep, cancellationToken))
                {
                    Directory.Delete(entry.FullName);
                }
                else
                {
                    empty = false;
                }
            }
            else if (keep.Contains(reportPath))
            {
                empty = false;
            }
            else
            {
                entry.Delete();
            }
        }

        return empty;
    }

    /// <summary>
    /// The directory a <c>--last-failed</c> rerun's attempts write under inside each test's directory, beside the evidence it kept: <c>rerun-&lt;n&gt;</c>,
    /// past every number any test's directory already holds, so one rerun has one number across the tree and no attempt of it writes into a
    /// directory an earlier run's report still names. Upstream's <c>nextRerunDir</c>.
    /// </summary>
    public static Task<string> NextRerunDirAsync(string root)
    {
        ArgumentNullException.ThrowIfNull(root);
        return Task.Run(() =>
        {
            var taken = 0;
            if (Directory.Exists(root))
            {
                foreach (
                    var name in Directory
                        .EnumerateDirectories(root)
                        .SelectMany(Directory.EnumerateFileSystemEntries)
                        .Select(Path.GetFileName)
                )
                {
                    if (
                        RerunDir().Match(name!) is { Success: true } match
                        && int.TryParse(
                            match.Groups[1].Value,
                            NumberStyles.None,
                            CultureInfo.InvariantCulture,
                            out var number
                        )
                        && number < int.MaxValue
                    )
                    {
                        taken = Math.Max(taken, number);
                    }
                }
            }

            return "rerun-" + (taken + 1).ToString(CultureInfo.InvariantCulture);
        });
    }

    /// <summary>
    /// An attempt's report segments: its owner's directory (<see cref="ResultSegment"/> of the result), the rerun's directory on a <c>--last-failed</c>
    /// rerun, and <c>attempt-&lt;n&gt;</c>, numbered from 1. Upstream's <c>attemptSegments</c>.
    /// </summary>
    public static IReadOnlyList<string> AttemptSegments(string? rerunDir, string owner, int attemptIndex) =>
        [
            owner,
            .. rerunDir is null ? (string[])[] : [rerunDir],
            "attempt-" + (attemptIndex + 1).ToString(CultureInfo.InvariantCulture),
        ];

    /// <summary>
    /// How much of each kind the runner masked. A screenshot masks secure fields at the source; a log passes through the secret redactor.
    /// A recording masks nothing: a secure field renders its own dots, but anything else the screen showed is in the frames. A download is
    /// whatever the app served, bytes the runner did not write and does not rewrite: it is <c>Incomplete</c> unless the sink scanned it (see
    /// <see cref="RedactDownload"/>), so a store exporting only vouched-for artifacts holds it back. Upstream's <c>REDACTION_BY_KIND</c>.
    /// </summary>
    internal static ArtifactRedaction RedactionByKind(ArtifactKind kind) =>
        kind is ArtifactKind.Screenshot or ArtifactKind.Log ? ArtifactRedaction.Complete : ArtifactRedaction.Incomplete;

    /// <summary>
    /// Creates the artifact directory for one attempt and a sink that registers produced files under report-relative paths, measuring and
    /// hashing them asynchronously. With a store, each complete artifact is also handed to it right then, as produced and not at run end,
    /// and the store's reference lands on the record as <c>Ref</c>; a provider-hosted link goes to the store's <c>PutLinkAsync</c> the same
    /// way. Upstream's <c>createAttemptArtifacts</c>.
    /// </summary>
    public static AttemptArtifacts CreateAttemptArtifacts(AttemptArtifactsOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new AttemptArtifacts(options);
    }

    /// <summary>
    /// The name a result goes by on disk: the test file's name, a lowercase ASCII slug of the title's first words, and the head of
    /// the result id, e.g. <c>checkout-applies-the-coupon-1a2b3c4d5e6f7a8b</c>. A first title word equal to the file's name is left out
    /// rather than said twice. The slugs are for reading only; the id keeps two results with the same words apart. Upstream's
    /// <c>resultSegment</c>.
    /// </summary>
    public static string ResultSegment(string id, string file, IReadOnlyList<string> titlePath)
    {
        var name = file[(file.LastIndexOf('/') + 1)..];
        var stem = NotAlphanumeric().Replace(SourceExtension().Replace(name, "").ToLowerInvariant(), "-").Trim('-');
        stem = stem.Length > MaxFileSlugChars ? stem[..MaxFileSlugChars] : stem;

        // Accents come off first, so `café` reads `cafe`, not words split at each accent.
        var plain = new StringBuilder();
        foreach (
            var letter in JavaScriptNormalize
                .Normalize(string.Join(' ', titlePath), NormalizationForm.FormKD)
                .ToLowerInvariant()
        )
        {
            if (
                CharUnicodeInfo.GetUnicodeCategory(letter)
                is UnicodeCategory.NonSpacingMark
                    or UnicodeCategory.SpacingCombiningMark
                    or UnicodeCategory.EnclosingMark
            )
            {
                continue;
            }

            plain.Append(LatinLetters.TryGetValue(letter, out var spelled) ? spelled : letter.ToString());
        }

        var words = NotAlphanumeric().Split(plain.ToString()).Where(word => word.Length > 0).ToList();
        if (words.Count > 0 && string.Equals(words[0], stem, StringComparison.Ordinal))
        {
            words.RemoveAt(0);
        }

        var title =
            words.Count == 0 ? ""
            : words[0].Length > MaxTitleSlugChars ? words[0][..MaxTitleSlugChars]
            : words[0];
        foreach (var word in words.Skip(1))
        {
            if (title.Length + 1 + word.Length > MaxTitleSlugChars)
            {
                break;
            }

            title = title + "-" + word;
        }

        return string.Join(
            '-',
            new[] { stem, title, id.Length > ResultDigestChars ? id[..ResultDigestChars] : id }.Where(part =>
                part.Length > 0
            )
        );
    }

    /// <summary>The media types that hold text beside <c>text/*</c> (upstream's <c>TEXT_MEDIA_TYPES</c>).</summary>
    private static readonly HashSet<string> TextMediaTypes = new(StringComparer.Ordinal)
    {
        "application/json",
        "application/rtf",
        "application/x-ndjson",
        "application/xml",
        "application/yaml",
        "application/javascript",
        "image/svg+xml",
    };

    /// <summary>The media types the port knows by extension, in the order <see cref="MediaTypeFor"/> matches them (upstream's <c>MEDIA_TYPES</c>).</summary>
    private static readonly (string Extension, string MediaType)[] MediaTypes =
    [
        (".png", "image/png"),
        (".zip", "application/zip"),
        (".webm", "video/webm"),
        (".mp4", "video/mp4"),
        (".css", "text/css"),
        (".csv", "text/csv"),
        (".htm", "text/html"),
        (".html", "text/html"),
        (".ics", "text/calendar"),
        (".js", "text/javascript"),
        (".json", "application/json"),
        (".jsonl", "application/x-ndjson"),
        (".log", "text/plain"),
        (".md", "text/markdown"),
        (".ndjson", "application/x-ndjson"),
        (".rtf", "application/rtf"),
        (".svg", "image/svg+xml"),
        (".tsv", "text/tab-separated-values"),
        (".txt", "text/plain"),
        (".vcf", "text/vcard"),
        (".xml", "application/xml"),
        (".yaml", "application/yaml"),
        (".yml", "application/yaml"),
    ];

    /// <summary>The media type of a file by its extension (upstream's <c>mediaTypeFor</c>).</summary>
    public static string MediaTypeFor(string relativePath)
    {
        var name = relativePath.ToLowerInvariant();
        foreach (var (extension, mediaType) in MediaTypes)
        {
            if (name.EndsWith(extension, StringComparison.Ordinal))
            {
                return mediaType;
            }
        }

        return "application/octet-stream";
    }

    /// <summary>Whether the bytes of a media type are text the secret redactor can rewrite (upstream's <c>isTextLike</c>).</summary>
    public static bool IsTextLike(string mediaType)
    {
        var separator = mediaType.IndexOf(';');
        var baseType = (separator >= 0 ? mediaType[..separator] : mediaType).Trim().ToLowerInvariant();
        return baseType.StartsWith("text/", StringComparison.Ordinal) || TextMediaTypes.Contains(baseType);
    }

    /// <summary>
    /// Rewrites a text-like download through the session's ledger, and returns the redaction the record can claim: <c>Complete</c> once
    /// every app secret is gone from it, changed or not (a ledger holding provider keys alone scans up to 16 MiB and never vouches), and <c>Incomplete</c> when the file contains NUL bytes, is not UTF-8 text,
    /// or cannot be read or written, in which case it is left as served. A leading byte order mark is kept as part of the text, so a
    /// rewritten file starts the way it was served. Upstream's <c>redactDownload</c>.
    /// </summary>
    public static ArtifactRedaction RedactDownload(string absolute, Redactor ledger)
    {
        try
        {
            // Read once: a session beside this one can register an app secret meanwhile, and the label must match the scan done.
            var hasAppSecrets = ledger.HasAppSecrets;
            byte[] bytes;
            if (hasAppSecrets)
            {
                bytes = File.ReadAllBytes(absolute);
            }
            else
            {
                // Provider keys alone: a bounded scan. Read one byte past the cap to catch growth after the size check.
                if (new FileInfo(absolute).Length > MaxProviderKeyDownloadBytes)
                {
                    return ArtifactRedaction.Incomplete;
                }

                using var stream = new FileStream(absolute, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                bytes = new byte[(int)Math.Min(new FileInfo(absolute).Length, MaxProviderKeyDownloadBytes) + 1];
                var read = 0;
                int count;
                while (read < bytes.Length && (count = stream.Read(bytes, read, bytes.Length - read)) > 0)
                {
                    read += count;
                }

                if (read > MaxProviderKeyDownloadBytes)
                {
                    return ArtifactRedaction.Incomplete;
                }

                bytes = bytes[..read];
            }

            // BOM-less UTF-16 can pass UTF-8 decoding while NULs keep its secrets from matching.
            if (bytes.AsSpan().Contains((byte)0))
            {
                return ArtifactRedaction.Incomplete;
            }

            // GetString keeps a leading byte order mark as U+FEFF, as upstream's ignoreBOM does.
            var text = new UTF8Encoding(false, true).GetString(bytes);
            var redacted = ledger.RedactFragments(text);
            if (!string.Equals(redacted, text, StringComparison.Ordinal))
            {
                AtomicWrite.WriteFileAtomic(absolute, redacted);
            }

            // Only a scan that had an app secret to look for can vouch for the download.
            return hasAppSecrets ? ArtifactRedaction.Complete : ArtifactRedaction.Incomplete;
        }
        catch (Exception ex)
            when (ex
                    is IOException
                        or UnauthorizedAccessException
                        or DecoderFallbackException
                        or RegexMatchTimeoutException
            )
        {
            return ArtifactRedaction.Incomplete;
        }
    }

    /// <summary>Size and SHA-256 of one file, streamed; null when it cannot be read (upstream's <c>measure</c>).</summary>
    internal static async Task<(long Size, string Sha256)?> MeasureAsync(
        string absolute,
        CancellationToken cancellationToken
    )
    {
        try
        {
            var stream = new FileStream(
                absolute,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete,
                4096,
                useAsync: true
            );
            await using (stream.ConfigureAwait(false))
            {
                var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
                return (stream.Length, Convert.ToHexStringLower(hash));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

/// <summary>The identity handed to the store with each artifact (upstream's <c>identity</c> option of <c>createAttemptArtifacts</c>).</summary>
/// <param name="RunId">The run the attempt belongs to.</param>
/// <param name="TestId">The test the attempt belongs to.</param>
/// <param name="AttemptId">
/// The attempt the report files the artifact under; a serial member's artifacts land on the group attempt's record, so its store identity
/// is the group's id while its own ids (<c>&lt;attemptId&gt;:artifact:N</c>) still mint from the member. Defaults to the options' <c>AttemptId</c>.
/// </param>
internal sealed record ArtifactIdentity(string RunId, string TestId, string? AttemptId = null);

/// <summary>The options of <see cref="ArtifactPaths.CreateAttemptArtifacts"/>.</summary>
internal sealed class AttemptArtifactsOptions
{
    public required string ArtifactsRoot { get; init; }

    /// <summary>Report path segments, e.g. <c>[ResultSegment(result), "attempt-1"]</c>.</summary>
    public required IReadOnlyList<string> Segments { get; init; }

    public required string AttemptId { get; init; }

    /// <summary>When provided, artifacts are attributed to the currently running step.</summary>
    public Func<string?>? CurrentStepId { get; init; }

    /// <summary>Called when a screenshot artifact is registered on this sink, while its file is on disk. Upstream's <c>onScreenshot</c>.</summary>
    public Action<SessionScreenshot>? OnScreenshot { get; init; }

    /// <summary>Called when a recording of <c>Screen.StartRecordingAsync</c> is registered on this sink, while its file is on disk. Upstream's <c>onRecording</c>.</summary>
    public Action<SessionRecording>? OnRecording { get; init; }

    /// <summary>Called when a recording of <c>Screen.StartRecordingAsync</c> that a hosted service keeps is linked on this sink. Upstream's <c>onRecordingLink</c>.</summary>
    public Action<SessionRecordingLink>? OnRecordingLink { get; init; }

    /// <summary>Called when a download artifact is registered on this sink, while its file is on disk. Upstream's <c>onDownload</c>.</summary>
    public Action<SessionDownload>? OnDownload { get; init; }

    /// <summary>Host store every artifact is handed to once complete; null keeps files local only.</summary>
    public IArtifactStore? Store { get; init; }

    /// <summary>How long each store call may take; null is five minutes. Only tests shorten it (upstream's <c>storeTimeoutMs</c>).</summary>
    public TimeSpan? StoreTimeout { get; init; }

    /// <summary>
    /// The ledger of the session the attempt runs on, read when a download is registered; null (no session open yet) leaves every download
    /// as served. While it holds a value (<c>Secrecy.RedactsDownloads</c>), a text-like download is rewritten through it before it is hashed
    /// or stored.
    /// </summary>
    public Func<Redactor?>? Ledger { get; init; }

    /// <summary>Report identity handed to the store with each artifact.</summary>
    public ArtifactIdentity? Identity { get; init; }

    /// <summary>Cancels the store hand-offs and the measuring still running (.NET-only). The session leaves it unset: its own token ends before the artifacts settle, and settling is bounded by the cleanup timeout.</summary>
    public CancellationToken CancellationToken { get; init; }
}

/// <summary>The artifacts of one attempt (upstream's <c>AttemptArtifacts</c>, <c>run/artifacts.ts</c>).</summary>
internal sealed class AttemptArtifacts
{
    /// <summary>How long the attempt waits for one store call before it records no <c>Ref</c> and moves on (upstream's <c>STORE_CALL_TIMEOUT_MS</c>).</summary>
    private static readonly TimeSpan StoreCallTimeout = TimeSpan.FromMinutes(5);

    private readonly AttemptArtifactsOptions _options;
    private readonly object _gate = new();
    private readonly List<ArtifactRecord> _records = [];
    private readonly List<Task> _pending = [];

    internal AttemptArtifacts(AttemptArtifactsOptions options)
    {
        _options = options;
        Dir = Path.Combine([options.ArtifactsRoot, .. options.Segments]);
        Directory.CreateDirectory(Dir);
        Sink = new FileSink(this);
    }

    /// <summary>Absolute attempt artifact directory, created eagerly.</summary>
    public string Dir { get; }

    /// <summary>Report-order artifact records; the sink appends to them. A snapshot: a record that is still being measured changes in a later one.</summary>
    public IReadOnlyList<ArtifactRecord> Records
    {
        get
        {
            lock (_gate)
            {
                return [.. _records];
            }
        }
    }

    public IArtifactSink Sink { get; }

    /// <summary>
    /// Completes once every registered file has been measured and hashed. Registration itself is synchronous and cheap; the size and digest
    /// of a file (a video can be tens of megabytes) are filled in off the caller's thread, so awaiting this before the record is read is
    /// what makes them complete.
    /// </summary>
    public async Task SettleAsync(CancellationToken cancellationToken = default)
    {
        // Registrations may land while earlier ones are still hashing.
        while (true)
        {
            Task[] batch;
            lock (_gate)
            {
                if (_pending.Count == 0)
                {
                    return;
                }

                batch = [.. _pending];
                _pending.Clear();
            }

            await Task.WhenAll(batch).WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private void Update(int index, Func<ArtifactRecord, ArtifactRecord> change)
    {
        lock (_gate)
        {
            _records[index] = change(_records[index]);
        }
    }

    private void Track(Task task)
    {
        lock (_gate)
        {
            _pending.Add(task);
        }
    }

    private string? StepId() => _options.CurrentStepId?.Invoke();

    private static ArtifactProducer ProducerOf(string? stepId) =>
        stepId is null
            ? new ArtifactProducer { Kind = ArtifactProducerKind.Attempt }
            : new ArtifactProducer { Kind = ArtifactProducerKind.Step, StepId = stepId };

    private string AttemptIdOf() => _options.Identity?.AttemptId ?? _options.AttemptId;

    private sealed class FileSink(AttemptArtifacts owner) : IArtifactSink
    {
        public string Dir => owner.Dir;

        public string Register(ArtifactKind kind, string relativePath, ArtifactRegistration? registration = null)
        {
            var options = owner._options;
            var absolute = ArtifactPaths.ArtifactFile(owner.Dir, relativePath);
            // Normalized, with `/`: the report and the store take no other spelling.
            var canonical = Path.GetRelativePath(owner.Dir, absolute)
                .Replace(Path.DirectorySeparatorChar, '/')
                .Replace(Path.AltDirectorySeparatorChar, '/');
            var stepId = registration?.StepId ?? (registration?.Actor is null ? owner.StepId() : null);
            var startedAt = registration?.StartedAt;
            var mediaType = ArtifactPaths.MediaTypeFor(canonical);
            var reportPath = string.Join('/', [.. options.Segments, canonical]);
            var ledger = kind == ArtifactKind.Download ? options.Ledger?.Invoke() : null;
            int index;
            string id;
            lock (owner._gate)
            {
                index = owner._records.Count;
                id = options.AttemptId + ":artifact:" + index.ToString(CultureInfo.InvariantCulture);
                owner._records.Add(
                    new ArtifactRecord
                    {
                        Id = id,
                        Kind = kind,
                        MediaType = mediaType,
                        StartedAt = startedAt,
                        Actor = registration?.Actor,
                        Redaction = ArtifactRedaction.Incomplete,
                        Producer = ProducerOf(stepId),
                    }
                );
            }

            if (kind == ArtifactKind.Screenshot)
            {
                options.OnScreenshot?.Invoke(new SessionScreenshot(absolute, canonical, stepId));
            }

            if (registration?.Recording == true)
            {
                options.OnRecording?.Invoke(new SessionRecording(absolute, canonical, stepId, startedAt));
            }

            if (kind == ArtifactKind.Download)
            {
                options.OnDownload?.Invoke(new SessionDownload(absolute, canonical, stepId));
            }

            owner.Track(
                owner.RunAsync(
                    index,
                    kind,
                    absolute,
                    reportPath,
                    mediaType,
                    stepId,
                    startedAt,
                    ledger,
                    registration?.Redaction
                )
            );
            return id;
        }

        public string Link(string url, ArtifactLink link)
        {
            var options = owner._options;
            var stepId = link.StepId ?? (link.Actor is null ? owner.StepId() : null);
            int index;
            string id;
            lock (owner._gate)
            {
                index = owner._records.Count;
                id = options.AttemptId + ":artifact:" + index.ToString(CultureInfo.InvariantCulture);
                owner._records.Add(
                    new ArtifactRecord
                    {
                        Id = id,
                        Kind = ArtifactKind.Video,
                        MediaType = link.MediaType,
                        Url = url,
                        StartedAt = link.StartedAt,
                        Actor = link.Actor,
                        Redaction = ArtifactPaths.RedactionByKind(ArtifactKind.Video),
                        Producer = ProducerOf(stepId),
                    }
                );
            }

            if (link.Recording)
            {
                options.OnRecordingLink?.Invoke(new SessionRecordingLink(url, link.MediaType, link.StartedAt, stepId));
            }

            if (options.Store is { } store)
            {
                owner.Track(owner.PutLinkAsync(store, index, url, link, stepId));
            }

            return id;
        }
    }

    private async Task RunAsync(
        int index,
        ArtifactKind kind,
        string absolute,
        string reportPath,
        string mediaType,
        string? stepId,
        DateTimeOffset? startedAt,
        Redactor? ledger,
        ArtifactRedaction? producerRedaction
    )
    {
        var token = _options.CancellationToken;
        // A producer that scanned the download before writing it hands the sink the label its scan earned; the sink keeps it and
        // does not read the file again (upstream's `registration.redaction`).
        var redaction = producerRedaction ?? ArtifactPaths.RedactionByKind(kind);
        if (
            producerRedaction is null
            && ledger is not null
            && Secrecy.RedactsDownloads(ledger)
            && ArtifactPaths.IsTextLike(mediaType)
        )
        {
            redaction = ArtifactPaths.RedactDownload(absolute, ledger);
        }

        // The file is streamed for its size and digest, and a store reads it from its path, so no artifact is held in memory whole. A file
        // that never appeared stays without path, size, or digest, and keeps its incomplete redaction.
        if (await ArtifactPaths.MeasureAsync(absolute, token).ConfigureAwait(false) is not { } measured)
        {
            return;
        }

        Update(index, record =>
            record with
            {
                Path = reportPath,
                Size = measured.Size,
                Sha256 = measured.Sha256,
                Redaction = redaction,
            }
        );
        if (_options.Store is not { } store)
        {
            return;
        }

        ArtifactRedaction labelled;
        lock (_gate)
        {
            labelled = _records[index].Redaction;
        }

        var artifact = new StoredArtifact
        {
            Kind = kind,
            MediaType = mediaType,
            File = absolute,
            Size = measured.Size,
            Sha256 = measured.Sha256,
            Path = reportPath,
            Redaction = labelled,
            RunId = _options.Identity?.RunId ?? "",
            TestId = _options.Identity?.TestId ?? "",
            AttemptId = AttemptIdOf(),
            StepId = stepId,
            StartedAt = startedAt,
        };
        var reference = await StoreRefAsync(async call => await store.PutAsync(artifact, call).ConfigureAwait(false))
            .ConfigureAwait(false);
        if (reference is not null)
        {
            Update(index, record => record with { Ref = reference });
        }
    }

    /// <summary>
    /// The reference one store call returns, or null when it failed, ran past <see cref="AttemptArtifactsOptions.StoreTimeout"/>, or
    /// returned none (upstream's <c>storeRef</c>). The store's failure is its own: the record keeps its local path, and evidence that did
    /// not upload never fails the run. A call past its time is abandoned with its token cancelled. A cancel of the caller still surfaces.
    /// </summary>
    private async Task<string?> StoreRefAsync(Func<CancellationToken, Task<string?>> call)
    {
        var token = _options.CancellationToken;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(_options.StoreTimeout ?? StoreCallTimeout);
        Task<string?>? running = null;
        try
        {
            running = call(deadline.Token);
            var reference = await running.WaitAsync(deadline.Token).ConfigureAwait(false);
            // A call that answered only after its time records no reference, even when it finished synchronously.
            deadline.Token.ThrowIfCancellationRequested();
            return string.IsNullOrEmpty(reference) ? null : reference;
        }
#pragma warning disable CA1031 // Best-effort by contract: the store's failure never fails the run. A cancel of the caller still surfaces.
        catch (Exception) when (!token.IsCancellationRequested)
#pragma warning restore CA1031
        {
            if (running is { IsCompleted: false })
            {
                // Abandoned: nobody awaits it any more, so observe a later failure instead of leaving it unobserved.
                _ = running.ContinueWith(
                    static task => _ = task.Exception,
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );
            }

            return null;
        }
    }

    // Best-effort like a put: the record keeps its URL either way.
    private async Task PutLinkAsync(IArtifactStore store, int index, string url, ArtifactLink link, string? stepId)
    {
        var storedLink = new StoredArtifactLink
        {
            Url = url,
            MediaType = link.MediaType,
            RunId = _options.Identity?.RunId ?? "",
            TestId = _options.Identity?.TestId ?? "",
            AttemptId = AttemptIdOf(),
            StartedAt = link.StartedAt,
            StepId = stepId,
        };
        var reference = await StoreRefAsync(call => store.PutLinkAsync(storedLink, call)).ConfigureAwait(false);
        if (reference is not null)
        {
            Update(index, record => record with { Ref = reference });
        }
    }
}
