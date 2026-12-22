// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json.Nodes;
using E2E.Internal;
using E2E.Tests.AiTrace;
using static E2E.Tests.AiTrace.AiTraceTestSupport;

namespace E2E.Tests.AiTraceMedia;

// The decision file tests and "keeps citations separate from the model text and omits inline source bytes" are the #4249 port: the
// recorder takes the decide telemetry events, and a model response's source parts become ai.response.sources.
/// <summary>Upstream's <c>AI trace inline media</c> describe.</summary>
public sealed class AiTraceInlineMediaTests
{
    /// <summary>Records one model call over <paramref name="messages"/> that answers with <paramref name="content"/>.</summary>
    private static (JsonObject Chat, JsonObject? Tool, JsonNode Input, JsonNode Output) Record(
        List<object?> messages,
        List<object?>? content = null,
        string? rawOutput = null
    )
    {
        var recorder = new AiTraceRecorder();
        recorder.OnStart(new AiTraceStartEvent("media", "ai.generateText"));
        recorder.OnStepStart(new AiTraceStepStartEvent("media", 0, "test", "media", null, messages));
        recorder.OnLanguageModelCallStart(new AiTraceModelCallStartEvent("media", Messages: messages));
        recorder.OnLanguageModelCallEnd(new AiTraceModelCallEndEvent("media", 1));
        if (rawOutput is not null)
        {
            recorder
                .ExecuteTool(
                    "media",
                    "c0",
                    "inspect",
                    JsonNode.Parse(rawOutput),
                    () => Task.FromResult(rawOutput),
                    text => text
                )
                .GetAwaiter()
                .GetResult();
        }

        recorder.OnStepEnd(
            new AiTraceStepEndEvent(
                "media",
                0,
                content ?? A(O(("type", "text"), ("text", "ok"))),
                "stop",
                O(("inputTokens", 1), ("outputTokens", 1)),
                new AiTraceResponse()
            )
        );
        recorder.OnEnd(new AiTraceEndEvent("media"));
        var spans = SpansOf(recorder.Drain(all: true));
        var chat = Named(spans, "chat media");
        return (
            chat,
            spans.FirstOrDefault(span => Name(span) == "execute_tool inspect"),
            JsonAttribute(chat, "gen_ai.input.messages")!,
            JsonAttribute(chat, "gen_ai.output.messages")!
        );
    }

    private static string Base64(int size)
    {
        var bytes = new byte[size];
        Array.Fill(bytes, (byte)165);
        return Convert.ToBase64String(bytes);
    }

    [Fact]
    public void Omits_a_file_the_model_generated()
    {
        var recorded = Record(
            A(O(("role", "user"), ("content", "draw"))),
            A(O(("type", "file"), ("mediaType", "image/png"), ("data", O(("type", "data"), ("data", Base64(3_000))))))
        );

        Assert.True(
            Same(
                A(
                    O(
                        ("role", "assistant"),
                        (
                            "parts",
                            A(
                                O(
                                    ("type", "blob"),
                                    ("mime_type", "image/png"),
                                    ("modality", "image"),
                                    ("content", "[binary 3000 bytes omitted]")
                                )
                            )
                        ),
                        ("finish_reason", "stop")
                    )
                ),
                recorded.Output
            )
        );
    }

    [Fact]
    public void Omits_a_base64_data_URL_the_prompt_or_the_model_gives_as_a_file_URL()
    {
        var encoded = Base64(3_000);
        var data = O(("type", "url"), ("url", new Uri($"data:image/png;base64,{encoded}")));
        var file = O(("type", "file"), ("mediaType", "image/png"), ("data", data));

        var recorded = Record(A(O(("role", "user"), ("content", A(file)))), A(file));

        const string note = "[binary 3000 bytes omitted]";
        var input = recorded.Input[0]!["parts"]![0]!;
        Assert.Equal("uri", (string?)input["type"]);
        Assert.Equal("image/png", (string?)input["mime_type"]);
        Assert.Equal(note, (string?)input["uri"]);
        Assert.Equal(note, (string?)recorded.Output[0]!["parts"]![0]!["uri"]);
        Assert.DoesNotContain(encoded, recorded.Chat.ToJsonString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(102_400)]
    public void Records_the_decoded_byte_count_for_N_bytes_in_SDK_content_parts(int size)
    {
        var encoded = Base64(size);
        var note = $"[binary {size} bytes omitted]";
        var messages = A(
            O(
                ("role", "user"),
                (
                    "content",
                    A(
                        O(
                            ("type", "file"),
                            ("mediaType", "image/png"),
                            ("filename", "capture.png"),
                            ("data", O(("type", "data"), ("data", encoded)))
                        ),
                        O(("type", "file"), ("mediaType", "application/pdf"), ("data", encoded)),
                        O(("type", "file"), ("mediaType", "image/png"), ("data", new byte[size]))
                    )
                )
            ),
            O(
                ("role", "assistant"),
                (
                    "content",
                    A(O(("type", "tool-call"), ("toolCallId", "capture"), ("toolName", "inspect"), ("input", O())))
                )
            ),
            O(
                ("role", "tool"),
                (
                    "content",
                    A(
                        O(
                            ("type", "tool-result"),
                            ("toolCallId", "capture"),
                            ("toolName", "inspect"),
                            (
                                "output",
                                O(
                                    ("type", "content"),
                                    (
                                        "value",
                                        A(
                                            O(("type", "file-data"), ("mediaType", "image/png"), ("data", encoded)),
                                            O(
                                                ("type", "file-data"),
                                                ("mediaType", "application/pdf"),
                                                ("data", encoded)
                                            ),
                                            O(("type", "text"), ("text", "kept"))
                                        )
                                    )
                                )
                            )
                        )
                    )
                )
            )
        );
        var before = Internal.AiTrace.Stringify(messages);

        var recorded = Record(messages);

        var png = O(("type", "blob"), ("mime_type", "image/png"), ("modality", "image"), ("content", note));
        var parts = recorded.Input[0]!["parts"]!;
        Assert.True(Same(png, parts[0]));
        Assert.True(Same(O(("type", "blob"), ("mime_type", "application/pdf"), ("content", note)), parts[1]));
        Assert.True(Same(png, parts[2]));
        var response = recorded.Input[2]!["parts"]![0]!["response"]!;
        Assert.True(
            Same(
                O(
                    ("type", "content"),
                    (
                        "value",
                        A(
                            O(("type", "file-data"), ("mediaType", "image/png"), ("data", note)),
                            O(("type", "file-data"), ("mediaType", "application/pdf"), ("data", note)),
                            O(("type", "text"), ("text", "kept"))
                        )
                    )
                ),
                response
            )
        );
        Assert.Equal(before, Internal.AiTrace.Stringify(messages));
        Assert.True(recorded.Chat.ToJsonString().Length < 4_000);
        if (size > 3)
        {
            Assert.DoesNotContain(encoded, recorded.Chat.ToJsonString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Omits_inline_bytes_from_every_media_shape_a_tool_result_carries()
    {
        var encoded = Base64(3_000);
        const string note = "[binary 3000 bytes omitted]";
        static List<object?> Shapes(string data, bool omitted) =>
            A(
                O(("type", "image-data"), ("mediaType", "image/png"), ("data", data)),
                O(("type", "image-url"), ("url", omitted ? data : $"data:image/png;base64,{data}")),
                O(("type", "image"), ("image", data)),
                O(("type", "image"), ("image", omitted ? data : new Uri($"data:image/png;base64,{data}"))),
                O(("type", "reasoning-file"), ("mediaType", "image/png"), ("data", O(("type", "data"), ("data", data))))
            );
        var output = O(("type", "content"), ("value", Shapes(encoded, false)));

        var recorded = Record(
            A(
                O(("role", "user"), ("content", "look")),
                O(
                    ("role", "assistant"),
                    (
                        "content",
                        A(O(("type", "tool-call"), ("toolCallId", "t"), ("toolName", "inspect"), ("input", O())))
                    )
                ),
                O(
                    ("role", "tool"),
                    (
                        "content",
                        A(O(("type", "tool-result"), ("toolCallId", "t"), ("toolName", "inspect"), ("output", output)))
                    )
                )
            )
        );

        var expected = O(("type", "content"), ("value", Shapes(note, true)));
        Assert.True(Same(expected, recorded.Input[2]!["parts"]![0]!["response"]));
        Assert.DoesNotContain(encoded, recorded.Chat.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Counts_unpadded_and_whitespace_separated_base64_binary_views_and_base64_data_URLs()
    {
        const string dataUrl = "data:image/png;base64,Zg==";
        const string note = "[binary 1 bytes omitted]";
        object?[] files = ["Zg", " Z g==\n", new byte[] { 102 }, new byte[] { 102 }, new byte[1]];

        var recorded = Record(
            A(
                O(
                    ("role", "user"),
                    (
                        "content",
                        files
                            .Select(data =>
                                (object?)O(
                                    ("type", "file"),
                                    ("mediaType", "image/png"),
                                    ("data", O(("type", "data"), ("data", data)))
                                )
                            )
                            .ToList()
                    )
                ),
                O(
                    ("role", "assistant"),
                    (
                        "content",
                        A(O(("type", "tool-call"), ("toolCallId", "t"), ("toolName", "inspect"), ("input", O())))
                    )
                ),
                O(
                    ("role", "tool"),
                    (
                        "content",
                        A(
                            O(
                                ("type", "tool-result"),
                                ("toolCallId", "t"),
                                ("toolName", "inspect"),
                                (
                                    "output",
                                    O(
                                        ("type", "content"),
                                        (
                                            "value",
                                            A(
                                                O(("type", "file-url"), ("url", dataUrl), ("mediaType", "image/png")),
                                                O(
                                                    ("type", "file-url"),
                                                    ("url", "https://example.com/image.png"),
                                                    ("mediaType", "image/png")
                                                )
                                            )
                                        )
                                    )
                                )
                            )
                        )
                    )
                )
            )
        );

        Assert.True(
            Same(
                files
                    .Select(_ =>
                        O(("type", "blob"), ("mime_type", "image/png"), ("modality", "image"), ("content", note))
                    )
                    .ToList(),
                recorded.Input[0]!["parts"]
            )
        );
        Assert.True(
            Same(
                O(
                    ("type", "content"),
                    (
                        "value",
                        A(
                            O(("type", "file-url"), ("url", note), ("mediaType", "image/png")),
                            O(
                                ("type", "file-url"),
                                ("url", "https://example.com/image.png"),
                                ("mediaType", "image/png")
                            )
                        )
                    )
                ),
                recorded.Input[2]!["parts"]![0]!["response"]
            )
        );
    }

    [Fact]
    public void Preserves_text_URLs_raw_tool_JSON_and_lookalike_objects_in_tool_arguments_and_results()
    {
        const string encoded = "ZmlsZSBjb250ZW50";
        var lookalike = O(
            ("type", "file"),
            ("mediaType", "image/png"),
            ("data", O(("type", "data"), ("data", encoded)))
        );
        var rawOutput = O(
            ("png", encoded),
            ("nested", lookalike),
            ("parts", A(O(("type", "blob"), ("content", encoded)))),
            ("messages", A(O(("role", "user"), ("content", A(lookalike)))))
        );
        var url = new Uri("https://example.com/image.png");

        var recorded = Record(
            A(
                O(
                    ("role", "user"),
                    (
                        "content",
                        A(
                            O(("type", "text"), ("text", encoded)),
                            O(
                                ("type", "file"),
                                ("mediaType", "text/plain"),
                                ("data", O(("type", "text"), ("text", encoded)))
                            ),
                            O(
                                ("type", "file"),
                                ("mediaType", "image/png"),
                                ("data", O(("type", "reference"), ("reference", O(("test", "file-id")))))
                            ),
                            O(("type", "file"), ("mediaType", "image/png"), ("data", url)),
                            O(("type", "file"), ("mediaType", "image/png"), ("data", O(("type", "url"), ("url", url))))
                        )
                    )
                ),
                O(
                    ("role", "assistant"),
                    (
                        "content",
                        A(O(("type", "tool-call"), ("toolCallId", "c0"), ("toolName", "inspect"), ("input", rawOutput)))
                    )
                ),
                O(
                    ("role", "tool"),
                    (
                        "content",
                        A(
                            O(
                                ("type", "tool-result"),
                                ("toolCallId", "c0"),
                                ("toolName", "inspect"),
                                ("output", O(("type", "json"), ("value", A(lookalike, rawOutput))))
                            )
                        )
                    )
                )
            ),
            A(O(("type", "tool-call"), ("toolCallId", "c1"), ("toolName", "inspect"), ("input", rawOutput))),
            Internal.AiTrace.Stringify(rawOutput)
        );

        var uri = O(("type", "uri"), ("mime_type", "image/png"), ("modality", "image"), ("uri", url.AbsoluteUri));
        Assert.True(
            Same(
                A(
                    O(
                        ("role", "user"),
                        (
                            "parts",
                            A(
                                O(("type", "text"), ("content", encoded)),
                                O(("type", "text"), ("content", encoded)),
                                O(("type", "text"), ("content", "test: file-id")),
                                uri,
                                uri
                            )
                        )
                    ),
                    O(
                        ("role", "assistant"),
                        (
                            "parts",
                            A(O(("type", "tool_call"), ("id", "c0"), ("name", "inspect"), ("arguments", rawOutput)))
                        )
                    ),
                    O(
                        ("role", "tool"),
                        (
                            "parts",
                            A(O(("type", "tool_call_response"), ("id", "c0"), ("response", A(lookalike, rawOutput))))
                        )
                    )
                ),
                recorded.Input
            )
        );
        Assert.True(
            Same(
                A(
                    O(
                        ("role", "assistant"),
                        (
                            "parts",
                            A(O(("type", "tool_call"), ("id", "c1"), ("name", "inspect"), ("arguments", rawOutput)))
                        ),
                        ("finish_reason", "stop")
                    )
                ),
                recorded.Output
            )
        );
        Assert.True(Same(rawOutput, JsonAttribute(recorded.Tool!, "gen_ai.tool.call.arguments")));
        Assert.Equal(
            Internal.AiTrace.Stringify(rawOutput),
            (string?)JsonAttribute(recorded.Tool!, "gen_ai.tool.call.result")
        );
    }

    [Fact]
    public void Omits_percent_encoded_file_bytes_of_a_data_URL()
    {
        var recorded = Record(
            A(
                O(
                    ("role", "user"),
                    (
                        "content",
                        A(
                            O(
                                ("type", "file"),
                                ("mediaType", "text/plain"),
                                ("data", O(("type", "url"), ("url", "data:text/plain,%41%42c")))
                            )
                        )
                    )
                )
            )
        );

        Assert.Equal("[binary 3 bytes omitted]", (string?)recorded.Input[0]!["parts"]![0]!["uri"]);
    }

    // Drives a decide operation over the given state, as the upstream experimental_decide does with the trace recorder as its
    // telemetry integration: the operation span, then the span of its decision model call.
    private static List<JsonObject> DecideSpans(List<object?> state, bool modelCall = true, bool operationEnd = true)
    {
        var recorder = new AiTraceRecorder(redact: text => text.Replace("test-secret", "[secret]"));
        recorder.OnDecideStart(new AiTraceDecideStartEvent("decide", "test", "judge", state, null));
        if (modelCall)
        {
            recorder.OnDecisionModelCallStart(
                new AiTraceDecisionModelCallStartEvent("decide", "test", "judge", state, null)
            );
            recorder.OnDecisionModelCallEnd(
                new AiTraceDecisionModelCallEndEvent("decide", null, null, null, null, null)
            );
        }

        if (operationEnd)
        {
            recorder.OnDecideEnd(new AiTraceDecideEndEvent("decide", null));
        }

        recorder.OnEnd(new AiTraceEndEvent("decide"));
        return SpansOf(recorder.Drain(all: true));
    }

    [Fact]
    public void Distinguishes_decision_file_bytes_from_text_even_with_the_same_MIME_type()
    {
        var bytes = Encoding.UTF8.GetBytes("test-secret");
        var state = new List<object?>
        {
            new Dictionary<string, object?>
            {
                ["type"] = "file",
                ["mediaType"] = "text/plain",
                ["data"] = bytes,
            },
            new Dictionary<string, object?>
            {
                ["type"] = "file",
                ["mediaType"] = "text/plain",
                ["data"] = new Dictionary<string, object?>
                {
                    ["type"] = "data",
                    ["data"] = Convert.ToBase64String(bytes),
                },
            },
            new Dictionary<string, object?>
            {
                ["type"] = "file",
                ["mediaType"] = "text/plain",
                ["data"] = new Dictionary<string, object?> { ["type"] = "text", ["text"] = "notes test-secret" },
            },
        };

        var spans = DecideSpans(state);
        Assert.Equal(2, spans.Count);
        foreach (var span in spans)
        {
            var items = JsonAttribute(span, "ai.decision.state")!.AsArray()!;
            Assert.Equal(3, items.Count);
            Assert.Equal("[binary 11 bytes omitted]", (string?)items[0]!["data"]);
            Assert.Equal("[binary 11 bytes omitted]", (string?)items[1]!["data"]);
            Assert.Equal("text", (string?)items[2]!["type"]);
            Assert.Equal("notes [secret]", (string?)items[2]!["text"]);
        }

        // The original base64 is absent from the whole trace.
        var json = string.Join("\n", spans.Select(span => span.ToJsonString()));
        Assert.DoesNotContain(Convert.ToBase64String(bytes), json, StringComparison.Ordinal);
    }

    [Fact]
    public void Partial_Omits_percent_encoded_file_bytes_even_when_the_sdk_rejects_the_decision_input()
    {
        var state = new List<object?>
        {
            new Dictionary<string, object?>
            {
                ["type"] = "file",
                ["mediaType"] = "image/png",
                ["data"] = new Uri("data:image/png,%89PNG"),
            },
        };

        // The SDK rejects the decision input, so the model call never starts and the operation never ends.
        var spans = DecideSpans(state, modelCall: false, operationEnd: false);
        Assert.Single(spans);
        // The operation was never ended: the drain aborts it.
        var items = JsonAttribute(spans[0]!, "ai.decision.state")!.AsArray()!;
        Assert.Single(items);
        Assert.Equal("[binary 4 bytes omitted]", (string?)items[0]!["data"]);
        Assert.DoesNotContain(
            "%89PNG",
            JsonAttribute(spans[0]!, "ai.decision.state")!.ToJsonString(),
            StringComparison.Ordinal
        );
        // The percent-encoding is absent from the whole trace.
        var json2 = string.Join("\n", spans.Select(span => span.ToJsonString()));
        Assert.DoesNotContain("%89PNG", json2, StringComparison.Ordinal);
        Assert.Contains("error.type", json2);
        Assert.Contains("aborted", json2);
    }

    [Fact]
    public void Keeps_citations_separate_from_the_model_text_and_omits_inline_source_bytes()
    {
        var content = new List<object?>
        {
            new Dictionary<string, object?> { ["type"] = "text", ["text"] = "answer" },
            new Dictionary<string, object?>
            {
                ["type"] = "source",
                ["sourceType"] = "url",
                ["id"] = "1",
                ["url"] = "https://example.com/reference",
            },
            new Dictionary<string, object?>
            {
                ["type"] = "source",
                ["sourceType"] = "url",
                ["id"] = "2",
                ["url"] = "data:text/plain;base64,ZGF0YQ==",
            },
            new Dictionary<string, object?>
            {
                ["type"] = "source",
                ["sourceType"] = "document",
                ["id"] = "3",
                ["title"] = "Report",
                ["mediaType"] = "application/pdf",
            },
        };

        var recorded = Record(A(O(("role", "user"), ("content", "look"))), content);

        var sources = JsonAttribute(recorded.Chat, "ai.response.sources")!;
        var items = sources.AsArray()!;
        Assert.Equal(3, items.Count);
        Assert.Equal("url", (string?)items[0]!["sourceType"]);
        Assert.Equal("1", (string?)items[0]!["id"]);
        Assert.Equal("https://example.com/reference", (string?)items[0]!["url"]);
        Assert.Equal("url", (string?)items[1]!["sourceType"]);
        Assert.Equal("2", (string?)items[1]!["id"]);
        Assert.Equal("[binary 4 bytes omitted]", (string?)items[1]!["url"]);
        Assert.Equal("document", (string?)items[2]!["sourceType"]);
        Assert.Equal("3", (string?)items[2]!["id"]);
        Assert.Equal("Report", (string?)items[2]!["title"]);
        Assert.Equal("application/pdf", (string?)items[2]!["mediaType"]);
        // The output message keeps the text part and drops the citations.
        var outputParts = (JsonArray)recorded.Output![0]!["parts"]!;
        Assert.Single(outputParts);
        Assert.Equal("text", (string?)outputParts[0]!["type"]);
        Assert.Equal("answer", (string?)outputParts[0]!["content"]);
    }

    [Fact]
    public void A_failed_decide_call_ends_its_spans_with_the_error()
    {
        var recorder = new AiTraceRecorder();
        var state = A(O(("type", "text"), ("text", "hi")));
        recorder.OnDecideStart(new AiTraceDecideStartEvent("decide", "test", "judge", state, null));
        recorder.OnDecisionModelCallStart(
            new AiTraceDecisionModelCallStartEvent("decide", "test", "judge", state, null)
        );
        recorder.OnError(
            new AiTraceErrorEvent("decide", new InvalidOperationException("boom"), null, "InvalidOperationException")
        );
        recorder.OnEnd(new AiTraceEndEvent("decide"));
        var spans = SpansOf(recorder.Drain(all: true));
        Assert.Equal(2, spans.Count);
        foreach (var span in spans)
        {
            var json = span.ToJsonString();
            Assert.Contains("error.type", json);
            Assert.Contains("InvalidOperationException", json);
        }
    }
}
