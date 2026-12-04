// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Electron.Tests.Support;

namespace E2E.Electron.Tests.Evaluate;

/// <summary>
/// Ported from <c>describe('plainData')</c> in upstream's <c>packages/electron/tests/unit/evaluate.test.ts</c>. <c>plainData</c> runs in the
/// app's main process, so it stays JavaScript here too and the tests run it on Node.
/// </summary>
public sealed class PlainDataTests
{
    private static JsonNode? PlainData(string value) => NodeRun.Call(global::E2E.Electron.Evaluate.PlainData, value);

    private static void AssertEqual(string expected, JsonNode? actual) =>
        Assert.True(
            JsonNode.DeepEquals(JsonNode.Parse(expected), actual),
            $"expected {expected}, got {actual?.ToJsonString() ?? "undefined"}"
        );

    [Fact]
    public void Keeps_plain_data_as_it_is()
    {
        const string Value = "{ name: 'ada', tags: ['a', 'b'], nested: { count: 2, on: true, none: null } }";
        AssertEqual("""{"name":"ada","tags":["a","b"],"nested":{"count":2,"on":true,"none":null}}""", PlainData(Value));
        Assert.Equal("text", (string?)PlainData("'text'"));
        Assert.Null(PlainData("undefined"));
        const string Proto = """JSON.parse('{"__proto__":{"x":1},"y":2}')""";
        Assert.Equal(
            "{\"__proto__\":{\"x\":1},\"y\":2}",
            PlainData(Proto)?.ToJsonString()?.Replace(" ", "", StringComparison.Ordinal)
        );
    }

    [Fact]
    public void Leaves_out_functions_and_symbols_and_keeps_an_arrays_positions()
    {
        AssertEqual("""{"kept":1}""", PlainData("{ run: () => 1, id: Symbol('id'), kept: 1 }"));
        AssertEqual("[1,null,3]", PlainData("[1, () => 2, 3]"));
        Assert.Null(PlainData("() => 1"));
    }

    [Fact]
    public void Cuts_a_reference_back_to_an_object_that_holds_it_and_keeps_one_object_held_twice()
    {
        const string Timer =
            "(() => { const timer = { delay: 50 }; timer.self = timer; timer.list = { head: timer, size: 1 }; return timer; })()";
        AssertEqual("""{"delay":50,"list":{"size":1}}""", PlainData(Timer));
        AssertEqual(
            """{"a":{"x":1},"b":{"x":1}}""",
            PlainData("(() => { const shared = { x: 1 }; return { a: shared, b: shared }; })()")
        );
    }

    [Fact]
    public void Sends_a_date_as_its_ISO_text_a_bigint_as_its_digits_and_skips_a_getter_that_throws()
    {
        const string Value =
            "({ at: new Date('2026-01-02T03:04:05.000Z'), big: 12345678901234567890n, get broken() { throw new Error('no'); } })";
        AssertEqual("""{"at":"2026-01-02T03:04:05.000Z","big":"12345678901234567890"}""", PlainData(Value));
    }
}
