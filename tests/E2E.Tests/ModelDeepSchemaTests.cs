// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Internal;

namespace E2E.Tests;

/// <summary>
/// .NET-only: a schema the mask walk reads (up to <c>ToolDefinitions.MaxDepth</c> levels, issue #3096) must reach
/// every model adapter and its request serializer, where <c>System.Text.Json</c> would otherwise stop at 64 levels
/// and fail the step with a <see cref="JsonException"/> before any request. Upstream hands the schema object to the
/// AI SDK, whose JSON has no such limit, so there is no upstream <c>it</c> to port.
/// </summary>
public sealed class ModelDeepSchemaTests
{
    private const int Levels = 250;

    // 250 properties levels are 501 JSON levels: past the default 64, inside the walk's 512.
    private static JsonElement DeepSchema()
    {
        JsonNode schema = new JsonObject { ["type"] = "string", ["description"] = "deep leaf" };
        for (var level = 0; level < Levels; level++)
        {
            schema = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject { ["inner"] = schema },
            };
        }

        return JsonSerializer.SerializeToElement(schema, new JsonSerializerOptions { MaxDepth = 600 });
    }

    private static int Count(string text, string part)
    {
        var count = 0;
        var at = 0;
        while (text.IndexOf(part, at, StringComparison.Ordinal) is var found && found >= 0)
        {
            count++;
            at = found + part.Length;
        }

        return count;
    }

    private static ModelRequest Request() =>
        new()
        {
            System = "rules",
            Messages = [new ModelMessage { Role = "user", Content = "judge" }],
            Tools =
            [
                new ModelTool
                {
                    Name = "inspect",
                    Description = "look",
                    Parameters = DeepSchema(),
                },
            ],
            Schema = DeepSchema(),
            SchemaName = "deep",
        };

    private static async Task<string> Sent(JsonObject body) => await ModelHttp.Json(body).ReadAsStringAsync();

    // Each body carries the deep schema twice: once as a tool's input schema, once as the response schema.
    private static void AssertDeep(string text)
    {
        Assert.Equal(2 * Levels, Count(text, "\"inner\":{"));
        Assert.Equal(2, Count(text, "\"description\":\"deep leaf\""));
    }

    [Fact]
    public async Task Every_adapter_builds_and_writes_a_deep_tool_and_response_schema()
    {
        using var chat = new OpenAiCompatibleModel(new OpenAiCompatibleModelOptions { Model = "m", ApiKey = "k" });
        using var responses = new OpenAiResponsesModel(new OpenAiResponsesModelOptions { Model = "m", ApiKey = "k" });
        using var anthropic = new AnthropicModel(new AnthropicModelOptions { Model = "m", ApiKey = "k" });
        using var google = new GoogleModel(new GoogleModelOptions { Model = "m", ApiKey = "k" });
        using var bedrock = new BedrockModel(
            new BedrockModelOptions
            {
                Model = "m",
                Region = "us-east-1",
                ApiKey = "k",
            }
        );

        AssertDeep(await Sent(chat.BuildBody(Request())));
        AssertDeep(await Sent(responses.BuildBody(Request())));
        AssertDeep(await Sent(anthropic.BuildBody(Request())));
        AssertDeep(await Sent(google.BuildBody(Request())));
        AssertDeep(await Sent(bedrock.BuildBody(Request())));
    }

    [Fact]
    public async Task Bedrock_writes_the_signed_body_with_the_deep_schemas()
    {
        var handler = new RecordingHandler("""{ "output": { "message": { "content": [{ "text": "ok" }] } } }""");
        using var http = new HttpClient(handler);
        using var model = new BedrockModel(
            new BedrockModelOptions
            {
                Model = "us.anthropic.claude-test-v1:0",
                Region = "eu-west-1",
                ApiKey = "bedrock-key",
            },
            http
        );

        await model.CompleteAsync(Request(), CancellationToken.None);

        AssertDeep(handler.Requests.Single().Body);
    }
}
