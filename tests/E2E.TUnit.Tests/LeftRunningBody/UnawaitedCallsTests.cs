// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.TUnit.Tests.EngineContract;

namespace E2E.TUnit.Tests.LeftRunningBody;

/// <summary>
/// The adapter half of upstream's <c>abandonNotAwaited</c> (<c>run/execute.ts</c>): a step is told before a poll, and a body that threw keeps its
/// error with both beside it. .NET-only: the in-memory runner's half is upstream's <c>expect-poll-scope.test.ts</c>; no upstream <c>it</c> runs under an adapter.
/// </summary>
public sealed class UnawaitedCallsTests
{
    [After(Class)]
    public static void RemoveResults() => UnawaitedResults.Clear();

    [Test]
    public async Task The_step_is_told_before_the_poll_and_a_thrown_body_keeps_its_error()
    {
        // Chooses the results directory before the nested process starts, which inherits it.
        UnawaitedResults.Prepare();
        var (results, _) = await NestedSessionRun.RunAsync(typeof(UnawaitedCallsFixture));

        var returned = results[nameof(UnawaitedCallsFixture.Returns_without_awaiting)];
        await Assert.That(returned.Result).IsEqualTo("Failed");
        await Assert
            .That(returned.Message.Contains("returned before screen.navigate", StringComparison.Ordinal))
            .IsTrue();
        await Assert
            .That(
                results[nameof(UnawaitedCallsFixture.Throws_without_awaiting)]
                    .Message.Contains("the body gave up", StringComparison.Ordinal)
            )
            .IsTrue();
        var attempt = UnawaitedResults.Attempt(nameof(UnawaitedCallsFixture.Returns_without_awaiting));
        await Assert
            .That(
                attempt["secondaryErrors"]!
                    .ToJsonString()
                    .Contains("returned before expect.poll", StringComparison.Ordinal)
            )
            .IsTrue();
        await Assert.That((string?)attempt["error"]!["code"]).IsEqualTo("STEP_NOT_AWAITED");
        var thrown = UnawaitedResults.Attempt(nameof(UnawaitedCallsFixture.Throws_without_awaiting));
        await Assert.That(thrown["secondaryErrors"]!.AsArray().Count).IsEqualTo(2);
    }
}
