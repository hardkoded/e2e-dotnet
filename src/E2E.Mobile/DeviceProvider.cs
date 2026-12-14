// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile;

/// <summary>What the engine asks a provider for: one device for one worker slot of a run.</summary>
public sealed record DeviceRequest
{
    /// <summary>Platform the target's device must run.</summary>
    public required MobilePlatform Platform { get; init; }

    /// <summary>The run id, for naming the session at the provider.</summary>
    public required string RunId { get; init; }

    /// <summary>The target the device serves.</summary>
    public required string TargetName { get; init; }

    /// <summary>Worker slot the device serves, <c>0</c> to <c>Slots - 1</c>. <see cref="Slots"/> leases are acquired at once.</summary>
    public required int Slot { get; init; }

    /// <summary>Devices the run acquires for this target, in all.</summary>
    public required int Slots { get; init; }

    /// <summary>
    /// The agent-device version this engine's client speaks, for a provider that picks the daemon version it
    /// starts: a daemon of another version may answer the same commands differently.
    /// </summary>
    public required string AgentDeviceVersion { get; init; }

    /// <summary>The target's bundle id: the bundle id or package <c>app.open()</c> launches, when the config names one.</summary>
    public string? App { get; init; }

    /// <summary>
    /// The build the engine would install, resolved to an absolute path, when the config names one. A provider that
    /// installs it itself reports <see cref="DeviceLease.InstalledApp"/> on the lease and the engine skips its own install.
    /// </summary>
    public string? AppPath { get; init; }

    /// <summary>The directory the config's relative paths resolve against.</summary>
    public required string ProjectRoot { get; init; }

    /// <summary>The run's environment: where a provider reads its token from.</summary>
    public required IReadOnlyDictionary<string, string?> Env { get; init; }

    /// <summary>Reports one line of progress to the run's reporter, such as a session URL to watch.</summary>
    public required Action<string> Log { get; init; }
}

/// <summary>
/// One leased device, as <see cref="IDeviceProvider.AcquireAsync"/> returns it and
/// <see cref="IDeviceProvider.ReleaseAsync"/> gets it back. A provider may derive from it and keep further fields:
/// release gets that same object, while only the declared fields travel to the worker.
/// </summary>
public class DeviceLease
{
    /// <summary>The provider's handle on the lease (a session id), named in progress lines and handed back to release.</summary>
    public string Id { get; init; } = "";

    /// <summary>The agent-device daemon the worker connects to instead of its local one. A lease names a daemon, client configuration, or both.</summary>
    public DeviceDaemon? Daemon { get; init; }

    /// <summary>
    /// agent-device client configuration the worker's client is created with. JSON data only. <c>session</c>,
    /// <c>daemonBaseUrl</c>, <c>daemonAuthToken</c>, and <c>daemonTransport</c> are refused: the engine and
    /// <see cref="Daemon"/> own those.
    /// </summary>
    public JsonObject? Client { get; init; }

    /// <summary>Device to select inside that daemon by name, when it hosts more than one.</summary>
    public string? Device { get; init; }

    /// <summary>Device to select inside that daemon by the id agent-device lists it under: a simulator UDID or an Android serial.</summary>
    public string? DeviceId { get; init; }

    /// <summary>
    /// Bundle id or package of the app the provider installed from the request's <see cref="DeviceRequest.AppPath"/>,
    /// and only then. A lease reporting one for a request without <c>AppPath</c> fails the run.
    /// </summary>
    public string? InstalledApp { get; init; }
}

/// <summary>Handed to release, once per lease at the end of the run.</summary>
public sealed record DeviceReleaseContext
{
    public required string RunId { get; init; }

    public required string TargetName { get; init; }

    /// <summary>The run's environment, the same acquire saw.</summary>
    public required IReadOnlyDictionary<string, string?> Env { get; init; }

    /// <summary>Remaining cleanup budget when <c>ReleaseAsync</c> starts (upstream's <c>timeoutMs</c>).</summary>
    public TimeSpan? Timeout { get; init; }

    public required Action<string> Log { get; init; }
}

/// <summary>
/// The seam a hosted device service plugs into: a provider leases one device per worker slot for the run and
/// hands back the agent-device daemon that drives it. The engine acquires in prepare, drives each lease from its
/// worker, and releases in finish, on every exit path. Nothing here knows any vendor.
/// <para>
/// A provider whose service records its devices records an attempt's video in place of agent-device, from the worker
/// that drives the lease: see <see cref="RecordAsync"/>.
/// </para>
/// </summary>
public interface IDeviceProvider
{
    /// <summary>Label in progress lines and error messages.</summary>
    string Name { get; }

    /// <summary>
    /// True when the provider's agent runs inside the app under test, so the app cannot be relaunched and an <c>app.open()</c> attaches
    /// to the app already running. .NET-only: upstream has no such provider.
    /// </summary>
    bool AttachesToRunningApp => false;

    Task<DeviceLease> AcquireAsync(DeviceRequest request, CancellationToken cancellationToken);

    Task ReleaseAsync(DeviceLease lease, DeviceReleaseContext context, CancellationToken cancellationToken);

    /// <summary>
    /// Records the leased device for an attempt that records video, in place of the engine's agent-device screen recording: the
    /// service's own recording of the device, called from the worker when the attempt starts its video. A provider that cannot record
    /// its devices answers with null, and the engine records with agent-device. <paramref name="lease"/> is the lease as it traveled
    /// to the worker: its <see cref="DeviceLease.Id"/> and the other fields declared on <see cref="DeviceLease"/>, never what else the
    /// provider kept on the object <see cref="AcquireAsync"/> returned. A <see cref="ProviderRecording"/>'s stop writes a file into the
    /// directory it is given, or names a recording the service keeps by URL. Upstream's optional <c>record</c>, which a provider leaves out
    /// to record nothing; the port's default answers null, as <see cref="IBrowserProvider.RecordAsync"/> does. Upstream's context carries the
    /// attempt's <c>signal</c>; the port passes it as <paramref name="cancellationToken"/>.
    /// </summary>
    Task<ProviderRecording?> RecordAsync(
        DeviceLease lease,
        ProviderRecordContext context,
        CancellationToken cancellationToken
    ) => Task.FromResult<ProviderRecording?>(null);
}

/// <summary>
/// What upstream's <c>provider.ts</c> has as free functions: <c>travelledLease</c> and <c>recordLease</c>. C# has no free
/// functions, so they are static members of this holder (.NET-only name).
/// </summary>
internal static class DeviceProviders
{
    /// <summary>
    /// The lease a worker's binding stands for, as it traveled from the runner: its id and the fields <see cref="DeviceLease"/> declares,
    /// never anything else the provider kept on the object acquire returned. Null for a binding no provider leased.
    /// </summary>
    public static DeviceLease? TravelledLease(SlotBinding? binding) =>
        binding?.LeaseId is null
            ? null
            : new DeviceLease
            {
                Id = binding.LeaseId,
                Device = binding.Device,
                DeviceId = binding.DeviceId,
                Daemon = binding.Daemon,
                Client = binding.Client,
                InstalledApp = binding.InstalledApp,
            };

    /// <summary>
    /// Starts the provider's recording of a leased device for one attempt. A failure is named after the provider and the lease, and one
    /// met once the token was cancelled is a cancellation. Null when the provider records nothing. Upstream's <c>recordLease</c>. Upstream
    /// also refuses a recording without a <c>startedAt</c> and a <c>stop()</c>; <see cref="ProviderRecording"/> has both by type.
    /// </summary>
    public static async Task<ProviderRecording?> RecordLeaseAsync(
        IDeviceProvider provider,
        DeviceLease lease,
        ProviderRecordContext context,
        CancellationToken cancellationToken
    )
    {
        if (cancellationToken.IsCancellationRequested)
        {
            throw DeviceSupport.Cancelled($"recording from device provider \"{provider.Name}\" cancelled");
        }

        try
        {
            return await provider.RecordAsync(lease, context, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                throw DeviceSupport.Cancelled($"recording from device provider \"{provider.Name}\" cancelled");
            }

            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"device provider \"{provider.Name}\" could not start recording: {DeviceErrors.Message(cause)} for lease {lease.Id}",
                retryable: false,
                cause
            );
        }
    }
}

/// <summary>
/// Devices a provider leases, one per slot, all at once: hosted sessions start in parallel and are billed from
/// the moment they do, so nothing waits on a sibling. Every lease granted is held for finish before the outcome is
/// known, so a slot that fails to lease fails the run and the others are still released.
/// </summary>
internal sealed class LeasedDevices(IDeviceProvider provider, MobilePlatform platform) : IDeviceSource
{
    private const string RejectedLease =
        "returned a lease without an id and a daemon baseUrl or JSON client configuration (no `session` or daemon keys)";

    /// <summary>Leases granted so far, per target, host, and slot, filled as each acquire settles. A lease the engine then rejects is among them.</summary>
    private readonly Dictionary<(string Target, string? Host), Held> _held = [];

    /// <summary>The leases of one bind. Once finish took them, a lease that lands late is released where it lands: nobody would ask for it again.</summary>
    private sealed class Held(int slots)
    {
        public DeviceLease?[] Leases { get; } = new DeviceLease?[slots];

        public bool Finished { get; set; }
    }

    public int? Size => null;

    public IReadOnlyList<SlotBinding>? Fallback => null;

    /// <summary>The provider whose service may record the devices it leases. Upstream's <c>recorder</c>, which is set only when the provider has <c>record</c>.</summary>
    public IDeviceProvider Recorder => provider;

    public async Task<IReadOnlyList<SlotBinding>> BindAsync(MobilePrepareInfo info, CancellationToken cancellationToken)
    {
        var app = info.App.BundleId;
        var appPath = info.App.AppPath is null ? null : Path.GetFullPath(info.App.AppPath, info.ProjectRoot);
        var state = new Held(info.Slots);
        var held = state.Leases;
        lock (_held)
        {
            _held[(info.TargetName, info.HostId)] = state;
        }

        info.Log($"leasing {info.Slots} {platform.WireName()} device(s) from {provider.Name}");
        var leases = await AllOrFirstFailureAsync(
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

                            if (!IsDeviceLease(lease))
                            {
                                throw new InvalidOperationException(RejectedLease);
                            }

                            if (lease.InstalledApp is not null && appPath is null)
                            {
                                throw new InvalidOperationException(
                                    "reported an installed app for a request without `appPath`"
                                );
                            }

                            // app.open() launches this by bundle id or package. agent-device would open a link as a URL.
                            if (lease.InstalledApp is not null && DeviceLinks.IsLink(lease.InstalledApp))
                            {
                                throw new InvalidOperationException(
                                    "reported an installed app that is a link, not a bundle id or package"
                                );
                            }

                            info.Log(
                                $"{provider.Name}: leased {lease.Id}{(lease.Device is null ? "" : $" ({lease.Device})")}"
                            );
                            return lease;
                        }
                    ),
                $"device provider \"{provider.Name}\" could not lease a device"
            )
            .ConfigureAwait(false);
        return
        [
            .. leases.Select(lease => new SlotBinding
            {
                LeaseId = lease.Id,
                Device = lease.Device,
                DeviceId = lease.DeviceId,
                Daemon = lease.Daemon,
                Client = lease.Client,
                InstalledApp = lease.InstalledApp,
            }),
        ];
    }

    public async Task FinishAsync(MobileFinishInfo info, CancellationToken cancellationToken)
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
        var rejected = new List<(DeviceLease Lease, Exception Cause)>();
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
                            rejected.Add((lease, cause));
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

        List<(DeviceLease Lease, Exception Cause)> failed;
        List<DeviceLease> stalled;
        lock (gate)
        {
            failed = [.. rejected];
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
        try
        {
            await Task.WhenAll(running).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Every task has finished; the first failure in order is reported below.
        }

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
