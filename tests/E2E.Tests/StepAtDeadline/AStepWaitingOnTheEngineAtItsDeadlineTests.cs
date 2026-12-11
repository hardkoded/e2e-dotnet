// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.Core;

namespace E2E.Tests.StepAtDeadline;

/// <summary>
/// Upstream: packages/e2e/tests/integration/step-at-deadline.test.ts, describe('a step waiting on the engine at its deadline'): a step still waiting on the
/// engine when its phase's deadline arrives. The engine call gets what is left of the phase as its budget, so it ends on its own timer at the same instant as
/// the phase's timeout; whichever fires first, the phase timed out and the step was cut. The first three <c>it</c>s run through the project runner (a test body, a
/// <c>beforeAll</c> hook, an <c>afterEach</c> hook). "times out a test an e2e mcp session runs" is <c>E2E.NUnit.Tests/StepAtDeadline</c>: a test of the
/// test assembly is what <c>open_session</c> runs, and NUnit owns it.
/// </summary>
public sealed class AStepWaitingOnTheEngineAtItsDeadlineTests
{
    private const int Rounds = 5;

    /// <summary>
    /// A locate the app never answers: it ends when its call's signal aborts, as cancelled. Upstream's <c>unanswered</c>
    /// (<c>step-at-deadline.test.ts</c>) has no timer of its own; the budget timer this fake used to run raced the phase's
    /// cancellation for the same instant and turned the step's <c>CANCELLED</c> into <c>ACTION_FAILED</c> on some runs (#3246).
    /// </summary>
    private static async Task<IReadOnlyList<SemanticNode>> UnansweredAsync(
        LocatorExpression expression,
        OperationContext operation
    )
    {
        try
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, operation.Signal);
        }
        catch (OperationCanceledException)
        {
            throw new EngineException("CANCELLED", "locate cancelled");
        }

        throw new InvalidOperationException("A locate that is never answered ends only by cancellation.");
    }

    /// <summary>Upstream's fake engine <c>fixtures: true, isolation: 'worker'</c>.</summary>
    private static InMemoryEngineFixtures WorkerFixtures(CoreFakeEngine fake) =>
        new(["gadget"], EngineIsolation.Worker, () => new Dictionary<string, object?> { ["gadget"] = fake.Gadget });

    private static CoreFakeEngine HungEngine() => new(locate: true) { OnLocate = UnansweredAsync };

    /// <summary>The budgets the engine's locate calls were handed.</summary>
    private static List<TimeSpan> LocateBudgets(CoreFakeEngine fake) =>
        [
            .. fake
                .Operations.Where(operation => operation.Method == "locate")
                .Select(operation => operation.Timeout!.Value),
        ];

    private static Task NeverAsync(E2ESession session) =>
        session
            .Screen.GetByRole("button", "Never")
            .WaitForAsync(new LocatorWaitForOptions { Timeout = TimeSpan.FromSeconds(60) });

    [Fact]
    public async Task Times_the_test_out_and_cancels_the_step()
    {
        var fake = HungEngine();
        var tests = Enumerable
            .Range(1, Rounds)
            .Select(round => new InMemoryTest($"waits past its timeout, round {round}", session =>
                session.Scope.Steps.GroupAsync<object?>("Wait for a button", async () =>
                {
                    await NeverAsync(session);
                    return null;
                })
            )
            {
                Timeout = TimeSpan.FromMilliseconds(300),
            })
            .ToList();
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(fake),
                    Tests = tests,
                    Config = """{ "retries": 0 }""",
                }
            );
            // The premise: the call ran on what was left of the test, not on the step's own 60 s.
            Assert.True(LocateBudgets(fake).Count >= Rounds);
            foreach (var budget in LocateBudgets(fake))
            {
                Assert.True(budget <= TimeSpan.FromMilliseconds(300), $"budget {budget}");
            }

            for (var round = 1; round <= Rounds; round++)
            {
                var result = RunProject.ResultByTitle(outcome, $"waits past its timeout, round {round}");
                var attempt = result.Attempts[0];
                Assert.True(result.Status == E2E.Reports.ResultStatus.TimedOut, attempt.Error?.Message);
                Assert.Equal("TEST_TIMEOUT", attempt.Error?.Code);
                Assert.Equal(
                    [
                        ("test.step", E2E.Reports.StepStatus.Cancelled, (string?)null),
                        ("locator.waitFor", E2E.Reports.StepStatus.Cancelled, "CANCELLED"),
                    ],
                    attempt.Steps.Select(step => (step.Api, step.Status, step.Error?.Code))
                );
            }
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Times_a_beforeAll_hook_out()
    {
        var fake = HungEngine();
        var scope = new InMemoryScope(
            [
                new SuiteHook
                {
                    Kind = "beforeAll",
                    Names = ["screen"],
                    Fixtures = [],
                    Fn = values =>
                        ((Screen)values["screen"]!)
                            .GetByRole("button", "Never")
                            .WaitForAsync(new LocatorWaitForOptions { Timeout = TimeSpan.FromSeconds(60) }),
                },
            ],
            []
        );
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(fake),
                    EngineFixtures = WorkerFixtures(fake),
                    Tests = [new("never runs", _ => Task.CompletedTask) { Scopes = [scope] }],
                    Config = """{ "timeout": 300, "retries": 0 }""",
                }
            );
            foreach (var budget in LocateBudgets(fake))
            {
                Assert.True(budget <= TimeSpan.FromMilliseconds(300), $"budget {budget}");
            }

            Assert.Equal(
                [
                    (
                        "HOOK_FAILED",
                        (E2E.Reports.ErrorPhase?)E2E.Reports.ErrorPhase.BeforeAll,
                        "beforeAll failed: beforeAll hook timed out"
                    ),
                ],
                outcome.Report.Run.Errors.Select(error => (error.Code, error.Phase, error.Message))
            );
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Times_an_afterEach_hook_out()
    {
        var fake = HungEngine();
        E2ESession? session = null;
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(fake),
                    Tests = [new("passes, then waits in afterEach", current =>
                        {
                            session = current;
                            return Task.CompletedTask;
                        }) { Scopes = [new InMemoryScope([], []) { AfterEach = [new TestHook { Kind = "afterEach", Fn = _ => NeverAsync(session!) }] }] }],
                    Config = """{ "cleanupTimeout": 300, "retries": 0 }""",
                }
            );
            foreach (var budget in LocateBudgets(fake))
            {
                Assert.True(budget <= TimeSpan.FromMilliseconds(300), $"budget {budget}");
            }

            var attempt = RunProject.ResultByTitle(outcome, "passes, then waits in afterEach").Attempts[0];
            Assert.Equal("TEST_TIMEOUT", attempt.Error?.Code);
            Assert.Equal(E2E.Reports.ErrorPhase.AfterEach, attempt.Error?.Phase);
            Assert.Equal("afterEach hook timed out", attempt.Error?.Message);
            Assert.Equal(
                [("locator.waitFor", E2E.Reports.StepStatus.Cancelled, "CANCELLED")],
                attempt.Steps.Select(step => (step.Api, step.Status, step.Error?.Code))
            );
        }
        finally
        {
            project.Cleanup();
        }
    }
}
