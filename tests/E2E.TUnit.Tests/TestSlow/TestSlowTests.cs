// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.TUnit.Tests.EngineContract;

namespace E2E.TUnit.Tests.TestSlow;

/// <summary>
/// <c>describe('test.slow')</c> of upstream's <c>tests/integration/test-slow.test.ts</c> (tester-army/e2e#2381). Upstream runs the CLI over a project; these
/// run each fixture class in a test process of its own and read each result. The port's clock starts before the engine launches, so the timeouts are longer
/// than upstream's (4 s for 300 ms) and the bodies sleep past them. The first <c>it</c> is <c>Partial_</c>: it leaves out the <c>beforeAll</c> and <c>afterAll</c>
/// hooks (the port has no suite hooks that <c>E2E</c> times: #2567, #2586); the retries are read from the run's <c>report.json</c>, and each other timeout
/// from the failure message. The <c>rejects %s at collection</c> <c>it</c> is <c>Partial_</c> as well: the port throws <see cref="InvalidOperationException"/>
/// where upstream collects a <c>COLLECTION_ERROR</c>, and has no registration form.
/// </summary>
public sealed class TestSlowTests
{
    [After(Class)]
    public static void RemoveResults() => TestSlowResults.Clear();

    [Test]
    public async Task Partial_Triples_the_running_attempts_timeout_from_a_body_or_beforeEach_hook_and_refuses_afterEach()
    {
        TestSlowResults.Prepare();
        var (results, _) = await NestedSessionRun.RunAsync(typeof(SlowFixture));
        await Assert
            .That(results[nameof(SlowFixture.Slow_outlasts_its_own_timeout)].Result)
            .IsEqualTo("Passed")
            .Because(results[nameof(SlowFixture.Slow_outlasts_its_own_timeout)].Message);
        await Assert
            .That(results[nameof(SlowFixture.Slow_takes_a_condition_and_a_reason)].Result)
            .IsEqualTo("Passed")
            .Because(results[nameof(SlowFixture.Slow_takes_a_condition_and_a_reason)].Message);

        // As in Playwright, a second call does nothing: 4 s tripled once, not twice.
        await AssertTimedOutAfter(results, nameof(SlowFixture.Slow_slows_an_attempt_once), 12000);
        await AssertTimedOutAfter(results, nameof(SlowFixture.Slow_times_out_without_it), 4000);
        await AssertTimedOutAfter(results, nameof(SlowFixture.Slow_leaves_the_timeout_on_a_false_condition), 4000);

        // 3 s from SetTimeout, tripled: not the 4 s option tripled.
        await AssertTimedOutAfter(results, nameof(SlowFixture.Slow_triples_the_timeout_in_force), 9000);

        // A Slow after SetTimeout(3 s) in the same attempt does nothing: 3 s, not 9.
        await AssertTimedOutAfter(results, nameof(SlowFixture.Slow_is_replaced_by_a_later_SetTimeout), 3000);

        (results, _) = await NestedSessionRun.RunAsync(typeof(SlowedFromBeforeEachFixture));
        await Assert
            .That(results[nameof(SlowedFromBeforeEachFixture.Slow_outlasts_its_own_timeout_too)].Result)
            .IsEqualTo("Passed")
            .Because(results[nameof(SlowedFromBeforeEachFixture.Slow_outlasts_its_own_timeout_too)].Message);

        (results, _) = await NestedSessionRun.RunAsync(typeof(SlowedFromBeforeEachAndBodyFixture));
        await AssertTimedOutAfter(results, nameof(SlowedFromBeforeEachAndBodyFixture.Slow_is_slowed_once), 12000);

        (results, _) = await NestedSessionRun.RunAsync(typeof(SlowFromAfterEachFixture));
        await AssertRefused(results, nameof(SlowFromAfterEachFixture.Slow_is_refused));

        // Once the body slowed the attempt, a call from a teardown is still refused.
        (results, _) = await NestedSessionRun.RunAsync(typeof(SlowFromAfterEachAfterBodyFixture));
        await AssertRefused(results, nameof(SlowFromAfterEachAfterBodyFixture.Slow_is_refused_too));
    }

    [Test]
    public async Task Partial_Slows_a_retry_again_and_starts_a_retry_from_its_own_timeout()
    {
        TestSlowResults.Prepare();
        var (results, _) = await NestedSessionRun.RunAsync(typeof(SlowRetriesFixture));

        // A retry is a new attempt, so it can be slowed again.
        await Assert
            .That(results[nameof(SlowRetriesFixture.Slow_slows_a_retry_again)].Result)
            .IsEqualTo("Passed")
            .Because(results[nameof(SlowRetriesFixture.Slow_slows_a_retry_again)].Message);
        var slowed = Attempts(nameof(SlowRetriesFixture.Slow_slows_a_retry_again));
        await Assert
            .That(slowed.Select(attempt => (string)attempt!["status"]!).ToArray())
            .IsEquivalentTo(["failed", "passed"]);

        // A retry starts from the test's own timeout again, not the slowed one of the first attempt.
        await AssertTimedOutAfter(results, nameof(SlowRetriesFixture.Slow_starts_a_retry_from_its_own_timeout), 4000);
        var retried = Attempts(nameof(SlowRetriesFixture.Slow_starts_a_retry_from_its_own_timeout));
        await Assert
            .That(retried.Select(attempt => (string)attempt!["status"]!).ToArray())
            .IsEquivalentTo(["failed", "timed-out"]);
        await Assert.That((string?)retried[1]!["error"]!["code"]).IsEqualTo("TEST_TIMEOUT");
        await Assert.That((string?)retried[1]!["error"]!["message"]).Contains("test timed out after 4000 ms");
    }

    [Test]
    public async Task Partial_Rejects_a_call_outside_a_running_test_at_collection()
    {
        var outside = Assert.Throws<InvalidOperationException>(() => new SlowFixture().Slow());
        await Assert
            .That(outside.Message)
            .Contains("Slow() triples the running test's timeout and must be called inside a test body");
        var outsideFalse = Assert.Throws<InvalidOperationException>(() => new SlowFixture().Slow(false));
        await Assert.That(outsideFalse.Message).Contains("must be called inside a test body");
    }

    /// <summary>The attempts of <paramref name="test"/> in the report.json of its fixture's run (upstream's <c>result(title).attempts</c>).</summary>
    private static JsonArray Attempts(string test)
    {
        var report = JsonNode.Parse(File.ReadAllText(TestSlowResults.ReportOf(typeof(SlowRetriesFixture))))!;
        return report["run"]!["results"]!
            .AsArray()
            .Single(found =>
                ((string?)found!["titlePath"]!.AsArray().Last())!.EndsWith("." + test, StringComparison.Ordinal)
            )!["attempts"]!.AsArray();
    }

    private static async Task AssertRefused(IReadOnlyDictionary<string, NestedResult> results, string test)
    {
        await Assert.That(results[test].Result).IsEqualTo("Failed");
        await Assert.That(results[test].Message).Contains("Slow() cannot change the timeout from an afterEach hook");
    }

    private static async Task AssertTimedOutAfter(
        IReadOnlyDictionary<string, NestedResult> results,
        string test,
        int milliseconds
    )
    {
        await Assert.That(results[test].Result).IsEqualTo("Failed");
        await Assert.That(results[test].Message).Contains($"test timed out after {milliseconds} ms");
    }
}
