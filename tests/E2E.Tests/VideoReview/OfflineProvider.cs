// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Experimental.VideoReview;
using Vercel.AI.OpenAI;

namespace E2E.Tests.VideoReview;

/// <summary>What one upload, review and deletion look like to the offline provider (upstream's <c>fixture</c> options).</summary>
internal sealed record OfflineOptions
{
    public string Id { get; init; } = OfflineProvider.FileId;

    public string? Filename { get; init; }

    public IReadOnlyList<JsonObject>? Output { get; init; }

    /// <summary>A JSON object, or a string sent as it is.</summary>
    public object Answer { get; init; } = OfflineProvider.Defect();

    public bool Deleted { get; init; } = true;

    public string Fail { get; init; } = "";

    public int Status { get; init; } = 503;

    public string? DeleteId { get; init; }

    public string? Incomplete { get; init; }

    public Action? OnUpload { get; init; }

    public Func<Task>? OnDelete { get; init; }

    public Func<CancellationToken, Task>? OnReview { get; init; }

    /// <summary>The request that never answers, and ignores its token.</summary>
    public string? Stuck { get; init; }
}

/// <summary>An OpenAI provider whose HTTP is answered in the test (upstream's <c>createOpenAI({ fetch })</c>).</summary>
internal sealed class OfflineProvider : HttpMessageHandler
{
    public const string FileId = "file-synthetic";
    public const string Model = "gpt-6.3-astra";

    private readonly OfflineOptions _options;
    private readonly ConcurrentQueue<string> _requests = new();
    private readonly ConcurrentQueue<string> _filenames = new();
    private readonly ConcurrentQueue<string> _prompts = new();

    public OfflineProvider(OfflineOptions? options = null)
    {
        _options = options ?? new OfflineOptions();
        Native = new NativeReview
        {
            Provider = OpenAIProvider.Create(
                new OpenAIOptions { ApiKey = "offline-only", BaseUrl = "https://video.invalid/v1" },
                this
            ),
            Model = Model,
            Prompt = "Watch the panel",
            AllowUnredactedUpload = true,
        };
    }

    public NativeReview Native { get; }

    public string Id => _options.Id;

    public IReadOnlyList<string> Requests => [.. _requests];

    public IReadOnlyList<string> Filenames => [.. _filenames];

    public IReadOnlyList<string> Prompts => [.. _prompts];

    public static IReadOnlyList<string> Sequence =>
        ["POST /v1/files", "POST /v1/responses", "DELETE /v1/files/" + FileId];

    public static JsonObject Defect() => Answer("defect", 40, 120, "The right panel vanishes.");

    public static JsonObject Answer(string outcome, long? fromMs, long? toMs, string evidence) =>
        new()
        {
            ["outcome"] = outcome,
            ["fromMs"] = fromMs,
            ["toMs"] = toMs,
            ["evidence"] = evidence,
        };

    public static JsonObject Read(string id = "read", string callId = "reader", string fileId = FileId) =>
        new()
        {
            ["id"] = id,
            ["type"] = "video_read_call",
            ["execution"] = "server",
            ["status"] = "completed",
            ["call_id"] = callId,
            ["file_id"] = fileId,
            ["start_seconds"] = 0,
            ["end_seconds"] = 0.2,
            ["modalities"] = new JsonArray("frames"),
            ["frames"] = new JsonObject { ["fps"] = 25 },
        };

    public static IReadOnlyList<JsonObject> Frames() =>
        [
            .. Enumerable
                .Range(0, 5)
                .Select(i => new JsonObject
                {
                    ["timestamp_seconds"] = i / 25.0,
                    ["image_url"] = "data:image/jpeg;base64,/9j/2Q==",
                }),
        ];

    public static JsonObject Images(
        IEnumerable<JsonObject>? frames = null,
        string id = "result",
        string callId = "reader"
    ) =>
        new()
        {
            ["id"] = id,
            ["type"] = "video_read_call_output",
            ["call_id"] = callId,
            ["execution"] = "server",
            ["status"] = "completed",
            ["output"] = new JsonObject { ["frames"] = new JsonArray([.. frames ?? Frames()]) },
        };

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        var path = request.RequestUri!.AbsolutePath;
        _requests.Enqueue($"{request.Method} {path}");
        if (
            _options.Stuck
            == $"{request.Method} {(path.StartsWith("/v1/files/", StringComparison.Ordinal) ? "/v1/files/" : path)}"
        )
        {
            await new TaskCompletionSource().Task;
        }

        if (path == "/v1/files")
        {
            var form = Assert.IsType<MultipartFormDataContent>(request.Content);
            var parts = form.ToDictionary(part => part.Headers.ContentDisposition!.Name!.Trim('"'));
            Assert.Equal("3600", await parts["expires_after[seconds]"].ReadAsStringAsync(cancellationToken));
            Assert.Equal("user_data", await parts["purpose"].ReadAsStringAsync(cancellationToken));
            _filenames.Enqueue(parts["file"].Headers.ContentDisposition!.FileName!.Trim('"'));
            Assert.Equal("video/mp4", parts["file"].Headers.ContentType!.MediaType);
            _options.OnUpload?.Invoke();
            if (path == _options.Fail)
            {
                return _options.Status switch
                {
                    503 => throw new HttpRequestException("private upload detail"),
                    200 => Text("{\"id\":\"file-", HttpStatusCode.OK),
                    var status => Failure("private upload detail", status),
                };
            }

            return Json(
                new JsonObject
                {
                    ["id"] = _options.Id,
                    ["filename"] = _options.Filename,
                    ["object"] = "file",
                    ["bytes"] = 12,
                    ["purpose"] = "user_data",
                }
            );
        }

        if (path == _options.Fail)
        {
            return Failure("private error detail", _options.Status);
        }

        if (path == "/v1/files/" + _options.Id)
        {
            if (_options.OnDelete is { } onDelete)
            {
                await onDelete();
            }

            return Json(
                new JsonObject
                {
                    ["id"] = _options.DeleteId ?? _options.Id,
                    ["object"] = "file",
                    ["deleted"] = _options.Deleted,
                }
            );
        }

        using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
        var sent = body.RootElement;
        var content = sent.GetProperty("input")[0].GetProperty("content");
        var prompt = content[1].GetProperty("text").GetString()!;
        _prompts.Enqueue(prompt);
        if (_options.OnReview is { } onReview)
        {
            await onReview(cancellationToken);
        }

        Assert.Equal(Model, sent.GetProperty("model").GetString());
        Assert.False(sent.GetProperty("store").GetBoolean());
        var tool = Assert.Single(sent.GetProperty("tools").EnumerateArray());
        Assert.Equal("video_read", tool.GetProperty("type").GetString());
        Assert.Equal("server", tool.GetProperty("execution").GetString());
        var format = sent.GetProperty("text").GetProperty("format");
        Assert.Equal("json_schema", format.GetProperty("type").GetString());
        Assert.Equal(
            ["outcome", "fromMs", "toMs", "evidence"],
            format.GetProperty("schema").GetProperty("required").EnumerateArray().Select(each => each.GetString())
        );
        Assert.Equal("input_video_reference", content[0].GetProperty("type").GetString());
        Assert.Equal("server", content[0].GetProperty("execution").GetString());
        Assert.Equal(_options.Id, content[0].GetProperty("file_id").GetString());
        Assert.Matches("reference on the left.*candidate on the right.*Watch the panel", prompt);
        Assert.Contains(
            "Do not crop. Use the original dimensions or, for wider videos, a width of 960 pixels with the same aspect ratio. Omit compression or set it to 0.05.",
            prompt,
            StringComparison.Ordinal
        );

        var output = new JsonArray([
            .. (_options.Output ?? [Read(fileId: _options.Id), Images()]).Select(item => item.DeepClone()),
        ]);
        output.Add(
            (JsonNode)
                new JsonObject
                {
                    ["id"] = "answer",
                    ["type"] = "message",
                    ["role"] = "assistant",
                    ["status"] = "completed",
                    ["content"] = new JsonArray(
                        new JsonObject
                        {
                            ["type"] = "output_text",
                            ["annotations"] = new JsonArray(),
                            ["text"] = _options.Answer as string ?? ((JsonNode)_options.Answer).ToJsonString(),
                        }
                    ),
                }
        );
        return Json(
            new JsonObject
            {
                ["id"] = "resp",
                ["status"] = _options.Incomplete is null ? "completed" : "incomplete",
                ["object"] = "response",
                ["model"] = Model,
                ["created_at"] = 1,
                ["incomplete_details"] = _options.Incomplete is null
                    ? null
                    : new JsonObject { ["reason"] = _options.Incomplete },
                ["usage"] = new JsonObject
                {
                    ["input_tokens"] = 5,
                    ["output_tokens"] = 5,
                    ["total_tokens"] = 10,
                },
                ["output"] = output,
            }
        );
    }

    private static HttpResponseMessage Failure(string message, int status) =>
        Text(
            new JsonObject { ["error"] = new JsonObject { ["message"] = message } }.ToJsonString(),
            (HttpStatusCode)status
        );

    private static HttpResponseMessage Json(JsonObject body) => Text(body.ToJsonString(), HttpStatusCode.OK);

    private static HttpResponseMessage Text(string body, HttpStatusCode status) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}
