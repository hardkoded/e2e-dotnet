// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.RevocableHandle;

/// <summary>
/// Upstream's <c>revocable-handle.test.ts</c>, <c>describe('revocableHandle')</c>: a disposed handle never reaches its value again, and its
/// <c>close</c> runs once however many disposes race it, even one that throws before it returns a task. The port's dispose takes no options.
/// </summary>
public sealed class RevocableHandleTests
{
    private sealed class Surface
    {
        public string Name { get; init; } = "";
    }

    [Fact]
    public async Task Hands_out_the_value_until_the_first_dispose_then_refuses_it()
    {
        var surface = new Surface { Name = "tab" };
        var handle = new RevocableHandle<Surface>(surface, () => Task.CompletedTask, "tab");
        Assert.Same(surface, handle.Value);
        Assert.Same(surface, handle.Current);

        await handle.DisposeAsync();

        var refused = Assert.Throws<EngineException>(() => handle.Value);
        Assert.Equal("INVALID_STATE", refused.Code);
        Assert.Equal("this tab was disposed", refused.Message);
        Assert.False(refused.Retryable);
        Assert.Null(handle.Current);
    }

    [Fact]
    public async Task Revokes_at_once_and_shares_the_first_disposal_with_every_dispose_that_races_it()
    {
        var closes = 0;
        var release = new TaskCompletionSource();
        var handle = new RevocableHandle<Surface>(new Surface(), () =>
        {
            closes++;
            return release.Task;
        });

        var first = handle.DisposeAsync();
        Assert.Equal("INVALID_STATE", Assert.Throws<EngineException>(() => handle.Value).Code);
        var second = handle.DisposeAsync();
        Assert.Same(first, second);
        release.SetResult();
        await Task.WhenAll(first, second);

        Assert.Equal(1, closes);
    }

    [Fact]
    public async Task Counts_a_close_that_throws_before_returning_its_task_as_the_one_disposal()
    {
        var closes = 0;
        var failure = new InvalidOperationException("close exploded");
        var handle = new RevocableHandle<Surface>(new Surface(), () =>
        {
            closes++;
            throw failure;
        });

        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => handle.DisposeAsync()));
        Assert.Equal("INVALID_STATE", Assert.Throws<EngineException>(() => handle.Value).Code);
        Assert.Null(handle.Current);
        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => handle.DisposeAsync()));
        Assert.Equal(1, closes);
    }

    [Fact]
    public async Task Hands_a_synchronous_reentrant_dispose_inside_close_the_same_pending_disposal_task()
    {
        var failure = new InvalidOperationException("reentrant close failed");
        Task? reentrant = null;
        var closing = new TaskCompletionSource();
        RevocableHandle<Surface>? handle = null;
        handle = new RevocableHandle<Surface>(new Surface(), () =>
        {
            reentrant = handle!.DisposeAsync();
            return closing.Task;
        });

        var first = handle.DisposeAsync();
        Assert.Same(first, reentrant);
        closing.SetException(failure);

        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => first));
        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => reentrant!));
    }

    [Fact]
    public async Task Rejects_instead_of_deadlocking_when_close_returns_handle_dispose()
    {
        RevocableHandle<Surface>? handle = null;
        handle = new RevocableHandle<Surface>(new Surface(), () => handle!.DisposeAsync());

        // Upstream rejects with a TypeError (a promise resolved with itself); the task counterpart is an InvalidOperationException.
        await Assert.ThrowsAsync<InvalidOperationException>(() => handle.DisposeAsync());
    }
}
