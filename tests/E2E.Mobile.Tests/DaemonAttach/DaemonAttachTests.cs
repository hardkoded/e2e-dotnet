// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Mobile.Tests.EngineAttach;

namespace E2E.Mobile.Tests.DaemonAttach;

/// <summary>
/// .NET-only tests (issue #4131) for reaching agent-device's own daemon: the socket transport its CLI uses, the shared
/// <c>~/.agent-device</c> default state directory, and <c>AGENT_DEVICE_DAEMON_BASE_URL</c>. No upstream <c>it</c> covers
/// this client transport, since upstream uses agent-device's own client.
/// </summary>
public sealed class DaemonAttachTests
{
    private const string Udid = "0F5D8E2A-6B7C-4D3E-9A1B-2C3D4E5F6A7B";

    private static string SessionsJson() =>
        new JsonObject
        {
            ["ok"] = true,
            ["data"] = new JsonObject
            {
                ["sessions"] = new JsonArray(
                    new JsonObject
                    {
                        ["name"] = "qa",
                        ["address"] = "cwd:abc:qa",
                        ["device"] = new JsonObject
                        {
                            ["id"] = Udid,
                            ["name"] = "iPhone 17",
                            ["platform"] = "ios",
                            ["kind"] = "simulator",
                        },
                    }
                ),
            },
        }.ToJsonString();

    private static async Task<string> DaemonDirectory(string json)
    {
        var directory = Directory.CreateTempSubdirectory("e2e-daemon-").FullName;
        await File.WriteAllTextAsync(Path.Combine(directory, "daemon.json"), json);
        return directory;
    }

    private static string DaemonJson(
        int? port = null,
        int? httpPort = null,
        string transport = "socket",
        string version = AgentDeviceVersion.Pinned,
        string token = "daemon-token",
        string[]? capabilities = null
    ) =>
        JsonSerializer.Serialize(
            new
            {
                version,
                pid = Environment.ProcessId,
                port,
                httpPort,
                transport,
                token,
                capabilities = capabilities ?? [],
            }
        );

    private static AgentDeviceRpcClient Client(DaemonEndpoint endpoint, string? coordinateUnit = null)
    {
        var client = new AgentDeviceRpcClient(
            "e2e-inventory",
            new JsonObject(),
            _ => Task.FromResult(endpoint),
            new HttpClient()
        )
        {
            CoordinateUnit = coordinateUnit,
        };
        return client;
    }

    [Fact]
    public async Task Attach_reads_the_socket_transport_from_daemon_json_and_lists_sessions_over_it()
    {
        using var daemon = new FakeSocketDaemon(_ => SessionsJson());
        var directory = await DaemonDirectory(DaemonJson(port: daemon.Port));
        try
        {
            var endpoint = await AgentDeviceDaemon.AttachAsync(directory);
            Assert.Equal(daemon.Port, endpoint.SocketPort);
            Assert.Equal("daemon-token", endpoint.Token);
            Assert.Equal(new Uri($"http://127.0.0.1:{daemon.Port}/"), endpoint.BaseUrl);

            var sessions = await Client(endpoint).CallAsync(DeviceMethods.SessionsList, null, CancellationToken.None);

            var listed = Assert.IsType<JsonArray>(sessions);
            Assert.Equal("qa", listed.Single()!["name"]!.GetValue<string>());
            // The liveness probe of AttachAsync and the client's listing both go over the socket transport.
            var requests = daemon.Requests();
            Assert.All(requests, request => Assert.Equal("session_list", request["command"]!.GetValue<string>()));
            var last = requests[^1];
            Assert.Equal("e2e-inventory", last["session"]!.GetValue<string>());
            Assert.Equal("daemon-token", last["token"]!.GetValue<string>());
            Assert.Empty(last["positionals"]!.AsArray());
            Assert.NotNull(last["flags"]!.AsObject());
            Assert.NotNull(last["meta"]!["requestId"]);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Socket_transport_reads_a_response_envelope_after_progress_lines()
    {
        using var daemon = new FakeSocketDaemon(_ =>
            """{"type":"progress","event":{"step":1}}"""
            + "\n"
            + """{"type":"response","response":"""
            + SessionsJson()
            + "}"
        );
        var endpoint = new DaemonEndpoint(new Uri($"http://127.0.0.1:{daemon.Port}/"), "token")
        {
            SocketPort = daemon.Port,
        };

        var sessions = await Client(endpoint).CallAsync(DeviceMethods.SessionsList, null, CancellationToken.None);

        Assert.Equal("qa", Assert.IsType<JsonArray>(sessions).Single()!["name"]!.GetValue<string>());
    }

    [Fact]
    public async Task Socket_transport_raises_an_error_with_its_details()
    {
        using var daemon = new FakeSocketDaemon(_ =>
            """{"ok":false,"error":{"code":"COMMAND_FAILED","message":"boom","hint":"do something","details":{"reason":"daemon_sad"}}}"""
        );
        var endpoint = new DaemonEndpoint(new Uri($"http://127.0.0.1:{daemon.Port}/"), "token")
        {
            SocketPort = daemon.Port,
        };

        var error = await Assert.ThrowsAsync<AgentDeviceError>(() =>
            Client(endpoint).CallAsync(DeviceMethods.SessionsList, null, CancellationToken.None)
        );

        Assert.Equal("COMMAND_FAILED", error.Code);
        Assert.Equal("boom", error.Message);
        Assert.Equal("daemon_sad", error.Details!["reason"]);
        Assert.Equal("do something", error.Details["hint"]);
    }

    [Fact]
    public async Task Attach_prefers_the_socket_transport_when_a_dual_daemon_advertises_both_ports()
    {
        using var socket = new FakeSocketDaemon(_ => SessionsJson());
        using var http = new FakeHttpDaemon(_ => SessionsJson());
        var directory = await DaemonDirectory(DaemonJson(port: socket.Port, httpPort: http.Port, transport: "dual"));
        try
        {
            var endpoint = await AgentDeviceDaemon.AttachAsync(directory);

            Assert.Equal(socket.Port, endpoint.SocketPort);
            var listed = await Client(endpoint).CallAsync(DeviceMethods.SessionsList, null, CancellationToken.None);
            Assert.Equal("qa", Assert.IsType<JsonArray>(listed).Single()!["name"]!.GetValue<string>());
            Assert.NotEmpty(socket.Requests());
            Assert.Empty(http.Requests());

            // An HTTP-only daemon (the port's own start) still answers over HTTP.
            using var httpOnly = new FakeHttpDaemon(_ => SessionsJson());
            var httpDirectory = await DaemonDirectory(DaemonJson(httpPort: httpOnly.Port, transport: "http"));
            try
            {
                var resolved = await AgentDeviceDaemon.AttachAsync(httpDirectory);
                Assert.Null(resolved.SocketPort);
                var sessions = await Client(resolved)
                    .CallAsync(DeviceMethods.SessionsList, null, CancellationToken.None);
                Assert.Equal("qa", Assert.IsType<JsonArray>(sessions).Single()!["name"]!.GetValue<string>());
                Assert.Contains(httpOnly.Requests(), request => request.Path == "/health");
                Assert.Contains(httpOnly.Requests(), request => request.Path == "/rpc");
            }
            finally
            {
                Directory.Delete(httpDirectory, recursive: true);
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Attach_refuses_a_socket_daemon_of_another_version_without_replacing_it()
    {
        using var daemon = new FakeSocketDaemon(_ => SessionsJson());
        var directory = await DaemonDirectory(DaemonJson(port: daemon.Port, version: "0.21.1"));
        try
        {
            var failure = await Assert.ThrowsAsync<ConfigurationException>(() =>
                AgentDeviceDaemon.AttachAsync(directory)
            );

            Assert.Equal("INVALID_CONFIG", failure.Code);
            Assert.Contains("0.21.1", failure.Message, StringComparison.Ordinal);
            Assert.Contains(AgentDeviceVersion.Pinned, failure.Message, StringComparison.Ordinal);
            var refusal = Assert.IsType<AgentDeviceError>(failure.InnerException);
            Assert.Equal("daemon-incompatible", refusal.Details?["reason"]);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Reads_dp_support_from_daemon_json_for_a_socket_daemon()
    {
        using var withDp = new FakeSocketDaemon(_ => SessionsJson());
        var directory = await DaemonDirectory(DaemonJson(port: withDp.Port, capabilities: ["android-dp-coordinates"]));
        try
        {
            var endpoint = await AgentDeviceDaemon.AttachAsync(directory);
            var listed = await Client(endpoint, coordinateUnit: "dp")
                .CallAsync(DeviceMethods.SessionsList, null, CancellationToken.None);
            Assert.Equal("qa", Assert.IsType<JsonArray>(listed).Single()!["name"]!.GetValue<string>());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }

        using var withoutDp = new FakeSocketDaemon(_ => SessionsJson());
        var plain = await DaemonDirectory(DaemonJson(port: withoutDp.Port));
        try
        {
            var endpoint = await AgentDeviceDaemon.AttachAsync(plain);
            var error = await Assert.ThrowsAsync<AgentDeviceError>(() =>
                Client(endpoint, coordinateUnit: "dp")
                    .CallAsync(DeviceMethods.SessionsList, null, CancellationToken.None)
            );
            Assert.Equal("UNSUPPORTED_OPERATION", error.Code);
            Assert.Equal(DeviceErrors.DpUnsupportedReason, error.Details!["reason"]);
        }
        finally
        {
            Directory.Delete(plain, recursive: true);
        }
    }

    [Fact]
    public void Default_state_directory_is_agent_devices_own_directory()
    {
        Assert.Equal(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".agent-device"),
            AgentDeviceDaemon.DefaultStateDirectory
        );
    }

    [Fact]
    public void Resolve_state_directory_uses_explicit_then_environment_expands_tilde_and_defaults()
    {
        var environment = new Dictionary<string, string?>
        {
            ["AGENT_DEVICE_STATE_DIR"] = "/env-state",
            ["HOME"] = "/home/tester",
        };
        string? Read(string name) => environment.GetValueOrDefault(name);

        Assert.Equal(Path.GetFullPath("/explicit"), AgentDeviceDaemon.ResolveStateDirectory("/explicit", Read));
        Assert.Equal(Path.GetFullPath("/env-state"), AgentDeviceDaemon.ResolveStateDirectory(null, Read));

        environment["AGENT_DEVICE_STATE_DIR"] = "~/from-tilde";
        Assert.Equal(
            Path.Combine(Path.GetFullPath("/home/tester"), "from-tilde"),
            AgentDeviceDaemon.ResolveStateDirectory(null, Read)
        );

        environment.Remove("AGENT_DEVICE_STATE_DIR");
        Assert.Equal(AgentDeviceDaemon.DefaultStateDirectory, AgentDeviceDaemon.ResolveStateDirectory(null, Read));
    }

    [Fact]
    public async Task AGENT_DEVICE_DAEMON_BASE_URL_connects_a_client_to_the_remote_daemon()
    {
        using var daemon = new FakeHttpDaemon(_ => SessionsJson());
        var environment = new Dictionary<string, string?>
        {
            ["AGENT_DEVICE_DAEMON_BASE_URL"] = daemon.BaseUrl,
            ["AGENT_DEVICE_DAEMON_AUTH_TOKEN"] = "ambient-token",
        };
        var config = DeviceClientConfig.For(
            "e2e-inventory",
            new DeviceConnection { AttachOnly = true, ReadEnvironment = name => environment.GetValueOrDefault(name) }
        );
        var client = config.Connect();

        var sessions = await client.CallAsync(DeviceMethods.SessionsList, null, CancellationToken.None);

        Assert.Equal("qa", Assert.IsType<JsonArray>(sessions).Single()!["name"]!.GetValue<string>());
        var requests = daemon.Requests();
        Assert.Contains(requests, request => request.Path == "/health");
        var rpc = Assert.Single(requests, request => request.Path == "/rpc");
        Assert.Equal("Bearer ambient-token", rpc.Authorization);
        Assert.Equal("session_list", rpc.Body!["params"]!["command"]!.GetValue<string>());
    }

    [Fact]
    public async Task Attach_passes_the_runtimes_environment_reader_to_its_connection()
    {
        var h = AttachFixture.Attached(AttachFixture.Listed(AttachFixture.Open("mine")));
        h.Environment["AGENT_DEVICE_DAEMON_BASE_URL"] = "http://ambient.example";

        await AttachFixture.PrepareAsync(h);

        var connection = Assert.Single(h.Connections);
        Assert.Equal("http://ambient.example", connection!.ReadEnvironment!("AGENT_DEVICE_DAEMON_BASE_URL"));
    }
}
