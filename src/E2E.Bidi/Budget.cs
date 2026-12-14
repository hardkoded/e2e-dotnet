// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Bidi;

/// <summary>
/// One operation's budget (as <c>@e2e-dev/electron</c> keeps it): its deadline, the check every input passes, and whether any input went out,
/// which decides how a failure is reported. Port of upstream's <c>Budget</c> in <c>packages/bidi/src/budget.ts</c>.
/// </summary>
internal sealed class Budget : IDisposable
{
    /// <summary>How long before the operation's end a wait inside it gives up, at most. Upstream's <c>WAIT_MARGIN_MS</c>.</summary>
    private static readonly TimeSpan s_waitMargin = TimeSpan.FromMilliseconds(250);

    private readonly TimeSpan _timeout;
    private bool _sent;

    /// <summary>Set when the timeout fired. The timer and the deadline read different clocks, so the timer can fire before the deadline says it expired.</summary>
    private volatile bool _ended;

    /// <summary>
    /// Set when the call's signal first cancelled while <see cref="OperationContext.TimeoutSignal"/> already had: the abort reason is the first
    /// one, as an <c>AbortSignal</c> keeps it, so a caller's cancel that comes after the timeout (or the reverse) changes nothing.
    /// </summary>
    private volatile bool _timedOutFirst;

    /// <summary>Set once the callback that reads <see cref="_timedOutFirst"/> has run. A wait that saw the cancel first reads the signals as they are.</summary>
    private volatile bool _firstAbortSeen;

    private readonly CancellationTokenRegistration _firstAbort;

    /// <summary>Creates the budget of <paramref name="operation"/>, named <paramref name="label"/> in its errors.</summary>
    /// <param name="operation">The operation. Its <see cref="OperationContext.Timeout"/> is the budget; none means unbounded.</param>
    /// <param name="label">What the operation does, for its errors.</param>
    /// <param name="clock">.NET-only: the clock the deadlines read, so a test can drive it. Default: the system's.</param>
    public Budget(OperationContext operation, string label, TimeProvider? clock = null)
    {
        Call = operation;
        Label = label;
        Clock = clock ?? TimeProvider.System;
        _timeout = operation.Timeout ?? Time.Unbounded;
        Deadline = new Deadline(_timeout, Clock);
        Waits = WaitDeadline(_timeout, Clock);
        _firstAbort = operation.Signal.Register(() =>
        {
            _timedOutFirst = operation.TimeoutSignal.IsCancellationRequested;
            _firstAbortSeen = true;
        });
    }

    /// <summary>Stops watching the call's signal.</summary>
    public void Dispose() => _firstAbort.Dispose();

    /// <summary>The operation. Upstream's <c>call</c>.</summary>
    public OperationContext Call { get; }

    /// <summary>What the operation does, for its errors.</summary>
    public string Label { get; }

    /// <summary>The operation's end.</summary>
    public Deadline Deadline { get; }

    /// <summary>
    /// The deadline a wait inside the operation gives up at: a little before the operation's own, so the wait reports what it waited for
    /// rather than a bare timeout.
    /// </summary>
    public Deadline Waits { get; }

    /// <summary>.NET-only: the clock the deadlines read. Upstream reads <c>Date.now()</c>.</summary>
    public TimeProvider Clock { get; }

    /// <summary>The deadline a wait inside a call of <paramref name="timeout"/> gives up at. Upstream's <c>waitDeadline</c>.</summary>
    public static Deadline WaitDeadline(TimeSpan timeout, TimeProvider? clock = null)
    {
        var margin = timeout / 10 < s_waitMargin ? timeout / 10 : s_waitMargin;
        return new Deadline(timeout > margin ? timeout - margin : TimeSpan.Zero, clock ?? TimeProvider.System);
    }

    /// <summary>Whether the call still runs: not cancelled, and neither its timer nor its deadline says it ended. Upstream's <c>live</c>.</summary>
    public bool Live() => !Call.Signal.IsCancellationRequested && !_ended && !Deadline.Expired(Clock.GetUtcNow());

    /// <summary>Throws once the call ended: its caller stopped waiting, and nothing more may reach the app. Upstream's <c>check</c>.</summary>
    public void Check()
    {
        if (Call.Signal.IsCancellationRequested)
        {
            var aborted = Timing.CallAborted(Call.Signal, Reason, Label);
            throw aborted.Code == EngineErrorCodes.OperationTimeout
                ? TimedOut()
                : new EngineException(EngineErrorCodes.Cancelled, $"{Label} was cancelled", retryable: false);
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
    public Task<T> SendAsync<T>(Func<Task<T>> input)
    {
        ArgumentNullException.ThrowIfNull(input);
        Check();
        var earlier = _sent;
        _sent = true;
        var starting = true;

        // A page call inside may wait for the page library's install first: the window lets it see the operation end meanwhile, and holds
        // the input as not sent until the call goes out.
        var window = new SendWindow(this, () =>
        {
            if (!starting || earlier)
            {
                return static () => { };
            }

            _sent = false;
            return () => _sent = true;
        });
        try
        {
            return InputWindows.WithInputWindow(window, input);
        }
        finally
        {
            starting = false;
        }
    }

    /// <inheritdoc cref="SendAsync{T}(Func{Task{T}})"/>
    public Task SendAsync(Func<Task> input) =>
        SendAsync(async () =>
        {
            await input().ConfigureAwait(false);
            return true;
        });

    /// <summary>Runs <paramref name="work"/> within the budget and the operation's signal, its failures translated into engine errors. Upstream's <c>run</c>.</summary>
    public async Task<T> RunAsync<T>(Func<Task<T>> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        try
        {
            return await Timing
                .RaceAbortAsync(
                    () =>
                        Time.WithTimeout(
                            Observed(work()),
                            Max(TimeSpan.FromMilliseconds(1), Deadline.Remaining(Clock.GetUtcNow())),
                            End
                        ),
                    Call.Signal,
                    Label
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            throw BidiErrors.Translate(Aborted(cause), Label, _sent);
        }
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

    /// <summary>The abort reason of the call: its timeout signal when that cancelled first, none when the caller's cancel came first.</summary>
    private CancellationToken Reason => !_firstAbortSeen || _timedOutFirst ? Call.TimeoutSignal : default;

    /// <summary>A cancellation <see cref="Timing.RaceAbortAsync{T}(Func{Task{T}}, CancellationToken, string, CancellationToken)"/> reports, read as the call's abort reason says (<see cref="Timing.CallAborted"/>).</summary>
    private Exception Aborted(Exception cause) =>
        cause is EngineException { Code: EngineErrorCodes.Cancelled }
        && Timing.CallAborted(Call.Signal, Reason, Label).Code == EngineErrorCodes.OperationTimeout
            ? TimedOut()
            : cause;

    private static TimeSpan Max(TimeSpan first, TimeSpan second) => first >= second ? first : second;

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

    private sealed class SendWindow(Budget budget, Func<Action> hold) : IInputWindow
    {
        public void Check() => budget.Check();

        public Action Hold() => hold();
    }
}

/// <summary>
/// The free functions of <c>budget.ts</c> (<c>withBudget</c>, <c>answerOr</c>, <c>answerWithin</c>). .NET-only holder name: C# has no free
/// functions.
/// </summary>
internal static class Budgets
{
    /// <summary>Runs <paramref name="work"/> on a budget of the operation's own. Upstream's <c>withBudget</c>.</summary>
    public static async Task<T> WithBudgetAsync<T>(
        OperationContext operation,
        string label,
        Func<Budget, Task<T>> work,
        TimeProvider? clock = null
    )
    {
        ArgumentNullException.ThrowIfNull(work);
        using var budget = new Budget(operation, label, clock);
        return await budget.RunAsync(() => work(budget)).ConfigureAwait(false);
    }

    /// <summary>A task's answer, or <paramref name="late"/> when it takes longer than <paramref name="timeout"/>. Its failure is the caller's to read. Upstream's <c>answerOr</c>.</summary>
    public static async Task<T> AnswerOrAsync<T>(Task<T> pending, TimeSpan timeout, T late)
    {
        ArgumentNullException.ThrowIfNull(pending);
        var unanswered = new TimeoutException("no answer in time");
        try
        {
            return await Time.WithTimeout(pending, AtLeastOneMillisecond(timeout), () => unanswered)
                .ConfigureAwait(false);
        }
        catch (TimeoutException cause) when (ReferenceEquals(cause, unanswered))
        {
            return late;
        }
    }

    /// <summary>
    /// A task's answer, or null when it fails or takes longer than <paramref name="timeout"/>: for a question the caller can do without. A
    /// cancel is not a failure to answer, and surfaces. Upstream's <c>answerWithin</c>.
    /// </summary>
    public static async Task<T?> AnswerWithinAsync<T>(Task<T> pending, TimeSpan timeout)
    {
        ArgumentNullException.ThrowIfNull(pending);
        try
        {
            return await Time.WithTimeout(pending, AtLeastOneMillisecond(timeout), static () =>
                    new TimeoutException("no answer in time")
                )
                .ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Upstream's catch takes any failure: a question the caller can do without.
        catch (Exception cause) when (cause is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return default;
        }
    }

    private static TimeSpan AtLeastOneMillisecond(TimeSpan timeout) =>
        timeout < TimeSpan.FromMilliseconds(1) ? TimeSpan.FromMilliseconds(1) : timeout;
}
