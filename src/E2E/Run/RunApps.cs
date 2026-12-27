// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Text;
using E2E.Internal;
using E2E.Reports;

namespace E2E;

/// <summary>
/// What <see cref="RunApps.AcquireAsync"/> hands a session: the target as the run sees it, the hold on its services,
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
/// The services one process has started (a .NET-only holder: a .NET test framework has no run-level start and finish hooks of its own, where
/// upstream's runner owns them). A test, <c>e2e explore</c>, and an MCP session of one config share one instance of each service when they
/// resolve against the same environment, and it stops when the last of them releases it. Holders with different run environments do not
/// share a service: each environment gets its own instance, as separate runs do upstream (.NET-only: upstream's MCP pool runs in one process
/// with one environment, and its runs do not pool services).
/// <para>
/// A test holds the services for the run: <see cref="StartAsync"/> acquires them and keeps the hold until <see cref="StopAllAsync"/>
/// ends the run (the <c>E2E.NUnit</c> and <c>E2E.XUnit.V3</c> run fixtures call it), or the process ends, where
/// <see cref="ManagedProcess.KillManagedProcessGroups"/> takes a server down. <see cref="AcquireAsync"/> hands the hold to a caller that
/// releases it itself. A start that failed is not remembered, so the next caller tries again.
/// </para>
/// </summary>
internal static class RunApps
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.Ordinal);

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
    /// The target as the run sees it: the services it needs started and held for the run, and the URL of the service its
    /// <c>app.service</c> names.
    /// </summary>
    public static async Task<TargetConfig> StartAsync(
        E2EConfig config,
        TargetConfig target,
        Action<string, NoticeLevel>? notice,
        CancellationToken cancellationToken,
        Action<Exception>? stopFailed = null,
        ServiceValues? services = null,
        IReadOnlyDictionary<string, string?>? env = null
    )
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(target);
        var activeServices = services
            ?? await StartServicesAsync(config, [target], notice, cancellationToken, stopFailed, env: env)
                .ConfigureAwait(false);
        return TargetApps.ServedTarget(target, activeServices);
    }

    /// <summary>
    /// Like <see cref="StartAsync"/>, but the hold is the caller's: it releases it with <see cref="IAppProcesses.StopAsync"/> when it is done
    /// (<c>e2e explore</c>, an MCP session). A session starts only the services its target sees, needs, or whose services those need, and
    /// shares each with the sessions that need it.
    /// </summary>
    public static async Task<AppAcquisition> AcquireAsync(
        E2EConfig config,
        TargetConfig target,
        Action<string, NoticeLevel>? notice,
        CancellationToken cancellationToken,
        CancellationToken force = default,
        IReadOnlyDictionary<string, string?>? env = null,
        Action<string, TimeSpan>? serviceReady = null,
        bool checkAgentTools = true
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
                failOnExit: true,
                force: force,
                env: env,
                serviceReady: serviceReady
            )
            .ConfigureAwait(false);
        try
        {
            var visible = TargetServiceValues.Of(lease.Values, config.ServiceEntries, target);
            // The factories are called now, so a factory that throws fails the open with the
            // services it started stopped (upstream's `checkAgentTools` in `open-session.ts` and `mcp/session.ts`, before the
            // attempt opens). A hold another session keeps is only decremented, so its services keep running.
            if (checkAgentTools)
            {
                CheckAgentTools(config, visible);
            }

            return new AppAcquisition(TargetApps.ServedTarget(target, visible), lease, visible);
        }
        catch
        {
            await lease.StopAsync(_ => { }, force).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Starts the services the <paramref name="targets"/> need, in startup order, and holds them for the run (upstream's <c>startServices</c>
    /// in <c>runner.ts</c>). A run without services gets <see cref="ServiceValues.Empty"/>. The services stop in
    /// <see cref="StopAllAsync"/>.
    /// </summary>
    public static async Task<ServiceValues> StartServicesAsync(
        E2EConfig config,
        IReadOnlyList<TargetConfig> targets,
        Action<string, NoticeLevel>? notice,
        CancellationToken cancellationToken,
        Action<Exception>? stopFailed = null,
        CancellationToken force = default,
        IReadOnlyDictionary<string, string?>? env = null,
        Action<Exception>? startFailed = null,
        bool keepStartedOnInterrupt = false,
        bool checkAgentTools = true
    )
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(targets);
        // The runner passes false: it calls the factories itself, once the engines are up too.
        void Check(ServiceValues view)
        {
            if (checkAgentTools)
            {
                CheckAgentTools(config, view);
            }
        }

        if (config.ServiceEntries.Count == 0)
        {
            // A factory reads the empty services, as upstream's runner calls `checkAgentTools` with `NO_SERVICES` when none run.
            Check(ServiceValues.Empty);
            return ServiceValues.Empty;
        }

        var failures = FailuresOf(config);
        var key = RunServicesKey(config, targets, env);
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
                    Check(view);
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
                    serviceFailed: failures.ServiceFailed,
                    env: env,
                    startFailed: startFailed,
                    keepStartedOnInterrupt: keepStartedOnInterrupt
                )
                .ConfigureAwait(false);
            ServiceRunHolds[key] = lease;
            // Interrupted: the hold is the run's to stop at its teardown, and no factory is called with a part of the services.
            if (keepStartedOnInterrupt)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            ServiceRunValues[key] = lease.Values;
            // Before any attempt opens (upstream's `checkAgentTools` in `runner.ts`): the hold above stays the run's, so
            // the caller's teardown stops the services when this throws. Each distinct set of
            // services a target sees is checked once.
            foreach (var view in ViewsOf(config, targets, lease.Values))
            {
                Check(view);
            }

            return lease.Values;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// A hold on the services of <paramref name="targets"/>, the caller's to release: a run of several targets starts them all before the first
    /// one and keeps them running until the last one ended (upstream's <c>startServices</c> in <c>runner.ts</c>). Once
    /// <paramref name="cancellationToken"/> is cancelled, the hold is of the services that had started.
    /// </summary>
    public static async Task<(IAppProcesses Hold, ServiceValues Services)> HoldServicesAsync(
        E2EConfig config,
        IReadOnlyList<TargetConfig> targets,
        CancellationToken cancellationToken,
        Action<string, E2EException> serviceFailed,
        CancellationToken force = default,
        IReadOnlyDictionary<string, string?>? env = null,
        Action<Exception>? stopFailed = null,
        Action<Exception>? startFailed = null
    )
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(targets);
        var lease = await AcquireServicesAsync(
                config,
                targets,
                null,
                cancellationToken,
                stopFailed,
                force,
                serviceFailed: serviceFailed,
                env: env,
                startFailed: startFailed,
                keepStartedOnInterrupt: true
            )
            .ConfigureAwait(false);
        return (lease, lease.Values);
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
    /// Completes once every stop still running, and every abandoned start's cleanup, has finished in the pool of the services
    /// (upstream's <c>services.drained()</c> in <c>SessionHost.closeAll</c>). A server that is shutting down waits here, so
    /// an open the shutdown cancelled has stopped what it started before the process exits.
    /// </summary>
    public static Task DrainedAsync() => Services.DrainedAsync();

    /// <summary>Calls the tool factories of the config's agents with <paramref name="services"/> (upstream's <c>checkAgentTools</c>).</summary>
    public static void CheckAgentTools(E2EConfig config, ServiceValues services) =>
        ResolvedAgent.CheckAgentTools(ConfigAgentsOf(config), services);

    // The config's agents as options, for `checkAgentTools`: every entry, `default` included, as upstream checks `config.agents`.
    private static Dictionary<string, AgentOptions> ConfigAgentsOf(E2EConfig config) =>
        config.Agents.ToDictionary(pair => pair.Key, pair => pair.Value.CreateOptions(), StringComparer.Ordinal);

    /// <summary>
    /// The values of the config's services while someone holds them, for a session opened under that hold; empty otherwise. Only the services
    /// held under the environment the holder resolves against, <paramref name="env"/> (null is the process's), are returned.
    /// </summary>
    public static ServiceValues ServicesOf(E2EConfig config, IReadOnlyDictionary<string, string?>? env = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        var key = ServicesOfKey(config, env);
        lock (ServicesOfGate)
        {
            var values = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var (name, _) in config.ServiceEntries)
            {
                if (ServiceValuesByKey.TryGetValue(ServiceKey(config, name, env), out var single) && single.Count > 0)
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
        Action<string, NoticeLevel>? notice,
        CancellationToken cancellationToken,
        Action<Exception>? stopFailed = null,
        CancellationToken force = default,
        bool cancelOnCallerCancel = true,
        Action<string, E2EException>? serviceFailed = null,
        bool failOnExit = false,
        IReadOnlyDictionary<string, string?>? env = null,
        Action<string, TimeSpan>? serviceReady = null,
        Action<Exception>? startFailed = null,
        bool keepStartedOnInterrupt = false
    )
    {
        // Upstream's servicesToStart: a service with autoStart: false starts only when a target lists it in needs, or when a service that starts
        // needs it, and each service after the ones it needs. Only the services the targets see and their needs start.
        var resolved = ResolvedServices.Resolve(config.ServiceEntries);
        var toStart = ResolvedServices.ToStart(resolved, targets.SelectMany(target => target.Needs));
        // Services starting and stopping at once report from several threads; the callers' handlers hear one at a time.
        var reporting = new Lock();
        var heard = notice ?? ((message, _) => E2E.OutputCapture.Error.WriteLine("e2e: " + message));
        void say(string message, NoticeLevel level)
        {
            lock (reporting)
            {
                heard(message, level);
            }
        }

        var hooks = new ServiceHooks
        {
            Starting = name => RunEvents.Emit(new SetupEvent(ServiceStep(name), SetupState.Started)),
            Ready = (name, duration) =>
            {
                serviceReady?.Invoke(name, duration);
                RunEvents.Emit(
                    new SetupEvent(ServiceStep(name), SetupState.Finished, (long)duration.TotalMilliseconds)
                );
            },
            StopFailed = failure =>
            {
                say("cleanup after a failed start: " + failure.Message, NoticeLevel.Warning);
                lock (reporting)
                {
                    stopFailed?.Invoke(failure);
                }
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
            bool linkCallerSignal,
            Action<Exception>? startFailed = null,
            Action<PooledService>? stopLater = null,
            StartTurns? turns = null
        )
        {
            var key = ServiceKey(config, service.Name, env);
            var neededServices = resolved.Where(entry => service.Needs.Contains(entry.Name)).ToList();
            // Upstream's runner keeps a service that yielded until its teardown, so the run's interrupt no longer gives up on a start once
            // the service is ready, told of or not. (.NET-only: the port's run holds its services through the pool.)
            using var giveUp = keepStartedOnInterrupt ? new CancellationTokenSource() : null;
            var givingUp = giveUp is null ? default : holdSignal.Register(giveUp.Cancel);
            using var armed = givingUp;
            return await Services
                .AcquireAsync(
                    key,
                    async (scope, exited, failed) =>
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
                            // The services it needs are held all at once; each start orders itself after its own needs.
                            var holds = neededServices
                                .Select(need => HoldAsync(need, scope, false, failed, cancelled =>
                                    {
                                        lock (needed)
                                        {
                                            needed.Add(cancelled);
                                        }
                                    }))
                                .ToArray();
                            await ((Task)Task.WhenAll(holds)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                            lock (needed)
                            {
                                needed.AddRange(
                                    holds.Where(hold => hold.IsCompletedSuccessfully).Select(hold => hold.Result)
                                );
                            }

                            foreach (var hold in holds)
                            {
                                var dependency = await hold.ConfigureAwait(false);

                                // A service that needs a dead one is dead too, so the next session starts both afresh.
                                watching.Add(dependency.Exited.Register(() => Exit(dependency.ExitCause)));
                            }

                            var startOrder = 0;
                            var neededValues = MergeValues(needed.Select(part => part.Values));
                            // The runner hands its interrupt signal to the start itself: the caller's cancel stops the start at once, though the pool
                            // only abandons a shared start after every waiter gave up. Not `holdSignal`, which also fires when another service
                            // of this set fails: a start others wait on goes on then. An MCP open leaves the start on the pool's scope, so one
                            // session cancelling cannot fail another session that still waits on the same service.
                            using var interrupted =
                                linkCallerSignal && cancellationToken.CanBeCanceled
                                    ? CancellationTokenSource.CreateLinkedTokenSource(scope, cancellationToken)
                                    : null;
                            var startSignal = interrupted?.Token ?? scope;
                            var run = await RunServices
                                .StartAsync(
                                    [service],
                                    startSignal,
                                    force,
                                    Watched(Exit, failures, failed, () => givingUp.Unregister()),
                                    config.Secrets,
                                    neededValues,
                                    () =>
                                    {
                                        startOrder = Services.NextOrder();
                                    },
                                    turns
                                )
                                .ConfigureAwait(false);

                            // A service that is ready although its start was cancelled goes to the pool, which stops it in its turn.
                            if (startSignal.IsCancellationRequested && !run.Values.ContainsKey(service.Name))
                            {
                                await run.StopAsync(failure => hooks.StopFailed?.Invoke(failure), force)
                                    .ConfigureAwait(false);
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
                    giveUp?.Token ?? holdSignal,
                    startFailed,
                    failure => hooks.StopFailed?.Invoke(failure),
                    stopLater
                )
                .ConfigureAwait(false);
        }

        // The config's secrets, then what only the process knows: provider-resolved values and model keys.
        string Shown(string text) => Secrecy.RedactError(Redactor.For(config.AllSecrets).Redact(text));

        // The line a failed service's event carries: its source already says which service it is (upstream prefixes it in `noticeLine`).
        static string Unnamed(string name, string message)
        {
            var named = "service \"" + name + "\"";
            return message.StartsWith(named, StringComparison.Ordinal)
                ? message[named.Length..].TrimStart(':', ' ')
                : message;
        }

        // The hooks of one service's start: a failure it reports later takes it, and what needs it, out of the pool.
        ServiceHooks Watched(
            Action<Exception?> exit,
            FailureReports failures,
            Action<Exception> startFailed,
            Action ready
        ) =>
            new()
            {
                StartFailed = startFailed,
                Starting = hooks.Starting,
                Ready = (name, duration) =>
                {
                    ready();
                    hooks.Ready?.Invoke(name, duration);
                },
                StopFailed = hooks.StopFailed,
                ProjectRoot = config.ProjectRoot,
                Env = env,
                Ci = env is null ? config.Ci : E2EConfig.IsCi(name => env.GetValueOrDefault(name)),
                Exited = _ =>
                {
                    failures.Expect();
                    exit(null);
                },
                Notice = (name, message, level) =>
                {
                    var shown = Shown(message);
                    var named = ReportFormat.NoticeLine(new RunNotice(new ServiceNoticeSource(name), level, shown));
                    say(named, level);
                    RunEvents.Emit(new NoticeEvent("service", level, new ServiceNoticeSource(name), shown));
                },
                Failed = (name, cause) =>
                {
                    exit(cause);
                    var shown = Shown(cause.Message);
                    say(shown, NoticeLevel.Warning);
                    RunEvents.Emit(
                        new NoticeEvent(
                            "service",
                            NoticeLevel.Warning,
                            new ServiceNoticeSource(name),
                            Unnamed(name, shown)
                        )
                    );
                    failures.Report(cause);
                },
            };

        var held = new List<PooledService>();
        ServiceLease LeaseOf(ServiceValues values)
        {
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

        try
        {
            void Keep(PooledService part)
            {
                lock (held)
                {
                    held.Add(part);
                }
            }

            await RunServices
                .StartByNeedsAsync(
                    toStart,
                    cancellationToken,
                    async (service, starting, serviceStartFailed, turns) =>
                        Keep(
                            await HoldAsync(service, starting, cancelOnCallerCancel, serviceStartFailed, Keep, turns)
                                .ConfigureAwait(false)
                        ),
                    startFailed
                )
                .ConfigureAwait(false);
            if (!keepStartedOnInterrupt)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            // In the order of `services`, not in the order they became ready.
            var ready = toStart
                .Select(service => held.Find(part => part.Values.ContainsKey(service.Name))!)
                .Where(part => part is not null)
                .ToList();

            // A session does not open on a service that died while the ones after it started (upstream's `ServicePool.start`); a run
            // records the failure and goes on.
            var dead = failOnExit ? ready.FindIndex(part => part.Exited.IsCancellationRequested) : -1;
            if (dead >= 0)
            {
                throw new EngineException(
                    "APP_UNREACHABLE",
                    "service \""
                        + toStart[dead].Name
                        + "\" stopped while the session started its services: "
                        + Shown(ready[dead].ExitCause?.Message ?? "")
                )
                {
                    Mapped = true,
                };
            }

            return LeaseOf(MergeValues(ready.Select(part => part.Values)));
        }
        catch (OperationCanceledException) when (keepStartedOnInterrupt && cancellationToken.IsCancellationRequested)
        {
            // The interrupt cut a start short: the services that had started stay up for the caller to stop (upstream's `startServices`
            // returns them on its interrupt signal).
            return LeaseOf(MergeValues(held.OrderBy(part => part.Order).Select(part => part.Values)));
        }
        catch
        {
            await ReleaseHeldAsync(held, failure => hooks.StopFailed?.Invoke(failure), force).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Releases every hold <see cref="StartAsync"/> took, so the services stop at the end of the run instead of when the process exits. A
    /// service something else still holds keeps running until that is released.
    /// </summary>
    public static async Task StopAllAsync()
    {
        foreach (var key in ServiceRunHolds.Keys.ToArray())
        {
            if (ServiceRunHolds.TryRemove(key, out var held))
            {
                ServiceRunValues.TryRemove(key, out _);
                await held.StopAsync(failure =>
                        E2E.OutputCapture.Error.WriteLine("e2e: stopping a service failed: " + failure.Message)
                    )
                    .ConfigureAwait(false);
            }
        }

        RunFailures.Clear();
    }

    /// <summary>
    /// Releases the holds <see cref="StartAsync"/> took for this config (upstream's teardown in <c>runner.ts</c>: <c>services.stop</c>). A failure to stop goes to <paramref name="onFailure"/>, which
    /// records it as a cleanup error of the run, instead of the standard error stream.
    /// </summary>
    public static async Task StopAsync(E2EConfig config, Action<Exception> onFailure, CancellationToken force = default)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(onFailure);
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

        ForgetServicesOf(config);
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

    private static ServiceSetupStep ServiceStep(string name) => new(name, "service \"" + name + "\"");

    private static string ConfigKey(E2EConfig config) => config.ConfigPath ?? config.ProjectRoot;

    // Drops a config's merged services views when one of its services stops, so yielded objects are not kept and the next read rebuilds them.
    private static void ForgetServicesOf(E2EConfig config)
    {
        var prefix = ConfigKey(config) + "\0values:";
        lock (ServicesOfGate)
        {
            foreach (
                var key in ServicesOfCache.Keys.Where(key => key.StartsWith(prefix, StringComparison.Ordinal)).ToArray()
            )
            {
                ServicesOfCache.Remove(key);
            }
        }
    }

    // The key of the environment a holder resolves against: the process's (null, or an explicit copy of it) shares one bucket, and any other
    // environment is keyed by its contents, so two holders with different environments never share a service.
    private static string EnvironmentKey(IReadOnlyDictionary<string, string?>? env)
    {
        if (env is null || SameEnvironment(env, ManagedProcess.ProcessEnvironment()))
        {
            return "process";
        }

        var canonical = new StringBuilder();
        foreach (var (name, value) in env.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            canonical.Append(name.Length).Append(':').Append(name).Append('=');
            if (value is null)
            {
                canonical.Append("-1");
            }
            else
            {
                canonical.Append(value.Length).Append(':').Append(value);
            }

            canonical.Append(';');
        }

        return Ids.Sha256Hex(canonical.ToString());
    }

    private static bool SameEnvironment(
        IReadOnlyDictionary<string, string?> first,
        IReadOnlyDictionary<string, string?> second
    )
    {
        if (first.Count != second.Count)
        {
            return false;
        }

        foreach (var (name, value) in first)
        {
            if (!second.TryGetValue(name, out var other) || !string.Equals(value, other, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static string ServiceKey(E2EConfig config, string name, IReadOnlyDictionary<string, string?>? env) =>
        ConfigKey(config) + "\0service:" + EnvironmentKey(env) + "\0" + name;

    private static string ServicesOfKey(E2EConfig config, IReadOnlyDictionary<string, string?>? env) =>
        ConfigKey(config) + "\0values:" + EnvironmentKey(env);

    private static string RunServicesKey(
        E2EConfig config,
        IReadOnlyList<TargetConfig> targets,
        IReadOnlyDictionary<string, string?>? env
    ) =>
        ConfigKey(config)
        + "\0run:"
        + EnvironmentKey(env)
        + "\0"
        + string.Join('\0', targets.Select(target => target.Name));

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
}
