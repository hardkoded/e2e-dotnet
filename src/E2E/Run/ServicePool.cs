// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>The failure one running service reported, told to every observer, those that join later too.</summary>
internal sealed class FailureReports(string name = "")
{
    private readonly Lock _gate = new();
    private readonly List<Action<E2EException>> _observers = [];
    private E2EException? _failure;
    private TaskCompletionSource? _expected;

    /// <summary>The service that reports.</summary>
    public string Name { get; } = name;

    /// <summary>Completes once the report of an exit already seen has been told to the observers; complete while none is expected.</summary>
    public Task Pending
    {
        get
        {
            lock (_gate)
            {
                return _expected?.Task ?? Task.CompletedTask;
            }
        }
    }

    /// <summary>Takes note of an exit whose report follows, once the process output has drained.</summary>
    public void Expect()
    {
        lock (_gate)
        {
            if (_failure is null)
            {
                _expected ??= new(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }
    }

    public void Report(E2EException failure)
    {
        Action<E2EException>[] observers;
        lock (_gate)
        {
            _failure = failure;
            observers = [.. _observers];
        }

        foreach (var observer in observers)
        {
            observer(failure);
        }

        lock (_gate)
        {
            _expected?.TrySetResult();
        }
    }

    /// <summary>Observes until the returned value is disposed.</summary>
    public IDisposable Observe(Action<E2EException> observer)
    {
        E2EException? known;
        lock (_gate)
        {
            _observers.Add(observer);
            known = _failure;
        }

        if (known is not null)
        {
            observer(known);
        }

        return new Observation(this, observer);
    }

    private sealed class Observation(FailureReports reports, Action<E2EException> observer) : IDisposable
    {
        public void Dispose()
        {
            lock (reports._gate)
            {
                reports._observers.Remove(observer);
            }
        }
    }
}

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
    Func<Exception?>? exitCause = null,
    FailureReports? failures = null
) : IAppProcesses
{
    /// <summary>The failures the service reports, for every holder to observe (upstream's <c>failed</c> hook of a run).</summary>
    public FailureReports Failures { get; } = failures ?? new FailureReports();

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
    private readonly SharedProcesses _shared = new(waitForAbandonedStart: true);
    private int _started;

    /// <summary>Joins the service <paramref name="key"/> names, or starts it with <paramref name="start"/> once a stop of it still running has finished.</summary>
    public async Task<PooledService> AcquireAsync(
        string key,
        Func<CancellationToken, Action, Action<Exception>, Task<PooledService>> start,
        CancellationToken signal,
        Action<Exception>? startFailed = null,
        Action<Exception>? stopFailed = null,
        Action<PooledService>? stopLater = null
    )
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(start);
        var handlers = new SharedProcesses.AcquireHandlers(
            startFailed,
            stopFailed,
            stopLater is null
                ? null
                : later => stopLater(Held((PooledService)((SharedProcesses.LaterStop)later).Processes, later))
        );
        var hold = await _shared
            .AcquireAsync(
                key,
                async (scope, exited, failed) => await start(scope, exited, failed).ConfigureAwait(false),
                signal,
                handlers
            )
            .ConfigureAwait(false);

        // The hold carries the service it started or joined, even one that exited and left the pool already.
        return Held((PooledService)((SharedProcesses.Hold)hold).Processes, hold);
    }

    // The service as one holder has it: stopping it gives back that hold.
    private static PooledService Held(PooledService running, IAppProcesses hold) =>
        new(
            running.Order,
            running.Values,
            () => hold.Running,
            hold.StopAsync,
            running.Cancel,
            running.Exited,
            () => running.ExitCause,
            running.Failures
        );

    /// <summary>The place in the start order of a service whose own start begins now, after the services it needs are held.</summary>
    public int NextOrder() => Interlocked.Increment(ref _started);

    /// <summary>Resolves once every stop still running, and every abandoned start's cleanup, has finished, including ones that begin while it waits.</summary>
    public Task DrainedAsync() => _shared.DrainedAsync();
}
