// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
using E2E.Reports;
using E2E.Tests.Core;

namespace E2E.Tests.TestSlow;

/// <summary>
/// Upstream: packages/e2e/tests/integration/test-slow.test.ts, describe('test.slow'): the <c>beforeAll</c> and <c>afterAll</c> hooks. The tests that call it from a body,
/// a <c>beforeEach</c> or an <c>afterEach</c> are in the test frameworks' projects (NUnit, TUnit), which own those phases. The <c>it</c> is <c>Partial_</c>: only its
/// <c>beforeAll</c> and <c>afterAll</c> cases run here, and the in-memory run's report is not a report document, so <c>assertValidReport</c> is not checked.
/// </summary>
public sealed class TestSlowTests
{
    private static SuiteHook Hook(string kind, Func<Task> run) =>
        new()
        {
            Kind = kind,
            Names = [],
            Fixtures = [],
            Fn = _ => run(),
        };

    [Fact]
    public async Task Partial_Triples_the_running_attempts_timeout_from_a_body_or_beforeEach_hook_a_beforeAll_hooks_own_resets_on_retry_and_refuses_afterEach_and_afterAll()
    {
        var twice = new InMemoryScope([Hook("beforeAll", async () =>
                {
                    TestTimeout.SlowRunningTest(null, true);
                    TestTimeout.SlowRunningTest(null, true);
                    // Past the once-tripled 1500 ms, inside a twice-tripled 4500 ms.
                    await Task.Delay(2_500);
                })], [], "slowed twice from beforeAll");
        var once = new InMemoryScope([Hook("beforeAll", async () =>
                {
                    TestTimeout.SlowRunningTest(null, true);
                    // Past the config's 500 ms, inside the tripled 1500 ms.
                    await Task.Delay(900);
                })], [], "slowed from beforeAll");
        var fromAfterAll = new InMemoryScope(
            [],
            [Hook("afterAll", () => Task.Run(() => TestTimeout.SlowRunningTest(null, true)))],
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
                        new("never runs", _ => Task.CompletedTask) { Scopes = [twice] },
                        new("runs after a beforeAll that outlasted the config timeout", _ => Task.CompletedTask)
                        {
                            Scopes = [once],
                        },
                        new("runs before it", _ => Task.CompletedTask) { Scopes = [fromAfterAll] },
                    ],
                }
            );
            Assert.Equal(
                E2E.Reports.ResultStatus.Passed,
                RunProject.ResultByTitle(outcome, "runs after a beforeAll that outlasted the config timeout").Status
            );
            // Slowed once, not twice: the hook times out at 1500 ms, before its 2500 ms sleep ends.
            Assert.Contains(outcome.Report.Run.Errors, error =>
                error.Code == "HOOK_FAILED"
                && error.ScopeId == "slowed twice from beforeAll"
                && error.Message == "beforeAll failed: beforeAll hook timed out"
            );
            Assert.Equal(SkipCause.HookFailed, RunProject.ResultByTitle(outcome, "never runs").Skip?.Cause);
            Assert.Equal(E2E.Reports.ResultStatus.Passed, RunProject.ResultByTitle(outcome, "runs before it").Status);
            Assert.Contains(outcome.Report.Run.Errors, error =>
                error.Code == "HOOK_FAILED"
                && error.Phase == ErrorPhase.AfterAll
                && error.Message.Contains(
                    "Slow() cannot change the timeout from an afterAll hook",
                    StringComparison.Ordinal
                )
            );
        }
        finally
        {
            project.Cleanup();
        }
    }
}
