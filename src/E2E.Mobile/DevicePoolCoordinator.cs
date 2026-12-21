// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Mobile;

/// <summary>
/// .NET-only: shares a configured device pool (<see cref="MobileOptions.Devices"/>) among the parallel fixtures of one process.
/// Upstream's runner caps a run at one worker per device and gives each worker slot its own; a .NET test framework runs the
/// fixtures itself, so each active <c>MobileAppTest</c> engine leases one device of the pool and waits when every one is in use.
/// </summary>
internal sealed class MobileDevicePoolCoordinator
{
    /// <summary>The coordinator of the process's mobile test fixtures.</summary>
    internal static MobileDevicePoolCoordinator Shared { get; } = new();

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Lease> _owners = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<TaskCompletionSource<bool>> _waiters = [];
    private long _nextToken;

    /// <summary>One device leased from a pool, released once when disposed.</summary>
    internal sealed class Lease(MobileDevicePoolCoordinator owner, string device, long token) : IDisposable
    {
        private int _released;

        /// <summary>The device entry this lease holds, as it appears in the pool.</summary>
        internal string Device { get; private set; } = device;

        /// <summary>A number unique among the leases this process has taken, for distinct session names.</summary>
        internal long Token { get; } = token;

        /// <summary>Whether <see cref="Dispose"/> ran, so this lease no longer owns any entry.</summary>
        internal bool IsReleased => Volatile.Read(ref _released) != 0;

        /// <summary>Moves this lease to another entry; the coordinator calls it under its gate.</summary>
        internal void MoveTo(string device) => Device = device;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                owner.Release(this);
            }
        }
    }

    /// <summary>
    /// Leases the first entry of <paramref name="devices"/> no other lease of this coordinator holds, waiting while every entry is
    /// in use. A cancelled wait leaves the pool as it was.
    /// </summary>
    internal async Task<Lease> AcquireAsync(IReadOnlyList<string> devices, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(devices);
        cancellationToken.ThrowIfCancellationRequested();
        while (true)
        {
            TaskCompletionSource<bool> waiter;
            lock (_gate)
            {
                foreach (var device in devices)
                {
                    if (!_owners.ContainsKey(device))
                    {
                        var lease = new Lease(this, device, ++_nextToken);
                        _owners[device] = lease;
                        return lease;
                    }
                }

                waiter = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                _waiters.Add(waiter);
            }

            try
            {
                await waiter.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                lock (_gate)
                {
                    _waiters.Remove(waiter);
                }

                throw;
            }
        }
    }

    /// <summary>
    /// Moves <paramref name="lease"/> from its device to <paramref name="device"/> when no other lease holds it, giving the old entry back
    /// and claiming the new one in one step. False when another lease holds the new entry, or when the lease was already released.
    /// Waiters are woken for the returned entry.
    /// </summary>
    internal bool TryReplace(Lease lease, string device)
    {
        TaskCompletionSource<bool>[]? waiters = null;
        lock (_gate)
        {
            if (lease.IsReleased || !Owns(lease))
            {
                return false;
            }

            if (string.Equals(lease.Device, device, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (_owners.ContainsKey(device))
            {
                return false;
            }

            _owners.Remove(lease.Device);
            _owners[device] = lease;
            lease.MoveTo(device);
            waiters = [.. _waiters];
            _waiters.Clear();
        }

        if (waiters is not null)
        {
            foreach (var waiter in waiters)
            {
                waiter.TrySetResult(true);
            }
        }

        return true;
    }

    /// <summary>The entries other leases hold, so a prepare can skip them like reservations.</summary>
    internal IReadOnlyList<string> LeasedByOthers(Lease lease)
    {
        lock (_gate)
        {
            return [.. _owners.Where(pair => !ReferenceEquals(pair.Value, lease)).Select(pair => pair.Key)];
        }
    }

    private bool Owns(Lease lease) => _owners.TryGetValue(lease.Device, out var owner) && ReferenceEquals(owner, lease);

    private void Release(Lease lease)
    {
        TaskCompletionSource<bool>[] waiters = [];
        lock (_gate)
        {
            if (!Owns(lease))
            {
                return;
            }

            _owners.Remove(lease.Device);
            waiters = [.. _waiters];
            _waiters.Clear();
        }

        foreach (var waiter in waiters)
        {
            waiter.TrySetResult(true);
        }
    }
}
