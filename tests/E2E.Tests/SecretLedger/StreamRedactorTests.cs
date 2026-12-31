// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.Internal;

namespace E2E.Tests.SecretLedger;

public sealed class StreamRedactorTests
{
    private const string Secret = "synthetic-stream-secret-2718";

    private static Redactor Registered() => Ledger.Of(("token", Secret));

    [Fact]
    public void Passes_finished_lines_through_at_once_and_holds_an_unfinished_one_so_a_value_split_across_writes_is_redacted()
    {
        var stream = new StreamRedactor(Registered());
        Assert.Equal("hello\r\n", stream.Push("hello\r\ntoken synthetic-stream-"));
        Assert.Equal("token <secret:token> leaked\n", stream.Push("secret-2718 leaked\n"));
        Assert.Equal("", stream.Push($"last {Secret}"));
        Assert.Equal("last <secret:token>", stream.Flush());
    }

    [Fact]
    public void Releases_an_unfinished_line_past_its_limit_instead_of_holding_it_without_end()
    {
        var stream = new StreamRedactor(Registered());
        Assert.Equal(new string('x', 65_537), stream.Push(new string('x', 65_537)));
        Assert.Equal("", stream.Flush());
    }

    [Fact]
    public void Holds_nothing_when_no_value_is_registered()
    {
        var stream = new StreamRedactor(Ledger.Of());
        Assert.Equal("partial", stream.Push("partial"));
        Assert.Equal("", stream.Flush());
    }

    [Fact]
    public void Decodes_bytes_as_UTF_8_so_a_character_split_across_two_writes_still_completes_a_value()
    {
        var euro = Ledger.Of(("pay", "pay€2718secret"));
        var stream = new StreamRedactor(euro);
        var bytes = Encoding.UTF8.GetBytes("token pay€2718secret leaked\n");
        var mid = Encoding.UTF8.GetByteCount("token pay") + 1;
        var first = stream.Push(bytes.AsSpan(0, mid));
        var second = stream.Push(bytes.AsSpan(mid));
        Assert.DoesNotContain("�", first);
        Assert.Equal("token <secret:pay> leaked\n", first + second);
    }

    [Fact]
    public void Releases_an_unfinished_character_on_flush_and_before_a_string_write()
    {
        var stream = new StreamRedactor(Ledger.Of());
        Assert.Equal(
            "\ufffdX\ufffd",
            stream.Push(new byte[] { 0xc3 }) + stream.Push("X") + stream.Push(new byte[] { 0xa9 }) + stream.Flush()
        );
    }
}
