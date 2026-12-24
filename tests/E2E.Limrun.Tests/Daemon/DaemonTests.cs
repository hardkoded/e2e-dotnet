// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Mobile;

namespace E2E.Limrun.Tests.Daemon;

/// <summary>
/// Attaching to a device through its daemon, against a scripted agent-device client. Ports
/// <c>packages/limrun/tests/unit/daemon.test.ts</c>; its two tests of the installed agent-device manifest are not ported,
/// because the port has no npm install to read.
/// </summary>
public sealed class DaemonTests
{
    [Theory]
    [InlineData(MobilePlatform.Ios)]
    [InlineData(MobilePlatform.Android)]
    public async Task Uses_the_requested_app_when_installation_returns_no_identifier_and_keeps_the_session_private(
        MobilePlatform platform
    )
    {
        var client = new FakeDeviceClient();
        client.Respond(DeviceMethods.LeasesAllocate, _ => new JsonObject
        {
            ["retainOnClose"] = true,
            ["tenantId"] = "e2e",
            ["runId"] = "run",
            ["leaseId"] = "lease",
            ["backend"] = "ios-instance",
        });
        var created = new List<(string Session, JsonObject? Client)>();
        client.Respond(DeviceMethods.AppsInstall, _ => new JsonObject());

        var binding = await LimrunDaemon.AttachAsync(
            "/daemon",
            new AttachRequest("run", 0, platform, "com.example.app", "/build"),
            (session, connection) =>
            {
                created.Add((session, connection!.Client));
                return client;
            },
            CancellationToken.None
        );

        Assert.Equal("com.example.app", binding.InstalledApp);
        Assert.Equal($"limrun:{platform.WireName()}:lease", binding.DeviceId);

        // Exact: the engine rejects a lease whose client names `session` or the daemon connection.
        const string scope =
            """{"stateDir":"/daemon","tenant":"e2e","runId":"run","leaseId":"lease","leaseBackend":"ios-instance","leaseProvider":"limrun"}""";
        JsonAssert.Args(scope, binding.Client);
        Assert.Collection(
            created,
            allocator => JsonAssert.Args("""{"stateDir":"/daemon"}""", allocator.Client),
            worker => JsonAssert.Args(scope, worker.Client)
        );
        Assert.All(created, made => Assert.Matches(@"^e2e-lease-[0-9a-f]{8}\z", made.Session));
        Assert.Single(created.Select(made => made.Session).Distinct());
        JsonAssert.Args(
            $$"""{"tenant":"e2e","runId":"run","clientId":"worker-0","leaseBackend":"{{platform.WireName()}}-instance","leaseProvider":"limrun","retainOnClose":true}""",
            client.LastArgs(DeviceMethods.LeasesAllocate)
        );
        JsonAssert.Args(
            $$"""{"appPath":"/build","{{(platform == MobilePlatform.Ios ? "udid" : "serial")}}":"limrun:{{platform.WireName()}}:lease","app":"com.example.app","platform":"{{platform.WireName()}}"}""",
            client.LastArgs(DeviceMethods.AppsInstall)
        );
    }

    [Fact]
    public async Task Cancels_an_in_flight_allocation_before_installation()
    {
        using var run = new CancellationTokenSource();
        var client = new FakeDeviceClient();
        client.Respond(DeviceMethods.LeasesAllocate, _ =>
        {
            run.Cancel();
            run.Token.ThrowIfCancellationRequested();
            return new JsonObject();
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            LimrunDaemon.AttachAsync(
                "/daemon",
                new AttachRequest("run", 0, MobilePlatform.Ios, "com.example.app", "/build"),
                (_, _) => client,
                run.Token
            )
        );

        Assert.DoesNotContain(client.Calls, call => call.Method == DeviceMethods.AppsInstall);
    }
}
