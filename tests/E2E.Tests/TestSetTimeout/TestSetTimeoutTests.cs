// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
using E2E.Reports;
using E2E.Tests.Core;
using static E2E.Tests.FixturePool.FixturePoolSupport;

namespace E2E.Tests.TestSetTimeout;

/// <summary>
/// Upstream: packages/e2e/tests/integration/test-set-timeout.test.ts, describe('test.setTimeout'): the <c>beforeAll</c> and <c>afterAll</c> hooks and the worker fixture
/// teardown. The tests that call it from a body, a <c>beforeEach</c> or an <c>afterEach</c> are in the test frameworks' projects (NUnit, TUnit), which own those phases.
/// The first <c>it</c> is <c>Partial_</c>: only its <c>beforeAll</c> and <c>afterAll</c> cases run here, and the in-memory run's report is not a report document, so
/// <c>assertValidReport</c> is not checked. The second is <c>Partial_</c> too: the fake engine records no timeout for a click, so the test
/// checks that the click runs after the config's 500 ms, and does not read each call's <c>timeoutMs</c> (the moved budget is not asserted).
/// </summary>
public sealed class TestSetTimeoutTests
{
    private static void SetTimeout(TimeSpan timeout) => TestTimeout.SetRunningTestTimeout(null, timeout);

    private static SuiteHook Hook(string kind, Func<Task> run) =>
        new()
        {
            Kind = kind,
            Names = [],
            Fixtures = [],
            Fn = _ => run(),
        };

    [Fact]
    public async Task Partial_Replaces_the_running_attempts_timeout_from_a_body_or_beforeEach_hook_a_beforeAll_hooks_own_and_refuses_afterEach_afterAll_and_bad_values()
    {
        var raised = new InMemoryScope([Hook("beforeAll", async () =>
                {
                    SetTimeout(TimeSpan.FromSeconds(10));
                    await Task.Delay(900);
                })], [], "raised from beforeAll");
        var lowered = new InMemoryScope([Hook("beforeAll", async () =>
                {
                    SetTimeout(TimeSpan.FromMilliseconds(100));
                    // Inside the config's 500 ms, so only the lowered 100 ms times it out.
                    await Task.Delay(300);
                })], [], "lowered from beforeAll");
        var fromAfterAll = new InMemoryScope(
            [],
            [Hook("afterAll", () => Task.Run(() => SetTimeout(TimeSpan.FromSeconds(10))))],
            "from afterAll"
        );
        var project = RunProject.CreateProject();
        try
        {
            // Every hook and test without its own timeout gets the config's 500 ms.
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(new CoreFakeEngine()),
                    Config = """{ "timeout": 500 }""",
                    Tests =
                    [
                        new("runs after a beforeAll that outlasted the config timeout", _ => Task.CompletedTask)
                        {
                            Scopes = [raised],
                        },
                        new("never runs", _ => Task.CompletedTask) { Scopes = [lowered] },
                        new("runs before it", _ => Task.CompletedTask) { Scopes = [fromAfterAll] },
                    ],
                }
            );
            Assert.Equal(
                E2E.Reports.ResultStatus.Passed,
                RunProject.ResultByTitle(outcome, "runs after a beforeAll that outlasted the config timeout").Status
            );
            var hookErrors = outcome
                .Report.Run.Errors.Select(error => (error.Code, error.Phase, error.Message))
                .ToList();
            Assert.Contains(
                ("HOOK_FAILED", (ErrorPhase?)ErrorPhase.BeforeAll, "beforeAll failed: beforeAll hook timed out"),
                hookErrors
            );
            Assert.NotEqual(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(outcome, "never runs").Status);
            Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(outcome, "runs before it").Status);
            Assert.Contains(hookErrors, error =>
                error.Code == "HOOK_FAILED"
                && error.Phase == ErrorPhase.AfterAll
                && error.Message.Contains("cannot change the timeout from an afterAll hook", StringComparison.Ordinal)
            );
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task Partial_Moves_the_budget_of_the_engine_attempt_a_beforeAll_runs_in_and_refuses_a_worker_fixture_teardown()
    {
        var engine = new CoreFakeEngine();
        var fixtures = new InMemoryEngineFixtures(["gadget"], EngineIsolation.Worker, () =>
            new Dictionary<string, object?> { ["gadget"] = engine.Gadget }
        );
        var kept = Fixture(
            "kept",
            async (_, use) =>
            {
                await use("kept");
                SetTimeout(TimeSpan.FromSeconds(10));
            },
            new FixtureOptions(Scope: FixtureScope.Worker)
        );
        // The click runs on the hook's attempt budget, which the raise moves past the config's 500 ms.
        var seeds = new InMemoryScope(
            [
                new SuiteHook
                {
                    Kind = "beforeAll",
                    Names = ["screen"],
                    Fixtures = [],
                    Fn = async values =>
                    {
                        SetTimeout(TimeSpan.FromSeconds(60));
                        await Task.Delay(700);
                        await ((Screen)values["screen"]!).GetByRole("button", "Submit").ClickAsync();
                    },
                },
            ],
            [],
            "seeds through the device"
        );
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(engine),
                    EngineFixtures = fixtures,
                    Config = """{ "timeout": 500, "actionTimeout": 5000, "retries": 0 }""",
                    Tests =
                    [
                        new("runs after the seeding", _ => Task.CompletedTask)
                        {
                            Scopes = [seeds],
                            WorkerFixtures = [kept],
                            Names = ["kept"],
                        },
                    ],
                }
            );
            Assert.Equal(
                E2E.Reports.ResultStatus.Passed,
                RunProject.ResultByTitle(outcome, "runs after the seeding").Status
            );
            // The click came after the config's 500 ms; the fake engine records no timeout for it.
            Assert.Single(engine.Performed);
            var errors = outcome.Report.Run.Errors.ToList();
            var error = Assert.Single(errors);
            Assert.Equal("INVALID_ARGUMENT", error.Code);
            Assert.Equal(ErrorPhase.Cleanup, error.Phase);
            Assert.Contains("cannot change the timeout from a worker fixture \"kept\" teardown", error.Message);
        }
        finally
        {
            project.Cleanup();
        }
    }
}
