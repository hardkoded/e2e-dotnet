// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Frozen;
using System.Text.Json.Nodes;

namespace E2E.Engine;

/// <summary>
/// Upstream's <c>storage-state.ts</c> restore helpers: translate the extended IndexedDB encodings of a
/// <c>context.storage</c> snapshot (sliced or shared typed-array views, sparse array holes, invalid dates) into the
/// records Playwright's <c>setStorageState</c> reads. Upstream's Chromium CDP engine writes those encodings; the port's
/// own capture (Playwright's <c>storageState</c>) never does, but it reads a snapshot an upstream engine saved.
/// </summary>
internal static class StorageState
{
    /// <summary>Upstream's <c>PLAYWRIGHT_TYPED_ARRAY_BPE</c>: the typed-array kinds Playwright's decoder supports, mapped to bytes per element.</summary>
    private static readonly FrozenDictionary<string, int> PlaywrightTypedArrayBytesPerElement = new Dictionary<
        string,
        int
    >
    {
        ["i8"] = 1,
        ["ui8"] = 1,
        ["ui8c"] = 1,
        ["i16"] = 2,
        ["ui16"] = 2,
        ["i32"] = 4,
        ["ui32"] = 4,
        ["f32"] = 4,
        ["f64"] = 8,
        ["bi64"] = 8,
        ["bui64"] = 8,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Upstream's <c>toPlaywrightStorageState</c>: downgrades the extended encodings inside a copy of <paramref name="state"/>, or returns it unchanged when no record is encoded.</summary>
    internal static JsonObject ToPlaywrightStorageState(JsonObject state)
    {
        if (!HasEncodedRecord(state))
        {
            return state;
        }

        var copy = (JsonObject)state.DeepClone();
        foreach (var record in EncodedRecords(copy))
        {
            if (record.ContainsKey("keyEncoded"))
            {
                record["keyEncoded"] = NormalizeEncodedForPlaywright(record["keyEncoded"]);
            }

            if (record.ContainsKey("valueEncoded"))
            {
                record["valueEncoded"] = NormalizeEncodedForPlaywright(record["valueEncoded"]);
            }
        }

        return copy;
    }

    /// <summary>Whether <paramref name="encoded"/> is canonical Base64, checked iteratively so a multi-megabyte buffer never exhausts a regex stack. Upstream's <c>isValidBase64</c>.</summary>
    internal static bool IsValidBase64(string encoded)
    {
        var length = encoded.Length;
        if (length == 0)
        {
            return true;
        }

        if (length % 4 != 0)
        {
            return false;
        }

        var dataEnd = length;
        if (encoded[length - 1] == '=')
        {
            dataEnd -= 1;
            if (encoded[length - 2] == '=')
            {
                dataEnd -= 1;
            }
        }

        for (var i = 0; i < dataEnd; i++)
        {
            var c = encoded[i];
            var ok = c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '+' or '/';
            if (!ok)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Decodes a canonical Base64 string or rejects it as <c>SESSION_INVALID</c> without echoing the snapshot. Upstream's <c>decodeBase64</c>.</summary>
    internal static byte[] DecodeBase64(string encoded) =>
        IsValidBase64(encoded)
            ? Convert.FromBase64String(encoded)
            : throw new ConfigurationException("SESSION_INVALID", "malformed IndexedDB binary payload");

    /// <summary>Upstream's <c>normalizeEncodedForPlaywright</c>: translates Chromium's extended IndexedDB tags (sliced or shared views, sparse holes, invalid dates) into Playwright v1 wire records.</summary>
    internal static JsonNode? NormalizeEncodedForPlaywright(JsonNode? root)
    {
        var buffers = new Dictionary<int, (string B, byte[] Bytes)>();
        var views = new Dictionary<int, (string K, string B)>();
        var dates = new Dictionary<int, JsonNode?>();

        byte[] ResolveBackingBuffer(JsonNode? bufNode)
        {
            if (bufNode is not JsonObject buf)
            {
                throw Invalid("malformed IndexedDB typed array buffer reference");
            }

            if (NumberOf(buf, "ref") is not null)
            {
                return IntegerOf(buf, "ref") is { } reference && buffers.TryGetValue(reference, out var cached)
                    ? cached.Bytes
                    : throw Invalid("malformed IndexedDB typed array buffer reference");
            }

            if (buf["ab"] is JsonObject ab && StringOf(ab, "b") is { } b)
            {
                var bytes = DecodeBase64(b);
                if (IntegerOf(buf, "id") is { } id)
                {
                    buffers[id] = (b, bytes);
                }

                return bytes;
            }

            throw Invalid("malformed IndexedDB typed array buffer reference");
        }

        JsonNode? Rewrite(JsonNode? value)
        {
            if (value is not JsonObject node)
            {
                return value?.DeepClone();
            }

            // A `ref` that names nothing (or is not a whole number) passes through, as upstream's `Map.get` miss does.
            if (NumberOf(node, "ref") is not null)
            {
                if (IntegerOf(node, "ref") is not { } reference)
                {
                    return node.DeepClone();
                }

                if (buffers.TryGetValue(reference, out var shared))
                {
                    return new JsonObject { ["ab"] = new JsonObject { ["b"] = shared.B } };
                }

                if (views.TryGetValue(reference, out var view))
                {
                    return new JsonObject { ["ta"] = ViewRecord(view) };
                }

                // Playwright resolves refs only to arrays, objects, maps and sets, so a shared Date is restored as a copy.
                if (dates.TryGetValue(reference, out var date))
                {
                    return date?.DeepClone();
                }

                return node.DeepClone();
            }

            if (StringOf(node, "v") == "hole")
            {
                return new JsonObject { ["v"] = "undefined" };
            }

            if (node.ContainsKey("d"))
            {
                var date = new JsonObject { ["d"] = node["d"] is null ? "Invalid Date" : node["d"]!.DeepClone() };
                if (IntegerOf(node, "id") is { } id)
                {
                    dates[id] = date;
                }

                return date;
            }

            if (node.ContainsKey("ab"))
            {
                if (node["ab"] is not JsonObject ab || StringOf(ab, "b") is not { } b)
                {
                    throw Invalid("malformed IndexedDB binary payload");
                }

                var bytes = DecodeBase64(b);
                if (IntegerOf(node, "id") is { } id)
                {
                    buffers[id] = (b, bytes);
                }

                return new JsonObject { ["ab"] = new JsonObject { ["b"] = b } };
            }

            if (node["ta"] is JsonObject ta && StringOf(ta, "k") is { } kind)
            {
                if (!PlaywrightTypedArrayBytesPerElement.TryGetValue(kind, out var bytesPerElement))
                {
                    throw Invalid(
                        "IndexedDB DataView and Float16Array values cannot be restored into Firefox or WebKit"
                    );
                }

                if (ta.ContainsKey("buf"))
                {
                    var full = ResolveBackingBuffer(ta["buf"]);
                    // Only an absent field takes its default; a null one is malformed.
                    var offsetNumber = ta.ContainsKey("o") ? NumberOf(ta["o"]) : 0;
                    var lengthNumber = ta.ContainsKey("l") ? NumberOf(ta["l"]) : full.Length - (offsetNumber ?? 0);
                    if (
                        offsetNumber is not { } o
                        || lengthNumber is not { } l
                        || o != Math.Truncate(o)
                        || l != Math.Truncate(l)
                        || o < 0
                        || l < 0
                        || o + l > full.Length
                        || o % bytesPerElement != 0
                        || l % bytesPerElement != 0
                    )
                    {
                        throw Invalid("malformed IndexedDB typed array bounds");
                    }

                    var slice = Convert.ToBase64String(full, (int)o, (int)l);
                    var sliced = (kind, slice);
                    if (IntegerOf(node, "id") is { } id)
                    {
                        views[id] = sliced;
                    }

                    return new JsonObject { ["ta"] = ViewRecord(sliced) };
                }

                if (StringOf(ta, "b") is { } encoded)
                {
                    var raw = DecodeBase64(encoded);
                    if (raw.Length % bytesPerElement != 0)
                    {
                        throw Invalid("malformed IndexedDB typed array alignment");
                    }

                    var whole = (kind, encoded);
                    if (IntegerOf(node, "id") is { } id)
                    {
                        views[id] = whole;
                    }

                    return new JsonObject { ["ta"] = ViewRecord(whole) };
                }

                throw Invalid("malformed IndexedDB typed array record");
            }

            if (node["a"] is JsonArray items)
            {
                return WithField(node, "a", new JsonArray([.. items.Select(Rewrite)]));
            }

            if (node["s"] is JsonArray set)
            {
                return WithField(node, "s", new JsonArray([.. set.Select(Rewrite)]));
            }

            if (node["o"] is JsonArray properties)
            {
                return WithField(
                    node,
                    "o",
                    new JsonArray([.. properties.Select(entry => RewriteEntry(entry, key: false))])
                );
            }

            if (node["m"] is JsonArray map)
            {
                return WithField(node, "m", new JsonArray([.. map.Select(entry => RewriteEntry(entry, key: true))]));
            }

            if (node.ContainsKey("blob"))
            {
                throw Invalid("IndexedDB Blob and File values cannot be restored into Firefox or WebKit");
            }

            return node.DeepClone();
        }

        // An object or map entry wraps its property as `{ k, v }`, so only the encoded parts are walked, never the wrapper.
        JsonNode? RewriteEntry(JsonNode? entry, bool key)
        {
            if (entry is not JsonObject record)
            {
                return entry?.DeepClone();
            }

            var copy = new JsonObject();
            foreach (var (name, child) in record)
            {
                copy[name] = (key && name == "k") || name == "v" ? Rewrite(child) : child?.DeepClone();
            }

            return copy;
        }

        return Rewrite(root);
    }

    private static JsonObject ViewRecord((string K, string B) view) => new() { ["k"] = view.K, ["b"] = view.B };

    /// <summary>Upstream's <c>{ ...node, [name]: value }</c>: a copy of <paramref name="node"/> with one field replaced.</summary>
    private static JsonObject WithField(JsonObject node, string name, JsonNode value)
    {
        var copy = new JsonObject();
        foreach (var (field, child) in node)
        {
            copy[field] = field == name ? value : child?.DeepClone();
        }

        return copy;
    }

    private static ConfigurationException Invalid(string message) => new("SESSION_INVALID", message);

    private static string? StringOf(JsonObject record, string name) =>
        record[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static double? NumberOf(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<double>(out var number) ? number : null;

    private static double? NumberOf(JsonObject record, string name) => NumberOf(record[name]);

    private static int? IntegerOf(JsonObject record, string name) =>
        NumberOf(record, name) is { } number && number == Math.Truncate(number) && Math.Abs(number) < int.MaxValue
            ? (int)number
            : null;

    private static bool HasEncodedRecord(JsonObject state) => EncodedRecords(state).Any();

    private static IEnumerable<JsonObject> EncodedRecords(JsonObject state) =>
        (state["origins"] as JsonArray ?? [])
            .OfType<JsonObject>()
            .SelectMany(origin => origin["indexedDB"] as JsonArray ?? [])
            .OfType<JsonObject>()
            .SelectMany(database => database["stores"] as JsonArray ?? [])
            .OfType<JsonObject>()
            .SelectMany(store => store["records"] as JsonArray ?? [])
            .OfType<JsonObject>()
            .Where(record => record.ContainsKey("keyEncoded") || record.ContainsKey("valueEncoded"));
}
