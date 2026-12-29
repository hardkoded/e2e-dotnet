// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace E2E.Engine;

/// <summary>
/// A console call's arguments as a line, and an exception nothing in a Chromium page caught as a <c>pageError</c> entry, from what the
/// DevTools protocol reports them with.
/// Port of upstream's <c>dom/src/cdp/console-text.ts</c>, which the web and Electron engines share.
/// .NET-only holder name: C# has no free functions.
/// </summary>
internal static class ConsoleTexts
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

        if (type == "symbol")
        {
            return String(arg, "description") ?? "Symbol()";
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

        // A plain object or array prints as the preview the protocol sends with it. Anything else (an error, a date,
        // a map, a node, a class instance) prints as V8 describes it, since its preview lists internals, not its value.
        var plain = subtype == "array" || (subtype is null && String(arg, "className") == "Object");
        if (!plain || !arg.TryGetProperty("preview", out var preview))
        {
            return String(arg, "description") ?? type ?? "";
        }

        return PreviewText(preview);
    }

    /// <summary>An array prints its indexed properties, an object all of its preview's. Upstream's <c>previewText</c>.</summary>
    private static string PreviewText(JsonElement preview)
    {
        var properties = preview.GetProperty("properties").EnumerateArray();
        if (String(preview, "subtype") == "array")
        {
            var items = properties.Where(static property =>
                int.TryParse(String(property, "name"), NumberStyles.None, CultureInfo.InvariantCulture, out _)
            );
            return $"[{string.Join(", ", items.Select(PropertyText))}]";
        }

        return $"{{{string.Join(", ", properties.Select(property => $"{String(property, "name")}: {PropertyText(property)}"))}}}";
    }

    /// <summary>
    /// A preview's value, or <c>…</c> where V8 shortened it: past 100 characters it keeps a string's first 50 and last 49 around <c>…</c>,
    /// and a description's first 99 and <c>…</c>. A secret is redacted only where its whole value appears, so a part of one never reaches the log.
    /// An accessor has no value. Upstream's <c>propertyText</c>.
    /// </summary>
    private static string PropertyText(JsonElement property)
    {
        var value = String(property, "value");
        if (value is null)
        {
            return "undefined";
        }

        return value.Length == 100 && (value[50] == '…' || value[99] == '…') ? "…" : value;
    }

    /// <summary>A console call's type (<c>log</c>, <c>warning</c>, <c>trace</c>) as an entry's level. Upstream's <c>levelOf</c>.</summary>
    public static AppLogLevel LevelOf(string type) =>
        type switch
        {
            "error" or "assert" => AppLogLevel.Error,
            "warning" => AppLogLevel.Warning,
            "debug" or "trace" => AppLogLevel.Debug,
            _ => AppLogLevel.Info,
        };

    /// <summary>A line or column counted from 1, from the protocol's count from 0; null for the <c>-1</c> of a frame with no position. Upstream's <c>position</c>.</summary>
    private static int? Position(JsonElement fromZero) =>
        fromZero.ValueKind == JsonValueKind.Number && fromZero.TryGetInt32(out var value) && value >= 0
            ? value + 1
            : null;

    /// <summary>Where the top frame of a stack is, 1-based as <see cref="LogLocation"/> counts. Upstream's <c>locationOf</c>.</summary>
    /// <param name="stackTrace">A protocol <c>Runtime.StackTrace</c> as JSON, or null.</param>
    public static LogLocation? LocationOf(JsonElement? stackTrace)
    {
        if (
            stackTrace is not { ValueKind: JsonValueKind.Object } trace
            || !trace.TryGetProperty("callFrames", out var frames)
            || frames.ValueKind != JsonValueKind.Array
            || frames.GetArrayLength() == 0
        )
        {
            return null;
        }

        var frame = frames[0];
        var url = String(frame, "url");
        if (string.IsNullOrEmpty(url))
        {
            return null;
        }

        return new LogLocation(url, FramePosition(frame, "lineNumber"), FramePosition(frame, "columnNumber"));
    }

    private static int? FramePosition(JsonElement frame, string name) =>
        frame.TryGetProperty(name, out var value) ? Position(value) : null;

    // An error name at the start of an error's first line, `TypeError` of `TypeError: x is undefined`.
    private static readonly Regex s_errorName = new(
        @"^([A-Za-z_$][A-Za-z0-9_$]*): ",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1)
    );

    // The whole first line of an error thrown with no message, such as `TypeError` of `throw new TypeError()`.
    private static readonly Regex s_bareErrorName = new(
        @"^(?:[A-Za-z_$][A-Za-z0-9_$]*)?Error\z",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1)
    );

    // What V8 puts before an exception's message in the text of one it reports with no exception object.
    private static readonly Regex s_uncaught = new(
        @"^Uncaught (?:\(in promise\) )?",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1)
    );

    /// <summary>
    /// An exception nothing in the page caught, as a <see cref="AppLogSource.Error"/> entry: the parts <c>app.Errors</c> returns, which the
    /// trace's line is made of. The protocol describes an <c>Error</c> by its stack, which starts with its name and message, or with its name alone
    /// when it has no message, and anything else thrown by its value. Some arrive with no exception object, only the line V8 printed
    /// (<c>Uncaught TypeError: x is undefined</c>) and the frames, as one thrown by a function <c>screen.evaluate</c> ran does: those are read
    /// into the same shape. The stack is cut from the message where its first frame starts, past any line of the message that reads like a frame.
    /// Upstream's <c>exceptionEvent</c>; its entry carries the line core would make of the parts, since an <see cref="AppLogEntry"/> has a text.
    /// </summary>
    /// <param name="details">A protocol <c>Runtime.ExceptionDetails</c> as JSON.</param>
    public static AppLogEntry ExceptionEvent(JsonElement details)
    {
        var exception =
            details.TryGetProperty("exception", out var thrown) && thrown.ValueKind == JsonValueKind.Object
                ? thrown
                : (JsonElement?)null;
        var printed = s_uncaught.Replace(String(details, "text") ?? "", "");
        string described;
        if (exception is null)
        {
            var frames =
                details.TryGetProperty("stackTrace", out var trace)
                && trace.TryGetProperty("callFrames", out var callFrames)
                && callFrames.ValueKind == JsonValueKind.Array
                    ? callFrames.EnumerateArray().Select(FrameLine)
                    : [];
            described = string.Join("\n", new[] { printed }.Concat(frames));
        }
        else
        {
            described = String(exception.Value, "description") ?? Value(exception.Value);
        }

        // A thrown value that is no error is its whole text, even one that reads like an error's name or stack.
        var isError = exception is null || String(exception.Value, "subtype") == "error";
        var lines = described.Split('\n');
        // A line of the message may read like a frame, so the frames start only past the message's end: the text V8 printed, or the error's
        // message in the preview, of which V8 keeps the last 49 characters when it shortens it. Where the preview has no message, the first such
        // line starts them.
        var message = PreviewProperty(exception, "message", stringOnly: true);
        var shortened = message is { Length: 100 } && message[50] == '…';
        var end =
            exception is null ? printed
            : shortened ? message![51..]
            : message ?? "";
        var framesAt = -1;
        if (isError)
        {
            for (var index = 0; index < lines.Length; index++)
            {
                if (
                    lines[index].StartsWith("    at ", StringComparison.Ordinal)
                    && string.Join("\n", lines.Take(index)).EndsWith(end, StringComparison.Ordinal)
                )
                {
                    framesAt = index;
                    break;
                }
            }
        }

        var head = framesAt == -1 ? described : string.Join("\n", lines.Take(framesAt));
        // An error with no message is described by its name alone.
        var className = exception is { } classed ? String(classed, "className") : null;
        var bare = isError && (head == className || s_bareErrorName.IsMatch(head));
        // A name of its own, such as `HTTP Error`, comes whole in the preview, where V8 has not shortened it, and the first line starts with it.
        var own = PreviewProperty(exception, "name", stringOnly: false);
        var ownName =
            !string.IsNullOrEmpty(own) && (head == own || head.StartsWith(own + ": ", StringComparison.Ordinal))
                ? own
                : null;
        var messageAt = message is null ? -1 : MessageStart(head, message, shortened);
        var inheritedName = messageAt > 0 ? head[..messageAt] : null;
        string? shown = null;
        if (isError)
        {
            shown = ownName;
            if (shown is null && s_errorName.Match(head) is { Success: true } match)
            {
                shown = match.Groups[1].Value;
            }

            shown ??= inheritedName ?? (bare ? head : null);
        }

        // An error's own name is its name even when empty, though its first line starts with its class's.
        var named = PreviewProperty(exception, "name", stringOnly: true);
        var name = isError && named is "" ? "" : shown;
        // A thrown instance of a class that is no Error keeps the name it was given, where V8 has not shortened it.
        var whole = named is not null && !(named.Length == 100 && named[50] == '…');
        var constructedName = whole && className is not null and not "Object" ? named : null;
        var parts = new ErrorParts(
            name ?? constructedName ?? "",
            shown is null ? head : head[Math.Min(shown.Length + 2, head.Length)..],
            framesAt == -1 ? "" : described
        );
        return new AppLogEntry(
            AppLogSource.Error,
            AppLogLevel.Error,
            global::E2E.AppLogRoute.ErrorLine(parts),
            Error: parts
        );
    }

    /// <summary>Where the preview's <c>message</c> starts after the name and <c>: </c> in the first line or lines, or -1. Upstream's <c>messageStart</c>.</summary>
    private static int MessageStart(string head, string message, bool shortened)
    {
        if (shortened)
        {
            return head.EndsWith(message[51..], StringComparison.Ordinal)
                ? head.IndexOf(": " + message[..50], StringComparison.Ordinal)
                : -1;
        }

        return head.EndsWith(": " + message, StringComparison.Ordinal) ? head.Length - message.Length - 2 : -1;
    }

    /// <summary>The value of a property of an exception's preview, or null when it has none. Upstream reads it with <c>preview?.properties.find</c>.</summary>
    private static string? PreviewProperty(JsonElement? exception, string name, bool stringOnly)
    {
        if (
            exception is not { } thrown
            || !thrown.TryGetProperty("preview", out var preview)
            || !preview.TryGetProperty("properties", out var properties)
            || properties.ValueKind != JsonValueKind.Array
        )
        {
            return null;
        }

        foreach (var property in properties.EnumerateArray())
        {
            if (String(property, "name") == name && (!stringOnly || String(property, "type") == "string"))
            {
                return String(property, "value");
            }
        }

        return null;
    }

    /// <summary>One frame as a V8 stack prints it, counting from 1: <c>    at load (file:///app/index.js:12:5)</c>, without a position the protocol did not give. Upstream's <c>frameLine</c>.</summary>
    private static string FrameLine(JsonElement frame)
    {
        var line = FramePosition(frame, "lineNumber");
        var column = FramePosition(frame, "columnNumber");
        var at =
            (String(frame, "url") ?? "")
            + (
                line is null
                    ? ""
                    : ":"
                        + line.Value.ToString(CultureInfo.InvariantCulture)
                        + (column is null ? "" : ":" + column.Value.ToString(CultureInfo.InvariantCulture))
            );
        var functionName = String(frame, "functionName") ?? "";
        return functionName == "" ? $"    at {at}" : $"    at {functionName} ({at})";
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
