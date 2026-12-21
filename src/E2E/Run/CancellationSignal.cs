// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E;

/// <summary>
/// .NET-only: a token source that carries a cancel reason, standing in for upstream's <c>AbortController</c> and <c>AbortSignal.reason</c>.
/// A <see cref="CancellationToken"/> carries no reason of its own. Cancel through this signal and pass <see cref="Token"/> to a call: when the
/// call aborts, <see cref="Exception.InnerException"/> holds the reason by identity, and e2e's failure messages and reports leave it out.
/// Keep the signal alive until the calls using it finish: dispose it after they settle, and note that logging the raw exception can still show
/// the reason through <see cref="Exception.InnerException"/>.
/// </summary>
public sealed class CancellationSignal : IDisposable
{
    private readonly object _gate = new();
    private readonly CancellationTokenSource _source;
    private readonly CancellationToken _token;
    private readonly CancellationTokenSource? _timer;
    private readonly CancellationTokenRegistration _timerRegistration;
    private readonly Exception? _timeoutReason;
    private volatile Exception? _reason;
    private bool _cancelled;
    private bool _cancelling;
    private bool _disposePending;
    private int _cancelThreadId;
    private int _disposed;

    /// <summary>Creates a signal that aborts only when cancelled through <see cref="Cancel"/>.</summary>
    public CancellationSignal()
    {
        _source = new CancellationTokenSource();
        _token = _source.Token;
    }

    private CancellationSignal(CancellationTokenSource timer, Exception timeoutReason)
    {
        _source = new CancellationTokenSource();
        _token = _source.Token;
        _timer = timer;
        _timeoutReason = timeoutReason;
        _timerRegistration = timer.Token.Register(static state => ((CancellationSignal)state!).TimeoutElapsed(), this);
    }

    /// <summary>The token to hand to a call.</summary>
    public CancellationToken Token
    {
        get
        {
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed != 0, this);
                return _token;
            }
        }
    }

    /// <summary>
    /// The reason the signal was cancelled with: the one passed to <see cref="Cancel"/>, or the <see cref="TimeoutException"/> of
    /// <see cref="Timeout"/>. Null while the signal has not aborted, or when it was cancelled with no reason.
    /// </summary>
    public Exception? Reason => _token.IsCancellationRequested ? _reason : null;

    /// <summary>A signal that aborts with <paramref name="reason"/>, before any call starts (upstream's <c>AbortSignal.abort(reason)</c>).</summary>
    public static CancellationSignal Aborted(Exception? reason = null)
    {
        var signal = new CancellationSignal();
        try
        {
            signal.Cancel(reason);
            return signal;
        }
        catch
        {
            signal.Dispose();
            throw;
        }
    }

    /// <summary>
    /// A signal that aborts after <paramref name="timeout"/> with a <see cref="TimeoutException"/> (upstream's <c>AbortSignal.timeout</c>).
    /// </summary>
    public static CancellationSignal Timeout(TimeSpan timeout) =>
        new(new CancellationTokenSource(timeout), new TimeoutException("The signal timed out."));

    /// <summary>
    /// Cancels the signal, keeping <paramref name="reason"/> for the calls it aborts. The first cancel wins, through this call or a
    /// <see cref="Timeout"/> deadline, and its reason is recorded before cancellation becomes observable.
    /// </summary>
    public void Cancel(Exception? reason = null) => CancelCore(reason, throwIfDisposed: true);

    private void CancelCore(Exception? reason, bool throwIfDisposed)
    {
        lock (_gate)
        {
            if (throwIfDisposed)
            {
                ObjectDisposedException.ThrowIf(_disposed != 0, this);
            }
            else if (_disposed != 0)
            {
                // The deadline fired while the signal was being disposed.
                return;
            }

            if (_cancelled)
            {
                return;
            }

            _reason = reason;
            if (reason is null)
            {
                CancelReasons.Remove(_token);
            }
            else
            {
                CancelReasons.Set(_token, reason);
            }

            _cancelled = true;
            _cancelling = true;
            _cancelThreadId = Environment.CurrentManagedThreadId;
        }

        try
        {
            _source.Cancel();
        }
        finally
        {
            bool disposePending;
            lock (_gate)
            {
                _cancelling = false;
                _cancelThreadId = 0;
                Monitor.PulseAll(_gate);
                disposePending = _disposePending;
                _disposePending = false;
            }

            if (disposePending)
            {
                DisposeCore();
            }
        }
    }

    /// <summary>Disposes the token source and forgets its reason once in-flight calls have released it.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed != 0)
            {
                return;
            }

            _disposed = 1;
            if (_cancelling)
            {
                // A cancellation callback on this thread may dispose its own signal; finish in Cancel's cleanup instead of waiting on itself.
                if (_cancelThreadId == Environment.CurrentManagedThreadId)
                {
                    _disposePending = true;
                    return;
                }

                while (_cancelling)
                {
                    Monitor.Wait(_gate);
                }
            }
        }

        DisposeCore();
    }

    private void DisposeCore()
    {
        CancelReasons.Remove(_token);
        _timerRegistration.Dispose();
        _timer?.Dispose();
        _source.Dispose();
    }

    private void TimeoutElapsed() => CancelCore(_timeoutReason, throwIfDisposed: false);
}
