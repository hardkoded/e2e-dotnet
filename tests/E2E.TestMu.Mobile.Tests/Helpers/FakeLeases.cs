// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Mobile;
using E2E.Mobile.Lease;

namespace E2E.TestMu.Mobile.Tests;

/// <summary>Stands for the stub of <c>@e2e-dev/mobile/lease</c> that <c>testmu.test.ts</c> mocks: it records what the provider leases with.</summary>
internal sealed class FakeLeases : IAgentDeviceLeases
{
    private int _leases;

    public List<(DeviceRequest Request, AgentDeviceLeaseRequest Lease)> Acquired { get; } = [];

    public List<(DeviceLease Lease, DeviceReleaseContext Context)> Released { get; } = [];

    public Task<DeviceLease> AcquireAsync(
        DeviceRequest request,
        AgentDeviceLeaseRequest lease,
        CancellationToken cancellationToken
    )
    {
        Acquired.Add((request, lease));
        return Task.FromResult(new DeviceLease { Id = $"lease-{++_leases}", Client = lease.Selectors!.ToJson() });
    }

    public Task ReleaseAsync(DeviceLease lease, DeviceReleaseContext context, CancellationToken cancellationToken)
    {
        Released.Add((lease, context));
        return Task.CompletedTask;
    }

    public LeaseSelectors Selectors(int call = 0) => Acquired[call].Lease.Selectors!;
}

/// <summary>The plugin <c>testmu.test.ts</c> mocks: <c>assertVersion</c> and <c>prepareHome</c> are recorded, and <c>assertVersion</c> may throw.</summary>
internal sealed class FakePlugin : IAgentDevicePlugin
{
    public List<string> Versions { get; } = [];

    public Exception? VersionError { get; set; }

    public int Installs { get; private set; }

    public void AssertVersion(string expected)
    {
        Versions.Add(expected);
        if (VersionError is { } error)
        {
            VersionError = null;
            throw error;
        }
    }

    public Task PrepareHomeAsync(string home, CancellationToken cancellationToken)
    {
        Installs++;
        return Task.CompletedTask;
    }
}
