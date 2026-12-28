// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E.Engine;

/// <summary>
/// One worker of the v2 web engine: its browser connection and lease, and the handles open on them. Upstream's <c>ChromiumWorker</c>
/// (<c>chromium/worker.ts</c>), over a <see cref="WebEngineAdapter"/> of its own. Not named for Chromium: the port drives Firefox and WebKit
/// through the same worker.
/// </summary>
internal sealed class WebWorker
{
    private readonly WebEngineAdapter _adapter;
    private readonly EngineStartOptions<WebResource> _options;
    private readonly object _gate = new();
    private readonly List<WebHandle> _handles = [];
    private bool _disposed;

    private WebWorker(WebEngineAdapter adapter, EngineStartOptions<WebResource> options)
    {
        _adapter = adapter;
        _options = options;
    }

    /// <summary>Checks the worker's settings and takes its slot's lease. Upstream's <c>ChromiumWorker.start</c>.</summary>
    internal static Task<EngineWorker> StartAsync(WebEngineAdapter adapter, EngineStartOptions<WebResource> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        try
        {
            _ = adapter.ContextSettings(options.Overrides);
            // A worker of one attempt leases as that attempt opens its handle, and gives the lease back as the handle closes.
            if (options.Worker is { LeasesPerAttempt: false } resource)
            {
                adapter.Init(
                    new EngineInitInfo
                    {
                        RunId = resource.RunId,
                        TargetName = resource.TargetName,
                        HostId = resource.HostId,
                        WorkerSlot = resource.Slot,
                        Env = resource.Env,
                        Headed = options.Headed,
                        ProjectRoot = options.ProjectRoot,
                        App = options.App,
                        Log = line => options.OnEvent(new EngineEvent.Notice(line)),
                        GetReservedResources = options.GetReservedResources,
                        Signal = options.Signal,
                    },
                    resource
                );
            }
            else if (options.Worker is null && adapter.LeasesBrowsers)
            {
                throw adapter.PreparedNothingForWorker();
            }
        }
        catch (Exception refused)
        {
            return Task.FromException<EngineWorker>(refused);
        }

        // The worker's dispose is owed, so its handles share one browser until then.
        adapter.DisposeOwned = true;
        var worker = new WebWorker(adapter, options);
        return Task.FromResult(new EngineWorker { Open = worker.OpenAsync, Dispose = worker.DisposeAsync });
    }

    /// <summary>Opens one browser context as a handle. Upstream's <c>launch</c>.</summary>
    private async Task<EngineSessionHandle> OpenAsync(EngineOpenOptions open)
    {
        ArgumentNullException.ThrowIfNull(open);
        ThrowIfDisposed("the worker was disposed");
        var handle = await WebHandle.OpenAsync(_adapter, _options, open, Forget).ConfigureAwait(false);
        bool refused;
        lock (_gate)
        {
            refused = _disposed;
            if (!refused)
            {
                _handles.Add(handle);
            }
        }

        if (refused)
        {
            using var cleanup = new CancellationTokenSource(E2EDefaults.CleanupTimeout);
            await handle
                .DisposeAsync(new EngineDisposeOptions { Signal = cleanup.Token })
                .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            ThrowIfDisposed("the worker was disposed while a handle opened");
        }

        return handle.Session;
    }

    private void ThrowIfDisposed(string message)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                throw new EngineException(EngineErrorCodes.InvalidState, message, retryable: false);
            }
        }
    }

    private void Forget(WebHandle handle)
    {
        lock (_gate)
        {
            _handles.Remove(handle);
        }
    }

    /// <summary>Closes the handles still open, then the browser connection and the worker's own lease, running every step. Upstream's <c>dispose</c>.</summary>
    private async Task DisposeAsync(EngineDisposeOptions options)
    {
        WebHandle[] open;
        lock (_gate)
        {
            _disposed = true;
            open = [.. _handles];
        }

        Exception? failure = null;
        var steps = open.Select(handle => new Func<Task>(() => handle.DisposeAsync(options)))
            .Append(() =>
                ((IDisposableEngine)_adapter).DisposeAsync(
                    new EngineDisposeContext
                    {
                        CleanupTimeout = options.Timeout ?? Time.Unbounded,
                        Signal = options.Signal,
                        ReuseSignal = options.ReuseSignal,
                    },
                    options.Signal
                )
            );
        foreach (var step in steps)
        {
            try
            {
                await step().ConfigureAwait(false);
            }
#pragma warning disable CA1031 // Every step runs; the first failure is thrown below.
            catch (Exception cause)
#pragma warning restore CA1031
            {
                failure ??= cause;
            }
        }

        if (failure is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
}
