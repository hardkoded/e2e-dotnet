// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.SessionSecrecy;

namespace E2E.Tests.ProviderCredentials;

/// <summary>The <c>describe('provider credentials leave the rest of secrecy as it was')</c> of upstream's <c>provider-credentials.test.ts</c>.</summary>
[Collection(SharedSecretsCollection.Name)]
public sealed class ProviderCredentialsLeaveTheRestOfSecrecyAsItWasTests : ProviderEnvironment
{
    [Fact]
    public void Turns_on_download_rewriting_a_config_can_give_the_app_a_key()
    {
        var key = FakeKey();
        StubEnv("OPENAI_API_KEY", key);
        var ledger = NewLedger();
        Assert.Equal("<secret:OPENAI_API_KEY>", ledger.Redactor.Redact(key));
        Assert.True(Secrecy.RedactsDownloads(ledger.Redactor));
    }

    [Fact]
    public void Still_rewrites_downloads_once_the_session_holds_a_secret_of_the_run()
    {
        StubEnv("OPENAI_API_KEY", FakeKey());
        var ledger = NewLedger();
        ledger.Register("token", "run-secret-value-9931");
        Assert.True(Secrecy.RedactsDownloads(ledger.Redactor));
    }

    [Fact]
    public void Does_not_carry_a_key_into_a_saved_session()
    {
        var key = FakeKey();
        StubEnv("OPENAI_API_KEY", key);
        var ledger = NewLedger();
        ledger.Register("token", "run-secret-value-4410");
        Assert.Equal([("token", "run-secret-value-4410")], Secrecy.CarriedSecrets(ledger, NoSecrets));
        Assert.DoesNotContain(ledger.Entries(), entry => entry.Value == key);
    }

    [Fact]
    public void Lets_a_run_secret_that_holds_the_key_win_the_marker_so_the_run_names_it()
    {
        var key = FakeKey();
        StubEnv("OPENAI_API_KEY", key);
        var ledger = NewLedger();
        ledger.Register("apiKey", $"{key}-suffix");
        Assert.Equal("<secret:apiKey> and <secret:OPENAI_API_KEY>", ledger.Redactor.Redact($"{key}-suffix and {key}"));
    }
}
