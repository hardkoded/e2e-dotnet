// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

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
    /// and its late failure is absorbed so it never surfaces as an unobserved exception. An abort whose budget ran out
    /// (<paramref name="timeoutSignal"/> is cancelled, as upstream's abort reason is a timeout reason) rejects as <c>OPERATION_TIMEOUT</c>;
    /// any other abort rejects as <c>CANCELLED</c>.
    /// </summary>
    /// <param name="work">The work to dispatch.</param>
    /// <param name="cancellationToken">The signal that abandons the wait. Upstream's <c>signal</c>.</param>
    /// <param name="label">What the call does, for the error.</param>
    /// <param name="timeoutSignal">The token that cancels when the call's budget ran out. Default: never.</param>
    public static async Task<T> RaceAbortAsync<T>(
        Func<Task<T>> work,
        CancellationToken cancellationToken,
        string label,
        CancellationToken timeoutSignal = default
    )
    {
        if (cancellationToken.IsCancellationRequested)
        {
            throw CallAborted(cancellationToken, timeoutSignal, label);
        }

        var running = work();
        try
        {
            return await running.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw Abandoned(running, CallAborted(cancellationToken, timeoutSignal, label));
        }
    }

    /// <inheritdoc cref="RaceAbortAsync{T}(Func{Task{T}}, CancellationToken, string, CancellationToken)"/>
    public static Task RaceAbortAsync(
        Func<Task> work,
        CancellationToken cancellationToken,
        string label,
        CancellationToken timeoutSignal = default
    ) =>
        RaceAbortAsync(
            async () =>
            {
                await work().ConfigureAwait(false);
                return true;
            },
            cancellationToken,
            label,
            timeoutSignal
        );

    /// <summary>How long before a call's end a wait inside it gives up, at most. Upstream's <c>WAIT_MARGIN_MS</c>.</summary>
    private static readonly TimeSpan s_waitMargin = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// The deadline a wait inside a call of <paramref name="timeout"/> gives up at: a little before the call's own, so it reports what it
    /// waited for rather than a bare timeout. Upstream's <c>waitDeadline</c>.
    /// </summary>
    /// <param name="timeout">The call's budget.</param>
    /// <param name="clock">.NET-only: the clock the deadline reads, so a test can drive it. Default: the system's.</param>
    public static Deadline WaitDeadline(TimeSpan timeout, TimeProvider? clock = null)
    {
        var margin = timeout / 10 < s_waitMargin ? timeout / 10 : s_waitMargin;
        return new Deadline(timeout > margin ? timeout - margin : TimeSpan.Zero, clock ?? TimeProvider.System);
    }

    /// <summary>
    /// The default <see cref="CallFailureTranslation"/>: a classified error stays as it is, except that a timeout, a cancellation, or a
    /// retryable failure after input went out is <c>ACTION_MAY_HAVE_COMMITTED</c>, which the harness never retries. Anything else is
    /// <c>ENGINE_FAILURE</c>, or <c>ACTION_MAY_HAVE_COMMITTED</c> once input went out. Upstream's <c>translateCallFailure</c>.
    /// </summary>
    public static Exception TranslateCallFailure(Exception cause, string label, bool committed)
    {
        ArgumentNullException.ThrowIfNull(cause);
        if (cause is E2EException and not EngineException)
        {
            return committed && ((E2EException)cause).Code == EngineErrorCodes.Cancelled
                ? MayHaveCommitted(label, cause)
                : cause;
        }

        if (cause is EngineException engine)
        {
            return
                committed
                && (engine.Code is EngineErrorCodes.OperationTimeout or EngineErrorCodes.Cancelled || engine.Retryable)
                ? MayHaveCommitted(label, engine)
                : engine;
        }

        var firstLine = cause.Message.Split('\n')[0].TrimEnd('\r');
        return new EngineException(
            committed ? EngineErrorCodes.ActionMayHaveCommitted : EngineErrorCodes.EngineFailure,
            $"{label} failed: {firstLine}",
            retryable: false,
            cause
        );
    }

    private static EngineException MayHaveCommitted(string label, Exception classified) =>
        new(
            EngineErrorCodes.ActionMayHaveCommitted,
            $"{label}: {classified.Message}; its input may have reached the app",
            retryable: false,
            classified
        );

    private static EngineException Abandoned(Task work, EngineException aborted)
    {
        _ = work.ContinueWith(
            static task => _ = task.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default
        );
        return aborted;
    }

    private static EngineException Cancelled(string label) =>
        new(EngineErrorCodes.Cancelled, label + " cancelled", retryable: false);
}

/// <summary>Maps what a call failed with onto the engine taxonomy; <paramref name="committed"/> says input may already have reached the app. Upstream's <c>CallFailureTranslation</c>.</summary>
public delegate Exception CallFailureTranslation(Exception cause, string label, bool committed);

/// <summary>
/// One engine call's budget: its deadline, the check every input passes, and whether any input went out, which decides how a failure is
/// reported. Upstream's <c>CallBudget</c> (<c>engine/timing.ts</c>); the engines' budgets derive from it with their own failure translation.
/// </summary>
public class CallBudget : IDisposable
{
    private readonly CallFailureTranslation _translate;
    private readonly TimeSpan _timeout;
    private readonly CancellationTokenRegistration _firstAbort;

    /// <summary>Set when the budget ran out. The timer and the deadline read different clocks, so the timer can fire before the deadline says it expired.</summary>
    private volatile bool _ended;

    /// <summary>
    /// Set when the call's signal first cancelled while <see cref="OperationContext.TimeoutSignal"/> already had: the abort reason is the first
    /// one, as an <c>AbortSignal</c> keeps it, so a caller's cancel that comes after the timeout (or the reverse) changes nothing.
    /// </summary>
    private volatile bool _timedOutFirst;

    /// <summary>Set once the callback that reads <see cref="_timedOutFirst"/> has run. A wait that saw the cancel first reads the signals as they are.</summary>
    private volatile bool _firstAbortSeen;

    private bool _committed;

    /// <summary>Creates the budget of <paramref name="call"/>, named <paramref name="label"/> in its errors.</summary>
    /// <param name="call">The call. Its <see cref="OperationContext.Timeout"/> is the budget; none means unbounded.</param>
    /// <param name="label">What the call does, for its errors.</param>
    /// <param name="translate">How a failure is reported. Default: <see cref="Timing.TranslateCallFailure"/>.</param>
    /// <param name="clock">.NET-only: the clock the deadlines read, so a test can drive it. Default: the system's.</param>
    public CallBudget(
        OperationContext call,
        string label,
        CallFailureTranslation? translate = null,
        TimeProvider? clock = null
    )
    {
        ArgumentNullException.ThrowIfNull(call);
        Call = call;
        Label = label;
        Clock = clock ?? TimeProvider.System;
        _translate = translate ?? Timing.TranslateCallFailure;
        _timeout = call.Timeout ?? Time.Unbounded;
        Deadline = new Deadline(_timeout, Clock);
        Waits = Timing.WaitDeadline(_timeout, Clock);
        _firstAbort = call.Signal.Register(() =>
        {
            _timedOutFirst = call.TimeoutSignal.IsCancellationRequested;
            _firstAbortSeen = true;
        });
    }

    /// <summary>The call.</summary>
    public OperationContext Call { get; }

    /// <summary>What the call does, for its errors.</summary>
    public string Label { get; }

    /// <summary>The call's end.</summary>
    public Deadline Deadline { get; }

    /// <summary>The deadline a wait inside the call gives up at (<see cref="Timing.WaitDeadline"/>).</summary>
    public Deadline Waits { get; }

    /// <summary>.NET-only: the clock the deadlines read. Upstream reads <c>Date.now()</c>.</summary>
    public TimeProvider Clock { get; }

    /// <summary>Whether input went out. Upstream's <c>sent</c>.</summary>
    public bool Sent => _committed;

    /// <summary>Stops watching the call's signal.</summary>
    public void Dispose()
    {
        _firstAbort.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>Whether the call still runs: not cancelled, and neither its timer nor its deadline says it ended. Upstream's <c>live</c>.</summary>
    public bool Live() => !Call.Signal.IsCancellationRequested && !_ended && !Deadline.Expired(Clock.GetUtcNow());

    /// <summary>Throws once the call ended: its caller stopped waiting, and nothing more may reach the app. Upstream's <c>check</c>.</summary>
    public void Check()
    {
        if (Call.Signal.IsCancellationRequested)
        {
            throw Aborted();
        }

        if (_ended || Deadline.Expired(Clock.GetUtcNow()))
        {
            throw TimedOut();
        }
    }

    /// <summary>
    /// Sends one input, through the check. From here on a timeout or a vanished node is <c>ACTION_MAY_HAVE_COMMITTED</c>, which the harness
    /// never retries. Upstream's <c>send</c>.
    /// </summary>
    public virtual Task<T> SendAsync<T>(Func<Task<T>> input)
    {
        ArgumentNullException.ThrowIfNull(input);
        Check();
        _committed = true;
        return input();
    }

    /// <inheritdoc cref="SendAsync{T}(Func{Task{T}})"/>
    public Task SendAsync(Func<Task> input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return SendAsync(async () =>
        {
            await input().ConfigureAwait(false);
            return true;
        });
    }

    /// <summary>
    /// Takes back what <see cref="SendAsync{T}(Func{Task{T}})"/> marked, for an input that reached nothing after all (a refusal, or a call still
    /// held before it goes out), and returns what marks it sent again. It clears the mark whatever was sent before, so only the caller knows the
    /// input is the call's first: it must not withdraw a later one, or an earlier input that went out reads as unsent. Upstream's <c>withdraw</c>.
    /// </summary>
    public Action Withdraw()
    {
        _committed = false;
        return () => _committed = true;
    }

    /// <summary>
    /// Runs <paramref name="work"/> within the budget and the call's signal, its failures translated into engine errors. A call that already
    /// ended never runs it. A call that times out while a wait inside it is in a later read reports what the wait last saw. Upstream's <c>run</c>.
    /// </summary>
    public async Task<T> RunAsync<T>(Func<Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        PollReadsOptions? poll = null;
        using var aborted = Call.Signal.Register(() => poll = Time.SampledPoll(Waits));
        try
        {
            Check();
            return await Timing
                .RaceAbortAsync(
                    () =>
                        Time.WithTimeout(
                            Observed(work()),
                            Max(TimeSpan.FromMilliseconds(1), Deadline.Remaining(Clock.GetUtcNow())),
                            () =>
                            {
                                poll = Time.SampledPoll(Waits);
                                return End();
                            }
                        ),
                    Call.Signal,
                    Label
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            var failure = Reclassified(cause);
            var timedOut = !_committed && failure is EngineException { Code: EngineErrorCodes.OperationTimeout };

            // .NET-only: a token's callbacks run in reverse order of registration and on another thread, so the wait may not be captured yet
            // when the abort reaches here; a wait still inside its read is running when the failure is read.
            poll ??= Time.SampledPoll(Waits);
            throw _translate(timedOut && poll is not null ? PollFailure(poll, failure) : failure, Label, _committed);
        }
    }

    /// <summary>
    /// The failure of a call that timed out during a wait: what the wait gives up with (such as why the element was not actionable), unless
    /// that failure is a retryable engine error, which the caller would ask again, so the plain timeout stands. Upstream's <c>pollFailure</c>.
    /// </summary>
    private static Exception PollFailure(PollReadsOptions poll, Exception timeout)
    {
        if (poll.OnTimeout is not { } onTimeout)
        {
            // .NET-only: an async onTimeout is a task here where upstream's is a promise, which is no Error there either: the plain timeout stands.
            if (poll.OnTimeoutAsync is { } asynchronous)
            {
                _ = asynchronous(timeout)
                    .ContinueWith(
                        static settled => _ = settled.Exception,
                        CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted,
                        TaskScheduler.Default
                    );
            }

            return timeout;
        }

        var failure = onTimeout(timeout);
        return failure is EngineException { Retryable: true } engine && EngineErrorCodes.IsRetryable(engine.Code)
            ? timeout
            : failure;
    }

    /// <inheritdoc cref="RunAsync{T}(Func{Task{T}})"/>
    public async Task RunAsync(Func<Task> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        await RunAsync(async () =>
            {
                await work().ConfigureAwait(false);
                return true;
            })
            .ConfigureAwait(false);
    }

    /// <summary>
    /// <paramref name="work"/> itself, with a failure it has after the budget gave up on it read, so it is never an unobserved task
    /// exception. .NET-only: JavaScript reports an unhandled rejection only when nothing handles it, and a timed-out race handles it.
    /// </summary>
    private static Task<T> Observed<T>(Task<T> work)
    {
        _ = work.ContinueWith(
            static task => _ = task.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default
        );
        return work;
    }

    private static TimeSpan Max(TimeSpan first, TimeSpan second) => first >= second ? first : second;

    /// <summary>The abort reason of the call: its timeout signal when that cancelled first, none when the caller's cancel came first.</summary>
    private CancellationToken Reason => !_firstAbortSeen || _timedOutFirst ? Call.TimeoutSignal : default;

    /// <summary>What the call's abort means: its budget ran out, or its caller cancelled it. Upstream's <c>aborted</c>.</summary>
    private EngineException Aborted() =>
        Timing.CallAborted(Call.Signal, Reason, Label).Code == EngineErrorCodes.OperationTimeout
            ? End()
            : new EngineException(EngineErrorCodes.Cancelled, $"{Label} was cancelled", retryable: false);

    /// <summary>A cancellation <see cref="Timing.RaceAbortAsync{T}(Func{Task{T}}, CancellationToken, string, CancellationToken)"/> reports, read as the call's abort reason says.</summary>
    private Exception Reclassified(Exception cause) =>
        cause is EngineException { Code: EngineErrorCodes.Cancelled }
        && Aborted() is { Code: EngineErrorCodes.OperationTimeout } timedOut
            ? timedOut
            : cause;

    private EngineException End()
    {
        _ended = true;
        return TimedOut();
    }

    private EngineException TimedOut() =>
        new(
            EngineErrorCodes.OperationTimeout,
            $"{Label} timed out after {(long)_timeout.TotalMilliseconds}ms",
            retryable: false
        );
}
