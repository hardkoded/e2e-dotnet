// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;

namespace E2E;

/// <summary>
/// A service in the pool, with <see cref="Order"/>, its place among the services that sessions started (upstream's <c>PooledService</c>,
/// <c>session/service-pool.ts</c>). One handle joins a running service or starts it; stopping the handle releases the hold, and the
/// service stops when the last holder releases it.
/// </summary>
internal sealed class PooledService(
    int order,
    ServiceValues values,
    Func<bool> running,
    Func<Action<Exception>, CancellationToken, Task> stop,
    Action? cancel = null,
    CancellationToken exited = default,
    Func<Exception?>? exitCause = null
) : IAppProcesses
{
    /// <summary>The failure that cancelled <see cref="Exited"/>, or null while the service is alive (upstream's <c>exited.reason</c>).</summary>
    public Exception? ExitCause => exitCause?.Invoke();

    /// <summary>Cancelled once the service, or one it needs, reported a failure after it yielded (upstream's <c>exited</c> signal of a hold).</summary>
    public CancellationToken Exited { get; } = exited;

    /// <summary>The place in the start order: a dependent service starts after the services it needs.</summary>
    public int Order { get; } = order;

    /// <summary>The values this service yielded, keyed by its name.</summary>
    public ServiceValues Values { get; } = values;

    /// <inheritdoc />
    public bool Running => running();

    /// <summary>Cancels this service's signal (.NET-only: a pooled stop cancels every held service's signal on a forced stop).</summary>
    internal void Cancel() => cancel?.Invoke();

    /// <inheritdoc />
    public Task StopAsync(Action<Exception> onFailure, CancellationToken force = default) => stop(onFailure, force);
}

/// <summary>
/// The services sessions share, each with its place in the start order (upstream's <see cref="ServicePool"/>, <c>session/service-pool.ts</c>).
/// Sessions on the same config file share each of its services, keyed by the file's path and the service's name: the first session that
/// needs a service starts it, and the last one holding it stops it. An open cancelled while a service starts waits for that service to stop,
/// so the services it already holds stop after it.
/// </summary>
internal sealed class ServicePool
{
    private readonly SharedAppProcesses _shared = new(waitForAbandonedStart: true);
    private readonly ConcurrentDictionary<string, PooledService> _running = new(StringComparer.Ordinal);
    private int _started;

    /// <summary>Joins the service <paramref name="key"/> names, or starts it with <paramref name="start"/> once a stop of it still running has finished.</summary>
    public async Task<PooledService> AcquireAsync(
        string key,
        Func<CancellationToken, Action, Task<PooledService>> start,
        CancellationToken signal
    )
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(start);
        var hold = await _shared
            .AcquireAsync(
                key,
                async (scope, exited) =>
                {
                    var service = await start(scope, exited).ConfigureAwait(false);
                    _running[key] = service;
                    return service;
                },
                signal
            )
            .ConfigureAwait(false);

        // The pool returns a hold only for the service it started or joined, which its start put in the running table.
        if (!_running.TryGetValue(key, out var running))
        {
            throw new InvalidOperationException("service \"" + key + "\" is not running");
        }

        return new PooledService(
            running.Order,
            running.Values,
            () => hold.Running,
            (onFailure, force) => hold.StopAsync(onFailure, force),
            running.Cancel,
            running.Exited,
            () => running.ExitCause
        );
    }

    /// <summary>The place in the start order of a service whose own start begins now, after the services it needs are held.</summary>
    public int NextOrder() => Interlocked.Increment(ref _started);

    /// <summary>Forgets the running service <paramref name="key"/> names once it stops, unless a fresh start took its place.</summary>
    public void ForgetRunning(string key, PooledService service)
    {
        if (_running.TryGetValue(key, out var current) && ReferenceEquals(current, service))
        {
            _running.TryRemove(key, out _);
        }
    }

    /// <summary>Resolves once every stop still running, and every abandoned start's cleanup, has finished, including ones that begin while it waits.</summary>
    public Task DrainedAsync() => _shared.DrainedAsync();
}
