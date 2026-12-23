// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using E2E.Internal;
using E2E.Reports;

namespace E2E;

/// <summary>
/// What <see cref="RunApps.AcquireAsync"/> hands a session: the target as the run sees it, the hold on its app command and services,
/// released when the session closes, and the services the target sees.
/// </summary>
internal sealed record AppAcquisition(TargetConfig Target, IAppProcesses Processes, ServiceValues Services)
{
    /// <summary>Deconstructs the target and its hold; <see cref="Services"/> is read by name (.NET-only: a C# tuple has no third member).</summary>
    public void Deconstruct(out TargetConfig target, out IAppProcesses processes)
    {
        target = Target;
        processes = Processes;
    }
}

/// <summary>
/// The app commands one process has started (a .NET-only holder: a .NET test framework has no run-level start and finish hooks of its own, where
/// upstream's runner owns them). Every command goes through <see cref="Provision.StartDeclaredProcessesAsync"/> and one
/// <see cref="SharedAppProcesses"/> for the process, so a test, <c>e2e explore</c>, and an MCP session that declare the same command share one
/// instance, and it stops when the last of them releases it.
/// <para>
/// A test holds its command for the run: <see cref="StartAsync"/> acquires it once per target and keeps the hold until <see cref="StopAllAsync"/>
/// ends the run (the <c>E2E.NUnit</c> and <c>E2E.XUnit.V3</c> run fixtures call it), or the process ends, where
/// <see cref="ManagedProcess.KillManagedProcessGroups"/> takes it down. <see cref="AcquireAsync"/> hands the hold to a caller that releases it
/// itself. A start that failed is not remembered, so the next caller tries again.
/// </para>
/// </summary>
internal static class RunApps
{
    // Sessions hold services the app depends on, so a cancelled attempt waits for the start it abandoned to stop (upstream's MCP `SessionHost` pool).
    private static readonly SharedAppProcesses Pool = new(waitForAbandonedStart: true);
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.Ordinal);

    // The target as the run sees it, resolved once per target so every caller reads the one port a free port was assigned.
    private static readonly ConcurrentDictionary<string, (TargetConfig Target, ResolvedApp App)> Resolved = new(
        StringComparer.Ordinal
    );

    // The holds of the tests of this process, released at the end of the run.
    private static readonly ConcurrentDictionary<string, IAppProcesses> RunHolds = new(StringComparer.Ordinal);

    // The services sessions share, each keyed by the config file and the service's name (upstream's MCP `ServicePool`).
    private static readonly ServicePool Services = new();

    // Each running service's values by its service key, so a session sees the values running for its config file.
    private static readonly ConcurrentDictionary<string, ServiceValues> ServiceValuesByKey = new(
        StringComparer.Ordinal
    );

    // The raw values of a run's services, by the run's service key, so every target of the run reads the same instances.
    private static readonly ConcurrentDictionary<string, ServiceValues> ServiceRunValues = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, IAppProcesses> ServiceRunHolds = new(StringComparer.Ordinal);

    // The targets each config's current run can no longer run.
    private static readonly ConcurrentDictionary<string, TargetFailures> RunFailures = new(StringComparer.Ordinal);

    // One values instance per config's running services for as long as they do not change, so caches keyed on the instances keep them.
    private static readonly Dictionary<string, ServiceValues> ServicesOfCache = new(StringComparer.Ordinal);
    private static readonly Lock ServicesOfGate = new();

    /// <summary>
    /// The target as the run sees it: its app command started and held for the run, if it declares one, and its URL on the port the app is
    /// served on. A target that declares no command is returned as it is.
    /// </summary>
    public static async Task<TargetConfig> StartAsync(
        E2EConfig config,
        TargetConfig target,
        Action<string>? notice,
        CancellationToken cancellationToken,
        Action<Exception>? stopFailed = null,
        ServiceValues? services = null
    )
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(target);
        var activeServices = services
            ?? await StartServicesAsync(config, [target], notice, cancellationToken, stopFailed).ConfigureAwait(false);
        if (target.App.Service is not null)
        {
            return TargetApps.ServedTarget(target, activeServices);
        }

        if (target.App.Command is null)
        {
            return target;
        }

        var failures = FailuresOf(config);
        var key = KeyOf(config, target);
        var gate = Gates.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            failures.ThrowIfFailed(target.Name);
            if (RunHolds.TryGetValue(key, out var held))
            {
                if (held.Running && Resolved.TryGetValue(key, out var running))
                {
                    return running.Target;
                }

                // The app ended since. One that exited on its own fails the target, once its report is in (upstream's `commandExited`).
                if (held is IReportingProcesses reporting)
                {
                    await Task.WhenAny(reporting.Pending, Task.Delay(TimeSpan.FromSeconds(5), cancellationToken))
                        .ConfigureAwait(false);
                    cancellationToken.ThrowIfCancellationRequested();
                    failures.ThrowIfFailed(target.Name);
                }

                RunHolds.TryRemove(key, out _);
                Resolved.TryRemove(key, out _);
                await held.StopAsync(_ => { }).ConfigureAwait(false);
            }

            var targetServices = TargetServiceValues.Of(activeServices, config.ServiceEntries, target);
            var (resolved, processes) = await AcquireLockedAsync(
                    key,
                    config,
                    target,
                    targetServices,
                    notice,
                    cancellationToken
                )
                .ConfigureAwait(false);
            RunHolds[key] = processes;
            if (processes is IReportingProcesses started)
            {
                // Observed until the command stops, which ends the watch of its process. The config's record is read as the exit is
                // reported: another run of the config may have replaced it.
                _ = started.Observe(error =>
                {
                    var current = FailuresOf(config);
                    current.Report(new TargetFailure(CommandDependents(config, current.Targets, target), error));
                });
            }

            return resolved;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Like <see cref="StartAsync"/>, but the hold is the caller's: it releases it with <see cref="IAppProcesses.StopAsync"/> when it is done
    /// (<c>e2e explore</c>, an MCP session), and the command stops when the last hold on it is released. A session starts only the services
    /// its target sees, needs, or whose services those need, and shares each with the sessions that need it. The app command holds the
    /// services its <c>env</c> function read until it stops, so an edited config that drops one cannot stop it while the command runs.
    /// </summary>
    public static async Task<AppAcquisition> AcquireAsync(
        E2EConfig config,
        TargetConfig target,
        Action<string>? notice,
        CancellationToken cancellationToken,
        Action<string>? warning = null,
        Action<string>? serviceWarning = null
    )
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(target);
        var lease = await AcquireServicesAsync(
                config,
                [target],
                notice,
                cancellationToken,
                cancelOnCallerCancel: false,
                warning: serviceWarning ?? warning,
                failOnExit: true
            )
            .ConfigureAwait(false);
        try
        {
            var visible = TargetServiceValues.Of(lease.Values, config.ServiceEntries, target);
            // The factories are called now, before the app command starts, so a factory that throws fails the open with the
            // services it started stopped (upstream's `checkAgentTools` in `open-session.ts` and `mcp/session.ts`, before the
            // attempt opens). A hold another session keeps is only decremented, so its services keep running.
            ResolvedAgent.CheckAgentTools(ConfigAgentsOf(config), visible);
            if (target.App.Command is null)
            {
                return new AppAcquisition(TargetApps.ServedTarget(target, visible), lease, visible);
            }

            // The target sees only the services it needs: the ones that start on their own and the ones it lists in needs (upstream's pickServices).
            var seen = visible.Keys.ToList();
            var read = new HashSet<string>(StringComparer.Ordinal);
            void CleanupFailed(Exception failure) =>
                (notice ?? (message => Console.Error.WriteLine("e2e: " + message)))(
                    "cleanup after a failed start: " + failure.Message
                );
            IProcessPool appPool = new HoldingServicesPool(
                Pool,
                async scope =>
                {
                    var kept = new List<PooledService>();
                    try
                    {
                        List<string> names;
                        lock (read)
                        {
                            names = [.. seen.Where(read.Contains)];
                        }

                        foreach (var name in names)
                        {
                            kept.Add(await lease.HoldOneAsync(name, scope).ConfigureAwait(false));
                        }

                        return kept;
                    }
                    catch
                    {
                        await ReleaseHeldAsync(kept, CleanupFailed, CancellationToken.None).ConfigureAwait(false);
                        throw;
                    }
                },
                CleanupFailed
            );
            var key = KeyOf(config, target);
            var gate = Gates.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var (resolved, processes) = await AcquireLockedAsync(
                        key,
                        config,
                        target,
                        visible,
                        notice,
                        cancellationToken,
                        warning,
                        appPool,
                        reads =>
                        {
                            lock (read)
                            {
                                foreach (var name in reads)
                                {
                                    read.Add(name);
                                }
                            }
                        }
                    )
                    .ConfigureAwait(false);
                return new AppAcquisition(
                    resolved,
                    new ServicesThenApp(processes, lease, ServicesKey(config)),
                    visible
                );
            }
            finally
            {
                gate.Release();
            }
        }
        catch
        {
            // Services go down after the apps that depended on them, and nothing depends on them now.
            await lease.StopAsync(_ => { }).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Starts the services the <paramref name="targets"/> need, in startup order, and holds them for the run (upstream's <c>startServices</c>
    /// in <c>runner.ts</c>, before the app commands start). A run without services gets <see cref="ServiceValues.Empty"/>. The services stop in
    /// <see cref="StopAllAsync"/>, after the apps.
    /// </summary>
    public static async Task<ServiceValues> StartServicesAsync(
        E2EConfig config,
        IReadOnlyList<TargetConfig> targets,
        Action<string>? notice,
        CancellationToken cancellationToken,
        Action<Exception>? stopFailed = null,
        CancellationToken force = default
    )
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(targets);
        if (config.ServiceEntries.Count == 0)
        {
            // A factory reads the empty services, as upstream's runner calls `checkAgentTools` with `NO_SERVICES` when none run.
            ResolvedAgent.CheckAgentTools(ConfigAgentsOf(config), ServiceValues.Empty);
            return ServiceValues.Empty;
        }

        var failures = FailuresOf(config);
        var key = RunServicesKey(config, targets);
        var gate = Gates.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            void ThrowIfFailed()
            {
                foreach (var target in targets)
                {
                    failures.ThrowIfFailed(target.Name);
                }
            }

            // A target that failed stays failed for the run: its services are not started again.
            ThrowIfFailed();
            if (ServiceRunHolds.TryGetValue(key, out var existing) && !existing.Running)
            {
                // The stop waits for the report of an exit already seen.
                ServiceRunHolds.TryRemove(key, out _);
                ServiceRunValues.TryRemove(key, out _);
                await existing.StopAsync(stopFailed ?? (_ => { }), force).ConfigureAwait(false);
                ThrowIfFailed();
            }

            if (ServiceRunHolds.ContainsKey(key) && ServiceRunValues.TryGetValue(key, out var running))
            {
                foreach (var view in ViewsOf(config, targets, running))
                {
                    ResolvedAgent.CheckAgentTools(ConfigAgentsOf(config), view);
                }

                // A run that joins services already held hears of their failures too.
                if (ServiceRunHolds.TryGetValue(key, out var joined))
                {
                    ((ServiceLease)joined).Observe(failures.ServiceFailed);
                }

                return running;
            }

            var lease = await AcquireServicesAsync(
                    config,
                    targets,
                    notice,
                    cancellationToken,
                    stopFailed,
                    force,
                    serviceFailed: failures.ServiceFailed
                )
                .ConfigureAwait(false);
            ServiceRunHolds[key] = lease;
            ServiceRunValues[key] = lease.Values;
            // Before any app command starts (upstream's `checkAgentTools` in `runner.ts`): the hold above stays the run's, so
            // the caller's teardown stops the services when this throws, as it does after a failed app start. Each distinct set of
            // services a target sees is checked once.
            foreach (var view in ViewsOf(config, targets, lease.Values))
            {
                ResolvedAgent.CheckAgentTools(ConfigAgentsOf(config), view);
            }

            return lease.Values;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// One more hold on the services <see cref="StartServicesAsync"/> started for <paramref name="targets"/>, the caller's to release: a run
    /// of several targets keeps them running from one target to the next.
    /// </summary>
    public static async Task<IAppProcesses> HoldServicesAsync(
        E2EConfig config,
        IReadOnlyList<TargetConfig> targets,
        CancellationToken cancellationToken,
        Action<string, E2EException> serviceFailed,
        CancellationToken force = default
    )
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(targets);
        return await AcquireServicesAsync(
                config,
                targets,
                null,
                cancellationToken,
                force: force,
                serviceFailed: serviceFailed
            )
            .ConfigureAwait(false);
    }

    /// <summary>The distinct service views of <paramref name="targets"/> over <paramref name="services"/>, in target order.</summary>
    public static IReadOnlyList<ServiceValues> ViewsOf(
        E2EConfig config,
        IReadOnlyList<TargetConfig> targets,
        ServiceValues services
    )
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(services);
        if (targets.Count == 0)
        {
            return [services];
        }

        var views = new List<ServiceValues>();
        var seen = new HashSet<ServiceValues>(ReferenceEqualityComparer.Instance);
        foreach (var target in targets)
        {
            var view = TargetServiceValues.Of(services, config.ServiceEntries, target);
            if (seen.Add(view))
            {
                views.Add(view);
            }
        }

        return views;
    }

    /// <summary>
    /// Completes once every stop still running, and every abandoned start's cleanup, has finished in the pools of the commands and of the services
    /// (upstream's <c>apps.drained()</c> and <c>services.drained()</c> in <c>SessionHost.closeAll</c>). A server that is shutting down waits here, so
    /// an open the shutdown cancelled has stopped what it started before the process exits.
    /// </summary>
    public static async Task DrainedAsync()
    {
        await Pool.DrainedAsync().ConfigureAwait(false);
        await Services.DrainedAsync().ConfigureAwait(false);
    }

    // The config's agents as options, for `checkAgentTools`: every entry, `default` included, as upstream checks `config.agents`.
    private static Dictionary<string, AgentOptions> ConfigAgentsOf(E2EConfig config) =>
        config.Agents.ToDictionary(pair => pair.Key, pair => pair.Value.CreateOptions(), StringComparer.Ordinal);

    /// <summary>The values of the config's services while someone holds them, for a session opened under that hold; empty otherwise.</summary>
    public static ServiceValues ServicesOf(E2EConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var key = ConfigKey(config);
        lock (ServicesOfGate)
        {
            var values = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var (name, _) in config.ServiceEntries)
            {
                if (ServiceValuesByKey.TryGetValue(ServiceKey(config, name), out var single) && single.Count > 0)
                {
                    foreach (var pair in single)
                    {
                        values[pair.Key] = pair.Value;
                    }
                }
            }

            if (values.Count == 0)
            {
                ServicesOfCache.Remove(key);
                return ServiceValues.Empty;
            }

            if (ServicesOfCache.TryGetValue(key, out var cached) && SameValues(cached, values))
            {
                return cached;
            }

            var built = new ServiceValues(values);
            ServicesOfCache[key] = built;
            return built;
        }
    }

    /// <summary>One hold on the config's services, started if nobody holds them. The services start with the first hold and stop with the last.</summary>
    private static async Task<ServiceLease> AcquireServicesAsync(
        E2EConfig config,
        IReadOnlyList<TargetConfig> targets,
        Action<string>? notice,
        CancellationToken cancellationToken,
        Action<Exception>? stopFailed = null,
        CancellationToken force = default,
        bool cancelOnCallerCancel = true,
        Action<string>? warning = null,
        Action<string, E2EException>? serviceFailed = null,
        bool failOnExit = false
    )
    {
        // Upstream's servicesToStart: a service with autoStart: false starts only when a target lists it in needs, or when a service that starts
        // needs it, and each service after the ones it needs. Only the services the targets see and their needs start.
        var resolved = ResolvedServices.Resolve(config.ServiceEntries);
        var toStart = ResolvedServices.ToStart(resolved, targets.SelectMany(target => target.Needs));
        var say = notice ?? (message => Console.Error.WriteLine("e2e: " + message));
        var hooks = new ServiceHooks
        {
            Starting = name => RunEvents.Emit(new SetupEvent(ServiceStep(name), SetupState.Started)),
            Ready = (name, duration) =>
                RunEvents.Emit(
                    new SetupEvent(ServiceStep(name), SetupState.Finished, (long)duration.TotalMilliseconds)
                ),
            StopFailed = failure =>
            {
                say("cleanup after a failed start: " + failure.Message);
                stopFailed?.Invoke(failure);
            },
        };
        if (toStart.Count == 0)
        {
            return new ServiceLease(ServiceValues.Empty, [], (_, _) =>
                throw new InvalidOperationException("no services are configured to hold")
            );
        }

        async Task<PooledService> HoldAsync(
            ResolvedService service,
            CancellationToken holdSignal,
            bool linkCallerSignal
        )
        {
            var key = ServiceKey(config, service.Name);
            var neededServices = resolved.Where(entry => service.Needs.Contains(entry.Name)).ToList();
            return await Services
                .AcquireAsync(
                    key,
                    async (scope, exited) =>
                    {
                        var needed = new List<PooledService>();
                        var died = new CancellationTokenSource();
                        var failures = new FailureReports(service.Name);
                        var watching = new List<CancellationTokenRegistration>();
                        Exception? diedOf = null;
                        var diedGate = new Lock();
                        var diedDisposed = false;
                        void DisposeDied()
                        {
                            lock (diedGate)
                            {
                                diedDisposed = true;
                                died.Dispose();
                            }
                        }
                        void Exit(Exception? cause)
                        {
                            Interlocked.CompareExchange(ref diedOf, cause, null);
                            lock (diedGate)
                            {
                                if (!diedDisposed)
                                {
                                    died.Cancel();
                                }
                            }

                            // Cancelled above first: `exited` starts the cleanup, which disposes the source.
                            exited();
                        }
                        try
                        {
                            foreach (var need in neededServices)
                            {
                                var dependency = await HoldAsync(need, scope, false).ConfigureAwait(false);
                                needed.Add(dependency);
                                // A service that needs a dead one is dead too, so the next session starts both afresh.
                                watching.Add(dependency.Exited.Register(() => Exit(dependency.ExitCause)));
                            }

                            var startOrder = 0;
                            var neededValues = MergeValues(needed.Select(part => part.Values));
                            // The runner hands its interrupt signal to the start itself: the caller's cancel stops the start at once, though the pool
                            // only abandons a shared start after every waiter gave up. An MCP open leaves the start on the pool's scope, so one
                            // session cancelling cannot fail another session that still waits on the same service.
                            using var interrupted =
                                linkCallerSignal && holdSignal.CanBeCanceled
                                    ? CancellationTokenSource.CreateLinkedTokenSource(scope, holdSignal)
                                    : null;
                            var startSignal = interrupted?.Token ?? scope;
                            var run = await RunServices
                                .StartAsync(
                                    [service],
                                    startSignal,
                                    force,
                                    Watched(Exit, failures),
                                    config.Secrets,
                                    neededValues,
                                    () =>
                                    {
                                        startOrder = Services.NextOrder();
                                    }
                                )
                                .ConfigureAwait(false);
                            if (startSignal.IsCancellationRequested)
                            {
                                await run.StopAsync(_ => { }, force).ConfigureAwait(false);
                                startSignal.ThrowIfCancellationRequested();
                            }

                            Task? stopping = null;
                            var stopGate = new Lock();
                            var stopFailures = new ConcurrentQueue<Exception>();
                            async Task StopOnceAsync(CancellationToken stopForce)
                            {
                                if (
                                    ServiceValuesByKey.TryGetValue(key, out var active)
                                    && ReferenceEquals(active, run.Values)
                                )
                                {
                                    ServiceValuesByKey.TryRemove(key, out _);
                                    ForgetServicesOf(config);
                                    // An env call cached for a view that includes this service must not retain its stopped values.
                                    CommandEnvs.ForgetService(ServicesKey(config), service.Name);
                                }

                                try
                                {
                                    await run.StopAsync(stopFailures.Enqueue, stopForce).ConfigureAwait(false);
                                }
                                catch (Exception cause)
                                {
                                    stopFailures.Enqueue(cause);
                                }
                                finally
                                {
                                    foreach (var watch in watching)
                                    {
                                        await watch.DisposeAsync().ConfigureAwait(false);
                                    }

                                    await ReleaseHeldAsync(needed, stopFailures.Enqueue, stopForce)
                                        .ConfigureAwait(false);
                                    DisposeDied();
                                }
                            }

                            var raw = new PooledService(
                                startOrder,
                                run.Values,
                                () => run.Running && !died.IsCancellationRequested,
                                // One stop however often it is asked for: the pool stops a dead service at once, and the last holder that
                                // closes has to wait for that stop to finish.
                                async (onFailure, stopForce) =>
                                {
                                    Task once;
                                    lock (stopGate)
                                    {
                                        once = stopping ??= StopOnceAsync(stopForce);
                                    }

                                    await once.ConfigureAwait(false);
                                    foreach (var failure in stopFailures)
                                    {
                                        onFailure(failure);
                                    }
                                },
                                run.CancelAll,
                                died.Token,
                                () => diedOf,
                                failures
                            );
                            ServiceValuesByKey[key] = run.Values;
                            return raw;
                        }
                        catch
                        {
                            foreach (var watch in watching)
                            {
                                await watch.DisposeAsync().ConfigureAwait(false);
                            }

                            DisposeDied();
                            await ReleaseHeldAsync(needed, failure => hooks.StopFailed?.Invoke(failure), force)
                                .ConfigureAwait(false);
                            throw;
                        }
                    },
                    holdSignal
                )
                .ConfigureAwait(false);
        }

        // The config's secrets, then what only the process knows: provider-resolved values and model keys.
        string Shown(string text) => Secrecy.RedactError(Redactor.For(config.AllSecrets).Redact(text));

        // The hooks of one service's start: a failure it reports later takes it, and what needs it, out of the pool.
        ServiceHooks Watched(Action<Exception?> exit, FailureReports failures) =>
            new()
            {
                Starting = hooks.Starting,
                Ready = hooks.Ready,
                StopFailed = hooks.StopFailed,
                ProjectRoot = config.ProjectRoot,
                Ci = config.Ci,
                Exited = _ =>
                {
                    failures.Expect();
                    exit(null);
                },
                Notice = message =>
                {
                    var shown = Shown(message);
                    say(shown);
                    RunEvents.Emit(new NoticeEvent("service", shown));
                },
                Failed = (_, cause) =>
                {
                    exit(cause);
                    var shown = Shown(cause.Message);
                    (warning ?? say)(shown);
                    RunEvents.Emit(new NoticeEvent("service", shown));
                    failures.Report(cause);
                },
            };

        var held = new List<PooledService>();
        try
        {
            foreach (var service in toStart)
            {
                held.Add(await HoldAsync(service, cancellationToken, cancelOnCallerCancel).ConfigureAwait(false));
            }

            // A session does not open on a service that died while the ones after it started (upstream's `ServicePool.start`); a run
            // records the failure and goes on.
            var dead = failOnExit ? held.FindIndex(part => part.Exited.IsCancellationRequested) : -1;
            if (dead >= 0)
            {
                throw new EngineException(
                    "APP_UNREACHABLE",
                    "service \""
                        + toStart[dead].Name
                        + "\" stopped while the session started its services: "
                        + Shown(held[dead].ExitCause?.Message ?? "")
                )
                {
                    Mapped = true,
                };
            }

            var values = MergeValues(held.OrderBy(part => part.Order).Select(part => part.Values));
            var lease = new ServiceLease(values, held, (name, signal) =>
            {
                var service = resolved.FirstOrDefault(entry => entry.Name == name)
                    ?? throw new InvalidOperationException("service \"" + name + "\" is not configured");
                return HoldAsync(service, signal, false);
            });

            if (serviceFailed is not null)
            {
                lease.Observe(serviceFailed);
            }

            return lease;
        }
        catch
        {
            await ReleaseHeldAsync(held, failure => hooks.StopFailed?.Invoke(failure), force).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Releases every hold <see cref="StartAsync"/> took, so the commands stop at the end of the run instead of when the process exits. A command
    /// something else still holds keeps running until that is released.
    /// </summary>
    public static async Task StopAllAsync()
    {
        foreach (var key in RunHolds.Keys.ToArray())
        {
            if (RunHolds.TryRemove(key, out var held))
            {
                Resolved.TryRemove(key, out _);
                await held.StopAsync(failure =>
                        Console.Error.WriteLine("e2e: stopping the app command failed: " + failure.Message)
                    )
                    .ConfigureAwait(false);
            }
        }

        CommandEnvs.ForgetAll();

        // Services go down after the apps that depended on them.
        foreach (var key in ServiceRunHolds.Keys.ToArray())
        {
            if (ServiceRunHolds.TryRemove(key, out var held))
            {
                ServiceRunValues.TryRemove(key, out _);
                await held.StopAsync(failure =>
                        Console.Error.WriteLine("e2e: stopping a service failed: " + failure.Message)
                    )
                    .ConfigureAwait(false);
            }
        }

        RunFailures.Clear();
    }

    /// <summary>
    /// Releases the holds <see cref="StartAsync"/> took for this config, the apps first and the services after them (upstream's teardown in
    /// <c>runner.ts</c>: <c>processes.stop</c>, then <c>services.stop</c>). A failure to stop goes to <paramref name="onFailure"/>, which
    /// records it as a cleanup error of the run, instead of the standard error stream.
    /// </summary>
    public static async Task StopAsync(E2EConfig config, Action<Exception> onFailure, CancellationToken force = default)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(onFailure);
        foreach (var target in config.Targets)
        {
            var key = KeyOf(config, target);
            if (RunHolds.TryRemove(key, out var held))
            {
                Resolved.TryRemove(key, out _);
                await held.StopAsync(onFailure, force).ConfigureAwait(false);
            }
        }

        var prefix = ConfigKey(config) + "\0run:";
        foreach (
            var key in ServiceRunHolds.Keys.Where(key => key.StartsWith(prefix, StringComparison.Ordinal)).ToArray()
        )
        {
            if (ServiceRunHolds.TryRemove(key, out var services))
            {
                ServiceRunValues.TryRemove(key, out _);
                await services.StopAsync(onFailure, force).ConfigureAwait(false);
            }
        }

        lock (ServicesOfGate)
        {
            ServicesOfCache.Remove(ConfigKey(config));
        }
    }

    /// <summary>The target failures of the config's current run.</summary>
    public static TargetFailures FailuresOf(E2EConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return RunFailures.GetOrAdd(ConfigKey(config), _ => new TargetFailures(config));
    }

    /// <summary>Ends the config's run: the next one starts with no failed target.</summary>
    public static void ForgetFailures(E2EConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        RunFailures.TryRemove(ConfigKey(config), out _);
    }

    // Every target that shares the process of `target`'s command (upstream's `commandExited` names them all). A command on a free port starts
    // a process of its own for each target, so only that target lost one.
    private static IReadOnlyList<string> CommandDependents(
        E2EConfig config,
        IReadOnlyList<TargetConfig> targets,
        TargetConfig target
    )
    {
        var apps = targets
            .Select(each => (each.Name, App: TargetApps.ResolveTargetApp(each.Name, each.App, config.ProjectRoot)))
            .Where(each => each.App.PortRequest is null)
            .ToList();
        var declared = DeclaredProcesses.DeclaredCommands(apps);
        foreach (var (_, _, _, _, targetNames) in declared)
        {
            if (targetNames.Contains(target.Name))
            {
                return [.. targetNames];
            }
        }

        return [target.Name];
    }

    private static ServiceSetupStep ServiceStep(string name) => new(name, "service \"" + name + "\"");

    private static string ConfigKey(E2EConfig config) => config.ConfigPath ?? config.ProjectRoot;

    // Drops a config's merged services view when one of its services stops, so yielded objects are not kept and the next read rebuilds it.
    private static void ForgetServicesOf(E2EConfig config)
    {
        lock (ServicesOfGate)
        {
            ServicesOfCache.Remove(ConfigKey(config));
        }
    }

    private static string ServiceKey(E2EConfig config, string name) => ConfigKey(config) + "\0service:" + name;

    private static string RunServicesKey(E2EConfig config, IReadOnlyList<TargetConfig> targets) =>
        ConfigKey(config) + "\0run:" + string.Join('\0', targets.Select(target => target.Name));

    private static string ServicesKey(E2EConfig config) => ConfigKey(config) + "\0services";

    // The app command's setup step, named with the URL it answers on (upstream's `appStep` in `runner.ts`).
    private static AppSetupStep AppStep(string label, string? url) =>
        new(label, url is null ? null : Urls.PrintableUrl(url));

    private static string KeyOf(E2EConfig config, TargetConfig target) => ConfigKey(config) + "\0" + target.Name;

    private static ServiceValues MergeValues(IEnumerable<ServiceValues> parts)
    {
        var values = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            foreach (var pair in part)
            {
                values[pair.Key] = pair.Value;
            }
        }

        return values.Count == 0 ? ServiceValues.Empty : new ServiceValues(values);
    }

    private static async Task ReleaseHeldAsync(
        IReadOnlyList<PooledService> held,
        Action<Exception> onFailure,
        CancellationToken force
    )
    {
        var parts = held.OrderByDescending(part => part.Order).ToArray();
        if (held is List<PooledService> list)
        {
            list.Clear();
        }

        // A forced stop cancels every held service's signal, as one started set's stop does: one service's stop code can wait on another.
        void CancelAll()
        {
            foreach (var part in parts)
            {
                part.Cancel();
            }
        }

        if (force.IsCancellationRequested)
        {
            CancelAll();
        }

        using var registration = force.Register(CancelAll);
        foreach (var part in parts)
        {
            try
            {
                await part.StopAsync(onFailure, force).ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                onFailure(cause);
            }
        }
    }

    private static bool SameValues(ServiceValues first, Dictionary<string, object> second)
    {
        if (first.Count != second.Count)
        {
            return false;
        }

        using var left = first.GetEnumerator();
        using var right = second.GetEnumerator();
        while (left.MoveNext() && right.MoveNext())
        {
            if (
                !string.Equals(left.Current.Key, right.Current.Key, StringComparison.Ordinal)
                || !ReferenceEquals(left.Current.Value, right.Current.Value)
            )
            {
                return false;
            }
        }

        return true;
    }

    private static async Task<(TargetConfig Target, IAppProcesses Processes)> AcquireLockedAsync(
        string key,
        E2EConfig config,
        TargetConfig target,
        ServiceValues services,
        Action<string>? notice,
        CancellationToken cancellationToken,
        Action<string>? warning = null,
        IProcessPool? appPool = null,
        Action<IReadOnlySet<string>>? onReads = null
    )
    {
        if (!Resolved.TryGetValue(key, out var resolved))
        {
            var app = AppPorts.AllocateTargetPorts(
                target.Name,
                target.App,
                config.ProjectRoot,
                identity: target.Identity,
                environment: target.Environment
            );
            resolved = (target.WithApp(target.App.WithUrl(app.Base?.Href)), app);
        }

        // An env function runs after the services start and before the app command does; its variables replace the function in the command.
        var resolution = await CommandEnvs
            .ResolveAsync(config, ServicesKey(config), target.Name, resolved.App, services, cancellationToken)
            .ConfigureAwait(false);
        onReads?.Invoke(resolution.Reads);
        var env = resolution.Variables;
        var declared = env is null ? resolved.App : resolved.App with { Command = resolved.App.Command!.WithEnv(env) };

        // The run's events (upstream's runner emits the same `notice` and `setup` facts); a sink that throws is quarantined, so it cannot fail the start of the app.
        var say = notice ?? (message => Console.Error.WriteLine("e2e: " + message));
        var hooks = new ManagedProcessHooks
        {
            Ci = config.Ci,
            Notice = message =>
            {
                say(message);
                RunEvents.Emit(new NoticeEvent("app", message));
            },
            // A session on the dead process fails its next step; the warning says why, with recent output when the command sets `log`.
            CommandExited = (_, cause) => (warning ?? say)(cause.Message),
            Starting = (label, url) => RunEvents.Emit(new SetupEvent(AppStep(label, url), SetupState.Started)),
            Ready = (label, url, duration, reused) =>
                RunEvents.Emit(
                    new SetupEvent(
                        AppStep(label, url),
                        SetupState.Finished,
                        (long)duration.TotalMilliseconds,
                        reused ? SetupOutcome.Reused : null
                    )
                ),
        };
        var processes = await Provision
            .StartDeclaredProcessesAsync(
                [(target.Name, declared)],
                config.ProjectRoot,
                () => hooks,
                DebugTrace.Off,
                cancellationToken,
                appPool ?? Pool
            )
            .ConfigureAwait(false);
        if (cancellationToken.IsCancellationRequested)
        {
            // Provision returns what it held when the token ends, where a caller that remembers the result needs the cancel.
            await processes.StopAsync(_ => { }).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
        }

        Resolved[key] = resolved;
        return (resolved.Target, processes);
    }

    // One hold on the services a run started, released in reverse of the order they started, whichever session started each.
    private sealed class ServiceLease(
        ServiceValues values,
        List<PooledService> held,
        Func<string, CancellationToken, Task<PooledService>> holdOne
    ) : IAppProcesses
    {
        private int _stopped;
        private readonly Dictionary<Action<string, E2EException>, IDisposable[]> _observing = [];

        public ServiceValues Values { get; } = values;

        /// <summary>Tells <paramref name="observer"/> of the failures of the held services until the lease stops.</summary>
        public void Observe(Action<string, E2EException> observer)
        {
            lock (_observing)
            {
                if (!_observing.ContainsKey(observer))
                {
                    _observing[observer] =
                    [
                        .. held.Select(part => part.Failures.Observe(failure => observer(part.Failures.Name, failure))),
                    ];
                }
            }
        }

        public bool Running => held.TrueForAll(part => part.Running);

        public Task<PooledService> HoldOneAsync(string name, CancellationToken signal) => holdOne(name, signal);

        public async Task StopAsync(Action<Exception> onFailure, CancellationToken force = default)
        {
            if (Interlocked.Exchange(ref _stopped, 1) != 0)
            {
                return;
            }

            // Read before the release, which empties the list.
            var reports = held.Select(part => part.Failures).ToArray();
            await ReleaseHeldAsync(held, onFailure, force).ConfigureAwait(false);

            // After the stop, which reports an exit seen before it. A service another holder keeps is not stopped, so wait for its report.
            var pending = Task.WhenAll(reports.Select(report => report.Pending));
            await Task.WhenAny(pending, Task.Delay(TimeSpan.FromSeconds(5), force)).ConfigureAwait(false);
            lock (_observing)
            {
                foreach (var observation in _observing.Values.SelectMany(each => each))
                {
                    observation.Dispose();
                }

                _observing.Clear();
            }
        }
    }

    // The app command's pool, holding the services its env function read until the command stops (upstream's standalone `pool` proxy).
    private sealed class HoldingServicesPool(
        IProcessPool inner,
        Func<CancellationToken, Task<List<PooledService>>> holdRead,
        Action<Exception> cleanupFailed
    ) : IProcessPool
    {
        public Task<IAppProcesses> AcquireAsync(
            string key,
            Func<CancellationToken, Action, Task<IAppProcesses>> start,
            CancellationToken cancellationToken
        ) =>
            inner.AcquireAsync(
                key,
                async (scope, exited) =>
                {
                    var kept = await holdRead(scope).ConfigureAwait(false);
                    try
                    {
                        var app = await start(scope, exited).ConfigureAwait(false);
                        return new AppHoldingServices(app, kept);
                    }
                    catch
                    {
                        await ReleaseHeldAsync(kept, cleanupFailed, CancellationToken.None).ConfigureAwait(false);
                        throw;
                    }
                },
                cancellationToken
            );
    }

    // One app command hold, with the services it read kept until it stops, however often it is stopped (upstream's `stopAll` once).
    private sealed class AppHoldingServices(IAppProcesses app, IReadOnlyList<PooledService> kept) : IReportingProcesses
    {
        private readonly Lock _gate = new();
        private readonly List<Exception> _failures = [];
        private Task? _stopping;

        public bool Running => app.Running;

        public Task Pending => (app as IReportingProcesses)?.Pending ?? Task.CompletedTask;

        public IDisposable? Observe(Action<E2EException> observer) => (app as IReportingProcesses)?.Observe(observer);

        public async Task StopAsync(Action<Exception> onFailure, CancellationToken force = default)
        {
            Task stopping;
            lock (_gate)
            {
                _stopping ??= StopAllAsync(force);
                stopping = _stopping;
            }

            await stopping.ConfigureAwait(false);
            List<Exception> failures;
            lock (_gate)
            {
                failures = [.. _failures];
            }

            foreach (var failure in failures)
            {
                onFailure(failure);
            }
        }

        private async Task StopAllAsync(CancellationToken force)
        {
            void Record(Exception cause)
            {
                lock (_gate)
                {
                    _failures.Add(cause);
                }
            }

            try
            {
                await app.StopAsync(Record, force).ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                Record(cause);
            }
            finally
            {
                await ReleaseHeldAsync(kept, Record, force).ConfigureAwait(false);
            }
        }
    }

    // An app hold and the services hold under it, released in that order (upstream stops services after the apps that depended on them).
    private sealed class ServicesThenApp(IAppProcesses app, IAppProcesses services, string scope) : IAppProcesses
    {
        public bool Running => app.Running;

        public async Task StopAsync(Action<Exception> onFailure, CancellationToken force = default)
        {
            try
            {
                await app.StopAsync(onFailure, force).ConfigureAwait(false);
            }
            finally
            {
                try
                {
                    await services.StopAsync(onFailure, force).ConfigureAwait(false);
                }
                finally
                {
                    CommandEnvs.Forget(scope);
                }
            }
        }
    }
}
