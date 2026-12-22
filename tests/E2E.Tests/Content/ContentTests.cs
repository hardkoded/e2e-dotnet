// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Numerics;
using E2E.Internal;
using static E2E.Tests.AiTrace.AiTraceTestSupport;

namespace E2E.Tests.Content;

/// <summary>Upstream's <c>content.test.ts</c> of <c>@e2e-dev/otel</c>. Its <c>jsonData</c> is the port's <c>AiTrace.Stringify</c>.</summary>
public sealed class ContentTests
{
    // Partial: .NET has no ArrayBuffer view apart from its bytes and no toJSON.
    [Fact]
    public void Partial_replaces_binary_values_before_or_after_toJSON_and_preserves_bigint_values()
    {
        var text = Internal.AiTrace.Stringify(
            O(("bytes", new byte[3]), ("nested", A(new ReadOnlyMemory<byte>(new byte[8]))), ("n", new BigInteger(1)))
        );

        Assert.True(
            Same(O(("bytes", "[binary 3 bytes omitted]"), ("nested", A("[binary 8 bytes omitted]")), ("n", "1")), text)
        );
        Assert.Equal("\"[binary 3 bytes omitted]\"", Internal.AiTrace.Stringify("abc"u8.ToArray()));
    }

    [Fact]
    public void Leaves_plain_text_and_JSON_of_other_attributes_as_they_are_but_for_redaction()
    {
        static string Redact(string text) => text.Replace("hunter2", "<secret>", StringComparison.Ordinal);

        Assert.Null(AiTraceContent.RedactedContent("gen_ai.request.model", "gpt hunter2", Redact));
        Assert.Equal(
            """{"type":"blob","content":"aGVsbG8=","pw":"<secret>"}""",
            AiTraceContent.RedactedContent(
                "gen_ai.tool.call.result",
                """{"type":"blob","content":"aGVsbG8=","pw":"hunter2"}""",
                Redact
            )
        );
        foreach (var text in new[] { "{broken", new string('[', 6000) + "0" + new string(']', 6000) })
        {
            Assert.Equal(
                "\"[content omitted]\"",
                AiTraceContent.RedactedContent("gen_ai.input.messages", text, Redact)
            );
            Assert.Null(AiTraceContent.RedactedContent("exception.message", text, Redact));
        }

        Assert.Equal(
            """{"<secret>":42}""",
            AiTraceContent.RedactedContent("ai.response.usage", """{"hu\u006eter2":42}""", Redact)
        );
        Assert.Null(AiTraceContent.RedactedContent("toString", "{broken", Redact));
    }

    // Partial: the array with an own length and the non-enumerable property are JavaScript only.
    [Fact]
    public void Partial_keeps_an_object_that_only_looks_like_a_serialized_Buffer()
    {
        object[] values =
        [
            new { type = "Buffer", data = new[] { "a" } },
            new
            {
                type = "Buffer",
                data = new[] { 1 },
                extra = true,
            },
            new { filename = "report.csv", data = new[] { 97, 98, 99 } },
            new { type = "Buffer", data = new[] { 1, 2 } },
        ];
        string[] expected =
        [
            """{"v":{"type":"Buffer","data":["a"]}}""",
            """{"v":{"type":"Buffer","data":[1],"extra":true}}""",
            """{"v":{"filename":"report.csv","data":[97,98,99]}}""",
            """{"v":{"type":"Buffer","data":[1,2]}}""",
        ];

        Assert.Equal(expected, values.Select(value => Internal.AiTrace.Stringify(O(("v", value)))));
    }

    // Partial: an array index cannot be an accessor in .NET, so only the property is read through a getter.
    [Fact]
    public void Partial_reads_each_value_once_as_JSON_stringify_does_without_a_replacer()
    {
        var record = new ReadOnce();

        var text = Internal.AiTrace.Stringify(O(("record", record)), value => value);

        Assert.Equal("""{"record":{"type":"text","data":"x"}}""", text);
        Assert.Equal(1, record.Reads);
    }

    private sealed class ReadOnce
    {
        [System.Text.Json.Serialization.JsonIgnore]
        public int Reads { get; private set; }

        [System.Text.Json.Serialization.JsonPropertyName("type")]
        public string Type { get; } = "text";

        [System.Text.Json.Serialization.JsonPropertyName("data")]
        public string Data => ++Reads > 1 ? throw new InvalidOperationException("read twice") : "x";
    }
}
