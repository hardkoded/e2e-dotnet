// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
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

    /// <summary>
    /// Leases one device for <paramref name="request"/>. <paramref name="cancellationToken"/> aborts on interrupt, or once another slot's
    /// <see cref="AcquireAsync"/> failed; acquiring has no budget of its own. Upstream's <c>acquire</c> with its <c>signal</c>.
    /// </summary>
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

    /// <summary>
    /// Optional storage hooks for leased devices: reads, replaces, and clears persisted app storage in the worker process that drives the
    /// lease. Upstream's optional <c>storage</c>, which a provider leaves out to declare none; the port's default answers null. A provider
    /// with storage must revoke the lease's access, then wipe app data before reuse, even if worker cleanup failed or is still in flight
    /// (upstream's note on <c>release</c>).
    /// </summary>
    IDeviceProviderStorage? Storage => null;
}

/// <summary>Context passed to a device provider's storage hooks in the worker process. Upstream's <c>DeviceStorageContext</c>.</summary>
public sealed record DeviceStorageContext
{
    /// <summary>Platform the leased device runs.</summary>
    public required MobilePlatform Platform { get; init; }

    /// <summary>Bundle id (iOS) or package name (Android) of the target app.</summary>
    public required string AppId { get; init; }

    /// <summary>The run id.</summary>
    public required string RunId { get; init; }

    /// <summary>The target the device serves.</summary>
    public required string TargetName { get; init; }

    /// <summary>The run's environment, as the worker received it.</summary>
    public required IReadOnlyDictionary<string, string?> Env { get; init; }

    /// <summary>Remaining budget for this storage operation (upstream's <c>timeoutMs</c>).</summary>
    public required TimeSpan Timeout { get; init; }

    /// <summary>Call before changing app storage so the engine invalidates stale screen references immediately (upstream's <c>onMutate</c>).</summary>
    public Action? OnMutate { get; init; }
}

/// <summary>
/// Optional storage hooks on an <see cref="IDeviceProvider"/>: reads, replaces, and clears an app's persisted storage on a leased device, in
/// the worker process that drives the lease. Mirrors <see cref="EngineStorage"/> (<c>Get</c>, <c>Set</c>) plus <c>Clear</c> for device reuse
/// across handles. Upstream's <c>DeviceProviderStorage</c>; its context's <c>signal</c> is the <see cref="CancellationToken"/> each call takes.
/// <list type="bullet">
/// <item><description><c>SetAsync</c> must replace the app's persisted storage wholesale (never merge).</description></item>
/// <item><description>Treat <see cref="EngineStorageData"/> as credentials. Never persist, cache, log, or echo storage bytes in error messages or diagnostics.</description></item>
/// <item><description>Like <c>RecordAsync</c>, these hooks must not rely on in-memory state <c>AcquireAsync</c> kept in the runner process.</description></item>
/// </list>
/// </summary>
public interface IDeviceProviderStorage
{
    /// <summary>Reads the app's persisted storage on <paramref name="lease"/>.</summary>
    Task<EngineStorageData> GetAsync(
        DeviceLease lease,
        DeviceStorageContext context,
        CancellationToken cancellationToken
    );

    /// <summary>Replaces the app's whole persisted storage on <paramref name="lease"/> with what <c>GetAsync</c> returned and leaves the app closed.</summary>
    Task SetAsync(
        DeviceLease lease,
        EngineStorageData storage,
        DeviceStorageContext context,
        CancellationToken cancellationToken
    );

    /// <summary>Clears the app's persisted storage on <paramref name="lease"/> so later handles start clean.</summary>
    Task ClearAsync(DeviceLease lease, DeviceStorageContext context, CancellationToken cancellationToken);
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

    /// <summary>
    /// Reads persisted storage from a storage-capable device provider for one leased device. Upstream's <c>getLeaseStorage</c>. Upstream's
    /// <c>asDeviceProvider</c> refuses a storage missing <c>get</c>, <c>set</c>, or <c>clear</c>; <see cref="IDeviceProviderStorage"/> has all three by type.
    /// </summary>
    public static async Task<EngineStorageData> GetLeaseStorageAsync(
        IDeviceProvider provider,
        DeviceLease lease,
        DeviceStorageContext context,
        CancellationToken cancellationToken
    )
    {
        var storage = StorageOf(provider);
        if (cancellationToken.IsCancellationRequested)
        {
            throw DeviceSupport.Cancelled($"storage read from device provider \"{provider.Name}\" cancelled");
        }

        EngineStorageData? captured;
        try
        {
            captured = await storage.GetAsync(lease, context, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            throw WrapLeaseStateError(provider, lease, "storage read", cause, cancellationToken);
        }

        return ValidateProviderState(provider, lease, captured);
    }

    /// <summary>Replaces persisted storage on a leased device through its storage-capable device provider. Upstream's <c>setLeaseStorage</c>.</summary>
    public static async Task SetLeaseStorageAsync(
        IDeviceProvider provider,
        DeviceLease lease,
        EngineStorageData state,
        DeviceStorageContext context,
        CancellationToken cancellationToken
    )
    {
        var storage = StorageOf(provider);
        if (cancellationToken.IsCancellationRequested)
        {
            throw DeviceSupport.Cancelled($"storage restore from device provider \"{provider.Name}\" cancelled");
        }

        try
        {
            await storage.SetAsync(lease, state, context, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            throw WrapLeaseStateError(provider, lease, "storage restore", cause, cancellationToken);
        }
    }

    /// <summary>Clears dirty persisted storage on a leased device through its storage-capable device provider. Upstream's <c>clearLeaseStorage</c>.</summary>
    public static async Task ClearLeaseStorageAsync(
        IDeviceProvider provider,
        DeviceLease lease,
        DeviceStorageContext context,
        CancellationToken cancellationToken
    )
    {
        var storage = StorageOf(provider);
        if (cancellationToken.IsCancellationRequested)
        {
            throw DeviceSupport.Cancelled($"storage cleanup from device provider \"{provider.Name}\" cancelled");
        }

        try
        {
            await storage.ClearAsync(lease, context, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception cause)
        {
            throw WrapLeaseStateError(provider, lease, "storage cleanup", cause, cancellationToken);
        }
    }

    private static IDeviceProviderStorage StorageOf(IDeviceProvider provider) =>
        provider.Storage
        ?? throw DeviceSupport.Unsupported($"device provider \"{provider.Name}\" implements no storage");

    /// <summary>Recognizes storage failures that keep their code: upstream's <c>storageErrorCode</c>.</summary>
    private static string StorageErrorCode(Exception cause) =>
        cause
            is EngineException
            {
                Code: EngineErrorCodes.InvalidState
                    or EngineErrorCodes.UnsupportedCapability
                    or EngineErrorCodes.OperationTimeout
                    or EngineErrorCodes.Cancelled
            } engine
            ? engine.Code
            : EngineErrorCodes.EngineFailure;

    /// <summary>Translates a provider state hook failure while preserving storage error codes and cancellation. Upstream's <c>wrapLeaseStateError</c>.</summary>
    private static Exception WrapLeaseStateError(
        IDeviceProvider provider,
        DeviceLease lease,
        string action,
        Exception cause,
        CancellationToken cancellationToken
    )
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return DeviceSupport.Cancelled($"{action} from device provider \"{provider.Name}\" cancelled");
        }

        var safeMessage = $"device provider \"{provider.Name}\" {action} failed for lease {lease.Id}";
        return cause is ConfigurationException { Code: "SESSION_INVALID" }
            ? new ConfigurationException("SESSION_INVALID", safeMessage)
            : new EngineException(StorageErrorCode(cause), safeMessage, retryable: false, cause);
    }

    /// <summary>An ISO-8601 date and time with a zone, matching <see cref="EngineStorageData.ExpiresAt"/>.</summary>
    private static readonly Regex IsoTime = new(
        @"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}(:\d{2}(\.\d+)?)?(Z|[+-]\d{2}:\d{2})\z",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1)
    );

    /// <summary>Validates an <see cref="EngineStorageData"/> returned by a device provider before handing it to the harness. Upstream's <c>validateProviderState</c>.</summary>
    private static EngineStorageData ValidateProviderState(
        IDeviceProvider provider,
        DeviceLease lease,
        EngineStorageData? value
    )
    {
        EngineException Invalid(string detail) =>
            new(
                EngineErrorCodes.EngineFailure,
                $"device provider \"{provider.Name}\" returned an invalid session state for lease {lease.Id}: {detail}",
                retryable: false
            );
        if (value is null)
        {
            throw Invalid("must return { data, expiresAt? }");
        }

        if (value.Data is null)
        {
            throw Invalid("data: expected bytes, received null");
        }

        if (
            value.ExpiresAt is { } expiresAt
            && (
                !IsoTime.IsMatch(expiresAt)
                || !DateTimeOffset.TryParse(expiresAt, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
            )
        )
        {
            throw Invalid("expiresAt must be a valid ISO-8601 timestamp");
        }

        return value;
    }
}
