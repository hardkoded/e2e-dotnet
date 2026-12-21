// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;
using static E2E.Tests.AiTrace.AiTraceTestSupport;

namespace E2E.Tests.AiTrace;

// Not ported, because each needs the AI SDK: the tests of tool results that are typed arrays, transformed objects and toModelOutput
// (the port's tools return text), and the one that reads a numeric request seed (the port sends none). Tracked in #4225.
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
}
