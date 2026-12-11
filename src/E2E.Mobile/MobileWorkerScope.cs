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
/// <see cref="MobileEngine.BuildEngine"/> <c>Sibling</c>: a scope with a <paramref name="parent"/> that starts its surface on another free
/// device under a session named after the parent's. The surface itself outlives the attempt on a leased device, as
/// upstream's does: ending an attempt keeps its worker booted for the next one on the slot.
/// </summary>
internal sealed class MobileWorkerScope(MobileRuntime runtime, MobileWorkerScope? parent = null)
{
    private int _slot;
    private string _target = "";
    private EngineInitInfo? _init;
    private MobileSurface? _surface;
    private Task? _disposal;

    /// <summary>What the worker's <c>init</c> named: its target, slot, and the environment <c>prepare</c> left. Upstream's worker data of <c>startWorker</c>.</summary>
    internal void Init(EngineInitInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        _init = info;
    }

    /// <summary>The surface the handle drives, or <c>ENGINE_FAILURE</c> when no attempt is running on this worker.</summary>
    internal MobileSurface Require() =>
        _surface ?? throw new EngineException("ENGINE_FAILURE", "the engine has no attempt started.");

    /// <summary>Starts the attempt's surface on this worker's slot: its device from <c>prepare</c>, or the first free one.</summary>
    internal async Task StartAttemptAsync(EngineAttemptContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (_surface is not null || _disposal is not null)
        {
            throw new EngineException(
                "ENGINE_FAILURE",
                "the previous attempt of this engine has not ended; it cannot start another."
            );
        }

        _target = _init?.TargetName ?? runtime.Options.TargetName;
        try
        {
            (SlotBinding Binding, string Session)? another = null;
            if (parent is not null)
            {
                another = await parent.AcquireAnotherAsync(this, context.Signal).ConfigureAwait(false);
            }

            _slot = another is null ? _init?.WorkerSlot ?? 0 : runtime.NextContextSlot();
            _surface = await StartSurfaceAsync(context, another).ConfigureAwait(false);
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
        CancellationToken cancellationToken
    )
    {
        var surface = _surface ?? throw new EngineException("ENGINE_FAILURE", "the engine has no attempt started.");
        var env = _init?.Env ?? new Dictionary<string, string?>();
        var owner = new SessionOwner(_target, _init?.HostId, _init?.RunId);
        var skip = runtime.DrivenDevices();
        skip.UnionWith(runtime.Pool.ReservedDevices(owner, env));
        var session = runtime.Pool.ContextSessionFor(surface.SessionName);
        var binding = await runtime
            .Pool.AcquireAsync(
                owner,
                env,
                session,
                skip,
                new AcquireOptions { Reserve = device => runtime.Reserve(device, skip, other._reserved) },
                _init?.Log ?? (static _ => { }),
                cancellationToken
            )
            .ConfigureAwait(false);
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
        (SlotBinding Binding, string Session)? another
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
                    Log = _init?.Log ?? (static _ => { }),
                    ArtifactsDir = context.ArtifactsDir,
                    // A screen the engine reports for the trace is display-only: its refs are never kept, so none can be acted on.
                    Screen = context.Screen is { } screen
                        ? observation => screen(EngineHandleAdapter.ToSnapshot(observation, node => node.Ref.Id))
                        : null,
                    Environment = context.Environment,
                },
                context.Signal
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

        _disposal ??= surface.DisposeAsync().AsTask();
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(context.Signal);
        var finished = await Task.WhenAny(_disposal, Task.Delay(context.Timeout, budget.Token)).ConfigureAwait(false);
        budget.Cancel();
        if (finished != _disposal)
        {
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
        _surface = null;
        _disposal = null;
        if (parent is null)
        {
            await runtime.DisposeEngineAsync(context, context.Signal).ConfigureAwait(false);
            return;
        }

        // A context beside a worker's disposes its own device alone: the worker's, and the runtime's others, stay.
        if (runtime.TakeWorker(_target, _slot) is { } worker)
        {
            CancellationToken? reuse = context.ReuseSignal is { IsCancellationRequested: false } live ? live : null;
            await MobileSurface
                .DisposeWorkerAsync(runtime, (_target, _slot), worker, context.CleanupTimeout, reuse, context.Signal)
                .ConfigureAwait(false);
        }
    }
}
