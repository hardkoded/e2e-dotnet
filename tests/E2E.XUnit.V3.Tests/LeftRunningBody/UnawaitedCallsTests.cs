// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.XUnit.V3.Tests.EngineContract;

namespace E2E.XUnit.V3.Tests.LeftRunningBody;

/// <summary>
/// The adapter half of upstream's <c>abandonNotAwaited</c> (<c>run/execute.ts</c>): a step is told before a poll, and a body that threw keeps its
/// error with both beside it. .NET-only: the in-memory runner's half is upstream's <c>expect-poll-scope.test.ts</c>; no upstream <c>it</c> runs under an adapter.
/// </summary>
public sealed class UnawaitedCallsTests : IDisposable
{
    public void Dispose() => UnawaitedResults.Clear();

    [Fact]
    public async Task The_step_is_told_before_the_poll_and_a_thrown_body_keeps_its_error()
    {
        // Chooses the results directory before the nested process starts, which inherits it.
        UnawaitedResults.Prepare();
        var (results, _) = await NestedSessionRun.RunAsync(typeof(UnawaitedCallsFixture));

        var returned = results[nameof(UnawaitedCallsFixture.Returns_without_awaiting)];
        Assert.Equal("Fail", returned.Result);
        Assert.Contains("returned before screen.navigate", returned.Message, StringComparison.Ordinal);
        Assert.Contains(
            "the body gave up",
            results[nameof(UnawaitedCallsFixture.Throws_without_awaiting)].Message,
            StringComparison.Ordinal
        );
        var attempt = UnawaitedResults.Attempt(nameof(UnawaitedCallsFixture.Returns_without_awaiting));
        Assert.Contains(
            "returned before expect.poll",
            attempt["secondaryErrors"]!.ToJsonString(),
            StringComparison.Ordinal
        );
        Assert.Equal("STEP_NOT_AWAITED", (string?)attempt["error"]!["code"]);
        var thrown = UnawaitedResults.Attempt(nameof(UnawaitedCallsFixture.Throws_without_awaiting));
        Assert.Equal(2, thrown["secondaryErrors"]!.AsArray().Count);
    }
}
