// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using static E2E.Bidi.Tests.ConsoleText.ConsoleTextSupport;

namespace E2E.Bidi.Tests.ConsoleText;

/// <summary>Ported from <c>describe('the text a console call logs on Chromium')</c> in upstream's <c>packages/bidi/tests/unit/console-text.test.ts</c>.</summary>
public sealed class TheTextAConsoleCallLogsOnChromiumTests
{
    private static string TextOf(params RemoteObject[] args) => ConsoleTexts.ConsoleText(Call(args));

    [Fact]
    public void Joins_the_arguments_with_spaces_and_leaves_percent_specifiers_as_written()
    {
        Assert.Equal("%cstack color: red extra", TextOf(Text("%cstack"), Text("color: red"), Text("extra")));
        Assert.Equal("%s and %s one", TextOf(Text("%s and %s"), Text("one")));
    }

    [Fact]
    public void Writes_strings_numbers_and_booleans_as_String_writes_them()
    {
        Assert.Equal(
            "str 42 true",
            TextOf(
                Text("str"),
                new RemoteObject
                {
                    Type = "number",
                    Value = JsonSerializer.SerializeToElement(42),
                    Description = "42",
                },
                new RemoteObject { Type = "boolean", Value = JsonSerializer.SerializeToElement(true) }
            )
        );
    }

    [Fact]
    public void Writes_undefined_and_null()
    {
        Assert.Equal(
            "undefined null",
            TextOf(
                new RemoteObject { Type = "undefined" },
                new RemoteObject
                {
                    Type = "object",
                    Subtype = "null",
                    Value = JsonDocument.Parse("null").RootElement,
                }
            )
        );
    }

    [Fact]
    public void Writes_null_as_the_event_JSON_carries_it()
    {
        // .NET-only: a JSON null reads into a null JsonElement?, which the hand-built value of the test above does not exercise.
        var json = """{"type":"log","executionContextId":2,"args":[{"type":"object","subtype":"null","value":null}]}""";
        var call = JsonSerializer.Deserialize<ConsoleApiCalledEvent>(json)!;
        Assert.Equal("null", ConsoleTexts.ConsoleText(call));
    }

    [Fact]
    public void Writes_unserializable_numbers_as_numbers_and_a_bigint_as_undefined()
    {
        RemoteObject[] values =
        [
            new()
            {
                Type = "number",
                UnserializableValue = "-0",
                Description = "-0",
            },
            new()
            {
                Type = "number",
                UnserializableValue = "NaN",
                Description = "NaN",
            },
            new()
            {
                Type = "number",
                UnserializableValue = "Infinity",
                Description = "Infinity",
            },
            new()
            {
                Type = "number",
                UnserializableValue = "-Infinity",
                Description = "-Infinity",
            },
            new()
            {
                Type = "bigint",
                UnserializableValue = "1n",
                Description = "1n",
            },
        ];
        Assert.Equal("0 NaN Infinity -Infinity undefined", TextOf(values));
    }

    [Fact]
    public void Writes_a_plain_object_from_its_preview()
    {
        var value = Object([
            Property("s", "string", "str"),
            Property("n", "object", "null", "null"),
            Property("u", "undefined", "undefined"),
        ]);
        Assert.Equal("state {s: str, n: null, u: undefined}", TextOf(Text("state"), value));
    }

    [Fact]
    public void Writes_a_nested_object_by_its_description()
    {
        var value = Object([Property("o", "object", "Object"), Property("arr", "object", "Array(1)", "array")]);
        Assert.Equal("{o: Object, arr: Array(1)}", TextOf(value));
    }

    [Fact]
    public void Writes_only_the_properties_the_preview_lists()
    {
        var value = Object(
            [.. new[] { "a", "b", "c", "d", "e" }.Select((name, index) => Property(name, "number", $"{index + 1}"))],
            true
        );
        Assert.Equal("{a: 1, b: 2, c: 3, d: 4, e: 5}", TextOf(value));
    }

    [Fact]
    public void Writes_an_ellipsis_for_a_value_V8_shortened_in_a_preview_so_no_part_of_it_is_logged()
    {
        // V8 keeps a string's first 50 and last 49 characters around …, and a description's first 99 and ….
        var secret = string.Concat(Enumerable.Repeat("k7Qp2Lx9Vm4Tz8Wc1Rb6Ny3Hd5Fj0Gs", 6));
        var middle = $"{secret[..50]}…{secret[^49..]}";
        var end = $"Error: {secret[..92]}…";
        var value = Object([
            Property("s", "string", middle),
            Property("e", "object", end, "error"),
            Property("hundred", "string", new string('c', 100)),
        ]);
        var logged = TextOf(value, Array(2, new Dictionary<int, string> { [0] = middle, [1] = "1" }));
        Assert.Equal($"{{s: …, e: …, hundred: {new string('c', 100)}}} […, 1]", logged);
        for (var start = 0; start + 8 <= secret.Length; start++)
        {
            Assert.DoesNotContain(secret.Substring(start, 8), logged, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Writes_a_dense_array_from_its_preview()
    {
        Assert.Equal("[1, 2]", TextOf(Array(2, new Dictionary<int, string> { [0] = "1", [1] = "2" })));
        Assert.Equal("[]", TextOf(Array(0, new Dictionary<int, string>())));
    }

    [Fact]
    public void Writes_the_holes_of_a_sparse_array_as_empty()
    {
        Assert.Equal(
            "[1, empty x 2, 4, empty, 6]",
            TextOf(
                Array(
                    6,
                    new Dictionary<int, string>
                    {
                        [0] = "1",
                        [3] = "4",
                        [5] = "6",
                    }
                )
            )
        );
        Assert.Equal("[empty, x]", TextOf(Array(2, new Dictionary<int, string> { [1] = "x" })));
    }

    [Fact]
    public void Writes_an_error_a_function_a_symbol_and_other_objects_by_their_description()
    {
        RemoteObject[] values =
        [
            Error,
            new()
            {
                Type = "function",
                ClassName = "Function",
                Description = "function foo() {}",
                ObjectId = "1",
            },
            new()
            {
                Type = "symbol",
                Description = "Symbol(s)",
                ObjectId = "1",
            },
            new()
            {
                Type = "object",
                Subtype = "map",
                ClassName = "Map",
                Description = "Map(1)",
                ObjectId = "1",
            },
            new()
            {
                Type = "object",
                ClassName = "Foo",
                Description = "Foo",
                ObjectId = "1",
                Preview = new ObjectPreview
                {
                    Type = "object",
                    Description = "Foo",
                    Overflow = false,
                    Properties = [Property("z", "number", "1")],
                },
            },
        ];
        Assert.Equal(
            "Error: page boom\n    at http://localhost:56251/:13:26 function foo() {} Symbol(s) Map(1) Foo",
            TextOf(values)
        );
    }

    [Fact]
    public void Writes_a_node_as_JSHandle_at_node()
    {
        Assert.Equal(
            "JSHandle@node",
            TextOf(
                new RemoteObject
                {
                    Type = "object",
                    Subtype = "node",
                    ClassName = "HTMLDivElement",
                    Description = "div#n.c",
                    ObjectId = "1",
                }
            )
        );
    }

    [Fact]
    public void Adds_where_the_call_was_logged_from_when_its_stack_names_a_url()
    {
        Assert.Equal(
            "hi (at http://localhost:56251/app.js:13)",
            ConsoleTexts.ConsoleText(Call([Text("hi")], "http://localhost:56251/app.js"))
        );
        Assert.Equal("hi", ConsoleTexts.ConsoleText(Call([Text("hi")], "")));
    }

    [Fact]
    public void Gives_each_console_method_the_level_log_entryAdded_gave_it()
    {
        string[] types = ["error", "assert", "warning", "debug", "trace", "log", "info", "table"];
        Assert.Equal(
            ["error", "error", "warn", "debug", "debug", "info", "info", "info"],
            types.Select(ConsoleTexts.ConsoleLevel)
        );
    }
}
