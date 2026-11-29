// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Mobile.Lease;

namespace E2E.Mobile.Tests.LeaseInstall;

/// <summary>
/// Ports <c>describe('installLeasedApp()')</c> of <c>packages/mobile/tests/unit/lease-install.test.ts</c>: a lease that names a daemon
/// address installs through that daemon, on the device the lease names.
/// </summary>
public sealed class InstallLeasedAppTests : IDisposable
{
    private readonly LeaseInstallHarness _harness = new();

    private static readonly DeviceLease Lease = new()
    {
        Id = "s1",
        Daemon = new DeviceDaemon("https://s1.example", "daemon-token"),
        DeviceId = "emulator-5554",
    };

    public void Dispose() => _harness.Dispose();

    private Task<DeviceLease> InstallAsync(DeviceRequest request) =>
        AgentDeviceLeases.InstallLeasedAppAsync(
            (session, connection) =>
            {
                _harness.Connected.Add((session, connection));
                return _harness.Client;
            },
            request,
            Lease,
            CancellationToken.None
        );

    [Fact]
    public async Task Installs_app_appPath_through_the_daemon_the_lease_names_on_the_leases_device()
    {
        var installed = await InstallAsync(LeaseInstallHarness.Request());

        Assert.Equal("com.example.local", installed.InstalledApp);
        Assert.Equal(("s1", Lease.Daemon, Lease.DeviceId), (installed.Id, installed.Daemon, installed.DeviceId));
        var (session, connection) = Assert.Single(_harness.Connected);
        Assert.Equal("e2e-install-s1", session);
        Assert.Equal(new DeviceDaemon("https://s1.example", "daemon-token"), connection!.Daemon);
        var install = _harness.Client.LastArgs(DeviceMethods.AppsInstall)!;
        Assert.Equal(LeaseInstallHarness.AppPath, install["appPath"]!.GetValue<string>());
        Assert.Equal("android", install["platform"]!.GetValue<string>());
        Assert.Equal("emulator-5554", install["serial"]!.GetValue<string>());
        Assert.Equal("com.example.app", install["app"]!.GetValue<string>());
        Assert.Single(_harness.Client.Calls, call => call.Method == DeviceMethods.SessionsClose);
    }

    [Fact]
    public async Task Returns_the_lease_as_it_is_for_a_request_without_an_appPath()
    {
        var installed = await InstallAsync(LeaseInstallHarness.Request(appPath: null));

        Assert.Same(Lease, installed);
        Assert.Empty(_harness.Connected);
    }

    [Fact]
    public async Task Closes_the_install_session_and_rejects_with_the_install_failure()
    {
        _harness.Client.Respond(DeviceMethods.AppsInstall, _ => throw new InvalidOperationException("upload refused"));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            InstallAsync(LeaseInstallHarness.Request())
        );

        Assert.Equal("upload refused", error.Message);
        Assert.Single(_harness.Client.Calls, call => call.Method == DeviceMethods.SessionsClose);
    }
}
