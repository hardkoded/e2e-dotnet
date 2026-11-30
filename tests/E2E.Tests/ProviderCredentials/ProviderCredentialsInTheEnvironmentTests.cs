// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Encodings.Web;
using System.Text.Json;
using E2E.Tests.SessionSecrecy;

namespace E2E.Tests.ProviderCredentials;

/// <summary>The <c>describe('provider credentials in the environment')</c> of upstream's <c>provider-credentials.test.ts</c>.</summary>
[Collection(SharedSecretsCollection.Name)]
public sealed class ProviderCredentialsInTheEnvironmentTests : ProviderEnvironment
{
    [Theory]
    [MemberData(nameof(Variables))]
    public void Redacts_a_provider_variable_from_session_and_process_text_as_its_own_marker(string name)
    {
        var key = FakeKey();
        StubEnv(name, key);
        var ledger = NewLedger();
        Assert.Equal(
            $"provider said: bad key <secret:{name}>.",
            ledger.Redactor.Redact($"provider said: bad key {key}.")
        );
        Assert.Equal($"echo <secret:{name}>", global::E2E.OpenSession.Redact($"echo {key}"));
    }

    [Fact]
    public void Redacts_a_key_set_in_the_environment_before_the_run_registers_its_secrets()
    {
        var key = FakeKey();
        StubEnv("OPENAI_API_KEY", key);
        global::E2E.OpenSession.RegisterStaticSecrets([]);
        Assert.Equal("rejected <secret:OPENAI_API_KEY>", global::E2E.OpenSession.Redact($"rejected {key}"));
    }

    [Fact]
    public void Redacts_the_key_as_the_provider_uses_it_without_the_spaces_or_line_break_around_it()
    {
        var key = FakeKey();
        StubEnv("OPENAI_API_KEY", $"  {key}\n");
        var ledger = NewLedger();
        Assert.Equal("Bearer <secret:OPENAI_API_KEY>\"", ledger.Redactor.Redact($"Bearer {key}\""));
    }

    [Fact]
    public void Redacts_the_key_in_the_spellings_a_report_or_URL_gives_it()
    {
        var key = FakeKey() + "/+=";
        StubEnv("ANTHROPIC_API_KEY", key);
        var ledger = NewLedger();
        Assert.Equal("q=<secret:ANTHROPIC_API_KEY>", ledger.Redactor.Redact("q=" + Uri.EscapeDataString(key)));
        var json = JsonSerializer.Serialize(
            new Dictionary<string, string> { ["message"] = key.ToUpperInvariant() },
            new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }
        );
        Assert.Equal("{\"message\":\"<secret:ANTHROPIC_API_KEY>\"}", ledger.Redactor.Redact(json));
    }

    [Fact]
    public void Redacts_a_key_cut_short_at_a_length_limit_once_half_of_it_is_there()
    {
        var key = FakeKey();
        Assert.Equal(32, key.Length);
        StubEnv("OPENAI_API_KEY", key);
        var ledger = NewLedger();
        Assert.Equal("credential <secret:OPENAI_API_KEY>", ledger.Redactor.RedactCut($"credential {key[..16]}"));
        Assert.Equal($"credential {key[..15]}", ledger.Redactor.RedactCut($"credential {key[..15]}"));
    }

    [Fact]
    public void Asks_for_at_least_16_characters_of_a_short_key_cut_at_a_limit_more_than_its_half()
    {
        const string key = "q7z9w3k1m5p8r2t6v0xy";
        StubEnv("OPENAI_API_KEY", key);
        var ledger = NewLedger();
        Assert.Equal("credential <secret:OPENAI_API_KEY>", ledger.Redactor.RedactCut($"credential {key[..16]}"));
        Assert.Equal($"credential {key[..15]}", ledger.Redactor.RedactCut($"credential {key[..15]}"));
    }

    [Fact]
    public void Leaves_text_that_ends_with_only_the_start_every_key_of_a_provider_shares()
    {
        StubEnv("OPENAI_API_KEY", "sk-proj-aaaa1111bbbb2222cccc3333dddd4444");
        var ledger = NewLedger();
        Assert.Equal(
            "Paste a key that starts with sk-proj-",
            ledger.Redactor.RedactCut("Paste a key that starts with sk-proj-")
        );
    }

    [Fact]
    public void Still_takes_8_characters_of_a_secret_of_the_run_cut_at_a_limit()
    {
        var ledger = NewLedger();
        ledger.Register("token", "run-secret-value-2204");
        Assert.Equal("typed <secret:token>", ledger.Redactor.RedactCut("typed run-secr"));
    }

    [Theory]
    [InlineData("ollama")]
    [InlineData("lm-studio")]
    [InlineData("sk-no-key-required")]
    [InlineData("q7z9w3k1m5p8r2t6v0x")]
    public void Leaves_the_placeholder_a_local_model_server_takes_alone_so_ordinary_text_is_not_rewritten(
        string placeholder
    )
    {
        StubEnv("OPENAI_API_KEY", placeholder);
        var ledger = NewLedger();
        Assert.Equal($"Open the {placeholder} settings", ledger.Redactor.Redact($"Open the {placeholder} settings"));
    }

    [Fact]
    public void Redacts_a_key_of_exactly_20_characters_the_shortest_it_takes_for_one()
    {
        StubEnv("OPENAI_API_KEY", "q7z9w3k1m5p8r2t6v0xy");
        var ledger = NewLedger();
        Assert.Equal("key <secret:OPENAI_API_KEY>.", ledger.Redactor.Redact("key q7z9w3k1m5p8r2t6v0xy."));
    }

    [Fact]
    public void Leaves_an_empty_or_blank_variable_alone()
    {
        StubEnv("OPENAI_API_KEY", "");
        StubEnv("ANTHROPIC_API_KEY", "   ");
        var ledger = NewLedger();
        Assert.Equal("text with   spaces", ledger.Redactor.Redact("text with   spaces"));
    }

    [Fact]
    public void Reads_only_the_provider_variables_it_names_not_every_variable_that_looks_like_a_key()
    {
        var value = FakeKey();
        StubEnv("E2E_PROBE_UNRELATED_SETTING", value);
        var ledger = NewLedger();
        Assert.Equal(value, ledger.Redactor.Redact(value));
    }

    [Fact]
    public void Redacts_a_key_set_after_an_earlier_session_opened_in_sessions_opened_later()
    {
        _ = NewLedger();
        var key = FakeKey();
        StubEnv("XAI_API_KEY", key);
        Assert.Equal("<secret:XAI_API_KEY>", NewLedger().Redactor.Redact(key));
    }

    [Fact]
    public void Keeps_redacting_a_key_after_the_session_that_first_saw_it_ends()
    {
        var key = FakeKey();
        StubEnv("OPENROUTER_API_KEY", key);
        var first = NewSession();
        _ = Secrecy.SessionLedger(first, NoSecrets);
        Release(first);
        Assert.Equal("<secret:OPENROUTER_API_KEY>", NewLedger().Redactor.Redact(key));
        Assert.Equal("<secret:OPENROUTER_API_KEY>", global::E2E.OpenSession.Redact(key));
    }
}
