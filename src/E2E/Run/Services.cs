// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using E2E.Reports;

namespace E2E;

/// <summary>
/// A configured service, with its position in the config's <c>services</c> and the names of the services it needs (upstream's
/// <c>ResolvedService</c>, <c>config/resolve-run.ts</c>).
/// </summary>
internal sealed record ResolvedService(int Index, string Name, Service Service, IReadOnlyList<string> Needs);

/// <summary>
/// Orders the configured services for a run and picks the ones a set of targets starts and sees (upstream's <c>resolveServices</c> and
/// <c>startupOrder</c> in <c>config/resolve-run.ts</c>, and <c>seenServices</c> and <c>servicesToStart</c> in <c>run/services.ts</c>).
/// </summary>
internal static class ResolvedServices
{
    /// <summary>
    /// The services in startup order: each after the services it needs, and otherwise in key order. A <c>needs</c> entry must be the object the
    /// config has under the same key; services that need each other in a cycle are <c>INVALID_CONFIG</c>.
    /// </summary>
    public static IReadOnlyList<ResolvedService> Resolve(IReadOnlyList<(string Name, Service Service)> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var names = new Dictionary<Service, string>(ReferenceEqualityComparer.Instance);
        foreach (var (name, service) in entries)
        {
            if (names.TryGetValue(service, out var other))
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    "services."
                        + other
                        + " and services."
                        + name
                        + " are the same service object. Register it under one name, or call DefineService again for a second service"
                );
            }

            names[service] = name;
        }

        return StartupOrder([
            .. entries.Select(
                (entry, index) =>
                    new ResolvedService(
                        index,
                        entry.Name,
                        entry.Service,
                        NeededNames("service \"" + entry.Name + "\"", entry.Service.Needs, names, entries)
                    )
            ),
        ]);
    }

    /// <summary>
    /// The services a target that lists <paramref name="needs"/> sees, in startup order: every service that starts on its own, and each one
    /// <paramref name="needs"/> lists (upstream's <c>seenServices</c>).
    /// </summary>
    public static IReadOnlyList<ResolvedService> Seen(
        IReadOnlyList<ResolvedService> services,
        IEnumerable<string> needs
    )
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(needs);
        var listed = new HashSet<string>(needs, StringComparer.Ordinal);
        return [.. services.Where(entry => entry.Service.StartsOnItsOwn || listed.Contains(entry.Name))];
    }

    /// <summary>
    /// The services to start for targets that list <paramref name="needs"/>, in startup order: the ones they see, and every service those need,
    /// directly or not (upstream's <c>servicesToStart</c>).
    /// </summary>
    public static IReadOnlyList<ResolvedService> ToStart(
        IReadOnlyList<ResolvedService> services,
        IEnumerable<string> needs
    )
    {
        ArgumentNullException.ThrowIfNull(services);
        var starting = new HashSet<string>(Seen(services, needs).Select(entry => entry.Name), StringComparer.Ordinal);

        // A service comes after the ones it needs, so walking back from the last reaches each needed service after the services that need it.
        for (var index = services.Count - 1; index >= 0; index--)
        {
            if (starting.Contains(services[index].Name))
            {
                foreach (var need in services[index].Needs)
                {
                    starting.Add(need);
                }
            }
        }

        return [.. services.Where(entry => starting.Contains(entry.Name))];
    }

    // The names of the services in `needs`, the `needs` of `owner`. Each value must be the object `services` has under the same key: services are
    // matched by identity, so a second DefineService call with the same options is a different service (upstream's `neededNames`).
    private static List<string> NeededNames(
        string owner,
        IReadOnlyDictionary<string, Service> needs,
        Dictionary<Service, string> names,
        IReadOnlyList<(string Name, Service Service)> entries
    )
    {
        var result = new List<string>();
        foreach (var (key, service) in needs)
        {
            if (service is null)
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    owner + " needs." + key + " must be a service from DefineService, got null"
                );
            }

            if (names.TryGetValue(service, out var name))
            {
                if (name == key)
                {
                    result.Add(name);
                    continue;
                }

                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    owner
                        + " needs services."
                        + name
                        + " under the key \""
                        + key
                        + "\". Use the name it has in services: needs: { "
                        + name
                        + " }"
                );
            }

            throw new ConfigurationException(
                "INVALID_CONFIG",
                entries.Any(entry => entry.Name == key)
                    ? owner
                        + " needs \""
                        + key
                        + "\", which isn't the object services."
                        + key
                        + " has. Services are matched by object identity, so a different service object doesn't match. Pass the object services has"
                    : owner
                        + " needs \""
                        + key
                        + "\", which isn't a service in services. Add it to services, like services: { "
                        + key
                        + " }"
            );
        }

        return result;
    }

    // Each service after the ones it needs, and otherwise in key order (upstream's `startupOrder`).
    private static List<ResolvedService> StartupOrder(List<ResolvedService> services)
    {
        var ordered = new List<ResolvedService>();
        var waiting = new List<ResolvedService>(services);
        while (waiting.Count > 0)
        {
            var index = waiting.FindIndex(entry => entry.Needs.All(need => ordered.Any(done => done.Name == need)));
            if (index == -1)
            {
                throw new ConfigurationException(
                    "INVALID_CONFIG",
                    "services need each other in a cycle: " + CycleOf(waiting) + ". Remove one of these needs"
                );
            }

            ordered.Add(waiting[index]);
            waiting.RemoveAt(index);
        }

        return ordered;
    }

    // A cycle among `waiting`, services that each need another of them, as names joined by arrows, like `seed -> backend -> seed`
    // (upstream's `cycleOf`).
    private static string CycleOf(List<ResolvedService> waiting)
    {
        var path = new List<string>();
        var next = waiting[0].Name;
        while (next is not null && !path.Contains(next))
        {
            path.Add(next);
            var current = next;
            next = waiting
                .First(entry => entry.Name == current)
                .Needs.FirstOrDefault(need => waiting.Any(entry => entry.Name == need));
        }

        return string.Join(" -> ", next is null ? path : [.. path.Skip(path.IndexOf(next)), next]);
    }
}

/// <summary>The values of the services a target sees: the ones that start on their own, and the ones the target lists in <c>needs</c> (upstream's <c>pickServices</c>, <c>run/services.ts</c>).</summary>
internal static class TargetServiceValues
{
    // One view per (services, visible names): a target's view is the same instance every time it is asked for from the same values, so
    // tool caches keyed on the view do not build again.
    private static readonly ConditionalWeakTable<ServiceValues, ConcurrentDictionary<string, ServiceValues>> Views =
        new();

    /// <summary>Keeps the values of the services visible to <paramref name="target"/>; a service the target does not see has no entry.</summary>
    public static ServiceValues Of(
        ServiceValues values,
        IReadOnlyList<(string Name, Service Service)> entries,
        TargetConfig target
    )
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(target);
        var visible = new List<string>();
        var needed = new HashSet<string>(target.Needs, StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (entry.Service.StartsOnItsOwn || needed.Contains(entry.Name))
            {
                visible.Add(entry.Name);
            }
        }

        // No service is visible: the target sees none (upstream's `names.length === 0` returns NO_SERVICES).
        if (visible.Count == 0)
        {
            return ServiceValues.Empty;
        }

        // When every value present is visible, the target sees the same values as the full set, so the same ServiceValues instance is
        // kept and tool caches keyed on its identity are not rebuilt (upstream's `every` check over the values' own keys).
        var visibleSet = new HashSet<string>(visible, StringComparer.Ordinal);
        if (values.Keys.All(visibleSet.Contains))
        {
            return values;
        }

        var key = string.Concat(
            visible.Where(name => values.ContainsKey(name)).Select(name => name.Length + ":" + name)
        );
        var byKey = Views.GetOrCreateValue(values);
        lock (byKey)
        {
            if (byKey.TryGetValue(key, out var cached))
            {
                return cached;
            }

            var dict = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var name in visible)
            {
                if (values.TryGetValue(name, out var value))
                {
                    dict[name] = value;
                }
            }

            var view = new ServiceValues(dict);
            byKey[key] = view;
            return view;
        }
    }
}

/// <summary>Lifecycle callbacks fired while starting services (upstream's <c>ServiceHooks</c>, <c>run/services.ts</c>).</summary>
internal sealed class ServiceHooks
{
    /// <summary>A service is about to start. The handler can cancel the run, and then no service code runs.</summary>
    public Action<string>? Starting { get; init; }

    /// <summary>A service yielded, after this long.</summary>
    public Action<string, TimeSpan>? Ready { get; init; }

    /// <summary>A service failed to start: called once, with the first failure, before what started is stopped.</summary>
    public Action<Exception>? StartFailed { get; init; }

    /// <summary>Stopping an already-started service failed after another service failed to start.</summary>
    public Action<Exception>? StopFailed { get; init; }

    /// <summary>The project root each start context gets; null leaves the current directory.</summary>
    public string? ProjectRoot { get; init; }

    /// <summary>The environment each start context gets (upstream's <c>env</c>); null leaves the process's.</summary>
    public IReadOnlyDictionary<string, string?>? Env { get; init; }

    /// <summary>A service's notice: its name, the line, and its level.</summary>
    public Action<string, string, NoticeLevel>? Notice { get; init; }

    /// <summary>A service reported a failure after it yielded: its name, and the failure attributed to it.</summary>
    public Action<string, E2EException>? Failed { get; init; }

    /// <summary>A live service's process ended; <see cref="Failed"/> follows with why.</summary>
    public Action<string>? Exited { get; init; }

    /// <summary>Whether the run is in CI, for a service that reads it.</summary>
    public bool? Ci { get; init; }
}

/// <summary>
/// The first run of each service's code started together, one after another in the order they were added, once every one of them has announced
/// itself (.NET-only: upstream defers the generator's first <c>next()</c> to a microtask of its one thread).
/// </summary>
internal sealed class StartTurns
{
    private readonly Lock _gate = new();
    private readonly List<Func<Action>> _waiting = [];
    private readonly TaskCompletionSource _launched = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _released;

    /// <summary>Completes once every turn ran and what waits on each has seen its outcome.</summary>
    public Task Launched => _launched.Task;

    /// <summary>Runs <paramref name="run"/> at <see cref="Release"/>, or now when the turns were released already.</summary>
    public Task<TResult> Take<TResult>(Func<TResult> run)
    {
        var done = new TaskCompletionSource<TResult>();
        Action Turn()
        {
            try
            {
                var result = run();
                return () => done.SetResult(result);
            }
            catch (Exception cause)
            {
                return () => done.SetException(cause);
            }
        }

        lock (_gate)
        {
            if (!_released)
            {
                _waiting.Add(Turn);
                return done.Task;
            }
        }

        Turn()();
        return done.Task;
    }

    public void Release()
    {
        Func<Action>[] turns;
        lock (_gate)
        {
            _released = true;
            turns = [.. _waiting];
            _waiting.Clear();
        }

        // Every turn runs before anything that waits on one does, as upstream's microtasks run before the reactions to them.
        var settle = turns.Select(turn => turn()).ToArray();

        // Without a synchronization context, what waits on a turn runs inline, so a start that failed at once is seen before Launched.
        var context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            foreach (var each in settle)
            {
                each();
            }
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(context);
            _launched.TrySetResult();
        }
    }
}

/// <summary>Started services for an active run (upstream's <c>RunServices</c>, <c>run/services.ts</c>).</summary>
internal sealed class RunServices : IAppProcesses
{
    /// <summary>Empty <see cref="RunServices"/> used when no services were started (upstream's <c>NO_SERVICES</c>).</summary>
    public static RunServices None { get; } = new([], []);

    // Takes a pooled service's order and runs the first synchronous part of its start under one gate (upstream runs both in one turn of
    // its event loop), so the order a service stops in matches the order the services' start code ran.
    private static readonly object StartOrderGate = new();

    private readonly List<StartedService> _started;
    private readonly Secrets? _registry;
    private StartedService[] _stopping = [];

    internal RunServices(List<StartedService> started, Dictionary<string, object> values, Secrets? registry = null)
    {
        _started = started;
        _registry = registry;
        Values = new ServiceValues(values);
    }

    /// <summary>The yielded values by service name.</summary>
    public ServiceValues Values { get; }

    /// <inheritdoc />
    public bool Running => true;

    /// <summary>Cancels every service's signal, including services whose stop is in progress (.NET-only: a pooled stop releases several services).</summary>
    internal void CancelAll()
    {
        StartedService[] active;
        StartedService[] stopping;
        lock (_started)
        {
            active = [.. _started];
            stopping = _stopping;
        }

        foreach (var service in active)
        {
            service.Cancel();
        }

        foreach (var service in stopping)
        {
            service.Cancel();
        }
    }

    /// <summary>
    /// Stops the services still starting all at once, then the ready ones one at a time in reverse of the order they started. Any failure is
    /// passed to <paramref name="onFailure"/> without preventing the remaining services from stopping. Without a forced stop, the shutdown
    /// timeouts bound each wait.
    /// </summary>
    /// <remarks><paramref name="force"/> is the second Ctrl+C: it cancels every service's signal.</remarks>
    public async Task StopAsync(Action<Exception> onFailure, CancellationToken force = default)
    {
        ArgumentNullException.ThrowIfNull(onFailure);
        StartedService[] stopping;
        lock (_started)
        {
            stopping = [.. _started];
            _started.Clear();
            _stopping = stopping;
        }

        Array.Reverse(stopping);
        using var held = Hold(_registry);
        foreach (var service in stopping)
        {
            service.Live.Stopping();
        }

        // A forced stop cancels every service's signal right away, since one service's stop code can wait on another that stops after it.
        void AbortAll()
        {
            foreach (var service in stopping)
            {
                service.Cancel();
            }
        }

        if (force.IsCancellationRequested)
        {
            AbortAll();
        }

        using var registration = force.Register(AbortAll);
        var reporting = new Lock();
        var starting = stopping.Where(service => !service.First.IsCompleted).ToArray();
        var ready = stopping.Except(starting).ToArray();

        async Task StopOneAsync(StartedService service)
        {
            try
            {
                await StopServiceAsync(service, force).ConfigureAwait(false);
            }
            catch (Exception cause) when (cause is not OperationCanceledException || !force.IsCancellationRequested)
            {
                lock (reporting)
                {
                    onFailure(cause);
                }
            }
            finally
            {
                service.Dispose();
            }
        }

        await Task.WhenAll(starting.Select(StopOneAsync)).ConfigureAwait(false);
        foreach (var service in ready)
        {
            await StopOneAsync(service).ConfigureAwait(false);
        }

        lock (_started)
        {
            _stopping = [];
        }
    }

    /// <summary>
    /// Starts <paramref name="services"/>, each as soon as the services it needs are ready, and keeps each yielded value (upstream's
    /// <c>startServices</c>). When <paramref name="signal"/> is cancelled, the services not started yet do not start. If a service fails to
    /// start, the others still starting are cancelled and all that were created are stopped before the error is rethrown. When
    /// <paramref name="force"/> is cancelled (a second Ctrl+C), every service's signal is cancelled. <c>E2EHost</c> and the MCP session start
    /// services before a session holds the config's secrets, so they pass <paramref name="registry"/>, which is held while the start and stop
    /// code run. A caller that starts one service of a set passes the set's <paramref name="turns"/>.
    /// </summary>
    public static async Task<RunServices> StartAsync(
        IReadOnlyList<ResolvedService> services,
        CancellationToken signal,
        CancellationToken force,
        ServiceHooks hooks,
        Secrets? registry = null,
        ServiceValues? needed = null,
        Action? takeOrder = null,
        StartTurns? turns = null
    )
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(hooks);
        var started = new List<StartedService>();
        var values = new Dictionary<string, object>(StringComparer.Ordinal);
        var run = new RunServices(started, values, registry);
        using var held = Hold(registry);

        async Task StartOneAsync(ResolvedService entry, CancellationToken starting, StartTurns batch)
        {
            var (_, name, service, needs) = entry;
            if (starting.IsCancellationRequested)
            {
                return;
            }

            hooks.Starting?.Invoke(name);

            // A handler of the starting event can cancel the run.
            if (starting.IsCancellationRequested)
            {
                return;
            }

            var startedAt = DateTime.UtcNow;

            // The values of the services it needs: started before it, or held in `needed` when they were started elsewhere.
            ServiceValues available;
            lock (values)
            {
                // In the order of `services`, whichever of the ones it needs became ready first.
                available =
                    needs.Count == 0
                        ? ServiceValues.Empty
                        : Pick(
                            needed ?? run.Values,
                            needed is null
                                ? [.. services.Select(each => each.Name).Where(each => needs.Contains(each))]
                                : [.. needed.Keys.Where(each => needs.Contains(each))]
                        );
            }

            var value = await StartServiceAsync(
                    name,
                    service,
                    available,
                    starting,
                    started,
                    hooks,
                    turns ?? batch,
                    takeOrder
                )
                .ConfigureAwait(false);
            if (value is null)
            {
                return;
            }

            lock (values)
            {
                values[name] = value;
            }

            hooks.Ready?.Invoke(name, DateTime.UtcNow - startedAt);
        }

        try
        {
            await StartByNeedsAsync(
                    services,
                    signal,
                    (entry, starting, _, batch) => StartOneAsync(entry, starting, batch),
                    hooks.StartFailed
                )
                .ConfigureAwait(false);

            // The values read in the order of `services`, not in the order the services became ready (upstream's `wire`).
            lock (values)
            {
                var ordered = services
                    .Where(entry => values.ContainsKey(entry.Name))
                    .Select(entry => (entry.Name, Value: values[entry.Name]))
                    .ToArray();
                values.Clear();
                foreach (var (name, value) in ordered)
                {
                    values[name] = value;
                }
            }

            return run;
        }
        catch
        {
            await run.StopAsync(failure => hooks.StopFailed?.Invoke(failure), force).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Runs <paramref name="start"/> for every service in <paramref name="services"/>, each once the ones it needs have started, and those that
    /// are ready together in the order of the config's <c>services</c> (upstream's <c>startByNeeds</c>). The first failure goes to
    /// <paramref name="startFailed"/>, cancels the other starts, and is thrown once every one of them has ended. A start reports a failure
    /// early through the callback it is given, and takes the first run of the service's code from the turns it is given.
    /// </summary>
    public static async Task StartByNeedsAsync(
        IReadOnlyList<ResolvedService> services,
        CancellationToken signal,
        Func<ResolvedService, CancellationToken, Action<Exception>, StartTurns, Task> start,
        Action<Exception>? startFailed = null
    )
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(start);
        using var failure = new CancellationTokenSource();
        using var starting = CancellationTokenSource.CreateLinkedTokenSource(signal, failure.Token);
        ExceptionDispatchInfo? first = null;
        var gate = new Lock();
        var waiting = services.OrderBy(entry => entry.Index).ToList();
        var unready = new HashSet<string>(services.Select(entry => entry.Name), StringComparer.Ordinal);

        void Failed(Exception cause)
        {
            lock (gate)
            {
                if (first is not null)
                {
                    return;
                }

                first = ExceptionDispatchInfo.Capture(cause);
            }

            startFailed?.Invoke(cause);
            failure.Cancel();
        }

        async Task AwaitStartAsync(ResolvedService entry, Task running)
        {
            try
            {
                await running.ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                Failed(cause);
                return;
            }

            lock (gate)
            {
                unready.Remove(entry.Name);
            }

            await LaunchReadyAsync().ConfigureAwait(false);
        }

        Task LaunchReadyAsync()
        {
            ResolvedService[] eligible;
            lock (gate)
            {
                if (first is not null)
                {
                    return Task.CompletedTask;
                }

                eligible = [.. waiting.Where(entry => !entry.Needs.Any(unready.Contains))];
                waiting.RemoveAll(entry => eligible.Contains(entry));
            }

            var turns = new StartTurns();
            var running = new List<(ResolvedService Entry, Task Start)>();
            foreach (var entry in eligible)
            {
                try
                {
                    running.Add((entry, start(entry, starting.Token, Failed, turns)));
                }
                catch (Exception cause)
                {
                    running.Add((entry, Task.FromException(cause)));
                }
            }

            turns.Release();
            return Task.WhenAll(running.Select(each => AwaitStartAsync(each.Entry, each.Start)));
        }

        await LaunchReadyAsync().ConfigureAwait(false);
        first?.Throw();
    }

    // The values of `services` named in `names` (upstream's `pickServices`): a service left out has no entry.
    private static ServiceValues Pick(ServiceValues services, IReadOnlyList<string> names)
    {
        var picked = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var name in names)
        {
            if (services.TryGetValue(name, out var value))
            {
                picked[name] = value;
            }
        }

        return new ServiceValues(picked);
    }

    // Upstream's `holdSecretRegistry` of an optional registry: a hold on nothing when there is none.
    private static IDisposable? Hold(Secrets? registry) => registry is null ? null : SecretRegistry.Hold(registry);

    // Runs one service's iterator up to its first yield. The service is added to `started` as its code first runs, so cleanup still resumes it
    // if it yields after the runner stops waiting. Returns the yielded value, or null when `signal` was cancelled first.
    private static async Task<object?> StartServiceAsync(
        string name,
        Service service,
        ServiceValues needed,
        CancellationToken signal,
        List<StartedService> started,
        ServiceHooks hooks,
        StartTurns turns,
        Action? takeOrder = null
    )
    {
        var limit = service.StartupTimeout ?? DefaultStartupTimeout;
        var controller = new CancellationTokenSource();
        IAsyncEnumerator<object> enumerator;
        var live = new LiveState();
        Action<string> notice = message => hooks.Notice?.Invoke(name, message, NoticeLevel.Info);
        var context = new ServiceStartContext(controller.Token, needed)
        {
            Launched = turns.Launched,
            Publishing = live.Publish,
            Ci = hooks.Ci,
            Exiting = () =>
            {
                if (live.TryExit())
                {
                    hooks.Exited?.Invoke(name);
                }
            },
            Notice = notice,
            LeveledNotice = (notice, (message, level) => hooks.Notice?.Invoke(name, message, level)),
            Fail = cause =>
            {
                if (live.TryFail())
                {
                    hooks.Failed?.Invoke(name, ServiceFailure(name, cause));
                }
            },
        };
        if (hooks.ProjectRoot is { } projectRoot)
        {
            context = context with { ProjectRoot = projectRoot };
        }

        if (hooks.Env is { } env)
        {
            context = context with { Env = env };
        }

        try
        {
            enumerator = service.Start(context).GetAsyncEnumerator(controller.Token);
        }
        catch (Exception cause)
        {
            controller.Dispose();
            throw StartFailure(name, cause);
        }

        // A start cancelled before its turn runs none of the service's code, and leaves nothing to stop.
        var taken = await turns
            .Take(() =>
            {
                if (signal.IsCancellationRequested)
                {
                    return null;
                }

                Task<bool> running;
                lock (StartOrderGate)
                {
                    takeOrder?.Invoke();
                    running = MoveFirstAsync(name, enumerator, live.Publish);
                }

                // A start the runner stopped waiting for still has its failure observed.
                _ = running.ContinueWith(
                    static failed => _ = failed.Exception,
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );

                var added = new StartedService(
                    name,
                    enumerator,
                    controller,
                    running,
                    service.ShutdownTimeout ?? DefaultShutdownTimeout,
                    live
                );
                lock (started)
                {
                    started.Add(added);
                }

                return added;
            })
            .ConfigureAwait(false);
        if (taken is not { } entry)
        {
            await enumerator.DisposeAsync().ConfigureAwait(false);
            controller.Dispose();
            return null;
        }

        var first = entry.First;

        var timedOut = false;
        using var timer = new Timer(
            _ =>
            {
                timedOut = true;
                entry.Cancel();
            },
            null,
            limit,
            Timeout.InfiniteTimeSpan
        );
        using var cancel = signal.Register(entry.Cancel);
        var aborted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var abortRegistration = controller.Token.Register(() => aborted.TrySetResult());
        var result = await Task.WhenAny(first, aborted.Task).ConfigureAwait(false);
        // A cancelled start reports neither what the service yielded nor how it failed.
        if (signal.IsCancellationRequested)
        {
            return null;
        }

        // The abort wins a tie, as upstream's race against the abort event does: cancelling ends the service's iterator, so `first` can complete in the same moment.
        if (result != first || (aborted.Task.IsCompleted && !(first.IsCompletedSuccessfully && first.Result)))
        {
            throw timedOut
                ? DidNotYield(name, limit)
                : new EngineException("SERVICE_START_FAILED", "service \"" + name + "\" was cancelled while starting");
        }

        if (!await first.ConfigureAwait(false))
        {
            // A service that ends when its signal aborts can finish before the abort is seen: the timeout is still the reason, as upstream's abort reason is.
            if (timedOut)
            {
                throw DidNotYield(name, limit);
            }

            throw new EngineException(
                "SERVICE_START_FAILED",
                "service \""
                    + name
                    + "\" finished without yielding. Yield a value once between the startup code and the stop code"
            );
        }

        return enumerator.Current
            ?? throw new ConfigurationException(
                "INVALID_SERVICE_VALUE",
                "service \"" + name + "\" yielded null. Yield an object, like new { Url = url }"
            );
    }

    private static EngineException DidNotYield(string name, TimeSpan limit) =>
        new("SERVICE_START_FAILED", "service \"" + name + "\" didn't yield within " + Seconds(limit) + " seconds");

    // Resumes one service's iterator after its yield, so the code there runs, and waits for it to finish within the service's shutdown timeout
    // (upstream's `stopService`).
    private static async Task StopServiceAsync(StartedService service, CancellationToken force)
    {
        var limit = service.ShutdownTimeout;
        var resumed = false;
        var expired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var forced = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var forceRegistration = force.Register(() =>
        {
            service.Cancel();
            forced.TrySetResult();
        });
        using var timer = new Timer(
            _ =>
            {
                service.Cancel();
                expired.TrySetResult();
            },
            null,
            limit,
            Timeout.InfiniteTimeSpan
        );

        async Task<T> UntilStopped<T>(Task<T> task)
        {
            Task finished;
            try
            {
                finished = await Task.WhenAny(task, expired.Task).ConfigureAwait(false);
                if (finished == task)
                {
                    return await task.ConfigureAwait(false);
                }
            }
            catch (Exception cause)
            {
                throw new EngineException(
                    "SERVICE_STOP_FAILED",
                    "service \"" + service.Name + "\" failed to stop: " + cause.Message,
                    cause
                );
            }

            _ = task.ContinueWith(static t => _ = t.Exception, TaskScheduler.Default);
            throw new EngineException(
                "SERVICE_STOP_FAILED",
                "service \"" + service.Name + "\" didn't stop within " + Seconds(limit) + " seconds"
            );
        }

        try
        {
            var outcome = service.First.ContinueWith(
                static t => t.Status == TaskStatus.RanToCompletion && t.Result,
                TaskScheduler.Default
            );

            // A service that has not yielded has no stop code to run yet, so running out of time here is not a stop failure: the cleanup in
            // `finally` still runs it if the service yields later.
            bool yielded;
            if (service.First.IsCompleted)
            {
                yielded = await UntilStopped(outcome).ConfigureAwait(false);
            }
            else
            {
                var winner = await Task.WhenAny(outcome, forced.Task, expired.Task).ConfigureAwait(false);
                yielded = winner == outcome && await outcome.ConfigureAwait(false);
            }

            if (!yielded)
            {
                return;
            }

            resumed = true;
            var more = await UntilStopped(service.Enumerator.MoveNextAsync().AsTask()).ConfigureAwait(false);
            if (more)
            {
                await UntilStopped(
                        service.Enumerator.DisposeAsync().AsTask().ContinueWith(_ => true, TaskScheduler.Default)
                    )
                    .ConfigureAwait(false);
                throw new EngineException(
                    "SERVICE_STOP_FAILED",
                    "service \""
                        + service.Name
                        + "\" yielded a second time. Yield only once, and put stop code after the yield"
                );
            }
        }
        finally
        {
            // The runner stopped waiting before the service yielded. If it yields later, its stop code still runs, so whatever it started is
            // released.
            if (!resumed)
            {
                _ = service.First.ContinueWith(
                    async t =>
                    {
                        try
                        {
                            if (t.Status == TaskStatus.RanToCompletion && t.Result)
                            {
                                if (await service.Enumerator.MoveNextAsync().ConfigureAwait(false))
                                {
                                    await service.Enumerator.DisposeAsync().ConfigureAwait(false);
                                }
                            }
                        }
                        catch (Exception cause)
                        {
                            // Nobody is left to report to: the run stopped waiting for this service.
                            System.Diagnostics.Debug.WriteLine(
                                "service " + service.Name + " failed to stop late: " + cause.Message
                            );
                        }
                    },
                    TaskScheduler.Default
                );
            }
        }
    }

    private static async Task<bool> MoveFirstAsync(string name, IAsyncEnumerator<object> enumerator, Action yielded)
    {
        try
        {
            var more = await enumerator.MoveNextAsync().ConfigureAwait(false);
            if (more)
            {
                // Here, and not after the runner's wait, so a report made right after the yield counts.
                yielded();
            }

            return more;
        }
        catch (Exception cause)
        {
            throw StartFailure(name, cause);
        }
    }

    // An error that already says what is wrong keeps its code (upstream's `startFailure`): a config or infrastructure error, not a test one.
    private static E2EException StartFailure(string name, Exception cause) =>
        Attributed(name, cause)
        ?? new EngineException(
            "SERVICE_START_FAILED",
            "service \"" + name + "\" failed to start: " + cause.Message,
            cause
        );

    private static E2EException ServiceFailure(string name, Exception cause) =>
        Attributed(name, cause)
        ?? new EngineException("APP_UNREACHABLE", "service \"" + name + "\" failed: " + cause.Message, cause)
        {
            Mapped = true,
        };

    private static E2EException? Attributed(string name, Exception cause)
    {
        if (cause is not E2EException known)
        {
            return null;
        }

        var (category, code, _, retryable) = ErrorSerializer.Classify(cause);
        var message = "service \"" + name + "\": " + known.Message;
        return category switch
        {
            "test" => null,
            "configuration" => new ConfigurationException(code, message, known) { Details = known.Details },
            _ when known is AgentException => new AgentException(code, message, known) { Details = known.Details },
            _ => new EngineException(code, message, known)
            {
                Details = known.Details,
                Mapped = true,
                Retryable = retryable,
            },
        };
    }

    private static string Seconds(TimeSpan span) =>
        span.TotalSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);

    internal static readonly TimeSpan DefaultStartupTimeout = TimeSpan.FromSeconds(60);

    internal static readonly TimeSpan DefaultShutdownTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Whether a failure a service reports counts: from its yield until its stop, and once (upstream's <c>live</c> flag).</summary>
    internal sealed class LiveState
    {
        private const int Starting = 0;
        private const int Yielded = 1;
        private const int Exited = 2;
        private const int Over = 3;
        private int _state;

        public void Publish() => Interlocked.CompareExchange(ref _state, Yielded, Starting);

        /// <summary>A stop ends the count, but not for an exit already seen.</summary>
        public void Stopping()
        {
            Interlocked.CompareExchange(ref _state, Over, Starting);
            Interlocked.CompareExchange(ref _state, Over, Yielded);
        }

        /// <summary>Takes note of a live service's process ending.</summary>
        public bool TryExit() => Interlocked.CompareExchange(ref _state, Exited, Yielded) == Yielded;

        /// <summary>Takes the one failure report a service gets.</summary>
        public bool TryFail() =>
            Interlocked.CompareExchange(ref _state, Over, Yielded) == Yielded
            || Interlocked.CompareExchange(ref _state, Over, Exited) == Exited;
    }

    /// <summary>Tracks a service iterator that has been created so it can be resumed on stop (upstream's <c>StartedService</c>).</summary>
    internal sealed class StartedService(
        string name,
        IAsyncEnumerator<object> enumerator,
        CancellationTokenSource controller,
        Task<bool> first,
        TimeSpan shutdownTimeout,
        LiveState live
    ) : IDisposable
    {
        public string Name { get; } = name;

        public IAsyncEnumerator<object> Enumerator { get; } = enumerator;

        /// <summary>The result of the first <c>MoveNextAsync</c>. Stays pending if startup was cancelled before yielding.</summary>
        public Task<bool> First { get; } = first;

        public TimeSpan ShutdownTimeout { get; } = shutdownTimeout;

        /// <summary>Whether a failure the service reports still counts.</summary>
        public LiveState Live { get; } = live;

        public void Cancel()
        {
            try
            {
                controller.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Stopped already: there is nothing left to cancel.
                return;
            }
            catch (AggregateException thrown)
            {
                // A service's own cancellation callback threw: it must not replace the failure that cancelled the service.
                System.Diagnostics.Debug.WriteLine("service " + Name + " threw as it was cancelled: " + thrown.Message);
            }
        }

        public void Dispose()
        {
            // The first MoveNext may still be running: the controller outlives it only until it settles.
            _ = First.ContinueWith(_ => controller.Dispose(), TaskScheduler.Default);
        }
    }
}
