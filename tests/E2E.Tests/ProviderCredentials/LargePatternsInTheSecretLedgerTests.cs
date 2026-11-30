// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.SessionSecrecy;

namespace E2E.Tests.ProviderCredentials;

/// <summary>The <c>describe('large patterns in the secret ledger')</c> of upstream's <c>provider-credentials.test.ts</c>.</summary>
[Collection(SharedSecretsCollection.Name)]
public sealed class LargePatternsInTheSecretLedgerTests : ProviderEnvironment
{
    [Fact]
    public void Redacts_a_long_punctuation_heavy_value_in_Latin1_and_Unicode_text()
    {
        var value = new string('-', 1200);
        var ledger = global::E2E.Tests.SecretLedger.Ledger.Of(("dashes", value));
        Assert.Equal("a <secret:dashes> b", ledger.Redact($"a {value} b"));
        Assert.Equal("ż <secret:dashes> ✓", ledger.Redact($"ż {value} ✓"));
    }

    [Fact]
    public void Leaves_a_provider_key_no_pattern_can_be_built_for_alone_and_the_run_goes_on()
    {
        var unbuildable = new string('-', 3000);
        var key = FakeKey();
        StubEnv("VERCEL_OIDC_TOKEN", unbuildable);
        StubEnv("OPENAI_API_KEY", key);
        var ledger = NewLedger();
        Assert.Equal("<secret:OPENAI_API_KEY> plain", ledger.Redactor.Redact($"{key} plain"));

        // Asked again, as every later look at the environment does.
        Assert.Equal("<secret:OPENAI_API_KEY> plain", NewLedger().Redactor.Redact($"{key} plain"));
    }
}
