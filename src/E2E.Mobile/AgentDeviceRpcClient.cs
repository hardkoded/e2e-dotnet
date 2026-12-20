// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace E2E.Mobile;

/// <summary>Where one agent-device daemon answers: its base URL and the bearer token it expects, when it wants one.</summary>
public sealed record DaemonEndpoint(Uri BaseUrl, string? Token);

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

        JsonNode? response;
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
