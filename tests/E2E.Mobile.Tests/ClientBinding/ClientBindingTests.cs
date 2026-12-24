// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile.Tests.ClientBinding;

public sealed class ClientBindingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Keeps_an_explicit_provider_binding_when_ambient_daemon_settings_exist(bool remote)
    {
        using var ambient = new AmbientDaemon("http://127.0.0.1:1", "unrelated-token", "http");
        var binding = new SlotBinding
        {
            Client = new JsonObject { ["stateDir"] = "/leased-daemon", ["leaseId"] = "lease-1" },
            Daemon = remote ? new DeviceDaemon("https://leased.example", "lease-token") : null,
        };
        var created = new List<DeviceClientConfig>();
        var engine = new MobileEngineAdapter(
            new MobileOptions
            {
                Platform = MobilePlatform.Ios,
                TargetName = "ios",
                Device = "leased-device",
            },
            (session, connection) =>
            {
                created.Add(DeviceClientConfig.For(session, connection));
                return new FakeDeviceClient();
            }
        );
        await engine.StartAsync(
            new MobileStartInfo
            {
                RunId = "run",
                TargetName = "ios",
                ProjectRoot = "/project",
                Env = new Dictionary<string, string?>
                {
                    [DeviceBindings.Variable("ios")] = DeviceBindings.Encode([binding]),
                },
            },
            CancellationToken.None
        );

        var config = Assert.Single(created);
        Assert.Equal(Harness.SessionFor("ios", 0, "run"), config.Session);
        JsonAssert.Args("""{"stateDir":"/leased-daemon","leaseId":"lease-1"}""", config.Settings);
        Assert.Equal(remote ? "https://leased.example" : "", config.DaemonBaseUrl);
        Assert.Equal(remote ? "lease-token" : "", config.DaemonAuthToken);
        Assert.Equal(remote ? null : "auto", config.DaemonTransport);
        // The environment a daemon of this machine starts with carries none of the ambient remote daemon settings.
        var local = Environment
            .GetEnvironmentVariables()
            .Cast<System.Collections.DictionaryEntry>()
            .ToDictionary(entry => (string)entry.Key, entry => (string?)entry.Value);
        LocalHost.Apply(local);
        Assert.All(["BASE_URL", "AUTH_TOKEN", "TRANSPORT", "SERVER_MODE"], setting =>
            Assert.False(local.ContainsKey($"AGENT_DEVICE_DAEMON_{setting}"))
        );
        Assert.Equal("http://127.0.0.1:1", Environment.GetEnvironmentVariable("AGENT_DEVICE_DAEMON_BASE_URL"));
    }

    [Fact]
    public async Task Omits_storage_on_opened_handles_when_AGENT_DEVICE_DAEMON_BASE_URL_points_at_a_remote_daemon()
    {
        var dir = Directory.CreateTempSubdirectory("e2e-client-binding-").FullName;
        try
        {
            var h = Harness.Create(
                options => options with { Platform = MobilePlatform.Android, Device = "R5CT1234ABC" },
                app: app => app with { BundleId = "com.example.app" }
            );
            h.Environment["AGENT_DEVICE_DAEMON_BASE_URL"] = "https://ambient.example";
            h.Fake.Respond(DeviceMethods.DevicesBoot, _ => new JsonObject
            {
                ["platform"] = "android",
                ["target"] = "mobile",
                ["device"] = "Test Device",
                ["id"] = "R5CT1234ABC",
                ["kind"] = "device",
                ["booted"] = true,
            });
            var (worker, handle) = await StateHarness.LaunchAsync(
                MobileEngine.BuildEngine(h.Engine.Runtime),
                StateHarness.WorkerData("android", dir, "R5CT1234ABC"),
                h.Root
            );
            var cleanup = new EngineDisposeOptions { Timeout = TimeSpan.FromSeconds(10) };
            try
            {
                Assert.Null(handle.Storage);
            }
            finally
            {
                try
                {
                    await handle.Dispose!(cleanup);
                }
                finally
                {
                    await worker.Dispose(cleanup);
                }
            }
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>The user's own agent-device daemon settings in the process environment, which a lease must never inherit or disturb.</summary>
    private sealed class AmbientDaemon : IDisposable
    {
        private readonly string?[] _before;

        public AmbientDaemon(string baseUrl, string token, string transport)
        {
            _before =
            [
                Get("AGENT_DEVICE_DAEMON_BASE_URL"),
                Get("AGENT_DEVICE_DAEMON_AUTH_TOKEN"),
                Get("AGENT_DEVICE_DAEMON_TRANSPORT"),
                Get("AGENT_DEVICE_DAEMON_SERVER_MODE"),
            ];
            Environment.SetEnvironmentVariable("AGENT_DEVICE_DAEMON_BASE_URL", baseUrl);
            Environment.SetEnvironmentVariable("AGENT_DEVICE_DAEMON_AUTH_TOKEN", token);
            Environment.SetEnvironmentVariable("AGENT_DEVICE_DAEMON_TRANSPORT", transport);
            Environment.SetEnvironmentVariable("AGENT_DEVICE_DAEMON_SERVER_MODE", transport);
        }

        public void Dispose()
        {
            Environment.SetEnvironmentVariable("AGENT_DEVICE_DAEMON_BASE_URL", _before[0]);
            Environment.SetEnvironmentVariable("AGENT_DEVICE_DAEMON_AUTH_TOKEN", _before[1]);
            Environment.SetEnvironmentVariable("AGENT_DEVICE_DAEMON_TRANSPORT", _before[2]);
            Environment.SetEnvironmentVariable("AGENT_DEVICE_DAEMON_SERVER_MODE", _before[3]);
        }

        private static string? Get(string name) => Environment.GetEnvironmentVariable(name);
    }
}
