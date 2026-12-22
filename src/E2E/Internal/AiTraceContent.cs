// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace E2E.Internal;

/// <summary>
/// What an AI trace keeps of a model call's content (upstream's <c>ai-trace-content.ts</c> of <c>@e2e-dev/otel</c>). The recorder writes
/// content as JSON text (messages in the GenAI shapes, tool arguments and results); this omits inline media and redacts it value by value.
/// </summary>
internal static partial class AiTraceContent
{
    /// <summary>Only parse known JSON fields. Error messages, names and labels are always plain text.</summary>
    private static readonly HashSet<string> JsonAttributes = new(StringComparer.Ordinal)
    {
        "gen_ai.input.messages",
        "gen_ai.output.messages",
        "ai.decision.state",
        "gen_ai.system_instructions",
        "gen_ai.tool.definitions",
        "gen_ai.tool.call.arguments",
        "gen_ai.tool.call.result",
        "ai.response.providerMetadata",
        "ai.response.sources",
        "ai.response.usage",
        "ai.prompt.toolChoice",
        "ai.decision.questions",
        "ai.decision.answers",
    };

    /// <summary>Keep both values when two keys redact to the same name.</summary>
    public static string UniqueName(HashSet<string> taken, string name)
    {
        var unique = name;
        for (var n = 2; taken.Contains(unique); n++)
        {
            unique = name + " (" + n.ToString(CultureInfo.InvariantCulture) + ")";
        }

        taken.Add(unique);
        return unique;
    }

    /// <summary>A numeric secret (a PIN, a one-time code) can arrive as a number.</summary>
    public static object RedactedNumber(object value, Func<string, string> redact)
    {
        var text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        var redacted = redact(text);
        return string.Equals(redacted, text, StringComparison.Ordinal) ? value : redacted;
    }

    /// <summary>Redact after unescaping each value. Never fall back to raw content on malformed or overly deep JSON.</summary>
    public static string? RedactedContent(string key, string text, Func<string, string> redact)
    {
        if (!JsonAttributes.Contains(key))
        {
            return null;
        }

        try
        {
            return RedactedJson(JsonNode.Parse(text), redact)?.ToJsonString(AiTrace.Options) ?? "null";
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return "\"[content omitted]\"";
        }
    }

    private static JsonNode? RedactedJson(JsonNode? node, Func<string, string> redact)
    {
        switch (node)
        {
            case JsonObject record:
                var copy = new JsonObject();
                var taken = new HashSet<string>(StringComparer.Ordinal);
                foreach (var (key, entry) in record)
                {
                    copy[UniqueName(taken, redact(key))] = RedactedJson(entry, redact);
                }

                return copy;
            case JsonArray list:
                return new JsonArray([.. list.Select(item => RedactedJson(item, redact))]);
            case JsonValue value when value.TryGetValue<string>(out var text):
                return JsonValue.Create(redact(text));
            case JsonValue value when value.GetValueKind() == JsonValueKind.Number:
                var number = value.ToJsonString(AiTrace.Options);
                var redacted = redact(number);
                return string.Equals(redacted, number, StringComparison.Ordinal)
                    ? value.DeepClone()
                    : JsonValue.Create(redacted);
            default:
                return node?.DeepClone();
        }
    }

    /// <summary>
    /// The SDK-shaped messages as the GenAI message shapes (<c>{ role, parts }</c>) the OpenTelemetry integration of the AI SDK writes,
    /// with inline media already omitted by <see cref="TraceMessages"/>.
    /// </summary>
    public static List<object?> GenAiMessages(IReadOnlyList<object?> messages, string? finishReason = null)
    {
        var result = new List<object?>();
        foreach (var message in messages)
        {
            if (AsObject(message) is not { } record || record.GetValueOrDefault("role") is not string role)
            {
                result.Add(message);
                continue;
            }

            var parts = new List<object?>();
            switch (record.GetValueOrDefault("content"))
            {
                case string text:
                    parts.Add(Part("text", ("content", text)));
                    break;
                case IReadOnlyList<object?> content:
                    parts.AddRange(content.Select(GenAiPart));
                    break;
            }

            var shaped = new Dictionary<string, object?>(StringComparer.Ordinal) { ["role"] = role, ["parts"] = parts };
            if (finishReason is not null)
            {
                shaped["finish_reason"] = finishReason;
            }

            result.Add(shaped);
        }

        return result;
    }

    private static object? GenAiPart(object? part)
    {
        if (AsObject(part) is not { } record)
        {
            return part;
        }

        var mediaType = record.GetValueOrDefault("mediaType");
        switch (record.GetValueOrDefault("type") as string)
        {
            case "text":
                return Part("text", ("content", record.GetValueOrDefault("text")));
            case "image":
                return MediaPart(record.GetValueOrDefault("image"), mediaType ?? "image/*");
            case "file" or "reasoning-file":
                var data = AsObject(record.GetValueOrDefault("data"));
                switch (data?.GetValueOrDefault("type") as string)
                {
                    case "data":
                        return MediaPart(data!.GetValueOrDefault("data"), mediaType, blob: true);
                    case "url":
                        return MediaPart(data!.GetValueOrDefault("url"), mediaType, blob: false);
                    case "text":
                        return Part("text", ("content", data!.GetValueOrDefault("text")));
                    case "reference" when AsObject(data!.GetValueOrDefault("reference")) is { } reference:
                        return Part(
                            "text",
                            (
                                "content",
                                string.Join(
                                    ", ",
                                    reference.Select(entry =>
                                        entry.Key + ": " + Convert.ToString(entry.Value, CultureInfo.InvariantCulture)
                                    )
                                )
                            )
                        );
                    default:
                        return MediaPart(record.GetValueOrDefault("data"), mediaType);
                }

            case "tool-call":
                return Part(
                    "tool_call",
                    ("id", record.GetValueOrDefault("toolCallId")),
                    ("name", record.GetValueOrDefault("toolName")),
                    ("arguments", record.GetValueOrDefault("input"))
                );
            case "tool-result":
                var output = AsObject(record.GetValueOrDefault("output"));
                return Part(
                    "tool_call_response",
                    ("id", record.GetValueOrDefault("toolCallId")),
                    (
                        "response",
                        output is null ? null
                        : string.Equals(output.GetValueOrDefault("type") as string, "content", StringComparison.Ordinal)
                            ? output
                        : output.GetValueOrDefault("value")
                    )
                );
            default:
                return part;
        }
    }

    // Inline bytes become a blob and a remote URL a uri, whichever way the SDK part carried it.
    private static Dictionary<string, object?> MediaPart(object? value, object? mediaType, bool? blob = null)
    {
        var isUri =
            blob is false || (blob is null && (value is Uri || (value is string text && UrlScheme().IsMatch(text))));
        var kind = (mediaType as string)?.Split('/')[0];
        var fields = new List<(string, object?)> { ("mime_type", mediaType) };
        if (kind is "image" or "audio" or "video")
        {
            fields.Add(("modality", kind));
        }

        fields.Add(isUri ? ("uri", value is Uri uri ? uri.OriginalString : value) : ("content", value));
        return Part(isUri ? "uri" : "blob", [.. fields]);
    }

    private static Dictionary<string, object?> Part(string type, params (string Key, object? Value)[] fields)
    {
        var part = new Dictionary<string, object?>(StringComparer.Ordinal) { ["type"] = type };
        foreach (var (key, value) in fields)
        {
            part[key] = value;
        }

        return part;
    }

    /// <summary>Copies messages with inline media omitted, without inspecting user JSON.</summary>
    public static List<object?>? TraceMessages(IReadOnlyList<object?>? messages)
    {
        return messages
            ?.Select(message =>
            {
                if (
                    AsObject(message) is not { } record
                    || !record.TryGetValue("role", out var role)
                    || role is not ("user" or "assistant" or "tool")
                )
                {
                    return message;
                }

                return With(record, "content", TraceContent(record.GetValueOrDefault("content")));
            })
            .ToList();
    }

    // Omits encoded media only in content parts and structured tool outputs.
    private static object? TraceContent(object? content)
    {
        if (content is not IReadOnlyList<object?> parts)
        {
            return content;
        }

        return parts
            .Select(part =>
            {
                if (AsObject(part) is not { } record)
                {
                    return part;
                }

                switch (record.GetValueOrDefault("type") as string)
                {
                    case "image":
                        return With(record, "image", OmitInlineData(record.GetValueOrDefault("image")));
                    case "file" or "reasoning-file":
                        var data = AsObject(record.GetValueOrDefault("data"));
                        return (data?.GetValueOrDefault("type") as string) switch
                        {
                            "data" => With(
                                record,
                                "data",
                                With(data!, "data", OmitInlineData(data!.GetValueOrDefault("data")))
                            ),
                            "url" => With(
                                record,
                                "data",
                                With(data!, "url", OmitDataUrl(data!.GetValueOrDefault("url")))
                            ),
                            _ => With(record, "data", OmitInlineData(record.GetValueOrDefault("data"))),
                        };
                    case "image-data" or "file-data":
                        return With(record, "data", OmitInlineData(record.GetValueOrDefault("data")));
                    case "image-url" or "file-url":
                        return With(record, "url", OmitDataUrl(record.GetValueOrDefault("url")));
                    case "tool-result":
                        var output = AsObject(record.GetValueOrDefault("output"));
                        return string.Equals(
                            output?.GetValueOrDefault("type") as string,
                            "content",
                            StringComparison.Ordinal
                        )
                            ? With(
                                record,
                                "output",
                                With(output!, "value", TraceContent(output!.GetValueOrDefault("value")))
                            )
                            : part;
                    default:
                        return part;
                }
            })
            .ToList();
    }

    /// <summary>
    /// Splits the content parts of a model response into the parts to keep in its messages and the source parts, because the trace
    /// writes the sources as <c>ai.response.sources</c> on the chat span and not as message parts (upstream's
    /// <c>onLanguageModelCallEnd</c> filters <c>part.type === 'source'</c>).
    /// </summary>
    internal static (List<object?> Kept, List<object?> Sources) SplitSources(IReadOnlyList<object?>? parts)
    {
        var kept = new List<object?>();
        var sources = new List<object?>();
        if (parts is null)
        {
            return (kept, sources);
        }

        foreach (var part in parts)
        {
            if (AsObject(part) is { } record && record.GetValueOrDefault("type") is "source")
            {
                sources.Add(part);
            }
            else
            {
                kept.Add(part);
            }
        }

        return (kept, sources);
    }

    /// <summary>
    /// The source parts as upstream's <c>traceSource</c> writes them: a URL source keeps its URL (a data URL is replaced by a byte
    /// note), a document source keeps its title, media type and file name.
    /// </summary>
    internal static List<object?> TraceSources(IReadOnlyList<object?>? sources)
    {
        var result = new List<object?>();
        if (sources is null)
        {
            return result;
        }

        foreach (var source in sources)
        {
            if (AsObject(source) is not { } record)
            {
                result.Add(source);
                continue;
            }

            var id = record.GetValueOrDefault("id");
            if (string.Equals(record.GetValueOrDefault("sourceType") as string, "url", StringComparison.Ordinal))
            {
                var traced = new Dictionary<string, object?> { ["sourceType"] = "url", ["id"] = id };
                if (record.TryGetValue("title", out var title) && title is not null)
                {
                    traced["title"] = title;
                }

                traced["url"] = OmitDataUrl(record.GetValueOrDefault("url"));
                result.Add(traced);
            }
            else
            {
                var traced = new Dictionary<string, object?> { ["sourceType"] = "document", ["id"] = id };
                if (record.TryGetValue("title", out var documentTitle) && documentTitle is not null)
                {
                    traced["title"] = documentTitle;
                }

                if (record.TryGetValue("mediaType", out var mediaType) && mediaType is not null)
                {
                    traced["mediaType"] = mediaType;
                }

                if (record.TryGetValue("filename", out var fileName) && fileName is not null)
                {
                    traced["filename"] = fileName;
                }

                result.Add(traced);
            }
        }

        return result;
    }

    /// <summary>
    /// The decision state as the trace writes it: a file part with text or reference data becomes a text part, and any other
    /// file part keeps its shape with inline bytes omitted (upstream's <c>readableFile</c> plus <c>omitInlineData</c>).
    /// </summary>
    internal static List<object?> TraceDecisionState(IReadOnlyList<object?>? state)
    {
        if (state is null)
        {
            return [];
        }

        var result = new List<object?>();
        foreach (var part in state)
        {
            if (AsObject(part) is not { } record || record.GetValueOrDefault("type") is not "file")
            {
                result.Add(part);
                continue;
            }

            if (AsObject(record.GetValueOrDefault("data")) is not { } data)
            {
                // The data is inline bytes or a URL: omit it.
                result.Add(With(record, "data", OmitInlineData(record.GetValueOrDefault("data"))));
                continue;
            }

            switch (data.GetValueOrDefault("type") as string)
            {
                case "text":
                    result.Add(
                        new Dictionary<string, object?> { ["type"] = "text", ["text"] = data.GetValueOrDefault("text") }
                    );
                    break;
                case "reference":
                    var reference = data.GetValueOrDefault("reference");
                    var text = new List<string>();
                    if (reference is IReadOnlyDictionary<string, object?> referenceRecord)
                    {
                        foreach (var (provider, id) in referenceRecord)
                        {
                            text.Add(provider + ": " + Convert.ToString(id, CultureInfo.InvariantCulture));
                        }
                    }

                    result.Add(
                        new Dictionary<string, object?> { ["type"] = "text", ["text"] = string.Join(", ", text) }
                    );
                    break;
                default:
                    result.Add(With(record, "data", OmitInlineData(InlineData(record.GetValueOrDefault("data")))));
                    break;
            }
        }

        return result;
    }

    // The inline bytes of a file part's data: { type: 'data', data } or { type: 'url', url }.
    private static object? InlineData(object? data)
    {
        if (data is not IReadOnlyDictionary<string, object?> dict)
        {
            return data;
        }

        return dict.GetValueOrDefault(dict.GetValueOrDefault("type") as string is "data" ? "data" : "url");
    }

    // The object fields needed to read a content part.
    private static IReadOnlyDictionary<string, object?>? AsObject(object? value) =>
        value as IReadOnlyDictionary<string, object?>;

    private static Dictionary<string, object?> With(
        IReadOnlyDictionary<string, object?> record,
        string key,
        object? value
    )
    {
        var copy = new Dictionary<string, object?>(record, StringComparer.Ordinal) { [key] = value };
        return copy;
    }

    // Keeps remote URLs and references while omitting inline binary data without decoding it.
    private static object? OmitInlineData(object? value)
    {
        switch (value)
        {
            case byte[] bytes:
                return BinaryNote(bytes.Length);
            case ReadOnlyMemory<byte> memory:
                return BinaryNote(memory.Length);
            case Uri uri:
                return OmitDataUrl(uri);
            case not string:
                return value;
        }

        var text = (string)value;
        if (text.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            var comma = text.IndexOf(',', StringComparison.Ordinal);
            if (comma < 0)
            {
                return "[content omitted]";
            }

            var payload = text[(comma + 1)..];
            return text[..comma].EndsWith(";base64", StringComparison.OrdinalIgnoreCase)
                ? BinaryNote(DecodedLength(WhiteSpace().Replace(payload, "")))
                // Each percent escape represents one byte, even when it isn't valid UTF-8.
                : BinaryNote(System.Text.Encoding.UTF8.GetByteCount(PercentEscape().Replace(payload, "x")));
        }

        var prefix = Base64DataPrefix().Match(text);
        if (!prefix.Success && UrlScheme().IsMatch(text))
        {
            return value;
        }

        var encoded = WhiteSpace().Replace(prefix.Success ? text[prefix.Length..] : text, "");
        return BinaryNote(DecodedLength(encoded));
    }

    // A base64 data URL contains inline bytes; other URL forms remain useful diagnostics.
    private static object? OmitDataUrl(object? value)
    {
        var url = value is Uri uri ? uri.OriginalString : value;
        return url is string text && text.StartsWith("data:", StringComparison.OrdinalIgnoreCase)
            ? OmitInlineData(text)
            : value;
    }

    // What the base64 text decodes to, as Node's Buffer.byteLength counts it: unpadded text counts too.
    private static int DecodedLength(string encoded)
    {
        var length = encoded.Length;
        if (length > 0 && encoded[^1] == '=')
        {
            length--;
        }

        if (encoded.Length > 1 && encoded[^2] == '=')
        {
            length--;
        }

        return (int)((long)length * 3 >> 2);
    }

    // The existing devtools-compatible marker for omitted media.
    private static string BinaryNote(int bytes) =>
        "[binary " + bytes.ToString(CultureInfo.InvariantCulture) + " bytes omitted]";

    [GeneratedRegex(@"^data:[^,]*;base64,", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Base64DataPrefix();

    [GeneratedRegex(@"^[a-z][a-z\d+.-]*:", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UrlScheme();

    [GeneratedRegex(@"%[\da-f]{2}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PercentEscape();

    [GeneratedRegex(@"\s")]
    private static partial Regex WhiteSpace();
}
