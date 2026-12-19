// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using E2E.Internal;
using E2E.Reports;

namespace E2E;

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

    // The services of the run, shared like the app commands by every holder on one config, and the values they yielded.
    private static readonly SharedAppProcesses ServicePool = new();
    private static readonly ConcurrentDictionary<string, ServiceValues> ServiceValuesByKey = new(
        StringComparer.Ordinal
    );
    private static readonly ConcurrentDictionary<string, IAppProcesses> ServiceRunHolds = new(StringComparer.Ordinal);

    /// <summary>
    /// The target as the run sees it: its app command started and held for the run, if it declares one, and its URL on the port the app is
    /// served on. A target that declares no command is returned as it is.
    /// </summary>
    public static async Task<TargetConfig> StartAsync(
        E2EConfig config,
        TargetConfig target,
        Action<string>? notice,
        CancellationToken cancellationToken,
        Action<Exception>? stopFailed = null
    )
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(target);
        var services = await StartServicesAsync(config, notice, cancellationToken, stopFailed).ConfigureAwait(false);
        if (target.App.Command is null)
        {
            return target;
        }

        var key = KeyOf(config, target);
        var gate = Gates.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (RunHolds.TryGetValue(key, out var held))
            {
                if (held.Running && Resolved.TryGetValue(key, out var running))
                {
                    return running.Target;
                }

                // The app ended since (it crashed, or was stopped): start it again, on a new port when it asked for a free one.
                RunHolds.TryRemove(key, out _);
                Resolved.TryRemove(key, out _);
                await held.StopAsync(_ => { }).ConfigureAwait(false);
            }

            var (resolved, processes) = await AcquireLockedAsync(
                    key,
                    config,
                    target,
                    services,
                    notice,
                    cancellationToken
                )
                .ConfigureAwait(false);
            RunHolds[key] = processes;
            return resolved;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Like <see cref="StartAsync"/>, but the hold is the caller's: it releases it with <see cref="IAppProcesses.StopAsync"/> when it is done
    /// (<c>e2e explore</c>, an MCP session), and the command stops when the last hold on it is released.
    /// </summary>
    public static async Task<(TargetConfig Target, IAppProcesses Processes)> AcquireAsync(
        E2EConfig config,
        TargetConfig target,
        Action<string>? notice,
        CancellationToken cancellationToken,
        Action<string>? warning = null
    )
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(target);
        var (services, servicesHold) = await AcquireServicesAsync(config, notice, cancellationToken)
            .ConfigureAwait(false);
        try
        {
            // The factories are called now, before the app command starts, so a factory that throws fails the open with the
            // services it started stopped (upstream's `checkAgentTools` in `open-session.ts` and `mcp/session.ts`, before the
            // attempt opens). A hold another session keeps is only decremented, so its services keep running.
            ResolvedAgent.CheckAgentTools(ConfigAgentsOf(config), services);
            if (target.App.Command is null)
            {
                return (target, servicesHold);
            }

            var key = KeyOf(config, target);
            var gate = Gates.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var (resolved, processes) = await AcquireLockedAsync(
                        key,
                        config,
                        target,
                        services,
                        notice,
                        cancellationToken,
                        warning
                    )
                    .ConfigureAwait(false);
                return (resolved, new ServicesThenApp(processes, servicesHold, ServicesKey(config)));
            }
            finally
            {
                gate.Release();
            }
        }
        catch
        {
            // Services go down after the apps that depended on them, and nothing depends on them now.
            await servicesHold.StopAsync(_ => { }).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Starts the config's services, in key order, and holds them for the run (upstream's <c>startServices</c> in <c>runner.ts</c>, before the app
    /// commands start). A run without services gets <see cref="ServiceValues.Empty"/>. The services stop in <see cref="StopAllAsync"/>, after the apps.
    /// </summary>
    public static async Task<ServiceValues> StartServicesAsync(
        E2EConfig config,
        Action<string>? notice,
        CancellationToken cancellationToken,
        Action<Exception>? stopFailed = null,
        CancellationToken force = default
    )
    {
        ArgumentNullException.ThrowIfNull(config);
        if (config.ServiceEntries.Count == 0)
        {
            // A factory reads the empty services, as upstream's runner calls `checkAgentTools` with `NO_SERVICES` when none run.
            ResolvedAgent.CheckAgentTools(ConfigAgentsOf(config), ServiceValues.Empty);
            return ServiceValues.Empty;
        }

        var key = ServicesKey(config);
        var gate = Gates.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (ServiceRunHolds.ContainsKey(key) && ServiceValuesByKey.TryGetValue(key, out var running))
            {
                ResolvedAgent.CheckAgentTools(ConfigAgentsOf(config), running);
                return running;
            }

            var (values, hold) = await AcquireServicesAsync(config, notice, cancellationToken, stopFailed, force)
                .ConfigureAwait(false);
            ServiceRunHolds[key] = hold;
            // Before any app command starts (upstream's `checkAgentTools` in `runner.ts`): the hold above stays the run's, so
            // the caller's teardown stops the services when this throws, as it does after a failed app start.
            ResolvedAgent.CheckAgentTools(ConfigAgentsOf(config), values);
            return values;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Completes once every stop still running, and every abandoned start's cleanup, has finished in the pools of the commands and of the services
    /// (upstream's <c>apps.drained()</c> and <c>services.drained()</c> in <c>SessionHost.closeAll</c>). A server that is shutting down waits here, so
    /// an open the shutdown cancelled has stopped what it started before the process exits.
    /// </summary>
    public static async Task DrainedAsync()
    {
        await Pool.DrainedAsync().ConfigureAwait(false);
        await ServicePool.DrainedAsync().ConfigureAwait(false);
    }

    // The config's agents as options, for `checkAgentTools`: every entry, `default` included, as upstream checks `config.agents`.
    private static Dictionary<string, AgentOptions> ConfigAgentsOf(E2EConfig config) =>
        config.Agents.ToDictionary(pair => pair.Key, pair => pair.Value.CreateOptions(), StringComparer.Ordinal);

    /// <summary>The values of the config's services while someone holds them, for a session opened under that hold; empty otherwise.</summary>
    public static ServiceValues ServicesOf(E2EConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return ServiceValuesByKey.TryGetValue(ServicesKey(config), out var values) ? values : ServiceValues.Empty;
    }

    /// <summary>One hold on the config's services, started if nobody holds them. The services start with the first hold and stop with the last.</summary>
    public static async Task<(ServiceValues Values, IAppProcesses Hold)> AcquireServicesAsync(
        E2EConfig config,
        Action<string>? notice,
        CancellationToken cancellationToken,
        Action<Exception>? stopFailed = null,
        CancellationToken force = default
    )
    {
        // Upstream's servicesToStart: a service with autoStart: false starts only when a target lists it in needs, or when a service that starts
        // needs it, and each service after the ones it needs.
        var services = ResolvedServices.ToStart(
            ResolvedServices.Resolve(config.ServiceEntries),
            config.Targets.SelectMany(target => target.Needs)
        );
        if (services.Count == 0)
        {
            return (
                ServiceValues.Empty,
                await Provision
                    .StartDeclaredProcessesAsync(
                        [],
                        config.ProjectRoot,
                        () => new ManagedProcessHooks(),
                        DebugTrace.Off,
                        cancellationToken
                    )
                    .ConfigureAwait(false)
            );
        }

        var key = ServicesKey(config);
        var say = notice ?? (message => Console.Error.WriteLine("e2e: " + message));
        var hold = await ServicePool
            .AcquireAsync(
                key,
                async (scope, _) =>
                {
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
                    // Upstream's runner hands its interrupt signal to startServices itself: the caller's cancel stops the start at once, though the pool only
                    // abandons a shared start after every waiter gave up.
                    using var interrupted = CancellationTokenSource.CreateLinkedTokenSource(scope, cancellationToken);
                    var started = await RunServices
                        .StartAsync(services, interrupted.Token, force, hooks, config.Secrets)
                        .ConfigureAwait(false);
                    if (interrupted.IsCancellationRequested)
                    {
                        await started.StopAsync(_ => { }, force).ConfigureAwait(false);
                        interrupted.Token.ThrowIfCancellationRequested();
                    }

                    ServiceValuesByKey[key] = started.Values;
                    return new SharedServices(started, key);
                },
                cancellationToken
            )
            .ConfigureAwait(false);
        return (ServiceValuesByKey[key], hold);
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
                await held.StopAsync(failure =>
                        Console.Error.WriteLine("e2e: stopping a service failed: " + failure.Message)
                    )
                    .ConfigureAwait(false);
            }
        }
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

        if (ServiceRunHolds.TryRemove(ServicesKey(config), out var services))
        {
            await services.StopAsync(onFailure, force).ConfigureAwait(false);
        }
    }

    private static ServiceSetupStep ServiceStep(string name) => new("service \"" + name + "\"");

    private static string ServicesKey(E2EConfig config) => (config.ConfigPath ?? config.ProjectRoot) + "\0services";

    // The app command's setup step, named with the URL it answers on (upstream's `appStep` in `runner.ts`).
    private static AppSetupStep AppStep(string label, string? url) =>
        new(label, url is null ? null : Urls.PrintableUrl(url));

    private static string KeyOf(E2EConfig config, TargetConfig target) =>
        (config.ConfigPath ?? config.ProjectRoot) + "\0" + target.Name;

    private static async Task<(TargetConfig Target, IAppProcesses Processes)> AcquireLockedAsync(
        string key,
        E2EConfig config,
        TargetConfig target,
        ServiceValues services,
        Action<string>? notice,
        CancellationToken cancellationToken,
        Action<string>? warning = null
    )
    {
        if (!Resolved.TryGetValue(key, out var resolved))
        {
            var app = AppPorts.AllocateTargetPorts(target.Name, target.App, config.ProjectRoot);
            resolved = (target.WithApp(target.App.WithUrl(app.Base?.Href)), app);
        }

        // An env function runs after the services start and before the app command does; its variables replace the function in the command.
        // The target sees only the services it needs: the ones that start on their own and the ones it lists in needs (upstream's pickServices).
        var targetServices = TargetServiceValues.Of(services, config.ServiceEntries, target);
        var env = await CommandEnvs
            .ResolveAsync(config, ServicesKey(config), target.Name, resolved.App, targetServices, cancellationToken)
            .ConfigureAwait(false);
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
                Pool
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

    // One started set of services, as the pool shares it; its values leave the table when the last hold stops it.
    private sealed class SharedServices(RunServices services, string key) : IAppProcesses
    {
        public bool Running => services.Running;

        public async Task StopAsync(Action<Exception> onFailure, CancellationToken force = default)
        {
            ServiceValuesByKey.TryRemove(key, out _);
            await services.StopAsync(onFailure, force).ConfigureAwait(false);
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
