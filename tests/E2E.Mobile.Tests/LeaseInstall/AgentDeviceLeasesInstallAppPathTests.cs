// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Mobile.Lease;

namespace E2E.Mobile.Tests.LeaseInstall;

/// <summary>
/// Ports <c>describe('agentDeviceLeases() installAppPath')</c> of <c>packages/mobile/tests/unit/lease-install.test.ts</c>: the build goes
/// through the lease's own daemon, never an ambient one, and a failed install releases the lease it was granted for.
/// </summary>
public sealed class AgentDeviceLeasesInstallAppPathTests : IDisposable
{
    private readonly LeaseInstallHarness _harness = new();

    public void Dispose() => _harness.Dispose();

    [Fact]
    public async Task Installs_app_appPath_through_the_leases_own_daemon_and_reports_the_installed_app()
    {
        var lease = await _harness
            .Leases()
            .AcquireAsync(LeaseInstallHarness.Request(), LeaseInstallHarness.Allocation(), CancellationToken.None);

        var stateDirectory = _harness.Host.Starts[0].Request.StateDirectory;
        var (session, connection) = Assert.Single(_harness.Connected);
        Assert.Equal("e2e-install-lease-1", session);
        Assert.Null(connection!.Daemon);
        JsonAssert.Args(
            $$"""{"stateDir":{{JsonValue.Create(stateDirectory)!.ToJsonString()}},"tenant":"cloud","runId":"run-1","leaseId":"lease-1","leaseBackend":"android-instance","leaseProvider":"cloud","platform":"android","target":"mobile","device":"Pixel 7"}""",
            connection.Client
        );
        var install = _harness.Client.LastArgs(DeviceMethods.AppsInstall)!;
        Assert.Equal(LeaseInstallHarness.AppPath, install["appPath"]!.GetValue<string>());
        Assert.Equal("android", install["platform"]!.GetValue<string>());
        Assert.Equal("com.example.app", install["app"]!.GetValue<string>());
        Assert.Single(_harness.Client.Calls, call => call.Method == DeviceMethods.SessionsClose);
        Assert.Equal("com.example.local", lease.InstalledApp);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Installs_nothing_without_installAppPath_or_without_an_appPath(bool withoutAppPath)
    {
        var lease = await _harness
            .Leases()
            .AcquireAsync(
                LeaseInstallHarness.Request(appPath: withoutAppPath ? null : LeaseInstallHarness.AppPath),
                LeaseInstallHarness.Allocation(installAppPath: withoutAppPath),
                CancellationToken.None
            );

        Assert.DoesNotContain(DeviceMethods.AppsInstall, _harness.Client.Methods());
        Assert.Null(lease.InstalledApp);
    }

    [Fact]
    public async Task Releases_the_lease_when_the_install_fails_and_reports_the_install_failure()
    {
        _harness.Client.Respond(DeviceMethods.AppsInstall, _ =>
            throw new InvalidOperationException("the service refused the build")
        );

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _harness
                .Leases()
                .AcquireAsync(LeaseInstallHarness.Request(), LeaseInstallHarness.Allocation(), CancellationToken.None)
        );

        Assert.Equal("the service refused the build", error.Message);
        Assert.Equal(1, _harness.Host.HeartbeatsStopped);
        Assert.Single(_harness.Host.Stops);
    }

    [Fact]
    public async Task Fails_the_acquire_with_ENGINE_FAILURE_and_releases_the_lease_when_the_install_names_no_app()
    {
        _harness.Client.Respond(DeviceMethods.AppsInstall, _ => new JsonObject());

        var error = await Assert.ThrowsAsync<EngineException>(() =>
            _harness
                .Leases()
                .AcquireAsync(
                    LeaseInstallHarness.Request(app: null),
                    LeaseInstallHarness.Allocation(),
                    CancellationToken.None
                )
        );

        Assert.Equal(EngineErrorCodes.EngineFailure, error.Code);
        Assert.Contains("reported no bundle id or package", error.Message, StringComparison.Ordinal);
        Assert.Single(_harness.Host.Stops);
    }
}
