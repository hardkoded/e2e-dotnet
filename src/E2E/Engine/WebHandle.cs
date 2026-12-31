// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E.Engine;

/// <summary>
/// One attempt's browser context as the <see cref="EngineSessionHandle"/> contract v2 opens. Upstream's <c>ChromiumSurface.open</c> and
/// <c>dispose</c> (<c>chromium/surface.ts</c>), over the session <see cref="WebEngineAdapter.StartAsync"/> starts: what that session reports to
/// its sinks goes out as <see cref="EngineEvent"/>s, and it records into a scratch directory of its own, removed with the handle.
/// </summary>
internal sealed class WebHandle
{
    private readonly IEngineSession _session;
    private readonly string _artifacts;
    private readonly Action<WebHandle> _released;
    private readonly object _gate = new();
    private Task? _closing;

    private WebHandle(IEngineSession session, string artifacts, Action<WebHandle> released)
    {
        _session = session;
        _artifacts = artifacts;
        _released = released;
    }

    /// <summary>The handle core drives.</summary>
    internal EngineSessionHandle Session { get; private set; } = null!;

    internal static async Task<WebHandle> OpenAsync(
        WebEngineAdapter adapter,
        EngineStartOptions<WebResource> start,
        EngineOpenOptions open,
        Action<WebHandle> released
    )
    {
        var attemptId = open.AttemptId ?? Guid.NewGuid().ToString("n");
        var runId = start.Worker?.RunId ?? "";
        var emit = open.OnEvent;
        IReadOnlyDictionary<string, string> environment = new Dictionary<string, string>();
        var artifacts = Directory.CreateTempSubdirectory("e2e-web-artifacts-").FullName;
        IEngineSession? session = null;
        try
        {
            var raw = await adapter
                .StartAsync(
                    new EngineStartOptions
                    {
                        BaseUrl = start.App?.Base?.Href,
                        TargetName = start.Worker?.TargetName,
                        HostId = start.Worker?.HostId,
                        Env = start.Worker is { LeasesPerAttempt: false } prepared ? prepared.Env : start.Env,
                        RunId = runId,
                        LeasesPerAttempt = start.Worker?.LeasesPerAttempt ?? false,
                        Slots = start.Worker?.Slots ?? 1,
                        ReservedResources = start.Worker?.ReservedResources ?? [],
                        AttemptId = attemptId,
                        ArtifactsDir = artifacts,
                        ProjectRoot = start.ProjectRoot,
                        Headed = start.Headed,
                        // Lines of the handle's own start and lease are its `notice` events, as upstream's `leaseLog`.
                        Log = emit is null
                            ? line => start.OnEvent(new EngineEvent.Notice(line))
                            : line => emit(new EngineEvent.Notice(line)),
                        Permissions = start.App?.Permissions,
                        AllPermissions = start.App?.AllPermissions ?? false,
                        BasicAuth = open.BasicAuth,
                        Overrides = open.Overrides ?? start.Overrides,
                        ActionTimeout = open.ActionTimeout ?? E2EDefaults.ActionTimeout,
                        OnEvent = emit,
                        AppLog = entry =>
                        {
                            if (EventOf(entry) is { } engineEvent)
                            {
                                emit?.Invoke(engineEvent);
                            }
                        },
                        Navigation = line => emit?.Invoke(new EngineEvent.Navigation(line)),
                        Environment = facts => Volatile.Write(ref environment, facts),
                        Download = download =>
                        {
                            emit?.Invoke(
                                new EngineEvent.Download(Blob.OpenAsBlob(download.Path), download.SuggestedFilename)
                            );
                            return Task.CompletedTask;
                        },
                        // A screen for the trace is display-only: its refs are never acted on.
                        Screen = open.Traced
                            ? observation =>
                                emit?.Invoke(
                                    new EngineEvent.Snapshot(
                                        EngineHandleAdapter.ToSnapshot(observation, node => node.Ref.Id)
                                    )
                                )
                            : null,
                    },
                    open.Signal
                )
                .ConfigureAwait(false);
            session = EngineSession.Create(raw, runId, attemptId, ((IEngine)adapter).Name);
            var handle = new WebHandle(session, artifacts, released);
            var bridged = EngineHandleBridge.ToSessionHandle(
                EngineHandleAdapter.ToHandle(adapter, session, artifacts),
                runId,
                attemptId
            );
            handle.Session = bridged with
            {
                Info = _ => Task.FromResult(Volatile.Read(ref environment)),
                Flush = call => handle._session.SettleAttemptAsync(call.Timeout, call.Signal),
                Dispose = handle.DisposeAsync,
                WebSurface = new WebSurface(
                    (IBrowserSession)EngineSession.Unwrap(session),
                    WebEngineAdapter.DeviceScaleFactorOf(session)
                ),
            };
            return handle;
        }
        catch
        {
            if (session is not null)
            {
                await ((Task)session.DisposeAsync().AsTask()).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }

            Remove(artifacts);
            throw;
        }
    }

    /// <summary>
    /// Closes the context once, within the cleanup budget, and removes the scratch directory. A later call waits on the same close, and does not
    /// report its failure again, as upstream's <c>ChromiumSurface.dispose</c>.
    /// </summary>
    internal async Task DisposeAsync(EngineDisposeOptions options)
    {
        Task closing;
        lock (_gate)
        {
            closing = _closing is null
                ? _closing = CloseAsync()
                // The first caller owns the failure; the rest only wait for the close to end.
                : _closing.ContinueWith(
                    static _ => { },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );
        }

        var budget = options.Timeout ?? Time.Unbounded;
        try
        {
            await closing.WaitAsync(budget, options.Signal).ConfigureAwait(false);
        }
        catch (TimeoutException cause)
        {
            throw new EngineException(
                "CLEANUP_TIMEOUT",
                $"the engine session did not end within {budget.TotalMilliseconds:0} ms.",
                retryable: false,
                cause
            );
        }
    }

    private async Task CloseAsync()
    {
        // Leaves the caller's lock before the session's own close runs.
        await Task.Yield();
        try
        {
            await _session.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            _released(this);
            Remove(_artifacts);
        }
    }

    private static void Remove(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            // Left for the system's temp cleanup.
            System.Diagnostics.Trace.TraceWarning(
                "e2e: a web artifacts directory was not removed: " + cause.GetType().Name
            );
        }
    }

    /// <summary>One line the app logged as the event upstream's surface reports it with.</summary>
    private static EngineEvent? EventOf(AppLogEntry entry) =>
        entry.Source switch
        {
            AppLogSource.Console => new EngineEvent.Console(
                entry.Level,
                entry.Text,
                entry.Location,
                entry.ScreenId,
                entry.FirstScreen,
                entry.TraceOnly
            ),
            AppLogSource.Error => new EngineEvent.PageError(
                entry.Text,
                entry.Error,
                entry.ScreenId,
                entry.FirstScreen,
                entry.TraceOnly
            ),
            AppLogSource.System => new EngineEvent.System(entry.Level, entry.Text),
            AppLogSource.Network when entry.Request is { } request => new EngineEvent.Network(
                request.Method,
                request.Url,
                request.Status,
                null,
                request.Error
            ),
            _ => null,
        };
}
