// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Amazon.Runtime;
using E2E.Internal;

namespace E2E;

/// <summary>
/// Amazon Bedrock Converse API client. It signs with AWS Signature Version 4 from the standard AWS environment
/// variables or, with none set, from the AWS credential chain (shared profile, SSO, container and instance roles), as the AI SDK's
/// <c>amazon-bedrock</c> provider does, or sends a Bedrock API key (<c>AWS_BEARER_TOKEN_BEDROCK</c>) as a bearer token when one is set.
/// </summary>
public sealed class BedrockModel : IAgentModel, IDisposable
{
    private readonly BedrockModelOptions _options;
    private readonly HttpClient _http;
    private readonly bool _ownsClient;

    /// <summary>.NET-only: the clock a signature reads, so a test can show each retry is signed again.</summary>
    internal TimeProvider Clock { get; init; } = TimeProvider.System;

    public BedrockModel(BedrockModelOptions options, HttpClient? httpClient = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.Model);
        _options = options;
        _http = httpClient ?? new HttpClient { Timeout = ModelHttp.Timeout };
        _ownsClient = httpClient is null;
    }

    public string Name => _options.Model;

    public async Task<ModelResponse> CompleteAsync(ModelRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var region = _options.ResolveRegion();
        var baseUrl = _options.BaseUrl ?? "https://bedrock-runtime." + region + ".amazonaws.com";
        var url = new Uri(baseUrl.TrimEnd('/') + "/model/" + Uri.EscapeDataString(_options.Model) + "/converse");
        var built = BuildBody(request);
        var payload = ModelHttp.Text(built);
        using var message = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(payload, Encoding.UTF8),
        };

        // Signed as is: no charset parameter.
        message.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");

        Action<HttpRequestMessage>? sign = null;
        var bearer = _options.ResolveApiKey();
        if (bearer is not null)
        {
            message.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", bearer);
        }
        else
        {
            var credentials = _options.ResolveCredentials();
            if (credentials is not null)
            {
                // Signed per attempt: a retry after a long wait must not carry the first attempt's x-amz-date.
                // The credentials are read again too, so a rotated session token is picked up, as the AI SDK resolves them inside each fetch.
                sign = attempt =>
                    SigV4.Sign(
                        attempt,
                        payload,
                        _options.ResolveCredentials() ?? credentials,
                        region,
                        "bedrock",
                        Clock.GetUtcNow()
                    );
            }
            else
            {
                var chain = await ResolveChainAsync(request.Redactor, cancellationToken).ConfigureAwait(false);

                // The chain caches its credentials and refreshes them before they expire, so each attempt asks it again.
                sign = attempt =>
                    SigV4.Sign(attempt, payload, AwsCredentialChain.Read(chain), region, "bedrock", Clock.GetUtcNow());
            }
        }

        var body = await ModelHttp
            .SendAsync(_http, message, request.Redactor, cancellationToken, sign, request.MaxRetries)
            .ConfigureAwait(false);
        var response = ModelHttp.Parse(body, Parse);
        if (ModelHttp.DowngradesToolChoice(request, Thinks(built)))
        {
            response = ModelHttp.WithToolChoiceDowngrade(response, request.ToolChoice!);
        }

        return request.Schema is null ? response : ModelHttp.StructuredAnswer(response);
    }

    // The first read is async so a slow instance-role lookup honors the caller's cancel; later reads hit the chain's cache.
    private async Task<AWSCredentials> ResolveChainAsync(Redactor redactor, CancellationToken cancellationToken)
    {
        try
        {
            // Discovery can probe the instance metadata endpoint synchronously, so it runs off the caller's thread and the wait honors the cancel.
            var chain = await Task.Run(_options.CredentialChain, CancellationToken.None)
                .WaitAsync(cancellationToken)
                .ConfigureAwait(false);
            await chain.GetCredentialsAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
            return chain;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            throw new AgentException(
                "MODEL_PROVIDER_FAILED",
                "Amazon Bedrock found no AWS credentials. Set AWS_ACCESS_KEY_ID and AWS_SECRET_ACCESS_KEY, sign in with an AWS profile or SSO, "
                    + "run on an AWS role, or set a Bedrock API key in "
                    + _options.ApiKeyEnv
                    + ". "
                    + redactor.Redact(error.Message),
                blocked: true
            );
        }
    }

    public void Dispose()
    {
        if (_ownsClient)
        {
            _http.Dispose();
        }
    }

    private static bool Thinks(JsonObject payload) =>
        ModelHttp.Thinks(payload["additionalModelRequestFields"]?["thinking"]);

    // The AI SDK's mapping for Converse: required is any, a named tool is a tool choice with its name.
    private static JsonObject ToolChoice(ModelToolChoice choice) =>
        choice switch
        {
            { Type: "required" } => new JsonObject { ["any"] = new JsonObject() },
            { Type: "tool" } => new JsonObject { ["tool"] = new JsonObject { ["name"] = choice.ToolName } },
            _ => new JsonObject { ["auto"] = new JsonObject() },
        };

    internal JsonObject BuildBody(ModelRequest request)
    {
        var messages = new JsonArray();
        foreach (var message in request.Messages)
        {
            if (message.ToolCalls is { Count: > 0 })
            {
                var content = Reasoning(message);
                if (!string.IsNullOrEmpty(message.Content))
                {
                    content.Add(new JsonObject { ["text"] = message.Content });
                }

                foreach (var call in message.ToolCalls)
                {
                    content.Add(
                        new JsonObject
                        {
                            ["toolUse"] = new JsonObject
                            {
                                ["toolUseId"] = call.Id,
                                ["name"] = call.Name,
                                ["input"] = ModelHttp.ArgumentsObject(call.Arguments),
                            },
                        }
                    );
                }

                Append(messages, "assistant", content);
            }
            else if (string.Equals(message.Role, "tool", StringComparison.Ordinal))
            {
                Append(
                    messages,
                    "user",
                    new JsonArray
                    {
                        new JsonObject
                        {
                            ["toolResult"] = new JsonObject
                            {
                                ["toolUseId"] = message.ToolCallId,
                                ["content"] = new JsonArray
                                {
                                    new JsonObject
                                    {
                                        ["text"] = string.IsNullOrEmpty(message.Content) ? "(empty)" : message.Content,
                                    },
                                },
                            },
                        },
                    }
                );
            }
            else
            {
                var role = string.Equals(message.Role, "assistant", StringComparison.Ordinal) ? "assistant" : "user";
                var content = Reasoning(message);
                content.Add(
                    new JsonObject { ["text"] = string.IsNullOrEmpty(message.Content) ? "(empty)" : message.Content }
                );
                foreach (var image in ModelHttp.UserImages(message))
                {
                    content.Add(
                        new JsonObject
                        {
                            ["image"] = new JsonObject
                            {
                                ["format"] = ModelHttp.ImageFormat(image),
                                ["source"] = new JsonObject { ["bytes"] = Convert.ToBase64String(image.Data) },
                            },
                        }
                    );
                }

                Append(messages, role, content);
            }
        }

        var tools = new JsonArray();
        foreach (var tool in request.Tools)
        {
            tools.Add(
                new JsonObject
                {
                    ["toolSpec"] = new JsonObject
                    {
                        ["name"] = tool.Name,
                        ["description"] = tool.Description,
                        ["inputSchema"] = new JsonObject { ["json"] = ModelHttp.Node(tool.Parameters) },
                    },
                }
            );
        }

        // A structured answer is the input of one tool the model is made to call.
        if (request.Schema is { } schema)
        {
            tools.Add(
                new JsonObject
                {
                    ["toolSpec"] = new JsonObject
                    {
                        ["name"] = ModelHttp.JsonToolName,
                        ["description"] = ModelHttp.JsonToolDescription(request),
                        ["inputSchema"] = new JsonObject { ["json"] = ModelHttp.Node(schema) },
                    },
                }
            );
        }

        var payload = new JsonObject
        {
            ["system"] = new JsonArray { new JsonObject { ["text"] = request.System } },
            ["messages"] = messages,
            ["inferenceConfig"] = new JsonObject { ["maxTokens"] = _options.MaxTokens },
        };

        if (tools.Count > 0)
        {
            payload["toolConfig"] = new JsonObject { ["tools"] = tools };
            if (request.ToolChoice is { } choice)
            {
                payload["toolConfig"]!["toolChoice"] = ToolChoice(choice);
            }
        }

        ModelHttp.MergeProviderOptions(payload, request, _options.Provider, "messages", "system", "toolConfig");

        // Forcing a tool is refused while the model thinks, so the request asks for auto and the response says so (see CompleteAsync).
        if (ModelHttp.DowngradesToolChoice(request, Thinks(payload)))
        {
            payload["toolConfig"]!["toolChoice"] = ToolChoice(ModelToolChoice.Auto);
        }

        // Forcing a tool is refused while the model thinks, so a request that thinks only offers the tool.
        if (request.Schema is not null && payload["additionalModelRequestFields"]?["thinking"] is null)
        {
            payload["toolConfig"]!["toolChoice"] = new JsonObject
            {
                ["tool"] = new JsonObject { ["name"] = ModelHttp.JsonToolName },
            };
        }

        return payload;
    }

    // The reasoning blocks of an earlier turn go back as they came, signature and redacted data included, ahead of its text and tool calls.
    private static JsonArray Reasoning(ModelMessage message)
    {
        var blocks = new JsonArray();
        if (string.Equals(message.Role, "assistant", StringComparison.Ordinal))
        {
            foreach (var item in message.ReasoningItems ?? [])
            {
                blocks.Add(new JsonObject { ["reasoningContent"] = JsonNode.Parse(item.GetRawText()) });
            }
        }

        return blocks;
    }

    private static void Append(JsonArray messages, string role, JsonArray content)
    {
        if (
            messages.Count > 0
            && messages[^1]?["role"]?.GetValue<string>() == role
            && messages[^1]?["content"] is JsonArray previous
        )
        {
            foreach (var part in content.ToArray())
            {
                content.Remove(part);
                previous.Add(part);
            }

            return;
        }

        messages.Add(new JsonObject { ["role"] = role, ["content"] = content });
    }

    internal static ModelResponse Parse(JsonElement root)
    {
        var text = new List<string>();
        var calls = new List<ModelToolCall>();
        var reasoning = new List<JsonElement>();
        var reasoningText = new List<string>();
        foreach (var block in root.GetProperty("output").GetProperty("message").GetProperty("content").EnumerateArray())
        {
            if (
                block.TryGetProperty("reasoningContent", out var thinking)
                && thinking.ValueKind == JsonValueKind.Object
            )
            {
                reasoning.Add(thinking.Clone());
                if (
                    thinking.TryGetProperty("reasoningText", out var shown)
                    && ModelHttp.OptionalString(shown, "text") is { } thought
                )
                {
                    reasoningText.Add(thought);
                }
            }
            else if (block.TryGetProperty("text", out var value))
            {
                text.Add(value.GetString() ?? "");
            }
            else if (block.TryGetProperty("toolUse", out var use))
            {
                calls.Add(
                    new ModelToolCall
                    {
                        Id = use.GetProperty("toolUseId").GetString() ?? ModelHttp.FallbackCallId(),
                        Name = use.GetProperty("name").GetString() ?? "",
                        Arguments =
                            use.TryGetProperty("input", out var input) && input.ValueKind == JsonValueKind.Object
                                ? input.Clone()
                                : ModelHttp.Arguments(null),
                    }
                );
            }
        }

        ModelCallUsage? usage = null;
        if (root.TryGetProperty("usage", out var usageElement) && usageElement.ValueKind == JsonValueKind.Object)
        {
            usage = new ModelCallUsage
            {
                InputTokens =
                    ModelHttp.Int(usageElement, "inputTokens")
                    + ModelHttp.Int(usageElement, "cacheReadInputTokens")
                    + ModelHttp.Int(usageElement, "cacheWriteInputTokens"),
                OutputTokens = ModelHttp.Int(usageElement, "outputTokens"),
                CacheReadTokens = ModelHttp.OptionalInt(usageElement, "cacheReadInputTokens"),
                CacheWriteTokens = ModelHttp.OptionalInt(usageElement, "cacheWriteInputTokens"),
            };
        }

        var stop = ModelHttp.OptionalString(root, "stopReason");
        return new ModelResponse
        {
            Content = text.Count == 0 ? null : string.Concat(text),
            ToolCalls = calls,
            Usage = usage,
            ReasoningItems = reasoning,
            ReasoningText = ModelHttp.ReasoningText(reasoningText),
            FinishReason = MapAmazonBedrockFinishReason(stop),
            RawFinishReason = stop,
        };
    }

    // The AI SDK's mapAmazonBedrockFinishReason. ModelHttp.StructuredAnswer reads a tool_use of the forced json tool as a stop.
    private static string MapAmazonBedrockFinishReason(string? finishReason) =>
        finishReason switch
        {
            "stop_sequence" or "end_turn" => "stop",
            "max_tokens" => "length",
            "content_filtered" or "guardrail_intervened" => ModelResponse.ContentFilter,
            "schema_enforcement_failed" => ModelResponse.ErrorFinish,
            "tool_use" => "tool-calls",
            _ => "other",
        };
}

public sealed class BedrockModelOptions
{
    /// <summary>A Bedrock model id or inference profile, such as <c>us.anthropic.claude-sonnet-4-5-20250929-v1:0</c>.</summary>
    public required string Model { get; init; }

    /// <summary>The AWS region. Unset, it is <c>AWS_REGION</c>, then <c>AWS_DEFAULT_REGION</c>, then <c>us-east-1</c>.</summary>
    public string? Region { get; init; }

    /// <summary>The runtime endpoint. Unset, it is <c>https://bedrock-runtime.{region}.amazonaws.com</c>.</summary>
    public string? BaseUrl { get; init; }

    /// <summary>The key this client reads in <see cref="ModelRequest.ProviderOptions"/>. Its fields are added to the body as given.</summary>
    public string Provider { get; init; } = "bedrock";

    /// <summary>A Bedrock API key, sent as a bearer token instead of signing.</summary>
    public string? ApiKey { get; init; }

    /// <summary>Environment variable read when <see cref="ApiKey"/> is empty. Defaults to <c>AWS_BEARER_TOKEN_BEDROCK</c>.</summary>
    public string ApiKeyEnv { get; init; } = "AWS_BEARER_TOKEN_BEDROCK";

    /// <summary>
    /// Signing credentials. Unset, they come from <c>AWS_ACCESS_KEY_ID</c>, <c>AWS_SECRET_ACCESS_KEY</c>, and <c>AWS_SESSION_TOKEN</c>
    /// and, with those unset too, from the AWS credential chain (<c>AWS_PROFILE</c> or the default profile, SSO, container and instance roles).
    /// </summary>
    public AwsCredentials? Credentials { get; init; }

    /// <summary>.NET-only: the credential chain a request falls back to, so a test can stand in for the machine's AWS profile. Unset, it is the AWS SDK's own chain.</summary>
    internal Func<AWSCredentials> CredentialChain { get; init; } = AwsCredentialChain.Default;

    public int MaxTokens { get; init; } = 8192;

    public string? ResolveApiKey()
    {
        return string.IsNullOrWhiteSpace(ApiKey) ? ModelHttp.Environment(ApiKeyEnv) : ApiKey;
    }

    public string ResolveRegion()
    {
        return Region
            ?? ModelHttp.Environment("AWS_REGION")
            ?? ModelHttp.Environment("AWS_DEFAULT_REGION")
            ?? "us-east-1";
    }

    public AwsCredentials? ResolveCredentials()
    {
        if (Credentials is not null)
        {
            return Credentials;
        }

        var accessKey = ModelHttp.Environment("AWS_ACCESS_KEY_ID");
        var secretKey = ModelHttp.Environment("AWS_SECRET_ACCESS_KEY");
        return accessKey is null || secretKey is null
            ? null
            : new AwsCredentials(accessKey, secretKey, ModelHttp.Environment("AWS_SESSION_TOKEN"));
    }
}

/// <summary>AWS access key credentials for Signature Version 4.</summary>
public sealed record AwsCredentials(string AccessKeyId, string SecretAccessKey, string? SessionToken = null);

/// <summary>.NET-only: the AWS SDK for .NET's credential chain, which the AI SDK's amazon-bedrock provider has as the AWS SDK for JavaScript's node provider chain.</summary>
internal static class AwsCredentialChain
{
    /// <summary>Environment, shared profile, SSO, container, and instance credentials, in the AWS SDK's own order.</summary>
    public static AWSCredentials Default() =>
        Amazon.Runtime.Credentials.DefaultAWSCredentialsIdentityResolver.GetCredentials(null);

    public static AwsCredentials Read(AWSCredentials chain)
    {
        var credentials = chain.GetCredentials();
        return new AwsCredentials(
            credentials.AccessKey,
            credentials.SecretKey,
            string.IsNullOrEmpty(credentials.Token) ? null : credentials.Token
        );
    }
}

/// <summary>AWS Signature Version 4 for one JSON request.</summary>
internal static class SigV4
{
    public static void Sign(
        HttpRequestMessage message,
        string payload,
        AwsCredentials credentials,
        string region,
        string service,
        DateTimeOffset now
    )
    {
        var uri = message.RequestUri!;
        var amzDate = now.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        var date = amzDate[..8];
        var payloadHash = Hex(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
        var host = uri.IsDefaultPort ? uri.Host : uri.Host + ":" + uri.Port.ToString(CultureInfo.InvariantCulture);

        var headers = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["host"] = host,
            ["x-amz-date"] = amzDate,
            ["x-amz-content-sha256"] = payloadHash,
            ["content-type"] = "application/json",
        };
        if (credentials.SessionToken is not null)
        {
            headers["x-amz-security-token"] = credentials.SessionToken;
        }

        var signedHeaders = string.Join(';', headers.Keys);
        var canonical = string.Join(
            '\n',
            "POST",
            CanonicalPath(uri.AbsolutePath),
            CanonicalQuery(uri.Query),
            string.Concat(headers.Select(pair => pair.Key + ":" + pair.Value.Trim() + "\n")),
            signedHeaders,
            payloadHash
        );
        var scope = date + "/" + region + "/" + service + "/aws4_request";
        var toSign = string.Join(
            '\n',
            "AWS4-HMAC-SHA256",
            amzDate,
            scope,
            Hex(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)))
        );

        var signature = Signature(credentials.SecretAccessKey, date, region, service, toSign);

        message.Headers.TryAddWithoutValidation("x-amz-date", amzDate);
        message.Headers.TryAddWithoutValidation("x-amz-content-sha256", payloadHash);
        if (credentials.SessionToken is not null)
        {
            message.Headers.TryAddWithoutValidation("x-amz-security-token", credentials.SessionToken);
        }

        message.Headers.TryAddWithoutValidation(
            "Authorization",
            "AWS4-HMAC-SHA256 Credential="
                + credentials.AccessKeyId
                + "/"
                + scope
                + ", SignedHeaders="
                + signedHeaders
                + ", Signature="
                + signature
        );
    }

    /// <summary>The signature of <paramref name="toSign"/> with the key derived for the date, region, and service.</summary>
    internal static string Signature(string secretAccessKey, string date, string region, string service, string toSign)
    {
        var key = Hmac(Encoding.UTF8.GetBytes("AWS4" + secretAccessKey), date);
        key = Hmac(key, region);
        key = Hmac(key, service);
        key = Hmac(key, "aws4_request");
        return Hex(Hmac(key, toSign));
    }

    internal static string Hash(string text) => Hex(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    /// <summary>Every service but S3 encodes each path segment once more for the canonical request.</summary>
    internal static string CanonicalPath(string path)
    {
        return string.Join('/', path.Split('/').Select(segment => Encode(segment)));
    }

    private static string CanonicalQuery(string query)
    {
        if (string.IsNullOrEmpty(query) || query == "?")
        {
            return "";
        }

        return string.Join(
            '&',
            query
                .TrimStart('?')
                .Split('&')
                .Select(pair => pair.Split('=', 2))
                .Select(parts =>
                    (
                        Key: Encode(Uri.UnescapeDataString(parts[0])),
                        Value: parts.Length > 1 ? Encode(Uri.UnescapeDataString(parts[1])) : ""
                    )
                )
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .ThenBy(pair => pair.Value, StringComparer.Ordinal)
                .Select(pair => pair.Key + "=" + pair.Value)
        );
    }

    /// <summary>RFC 3986 encoding: everything but unreserved characters.</summary>
    private static string Encode(string value)
    {
        var builder = new StringBuilder();
        foreach (var b in Encoding.UTF8.GetBytes(value))
        {
            var c = (char)b;
            if (char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '~')
            {
                builder.Append(c);
            }
            else
            {
                builder.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }

    private static byte[] Hmac(byte[] key, string data)
    {
        return HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(data));
    }

    private static string Hex(byte[] bytes)
    {
        return Convert.ToHexStringLower(bytes);
    }
}
