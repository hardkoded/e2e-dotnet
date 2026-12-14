// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Electron;

/// <summary>
/// One operation's budget: its deadline, the check every input passes, and whether any input went out, which decides how a failure is
/// reported. Port of upstream's <c>Budget</c> in <c>budget.ts</c>.
/// </summary>
public sealed class Budget : IDisposable
{
    /// <summary>How long before the operation's end a wait inside it gives up, at most.</summary>
    private static readonly TimeSpan WaitMargin = TimeSpan.FromMilliseconds(250);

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
        Operation = operation;
        Label = label;
        Clock = clock ?? TimeProvider.System;
        _timeout = operation.Timeout ?? Time.Unbounded;
        Deadline = new Deadline(_timeout, Clock);
        var margin = _timeout / 10 < WaitMargin ? _timeout / 10 : WaitMargin;
        Waits = new Deadline(_timeout > margin ? _timeout - margin : TimeSpan.Zero, Clock);
        _firstAbort = operation.Signal.Register(() =>
        {
            _timedOutFirst = operation.TimeoutSignal.IsCancellationRequested;
            _firstAbortSeen = true;
        });
    }

    /// <summary>Stops watching the call's signal.</summary>
    public void Dispose() => _firstAbort.Dispose();

    /// <summary>The operation.</summary>
    public OperationContext Operation { get; }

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

    /// <summary>Throws once the operation ended: its caller stopped waiting, and nothing more may reach the app.</summary>
    public void Check()
    {
        if (Operation.Signal.IsCancellationRequested)
        {
            var aborted = Timing.CallAborted(Operation.Signal, Reason, Label);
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
    /// never retries.
    /// </summary>
    public Task<T> SendAsync<T>(Func<Task<T>> input)
    {
        Check();
        _sent = true;
        return input();
    }

    /// <inheritdoc cref="SendAsync{T}(Func{Task{T}})"/>
    public Task SendAsync(Func<Task> input)
    {
        Check();
        _sent = true;
        return input();
    }

    /// <summary>
    /// Sends one input as <see cref="SendAsync{T}(Func{Task{T}})"/> does, but when <paramref name="refused"/> says its answer is a
    /// refusal that reached nothing, leaves the budget as it was before, so a later timeout in a retry is not reported as one that
    /// may have committed. Upstream's <c>sendUnlessRefused</c>.
    /// </summary>
    public async Task<T> SendUnlessRefusedAsync<T>(Func<Task<T>> input, Func<T, bool> refused)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(refused);
        var before = _sent;
        var answer = await SendAsync(input).ConfigureAwait(false);
        if (refused(answer))
        {
            _sent = before;
        }

        return answer;
    }

    /// <summary>Runs <paramref name="work"/> within the budget and the operation's signal, its failures translated into engine errors.</summary>
    public async Task<T> RunAsync<T>(Func<Task<T>> work)
    {
        try
        {
            return await Timing
                .RaceAbortAsync(
                    () =>
                        Time.WithTimeout(
                            work(),
                            Max(TimeSpan.FromMilliseconds(1), Deadline.Remaining(Clock.GetUtcNow())),
                            End
                        ),
                    Operation.Signal,
                    Label
                )
                .ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            throw ElectronErrors.Translate(Aborted(cause), Label, _sent);
        }
    }

    /// <inheritdoc cref="RunAsync{T}(Func{Task{T}})"/>
    public async Task RunAsync(Func<Task> work) =>
        await RunAsync(async () =>
            {
                await work().ConfigureAwait(false);
                return true;
            })
            .ConfigureAwait(false);

    /// <summary>The abort reason of the call: its timeout signal when that cancelled first, none when the caller's cancel came first.</summary>
    private CancellationToken Reason => !_firstAbortSeen || _timedOutFirst ? Operation.TimeoutSignal : default;

    /// <summary>A cancellation <see cref="Timing.RaceAbortAsync{T}(Func{Task{T}}, CancellationToken, string, CancellationToken)"/> reports, read as the call's abort reason says (<see cref="Timing.CallAborted"/>).</summary>
    private Exception Aborted(Exception cause) =>
        cause is EngineException { Code: EngineErrorCodes.Cancelled }
        && Timing.CallAborted(Operation.Signal, Reason, Label).Code == EngineErrorCodes.OperationTimeout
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
}

/// <summary>
/// The free functions of <c>budget.ts</c> (<c>withBudget</c>, <c>answerWithin</c>). .NET-only holder name: C# has no free functions.
/// </summary>
public static class Budgets
{
    /// <summary>Runs <paramref name="work"/> on a budget of the operation's own. Upstream's <c>withBudget</c>.</summary>
    public static async Task<T> WithBudgetAsync<T>(
        OperationContext operation,
        string label,
        Func<Budget, Task<T>> work,
        TimeProvider? clock = null
    )
    {
        using var budget = new Budget(operation, label, clock);
        return await budget.RunAsync(() => work(budget)).ConfigureAwait(false);
    }

    /// <inheritdoc cref="WithBudgetAsync{T}(OperationContext, string, Func{Budget, Task{T}}, TimeProvider?)"/>
    public static async Task WithBudgetAsync(
        OperationContext operation,
        string label,
        Func<Budget, Task> work,
        TimeProvider? clock = null
    )
    {
        using var budget = new Budget(operation, label, clock);
        await budget.RunAsync(() => work(budget)).ConfigureAwait(false);
    }

    /// <summary>
    /// A task's answer, or <c>default</c> when it fails or takes longer than <paramref name="timeout"/>: for a question the caller can do
    /// without. Upstream's <c>answerWithin</c>.
    /// </summary>
    /// <param name="pending">The question.</param>
    /// <param name="timeout">How long it gets, at least 1 ms.</param>
    /// <param name="clock">.NET-only: the clock the timeout reads, so a test can drive it. Default: the system's.</param>
    public static async Task<T?> AnswerWithinAsync<T>(Task<T> pending, TimeSpan timeout, TimeProvider? clock = null)
    {
        try
        {
            using var timer = new CancellationTokenSource();
            var expired = Task.Delay(
                timeout > TimeSpan.FromMilliseconds(1) ? timeout : TimeSpan.FromMilliseconds(1),
                clock ?? TimeProvider.System,
                timer.Token
            );
            try
            {
                if (await Task.WhenAny(pending, expired).ConfigureAwait(false) == expired)
                {
                    // The question stays unanswered: its late failure is absorbed.
                    _ = pending.ContinueWith(
                        static task => _ = task.Exception,
                        CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted,
                        TaskScheduler.Default
                    );
                    return default;
                }
            }
            finally
            {
                await timer.CancelAsync().ConfigureAwait(false);
            }

            return await pending.ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Upstream's answerWithin answers undefined for any failure.
        catch (Exception)
#pragma warning restore CA1031
        {
            return default;
        }
    }
}
