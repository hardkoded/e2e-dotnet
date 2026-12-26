// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.NUnit.Tests.SkipAfterFailure;
using NUnit.Framework.Interfaces;

namespace E2E.NUnit.Tests.LeftRunningBody;

/// <summary>
/// The adapter half of upstream's <c>abandonNotAwaited</c> (<c>run/execute.ts</c>): a step is told before a poll, and a body that threw keeps its
/// error with both beside it. .NET-only: the in-memory runner's half is upstream's <c>expect-poll-scope.test.ts</c>; no upstream <c>it</c> runs under an adapter.
/// </summary>
public sealed class UnawaitedCallsTests
{
    [OneTimeTearDown]
    public void RemoveResults() => UnawaitedResults.Clear();

    [Test]
    public void A_body_that_returns_fails_with_the_step_and_notes_the_poll()
    {
        UnawaitedCallsFixture.TeardownDroveApp = false;
        var result = NestedRun.Run(nameof(UnawaitedCallsFixture.Returns_without_awaiting));

        Assert.That(result.ResultState.Status, Is.EqualTo(TestStatus.Failed));
        Assert.That(result.Message, Does.Contain("returned before screen.navigate"));
        Assert.That(UnawaitedCallsFixture.TeardownDroveApp, Is.True);
        Assert.That(UnawaitedCallsFixture.TeardownSawTimeout, Is.False);
        var attempt = UnawaitedResults.Attempt(nameof(UnawaitedCallsFixture.Returns_without_awaiting));
        Assert.That((string?)attempt["error"]!["code"], Is.EqualTo("STEP_NOT_AWAITED"));
        Assert.That((string?)attempt["status"], Is.EqualTo("failed"));
        Assert.That(
            attempt["secondaryErrors"]!.AsArray(),
            Has.Count.EqualTo(1),
            attempt["secondaryErrors"]!.ToJsonString()
        );
        Assert.That(
            attempt["secondaryErrors"]!.AsArray().Select(error => (string?)error!["message"]),
            Has.Some.Contains("returned before expect.poll")
        );
    }

    [TestCase(nameof(UnawaitedCallsFixture.Passes_by_throwing_without_awaiting))]
    [TestCase(nameof(UnawaitedCallsFixture.Warns_without_awaiting))]
    public void A_body_that_passes_or_warns_without_awaiting_fails(string test)
    {
        var result = NestedRun.Run(test);

        Assert.That(result.ResultState.Status, Is.EqualTo(TestStatus.Failed));
        Assert.That(result.Message, Does.Contain("returned before screen.navigate"));
    }

    [Test]
    public void A_body_that_throws_keeps_its_error_and_notes_both()
    {
        var result = NestedRun.Run(nameof(UnawaitedCallsFixture.Throws_without_awaiting));

        Assert.That(result.Message, Does.Contain("the body gave up"));
        var attempt = UnawaitedResults.Attempt(nameof(UnawaitedCallsFixture.Throws_without_awaiting));
        Assert.That(
            attempt["secondaryErrors"]!.AsArray().Select(error => (string?)error!["code"]),
            Is.EqualTo(new[] { "STEP_NOT_AWAITED", "STEP_NOT_AWAITED" })
        );
    }
}
