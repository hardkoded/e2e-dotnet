// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace E2E.Mobile;

/// <summary>
/// Where one agent-device daemon answers: its base URL and the bearer token it expects, when it wants one. A daemon
/// whose metadata advertises agent-device's socket transport (<see cref="SocketPort"/>) answers newline-delimited JSON
/// on the TCP loopback port instead of HTTP; <see cref="BaseUrl"/> still names its loopback origin.
/// </summary>
public sealed record DaemonEndpoint(Uri BaseUrl, string? Token)
{
    /// <summary>The TCP loopback port of the daemon's socket transport, when that is how it answers; null for HTTP.</summary>
    public int? SocketPort { get; init; }

    /// <summary>The capabilities the daemon's <c>daemon.json</c> declared, when the endpoint was read from one.</summary>
    public IReadOnlyList<string>? Capabilities { get; init; }
}

/// <summary>
/// The client for an agent-device daemon over HTTP JSON-RPC 2.0: <c>POST /rpc</c> with method
/// <c>agent_device.command</c> and params <c>{ session, command, positionals, flags, meta }</c>, answered by
/// <c>{ ok, data }</c> or by a JSON-RPC error whose <c>data</c> carries the daemon's code, hint, and details.
/// The protocol is not a documented public one: it was read from agent-device's code and checked against a running
/// 0.21.22 daemon (<c>GET /health</c>, <c>devices</c>, <c>boot</c>, <c>close</c>, <c>session_list</c>, <c>prepare</c>,
/// <c>snapshot</c>). It can change between versions, so <see cref="AgentDeviceVersion.Pinned"/> is exact.
/// </summary>
public sealed class AgentDeviceRpcClient : IDeviceClient
{
    /// <summary>
    /// The client settings the daemon reads as the lease scope of a command, from <c>meta</c> only: agent-device's own
    /// client sends exactly these, and without the backend and provider it scopes a command to the default backend.
    /// </summary>
    private static readonly string[] LeaseMetaKeys =
    [
        "tenant",
        "runId",
        "leaseId",
        "leaseBackend",
        "leaseProvider",
        "deviceKey",
        "clientId",
        "sessionIsolation",
    ];

    private readonly string _session;
    private readonly JsonObject _settings;
    private readonly Func<CancellationToken, Task<DaemonEndpoint>> _endpoint;
    private readonly HttpClient _http;
    private readonly object _gate = new();
    private Task<bool>? _convertsDp;
    private int _requests;

    /// <summary>
    /// <c>dp</c> to ask the daemon for density-independent pixels on every command (<c>meta.coordinateUnit</c>), which a daemon that does not
    /// report the <c>android-dp-coordinates</c> capability in its health check cannot answer: the client then refuses every command, unsent, with
    /// <see cref="DeviceErrors.DpUnsupportedReason"/>. Null leaves the unit unset. Upstream's <c>coordinateUnit</c> client setting.
    /// </summary>
    internal string? CoordinateUnit { get; set; }

    /// <param name="session">The agent-device session every command runs under.</param>
    /// <param name="settings">The client configuration of a lease (<see cref="DeviceConnection.Client"/>): flags every command carries.</param>
    /// <param name="endpoint">Resolves the daemon, once, on the first call: a local daemon may need starting.</param>
    /// <param name="http">The transport. Its timeout must be infinite: the daemon and the caller's token bound each command.</param>
    public AgentDeviceRpcClient(
        string session,
        JsonObject? settings,
        Func<CancellationToken, Task<DaemonEndpoint>> endpoint,
        HttpClient http
    )
    {
        _session = session;
        _settings = settings is null ? new JsonObject() : (JsonObject)settings.DeepClone();
        _settings.Remove("stateDir");
        _endpoint = endpoint;
        _http = http;
    }

    public async Task<JsonNode?> CallAsync(string method, JsonObject? options, CancellationToken cancellationToken)
    {
        var command = DeviceCommands.Translate(method, options);
        var endpoint = await _endpoint(cancellationToken).ConfigureAwait(false);
        if (CoordinateUnit == "dp" && !await ConvertsDpAsync(endpoint, cancellationToken).ConfigureAwait(false))
        {
            throw new AgentDeviceError(
                "UNSUPPORTED_OPERATION",
                "the daemon does not support dp coordinates",
                new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["reason"] = DeviceErrors.DpUnsupportedReason,
                }
            );
        }

        if (IsIosAllPermissions(method, options))
        {
            return await GrantOrDenyAllIosPermissionsAsync(method, options!, endpoint, cancellationToken)
                .ConfigureAwait(false);
        }

        return await SendAsync(method, command, endpoint, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// True for the <c>settings.update</c> that grants, denies, or resets every permission of an iOS app. agent-device 0.22 expands
    /// <c>all</c> into one <c>simctl privacy</c> call per service in its daemon; the pinned 0.21.36 daemon hands <c>all</c> to simctl in
    /// one call, which current iOS runtimes leave without some services (microphone among them), so the client does the expansion.
    /// </summary>
    private static bool IsIosAllPermissions(string method, JsonObject? options) =>
        method == DeviceMethods.SettingsUpdate
        && options?["setting"] is JsonValue setting
        && setting.TryGetValue<string>(out var name)
        && name == "permission"
        && options["permission"] is JsonValue permission
        && permission.TryGetValue<string>(out var target)
        && target == "all"
        && options["platform"] is JsonValue platform
        && platform.TryGetValue<string>(out var platformName)
        && platformName == "ios";

    /// <summary>
    /// The privacy services agent-device 0.22.9 sets for an iOS simulator <c>all</c> grant, in its order; <c>photos-add</c> joins on
    /// revoke, and <c>reset</c> stays one simctl call.
    /// </summary>
    private static readonly string[] IosAllPermissions =
    [
        "calendar",
        "camera",
        "contacts",
        "location-always",
        "media-library",
        "microphone",
        "motion",
        "notifications",
        "photos",
        "reminders",
        "siri",
    ];

    private static readonly string[] IosAllRevokePermissions = [.. IosAllPermissions, "photos-add"];

    /// <summary>
    /// Grants or denies each iOS simulator privacy service one <c>settings.update</c> at a time, skipping a service the runtime refuses
    /// (<c>notifications</c> on current runtimes), as agent-device 0.22.9 does for <c>all</c>. Resolves to the same
    /// <c>{ permission: 'all', permissions, warnings }</c> shape its daemon returns.
    /// </summary>
    private async Task<JsonNode?> GrantOrDenyAllIosPermissionsAsync(
        string method,
        JsonObject options,
        DaemonEndpoint endpoint,
        CancellationToken cancellationToken
    )
    {
        if (options["state"] is not JsonValue stateNode || !stateNode.TryGetValue<string>(out var state))
        {
            return await SendAsync(method, DeviceCommands.Translate(method, options), endpoint, cancellationToken)
                .ConfigureAwait(false);
        }

        var services =
            state == "grant" ? IosAllPermissions
            : state is "deny" or "revoke" ? IosAllRevokePermissions
            : null;
        if (services is null)
        {
            return await SendAsync(method, DeviceCommands.Translate(method, options), endpoint, cancellationToken)
                .ConfigureAwait(false);
        }
        var granted = new JsonArray();
        var warnings = new JsonArray();
        AgentDeviceError? last = null;
        foreach (var service in services)
        {
            var single = (JsonObject)options.DeepClone();
            single["permission"] = service;
            try
            {
                await SendAsync(method, DeviceCommands.Translate(method, single), endpoint, cancellationToken)
                    .ConfigureAwait(false);
                granted.Add(service);
            }
            catch (AgentDeviceError error) when (DeviceErrors.IsIosSimulatorPrivacyRefusal(error))
            {
                last = error;
                warnings.Add($"Skipped {service}: this iOS runtime does not let simctl privacy change it.");
            }
            catch (AgentDeviceError error) when (granted.Count > 0)
            {
                // The services already changed stay applied, as agent-device 0.22.9 reports on a partial failure.
                var details = error.Details is null
                    ? new Dictionary<string, object?>(StringComparer.Ordinal)
                    : new Dictionary<string, object?>(error.Details, StringComparer.Ordinal);
                details["permissions"] = granted.Select(item => item!.GetValue<string>()).ToArray();
                throw new AgentDeviceError(error.Code, error.Message, details, error);
            }
        }

        if (granted.Count == 0)
        {
            throw last ?? new AgentDeviceError("COMMAND_FAILED", "No iOS simulator privacy service could be changed.");
        }

        var result = new JsonObject { ["permission"] = "all", ["permissions"] = granted };
        if (warnings.Count > 0)
        {
            result["warnings"] = warnings;
        }

        return result;
    }

    private async Task<JsonNode?> SendAsync(
        string method,
        DeviceCommand command,
        DaemonEndpoint endpoint,
        CancellationToken cancellationToken
    )
    {
        var flags = (JsonObject)_settings.DeepClone();
        foreach (var (key, value) in command.Flags)
        {
            flags[key] = value?.DeepClone();
        }

        var requestId = $"e2e-{Guid.NewGuid():N}"[..20];
        var lease = DeviceCommands.IsLease(command.Name);
        var meta = new JsonObject { ["requestId"] = requestId };
        if (CoordinateUnit is { } unit)
        {
            meta["coordinateUnit"] = unit;
        }

        foreach (var key in LeaseMetaKeys)
        {
            if (_settings[key] is { } value)
            {
                meta[key == "tenant" ? "tenantId" : key] = value.DeepClone();
            }
        }

        JsonNode? response;
        if (endpoint.SocketPort is { } socketPort)
        {
            response = await SendSocketAsync(command, endpoint, socketPort, flags, meta, cancellationToken)
                .ConfigureAwait(false);
        }
        else
        {
            JsonObject parameters;
            if (lease)
            {
                parameters = DeviceCommands.LeaseParameters(command, _settings, _session);
            }
            else
            {
                parameters = new JsonObject
                {
                    ["session"] = _session,
                    ["command"] = command.Name,
                    ["positionals"] = new JsonArray([
                        .. command.Positionals.Select(text => (JsonNode?)JsonValue.Create(text)),
                    ]),
                };
                if (command.Input is { } input)
                {
                    parameters["input"] = input;
                }

                parameters["flags"] = flags;
                parameters["meta"] = meta;
            }

            var request = new JsonObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = Interlocked.Increment(ref _requests),
                ["method"] = command.RpcMethod,
                ["params"] = parameters,
            };
            using var message = new HttpRequestMessage(
                HttpMethod.Post,
                new Uri(endpoint.BaseUrl.AbsoluteUri.TrimEnd('/') + "/rpc")
            )
            {
                Content = new StringContent(request.ToJsonString(), Encoding.UTF8, "application/json"),
            };
            if (!string.IsNullOrEmpty(endpoint.Token))
            {
                message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", endpoint.Token);
            }

            try
            {
                using var reply = await _http.SendAsync(message, cancellationToken).ConfigureAwait(false);
                var text = await reply.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                response = JsonNode.Parse(text);
            }
            catch (Exception cause) when (cause is HttpRequestException or JsonException)
            {
                throw new AgentDeviceError("COMMAND_FAILED", $"Daemon request failed: {cause.Message}", inner: cause);
            }
        }

        return ReadDaemonResponse(response, method);
    }

    /// <summary>
    /// Sends one request over agent-device's socket transport: newline-delimited JSON on the daemon's TCP loopback port,
    /// with the token in the request itself (agent-device's <c>DaemonRequest</c>). Progress lines are skipped and a
    /// response envelope is unwrapped, as agent-device's own client does; the raw <c>{ ok, data }</c> or
    /// <c>{ ok: false, error }</c> answer is returned wrapped under <c>result</c> for <see cref="ReadDaemonResponse"/>.
    /// </summary>
    private async Task<JsonNode?> SendSocketAsync(
        DeviceCommand command,
        DaemonEndpoint endpoint,
        int socketPort,
        JsonObject flags,
        JsonObject meta,
        CancellationToken cancellationToken
    )
    {
        var request = new JsonObject
        {
            ["session"] = DeviceCommands.IsLease(command.Name) ? "default" : _session,
            ["command"] = command.Name,
            ["positionals"] = new JsonArray([.. command.Positionals.Select(text => (JsonNode?)JsonValue.Create(text))]),
        };
        if (!string.IsNullOrEmpty(endpoint.Token))
        {
            request["token"] = endpoint.Token;
        }

        if (command.Input is { } input)
        {
            request["input"] = input.DeepClone();
        }

        request["flags"] = flags;
        request["meta"] = meta;

        try
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            await socket
                .ConnectAsync(new IPEndPoint(IPAddress.Loopback, socketPort), cancellationToken)
                .ConfigureAwait(false);
            using var stream = new NetworkStream(socket, ownsSocket: false);
            var bytes = Encoding.UTF8.GetBytes(request.ToJsonString() + "\n");
            await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);

            using var reader = new StreamReader(
                stream,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                detectEncodingFromByteOrderMarks: false,
                bufferSize: 4096,
                leaveOpen: true
            );
            while (true)
            {
                var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (line is null)
                {
                    throw new AgentDeviceError("COMMAND_FAILED", "Daemon closed the socket without answering.");
                }

                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                JsonNode? answer;
                try
                {
                    answer = JsonNode.Parse(line);
                }
                catch (JsonException cause)
                {
                    throw new AgentDeviceError(
                        "COMMAND_FAILED",
                        $"Daemon returned an invalid socket response: {cause.Message}",
                        inner: cause
                    );
                }

                if (answer is JsonObject envelope)
                {
                    var type = Text(envelope["type"]);
                    if (type == "progress")
                    {
                        continue;
                    }

                    if (type == "response" && envelope["response"] is JsonObject wrapped)
                    {
                        answer = wrapped;
                    }
                }

                return new JsonObject { ["result"] = answer?.DeepClone() };
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception cause) when (cause is SocketException or IOException or OperationCanceledException)
        {
            throw new AgentDeviceError("COMMAND_FAILED", $"Daemon request failed: {cause.Message}", inner: cause);
        }
    }

    /// <summary>The answer of a daemon request, whether it came over HTTP JSON-RPC or the socket transport.</summary>
    private JsonNode? ReadDaemonResponse(JsonNode? response, string method)
    {
        if (response?["error"] is JsonObject error)
        {
            throw ToError(error["data"] as JsonObject, error["message"]?.GetValue<string>());
        }

        var result =
            response?["result"] as JsonObject
            ?? throw new AgentDeviceError(
                "COMMAND_FAILED",
                "Daemon returned a response with neither a result nor an error."
            );
        if (result["ok"] is JsonValue ok && ok.TryGetValue<bool>(out var succeeded) && !succeeded)
        {
            throw ToError(result["error"] as JsonObject, null);
        }

        var data = result["data"];
        return method switch
        {
            DeviceMethods.DevicesList => (data as JsonObject)?["devices"] as JsonArray ?? [],
            DeviceMethods.SessionsList => (data as JsonObject)?["sessions"] as JsonArray ?? [],
            DeviceMethods.AppsList => (data as JsonObject)?["apps"] as JsonArray ?? data as JsonArray ?? [],
            DeviceMethods.LeasesAllocate or DeviceMethods.LeasesHeartbeat => (data as JsonObject)?["lease"]
                as JsonObject
                ?? throw new AgentDeviceError("COMMAND_FAILED", "Invalid lease response from daemon"),
            _ => data ?? new JsonObject(),
        };
    }

    /// <summary>
    /// Whether the daemon reports it converts Android coordinates to dp: <c>android-dp-coordinates</c> among the <c>capabilities</c> of
    /// <c>GET /health</c>, asked once per client. A health check that fails is asked again on the next command.
    /// </summary>
    private Task<bool> ConvertsDpAsync(DaemonEndpoint endpoint, CancellationToken cancellationToken)
    {
        Task<bool> asked;
        lock (_gate)
        {
            if (_convertsDp is null || _convertsDp.IsFaulted || _convertsDp.IsCanceled)
            {
                _convertsDp = ReadDpCapabilityAsync(endpoint);
            }

            asked = _convertsDp;
        }

        return asked.WaitAsync(cancellationToken);
    }

    private async Task<bool> ReadDpCapabilityAsync(DaemonEndpoint endpoint)
    {
        if (endpoint.SocketPort is not null)
        {
            // The socket transport has no GET /health: agent-device publishes the capabilities in daemon.json.
            return endpoint.Capabilities?.Contains(DpCapability, StringComparer.Ordinal) == true;
        }

        using var message = new HttpRequestMessage(
            HttpMethod.Get,
            new Uri(endpoint.BaseUrl.AbsoluteUri.TrimEnd('/') + "/health")
        );
        if (!string.IsNullOrEmpty(endpoint.Token))
        {
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", endpoint.Token);
        }

        // The answer is shared by every caller of this client, so no caller's token cancels it; this bound does.
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            using var reply = await _http.SendAsync(message, bound.Token).ConfigureAwait(false);
            reply.EnsureSuccessStatusCode();
            var health = JsonNode.Parse(await reply.Content.ReadAsStringAsync(bound.Token).ConfigureAwait(false));
            return health?["capabilities"] is JsonArray capabilities
                && capabilities.Any(item => Text(item) == DpCapability);
        }
        catch (Exception cause) when (cause is HttpRequestException or JsonException or OperationCanceledException)
        {
            throw new AgentDeviceError("COMMAND_FAILED", $"Daemon request failed: {cause.Message}", inner: cause);
        }
    }

    /// <summary>The capability a daemon reports in its health check when it converts Android coordinates to dp (agent-device 0.21.47 and newer).</summary>
    private const string DpCapability = "android-dp-coordinates";

    /// <summary>
    /// The daemon's error as agent-device's client raises it: its code and message, and the details it declared with
    /// the hint, diagnostic id, and log path folded in.
    /// </summary>
    private static AgentDeviceError ToError(JsonObject? data, string? fallbackMessage)
    {
        var code = Text(data?["code"]) ?? "COMMAND_FAILED";
        var message = Text(data?["message"]) ?? fallbackMessage ?? "The daemon reported a failure.";
        var details = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (data?["details"] is JsonObject declared)
        {
            foreach (var (key, value) in declared)
            {
                details[key] = Plain(value);
            }
        }

        foreach (var key in new[] { "hint", "diagnosticId", "logPath", "retriable", "supportedOn" })
        {
            if (data?[key] is { } value)
            {
                details[key] = Plain(value);
            }
        }

        return new AgentDeviceError(code, message, details) { Reported = true };
    }

    private static string? Text(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    /// <summary>A JSON value as the plain object a details bag holds: strings, numbers, booleans stay, anything nested stays a node.</summary>
    private static object? Plain(JsonNode? node)
    {
        if (node is not JsonValue value)
        {
            return node;
        }

        // Each return is written out: a switch expression here would infer JsonNode's common type and box strings through its
        // implicit JsonValue conversion, leaving the details as JSON nodes.
        return value.GetValueKind() switch
        {
            JsonValueKind.String => (object)value.GetValue<string>(),
            JsonValueKind.Number => value.GetValue<double>(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Null => null,
            _ => value,
        };
    }
}
