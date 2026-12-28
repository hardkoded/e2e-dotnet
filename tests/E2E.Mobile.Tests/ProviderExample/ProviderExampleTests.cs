// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Docs.Examples.Mobile;
using E2E.Mobile.Lease;

namespace E2E.Mobile.Tests.ProviderExample;

/// <summary>
/// Ports <c>packages/mobile/tests/unit/provider-example.test.ts</c>: the example's <c>cloudDevices</c> against stubbed leases and a
/// stubbed plugin.
/// </summary>
public sealed class ProviderExampleTests
{
    private static readonly CloudDevicesOptions Options = new(
        "cloud",
        "@agent-device/cloud",
        "iPhone 16",
        "18",
        "cloud://APP"
    );

    private readonly FakeLeases _leases = new();
    private readonly FakePlugin _plugin = new();
    private readonly List<AgentDeviceLeaseOptions> _leaseOptions = [];
    private readonly List<string> _pluginNames = [];

    private IDeviceProvider CloudDevices() =>
        DeviceCloudProvider.CloudDevices(
            Options,
            leaseOptions =>
            {
                _leaseOptions.Add(leaseOptions);
                return _leases;
            },
            name =>
            {
                _pluginNames.Add(name);
                return _plugin;
            }
        );

    private static DeviceRequest Request(IReadOnlyDictionary<string, string?> env) =>
        new()
        {
            Platform = MobilePlatform.Ios,
            RunId = "run-1",
            TargetName = "ios",
            Slot = 0,
            Slots = 1,
            AgentDeviceVersion = "0.22.0",
            ProjectRoot = "/project",
            Env = env,
            Log = _ => { },
        };

    private static Dictionary<string, string?> TokenEnv() => new() { ["CLOUD_TOKEN"] = "token" };

    [Fact]
    public async Task Checks_the_plugin_version_leases_with_the_token_the_selectors_a_summary_and_the_plugin_home_and_releases_through_the_same_leases()
    {
        var cloud = CloudDevices();
        Assert.Equal(new AgentDeviceLeaseOptions { Provider = "cloud", Label = "cloud" }, Assert.Single(_leaseOptions));
        Assert.Equal("@agent-device/cloud", Assert.Single(_pluginNames));

        var request = Request(TokenEnv());
        var lease = await cloud.AcquireAsync(request, CancellationToken.None);

        Assert.Equal("0.22.0", Assert.Single(_plugin.Versions));
        var (acquired, allocation) = Assert.Single(_leases.Acquired);
        Assert.Same(request, acquired);
        Assert.Equal(new Dictionary<string, string> { ["CLOUD_TOKEN"] = "token" }, allocation.Env);
        Assert.Equal(
            new LeaseSelectors
            {
                Device = "iPhone 16",
                ProviderOsVersion = "18",
                ProviderApp = "cloud://APP",
            },
            allocation.Selectors
        );
        Assert.Equal("iPhone 16, ios 18", allocation.Summary);
        Assert.Equal(_plugin.PrepareHomeAsync, allocation.PrepareHome);
        Assert.False(allocation.InstallAppPath);

        var context = new DeviceReleaseContext
        {
            RunId = "run-1",
            TargetName = "ios",
            Env = request.Env,
            Log = request.Log,
        };
        await cloud.ReleaseAsync(lease, context, CancellationToken.None);
        var (released, releasedWith) = Assert.Single(_leases.Released);
        Assert.Same(lease, released);
        Assert.Same(context, releasedWith);
    }

    [Fact]
    public async Task Leases_nothing_without_a_token()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CloudDevices().AcquireAsync(Request(new Dictionary<string, string?>()), CancellationToken.None)
        );

        Assert.Contains("CLOUD_TOKEN is not set", error.Message, StringComparison.Ordinal);
        Assert.Empty(_leases.Acquired);
    }

    private sealed class FakeLeases : IAgentDeviceLeases
    {
        public List<(DeviceRequest Request, AgentDeviceLeaseRequest Lease)> Acquired { get; } = [];

        public List<(DeviceLease Lease, DeviceReleaseContext Context)> Released { get; } = [];

        public Task<DeviceLease> AcquireAsync(
            DeviceRequest request,
            AgentDeviceLeaseRequest lease,
            CancellationToken cancellationToken
        )
        {
            Acquired.Add((request, lease));
            return Task.FromResult(new DeviceLease { Id = "lease-1" });
        }

        public Task ReleaseAsync(DeviceLease lease, DeviceReleaseContext context, CancellationToken cancellationToken)
        {
            Released.Add((lease, context));
            return Task.CompletedTask;
        }
    }

    private sealed class FakePlugin : IAgentDevicePlugin
    {
        public List<string> Versions { get; } = [];

        public void AssertVersion(string expected) => Versions.Add(expected);

        public Task PrepareHomeAsync(string home, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
