// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>
/// Who starts the app processes an attempt declares (upstream's <c>ProcessPool</c> in <c>run/process-pool.ts</c>). <see cref="ProcessPools.Unshared"/>
/// starts each one for the attempt alone, as a run does; <see cref="SharedAppProcesses"/> hands every attempt that declares the same process one
/// instance of it, so live sessions on one dev server share it. Either way the attempt starts and stops through
/// <see cref="Provision.StartDeclaredProcessesAsync"/>: the pool only decides whether a process is started or reused.
/// </summary>
internal interface IProcessPool
{
    /// <summary>
    /// One hold on the process <paramref name="key"/> names, released by the returned <see cref="IAppProcesses.StopAsync"/>. <paramref name="start"/>
    /// starts a fresh instance under the token it is given: the attempt's <paramref name="cancellationToken"/>, or for a shared process one that is
    /// cancelled once no attempt waits on the start any more. It calls the <c>exited</c> action when what it started exits on its own after it was
    /// ready, so a shared pool stops handing out the dead process.
    /// </summary>
    Task<IAppProcesses> AcquireAsync(
        string key,
        Func<CancellationToken, Action, Task<IAppProcesses>> start,
        CancellationToken cancellationToken
    );
}

/// <summary>The pools a run can start its processes through (upstream's <c>UNSHARED</c>).</summary>
internal static class ProcessPools
{
    /// <summary>Every attempt starts its own processes, under its own token.</summary>
    public static IProcessPool Unshared { get; } = new UnsharedPool();

    private sealed class UnsharedPool : IProcessPool
    {
        public Task<IAppProcesses> AcquireAsync(
            string key,
            Func<CancellationToken, Action, Task<IAppProcesses>> start,
            CancellationToken cancellationToken
        ) => start(cancellationToken, static () => { });
    }
}

/// <summary>
/// One instance per process across attempts: the first attempt that declares one starts it, and it stops when the last attempt holding it
/// releases it, so closing one live session never takes the dev server out from under another. A shared start outlives the attempt that began it
/// while another still waits on it, and is cancelled once every attempt waiting on it gave up (a cancelled request, a server shutting down), so a
/// hung start never leaves what it started behind; the next attempt starts it afresh. An attempt that arrives while a process stops starts a fresh
/// one once the stop is done. An attempt that gives up while an earlier stop still drains never calls <c>start</c>. A process that exits on its own
/// leaves the pool at once: the attempts holding it keep their hold until they release it, and the next attempt starts it afresh.
/// </summary>
internal sealed class SharedAppProcesses : IProcessPool
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, SharedEntry> _entries = new(StringComparer.Ordinal);

    // Stops still running, and starts abandoned, by key.
    private readonly Dictionary<string, Task> _draining = new(StringComparer.Ordinal);
    private readonly bool _waitForAbandonedStart;

    /// <summary>Wait on cancellation when the caller still holds dependencies of the process it abandons (upstream's <c>waitForAbandonedStart</c>).</summary>
    public SharedAppProcesses(bool waitForAbandonedStart = false) => _waitForAbandonedStart = waitForAbandonedStart;

    // .NET-only test seam: continuations run inline here, so a test cannot make a cancel land between the start settling and the wait ending
    // the way upstream's microtask ordering does. A test replaces the wait to hold it.
    internal Func<Task<IAppProcesses>, CancellationToken, Task<IAppProcesses>> WaitOnStartAsync { get; set; } =
        static (started, cancellationToken) => started.WaitAsync(cancellationToken);

    public async Task<IAppProcesses> AcquireAsync(
        string key,
        Func<CancellationToken, Action, Task<IAppProcesses>> start,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(start);
        SharedEntry shared;
        lock (_gate)
        {
            // A process that exited whose exit callback has not run yet is not handed out: it leaves through the path the callback takes.
            if (
                _entries.TryGetValue(key, out var dead)
                && dead.Started.IsCompletedSuccessfully
                && !dead.Started.Result.Running
            )
            {
                Forget(key, dead);
                _ = Drain(key, Task.Run(() => StopAbandonedAsync(dead.Started)));
            }

            if (!_entries.TryGetValue(key, out var existing))
            {
                // A stop that failed has still ended its process: the fresh start goes ahead.
                var drained = _draining.GetValueOrDefault(key) ?? Task.CompletedTask;
                var abandon = new CancellationTokenSource();
                existing = new SharedEntry(abandon);
                var created = existing;
                // Publish the entry before the start runs: a start that fails synchronously must find and remove its own entry, never leave a
                // faulted one behind for the next attempt to await.
                _entries[key] = existing;
                created.Started = StartAfterAsync(key, created, drained, start);

                // An abandoned start settles without callers; keep the rejection handled.
                _ = created.Started.ContinueWith(
                    _ =>
                    {
                        // Settled, so no attempt giving up can cancel it any more.
                        lock (_gate)
                        {
                            created.Settled = true;
                            created.Abandon.Dispose();
                        }
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );
            }

            shared = existing;
            shared.Users++;
            shared.Waiting++;
        }

        var waiting = true;
        Task? abandoned = null;
        void GiveUp()
        {
            lock (_gate)
            {
                if (!waiting)
                {
                    return;
                }

                waiting = false;
                shared.Waiting--;
                if (shared.Waiting > 0 || shared.Settled)
                {
                    return;
                }

                shared.Abandoned = true;
                Forget(key, shared);

                // Nothing was started yet while waiting on an earlier drain: keep the prior drain entry intact.
                if (shared.StartedWork)
                {
                    // A start that completes despite the cancel has nobody left to stop it: it stops here.
                    abandoned = TrackAbandoned(key, shared.Started);
                }

                // Not settled yet, so the source is not disposed: the start gets its cancel.
                shared.Abandon.Cancel();
            }
        }

        IAppProcesses processes;
        using (cancellationToken.Register(GiveUp))
        {
            try
            {
                // An attempt that gives up stops waiting at once, whether or not others still wait on the start.
                processes = await WaitOnStartAsync(shared.Started, cancellationToken).ConfigureAwait(false);
                bool cancelled;
                lock (_gate)
                {
                    cancelled = abandoned is not null || shared.Abandoned;
                }

                if (cancelled)
                {
                    throw new OperationCanceledException(
                        "gave up waiting on a shared process start",
                        cancellationToken
                    );
                }
            }
            catch
            {
                // The wait ends inline when the token is cancelled, possibly before the registration above ran: giving up is idempotent.
                if (cancellationToken.IsCancellationRequested)
                {
                    GiveUp();
                }

                Task? release = null;
                Task? waitOn = null;
                lock (_gate)
                {
                    if (abandoned is not null)
                    {
                        shared.Users--;
                        waitOn = abandoned;
                    }
                    else if (shared.Settled && !shared.Abandoned && shared.Started.IsCompletedSuccessfully)
                    {
                        // The start can settle a tick before this attempt's cancel wins the race: nothing was abandoned then, so the
                        // attempt gives back its hold like any other, or nobody stops the process.
                        release = ReleaseAsync(key, shared, shared.Started.Result, _ => { }, CancellationToken.None);
                        waitOn = release;
                    }
                    else
                    {
                        shared.Users--;
                    }
                }

                if (_waitForAbandonedStart && waitOn is not null)
                {
                    await Quietly(waitOn).ConfigureAwait(false);
                }
                else if (release is not null)
                {
                    _ = Quietly(release);
                }

                throw;
            }
            finally
            {
                lock (_gate)
                {
                    if (waiting)
                    {
                        waiting = false;
                        shared.Waiting--;
                    }
                }
            }
        }

        return new Hold(this, key, shared, processes);
    }

    /// <summary>
    /// Completes once every stop still running, and every abandoned start's cleanup, has finished, including ones that begin while it waits
    /// (upstream's <c>drained</c>). A server that is shutting down waits here so it doesn't exit while a process is still being stopped.
    /// </summary>
    public async Task DrainedAsync()
    {
        var waited = new HashSet<Task>();
        while (true)
        {
            Task[] pending;
            lock (_gate)
            {
                // A drain that settled leaves the map here too, so the caller never sees one whose own cleanup has not run yet.
                foreach (
                    var settled in _draining.Where(entry => entry.Value.IsCompleted).Select(entry => entry.Key).ToList()
                )
                {
                    _draining.Remove(settled);
                }

                pending = [.. _draining.Values.Where(stopping => !waited.Contains(stopping))];
            }

            if (pending.Length == 0)
            {
                return;
            }

            foreach (var stopping in pending)
            {
                await Quietly(stopping).ConfigureAwait(false);
                waited.Add(stopping);
            }
        }
    }

    private static async Task Quietly(Task task)
    {
        // A failed stop was reported to its own caller.
        await task.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    private async Task<IAppProcesses> StartAfterAsync(
        string key,
        SharedEntry entry,
        Task drained,
        Func<CancellationToken, Action, Task<IAppProcesses>> start
    )
    {
        await Quietly(drained).ConfigureAwait(false);
        lock (_gate)
        {
            if (entry.Abandoned)
            {
                throw new OperationCanceledException("gave up waiting on a shared process start");
            }

            entry.StartedWork = true;
        }

        try
        {
            return await start(entry.Abandon.Token, () => Exited(key, entry)).ConfigureAwait(false);
        }
        catch
        {
            lock (_gate)
            {
                Forget(key, entry);
            }

            throw;
        }
    }

    // Stops a start that completes after its last waiter gave up, and keeps the stop in the draining map until it is done. Callers hold the gate.
    private Task TrackAbandoned(string key, Task<IAppProcesses> started)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = Drain(key, done.Task);
        _ = Task.Run(async () =>
        {
            try
            {
                await StopAbandonedAsync(started).ConfigureAwait(false);
            }
            finally
            {
                done.TrySetResult();
            }
        });

        // Only this start's own cleanup, so a cancel never waits on an earlier drain.
        return done.Task;
    }

    // Takes a process that exited on its own out of the pool, so the next attempt starts it afresh rather than getting the dead one. Its holders
    // still release it. What is left of it, such as a child that outlived it, is stopped now, and the fresh start waits for that.
    private void Exited(string key, SharedEntry entry)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(key, out var current) || !ReferenceEquals(current, entry))
            {
                return;
            }

            Forget(key, entry);

            // Its exit was reported when it happened; a failure to stop the remains has no attempt to report to.
            _ = Drain(key, Task.Run(() => StopAbandonedAsync(entry.Started)));
        }
    }

    // Keeps work in the draining map until it settles, together with any drain already running for key: a process that exited can still be
    // draining when the fresh one that replaced it stops, and the next start waits for both. Callers hold the gate.
    private Task Drain(string key, Task work)
    {
        var tracked = _draining.TryGetValue(key, out var prior) ? Both(prior, work) : work;
        _draining[key] = tracked;
        _ = tracked.ContinueWith(
            _ =>
            {
                lock (_gate)
                {
                    if (_draining.TryGetValue(key, out var current) && ReferenceEquals(current, tracked))
                    {
                        _draining.Remove(key);
                    }
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
        return tracked;

        static async Task Both(Task first, Task second)
        {
            await Quietly(first).ConfigureAwait(false);
            await Quietly(second).ConfigureAwait(false);
        }
    }

    private static async Task StopAbandonedAsync(Task<IAppProcesses> started)
    {
        try
        {
            var processes = await started.ConfigureAwait(false);
            await processes.StopAsync(_ => { }).ConfigureAwait(false);
        }
        catch
        {
            // The start failed or was cancelled: it stopped what it spawned.
        }
    }

    // Drops entry from the pool, unless a fresh start already took its key. Callers hold the gate.
    private void Forget(string key, SharedEntry entry)
    {
        if (_entries.TryGetValue(key, out var current) && ReferenceEquals(current, entry))
        {
            _entries.Remove(key);
        }
    }

    // Gives back one hold on entry; the last one stops the process and keeps the stop in the draining map until it is done. Callers hold the gate
    // for the part that decides, and the returned task is the stop.
    private Task ReleaseAsync(
        string key,
        SharedEntry entry,
        IAppProcesses processes,
        Action<Exception> onFailure,
        CancellationToken force
    )
    {
        TaskCompletionSource done;
        lock (_gate)
        {
            entry.Users--;
            if (entry.Users > 0)
            {
                return Task.CompletedTask;
            }

            Forget(key, entry);
            done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _ = Drain(key, done.Task);
        }

        return StopAndClearAsync();

        async Task StopAndClearAsync()
        {
            try
            {
                await processes.StopAsync(onFailure, force).ConfigureAwait(false);
            }
            finally
            {
                done.TrySetResult();
            }
        }
    }

    internal sealed class SharedEntry(CancellationTokenSource abandon)
    {
        public int Users { get; set; }

        // Set once start has actually been called after any earlier stop finished draining.
        public bool StartedWork { get; set; }

        // Set once the start settled: from then on an attempt giving up abandons nothing.
        public bool Settled { get; set; }

        // Set once every attempt waiting on the start gave up.
        public bool Abandoned { get; set; }

        // Attempts still waiting on the start whose own token has not been cancelled.
        public int Waiting { get; set; }

        // Cancels the start once no attempt waits on it any more.
        public CancellationTokenSource Abandon { get; } = abandon;

        public Task<IAppProcesses> Started { get; set; } = null!;
    }

    /// <summary>One hold, with what the shared start returned (upstream's <c>acquire</c> returns that object itself).</summary>
    internal sealed class Hold(SharedAppProcesses pool, string key, SharedEntry shared, IAppProcesses processes)
        : IReportingProcesses
    {
        public IAppProcesses Processes => processes;

        public Task Pending => (processes as IReportingProcesses)?.Pending ?? Task.CompletedTask;

        public IDisposable? Observe(Action<E2EException> observer) =>
            (processes as IReportingProcesses)?.Observe(observer);

        private int _released;

        public bool Running => processes.Running;

        public Task StopAsync(Action<Exception> onFailure, CancellationToken force = default) =>
            // One hold releases once, however often it is stopped.
            Interlocked.Exchange(ref _released, 1) != 0
                ? Task.CompletedTask
                : pool.ReleaseAsync(key, shared, processes, onFailure, force);
    }
}
