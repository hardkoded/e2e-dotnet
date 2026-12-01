// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;
using E2E.Tests.SessionSecrecy;

namespace E2E.Tests.ProviderCredentials;

/// <summary>The <c>describe('the ledger and what is beside it')</c> of upstream's <c>provider-credentials.test.ts</c>.</summary>
[Collection(SharedSecretsCollection.Name)]
public sealed class TheLedgerAndWhatIsBesideItTests : ProviderEnvironment
{
    [Fact]
    public void Stands_alone_with_nothing_beside_it()
    {
        var ledger = global::E2E.Tests.SecretLedger.Ledger.Of(("token", "alone-secret-value-3391"));
        Assert.Equal("<secret:token>", ledger.Redact("alone-secret-value-3391"));
        Assert.False(ledger.IsEmpty);
        Assert.Equal("<secret:token>", ledger.RedactFragments("secret-value-33"));
        Assert.Equal("plain text stays as written", ledger.Redact("plain text stays as written"));
        Assert.True(Redactor.None.IsEmpty);
    }

    [Fact]
    public void Rewrites_downloads_from_the_moment_a_session_beside_it_holds_a_secret_before_it_redacts_anything_else()
    {
        using var host = new Host();
        var ledger = NewLedger();
        Assert.Equal("adjacent-ledger-token-8812", ledger.Redactor.RedactFragments("adjacent-ledger-token-8812"));
        var beside = NewSession();
        Secrecy.SessionLedger(beside, [Secret.Create("beside", "adjacent-ledger-token-8812", "generic-secret")]);
        Assert.True(Secrecy.RedactsDownloads(ledger.Redactor));
        Assert.Equal("<secret:beside>", ledger.Redactor.RedactFragments("adjacent-ledger-token-8812"));
    }

    [Fact]
    public void Keeps_two_secrets_apart_whose_name_and_value_run_together_to_the_same_text()
    {
        var ledger = global::E2E.Tests.SecretLedger.Ledger.Of(
            ("tok", "enA-shared-value-1"),
            ("toke", "nA-shared-value-1")
        );
        Assert.Equal("<secret:tok>", ledger.Redact("enA-shared-value-1"));
        Assert.Equal("<secret:tok>", ledger.RedactFragments("enA-shared-value-1"));
    }

    [Fact]
    public void Sees_a_key_and_a_shared_secret_that_arrive_together_after_it_last_redacted()
    {
        using var host = new Host();
        var ledger = NewLedger();
        var key = FakeKey();
        Assert.Equal(key, ledger.Redactor.Redact(key));
        ProviderKeys.RegisterProviderKey("agent.late-key", key);
        Secrecy.SessionLedger(NewSession(), [Secret.Create("late", "late-shared-secret-5540", "generic-secret")]);
        Assert.Equal("<secret:agent.late-key> <secret:late>", ledger.Redactor.Redact($"{key} late-shared-secret-5540"));
    }

    [Fact]
    public void Keeps_the_keys_where_another_copy_of_the_package_in_the_process_finds_them()
    {
        ProviderKeys.RegisterProviderKey("agent.shared-slot", FakeKey());
        Assert.NotNull(AppDomain.CurrentDomain.GetData("e2e.providerKeys.v1"));
    }

    /// <summary>A host open beside the sessions, as upstream's sessions are beside each other: learned values are visible beside a session only while one is.</summary>
    private sealed class Host : IDisposable
    {
        private readonly Action _close = SecretsSharedBySessionsInOneProcessTests.OpenHost();

        public void Dispose() => _close();
    }

    [Fact]
    public void Sees_a_key_registered_after_the_static_ledger_last_redacted()
    {
        var ledger = Secrecy.StaticOutputLedger(new List<Secret>());
        var key = FakeKey();
        Assert.Equal(key, ledger.Redact(key));
        ProviderKeys.RegisterProviderKey("agent.later-key", key);
        Assert.Equal("<secret:agent.later-key>", ledger.Redact(key));
    }
}
