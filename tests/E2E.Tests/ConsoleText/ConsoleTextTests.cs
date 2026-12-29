// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;

namespace E2E.Tests.ConsoleText;

/// <summary>Ported from <c>describe('consoleText')</c> in upstream's <c>packages/dom/tests/unit/console-text.test.ts</c>.</summary>
public sealed class ConsoleTextTests
{
    private static JsonElement Remote(string json) => JsonDocument.Parse(json).RootElement.Clone();

    [Fact]
    public void Joins_a_console_calls_arguments_as_a_terminal_prints_them()
    {
        Assert.Equal(
            "count 3 NaN undefined null false",
            ConsoleTexts.ConsoleText([
                Remote("""{"type":"string","value":"count"}"""),
                Remote("""{"type":"number","value":3}"""),
                Remote("""{"type":"number","unserializableValue":"NaN"}"""),
                Remote("""{"type":"undefined"}"""),
                Remote("""{"type":"object","subtype":"null","value":null}"""),
                Remote("""{"type":"boolean","value":false}"""),
            ])
        );
    }

    [Fact]
    public void Prints_an_object_and_an_array_from_their_previews_and_an_error_as_its_description()
    {
        var obj = Remote(
            """{"type":"object","className":"Object","description":"Object","preview":{"type":"object","overflow":false,"properties":[{"name":"a","type":"number","value":"1"},{"name":"b","type":"object","value":"Object"}]}}"""
        );
        var array = Remote(
            """{"type":"object","subtype":"array","description":"Array(3)","preview":{"type":"object","subtype":"array","overflow":true,"properties":[{"name":"0","type":"number","value":"1"},{"name":"1","type":"number","value":"2"}]}}"""
        );
        var error = Remote("""{"type":"object","subtype":"error","description":"Error: boom\n    at main.js:1:1"}""");
        Assert.Equal("{a: 1, b: Object}", ConsoleTexts.ConsoleText([obj]));
        Assert.Equal("[1, 2]", ConsoleTexts.ConsoleText([array]));
        Assert.Equal("Error: boom\n    at main.js:1:1", ConsoleTexts.ConsoleText([error]));
        Assert.Equal(
            "function run() {}",
            ConsoleTexts.ConsoleText([Remote("""{"type":"function","description":"function run() {}"}""")])
        );
    }

    [Fact]
    public void Prints_a_date_a_map_a_set_a_regular_expression_and_a_typed_array_as_their_description_not_their_internals()
    {
        static JsonElement Subtyped(string subtype, string description, string properties = "") =>
            Remote(
                $$$"""{"type":"object","subtype":"{{{subtype}}}","description":"{{{description}}}","preview":{"type":"object","subtype":"{{{subtype}}}","overflow":false,"properties":[{{{properties}}}]}}"""
            );

        Assert.Equal(
            "Invalid Date Map(2) Set(3) /a+b/gi Uint8Array(3) body",
            ConsoleTexts.ConsoleText([
                Subtyped("date", "Invalid Date"),
                Subtyped("map", "Map(2)", """{"name":"size","type":"number","value":"2"}"""),
                Subtyped("set", "Set(3)", """{"name":"size","type":"number","value":"3"}"""),
                Subtyped("regexp", "/a+b/gi", """{"name":"lastIndex","type":"number","value":"0"}"""),
                Subtyped("typedarray", "Uint8Array(3)", """{"name":"0","type":"number","value":"1"}"""),
                Subtyped("node", "body", """{"name":"text","type":"string","value":""}"""),
            ])
        );
    }

    [Fact]
    public void Prints_a_preview_value_V8_shortened_as_so_no_part_of_a_secret_in_it_reaches_the_log()
    {
        var token = "tok_" + string.Concat(Enumerable.Repeat("a1b2c3d4e5", 14));
        var shortened = $"{token[..50]}…{token[^49..]}";
        var described = new string('x', 99) + "…";
        var note = new string('n', 50) + "…";
        var obj = Remote(
            $$$"""{"type":"object","className":"Object","description":"Object","preview":{"type":"object","overflow":false,"properties":[{"name":"token","type":"string","value":"{{{shortened}}}"},{"name":"view","type":"object","value":"{{{described}}}"},{"name":"note","type":"string","value":"{{{note}}}"}]}}"""
        );
        var array = Remote(
            $$$"""{"type":"object","subtype":"array","description":"Array(1)","preview":{"type":"object","subtype":"array","overflow":false,"properties":[{"name":"0","type":"string","value":"{{{shortened}}}"}]}}"""
        );
        Assert.Equal($"{{token: …, view: …, note: {note}}} […]", ConsoleTexts.ConsoleText([obj, array]));
        Assert.Equal(token, ConsoleTexts.ConsoleText([Remote($$$"""{"type":"string","value":"{{{token}}}"}""")]));
    }

    [Fact]
    public void Prints_a_symbol_as_V8_describes_it_since_the_protocol_sends_it_with_no_value()
    {
        var args = JsonSerializer.Deserialize<JsonElement[]>(
            """[{"type":"string","value":"id"},{"type":"symbol","description":"Symbol(session)","objectId":"1"}]"""
        )!;

        Assert.Equal("id Symbol(session)", ConsoleTexts.ConsoleText(args));
    }
}
