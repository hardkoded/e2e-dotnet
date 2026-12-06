// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace E2E;

/// <summary>The limits <see cref="ToolOutput.BoundToolOutput"/> cuts to (upstream's <c>limits</c> argument, <c>{ maxLines, maxBytes }</c>).</summary>
/// <param name="MaxLines">Lines the result keeps, notice included.</param>
/// <param name="MaxBytes">UTF-8 bytes the result keeps, notice included.</param>
internal readonly record struct ToolOutputLimits(int MaxLines, int MaxBytes);

/// <summary>A project tool's result after <see cref="ToolOutput.BoundToolOutput"/> (upstream's <c>BoundToolOutput</c> interface).</summary>
/// <param name="Text">The result, with the notice appended when it was cut.</param>
/// <param name="Truncated">Whether a limit cut the result.</param>
/// <param name="By">Which limit cut the result, <c>lines</c> or <c>bytes</c>; <see langword="null"/> when it fit.</param>
/// <param name="TotalLines">Lines of the result before the cut.</param>
/// <param name="TotalBytes">UTF-8 bytes of the result before the cut.</param>
internal readonly record struct BoundToolOutput(
    string Text,
    bool Truncated,
    string? By,
    int TotalLines,
    int TotalBytes
);

/// <summary>
/// The bound on what a project tool may hand the model in one result (upstream's <c>agent/tool-output.ts</c>). A tool that returns a
/// whole log or API payload would otherwise put it in the transcript for every later turn of the step. Two limits apply, lines and
/// bytes, whichever is reached first; the cut never splits a line, and the notice says exactly how much was left out, so the model
/// can ask for a narrower result instead of guessing at what it did not see.
/// </summary>
internal static class ToolOutput
{
    /// <summary>Lines a tool result keeps (upstream's <c>MAX_TOOL_OUTPUT_LINES</c>).</summary>
    internal const int MaxToolOutputLines = 400;

    /// <summary>Bytes a tool result keeps; screens are bounded separately by the observation budget (upstream's <c>MAX_TOOL_OUTPUT_BYTES</c>).</summary>
    internal const int MaxToolOutputBytes = 16 * 1024;

    /// <summary>Bytes set aside for the notice, so the whole result stays inside the limits (upstream's <c>NOTICE_RESERVE_BYTES</c>).</summary>
    private const int NoticeReserveBytes = 256;

    /// <summary>Lines set aside for the notice (upstream's <c>NOTICE_RESERVE_LINES</c>).</summary>
    private const int NoticeReserveLines = 1;

    private const string LinesLimit = "lines";
    private const string BytesLimit = "bytes";

    /// <summary>
    /// Cuts a tool result to the limits, with a notice naming what is missing. The cut lands on a line boundary, except for a first
    /// line that alone exceeds the byte budget, which keeps its head. The result, notice included, fits the limits it advertises.
    /// </summary>
    internal static BoundToolOutput BoundToolOutput(string text, ToolOutputLimits? limits = null)
    {
        var (maxLines, maxBytes) = limits ?? new ToolOutputLimits(MaxToolOutputLines, MaxToolOutputBytes);
        var totalBytes = Encoding.UTF8.GetByteCount(text);
        var lines = text.Split('\n');
        var totalLines = lines.Length;
        if (totalLines <= maxLines && totalBytes <= maxBytes)
        {
            return new BoundToolOutput(text, false, null, totalLines, totalBytes);
        }

        var lineBudget = Math.Max(1, maxLines - NoticeReserveLines);
        var byteBudget = Math.Max(64, maxBytes - NoticeReserveBytes);
        List<string> kept = [];
        var bytes = 0;
        var by = LinesLimit;
        foreach (var line in lines)
        {
            if (kept.Count >= lineBudget)
            {
                break;
            }

            var lineBytes = Encoding.UTF8.GetByteCount(line) + (kept.Count == 0 ? 0 : 1);
            if (bytes + lineBytes > byteBudget)
            {
                by = BytesLimit;
                break;
            }

            kept.Add(line);
            bytes += lineBytes;
        }

        // A first line longer than the whole byte budget keeps nothing of the text; its head is better than an empty result, and the
        // notice still says so. A cut inside a character leaves replacement characters at the end, which are dropped.
        if (kept.Count == 0)
        {
            var head = Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(text).AsSpan(0, byteBudget)).TrimEnd('�');
            kept.Add(head);
            bytes = Encoding.UTF8.GetByteCount(head);
        }

        var notice = string.Create(
            CultureInfo.InvariantCulture,
            $"[tool output truncated: showing {kept.Count} of {totalLines} lines, {FormatBytes(bytes)} of {FormatBytes(totalBytes)}; the {by} limit was reached. Ask for a narrower result if you need the rest.]"
        );
        return new BoundToolOutput(string.Join('\n', kept) + "\n" + notice, true, by, totalLines, totalBytes);
    }

    /// <summary>
    /// A project tool's result as the model may read it (upstream's <c>boundToolResult</c>): text cut by <see cref="BoundToolOutput"/>, and a
    /// structured result as it is while its JSON fits the byte limit. A larger one is sent as its JSON text, cut to the byte limit with the
    /// same notice. The JSON is compact, one line, so the line limit never cuts it short of the bytes. A project tool of the port returns text,
    /// which <c>ActTools</c> bounds; this is the one bound for both.
    /// </summary>
    internal static object? BoundToolResult(object? result)
    {
        if (result is string text)
        {
            return BoundToolOutput(text).Text;
        }

        var json = JsonSerializer.Serialize(result, CompactJson);
        return Encoding.UTF8.GetByteCount(json) <= MaxToolOutputBytes ? result : BoundToolOutput(json).Text;
    }

    /// <summary>JSON as <c>JSON.stringify</c> writes it: compact, and a character the model reads kept as it is (a secret marker keeps its <c>&lt;</c>).</summary>
    internal static readonly JsonSerializerOptions CompactJson = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// What the model reads of a tool's <see cref="AgentToolModelOutput"/> (upstream's <c>modelOutputEvidence</c>): its text or JSON, and the
    /// text parts of a content list, a media part as <see langword="null"/>. Media is left out, since no typed value is matched against it and
    /// its size would cut the evidence.
    /// </summary>
    internal static JsonNode? ModelOutputEvidence(AgentToolModelOutput output) =>
        output switch
        {
            AgentToolModelOutput.Text text => JsonValue.Create(text.Value),
            AgentToolModelOutput.Json json => json.Value?.DeepClone(),
            AgentToolModelOutput.Content content => new JsonArray(
                content
                    .Parts.Select(part => part is AgentToolOutputPart.Text text ? JsonValue.Create(text.Value) : null)
                    .ToArray()
            ),
            _ => null,
        };

    /// <summary>A result as the text the model reads when nothing renders it: a string as it is, anything else as its compact JSON.</summary>
    internal static string CompactText(JsonNode? result) =>
        result is JsonValue value && value.TryGetValue<string>(out var text) ? text
        : result is null ? "null"
        : result.ToJsonString(CompactJson);

    /// <summary>
    /// Redacts every text field and key of a tool result before it enters model history (upstream's <c>redactToolResult</c>).
    /// </summary>
    internal static JsonNode? RedactToolResult(JsonNode? result, Func<string, string> redact) =>
        result switch
        {
            JsonObject map => RedactEntries(map, redact),
            JsonArray list => new JsonArray(list.Select(entry => RedactToolResult(entry, redact)).ToArray()),
            JsonValue leaf when leaf.GetValueKind() == JsonValueKind.String => JsonValue.Create(
                redact(leaf.GetValue<string>())
            ),
            _ => result?.DeepClone(),
        };

    // Two keys that redact to the same text keep the later value, as an object built from entries does upstream.
    private static JsonObject RedactEntries(JsonObject map, Func<string, string> redact)
    {
        var redacted = new JsonObject();
        foreach (var (key, entry) in map)
        {
            redacted[redact(key)] = RedactToolResult(entry, redact);
        }

        return redacted;
    }

    private static string FormatBytes(int bytes) =>
        bytes < 1024
            ? bytes.ToString(CultureInfo.InvariantCulture) + " B"
            : (bytes / 1024.0).ToString("F1", CultureInfo.InvariantCulture) + " KB";

    /// <summary>Characters of one string of a tool result kept as evidence (upstream's <c>MAX_TOOL_TEXT_CHARS</c>).</summary>
    private const int MaxToolTextChars = MaxToolOutputBytes;

    // Where a step keeps what its tools returned (upstream's `toolOutputSinks`): by executor context, so the tool loop can report the
    // results of tools that never pass through `budgets.runTool`.
    private static readonly ConditionalWeakTable<StepExecutorContext, Action<JsonNode?>> Sinks = [];

    /// <summary>Registers where a step keeps what its tools returned (upstream's <c>toolOutputSinks.set</c>).</summary>
    internal static void SetSink(StepExecutorContext context, Action<JsonNode?> sink) =>
        Sinks.AddOrUpdate(context, sink);

    /// <summary>The step's sink for what its tools returned, or null for a context the runtime did not open (upstream's <c>toolOutputSinks.get</c>).</summary>
    internal static Action<JsonNode?>? GetSink(StepExecutorContext context) =>
        Sinks.TryGetValue(context, out var sink) ? sink : null;

    /// <summary>
    /// The strings and numbers a tool result holds as the model reads them, as text (upstream's <c>toolOutputTexts</c>). An object key with
    /// a digit in it is listed too: a result keyed by id shows the id as a key, while a key like <c>name</c> is the tool's wording and would
    /// only make the word unreplayable. <c>Truncated</c> says the list is not the whole result: it held more than <paramref name="limit"/>
    /// texts, or a string longer than the kept length.
    /// </summary>
    internal static (IReadOnlyList<string> Texts, bool Truncated) ToolOutputTexts(JsonNode? value, int limit)
    {
        var texts = new List<string>();
        var truncated = false;

        // False once the limit is reached, which stops the walk.
        bool Keep(string text)
        {
            if (texts.Count >= limit)
            {
                truncated = true;
                return false;
            }

            if (text.Length > MaxToolTextChars)
            {
                truncated = true;
            }

            texts.Add(text.Length > MaxToolTextChars ? text[..MaxToolTextChars] : text);
            return true;
        }

        bool Walk(JsonNode? node)
        {
            switch (node)
            {
                case JsonObject map:
                    foreach (var (key, entry) in map)
                    {
                        if (HasDigit(key) && !Keep(key))
                        {
                            return false;
                        }

                        if (!Walk(entry))
                        {
                            return false;
                        }
                    }

                    return true;
                case JsonArray list:
                    return list.All(Walk);
                case JsonValue leaf when leaf.GetValueKind() == JsonValueKind.String:
                    var text = leaf.GetValue<string>();
                    return text.Length == 0 || Keep(text);
                case JsonValue leaf when leaf.GetValueKind() == JsonValueKind.Number:
                    // JSON drops a number it cannot spell (NaN, an infinity), so the model never reads it.
                    return leaf.TryGetValue<double>(out var number) && !double.IsFinite(number)
                        || Keep(leaf.ToJsonString());
                default:
                    return true;
            }
        }

        Walk(value);
        return (texts, truncated);
    }

    private static bool HasDigit(string text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            if (Rune.IsNumber(rune))
            {
                return true;
            }
        }

        return false;
    }
}
