// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Mobile;

/// <summary>
/// What <see cref="MobileEngine"/>'s <c>Prepare</c> and <c>Start</c> do: bind a device to every worker slot of the run, then start one worker scope
/// on a slot's <see cref="MobileResource"/>. Upstream's <c>prepare</c> (<c>mobile/src/engine.ts</c>) and <c>startWorker</c> (<c>mobile/src/worker.ts</c>).
/// .NET-only holder name: C# has no free functions.
/// </summary>
internal static class MobileWorker
{
    /// <summary>
    /// Binds a device to every worker slot the run will use (at most <see cref="EnginePrepareOptions.MaxWorkers"/>) and warms each, outside every launch
    /// budget. The result's <see cref="EnginePrepareResult{TWorkerData}.Workers"/> hold one <see cref="MobileResource"/> per bound device, and its
    /// <c>Dispose</c> closes the sessions the run kept open and releases the leases. Upstream's <c>prepare</c>.
    /// </summary>
    internal static async Task<EnginePrepareResult<MobileResource>> PrepareAsync(
        MobileRuntime runtime,
        EnginePrepareOptions options
    )
    {
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentNullException.ThrowIfNull(options);
        var env = PreparedEngines.ProcessEnvironment();

        // A token of this prepare's own: two launch() hosts of one target never read each other's bindings.
        var hostId = Guid.NewGuid().ToString("n");
        var prepared = await runtime
            .PrepareEngineAsync(
                new EnginePrepareInfo
                {
                    RunId = options.RunId,
                    TargetName = options.TargetName,
                    HostId = hostId,
                    ProjectRoot = options.ProjectRoot,
                    Slots = options.MaxWorkers,
                    Env = env,
                    App = options.App,
                    Headed = options.Headed,
                    Log = line => options.OnEvent(new EngineEvent.Notice(line)),
                    Signal = options.Signal,
                    ReservedResources = options.ReservedResources,
                    Overrides = options.Overrides,
                },
                options.Signal
            )
            .ConfigureAwait(false);
        return new EnginePrepareResult<MobileResource>
        {
            Workers = prepared.Workers is { } count
                ?
                [
                    .. Enumerable
                        .Range(0, count)
                        .Select(slot => new MobileResource
                        {
                            RunId = options.RunId,
                            TargetName = options.TargetName,
                            HostId = hostId,
                            WorkerSlot = slot,
                            Env = prepared.Env,
                        }),
                ]
                : null,
            ReservedResources = prepared.ReservedResources,
            Limit = prepared.Limit,
            Dispose = dispose =>
                runtime.FinishEngineAsync(
                    new EngineFinishInfo
                    {
                        RunId = options.RunId,
                        TargetName = options.TargetName,
                        HostId = hostId,
                        Env = env,
                        CleanupTimeout = dispose.Timeout ?? E2EDefaults.CleanupTimeout,
                        Log = line => options.OnEvent(new EngineEvent.Notice(line)),
                        Signal = dispose.Signal,
                    },
                    dispose.Signal
                ),
        };
    }

    /// <summary>
    /// Starts one worker: its own device from <see cref="EngineStartOptions{TWorkerData}.Worker"/>, or, without one, a free device the pool acquires under
    /// a run id of its own. Each <see cref="EngineWorker.Open"/> is one attempt's handle: the first drives the worker's device, a further one (upstream's
    /// <c>openAnother</c>) another free device under a session named after the worker's. Upstream's <c>startWorker</c>.
    /// </summary>
    internal static async Task<EngineWorker> StartAsync(
        MobileRuntime runtime,
        EngineStartOptions<MobileResource> options
    )
    {
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentNullException.ThrowIfNull(options);
        var data = options.Worker;
        var env = new Dictionary<string, string?>(PreparedEngines.ProcessEnvironment());
        foreach (var (name, value) in data?.Env ?? new Dictionary<string, string>())
        {
            env[name] = value;
        }

        var init = new EngineInitInfo
        {
            RunId = data?.RunId ?? Guid.NewGuid().ToString("n"),
            TargetName = data?.TargetName ?? runtime.Options.TargetName,
            HostId = data?.HostId,
            WorkerSlot = data?.WorkerSlot ?? 0,
            Env = env,
            Headed = options.Headed,
            ProjectRoot = options.ProjectRoot,
            App = options.App,
            Log = line => options.OnEvent(new EngineEvent.Notice(line)),
            GetReservedResources = options.GetReservedResources,
            Signal = options.Signal,
        };
        AttachedSession? attached = null;
        if (runtime.Pool.DrivesLocalDevices)
        {
            var owner = new SessionOwner(init.TargetName, init.HostId, init.RunId);
            if (runtime.Pool.IsPrepared(owner, env))
            {
                // Upstream's startWorker: a prepared resource on a local binding starts the local daemon; an attached or leased one starts none.
                if (
                    runtime.Pool.Binding(owner, init.WorkerSlot, env) is { Attached: false } binding
                    && DevicePool.IsLocal(binding)
                )
                {
                    await runtime.EnsureDaemonAsync(options.Signal).ConfigureAwait(false);
                }
            }
            else
            {
                // Upstream's startWorker: a worker without prepared data attaches to an open session when one is named, else starts the local daemon.
                IReadOnlyList<string> reserved = options.GetReservedResources is null
                    ? []
                    : await options.GetReservedResources(options.Signal).ConfigureAwait(false);
                attached = await MobileAttach
                    .AttachTargetAsync(
                        runtime,
                        options.Signal,
                        new AttachContext
                        {
                            ReservedDevices = runtime.Pool.Reservations(reserved),
                            TargetName = init.TargetName,
                            Env = env,
                        }
                    )
                    .ConfigureAwait(false);
                if (attached is null)
                {
                    await runtime.EnsureDaemonAsync(options.Signal).ConfigureAwait(false);
                }
                else
                {
                    init.Log(
                        $"running inside agent-device session \"{attached.Requested}\" on {attached.DeviceName}, which stays open when this worker ends"
                    );
                }
            }
        }

        var root = new MobileWorkerScope(runtime, attached: attached);
        root.Init(init);
        var worker = new Worker(runtime, root, init);
        return new EngineWorker { Open = worker.OpenAsync, Dispose = worker.DisposeAsync };
    }

    /// <summary>One started worker: its scope, and whether the first handle has taken the worker's own device.</summary>
    private sealed class Worker(MobileRuntime runtime, MobileWorkerScope root, EngineInitInfo init)
    {
        private int _primaryTaken;
        private volatile bool _disposed;

        /// <summary>Ends the worker: an open still under way stops, and none starts after. Upstream's <c>dispose</c>.</summary>
        public async Task DisposeAsync(EngineDisposeOptions dispose)
        {
            _disposed = true;
            try
            {
                await root.DisposeAsync(
                        new EngineDisposeContext
                        {
                            CleanupTimeout = dispose.Timeout ?? E2EDefaults.CleanupTimeout,
                            Signal = dispose.Signal,
                            ReuseSignal = dispose.ReuseSignal,
                        }
                    )
                    .ConfigureAwait(false);
            }
            finally
            {
                // .NET-only: a runtime that leased one device of a shared pool for its test gives it back with its worker.
                runtime.ReleaseDeviceLease();
            }
        }

        /// <summary>Opens one handle: an app on one device. Upstream's <c>launch</c> of <c>MobileWorkerScope</c>.</summary>
        public async Task<EngineSessionHandle> OpenAsync(EngineOpenOptions open)
        {
            ArgumentNullException.ThrowIfNull(open);
            var attemptId = open.AttemptId ?? Guid.NewGuid().ToString("n");

            // The worker's own device serves one handle at a time; a handle beside it is a scope of its own on another device.
            var primary = Interlocked.CompareExchange(ref _primaryTaken, 1, 0) == 0;
            var scope = primary ? root : new MobileWorkerScope(runtime, root);
            var artifacts = "";
            IReadOnlyDictionary<string, string> facts = new Dictionary<string, string>();
            var release = () =>
            {
                try
                {
                    if (artifacts.Length > 0)
                    {
                        Directory.Delete(artifacts, recursive: true);
                    }
                }
                catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
                {
                    // A scratch directory a recording still holds is the system's to clean: say so, and go on.
                    init.Log($"could not remove the scratch directory {artifacts}: {cause.GetType().Name}");
                }
                finally
                {
                    if (primary)
                    {
                        Interlocked.Exchange(ref _primaryTaken, 0);
                    }
                }
            };
            EngineSessionHandle session;
            try
            {
                artifacts = Directory.CreateTempSubdirectory("e2e-mobile-").FullName;
                if (!primary)
                {
                    scope.Init(init);
                }

                await scope
                    .StartAttemptAsync(
                        new EngineAttemptContext
                        {
                            AttemptId = attemptId,
                            ArtifactsDir = artifacts,
                            Signal = open.Signal,
                            ResolveSecret = static (_, _) =>
                                Task.FromException<string>(
                                    new EngineException(
                                        "UNSUPPORTED_CAPABILITY",
                                        "the mobile engine holds no secrets to resolve."
                                    )
                                ),
                            AppLog = static _ => { },
                            Navigation = line => open.OnEvent?.Invoke(new EngineEvent.Navigation(line)),
                            Environment = environment => facts = environment,
                            Screen =
                                open.Traced && open.OnEvent is { } onEvent
                                    ? snapshot => onEvent(new EngineEvent.Snapshot(snapshot))
                                    : null,
                            OnEvent = open.OnEvent,
                            Overrides = open.Overrides,
                        }
                    )
                    .ConfigureAwait(false);

                // A dispose that ran while this opened has ended the worker: no handle comes out of it.
                if (_disposed)
                {
                    throw new EngineException(
                        "INVALID_STATE",
                        "this mobile worker was disposed while a context opened on it",
                        retryable: false
                    );
                }

                session = MobileHandle.SessionHandle(scope, init.RunId, attemptId);
            }
            catch
            {
                try
                {
                    // A handle beside the worker's own device gives back what its start acquired before it failed.
                    if (!primary)
                    {
                        await scope
                            .DisposeAsync(
                                new EngineDisposeContext
                                {
                                    CleanupTimeout = E2EDefaults.CleanupTimeout,
                                    Signal = CancellationToken.None,
                                }
                            )
                            .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                    }
                }
                finally
                {
                    release();
                }

                throw;
            }

            var disposed = 0;
            return session with
            {
                Info = _ => Task.FromResult(facts),
                Dispose = async dispose =>
                {
                    // Once: a second dispose of an old handle must not free what a newer one holds.
                    if (Interlocked.Exchange(ref disposed, 1) == 1)
                    {
                        return;
                    }

                    try
                    {
                        await session.Dispose!(dispose).ConfigureAwait(false);
                    }
                    finally
                    {
                        try
                        {
                            // A handle beside the worker's gives back the device of its own, which no worker dispose reaches.
                            if (!primary)
                            {
                                await scope
                                    .DisposeAsync(
                                        new EngineDisposeContext
                                        {
                                            CleanupTimeout = dispose.Timeout ?? E2EDefaults.CleanupTimeout,
                                            Signal = dispose.Signal,
                                            ReuseSignal = dispose.ReuseSignal,
                                        }
                                    )
                                    .ConfigureAwait(false);
                            }
                        }
                        finally
                        {
                            release();
                        }
                    }
                },
            };
        }
    }
}
