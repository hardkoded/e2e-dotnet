// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Mobile;

namespace E2E.Argent.Mobile.Tests.Driver;

/// <summary>Ports <c>packages/argent-cloud/tests/unit/driver.test.ts</c>.</summary>
public sealed class DriverTests
{
    private sealed class FakeClient : IDriverClient
    {
        public List<string> Order { get; } = [];

        public string? EnsuredStateDirectory { get; private set; }

        public Task EnsureDaemonAsync(
            string stateDirectory,
            IReadOnlyDictionary<string, string?> environment,
            CancellationToken cancellationToken
        )
        {
            Order.Add("ensure");
            EnsuredStateDirectory = stateDirectory;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<string>> ListDeviceIdsAsync(
            string stateDirectory,
            MobilePlatform platform,
            CancellationToken cancellationToken
        )
        {
            Order.Add("list");
            return Task.FromResult<IReadOnlyList<string>>(["SIM-1"]);
        }
    }

    [Fact]
    public async Task StartsTheDaemonInTheLeaseStateDirectoryBeforeListingDevices()
    {
        var client = new FakeClient();

        await ArgentDriver.StartAsync(
            new DriverRequest("/daemon", MobilePlatform.Ios, "SIM-1"),
            new Dictionary<string, string?>(),
            CancellationToken.None,
            client
        );

        // agent-device 0.22 clients only attach, so listing first would fail with daemon-not-running.
        Assert.Equal(["ensure", "list"], client.Order);
        Assert.Equal("/daemon", client.EnsuredStateDirectory);
    }
}
