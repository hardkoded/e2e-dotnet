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
/// <c>e2e run</c>. Only the <c>it</c> below applies in part to the in-memory run; the others need the runner command, its reporters and config
/// code, or the redaction of what a reporter prints (#4675).
/// </summary>
[Collection(nameof(ConsoleCollection))]
public sealed class E2ERunRedactsWhatUserCodePrintsOutsideATestTests
{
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
