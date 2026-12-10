// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace E2E;

/// <summary>Upstream's <c>cache/tool-call.ts</c>: read-only project-tool calls in a recording, their input and output as plain JSON.</summary>
internal static class ToolCall
{
    /// <summary>Upstream's <c>MAX_TRACE_TOOL_INPUT_BYTES</c>: the largest serialized JSON admitted for a recorded <c>callTool</c> input.</summary>
    internal const int MaxTraceToolInputBytes = 16 * 1024;

    /// <summary>
    /// Upstream's <c>jsonWords</c>: every string and number in <paramref name="value"/>, and every object key when <paramref name="keys"/>
    /// is set; an array's items without their indexes. Each is read as it is, not as JSON text, which escapes a newline, a quote, or a
    /// backslash and so hides a secret that holds one. A number is its JSON spelling (<see cref="double"/> for one that is not an integer
    /// reads <c>1.5</c>, an integer reads <c>482910</c>), the text <c>String(number)</c> gives upstream.
    /// </summary>
    internal static IEnumerable<JsonWord> JsonWords(JsonNode? value, bool keys)
    {
        var pending = new Stack<JsonNode?>();
        pending.Push(value);
        while (pending.Count > 0)
        {
            switch (pending.Pop())
            {
                case JsonValue leaf when leaf.GetValueKind() == JsonValueKind.String:
                    yield return new JsonWord(leaf.GetValue<string>(), false, null);
                    break;
                case JsonValue leaf when leaf.GetValueKind() == JsonValueKind.Number:
                    yield return new JsonWord(leaf.ToJsonString(), true, IntegerOf(leaf));
                    break;
                case JsonArray list:
                    foreach (var item in list)
                    {
                        pending.Push(item);
                    }

                    break;
                case JsonObject map:
                    foreach (var (key, item) in map)
                    {
                        if (keys)
                        {
                            yield return new JsonWord(key, false, null);
                        }

                        pending.Push(item);
                    }

                    break;
            }
        }
    }

    /// <summary>The integer a number spells, or null when it spells a fraction or one past 64 bits (upstream's <c>Number.isInteger</c>, which also holds for the largest doubles).</summary>
    private static long? IntegerOf(JsonValue number)
    {
        if (number.TryGetValue<long>(out var whole))
        {
            return whole;
        }

        return number.TryGetValue<double>(out var real) && double.IsInteger(real) && Math.Abs(real) < long.MaxValue
            ? (long)real
            : null;
    }

    /// <summary>Upstream's <c>holdsSecret</c>: whether <paramref name="redact"/> changes a key or a string or number anywhere in <paramref name="value"/>: it holds a configured secret.</summary>
    internal static bool HoldsSecret(JsonNode? value, Func<string, string> redact)
    {
        foreach (var word in JsonWords(value, keys: true))
        {
            if (!string.Equals(redact(word.Text), word.Text, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Upstream's <c>storableInput</c>: <paramref name="input"/> as a recording stores it, or null when the recording does not admit it:
    /// its JSON text must be within the byte cap, and each string within the trace input cap, and it must be one JSON can write. Replay
    /// hands the tool the stored input, so a copy is kept: the tool may change the object it was handed.
    /// </summary>
    private static JsonNode? StorableInput(JsonNode? input)
    {
        string text;
        try
        {
            text = (input ?? new JsonObject()).ToJsonString();
        }
        catch (Exception ex)
            when (ex is InvalidOperationException or NotSupportedException or JsonException or ArgumentException)
        {
            // A NaN, an infinity, or a cycle: JSON cannot hold it, so the recording would replay a value the call never had.
            return null;
        }

        if (Encoding.UTF8.GetByteCount(text) > MaxTraceToolInputBytes)
        {
            return null;
        }

        JsonNode? json;
        try
        {
            json = JsonNode.Parse(text);
        }
        catch (JsonException)
        {
            // Deeper than the parse limit: JSON cannot hold it as a recording reads it back.
            return null;
        }

        foreach (var word in JsonWords(json, keys: false))
        {
            if (!word.IsNumber && word.Text.Length > Trace.MaxTraceInputChars)
            {
                return null;
            }
        }

        return json;
    }

    /// <summary>Upstream's <c>plainToolOutput</c>: a tool's output as plain JSON, or null when JSON cannot hold it or it holds a configured secret. An absent output is <see cref="JsonValue"/> null as <c>null</c>.</summary>
    internal static JsonNode? PlainToolOutput(JsonNode? value, Func<string, string> redact, out bool storable)
    {
        string text;
        try
        {
            text = value is null ? "null" : value.ToJsonString();
        }
        catch (Exception ex)
            when (ex is InvalidOperationException or NotSupportedException or JsonException or ArgumentException)
        {
            storable = false;
            return null;
        }

        JsonNode? json;
        try
        {
            json = JsonNode.Parse(text);
        }
        catch (JsonException)
        {
            storable = false;
            return null;
        }

        storable = !HoldsSecret(json, redact);
        return storable ? json : null;
    }

    /// <summary>Upstream's <c>sanitizeToolInput</c>: a copy of a tool's input as stored, or null when a recording does not admit it (<see cref="StorableInput"/>) or it holds a configured secret.</summary>
    internal static JsonNode? SanitizeToolInput(JsonNode? value, Func<string, string> redact)
    {
        var input = StorableInput(value);
        return input is null || HoldsSecret(input, redact) ? null : input;
    }

    /// <summary>Upstream's <c>readToolInputJson</c>: a recorded <c>callTool</c> input as read from disk, or null when it is not one (<see cref="StorableInput"/>).</summary>
    internal static JsonNode? ReadToolInputJson(JsonNode? document) =>
        document is null ? null : StorableInput(document);
}

/// <summary>One string, key, or number of a JSON value (upstream's <c>jsonWords</c> yields <c>string | number</c>).</summary>
/// <param name="Text">The word as text; a number as its JSON spelling.</param>
/// <param name="IsNumber">Whether the word is a number.</param>
/// <param name="Integer">The integer a number spells; null for a fraction and for a word that is no number.</param>
internal readonly record struct JsonWord(string Text, bool IsNumber, long? Integer);
