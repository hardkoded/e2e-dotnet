// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace E2E.Mobile;

/// <summary>
/// Minimal reader for Apple Property List files (<c>Info.plist</c>) in both XML and binary (<c>bplist00</c>) formats. Used by
/// <c>e2e doctor</c> to inspect iOS <c>.app</c> bundles without shelling out to <c>plutil</c>. Upstream's <c>mobile/plist.ts</c>.
/// </summary>
/// <remarks>
/// Upstream's <c>PlistValue</c> union is <see cref="object"/> here, because a C# union has to be a type (.NET-only): a value is a
/// <see cref="string"/>, a <see cref="double"/>, a <see cref="bool"/>, a <see cref="byte"/> array, a <see cref="DateTime"/>, a
/// <see cref="List{T}"/> of values, or a <see cref="Dictionary{TKey, TValue}"/> of them by key. The type is internal.
/// </remarks>
internal static partial class Plist
{
    private const int BinaryTrailerSize = 32;

    private static readonly byte[] BinaryMagic = "bplist00"u8.ToArray();

    /// <summary>
    /// Parses an XML or binary (<c>bplist00</c>) property list into a value. Returns <c>null</c> if the data is empty, an unsupported
    /// format, or malformed.
    /// </summary>
    public static object? ParsePlist(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        try
        {
            if (data.AsSpan().StartsWith(BinaryMagic))
            {
                return ParseBinaryPlist(data);
            }

            var text = Encoding.UTF8.GetString(data).TrimStart().TrimStart('﻿').TrimStart();
            return text.StartsWith('<') ? ParseXmlPlist(text) : null;
        }
        catch (InsufficientExecutionStackException)
        {
            // A file nested past the call stack's depth (upstream's RangeError) is malformed, not a doctor failure. Every buffer read is bounds-checked, so nothing else throws.
            return null;
        }
    }

    /// <summary>Reads <c>Info.plist</c> fields relevant to iOS bundle validation as a plain dictionary.</summary>
    public static Dictionary<string, object>? ParsePlistDict(byte[] data) =>
        ParsePlist(data) as Dictionary<string, object>;

    private static object? ParseBinaryPlist(byte[] buf)
    {
        if (buf.Length < BinaryMagic.Length + BinaryTrailerSize)
        {
            return null;
        }

        var trailerOffset = buf.Length - BinaryTrailerSize;
        int offsetIntSize = buf[trailerOffset + 6];
        int objectRefSize = buf[trailerOffset + 7];
        if (!IsValidIntSize(offsetIntSize) || !IsValidIntSize(objectRefSize))
        {
            return null;
        }

        if (
            ReadUInt64AsSafeNumber(buf, trailerOffset + 8) is not { } numObjects
            || ReadUInt64AsSafeNumber(buf, trailerOffset + 16) is not { } topObject
            || ReadUInt64AsSafeNumber(buf, trailerOffset + 24) is not { } offsetTableOffset
        )
        {
            return null;
        }

        if (numObjects == 0 || topObject >= numObjects)
        {
            return null;
        }

        if (offsetTableOffset < BinaryMagic.Length || offsetTableOffset + (numObjects * offsetIntSize) > trailerOffset)
        {
            return null;
        }

        return new BinaryReader(buf, numObjects, offsetTableOffset, offsetIntSize, objectRefSize).Read(topObject);
    }

    private static bool IsValidIntSize(int size) => size is 1 or 2 or 4 or 8;

    private static long? ReadUIntBE(byte[] buf, long offset, int byteLength)
    {
        if (offset < 0 || offset + byteLength > buf.Length)
        {
            return null;
        }

        var span = buf.AsSpan((int)offset, byteLength);
        return byteLength switch
        {
            1 => span[0],
            2 => BinaryPrimitives.ReadUInt16BigEndian(span),
            4 => BinaryPrimitives.ReadUInt32BigEndian(span),
            8 => ReadUInt64AsSafeNumber(buf, offset),
            _ => null,
        };
    }

    private static long? ReadUInt64AsSafeNumber(byte[] buf, long offset)
    {
        if (offset < 0 || offset + 8 > buf.Length)
        {
            return null;
        }

        var value = BinaryPrimitives.ReadUInt64BigEndian(buf.AsSpan((int)offset, 8));
        return value > 9007199254740991UL ? null : (long)value;
    }

    /// <summary>
    /// Decodes a <c>bplist00</c>. The bytes at one offset are decoded once, however many references or offset-table entries name
    /// them, so shared references cannot multiply the work with nesting depth. A reference back into the object being decoded or work
    /// exceeding an input-relative budget (from overlapping object offsets) makes the whole file malformed.
    /// </summary>
    private sealed class BinaryReader(
        byte[] buf,
        long numObjects,
        long offsetTableOffset,
        int offsetIntSize,
        int objectRefSize
    )
    {
        private readonly HashSet<long> _visited = [];
        private readonly Dictionary<long, object?> _decoded = [];
        private readonly long _maxWork = Math.Max(1024, offsetTableOffset * 4);
        private long _work;
        private bool _cyclic;
        private bool _budgetExceeded;

        public object? Read(long topObject)
        {
            var root = Decode(topObject);
            return _cyclic || _budgetExceeded ? null : root;
        }

        private long? ReadOffset(long index)
        {
            if (index < 0 || index >= numObjects)
            {
                return null;
            }

            var offset = ReadUIntBE(buf, offsetTableOffset + (index * offsetIntSize), offsetIntSize);
            if (offset is null || offset < BinaryMagic.Length || offset >= offsetTableOffset)
            {
                return null;
            }

            return offset;
        }

        private (long Length, long DataPos)? ReadLength(long pos, int info)
        {
            if (info != 0x0f)
            {
                return (info, pos);
            }

            if (pos >= offsetTableOffset)
            {
                return null;
            }

            var marker = buf[pos];
            if ((marker & 0xf0) != 0x10)
            {
                return null;
            }

            var byteCount = 1 << (marker & 0x0f);
            if (byteCount > 8 || pos + 1 + byteCount > offsetTableOffset)
            {
                return null;
            }

            return ReadUIntBE(buf, pos + 1, byteCount) is { } length ? (length, pos + 1 + byteCount) : null;
        }

        private object? Decode(long index)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (_cyclic || _budgetExceeded)
            {
                return null;
            }

            if (++_work > _maxWork)
            {
                _budgetExceeded = true;
                return null;
            }

            if (ReadOffset(index) is not { } offset)
            {
                return null;
            }

            if (_visited.Contains(offset))
            {
                _cyclic = true;
                return null;
            }

            if (_decoded.TryGetValue(offset, out var cached))
            {
                return cached;
            }

            _visited.Add(offset);
            try
            {
                var value = DecodeAt(offset);
                _decoded[offset] = value;
                return value;
            }
            finally
            {
                _visited.Remove(offset);
            }
        }

        private object? DecodeAt(long offset)
        {
            var marker = buf[offset];
            var type = (marker & 0xf0) >> 4;
            var info = marker & 0x0f;
            var pos = offset + 1;

            switch (type)
            {
                case 0x0:
                    return info switch
                    {
                        0x08 => false,
                        0x09 => true,
                        _ => null,
                    };
                case 0x1:
                {
                    var size = 1 << info;
                    if (size > 8 || pos + size > offsetTableOffset)
                    {
                        return null;
                    }

                    if (size == 8)
                    {
                        return (double)BinaryPrimitives.ReadInt64BigEndian(buf.AsSpan((int)pos, 8));
                    }

                    return ReadUIntBE(buf, pos, size) is { } integer ? (double)integer : null;
                }

                case 0x2:
                {
                    var size = 1 << info;
                    if (pos + size > offsetTableOffset)
                    {
                        return null;
                    }

                    return size switch
                    {
                        4 => (double)BinaryPrimitives.ReadSingleBigEndian(buf.AsSpan((int)pos, 4)),
                        8 => BinaryPrimitives.ReadDoubleBigEndian(buf.AsSpan((int)pos, 8)),
                        _ => null,
                    };
                }

                case 0x3:
                {
                    if (pos + 8 > offsetTableOffset)
                    {
                        return null;
                    }

                    var seconds = BinaryPrimitives.ReadDoubleBigEndian(buf.AsSpan((int)pos, 8));
                    try
                    {
                        // Apple Cocoa reference date is 2001-01-01T00:00:00Z.
                        return new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(seconds);
                    }
                    catch (Exception ex) when (ex is ArgumentOutOfRangeException or OverflowException)
                    {
                        return null;
                    }
                }

                case 0x4:
                {
                    if (ReadLength(pos, info) is not { } header || header.DataPos + header.Length > offsetTableOffset)
                    {
                        return null;
                    }

                    return buf.AsSpan((int)header.DataPos, (int)header.Length).ToArray();
                }

                case 0x5:
                {
                    if (ReadLength(pos, info) is not { } header || header.DataPos + header.Length > offsetTableOffset)
                    {
                        return null;
                    }

                    return Encoding.Latin1.GetString(buf, (int)header.DataPos, (int)header.Length);
                }

                case 0x6:
                {
                    if (
                        ReadLength(pos, info) is not { } header
                        || header.DataPos + (header.Length * 2) > offsetTableOffset
                    )
                    {
                        return null;
                    }

                    return Encoding.BigEndianUnicode.GetString(buf, (int)header.DataPos, (int)header.Length * 2);
                }

                case 0xa:
                case 0xc:
                {
                    if (
                        ReadLength(pos, info) is not { } header
                        || header.DataPos + (header.Length * objectRefSize) > offsetTableOffset
                    )
                    {
                        return null;
                    }

                    var items = new List<object>();
                    for (long i = 0; i < header.Length; i++)
                    {
                        if (ReadUIntBE(buf, header.DataPos + (i * objectRefSize), objectRefSize) is not { } reference)
                        {
                            return null;
                        }

                        if (Decode(reference) is not { } item)
                        {
                            return null;
                        }

                        items.Add(item);
                    }

                    return items;
                }

                case 0xd:
                {
                    if (
                        ReadLength(pos, info) is not { } header
                        || header.DataPos + (header.Length * 2 * objectRefSize) > offsetTableOffset
                    )
                    {
                        return null;
                    }

                    var dict = new Dictionary<string, object>(StringComparer.Ordinal);
                    var keysOffset = header.DataPos;
                    var valuesOffset = header.DataPos + (header.Length * objectRefSize);
                    for (long i = 0; i < header.Length; i++)
                    {
                        var keyRef = ReadUIntBE(buf, keysOffset + (i * objectRefSize), objectRefSize);
                        var valRef = ReadUIntBE(buf, valuesOffset + (i * objectRefSize), objectRefSize);
                        if (keyRef is null || valRef is null)
                        {
                            return null;
                        }

                        if (Decode(keyRef.Value) is not string key)
                        {
                            return null;
                        }

                        if (Decode(valRef.Value) is { } val)
                        {
                            dict[key] = val;
                        }
                    }

                    return dict;
                }

                default:
                    return null;
            }
        }
    }

    private static object? ParseXmlPlist(string text) => new XmlReader(text).Read();

    [GeneratedRegex(
        "&(#x[0-9a-fA-F]+|#[0-9]+|amp|lt|gt|quot|apos);",
        RegexOptions.None,
        matchTimeoutMilliseconds: 5000
    )]
    private static partial Regex XmlEntity();

    private static string UnescapeXml(string raw) =>
        XmlEntity()
            .Replace(raw, match =>
            {
                var entity = match.Groups[1].Value;
                switch (entity)
                {
                    case "amp":
                        return "&";
                    case "lt":
                        return "<";
                    case "gt":
                        return ">";
                    case "quot":
                        return "\"";
                    case "apos":
                        return "'";
                }

                var parsed = entity.StartsWith("#x", StringComparison.Ordinal)
                    ? int.TryParse(
                        entity.AsSpan(2),
                        NumberStyles.AllowHexSpecifier,
                        CultureInfo.InvariantCulture,
                        out var hex
                    )
                        ? hex
                        : -1
                    : int.TryParse(entity.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var dec)
                        ? dec
                        : -1;
                if (parsed is < 0 or > 0x10ffff)
                {
                    return "";
                }

                return parsed is >= 0xd800 and <= 0xdfff ? ((char)parsed).ToString() : char.ConvertFromUtf32(parsed);
            });

    private readonly record struct Tag(string Name, bool SelfClosing, bool IsClosing);

    /// <summary>A recursive-descent reader of an XML property list; a malformed one reads as <c>null</c>.</summary>
    private sealed class XmlReader(string text)
    {
        private const string CdataOpen = "<![CDATA[";
        private const string CdataClose = "]]>";

        private int _cursor;

        public object? Read()
        {
            if (ReadTag() is not { IsClosing: false, SelfClosing: false, Name: "plist" })
            {
                return null;
            }

            if (ParseValue() is not { } value)
            {
                return null;
            }

            return ReadTag() is { IsClosing: true, Name: "plist" } ? value : null;
        }

        private void SkipTrivia()
        {
            while (_cursor < text.Length)
            {
                while (_cursor < text.Length && char.IsWhiteSpace(text[_cursor]))
                {
                    _cursor++;
                }

                if (text.AsSpan(_cursor).StartsWith("<?", StringComparison.Ordinal))
                {
                    var end = text.IndexOf("?>", _cursor + 2, StringComparison.Ordinal);
                    if (end == -1)
                    {
                        return;
                    }

                    _cursor = end + 2;
                }
                else if (text.AsSpan(_cursor).StartsWith("<!--", StringComparison.Ordinal))
                {
                    var end = text.IndexOf("-->", _cursor + 4, StringComparison.Ordinal);
                    if (end == -1)
                    {
                        return;
                    }

                    _cursor = end + 3;
                }
                else if (text.AsSpan(_cursor).StartsWith("<!", StringComparison.Ordinal))
                {
                    var end = text.IndexOf('>', _cursor + 2);
                    if (end == -1)
                    {
                        return;
                    }

                    _cursor = end + 1;
                }
                else
                {
                    break;
                }
            }
        }

        private Tag? ReadTag()
        {
            SkipTrivia();
            if (_cursor >= text.Length || text[_cursor] != '<')
            {
                return null;
            }

            var end = text.IndexOf('>', _cursor + 1);
            if (end == -1)
            {
                return null;
            }

            var raw = text.AsSpan(_cursor + 1, end - _cursor - 1).Trim().ToString();
            _cursor = end + 1;
            if (raw.StartsWith('/'))
            {
                return new Tag(raw[1..].Trim(), false, true);
            }

            var selfClosing = raw.EndsWith('/');
            var body = (selfClosing ? raw[..^1] : raw).Trim();
            var space = IndexOfWhiteSpace(body);
            return new Tag(space == -1 ? body : body[..space], selfClosing, false);
        }

        private static int IndexOfWhiteSpace(string value)
        {
            for (var i = 0; i < value.Length; i++)
            {
                if (char.IsWhiteSpace(value[i]))
                {
                    return i;
                }
            }

            return -1;
        }

        private string? ReadTextUntilClose(string tagName)
        {
            var start = _cursor;
            var closeTag = $"</{tagName}>";
            // The element ends at the first close tag outside a CDATA section, which may itself hold one.
            var scan = start;
            var end = -1;
            while (end == -1)
            {
                var close = text.IndexOf(closeTag, scan, StringComparison.Ordinal);
                if (close == -1)
                {
                    return null;
                }

                // Look for a CDATA section only before this close tag, so each element costs its own length, not the rest of the file.
                var cdata = text.IndexOf(CdataOpen, scan, close - scan, StringComparison.Ordinal);
                if (cdata == -1)
                {
                    end = close;
                }
                else
                {
                    var cdataEnd = text.IndexOf(CdataClose, cdata + CdataOpen.Length, StringComparison.Ordinal);
                    if (cdataEnd == -1)
                    {
                        return null;
                    }

                    scan = cdataEnd + CdataClose.Length;
                }
            }

            var content = text.Substring(start, end - start);
            _cursor = end + closeTag.Length;
            // A CDATA section is literal text: keep what it holds as written and unescape only the text around it.
            var result = new StringBuilder();
            var at = 0;
            while (at < content.Length)
            {
                var open = content.IndexOf(CdataOpen, at, StringComparison.Ordinal);
                var closing =
                    open == -1 ? -1 : content.IndexOf(CdataClose, open + CdataOpen.Length, StringComparison.Ordinal);
                if (closing == -1)
                {
                    result.Append(UnescapeXml(content[at..]));
                    break;
                }

                result.Append(UnescapeXml(content[at..open]));
                result.Append(content, open + CdataOpen.Length, closing - open - CdataOpen.Length);
                at = closing + CdataClose.Length;
            }

            return result.ToString();
        }

        private static double? ParseNumber(string raw)
        {
            var trimmed = raw.Trim();
            if (trimmed.Length == 0)
            {
                return 0;
            }

            return
                double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
                && double.IsFinite(number)
                ? number
                : null;
        }

        private object? ParseValue()
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (ReadTag() is not { IsClosing: false } tag)
            {
                return null;
            }

            switch (tag.Name)
            {
                case "true":
                    return tag.SelfClosing || ReadTextUntilClose("true") is not null ? true : null;
                case "false":
                    return tag.SelfClosing || ReadTextUntilClose("false") is not null ? false : null;
                case "string":
                    return tag.SelfClosing ? "" : ReadTextUntilClose("string");
                case "integer":
                case "real":
                    return tag.SelfClosing || ReadTextUntilClose(tag.Name) is not { } digits
                        ? null
                        : ParseNumber(digits);
                case "data":
                {
                    if (tag.SelfClosing)
                    {
                        return Array.Empty<byte>();
                    }

                    if (ReadTextUntilClose("data") is not { } encoded)
                    {
                        return null;
                    }

                    var base64 = new string([.. encoded.Where(c => !char.IsWhiteSpace(c))]);
                    try
                    {
                        return Convert.FromBase64String(base64);
                    }
                    catch (FormatException)
                    {
                        return null;
                    }
                }

                case "date":
                {
                    if (tag.SelfClosing || ReadTextUntilClose("date") is not { } stamp)
                    {
                        return null;
                    }

                    return DateTime.TryParse(
                        stamp.Trim(),
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                        out var date
                    )
                        ? date
                        : null;
                }

                case "array":
                {
                    var items = new List<object>();
                    if (tag.SelfClosing)
                    {
                        return items;
                    }

                    while (true)
                    {
                        SkipTrivia();
                        if (text.AsSpan(_cursor).StartsWith("</array>", StringComparison.Ordinal))
                        {
                            _cursor += "</array>".Length;
                            return items;
                        }

                        if (ParseValue() is not { } item)
                        {
                            return null;
                        }

                        items.Add(item);
                    }
                }

                case "dict":
                {
                    var dict = new Dictionary<string, object>(StringComparer.Ordinal);
                    if (tag.SelfClosing)
                    {
                        return dict;
                    }

                    while (true)
                    {
                        SkipTrivia();
                        if (text.AsSpan(_cursor).StartsWith("</dict>", StringComparison.Ordinal))
                        {
                            _cursor += "</dict>".Length;
                            return dict;
                        }

                        if (ReadTag() is not { IsClosing: false, Name: "key" } keyTag)
                        {
                            return null;
                        }

                        var key = keyTag.SelfClosing ? "" : ReadTextUntilClose("key");
                        if (key is null || ParseValue() is not { } val)
                        {
                            return null;
                        }

                        dict[key] = val;
                    }
                }

                default:
                    return null;
            }
        }
    }
}
