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
    private readonly HashSet<string> _leased = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<TaskCompletionSource<bool>> _waiters = [];
    private long _nextToken;

    /// <summary>One device leased from a pool, released once when disposed.</summary>
    internal sealed class Lease(MobileDevicePoolCoordinator owner, string device, long token) : IDisposable
    {
        private int _released;

        /// <summary>The device entry this lease holds, as it appears in the pool.</summary>
        internal string Device { get; } = device;

        /// <summary>A number unique among the leases this process has taken, for distinct session names.</summary>
        internal long Token { get; } = token;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                owner.Release(Device);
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
                    if (_leased.Add(device))
                    {
                        return new Lease(this, device, ++_nextToken);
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

    private void Release(string device)
    {
        TaskCompletionSource<bool>[] waiters;
        lock (_gate)
        {
            _leased.Remove(device);
            waiters = [.. _waiters];
            _waiters.Clear();
        }

        foreach (var waiter in waiters)
        {
            waiter.TrySetResult(true);
        }
    }
}
