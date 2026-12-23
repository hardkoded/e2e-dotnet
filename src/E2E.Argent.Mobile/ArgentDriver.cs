// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Mobile;

namespace E2E.Argent.Mobile;

/// <summary>Starts the daemon in <paramref name="StateDir"/> from the lease's environment, and expects it to list device <paramref name="DeviceId"/> of <paramref name="Platform"/> (upstream's <c>DriverRequest</c>).</summary>
internal sealed record DriverRequest(string StateDir, MobilePlatform Platform, string DeviceId);

/// <summary>What the driver asks of agent-device: start the daemon of a state directory, and list its devices. A test swaps it for a fake (upstream's tests mock <c>ensureDaemon</c> and <c>createAgentDeviceClient</c> of the <c>agent-device</c> module).</summary>
internal interface IDriverClient
{
    Task EnsureDaemonAsync(
        string stateDirectory,
        IReadOnlyDictionary<string, string?> environment,
        CancellationToken cancellationToken
    );

    /// <summary>The ids of the platform's devices the daemon of <paramref name="stateDirectory"/> lists.</summary>
    Task<IReadOnlyList<string>> ListDeviceIdsAsync(
        string stateDirectory,
        MobilePlatform platform,
        CancellationToken cancellationToken
    );
}

/// <summary>
/// Starts the lease's agent-device daemon with the lease's environment (the shims on PATH and the argent-cloud session), and checks that
/// it lists the leased simulator (upstream's <c>driver.ts</c>, whose <c>start</c> is <see cref="StartAsync"/>). Upstream runs it in a child
/// Node process, so the runner's own environment stays untouched; the port starts the daemon through
/// <see cref="AgentDeviceDaemon.LocalAsync"/>, which already gives the daemon exactly the environment it is handed, so it runs in process
/// (.NET-only: no <c>driver.js</c> child, no IPC reply).
/// </summary>
internal static class ArgentDriver
{
    public static async Task StartAsync(
        DriverRequest request,
        IReadOnlyDictionary<string, string?> environment,
        CancellationToken cancellationToken,
        IDriverClient? client = null
    )
    {
        client ??= AgentDeviceDriverClient.Instance;
        try
        {
            // A client only attaches to a running daemon, so start it here.
            await client.EnsureDaemonAsync(request.StateDir, environment, cancellationToken).ConfigureAwait(false);
            var devices = await client
                .ListDeviceIdsAsync(request.StateDir, request.Platform, cancellationToken)
                .ConfigureAwait(false);
            if (!devices.Contains(request.DeviceId))
            {
                throw new InvalidOperationException(
                    $"agent-device does not list Argent Cloud device {request.DeviceId}; it lists {(devices.Count == 0 ? "nothing" : string.Join(", ", devices))}"
                );
            }
        }
        catch (Exception cause) when (cause is not OperationCanceledException and not InvalidOperationException)
        {
            throw new InvalidOperationException(Describe(cause), cause);
        }
    }

    /// <summary>The message, with agent-device's failure reason when it gives one (upstream's <c>describe</c>).</summary>
    internal static string Describe(Exception cause)
    {
        if (cause is not AgentDeviceError { Details: { } details })
        {
            return cause.Message;
        }

        var extra = new List<string>();
        foreach (var key in new[] { "reason", "startError", "startupError", "hint" })
        {
            if (details.TryGetValue(key, out var value) && value is not null)
            {
                extra.Add($"{key}: {(value is string text ? text : JsonSerializer.Serialize(value))}");
            }
        }

        return extra.Count == 0 ? cause.Message : $"{cause.Message} ({string.Join("; ", extra)})";
    }
}

/// <summary>The real agent-device behind <see cref="IDriverClient"/>.</summary>
internal sealed class AgentDeviceDriverClient : IDriverClient
{
    public static AgentDeviceDriverClient Instance { get; } = new();

    public async Task EnsureDaemonAsync(
        string stateDirectory,
        IReadOnlyDictionary<string, string?> environment,
        CancellationToken cancellationToken
    ) => await AgentDeviceDaemon.LocalAsync(stateDirectory, cancellationToken, environment).ConfigureAwait(false);

    public async Task<IReadOnlyList<string>> ListDeviceIdsAsync(
        string stateDirectory,
        MobilePlatform platform,
        CancellationToken cancellationToken
    )
    {
        var client = new DeviceClientConfig
        {
            Session = "e2e-argent-driver",
            Settings = new JsonObject { ["stateDir"] = stateDirectory },
            DaemonBaseUrl = "",
            DaemonAuthToken = "",
            DaemonTransport = "auto",
        }.Connect();
        var response = await client
            .CallAsync(
                DeviceMethods.DevicesList,
                new JsonObject { ["platform"] = platform == MobilePlatform.Ios ? "ios" : "android" },
                cancellationToken
            )
            .ConfigureAwait(false);
        var ids = new List<string>();
        if (response is JsonArray devices)
        {
            foreach (var device in devices)
            {
                if (
                    device is JsonObject { } entry
                    && entry["id"] is JsonValue id
                    && id.TryGetValue<string>(out var text)
                )
                {
                    ids.Add(text);
                }
            }
        }

        return ids;
    }
}
