// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;
using E2E.Tests.AgentAct;
using E2E.Tests.RunEvents;
using E2E.Tests.ScreenTree;

namespace E2E.Tests.RunUserOutput;

/// <summary>
/// Upstream's <c>describe('e2e run redacts what user code prints outside a test')</c> (<c>run-user-output.test.ts</c>), which drives
/// <c>e2e run</c>: here the in-memory run beside the run's reporters (<see cref="ReportedRun"/>). Not ported: the <c>it</c> that need the
/// <c>--reporter json</c> document, an embedded <c>run</c>, writes with a byte encoding, or a config that runs code, and
/// "keeps attached project tool output out of the run and report", which needs a held test.
/// </summary>
[Collection(nameof(ConsoleCollection))]
public sealed class E2ERunRedactsWhatUserCodePrintsOutsideATestTests
{
    private const string Token = "run-output-token-42";

    /// <summary>
    /// Partial: the in-memory run loads no config code, and the unfinished line upstream's process prints as it exits cannot be seen from inside
    /// the test process. A reporter's task stands for the <c>beforeExit</c> handler, and an agent tool factory
    /// stands for the config's code: it runs before any session opens, so only the run's configured secrets can redact what it prints.
    /// </summary>
    [Fact]
    public async Task Partial_Redacts_the_config_a_collected_test_file_and_a_reporter_on_stdout_and_stderr()
    {
        const string FactoryToken = "factory-token-9012";
        var project = RunProject.CreateProject();
        var (standard, error) = (Console.Out, Console.Error);
        await using var written = new StringWriter();
        Console.SetOut(written);
        Console.SetError(written);
        try
        {
            using var listening = new NoticeCapture();

            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("never runs", _ => Task.CompletedTask)],
                    Agents = new Dictionary<string, AgentOptions>
                    {
                        ["default"] = new AgentOptions
                        {
                            ToolFactories = new Dictionary<string, AgentToolFactory>
                            {
                                ["say"] = _ =>
                                {
                                    Console.Write($"factory: {FactoryToken}\n");
                                    Console.Error.Write($"and on stderr: {FactoryToken}\n");
                                    throw new InvalidOperationException("no tool");
                                },
                            },
                        },
                    },
                    Config = """{ "secrets": { "apiToken": "factory-token-9012" } }""",
                    EngineDefinition = DocumentEngine.Create(CounterPage.World()),
                }
            );

            var events = listening.Events.Select(each => each.Fact).ToList();
            Assert.NotEqual(0, outcome.ExitCode);
            Assert.DoesNotContain(events, fact => fact is E2E.Reports.TestStartedEvent);
            Assert.Equal(
                ["factory: <secret:apiToken>\n", "and on stderr: <secret:apiToken>\n"],
                events.OfType<E2E.Reports.OutputEvent>().Select(said => said.Text)
            );
        }
        finally
        {
            Console.SetOut(standard);
            Console.SetError(error);
            project.Cleanup();
        }

        await RedactsWhatAReporterPrintsAsync();
    }

    /// <summary>The reporters of the in-memory run stand for upstream's <c>--reporter junit</c> beside <c>tap</c>.</summary>
    [Fact]
    public async Task Lets_any_reporter_print_a_document_to_stdout_from_onSummary_redacted()
    {
        var tap = new ActingReporter("tap", onSummary: (_, _) =>
        {
            Console.Out.Write($"TAP version 14\n# {Token}\n");
            return Task.CompletedTask;
        });

        var (outcome, stdout, _) = await ReportedRun.RunAsync(
            [tap],
            Token,
            _ =>
            {
                Console.Write($"test body: {Token}\n");
                return Task.CompletedTask;
            },
            ownsStreams: true
        );

        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal("TAP version 14\n# <secret:apiToken>\n", stdout);
    }

    /// <summary>Partial: the in-memory run has no <c>--reporter</c> flag; a listener that shows nothing stands for upstream's <c>junit</c>.</summary>
    [Fact]
    public async Task Partial_Prints_a_test_body_on_stderr_without_an_interactive_reporter_leaving_stdout_alone()
    {
        var project = RunProject.CreateProject();
        var (standard, error) = (Console.Out, Console.Error);
        await using var stdout = new StringWriter();
        await using var stderr = new StringWriter();
        Console.SetOut(stdout);
        Console.SetError(stderr);
        try
        {
            using var listening = new NoticeCapture();

            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("prints", _ =>
                        {
                            // Split, so only a redaction across writes catches it.
                            Console.Write("test body: stress-token-");
                            Console.Write("1234\n");
                            return Task.CompletedTask;
                        })],
                    Config = """{ "secrets": { "apiToken": "stress-token-1234" } }""",
                    EngineDefinition = DocumentEngine.Create(CounterPage.World()),
                }
            );

            Assert.Equal(E2E.ReportRunStatus.Passed, outcome.Report.Run.Status);
            Assert.Contains("test body: <secret:apiToken>\n", stderr.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain("test body", stdout.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain("stress-token-1234", stdout + "\n" + stderr, StringComparison.Ordinal);
            Assert.DoesNotContain("stress-token-\n", stderr.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Console.SetOut(standard);
            Console.SetError(error);
            project.Cleanup();
        }
    }

    /// <summary>Partial: no <c>list</c> reporter in this project, and no <c>pair</c> from a test file's top level, which the port does not have.</summary>
    [Fact]
    public async Task Partial_Hands_output_to_every_reporter_as_an_event_beside_list_with_where_it_came_from()
    {
        var mirrored = new System.Collections.Concurrent.ConcurrentQueue<OutputEvent>();
        var mirror = new ActingReporter("mirror", runEvent =>
        {
            if (runEvent.Fact is OutputEvent said)
            {
                mirrored.Enqueue(said);
            }
        });
        var chatty = new ActingReporter("chatty", runEvent =>
        {
            if (runEvent.Fact is TestStartedEvent)
            {
                Console.Write($"reporter: {Token}\n");
            }
        });

        var (outcome, _, stderr) = await ReportedRun.RunAsync([mirror, chatty], Token, _ =>
        {
            Console.Write($"test body: {Token}\n");
            return Task.CompletedTask;
        });

        Assert.Equal(0, outcome.ExitCode);
        Assert.Contains(new OutputEvent(null, null, OutputStream.Stdout, "reporter: <secret:apiToken>\n"), mirrored);
        var body = Assert.Single(mirrored, said => said.Text == "test body: <secret:apiToken>\n");
        Assert.NotNull(body.Target);
        Assert.Equal(0, body.Pair?.Repeat);
        Assert.DoesNotContain(mirrored, said => said.Text.Contains(Token, StringComparison.Ordinal));
        Assert.Contains("reporter: <secret:apiToken>\n", stderr, StringComparison.Ordinal);
        Assert.Contains("test body: <secret:apiToken>\n", stderr, StringComparison.Ordinal);
    }

    /// <summary>
    /// Partial: an interactive reporter that prints nothing stands for upstream's <c>list</c>, and no interactive reporter for its
    /// <c>junit</c>.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Partial_Shows_what_a_reporter_prints_while_it_is_handed_output_through_list_once_and_in_order_without_it(
        bool listed
    )
    {
        const string Saw = "LOGGER saw test body: <secret:apiToken>\n";
        var handed = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var view = new ActingReporter(
            "view",
            runEvent =>
            {
                if (runEvent.Fact is OutputEvent { Target: null } said)
                {
                    handed.Enqueue(said.Text);
                }
            },
            interactive: listed
        );
        var logger = new ActingReporter("logger", runEvent =>
        {
            if (runEvent.Fact is OutputEvent { Target: not null } said)
            {
                Console.Write("LOGGER saw " + said.Text);
            }
        });

        var (outcome, stdout, stderr) = await ReportedRun.RunAsync(listed ? [view, logger] : [logger], Token, _ =>
        {
            Console.Write($"test body: {Token}\n");
            return Task.CompletedTask;
        });

        Assert.Equal(0, outcome.ExitCode);
        if (listed)
        {
            Assert.Equal([Saw], handed);
            Assert.DoesNotContain("LOGGER saw", stdout + stderr, StringComparison.Ordinal);
        }
        else
        {
            var lines = stderr.Split('\n');
            Assert.Single(lines, line => line == Saw.TrimEnd('\n'));
            var body = Array.IndexOf(lines, "test body: <secret:apiToken>");
            Assert.True(body > -1);
            Assert.True(body < Array.IndexOf(lines, Saw.TrimEnd('\n')));
        }
    }

    /// <summary>Partial: the in-memory run has no <c>--reporter json</c>, so nothing reserves stdout for a document.</summary>
    [Fact]
    public async Task Partial_Still_prints_output_itself_on_stderr_when_no_interactive_reporter_shows_it_whoever_else_records_it()
    {
        var mirrored = new System.Collections.Concurrent.ConcurrentQueue<OutputEvent>();
        var echoes = new System.Collections.Concurrent.ConcurrentBag<Task>();
        var mirror = new ActingReporter("mirror", runEvent =>
        {
            if (runEvent.Fact is OutputEvent said)
            {
                mirrored.Enqueue(said);
                echoes.Add(Task.Run(() => Console.Write("echo\n")));
            }
        });

        var (outcome, stdout, stderr) = await ReportedRun.RunAsync(
            [mirror],
            Token,
            _ =>
            {
                Console.Write($"test body: {Token}\n");
                return Task.CompletedTask;
            },
            () => Task.WhenAll(echoes)
        );

        Assert.Equal(0, outcome.ExitCode);
        Assert.Contains("test body: <secret:apiToken>\n", stderr, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, stdout + stderr, StringComparison.Ordinal);
        Assert.NotNull(Assert.Single(mirrored, said => said.Text == "test body: <secret:apiToken>\n").Target);
        Assert.DoesNotContain(mirrored, said => said.Text == "echo\n");
        Assert.Contains("echo\n", stderr, StringComparison.Ordinal);
    }

    /// <summary>Partial: the port has no test file top level, so the line it names is printed by the test body.</summary>
    [Fact]
    public async Task Partial_Prints_output_itself_the_write_that_broke_it_included_once_the_interactive_reporter_throws()
    {
        var mirrored = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var mirror = new ActingReporter("mirror", runEvent =>
        {
            if (runEvent.Fact is OutputEvent { Target: null } said)
            {
                mirrored.Enqueue(said.Text);
            }
        });
        var broken = new ActingReporter(
            "broken-view",
            runEvent =>
            {
                if (runEvent.Fact is OutputEvent said && said.Text.StartsWith("test file", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("VIEW_BOOM");
                }
            },
            interactive: true
        );

        var (outcome, stdout, stderr) = await ReportedRun.RunAsync([broken, mirror], Token, _ =>
        {
            Console.Write($"test file top level: {Token}\n");
            Console.Write($"test body: {Token}\n");
            return Task.CompletedTask;
        });

        Assert.Equal(0, outcome.ExitCode);
        Assert.Contains(
            "e2e: reporter \"broken-view\" threw on output: VIEW_BOOM; ignoring it for the rest of the run",
            stderr,
            StringComparison.Ordinal
        );
        // Upstream writes the warning through its captured output, so the run's reporters are told it.
        Assert.Contains(mirrored, text =>
            text.StartsWith("e2e: reporter \"broken-view\" threw", StringComparison.Ordinal)
        );
        Assert.Contains("test file top level: <secret:apiToken>\n", stderr, StringComparison.Ordinal);
        Assert.Contains("test body: <secret:apiToken>\n", stderr, StringComparison.Ordinal);
        Assert.DoesNotContain("test body", stdout, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, stdout + stderr, StringComparison.Ordinal);
    }

    // The reporter's lines of "redacts the config, a collected test file, and a reporter on stdout and stderr".
    private static async Task RedactsWhatAReporterPrintsAsync()
    {
        var timer = new TaskCompletionSource();
        var runOver = new TaskCompletionSource();
        Task? leftRunning = null;
        var chatty = new ActingReporter(
            "chatty",
            runEvent =>
            {
                if (runEvent.Fact is RunFinishedEvent)
                {
                    Console.Write($"reporter unfinished: {Token}");
                }
                else if (runEvent.Fact is TestStartedEvent)
                {
                    Console.WriteLine($"reporter onEvent: {Token}");
                }
            },
            () =>
            {
                Console.Error.WriteLine($"reporter onRunFinished: {Token}");
                _ = Task.Run(async () =>
                {
                    await Task.Delay(50);
                    Console.Error.WriteLine($"reporter timer: {Token}");
                    timer.SetResult();
                });
                leftRunning ??= Task.Run(async () =>
                {
                    await runOver.Task;
                    Console.Write("after the run: run-output-");
                    Console.Write("token-42\n");
                });
            }
        );

        var failing = new ActingReporter("failing", onRunFinished: () =>
            throw new InvalidOperationException($"upload refused {Token}")
        );

        var (outcome, stdout, stderr) = await ReportedRun.RunAsync(
            [chatty, failing],
            Token,
            _ =>
            {
                Console.WriteLine($"test body: {Token}");
                return Task.CompletedTask;
            },
            () => timer.Task,
            () =>
            {
                runOver.SetResult();
                return leftRunning!;
            }
        );

        Assert.Equal(0, outcome.ExitCode);
        var output = stdout + "\n" + stderr;
        Assert.DoesNotContain(Token, output, StringComparison.Ordinal);
        foreach (
            var line in new[]
            {
                "reporter onEvent: <secret:apiToken>",
                "reporter onRunFinished: <secret:apiToken>",
                "reporter unfinished: <secret:apiToken>",
                "test body: <secret:apiToken>",
                "reporter timer: <secret:apiToken>",
                "after the run: <secret:apiToken>",
                "e2e: reporter \"failing\" failed: upload refused <secret:apiToken>",
            }
        )
        {
            Assert.Contains(line, output, StringComparison.Ordinal);
        }
    }
}
