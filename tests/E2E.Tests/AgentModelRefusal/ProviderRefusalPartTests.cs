// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;

namespace E2E.Tests.AgentModelRefusal;

/// <summary>
/// .NET-only: the port's own providers read what the AI SDK's providers read for upstream. Each test is named after the
/// AI SDK <c>it</c> it follows.
/// </summary>
public sealed class ProviderRefusalPartTests
{
    private const string Sorry = "I'm sorry, I can't assist with that.";

    [Fact]
    public async Task Surfaces_a_refusal_content_part_as_text_and_maps_the_finish_reason_to_content_filter()
    {
        var response = await ResponsesAsync(ResponsesBody(Message(Refusal(Sorry))));

        Assert.Equal(Sorry, response.Content);
        Assert.Equal(ModelResponse.ContentFilter, response.FinishReason);
        Assert.Null(response.RawFinishReason);
    }

    [Fact]
    public async Task Surfaces_output_text_and_refusal_parts_from_the_same_message()
    {
        var response = await ResponsesAsync(
            ResponsesBody(
                Message(
                    new { type = "output_text", text = "Here is what I can share." },
                    Refusal("I can't share the rest.")
                )
            )
        );

        Assert.Equal("Here is what I can share.I can't share the rest.", response.Content);
        Assert.Equal(ModelResponse.ContentFilter, response.FinishReason);
    }

    [Fact]
    public async Task Prefers_tool_calls_over_content_filter_when_a_refusal_is_accompanied_by_a_function_call()
    {
        var response = await ResponsesAsync(
            ResponsesBody(
                Message(Refusal("I can't do that, but I can check the weather.")),
                new
                {
                    type = "function_call",
                    call_id = "call_1",
                    name = "weather",
                    arguments = """{"location":"Paris"}""",
                }
            )
        );

        Assert.Single(response.ToolCalls);
        Assert.Equal("tool-calls", response.FinishReason);
    }

    // A streamed answer folds into the completed body; when that has no output, the refusal comes from the finished items.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Streams_refusal_content_parts_as_text_and_maps_the_finish_reason_to_content_filter(
        bool completedCarriesOutput
    )
    {
        var item = Message(Refusal(Sorry));
        var stream = Events(
            new
            {
                type = "response.refusal.delta",
                output_index = 0,
                delta = Sorry,
            },
            new
            {
                type = "response.refusal.done",
                output_index = 0,
                refusal = Sorry,
            },
            new
            {
                type = "response.output_item.done",
                output_index = 0,
                item,
            },
            new
            {
                type = "response.completed",
                response = new { output = completedCarriesOutput ? new[] { item } : [] },
            }
        );

        var response = await ResponsesAsync(stream, "text/event-stream");

        Assert.Equal(Sorry, response.Content);
        Assert.Equal(ModelResponse.ContentFilter, response.FinishReason);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task Extracts_a_refusal_as_text_content(string? content)
    {
        var response = await ChatAsync(ChatBody(new { content, refusal = Sorry }, "stop"));

        Assert.Equal(Sorry, response.Content);
        Assert.Equal(ModelResponse.ContentFilter, response.FinishReason);
        Assert.Equal("stop", response.RawFinishReason);
    }

    [Fact]
    public async Task Extracts_content_and_refusal_as_text_content()
    {
        var response = await ChatAsync(
            ChatBody(new { content = "Here is the first part. ", refusal = "I cannot continue with the rest." }, "stop")
        );

        Assert.Equal("Here is the first part. I cannot continue with the rest.", response.Content);
        Assert.Equal(ModelResponse.ContentFilter, response.FinishReason);
    }

    [Fact]
    public async Task Keeps_the_tool_call_finish_reason_when_a_refusal_is_present()
    {
        var call = new
        {
            id = "call-1",
            type = "function",
            function = new { name = "test-tool", arguments = """{"value":"Spark"}""" },
        };

        var response = await ChatAsync(
            ChatBody(
                new
                {
                    content = "",
                    refusal = "Let me look that up.",
                    tool_calls = new[] { call },
                },
                "tool_calls"
            )
        );

        Assert.Equal("Let me look that up.", response.Content);
        Assert.Single(response.ToolCalls);
        Assert.Equal("tool-calls", response.FinishReason);
    }

    // Some OpenAI-compatible servers send `false` instead of null.
    [Theory]
    [InlineData("false")]
    [InlineData("\"\"")]
    public async Task Ignores_a_non_string_refusal_instead_of_failing_the_response(string refusal)
    {
        var response = await ChatAsync(
            $$"""{ "choices": [{ "message": { "content": "Hello there.", "refusal": {{refusal}} }, "finish_reason": "stop" }] }"""
        );

        Assert.Equal("Hello there.", response.Content);
        Assert.Equal("stop", response.FinishReason);
    }

    private static object Refusal(string refusal) => new { type = "refusal", refusal };

    private static object Message(params object[] content) =>
        new
        {
            type = "message",
            role = "assistant",
            content,
        };

    private static string ResponsesBody(params object[] output) => JsonSerializer.Serialize(new { output });

    private static string ChatBody(object message, string finishReason) =>
        JsonSerializer.Serialize(new { choices = new[] { new { message, finish_reason = finishReason } } });

    private static string Events(params object[] events) =>
        string.Concat(events.Select(data => "data: " + JsonSerializer.Serialize(data) + "\n\n"));

    private static async Task<ModelResponse> ResponsesAsync(string body, string contentType = "application/json")
    {
        using var http = new HttpClient(RecordingHandler.WithContentType(body, contentType));
        using var model = new OpenAiResponsesModel(new OpenAiResponsesModelOptions { Model = "m", ApiKey = "k" }, http);
        return await model.CompleteAsync(ModelProviderTests.Conversation(), CancellationToken.None);
    }

    private static async Task<ModelResponse> ChatAsync(string body)
    {
        using var http = new HttpClient(new RecordingHandler(body));
        using var model = new OpenAiCompatibleModel(
            new OpenAiCompatibleModelOptions { Model = "m", ApiKey = "k" },
            http
        );
        return await model.CompleteAsync(ModelProviderTests.Conversation(), CancellationToken.None);
    }
}
