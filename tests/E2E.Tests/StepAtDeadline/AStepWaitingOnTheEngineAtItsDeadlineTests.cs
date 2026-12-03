// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;
using E2E.Tests.Core;
using static E2E.Tests.FixturePool.FixturePoolSupport;

namespace E2E.Tests.StepAtDeadline;

/// <summary>
/// Upstream: packages/e2e/tests/integration/step-at-deadline.test.ts, describe('a step waiting on the engine at its deadline'): the <c>beforeAll</c> and <c>afterEach</c>
/// hooks. A step still waiting on the engine when its hook's deadline arrives times the hook out and is cut. The tests that run a test body and an <c>e2e mcp</c> session
/// are not here: the body case needs a test body's own timeout on the in-memory run, and the port has no <c>e2e mcp</c> session host to run a test through.
/// </summary>
public sealed class AStepWaitingOnTheEngineAtItsDeadlineTests
{
    // A locate the app never answers: it ends when its budget does, as an engine's own timer ends it, or when it is cancelled.
    private static async Task Unanswered(TimeSpan budget, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(budget, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw new EngineException(EngineErrorCodes.Cancelled, "locate cancelled");
        }

        throw new EngineException(EngineErrorCodes.OperationTimeout, "locate timed out");
    }

    private static CoreFakeEngine HungEngine() => new() { OnLocate = Unanswered };

    private static IReadOnlyList<TimeSpan> LocateBudgets(CoreFakeEngine engine) =>
        [
            .. engine
                .Operations.Where(operation => operation.Method == "locate")
                .Select(operation => operation.Timeout!.Value),
        ];

    private static InMemoryEngineFixtures WorkerFixtures(CoreFakeEngine engine) =>
        new(["gadget"], EngineIsolation.Worker, () => new Dictionary<string, object?> { ["gadget"] = engine.Gadget });

    [Fact]
    public async Task Times_a_beforeAll_hook_out()
    {
        var engine = HungEngine();
        var hook = new InMemoryScope(
            [
                new SuiteHook
                {
                    Kind = "beforeAll",
                    Names = ["screen"],
                    Fixtures = [],
                    Fn = async values =>
                        await ((Screen)values["screen"]!)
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
                    Engine = engine,
                    EngineFixtures = WorkerFixtures(engine),
                    Config = """{ "timeout": 300, "retries": 0 }""",
                    Tests = [new("never runs", _ => Task.CompletedTask) { Scopes = [hook] }],
                }
            );

            Assert.NotEmpty(LocateBudgets(engine));
            Assert.All(LocateBudgets(engine), budget => Assert.True(budget <= TimeSpan.FromMilliseconds(300)));
            var error = Assert.Single(outcome.Report.Run.Errors);
            Assert.Equal(
                ("HOOK_FAILED", (ErrorPhase?)ErrorPhase.BeforeAll, "beforeAll failed: beforeAll hook timed out"),
                (error.Code, error.Phase, error.Message)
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
        var engine = HungEngine();
        E2ESession? session = null;
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Engine = engine,
                    EngineFixtures = WorkerFixtures(engine),
                    Config = """{ "cleanupTimeout": 300, "retries": 0 }""",
                    Tests = [new("passes, then waits in afterEach", s =>
                        {
                            session = s;
                            return Task.CompletedTask;
                        }) { AfterEach = [() => session!.Screen.GetByRole("button", "Never").WaitForAsync(new LocatorWaitForOptions { Timeout = TimeSpan.FromSeconds(60) })] }],
                }
            );

            Assert.NotEmpty(LocateBudgets(engine));
            Assert.All(LocateBudgets(engine), budget => Assert.True(budget <= TimeSpan.FromMilliseconds(300)));
            var attempt = RunProject.ResultByTitle(outcome, "passes, then waits in afterEach").Attempts[0];
            Assert.Equal("TEST_TIMEOUT", attempt.Error?.Code);
            Assert.Equal(ErrorPhase.AfterEach, attempt.Error?.Phase);
            Assert.Equal("afterEach hook timed out", attempt.Error?.Message);
            var step = Assert.Single(attempt.Steps);
            Assert.Equal(
                ("locator.waitFor", E2E.Reports.StepStatus.Cancelled, "CANCELLED"),
                (step.Api, step.Status, step.Error?.Code)
            );
        }
        finally
        {
            project.Cleanup();
        }
    }
}
