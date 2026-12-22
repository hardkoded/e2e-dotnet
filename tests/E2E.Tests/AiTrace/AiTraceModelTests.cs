// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Internal;
using static E2E.Tests.AiTrace.AiTraceTestSupport;

namespace E2E.Tests.AiTrace;

/// <summary>.NET-only: upstream records through the AI SDK's telemetry, so it has no seam of its own to test. The port feeds the recorder from <c>AiTraceModel</c>.</summary>
public sealed class AiTraceModelTests
{
    private const string Password = "hunter2-correct-horse";

    private static ModelRequest Request(Redactor redactor, params ModelMessage[] messages) =>
        new()
        {
            System = "rules",
            Messages = messages,
            Tools = [],
            Redactor = redactor,
        };

    [Fact]
    public async Task Redacts_the_secrets_of_the_request_the_response_and_a_failure()
    {
        var redactor = Redactor.ForValue(Password);
        var model = new ScriptedModel(_ => new ModelResponse
        {
            Content = "typed " + Password,
            ToolCalls =
            [
                new ModelToolCall
                {
                    Id = "c1",
                    Name = "fill",
                    Arguments = JsonSerializer.SerializeToElement(new { value = Password }),
                },
            ],
        });
        var recorder = new AiTraceRecorder();

        await AiTraceModel.CompleteAsync(
            recorder,
            model,
            Request(redactor, new ModelMessage { Role = "user", Content = "the password is " + Password }),
            CancellationToken.None
        );
        var failing = new ScriptedModel(_ => throw new InvalidOperationException("provider echoed " + Password));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            AiTraceModel.CompleteAsync(recorder, failing, Request(redactor), CancellationToken.None)
        );
        var document = recorder.Drain().ResourceSpans.Single().ToJsonString();

        Assert.DoesNotContain(Password, document, StringComparison.Ordinal);
        Assert.Contains("[redacted]", document, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("chat", """{"id":"r1","choices":[{"message":{"content":"ok"}}]}""", "r1")]
    [InlineData("chat", """{"choices":[{"message":{"content":"ok"}}]}""", null)]
    [InlineData("responses", """{"id":"r1","output":[]}""", "r1")]
    [InlineData("responses", """{"output":[]}""", null)]
    [InlineData("anthropic", """{"id":"r1","content":[{"type":"text","text":"ok"}]}""", "r1")]
    [InlineData("anthropic", """{"content":[{"type":"text","text":"ok"}]}""", null)]
    [InlineData("google", """{"responseId":"r1","candidates":[{"content":{"parts":[{"text":"ok"}]}}]}""", "r1")]
    [InlineData("google", """{"candidates":[{"content":{"parts":[{"text":"ok"}]}}]}""", null)]
    [InlineData("google", """{"responseId":"r1","promptFeedback":{"blockReason":"SAFETY"}}""", "r1")]
    public async Task Records_the_response_id_each_built_in_provider_sends(string provider, string body, string? id)
    {
        using var handler = new Answering(body);
        using var http = new HttpClient(handler, disposeHandler: false);
        const string url = "https://provider.test/v1";
        IAgentModel model = provider switch
        {
            "chat" => new OpenAiCompatibleModel(new() { Model = "m", BaseUrl = url }, http),
            "responses" => new OpenAiResponsesModel(
                new()
                {
                    Model = "m",
                    BaseUrl = url,
                    ApiKey = "k",
                },
                http
            ),
            "anthropic" => new AnthropicModel(
                new()
                {
                    Model = "m",
                    BaseUrl = url,
                    ApiKey = "k",
                },
                http
            ),
            _ => new GoogleModel(
                new()
                {
                    Model = "m",
                    BaseUrl = url,
                    ApiKey = "k",
                },
                http
            ),
        };
        using var disposable = (IDisposable)model;
        var recorder = new AiTraceRecorder();

        await AiTraceModel.CompleteAsync(
            recorder,
            model,
            Request(Redactor.None, new ModelMessage { Role = "user", Content = "go" }),
            CancellationToken.None
        );

        var chat = Assert.Single(Chats(SpansOf(recorder.Drain())));
        Assert.Equal(id, AttributesOf(chat).GetValueOrDefault("gen_ai.response.id"));
    }

    [Fact]
    public void Keeps_the_response_id_of_a_structured_answer_and_a_downgraded_tool_choice()
    {
        var response = new ModelResponse
        {
            ResponseId = "r1",
            ToolCalls =
            [
                new ModelToolCall
                {
                    Id = "c1",
                    Name = ModelHttp.JsonToolName,
                    Arguments = Element(new { }),
                },
            ],
        };

        Assert.Equal("r1", ModelHttp.StructuredAnswer(response).ResponseId);
        Assert.Equal("r1", ModelHttp.WithToolChoiceDowngrade(response, ModelToolChoice.Required).ResponseId);
    }

    [Fact]
    public async Task Records_the_provider_status_of_an_agent_failure_as_the_error_type()
    {
        var recorder = new AiTraceRecorder();
        var failing = new ScriptedModel(_ =>
            throw new AgentException("MODEL_PROVIDER_FAILED", "Unsupported service_tier") { ProviderStatus = 400 }
        );

        await Assert.ThrowsAsync<AgentException>(() =>
            AiTraceModel.CompleteAsync(recorder, failing, Request(Redactor.None), CancellationToken.None)
        );
        var spans = SpansOf(recorder.Drain());

        var chat = Chats(spans).Single();
        Assert.Equal("400", AttributesOf(chat)["error.type"]);
        Assert.Equal(400L, AttributesOf(chat)["http.response.status_code"]);
        foreach (var name in new[] { "chat scripted", "step 1", "invoke_agent scripted" })
        {
            var span = Named(spans, name);
            var status = Status(span);
            Assert.Equal(2, (int)status["code"]!);
            Assert.Equal("Unsupported service_tier", (string?)status["message"]);
            Assert.Equal("400", AttributesOf(span)["error.type"]);
            Assert.Equal(400L, AttributesOf(span)["http.response.status_code"]);
        }
    }

    [Fact]
    public async Task Records_the_error_finish_reason_the_model_returned()
    {
        var recorder = new AiTraceRecorder();
        var model = new ScriptedModel(_ => new ModelResponse
        {
            Content = "cut off",
            FinishReason = ModelResponse.ErrorFinish,
            Usage = new ModelCallUsage { InputTokens = 100, OutputTokens = 20 },
        });

        await AiTraceModel.CompleteAsync(recorder, model, Request(Redactor.None), CancellationToken.None);

        var spans = SpansOf(recorder.Drain());
        var chat = Chats(spans).Single();
        Assert.Equal(
            ["error"],
            ((List<string?>)AttributesOf(chat)["gen_ai.response.finish_reasons"]!).Select(value => value!)
        );
        Assert.Equal(2, (int)Status(chat)["code"]!);
        Assert.Equal("_OTHER", AttributesOf(chat)["error.type"]);
        Assert.Equal(20L, AttributesOf(chat)["gen_ai.usage.output_tokens"]);
    }

    [Fact]
    public async Task Redacts_the_provider_metadata_of_a_tool_call()
    {
        var redactor = Redactor.ForValue(Password);
        var metadata = new Dictionary<string, JsonElement>
        {
            ["google"] = JsonSerializer.SerializeToElement(new { thoughtSignature = "sig-" + Password }),
        };
        var call = new ModelToolCall
        {
            Id = "c1",
            Name = "tap",
            Arguments = JsonSerializer.SerializeToElement(new { }),
            ProviderMetadata = metadata,
        };
        var model = new ScriptedModel(_ => new ModelResponse { ToolCalls = [call] });
        var recorder = new AiTraceRecorder();

        await AiTraceModel.CompleteAsync(
            recorder,
            model,
            Request(redactor, new ModelMessage { Role = "assistant", ToolCalls = [call] }),
            CancellationToken.None
        );
        var document = recorder.Drain().ResourceSpans.Single().ToJsonString();

        Assert.DoesNotContain(Password, document, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Records_the_provider_metadata_of_a_step_redacted()
    {
        var redactor = Redactor.ForValue(Password);
        var metadata = new Dictionary<string, JsonElement>
        {
            ["gateway"] = JsonSerializer.SerializeToElement(new { cost = "0.0001", generationId = "gen-" + Password }),
        };
        var model = new ScriptedModel(_ => new ModelResponse { Content = "ok", ProviderMetadata = metadata });
        var recorder = new AiTraceRecorder();

        await AiTraceModel.CompleteAsync(recorder, model, Request(redactor), CancellationToken.None);
        var chat = Chats(SpansOf(recorder.Drain())).Single();
        var gateway = JsonAttribute(chat, "ai.response.providerMetadata")!["gateway"]!;

        Assert.Equal("0.0001", (string?)gateway["cost"]);
        Assert.Equal("gen-[redacted]", (string?)gateway["generationId"]);
    }

    [Fact]
    public async Task Omits_the_provider_metadata_of_a_tool_call_that_has_none()
    {
        var model = new ScriptedModel(_ => ModelResponses.Done("passed", "ok"));
        var recorder = new AiTraceRecorder();

        await AiTraceModel.CompleteAsync(recorder, model, Request(Redactor.None), CancellationToken.None);
        var attributes = AttributesOf(Chats(SpansOf(recorder.Drain())).Single());

        Assert.DoesNotContain("ai.response.providerMetadata", attributes.Keys);
        Assert.DoesNotContain(
            "providerOptions",
            (string)attributes["gen_ai.output.messages"]!,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Attributes_a_generation_a_tool_starts_to_the_step_that_called_it()
    {
        var recorder = new AiTraceRecorder();
        var model = new ScriptedModel(_ => ModelResponses.Done("passed", "ok"));
        var call = new ModelToolCall
        {
            Id = "c1",
            Name = "delegate",
            Arguments = JsonSerializer.SerializeToElement(new { }),
        };

        using (
            var turn = await AiTraceModel.BeginAsync(recorder, model, Request(Redactor.None), CancellationToken.None)
        )
        {
            await turn.ExecuteToolAsync(
                call,
                async () =>
                {
                    await AiTraceModel.CompleteAsync(recorder, model, Request(Redactor.None), CancellationToken.None);
                    return "ok";
                },
                result => result
            );
        }

        var spans = SpansOf(recorder.Drain());

        var inner = spans.Single(span =>
            Name(span).StartsWith("invoke_agent ", StringComparison.Ordinal) && span["parentSpanId"] is not null
        );
        Assert.Equal("execute_tool delegate", Name(ParentOf(spans, inner)));
    }

    [Fact]
    public async Task Ends_a_loop_generation_when_the_loop_throws()
    {
        var recorder = new AiTraceRecorder();
        var model = new ScriptedModel(_ => new ModelResponse
        {
            Content = "ok",
            Usage = new ModelCallUsage { InputTokens = 100, OutputTokens = 20 },
        });

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            using var generation = new AiTraceGeneration(recorder);
            await AiTraceModel.CompleteAsync(
                recorder,
                model,
                Request(Redactor.None),
                CancellationToken.None,
                generation.Key
            );
            throw new InvalidOperationException("loop failed");
        });

        var generation = Assert.Single(SpansOf(recorder.Drain()), span =>
            Name(span).StartsWith("invoke_agent ", StringComparison.Ordinal)
        );
        Assert.Equal(100L, AttributesOf(generation)["gen_ai.usage.input_tokens"]);
    }

    [Fact]
    public async Task Records_a_screenshot_as_a_byte_count()
    {
        var recorder = new AiTraceRecorder();
        var image = new ModelImage(new byte[4096], "image/png", 10, 10);
        var model = new ScriptedModel(_ => ModelResponses.Done("passed", "ok"));

        await AiTraceModel.CompleteAsync(
            recorder,
            model,
            Request(
                Redactor.None,
                new ModelMessage
                {
                    Role = "user",
                    Content = "look",
                    Images = [image],
                }
            ),
            CancellationToken.None
        );
        var input = (string)AttributesOf(Chats(SpansOf(recorder.Drain())).Single())["gen_ai.input.messages"]!;

        Assert.Contains("[binary 4096 bytes omitted]", input, StringComparison.Ordinal);
        Assert.True(input.Length < 1_000);
    }

    [Fact]
    public async Task Keeps_the_attribution_of_tests_that_run_at_the_same_time()
    {
        var recorder = new AiTraceRecorder();
        var model = new ScriptedModel(_ => ModelResponses.Done("passed", "ok"));
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        Task Test(string title) => InScope(Scope with { Test = title }, () => Step("agent.act", title, async () =>
                {
                    await gate.Task;
                    await AiTraceModel.CompleteAsync(recorder, model, Request(Redactor.None), CancellationToken.None);
                }));

        var both = Task.WhenAll(Test("first"), Test("second"));
        gate.SetResult();
        await both;
        var spans = SpansOf(recorder.Drain(all: true));

        Assert.Equal(
            ["agent.act \"first\"", "agent.act \"second\""],
            spans
                .Where(span => Name(span).StartsWith("agent.act", StringComparison.Ordinal))
                .Select(Name)
                .Order(StringComparer.Ordinal)
        );
        foreach (var title in new[] { "first", "second" })
        {
            var step = Named(spans, $"agent.act \"{title}\"");
            Assert.Equal(title, Name(ParentOf(spans, step)));
        }

        Assert.All(Chats(spans), chat =>
            Assert.Equal(AttributesOf(chat)["e2e.step.label"], AttributesOf(chat)["e2e.test.title"])
        );
    }

    private sealed class Answering(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult(
                new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(body) }
            );
    }
}
