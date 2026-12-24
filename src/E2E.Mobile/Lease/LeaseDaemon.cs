// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;

namespace E2E.Mobile.Lease;

/// <summary>Options for <c>StopLeaseDaemonAsync</c> and <c>AssertSessionsEnded</c> (upstream's <c>StopLeaseDaemonOptions</c>).</summary>
/// <param name="SessionEnded">True when <c>leases.release</c> already confirmed the daemon ended the lease's session.</param>
internal sealed record StopLeaseDaemonOptions(bool SessionEnded = false);

/// <summary>What the daemon granted (upstream's <c>LeaseGrant</c>).</summary>
internal sealed record LeaseGrant(string LeaseId, string TenantId, string RunId, bool RetainOnClose);

/// <summary>Thrown when <c>leases.release</c> ran provider teardown and the cloud service rejected or warned on it (upstream's <c>ProviderReleaseWarningError</c>).</summary>
internal sealed class ProviderReleaseWarningError(string message) : Exception(message);

/// <summary>
/// What a lease needs of the machine it runs on: the daemon beside it, its renewals, and its directory. A test swaps it for a fake.
/// .NET-only: upstream's tests replace the functions of <c>daemon.ts</c>, <c>heartbeat.ts</c>, and agent-device by mocking their modules.
/// </summary>
internal interface ILeaseHost
{
    /// <summary>
    /// Starts the daemon in <paramref name="stateDirectory"/> with <paramref name="environment"/> (upstream's <c>ensureDaemon</c>). It takes
    /// no token: a start that was abandoned half way could leave a daemon behind after its lease's cleanup ran.
    /// </summary>
    Task EnsureDaemonAsync(string stateDirectory, IReadOnlyDictionary<string, string?> environment);

    /// <summary>Allocates a lease from the daemon (upstream's <c>allocateLease</c>).</summary>
    Task<LeaseGrant> AllocateLeaseAsync(string stateDirectory, JsonObject allocate, string label);

    /// <summary>Stops the daemon and answers its shutdown report, as <c>daemon stop --json</c> prints it (upstream's <c>stopDaemon</c>).</summary>
    Task<string> StopDaemonAsync(
        string stateDirectory,
        IReadOnlyDictionary<string, string?> environment,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Releases <paramref name="scope"/> on an already running daemon without starting or replacing one, and returns whether the daemon
    /// confirmed it removed the lease record without provider cleanup warnings (upstream's <c>releaseLease</c>).
    /// </summary>
    Task<bool> ReleaseLeaseAsync(string stateDirectory, JsonObject scope, CancellationToken cancellationToken);

    /// <summary>Stops the daemon, which ends its leases' sessions, and throws unless it confirms they ended (upstream's <c>stopLeaseDaemon</c>).</summary>
    Task StopLeaseDaemonAsync(
        string stateDirectory,
        IReadOnlyDictionary<string, string?> environment,
        string? leaseId,
        string label,
        CancellationToken cancellationToken,
        StopLeaseDaemonOptions? options = null
    );

    /// <summary>Starts renewing the lease; the function it returns stops that and waits for it.</summary>
    Task<Func<Task>> StartHeartbeatAsync(JsonObject scope, Action<string> log, CancellationToken cancellationToken);

    void DeleteDirectory(string directory);
}

/// <summary>The real host (upstream's <c>daemon.ts</c>): a local agent-device daemon per lease, started with that lease's credentials alone.</summary>
internal sealed class LeaseDaemon : ILeaseHost
{
    /// <summary>The longest an allocation may take. The daemon bounds it too; this keeps a daemon that never answers from holding the run.</summary>
    private static readonly TimeSpan AllocateTimeout = TimeSpan.FromMinutes(15);

    private static readonly DeviceClientFactory Connect = static (session, connection) =>
        DeviceClientConfig.For(session, connection).Connect();

    public static LeaseDaemon Instance { get; } = new();

    /// <summary>
    /// Stops whatever daemon a failed start left registered in <paramref name="stateDirectory"/>, and does nothing when none registered
    /// (upstream's <c>stopAfterFailedStart</c>). Throws, naming the retained state, unless the daemon is gone.
    /// </summary>
    public static async Task StopAfterFailedStartAsync(
        string stateDirectory,
        Func<CancellationToken, Task<string>> stopDaemon,
        CancellationToken cancellationToken
    )
    {
        var registration = Path.Combine(stateDirectory, "daemon.json");
        try
        {
            if (!File.Exists(registration))
            {
                return;
            }

            var report = JsonNode.Parse(await stopDaemon(cancellationToken).ConfigureAwait(false));
            var stopped =
                Field(Field(report, "data"), "stopped") is JsonValue flag
                && flag.TryGetValue<bool>(out var value)
                && value;
            if (!stopped && File.Exists(registration))
            {
                throw new InvalidOperationException("A daemon is still registered");
            }
        }
        catch (Exception cause)
        {
            throw new InvalidOperationException(
                $"Could not confirm daemon exit: {cause.Message}. Retained state at {stateDirectory}",
                cause
            );
        }
    }

    public async Task EnsureDaemonAsync(string stateDirectory, IReadOnlyDictionary<string, string?> environment) =>
        await AgentDeviceDaemon.LocalAsync(stateDirectory, CancellationToken.None, environment).ConfigureAwait(false);

    /// <summary>
    /// Allocates a lease from the daemon in <paramref name="stateDirectory"/>. Not cancellable once it starts: an interrupted allocation can
    /// still grant a lease, which the caller then releases.
    /// </summary>
    public async Task<LeaseGrant> AllocateLeaseAsync(string stateDirectory, JsonObject allocate, string label)
    {
        using var bound = new CancellationTokenSource(AllocateTimeout);
        try
        {
            return await AllocateLeaseAsync(stateDirectory, allocate, Connect, bound.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException cause) when (bound.IsCancellationRequested)
        {
            throw new TimeoutException(
                $"{label} lease was not allocated within {AllocateTimeout.TotalMinutes:0} minutes",
                cause
            );
        }
    }

    /// <summary>Allocates a lease through a client of <paramref name="connect"/>, under the daemon's lease session.</summary>
    internal static async Task<LeaseGrant> AllocateLeaseAsync(
        string stateDirectory,
        JsonObject allocate,
        DeviceClientFactory connect,
        CancellationToken cancellationToken
    )
    {
        var client = connect(
            LeaseSessions.LeaseSession(stateDirectory),
            new DeviceConnection { Client = new JsonObject { ["stateDir"] = stateDirectory } }
        );
        var lease =
            await client
                .CallAsync(DeviceMethods.LeasesAllocate, (JsonObject)allocate.DeepClone(), cancellationToken)
                .ConfigureAwait(false) as JsonObject
            ?? throw new InvalidOperationException("agent-device returned no lease");
        return new LeaseGrant(
            Required(lease, "leaseId"),
            Required(lease, "tenantId"),
            Required(lease, "runId"),
            lease["retainOnClose"] is JsonValue retained && retained.TryGetValue<bool>(out var keep) && keep
        );
    }

    private static string Required(JsonObject lease, string name) =>
        Text(lease[name]) is { Length: > 0 } text
            ? text
            : throw new InvalidOperationException($"Invalid lease response from daemon: no {name}");

    public Task<string> StopDaemonAsync(
        string stateDirectory,
        IReadOnlyDictionary<string, string?> environment,
        CancellationToken cancellationToken
    ) => AgentDeviceDaemon.StopReportAsync(stateDirectory, environment, cancellationToken);

    public async Task<bool> ReleaseLeaseAsync(
        string stateDirectory,
        JsonObject scope,
        CancellationToken cancellationToken
    )
    {
        // Attach-only with empty remote fields reaches only this lease's daemon and never spawns a replacement.
        var settings = (JsonObject)scope.DeepClone();
        settings["stateDir"] = stateDirectory;
        var client = new DeviceClientConfig
        {
            Session = LeaseSessions.LeaseSession(stateDirectory),
            Settings = settings,
            DaemonBaseUrl = "",
            DaemonAuthToken = "",
            DaemonTransport = "auto",
            DaemonLifecycle = "attach",
        }.Connect();
        var response =
            await client
                .CallAsync(DeviceMethods.LeasesRelease, new JsonObject(), cancellationToken)
                .ConfigureAwait(false) as JsonObject;
        var released = response?["released"] is JsonValue flag && flag.TryGetValue<bool>(out var value) && value;
        var warnings = ReleaseWarnings(response?["provider"]);
        if (warnings.Count > 0)
        {
            throw new ProviderReleaseWarningError(string.Join("; ", warnings));
        }

        return released;
    }

    private static List<string> ReleaseWarnings(JsonNode? provider)
    {
        var messages = new List<string>();
        if (Field(provider, "warnings") is not JsonArray raw)
        {
            return messages;
        }

        foreach (var entry in raw)
        {
            if (Text(entry) is { Length: > 0 } plain)
            {
                messages.Add(plain);
                continue;
            }

            if (Text(Field(entry, "message")) is not { Length: > 0 } message)
            {
                continue;
            }

            messages.Add(Text(Field(entry, "code")) is { Length: > 0 } code ? $"{code}: {message}" : message);
        }

        return messages;
    }

    /// <summary>
    /// Stops the daemon, which releases its leases and so ends their sessions at the service, and throws unless it confirms they
    /// ended. <paramref name="leaseId"/> is the lease the daemon granted, when it granted one.
    /// </summary>
    public async Task StopLeaseDaemonAsync(
        string stateDirectory,
        IReadOnlyDictionary<string, string?> environment,
        string? leaseId,
        string label,
        CancellationToken cancellationToken,
        StopLeaseDaemonOptions? options = null
    )
    {
        var report = await StopDaemonAsync(stateDirectory, environment, cancellationToken).ConfigureAwait(false);
        AssertSessionsEnded(report, leaseId, label, options);
    }

    public Task<Func<Task>> StartHeartbeatAsync(
        JsonObject scope,
        Action<string> log,
        CancellationToken cancellationToken
    ) =>
        LeaseHeartbeat.StartAsync(
            scope,
            Connect,
            log,
            static (delay, token) => Task.Delay(delay, token),
            cancellationToken
        );

    public void DeleteDirectory(string directory) => Directory.Delete(directory, recursive: true);

    /// <summary>
    /// Throws unless <c>daemon stop --json</c> reports every session ended. A forced stop or a lost shutdown report comes back as
    /// <c>status: "unknown"</c> with <c>pending: null</c>: the session may still be running, and billed.
    /// <para>
    /// A granted lease also needs the report to list it as released. A daemon that is not running (<c>mode: "not-running"</c>)
    /// reports nothing pending and ends nothing: without a granted <paramref name="leaseId"/> and without
    /// <see cref="StopLeaseDaemonOptions.SessionEnded"/> it is accepted, and with a granted <paramref name="leaseId"/> it throws.
    /// Unless <see cref="StopLeaseDaemonOptions.SessionEnded"/> confirms an earlier <c>leases.release</c> already ended the session.
    /// </para>
    /// </summary>
    public static void AssertSessionsEnded(
        string stdout,
        string? leaseId,
        string label,
        StopLeaseDaemonOptions? options = null
    )
    {
        JsonNode? report;
        try
        {
            report = JsonNode.Parse(stdout);
        }
        catch (JsonException)
        {
            throw new InvalidOperationException(
                $"agent-device stopped without a readable shutdown report; {label} sessions may still be running"
            );
        }

        var sessionEnded = options?.SessionEnded == true;
        var data = Field(report, "data");
        var detail = SessionWarningsDetail(data);
        if (Text(Field(data, "mode")) == "not-running")
        {
            if (leaseId is null || sessionEnded)
            {
                return;
            }

            throw new InvalidOperationException(
                $"agent-device found no daemon running for lease {leaseId}, so nothing confirms its {label} session ended{detail}"
            );
        }

        var releases = Field(data, "providerReleases");
        var pending = Field(releases, "pending") as JsonArray;
        if (pending is { Count: > 0 })
        {
            throw new InvalidOperationException(
                $"agent-device stopped without ending {pending.Count} {label} session(s)"
            );
        }

        var status = Text(Field(releases, "status"));
        var reportComplete = status == "completed" && pending is not null;

        // If leases.release already ended the session, unpatched Windows daemon stop may still lack a shutdown report (status: "unknown").
        if (!reportComplete && !(sessionEnded && status == "unknown"))
        {
            throw new InvalidOperationException($"agent-device could not confirm its {label} sessions ended{detail}");
        }

        if (leaseId is null || sessionEnded)
        {
            return;
        }

        if (
            Field(releases, "released") is JsonArray released
            && released.Any(entry => Text(Field(entry, "leaseId")) == leaseId)
        )
        {
            return;
        }

        throw new InvalidOperationException(
            $"agent-device stopped without listing lease {leaseId} as released, so nothing confirms its {label} session ended{detail}"
        );
    }

    /// <summary>The shutdown report's warnings, appended to a thrown message as upstream does.</summary>
    private static string SessionWarningsDetail(JsonNode? data)
    {
        var warnings = Field(data, "warnings") is JsonArray list
            ? string.Join(' ', list.Select(Text).OfType<string>())
            : "";
        return warnings.Length == 0 ? "" : $": {warnings}";
    }

    /// <summary>A property of a parsed JSON value, or null when the value is not an object.</summary>
    private static JsonNode? Field(JsonNode? node, string key) => (node as JsonObject)?[key];

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
