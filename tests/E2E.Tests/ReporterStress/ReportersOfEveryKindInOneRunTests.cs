// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using E2E.Engine;
using E2E.Reports;
using E2E.Tests.AgentAct;
using E2E.Tests.RunEvents;
using E2E.Tests.ScreenTree;

namespace E2E.Tests.ReporterStress;

/// <summary>
/// Upstream's <c>describe('reporters of every kind in one run')</c> (<c>reporter-stress.test.ts</c>), which drives <c>e2e run</c>. Not ported,
/// since the port has no runner command: "runs hostile reporters beside list without changing the outcome, the report, or what a healthy
/// reporter sees", "takes over from an interactive reporter that breaks mid-run, and loses no output", "refuses two interactive reporters, and
/// an object with only a hook the contract dropped", and "runs fifty reporters at once, each seeing the same stream".
/// </summary>
[Collection(nameof(ConsoleCollection))]
public sealed class ReportersOfEveryKindInOneRunTests
{
    private const string Token = "stress-token-1234";

    /// <summary>
    /// Partial: the in-memory run calls no reporter's <c>onRunFinished</c> or <c>onSummary</c>, and the port does not redact what a reporter
    /// prints itself (#4675), so this checks that what reporters print from <c>onEvent</c> and timers never comes back as <c>output</c>.
    /// </summary>
    [Fact]
    public async Task Partial_Lets_reporters_print_from_onEvent_timers_onRunFinished_and_onSummary_without_feeding_themselves_leaking_a_secret_or_touching_stdout_but_for_a_document()
    {
        var project = RunProject.CreateProject();
        var original = Console.Out;
        await using var written = new StringWriter();
        Console.SetOut(written);
        try
        {
            using var witness = new NoticeCapture();
            var later = new ConcurrentBag<Task>();
            using var echo = E2E.RunEvents.Subscribe(new RunEventSubscriber("echo", runEvent =>
                {
                    if (runEvent.Fact is OutputEvent said)
                    {
                        Console.Write("saw: " + said.Text);
                        later.Add(
                            Task.Run(async () =>
                            {
                                await Task.Yield();
                                Console.WriteLine("later");
                            })
                        );
                    }
                }));

            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("prints", _ =>
                        {
                            Console.Write($"line {Token}\n");
                            return Task.CompletedTask;
                        })],
                    Config = """{ "secrets": { "apiToken": "stress-token-1234" } }""",
                    EngineDefinition = DocumentEngine.Create(CounterPage.World()),
                }
            );
            await Task.WhenAll(later);

            Assert.Equal(E2E.ReportRunStatus.Passed, outcome.Report.Run.Status);
            var outputs = witness.Events.Select(each => each.Fact).OfType<OutputEvent>().Select(said => said.Text);
            Assert.Equal(["line <secret:apiToken>\n"], outputs);
        }
        finally
        {
            Console.SetOut(original);
            project.Cleanup();
        }
    }
}
