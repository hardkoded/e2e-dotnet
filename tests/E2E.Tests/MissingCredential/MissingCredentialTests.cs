// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.ProviderCredentials;
using E2E.Tests.SessionSecrecy;

namespace E2E.Tests.MissingCredential;

/// <summary>
/// .NET-only tests of the keyless model call of tester-army/e2e#2649 (<c>missing-credential.test.ts</c> reads the AI SDK's <c>LoadAPIKeyError</c> and
/// <c>GatewayAuthenticationError</c>, which the port does not have, so none of its <c>it</c>s ports whole). A hosted provider with no key fails as
/// <c>MODEL_UNAVAILABLE</c> naming the variable, with no request sent.
/// </summary>
[Collection(SharedSecretsCollection.Name)]
public sealed class MissingCredentialTests : ProviderEnvironment
{
    private const string NoKey =
        "the model has no credential: OPENAI_API_KEY is not set, so no request was sent. Set OPENAI_API_KEY, or pass the key where the model is constructed";

    [Fact]
    public async Task A_hosted_provider_with_no_key_fails_as_MODEL_UNAVAILABLE_without_a_request()
    {
        var handler = new RecordingHandler("{}");
        using var http = new HttpClient(handler);
        using var model = new OpenAiCompatibleModel(
            new OpenAiCompatibleModelOptions { Model = "gpt-test", RequireApiKey = true },
            http
        );

        var error = await Assert.ThrowsAsync<AgentException>(() =>
            model.CompleteAsync(ModelProviderTests.Conversation(), CancellationToken.None)
        );

        Assert.Equal("MODEL_UNAVAILABLE", error.Code);
        Assert.Equal(NoKey, error.Message);
        Assert.Null(error.InnerException);
        Assert.False(error.Blocked);
        Assert.Equal("configuration", ErrorSerializer.Classify(error).Category);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task A_client_of_a_local_server_sends_no_key()
    {
        var handler = new RecordingHandler(
            """{ "choices": [{ "message": { "content": "ok" }, "finish_reason": "stop" }] }"""
        );
        using var http = new HttpClient(handler);
        using var model = new OpenAiCompatibleModel(new OpenAiCompatibleModelOptions { Model = "local" }, http);

        await model.CompleteAsync(ModelProviderTests.Conversation(), CancellationToken.None);

        Assert.Single(handler.Requests);
        Assert.False(handler.Requests[0].Headers.ContainsKey("Authorization"));
    }

    [Theory]
    [InlineData("OPENROUTER_API_KEY")]
    [InlineData("XAI_API_KEY")]
    [InlineData("ANTHROPIC_API_KEY")]
    [InlineData("GOOGLE_GENERATIVE_AI_API_KEY")]
    public async Task Each_hosted_provider_names_the_variable_it_reads(string variable)
    {
        IAgentModel model = variable switch
        {
            "OPENROUTER_API_KEY" => ModelProviders.OpenRouter("m"),
            "XAI_API_KEY" => ModelProviders.Xai("m"),
            "ANTHROPIC_API_KEY" => ModelProviders.Anthropic("m"),
            _ => ModelProviders.Google("m"),
        };
        using var disposable = model as IDisposable;

        var error = await Assert.ThrowsAsync<AgentException>(() =>
            model.CompleteAsync(ModelProviderTests.Conversation(), CancellationToken.None)
        );

        Assert.Equal("MODEL_UNAVAILABLE", error.Code);
        Assert.StartsWith(
            $"the model has no credential: {variable} is not set",
            error.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void The_gateway_names_AI_GATEWAY_API_KEY_when_neither_it_nor_an_OIDC_token_holds_a_value_and_an_empty_one_counts_as_unset()
    {
        StubEnv("AI_GATEWAY_API_KEY", "");
        StubEnv("VERCEL_OIDC_TOKEN", "");
        var options = new OpenAiCompatibleModelOptions
        {
            Model = "m",
            ApiKeyEnv = "AI_GATEWAY_API_KEY",
            ApiKeyFallbackEnv = "VERCEL_OIDC_TOKEN",
            RequireApiKey = true,
        };

        var error = Assert.Throws<AgentException>(() => options.ResolveApiKey());

        Assert.Equal("MODEL_UNAVAILABLE", error.Code);
        Assert.StartsWith(
            "the model has no credential: AI_GATEWAY_API_KEY is not set",
            error.Message,
            StringComparison.Ordinal
        );

        StubEnv("VERCEL_OIDC_TOKEN", "a.b.c");
        Assert.Equal("a.b.c", options.ResolveApiKey());
    }

    [Fact]
    public void An_empty_variable_counts_as_set_and_a_client_carrying_its_own_auth_header_is_not_asked_for_a_key()
    {
        StubEnv("OPENAI_API_KEY", "");
        var options = new OpenAiCompatibleModelOptions { Model = "m", RequireApiKey = true };

        Assert.Equal(string.Empty, options.ResolveApiKey());

        StubEnv("OPENAI_API_KEY", null);
        var viaHeader = new AnthropicModelOptions
        {
            Model = "m",
            RequireApiKey = true,
            Headers = new Dictionary<string, string> { ["x-api-key"] = "from-a-header" },
        };
        Assert.Null(viaHeader.ResolveApiKey());
        Assert.Throws<AgentException>(() =>
            new AnthropicModelOptions
            {
                Model = "m",
                RequireApiKey = true,
                ApiKey = " ",
            }.ResolveApiKey()
        );
    }
}
