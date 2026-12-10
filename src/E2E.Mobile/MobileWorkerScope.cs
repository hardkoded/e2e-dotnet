// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Mobile;

/// <summary>
/// One worker's scope on a mobile target: the surface the worker's handle drives, started by its first attempt and
/// ended by its last. Upstream's <c>MobileWorkerScope</c> (<c>mobile/src/worker.ts</c>), which <c>startWorker</c>
/// returns from a worker's <c>start</c>. .NET-only differences: a handle here serves one attempt at a time (the
/// engine adapter's handle did as well), and a second handle beside the first (<c>context.create()</c>, upstream's
/// <c>openAnother</c>) is not served yet (#3243). The surface itself outlives the attempt on a leased device, as
/// upstream's does: ending an attempt keeps its worker booted for the next one on the slot.
/// </summary>
internal sealed class MobileWorkerScope(MobileRuntime runtime)
{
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

        _surface = await runtime
            .StartSurfaceAsync(
                new MobileStartInfo
                {
                    TargetName = _init?.TargetName ?? runtime.Options.TargetName,
                    WorkerSlot = _init?.WorkerSlot ?? 0,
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
        await runtime.DisposeEngineAsync(context, context.Signal).ConfigureAwait(false);
    }
}
