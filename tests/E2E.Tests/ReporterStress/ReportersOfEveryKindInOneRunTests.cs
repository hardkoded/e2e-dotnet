// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using E2E.Reports;
using E2E.Tests.RunUserOutput;
using E2E.Tests.ScreenTree;

namespace E2E.Tests.ReporterStress;

/// <summary>
/// Upstream's <c>describe('reporters of every kind in one run')</c> (<c>reporter-stress.test.ts</c>), which drives <c>e2e run</c>. Not ported,
/// since the port has no runner command: "runs hostile reporters beside list without changing the outcome, the report, or what a healthy
/// reporter sees", "refuses two interactive reporters, and an object with only a hook the contract dropped", and "runs fifty reporters at
/// once, each seeing the same stream".
/// </summary>
[Collection(nameof(ConsoleCollection))]
public sealed class ReportersOfEveryKindInOneRunTests
{
    private const string Token = "stress-token-1234";

    private const int Lines = 120;

    /// <summary>Partial: the port's reporters have no <c>onSummary</c> (#4757), so there is no document on stdout.</summary>
    [Fact]
    public async Task Partial_Lets_reporters_print_from_onEvent_timers_onRunFinished_and_onSummary_without_feeding_themselves_leaking_a_secret_or_touching_stdout_but_for_a_document()
    {
        var witnessed = new ConcurrentQueue<OutputEvent>();
        var later = new ConcurrentBag<Task>();
        var witness = new ActingReporter("witness", runEvent =>
        {
            if (runEvent.Fact is OutputEvent said)
            {
                witnessed.Enqueue(said);
            }
        });
        var echo = new ActingReporter("echo", runEvent =>
            Console.WriteLine(
                $"echo {(runEvent.Fact is OutputEvent ? "output" : runEvent.Fact.GetType().Name)} {Token}"
            )
        );
        var echoOutput = new ActingReporter("echo-output", runEvent =>
        {
            if (runEvent.Fact is OutputEvent said)
            {
                Console.Error.Write("saw: " + said.Text);
            }
        });
        var echoLater = new ActingReporter("echo-later", runEvent =>
        {
            if (runEvent.Fact is OutputEvent)
            {
                later.Add(Task.Run(() => Console.WriteLine($"later {Token}")));
            }
        });
        var echoFinish = new ActingReporter("echo-finish", onRunFinished: () =>
            Console.WriteLine($"finishing {Token}")
        );

        var (outcome, stdout, stderr) = await ReportedRun.RunAsync(
            [witness, echo, echoOutput, echoLater, echoFinish],
            Token,
            PrintLines,
            () => Task.WhenAll(later)
        );

        Assert.Equal(E2E.RunStatus.Passed, outcome.Status);
        var output = stdout + "\n" + stderr;
        Assert.DoesNotContain(Token, output, StringComparison.Ordinal);
        Assert.Contains("finishing <secret:apiToken>", output, StringComparison.Ordinal);
        Assert.Contains("later <secret:apiToken>", stderr, StringComparison.Ordinal);

        var outputs = witnessed.Select(said => said.Text).ToList();
        Assert.DoesNotContain(outputs, text => text.StartsWith("saw: ", StringComparison.Ordinal));
        Assert.DoesNotContain(outputs, text => text.Contains("echo output", StringComparison.Ordinal));
        Assert.Contains(outputs, text =>
            text.Contains("echo TestStartedEvent <secret:apiToken>", StringComparison.Ordinal)
        );
        var lines = stderr.Split('\n').Select(line => line.TrimEnd('\r')).ToList();
        Assert.Single(lines, line => line == "line 7");
        Assert.Single(lines, line => line == "saw: line 7");
    }

    [Fact]
    public async Task Takes_over_from_an_interactive_reporter_that_breaks_mid_run_and_loses_no_output()
    {
        var view = new ActingReporter(
            "view",
            runEvent =>
            {
                if (runEvent.Fact is not OutputEvent said)
                {
                    return;
                }

                if (said.Text == "line 100\n")
                {
                    throw new InvalidOperationException("view broke");
                }

                Console.Write("VIEW " + said.Text);
            },
            interactive: true
        );
        var echo = new ActingReporter("echo", runEvent =>
        {
            if (runEvent.Fact is TestFinishedEvent)
            {
                Console.WriteLine("echo finished");
            }
        });

        var (outcome, stdout, stderr) = await ReportedRun.RunAsync([view, echo], Token, PrintLines);

        Assert.Equal(E2E.RunStatus.Passed, outcome.Status);
        var shown = stdout
            .Split('\n')
            .Where(line => line.StartsWith("VIEW line ", StringComparison.Ordinal))
            .Select(line => line["VIEW ".Length..])
            .ToList();
        var taken = stderr.Split('\n').Where(line => line.StartsWith("line ", StringComparison.Ordinal));
        Assert.Equal(Enumerable.Range(0, Lines).Select(line => $"line {line}"), shown.Concat(taken));
        Assert.Equal(100, shown.Count);
        Assert.Single(stderr.Split('\n'), line =>
            line.Contains("\"view\" threw on output: view broke", StringComparison.Ordinal)
        );
        Assert.Contains("echo finished", stderr, StringComparison.Ordinal);
    }

    private static Task PrintLines(E2ESession session)
    {
        for (var line = 0; line < Lines; line++)
        {
            Console.Write($"line {line}\n");
        }

        return Task.CompletedTask;
    }
}
