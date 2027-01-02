// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.SecretLedger;

/// <summary>"redacts values registered after the redact function was handed out" and "keeps redacting earlier values after a name rotates" run in <c>E2E.Cli.Tests</c>, against the MCP server's ledger: this redactor takes a fixed set of secrets.</summary>
public sealed class SecretLedgerTests
{
    [Fact]
    public void Substitutes_longer_values_first_so_nested_secrets_are_not_half_rewritten()
    {
        var ledger = Ledger.Of(("short", "abc"), ("long", "abcdef"));
        Assert.Equal("<secret:long> <secret:short>", ledger.Redact("abcdef abc"));
    }

    [Fact]
    public void Leaves_part_of_a_value_alone_so_ordinary_words_are_not_rewritten()
    {
        var ledger = Ledger.Of(("account", "customer-83910"));
        Assert.Equal("the customer opened <secret:account>", ledger.Redact("the customer opened customer-83910"));
    }

    [Fact]
    public void Redacts_the_value_JSON_escaped_and_URL_encoded()
    {
        const string value = "p@ss \"w\\rd\" & <x>";
        var ledger = Ledger.Of(("member", value));

        // Upstream's JSON.stringify({ value }), encodeURIComponent, URLSearchParams and encodeURI of the value.
        Assert.Equal("{\"value\":\"<secret:member>\"}", ledger.Redact("{\"value\":\"p@ss \\\"w\\\\rd\\\" & <x>\"}"));
        Assert.Equal("/login?pw=<secret:member>", ledger.Redact("/login?pw=p%40ss%20%22w%5Crd%22%20%26%20%3Cx%3E"));
        Assert.Equal("pw=<secret:member>", ledger.Redact("pw=p%40ss+%22w%5Crd%22+%26+%3Cx%3E"));
        Assert.Equal("/reset/<secret:member>/done", ledger.Redact("/reset/p@ss%20%22w%5Crd%22%20&%20%3Cx%3E/done"));
    }

    [Fact]
    public void Redacts_a_file_value_without_its_trailing_newline_as_a_single_line_field_holds_it()
    {
        var ledger = Ledger.Of(
            ("apiKey", "faketoken-Zq7Lm2Xv9Rb4Kd\n"),
            ("member", " p&ss12\n"),
            ("short", "abc\n\n\n\n")
        );
        Assert.Equal("textbox value=\"<secret:apiKey>\"", ledger.Redact("textbox value=\"faketoken-Zq7Lm2Xv9Rb4Kd\""));
        Assert.Equal("pw <secret:member> /login?pw=<secret:member>", ledger.Redact("pw p&ss12 /login?pw=p%26ss12"));
        Assert.Equal("abc", ledger.Redact("abc"));
    }

    [Fact]
    public void Redacts_a_value_no_regular_expression_could_hold()
    {
        var value = new string('-', 100_000) + "end";
        Assert.Equal("a <secret:long> b", Ledger.Of(("long", value)).Redact($"a {value} b"));
    }
}
