// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;

namespace E2E.Electron.Tests.Evaluate;

/// <summary>Ported from <c>describe('consoleText')</c> in upstream's <c>packages/electron/tests/unit/evaluate.test.ts</c>.</summary>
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
            """{"type":"object","description":"Object","preview":{"type":"object","overflow":false,"properties":[{"name":"a","type":"number","value":"1"},{"name":"b","type":"object","value":"Object"}]}}"""
        );
        var array = Remote(
            """{"type":"object","subtype":"array","description":"Array(3)","preview":{"type":"object","subtype":"array","overflow":true,"properties":[{"name":"0","type":"number","value":"1"},{"name":"1","type":"number","value":"2"}]}}"""
        );
        var error = Remote("""{"type":"object","subtype":"error","description":"Error: boom\n    at main.js:1:1"}""");
        Assert.Equal("{a: 1, b: Object}", ConsoleTexts.ConsoleText([obj]));
        Assert.Equal("[1, 2, …]", ConsoleTexts.ConsoleText([array]));
        Assert.Equal("Error: boom\n    at main.js:1:1", ConsoleTexts.ConsoleText([error]));
        Assert.Equal(
            "function run() {}",
            ConsoleTexts.ConsoleText([Remote("""{"type":"function","description":"function run() {}"}""")])
        );
    }
}
