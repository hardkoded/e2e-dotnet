// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using E2E.Tests.AgentAct;

namespace E2E.Tests.InProcessStrays;

// A task nobody observed is charged to the attempt in flight of the whole process (upstream runs one test per worker), so no other test runs beside these.
[CollectionDefinition(nameof(InProcessStraysCollection), DisableParallelization = true)]
public sealed class InProcessStraysCollection;

/// <summary>
/// Upstream's <c>describe('an in-process run')</c> in <c>in-process-strays.test.ts</c>, the two rows about a rejection nobody handled. A .NET task that
/// faults unobserved is reported when it is collected, so the tests force the collection where upstream's event loop reports at once. The third test, <c>Fails_the_test_that_left_a_task_with_several_faults_unobserved</c>, is .NET-only: no upstream <c>it</c> covers how a task with several faults finds the test that threw them. Not ported:
/// the host's listeners (so the first row is <c>Partial_</c>) (a .NET host has no process handler to leave behind), and the uncaught-exception and before-any-test rows (a .NET task
/// exception is never fatal).
/// </summary>
[Collection(nameof(InProcessStraysCollection))]
public sealed class AnInProcessRunTests
{
    [Fact]
    public async Task Partial_Fails_the_test_that_left_a_rejection_unhandled_as_a_worker_process_does()
    {
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineDefinition = CounterPage.Engine(CounterPage.World()),
                    Tests = [new InMemoryTest("leaves a rejection behind", async _ =>
                        {
                            await LeakAsync("boom");
                            await Task.Delay(100);
                        }), new InMemoryTest("runs after the rejection", _ => Task.CompletedTask)],
                }
            );

            var left = RunProject.ResultByTitle(outcome, "leaves a rejection behind");
            Assert.Equal(Reports.ResultStatus.Failed, left.Status);
            Assert.Contains("boom", left.Attempts[0].Error!.Message, StringComparison.Ordinal);
            Assert.Equal(
                Reports.ResultStatus.Passed,
                RunProject.ResultByTitle(outcome, "runs after the rejection").Status
            );
            Assert.Empty(outcome.Report.Run.Errors);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Records_a_rejection_between_tests_against_the_last_test_that_finished()
    {
        var project = RunProject.CreateProject();
        try
        {
            var leak = new SuiteHook
            {
                Kind = "afterAll",
                Names = [],
                Fixtures = [],
                Fn = async _ =>
                {
                    await LeakAsync("late");
                    await Task.Delay(100);
                },
            };
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineDefinition = CounterPage.Engine(CounterPage.World()),
                    Tests =
                    [
                        new InMemoryTest("finishes before the leak", _ => Task.CompletedTask)
                        {
                            Scopes = [new InMemoryScope([], [leak], "leaks")],
                        },
                        new InMemoryTest("runs afterwards", _ => Task.CompletedTask),
                    ],
                }
            );

            Assert.Equal(
                Reports.ResultStatus.Passed,
                RunProject.ResultByTitle(outcome, "finishes before the leak").Status
            );
            Assert.Equal(Reports.ResultStatus.Passed, RunProject.ResultByTitle(outcome, "runs afterwards").Status);
            var error = Assert.Single(outcome.Report.Run.Errors);
            Assert.Equal("UNHANDLED_REJECTION", error.Code);
            Assert.Contains("late", error.Message, StringComparison.Ordinal);
            Assert.Equal(RunStatus.Failed, outcome.Status);
            Assert.NotEqual(0, outcome.ExitCode);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Fails_the_test_that_left_a_task_with_several_faults_unobserved()
    {
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineDefinition = CounterPage.Engine(CounterPage.World()),
                    Tests = [new InMemoryTest("leaves two faults behind", async _ =>
                        {
                            await LeakAsync("boom", () =>
                                throw new AggregateException(
                                    new InvalidOperationException("boom"),
                                    new InvalidOperationException("second")
                                )
                            );
                            await Task.Delay(100);
                        })],
                }
            );

            Assert.Equal(
                Reports.ResultStatus.Failed,
                RunProject.ResultByTitle(outcome, "leaves two faults behind").Status
            );
        }
        finally
        {
            project.Cleanup();
        }
    }

    // A faulted task nobody holds: collected, it reports its fault as unobserved.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Task LeakAsync(string message) =>
        LeakAsync(message, () => throw new InvalidOperationException(message));

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task LeakAsync(string message, Action fault)
    {
        var task = Task.Run(fault);
        while (!task.IsCompleted)
        {
            await Task.Delay(5);
        }

        task = null!;
        for (var i = 0; i < 3; i++)
        {
            await Task.Delay(10);
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
    }
}
