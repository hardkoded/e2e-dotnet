// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using E2E.Internal;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace E2E;

/// <summary>
/// Upstream's <c>ParsedRecording</c>: the key hash and the entry a recording file names, and whether a person edited it. <see cref="Reason"/>
/// is set instead when the file is not a recording document.
/// </summary>
internal sealed record ParsedRecording(string? KeyHash, JsonObject? Entry, bool Edited, string? Reason = null);

/// <summary>
/// Upstream's <c>cache/recording-yaml.ts</c>: a recording as a YAML document a person can review and edit. The document ends in a checksum
/// of its values, so reformatting it or adding comments does not count as an edit, and changing a value does.
/// </summary>
internal static partial class RecordingYaml
{
    public const string RecordingSuffix = ".replay.yaml";

    public const int RecordingNameHashChars = 16;

    private const int MaxSlugChars = 60;
    private const int MaxDepth = 64;

    private const string EditHeader = "# Edit checks and steps here. Delete this file to record again.";
    private const string ReviewHeader = "# Review only. Delete this file to record again.";
    private const string ChecksumPrefix = "# e2e-checksum: ";
    private const string TraceFormat = "trace-2";
    private const string AssertionSummary = "Verify the assertion on the current screen";

    private static readonly Dictionary<char, string> AsciiSpelling = new()
    {
        ['ł'] = "l",
        ['ø'] = "o",
        ['đ'] = "d",
        ['ð'] = "d",
        ['ħ'] = "h",
        ['ı'] = "i",
        ['ß'] = "ss",
        ['æ'] = "ae",
        ['œ'] = "oe",
        ['þ'] = "th",
    };

    private static readonly string[] SectionStarts = ["prompt", "startPath", "verify", "steps", "metadata"];

    private static readonly HashSet<string> Fields = new(StringComparer.Ordinal)
    {
        "format",
        "test",
        "target",
        "actor",
        "prompt",
        "summary",
        "startPath",
        "endPath",
        "truncated",
        "steps",
        "verify",
        "metadata",
    };

    // Upstream's DESCRIPTOR_FIELDS and the placement fields of a descriptor, in the order a recording lists them.
    private static readonly string[] DescriptorFields =
    [
        "role",
        "name",
        "testId",
        "placeholder",
        "selector",
        "inputPurpose",
        "within",
        "withinTestId",
        "actionLabel",
        "actionLabelPattern",
        "alertText",
        "text",
        "position",
        "twinsWithoutTestId",
        "countedOnEarlierLook",
    ];

    // The fields of a step after its name, summary and target, in the order a recording lists them.
    private static readonly string[] StepFields =
    [
        "destination",
        "value",
        "key",
        "replace",
        "derived",
        "url",
        "direction",
        "times",
        "text",
        "spans",
        "paths",
        "point",
        "viewport",
        "within",
        "from",
        "to",
        "size",
        "tab",
        "tool",
        "input",
        "outputDigest",
        "modifiers",
        "onPath",
        "alertDigest",
    ];

    private static readonly string[] CheckFields =
    [
        "testId",
        "role",
        "name",
        "text",
        "withinTestId",
        "withinLabel",
        "beforeLabel",
        "check",
        "expected",
    ];

    private static readonly JsonSerializerOptions Strict = new(JsonDefaults.Options)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    [GeneratedRegex(
        @"(?:^|\n)# e2e-checksum: ([a-f0-9]{64})[ \t]*(?:\n[ \t]*(?:#(?! e2e-checksum: )[^\n]*)?)*\z",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 2000
    )]
    private static partial Regex ChecksumLine();

    [GeneratedRegex(@"^(?:con|prn|aux|nul|com[1-9]|lpt[1-9])\z", RegexOptions.CultureInvariant)]
    private static partial Regex WindowsDeviceSlug();

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d+)?Z\z", RegexOptions.CultureInvariant)]
    private static partial Regex IsoInstant();

    [GeneratedRegex(
        @"^(?:[-+]?[0-9]+|0o[0-7]+|0x[0-9a-fA-F]+|[-+]?(?:\.[0-9]+|[0-9]+(?:\.[0-9]*)?)(?:[eE][-+]?[0-9]+)?|[-+]?\.(?:inf|Inf|INF)|\.(?:nan|NaN|NAN))\z",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 2000
    )]
    private static partial Regex CoreNumber();

    /// <summary>
    /// Upstream's <c>serializeRecording</c>: the document of <paramref name="entry"/> under <paramref name="keyHash"/>, or null when it
    /// cannot be written so that it reads back as the same values.
    /// </summary>
    public static string? SerializeRecording(string keyHash, CacheEntry entry, string? prompt = null)
    {
        var assertion = entry.AssertionDigest is not null;
        if (assertion && (entry.Actions.Count > 0 || entry.Truncated is not null))
        {
            return null;
        }

        var flat = JsonSerializer.SerializeToNode(entry, JsonDefaults.Options)!.AsObject();
        var document = new JsonObject();
        void Add(JsonObject map, string name, JsonNode? value)
        {
            if (value is not null)
            {
                map[name] = value;
            }
        }

        Add(document, "format", entry.Schema == FileStepCache.SchemaVersion ? TraceFormat : "trace-" + entry.Schema);
        Add(document, "test", RecordingTitle(entry));
        Add(document, "target", entry.TargetId);
        Add(document, "actor", entry.Actor);
        Add(document, "prompt", prompt);
        Add(document, "summary", assertion ? null : entry.Summary);
        Add(document, "startPath", entry.Route);
        Add(document, "endPath", entry.EndRoute);
        Add(document, "truncated", entry.Truncated);
        if (entry.Verify is { } checks)
        {
            document["verify"] = new JsonArray([
                .. checks.Select(check => (JsonNode)Ordered(check.ToJson(), CheckFields)),
            ]);
        }

        if (!assertion)
        {
            document["steps"] = new JsonArray([
                .. flat["actions"]!.AsArray().Select(action => (JsonNode)ToStep(action!.AsObject())),
            ]);
        }

        var metadata = new JsonObject { ["key"] = keyHash };
        Add(metadata, "recordedAt", entry.CreatedAt);
        Add(metadata, "evidence", entry.AssertionDigest);
        if (!assertion)
        {
            Add(metadata, "call", Identity.CallDigest(entry));
            Add(metadata, "repeat", entry.CallIndex is > 0 ? JsonValue.Create(entry.CallIndex.Value) : null);
            Add(
                metadata,
                "context",
                entry.KeyedBy is { } context ? Identity.ContextFingerprint(context) : entry.KeyedByFingerprint
            );
        }

        Add(metadata, "recordedBy", entry.RecordedBy);
        document["metadata"] = metadata;

        var review =
            assertion || entry.Verify is not { Count: > 0 } || entry.Actions.Any(action => action.Derived is not null);
        var yaml = new StringBuilder(review ? ReviewHeader : EditHeader).Append("\n\n");
        WriteMap(yaml, document, 0, SectionStarts);
        yaml.Append('\n');
        var text = yaml.Append(ChecksumPrefix).Append(Ids.CanonicalDigest(document)).Append('\n').ToString();
        var (value, reason) = ParseYaml(text);
        return
            reason is null
            && !IsEdited(text, value)
            && string.Equals(Ids.CanonicalJson(value), Ids.CanonicalJson(document), StringComparison.Ordinal)
            ? text
            : null;
    }

    /// <summary>Upstream's <c>parseRecording</c>.</summary>
    public static ParsedRecording ParseRecording(string source)
    {
        var text = NormalizeLineEndings(source);
        var (value, reason) = ParseYaml(text);
        if (reason is not null)
        {
            return new ParsedRecording(null, null, false, reason);
        }

        return value is JsonObject data
            ? ReadDocument(data, IsEdited(text, data))
            : new ParsedRecording(null, null, false, "expected a single plain YAML mapping");
    }

    // Upstream's readDocument: the document as an entry, in the shape the store's entry serializes to.
    private static ParsedRecording ReadDocument(JsonObject data, bool edited)
    {
        static ParsedRecording Fail(string reason) => new(null, null, false, reason);
        if (data.Any(pair => !Fields.Contains(pair.Key)))
        {
            return Fail("unknown top-level recording field");
        }

        if (data.TryGetPropertyValue("prompt", out var prompt) && Text(prompt) is null)
        {
            return Fail("prompt must be a string");
        }

        if (data["metadata"] is not JsonObject metadata)
        {
            return Fail("metadata must be a mapping");
        }

        var assertion = metadata.ContainsKey("evidence");
        if (
            assertion
            && (
                data.ContainsKey("steps")
                || data.ContainsKey("summary")
                || metadata.ContainsKey("call")
                || metadata.ContainsKey("context")
                || metadata.ContainsKey("repeat")
            )
        )
        {
            return Fail(
                "assertion recordings cannot include steps, summary, metadata.call, metadata.context, or metadata.repeat"
            );
        }

        var entry = new JsonObject();
        void Copy(JsonObject from, string name, string to)
        {
            if (from.TryGetPropertyValue(name, out var value))
            {
                entry[to] = value?.DeepClone();
            }
        }

        entry["schema"] = Text(data["format"]) == TraceFormat ? FileStepCache.SchemaVersion : 0;
        Copy(metadata, "recordedAt", "createdAt");
        Copy(data, "test", "test");
        Copy(data, "target", "targetId");
        Copy(data, "actor", "actor");
        Copy(data, "prompt", "instruction");
        Copy(data, "startPath", "route");
        Copy(data, "endPath", "endRoute");
        Copy(data, "truncated", "truncated");
        Copy(data, "verify", "verify");
        Copy(metadata, "call", "callDigest");
        Copy(metadata, "repeat", "callIndex");
        if (metadata.ContainsKey("call") && !entry.ContainsKey("callIndex"))
        {
            entry["callIndex"] = 0;
        }

        Copy(metadata, "evidence", "assertionDigest");
        if (assertion)
        {
            entry["summary"] = AssertionSummary;
            entry["actions"] = new JsonArray();
        }
        else
        {
            Copy(data, "summary", "summary");
            if (data.TryGetPropertyValue("steps", out var steps))
            {
                entry["actions"] = steps is JsonArray list
                    ? new JsonArray([.. list.Select(FromStep)])
                    : steps?.DeepClone();
            }
        }

        // Upstream's readRecordedModel: a blank or oversized attribution is dropped, and the entry still reads.
        if (CacheEntry.ReadRecordedBy(Text(metadata["recordedBy"])) is { } recordedBy)
        {
            entry["recordedBy"] = recordedBy;
        }

        if (metadata.TryGetPropertyValue("context", out var context))
        {
            entry[context is JsonObject ? "keyedBy" : "keyedByFingerprint"] = context?.DeepClone();
        }

        return new ParsedRecording(Text(metadata["key"]), entry, edited);
    }

    /// <summary>
    /// Upstream's <c>readTraceEntry</c> over a parsed recording, and its check that nothing was dropped on the way in: the entry, or null
    /// with the field that is wrong.
    /// </summary>
    [SlopwatchSuppress("SW003", "A value of the wrong type leaves no entry, and the caller names the field")]
    public static (CacheEntry? Entry, string? Field) ReadEntry(ParsedRecording parsed)
    {
        var document = parsed.Entry!;
        if (document["schema"]!.GetValue<int>() != FileStepCache.SchemaVersion)
        {
            return (null, "format");
        }

        if (Text(document["createdAt"]) is not { } createdAt || !IsoInstant().IsMatch(createdAt))
        {
            return (null, "metadata.recordedAt");
        }

        if (InvalidDocumentField(document) is { } invalid)
        {
            return (null, invalid);
        }

        // Upstream's readKeyContext drops a malformed context fingerprint, and the store's equality check then names metadata.context.
        var validFingerprint =
            !document.ContainsKey("keyedByFingerprint") || IsFingerprint(Text(document["keyedByFingerprint"]));
        CacheEntry? entry = null;
        string? field = null;
        try
        {
            var readable = validFingerprint ? document : WithoutFingerprint(document);
            entry = TraceRead.ReadTraceEntry(readable.Deserialize<CacheEntry>(Strict), path => field = path);
        }
        catch (JsonException)
        {
            // A field of the wrong type, or one no recording has: named by InvalidDocumentField above.
        }

        if (entry is not null && !validFingerprint)
        {
            return (null, "metadata.context");
        }

        if (
            entry is not null
            && string.Equals(
                Ids.CanonicalJson(JsonSerializer.SerializeToNode(entry, JsonDefaults.Options)),
                Ids.CanonicalJson(document),
                StringComparison.Ordinal
            )
        )
        {
            return (entry, null);
        }

        return (null, entry is null ? field ?? "verify" : "metadata.context");
    }

    private static JsonObject WithoutFingerprint(JsonObject document)
    {
        var copy = document.DeepClone().AsObject();
        copy.Remove("keyedByFingerprint");
        return copy;
    }

    // Upstream's readActionTrace over the recording's entry document, in its order: the first field that keeps it from reading, named as
    // upstream names it. A wrong type never becomes a typed CacheEntry, so it is named here.
    [SlopwatchSuppress("SW003", "A field that cannot be read is the field this method names")]
    private static string? InvalidDocumentField(JsonObject document)
    {
        if (
            !IsOptionalDescriptor(document["test"])
            || !IsOptionalDescriptor(document["targetId"])
            || !IsOptionalDescriptor(document["agent"])
            || !IsOptionalDescriptor(document["actor"])
            || !IsOptionalDigest(document["paramsDigest"])
            || !IsOptionalDigest(document["identityDigest"])
            || !IsOptionalDigest(document["callDigest"])
            || !IsOptionalCallIndex(document["callIndex"])
        )
        {
            return "provenance (test, target, actor, metadata.call, or metadata.repeat)";
        }

        if (
            document.TryGetPropertyValue("summary", out var summary)
            && !IsTextWithin(summary, Trace.MaxTraceSummaryChars)
        )
        {
            return "summary";
        }

        if (document.TryGetPropertyValue("route", out var route) && !IsTextWithin(route, Trace.MaxTraceInputChars))
        {
            return "startPath";
        }

        if (
            document.TryGetPropertyValue("endRoute", out var endRoute)
            && !IsTextWithin(endRoute, Trace.MaxTraceInputChars)
        )
        {
            return "endPath";
        }

        if (document.TryGetPropertyValue("truncated", out var truncated) && !IsBoolean(truncated))
        {
            return "truncated";
        }

        var assertion = document.ContainsKey("assertionDigest");
        if (assertion && !IsDigest(document["assertionDigest"]))
        {
            return "metadata.evidence";
        }

        if (assertion && document.ContainsKey("truncated"))
        {
            return "truncated";
        }

        if (
            document["actions"] is not JsonArray actions
            || actions.Count > Trace.MaxTraceActions
            || (actions.Count == 0) != assertion
        )
        {
            return "steps";
        }

        for (var index = 0; index < actions.Count; index++)
        {
            if (InvalidActionField(actions[index], index) is { } actionField)
            {
                return actionField;
            }
        }

        // A check of the wrong shape never becomes a typed entry, so its rule is read from the document, in the document's field order.
        // A recording that stopped at a gap may hold an empty list, so an empty one there is not the fault.
        var prefix =
            document["truncated"] is JsonValue isTruncated && isTruncated.GetValueKind() == JsonValueKind.True
            || (actions.Count > 0 && actions[^1] is JsonObject last && Text(last["kind"]) == "tool");
        string? problem = null;
        if (!(prefix && document["verify"] is JsonArray { Count: 0 }))
        {
            _ = Checks.ReadChecks(document["verify"], new ReadChecksOptions(Invalid: broken => problem = broken));
        }

        return problem is null ? null : "verify" + problem;
    }

    [SlopwatchSuppress("SW003", "A step that cannot be read is the field this method names")]
    private static string? InvalidActionField(JsonNode? node, int index)
    {
        var field = string.Create(CultureInfo.InvariantCulture, $"steps[{index}]");
        if (node is not JsonObject actionMap)
        {
            return field;
        }

        var core = new JsonObject();
        foreach (var (name, value) in actionMap)
        {
            if (name is not ("alertDigest" or "onPath"))
            {
                core[name] = value?.DeepClone();
            }
        }

        RecordedAction? action = null;
        try
        {
            action = core.Deserialize<RecordedAction>(Strict);
        }
        catch (JsonException)
        {
            // Named as the step below.
        }

        if (action is null || !TraceRead.IsValidAction(action))
        {
            return field;
        }

        if (!IsValidAlertDigest(actionMap, action))
        {
            return field + ".alertDigest";
        }

        if (!IsValidOnPath(actionMap, action))
        {
            return field + ".onPath";
        }

        return null;
    }

    private static bool IsValidAlertDigest(JsonObject action, RecordedAction parsed) =>
        !action.TryGetPropertyValue("alertDigest", out var value)
        || (
            value is JsonValue scalar
            && scalar.GetValueKind() == JsonValueKind.String
            && CacheEntry.IsOptionalDigest(scalar.GetValue<string>())
            && parsed.Kind is not ("tool" or "callTool")
        );

    private static bool IsValidOnPath(JsonObject action, RecordedAction parsed) =>
        !action.TryGetPropertyValue("onPath", out var value)
        || (
            value is JsonValue scalar
            && scalar.GetValueKind() == JsonValueKind.String
            && scalar.GetValue<string>() is { Length: > 0 and <= Trace.MaxTraceInputChars }
            && parsed.Kind is not ("tool" or "callTool")
        );

    private static bool IsTextWithin(JsonNode? node, int maxChars) =>
        node is JsonValue value
        && value.GetValueKind() == JsonValueKind.String
        && value.GetValue<string>().Length <= maxChars;

    private static bool IsBoolean(JsonNode? node) =>
        node is JsonValue value && value.GetValueKind() is JsonValueKind.True or JsonValueKind.False;

    private static bool IsOptionalDescriptor(JsonNode? node) =>
        node is null
        || (
            node is JsonValue value
            && value.GetValueKind() == JsonValueKind.String
            && CacheEntry.IsDescriptor(value.GetValue<string>())
        );

    private static bool IsOptionalDigest(JsonNode? node) => node is null || IsDigest(node);

    private static bool IsDigest(JsonNode? node) =>
        node is JsonValue value
        && value.GetValueKind() == JsonValueKind.String
        && CacheEntry.IsOptionalDigest(value.GetValue<string>());

    private static bool IsOptionalCallIndex(JsonNode? node)
    {
        if (node is null)
        {
            return true;
        }

        if (node is not JsonValue value || value.GetValueKind() != JsonValueKind.Number)
        {
            return false;
        }

        return value.TryGetValue<int>(out var index)
            ? index >= 0
            : value.TryGetValue<long>(out var whole) && whole is >= 0 and <= int.MaxValue;
    }

    private static bool IsFingerprint(string? value) =>
        value is not null && value.Length == Trace.KeyContextFields.Count * 8 && value.All(char.IsAsciiHexDigitLower);

    /// <summary>Upstream's <c>recordingSlug</c>: the readable part of a recording's file name.</summary>
    public static string RecordingSlug(CacheEntry entry)
    {
        var parts = RecordingTitle(entry)?.Split("::") ?? [];
        var title = parts.Length > 0 ? parts[0] : "";

        // A `file::title` id, or a bare path, is named by the file without its folders and extensions; a plain title is kept whole.
        if (
            parts.Length > 1
            || (title.Contains('/', StringComparison.Ordinal) && !title.Contains(' ', StringComparison.Ordinal))
        )
        {
            var fileName = title[(title.LastIndexOf('/') + 1)..].Split('.')[0];
            title = string.Join(' ', new[] { fileName }.Concat(parts.Skip(1)));
        }

        var normalized = new string([.. title.Where(c => !char.IsSurrogate(c))])
            .Normalize(NormalizationForm.FormKD)
            .ToLowerInvariant();
        var spelled = new StringBuilder();
        foreach (var c in normalized)
        {
            if (c is >= '\u0300' and <= '\u036f')
            {
                continue;
            }

            if (AsciiSpelling.TryGetValue(c, out var ascii))
            {
                spelled.Append(ascii);
            }
            else
            {
                spelled.Append(char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) ? c : ' ');
            }
        }

        var slug = "";
        foreach (var word in spelled.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var next = slug.Length == 0 ? word : slug + "-" + word;
            if (next.Length > MaxSlugChars)
            {
                break;
            }

            slug = next;
        }

        if (WindowsDeviceSlug().IsMatch(slug))
        {
            return "step-" + slug;
        }

        return slug.Length == 0 ? "step" : slug;
    }

    /// <summary>
    /// Upstream's <c>recordingTitle</c>: the test id as a person reads it. An entry read from a file (one that names its call) holds it
    /// already.
    /// </summary>
    public static string? RecordingTitle(CacheEntry entry)
    {
        if (entry.Test is not { } test)
        {
            return null;
        }

        if (entry.CallDigest is not null)
        {
            return Printable(test);
        }

        return string.Join(
            "::",
            test.Split("::").Select((part, index) => Printable(index == 0 ? part : Uri.UnescapeDataString(part)))
        );
    }

    private static string Printable(string text) => new([.. text.Select(c => char.IsControl(c) ? ' ' : c)]);

    private static string NormalizeLineEndings(string text) =>
        text.TrimStart('\uFEFF').Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    private static bool IsEdited(string text, JsonNode? value)
    {
        var match = ChecksumLine().Match(text);
        return !match.Success
            || !string.Equals(Ids.CanonicalDigest(value), match.Groups[1].Value, StringComparison.Ordinal);
    }

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : null;

    private static JsonObject Ordered(JsonObject map, IEnumerable<string> order)
    {
        var ordered = new JsonObject();
        foreach (var name in order)
        {
            if (map[name] is { } value)
            {
                ordered[name] = value.DeepClone();
            }
        }

        return ordered;
    }

    // A stored action as upstream's step: its kind is `name`, and the fields of its target are under `target`.
    private static JsonObject ToStep(JsonObject action)
    {
        var kind = Text(action["kind"]);
        var target = new JsonObject();
        foreach (var name in DescriptorFields)
        {
            var source = name == "text" && kind is "scrollUntil" or "tool" ? "targetText" : name;
            if (action[source] is { } value)
            {
                target[name] = value.DeepClone();
            }
        }

        var step = new JsonObject { ["name"] = kind };
        if (action["summary"] is { } summary)
        {
            step["summary"] = summary.DeepClone();
        }

        if (target.Count > 0)
        {
            step["target"] = target;
        }

        foreach (var name in StepFields)
        {
            var value = name switch
            {
                "text" => kind is "scrollUntil" or "tool" ? action["text"]?.DeepClone() : null,
                "value" when action["param"] is { } param => new JsonObject { ["param"] = param.DeepClone() },
                "within" => action["under"]?.DeepClone(),
                "from" or "to" => ToEnd(action[name]),
                _ => action[name]?.DeepClone(),
            };
            if (value is not null)
            {
                step[name] = value;
            }
        }

        return step;
    }

    private static JsonNode? ToEnd(JsonNode? end) => Rename(end, "under", "within");

    private static JsonNode? Rename(JsonNode? node, string from, string to)
    {
        if (node is not JsonObject map)
        {
            return node?.DeepClone();
        }

        var renamed = new JsonObject();
        foreach (var (name, value) in map)
        {
            renamed[name == from ? to : name] = value?.DeepClone();
        }

        return renamed;
    }

    // The inverse of ToStep. A step that spells a stored field its own way keeps the whole step under a name no action has, so it is refused.
    private static JsonNode? FromStep(JsonNode? node)
    {
        if (node is not JsonObject step)
        {
            return node?.DeepClone();
        }

        var kind = Text(step["name"]);
        var action = new JsonObject();
        var refused = false;
        foreach (var (name, value) in step)
        {
            switch (name)
            {
                case "name":
                    action["kind"] = value?.DeepClone();
                    break;
                case "summary":
                    action["summary"] = value?.DeepClone();
                    break;
                case "target":
                    if (value is not JsonObject target || target.Count == 0)
                    {
                        refused = true;
                        break;
                    }

                    foreach (var (field, text) in target)
                    {
                        refused |= !DescriptorFields.Contains(field);
                        action[field == "text" && kind is "scrollUntil" or "tool" ? "targetText" : field] =
                            text?.DeepClone();
                    }

                    break;
                case "text":
                    refused |= kind is not ("scrollUntil" or "tool");
                    action["text"] = value?.DeepClone();
                    break;
                case "value" when value is JsonObject reference:
                    refused |= reference.Count != 1 || reference["param"] is null;
                    action["param"] = reference["param"]?.DeepClone();
                    break;
                case "within":
                    action["under"] = value?.DeepClone();
                    break;
                case "from" or "to":
                    refused |= value is JsonObject end && end.ContainsKey("under");
                    action[name] = Rename(value, "within", "under");
                    break;
                default:
                    refused |= !StepFields.Contains(name);
                    action[name] = value?.DeepClone();
                    break;
            }
        }

        if (refused)
        {
            action["unknown"] = true;
        }

        return action;
    }

    private static void WriteMap(StringBuilder yaml, JsonObject map, int indent, string[]? sections = null)
    {
        var first = true;
        foreach (var (name, value) in map)
        {
            var section = sections?.Contains(name) == true;
            if (section)
            {
                yaml.Append('\n');
            }

            // The first key of a map in a list follows its dash on the same line.
            if (!(first && yaml.Length > 0 && yaml[^1] == ' '))
            {
                yaml.Append(' ', indent);
            }

            first = false;
            WriteScalar(yaml, name, indent, key: true);
            yaml.Append(':');
            WriteValue(yaml, value, indent + 2, section);
        }
    }

    // A value after `key:`, ending in a new line. `spaced` puts a blank line between the maps of a list.
    private static void WriteValue(StringBuilder yaml, JsonNode? value, int indent, bool spaced)
    {
        switch (value)
        {
            case JsonObject { Count: > 0 } map:
                yaml.Append('\n');
                WriteMap(yaml, map, indent);
                break;
            case JsonArray { Count: > 0 } list:
                yaml.Append('\n');
                for (var index = 0; index < list.Count; index++)
                {
                    var item = list[index];
                    if (spaced && index > 0 && item is JsonObject)
                    {
                        yaml.Append('\n');
                    }

                    yaml.Append(' ', indent).Append('-');
                    if (item is JsonObject { Count: > 0 } entry)
                    {
                        yaml.Append(' ');
                        WriteMap(yaml, entry, indent + 2);
                    }
                    else
                    {
                        WriteValue(yaml, item, indent + 2, spaced: false);
                    }
                }

                break;
            default:
                yaml.Append(' ');
                switch (value)
                {
                    case null:
                        yaml.Append("null");
                        break;
                    case JsonObject:
                        yaml.Append("{}");
                        break;
                    case JsonArray:
                        yaml.Append("[]");
                        break;
                    default:
                        if (Text(value) is { } text)
                        {
                            WriteScalar(yaml, text, indent, key: false);
                        }
                        else
                        {
                            yaml.Append(value.ToJsonString());
                        }

                        break;
                }

                yaml.Append('\n');
                break;
        }
    }

    // A string as a plain scalar when it reads back as that string, a literal block for plain multiline text, else double-quoted.
    private static void WriteScalar(StringBuilder yaml, string text, int indent, bool key)
    {
        if (IsPlain(text))
        {
            yaml.Append(text);
        }
        else if (!key && IsBlock(text))
        {
            var ends = text.EndsWith('\n');
            yaml.Append(ends ? "|" : "|-");
            foreach (var line in (ends ? text[..^1] : text).Split('\n'))
            {
                yaml.Append('\n');
                if (line.Length > 0)
                {
                    yaml.Append(' ', indent).Append(line);
                }
            }
        }
        else
        {
            yaml.Append('"');
            foreach (var c in text)
            {
                _ = c switch
                {
                    '"' => yaml.Append("\\\""),
                    '\\' => yaml.Append("\\\\"),
                    '\n' => yaml.Append("\\n"),
                    '\r' => yaml.Append("\\r"),
                    '\t' => yaml.Append("\\t"),
                    _ when IsUnprintable(c) => yaml.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:x4}"),
                    _ => yaml.Append(c),
                };
            }

            yaml.Append('"');
        }
    }

    private static bool IsUnprintable(char c) => char.IsControl(c) || c is '\u2028' or '\u2029' or '\uFEFF' or '\uFFFE';

    private static bool IsPlain(string text) =>
        text.Length > 0
        && !char.IsWhiteSpace(text[0])
        && !char.IsWhiteSpace(text[^1])
        && !"-?:,[]{}#&*!|>'\"%@`".Contains(text[0], StringComparison.Ordinal)
        && !text.Contains(": ", StringComparison.Ordinal)
        && !text.Contains(" #", StringComparison.Ordinal)
        && text[^1] != ':'
        && !text.Any(IsUnprintable)
        && PlainValue(text) is { } value
        && Text(value) is not null;

    private static bool IsBlock(string text) =>
        text.Contains('\n', StringComparison.Ordinal)
        && !char.IsWhiteSpace(text[0])
        && !text.EndsWith("\n\n", StringComparison.Ordinal)
        && !text.Any(c => c != '\n' && IsUnprintable(c))
        && !text.Split('\n').Any(line => line.EndsWith(' '));

    // The YAML 1.2 core schema's reading of a plain scalar. Null for `null`.
    private static JsonNode? PlainValue(string text)
    {
        switch (text)
        {
            case "" or "~" or "null" or "Null" or "NULL":
                return null;
            case "true" or "True" or "TRUE":
                return JsonValue.Create(true);
            case "false" or "False" or "FALSE":
                return JsonValue.Create(false);
        }

        if (!CoreNumber().IsMatch(text))
        {
            return JsonValue.Create(text);
        }

        if (long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var whole))
        {
            return JsonValue.Create(whole);
        }

        if (text.StartsWith("0x", StringComparison.Ordinal) || text.StartsWith("0o", StringComparison.Ordinal))
        {
            try
            {
                return JsonValue.Create(Convert.ToInt64(text[2..], text[1] == 'x' ? 16 : 8));
            }
            catch (OverflowException)
            {
                return JsonValue.Create(text);
            }
        }

        return
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            && double.IsFinite(number)
            ? JsonValue.Create(number)
            : JsonValue.Create(text);
    }

    // One YAML document as JSON values: no aliases, no tags, no repeated keys. The reason names a place, never the text there.
    private static (JsonNode? Value, string? Reason) ParseYaml(string text)
    {
        try
        {
            using var reader = new StringReader(text);
            var parser = new Parser(reader);
            parser.MoveNext();
            if (!parser.MoveNext() || parser.Current is not DocumentStart)
            {
                return (null, null);
            }

            parser.MoveNext();
            var value = ReadNode(parser, 0);
            parser.MoveNext();
            return parser.Current is DocumentEnd && parser.MoveNext() && parser.Current is StreamEnd
                ? (value, null)
                : (null, "expected a single plain YAML mapping");
        }
        catch (YamlException ex)
        {
            var (line, column) = Position(text, ex.Start);
            return (null, string.Create(CultureInfo.InvariantCulture, $"invalid YAML at line {line}, column {column}"));
        }
        catch (InvalidDataException ex)
        {
            return (null, ex.Message);
        }
    }

    // The parser places an error at the end of the input on the line after it: report the end of the last line instead.
    private static (long Line, long Column) Position(string text, Mark mark)
    {
        var lines = text.TrimEnd('\n').Split('\n');
        return mark.Line > lines.Length ? (lines.Length, lines[^1].Length + 1) : (mark.Line, mark.Column);
    }

    // Reads the node at the parser's current event and leaves it on the node's last event.
    private static JsonNode? ReadNode(Parser parser, int depth)
    {
        var current = parser.Current;
        InvalidDataException Unsupported(string what) =>
            new(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"invalid YAML at line {current!.Start.Line}, column {current.Start.Column} ({what})"
                )
            );
        if (current is AnchorAlias)
        {
            throw new InvalidDataException("could not read YAML values. Aliases are unsupported");
        }

        if (current is NodeEvent node && !node.Tag.IsEmpty)
        {
            throw Unsupported("tags are unsupported");
        }

        if (depth > MaxDepth)
        {
            throw Unsupported("nested too deeply");
        }

        switch (current)
        {
            case Scalar scalar:
                return scalar.Style == ScalarStyle.Plain ? PlainValue(scalar.Value) : JsonValue.Create(scalar.Value);
            case SequenceStart:
                var list = new JsonArray();
                while (parser.MoveNext() && parser.Current is not SequenceEnd)
                {
                    list.Add(ReadNode(parser, depth + 1));
                }

                return list;
            case MappingStart:
                var map = new JsonObject();
                while (parser.MoveNext() && parser.Current is not MappingEnd)
                {
                    if (parser.Current is not Scalar key)
                    {
                        throw Unsupported("a key must be a string");
                    }

                    parser.MoveNext();
                    if (!map.TryAdd(key.Value, ReadNode(parser, depth + 1)))
                    {
                        throw Unsupported("a key is repeated");
                    }
                }

                return map;
            default:
                throw Unsupported("unexpected content");
        }
    }
}
