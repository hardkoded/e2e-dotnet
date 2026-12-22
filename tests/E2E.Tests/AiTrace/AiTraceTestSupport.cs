// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Internal;

namespace E2E.Tests.AiTrace;

/// <summary>The helpers of upstream's <c>ai-trace.test.ts</c> and <c>ai-trace-media.test.ts</c>, with the SDK values written as plain objects.</summary>
internal static class AiTraceTestSupport
{
    public const string Model = "google/gemini-3-flash";

    public static readonly AiTraceScope Scope = new()
    {
        Test = "todos › adds one",
        TestId = "t1",
        Target = "web",
        Agent = "default",
        Attempt = 0,
    };

    /// <summary>A JSON object, in the order the fields are written.</summary>
    public static Dictionary<string, object?> O(params (string Key, object? Value)[] fields)
    {
        var value = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, field) in fields)
        {
            value[key] = field;
        }

        return value;
    }

    public static List<object?> A(params object?[] items) => [.. items];

    /// <summary>The JSON value as the trace writes it, to compare with a parsed attribute.</summary>
    public static JsonNode? Json(object? value) => JsonNode.Parse(Internal.AiTrace.Stringify(value));

    /// <summary>Every span of a trace document or of a drained snapshot (upstream's <c>spansOf</c>).</summary>
    public static List<JsonObject> SpansOf(AiTraceDocument document) =>
        [
            .. document
                .ResourceSpans.SelectMany(resource => resource!["scopeSpans"]!.AsArray())
                .SelectMany(scope => scope!["spans"]!.AsArray())
                .Select(span => span!.AsObject()),
        ];

    /// <summary>A span's OTLP attributes as a plain object (upstream's <c>attributesOf</c>).</summary>
    public static Dictionary<string, object?> AttributesOf(JsonNode span) =>
        span["attributes"]!
            .AsArray()
            .ToDictionary(
                attribute => (string)attribute!["key"]!,
                object? (attribute) =>
                {
                    var value = attribute!["value"]!.AsObject();
                    if (value.TryGetPropertyValue("stringValue", out var text))
                    {
                        return (string?)text;
                    }

                    if (value.TryGetPropertyValue("intValue", out var whole))
                    {
                        return (long)whole!;
                    }

                    if (value.TryGetPropertyValue("doubleValue", out var fractional))
                    {
                        return (double)fractional!;
                    }

                    if (value.TryGetPropertyValue("boolValue", out var flag))
                    {
                        return (bool)flag!;
                    }

                    return value["arrayValue"]!["values"]!
                        .AsArray()
                        .Select(item => (string?)item!["stringValue"])
                        .ToList();
                },
                StringComparer.Ordinal
            );

    /// <summary>A content attribute, which a span carries as a JSON string, parsed (upstream's <c>jsonAttribute</c>).</summary>
    public static JsonNode? JsonAttribute(JsonNode span, string key) =>
        JsonNode.Parse(
            AttributesOf(span).GetValueOrDefault(key) as string
                ?? throw new InvalidOperationException($"span {span["name"]} has no {key}")
        );

    public static string Name(JsonNode span) => (string)span["name"]!;

    public static List<JsonObject> Chats(IEnumerable<JsonObject> spans) =>
        [.. spans.Where(span => Name(span).StartsWith("chat ", StringComparison.Ordinal))];

    public static JsonObject Named(IEnumerable<JsonObject> spans, string name) =>
        spans.First(span => string.Equals(Name(span), name, StringComparison.Ordinal));

    public static JsonObject ParentOf(IEnumerable<JsonObject> spans, JsonNode span) =>
        spans.First(candidate => (string?)candidate["spanId"] == (string?)span["parentSpanId"]);

    public static JsonNode Status(JsonNode span) => span["status"]!;

    public static bool Same(object? expected, string? actual) =>
        JsonNode.DeepEquals(Json(expected), JsonNode.Parse(actual!));

    public static bool Same(object? expected, JsonNode? actual) => JsonNode.DeepEquals(Json(expected), actual);

    public static Task<int> Step(string api, string label, Func<Task> work, Func<AiTraceVerdict?>? verdict = null) =>
        AiTraceScopes.WithAiTraceStep(
            api,
            label,
            async () =>
            {
                await work();
                return 0;
            },
            verdict
        );

    public static Task<int> InScope(AiTraceScope scope, Func<Task> work, AiTraceVerdict? verdict = null) =>
        AiTraceScopes.WithAiTraceScope(
            scope,
            async () =>
            {
                await work();
                return 0;
            },
            _ => verdict
        );

    /// <summary>One tool call of a scripted turn, with what the tool does when it runs.</summary>
    public sealed record ToolRun(string Name, object? Input, Func<Task<string>> Run, string Id = "c1")
    {
        /// <summary>What the span keeps in place of the text <see cref="Run"/> returns: a tool result that is not text.</summary>
        public object? Returns { get; init; }
    }

    /// <summary>What a driven generation does, in the SDK's terms.</summary>
    public sealed class Turn
    {
        public List<string> Thrown { get; } = [];

        public string CallId { get; init; } = Guid.NewGuid().ToString("n");

        public string? FunctionId { get; init; }

        public object? Key { get; init; }

        public string Text { get; init; } = "done";

        public string? FinishReason { get; init; }

        public Exception? Fail { get; init; }

        public int? StatusCode { get; init; }

        public string? ErrorType { get; init; }

        public IReadOnlyList<ToolRun> Tools { get; init; } = [];

        public IReadOnlyList<object?>? Messages { get; init; }

        public string ModelId { get; init; } = Model;

        public object? Usage { get; init; }

        public object? ProviderMetadata { get; init; } = O(("gateway", O(("cost", "0.0001"))));

        public IReadOnlyList<IReadOnlyDictionary<string, object?>>? Tools_ { get; init; }
    }

    /// <summary>Drives one generation through the recorder the way the SDK does: one model call, its tools, then the end.</summary>
    public static async Task Generate(AiTraceRecorder recorder, Turn? turn = null)
    {
        turn ??= new Turn();
        var callId = turn.CallId;
        var messages = turn.Messages ?? [O(("role", "user"), ("content", "Execute this test step: add a todo"))];
        recorder.OnStart(new AiTraceStartEvent(callId, "ai.generateText", turn.FunctionId, turn.Key));
        recorder.OnStepStart(
            new AiTraceStepStartEvent(callId, 0, "gateway", turn.ModelId, "You are a testing agent.", messages)
        );
        recorder.OnLanguageModelCallStart(
            new AiTraceModelCallStartEvent(
                callId,
                "You are a testing agent.",
                messages,
                turn.Tools_
                    ??
                    [
                        O(
                            ("name", "tap"),
                            ("description", "Tap or click one node."),
                            (
                                "inputSchema",
                                O(
                                    ("type", "object"),
                                    ("properties", O(("target", O(("type", "string"))))),
                                    ("required", A("target"))
                                )
                            )
                        ),
                    ],
                O(("type", "required"))
            )
        );
        if (turn.Fail is not null)
        {
            recorder.OnError(
                new AiTraceErrorEvent(callId, turn.Fail, turn.StatusCode, turn.ErrorType ?? turn.Fail.GetType().Name)
            );
            return;
        }

        recorder.OnLanguageModelCallEnd(new AiTraceModelCallEndEvent(callId, 321));
        var content = new List<object?>();
        if (turn.Tools.Count == 0)
        {
            content.Add(O(("type", "text"), ("text", turn.Text)));
        }

        foreach (var run in turn.Tools)
        {
            content.Add(O(("type", "tool-call"), ("toolCallId", run.Id), ("toolName", run.Name), ("input", run.Input)));
        }

        // The SDK catches what a tool throws and goes on.
        await Task.WhenAll(
            turn.Tools.Select(async run =>
            {
                try
                {
                    await recorder.ExecuteTool(callId, run.Id, run.Name, run.Input, run.Run, result =>
                        run.Returns ?? result
                    );
                }
                catch (InvalidOperationException ex)
                {
                    // Recorded on the tool's span; the turn keeps it for a test to read.
                    turn.Thrown.Add(ex.Message);
                }
            })
        );
        recorder.OnStepEnd(
            new AiTraceStepEndEvent(
                callId,
                0,
                content,
                turn.FinishReason ?? (turn.Tools.Count > 0 ? "tool-calls" : "stop"),
                turn.Usage
                    ?? O(
                        ("inputTokens", 100),
                        ("outputTokens", 20),
                        (
                            "inputTokenDetails",
                            O(("cacheReadTokens", 40), ("cacheWriteTokens", 5), ("noCacheTokens", 55))
                        )
                    ),
                new AiTraceResponse("r1", turn.ModelId, DateTimeOffset.UnixEpoch),
                turn.ProviderMetadata
            )
        );
        recorder.OnEnd(new AiTraceEndEvent(callId));
    }

    public static JsonElement Element(object value) => JsonSerializer.SerializeToElement(value);
}
