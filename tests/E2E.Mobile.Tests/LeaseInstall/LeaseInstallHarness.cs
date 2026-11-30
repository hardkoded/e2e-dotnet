// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Mobile.Lease;
using E2E.Mobile.Tests.Lease;

namespace E2E.Mobile.Tests.LeaseInstall;

/// <summary>
/// What <c>lease-install.test.ts</c> mocks at its top: the daemon and heartbeat (<see cref="FakeLeaseHost"/>) and agent-device's
/// <c>createAgentDeviceClient</c>, which here is the <see cref="DeviceClientFactory"/> the lease helper connects with.
/// </summary>
internal sealed class LeaseInstallHarness : IDisposable
{
    public const string AppPath = "/project/build/app.apk";

    public FakeLeaseHost Host { get; } = new();

    public FakeDeviceClient Client { get; } = new();

    /// <summary>What the client was created with: the session, and the connection of the lease.</summary>
    public List<(string Session, DeviceConnection? Connection)> Connected { get; } = [];

    public LeaseInstallHarness()
    {
        Client.Respond(DeviceMethods.AppsInstall, _ => new JsonObject { ["package"] = "com.example.local" });
    }

    public AgentDeviceLeases Leases() =>
        new(new AgentDeviceLeaseOptions { Provider = "cloud", Label = "Cloud" }, Host, connect: (session, connection) =>
        {
            Connected.Add((session, connection));
            return Client;
        });

    public static AgentDeviceLeaseRequest Allocation(bool installAppPath = true) =>
        new()
        {
            Env = new Dictionary<string, string> { ["CLOUD_ACCESS_KEY"] = "cloud-key" },
            Selectors = new LeaseSelectors { Device = "Pixel 7" },
            Summary = "Pixel 7, android",
            InstallAppPath = installAppPath,
        };

    public static DeviceRequest Request(string? app = "com.example.app", string? appPath = AppPath) =>
        new()
        {
            Platform = MobilePlatform.Android,
            RunId = "run-1",
            TargetName = "android",
            Slot = 0,
            Slots = 1,
            App = app,
            AppPath = appPath,
            AgentDeviceVersion = AgentDeviceVersion.Pinned,
            ProjectRoot = "/project",
            Env = new Dictionary<string, string?>
            {
                ["PATH"] = "/bin",
                ["AGENT_DEVICE_DAEMON_BASE_URL"] = "https://remote.example",
            },
            Log = _ => { },
        };

    public void Dispose() => Host.Dispose();
}
