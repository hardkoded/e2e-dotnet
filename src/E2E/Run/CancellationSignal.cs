// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E;

/// <summary>
/// .NET-only: a token source that carries a cancel reason, standing in for upstream's <c>AbortController</c> and <c>AbortSignal.reason</c>.
/// A <see cref="CancellationToken"/> carries no reason of its own. Cancel through this signal and pass <see cref="Token"/> to a call: when the
/// call aborts, <see cref="Exception.InnerException"/> holds the reason by identity, and failure messages and reports leave it out.
/// </summary>
public sealed class CancellationSignal : IDisposable
{
    private readonly CancellationTokenSource _source;
    private readonly CancellationToken _token;
    private volatile Exception? _reason;
    private int _cancelled;
    private int _disposed;

    /// <summary>Creates a signal that aborts only when cancelled through <see cref="Cancel"/>.</summary>
    public CancellationSignal()
    {
        _source = new CancellationTokenSource();
        _token = _source.Token;
    }

    private CancellationSignal(CancellationTokenSource source, Exception? reason)
    {
        _source = source;
        _token = source.Token;
        _reason = reason;
        if (reason is not null)
        {
            CancelReasons.Set(_token, reason);
        }
    }

    /// <summary>The token to hand to a call.</summary>
    public CancellationToken Token
    {
        get
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
            return _token;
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

    /// <summary>Cancels the signal, keeping <paramref name="reason"/> for the calls it aborts; the first cancel wins.</summary>
    public void Cancel(Exception? reason = null)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (_token.IsCancellationRequested || Interlocked.CompareExchange(ref _cancelled, 1, 0) != 0)
        {
            _source.Cancel();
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

        _source.Cancel();
    }

    /// <summary>Disposes the token source and forgets its reason.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        CancelReasons.Remove(_token);
        _source.Dispose();
    }
}
