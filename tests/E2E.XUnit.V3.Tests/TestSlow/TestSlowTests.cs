// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.XUnit.V3.Tests.EngineContract;

namespace E2E.XUnit.V3.Tests.TestSlow;

/// <summary>
/// <c>describe('test.slow')</c> of upstream's <c>tests/integration/test-slow.test.ts</c> (tester-army/e2e#2381). Upstream runs the CLI over a project; these
/// run each fixture class in a test process of its own and read each result. The port's clock once started before the engine launched (it now starts after it, as upstream's does), so the timeouts are longer
/// than upstream's (8 s for 300 ms) and the bodies sleep past them. The first <c>it</c> is <c>Partial_</c>: it leaves out the <c>beforeAll</c> and <c>afterAll</c>
/// hooks (the port has no suite hooks that <c>E2E</c> times: #2567, #2586), the retry checks (xUnit v3 has no retry policy: <c>slows a retry again</c> and <c>starts a retry from its
/// own timeout</c>) and the run's <c>report.json</c>; each timeout is read from the failure message or the run's <c>report.json</c> (a run where xUnit's cancellation outruns the message shows only the failure). The <c>rejects %s at collection</c> <c>it</c> is
/// <c>Partial_</c> as well: the port throws <see cref="InvalidOperationException"/> where upstream collects a <c>COLLECTION_ERROR</c>, and has no
/// registration form.
/// </summary>
public sealed class TestSlowTests : IDisposable
{
    public void Dispose() => TestSlowResults.Clear();

    [Fact]
    public async Task Partial_Triples_the_running_attempts_timeout_from_a_body_or_beforeEach_hook_and_refuses_afterEach()
    {
        const int baseMs = TestSlowFixtureBase.BaseSeconds * 1000;
        TestSlowResults.Prepare();
        var (results, _) = await NestedSessionRun.RunAsync(typeof(SlowFixture));
        Assert.Equal("Pass", results[nameof(SlowFixture.Slow_outlasts_its_own_timeout)].Result);
        Assert.Equal("Pass", results[nameof(SlowFixture.Slow_takes_a_condition_and_a_reason)].Result);

        // As in Playwright, a second call does nothing: 8 s tripled once, not twice.
        AssertTimedOutAfter(results, typeof(SlowFixture), nameof(SlowFixture.Slow_slows_an_attempt_once), baseMs * 3);
        AssertTimedOutAfter(results, typeof(SlowFixture), nameof(SlowFixture.Slow_times_out_without_it), baseMs);
        AssertTimedOutAfter(
            results,
            typeof(SlowFixture),
            nameof(SlowFixture.Slow_leaves_the_timeout_on_a_false_condition),
            baseMs
        );

        // Three quarters of the option from SetTimeout, tripled: not the option tripled.
        AssertTimedOutAfter(
            results,
            typeof(SlowFixture),
            nameof(SlowFixture.Slow_triples_the_timeout_in_force),
            baseMs * 9 / 4
        );

        // A Slow after SetTimeout in the same attempt does nothing: three quarters of the option, not three times that.
        AssertTimedOutAfter(
            results,
            typeof(SlowFixture),
            nameof(SlowFixture.Slow_is_replaced_by_a_later_SetTimeout),
            baseMs * 3 / 4
        );

        (results, _) = await NestedSessionRun.RunAsync(typeof(SlowedFromBeforeEachFixture));
        Assert.Equal("Pass", results[nameof(SlowedFromBeforeEachFixture.Slow_outlasts_its_own_timeout_too)].Result);

        (results, _) = await NestedSessionRun.RunAsync(typeof(SlowedFromBeforeEachAndBodyFixture));
        AssertTimedOutAfter(
            results,
            typeof(SlowedFromBeforeEachAndBodyFixture),
            nameof(SlowedFromBeforeEachAndBodyFixture.Slow_is_slowed_once),
            baseMs * 3
        );

        (results, _) = await NestedSessionRun.RunAsync(typeof(SlowFromAfterEachFixture));
        AssertRefused(results, nameof(SlowFromAfterEachFixture.Slow_is_refused));

        // Once the body slowed the attempt, a call from a teardown is still refused.
        (results, _) = await NestedSessionRun.RunAsync(typeof(SlowFromAfterEachAfterBodyFixture));
        AssertRefused(results, nameof(SlowFromAfterEachAfterBodyFixture.Slow_is_refused_too));
    }

    private static void AssertRefused(IReadOnlyDictionary<string, NestedResult> results, string test)
    {
        Assert.Equal("Fail", results[test].Result);
        Assert.Contains("Slow() cannot change the timeout from an afterEach hook", results[test].Message);
    }

    [Fact]
    public void Partial_Rejects_a_call_outside_a_running_test_at_collection()
    {
        var outside = Assert.Throws<InvalidOperationException>(() => new SlowFixture().Slow());
        Assert.Contains(
            "Slow() triples the running test's timeout and must be called inside a test body",
            outside.Message
        );
        var outsideFalse = Assert.Throws<InvalidOperationException>(() => new SlowFixture().Slow(false));
        Assert.Contains("must be called inside a test body", outsideFalse.Message);
    }

    // xUnit's own cancellation can outrun the timeout's message, which then reaches neither the result nor the report. The timeout is read from the result's
    // message, or from the fixture's report.json; a run where the cancellation won shows only that the test failed (this is part of why the test is Partial_).
    private static void AssertTimedOutAfter(
        IReadOnlyDictionary<string, NestedResult> results,
        Type fixture,
        string test,
        int milliseconds
    )
    {
        Assert.Equal("Fail", results[test].Result);
        var expected = $"test timed out after {milliseconds} ms";
        if (results[test].Message.Contains("test timed out after", StringComparison.Ordinal))
        {
            Assert.Contains(expected, results[test].Message);
            return;
        }

        var found = JsonNode.Parse(File.ReadAllText(TestSlowResults.ReportOf(fixture)))!["run"]!["results"]!
            .AsArray()
            .FirstOrDefault(result =>
                ((string?)result!["titlePath"]!.AsArray().Last())!.EndsWith("." + test, StringComparison.Ordinal)
            );
        if (found is not null)
        {
            Assert.Contains(expected, (string?)found["attempts"]![0]!["error"]!["message"]);
        }
        else
        {
            Assert.Contains("TaskCanceledException", results[test].Message);
        }
    }
}
