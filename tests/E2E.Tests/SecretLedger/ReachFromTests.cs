// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.SecretLedger;

public sealed class ReachFromTests
{
    private const string Key = "-----BEGIN KEY-----\nMIIBOgIBAAJBAKj34GkxFhD9\n-----END KEY-----";

    [Fact]
    public void Counts_a_continued_string_indentation_past_what_maxFormLength_holds_for_it_and_spaces_the_text_opens_with_not_at_all()
    {
        var ledger = Ledger.Of(("deployKey", Key));
        var indent = new string(' ', 1000);
        // How util.inspect continues the key: the rest of it reaches past 1000 spaces of indentation that maxFormLength counts as 130.
        var text = indent + "'MIIBOgIBAAJBAKj34GkxFhD9\\n' +\n" + indent + "'-----END KEY-----'\nafter";
        var budget = ledger.MaxFormLength;
        Assert.True(ledger.ReachFrom(text, budget) > budget + 1000);
        Assert.Equal(10, ledger.ReachFrom("plain text with no indentation", 10));
    }

    [Fact]
    public void Counts_plainly_for_a_ledger_with_no_value_a_continued_string_could_hold()
    {
        var ledger = Ledger.Of(("token", "hunter2-hunter2"));
        Assert.Equal(20, ledger.ReachFrom(new string(' ', 500) + "text", 20));
    }

    [Fact]
    public void Counts_a_continued_string_indentation_escaped_twice_as_inside_a_json_string()
    {
        var ledger = Ledger.Of(("deployKey", Key));
        // The line feed the break stands for is escaped twice, as inside a JSON string.
        var text = "xxxxxxxxxxx" + "\\\\n' +\n" + new string(' ', 1000) + "Z";
        Assert.Equal(1070, ledger.ReachFrom(text, 200));
    }
}
