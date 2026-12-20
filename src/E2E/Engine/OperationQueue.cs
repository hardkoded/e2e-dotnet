// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>
/// Runs mutations in order, even when the caller stops waiting for one (upstream's <c>OperationQueue</c>,
/// <c>packages/core/src/internal/operation-queue.ts</c>, exported from <c>@e2e-dev/core/engine</c>): the web engine's
/// lifecycle queue serializes <c>app.open()</c>, <c>app.close()</c>, first-screen navigations, resets, and storage writes.
/// A cancelled waiter skips its turn; an operation already running keeps its turn until it settles.
/// </summary>
internal sealed class OperationQueue
{
    /// <summary>One operation holding a queue, so a reentrant call into the same queue fails instead of deadlocking.</summary>
    private sealed class Frame(OperationQueue queue, Frame? parent)
    {
        public OperationQueue Queue { get; } = queue;

        public Frame? Parent { get; } = parent;

        public bool Active { get; set; } = true;
    }

    private static readonly AsyncLocal<Frame?> Owner = new();
    private readonly Lock _gate = new();
    private Task _chain = Task.CompletedTask;

    /// <summary>
    /// Runs <paramref name="body"/> after every operation queued before it, in call order. <paramref name="cancellationToken"/>
    /// cancels a queued waiter before its turn without releasing a mutation already running; a turn whose caller stopped waiting
    /// still runs to completion and holds the queue.
    /// </summary>
    public async Task<T> RunAsync<T>(Func<Task<T>> body, CancellationToken cancellationToken = default)
    {
        for (var frame = Owner.Value; frame is not null; frame = frame.Parent)
        {
            if (ReferenceEquals(frame.Queue, this) && frame.Active)
            {
                throw new EngineException(
                    EngineErrorCodes.EngineFailure,
                    "an operation cannot wait on its own queue",
                    retryable: false
                );
            }
        }

        var run = Enqueue(body, cancellationToken);
        if (!cancellationToken.CanBeCanceled)
        {
            return await run.ConfigureAwait(false);
        }

        try
        {
            return await run.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The queued operation, whether waiting or already running, still holds the chain until it settles.
            _ = run.ContinueWith(
                static task => _ = task.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
            throw;
        }
    }

    /// <inheritdoc cref="RunAsync{T}(Func{Task{T}}, CancellationToken)"/>
    public Task RunAsync(Func<Task> body, CancellationToken cancellationToken = default) =>
        RunAsync(
            async () =>
            {
                await body().ConfigureAwait(false);
                return true;
            },
            cancellationToken
        );

    private Task<T> Enqueue<T>(Func<Task<T>> body, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            var before = _chain;
            // The gate releases the turn after the lock, so a body never starts while this queue's lock is held.
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var run = RunTurnAsync(this, before, gate.Task, body, cancellationToken);
            _chain = run.ContinueWith(
                static _ => { },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
            gate.SetResult();
            return run;
        }
    }

    private static async Task<T> RunTurnAsync<T>(
        OperationQueue queue,
        Task before,
        Task gate,
        Func<Task<T>> body,
        CancellationToken cancellationToken
    )
    {
        await Task.WhenAll(before, gate).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var parent = Owner.Value;
        var turn = new Frame(queue, parent);
        Owner.Value = turn;
        try
        {
            return await body().ConfigureAwait(false);
        }
        finally
        {
            turn.Active = false;
            Owner.Value = parent;
        }
    }
}
