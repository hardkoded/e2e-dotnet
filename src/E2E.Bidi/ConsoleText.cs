// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json;

namespace E2E.Bidi;

/// <summary>
/// The text of a console call and of an uncaught error on Chromium, built from the DevTools objects the chromium-bidi mapper forwards as
/// <c>goog:cdp.Runtime.consoleAPICalled</c> and <c>goog:cdp.Runtime.exceptionThrown</c>. The engine reads those instead of <c>log.entryAdded</c>,
/// whose formatter in the mapper throws on valid calls (<c>console.log('%cstack', 'color: red', 'extra')</c>) and takes the mapper down with it.
/// A console call's text is its arguments' previews joined by spaces, as Playwright's <c>ConsoleMessage.text()</c> writes it on Chromium, so a
/// <c>bidi()</c> target logs what a <c>web()</c> target does. <c>%</c> specifiers stay as written. Port of upstream's <c>console-text.ts</c>;
/// the holder class is .NET-only, since C# has no free functions.
/// </summary>
internal static class ConsoleTexts
{
    /// <summary>The text a console call logs, and where it was logged from when its stack says, as <c>web()</c> writes it. Upstream's <c>consoleText</c>.</summary>
    public static string ConsoleText(ConsoleApiCalledEvent call)
    {
        ArgumentNullException.ThrowIfNull(call);
        var text = string.Join(" ", call.Args.Select(Preview));
        var top = call.StackTrace?.CallFrames.FirstOrDefault();
        return top is null || top.Url.Length == 0
            ? text
            : $"{text} (at {top.Url}:{(top.LineNumber + 1).ToString(CultureInfo.InvariantCulture)})";
    }

    /// <summary>The level <c>log.entryAdded</c> gives a console call of this type. Upstream's <c>consoleLevel</c>.</summary>
    public static string ConsoleLevel(string type) =>
        type switch
        {
            "error" or "assert" => "error",
            "warning" => "warn",
            "debug" or "trace" => "debug",
            _ => "info",
        };

    /// <summary>
    /// The text of an uncaught error, as <c>web()</c> logs it: its name, <c>: </c>, its message, and the stack's top frame, split from V8's
    /// description of the value as Playwright's <c>exceptionToError</c> splits it on Chromium. Playwright splits at the first <c>:</c> and skips the
    /// character after it, so it cuts a thrown <c>'postgres://admin:pw@db/app'</c> and a configured secret in it no longer matches whole. Here an
    /// error is split at the first <c>: </c>, which drops nothing, and any other thrown value, such as a string or an object, is written whole with
    /// an empty name. An error's own <c>name</c> is written whole or as <c>…</c>, as a preview value is, and its message starts after that name and
    /// <c>: </c> in the description, since the name can hold a <c>: </c> too. Where V8 shortened the name, its end is found by the 49 characters the
    /// preview kept of it. Upstream's <c>exceptionText</c>.
    /// </summary>
    public static string ExceptionText(ExceptionDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        var exception = details.Exception;
        if (exception is not null && exception.Subtype != "error")
        {
            return $": {OrValue(exception)}";
        }

        var frames = string.Concat(
            (details.StackTrace?.CallFrames ?? []).Select(frame =>
                $"\n    at {(frame.FunctionName.Length == 0 ? "<anonymous>" : frame.FunctionName)} ({frame.Url}:{Number(frame.LineNumber + 1)}:{Number(frame.ColumnNumber + 1)})"
            )
        );
        var described = exception is null ? $"{details.Text}{frames}" : OrValue(exception);

        var lines = described.Split('\n');
        var first = Array.FindIndex(lines, line => line.StartsWith("    at", StringComparison.Ordinal));
        var withName = first == -1 ? described : string.Join("\n", lines.Take(first));
        var stack = first == -1 ? "" : described;

        var separator = withName.IndexOf(": ", StringComparison.Ordinal);
        var ownName = exception?.Preview?.Properties.FirstOrDefault(property => property.Name == "name");
        var shown = ownName?.Value ?? "Error";
        var name = ownName is null ? (separator == -1 ? "" : withName[..separator]) : Whole(shown);
        var (after, from) =
            ownName is null ? (": ", 0)
            : name != shown ? ($"{Last(shown, 49)}: ", 50)
            : ($"{shown}: ", 0);
        var at = from > withName.Length ? -1 : withName.IndexOf(after, from, StringComparison.Ordinal);
        var message = at == -1 ? withName : withName[(at + after.Length)..];

        var top = stack
            .Split('\n')
            .Select(line => line.Trim())
            .FirstOrDefault(line => line.StartsWith("at ", StringComparison.Ordinal));
        return $"{name}: {message}{(top is null ? "" : $" {top}")}";
    }

    /// <summary>The number an unserializable value stands for, as Playwright's <c>parseUnserializableValue</c> reads it, written as <c>String</c> writes it.</summary>
    private static string? Unserializable(string value) =>
        value switch
        {
            "NaN" => "NaN",
            "Infinity" => "Infinity",
            "-Infinity" => "-Infinity",
            "-0" => "0",
            _ => null,
        };

    /// <summary>A preview's value, or <c>…</c> where V8 shortened it. Upstream's <c>whole</c>.</summary>
    private static string Whole(string? value)
    {
        var text = value ?? "undefined";
        return text.Length == 100 && (text[50] == '…' || text[99] == '…') ? "…" : text;
    }

    /// <summary>An array's items from its preview, with <c>empty</c> for each run of holes, as Playwright's <c>sparseArrayToString</c> writes them.</summary>
    private static string SparseArrayToString(IReadOnlyList<PropertyPreview> properties)
    {
        var items = properties
            .Select(property =>
                (
                    Index: int.TryParse(
                        property.Name,
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out var index
                    )
                        ? index
                        : -1,
                    property.Value
                )
            )
            .Where(item => item.Index >= 0)
            .OrderBy(item => item.Index)
            .ToList();
        var last = -1;
        List<string> tokens = [];
        foreach (var (index, value) in items)
        {
            var empty = index - last - 1;
            if (empty == 1)
            {
                tokens.Add("empty");
            }
            else if (empty > 1)
            {
                tokens.Add($"empty x {Number(empty)}");
            }

            tokens.Add(Whole(value));
            last = index;
        }

        return $"[{string.Join(", ", tokens)}]";
    }

    /// <summary>One argument as Playwright's <c>JSHandle</c> previews it on Chromium. Upstream's <c>preview</c>.</summary>
    private static string Preview(RemoteObject value)
    {
        if (value.ObjectId is null)
        {
            // System.Text.Json reads a JSON `null` into a null `JsonElement?`, so the null subtype says it.
            return value.UnserializableValue is { } unserializable ? Unserializable(unserializable) ?? "undefined"
                : value is { Subtype: "null" } ? "null"
                : JsString(value.Value);
        }

        if (value.Subtype == "node")
        {
            return "JSHandle@node";
        }

        if (value.Description == "Object" && value.Preview is { } plain)
        {
            return $"{{{string.Join(", ", plain.Properties.Select(property => $"{property.Name}: {Whole(property.Value)}"))}}}";
        }

        if (value.Subtype == "array" && value.Preview is { } array)
        {
            return SparseArrayToString(array.Properties);
        }

        return value.Description ?? $"JSHandle@{value.Subtype ?? value.Type}";
    }

    /// <summary>A value's description, or what <c>String</c> writes for its value when the description is empty.</summary>
    private static string OrValue(RemoteObject value) =>
        string.IsNullOrEmpty(value.Description) ? JsString(value.Value) : value.Description;

    /// <summary>What JavaScript's <c>String(value)</c> writes for a JSON value: <c>undefined</c> where there is none.</summary>
    private static string JsString(JsonElement? value) =>
        value switch
        {
            null => "undefined",
            { ValueKind: JsonValueKind.String } text => text.GetString() ?? "",
            { ValueKind: JsonValueKind.Null } => "null",
            { ValueKind: JsonValueKind.True } => "true",
            { ValueKind: JsonValueKind.False } => "false",
            { ValueKind: JsonValueKind.Number } number => number.GetRawText(),
            { } other => other.GetRawText(),
        };

    private static string Last(string text, int count) => text.Length <= count ? text : text[^count..];

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
