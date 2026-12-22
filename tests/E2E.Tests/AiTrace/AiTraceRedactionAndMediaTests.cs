// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Internal;
using static E2E.Tests.AiTrace.AiTraceTestSupport;

namespace E2E.Tests.AiTrace;

// The tests of JavaScript typed arrays, schema transforms and the numeric request seed have no port (COMPATIBILITY.md, "AI trace").
// The port has no toModelOutput either: a test writes what it returned into the next turn's messages.
/// <summary>Upstream's <c>redaction and media</c> describe.</summary>
public sealed class AiTraceRedactionAndMediaTests
{
    private static ToolRun Tool(string name, object? input, Func<Task<string>> run) => new(name, input, run, "c1-0");

    [Fact]
    public async Task Redacts_tool_arguments_and_results_with_the_ledger_as_it_is_when_the_trace_is_drained()
    {
        const string token = "synthetic-trace-secret-271828";
        var known = false;
        var recorder = new AiTraceRecorder(text =>
            known ? text.Replace(token, "<secret:key>", StringComparison.Ordinal) : text
        );
        await Generate(recorder, new Turn { Tools = [Tool("read", O(("key", token)), () =>
                    {
                        known = true;
                        return Task.FromResult($"custom {token}");
                    })] });

        var spans = SpansOf(recorder.Drain());

        var attributes = AttributesOf(Named(spans, "execute_tool read"));
        Assert.Equal("""{"key":"<secret:key>"}""", attributes["gen_ai.tool.call.arguments"]);
        Assert.Equal("\"custom <secret:key>\"", attributes["gen_ai.tool.call.result"]);
        Assert.DoesNotContain(
            token,
            string.Join("", spans.Select(span => span.ToJsonString())),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Redacts_a_secret_that_JSON_escapes_and_a_numeric_one_and_keeps_the_content_valid_JSON()
    {
        var recorder = new AiTraceRecorder(text =>
            text.Replace("pass\"word\nx", "<secret:pw>", StringComparison.Ordinal)
                .Replace("424242", "<secret:PIN>", StringComparison.Ordinal)
        );
        await Generate(
            recorder,
            new Turn
            {
                Tools =
                [
                    Tool("fill", O(("pin", 424242), ("note", "typed pass\"word\nx")), () => Task.FromResult("1424242")),
                ],
            }
        );

        var toolSpan = Named(SpansOf(recorder.Drain()), "execute_tool fill");

        Assert.True(
            Same(
                O(("pin", "<secret:PIN>"), ("note", "typed <secret:pw>")),
                JsonAttribute(toolSpan, "gen_ai.tool.call.arguments")
            )
        );
        Assert.Equal("1<secret:PIN>", (string?)JsonAttribute(toolSpan, "gen_ai.tool.call.result"));
    }

    [Fact]
    public async Task Redacts_what_a_provider_or_a_tool_threw_the_status_message_and_the_exception_event()
    {
        const string token = "synthetic-error-secret-271828";
        var recorder = new AiTraceRecorder(text => text.Replace(token, "<secret:key>", StringComparison.Ordinal));
        await Generate(
            recorder,
            new Turn { Tools = [Tool("refuse", O(), () => throw new InvalidOperationException($"refused {token}"))] }
        );
        await Generate(recorder, new Turn { Fail = new InvalidOperationException($"bad key {token}") });

        var spans = SpansOf(recorder.Drain());

        var refused = Named(spans, "execute_tool refuse");
        Assert.Equal(2, (int)refused["status"]!["code"]!);
        Assert.Equal("refused <secret:key>", (string?)refused["status"]!["message"]);
        var thrown = spans
            .SelectMany(span => span["events"]?.AsArray() ?? [])
            .Where(entry => (string?)entry!["name"] == "exception")
            .Select(entry => AttributesOf(entry!)["exception.message"])
            .ToList();
        Assert.Contains("refused <secret:key>", thrown);
        Assert.Contains("bad key <secret:key>", thrown);
        Assert.DoesNotContain(
            token,
            string.Join("", spans.Select(span => span.ToJsonString())),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Redacts_span_names_and_scope_attributes_before_label_truncation()
    {
        const string token = "synthetic-metadata-secret-314159";
        var recorder = new AiTraceRecorder(text => text.Replace(token, "<secret:key>", StringComparison.Ordinal));
        var scope = Scope with { Test = $"test {token}", TestId = $"id-{token}", Target = token, Agent = token };
        await InScope(scope, () => Step(token, new string('x', 75) + token, () => Generate(recorder)));
        await Generate(recorder, new Turn { FunctionId = $"function {token}" });

        var spans = SpansOf(recorder.Drain());

        var step = spans.First(span => Name(span).StartsWith("<secret:key> \"", StringComparison.Ordinal));
        var attributes = AttributesOf(step);
        Assert.Equal("<secret:key>", attributes["gen_ai.agent.name"]);
        Assert.Equal("test <secret:key>", attributes["e2e.test.title"]);
        Assert.Equal("id-<secret:key>", attributes["e2e.test.id"]);
        Assert.Equal("<secret:key>", attributes["e2e.target"]);
        Assert.Equal("<secret:key>", attributes["e2e.step.api"]);
        Assert.Equal(new string('x', 75) + "<secret:key>", attributes["e2e.step.label"]);
        Assert.Contains("invoke_agent function <secret:key>", spans.Select(Name));
        Assert.Contains("test <secret:key> · as <secret:key>", spans.Select(Name));
        Assert.DoesNotContain(
            token[..5],
            string.Join("", spans.Select(span => span.ToJsonString())),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Keeps_a_bare_numeric_tool_result_valid_JSON_when_it_is_redacted()
    {
        var recorder = new AiTraceRecorder(text => text.Replace("424242", "<secret:PIN>", StringComparison.Ordinal));
        var read = Tool("read", O(), () => Task.FromResult("")) with { Returns = 424242 };

        await Generate(recorder, new Turn { Tools = [read] });

        var spans = SpansOf(recorder.Drain());
        Assert.Equal("\"<secret:PIN>\"", AttributesOf(Named(spans, "execute_tool read"))["gen_ai.tool.call.result"]);
        Assert.DoesNotContain(
            "424242",
            string.Join("", spans.Select(span => span.ToJsonString())),
            StringComparison.Ordinal
        );
    }

    // Partial: the port has no toModelOutput, so the next turn's tool message is written by hand.
    [Fact]
    public async Task Partial_omits_inline_media_from_the_prompt_and_binary_from_a_tool_result_on_the_tool_span_and_in_the_next_prompt()
    {
        const string token = "synthetic-buffer-secret-161803";
        var recorder = new AiTraceRecorder(text => text.Replace(token, "<secret:key>", StringComparison.Ordinal));
        var bytes = Encoding.UTF8.GetBytes("key=" + token);
        var note = $"[binary {bytes.Length} bytes omitted]";
        var downloaded = O(("file", bytes), ("view", new byte[] { 31, 92, 123, 30 }));
        var shot = O(
            ("type", "content"),
            ("value", A(O(("type", "file-data"), ("data", Convert.ToBase64String(bytes)), ("mediaType", "image/png"))))
        );
        var user = O(
            ("role", "user"),
            (
                "content",
                A(
                    O(("type", "text"), ("text", "look")),
                    O(("type", "file"), ("data", new byte[5]), ("mediaType", "image/png"))
                )
            )
        );
        await Generate(
            recorder,
            new Turn
            {
                Messages = [user],
                Tools =
                [
                    new ToolRun("download", O(), () => Task.FromResult(""), "c1-0") { Returns = downloaded },
                    new ToolRun("shot", O(), () => Task.FromResult("shot"), "c1-1"),
                ],
            }
        );
        await Generate(
            recorder,
            new Turn
            {
                Messages =
                [
                    user,
                    O(("role", "assistant"), ("content", A())),
                    ToolMessage(("c1-0", O(("type", "json"), ("value", downloaded))), ("c1-1", shot)),
                ],
            }
        );

        var spans = SpansOf(recorder.Drain());
        var serialized = string.Join("", spans.Select(span => span.ToJsonString()));
        Assert.DoesNotContain(Convert.ToBase64String(bytes), serialized, StringComparison.Ordinal);
        Assert.DoesNotContain(string.Join(",", bytes), serialized, StringComparison.Ordinal);
        var binary = O(("file", note), ("view", "[binary 4 bytes omitted]"));
        Assert.True(Same(binary, JsonAttribute(Named(spans, "execute_tool download"), "gen_ai.tool.call.result")));
        var messages = JsonAttribute(Chats(spans)[1], "gen_ai.input.messages")!.AsArray();
        Assert.True(
            Same(
                A(
                    O(("type", "text"), ("content", "look")),
                    O(
                        ("type", "blob"),
                        ("mime_type", "image/png"),
                        ("modality", "image"),
                        ("content", "[binary 5 bytes omitted]")
                    )
                ),
                messages[0]!["parts"]
            )
        );
        Assert.Equal(["user", "assistant", "tool"], messages.Select(message => (string?)message!["role"]));
        Assert.True(Same(binary, messages[2]!["parts"]![0]!["response"]));
        Assert.True(
            Same(
                O(
                    ("type", "content"),
                    ("value", A(O(("type", "file-data"), ("data", note), ("mediaType", "image/png"))))
                ),
                messages[2]!["parts"]![1]!["response"]
            )
        );
    }

    // Partial: no tool runs and the port has no toModelOutput, so the tool message is written by hand.
    [Fact]
    public async Task Partial_omits_actual_file_content_alongside_ordinary_JSON_that_looks_like_a_file()
    {
        var recorder = new AiTraceRecorder();
        var invoice = O(
            ("type", "content"),
            ("value", A(O(("type", "file"), ("data", "invoice"), ("mediaType", "text/plain"))))
        );
        static Dictionary<string, object?> File(object data) =>
            O(("type", "file"), ("mediaType", "image/png"), ("data", data));
        var files = O(
            ("type", "content"),
            (
                "value",
                A(
                    File(new byte[] { 96, 97, 98, 99, 100 }),
                    File(O(("type", "data"), ("data", new byte[] { 1, 2, 3 }))),
                    File(new ReadOnlyMemory<byte>(new byte[4]))
                )
            )
        );
        await Generate(
            recorder,
            new Turn
            {
                Messages =
                [
                    O(("role", "user"), ("content", "go")),
                    O(("role", "assistant"), ("content", A())),
                    ToolMessage(("c1-0", O(("type", "json"), ("value", invoice))), ("c1-1", files)),
                ],
            }
        );

        var chat = Assert.Single(Chats(SpansOf(recorder.Drain())));
        var messages = JsonAttribute(chat, "gen_ai.input.messages")!.AsArray();
        Assert.Equal(["user", "assistant", "tool"], messages.Select(message => (string?)message!["role"]));
        var parts = messages[2]!["parts"]!;
        Assert.True(Same(invoice, parts[0]!["response"]));
        var value = parts[1]!["response"]!["value"]!;
        Assert.Equal("[binary 5 bytes omitted]", (string?)value[0]!["data"]);
        Assert.True(Same(O(("type", "data"), ("data", "[binary 3 bytes omitted]")), value[1]!["data"]));
        Assert.Equal("[binary 4 bytes omitted]", (string?)value[2]!["data"]);
    }

    [Fact]
    public async Task Writes_a_final_tool_result_only_on_the_tool_span()
    {
        const string payload = "a large final result";
        var recorder = new AiTraceRecorder();
        var call = new ModelToolCall
        {
            Id = "c1-0",
            Name = "read",
            Arguments = Element(new { }),
        };
        var model = new ScriptedModel(_ => new ModelResponse { ToolCalls = [call] });
        using (
            var turn = await AiTraceModel.BeginAsync(
                recorder,
                model,
                new ModelRequest
                {
                    System = "rules",
                    Messages = [new ModelMessage { Role = "user", Content = "read" }],
                    Tools = [],
                    Redactor = Redactor.None,
                },
                CancellationToken.None
            )
        )
        {
            await turn.ExecuteToolAsync(call, () => Task.FromResult(payload), result => result);
        }

        var spans = SpansOf(recorder.Drain());
        Assert.Equal(payload, (string?)JsonAttribute(Named(spans, "execute_tool read"), "gen_ai.tool.call.result"));
        Assert.Equal(2, string.Join("", spans.Select(span => span.ToJsonString())).Split(payload).Length);
        var generation = Named(spans, "invoke_agent scripted");
        var message = Assert.Single(JsonAttribute(generation, "gen_ai.output.messages")!.AsArray());
        var part = Assert.Single(message!["parts"]!.AsArray())!;
        Assert.Equal("tool_call", (string?)part["type"]);
        Assert.Equal("read", (string?)part["name"]);
    }

    // The tool message the SDK sends back: one tool-result part per call, with the output its tool mapped it to.
    private static Dictionary<string, object?> ToolMessage(params (string Id, object Output)[] results) =>
        O(
            ("role", "tool"),
            (
                "content",
                A([
                    .. results.Select(result =>
                        (object?)O(("type", "tool-result"), ("toolCallId", result.Id), ("output", result.Output))
                    ),
                ])
            )
        );
}
