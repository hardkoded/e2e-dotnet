// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>Cancellation with the engine error taxonomy (upstream <c>engine/timing.ts</c>).</summary>
public static class Timing
{
    /// <summary>
    /// What a call whose signal aborted fails with: <c>OPERATION_TIMEOUT</c> when its budget ran out (<paramref name="timeoutSignal"/> is
    /// cancelled, as upstream's abort reason is a timeout reason), so an engine can still report <c>ACTION_MAY_HAVE_COMMITTED</c>, and
    /// <c>CANCELLED</c> otherwise. Upstream's <c>callAborted</c>; <paramref name="timeoutSignal"/> is <see cref="OperationContext.TimeoutSignal"/>,
    /// which stands for the abort reason a <see cref="CancellationToken"/> lacks.
    /// </summary>
    /// <param name="signal">The call's signal. Upstream's <c>signal</c>.</param>
    /// <param name="timeoutSignal">The token that cancels when the call's budget ran out. Default: never.</param>
    /// <param name="label">What the call does, for the error.</param>
    public static EngineException CallAborted(
        CancellationToken signal,
        CancellationToken timeoutSignal,
        string label
    ) =>
        signal.IsCancellationRequested && timeoutSignal.IsCancellationRequested
            ? new EngineException(EngineErrorCodes.OperationTimeout, label + " timed out", retryable: false)
            : Cancelled(label);

    /// <summary>
    /// Checks cancellation before dispatching the work, then abandons the wait on abort. The work an abort abandons keeps running,
    /// and its late failure is absorbed so it never surfaces as an unobserved exception.
    /// </summary>
    public static async Task<T> RaceAbortAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken, string label)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            throw Cancelled(label);
        }

        var running = work();
        try
        {
            return await running.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw Abandoned(running, label);
        }
    }

    /// <inheritdoc cref="RaceAbortAsync{T}(Func{Task{T}}, CancellationToken, string)"/>
    public static Task RaceAbortAsync(Func<Task> work, CancellationToken cancellationToken, string label) =>
        RaceAbortAsync(
            async () =>
            {
                await work().ConfigureAwait(false);
                return true;
            },
            cancellationToken,
            label
        );

    private static EngineException Abandoned(Task work, string label)
    {
        _ = work.ContinueWith(
            static task => _ = task.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default
        );
        return Cancelled(label);
    }

    private static EngineException Cancelled(string label) =>
        new(EngineErrorCodes.Cancelled, label + " cancelled", retryable: false);
}
