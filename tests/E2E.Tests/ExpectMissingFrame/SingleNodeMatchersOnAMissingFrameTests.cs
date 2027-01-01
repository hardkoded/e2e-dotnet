// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using E2E.Engine;

namespace E2E.Tests.ExpectMissingFrame;

/// <summary>
/// Upstream's describe('single-node matchers on a missing frame') in expect-missing-frame.test.ts. The port runs on the real clock where upstream fakes time, so the matchers wait out their timeout for real.
/// </summary>
public sealed class SingleNodeMatchersOnAMissingFrameTests : IDisposable
{
    private static readonly SemanticNode Pay = new SemanticNode(
        new NodeRef("pay", ""),
        Role: "button",
        Name: "Pay",
        Text: "Pay"
    );

    private readonly List<Timer> _timers = [];

    public void Dispose()
    {
        foreach (var timer in _timers)
        {
            timer.Dispose();
        }
    }

    /// <summary>A screen whose every locate reports the frame missing until <paramref name="frameAfter"/>, then finds <c>Pay</c>.</summary>
    private Locator ClosedFrame(TimeSpan? frameAfter = null)
    {
        var frame = new StrongBox<bool>(false);
        if (frameAfter is { } after)
        {
            _timers.Add(new Timer(_ => Volatile.Write(ref frame.Value, true), null, after, Timeout.InfiniteTimeSpan));
        }

        var screen = new Screen(
            _ => Task.FromResult(new Observation { Route = "/", Roots = [] }),
            (_, _, _) => Task.CompletedTask,
            () => CancellationToken.None,
            () => { },
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(5),
            locate: (_, _, _) =>
                Volatile.Read(ref frame.Value)
                    ? Task.FromResult<IReadOnlyList<SemanticNode>>([Pay])
                    : throw new EngineException(
                        EngineErrorCodes.FrameNotFound,
                        "no frame matches #checkout",
                        retryable: true
                    )
        );
        return screen.GetByRole("button");
    }

    [Fact]
    public async Task Fail_as_an_assertion_not_a_missing_locator()
    {
        var failure = await Assert.ThrowsAsync<TestException>(() =>
            Expect.That(ClosedFrame()).ToHaveTextAsync("Pay", timeout: TimeSpan.FromMilliseconds(300))
        );
        Assert.Equal("ASSERTION_FAILED", failure.Code);
        Assert.Contains("observed: no node (match count 0)", failure.Message);
        Assert.Equal("no node (match count 0)", failure.Details?.Observed);
    }
}
