// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.NUnit.Tests.SkipAfterFailure;
using NUnit.Framework.Interfaces;

namespace E2E.NUnit.Tests.TestSlow;

/// <summary>
/// <c>describe('test.slow')</c> of upstream's <c>tests/integration/test-slow.test.ts</c> (tester-army/e2e#2381). Upstream runs the CLI over a project; these run
/// the fixtures through NUnit and read each result. The port's clock once started before the engine launched (it now starts after it, as upstream's does), so the timeouts are longer than upstream's (4 s for
/// 300 ms) and the bodies sleep past them. The first <c>it</c> is <c>Partial_</c>: it leaves out the <c>beforeAll</c> and <c>afterAll</c> hooks (the port has
/// no suite hooks that <c>E2E</c> times: #2567, #2586); the retries are read from the run's <c>report.json</c>, and each timeout from the failure message. The second <c>it</c> (<c>rejects %s at collection</c>) is <c>Partial_</c> as well: the
/// port throws <see cref="InvalidOperationException"/> where upstream collects a <c>COLLECTION_ERROR</c>, and has no registration form.
/// </summary>
public sealed class TestSlowTests
{
    [OneTimeSetUp]
    public void ClearResults() => TestSlowResults.Clear();

    [OneTimeTearDown]
    public void RemoveResults() => TestSlowResults.Clear();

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

        // A retry is a new attempt, so it can be slowed again.
        AssertPassed(NestedRun.Run(nameof(SlowRetriesFixture.Slow_slows_a_retry_again)));
        Assert.That(
            Attempts(nameof(SlowRetriesFixture.Slow_slows_a_retry_again))
                .Select(attempt => (string?)attempt!["status"]),
            Is.EqualTo(new[] { "failed", "passed" })
        );

        // A retry starts from the test's own timeout again, not the slowed one of the first attempt.
        AssertTimedOutAfter(NestedRun.Run(nameof(SlowRetriesFixture.Slow_starts_a_retry_from_its_own_timeout)), 4000);
        var retried = Attempts(nameof(SlowRetriesFixture.Slow_starts_a_retry_from_its_own_timeout));
        Assert.That(
            retried.Select(attempt => (string?)attempt!["status"]),
            Is.EqualTo(new[] { "failed", "timed-out" })
        );
        Assert.That((string?)retried[1]!["error"]!["code"], Is.EqualTo("TEST_TIMEOUT"));
        Assert.That((string?)retried[1]!["error"]!["message"], Does.Contain("test timed out after 4000 ms"));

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

    /// <summary>The attempts of <paramref name="test"/> in the report.json of its fixture's run (upstream's <c>result(title).attempts</c>).</summary>
    private static JsonArray Attempts(string test)
    {
        var report = JsonNode.Parse(File.ReadAllText(TestSlowResults.ReportOf(typeof(SlowRetriesFixture))))!;
        E2E.Tests.ReportSchema.AssertValidReport(report);
        return report["run"]!["results"]!
            .AsArray()
            .Single(found =>
                ((string?)found!["titlePath"]!.AsArray().Last())!.EndsWith("." + test, StringComparison.Ordinal)
            )!["attempts"]!.AsArray();
    }

    private static void AssertPassed(ITestResult result) =>
        Assert.That(result.ResultState.Status, Is.EqualTo(TestStatus.Passed), result.Message);

    private static void AssertTimedOutAfter(ITestResult result, int milliseconds)
    {
        Assert.That(result.ResultState.Status, Is.EqualTo(TestStatus.Failed), result.Message);
        Assert.That(result.Message, Does.Contain($"test timed out after {milliseconds} ms"));
    }
}
