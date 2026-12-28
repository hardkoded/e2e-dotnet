// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Formats.Tar;
using System.Text;

namespace E2E.MobileExperimental.State;

/// <summary>The kinds of tar entry the state code tells apart. Upstream's <c>tar</c> entry <c>type</c> (<c>File</c>, <c>Directory</c>, <c>SymbolicLink</c>, <c>Link</c>, and the rest).</summary>
internal enum TarItemType
{
    File,
    Directory,
    SymbolicLink,
    Link,
    Other,
}

/// <summary>
/// One tar entry held in memory: what upstream reads as the <c>tar</c> package's <c>ReadEntry</c> and <c>EntryData</c> and writes as its
/// <c>WriteEntry</c>. .NET-only: the port has <c>System.Formats.Tar</c> in place of the <c>tar</c> package, and this record is the one shape both
/// directions share.
/// </summary>
internal sealed record TarItem
{
    public required string Path { get; init; }

    public required TarItemType Type { get; init; }

    /// <summary>The name <c>tar</c> gives an entry type, for messages: <c>File</c>, <c>Directory</c>, <c>SymbolicLink</c>, <c>Link</c>, <c>CharacterDevice</c>, and so on.</summary>
    public string TypeName { get; init; } = "";

    public int Mode { get; init; } = 0x1a4;

    public DateTimeOffset? Mtime { get; init; }

    public string LinkPath { get; init; } = "";

    public byte[] Data { get; init; } = [];

    /// <summary>The size <c>tar</c> reports: the body of a file, nothing for the rest.</summary>
    public long Size => Type == TarItemType.File ? Data.Length : 0;

    public string Name => string.IsNullOrEmpty(TypeName) ? Type.ToString() : TypeName;
}

/// <summary>Reads and writes tar archives in memory over <c>System.Formats.Tar</c>. .NET-only stand-in for the <c>tar</c> package's <c>entries</c> and <c>create</c>.</summary>
internal static class TarItems
{
    private const int UstarNameBytes = 100;
    private const int UstarPrefixBytes = 155;

    /// <summary>Reads every entry of a raw tar, strictly: a damaged archive throws. Extended headers are folded into their entries.</summary>
    public static IEnumerable<TarItem> Read(byte[] tar)
    {
        using var stream = new MemoryStream(tar, writable: false);
        using var reader = new TarReader(stream, leaveOpen: true);
        while (reader.GetNextEntry(copyData: true) is { } entry)
        {
            if (entry.EntryType is TarEntryType.GlobalExtendedAttributes)
            {
                continue;
            }

            var type = entry.EntryType switch
            {
                TarEntryType.RegularFile or TarEntryType.V7RegularFile => TarItemType.File,
                TarEntryType.Directory => TarItemType.Directory,
                TarEntryType.SymbolicLink => TarItemType.SymbolicLink,
                TarEntryType.HardLink => TarItemType.Link,
                _ => TarItemType.Other,
            };
            byte[] data = [];
            if (type == TarItemType.File && entry.DataStream is { } body)
            {
                using var copy = new MemoryStream();
                body.CopyTo(copy);
                data = copy.ToArray();
            }

            yield return new TarItem
            {
                Path = entry.Name,
                Type = type,
                TypeName = type == TarItemType.Other ? entry.EntryType.ToString() : "",
                Mode = (int)entry.Mode,
                Mtime = entry.ModificationTime,
                LinkPath = entry.LinkName ?? "",
                Data = data,
            };
        }
    }

    /// <summary>Writes the entries as a tar: ustar headers where a name fits them, pax headers for the rest, unless <paramref name="ustarOnly"/>, which refuses a name that does not fit.</summary>
    public static byte[] Write(IEnumerable<TarItem> items, bool ustarOnly = false)
    {
        using var stream = new MemoryStream();
        using (var writer = new TarWriter(stream, TarEntryFormat.Pax, leaveOpen: true))
        {
            foreach (var item in items)
            {
                writer.WriteEntry(ToEntry(item, ustarOnly));
            }
        }

        return stream.ToArray();
    }

    /// <summary>Whether a path fits a ustar header: a name of at most 100 bytes, or one that splits at a <c>/</c> into a prefix of at most 155 and a name of at most 100.</summary>
    public static bool FitsUstar(string value)
    {
        var bytes = Encoding.UTF8.GetByteCount(value);
        if (bytes <= UstarNameBytes)
        {
            return true;
        }

        var name = Encoding.UTF8.GetBytes(value);
        var split = Array.LastIndexOf(name, (byte)'/', Math.Min(UstarPrefixBytes, name.Length - 2));
        return split >= 0 && name.Length - split - 1 <= UstarNameBytes;
    }

    private static TarEntry ToEntry(TarItem item, bool ustarOnly)
    {
        var type = item.Type switch
        {
            TarItemType.File => TarEntryType.RegularFile,
            TarItemType.Directory => TarEntryType.Directory,
            TarItemType.SymbolicLink => TarEntryType.SymbolicLink,
            TarItemType.Link => TarEntryType.HardLink,
            _ => throw new InvalidDataException("unsupported tar entry type"),
        };
        var name = item.Type == TarItemType.Directory && !item.Path.EndsWith('/') ? item.Path + "/" : item.Path;
        var plain = FitsUstar(name) && FitsUstarName(name) && (item.LinkPath.Length == 0 || FitsLink(item.LinkPath));
        TarEntry entry;
        if (plain || ustarOnly)
        {
            entry = new UstarTarEntry(type, name);
        }
        else
        {
            entry = new PaxTarEntry(type, name);
        }

        if (item.Type is TarItemType.SymbolicLink or TarItemType.Link)
        {
            entry.LinkName = item.LinkPath;
        }

        entry.Mode = (UnixFileMode)(item.Mode & 0xfff);
        entry.ModificationTime = item.Mtime ?? DateTimeOffset.UnixEpoch;
        if (item.Type == TarItemType.File)
        {
            entry.DataStream = new MemoryStream(item.Data, writable: false);
        }

        return entry;
    }

    private static bool FitsUstarName(string value) => value.All(static character => character < 0x80);

    private static bool FitsLink(string value) =>
        Encoding.UTF8.GetByteCount(value) <= UstarNameBytes && FitsUstarName(value);
}
