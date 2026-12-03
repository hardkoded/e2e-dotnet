// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E.Tests.SessionSecrecy;

/// <summary>The <c>describe('session download redaction')</c> of upstream's <c>session-secrecy.test.ts</c>. A session's ledger is its <see cref="AttemptScope"/>.</summary>
[Collection(SharedSecretsCollection.Name)]
public sealed class SessionDownloadRedactionTests : IDisposable
{
    private readonly List<AttemptScope> _opened = [];

    public SessionDownloadRedactionTests() => SecretsSharedBySessionsInOneProcessTests.ClearShared();

    public void Dispose()
    {
        foreach (var scope in _opened)
        {
            scope.ReleaseSessionLedger();
        }

        SecretsSharedBySessionsInOneProcessTests.ClearShared();
    }

    private AttemptScope NewSession(params (string Name, string Value)[] known)
    {
        var scope = SecretsSharedBySessionsInOneProcessTests.Scope(known);
        _opened.Add(scope);
        return scope;
    }

    [Fact]
    public void Vouches_for_downloads_only_when_the_ledger_knows_an_app_secret_its_own_or_one_from_a_session_beside_it()
    {
        var host = SecretsSharedBySessionsInOneProcessTests.OpenHost();
        const string key = "sk-test-session-download-53c5b339";
        ProviderKeys.RegisterProviderKey("OPENAI_API_KEY", key);
        var unsecret = NewSession();
        Assert.Equal("<secret:OPENAI_API_KEY>", unsecret.Redactor.Redact(key));
        Assert.False(unsecret.Redactor.HasAppSecrets);
        var beside = NewSession(("password", "static-config-password-5521"));
        Assert.True(beside.Redactor.HasAppSecrets);
        // The app may hand the session a file holding what the one beside it typed.
        Assert.True(unsecret.Redactor.HasAppSecrets);
        beside.ReleaseSessionLedger();
        Assert.False(unsecret.Redactor.HasAppSecrets);
        unsecret.Register("token", "provider-minted-token-8804");
        Assert.True(unsecret.Redactor.HasAppSecrets);
        host();
    }
}
