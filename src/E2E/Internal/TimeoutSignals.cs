// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using E2E.Engine;

namespace E2E.Internal;

/// <summary>
/// .NET-only: which timeout ended a call's signal. Upstream tells a budget that ran out from a caller's cancel by the abort reason of the
/// signal (<c>isTimeoutReason</c>); a <see cref="CancellationToken"/> carries no reason, so whoever owns a signal that its own timeout can
/// end records here the token that cancels only when the timeout was the first cancel, and the code that builds an
/// <see cref="OperationContext"/> reads it back into <see cref="OperationContext.TimeoutSignal"/>. A token is the key: two
/// tokens of one source are equal.
/// </summary>
internal static class TimeoutSignals
{
    private static readonly object s_gate = new();

    /// <summary>How long a link's timeout signal stays readable after the link ended.</summary>
    private static readonly TimeSpan s_linkGrace = TimeSpan.FromMinutes(1);

    private static readonly ConcurrentDictionary<CancellationToken, CancellationToken> s_timeouts = new();

    /// <summary>What releases the links made over a session's token (their registrations on it and on their callers' tokens), run when the session's own entry is forgotten.</summary>
    private static readonly ConcurrentDictionary<CancellationToken, ConcurrentBag<Action>> s_releases = new();

    /// <summary>
    /// The token that cancels when <paramref name="signal"/> ended because its budget ran out first; <c>default</c> (never) for a signal that
    /// has none, so an engine reads its cancel as <c>CANCELLED</c>.
    /// </summary>
    public static CancellationToken For(CancellationToken signal) =>
        signal.CanBeCanceled && s_timeouts.TryGetValue(signal, out var timeout) ? timeout : default;

    /// <summary>Records <paramref name="timeout"/> as the timeout signal of <paramref name="signal"/>.</summary>
    public static void Set(CancellationToken signal, CancellationToken timeout)
    {
        if (signal.CanBeCanceled && timeout.CanBeCanceled)
        {
            s_timeouts[signal] = timeout;
        }
    }

    /// <summary>
    /// Forgets <paramref name="signal"/>, and releases the links made over it: the session that owned it has ended, so no call of theirs is
    /// left to read them.
    /// </summary>
    public static void Remove(CancellationToken signal)
    {
        if (!signal.CanBeCanceled)
        {
            return;
        }

        ConcurrentBag<Action>? releases;
        lock (s_gate)
        {
            _ = s_timeouts.TryRemove(signal, out _);
            _ = s_releases.TryRemove(signal, out releases);
        }

        if (releases is not null)
        {
            foreach (var release in releases)
            {
                release();
            }
        }
    }

    /// <summary>
    /// Links <paramref name="caller"/> to <paramref name="session"/> and keeps which cancelled first: the returned signal's timeout signal
    /// cancels only when <paramref name="session"/> ended first and its own timeout signal (<see cref="For"/>) had cancelled, so a caller's
    /// cancel that comes first stays a cancel however close the timeout is behind it. The timeout signal cancels before the returned signal does.
    /// </summary>
    public static CancellationToken Link(CancellationToken caller, CancellationToken session)
    {
        var sessionTimeout = For(session);
        if (!sessionTimeout.CanBeCanceled)
        {
            // Nothing times this session out, so there is no order to keep.
            return CancellationTokenSource.CreateLinkedTokenSource(caller, session).Token;
        }

        var linked = new CancellationTokenSource();
        var timeoutOnly = new CancellationTokenSource();
        var first = 0;
        var token = linked.Token;
        Set(token, timeoutOnly.Token);
        var callerRegistration = caller.Register(() =>
        {
            if (Interlocked.CompareExchange(ref first, 1, 0) == 0)
            {
                linked.Cancel();
            }
        });
        var sessionRegistration = session.Register(() =>
        {
            if (Interlocked.CompareExchange(ref first, 2, 0) != 0)
            {
                return;
            }

            if (sessionTimeout.IsCancellationRequested)
            {
                timeoutOnly.Cancel();
            }

            linked.Cancel();
        });
        // Forgotten a while after it ended, not at once: a call that links an already ended session still reads it.
        _ = token.Register(() => _ = Task.Delay(s_linkGrace).ContinueWith(_ => Remove(token), TaskScheduler.Default));
        // A call that succeeds cancels neither token, so the session's end releases what the link holds on both. Added under the lock that
        // removes the session's entry, so a link made as the session ends is either released with it or released here.
        void Release()
        {
            callerRegistration.Dispose();
            sessionRegistration.Dispose();
            Remove(token);
        }

        var ended = false;
        lock (s_gate)
        {
            if (s_timeouts.ContainsKey(session))
            {
                s_releases.GetOrAdd(session, static _ => []).Add(Release);
            }
            else
            {
                ended = true;
            }
        }

        if (ended)
        {
            // The session's budget ended as this call linked it: the registrations go, but the call still reads the association it was
            // given, so that is forgotten after the grace period, as a cancelled link's is.
            callerRegistration.Dispose();
            sessionRegistration.Dispose();
            _ = Task.Delay(s_linkGrace).ContinueWith(_ => Remove(token), TaskScheduler.Default);
        }

        return token;
    }
}

/// <summary>.NET-only: sets an operation's signal together with the timeout signal that goes with it.</summary>
internal static class OperationContextSignals
{
    /// <summary><paramref name="operation"/> cancelled by <paramref name="signal"/>, with the <see cref="OperationContext.TimeoutSignal"/> its owner recorded.</summary>
    public static OperationContext WithSignal(this OperationContext operation, CancellationToken signal) =>
        operation with
        {
            Signal = signal,
            TimeoutSignal = TimeoutSignals.For(signal),
        };
}
