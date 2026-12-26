// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;
using E2E.NUnit.Tests.SkipAfterFailure;
using NUnit.Framework.Interfaces;

namespace E2E.NUnit.Tests.ExpectSoft;

/// <summary>
/// Ported from upstream's <c>expect-soft.test.ts</c>, whose tests run a project through the CLI. These run
/// <see cref="SoftSuiteFixture"/> through NUnit instead, and read the NUnit result in place of the report. Not ported:
/// "produces a schema-valid report" (no JSON report), and "throws at once from an afterEach hook, where nothing collects soft
/// failures" (NUnit collects a soft failure of a [TearDown] too, so the throw is checked on the session, in
/// <c>E2E.Tests.ExpectSoft.ExpectSoftTests</c>). The soft matchers take locator and browser matchers only, so each test
/// uses a locator matcher where upstream also uses <c>expect.soft(1).toBe(2)</c>.
/// </summary>
public sealed class ExpectSoftInARunTests
{
    [Test]
    [NonParallelizable]
    public async Task Runs_the_body_to_its_end_then_fails_the_attempt_with_every_soft_locator_failure_in_order()
    {
        // Partial: NUnit's own message has no "N soft assertions failed" header or numbering (it lists each failure as in Assert.Multiple),
        // no value matcher failure (expect.soft(1).toBe(2)), and no step list.
        var result = NestedRun.Run(nameof(SoftSuiteFixture.Soft_failures_let_the_body_run_on));

        Assert.That(result.ResultState.Status, Is.EqualTo(TestStatus.Failed));
        Assert.That(result.Message, Does.Contain("toHaveText failed").And.Contain("expected: text \"the count\""));
        Assert.That(result.Message, Does.Contain("toBeHidden failed"));
        Assert.That(
            result.Message.IndexOf("toHaveText failed", StringComparison.Ordinal),
            Is.LessThan(result.Message.IndexOf("toBeHidden failed", StringComparison.Ordinal))
        );
        // The hard matcher after the failures ran and passed, so exactly the two soft failures are recorded.
        Assert.That(result.AssertionResults, Has.Count.EqualTo(2));

        // The attempt's error, as the report has it.
        await using var outcome = await NestedRun.OpenAsync(
            typeof(SoftSuiteFixture),
            nameof(SoftSuiteFixture.Soft_failures_let_the_body_run_on)
        );
        Assert.That(outcome.Failure, Is.InstanceOf<TestException>().With.Property("Code").EqualTo("ASSERTION_FAILED"));
        Assert.That(outcome.Failure!.Message, Does.StartWith("2 soft assertions failed\n1. expect.toHaveText failed"));
        Assert.That(outcome.Failure.Message, Does.Contain("\n2. expect.toBeHidden failed"));
        Assert.That(await outcome.Session!.CloseAsync(), Is.Empty);
    }

    [Test]
    [NonParallelizable]
    public async Task Keeps_the_body_error_and_the_soft_failures_in_one_failure()
    {
        // Partial: NUnit's own message lists the soft failure first and the body error after it. The report keeps the body error primary, as upstream.
        var result = NestedRun.Run(nameof(SoftSuiteFixture.A_body_error_stays_primary_over_the_soft_failures));

        Assert.That(result.ResultState.Status, Is.EqualTo(TestStatus.Failed));
        Assert.That(result.Message, Does.Contain("the body gave up"));
        Assert.That(result.Message, Does.Contain("toHaveText failed").And.Contain("expected: text \"the count\""));

        await using var outcome = await NestedRun.OpenAsync(
            typeof(SoftSuiteFixture),
            nameof(SoftSuiteFixture.A_body_error_stays_primary_over_the_soft_failures)
        );
        Assert.That(outcome.Failure?.Message, Does.Contain("the body gave up"));
        Assert.That(outcome.Failure!.Message, Does.Not.Contain("toHaveText failed"));
        await AssertOneSoftFailureBesideAsync(outcome);
    }

    [Test]
    [NonParallelizable]
    public async Task Notes_the_soft_failures_of_a_body_that_timed_out_beside_the_timeout()
    {
        // Partial: NUnit reports the timeout as the CancelAfter message, not as a TEST_TIMEOUT code.
        // NUnit's timer also covers SetUp, which opens the page. The first session in a process also checks the Chromium install
        // (a static, once-per-process step in WebEngineAdapter), so run another body first. That check is then done when this test's timer starts.
        Assert.That(
            NestedRun.Run(nameof(SoftSuiteFixture.A_body_error_stays_primary_over_the_soft_failures)).Message,
            Does.Contain("the body gave up")
        );
        var result = NestedRun.Run(nameof(SoftSuiteFixture.A_timed_out_body_still_settles_its_soft_failures));

        Assert.That(result.ResultState.Status, Is.EqualTo(TestStatus.Failed));
        Assert.That(result.Message, Does.Contain("toHaveText failed").And.Contain("expected: text \"the count\""));

        await using var outcome = await NestedRun.OpenAsync(
            typeof(SoftSuiteFixture),
            nameof(SoftSuiteFixture.A_timed_out_body_still_settles_its_soft_failures)
        );
        await AssertOneSoftFailureBesideAsync(outcome);
    }

    // The session's secondary errors, which closing it returns.
    private static async Task AssertOneSoftFailureBesideAsync(SessionTestOutcome outcome)
    {
        var secondary = await outcome.Session!.CloseAsync();
        Assert.That(secondary, Has.Count.EqualTo(1));
        Assert.That(secondary[0], Is.InstanceOf<TestException>().With.Property("Code").EqualTo("ASSERTION_FAILED"));
        Assert.That(secondary[0].Message, Does.StartWith("1 soft assertion failed\n1. expect.toHaveText failed"));
    }
}
