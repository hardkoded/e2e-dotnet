// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using E2E.Mobile;

namespace E2E.Docs.Examples.Mobile;

/// <summary>What <see cref="HostedDevices.Create"/> leases from.</summary>
/// <param name="ServiceUrl">The base URL of the session API.</param>
/// <param name="Image">The device image the service starts.</param>
public sealed record HostedDevicesOptions(string ServiceUrl, string Image);

/// <summary>
/// Upstream's <c>docs/examples/mobile/device-provider.ts</c>, which exports <c>hostedDevices</c>. C# has no free function, so
/// the holder is a static class (.NET-only name). Leases devices from a service that starts an agent-device daemon per
/// session. Replace the three requests with your service's API.
/// </summary>
public static class HostedDevices
{
    /// <summary>Creates the provider (upstream's <c>hostedDevices</c>).</summary>
    public static IDeviceProvider Create(HostedDevicesOptions options, HttpClient? http = null) =>
        new HostedDeviceProvider(options, http ?? new HttpClient());

    private sealed class HostedDeviceProvider(HostedDevicesOptions options, HttpClient http) : IDeviceProvider
    {
        public string Name => "hosted-devices";

        public async Task<DeviceLease> AcquireAsync(DeviceRequest request, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(request.Env.GetValueOrDefault("DEVICE_SERVICE_TOKEN")))
            {
                throw new InvalidOperationException("DEVICE_SERVICE_TOKEN is not set");
            }

            var token = request.Env["DEVICE_SERVICE_TOKEN"]!;

            // If the run is cancelled during creation, we still need the session ID to stop it.
            cancellationToken.ThrowIfCancellationRequested();
            string id;
            using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60)))
            {
                using var create = new HttpRequestMessage(HttpMethod.Post, $"{options.ServiceUrl}/sessions")
                {
                    Content = JsonContent.Create(
                        new
                        {
                            platform = request.Platform.WireName(),
                            image = options.Image,
                            name = $"e2e {request.RunId} {request.TargetName} {request.Slot + 1}/{request.Slots}",
                        }
                    ),
                };
                create.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var created = await http.SendAsync(create, timeout.Token).ConfigureAwait(false);
                if (!created.IsSuccessStatusCode)
                {
                    throw new InvalidOperationException($"device service: HTTP {(int)created.StatusCode}");
                }

                id = (await created.Content.ReadFromJsonAsync<SessionId>(timeout.Token).ConfigureAwait(false))!.Id;
            }

            try
            {
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    using var poll = new HttpRequestMessage(HttpMethod.Get, $"{options.ServiceUrl}/sessions/{id}");
                    poll.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    using var response = await http.SendAsync(poll, cancellationToken).ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new InvalidOperationException($"device service: HTTP {(int)response.StatusCode}");
                    }

                    var session = (
                        await response.Content.ReadFromJsonAsync<Session>(cancellationToken).ConfigureAwait(false)
                    )!;
                    if (session.Status == "ready" && session.DaemonUrl is not null)
                    {
                        if (session.ViewerUrl is not null)
                        {
                            request.Log($"watch at {session.ViewerUrl}");
                        }

                        return new DeviceLease
                        {
                            Id = id,
                            Daemon = new DeviceDaemon(session.DaemonUrl, session.DaemonToken),
                        };
                    }

                    if (session.Status != "starting")
                    {
                        throw new InvalidOperationException($"device service: session {id} is {session.Status}");
                    }

                    await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken).ConfigureAwait(false);
                }
            }
            catch (Exception cause)
            {
                // Until AcquireAsync returns a lease, the engine cannot call ReleaseAsync for this session. The caller's
                // token may be cancelled already, so the stop gets a token of its own.
                try
                {
                    await StopAsync(id, token, TimeSpan.FromSeconds(30), CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception cleanup)
                {
                    throw new AggregateException(
                        $"{cause.Message}{Environment.NewLine}{cleanup.Message}",
                        cause,
                        cleanup
                    );
                }

                throw;
            }
        }

        public Task ReleaseAsync(
            DeviceLease lease,
            DeviceReleaseContext context,
            CancellationToken cancellationToken
        ) => StopAsync(lease.Id, context.Env.GetValueOrDefault("DEVICE_SERVICE_TOKEN") ?? "", null, cancellationToken);

        private async Task StopAsync(string id, string token, TimeSpan? timeout, CancellationToken cancellationToken)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            if (timeout is { } budget)
            {
                limit.CancelAfter(budget);
            }

            using var stop = new HttpRequestMessage(HttpMethod.Post, $"{options.ServiceUrl}/sessions/{id}/stop");
            stop.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await http.SendAsync(stop, limit.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"could not stop session {id}: HTTP {(int)response.StatusCode}");
            }
        }

        private sealed record SessionId([property: JsonPropertyName("id")] string Id);

        private sealed record Session(
            [property: JsonPropertyName("status")] string Status,
            [property: JsonPropertyName("daemonUrl")] string? DaemonUrl,
            [property: JsonPropertyName("daemonToken")] string? DaemonToken,
            [property: JsonPropertyName("viewerUrl")] string? ViewerUrl
        );
    }
}
