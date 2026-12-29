// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;
using E2E.Reports;

namespace E2E.Tests.ProcessOutput;

/// <summary>
/// Upstream's <c>describe('RunnerOutput')</c> (<c>process-output.test.ts</c>). Not ported: the config load's <c>it</c>, since a JSON config
/// prints nothing, and the <c>it</c> about Node 22's async-local stores.
/// </summary>
public sealed class RunnerOutputTests
{
    private const string Token = "runner-output-token-1";

    [Fact]
    public void Redacts_a_value_split_across_writes_and_releases_an_unfinished_line_at_the_end()
    {
        var (output, ledger, stdout, _) = Output();
        ledger.Add([Secret.Create("apiToken", Token)]);
        output.Write(OutputStream.Stdout, $"split: {Token[..8]}");
        output.Write(OutputStream.Stdout, $"{Token[8..]}\nno newline: {Token}");
        Assert.Equal("split: <secret:apiToken>\n", stdout.ToString());
        output.End();
        Assert.Equal("split: <secret:apiToken>\nno newline: <secret:apiToken>", stdout.ToString());
    }

    [Fact]
    public void Shows_output_through_a_view_while_one_is_attached_releases_its_unfinished_lines_to_it_on_detach_and_fires_every_callback()
    {
        var (output, ledger, stdout, _) = Output();
        ledger.Add([Secret.Create("apiToken", Token)]);
        var shown = new List<string>();
        output.ShowThrough(
            new View(
                (stream, text) => shown.Add($"{Name(stream)}:{text}"),
                (stream, text) => shown.Add($"handed {Name(stream)}:{text}"),
                () => shown.Add("end")
            )
        );
        var called = 0;
        output.Write(OutputStream.Stderr, $"reporter: {Token}\n", () => called += 1);
        output.Write(OutputStream.Stdout, $"unfinished {Token}", () => called += 1);
        output.PrintLine("a line of the runner");
        using (output.PassingAs(OutputPassing.Redacted))
        {
            output.Write(OutputStream.Stdout, $"handed {Token}\n", () => called += 1);
        }

        output.ShowThrough(null);
        output.Write(OutputStream.Stdout, "after\n", () => called += 1);

        Assert.Equal(
            [
                "stderr:reporter: <secret:apiToken>\n",
                "stdout:a line of the runner\n",
                "handed stdout:handed <secret:apiToken>\n",
                "stdout:unfinished <secret:apiToken>",
                "end",
            ],
            shown
        );
        Assert.Equal("after\n", stdout.ToString());
        Assert.Equal(4, called);
    }

    [Fact]
    public void Keeps_how_each_output_passes_where_two_outputs_nest()
    {
        var first = Output();
        var second = Output();
        var shown = new List<string>();
        first.Out.ShowThrough(
            new View((_, text) => shown.Add($"shown {text}"), (_, text) => shown.Add($"handed {text}"), () => { })
        );
        using (second.Out.PassingAs(OutputPassing.Document))
        {
            first.Out.Write(OutputStream.Stdout, "beside the second\n");
        }

        using (first.Out.PassingAs(OutputPassing.Redacted))
        using (second.Out.PassingAs(OutputPassing.Document))
        {
            first.Out.Write(OutputStream.Stdout, "to the first\n");
            second.Out.Write(OutputStream.Stdout, "to the second\n");
        }

        first.Out.Write(OutputStream.Stdout, "outside\n");

        Assert.Equal(["shown beside the second\n", "handed to the first\n", "shown outside\n"], shown);
        Assert.Equal("", first.Stdout.ToString());
        Assert.Equal("to the second\n", second.Stdout.ToString());
    }

    private static (
        RunnerOutput Out,
        E2E.Internal.SecretLedger Ledger,
        StringWriter Stdout,
        StringWriter Stderr
    ) Output()
    {
        var ledger = new E2E.Internal.SecretLedger();
        var (stdout, stderr) = (new StringWriter(), new StringWriter());
        return (new RunnerOutput(stdout, stderr, ledger), ledger, stdout, stderr);
    }

    private static string Name(OutputStream stream) => stream == OutputStream.Stdout ? "stdout" : "stderr";

    private sealed class View(Action<OutputStream, string> show, Action<OutputStream, string> showHanded, Action end)
        : IOutputView
    {
        public void Show(OutputStream stream, string text) => show(stream, text);

        public void ShowHanded(OutputStream stream, string text) => showHanded(stream, text);

        public void End() => end();
    }
}
