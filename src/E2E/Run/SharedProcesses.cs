// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E;

/// <summary>
/// One instance per process across attempts: the first attempt that declares one starts it, and it stops when the last attempt holding it
/// releases it, so closing one live session never takes the dev server out from under another. A shared start outlives the attempt that began it
/// while another still waits on it, and is cancelled once every attempt waiting on it gave up (a cancelled request, a server shutting down), so a
/// hung start never leaves what it started behind; the next attempt starts it afresh. An attempt that arrives while a process stops starts a fresh
/// one once the stop is done. An attempt that gives up while an earlier stop still drains never calls <c>start</c>. A process that exits on its own
/// leaves the pool at once: the attempts holding it keep their hold until they release it, and the next attempt starts it afresh.
/// </summary>
internal sealed class SharedProcesses
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, SharedEntry> _entries = new(StringComparer.Ordinal);

    // Stops still running, and starts abandoned, by key.
    private readonly Dictionary<string, Task> _draining = new(StringComparer.Ordinal);
    private readonly bool _waitForAbandonedStart;

    /// <summary>Wait on cancellation when the caller still holds dependencies of the process it abandons (upstream's <c>waitForAbandonedStart</c>).</summary>
    public SharedProcesses(bool waitForAbandonedStart = false) => _waitForAbandonedStart = waitForAbandonedStart;

    // .NET-only test seam: continuations run inline here, so a test cannot make a cancel land between the start settling and the wait ending
    // the way upstream's microtask ordering does. A test replaces the wait to hold it.
    internal Func<Task<IAppProcesses>, CancellationToken, Task<IAppProcesses>> WaitOnStartAsync { get; set; } =
        static (started, cancellationToken) => started.WaitAsync(cancellationToken);

    public async Task<IAppProcesses> AcquireAsync(
        string key,
        Func<CancellationToken, Action, Action<Exception>, Task<IAppProcesses>> start,
        CancellationToken cancellationToken,
        AcquireHandlers handlers = default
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
                    settled =>
                    {
                        _ = settled.Exception;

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

        // Told at once when the start fails, before what it started has stopped.
        var listening = handlers.StartFailed is { } startFailed ? Listen(shared, startFailed) : null;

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
                    abandoned = TrackAbandoned(key, shared.Started, handlers);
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
                        release = ReleaseAsync(
                            key,
                            shared,
                            shared.Started.Result,
                            handlers.StopFailed ?? (_ => { }),
                            CancellationToken.None,
                            handlers.StopLater
                        );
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

                // A failed start has ended only once what it started has stopped.
                bool failed;
                lock (_gate)
                {
                    failed = shared.Failure is not null;
                }

                if (failed)
                {
                    await Quietly(shared.Started).ConfigureAwait(false);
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

                    if (listening is not null)
                    {
                        shared.FailureListeners.Remove(listening);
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
        Func<CancellationToken, Action, Action<Exception>, Task<IAppProcesses>> start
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
            return await start(entry.Abandon.Token, () => Exited(key, entry), cause => Failed(entry, cause))
                .ConfigureAwait(false);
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

    // Registers a waiter's start failure handler, and calls it now when the start failed already. Returns what to remove again.
    private Action<Exception> Listen(SharedEntry entry, Action<Exception> startFailed)
    {
        Exception? known;
        lock (_gate)
        {
            known = entry.Failure;
            if (known is null)
            {
                entry.FailureListeners.Add(startFailed);
            }
        }

        if (known is not null)
        {
            startFailed(known);
        }

        return startFailed;
    }

    private void Failed(SharedEntry entry, Exception cause)
    {
        Action<Exception>[] listeners;
        lock (_gate)
        {
            if (entry.Failure is not null)
            {
                return;
            }

            entry.Failure = cause;
            listeners = [.. entry.FailureListeners];
            entry.FailureListeners.Clear();
        }

        foreach (var listener in listeners)
        {
            listener(cause);
        }
    }

    // Stops a start that completes after its last waiter gave up, or hands it to the waiter to stop later, and keeps the stop in the draining
    // map until it is done. Callers hold the gate. The returned task ends once it stopped or was handed over, so a cancel never waits on a
    // stop the waiter does itself, or on an earlier drain.
    [SlopwatchSuppress("SW003", "The start failed or was cancelled, so it stopped what it spawned.")]
    private Task TrackAbandoned(string key, Task<IAppProcesses> started, AcquireHandlers handlers)
    {
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = Drain(key, stopped.Task);
        _ = Task.Run(async () =>
        {
            var handedOver = false;
            try
            {
                var processes = await started.ConfigureAwait(false);
                if (handlers.StopLater is { } stopLater)
                {
                    stopLater(new LaterStop(processes, stopped));
                    handedOver = true;
                }
                else
                {
                    await processes.StopAsync(handlers.StopFailed ?? (_ => { })).ConfigureAwait(false);
                }
            }
            catch
            {
                // The start failed or was cancelled: it stopped what it spawned.
            }
            finally
            {
                if (!handedOver)
                {
                    stopped.TrySetResult();
                }

                done.TrySetResult();
            }
        });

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

    [SlopwatchSuppress("SW003", "The start failed or was cancelled, so it stopped what it spawned.")]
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
        CancellationToken force,
        Action<IAppProcesses>? stopLater = null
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

        if (stopLater is not null)
        {
            stopLater(new LaterStop(processes, done));
            return Task.CompletedTask;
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

        // The first failure the start reported, and the waiters to tell.
        public Exception? Failure { get; set; }

        public List<Action<Exception>> FailureListeners { get; } = [];
    }

    // A process nobody waits for any more, which the waiter that gave up stops in its turn. The stop stays in the draining map until then.
    internal sealed class LaterStop(IAppProcesses processes, TaskCompletionSource stopped) : IAppProcesses
    {
        public IAppProcesses Processes => processes;

        public bool Running => processes.Running;

        public async Task StopAsync(Action<Exception> onFailure, CancellationToken force = default)
        {
            try
            {
                await processes.StopAsync(onFailure, force).ConfigureAwait(false);
            }
            finally
            {
                stopped.TrySetResult();
            }
        }
    }

    /// <summary>
    /// What a waiter hears of its hold (upstream's <c>AcquireHandlers</c>): <see cref="StartFailed"/> as soon as the start fails,
    /// <see cref="StopFailed"/> when stopping for this waiter fails, and <see cref="StopLater"/> takes a process that is ready although the
    /// waiter gave up, to stop in its turn.
    /// </summary>
    internal readonly record struct AcquireHandlers(
        Action<Exception>? StartFailed = null,
        Action<Exception>? StopFailed = null,
        Action<IAppProcesses>? StopLater = null
    );

    /// <summary>One hold, with what the shared start returned (upstream's <c>acquire</c> returns that object itself).</summary>
    internal sealed class Hold(SharedProcesses pool, string key, SharedEntry shared, IAppProcesses processes)
        : IAppProcesses
    {
        public IAppProcesses Processes => processes;

        private int _released;

        public bool Running => processes.Running;

        public Task StopAsync(Action<Exception> onFailure, CancellationToken force = default) =>
            // One hold releases once, however often it is stopped.
            Interlocked.Exchange(ref _released, 1) != 0
                ? Task.CompletedTask
                : pool.ReleaseAsync(key, shared, processes, onFailure, force);
    }
}
