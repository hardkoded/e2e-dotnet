// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;
using E2E.Tests.Core;

namespace E2E.Tests.OperationTimeoutSignal;

/// <summary>
/// .NET-only (no upstream <c>it</c>): upstream's engine tells a budget that ran out from a caller's cancel by the abort reason of the call's signal
/// (<c>isTimeoutReason</c>). A <see cref="CancellationToken"/> carries no reason, so the session records the token that cancels when its own timeout
/// ended the call, <see cref="OperationContext.TimeoutSignal"/>, and an engine reads it as upstream's <c>callAborted</c> does (#3495).
/// </summary>
public sealed class OperationTimeoutSignalTests
{
    private sealed record Seen(bool SignalCancelled, bool TimeoutCancelled);

    /// <summary>A locate the app never answers: it records what the call's signals say once its signal aborts.</summary>
    private static CoreFakeEngine HungEngine(List<Seen> seen) =>
        new(locate: true)
        {
            OnLocate = async (_, operation) =>
            {
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, operation.Signal);
                }
                catch (OperationCanceledException)
                {
                    lock (seen)
                    {
                        seen.Add(
                            new Seen(
                                operation.Signal.IsCancellationRequested,
                                operation.TimeoutSignal.IsCancellationRequested
                            )
                        );
                    }

                    throw new EngineException("CANCELLED", "locate cancelled");
                }

                throw new InvalidOperationException("A locate that is never answered ends only by cancellation.");
            },
        };

    private static async Task RunAsync(CoreFakeEngine fake, Func<E2ESession, Task> body)
    {
        var project = RunProject.CreateProject();
        try
        {
            _ = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    EngineHandle = EngineHandleAdapter.ToHandle(fake),
                    Tests = [new InMemoryTest("waits", body) { Timeout = TimeSpan.FromMilliseconds(300) }],
                    Config = """{ "retries": 0 }""",
                }
            );
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public async Task A_call_the_test_timeout_cancelled_reads_the_timeout_signal_as_cancelled()
    {
        var seen = new List<Seen>();
        await RunAsync(HungEngine(seen), session =>
            session
                .Screen.GetByRole("button", "Never")
                .WaitForAsync(new LocatorWaitForOptions { Timeout = TimeSpan.FromSeconds(60) })
        );
        Assert.NotEmpty(seen);
        Assert.All(seen, one => Assert.Equal(new Seen(true, true), one));
    }

    [Fact]
    public async Task A_call_the_caller_cancelled_first_leaves_the_timeout_signal_alone()
    {
        var seen = new List<Seen>();
        await RunAsync(HungEngine(seen), async session =>
        {
            using var caller = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
            try
            {
                await session
                    .Screen.GetByRole("button", "Never")
                    .WaitForAsync(new LocatorWaitForOptions { Timeout = TimeSpan.FromSeconds(60) }, caller.Token);
            }
            catch (Exception cancelled) when (cancelled is OperationCanceledException or E2EException)
            {
                Assert.NotNull(cancelled);
            }

            // The test's own timeout comes after the caller's cancel and must not turn it into a timeout.
            await Task.Delay(TimeSpan.FromMilliseconds(500));
        });
        Assert.NotEmpty(seen);
        Assert.All(seen, one => Assert.Equal(new Seen(true, false), one));
    }

    [Fact]
    public async Task A_link_keeps_its_timeout_signal_when_its_session_ends_after_it_was_made()
    {
        using var session = new CancellationTokenSource();
        using var timeout = new CancellationTokenSource();
        using var caller = new CancellationTokenSource();
        TimeoutSignals.Set(session.Token, timeout.Token);
        var linked = TimeoutSignals.Link(caller.Token, session.Token);
        await timeout.CancelAsync();
        await session.CancelAsync();
        // The budget ending forgets the session and releases its links, but a call that holds the link still reads it.
        TimeoutSignals.Remove(session.Token);
        Assert.True(linked.IsCancellationRequested);
        Assert.True(TimeoutSignals.For(linked).IsCancellationRequested);
    }

    [Fact]
    public async Task A_link_made_after_its_session_ended_keeps_its_timeout_signal()
    {
        using var session = new CancellationTokenSource();
        using var timeout = new CancellationTokenSource();
        using var caller = new CancellationTokenSource();
        TimeoutSignals.Set(session.Token, timeout.Token);
        await timeout.CancelAsync();
        await session.CancelAsync();
        var linked = TimeoutSignals.Link(caller.Token, session.Token);
        Assert.True(linked.IsCancellationRequested);
        Assert.True(TimeoutSignals.For(linked).IsCancellationRequested);
        TimeoutSignals.Remove(session.Token);
        Assert.True(TimeoutSignals.For(linked).IsCancellationRequested);
    }
}
