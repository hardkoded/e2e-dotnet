// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Mobile;

/// <summary>
/// One worker's scope on a mobile target: the surface the worker's handle drives, started by its first attempt and
/// ended by its last. Upstream's <c>MobileWorkerScope</c> (<c>mobile/src/worker.ts</c>), which <c>startWorker</c>
/// returns from a worker's <c>start</c>. .NET-only differences: a handle here serves one attempt at a time (the
/// engine adapter's handle did as well). A second handle beside the first (<c>context.create()</c>, upstream's <c>openAnother</c>) is a
/// <see cref="MobileEngine.BuildHandle"/> <c>Sibling</c>: a scope with a <paramref name="parent"/> that starts its surface on another free
/// device under a session named after the parent's. The surface itself outlives the attempt on a leased device, as
/// upstream's does: ending an attempt keeps its worker booted for the next one on the slot.
/// </summary>
internal sealed class MobileWorkerScope(MobileRuntime runtime, MobileWorkerScope? parent = null)
{
    private int _slot;
    private string _target = "";
    private EngineInitInfo? _init;
    private MobileSurface? _surface;
    private RevocableHandle<MobileSurface>? _held;
    private Task? _disposal;
    private volatile bool _disposed;
    private CancellationTokenSource _closing = new();
    private readonly HashSet<Task> _pending = [];

    /// <summary>What the worker's <c>init</c> named: its target, slot, and the environment <c>prepare</c> left. Upstream's worker data of <c>startWorker</c>.</summary>
    internal void Init(EngineInitInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        _init = info;

        // .NET-only, temporary (#4431): the in-tree handle the engine bridge starts a worker on again after a dispose is one scope, so a start makes
        // it a live worker again. A v2 worker is a scope of its own.
        if (parent is null && _disposed)
        {
            lock (_pending)
            {
                _disposed = false;
                _siblings.Clear();
            }

            _closing.Dispose();
            _closing = new CancellationTokenSource();
        }
    }

    /// <summary>The surface of the attempt running on this worker, if one is.</summary>
    internal MobileSurface? Current => _surface;

    /// <summary>The surface the handle drives, or <c>ENGINE_FAILURE</c> when no attempt is running on this worker.</summary>
    internal MobileSurface Require() =>
        _surface ?? throw new EngineException("ENGINE_FAILURE", "the engine has no attempt started.");

    /// <summary>
    /// The surface of attempt <paramref name="attemptId"/>, or <c>INVALID_STATE</c> once that attempt ended or a later one took the worker's
    /// device: a handle kept past its attempt never drives the next attempt's surface. Upstream's <c>RevocableHandle.value</c>.
    /// </summary>
    internal MobileSurface RequireFor(string attemptId) =>
        _surface is { } surface && _held is { } held && held.AttemptId == attemptId
            ? surface
            : throw new EngineException("INVALID_STATE", "this mobile handle was disposed", retryable: false);

    /// <summary>
    /// The device of the attempt <paramref name="context"/> was made for, read through that attempt's handle: a context kept past its attempt, and first
    /// read after the next one started, fails with <c>INVALID_STATE</c> instead of driving the next attempt's surface. Upstream binds the members to
    /// the handle's <c>RevocableHandle</c> when the handle is made (<c>extend</c>); the members here are built on first read, so the context names its attempt.
    /// </summary>
    internal Device DeviceOf(EngineFixtureContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        MobileSurface surface;
        if (context.AttemptId is null)
        {
            // A bare fixture names no attempt: the live one's surface.
            surface = Require();
        }
        else if (_held is { } held && held.AttemptId == context.AttemptId)
        {
            surface = held.Value;
        }
        else
        {
            throw new EngineException("INVALID_STATE", "this mobile handle was disposed", retryable: false);
        }

        surface.SetFixtureContext(context);
        return surface.Device;
    }

    /// <summary>Hands the attempt's surface to a handle that revokes it once the attempt ends, and that closes the surface once.</summary>
    private void Bind(MobileSurface surface, string attemptId)
    {
        _surface = surface;
        _held = surface.Held = new RevocableHandle<MobileSurface>(
            surface,
            () => surface.DisposeAsync().AsTask(),
            "mobile handle",
            attemptId
        );
    }

    /// <summary>Starts the attempt's surface on this worker's slot: its device from <c>prepare</c>, or the first free one.</summary>
    internal async Task StartAttemptAsync(EngineAttemptContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var device = runtime.Pool.LaunchDevice(context.Overrides);
        if (_surface is not null || _disposal is not null)
        {
            throw new EngineException(
                "ENGINE_FAILURE",
                "the previous attempt of this engine has not ended; it cannot start another."
            );
        }

        // Before the worker's device is taken or another acquired: a cancelled open leaves both free.
        if (context.Signal.IsCancellationRequested)
        {
            throw new EngineException("CANCELLED", "opening the mobile handle was cancelled", retryable: false);
        }

        _target = _init?.TargetName ?? runtime.Options.TargetName;
        if (parent is null)
        {
            // Upstream applies its disposal check and closing signal to every open: one under way when the worker is disposed stops, and
            // one after it never starts.
            if (_disposed)
            {
                throw DisposedWorker();
            }

            _slot = _init?.WorkerSlot ?? 0;
            using var starting = CancellationTokenSource.CreateLinkedTokenSource(context.Signal, _closing.Token);
            var start = StartPrimaryAsync(context, device, starting.Token);
            if (!Track(start))
            {
                await start.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                throw DisposedWorker();
            }

            try
            {
                await start.ConfigureAwait(false);
            }
            catch (Exception) when (_disposed)
            {
                throw DisposedWorker();
            }

            return;
        }

        // Upstream's `open`: a context beside the worker's is stopped, and waited for, when the worker is disposed.
        if (parent._disposed)
        {
            throw DisposedWorker();
        }

        using var opening = CancellationTokenSource.CreateLinkedTokenSource(context.Signal, parent._closing.Token);
        var open = OpenAnotherAsync(context, device, opening.Token);
        if (!parent.Track(open))
        {
            // Disposed between the check above and here: the open stops on the closing token, and nothing waits for it.
            await open.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            throw DisposedWorker();
        }

        try
        {
            await open.ConfigureAwait(false);
        }
        catch (Exception) when (parent._disposed)
        {
            throw DisposedWorker();
        }
    }

    /// <summary>
    /// The device ids another worker or target reserved, as the worker's start reads them. Upstream's <c>getReservedResources</c> called with the
    /// start's signal and normalized through <see cref="DevicePool.Reservations"/>; empty when the host passes no reader.
    /// </summary>
    private async Task<IReadOnlySet<string>> ReservedDevicesAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<string> ids = _init?.GetReservedResources is { } read
            ? await read(cancellationToken).ConfigureAwait(false)
            : [];
        return runtime.Pool.Reservations(ids);
    }

    /// <summary>
    /// A worker without <c>prepare</c>'s data: the first free device the pool may drive, under the first slot's session of a run id of
    /// its own. Null for a prepared worker, which drives the device <c>prepare</c> bound. Upstream's <c>startUnprepared</c>.
    /// </summary>
    private async Task<(SlotBinding Binding, string Session)?> UnpreparedAsync(
        EngineAttemptContext context,
        string? device
    )
    {
        var env = _init?.Env ?? new Dictionary<string, string?>();
        var owner = new SessionOwner(_target, _init?.HostId, null);
        if (runtime.Pool.IsPrepared(new SessionOwner(_target, _init?.HostId, _init?.RunId), env))
        {
            return null;
        }

        // An open session the target attaches to is the user's: this worker drives it in place of a device of its own.
        if (runtime.Pool.DrivesLocalDevices)
        {
            var attached = await MobileAttach
                .AttachTargetAsync(
                    runtime,
                    context.Signal,
                    new AttachContext
                    {
                        ReservedDevices = await ReservedDevicesAsync(context.Signal).ConfigureAwait(false),
                        TargetName = _target,
                        Env = env,
                    }
                )
                .ConfigureAwait(false);
            if (attached is not null)
            {
                (_init?.Log ?? (static _ => { }))(
                    $"running inside agent-device session \"{attached.Requested}\" on {attached.DeviceName}, which stays open when this worker ends"
                );
                return (MobileAttach.AttachedBinding(attached), attached.Address);
            }
        }

        var session = runtime.Pool.Session(owner, 0);
        IReadOnlySet<string> skip = runtime.Pool.DrivesLocalDevices
            ? await ReservedDevicesAsync(context.Signal).ConfigureAwait(false)
            : new HashSet<string>(StringComparer.Ordinal);
        var binding = await runtime
            .Pool.AcquireAsync(
                owner,
                env,
                session,
                skip,
                new AcquireOptions { Primary = true, Device = device },
                _init?.Log ?? (static _ => { }),
                context.Signal
            )
            .ConfigureAwait(false);
        var attach = runtime.Pool.DrivesLocalDevices
            ? "; to drive a device a session you opened holds, run inside it with `AGENT_DEVICE_SESSION=<name>`"
            : "";
        return binding is null
            ? throw new EngineException(
                "ENGINE_FAILURE",
                $"no free {runtime.Options.Platform.WireName()} device for this worker: every device the target may drive is held by another session, or a device provider leases only when the run prepares the target{attach}",
                retryable: false
            )
            : (binding, session);
    }

    private async Task StartPrimaryAsync(
        EngineAttemptContext context,
        string? device,
        CancellationToken cancellationToken
    )
    {
        var surface = await StartSurfaceAsync(
                context,
                await UnpreparedAsync(context, device).ConfigureAwait(false),
                cancellationToken
            )
            .ConfigureAwait(false);
        if (_disposed)
        {
            // A dispose that ran while this opened ends the worker's device: nothing to hand out.
            try
            {
                await surface.DisposeAsync().ConfigureAwait(false);
            }
            finally
            {
#pragma warning disable CA2219
                throw DisposedWorker();
#pragma warning restore CA2219
            }
        }

        Bind(surface, context.AttemptId);
    }

    private readonly List<MobileWorkerScope> _siblings = [];

    // A scope beside the worker's has no slot, and so no device, until its open has taken a slot of its own: before that its slot is the default, which is the worker's.
    private bool _ownsSlot;

    /// <summary>Remembers a scope opened beside this worker's, so this worker's dispose ends its device too.</summary>
    private void Adopt(MobileWorkerScope sibling)
    {
        lock (_pending)
        {
            _siblings.Add(sibling);
        }
    }

    private bool Track(Task open)
    {
        lock (_pending)
        {
            if (_disposed)
            {
                return false;
            }

            _pending.Add(open);
        }

        _ = open.ContinueWith(
            finished =>
            {
                lock (_pending)
                {
                    _pending.Remove(finished);
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
        return true;
    }

    private static EngineException DisposedWorker() =>
        new("INVALID_STATE", "this mobile worker was disposed while a context opened on it", retryable: false);

    private async Task OpenAnotherAsync(
        EngineAttemptContext context,
        string? device,
        CancellationToken cancellationToken
    )
    {
        try
        {
            // A device another agent-device session claimed meanwhile refuses the boot: it is skipped and the next one tried,
            // so each refusal takes a device out of the running and the loop ends. Upstream's `startOnFreeDevice`.
            var refused = new HashSet<string>(StringComparer.Ordinal);
            MobileSurface surface;
            while (true)
            {
                var another = await parent!
                    .AcquireAnotherAsync(this, refused, device, cancellationToken)
                    .ConfigureAwait(false);
                _slot = runtime.NextContextSlot();
                _ownsSlot = true;
                // From here the slot is this scope's own: the worker's dispose may take the device that boots on it.
                parent!.Adopt(this);
                try
                {
                    surface = await StartSurfaceAsync(context, another, cancellationToken).ConfigureAwait(false);
                    break;
                }
                catch (Exception cause)
                    when (DeviceErrors.DeviceHolder(cause) is { } holder
                        && DeviceBindings.DeviceKey(another.Binding) is { } refusedDevice
                        && refused.Add(refusedDevice)
                    )
                {
                    _init?.Log(
                        $"{refusedDevice} is held by agent-device session \"{holder}\"; trying the next free device"
                    );
                }
            }

            if (parent._disposed)
            {
                // A dispose that ran while this opened ends the device: nothing to hand out.
                try
                {
                    await surface.DisposeAsync().ConfigureAwait(false);
                }
                finally
                {
                    // Whatever the surface's own disposal says, the open stopped because the worker did.
#pragma warning disable CA2219
                    throw DisposedWorker();
#pragma warning restore CA2219
                }
            }

            Bind(surface, context.AttemptId);
        }
        finally
        {
            // From here the surface's own devices keep the next open off them.
            runtime.ReleaseReservations(_reserved);
            _reserved.Clear();
        }
    }

    private readonly List<string> _reserved = [];

    /// <summary>
    /// The device and session another context drives: a free device the pool may drive, under a session of its own named after this worker's
    /// (<see cref="DevicePool.ContextSessionFor"/>). <c>UNSUPPORTED_CAPABILITY</c> when there is none: a leased pool, or every device held.
    /// Upstream's <c>openAnother</c>.
    /// </summary>
    private async Task<(SlotBinding Binding, string Session)> AcquireAnotherAsync(
        MobileWorkerScope other,
        IReadOnlySet<string> refused,
        string? device,
        CancellationToken cancellationToken
    )
    {
        var surface = _surface ?? throw new EngineException("ENGINE_FAILURE", "the engine has no attempt started.");
        var env = _init?.Env ?? new Dictionary<string, string?>();
        var owner = new SessionOwner(_target, _init?.HostId, _init?.RunId);
        var skip = runtime.DrivenDevices();
        if (runtime.Pool.DrivesLocalDevices)
        {
            skip.UnionWith(await ReservedDevicesAsync(cancellationToken).ConfigureAwait(false));
        }

        skip.UnionWith(refused);
        var session = runtime.Pool.ContextSessionFor(surface.SessionName);
        var binding = await runtime
            .Pool.AcquireAsync(
                owner,
                env,
                session,
                skip,
                new AcquireOptions
                {
                    Device = device,
                    Reserve = deviceName => runtime.Reserve(deviceName, skip, other._reserved),
                },
                _init?.Log ?? (static _ => { }),
                cancellationToken
            )
            .ConfigureAwait(false);
        if (binding is null && device is not null)
        {
            throw new EngineException(
                "UNSUPPORTED_CAPABILITY",
                $"device {device} is already in use or reserved for another worker",
                retryable: false
            );
        }

        return binding is null
            ? throw new EngineException(
                "UNSUPPORTED_CAPABILITY",
                $"another context needs another {runtime.Options.Platform.WireName()} device, and none the target may drive is free: boot another simulator or emulator, or list one more in the target's `device` option",
                retryable: false
            )
            : (binding, session);
    }

    private async Task<MobileSurface> StartSurfaceAsync(
        EngineAttemptContext context,
        (SlotBinding Binding, string Session)? another,
        CancellationToken cancellationToken
    )
    {
        return await runtime
            .StartSurfaceAsync(
                new MobileStartInfo
                {
                    Another = another,
                    RunId = _init?.RunId ?? "",
                    TargetName = _init?.TargetName ?? runtime.Options.TargetName,
                    WorkerSlot = _slot,
                    HostId = _init?.HostId,
                    AttemptId = context.AttemptId,
                    ProjectRoot = _init?.ProjectRoot ?? Directory.GetCurrentDirectory(),
                    Env = _init?.Env ?? new Dictionary<string, string?>(),
                    Overrides = context.Overrides,
                    ReadReservedDevices = _init?.GetReservedResources is null ? null : ReservedDevicesAsync,
                    Log = _init?.Log ?? (static _ => { }),
                    ArtifactsDir = context.ArtifactsDir,
                    // A screen the engine reports for the trace is display-only: its refs are never kept, so none can be acted on.
                    Screen = context.Screen is { } screen
                        ? observation => screen(EngineHandleAdapter.ToSnapshot(observation, node => node.Ref.Id))
                        : null,
                    Environment = context.Environment,
                    OnTiming = context.OnTiming,
                },
                cancellationToken
            )
            .ConfigureAwait(false);
    }

    /// <summary>Settles the attempt. A device session reports no failure that landed off a step's path, so there is nothing to rethrow.</summary>
    internal Task SettleAttemptAsync(EngineCleanupContext context) => Task.CompletedTask;

    /// <summary>
    /// Ends the attempt within the cleanup budget. The disposal is bounded by the budget the host hands over; when it
    /// runs past it the surface stays owned until it finishes, so a restart cannot reuse this worker under a disposal
    /// still running.
    /// </summary>
    internal async Task EndAttemptAsync(EngineCleanupContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var surface = _surface;
        if (surface is null)
        {
            return;
        }

        surface.EndBudget = (context.Timeout, context.Signal);
        _disposal ??= (_held ?? throw new InvalidOperationException()).DisposeAsync();
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(context.Signal);
        // The attempt's own end runs under the budget; this wait only abandons one that ignores it, shortly after.
        var finished = await Task.WhenAny(
                _disposal,
                Task.Delay(context.Timeout + TimeSpan.FromMilliseconds(500), budget.Token)
            )
            .ConfigureAwait(false);
        budget.Cancel();
        if (finished != _disposal)
        {
            // The surface stays owned until its end finishes; once it does, the worker is free for the next attempt.
            var abandoned = _disposal;
            _ = abandoned.ContinueWith(
                _ =>
                {
                    if (ReferenceEquals(_disposal, abandoned))
                    {
                        _disposal = null;
                        _surface = null;
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default
            );
            throw new EngineException(
                "CLEANUP_TIMEOUT",
                $"the engine session did not end within {context.Timeout.TotalMilliseconds:0} ms."
            );
        }

        var disposal = _disposal;
        _disposal = null;
        _surface = null;
        await disposal.ConfigureAwait(false);
    }

    /// <summary>Disposes this worker: its surface is given back and every worker the runtime keeps is disposed, with the reuse permission the context carries.</summary>
    internal async Task DisposeAsync(EngineDisposeContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var running = _surface;
        _surface = null;
        _disposal = null;
        if (parent is null)
        {
            lock (_pending)
            {
                _disposed = true;
            }

            await _closing.CancelAsync().ConfigureAwait(false);
            Task[] pending;
            lock (_pending)
            {
                pending = [.. _pending];
            }

            // An open under way is stopped and waited for, within the dispose's budget, so no boot outlives the worker.
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(context.Signal);
            budget.CancelAfter(context.CleanupTimeout);
            try
            {
                // Each open reports its own failure to its caller; only whether it settled matters here.
                await Task.WhenAll(
                        pending.Select(open =>
                            open.ContinueWith(
                                static _ => { },
                                CancellationToken.None,
                                TaskContinuationOptions.ExecuteSynchronously,
                                TaskScheduler.Default
                            )
                        )
                    )
                    .WaitAsync(budget.Token)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!context.Signal.IsCancellationRequested)
            {
                _init?.Log("a context still opening did not stop within the dispose budget");
            }

            // Only this worker's own devices: its own, and each one a context beside it still holds. Another worker of the runtime keeps its.
            MobileWorkerScope[] scopes;
            lock (_pending)
            {
                scopes = [this, .. _siblings];
            }

            await Task.WhenAll(
                    scopes.Select(scope => scope.DisposeOwnDeviceAsync(context, scope == this ? running : null))
                )
                .ConfigureAwait(false);
            return;
        }

        // A context beside a worker's disposes its own device alone: the worker's, and the runtime's others, stay.
        await DisposeOwnDeviceAsync(context, running).ConfigureAwait(false);
    }

    /// <summary>Gives back the device of this scope's slot, with the reuse permission the context carries.</summary>
    private async Task DisposeOwnDeviceAsync(EngineDisposeContext context, MobileSurface? running)
    {
        if (parent is not null && !_ownsSlot)
        {
            return;
        }

        // An attempt still running on it ends with the device: its slot is free for the next worker on it.
        running ??= _surface;
        var hostId = running?.Slot.HostId ?? _init?.HostId;
        if (running is not null && runtime.Unregister(running))
        {
            runtime.ReleaseSlot(running.Slot.Target, running.Slot.HostId, running.Slot.Slot);
        }

        if (runtime.TakeWorker(_target, hostId, _slot) is { } worker)
        {
            CancellationToken? reuse = context.ReuseSignal is { IsCancellationRequested: false } live ? live : null;
            await MobileSurface
                .DisposeWorkerAsync(
                    runtime,
                    (_target, hostId, _slot),
                    worker,
                    context.CleanupTimeout,
                    reuse,
                    context.Signal
                )
                .ConfigureAwait(false);
        }
    }
}
