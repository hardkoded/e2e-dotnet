// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E;

/// <summary>
/// The cancellation signal an attempt's operations run under (upstream's <c>run/budget.ts</c> <c>AttemptBudget</c>). The body runs under the
/// test's own signal, which its timeout cancels. Each teardown then <see cref="Enter"/>s a budget of its own, so the session can still drive the
/// app after the body timed out or was cancelled: the new signal follows the run's interrupt, not the test timeout. Operations read the signal
/// at call time, so a fixture acquired in the body keeps working afterwards. Work a phase left running reads an ended budget, whichever phase runs
/// now: a body past its timeout resumes during its own teardown or the next test, and may reach that test's budget through a worker fixture.
/// </summary>
internal sealed class AttemptBudget : IDisposable
{
    private readonly object _gate = new();
    private readonly List<CancellationTokenSource> _sources;
    private readonly Func<E2EException>? _closed;
    private readonly CancellationTokenSource _body = new();
    private readonly CancellationTokenSource _bodyTimedOut = new();
    private readonly CancellationTokenRegistration _testEnded;
    private CancellationTokenSource _current;
    private (CancellationToken Reading, CancellationTokenSource Phase, CancellationToken Token)? _combined;
    private bool _disposed;
    private bool _cancelledByOwner;
    private bool _aborted;

    /// <summary>
    /// Starts with the test's own signal; the budget owns it and disposes it. <paramref name="closed"/> is what an operation fails with once the
    /// session has closed (upstream's <c>StandaloneSessionOptions.closed</c>, the reason the ended signal aborts with); a bare cancellation when absent.
    /// </summary>
    /// <param name="test">The test's own signal.</param>
    /// <param name="closed">What an operation fails with once the session has closed.</param>
    /// <param name="firedByTimeout">
    /// .NET-only: says, as <paramref name="test"/> cancels, whether its own timeout did it (not the run's interrupt or a caller). Default: no
    /// cancel is a timeout. Upstream tells the two by the abort reason of the signal; a <see cref="CancellationToken"/> carries none.
    /// </param>
    public AttemptBudget(
        CancellationTokenSource test,
        Func<E2EException>? closed = null,
        Func<bool>? firedByTimeout = null
    )
    {
        ArgumentNullException.ThrowIfNull(test);
        _sources = [test, _body, _bodyTimedOut];
        _current = _body;
        _closed = closed;
        // The body's signal is a source of the budget's own, ended by the test's: the timeout signal cancels before it does, so whoever sees
        // the body's signal cancelled sees its timeout signal as well, and a cancel by the owner (or an earlier one) is never read as a timeout.
        TimeoutSignals.Set(_body.Token, _bodyTimedOut.Token);
        _testEnded = test.Token.Register(() =>
        {
            var fired = firedByTimeout?.Invoke() == true;
            bool timedOut;
            lock (_gate)
            {
                timedOut = fired && !_cancelledByOwner && !_aborted && !_body.IsCancellationRequested;
            }

            if (timedOut)
            {
                _bodyTimedOut.Cancel();
            }

            _body.Cancel();
        });
    }

    /// <summary>True while the test's own signal is the running phase's budget, and the budget's owner has not cancelled it with <see cref="CancelCurrentAsync"/>.</summary>
    public bool TestSignalIsOwn
    {
        get
        {
            lock (_gate)
            {
                return !_cancelledByOwner && !_disposed && ReferenceEquals(_current, _body);
            }
        }
    }

    /// <summary>
    /// The running phase's deadline (upstream's <c>AttemptBudget.deadline</c>): the test's in the body, a hook's cleanup budget in a teardown. Null
    /// where the phase has none. The session keeps it equal to the one its screen and browser cap their steps with.
    /// </summary>
    public Deadline? Deadline
    {
        get => PollScopes.LeftRunning() ? new Deadline(TimeSpan.Zero, TimeProvider.System) : field;
        set;
    }

    /// <summary>What the running phase's signal aborts with when the test's own timeout fired (upstream's <c>signal.reason</c>); null when it did not. Set by the session.</summary>
    public Func<Exception?>? Reason { get; set; }

    /// <summary>The error a wait that the phase's signal cancelled fails with: the closed session's, the timeout's, or null for a bare cancellation.</summary>
    public Exception? AbortReason()
    {
        bool closing;
        lock (_gate)
        {
            closing = _cancelledByOwner;
        }

        return closing && _closed is not null ? _closed() : Reason?.Invoke();
    }

    /// <summary>
    /// The signal the running phase's operations are cancelled with; an ended one for work a phase left running (upstream's <c>ENDED</c>).
    /// Inside an <c>expect.poll</c> read or a <c>toPass</c> try it also ends with that read or try (upstream's <c>readSignal()</c>).
    /// </summary>
    public CancellationToken Token
    {
        get
        {
            lock (_gate)
            {
                // A phase that ended for a reason of its own (a closed session) starts nothing more, and the reason is the error.
                return _disposed ? (_closed is null ? new CancellationToken(canceled: true) : throw _closed())
                    : PollScopes.LeftRunning() ? new CancellationToken(canceled: true)
                    : PollScopes.PollReadSignal() is { CanBeCanceled: true } reading ? EndingWith(reading)
                    : _current.Token;
            }
        }
    }

    // The running phase's signal that also ends with a read or try, one per read and phase (upstream's cached `AbortSignal.any`). Called under the gate.
    private CancellationToken EndingWith(CancellationToken reading)
    {
        if (_combined is not { } combined || combined.Reading != reading || combined.Phase != _current)
        {
            var source = CancellationTokenSource.CreateLinkedTokenSource(reading, _current.Token);
            _sources.Add(source);
            _combined = (reading, _current, source.Token);
        }

        return _combined.Value.Token;
    }

    /// <summary>
    /// Switches to a fresh budget that follows <paramref name="interrupt"/>: cancelling the run cancels it, and the test timeout does not. Cancelling
    /// the returned source cancels only that budget's operations.
    /// </summary>
    public CancellationTokenSource Enter(CancellationToken interrupt)
    {
        var budget = CancellationTokenSource.CreateLinkedTokenSource(interrupt);
        lock (_gate)
        {
            _sources.Add(budget);
            _current = budget;
        }

        return budget;
    }

    /// <summary>True once <see cref="AbortAsync"/> cancelled the attempt: what it ended is not a timeout.</summary>
    public bool Aborted
    {
        get
        {
            lock (_gate)
            {
                return _aborted;
            }
        }
    }

    /// <summary>
    /// Cancels the body's operations without ending the session or timing the test out (upstream's <c>attemptAbort.abort()</c>, which
    /// <c>strayFailure</c> calls before it cuts the body): the steps the body had running fail on the aborted budget.
    /// </summary>
    public Task AbortAsync() => CancelAsync(byOwner: false);

    /// <summary>
    /// Cancels the body's operations once the body ended, and only them: the test's own signal stays as it is, so nothing reads what this ends as a
    /// timeout (upstream's <c>attemptAbort.abort()</c>, whose reason is not a <c>TestTimeoutError</c>).
    /// </summary>
    public async Task AbortBodyAsync()
    {
        try
        {
            await _body.CancelAsync().ConfigureAwait(false);
        }
        catch (ObjectDisposedException released)
        {
            // The session was released already: its operations are cancelled with it.
            System.Diagnostics.Debug.WriteLine(released.Message);
        }
    }

    /// <summary>Cancels the running phase's operations, as upstream's close does for the operations the test left running.</summary>
    public Task CancelCurrentAsync() => CancelAsync(byOwner: true);

    private async Task CancelAsync(bool byOwner)
    {
        CancellationTokenSource current;
        CancellationTokenSource test;
        lock (_gate)
        {
            current = _current;
            test = _sources.Count > 0 ? _sources[0] : current;
            _cancelledByOwner |= byOwner;
            _aborted |= !byOwner;
        }

        try
        {
            await current.CancelAsync().ConfigureAwait(false);
            // The body's signal follows the test's own, which the owner's cancel has always ended too: what reads the test's source sees it.
            if (ReferenceEquals(current, _body))
            {
                await test.CancelAsync().ConfigureAwait(false);
            }
        }
        catch (ObjectDisposedException)
        {
            // The session was released already: its operations are cancelled with it.
            return;
        }
    }

    public void Dispose()
    {
        // Outside the lock: disposing the registration waits for a callback that is running, and that callback takes the lock.
        _testEnded.Dispose();
        lock (_gate)
        {
            _disposed = true;
            TimeoutSignals.Remove(_body.Token);
            foreach (var source in _sources)
            {
                source.Dispose();
            }

            _sources.Clear();
        }
    }
}

/// <summary>
/// What times a phase out, as the steps running in it see it (upstream's <c>PhaseTimeout</c>, <c>run/budget.ts</c>). An engine call gets what is
/// left of the phase as its budget, since that is how an engine that cannot be cancelled stops at the deadline, so a call still running then ends
/// on a timer of its own, a moment before or after the phase's.
/// </summary>
internal interface IPhaseTimeout
{
    /// <summary>
    /// Times the phase out now when its deadline has arrived, and says whether it did. A step that just failed calls it: one that failed at the
    /// deadline lost to it, whichever timer fired first (upstream's <c>timeOutIfDue</c>).
    /// </summary>
    bool TimeOutIfDue();
}

/// <summary>
/// The test timeout one attempt runs on, and what <c>test.setTimeout</c> does to it (upstream's <c>AttemptTimeout</c>, <c>run/budget.ts</c>).
/// The port enforces the timeout with the test's cancellation source, which upstream's race does with a timer; <see cref="Set(TimeSpan)"/> moves both the
/// source's timer and the deadline that caps the session's steps. Upstream's
/// <c>race</c> is the test's cancellation source here.
/// </summary>
internal sealed class AttemptTimeout(
    CancellationTokenSource test,
    TimeSpan timeout,
    TimeProvider clock,
    Action<TimeSpan, Deadline> onMoved,
    AttemptBudget? budget = null
) : IPhaseTimeout
{
    /// <summary>
    /// How long before its time a timer may fire: it counts whole milliseconds on another clock (upstream's <c>TIMER_EARLY_MS</c>, 1 ms). A .NET timer
    /// counts on a tick clock apart from the wall clock the deadline reads, so one can wake a little over a millisecond early, and under load on a shared runner more than two (2.25 ms was seen); ten covers it. .NET-only: upstream's is 1 ms.
    /// </summary>
    private static readonly TimeSpan s_timerEarly = TimeSpan.FromMilliseconds(10);

    private readonly DateTimeOffset _startedAt = clock.GetUtcNow();
    private readonly Lock _gate = new();
    private TimeSpan _current = timeout;
    private DateTimeOffset? _endsAt = IsTimed(timeout) ? clock.GetUtcNow() + timeout : null;
    private bool _ended;

    /// <summary>What was left when the clock stopped (upstream's <c>stoppedMs</c>); null while it runs, infinite for a timeout that is not timed.</summary>
    private TimeSpan? _stoppedLeft;

    /// <summary>Ends this attempt's timeout: a later <see cref="Set(TimeSpan)"/> changes nothing (upstream's <c>ended</c>), as a serial member's does once the next one starts.</summary>
    public void End()
    {
        lock (_gate)
        {
            _ended = true;
        }
    }

    /// <inheritdoc />
    public bool TimeOutIfDue()
    {
        // Asked from the failing step's own async flow: one the phase left running is not the phase's. Upstream's race also answers false once its
        // work settled (workSettled); the port's race is the test's cancellation source, so that is the ended attempt checked below.
        if (PollScopes.LeftRunning())
        {
            return false;
        }

        // Only while the test's own signal is the running phase's: a teardown's budget is not this timeout's.
        if (budget is { TestSignalIsOwn: false })
        {
            return false;
        }

        lock (_gate)
        {
            // An ended attempt, a stopped clock, and a timeout that is zero or infinite time nothing out.
            if (
                _ended
                || _stoppedLeft is not null
                || _endsAt is not { } ends
                || ends - clock.GetUtcNow() > s_timerEarly
            )
            {
                return false;
            }
        }

        // Outside the gate: cancelling runs the signal's callbacks, which can read Timeout.
        if (!test.IsCancellationRequested)
        {
            TryCancel();
        }

        return true;
    }

    /// <summary>The timeout in force: the one given, or what <see cref="Set(TimeSpan)"/> changed it to (upstream's <c>timeoutMs</c>).</summary>
    public TimeSpan Timeout
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    /// <summary>Whether the timeout in force has elapsed since the attempt started, whether or not the test's timer ran yet.</summary>
    public bool Expired
    {
        get
        {
            lock (_gate)
            {
                // A timeout that is zero or infinite never elapses, as the session's own timer is not armed for it, and a stopped clock times nothing out.
                return _stoppedLeft is null && _endsAt is { } ends && clock.GetUtcNow() >= ends;
            }
        }
    }

    /// <summary>
    /// Gives the attempt a timeout of <paramref name="timeout"/>, counted from its start like the one it replaces: the deadline moves with it, and one
    /// moved into the past cancels the test's signal at once. False, changing nothing,
    /// once the timeout fired: work the test left running cannot move it any more.
    /// </summary>
    public bool Set(TimeSpan timeout) => Set(_ => timeout);

    /// <summary>
    /// Gives the attempt the timeout <paramref name="update"/> makes of the one in force (upstream's <c>TimeoutUpdate</c>), as <see cref="Set(TimeSpan)"/> does.
    /// </summary>
    public bool Set(Func<TimeSpan, TimeSpan> update)
    {
        var cancelNow = false;
        lock (_gate)
        {
            if (_ended || test.IsCancellationRequested)
            {
                return false;
            }

            var timeout = update(_current);
            var wasTimed = IsTimed(_current);
            var delta = timeout - _current;
            _current = timeout;
            if (_stoppedLeft is { } kept)
            {
                // While the clock is stopped, what it hands back moves instead (upstream's set).
                _stoppedLeft = IsTimed(timeout)
                    ? TimeSpan.FromTicks(Math.Max(0, (IsTimed(kept) ? kept + delta : timeout).Ticks))
                    : System.Threading.Timeout.InfiniteTimeSpan;
                return true;
            }

            if (!IsTimed(timeout))
            {
                // No timeout any more: nothing times the test out, and no deadline caps its steps.
                _endsAt = null;
                onMoved(timeout, new Deadline(DateTimeOffset.MaxValue));
                try
                {
                    test.CancelAfter(System.Threading.Timeout.InfiniteTimeSpan);
                }
                catch (ObjectDisposedException)
                {
                    return false;
                }

                return true;
            }

            _endsAt = _endsAt is { } ends && wasTimed ? ends + delta : _startedAt + timeout;
            var deadline = new Deadline(_endsAt.Value);
            onMoved(timeout, deadline);
            try
            {
                // Armed under the gate, so the last change published is the last one armed.
                var remaining = deadline.Remaining(clock.GetUtcNow());
                if (remaining == TimeSpan.Zero)
                {
                    cancelNow = true;
                }
                else
                {
                    test.CancelAfter(remaining);
                }
            }
            catch (ObjectDisposedException)
            {
                // The attempt ended and released its signal.
                return false;
            }
        }

        if (cancelNow)
        {
            // Outside the gate: cancelling runs the signal's callbacks, which can read Timeout.
            try
            {
                test.Cancel();
            }
            catch (ObjectDisposedException)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Stops the clock and keeps what is left (upstream's <c>stop</c>), as <c>e2e run --step</c> does while a step is held. False when nothing is
    /// left, as after code that blocked the thread: the test times out now instead, and the clock keeps running.
    /// </summary>
    public bool Stop()
    {
        lock (_gate)
        {
            if (_ended)
            {
                return false;
            }

            if (_stoppedLeft is not null)
            {
                return true;
            }

            if (_endsAt is not { } ends)
            {
                // Nothing times the test out, so there is nothing to keep.
                _stoppedLeft = System.Threading.Timeout.InfiniteTimeSpan;
                return true;
            }

            var left = new Deadline(ends).Remaining(clock.GetUtcNow());
            if (left > TimeSpan.Zero)
            {
                _stoppedLeft = left;
                TryCancelAfter(System.Threading.Timeout.InfiniteTimeSpan);
                return true;
            }
        }

        // Outside the gate: cancelling runs the signal's callbacks, which can read Timeout.
        TryCancel();
        return false;
    }

    /// <summary>Gives the running phase what was left when the clock stopped; the clock stays stopped (upstream's <c>refill</c>).</summary>
    public void Refill()
    {
        lock (_gate)
        {
            if (_stoppedLeft is not { } left || !IsTimed(left))
            {
                return;
            }

            onMoved(_current, new Deadline(left, clock));
        }
    }

    /// <summary>Runs the clock again from what was left when it stopped (upstream's <c>start</c>).</summary>
    public void Start()
    {
        lock (_gate)
        {
            if (_stoppedLeft is not { } left)
            {
                return;
            }

            _stoppedLeft = null;
            if (!IsTimed(left))
            {
                onMoved(_current, new Deadline(DateTimeOffset.MaxValue));
                return;
            }

            _endsAt = clock.GetUtcNow() + left;
            onMoved(_current, new Deadline(_endsAt.Value));
            TryCancelAfter(left);
        }
    }

    // False once the attempt ended and released its signal.
    private bool TryCancel()
    {
        try
        {
            test.Cancel();
            return true;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
    }

    private bool TryCancelAfter(TimeSpan left)
    {
        try
        {
            test.CancelAfter(left);
            return true;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
    }

    private static bool IsTimed(TimeSpan timeout) =>
        timeout > TimeSpan.Zero && timeout != System.Threading.Timeout.InfiniteTimeSpan;
}
