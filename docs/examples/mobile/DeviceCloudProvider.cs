// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Mobile;
using E2E.Mobile.Lease;

namespace E2E.Docs.Examples.Mobile;

/// <summary>What <see cref="DeviceCloudProvider.CloudDevices"/> leases: a device of a cloud agent-device itself speaks to.</summary>
/// <param name="Provider">agent-device's name for the cloud.</param>
/// <param name="Plugin">The npm package of its agent-device plugin, such as <c>@agent-device/&lt;plugin&gt;</c> (upstream's <c>plugin</c>, the entry of the package).</param>
/// <param name="Device">The device, as the cloud's catalog names it.</param>
/// <param name="OsVersion">The device's OS version.</param>
/// <param name="App">The app to test, as the cloud names an uploaded build.</param>
public sealed record CloudDevicesOptions(string Provider, string Plugin, string Device, string OsVersion, string App);

/// <summary>
/// Upstream's <c>docs/examples/mobile/device-cloud-provider.ts</c>, which exports <c>cloudDevices</c>. C# has no free function, so
/// the holder is a static class (.NET-only name).
/// </summary>
public static class DeviceCloudProvider
{
    /// <summary>
    /// Leases devices from a device cloud agent-device itself speaks to. Each worker slot gets its own agent-device daemon, whose
    /// runtime for the cloud starts the session when the lease is allocated and ends it on release. <c>Provider</c> is agent-device's
    /// name for the cloud, and <c>Plugin</c> its agent-device plugin. <paramref name="leasesFactory"/> and
    /// <paramref name="pluginFactory"/> (.NET-only) make the leases and the plugin, so a test can stand in for the service.
    /// </summary>
    public static IDeviceProvider CloudDevices(
        CloudDevicesOptions options,
        Func<AgentDeviceLeaseOptions, IAgentDeviceLeases>? leasesFactory = null,
        Func<string, IAgentDevicePlugin>? pluginFactory = null
    )
    {
        var leases = (leasesFactory ?? (leaseOptions => new AgentDeviceLeases(leaseOptions)))(
            new AgentDeviceLeaseOptions { Provider = options.Provider, Label = options.Provider }
        );
        var plugin = (pluginFactory ?? (name => new AgentDevicePlugin(name)))(options.Plugin);
        return new CloudDeviceProvider(options, leases, plugin);
    }

    private sealed class CloudDeviceProvider(
        CloudDevicesOptions options,
        IAgentDeviceLeases leases,
        IAgentDevicePlugin plugin
    ) : IDeviceProvider
    {
        public string Name => options.Provider;

        public async Task<DeviceLease> AcquireAsync(DeviceRequest request, CancellationToken cancellationToken)
        {
            plugin.AssertVersion(request.AgentDeviceVersion);
            var token = request.Env.GetValueOrDefault("CLOUD_TOKEN");
            if (string.IsNullOrEmpty(token))
            {
                throw new InvalidOperationException("CLOUD_TOKEN is not set");
            }

            return await leases
                .AcquireAsync(
                    request,
                    new AgentDeviceLeaseRequest
                    {
                        // The daemon's runtime reads the credentials from its environment.
                        Env = new Dictionary<string, string> { ["CLOUD_TOKEN"] = token },
                        Selectors = new LeaseSelectors
                        {
                            Device = options.Device,
                            ProviderOsVersion = options.OsVersion,
                            ProviderApp = options.App,
                        },
                        Summary = $"{options.Device}, {request.Platform.WireName()} {options.OsVersion}",

                        // The daemon loads the plugin from a home of its own.
                        PrepareHome = plugin.PrepareHomeAsync,
                    },
                    cancellationToken
                )
                .ConfigureAwait(false);
        }

        public Task ReleaseAsync(
            DeviceLease lease,
            DeviceReleaseContext context,
            CancellationToken cancellationToken
        ) => leases.ReleaseAsync(lease, context, cancellationToken);
    }
}
