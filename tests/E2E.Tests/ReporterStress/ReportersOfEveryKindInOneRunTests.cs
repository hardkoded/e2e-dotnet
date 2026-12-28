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
/// since the port has no runner command: "refuses two interactive reporters, and an object with only a hook the contract dropped", and "runs fifty reporters at
/// once, each seeing the same stream".
/// </summary>
[Collection(nameof(ConsoleCollection))]
public sealed class ReportersOfEveryKindInOneRunTests
{
    private const string Token = "stress-token-1234";

    private const int Lines = 120;

    /// <summary>
    /// Partial: no <c>list</c> reporter in this project, so none of its summary; no async <c>onEvent</c>, thrown string, result that is not an array,
    /// or assignment to an event, none of which C# can write; and one test where upstream runs two and skips a third.
    /// </summary>
    [Fact]
    public async Task Partial_Runs_hostile_reporters_beside_list_without_changing_the_outcome_the_report_or_what_a_healthy_reporter_sees()
    {
        var witnessed = new ConcurrentQueue<RunEvent>();
        var counts = new ConcurrentDictionary<Type, int>();
        var written = "";
        var content = "";
        var clobbered = "";
        var counting = new ActingReporter(
            "counting",
            runEvent => counts.AddOrUpdate(runEvent.Fact.GetType(), 1, (_, count) => count + 1),
            reportFiles: run =>
            {
                written = Path.Combine(run.ProjectRoot, "counts.json");
                return
                [
                    new ReportFileRequest(
                        "counts.json",
                        string.Join(
                            ' ',
                            new[]
                            {
                                typeof(RunStartedEvent),
                                typeof(CollectedEvent),
                                typeof(TestStartedEvent),
                                typeof(TestFinishedEvent),
                                typeof(RunFinishedEvent),
                            }.Select(type => counts.GetValueOrDefault(type))
                        )
                            + " "
                            + run.Status.ToString().ToLowerInvariant(),
                        "Counts"
                    ),
                ];
            }
        );
        Reporter[] hostile =
        [
            new ActingReporter("throws-first", _ => throw new InvalidOperationException("first event")),
            new ActingReporter("throws-on-output", runEvent =>
            {
                if (runEvent.Fact is OutputEvent)
                {
                    throw new InvalidOperationException("no output please");
                }
            }),
            new ActingReporter("bad-files", reportFiles: _ => throw new InvalidOperationException("no files")),
            new ActingReporter("junk-files", reportFiles: _ => [new ReportFileRequest("", "junk")]),
            new ActingReporter("clobbers-report", reportFiles: run =>
            {
                clobbered = run.ReportPath;
                return [new ReportFileRequest(run.ReportPath, "clobbered")];
            }),
            new ActingReporter("junk-rows", rows: () =>
                Task.FromResult<IReadOnlyList<ReporterSummaryRow>?>([
                    new ReporterSummaryRow("Kept", "yes"),
                    new ReporterSummaryRow("no text", ""),
                    null!,
                ])
            ),
            new ActingReporter("rejects-finish", rows: async () =>
            {
                await Task.Yield();
                throw new InvalidOperationException("upload failed");
            }),
            new ActingReporter("throws-summary", onSummary: (_, _) =>
                throw new InvalidOperationException("summary broke")
            ),
            new ActingReporter("rejects-summary", onSummary: async (_, _) =>
            {
                await Task.Yield();
                throw new InvalidOperationException("summary rejected");
            }),
        ];
        var witness = new ActingReporter("witness", witnessed.Enqueue);

        var (outcome, stdout, stderr) = await ReportedRun.RunAsync(
            [counting, .. hostile, witness],
            Token,
            async session =>
            {
                await PrintLines(session);
                Console.Write("half a line, ");
                Console.Write("finished\n");
            },
            () =>
            {
                content = File.ReadAllText(written);
                return Task.CompletedTask;
            },
            endsAgain: false
        );

        Assert.Equal(E2E.RunStatus.Passed, outcome.Status);
        Assert.Equal(E2E.ReportRunStatus.Passed, outcome.Report.Run.Status);
        var warnings = (stdout + "\n" + stderr)
            .Split('\n')
            .Select(line => line.TrimEnd('\r'))
            .Where(line => line.StartsWith("e2e: reporter ", StringComparison.Ordinal))
            .ToList();
        foreach (
            var expected in (string[])
                [
                    "e2e: reporter \"throws-first\" threw on run-started: first event; ignoring it for the rest of the run",
                    "e2e: reporter \"throws-on-output\" threw on output: no output please; ignoring it for the rest of the run",
                    "e2e: reporter \"bad-files\" failed: no files",
                    "e2e: reporter \"junk-files\" returned something other than report files; wrote none",
                    "e2e: reporter \"junk-rows\" returned 2 row(s) without a label and text; dropped",
                    "e2e: reporter \"rejects-finish\" failed: upload failed",
                    "e2e: reporter \"throws-summary\" threw in onSummary: summary broke",
                    "e2e: reporter \"rejects-summary\" threw in onSummary: summary rejected",
                ]
        )
        {
            Assert.Single(warnings, line => line == expected);
        }

        Assert.Contains(warnings, line =>
            line.StartsWith("e2e: reporter \"clobbers-report\" cannot write", StringComparison.Ordinal)
        );
        Assert.NotEmpty(clobbered);
        Assert.Equal("1 1 1 1 1 passed", content);
        Assert.Equal(1, outcome.Report.Run.Summary.Passed);
        Assert.Contains("Counts  counts.json", stdout, StringComparison.Ordinal);
        Assert.Contains("Kept  yes", stdout, StringComparison.Ordinal);

        var seqs = witnessed.Select(runEvent => runEvent.Seq).ToList();
        Assert.Equal(seqs.Order(), seqs);
        Assert.IsType<RunStartedEvent>(witnessed.First().Fact);
        var printed = string.Concat(
            witnessed
                .Select(runEvent => runEvent.Fact)
                .OfType<OutputEvent>()
                .Where(said => said.Pair is not null)
                .Select(said => said.Text)
        );
        Assert.Equal(
            Enumerable.Range(0, Lines).Select(line => $"line {line}"),
            printed.Split('\n').Where(line => line.StartsWith("line ", StringComparison.Ordinal))
        );
        Assert.Contains("half a line, finished\n", printed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Lets_reporters_print_from_onEvent_timers_onRunFinished_and_onSummary_without_feeding_themselves_leaking_a_secret_or_touching_stdout_but_for_a_document()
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
        var echoFinish = new ActingReporter(
            "echo-finish",
            onRunFinished: () => Console.WriteLine($"finishing {Token}"),
            onSummary: (rows, run) =>
            {
                Console.Out.Write($"DOCUMENT {run.Status.ToString().ToLowerInvariant()} {rows.Count}\n");
                return Task.CompletedTask;
            }
        );

        var (outcome, stdout, stderr) = await ReportedRun.RunAsync(
            [witness, echo, echoOutput, echoLater, echoFinish],
            Token,
            PrintLines,
            () => Task.WhenAll(later),
            ownsStreams: true
        );

        Assert.Equal(E2E.RunStatus.Passed, outcome.Status);
        Assert.Matches(@"^DOCUMENT passed \d+\n\z", stdout);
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
