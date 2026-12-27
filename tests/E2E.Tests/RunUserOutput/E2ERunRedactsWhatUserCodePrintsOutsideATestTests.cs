// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.AgentAct;
using E2E.Tests.RunEvents;
using E2E.Tests.ScreenTree;

namespace E2E.Tests.RunUserOutput;

/// <summary>
/// Upstream's <c>describe('e2e run redacts what user code prints outside a test')</c> (<c>run-user-output.test.ts</c>), which drives
/// <c>e2e run</c>. Only the two <c>it</c> below apply in part to the in-memory run; the others need the runner command, its reporters and config
/// code, or the redaction of what a reporter prints (#4675).
/// </summary>
[Collection(nameof(ConsoleCollection))]
public sealed class E2ERunRedactsWhatUserCodePrintsOutsideATestTests
{
    /// <summary>
    /// Partial: the in-memory run loads no config code and does not redact what a reporter prints, so this checks what the run itself writes
    /// before any session opened: a configured secret never reaches an <c>output</c> event.
    /// </summary>
    [Fact]
    public void Partial_Redacts_the_config_a_collected_test_file_and_a_reporter_on_stdout_and_stderr()
    {
        const string Token = "startup-token-5678";
        var (standard, error) = (Console.Out, Console.Error);
        using var written = new StringWriter();
        Console.SetOut(written);
        Console.SetError(written);
        try
        {
            using var listening = new NoticeCapture();
            using (OutputCapture.CaptureOutput("web", [E2E.Secret.Create("apiToken", Token)]))
            {
                Console.Write($"test file top level: {Token}\n");
                Console.Error.Write($"and on stderr: {Token}\n");
            }

            var said = listening.Events.Select(each => each.Fact).OfType<E2E.Reports.OutputEvent>().ToList();
            Assert.Equal(
                ["test file top level: <secret:apiToken>\n", "and on stderr: <secret:apiToken>\n"],
                said.Select(each => each.Text)
            );
        }
        finally
        {
            Console.SetOut(standard);
            Console.SetError(error);
        }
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
}
