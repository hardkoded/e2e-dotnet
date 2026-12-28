// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.NUnit.Tests.StepAtDeadline;

/// <summary>
/// <c>ONE</c> of <c>step-at-deadline.test.ts</c>: a test that waits on a locate the app never answers, past its timeout. Upstream's timeout is 300 ms; the port's
/// clock once started before the engine launched (it now starts after it, as upstream's does), so the timeout here is 5 s, as the other fixtures a session runs.
/// </summary>
[Explicit("Run by AStepWaitingOnTheEngineAtItsDeadlineTests")]
public sealed class WaitsPastItsTimeoutFixture : E2ETest
{
    private static readonly E2EConfig FixtureConfig = E2EConfig.Parse(
        """{ "cache": { "mode": "off" }, "retries": 0 }""",
        AppContext.BaseDirectory,
        _ => null
    );

    protected override E2EConfig Config => FixtureConfig;

    protected override string? BaseUrl => E2E.Playground.Testbed.Url;

    /// <summary>
    /// Where the test reads the budgets the engine's locate calls were handed: the runner loads this assembly afresh for a session, so a static of the test's copy is not this
    /// one's, and the key is held by the process (as <c>SessionsSideBySideTests.HeldKey</c> is).
    /// </summary>
    internal const string BudgetsKey = "E2E.NUnit.Tests.StepAtDeadline.LocateBudgets";

    protected override TimeSpan TestTimeout => TimeSpan.FromSeconds(5);

    protected override IEngine CreateEngine() =>
        new HungLocateEngine(new E2E.Engine.WebEngineAdapter(), (List<TimeSpan>)AppContext.GetData(BudgetsKey)!)
        {
            NeverAnswers = true,
        };

    [Test]
    public async Task Waits_past_its_timeout()
    {
        // The port's screen has no page until the app is opened, where upstream's fake engine answers from the start: this is the one step more.
        await Screen.NavigateAsync("/");
        await Screen
            .GetByRole("button", "Never")
            .WaitForAsync(new LocatorWaitForOptions { Timeout = TimeSpan.FromSeconds(60) });
    }
}
