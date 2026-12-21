// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.NUnit.Tests.McpTestRun;

namespace E2E.NUnit.Tests.StepAtDeadline;

/// <summary>
/// Upstream: packages/e2e/tests/integration/step-at-deadline.test.ts, describe('a step waiting on the engine at its deadline'): "times out a test an e2e mcp session runs".
/// The other three <c>it</c>s are <c>E2E.Tests/StepAtDeadline</c>, which runs the project runner. The timeout is 5 s where upstream's is 300 ms (the port's clock
/// starts before the engine launches), so the opening text names 5000 ms and 2 steps (the test opens the app first, which the port's screen needs), and the budget each locate call was handed is read against it.
/// </summary>
public sealed class AStepWaitingOnTheEngineAtItsDeadlineTests
{
    [Test]
    public async Task Partial_Times_out_a_test_an_e2e_mcp_session_runs()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-step-at-deadline-").FullName;
        List<TimeSpan> budgets = [];
        AppContext.SetData(WaitsPastItsTimeoutFixture.BudgetsKey, budgets);
        var sessions = SessionsSideBySideTests.Host(dir);
        try
        {
            var name =
                typeof(WaitsPastItsTimeoutFixture).FullName
                + "."
                + nameof(WaitsPastItsTimeoutFixture.Waits_past_its_timeout);
            var opened = await sessions.OpenAsync(new E2E.Cli.Session.OpenSessionOptions { Test = name });
            Assert.That(
                opened.Text,
                Does.Match(
                    "^Test \""
                        + Regex.Escape(name)
                        + "\" timed out after \\S+; 2 steps ran\\.\nTEST_TIMEOUT: test timed out after 5000 ms in phase body\n"
                )
            );
            Assert.That(budgets, Is.Not.Empty);
            foreach (var budget in budgets)
            {
                Assert.That(budget, Is.LessThanOrEqualTo(TimeSpan.FromSeconds(5)));
            }
        }
        finally
        {
            try
            {
                await sessions.CloseAllAsync("done");
            }
            finally
            {
                sessions.Dispose();
                Directory.Delete(dir, recursive: true);
            }
        }
    }
}
