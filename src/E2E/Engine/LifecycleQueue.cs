// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>
/// The web surface's lifecycle queue (upstream's <c>OperationQueue</c>, <c>core/internal/operation-queue.ts</c>): mutations run in
/// call order, each keeping its turn until it settles, even when the caller stopped waiting for it. A waiter cancelled before its
/// turn starts skips its turn instead of running late.
/// </summary>
internal sealed class LifecycleQueue
{
    private sealed record Frame(LifecycleQueue Queue, Frame? Parent)
    {
        public bool Active { get; set; } = true;
    }

    private static readonly AsyncLocal<Frame?> Owner = new();
    private readonly object _gate = new();
    private Task _tail = Task.CompletedTask;

    /// <summary>Runs <paramref name="body"/> after every operation queued before it, in call order.</summary>
    public Task<T> RunAsync<T>(Func<Task<T>> body, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(body);
        var parent = Owner.Value;
        for (var frame = parent; frame is not null; frame = frame.Parent)
        {
            if (ReferenceEquals(frame.Queue, this) && frame.Active)
            {
                return Task.FromException<T>(
                    new EngineException(
                        EngineErrorCodes.EngineFailure,
                        "an operation cannot wait on its own queue",
                        retryable: false
                    )
                );
            }
        }

        Task<T> run;
        lock (_gate)
        {
            var previous = _tail;
            run = Task.Run(() => ContinueAsync(previous, body, cancellationToken, parent), CancellationToken.None);
            // The tail never faults: a failed operation fails its own caller and never poisons the queue.
            _tail = run.ContinueWith(
                static _ => { },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
        }

        return run;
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

    private async Task<T> ContinueAsync<T>(
        Task previous,
        Func<Task<T>> body,
        CancellationToken cancellationToken,
        Frame? parent
    )
    {
        await previous.ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        var turn = new Frame(this, parent);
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
