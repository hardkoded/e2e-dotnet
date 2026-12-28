// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;
using E2E.Tests.AgentAct;
using E2E.Tests.ScreenTree;

namespace E2E.Tests.RunUserOutput;

/// <summary>
/// Test helper: the in-memory run beside <see cref="HostRun"/>'s reporters, standing for upstream's <c>e2e run</c> of a project with those
/// reporters in its config, then their last hooks, with what reached stdout and stderr. Its callers are in <see cref="ConsoleCollection"/>.
/// </summary>
internal static class ReportedRun
{
    public static async Task<(RunOutcome Outcome, string Stdout, string Stderr)> RunAsync(
        IReadOnlyList<Reporter> reporters,
        string token,
        Func<E2ESession, Task> body,
        Func<Task>? after = null,
        Func<Task>? afterRun = null,
        bool ownsStreams = false,
        bool endsAgain = true
    )
    {
        var project = RunProject.CreateProject();
        var (standard, error) = (Console.Out, Console.Error);
        await using var stdout = new StringWriter();
        await using var stderr = new StringWriter();
        Console.SetOut(stdout);
        Console.SetError(stderr);
        try
        {
            var config = $$"""{ "secrets": { "apiToken": "{{token}}" } }""";
            var path = Path.Combine(project.Dir, "secrets.json");
            await File.WriteAllTextAsync(path, config);
            RunOutcome outcome;
            using (HostRun.Begin(reporters, E2EConfig.Load(path).AllSecrets, ownsStreams))
            {
                outcome = await RunProject.RunExistingAsync(
                    project,
                    new RunProjectOptions
                    {
                        Tests = [new InMemoryTest("prints", body)],
                        Config = config,
                        EngineDefinition = DocumentEngine.Create(CounterPage.World()),
                    }
                );
                // The run's end, as `HostRun.FinishAsync` tells it for its own reports, after the one the in-memory run told itself.
                if (endsAgain)
                {
                    E2E.RunEvents.Emit(
                        new RunFinishedEvent { Status = outcome.Report.Run.Status, ExitCode = outcome.ExitCode }
                    );
                }

                RunnerOutput.Process?.Release();
                E2E.RunEvents.Flush();
                await Runner.FinishReportersAsync(
                    reporters,
                    new FinishedRun(
                        outcome.Report,
                        outcome.Report.Run.Status,
                        outcome.ExitCode,
                        project.Dir,
                        Path.Combine(project.Dir, "report.json"),
                        ""
                    ),
                    Runner.ReporterTimeout,
                    CancellationToken.None,
                    RunnerOutput.Process
                );
                if (after is not null)
                {
                    await after();
                }

                E2E.RunEvents.Flush();
            }

            if (afterRun is not null)
            {
                await afterRun();
            }

            return (outcome, stdout.ToString(), stderr.ToString());
        }
        finally
        {
            Console.SetOut(standard);
            Console.SetError(error);
            project.Cleanup();
        }
    }
}
