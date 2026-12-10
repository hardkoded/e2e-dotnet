// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.SessionSecrecy;

namespace E2E.Tests.ProviderKeyVariables;

/// <summary>
/// The <c>describe('the provider key variables the run redacts')</c> of upstream's <c>provider-key-variables.test.ts</c>. Upstream reads the variables
/// from the docs snippet <c>docs/snippets/model-provider.jsx</c>, which this repository does not have: <see cref="Documented"/> holds the names that
/// snippet lists. 'reads the variables from the docs' checks that list instead.
/// </summary>
[Collection(SharedSecretsCollection.Name)]
public sealed class TheProviderKeyVariablesTheRunRedactsTests : IDisposable
{
    public TheProviderKeyVariablesTheRunRedactsTests() => SecretsSharedBySessionsInOneProcessTests.ClearShared();

    public void Dispose()
    {
        SecretsSharedBySessionsInOneProcessTests.ClearShared();
        GC.SuppressFinalize(this);
    }

    /// <summary>Documented variables that hold no key the provider is sent: where to call, or which account.</summary>
    private static readonly string[] NotKeys =
    [
        // A JSON service key and a path to one: neither is sent to the provider as written.
        "AICORE_SERVICE_KEY",
        "GOOGLE_APPLICATION_CREDENTIALS",
        "ANTHROPIC_AWS_WORKSPACE_ID",
        "AWS_REGION",
        "AZURE_API_ENDPOINT",
        "AZURE_RESOURCE_NAME",
        "GOOGLE_VERTEX_LOCATION",
        "GOOGLE_VERTEX_PROJECT",
        "INFERENCE_URL",
        "NEON_AI_GATEWAY_BASE_URL",
    ];

    /// <summary>The variables upstream's docs snippet names, sorted.</summary>
    private static readonly string[] Documented =
    [
        "AICORE_SERVICE_KEY",
        "AIHUBMIX_API_KEY",
        "AIMLAPI_API_KEY",
        "AI_GATEWAY_API_KEY",
        "ALIBABA_API_KEY",
        "ANTHROPIC_API_KEY",
        "ANTHROPIC_AWS_API_KEY",
        "ANTHROPIC_AWS_WORKSPACE_ID",
        "AWS_BEARER_TOKEN_BEDROCK",
        "AWS_REGION",
        "AZURE_API_ENDPOINT",
        "AZURE_API_KEY",
        "AZURE_RESOURCE_NAME",
        "BASETEN_API_KEY",
        "CENCORI_API_KEY",
        "CEREBRAS_API_KEY",
        "CHEAPER_INFERENCE_API_KEY",
        "CLARIFAI_PAT",
        "COHERE_API_KEY",
        "CRUSOE_API_KEY",
        "DEEPINFRA_API_KEY",
        "DEEPSEEK_API_KEY",
        "FIREWORKS_API_KEY",
        "FRIENDLI_TOKEN",
        "GMI_CLOUD_APIKEY",
        "GOOGLE_APPLICATION_CREDENTIALS",
        "GOOGLE_GENERATIVE_AI_API_KEY",
        "GOOGLE_VERTEX_LOCATION",
        "GOOGLE_VERTEX_PROJECT",
        "GROQ_API_KEY",
        "HELICONE_API_KEY",
        "HUGGINGFACE_API_KEY",
        "INFERENCE_KEY",
        "INFERENCE_URL",
        "INTERFAZE_API_KEY",
        "MINIMAX_API_KEY",
        "MISTRAL_API_KEY",
        "MODELRUSH_API_KEY",
        "MOONSHOT_API_KEY",
        "NEARAI_API_KEY",
        "NEON_AI_GATEWAY_BASE_URL",
        "NEON_AI_GATEWAY_TOKEN",
        "NIM_API_KEY",
        "OLLM_API_KEY",
        "OPENAI_API_KEY",
        "OPENROUTER_API_KEY",
        "RUNPOD_API_KEY",
        "SAMBANOVA_API_KEY",
        "TELNYX_API_KEY",
        "TOGETHER_API_KEY",
        "XAI_API_KEY",
        "ZAI_API_KEY",
        "ZHIPU_API_KEY",
    ];

    public static IEnumerable<object[]> DocumentedKeys() =>
        Documented.Where(name => !NotKeys.Contains(name)).Select(name => new object[] { name });

    public static IEnumerable<object[]> CodingAgentKeys() =>
        new[]
        {
            "ANTHROPIC_AUTH_TOKEN",
            "CODEX_API_KEY",
            "GEMINI_API_KEY",
            "LLM_API_KEY",
            "OPENCODE_API_KEY",
            "VERCEL_OIDC_TOKEN",
            "WINDSURF_API_KEY",
        }.Select(name => new object[] { name });

    public static IEnumerable<object[]> NotKeyVariables() => NotKeys.Select(name => new object[] { name });

    [Fact]
    public void Partial_Reads_the_variables_from_the_docs()
    {
        Assert.True(Documented.Length > 40);
        Assert.Contains("OPENAI_API_KEY", Documented);
    }

    [Theory]
    [MemberData(nameof(DocumentedKeys))]
    public void Partial_Redacts_the_key_in_a_documented_variable(string name)
    {
        var key = $"key-for-{name.ToLowerInvariant()}-0123456789";
        ProviderKeys.RegisterProviderKeys(new Dictionary<string, string?> { [name] = key });
        Assert.Equal($"rejected <secret:{name}>", global::E2E.OpenSession.Redact($"rejected {key}"));
    }

    [Theory]
    [MemberData(nameof(CodingAgentKeys))]
    public void Redacts_the_key_in_a_variable_a_coding_agent_a_gateway_or_e2e_init_reads(string name)
    {
        var key = $"key-for-{name.ToLowerInvariant()}-0123456789";
        ProviderKeys.RegisterProviderKeys(new Dictionary<string, string?> { [name] = key });
        Assert.Equal($"<secret:{name}>", global::E2E.OpenSession.Redact(key));
    }

    [Theory]
    [MemberData(nameof(NotKeyVariables))]
    public void Partial_Leaves_a_variable_that_holds_no_key_alone(string name)
    {
        var value = $"value-of-{name.ToLowerInvariant()}-0123456789";
        ProviderKeys.RegisterProviderKeys(new Dictionary<string, string?> { [name] = value });
        Assert.Equal(value, global::E2E.OpenSession.Redact(value));
    }

    [Fact]
    public void Partial_Names_no_variable_the_docs_do_not()
    {
        Assert.All(NotKeys, name => Assert.Contains(name, Documented));
    }
}
