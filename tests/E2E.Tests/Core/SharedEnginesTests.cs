// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Tests.Core;

/// <summary>.NET-only: the hosts that share one <c>IEngine</c> instance (<c>SharedEngines</c>); upstream's workers are scopes of their own, so it has no such it.</summary>
public sealed class SharedEnginesTests
{
    [Fact]
    public async Task Refuses_a_host_that_joins_an_engine_whose_last_shutdown_failed()
    {
        var engine = new LegacyFakeEngine();
        await SharedEngines.JoinAsync(engine);
        var closed = new TaskCompletionSource();
        Assert.False(SharedEngines.Leave(engine, closed.Task));
        var joining = SharedEngines.JoinAsync(engine);
        Assert.False(joining.IsCompleted);

        closed.SetException(new InvalidOperationException("the shutdown failed"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => joining);
        // The instance stays refused: the failed shutdown may still be running.
        await Assert.ThrowsAsync<InvalidOperationException>(() => SharedEngines.JoinAsync(engine));
    }

    [Fact]
    public async Task Lets_a_host_join_once_the_last_shutdown_ended_and_leaves_the_engine_to_the_last_host()
    {
        var engine = new LegacyFakeEngine();
        await SharedEngines.JoinAsync(engine);
        await SharedEngines.JoinAsync(engine);
        Assert.True(SharedEngines.Leave(engine, Task.CompletedTask));
        var closed = new TaskCompletionSource();
        Assert.False(SharedEngines.Leave(engine, closed.Task));
        var joining = SharedEngines.JoinAsync(engine);
        Assert.False(joining.IsCompleted);

        closed.SetResult();

        await joining;
        Assert.False(SharedEngines.Leave(engine, Task.CompletedTask));
    }
}
