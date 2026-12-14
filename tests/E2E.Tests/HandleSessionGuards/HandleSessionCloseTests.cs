// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.Helpers;

namespace E2E.Tests.HandleSessionGuards;

/// <summary>
/// Upstream: packages/e2e/tests/unit/handle-session-guards.test.ts, <c>describe('HandleSession.close')</c>. Partial for the third <c>it</c>: the port's
/// session is built over a handle that is already open (<see cref="EngineSessionFactory.OpenHandleAsync"/> opens it), so there is no
/// <c>open()</c> on the session to refuse after a close; that part is #3580's remaining follow-up.
/// </summary>
public sealed class HandleSessionCloseTests
{
    private static readonly OperationContext Op = Snapshot.Operation;

    private sealed class Counts
    {
        public int Disposed;
        public int Back;
    }

    private static (ITargetSession Session, Counts Counts, TaskCompletionSource Release) OpenHeld()
    {
        var counts = new Counts();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = EngineSessionFactory.CreateEngineSession(
            new EngineSessionOptions
            {
                Engine = new EngineSessionHandle
                {
                    Back = _ =>
                    {
                        Interlocked.Increment(ref counts.Back);
                        return Task.CompletedTask;
                    },
                    Dispose = async _ =>
                    {
                        Interlocked.Increment(ref counts.Disposed);
                        await release.Task;
                    },
                },
                EngineName = "toy",
                TargetName = "toy",
            }
        );
        return (session, counts, release);
    }

    [Fact]
    public async Task Makes_a_close_during_a_close_wait_for_the_first_disposal_and_disposes_the_handle_once()
    {
        var (session, counts, release) = OpenHeld();
        var settled = new List<string>();
        var first = session
            .CloseAsync(Op)
            .ContinueWith(
                _ =>
                {
                    lock (settled)
                        settled.Add("first");
                },
                TaskContinuationOptions.ExecuteSynchronously
            );
        var second = session
            .CloseAsync(Op)
            .ContinueWith(
                _ =>
                {
                    lock (settled)
                        settled.Add("second");
                },
                TaskContinuationOptions.ExecuteSynchronously
            );
        await Task.Delay(10);
        lock (settled)
        {
            Assert.Empty(settled);
        }

        release.SetResult();
        await Task.WhenAll(first, second);

        Assert.Equal(["first", "second"], settled);
        Assert.Equal(1, counts.Disposed);
        await session.CloseAsync(Op);
        Assert.Equal(1, counts.Disposed);
    }

    [Fact]
    public async Task Refuses_an_operation_while_the_handle_closes_and_after_never_reaching_the_handle()
    {
        var (session, counts, release) = OpenHeld();
        await session.App.BackAsync(Op);
        Assert.Equal(1, counts.Back);
        var closing = session.CloseAsync(Op);

        var during = await Assert.ThrowsAsync<EngineException>(() => session.App.BackAsync(Op));
        Assert.Equal("INVALID_STATE", during.Code);
        Assert.False(during.Retryable);

        release.SetResult();
        await closing;

        var after = await Assert.ThrowsAsync<EngineException>(() => session.App.BackAsync(Op));
        Assert.Equal("INVALID_STATE", after.Code);
        Assert.False(after.Retryable);
        Assert.Equal(1, counts.Back);
    }
}
