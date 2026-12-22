// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using E2E.Internal;
using static E2E.Tests.AiTrace.AiTraceTestSupport;

namespace E2E.Tests.AiTrace;

// The tests of a string rejection, streams, runtime context and host tracing and metrics have no port (COMPATIBILITY.md, "AI trace").
/// <summary>Upstream's <c>AiTraceRecorder</c> describe.</summary>
public sealed class AiTraceRecorderTests
{
    private static readonly Func<Task<string>> Tapped = () => Task.FromResult("Tapped #n1.");

    private static ToolRun Tap() => new("tap", O(("target", "n1")), Tapped, "c1-0");

    [Fact]
    public async Task Records_one_trace_per_attempt_the_attempt_the_step_under_it_and_the_SDK_spans_of_the_generation_under_that()
    {
        var recorder = new AiTraceRecorder();
        await InScope(Scope, () => Step("agent.act", "add a todo", () => Generate(recorder)));

        var spans = SpansOf(recorder.Drain());

        Assert.Equal(
            ["agent.act \"add a todo\"", $"chat {Model}", $"invoke_agent {Model}", "step 1", "todos › adds one"],
            spans.Select(Name).Order(StringComparer.Ordinal)
        );
        var attempt = Named(spans, "todos › adds one");
        var step = Named(spans, "agent.act \"add a todo\"");
        var chat = Named(spans, $"chat {Model}");
        Assert.Null(attempt["parentSpanId"]);
        Assert.Equal((string?)attempt["spanId"], (string?)step["parentSpanId"]);
        Assert.Equal((string?)step["spanId"], (string?)Named(spans, $"invoke_agent {Model}")["parentSpanId"]);
        Assert.Equal("step 1", Name(ParentOf(spans, chat)));
        Assert.Equal($"invoke_agent {Model}", Name(ParentOf(spans, ParentOf(spans, chat))));
        Assert.Single(spans.Select(span => (string?)span["traceId"]).Distinct());
        Assert.Matches("^[0-9a-f]{32}$", (string)attempt["traceId"]!);
        Assert.Matches("^[0-9a-f]{16}$", (string)chat["spanId"]!);
        Assert.Equal(
            new Dictionary<string, object?>
            {
                ["gen_ai.agent.name"] = "default",
                ["e2e.test.title"] = "todos › adds one",
                ["e2e.test.id"] = "t1",
                ["e2e.test.attempt"] = 0L,
                ["e2e.target"] = "web",
                ["e2e.step.api"] = "agent.act",
                ["e2e.step.label"] = "add a todo",
            },
            AttributesOf(step)
        );
        var chatAttributes = AttributesOf(chat);
        Assert.Equal("chat", chatAttributes["gen_ai.operation.name"]);
        Assert.Equal("gateway", chatAttributes["gen_ai.provider.name"]);
        Assert.Equal(Model, chatAttributes["gen_ai.request.model"]);
        Assert.Equal("t1", chatAttributes["e2e.test.id"]);
        Assert.Equal("agent.act", chatAttributes["e2e.step.api"]);
        // OTLP's CLIENT, one above the API's.
        Assert.Equal(3, (int)chat["kind"]!);
        Assert.Equal(1, (int)attempt["kind"]!);
        Assert.Empty(Status(chat).AsObject());
    }

    [Fact]
    public async Task Gives_each_recorder_its_own_complete_tree_for_a_shared_attempt_and_step()
    {
        var recorder = new AiTraceRecorder();
        var other = new AiTraceRecorder();
        await InScope(Scope, () => Step("agent.act", "tap", async () =>
            {
                await Generate(recorder);
                await Generate(other);
            }));

        var traces = new[] { recorder, other }.Select(current => SpansOf(current.Drain())).ToList();

        foreach (var spans in traces)
        {
            var step = ParentOf(spans, Named(spans, $"invoke_agent {Model}"));
            Assert.Equal("agent.act \"tap\"", Name(step));
            Assert.Equal(Scope.Test, Name(ParentOf(spans, step)));
        }

        Assert.NotEqual((string?)traces[0][0]["traceId"], (string?)traces[1][0]["traceId"]);
    }

    [Fact]
    public async Task Writes_the_prompt_as_sent_and_the_response_instructions_messages_tool_schemas_usage_provider_metadata()
    {
        var recorder = new AiTraceRecorder();
        var key = new object();
        await Generate(recorder, new Turn { Key = key, Tools = [Tap()] });
        await Generate(
            recorder,
            new Turn
            {
                Key = key,
                Messages =
                [
                    O(("role", "user"), ("content", "Execute this test step: add a todo")),
                    O(
                        ("role", "assistant"),
                        (
                            "content",
                            A(
                                O(
                                    ("type", "tool-call"),
                                    ("toolCallId", "c1-0"),
                                    ("toolName", "tap"),
                                    ("input", O(("target", "n1")))
                                )
                            )
                        )
                    ),
                    O(
                        ("role", "tool"),
                        (
                            "content",
                            A(
                                O(
                                    ("type", "tool-result"),
                                    ("toolCallId", "c1-0"),
                                    ("toolName", "tap"),
                                    ("output", O(("type", "text"), ("value", "Tapped #n1.")))
                                )
                            )
                        )
                    ),
                ],
            }
        );

        var spans = SpansOf(recorder.Drain());

        var chats = Chats(spans);
        var first = chats[0];
        var second = chats[1];
        Assert.True(
            Same(
                A(O(("type", "text"), ("content", "You are a testing agent."))),
                JsonAttribute(first, "gen_ai.system_instructions")
            )
        );
        Assert.True(
            Same(
                A(
                    O(
                        ("role", "user"),
                        ("parts", A(O(("type", "text"), ("content", "Execute this test step: add a todo"))))
                    )
                ),
                JsonAttribute(first, "gen_ai.input.messages")
            )
        );
        var definition = JsonAttribute(first, "gen_ai.tool.definitions")![0]!;
        Assert.Equal("function", (string?)definition["type"]);
        Assert.Equal("tap", (string?)definition["name"]);
        Assert.Equal("Tap or click one node.", (string?)definition["description"]);
        Assert.Equal("object", (string?)definition["inputSchema"]!["type"]);
        Assert.Equal("target", (string?)definition["inputSchema"]!["required"]![0]);
        var attributes = AttributesOf(first);
        Assert.Equal(Model, attributes["gen_ai.response.model"]);
        Assert.Equal("r1", attributes["gen_ai.response.id"]);
        Assert.Equal(100L, attributes["gen_ai.usage.input_tokens"]);
        Assert.Equal(20L, attributes["gen_ai.usage.output_tokens"]);
        Assert.Equal(40L, attributes["gen_ai.usage.cache_read.input_tokens"]);
        Assert.Equal(5L, attributes["gen_ai.usage.cache_write.input_tokens"]);
        Assert.Equal(55L, attributes["ai.usage.inputTokenDetails.noCacheTokens"]);
        Assert.True(
            Same(
                A(
                    O(
                        ("role", "assistant"),
                        (
                            "parts",
                            A(
                                O(
                                    ("type", "tool_call"),
                                    ("id", "c1-0"),
                                    ("name", "tap"),
                                    ("arguments", O(("target", "n1")))
                                )
                            )
                        ),
                        ("finish_reason", "tool_call")
                    )
                ),
                JsonAttribute(first, "gen_ai.output.messages")
            )
        );
        Assert.True(Same(O(("gateway", O(("cost", "0.0001")))), JsonAttribute(first, "ai.response.providerMetadata")));
        var next = JsonAttribute(second, "gen_ai.input.messages")!.AsArray();
        Assert.Equal(["user", "assistant", "tool"], next.Select(message => (string?)message!["role"]));
        Assert.Equal("tool_call_response", (string?)next[2]!["parts"]![0]!["type"]);
        Assert.Equal("c1-0", (string?)next[2]!["parts"]![0]!["id"]);
        Assert.Equal("Tapped #n1.", (string?)next[2]!["parts"]![0]!["response"]);
    }

    [Theory]
    [InlineData(9223372036854775808.0)]
    [InlineData(-9223372036854775808.0)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(double.NaN)]
    public async Task Omits_unencodable_OTLP_usage_and_keeps_valid_numbers(double total)
    {
        var recorder = new AiTraceRecorder();

        await Generate(
            recorder,
            new Turn
            {
                Usage = O(
                    ("inputTokens", total),
                    ("outputTokens", 12),
                    ("inputTokenDetails", O(("noCacheTokens", 1), ("cacheWriteTokens", 9223372036854775808.0 - 1024)))
                ),
            }
        );

        var spans = SpansOf(recorder.Drain());
        var attributes = AttributesOf(Chats(spans)[0]);
        Assert.Equal(12L, attributes["gen_ai.usage.output_tokens"]);
        Assert.Equal(9223372036854774784L, attributes["gen_ai.usage.cache_write.input_tokens"]);
        foreach (var span in spans)
        {
            Assert.DoesNotContain("gen_ai.usage.input_tokens", AttributesOf(span).Keys);
        }
    }

    [Fact]
    public async Task Records_a_tool_the_SDK_ran_as_an_execute_tool_span_with_its_arguments_and_result_and_a_failed_one_with_its_error()
    {
        var recorder = new AiTraceRecorder();
        await Generate(
            recorder,
            new Turn
            {
                Tools =
                [
                    Tap(),
                    new ToolRun("fill", O(), () => throw new InvalidOperationException("no such node"), "c1-1"),
                ],
            }
        );

        var spans = SpansOf(recorder.Drain());

        var ran = Named(spans, "execute_tool tap");
        Assert.Equal("step 1", Name(ParentOf(spans, ran)));
        Assert.Equal(1, (int)ran["kind"]!);
        var attributes = AttributesOf(ran);
        Assert.Equal("execute_tool", attributes["gen_ai.operation.name"]);
        Assert.Equal("tap", attributes["gen_ai.tool.name"]);
        Assert.Equal("c1-0", attributes["gen_ai.tool.call.id"]);
        Assert.Equal("function", attributes["gen_ai.tool.type"]);
        Assert.Equal("""{"target":"n1"}""", attributes["gen_ai.tool.call.arguments"]);
        Assert.Equal("\"Tapped #n1.\"", attributes["gen_ai.tool.call.result"]);
        var failed = Named(spans, "execute_tool fill");
        Assert.Equal(2, (int)failed["status"]!["code"]!);
        Assert.Equal("no such node", (string?)failed["status"]!["message"]);
        Assert.Equal("InvalidOperationException", AttributesOf(failed)["error.type"]);
        Assert.Equal(["exception"], failed["events"]!.AsArray().Select(entry => (string?)entry!["name"]));
    }

    [Fact]
    public async Task Fails_the_model_call_its_step_and_the_generation_with_what_the_provider_threw()
    {
        var recorder = new AiTraceRecorder();

        await Generate(
            recorder,
            new Turn
            {
                Fail = new AgentException("MODEL_PROVIDER_FAILED", "Unsupported service_tier") { ProviderStatus = 400 },
                StatusCode = 400,
            }
        );

        var spans = SpansOf(recorder.Drain());
        foreach (var name in new[] { $"chat {Model}", "step 1", $"invoke_agent {Model}" })
        {
            var span = Named(spans, name);
            var status = Status(span);
            Assert.Equal(2, (int)status["code"]!);
            Assert.Equal("Unsupported service_tier", (string?)status["message"]);
            Assert.Equal("400", AttributesOf(span)["error.type"]);
            Assert.Equal(400L, AttributesOf(span)["http.response.status_code"]);
        }

        var chat = Named(spans, $"chat {Model}");
        Assert.DoesNotContain("gen_ai.output.messages", AttributesOf(chat).Keys);
    }

    [Fact]
    public async Task Fails_the_model_call_and_the_generation_when_the_model_finishes_with_an_error_keeping_the_output_and_usage()
    {
        var recorder = new AiTraceRecorder();
        await Generate(recorder, new Turn { Text = "cut off", FinishReason = "error" });

        var spans = SpansOf(recorder.Drain());
        var chat = Named(spans, $"chat {Model}");
        foreach (var span in new[] { chat, Named(spans, "step 1"), Named(spans, $"invoke_agent {Model}") })
        {
            Assert.True(Same(O(("code", 2)), Status(span)));
            Assert.Equal("_OTHER", AttributesOf(span)["error.type"]);
        }

        Assert.Equal(
            ["error"],
            ((List<string?>)AttributesOf(chat)["gen_ai.response.finish_reasons"]!).Select(value => value!)
        );
        Assert.Equal(20L, AttributesOf(chat)["gen_ai.usage.output_tokens"]);
        Assert.True(
            Same(
                A(
                    O(
                        ("role", "assistant"),
                        ("parts", A(O(("type", "text"), ("content", "cut off")))),
                        ("finish_reason", "error")
                    )
                ),
                JsonAttribute(chat, "gen_ai.output.messages")
            )
        );
    }

    [Fact]
    public async Task Records_CANCELLED_when_the_runner_cuts_a_step_while_its_body_is_still_running()
    {
        var recorder = new AiTraceRecorder();
        using var cut = new CancellationTokenSource();
        var attempt = new AiTraceActiveScope(Scope);
        var steps = new StepRecorder(
            "attempt",
            new StepRecorderOptions { Cancellation = cut.Token, AiTrace = _ => attempt }
        );
        var release = new TaskCompletionSource();
        try
        {
            await AiTraceScopes.WithAiTraceScope(attempt, async () =>
            {
                var cutError = await Assert.ThrowsAsync<TestException>(() =>
                    steps.RunAsync(StepKind.Agent, "agent.act", "submit", async () =>
                    {
                        await Generate(recorder);
                        cut.Cancel();
                        await release.Task;
                    })
                );
                Assert.Equal("CANCELLED", cutError.Code);
                return 0;
            });
            attempt.Verdict = () => new AiTraceVerdict("passed");
            attempt.EndMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            var step = Named(SpansOf(recorder.Drain()), "agent.act \"submit\"");
            Assert.True(Same(O(("code", 2), ("message", "agent.act cancelled")), Status(step)));
            Assert.Equal("CANCELLED", AttributesOf(step)["error.type"]);
        }
        finally
        {
            release.SetResult();
        }
    }

    [Fact]
    public async Task Names_a_step_after_its_API_and_label_outside_a_scope_a_generation_is_its_own_trace_under_the_SDK_function_id()
    {
        var recorder = new AiTraceRecorder();
        await Generate(recorder, new Turn { FunctionId = "my-agent" });
        await InScope(Scope with { Agent = "admin", Attempt = 1 }, () =>
            Step("agent.assert", new string('a', 200), () => Generate(recorder))
        );

        var spans = SpansOf(recorder.Drain());

        var loose = Named(spans, "invoke_agent my-agent");
        Assert.Null(loose["parentSpanId"]);
        var attributes = AttributesOf(loose);
        Assert.Equal("invoke_agent", attributes["gen_ai.operation.name"]);
        Assert.Equal("my-agent", attributes["gen_ai.agent.name"]);
        Assert.DoesNotContain("e2e.test.id", attributes.Keys);
        Assert.Contains(spans, span => Name(span) == $"agent.assert \"{new string('a', 80)}…\"");
        var attempt = Named(spans, "todos › adds one · as admin · attempt 2");
        Assert.NotEqual((string?)loose["traceId"], (string?)attempt["traceId"]);
        Assert.Equal("admin", AttributesOf(attempt)["gen_ai.agent.name"]);
    }

    [Fact]
    public async Task Puts_every_generation_of_a_step_under_the_step_span_and_one_made_outside_a_step_under_the_attempt()
    {
        var recorder = new AiTraceRecorder();
        var attempt = new AiTraceActiveScope(Scope);
        await AiTraceScopes.WithAiTraceScope(attempt, async () =>
        {
            // A polling judgment: two generations in one step, and two more at once.
            await Step("agent.waitFor", "users appear", async () =>
            {
                await Generate(recorder);
                await Task.WhenAll(Generate(recorder), Generate(recorder));
            });
            await Step("agent.assert", "saved", () => Generate(recorder));
            await Generate(recorder);
            return 0;
        });

        var spans = SpansOf(recorder.Drain(all: true));

        List<JsonObject> Under(string name) =>
            [
                .. spans.Where(span =>
                    Name(span).StartsWith("invoke_agent ", StringComparison.Ordinal)
                    && (string?)span["parentSpanId"] == (string?)Named(spans, name)["spanId"]
                ),
            ];
        Assert.Equal(3, Under("agent.waitFor \"users appear\"").Count);
        Assert.Single(Under("agent.assert \"saved\""));
        Assert.Single(Under("todos › adds one"));
        Assert.Equal(5, Chats(spans).Count);
        Assert.Equal(5, Chats(spans).Select(span => (string?)span["parentSpanId"]).Distinct().Count());
        Assert.Single(spans.Select(span => (string?)span["traceId"]).Distinct());
    }

    [Fact]
    public async Task Marks_what_a_final_drain_cuts_short_as_aborted_from_the_model_call_up_to_the_attempt()
    {
        var recorder = new AiTraceRecorder(text => text.Replace(Model, "[secret]", StringComparison.Ordinal));
        var release = new TaskCompletionSource();
        var started = new TaskCompletionSource();
        var running = InScope(Scope, () => Step("agent.act", "cut", async () =>
            {
                recorder.OnStart(new AiTraceStartEvent("cut", "ai.generateText"));
                recorder.OnStepStart(new AiTraceStepStartEvent("cut", 0, "gateway", Model, null, []));
                recorder.OnLanguageModelCallStart(new AiTraceModelCallStartEvent("cut", Messages: []));
                started.SetResult();
                await release.Task;
            }));
        await started.Task;
        Assert.Empty(SpansOf(recorder.Drain()));

        var spans = SpansOf(recorder.Drain(all: true));

        Assert.Equal(
            [
                ("agent.act \"cut\"", "aborted"),
                ("chat [secret]", "aborted"),
                ("invoke_agent [secret]", "aborted"),
                ("step 1", "aborted"),
                ("todos › adds one", "aborted"),
            ],
            spans
                .Select(span => (Name(span), (string?)AttributesOf(span)["error.type"]))
                .Order()
                .Select(pair => (pair.Item1, pair.Item2))
        );
        Assert.Contains(
            "run ended",
            (string?)Status(Named(spans, "chat [secret]"))["message"],
            StringComparison.Ordinal
        );
        recorder.Dispose();
        release.SetResult();
        await running;
        Assert.Empty(SpansOf(recorder.Drain(all: true)));
    }

    [Fact]
    public async Task Writes_a_step_span_once_the_step_is_over_however_many_drains_it_spans()
    {
        var recorder = new AiTraceRecorder();
        var release = new TaskCompletionSource();
        var running = InScope(Scope, () => Step("agent.act", "slow", async () =>
            {
                await Generate(recorder);
                await release.Task;
            }));

        Assert.Equal(
            [$"chat {Model}", $"invoke_agent {Model}", "step 1"],
            SpansOf(recorder.Drain()).Select(Name).Order(StringComparer.Ordinal)
        );
        release.SetResult();
        await running;
        Assert.Equal(
            ["agent.act \"slow\"", "todos › adds one"],
            SpansOf(recorder.Drain()).Select(Name).Order(StringComparer.Ordinal)
        );
        Assert.Empty(SpansOf(recorder.Drain()));
    }

    [Fact]
    public async Task Uses_the_settled_attempt_and_step_verdicts_redacting_before_keeping_one_line()
    {
        var recorder = new AiTraceRecorder(text =>
            text.Replace("line one\nline two", "[secret]", StringComparison.Ordinal)
        );
        var verdict = new AiTraceVerdict("failed", "ASSERTION_FAILED", "bad key line one\nline two\n+ diff");
        await InScope(Scope, () => Step("agent.act", "fails", () => Generate(recorder), () => verdict), verdict);
        await InScope(Scope, () => Generate(recorder));

        var spans = SpansOf(recorder.Drain(all: true));

        var step = Named(spans, "agent.act \"fails\"");
        Assert.Equal(2, (int)step["status"]!["code"]!);
        Assert.Equal("bad key [secret]", (string?)step["status"]!["message"]);
        Assert.Equal("ASSERTION_FAILED", AttributesOf(step)["error.type"]);
        var roots = spans.Where(span => span["parentSpanId"] is null).ToList();
        Assert.Equal(2, roots.Count);
        Assert.Equal(2, (int)roots[0]["status"]!["code"]!);
        Assert.Equal("bad key [secret]", (string?)roots[0]["status"]!["message"]);
        Assert.Empty(Status(roots[1]).AsObject());
    }

    [Fact]
    public async Task Attributes_a_nested_generation_to_the_tool_that_made_it_even_when_tools_overlap()
    {
        var recorder = new AiTraceRecorder();
        var innerBDone = new TaskCompletionSource();

        // Tool A starts first but its nested generation lands after tool B's.
        async Task<string> ToolA()
        {
            await innerBDone.Task;
            await Generate(recorder, new Turn { FunctionId = "innerA" });
            return "1";
        }

        async Task<string> ToolB()
        {
            await Generate(recorder, new Turn { FunctionId = "innerB" });
            innerBDone.SetResult();
            return "1";
        }

        await InScope(Scope, () =>
            Step("agent.act", "delegate", () =>
                Generate(
                    recorder,
                    new Turn { Tools = [new ToolRun("toolA", O(), ToolA, "a"), new ToolRun("toolB", O(), ToolB, "b")] }
                )
            )
        );

        var spans = SpansOf(recorder.Drain(all: true));

        foreach (var id in new[] { "A", "B" })
        {
            var inner = Named(spans, $"invoke_agent inner{id}");
            Assert.Equal($"execute_tool tool{id}", Name(ParentOf(spans, inner)));
            Assert.Equal("delegate", AttributesOf(inner)["e2e.step.label"]);
        }

        Assert.Single(spans.Select(span => (string?)span["traceId"]).Distinct());
    }

    [Fact]
    public async Task Keeps_the_span_of_a_tool_whose_result_has_no_JSON()
    {
        var recorder = new AiTraceRecorder();
        await Generate(recorder, new Turn { Tools = [new ToolRun("loop", O(), () => Task.FromResult(""), "l")] });

        var spans = SpansOf(recorder.Drain());

        Assert.Equal("\"\"", AttributesOf(Named(spans, "execute_tool loop"))["gen_ai.tool.call.result"]);
        Assert.Empty(Status(Named(spans, $"invoke_agent {Model}")).AsObject());
        Assert.Empty(SpansOf(recorder.Drain(all: true)));
    }

    [Fact]
    public async Task Records_nothing_once_disposed()
    {
        var recorder = new AiTraceRecorder();
        recorder.Dispose();

        await Generate(recorder);

        var document = recorder.Drain(all: true);
        Assert.Empty(document.ResourceSpans);
        Assert.False(document.Failed);
    }

    [Fact]
    public async Task Keeps_the_generation_of_an_agent_loop_open_across_a_drain_between_its_turns()
    {
        var recorder = new AiTraceRecorder();
        var key = new object();
        var between = new List<JsonObject>();
        await InScope(Scope, () => Step("agent.act", "loop", async () =>
            {
                await Generate(recorder, new Turn { Key = key });
                between.AddRange(SpansOf(recorder.Drain()));
                Assert.DoesNotContain(between, span =>
                    Name(span).StartsWith("invoke_agent ", StringComparison.Ordinal)
                );
                await Generate(recorder, new Turn { Key = key });
            }));

        var spans = between.Concat(SpansOf(recorder.Drain())).ToList();

        var generation = Assert.Single(spans, span => Name(span).StartsWith("invoke_agent ", StringComparison.Ordinal));
        Assert.Equal(200L, AttributesOf(generation)["gen_ai.usage.input_tokens"]);
        Assert.Equal(
            ["step 1", "step 2"],
            spans
                .Where(span => Name(span).StartsWith("step ", StringComparison.Ordinal))
                .Select(Name)
                .Order(StringComparer.Ordinal)
        );
    }

    [Fact]
    public async Task Marks_the_generation_of_an_agent_loop_a_final_drain_cuts_short_as_aborted()
    {
        var recorder = new AiTraceRecorder();
        var release = new TaskCompletionSource();
        var started = new TaskCompletionSource();
        var running = InScope(Scope, () => Step("agent.act", "cut", async () =>
            {
                await Generate(recorder, new Turn { Key = new object() });
                started.SetResult();
                await release.Task;
            }));
        await started.Task;

        var spans = SpansOf(recorder.Drain(all: true));

        Assert.Equal("aborted", AttributesOf(Named(spans, $"invoke_agent {Model}"))["error.type"]);
        release.SetResult();
        await running;
    }

    [Fact]
    public async Task Keeps_a_keyed_generation_outside_a_step_open_across_a_drain_until_its_loop_ends()
    {
        var recorder = new AiTraceRecorder();
        var key = new object();
        await Generate(recorder, new Turn { Key = key });
        var between = SpansOf(recorder.Drain());
        Assert.DoesNotContain(between, span => Name(span).StartsWith("invoke_agent ", StringComparison.Ordinal));

        await Generate(recorder, new Turn { Key = key });
        recorder.EndGeneration(key);
        var spans = between.Concat(SpansOf(recorder.Drain())).ToList();

        var generation = Assert.Single(spans, span => Name(span).StartsWith("invoke_agent ", StringComparison.Ordinal));
        Assert.Equal(200L, AttributesOf(generation)["gen_ai.usage.input_tokens"]);
        Assert.Equal(
            ["step 1", "step 2"],
            spans
                .Where(span => Name(span).StartsWith("step ", StringComparison.Ordinal))
                .Select(Name)
                .Order(StringComparer.Ordinal)
        );
    }

    [Fact]
    public async Task Keeps_a_keyed_generation_made_inside_a_tool_open_across_a_drain_until_its_loop_ends()
    {
        var recorder = new AiTraceRecorder();
        var key = new object();
        var between = new List<JsonObject>();
        async Task<string> Nested()
        {
            await Generate(recorder, new Turn { Key = key, FunctionId = "nested" });
            between.AddRange(SpansOf(recorder.Drain()));
            await Generate(recorder, new Turn { Key = key, FunctionId = "nested" });
            recorder.EndGeneration(key);
            return "ok";
        }

        await Generate(recorder, new Turn { Tools = [new ToolRun("delegate", O(), Nested, "d")] });

        Assert.DoesNotContain(between, span => Name(span) == "invoke_agent nested");
        var spans = between.Concat(SpansOf(recorder.Drain())).ToList();
        var inner = Named(spans, "invoke_agent nested");
        Assert.Equal("execute_tool delegate", Name(ParentOf(spans, inner)));
        Assert.Equal(200L, AttributesOf(inner)["gen_ai.usage.input_tokens"]);
    }

    [Fact]
    public async Task Ends_a_keyed_generation_with_its_error_when_its_loop_exits_after_a_failed_turn()
    {
        var recorder = new AiTraceRecorder();
        var key = new object();
        await Generate(recorder, new Turn { Key = key, Fail = new InvalidOperationException("boom") });
        Assert.DoesNotContain(SpansOf(recorder.Drain()), span =>
            Name(span).StartsWith("invoke_agent ", StringComparison.Ordinal)
        );

        recorder.EndGeneration(key);
        var generation = Named(SpansOf(recorder.Drain()), $"invoke_agent {Model}");

        Assert.Equal(2, (int)Status(generation)["code"]!);
        Assert.Equal("boom", (string?)Status(generation)["message"]);
    }

    [Fact]
    public async Task Clears_a_failed_turn_when_its_loop_asks_the_keyed_generation_again()
    {
        var recorder = new AiTraceRecorder();
        var key = new object();
        await Generate(recorder, new Turn { Key = key, Fail = new InvalidOperationException("boom") });
        await Generate(recorder, new Turn { Key = key });
        recorder.EndGeneration(key);

        var generation = Named(SpansOf(recorder.Drain()), $"invoke_agent {Model}");

        Assert.Empty(Status(generation).AsObject());
        Assert.Equal(100L, AttributesOf(generation)["gen_ai.usage.input_tokens"]);
    }

    [Fact]
    public async Task Writes_a_scope_span_once_though_work_that_outlives_the_scope_makes_a_model_call_later()
    {
        var recorder = new AiTraceRecorder();
        var release = new TaskCompletionSource();
        Task? late = null;
        async Task Later()
        {
            await release.Task;
            await Generate(recorder);
        }

        await InScope(Scope, () => Step("agent.act", "abandoned", async () =>
            {
                await Generate(recorder);
                late = Later();
            }));
        var first = SpansOf(recorder.Drain());
        release.SetResult();
        await late!;
        var second = SpansOf(recorder.Drain());

        Assert.Equal(
            [$"chat {Model}", $"invoke_agent {Model}", "step 1"],
            second.Select(Name).Order(StringComparer.Ordinal)
        );
        Assert.Equal(
            (string?)Named(first, "agent.act \"abandoned\"")["spanId"],
            (string?)Named(second, $"invoke_agent {Model}")["parentSpanId"]
        );
    }

    [Fact]
    public async Task Does_not_put_a_transient_error_on_a_successful_non_streaming_retry()
    {
        var recorder = new AiTraceRecorder();
        using var handler = new Provider(
            (HttpStatusCode.TooManyRequests, """{"error":{"message":"rate limited"}}"""),
            (HttpStatusCode.OK, """{"id":"r2","choices":[{"message":{"content":"ok"},"finish_reason":"stop"}]}""")
        );

        await Ask(recorder, handler);

        Assert.Equal(2, handler.Requests);
        var chat = Assert.Single(Chats(SpansOf(recorder.Drain())));
        Assert.Empty(Status(chat).AsObject());
        Assert.DoesNotContain("http.response.status_code", AttributesOf(chat).Keys);
        Assert.Equal("r2", AttributesOf(chat)["gen_ai.response.id"]);
    }

    // Partial: the port's provider failure has its own wording and no separate provider message, so upstream's two rows (with and
    // without one) are one case here.
    [Fact]
    public async Task Partial_keeps_the_redacted_explanation_for_an_unparsed_provider_response()
    {
        var recorder = new AiTraceRecorder(text => text.Replace("bad-key", "[secret]", StringComparison.Ordinal));
        using var handler = new Provider((HttpStatusCode.BadRequest, "Unsupported tier for bad-key"));

        await Assert.ThrowsAsync<AgentException>(() => Ask(recorder, handler));

        var spans = SpansOf(recorder.Drain());
        foreach (var name in new[] { "chat served", "step 1", "invoke_agent served" })
        {
            var span = Named(spans, name);
            Assert.Equal(
                "The model provider failed: HTTP 400: Unsupported tier for [secret]",
                (string?)Status(span)["message"]
            );
            Assert.Equal("400", AttributesOf(span)["error.type"]);
        }

        Assert.DoesNotContain(
            "bad-key",
            string.Join("", spans.Select(span => span.ToJsonString())),
            StringComparison.Ordinal
        );
    }

    // Partial: upstream fakes the wall clock ahead of the SDK's monotonic one. The port's recorder reads one clock.
    [Fact]
    public async Task Partial_keeps_a_failed_call_within_its_step_when_wall_time_has_advanced_during_sleep()
    {
        var recorder = new AiTraceRecorder();
        using var handler = new Provider((HttpStatusCode.BadRequest, "unavailable"));

        await Assert.ThrowsAsync<AgentException>(() => Ask(recorder, handler));

        var spans = SpansOf(recorder.Drain());
        var chat = Named(spans, "chat served");
        var end = long.Parse((string)chat["endTimeUnixNano"]!, CultureInfo.InvariantCulture);
        Assert.True(end >= long.Parse((string)chat["startTimeUnixNano"]!, CultureInfo.InvariantCulture));
        Assert.True(
            end <= long.Parse((string)Named(spans, "step 1")["endTimeUnixNano"]!, CultureInfo.InvariantCulture)
        );
    }

    private static async Task Ask(AiTraceRecorder recorder, HttpMessageHandler handler)
    {
        using var http = new HttpClient(handler, disposeHandler: false);
        using var model = new OpenAiCompatibleModel(
            new OpenAiCompatibleModelOptions { Model = "served", BaseUrl = "https://provider.test/v1" },
            http
        );
        await AiTraceModel.CompleteAsync(
            recorder,
            model,
            new ModelRequest
            {
                System = "rules",
                Messages = [new ModelMessage { Role = "user", Content = "go" }],
                Tools = [],
                Redactor = Redactor.None,
            },
            CancellationToken.None
        );
    }

    /// <summary>A provider that answers with each response in turn, asking to be retried at once.</summary>
    private sealed class Provider(params (HttpStatusCode Status, string Body)[] answers) : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var (status, body) = answers[Requests++];
            var response = new HttpResponseMessage(status) { Content = new StringContent(body) };
            response.Headers.Add("retry-after-ms", "1");
            return Task.FromResult(response);
        }
    }
}
