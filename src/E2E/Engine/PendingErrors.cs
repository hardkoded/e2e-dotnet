// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Engine;

/// <summary>
/// The failures a handle reported as <c>error</c> events, on their way to the step they fail. One reported while a step run through
/// <see cref="StepAsync{TResult}(OperationContext, Func{OperationContext, Task{TResult}}, bool)"/> that verifies (an assertion, <c>waitForURL</c>) is running aborts that step's call, so its wait ends at once and it fails
/// with the reported error, even when its read matched, provided <c>run</c> observes the token it is handed. Core's own assertions and
/// <c>waitForURL</c> check around the call instead (<c>PendingFirstAsync</c>): a report during a blocked read does not end that read at once. Any other waits for the next step that enters the handle, or for the settle: an action that opened a dialog
/// (<c>evaluate('confirm()')</c>) still answers what the dialog's dismissal gave it. Upstream's <c>PendingErrors</c>
/// (<c>engine/pending-errors.ts</c>). Safe for concurrent use: an engine reports from its own threads. <see cref="StepAsync{TResult}(OperationContext, Func{OperationContext, Task{TResult}}, bool)"/> serves the steps an
/// engine's <c>Extend</c> builds, which the session wraps through <c>PendingFirst</c> and <c>EngineResults.WithScreenSteps</c>; the session's own calls use <see cref="ThrowFirst"/> and
/// <see cref="ThrowOver"/>.
/// </summary>
public sealed class PendingErrors
{
    /// <summary>
    /// Failures held for a step or the settle, at most; past it the rest are dropped, so a handler that throws on every event cannot grow the
    /// queue without bound. One handed to a running step is always held. Upstream's <c>MAX_UNSETTLED</c>.
    /// </summary>
    public const int MaxUnsettled = 16;

    private readonly object _gate = new();

    // Failures no step threw yet, oldest first. One handed to a running step stays here until that step throws it, so the settle still finds it
    // when the step never ends.
    private readonly List<Entry> _queue = [];

    // The engine steps that verify, running now and handed nothing yet, oldest first.
    private readonly List<RunningStep> _running = [];

    /// <summary>Whether a failure waits that no step threw yet, held ones included.</summary>
    public bool Waiting
    {
        get
        {
            lock (_gate)
            {
                return _queue.Count > 0;
            }
        }
    }

    /// <summary>
    /// Takes one failure the handle reported. The oldest running step that verifies, and was not given up on, is handed it and its call's token
    /// cancelled (the wait ends at once only if the step's <c>run</c> observes that token);
    /// with no such step it waits for the next step or the settle.
    /// </summary>
    public void Report(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        var entry = new Entry(error);
        RunningStep? handed = null;
        lock (_gate)
        {
            foreach (var step in _running)
            {
                if (step.Given.IsCancellationRequested)
                {
                    continue;
                }

                _running.Remove(step);
                entry.Holder = step;
                step.Handed = entry;
                _queue.Add(entry);
                handed = step;
                break;
            }

            if (handed is null && _queue.Count < MaxUnsettled)
            {
                _queue.Add(entry);
            }
        }

        // Outside the gate: an abort runs the callbacks of what waits on it.
        try
        {
            handed?.Reported.Cancel();
        }
#pragma warning disable CA1031 // The failure is queued already: a callback that throws, or a step that ended meanwhile, must not break the engine's event pump.
        catch (Exception cause)
#pragma warning restore CA1031
        {
            // Only the type is traced: the message may quote what the app printed.
            System.Diagnostics.Trace.TraceWarning(
                "e2e: aborting a step on a reported failure threw " + cause.GetType().Name
            );
        }
    }

    /// <summary>Throws the oldest failure no step threw yet, if any, save one a running step holds.</summary>
    public void ThrowFirst()
    {
        Entry entry;
        lock (_gate)
        {
            var index = _queue.FindIndex(held => held.Holder is null || held.Holder.Given.IsCancellationRequested);
            if (index == -1)
            {
                return;
            }

            entry = _queue[index];
            _queue.RemoveAt(index);
        }

        throw Delivered(entry.Error);
    }

    /// <summary>
    /// Throws a pending failure in place of the <paramref name="cause"/> a step's call failed with: one reported while the call ran is its cause,
    /// as a route handler that failed aborts the request the call waited on. Not when the step was given up on (<paramref name="signal"/>
    /// cancelled), where nothing would read it, nor over <c>ACTION_MAY_HAVE_COMMITTED</c>, which must stay what tells the caller input may have
    /// reached the app. Either way it stays queued. Upstream's <c>throwOver</c>.
    /// </summary>
    public void ThrowOver(Exception cause, CancellationToken signal)
    {
        if (signal.IsCancellationRequested || MayHaveCommitted(cause))
        {
            return;
        }

        ThrowFirst();
    }

    /// <summary>
    /// Empties the queue for the settle, held failures included; the first, if any, is what went wrong and the rest its cascade. Upstream's
    /// <c>drain</c>.
    /// </summary>
    public Exception? Drain()
    {
        lock (_gate)
        {
            var first = _queue.Count == 0 ? null : _queue[0].Error;
            _queue.Clear();
            return first;
        }
    }

    /// <summary>
    /// Runs one engine step. A pending failure is thrown before <paramref name="run"/> starts, and in place of its own failure
    /// (<see cref="ThrowOver"/>). In a step that <paramref name="verifies"/>, one reported while it runs aborts the call <paramref name="run"/>
    /// was handed and is thrown in place of whatever <paramref name="run"/> ends with, success included, so a wait ends once <paramref name="run"/> observes that token (a <paramref name="run"/> that ignores it keeps being awaited) and a read that
    /// matched while the app failed does not pass. Over <c>ACTION_MAY_HAVE_COMMITTED</c> it stays queued instead. Upstream's <c>step</c>.
    /// </summary>
    public Task<TResult> StepAsync<TResult>(
        OperationContext call,
        Func<OperationContext, Task<TResult>> run,
        bool verifies
    )
    {
        ArgumentNullException.ThrowIfNull(call);
        return StepAsync(call, call.Signal, (each, signal) => each with { Signal = signal }, run, verifies);
    }

    /// <summary>The form of <see cref="StepAsync{TResult}(OperationContext, Func{OperationContext, Task{TResult}}, bool)"/> an engine's own steps take: over the <see cref="EngineCall"/> each hears (upstream's <c>step</c> of <c>PendingErrors</c> over <c>call</c>).</summary>
    public Task<TResult> StepAsync<TResult>(EngineCall call, Func<EngineCall, Task<TResult>> run, bool verifies)
    {
        ArgumentNullException.ThrowIfNull(call);
        return StepAsync(call, call.Signal, (each, signal) => each with { Signal = signal }, run, verifies);
    }

    private async Task<TResult> StepAsync<TCall, TResult>(
        TCall call,
        CancellationToken given,
        Func<TCall, CancellationToken, TCall> withSignal,
        Func<TCall, Task<TResult>> run,
        bool verifies
    )
    {
        ArgumentNullException.ThrowIfNull(run);
        ThrowFirst();
        if (!verifies)
        {
            try
            {
                return await run(call).ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                ThrowOver(cause, given);
                throw;
            }
        }

        using var reported = new CancellationTokenSource();
        var step = new RunningStep(given, reported);
        lock (_gate)
        {
            _running.Add(step);
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(given, reported.Token);
        // Given up on: the failure it was handed is released, for the next step or the settle.
        using var abandoned = given.Register(() => Abandon(step));
        TResult result;
        try
        {
            result = await run(withSignal(call, linked.Token)).ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            if (!MayHaveCommitted(cause))
            {
                HandOn(step);
            }

            ThrowOver(cause, given);
            throw;
        }
        finally
        {
            Abandon(step);
        }

        HandOn(step);
        if (!given.IsCancellationRequested)
        {
            ThrowFirst();
        }

        return result;
    }

    // Throws the failure a step was handed, unless it was given up on or the settle took the failure meanwhile; one given up on leaves it queued,
    // for the next step or the settle.
    private void HandOn(RunningStep step)
    {
        Entry entry;
        lock (_gate)
        {
            if (step.Handed is not { } handed || step.Given.IsCancellationRequested)
            {
                return;
            }

            var index = _queue.IndexOf(handed);
            if (index == -1)
            {
                return;
            }

            _queue.RemoveAt(index);
            entry = handed;
        }

        throw Delivered(entry.Error);
    }

    private void Abandon(RunningStep step)
    {
        lock (_gate)
        {
            _running.Remove(step);
            if (step.Handed is { } handed)
            {
                handed.Holder = null;
            }
        }
    }

    /// <summary>
    /// <paramref name="error"/> as a step throws it: a retryable engine error goes out with its code and message but never retryable, so a retry
    /// loop (a locator's, or a screen listing's) cannot catch it, retry, and lose a background failure. Upstream's <c>delivered</c>.
    /// </summary>
    private static Exception Delivered(Exception error) =>
        error is EngineException { Retryable: true } engineError
            ? new EngineException(engineError.Code, engineError.Message, false, error)
            : error;

    private static bool MayHaveCommitted(Exception cause) =>
        cause is E2EException { Code: EngineErrorCodes.ActionMayHaveCommitted };

    // One failure no step threw yet. Holder: the running step that verifies it was handed to, which alone may throw it while it still runs and
    // was not given up on.
    private sealed class Entry(Exception error)
    {
        public Exception Error { get; } = error;

        public RunningStep? Holder { get; set; }
    }

    // One step that runs now: its own call's signal, what aborts the call it hands the engine when a failure is reported, and the failure it was
    // handed.
    private sealed class RunningStep(CancellationToken given, CancellationTokenSource reported)
    {
        public CancellationToken Given { get; } = given;

        public CancellationTokenSource Reported { get; } = reported;

        public Entry? Handed { get; set; }
    }
}
