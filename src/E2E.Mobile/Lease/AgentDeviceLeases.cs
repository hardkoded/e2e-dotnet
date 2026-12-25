// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile.Lease;

/// <summary>
/// The device a lease asks the service for, and the <c>provider*</c> capabilities its session starts with (upstream's
/// <c>LeaseSelectors</c>, a pick of the client configuration's keys).
/// </summary>
public sealed record LeaseSelectors
{
    /// <summary>The device, as the service's catalog names it.</summary>
    public required string Device { get; init; }

    public string? ProviderApp { get; init; }

    public string? ProviderOsVersion { get; init; }

    public string? ProviderDeviceType { get; init; }

    public string? ProviderProject { get; init; }

    public string? ProviderBuild { get; init; }

    public string? ProviderSessionName { get; init; }

    public string? ProviderDeviceOrientation { get; init; }

    public string? ProviderGeoLocation { get; init; }

    public string? ProviderTimezone { get; init; }

    public string? ProviderAppiumVersion { get; init; }

    public string? ProviderLanguage { get; init; }

    public string? ProviderLocale { get; init; }

    public string? ProviderNetworkProfile { get; init; }

    public string? ProviderCustomNetwork { get; init; }

    /// <summary>Sent only when true: a flag is allocated only when set.</summary>
    public bool? ProviderNoResignApp { get; init; }

    /// <summary>The selectors as the agent-device client configuration and the allocate call spell them. A key that is not set is left out.</summary>
    public JsonObject ToJson()
    {
        var result = new JsonObject { ["device"] = Device };
        void Put(string key, string? value)
        {
            if (value is not null)
            {
                result[key] = value;
            }
        }

        Put("providerApp", ProviderApp);
        Put("providerOsVersion", ProviderOsVersion);
        Put("providerDeviceType", ProviderDeviceType);
        Put("providerProject", ProviderProject);
        Put("providerBuild", ProviderBuild);
        Put("providerSessionName", ProviderSessionName);
        Put("providerDeviceOrientation", ProviderDeviceOrientation);
        Put("providerGeoLocation", ProviderGeoLocation);
        Put("providerTimezone", ProviderTimezone);
        Put("providerAppiumVersion", ProviderAppiumVersion);
        Put("providerLanguage", ProviderLanguage);
        Put("providerLocale", ProviderLocale);
        Put("providerNetworkProfile", ProviderNetworkProfile);
        Put("providerCustomNetwork", ProviderCustomNetwork);
        if (ProviderNoResignApp is { } noResign)
        {
            result["providerNoResignApp"] = noResign;
        }

        return result;
    }
}

/// <summary>One service agent-device leases devices from.</summary>
public sealed record AgentDeviceLeaseOptions
{
    /// <summary>agent-device's name for the service, as the lease provider and tenant: <c>browserstack</c>.</summary>
    public required string Provider { get; init; }

    /// <summary>The service's name in errors: <c>BrowserStack</c>.</summary>
    public required string Label { get; init; }

    /// <summary>
    /// The directory to keep the daemons' state under: each lease's daemon keeps its own in <c>&lt;StateDir&gt;/&lt;runId&gt;/&lt;lease&gt;</c>, where
    /// <c>&lt;lease&gt;</c> is a unique name, so stopping one lease's daemon leaves the others running. Unset, the state goes in the lease's own
    /// temporary directory.
    /// </summary>
    public string? StateDir { get; init; }
}

/// <summary>What one <see cref="IAgentDeviceLeases.AcquireAsync"/> allocates.</summary>
public sealed record AgentDeviceLeaseRequest
{
    /// <summary>Set on the daemon's environment over the run's: the service's credentials.</summary>
    public required IReadOnlyDictionary<string, string> Env { get; init; }

    /// <summary>
    /// Allocated with the lease and put on its <see cref="DeviceLease.Client"/>, so the worker's session matches it. Null when the service
    /// picks the device itself (upstream's <c>cloudDevices</c>): the lease then allocates only the scope and the platform.
    /// </summary>
    public LeaseSelectors? Selectors { get; init; }

    /// <summary>What the progress line names once the lease is granted, after <c>lease &lt;id&gt;: </c>.</summary>
    public required string Summary { get; init; }

    /// <summary>Runs on the daemon's empty agent-device home before it starts, to install a plugin there.</summary>
    public Func<string, CancellationToken, Task>? PrepareHome { get; init; }

    /// <summary>
    /// Installs the request's <see cref="DeviceRequest.AppPath"/>, when it has one, through the lease's own daemon once the lease is
    /// granted, and reports the app as <see cref="DeviceLease.InstalledApp"/>: for a service whose devices start without the build and
    /// take it from the daemon afterwards. Each lease uploads the build itself.
    /// </summary>
    public bool InstallAppPath { get; init; }
}

/// <summary>
/// <c>AcquireAsync</c> and <c>ReleaseAsync</c> of a <see cref="IDeviceProvider"/> backed by agent-device leases (upstream's
/// <c>AgentDeviceLeases</c> type; the <c>I</c> prefix is C# casing).
/// </summary>
public interface IAgentDeviceLeases
{
    Task<DeviceLease> AcquireAsync(
        DeviceRequest request,
        AgentDeviceLeaseRequest lease,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Releases the lease via its daemon when running, stops the daemon, and throws unless agent-device confirms it ended the lease's
    /// session. <paramref name="context"/> is the
    /// release context the provider was handed (upstream's <c>release(lease, releaseContext)</c>): the lease needs only its own scope.
    /// </summary>
    Task ReleaseAsync(DeviceLease lease, DeviceReleaseContext context, CancellationToken cancellationToken);
}

/// <summary>
/// Leases from one service for a <see cref="IDeviceProvider"/> (upstream's <c>agentDeviceLeases()</c>, <c>@e2e-dev/mobile/lease</c>):
/// one isolated agent-device daemon per lease, allocated with <c>retainOnClose</c> so closing the engine session keeps it, renewed
/// while held, and ended via RPC on release before stopping the daemon (falling back to daemon stop). The daemon the provider starts is the pinned release.
/// </summary>
public sealed class AgentDeviceLeases : IAgentDeviceLeases
{
    /// <summary>Upstream's <c>DEFAULT_RELEASE_BUDGET_MS</c>.</summary>
    private static readonly TimeSpan DefaultReleaseBudget = TimeSpan.FromSeconds(30);

    /// <summary>Upstream's <c>RELEASE_RPC_TIMEOUT_MS</c>.</summary>
    private static readonly TimeSpan ReleaseRpcTimeout = TimeSpan.FromSeconds(12);

    /// <summary>Skip the RPC when less than this remains, because a cancelled RPC can delete the daemon's lease record just before <c>daemon stop</c> inspects it (upstream's <c>MIN_RELEASE_RPC_MS</c>).</summary>
    private static readonly TimeSpan MinReleaseRpc = TimeSpan.FromSeconds(5);

    /// <summary>Reserve time <c>daemon stop</c> may need after a hung provider DELETE: graceful drain, then SIGTERM and SIGKILL (upstream's <c>STOP_RESERVE_MS</c>).</summary>
    private static readonly TimeSpan StopReserve = TimeSpan.FromSeconds(15);

    private readonly AgentDeviceLeaseOptions _options;
    private readonly ILeaseHost _host;
    private readonly TimeProvider _time;
    private readonly DeviceClientFactory _connect;
    private readonly ConcurrentDictionary<string, Held> _held = new(StringComparer.Ordinal);

    public AgentDeviceLeases(AgentDeviceLeaseOptions options)
        : this(options, LeaseDaemon.Instance) { }

    internal AgentDeviceLeases(
        AgentDeviceLeaseOptions options,
        ILeaseHost host,
        TimeProvider? time = null,
        DeviceClientFactory? connect = null
    )
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
        _host = host;
        _time = time ?? TimeProvider.System;
        _connect = connect ?? (static (session, connection) => DeviceClientConfig.For(session, connection).Connect());
    }

    /// <summary>Where one lease's daemon stands: RPC release moves <c>Held</c> to <c>SessionEnded</c>, stop moves it to <c>Stopped</c>, so a retry skips finished steps.</summary>
    private enum LeaseStage
    {
        Acquiring,
        Held,
        SessionEnded,
        Stopped,
    }

    /// <summary>One lease's daemon lifecycle.</summary>
    private sealed class Held(string directory, string stateDirectory, IReadOnlyDictionary<string, string?> environment)
    {
        public string Directory { get; } = directory;

        public string StateDirectory { get; } = stateDirectory;

        public IReadOnlyDictionary<string, string?> Environment { get; } = environment;

        /// <summary>Whether the daemon's start returned, so there is a daemon whose sessions its stop must confirm ended.</summary>
        public bool DaemonStarted { get; set; }

        public Func<Task>? StopHeartbeat { get; set; }

        public Task? Releasing { get; set; }

        public LeaseStage Stage { get; set; } = LeaseStage.Acquiring;

        /// <summary>The lease's scope, once granted.</summary>
        public JsonObject? Scope { get; set; }
    }

    public async Task<DeviceLease> AcquireAsync(
        DeviceRequest request,
        AgentDeviceLeaseRequest lease,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(lease);

        // The daemon the provider starts is the pinned release, and a client that speaks another would read it wrongly.
        if (request.AgentDeviceVersion != AgentDeviceVersion.Pinned)
        {
            throw new InvalidOperationException(
                $"The {_options.Label} provider starts agent-device {AgentDeviceVersion.Pinned}, but the engine asked for {request.AgentDeviceVersion}."
            );
        }

        cancellationToken.ThrowIfCancellationRequested();
        var directory = Directory.CreateTempSubdirectory($"e2e-{_options.Provider}-").FullName;
        var home = Path.Combine(directory, "home");
        var stateDirectory = _options.StateDir is { } shared
            // Expanded here, so a `~` directory is also where a failed start's daemon.json is looked for.
            ? AgentDeviceDaemon.ResolveStateDirectory(Path.Combine(shared, request.RunId, Path.GetFileName(directory)))
            : Path.Combine(directory, "state");
        var resource = new Held(directory, stateDirectory, DaemonEnvironment(request.Env, lease.Env, home));
        var leaseBackend = request.Platform == MobilePlatform.Ios ? "ios-instance" : "android-instance";
        var allocated = new JsonObject { ["platform"] = request.Platform.WireName(), ["target"] = "mobile" };
        if (lease.Selectors is { } selectors)
        {
            foreach (var (key, value) in selectors.ToJson())
            {
                allocated[key] = value?.DeepClone();
            }
        }

        string? id = null;
        try
        {
            if (lease.PrepareHome is { } prepareHome)
            {
                await prepareHome(home, cancellationToken).ConfigureAwait(false);
            }

            var allocate = new JsonObject
            {
                ["tenant"] = _options.Provider,
                ["runId"] = request.RunId,
                ["leaseBackend"] = leaseBackend,
                ["leaseProvider"] = _options.Provider,

                // Retain the provider lease when closeApp or cleanup closes the engine session.
                // The provider releases the lease at run end.
                ["retainOnClose"] = true,
            };
            foreach (var (key, value) in allocated)
            {
                allocate[key] = value?.DeepClone();
            }

            cancellationToken.ThrowIfCancellationRequested();
            await _host.EnsureDaemonAsync(resource.StateDirectory, resource.Environment).ConfigureAwait(false);
            resource.DaemonStarted = true;
            cancellationToken.ThrowIfCancellationRequested();
            var grant = await _host
                .AllocateLeaseAsync(resource.StateDirectory, allocate, _options.Label)
                .ConfigureAwait(false);
            id = grant.LeaseId;
            var scope = new JsonObject
            {
                ["tenant"] = grant.TenantId,
                ["runId"] = grant.RunId,
                ["leaseId"] = grant.LeaseId,
                ["leaseBackend"] = leaseBackend,
                ["leaseProvider"] = _options.Provider,
            };
            resource.Scope = scope;
            resource.Stage = LeaseStage.Held;
            _held[id] = resource;
            cancellationToken.ThrowIfCancellationRequested();
            if (!grant.RetainOnClose)
            {
                throw new InvalidOperationException(
                    $"agent-device did not acknowledge retainOnClose. Closing the engine session could end the {_options.Label} lease before run-end release"
                );
            }

            // The heartbeat's client is created with the state directory beside the scope.
            var heartbeatScope = new JsonObject { ["stateDir"] = resource.StateDirectory };
            foreach (var (key, value) in scope)
            {
                heartbeatScope[key] = value?.DeepClone();
            }

            resource.StopHeartbeat = await _host
                .StartHeartbeatAsync(heartbeatScope, request.Log, cancellationToken)
                .ConfigureAwait(false);
            request.Log($"lease {id}: {lease.Summary}");

            // The worker's client is created with these fields: the scope picks the lease. The selectors join it only when the lease named
            // them, so the worker's session matches the device it holds.
            var client = new JsonObject { ["stateDir"] = resource.StateDirectory };
            foreach (var (key, value) in scope)
            {
                client[key] = value?.DeepClone();
            }

            if (lease.Selectors is not null)
            {
                // The lease scope picks the one device the daemon holds, which a plugin may list under its own name, so the
                // device selector stays out of the client (upstream's `const { device: _device, ...clientSelectors } = allocated`).
                foreach (var (key, value) in allocated)
                {
                    if (key != "device")
                    {
                        client[key] = value?.DeepClone();
                    }
                }
            }

            var leased = new DeviceLease { Id = id, Client = client };
            return lease.InstallAppPath
                ? await InstallLeasedAppAsync(_connect, request, leased, cancellationToken).ConfigureAwait(false)
                : leased;
        }
        catch (Exception cause)
        {
            // The engine releases only leases AcquireAsync returned. Not the request's token: cleanup is owed after an interrupt too.
            using var cleanup = new CancellationTokenSource(DefaultReleaseBudget);
            try
            {
                await ReleaseAsync(id, resource, cleanup.Token, DefaultReleaseBudget).ConfigureAwait(false);
            }
            catch (Exception cleanupCause)
            {
                throw new AggregateException(
                    $"{_options.Label} lease failed: {cause.Message}; cleanup also failed: {cleanupCause.Message}",
                    cause,
                    cleanupCause
                );
            }

            throw;
        }
    }

    /// <summary>
    /// Installs the request's <c>AppPath</c> on a leased device through the lease's own daemon, and resolves to the lease with the app as
    /// <see cref="DeviceLease.InstalledApp"/>; without an <c>AppPath</c>, to the lease as it is (upstream's <c>installLeasedApp</c>). For a
    /// service whose devices start without the build: each lease uploads it. The install runs in a session of its own, closed before the
    /// worker opens its session on the device. A lease whose install throws is still the caller's to release.
    /// </summary>
    public static async Task<DeviceLease> InstallLeasedAppAsync(
        DeviceClientFactory connect,
        DeviceRequest request,
        DeviceLease lease,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(connect);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(lease);
        if (request.AppPath is not { } appPath)
        {
            return lease;
        }

        // Without a daemon address, the client selects the lease's stateDir instead of an ambient remote daemon.
        var installer = connect(
            $"e2e-install-{lease.Id}",
            new DeviceConnection { Client = lease.Client, Daemon = lease.Daemon }
        );
        try
        {
            var selection = DevicePool.DeviceSelectionFor(
                request.Platform,
                new SlotBinding { Device = lease.Device, DeviceId = lease.DeviceId }
            );
            var installed = await installer
                .CallAsync(
                    DeviceMethods.AppsInstall,
                    selection.ToArgs(
                        ("appPath", JsonValue.Create(appPath)),
                        ("app", request.App is null ? null : JsonValue.Create(request.App))
                    ),
                    cancellationToken
                )
                .ConfigureAwait(false);
            var identity = Text(installed?["bundleId"]) ?? Text(installed?["package"]) ?? Text(installed?["appId"]);
            var opensBy = identity
                ?? request.App
                ?? throw new EngineException(
                    EngineErrorCodes.EngineFailure,
                    $"installed {appPath}, but agent-device reported no bundle id or package for it, so nothing can open it: name the app with the target's `app.bundleId`",
                    retryable: false
                );
            return new DeviceLease
            {
                Id = lease.Id,
                Daemon = lease.Daemon,
                Client = lease.Client,
                Device = lease.Device,
                DeviceId = lease.DeviceId,
                InstalledApp = opensBy,
            };
        }
        finally
        {
            using var close = new CancellationTokenSource(TimeSpan.FromSeconds(10));

            // A failed close is not the caller's concern: the install's own outcome is (upstream's `.catch(() => {})`).
            await installer
                .CallAsync(DeviceMethods.SessionsClose, null, close.Token)
                .ContinueWith(
                    static _ => { },
                    CancellationToken.None,
                    TaskContinuationOptions.None,
                    TaskScheduler.Default
                )
                .ConfigureAwait(false);
        }
    }

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) && text.Length > 0 ? text : null;

    public async Task ReleaseAsync(DeviceLease lease, DeviceReleaseContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lease);
        if (_held.TryGetValue(lease.Id, out var resource))
        {
            await ReleaseAsync(lease.Id, resource, cancellationToken, context?.Timeout).ConfigureAwait(false);
        }
    }

    /// <summary>One release per lease, shared by every caller; a failed one may be tried again.</summary>
    private async Task ReleaseAsync(string? id, Held resource, CancellationToken cancellationToken, TimeSpan? timeout)
    {
        Task releasing;
        lock (resource)
        {
            releasing = resource.Releasing ??= Task.Run(
                () => StopAsync(id, resource, cancellationToken, timeout),
                CancellationToken.None
            );
        }

        try
        {
            await releasing.ConfigureAwait(false);
        }
        catch (Exception)
        {
            lock (resource)
            {
                if (ReferenceEquals(resource.Releasing, releasing))
                {
                    resource.Releasing = null;
                }
            }

            throw;
        }
    }

    private async Task StopAsync(string? id, Held resource, CancellationToken cancellationToken, TimeSpan? timeout)
    {
        if (resource.StopHeartbeat is { } stopHeartbeat)
        {
            await stopHeartbeat().ConfigureAwait(false);
        }

        if (resource.Stage != LeaseStage.Stopped)
        {
            await EndLeaseDaemonAsync(id, resource, cancellationToken, timeout).ConfigureAwait(false);
            resource.Stage = LeaseStage.Stopped;
        }

        // `daemon stop --clean` may have removed it already.
        if (Directory.Exists(resource.Directory))
        {
            _host.DeleteDirectory(resource.Directory);
        }

        if (id is not null)
        {
            _held.TryRemove(id, out _);
        }
    }

    /// <summary>
    /// The RPC's share of the cleanup budget (upstream's <c>releaseRpcBudgetMs</c>): above 30 s, keep the 18 s (default budget minus the RPC cap) stop reserve and give
    /// the rest to slow provider DELETEs. Zero when too little remains, or when the budget is unknown.
    /// </summary>
    private static TimeSpan ReleaseRpcBudget(TimeSpan? timeout)
    {
        if (timeout is not { } budget)
        {
            return TimeSpan.Zero;
        }

        var rpc = TimeSpan.FromTicks(
            Math.Max(
                Math.Min(ReleaseRpcTimeout.Ticks, (budget - StopReserve).Ticks),
                (budget - (DefaultReleaseBudget - ReleaseRpcTimeout)).Ticks
            )
        );
        return rpc >= MinReleaseRpc ? rpc : TimeSpan.Zero;
    }

    private async Task EndLeaseDaemonAsync(
        string? id,
        Held resource,
        CancellationToken cancellationToken,
        TimeSpan? timeout
    )
    {
        if (!resource.DaemonStarted)
        {
            await LeaseDaemon
                .StopAfterFailedStartAsync(
                    resource.StateDirectory,
                    token => _host.StopDaemonAsync(resource.StateDirectory, resource.Environment, token),
                    cancellationToken
                )
                .ConfigureAwait(false);
            return;
        }

        Exception? releaseError = null;
        var rpcBudget = ReleaseRpcBudget(timeout);
        if (resource.Stage == LeaseStage.Held && rpcBudget > TimeSpan.Zero && resource.Scope is { } scope)
        {
            // Reserve StopReserve for the stop so a hung provider DELETE never exhausts the token before `daemon stop` spawns and exits.
            using var rpcTimeout = new CancellationTokenSource(rpcBudget, _time);
            using var rpc = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, rpcTimeout.Token);
            try
            {
                if (await _host.ReleaseLeaseAsync(resource.StateDirectory, scope, rpc.Token).ConfigureAwait(false))
                {
                    resource.Stage = LeaseStage.SessionEnded;
                }
            }
            catch (Exception error)
            {
                releaseError = rpcTimeout.IsCancellationRequested
                    ? new TimeoutException(
                        $"Timed out after {(long)rpcBudget.TotalMilliseconds} ms waiting for lease RPC release",
                        error
                    )
                    : error;
            }
        }

        try
        {
            await _host
                .StopLeaseDaemonAsync(
                    resource.StateDirectory,
                    resource.Environment,
                    id,
                    _options.Label,
                    cancellationToken,
                    new StopLeaseDaemonOptions(resource.Stage == LeaseStage.SessionEnded)
                )
                .ConfigureAwait(false);
        }
        catch (Exception stopError)
            when (!(stopError is OperationCanceledException && cancellationToken.IsCancellationRequested))
        {
            // When the daemon died mid-run, StopLeaseDaemonAsync already reports the missing daemon for the lease.
            var daemonNotRunning =
                releaseError is AgentDeviceError { Details: { } details }
                && details.TryGetValue("reason", out var reason)
                && reason is "daemon-not-running";
            if (releaseError is not null && !daemonNotRunning)
            {
                throw new AggregateException(
                    $"{_options.Label} lease release failed: {releaseError.Message}; {stopError.Message}",
                    releaseError,
                    stopError
                );
            }

            throw;
        }

        // Warnings from leases.release mean agent-device already ran provider teardown and the service rejected it; daemon stop cannot retry it.
        if (releaseError is ProviderReleaseWarningError)
        {
            throw releaseError;
        }
    }

    /// <summary>
    /// The environment for a daemon in <paramref name="home"/>: the run's, with the service's credentials over it, and no daemon
    /// setting of the user's that would select a different daemon, home, or connection profile. The user's daemon policy stays, as
    /// it applies to the daemon and its clients alike.
    /// </summary>
    private static Dictionary<string, string?> DaemonEnvironment(
        IReadOnlyDictionary<string, string?> run,
        IReadOnlyDictionary<string, string> service,
        string home
    )
    {
        var result = new Dictionary<string, string?>(run, StringComparer.Ordinal);
        foreach (var (key, value) in service)
        {
            result[key] = value;
        }

        foreach (var key in result.Keys.ToArray())
        {
            if (key != "AGENT_DEVICE_DAEMON_POLICY" && key.StartsWith("AGENT_DEVICE_", StringComparison.Ordinal))
            {
                result.Remove(key);
            }
        }

        result["AGENT_DEVICE_HOME"] = home;
        return result;
    }
}
