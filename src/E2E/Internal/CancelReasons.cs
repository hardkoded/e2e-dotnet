// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Internal;

/// <summary>
/// .NET-only: the reason a cancelled token carries (upstream's <c>AbortSignal.reason</c>). A <see cref="CancellationToken"/> carries no reason,
/// so a <see cref="CancellationSignal"/> records its reason here for the life of its token, and request calls read it back to set an aborted
/// call's <see cref="Exception.InnerException"/>.
/// </summary>
internal static class CancelReasons
{
    private static readonly object s_gate = new();
    private static readonly Dictionary<CancellationToken, Entry> s_entries = [];

    /// <summary>
    /// Keeps <paramref name="token"/>'s reason until the returned lease is disposed, so a signal disposed while a request is settling does not
    /// drop the reason that request reads.
    /// </summary>
    public static IDisposable Retain(CancellationToken token)
    {
        if (!token.CanBeCanceled)
        {
            return Noop.Instance;
        }

        lock (s_gate)
        {
            if (s_entries.TryGetValue(token, out var existing))
            {
                existing.Leases++;
                return new Lease(token, existing);
            }

            // A cancelled token with no entry belongs to a signal that was disposed before the call started.
            if (token.IsCancellationRequested)
            {
                return Noop.Instance;
            }

            var entry = new Entry { Leases = 1 };
            s_entries[token] = entry;
            return new Lease(token, entry);
        }
    }

    /// <summary>Records <paramref name="reason"/> as the reason <paramref name="token"/> cancels with.</summary>
    public static void Set(CancellationToken token, Exception reason)
    {
        if (!token.CanBeCanceled)
        {
            return;
        }

        lock (s_gate)
        {
            if (s_entries.TryGetValue(token, out var entry))
            {
                entry.Reason = reason;
            }
            else
            {
                s_entries[token] = new Entry { Reason = reason };
            }
        }
    }

    /// <summary>The reason <paramref name="token"/> cancels with, or null when it carries none.</summary>
    public static Exception? For(CancellationToken token)
    {
        if (!token.CanBeCanceled)
        {
            return null;
        }

        lock (s_gate)
        {
            return s_entries.TryGetValue(token, out var entry) ? entry.Reason : null;
        }
    }

    /// <summary>Forgets <paramref name="token"/> once its signal is disposed and no call retains it.</summary>
    public static void Remove(CancellationToken token)
    {
        if (!token.CanBeCanceled)
        {
            return;
        }

        lock (s_gate)
        {
            if (!s_entries.TryGetValue(token, out var entry))
            {
                return;
            }

            if (entry.Leases == 0)
            {
                s_entries.Remove(token);
            }
            else
            {
                entry.Released = true;
            }
        }
    }

    private sealed class Entry
    {
        public Exception? Reason;

        public int Leases;

        public bool Released;
    }

    private sealed class Lease(CancellationToken token, Entry entry) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            lock (s_gate)
            {
                entry.Leases--;
                if (entry.Leases == 0 && (entry.Released || entry.Reason is null))
                {
                    if (s_entries.TryGetValue(token, out var current) && ReferenceEquals(current, entry))
                    {
                        s_entries.Remove(token);
                    }
                }
            }
        }
    }

    private sealed class Noop : IDisposable
    {
        public static readonly Noop Instance = new();

        public void Dispose() { }
    }
}
