// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.SessionSecrecy;

namespace E2E.Tests.ProviderCredentials;

/// <summary>The <c>describe('provider keys and the rest of redaction')</c> of upstream's <c>provider-credentials.test.ts</c>.</summary>
[Collection(SharedSecretsCollection.Name)]
public sealed class ProviderKeysAndTheRestOfRedactionTests : ProviderEnvironment
{
    [Fact]
    public void Redacts_a_key_from_text_this_process_alone_writes_before_any_session_such_as_a_test_filter_note()
    {
        var key = FakeKey();
        StubEnv("OPENAI_API_KEY", key);
        var ledger = Secrecy.StaticOutputLedger(new List<Secret>());
        Assert.Equal("note <secret:OPENAI_API_KEY>", ledger.Redact($"note {key}"));
    }

    [Fact]
    public void Builds_that_ledger_once_per_config_with_the_configs_own_secrets_in_it()
    {
        List<Secret> secrets = [Secret.Create("password", "config-secret-value-7719")];
        Assert.Equal("<secret:password>", Secrecy.StaticOutputLedger(secrets).Redact("config-secret-value-7719"));
        Assert.Equal("<secret:password>", Secrecy.StaticOutputLedger(secrets).Redact("config-secret-value-7719"));
    }

    [Fact]
    public void Leaves_a_key_in_what_a_test_id_is_made_of_which_the_runner_and_a_worker_must_redact_alike_whatever_keys_each_knows()
    {
        var key = FakeKey();
        StubEnv("OPENAI_API_KEY", key);
        ProviderKeys.RegisterProviderKey("agent.worker-only", $"{key}-worker");
        var ledger = Secrecy.StaticSecretLedger(new List<Secret>());
        Assert.Equal($"title {key} {key}-worker", ledger.Redact($"title {key} {key}-worker"));
    }

    [Fact]
    public void Matches_a_key_whole_never_in_part_keys_of_one_provider_share_a_prefix()
    {
        StubEnv("OPENAI_API_KEY", "sk-proj-shared-prefix-aaaa1111bbbb2222");
        var ledger = NewLedger();
        ledger.Register("token", "run-secret-value-6613");
        const string other = "sk-proj-shared-prefix-cccc3333dddd4444";
        Assert.Equal($"diff {other} secret-value-66", ledger.Redactor.Redact($"diff {other} secret-value-66"));
        Assert.Equal("<secret:OPENAI_API_KEY>", ledger.Redactor.Redact("sk-proj-shared-prefix-aaaa1111bbbb2222"));
    }

    [Fact]
    public void Keeps_a_key_that_is_also_a_secret_of_the_run_as_that_secret_named_by_the_run_and_rewritten_in_downloads()
    {
        var key = FakeKey();
        StubEnv("OPENAI_API_KEY", key);
        var ledger = NewLedger();
        ledger.Register("apiKey", key);
        Assert.Equal("<secret:apiKey>", ledger.Redactor.Redact(key));
        Assert.True(Secrecy.RedactsDownloads(ledger.Redactor));
    }
}
