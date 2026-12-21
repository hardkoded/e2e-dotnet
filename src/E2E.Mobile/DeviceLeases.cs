// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.ExceptionServices;
using E2E.Engine;

namespace E2E.Mobile;

/// <summary>
/// <c>prepare</c> for a target whose devices a provider leases: one hosted device per worker slot, all at once (hosted sessions start in
/// parallel and are billed from the moment they do, so nothing waits on a sibling), each warmed through the daemon its lease names under the
/// session its worker resumes. Every lease granted is held for finish before the outcome is known, so a slot that fails to lease fails the run
/// and the others are still released. Upstream's <c>leased.ts</c> (<c>prepareLeased</c>, <c>releaseAll</c>, <c>leaseBinding</c>).
/// </summary>
internal sealed class DeviceLeases(IDeviceProvider provider, MobilePlatform platform)
{
    private const string RejectedLease =
        "returned a lease without an id and a daemon baseUrl or JSON client configuration (no `session`, daemon keys, `coordinateUnit`, or `coordinateDensity`, since the coordinates follow `MobileOptions.Coordinates`)";

    /// <summary>Leases granted so far, per target, host, and slot, filled as each acquire settles. A lease the engine then rejects is among them.</summary>
    private readonly Dictionary<(string Target, string? Host), Held> _held = [];

    /// <summary>The leases of one prepare. Once finish took them, a lease that lands late is released where it lands: nobody would ask for it again.</summary>
    private sealed class Held(int slots)
    {
        public DeviceLease?[] Leases { get; } = new DeviceLease?[slots];

        public bool Finished { get; set; }
    }

    /// <summary>The provider whose service may record the devices it leases. Upstream's <c>recorder</c>, which is set only when the provider has <c>record</c>.</summary>
    public IDeviceProvider Recorder => provider;

    /// <summary>The provider when its service supports persisted storage read, replace, and cleanup on its leased devices; null otherwise.</summary>
    public IDeviceProvider? StorageProvider => provider.Storage is null ? null : provider;

    /// <summary>
    /// Leases, warms, and returns each worker's slot binding: one device per slot, all at once, every lease checked before any is warmed
    /// (one the engine refuses fails the run before a device boots), then every slot warmed beside the others, the first failure cancelling the
    /// rest. Upstream's <c>prepareLeased</c>.
    /// </summary>
    public async Task<IReadOnlyList<SlotBinding>> PrepareLeasedAsync(
        MobilePrepareInfo info,
        WarmedSessions sessions,
        Func<int, string> sessionFor,
        DeviceClientFactory createClient,
        CancellationToken cancellationToken
    )
    {
        var appPath = info.App.AppPath is null ? null : Path.GetFullPath(info.App.AppPath, info.ProjectRoot);
        var leases = await AcquireAllAsync(info, appPath, cancellationToken).ConfigureAwait(false);

        // Every lease checked before any is warmed: one the engine refuses fails the run before a device boots.
        var bindings = leases.Select(lease => LeaseBinding(lease, appPath, info.Log)).ToList();

        using var siblings = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        ExceptionDispatchInfo? failure = null;
        var gate = new object();

        // Set once every slot began, so a failure cancels siblings only after each held its session.
        var begun = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // Join even cancelled slots before rollback snapshots the closes for abandoned boots.
        var warming = bindings
            .Select(
                async (binding, slot) =>
                {
                    if (siblings.IsCancellationRequested)
                    {
                        return;
                    }

                    try
                    {
                        var session = sessionFor(slot);
                        await WarmedSessions
                            .WarmSessionAsync(
                                sessions,
                                createClient(session, binding),
                                new WarmSlot
                                {
                                    Platform = platform,
                                    Binding = binding,
                                    Session = session,
                                    Slot = slot,
                                    Slots = bindings.Count,
                                },
                                info,
                                siblings.Token
                            )
                            .ConfigureAwait(false);
                    }
                    catch (Exception cause)
                    {
                        // The first failure is the one kept, as upstream's is.
                        lock (gate)
                        {
                            if (failure is not null || siblings.IsCancellationRequested)
                            {
                                return;
                            }

                            failure = ExceptionDispatchInfo.Capture(cause);
                        }

                        // A rejection reaches upstream's catch on a later microtask, after every slot began and held its session; a boot that fails
                        // synchronously here must not cancel the slots that have not started yet.
                        await begun.Task.ConfigureAwait(false);
                        await siblings.CancelAsync().ConfigureAwait(false);
                    }
                }
            )
            .ToList();
        begun.SetResult();
        await Task.WhenAll(warming).ConfigureAwait(false);
        failure?.Throw();

        cancellationToken.ThrowIfCancellationRequested();
        return bindings;
    }

    /// <summary>
    /// Closes the warmed sessions and releases the leases at once, so a hung close does not delay a release. Returns the closes that did not
    /// go through and the release failure, if any. Upstream's <c>closeAndRelease</c>.
    /// </summary>
    public async Task<(IReadOnlyList<SessionClose> Closes, Exception? Failure)> CloseAndReleaseAsync(
        MobileFinishInfo info,
        WarmedSessions sessions,
        TimeProvider clock,
        CancellationToken cancellationToken
    )
    {
        Exception? failure = null;
        async Task ReleaseAsync()
        {
            try
            {
                await ReleaseRunAsync(info, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                failure = cause;
            }
        }

        var releasing = ReleaseAsync();
        var closing = sessions.CloseAsync(info.CleanupTimeout, cancellationToken, clock);
        await Task.WhenAll(closing, releasing).ConfigureAwait(false);
        return (await closing.ConfigureAwait(false), failure);
    }

    /// <summary>Acquires one device per slot at once. A slot that fails to lease fails the run after every other has settled.</summary>
    private async Task<IReadOnlyList<DeviceLease>> AcquireAllAsync(
        MobilePrepareInfo info,
        string? appPath,
        CancellationToken cancellationToken
    )
    {
        var app = info.App.BundleId;
        var state = new Held(info.Slots);
        var held = state.Leases;
        lock (_held)
        {
            _held[(info.TargetName, info.HostId)] = state;
        }

        info.Log($"leasing {info.Slots} {platform.WireName()} device(s) from {provider.Name}");
        return await AllOrFirstFailureAsync(
                Enumerable
                    .Range(0, info.Slots)
                    .Select<int, Func<Task<DeviceLease>>>(slot =>
                        async () =>
                        {
                            var lease = await provider
                                .AcquireAsync(
                                    new DeviceRequest
                                    {
                                        Platform = platform,
                                        RunId = info.RunId,
                                        TargetName = info.TargetName,
                                        Slot = slot,
                                        Slots = info.Slots,
                                        AgentDeviceVersion = AgentDeviceVersion.Pinned,
                                        App = app,
                                        AppPath = appPath,
                                        ProjectRoot = info.ProjectRoot,
                                        Env = info.Env,
                                        Log = line => info.Log($"{provider.Name} ({slot + 1} of {info.Slots}): {line}"),
                                    },
                                    cancellationToken
                                )
                                .ConfigureAwait(false);
                            if (lease is null || lease.Id.Length == 0)
                            {
                                throw new InvalidOperationException(RejectedLease);
                            }

                            // Held before it is checked: the provider bills for what it granted, and release is owed this same object however the check goes.
                            bool abandoned;
                            lock (_held)
                            {
                                abandoned = state.Finished;
                                if (!abandoned)
                                {
                                    held[slot] = lease;
                                }
                            }

                            if (abandoned)
                            {
                                // Finish ran while the provider was still leasing, as it does for a caller that stopped waiting: no one else will release this one.
                                try
                                {
                                    using var budget = new CancellationTokenSource(E2EDefaults.CleanupTimeout);
                                    await provider
                                        .ReleaseAsync(
                                            lease,
                                            ReleaseContext(
                                                info.RunId,
                                                info.TargetName,
                                                info.Env,
                                                info.Log,
                                                E2EDefaults.CleanupTimeout
                                            ),
                                            budget.Token
                                        )
                                        .ConfigureAwait(false);
                                }
                                catch (Exception release)
                                {
                                    info.Log(
                                        $"releasing the late lease {slot + 1} of {info.Slots} failed: {release.Message}"
                                    );
                                }

                                throw new OperationCanceledException(
                                    $"the lease {slot + 1} of {info.Slots} landed after the run ended and was released"
                                );
                            }

                            return lease;
                        }
                    ),
                $"device provider \"{provider.Name}\" could not lease a device"
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// A granted lease checked field by field, as the binding its worker drives: the engine trusts nothing it did not write. Upstream's
    /// <c>leaseBinding</c>.
    /// </summary>
    private SlotBinding LeaseBinding(DeviceLease lease, string? appPath, Action<string> log)
    {
        EngineException Refused(string problem) =>
            new(
                EngineErrorCodes.EngineFailure,
                $"device provider \"{provider.Name}\" could not lease a device: {problem}",
                retryable: false
            );

        if (!IsDeviceLease(lease))
        {
            throw Refused(RejectedLease);
        }

        if (lease.InstalledApp is not null && appPath is null)
        {
            throw Refused("reported an installed app for a request without `appPath`");
        }

        // app.open() launches this by bundle id or package. agent-device would open a link as a URL.
        if (lease.InstalledApp is not null && DeviceLinks.IsLink(lease.InstalledApp))
        {
            throw Refused("reported an installed app that is a link, not a bundle id or package");
        }

        log($"{provider.Name}: leased {lease.Id}{(lease.Device is null ? "" : $" ({lease.Device})")}");
        return new SlotBinding
        {
            LeaseId = lease.Id,
            Device = lease.Device,
            DeviceId = lease.DeviceId,
            Daemon = lease.Daemon,
            Client = lease.Client,
            InstalledApp = lease.InstalledApp,
        };
    }

    /// <summary>Releases every lease the run's prepare was granted, once.</summary>
    private async Task ReleaseRunAsync(MobileFinishInfo info, CancellationToken cancellationToken)
    {
        List<DeviceLease>? leases;
        lock (_held)
        {
            leases = null;
            if (_held.Remove((info.TargetName, info.HostId), out var state))
            {
                state.Finished = true;
                leases = [.. state.Leases.OfType<DeviceLease>()];
            }
        }

        if (leases is null || leases.Count == 0)
        {
            return;
        }

        var context = ReleaseContext(info.RunId, info.TargetName, info.Env, info.Log, info.CleanupTimeout);
        await ReleaseAllAsync(leases, context, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Releases every lease at once. Throws once every release settled or <paramref name="cancellationToken"/> was canceled, naming each lease that
    /// rejected and each still pending; a provider's configuration error keeps its class when every release failed with one. Upstream's
    /// <c>releaseAll</c> (<c>leased.ts</c>).
    /// </summary>
    private async Task ReleaseAllAsync(
        IReadOnlyList<DeviceLease> leases,
        DeviceReleaseContext context,
        CancellationToken cancellationToken
    )
    {
        // By position, so a provider that returns one lease object twice has each tracked on its own.
        var gate = new object();
        var pending = new SortedDictionary<int, DeviceLease>();
        for (var index = 0; index < leases.Count; index++)
        {
            pending[index] = leases[index];
        }

        // Kept as each release settles, so one that stalls past the token never hides a sibling's failure.
        var rejected = new List<(int Index, DeviceLease Lease, Exception Cause)>();
        var releases = Task.WhenAll(
            leases.Select(
                async (lease, index) =>
                {
                    try
                    {
                        await provider.ReleaseAsync(lease, context, cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception cause)
                    {
                        lock (gate)
                        {
                            rejected.Add((index, lease, cause));
                        }
                    }
                    finally
                    {
                        lock (gate)
                        {
                            pending.Remove(index);
                        }
                    }
                }
            )
        );
        try
        {
            await Timing
                .RaceAbortAsync(() => releases, cancellationToken, $"releasing devices of \"{provider.Name}\"")
                .ConfigureAwait(false);
        }
        catch (EngineException abandoned)
        {
            // A budget that ended first is reported below, with what each lease did before it.
            context.Log($"stopped waiting: {abandoned.Message}");
        }

        List<(int Index, DeviceLease Lease, Exception Cause)> failed;
        List<DeviceLease> stalled;
        lock (gate)
        {
            // In lease order: the releases run side by side, so the order they settle in changes from run to run (a JS microtask queue keeps it fixed).
            failed = [.. rejected.OrderBy(item => item.Index)];
            stalled = [.. pending.Values];
        }

        if (stalled.Count == 0 && failed.Count == 0)
        {
            context.Log($"released {leases.Count} device(s)");
            return;
        }

        var within =
            context.Timeout is { } budget && budget != Timeout.InfiniteTimeSpan
                ? $"within {(long)budget.TotalMilliseconds}ms"
                : "before cleanup was cancelled";
        List<string> details =
        [
            .. failed.Select(item => $"could not release device {item.Lease.Id}: {DeviceErrors.Message(item.Cause)}"),
        ];
        if (stalled.Count > 0)
        {
            details.Add($"did not release {string.Join(", ", stalled.Select(lease => $"device {lease.Id}"))} {within}");
        }

        var text = $"device provider \"{provider.Name}\" {string.Join("; ", details)}";
        var first = failed.Count == 0 ? null : failed[0].Cause;
        if (
            stalled.Count == 0
            && first is ConfigurationException configuration
            && failed.TrueForAll(item => item.Cause is ConfigurationException)
        )
        {
            throw new ConfigurationException(configuration.Code, text, configuration);
        }

        throw new EngineException(EngineErrorCodes.EngineFailure, text, retryable: false, first);
    }

    private DeviceReleaseContext ReleaseContext(
        string runId,
        string targetName,
        IReadOnlyDictionary<string, string?> env,
        Action<string> log,
        TimeSpan? timeout = null
    ) =>
        new()
        {
            RunId = runId,
            TargetName = targetName,
            Env = env,
            Timeout = timeout,
            Log = line => log($"{provider.Name}: {line}"),
        };

    /// <summary>A granted lease checked field by field: the engine trusts nothing it did not write.</summary>
    private static bool IsDeviceLease(DeviceLease lease) =>
        (lease.Daemon is not null || lease.Client is not null)
        && (lease.Client is null || DeviceBindings.IsClientConfig(lease.Client));

    /// <summary>Runs every task, then reports the first failure: nothing is skipped because a sibling failed.</summary>
    private static async Task<List<T>> AllOrFirstFailureAsync<T>(IEnumerable<Func<Task<T>>> tasks, string describe)
    {
        // A task that throws before its first await is a failed task like any other, not an escape.
        var running = tasks.Select(async task => await task().ConfigureAwait(false)).ToList();

        // Every task has finished once this returns, failed or not; the first failure in order is reported below.
        await Task.WhenAll(running.Select(task => task.ContinueWith(static _ => { }, TaskScheduler.Default)))
            .ConfigureAwait(false);

        if (running.Find(task => task.IsFaulted || task.IsCanceled) is { } failed)
        {
            // A provider's configuration error (a missing key, an unknown device) stays one, so the run exits with its code.
            if (failed.Exception?.InnerExceptions[0] is ConfigurationException configuration)
            {
                throw new ConfigurationException(
                    configuration.Code,
                    $"{describe}: {DeviceErrors.Message(configuration)}",
                    configuration
                );
            }

            var cause = failed.Exception?.GetBaseException() ?? new OperationCanceledException();
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"{describe}: {DeviceErrors.Message(cause)}",
                retryable: false,
                cause
            );
        }

        return [.. running.Select(task => task.Result)];
    }
}
