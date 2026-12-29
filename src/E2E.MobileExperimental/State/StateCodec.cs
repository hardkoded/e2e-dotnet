// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental.State;

/// <summary>One file of a saved mobile session. Upstream's <c>SnapshotFile</c>.</summary>
internal sealed record SnapshotFile(string Path, byte[] Data);

/// <summary>Byte limits a pack or an unpack enforces. Upstream's <c>SnapshotLimits</c>.</summary>
internal sealed record SnapshotLimits
{
    public int? MaxUncompressedBytes { get; init; }

    public int? MaxCompressedBytes { get; init; }
}

/// <summary>The saved-session blob: a gzip of a tar of a manifest and the app's files. Upstream's <c>state/codec.ts</c>.</summary>
internal static partial class StateCodec
{
    public const string MobileStateFormat = "mobile-app-state";
    public const int MobileStateVersion = 1;
    public const int MaxStateUncompressedBytes = 128 * 1024 * 1024;

    private const int MaxStateCompressedBytes = 64 * 1024 * 1024;
    private const int OuterTarOverheadBytes = 1024 * 1024;
    private const int MaxManifestBytes = 16 * 1024;

    public static readonly byte[] SqliteHeader = [.. "SQLite format 3"u8, 0];

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]*\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SafeIdentifier();

    /// <summary>.NET-only: the platform's name in a manifest; upstream's <c>MobilePlatform</c> is that string.</summary>
    public static string WireName(this Platform platform) => platform == Platform.Ios ? "ios" : "android";

    /// <summary>
    /// .NET-only: upstream's <c>JSON.parse</c>, where the last of two equal keys wins at any depth; a <see cref="JsonObject"/> from
    /// <see cref="JsonNode.Parse(string, JsonNodeOptions?, JsonDocumentOptions)"/> throws on them when first read.
    /// </summary>
    public static JsonNode? ParseJson(string text)
    {
        using var document = JsonDocument.Parse(text);
        return ToNode(document.RootElement);
    }

    /// <summary>Throws <c>INVALID_STATE</c> when the bytes start a compressed archive: a tar inside the blob must be raw.</summary>
    public static void AssertRawTar(byte[] bytes)
    {
        var gzip = bytes.Length >= 2 && bytes[0] == 0x1f && bytes[1] == 0x8b;
        var zstd = bytes.Length >= 4 && bytes[0] == 0x28 && bytes[1] == 0xb5 && bytes[2] == 0x2f && bytes[3] == 0xfd;
        if (gzip || zstd)
        {
            throw Support.InvalidState("expected an uncompressed tar archive inside mobile session state");
        }
    }

    public static bool IsValidGroupId(string value) =>
        SafeIdentifier().IsMatch(value) && !value.Contains("..", StringComparison.Ordinal);

    public static bool IsValidPlistName(string value) =>
        value.EndsWith(".plist", StringComparison.Ordinal)
        && value.Length > ".plist".Length
        && !value.Contains('/', StringComparison.Ordinal)
        && IsCleanSnapshotPath(value)
        && Encoding.UTF8.GetByteCount(value) <= 255;

    public static bool IsCleanSnapshotPath(string relPath)
    {
        if (
            relPath.Length == 0
            || relPath.Contains('\0', StringComparison.Ordinal)
            || relPath.Contains('\\', StringComparison.Ordinal)
            || relPath.StartsWith('/')
        )
        {
            return false;
        }

        return !relPath.Split('/').Any(static seg => seg is "" or "." or "..");
    }

    public static string NormalizeEntryPath(string path)
    {
        var start = 0;
        while (path.AsSpan(start).StartsWith("./", StringComparison.Ordinal))
        {
            start += 2;
        }

        return path[start..].TrimEnd('/');
    }

    private static JsonNode? ToNode(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                var result = new JsonObject();
                foreach (var property in element.EnumerateObject())
                {
                    result[property.Name] = ToNode(property.Value);
                }

                return result;
            case JsonValueKind.Array:
                return new JsonArray([.. element.EnumerateArray().Select(ToNode)]);
            default:
                return JsonNode.Parse(element.GetRawText());
        }
    }

    private static EngineException Failure(string message) =>
        new(EngineErrorCodes.EngineFailure, message, retryable: false);

    /// <summary>Packs the manifest and files into the blob a session saves. Upstream's <c>packMobileStateBlob</c>.</summary>
    public static EngineStorageData PackMobileStateBlob(
        Platform platform,
        string appId,
        IReadOnlyList<SnapshotFile> files,
        SnapshotLimits? limits = null
    )
    {
        var maxUncompressed = limits?.MaxUncompressedBytes ?? MaxStateUncompressedBytes;
        var maxCompressed = limits?.MaxCompressedBytes ?? MaxStateCompressedBytes;
        long payloadBytes = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal) { "manifest.json" };
        var manifest = Encoding.UTF8.GetBytes(
            new JsonObject
            {
                ["format"] = MobileStateFormat,
                ["version"] = MobileStateVersion,
                ["platform"] = platform.WireName(),
                ["appId"] = appId,
            }.ToJsonString()
        );
        if (manifest.Length > MaxManifestBytes)
        {
            throw Failure("mobile session state manifest exceeds the size limit");
        }

        var items = new List<TarItem>
        {
            new()
            {
                Path = "manifest.json",
                Type = TarItemType.File,
                Mode = 0x180,
                Data = manifest,
            },
        };
        foreach (var file in files)
        {
            if (!IsCleanSnapshotPath(file.Path) || !seen.Add(file.Path))
            {
                throw Failure("invalid mobile session state entry path");
            }

            payloadBytes += file.Data.Length;
            if (payloadBytes > maxUncompressed)
            {
                throw Failure("mobile session state exceeds the session state limit");
            }

            items.Add(
                new TarItem
                {
                    Path = file.Path,
                    Type = TarItemType.File,
                    Mode = 0x180,
                    Data = file.Data,
                }
            );
        }

        var tar = TarItems.Write(items);
        if (tar.LongLength > (long)maxUncompressed + OuterTarOverheadBytes)
        {
            throw Failure("mobile session state archive exceeds the session state limit");
        }

        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            gzip.Write(tar);
        }

        if (output.Length > maxCompressed)
        {
            throw Failure("mobile session state exceeds the compressed session state limit");
        }

        return new EngineStorageData(Blob.FromBytes(output.ToArray(), "application/gzip"));
    }

    /// <summary>Unpacks a saved blob into its manifest and files, bounded. Upstream's <c>unpackMobileStateBlob</c>.</summary>
    public static async Task<(JsonNode? Manifest, Dictionary<string, byte[]> Files)> UnpackMobileStateBlobAsync(
        EngineStorageData state,
        SnapshotLimits? limits = null,
        CancellationToken cancellationToken = default
    )
    {
        var maxUncompressed = limits?.MaxUncompressedBytes ?? MaxStateUncompressedBytes;
        var maxCompressed = limits?.MaxCompressedBytes ?? MaxStateCompressedBytes;
        if (state.Data.Size == 0)
        {
            throw Support.InvalidState("invalid mobile session state payload");
        }

        if (state.Data.Size > maxCompressed)
        {
            throw Support.InvalidState("mobile session state exceeds the compressed session state limit");
        }

        var cap = Math.Max(1L, (long)maxUncompressed + OuterTarOverheadBytes);
        byte[] tar;
        try
        {
            var compressed = await state.Data.ToArrayAsync(cancellationToken).ConfigureAwait(false);
            using var input = new MemoryStream(compressed, writable: false);
            using var gunzip = new GZipStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            while ((read = gunzip.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (output.Length + read > cap)
                {
                    throw Support.InvalidState("mobile session state exceeds the session state limit");
                }

                output.Write(buffer, 0, read);
            }

            tar = output.ToArray();
        }
        catch (Exception cause) when (cause is InvalidDataException or EndOfStreamException)
        {
            throw Support.InvalidState("mobile session state could not be decompressed");
        }

        AssertRawTar(tar);
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        byte[]? manifestBuf = null;
        long payloadBytes = 0;
        try
        {
            foreach (var entry in TarItems.Read(tar))
            {
                var rel = NormalizeEntryPath(entry.Path);
                if (entry.Type != TarItemType.File || !IsCleanSnapshotPath(rel))
                {
                    throw Support.InvalidState("invalid mobile session state payload");
                }

                if (rel == "manifest.json")
                {
                    if (manifestBuf is not null || entry.Size > MaxManifestBytes)
                    {
                        throw Support.InvalidState("invalid mobile session state payload");
                    }

                    manifestBuf = entry.Data;
                    continue;
                }

                if (files.ContainsKey(rel))
                {
                    throw Support.InvalidState("invalid mobile session state payload");
                }

                payloadBytes += entry.Size;
                if (payloadBytes > maxUncompressed)
                {
                    throw Support.InvalidState("mobile session state exceeds the session state limit");
                }

                files[rel] = entry.Data;
            }
        }
        catch (Exception cause) when (cause is not EngineException)
        {
            throw Support.InvalidState("invalid mobile session state payload");
        }

        if (manifestBuf is null)
        {
            throw Support.InvalidState("invalid mobile session state payload");
        }

        JsonNode? manifest;
        try
        {
            manifest = ParseJson(new UTF8Encoding(false, true).GetString(manifestBuf));
        }
        catch (Exception cause) when (cause is JsonException or ArgumentException)
        {
            throw Support.InvalidState("invalid mobile session state payload");
        }

        return (manifest, files);
    }

    /// <summary>Whether the bytes are a whole SQLite database: its header, a legal page size and journal modes, and whole pages. Upstream's <c>isValidSqliteDatabase</c>.</summary>
    public static bool IsValidSqliteDatabase(byte[] data)
    {
        if (data.Length < 100 || !data.AsSpan(0, SqliteHeader.Length).SequenceEqual(SqliteHeader))
        {
            return false;
        }

        var rawPageSize = (data[16] << 8) | data[17];
        var pageSize = rawPageSize == 1 ? 65536 : rawPageSize;
        if (pageSize < 512 || (pageSize & (pageSize - 1)) != 0)
        {
            return false;
        }

        var writeVersion = data[18];
        var readVersion = data[19];
        if ((writeVersion != 1 && writeVersion != 2) || (readVersion != 1 && readVersion != 2))
        {
            return false;
        }

        return data.Length >= pageSize && data.Length % pageSize == 0;
    }
}
