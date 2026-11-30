// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.NUnit.Tests.SkipAfterFailure;
using NUnit.Framework.Interfaces;

namespace E2E.NUnit.Tests.TestSlow;

/// <summary>
/// <c>describe('test.slow')</c> of upstream's <c>tests/integration/test-slow.test.ts</c> (tester-army/e2e#2381). Upstream runs the CLI over a project; these run
/// the fixtures through NUnit and read each result. The port's clock starts before the engine launches, so the timeouts are longer than upstream's (4 s for
/// 300 ms) and the bodies sleep past them. The first <c>it</c> is <c>Partial_</c>: it leaves out the retry checks (<c>slows a retry again</c>, <c>starts a
/// retry from its own timeout</c>), the <c>beforeAll</c> and <c>afterAll</c> hooks (the port has no suite hooks that <c>E2E</c> times) and the run's
/// <c>report.json</c>; each timeout is read from the failure message. The second <c>it</c> (<c>rejects %s at collection</c>) is <c>Partial_</c> as well: the
/// port throws <see cref="InvalidOperationException"/> where upstream collects a <c>COLLECTION_ERROR</c>, and has no registration form.
/// </summary>
public sealed class TestSlowTests
{
    [Test]
    public void Partial_Triples_the_running_attempts_timeout_from_a_body_or_beforeEach_hook_and_refuses_afterEach()
    {
        AssertPassed(NestedRun.Run(nameof(SlowFixture.Slow_outlasts_its_own_timeout)));
        AssertPassed(NestedRun.Run(nameof(SlowFixture.Slow_takes_a_condition_and_a_reason)));
        AssertPassed(NestedRun.Run(nameof(SlowedFromBeforeEachFixture.Slow_outlasts_its_own_timeout_too)));

        // As in Playwright, a second call does nothing: 4 s tripled once, not twice.
        AssertTimedOutAfter(NestedRun.Run(nameof(SlowFixture.Slow_slows_an_attempt_once)), 12000);
        AssertTimedOutAfter(NestedRun.Run(nameof(SlowedFromBeforeEachFixture.Slow_is_slowed_once)), 12000);

        AssertTimedOutAfter(NestedRun.Run(nameof(SlowFixture.Slow_times_out_without_it)), 4000);
        AssertTimedOutAfter(NestedRun.Run(nameof(SlowFixture.Slow_leaves_the_timeout_on_a_false_condition)), 4000);

        // 3 s from SetTimeout, tripled: not the 4 s option tripled.
        AssertTimedOutAfter(NestedRun.Run(nameof(SlowFixture.Slow_triples_the_timeout_in_force)), 9000);

        // A Slow after SetTimeout(3 s) in the same attempt does nothing: 3 s, not 9.
        AssertTimedOutAfter(NestedRun.Run(nameof(SlowFixture.Slow_is_replaced_by_a_later_SetTimeout)), 3000);

        var refused = NestedRun.Run(nameof(SlowFromAfterEachFixture.Slow_is_refused));
        Assert.That(refused.ResultState.Status, Is.EqualTo(TestStatus.Failed));
        Assert.That(refused.Message, Does.Contain("Slow() cannot change the timeout from an afterEach hook"));

        // Once the body slowed the attempt, a call from a teardown is still refused.
        var refusedToo = NestedRun.Run(nameof(SlowFromAfterEachAfterBodyFixture.Slow_is_refused_too));
        Assert.That(refusedToo.ResultState.Status, Is.EqualTo(TestStatus.Failed));
        Assert.That(refusedToo.Message, Does.Contain("Slow() cannot change the timeout from an afterEach hook"));
    }

    [Test]
    public void Partial_Rejects_a_call_outside_a_running_test_at_collection()
    {
        var outside = Assert.Throws<InvalidOperationException>(() => new SlowFixture().Slow());
        Assert.That(
            outside!.Message,
            Does.Contain("Slow() triples the running test's timeout and must be called inside a test body")
        );
        var outsideFalse = Assert.Throws<InvalidOperationException>(() => new SlowFixture().Slow(false));
        Assert.That(outsideFalse!.Message, Does.Contain("must be called inside a test body"));
    }

    private static void AssertPassed(ITestResult result) =>
        Assert.That(result.ResultState.Status, Is.EqualTo(TestStatus.Passed), result.Message);

    private static void AssertTimedOutAfter(ITestResult result, int milliseconds)
    {
        Assert.That(result.ResultState.Status, Is.EqualTo(TestStatus.Failed), result.Message);
        Assert.That(result.Message, Does.Contain($"test timed out after {milliseconds} ms"));
    }
}
