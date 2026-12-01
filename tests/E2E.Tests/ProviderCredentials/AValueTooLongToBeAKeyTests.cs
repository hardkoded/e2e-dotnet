// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Security.Cryptography;
using E2E.Tests.SessionSecrecy;

namespace E2E.Tests.ProviderCredentials;

/// <summary>
/// The <c>describe('a value too long to be a key')</c> of upstream's <c>provider-credentials.test.ts</c>. Not ported: 'never quotes a secret in the
/// error for values no pattern can hold' checks the error a <c>SecretLedger</c> throws for values too long to redact. The port's <c>Redactor</c> matches strings and builds no regular
/// expression, so no value is too long to redact (COMPATIBILITY.md, "Provider-key redaction tests").
/// </summary>
[Collection(SharedSecretsCollection.Name)]
public sealed class AValueTooLongToBeAKeyTests : ProviderEnvironment
{
    /// <summary>A token in the shape of a JWT, <paramref name="length"/> characters long.</summary>
    private static string TokenOf(int length) =>
        (
            "eyJhbGciOiJSUzI1NiJ9."
            + Convert.ToBase64String(RandomBytes(length)).Replace('+', '-').Replace('/', '_').TrimEnd('=')
        )[..length];

    private static byte[] RandomBytes(int length) => RandomNumberGenerator.GetBytes(length);

    [Fact]
    public void Redacts_a_token_of_exactly_the_most_characters_it_takes()
    {
        var token = TokenOf(8192);
        ProviderKeys.RegisterProviderKey("agent.longest-token", token);
        Assert.Equal("quoted <secret:agent.longest-token>.", ProviderKeys.RedactSecrets($"quoted {token}."));
    }

    [Fact]
    public void Leaves_a_longer_value_alone_and_goes_on_redacting_the_others()
    {
        var tooLong = TokenOf(8193);
        var key = FakeKey();
        ProviderKeys.RegisterProviderKey("agent.too-long", tooLong);
        ProviderKeys.RegisterProviderKey("agent.beside-too-long", key);
        Assert.Equal(tooLong, ProviderKeys.RedactSecrets(tooLong));
        Assert.Equal("<secret:agent.beside-too-long>", ProviderKeys.RedactSecrets(key));
    }

    [Fact]
    public void Leaves_a_value_far_past_what_a_pattern_can_hold_alone_where_registering_it_would_stop_the_run()
    {
        StubEnv("VERCEL_OIDC_TOKEN", TokenOf(40_000));
        var ledger = NewLedger();
        Assert.Equal("plain text", ledger.Redactor.Redact("plain text"));
    }

    [Fact]
    public void Ignores_a_value_that_is_no_string_as_an_unset_variable_is_in_a_config()
    {
        ProviderKeys.RegisterProviderKey("agent.unset", null);
        Assert.Equal("undefined stays as written", ProviderKeys.RedactSecrets("undefined stays as written"));
    }
}
