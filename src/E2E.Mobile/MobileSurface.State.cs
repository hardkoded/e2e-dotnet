// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Mobile.State;

namespace E2E.Mobile;

/// <summary>What the worker's <see cref="MobileStateLifecycle"/> asks of the attempt that runs on it: upstream's four callbacks of <c>stateLifecycle</c> in <c>surface.ts</c>.</summary>
internal sealed class WorkerStateHost(DeviceWorker worker, InflightCommands inflight) : IStateLifecycleHost
{
    public Task TrackDeviceCommand(Task pending)
    {
        inflight.Track(pending);
        return pending;
    }

    public Task SettleDeviceCommandsAsync(CancellationToken cancellationToken) =>
        inflight.SettleAsync(cancellationToken);

    public Task<T> RunAppOperationAsync<T>(CancellationToken cancellationToken, string label, Func<string, Task<T>> run)
    {
        var surface = worker.ActiveSurface;
        if (surface is null || surface.Ended)
        {
            throw DeviceSupport.InvalidState("app operation outside an open handle");
        }

        return surface.AppOperationAsync(cancellationToken, () => run(surface.RequireStateAppId(label)));
    }

    public void OnScreenMutated(string? closedApp = null) => worker.ActiveSurface?.StateMutated(closedApp);
}

internal sealed partial class MobileSurface
{
    private readonly SemaphoreSlim _appOperations = new(1, 1);
    private string? _receiptDir;
    private string _runId = "";
    private string _targetName = "";
    private volatile bool _ended;

    /// <summary>Whether the attempt this surface served has ended, or its worker was disposed. Upstream's <c>this.handle === undefined</c>.</summary>
    internal bool Ended => _ended;

    /// <summary>Marks the attempt ended, so a call queued behind another finds the handle closed.</summary>
    internal void EndNow() => _ended = true;

    /// <summary>Whether the worker's device keeps storage the handle can read and replace. Upstream's <c>supportsStorage</c>.</summary>
    internal bool SupportsStorage => _worker.Lifecycle?.HasBackend == true;

    /// <summary>Reads the pinned app's persisted storage. Upstream's <c>captureState</c>.</summary>
    internal Task<EngineStorageData> CaptureStateAsync(OperationContext operation) =>
        RequireLifecycle().CaptureAsync(operation);

    /// <summary>Replaces the pinned app's persisted storage. Upstream's <c>restoreState</c>.</summary>
    internal Task RestoreStateAsync(EngineStorageData state, OperationContext operation) =>
        RequireLifecycle().RestoreAsync(state, operation);

    private MobileStateLifecycle RequireLifecycle() =>
        _worker.Lifecycle ?? throw DeviceSupport.Unsupported("mobile session storage is unavailable on this device");

    /// <summary>Runs one app operation after the ones before it, on this attempt only. Upstream's <c>lifecycle</c> over its <c>appOperations</c> queue.</summary>
    internal async Task<T> AppOperationAsync<T>(CancellationToken cancellationToken, Func<Task<T>> work)
    {
        if (_ended)
        {
            throw DeviceSupport.InvalidState("app operation outside an open handle");
        }

        await _appOperations.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_ended)
            {
                throw DeviceSupport.InvalidState("the handle has closed");
            }

            return await work().ConfigureAwait(false);
        }
        finally
        {
            // Hold the gate until the device commands this operation dispatched have settled, so a later
            // operation cannot overtake a launch the operation started but the caller already left.
            _inflight.WhenSettled(() => _appOperations.Release());
        }
    }

    /// <summary>Runs one app operation that returns nothing after the ones before it.</summary>
    internal Task AppOperationAsync(CancellationToken cancellationToken, Func<Task> work) =>
        AppOperationAsync<object?>(cancellationToken, async () =>
        {
            await work().ConfigureAwait(false);
            return null;
        });

    /// <summary>The app a state operation reads or replaces: the pinned one, which must be a bundle id or package name. Upstream's <c>requireStateAppId</c>.</summary>
    internal string RequireStateAppId(string label)
    {
        if (_worker.Bound is null)
        {
            throw DeviceSupport.InvalidState("the agent-device engine is not started");
        }

        var app = PinnedApp
            ?? throw DeviceSupport.Unsupported(
                $"{label} needs `app.bundleId` or a build installed with `app.install()` on this worker"
            );
        if (!MobileStateLifecycle.IsValidAppId(app))
        {
            throw DeviceSupport.Unsupported(
                $"{label} needs a bundle id or Android package name in `app.bundleId` (for example, \"com.example.app\"), not {JsonSerializer.Serialize(app)}"
            );
        }

        return app;
    }

    /// <summary>What the lifecycle's <c>onScreenMutated</c> does: forgets the closed app, or the screen when a restore changed what it shows.</summary>
    internal void StateMutated(string? closedApp)
    {
        if (closedApp is not null)
        {
            ForgetRemovedApp(closedApp, closedApp, closed: true);
            return;
        }

        _launching = false;
        ScreenReplaced();
    }

    /// <summary>
    /// Starts the storage lifecycle of a worker's booted device: which backend its storage has, if any, and the receipt that names the apps an earlier
    /// worker left dirty on it. Upstream's <c>start</c> after <c>devices.boot</c>.
    /// </summary>
    private void AttachStateLifecycle(JsonNode? booted)
    {
        var id = Text(booted?["id"]) ?? "";
        var deviceKind = Text(booted?["kind"]);
        var lifecycle = _worker.Lifecycle ??= new MobileStateLifecycle(
            new WorkerStateHost(_worker, _inflight),
            _runtime.Clock
        );
        var provider = _runtime.Pool.StorageProvider;
        var lease = DeviceProviders.TravelledLease(_binding);
        var directory = _receiptDir
            ?? (_worker.OwnReceiptDir ??= MobileStateLifecycle.ReceiptDirectory(_runtime.ReadEnvironment));
        var slot = new SlotTaintKey(
            directory,
            _binding?.LeaseId is null ? $"{Options.Platform.WireName()}:{id}" : _name,
            _binding?.LeaseId
        );
        var env = _runtime.StateEnvironment();
        var isRemoteDaemon =
            _binding?.Client?["stateDir"] is null && !SessionNames.AmbientDaemonIsLocal(_runtime.ReadEnvironment);
        var hostPlatform = (_runtime.StateRunner ?? DefaultStateCommandRunner.Instance).HostPlatform;
        var unsupportedLocalIos =
            Options.Platform == MobilePlatform.Ios && (hostPlatform != "darwin" || deviceKind == "device");
        if (provider is not null && lease is not null)
        {
            lifecycle.Attach(
                MobileStateLifecycle.CreateLeaseStorageBackend(
                    provider,
                    lease,
                    Options.Platform,
                    _runId,
                    _targetName,
                    env
                ),
                slot
            );
        }
        else if (_binding?.Daemon is not null || _binding?.LeaseId is not null || isRemoteDaemon || unsupportedLocalIos)
        {
            lifecycle.Attach(null, slot);
        }
        else
        {
            lifecycle.Attach(
                MobileState.CreateLocalStorageBackend(
                    Options.Platform,
                    id,
                    deviceKind,
                    _app.AppPath is not null,
                    appId => ForgetRemovedApp(appId, appId, closed: true),
                    env,
                    _runtime.StateRunner
                ),
                slot
            );
        }
    }

    /// <summary>Waits for the commands in flight, then wipes what the attempt left on the device. Upstream's <c>stateLifecycle.drainAndScrub</c>.</summary>
    private Task DrainStateAsync(TimeSpan? timeout, CancellationToken cancellationToken) =>
        _worker.Lifecycle is { } lifecycle
            ? lifecycle.DrainAndScrubAsync(cancellationToken, timeout)
            : Task.CompletedTask;
}
