// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;

namespace E2E.Electron;

/// <summary>
/// The text of a console call, from the arguments the DevTools protocol reports it with. Port of upstream's <c>console-text.ts</c>.
/// .NET-only holder name: C# has no free functions. An argument is a protocol <c>Runtime.RemoteObject</c> as JSON.
/// </summary>
public static class ConsoleTexts
{
    /// <summary>A console call's arguments as one line, the way a terminal would print them. Upstream's <c>consoleText</c>.</summary>
    public static string ConsoleText(IEnumerable<JsonElement> args) => string.Join(" ", args.Select(ArgumentText));

    private static string ArgumentText(JsonElement arg)
    {
        if (String(arg, "unserializableValue") is { } unserializable)
        {
            return unserializable;
        }

        var type = String(arg, "type");
        if (type == "string")
        {
            return Value(arg);
        }

        if (type == "undefined")
        {
            return "undefined";
        }

        if (type != "object" && type != "function")
        {
            return Value(arg);
        }

        var subtype = String(arg, "subtype");
        if (subtype == "null")
        {
            return "null";
        }

        // An error prints as its stack does; a plain object or array as the preview the protocol sends with it.
        if (subtype == "error" || !arg.TryGetProperty("preview", out var preview))
        {
            return String(arg, "description") ?? type ?? "";
        }

        return PreviewText(preview);
    }

    private static string PreviewText(JsonElement preview)
    {
        var more =
            preview.TryGetProperty("overflow", out var overflow) && overflow.ValueKind == JsonValueKind.True
                ? ", …"
                : "";
        var properties = preview.GetProperty("properties").EnumerateArray().ToList();
        if (String(preview, "subtype") == "array")
        {
            return $"[{string.Join(", ", properties.Select(property => PropertyText(property)))}{more}]";
        }

        return $"{{{string.Join(", ", properties.Select(property => $"{String(property, "name")}: {PropertyText(property)}"))}{more}}}";
    }

    /// <summary>
    /// A preview's value, or <c>…</c> where V8 shortened it: past 100 characters it keeps a string's first 50 and last 49 around <c>…</c>,
    /// and a description's first 99 and <c>…</c>. A secret is redacted only where its whole value appears, so a part of one never reaches the log.
    /// Upstream's <c>propertyText</c>.
    /// </summary>
    private static string PropertyText(JsonElement property)
    {
        var value = String(property, "value");
        if (value is null)
        {
            return String(property, "type") ?? "";
        }

        return value.Length == 100 && (value[50] == '…' || value[99] == '…') ? "…" : value;
    }

    private static string? String(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>JavaScript's <c>String(arg.value)</c> of a protocol value.</summary>
    private static string Value(JsonElement arg)
    {
        if (!arg.TryGetProperty("value", out var value))
        {
            return "undefined";
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? "",
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Null => "null",
            _ => value.GetRawText(),
        };
    }
}
