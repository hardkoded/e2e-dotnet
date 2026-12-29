// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace E2E.Mobile;

/// <summary>
/// What <see cref="MobileEngine"/>'s <c>Prepare</c> hands one worker's <c>Start</c> (upstream's <c>MobileResource</c>, <c>mobile/src/bindings.ts</c>): the run and
/// target the worker belongs to, the device and warmed session it drives, and the directory its storage receipts go in. The resource is the worker
/// data of a contract-v2 engine; nothing of it travels in the environment.
/// </summary>
public sealed record MobileResource
{
    /// <summary>The run <c>Prepare</c> bound the devices for. Upstream's <c>MobileResource.runId</c>.</summary>
    public required string RunId { get; init; }

    /// <summary>The target <c>Prepare</c> bound the devices for. Upstream's <c>MobileResource.targetName</c>.</summary>
    public required string TargetName { get; init; }

    /// <summary>
    /// The device, daemon, and client configuration this worker drives. Upstream's <c>MobileResource.binding</c>. Null for a worker started
    /// without prepare's data, which acquires a free device of its own: the port hands worker data to every worker, while upstream's resource
    /// is absent when nothing prepared it.
    /// </summary>
    public SlotBinding? Binding { get; init; }

    /// <summary>
    /// The agent-device session to resume, named after the run and slot. Upstream's <c>MobileResource.session</c>. Null alongside a null
    /// <see cref="Binding"/>, where the pool names the session itself.
    /// </summary>
    public string? Session { get; init; }

    /// <summary>
    /// The directory this worker keeps its storage cleanup receipts in, shared by replacement workers even if their temporary directories differ.
    /// Upstream's <c>MobileResource.receiptDir</c>.
    /// </summary>
    public string? ReceiptDir { get; init; }

    /// <summary>.NET-only: a token no other <c>launch()</c> host holds, which keeps two hosts of one target apart.</summary>
    public string? HostId { get; init; }

    /// <summary>.NET-only: the worker slot, the index of this worker's device among those <c>Prepare</c> bound.</summary>
    public int WorkerSlot { get; init; }

    // .NET-only: a record prints its members, and the binding holds the daemon's token and client configuration.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(
            CultureInfo.InvariantCulture,
            $"RunId = {RunId}, TargetName = {TargetName}, Session = {Session}, WorkerSlot = {WorkerSlot}"
        );
        return true;
    }
}

/// <summary>An agent-device daemon other than the local one.</summary>
/// <param name="BaseUrl">Base URL answering agent-device's <c>GET /health</c> and <c>POST /rpc</c>.</param>
/// <param name="AuthToken">Bearer token the daemon expects, when it wants one.</param>
public sealed record DeviceDaemon(string BaseUrl, string? AuthToken = null);

/// <summary>How a worker's agent-device client reaches its device: which daemon, and with what configuration.</summary>
public record DeviceConnection
{
    /// <summary>The agent-device daemon to connect to. Absent, the local one.</summary>
    public DeviceDaemon? Daemon { get; init; }

    /// <summary>
    /// Client configuration for that daemon: the lease scope a daemon resolves a hosted device by
    /// (<c>tenant</c>, <c>runId</c>, <c>leaseId</c>, <c>leaseBackend</c>, <c>leaseProvider</c>, <c>deviceKey</c>,
    /// <c>clientId</c>; every one the lease has must be here, as the daemon reads none from elsewhere), the
    /// <c>stateDir</c> of a daemon other than the default one, provider options. JSON data only, since it travels
    /// to the worker in the binding. <c>session</c>, <c>daemonBaseUrl</c>, <c>daemonAuthToken</c>, and
    /// <c>daemonTransport</c>, <c>coordinateUnit</c>, and <c>coordinateDensity</c> (the coordinates follow
    /// <see cref="MobileOptions.Coordinates"/>) are not part of it.
    /// </summary>
    public JsonObject? Client { get; init; }

    /// <summary>
    /// .NET-only: reach a daemon already running in the state directory and never start one, as the read-only listing of an attach needs.
    /// Not carried to a worker, and not part of a lease.
    /// </summary>
    internal bool AttachOnly { get; init; }

    /// <summary>
    /// .NET-only: how this connection reads the daemon's environment variables (<c>AGENT_DEVICE_STATE_DIR</c>,
    /// <c>AGENT_DEVICE_DAEMON_BASE_URL</c>, <c>AGENT_DEVICE_DAEMON_AUTH_TOKEN</c>), so a runtime whose environment tests
    /// script reaches the daemon its attach claims name. Null reads the process environment.
    /// </summary>
    internal Func<string, string?>? ReadEnvironment { get; init; }

    /// <summary>Whether the client made for this connection reaches only a daemon that already runs: a listing for an attach, or the worker of an attached session, whose daemon is the user's.</summary>
    internal bool ReachesRunningDaemonOnly => AttachOnly || this is SlotBinding { Attached: true };
}

/// <summary>What one worker slot drives. An empty binding leaves every choice to the local daemon.</summary>
public sealed record SlotBinding : DeviceConnection
{
    /// <summary>Device to select by name. Absent, <see cref="DeviceId"/> selects one, or the daemon picks a booted one.</summary>
    public string? Device { get; init; }

    /// <summary>Device to select by the id agent-device lists it under: a simulator UDID or an Android serial.</summary>
    public string? DeviceId { get; init; }

    /// <summary>App a provider already installed from <c>appPath</c>, so the worker installs nothing and opens this.</summary>
    public string? InstalledApp { get; init; }

    /// <summary>The id of the provider lease the slot rides, set only for a provider's lease.</summary>
    public string? LeaseId { get; init; }

    /// <summary>
    /// The agent-device session the slot drives, when it is not one the engine names itself: the open session an attached target runs in.
    /// Upstream's <c>SlotBinding.session</c>.
    /// </summary>
    public string? Session { get; init; }

    /// <summary>Whether <see cref="Session"/> is one the user opened and the run attached to: the engine never boots under it or closes it. Upstream's <c>SlotBinding.attached</c>.</summary>
    public bool Attached { get; init; }
}

/// <summary>
/// The device bindings of the mobile pool: the names a binding's device is known by, and the client configuration a binding may carry.
/// Upstream's <c>bindings.ts</c> helpers and types.
/// </summary>
public static class DeviceBindings
{
    /// <summary>
    /// Reserved for the engine and the daemon field, where a provider's value would be silently overruled, and for the coordinate unit and
    /// density, which follow <see cref="MobileOptions.Coordinates"/>.
    /// </summary>
    private static readonly HashSet<string> ReservedClientKeys = new(
        ["session", "daemonBaseUrl", "daemonAuthToken", "daemonTransport", "coordinateUnit", "coordinateDensity"],
        StringComparer.Ordinal
    );

    /// <summary>What a binding's device is known by to the pool: its id, else the name it was configured by. Upstream's <c>deviceKey</c>.</summary>
    internal static string? DeviceKey(SlotBinding? binding) => binding?.DeviceId ?? binding?.Device;

    /// <summary>A listed device's display name, with its id in parentheses when they differ. Upstream's <c>formatListedDevice</c>.</summary>
    internal static string FormatListedDevice(ListedDevice device) =>
        device.Name == device.Id ? device.Name : $"{device.Name} ({device.Id})";

    /// <summary>Simulator UDIDs compare case-insensitively. Android serials keep their original case. Upstream's <c>reservationId</c>.</summary>
    internal static string ReservationId(MobilePlatform platform, string id) =>
        platform == MobilePlatform.Ios && Udid.IsMatch(id) ? id.ToUpperInvariant() : id;

    /// <summary>An Apple simulator UDID. Upstream's <c>UDID</c>.</summary>
    private static readonly System.Text.RegularExpressions.Regex Udid = new(
        @"^[0-9A-F]{8}-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{12}\z",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase
            | System.Text.RegularExpressions.RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1)
    );

    /// <summary>What a binding calls its device in progress and error lines: the name, else the id, else nothing.</summary>
    public static string? DeviceLabel(SlotBinding? binding) => binding?.Device ?? binding?.DeviceId;

    /// <summary>
    /// The app a slot's <c>app.open()</c> launches: the target's bundle id, else the app
    /// the build <c>appPath</c> installed once the suite's <c>app.install()</c> (or a device provider) has.
    /// </summary>
    public static string? PinnedApp(MobileAppDeclaration app, string? installedApp) => app.BundleId ?? installedApp;

    /// <summary>Plain JSON data with none of the reserved keys: what is safe to send to a client and what the engine will not override.</summary>
    public static bool IsClientConfig(JsonObject? client) =>
        client is not null && client.All(pair => !ReservedClientKeys.Contains(pair.Key)) && IsJsonData(client);

    /// <summary>What survives serialization unchanged: a non-finite number would reach a client as null.</summary>
    private static bool IsJsonData(JsonNode? node) =>
        node switch
        {
            null => true,
            JsonObject obj => obj.All(pair => IsJsonData(pair.Value)),
            JsonArray array => array.All(IsJsonData),
            JsonValue value when value.TryGetValue<double>(out var number) => double.IsFinite(number),
            JsonValue => true,
            _ => false,
        };
}
