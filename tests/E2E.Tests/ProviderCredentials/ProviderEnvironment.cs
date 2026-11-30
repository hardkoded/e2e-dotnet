// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using E2E.Tests.SessionSecrecy;

namespace E2E.Tests.ProviderCredentials;

/// <summary>
/// What upstream's <c>provider-credentials.test.ts</c> sets up around every test: the provider variables cleared (<c>vi.stubEnv(name, undefined)</c>)
/// and put back after it, and the sessions a test opened released. The variables are process-wide, so the classes run in the shared-secrets collection.
/// </summary>
public abstract class ProviderEnvironment : IDisposable
{
    /// <summary>The variables model providers read their key from, whose values every ledger redacts.</summary>
    public static readonly string[] ProviderVariables =
    [
        "OPENAI_API_KEY",
        "CODEX_API_KEY",
        "ANTHROPIC_API_KEY",
        "ANTHROPIC_AUTH_TOKEN",
        "CLAUDE_CODE_OAUTH_TOKEN",
        "AI_GATEWAY_API_KEY",
        "LLM_API_KEY",
        "VERCEL_OIDC_TOKEN",
        "OPENROUTER_API_KEY",
        "GOOGLE_GENERATIVE_AI_API_KEY",
        "XAI_API_KEY",
        "OPENCODE_API_KEY",
    ];

    public static readonly IReadOnlyList<Secret> NoSecrets = [];

    private readonly Dictionary<string, string?> _saved = [];
    private readonly List<AttemptScope> _opened = [];

    protected ProviderEnvironment()
    {
        SecretsSharedBySessionsInOneProcessTests.ClearShared();

        // The developer's own keys must not decide a test.
        foreach (var name in ProviderVariables)
        {
            StubEnv(name, null);
        }
    }

    /// <summary>A fake key no earlier test registered, so what one test shares cannot answer for another.</summary>
    public static string FakeKey() => "sk-test-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));

    public static IReadOnlyList<object[]> Variables() => [.. ProviderVariables.Select(name => new object[] { name })];

    public void Dispose()
    {
        foreach (var session in _opened)
        {
            session.ReleaseSessionLedger();
        }

        foreach (var (name, value) in _saved)
        {
            Environment.SetEnvironmentVariable(name, value);
        }

        SecretsSharedBySessionsInOneProcessTests.ClearShared();
        GC.SuppressFinalize(this);
    }

    /// <summary>Upstream's <c>vi.stubEnv</c>: the variable holds <paramref name="value"/> until the test ends; null unsets it.</summary>
    protected void StubEnv(string name, string? value)
    {
        _saved.TryAdd(name, Environment.GetEnvironmentVariable(name));
        Environment.SetEnvironmentVariable(name, value);
    }

    /// <summary>Upstream's <c>newSession()</c>.</summary>
    internal AttemptScope NewSession()
    {
        var session = SecretsSharedBySessionsInOneProcessTests.Scope();
        _opened.Add(session);
        return session;
    }

    /// <summary>Upstream's <c>sessionLedger(newSession(), NO_SECRETS)</c>.</summary>
    internal AttemptScope NewLedger() => Secrecy.SessionLedger(NewSession(), NoSecrets);

    internal static void Release(AttemptScope session) => session.ReleaseSessionLedger();
}
