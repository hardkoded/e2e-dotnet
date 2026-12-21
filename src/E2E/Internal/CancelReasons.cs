// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;

namespace E2E.Internal;

/// <summary>
/// .NET-only: the reason a cancelled token carries (upstream's <c>AbortSignal.reason</c>). A <see cref="CancellationToken"/> carries no reason,
/// so a <see cref="CancellationSignal"/> records its reason here for the life of its token, and request calls read it back to set an aborted
/// call's <see cref="Exception.InnerException"/>.
/// </summary>
internal static class CancelReasons
{
    private static readonly ConcurrentDictionary<CancellationToken, Exception> s_reasons = new();

    /// <summary>Records <paramref name="reason"/> as the reason <paramref name="token"/> cancels with.</summary>
    public static void Set(CancellationToken token, Exception reason)
    {
        if (token.CanBeCanceled)
        {
            s_reasons[token] = reason;
        }
    }

    /// <summary>The reason <paramref name="token"/> cancels with, or null when it carries none.</summary>
    public static Exception? For(CancellationToken token) =>
        token.CanBeCanceled && s_reasons.TryGetValue(token, out var reason) ? reason : null;

    /// <summary>Forgets <paramref name="token"/>, when its signal is disposed.</summary>
    public static void Remove(CancellationToken token)
    {
        if (token.CanBeCanceled)
        {
            s_reasons.TryRemove(token, out _);
        }
    }
}
