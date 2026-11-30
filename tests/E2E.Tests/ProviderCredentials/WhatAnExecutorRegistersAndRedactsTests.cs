// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;
using E2E.Tests.SessionSecrecy;

namespace E2E.Tests.ProviderCredentials;

/// <summary>The <c>describe('what an executor registers and redacts')</c> of upstream's <c>provider-credentials.test.ts</c>.</summary>
[Collection(SharedSecretsCollection.Name)]
public sealed class WhatAnExecutorRegistersAndRedactsTests : ProviderEnvironment
{
    [Fact]
    public void Redacts_a_key_an_executor_registers_trimmed_under_the_name_it_gave()
    {
        var key = FakeKey();
        Assert.Equal(key, ProviderKeys.RedactSecrets(key));
        ProviderKeys.RegisterProviderKey("agent.saved-key", $" {key}\n");
        Assert.Equal("quoted <secret:agent.saved-key>", ProviderKeys.RedactSecrets($"quoted {key}"));
        Assert.Equal("<secret:agent.saved-key>", NewLedger().Redactor.Redact(key));
    }

    [Fact]
    public void Redacts_only_provider_keys_with_RedactProviderKeys_not_a_value_a_session_learned()
    {
        var key = FakeKey();
        ProviderKeys.RegisterProviderKey("agent.prompt-key", key);
        global::E2E.OpenSession.Learned("earlier.pin", "order-7c3e9a41b2");
        Assert.Equal(
            "use <secret:agent.prompt-key> for order-7c3e9a41b2",
            ProviderKeys.RedactProviderKeys($"use {key} for order-7c3e9a41b2")
        );
        Assert.Equal("<secret:earlier.pin>", ProviderKeys.RedactSecrets("order-7c3e9a41b2"));
    }

    [Fact]
    public void Leaves_a_registered_value_shorter_than_20_characters_alone_and_takes_one_of_exactly_20()
    {
        ProviderKeys.RegisterProviderKey("agent.short", "zq7k2w9d4h6j1n3b5c8");
        ProviderKeys.RegisterProviderKey("agent.shortest", "zq7k2w9d4h6j1n3b5c8f");
        Assert.Equal(
            "zq7k2w9d4h6j1n3b5c8, <secret:agent.shortest>",
            ProviderKeys.RedactSecrets("zq7k2w9d4h6j1n3b5c8, zq7k2w9d4h6j1n3b5c8f")
        );
    }

    [Theory]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("a>b")]
    [InlineData("tab\tname")]
    [InlineData("ünïcode")]
    public void Refuses_a_name_which_a_marker_cannot_spell(string name)
    {
        var error = Assert.Throws<ArgumentException>(() => ProviderKeys.RegisterProviderKey(name, FakeKey()));
        Assert.StartsWith(
            $"RegisterProviderKey: the name {JsonQuote.Of(name)} must be letters, digits, \"_\", \".\", or \"-\"",
            error.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Takes_a_name_of_letters_digits_underscores_dots_and_dashes()
    {
        var key = FakeKey();
        ProviderKeys.RegisterProviderKey("Agent_1.saved-key", key);
        Assert.Equal("<secret:Agent_1.saved-key>", ProviderKeys.RedactSecrets(key));
    }

    [Fact]
    public void Registers_the_provider_keys_of_an_environment_an_agent_starts_with_and_no_other_variable_of_it()
    {
        var key = FakeKey();
        var other = FakeKey();
        ProviderKeys.RegisterProviderKeys(
            new Dictionary<string, string?>
            {
                ["ANTHROPIC_API_KEY"] = key,
                ["PATH"] = other,
                ["OPENAI_API_KEY"] = null,
            }
        );
        Assert.Equal($"<secret:ANTHROPIC_API_KEY> {other}", ProviderKeys.RedactSecrets($"{key} {other}"));
    }

    [Fact]
    public void Redacts_the_secrets_of_the_run_too_for_text_an_executor_cuts_before_returning_it()
    {
        global::E2E.OpenSession.RegisterStaticSecrets([Secret.Create("password", "run-secret-value-1187", "password")]);
        Assert.Equal("typed <secret:password>", ProviderKeys.RedactSecrets("typed run-secret-value-1187"));
    }
}
