// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.State;

namespace E2E.MobileExperimental;

/// <summary>
/// What a worker shares between its attempts: the options, the app, the device pool, the surface settings and the state command
/// runner. Upstream's <c>MobileRuntime</c> (<c>worker.ts</c>).
/// </summary>
internal sealed record MobileRuntime
{
    public required MobileOptions Options { get; init; }

    public required NamedMobileApp App { get; init; }

    public required DevicePool Pool { get; init; }

    public required SurfaceSettings Settings { get; init; }

    public IStateCommandRunner? StateRunner { get; init; }

    /// <summary>.NET-only: stands in for upstream's <c>createLocalStorageBackend</c>, which its tests replace with a module mock.</summary>
    public Func<IStorageBackend>? CreateLocalStorageBackend { get; init; }

    /// <summary>The running surfaces the device tools pick from. Upstream's <c>open</c> set.</summary>
    public HashSet<NativeMobileSurface> Open { get; } = [];

    /// <summary>.NET-only: a copy of <see cref="Open"/> taken under its lock, as workers that share an engine run in parallel.</summary>
    public IReadOnlyList<NativeMobileSurface> OpenSurfaces()
    {
        lock (Open)
        {
            return [.. Open];
        }
    }

    /// <summary>.NET-only: <c>open.add</c> under the lock.</summary>
    public void AddOpen(NativeMobileSurface surface)
    {
        lock (Open)
        {
            Open.Add(surface);
        }
    }

    /// <summary>.NET-only: <c>open.delete</c> under the lock.</summary>
    public void RemoveOpen(NativeMobileSurface surface)
    {
        lock (Open)
        {
            Open.Remove(surface);
        }
    }

    /// <summary>.NET-only: the clock the surface's waits and cleanup budgets read, so a test can drive them.</summary>
    public TimeProvider? Time { get; init; }
}

/// <summary>Upstream's <c>worker.ts</c>. .NET-only holder name: C# has no free functions.</summary>
internal static class Worker
{
    /// <summary>Upstream's <c>CLEANUP_MS</c>.</summary>
    private const double CleanupMs = 10_000;

    private static readonly ConditionalWeakTable<EngineWorker, MobileWorkerScope> Scopes = new();

    /// <summary>.NET-only: the scope an <see cref="EngineWorker"/> started, for the engine tests.</summary>
    internal static MobileWorkerScope? ScopeOf(EngineWorker worker)
    {
        ArgumentNullException.ThrowIfNull(worker);
        return Scopes.TryGetValue(worker, out var scope) ? scope : null;
    }

    private static EngineWorker ToWorker(MobileWorkerScope scope)
    {
        var worker = new EngineWorker { Open = scope.Open, Dispose = scope.Dispose };
        Scopes.AddOrUpdate(worker, scope);
        return worker;
    }

    internal static async Task<EngineWorker> StartWorker(
        MobileRuntime runtime,
        EngineStartOptions<MobileResource> options
    )
    {
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentNullException.ThrowIfNull(options);
        var projectRoot = options.ProjectRoot ?? Directory.GetCurrentDirectory();
        var settings = new WorkerSettings(projectRoot, options.GetReservedResources);
        var signal = options.Signal;
        Action<string> notice = message => options.OnEvent(new EngineEvent.Notice(message));
        MobileWorkerScope scope = options.Worker is null
            ? await StartUnprepared(runtime, settings, signal, notice).ConfigureAwait(false)
            : new MobileWorkerScope(
                runtime,
                await StartSurface(runtime, projectRoot, options.Worker, signal).ConfigureAwait(false),
                new WorkerOwn(options.Worker.Session, options.Worker.ReceiptDir),
                settings,
                notice,
                null
            );
        return ToWorker(scope);
    }

    internal static async Task<NativeMobileSurface> StartSurface(
        MobileRuntime runtime,
        string projectRoot,
        MobileResource resource,
        CancellationToken signal
    )
    {
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentNullException.ThrowIfNull(resource);
        var surface = new NativeMobileSurface(
            runtime.Pool.Access,
            runtime.Settings,
            runtime.StateRunner,
            runtime.Time,
            runtime.CreateLocalStorageBackend
        );
        try
        {
            await surface.Start(runtime.App, projectRoot, resource, signal).ConfigureAwait(false);
            return surface;
        }
        catch
        {
            await DisposeWithCleanup(surface, runtime.Time).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            throw;
        }
    }

    internal static async Task<MobileWorkerScope> StartUnprepared(
        MobileRuntime runtime,
        WorkerSettings settings,
        CancellationToken signal,
        Action<string> notice
    )
    {
        var own = new WorkerOwn(
            runtime.Pool.SessionFor(Guid.NewGuid().ToString(), 0, "unprepared"),
            MobileStateLifecycle.ReceiptDirectory()
        );
        var started = await StartOnFreeDevice(
                runtime,
                new FreeDeviceStart
                {
                    ProjectRoot = settings.ProjectRoot,
                    GetReservedResources = settings.GetReservedResources,
                    Session = own.Session,
                    ReceiptDir = own.ReceiptDir,
                    Primary = true,
                },
                new HashSet<string>(StringComparer.Ordinal),
                signal,
                notice
            )
            .ConfigureAwait(false);
        if (started is null)
        {
            throw new EngineException(
                "ENGINE_FAILURE",
                $"no free {StateCodec.WireName(runtime.Options.Platform)} device for this worker: every device the target may drive is held by another session",
                retryable: false
            );
        }

        return new MobileWorkerScope(runtime, started.Surface, own, settings, notice, () =>
        {
            MobileStateLifecycle.PruneDirtySlotLedger(own.ReceiptDir!);
            started.Release();
        });
    }

    internal static async Task<HeldSurfaceStart?> StartOnFreeDevice(
        MobileRuntime runtime,
        FreeDeviceStart start,
        IReadOnlySet<string> driven,
        CancellationToken signal,
        Action<string> notice
    )
    {
        var skip = new HashSet<string>(driven, StringComparer.Ordinal);
        if (start.GetReservedResources is { } reserved)
        {
            skip.UnionWith(runtime.Pool.Reservations(await reserved(signal).ConfigureAwait(false)));
        }

        var held = await runtime
            .Pool.AcquireAsync(
                new AcquireOptions
                {
                    Skip = skip,
                    Signal = signal,
                    Log = notice,
                    Primary = start.Primary,
                    Device = start.Device,
                }
            )
            .ConfigureAwait(false);
        if (held is null)
        {
            return null;
        }

        var release = held.Release;
        try
        {
            var surface = await StartSurface(
                    runtime,
                    start.ProjectRoot,
                    new MobileResource(held.Binding, start.Session, start.ReceiptDir),
                    signal
                )
                .ConfigureAwait(false);
            return new HeldSurfaceStart(surface, release);
        }
        catch
        {
            release();
            throw;
        }
    }

    private static async Task DisposeWithCleanup(NativeMobileSurface surface, TimeProvider? time)
    {
        using var timeout = new CancellationTokenSource(
            TimeSpan.FromMilliseconds(CleanupMs),
            time ?? TimeProvider.System
        );
        await surface
            .Dispose(
                new EngineDisposeOptions { Signal = timeout.Token, Timeout = TimeSpan.FromMilliseconds(CleanupMs) }
            )
            .ConfigureAwait(false);
    }

    internal sealed record WorkerSettings(
        string ProjectRoot,
        Func<CancellationToken, Task<IReadOnlyList<string>>>? GetReservedResources
    );

    internal sealed record WorkerOwn(string Session, string? ReceiptDir);

    internal sealed record FreeDeviceStart
    {
        public required string ProjectRoot { get; init; }

        public Func<CancellationToken, Task<IReadOnlyList<string>>>? GetReservedResources { get; init; }

        public required string Session { get; init; }

        public string? ReceiptDir { get; init; }

        public bool Primary { get; init; }

        public string? Device { get; init; }
    }

    internal sealed record HeldSurfaceStart(NativeMobileSurface Surface, Action Release);

    internal sealed record DrivenDevice(string Id, string Name, bool Booted = true);

    /// <summary>
    /// One worker's scope on a mobile target: the surfaces it opened, the devices it drives and the cleanup when the worker ends.
    /// Upstream's <c>MobileWorkerScope</c>.
    /// </summary>
    internal sealed class MobileWorkerScope(
        MobileRuntime runtime,
        NativeMobileSurface primary,
        WorkerOwn own,
        WorkerSettings settings,
        Action<string> notice,
        Action? releaseWorker
    )
    {
        private readonly Lock _gate = new();
        private readonly HashSet<Task> _pending = [];
        private readonly Dictionary<Task, DrivenDevice[]> _releasing = [];
        private readonly CancellationTokenSource _closing = new();
        private readonly List<HeldSurfaceStart> _extra = [];
        private readonly TimeProvider _time = runtime.Time ?? TimeProvider.System;
        private bool _primaryTaken;
        private volatile bool _disposed;

        /// <summary>The worker's own surface, the one its first attempt opens on. Upstream's <c>primary</c>.</summary>
        public NativeMobileSurface Primary => primary;

        private IReadOnlyList<DrivenDevice> DevicesOf(NativeMobileSurface surface) =>
            [.. surface.Drives.Select(id => new DrivenDevice(id, surface.BoundDevice.DeviceName))];

        private static PoolDevice AsPoolDevice(DrivenDevice device) => new(device.Id, device.Name, device.Booted);

        private bool IsWanted(string? device, IReadOnlyList<DrivenDevice> driven) =>
            device is null || Pool.FindDevice(device, [.. driven.Select(AsPoolDevice)]) is not null;

        public Task<EngineSessionHandle> Open(EngineOpenOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            var device = runtime.Pool.LaunchDevice(options.Overrides);
            if (_disposed)
            {
                throw DisposedWorker();
            }

            if (options.Signal.IsCancellationRequested)
            {
                throw new EngineException("CANCELLED", "opening the mobile handle was cancelled", retryable: false);
            }

            var linked = CancellationTokenSource.CreateLinkedTokenSource(options.Signal, _closing.Token);
            var opening = options with { Signal = linked.Token };
            var openingTask = OpenCoreAsync(opening, device, linked);
            lock (_gate)
            {
                _pending.Add(openingTask);
            }

            _ = openingTask.ContinueWith(
                settled =>
                {
                    lock (_gate)
                    {
                        _pending.Remove(settled);
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
            return openingTask;
        }

        private async Task<EngineSessionHandle> OpenCoreAsync(
            EngineOpenOptions options,
            string? device,
            CancellationTokenSource linked
        )
        {
            try
            {
                try
                {
                    return await OpenOnAsync(options, device).ConfigureAwait(false);
                }
                catch (Exception) when (_disposed)
                {
                    throw DisposedWorker();
                }
            }
            finally
            {
                linked.Dispose();
            }
        }

        private async Task<EngineSessionHandle> OpenOnAsync(EngineOpenOptions options, string? device)
        {
            bool PrimaryIsFree() => !_primaryTaken && IsWanted(device, DevicesOf(primary));

            List<Task> Leaving()
            {
                lock (_gate)
                {
                    return [.. _releasing.Where(pair => IsWanted(device, pair.Value)).Select(pair => pair.Key)];
                }
            }

            for (var works = Leaving(); !PrimaryIsFree() && works.Count > 0; works = Leaving())
            {
                await Timing
                    .RaceAbortAsync(
                        () => Task.WhenAll(works).ContinueWith(_ => { }, TaskScheduler.Default),
                        options.Signal,
                        "waiting for a context to let go of its device"
                    )
                    .ConfigureAwait(false);
                if (_disposed)
                {
                    throw DisposedWorker();
                }
            }

            return PrimaryIsFree()
                ? await OpenPrimaryAsync(options).ConfigureAwait(false)
                : await OpenAnotherAsync(options, device).ConfigureAwait(false);
        }

        private Task ReleaseSurface(NativeMobileSurface surface, Func<Task> close)
        {
            var driven = DevicesOf(surface).ToArray();
            var work = close();
            lock (_gate)
            {
                _releasing[work] = driven;
            }

            _ = work.ContinueWith(
                settled =>
                {
                    lock (_gate)
                    {
                        _releasing.Remove(settled);
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
            return work;
        }

        private async Task<EngineSessionHandle> OpenPrimaryAsync(EngineOpenOptions options)
        {
            _primaryTaken = true;
            try
            {
                await primary.Open(options).ConfigureAwait(false);
                if (_disposed)
                {
                    using var cleanup = new CancellationTokenSource(TimeSpan.FromMilliseconds(CleanupMs), _time);
                    await primary
                        .Dispose(
                            new EngineDisposeOptions
                            {
                                Signal = cleanup.Token,
                                Timeout = TimeSpan.FromMilliseconds(CleanupMs),
                            }
                        )
                        .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                    throw DisposedWorker();
                }
            }
            catch
            {
                _primaryTaken = false;
                throw;
            }

            runtime.AddOpen(primary);
            var held = new HeldSurface(primary, closeOptions => ReleaseSurface(primary, async () =>
                    {
                        runtime.RemoveOpen(primary);
                        try
                        {
                            await primary.Close(closeOptions).ConfigureAwait(false);
                        }
                        finally
                        {
                            _primaryTaken = false;
                        }
                    }), options.AttemptId);
            return Handle.SessionHandle(held);
        }

        private HashSet<string> Driven()
        {
            var drives = new List<string>(primary.Drives);
            lock (_gate)
            {
                foreach (var held in _extra)
                {
                    drives.AddRange(held.Surface.Drives);
                }
            }

            return runtime.Pool.Reservations(drives).ToHashSet(StringComparer.Ordinal);
        }

        private async Task<EngineSessionHandle> OpenAnotherAsync(EngineOpenOptions options, string? device)
        {
            var start = new FreeDeviceStart
            {
                ProjectRoot = settings.ProjectRoot,
                GetReservedResources = settings.GetReservedResources,
                Session = runtime.Pool.ContextSessionFor(own.Session),
                ReceiptDir = own.ReceiptDir,
                Primary = false,
                Device = device,
            };
            var onEvent = options.OnEvent;
            Action<string> route = onEvent is not null ? message => onEvent(new EngineEvent.Notice(message)) : notice;
            var started = await StartOnFreeDevice(runtime, start, Driven(), options.Signal, route)
                .ConfigureAwait(false);
            if (started is null)
            {
                var platform = StateCodec.WireName(runtime.Options.Platform);
                if (device is not null)
                {
                    throw new EngineException(
                        "UNSUPPORTED_CAPABILITY",
                        $"device {device} is already in use or reserved for another worker",
                        retryable: false
                    );
                }

                throw new EngineException(
                    "UNSUPPORTED_CAPABILITY",
                    $"another context needs another {platform} device, and none the target may drive is free: boot another simulator or emulator, or list one more in the target's `device` option",
                    retryable: false
                );
            }

            var surface = started.Surface;
            try
            {
                await surface.Open(options).ConfigureAwait(false);
                if (_disposed)
                {
                    throw DisposedWorker();
                }
            }
            catch
            {
                await DisposeHeldWithCleanup(started, options).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                throw;
            }

            lock (_gate)
            {
                _extra.Add(started);
            }

            runtime.AddOpen(surface);
            var held = new HeldSurface(surface, closeOptions => ReleaseSurface(surface, async () =>
                    {
                        runtime.RemoveOpen(surface);
                        lock (_gate)
                        {
                            _extra.Remove(started);
                        }

                        try
                        {
                            await surface.Close(closeOptions).ConfigureAwait(false);
                        }
                        finally
                        {
                            await DisposeHeld(started, closeOptions).ConfigureAwait(false);
                        }
                    }), options.AttemptId);
            return Handle.SessionHandle(held);
        }

        private Task DisposeHeldWithCleanup(HeldSurfaceStart held, EngineOpenOptions options)
        {
            _ = options;
            using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(CleanupMs), _time);
            return DisposeHeld(
                held,
                new EngineDisposeOptions { Signal = timeout.Token, Timeout = TimeSpan.FromMilliseconds(CleanupMs) }
            );
        }

        private static async Task DisposeHeld(HeldSurfaceStart held, EngineDisposeOptions options)
        {
            try
            {
                await held.Surface.Dispose(options).ConfigureAwait(false);
            }
            finally
            {
                held.Release();
            }
        }

        [SlopwatchSuppress("SW003", "As upstream: an abandoned wait is not the dispose failure")]
        public async Task Dispose(EngineDisposeOptions options)
        {
            ArgumentNullException.ThrowIfNull(options);
            _disposed = true;
            _closing.Cancel();
            List<HeldSurfaceStart> extra;
            lock (_gate)
            {
                extra = [.. _extra];
                _extra.Clear();
            }

            foreach (var held in new[] { primary }.Concat(extra.Select(item => item.Surface)))
            {
                runtime.RemoveOpen(held);
            }

            using var budget = new CleanupBudget(options.Signal, options.Timeout, _time);
            Task[] pending;
            Task[] releasing;
            lock (_gate)
            {
                pending = [.. _pending];
                releasing = [.. _releasing.Keys];
            }

            async Task<Exception?> Attempt(Func<Task> work)
            {
                try
                {
                    await work().ConfigureAwait(false);
                    return null;
                }
                catch (Exception cause)
                {
                    return cause;
                }
            }

            var waiting = Attempt(async () =>
            {
                try
                {
                    await Timing
                        .RaceAbortAsync(
                            () =>
                                Task.WhenAll([.. pending, .. releasing]).ContinueWith(_ => { }, TaskScheduler.Default),
                            budget.Token,
                            "stopping the opens and closes under way"
                        )
                        .ConfigureAwait(false);
                }
#pragma warning disable CA1031 // As upstream: an abandoned wait is not the dispose's failure.
                catch (Exception) { }
#pragma warning restore CA1031
            });
            var primaryDispose = Attempt(() => primary.Dispose(options));
            var extraDispose = extra
                .Select(held =>
                {
                    var heldOptions = new EngineDisposeOptions { Signal = options.Signal, Timeout = options.Timeout };
                    return Attempt(() => DisposeHeld(held, heldOptions));
                })
                .ToArray();
            Task<Exception?>[] disposals = [waiting, primaryDispose, .. extraDispose];
            var results = await Task.WhenAll(disposals).ConfigureAwait(false);

            if (releaseWorker is not null)
            {
                primary.WhenSettled(releaseWorker);
            }

            if (results.FirstOrDefault(failure => failure is not null) is { } failed)
            {
                throw failed;
            }
        }

        private static EngineException DisposedWorker() =>
            new("INVALID_STATE", "this mobile worker was disposed while a context opened on it", retryable: false);

        private sealed class CleanupBudget : IDisposable
        {
            private readonly CancellationTokenSource? _timeout;
            private readonly CancellationTokenSource _linked;

            public CleanupBudget(CancellationToken signal, TimeSpan? timeout, TimeProvider time)
            {
                _timeout = timeout is { } span ? new CancellationTokenSource(span, time) : null;
                _linked = _timeout is null
                    ? CancellationTokenSource.CreateLinkedTokenSource(signal)
                    : CancellationTokenSource.CreateLinkedTokenSource(signal, _timeout.Token);
            }

            public CancellationToken Token => _linked.Token;

            public void Dispose()
            {
                _linked.Dispose();
                _timeout?.Dispose();
            }
        }
    }
}
