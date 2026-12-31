// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Cli.Mcp;
using E2E.Cli.Session;
using E2E.Internal;
using SessionOutputType = E2E.Cli.Session.SessionOutput;

namespace E2E.Cli.Tests.SessionOutput;

/// <summary>
/// <c>describe('SessionOutput')</c> of upstream's <c>mcp-output.test.ts</c>. Not ported: "releases a character cut short at
/// shutdown as a replacement character", because the port's <see cref="SessionOutputType"/> takes text from a <see cref="TextWriter"/>,
/// not bytes, so no character is ever cut in the middle.
/// </summary>
public sealed class SessionOutputTests
{
    private const string Token = "mcp-output-token-1";

    private static (SessionOutputType Out, E2E.Internal.SecretLedger Ledger, Func<string> Text) Output()
    {
        var ledger = new E2E.Internal.SecretLedger();
        var written = new System.Text.StringBuilder();
        return (new SessionOutputType(text => written.Append(text), ledger), ledger, () => written.ToString());
    }

    [Fact]
    public async Task Releases_a_held_tail_redacted_once_no_tool_call_is_in_flight()
    {
        var (output, ledger, text) = Output();
        ledger.Add([Secret.Create("apiToken", Token)]);
        var finishOther = new TaskCompletionSource<int>();
        var other = output.DuringCallAsync(() => finishOther.Task);
        await output.DuringCallAsync(() =>
        {
            output.Write(OutputStream.Stdout, $"tail: {Token[..6]}");
            return Task.FromResult(0);
        });
        Assert.DoesNotContain(Token[..6], text());
        output.Write(OutputStream.Stdout, Token[6..]);
        finishOther.SetResult(0);
        await other;
        Assert.Equal("tail: <secret:apiToken>", text());
    }

    [Fact]
    public void Redacts_a_value_split_across_stdout_and_stderr_which_land_on_one_stream()
    {
        var (output, ledger, text) = Output();
        ledger.Add([Secret.Create("apiToken", Token)]);
        output.Write(OutputStream.Stdout, Token[..6]);
        output.Write(OutputStream.Stderr, $"{Token[6..]}\n");
        output.End();
        Assert.Equal("<secret:apiToken>\n", text());
    }

    // .NET-only: ReportFatal has no upstream counterpart (the process dies in the handler, so nothing releases a held line later).
    [Fact]
    public void Writes_a_fatal_report_redacted_at_once()
    {
        var (output, ledger, text) = Output();
        ledger.Add([Secret.Create("apiToken", Token)]);
        output.ReportFatal($"e2e mcp: [error] uncaught: {Token}");
        Assert.Equal("e2e mcp: [error] uncaught: <secret:apiToken>\n", text());
    }

    [Fact]
    public void Puts_its_own_lines_on_a_line_of_their_own_after_an_unfinished_user_line()
    {
        var (output, _, text) = Output();
        output.Write(OutputStream.Stdout, "progress");
        output.Log("e2e mcp: [info] closing");
        output.End();
        Assert.Equal("progress\ne2e mcp: [info] closing\n", text());
    }
}
