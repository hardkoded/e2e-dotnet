// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile.Tests.RpcClient;

/// <summary>
/// The JSON-RPC request <see cref="AgentDeviceRpcClient"/> sends a daemon. The .NET port has no upstream test for it:
/// upstream hands the lease to agent-device's own client, which builds the same <c>meta</c>.
/// </summary>
public sealed class AgentDeviceRpcClientTests
{
    private sealed class FakeDaemon(string? response = null, Func<JsonObject, string?>? respond = null)
        : HttpMessageHandler
    {
        public List<JsonObject> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var parsed = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!.AsObject();
            Requests.Add(parsed);
            var body = respond?.Invoke(parsed)
                ?? response
                ?? """{"jsonrpc":"2.0","id":1,"result":{"ok":true,"data":{}}}""";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
        }
    }

    // .NET-only: the translator is the port's stand-in for agent-device's client, and apps.list is the call device.unstable_raw's reference
    // example makes. Without a translation the production client refuses it before any request goes out.
    [Fact]
    public async Task Sends_apps_list_as_the_apps_command_with_the_device_selection()
    {
        var daemon = new FakeDaemon();
        using var http = new HttpClient(daemon);
        var client = new AgentDeviceRpcClient(
            "e2e-ios-0",
            new JsonObject(),
            _ => Task.FromResult(new DaemonEndpoint(new Uri("http://127.0.0.1:1/"), null)),
            http
        );

        await client.CallAsync(
            DeviceMethods.AppsList,
            new JsonObject { ["platform"] = "ios", ["device"] = "iPhone 17 Pro" },
            CancellationToken.None
        );

        var request = Assert.Single(daemon.Requests);
        Assert.Equal("agent_device.command", request["method"]!.GetValue<string>());
        var command = request["params"]!.AsObject();
        Assert.Equal("apps", command["command"]!.GetValue<string>());
        Assert.Empty(command["positionals"]!.AsArray());
        Assert.Equal("ios", command["flags"]!["platform"]!.GetValue<string>());
        Assert.Equal("iPhone 17 Pro", command["flags"]!["device"]!.GetValue<string>());
    }

    // .NET-only: the translator is the port's stand-in for agent-device's client, whose apps.list resolves to the list of app lines.
    [Theory]
    [InlineData("""{"apps":["Settings (com.apple.Preferences)"]}""")]
    [InlineData("""["Settings (com.apple.Preferences)"]""")]
    public async Task Resolves_apps_list_to_the_list_of_app_lines(string data)
    {
        var daemon = new FakeDaemon("""{"jsonrpc":"2.0","id":1,"result":{"ok":true,"data":""" + data + "}}");
        using var http = new HttpClient(daemon);
        var client = new AgentDeviceRpcClient(
            "e2e-ios-0",
            new JsonObject(),
            _ => Task.FromResult(new DaemonEndpoint(new Uri("http://127.0.0.1:1/"), null)),
            http
        );

        var result = await client.CallAsync(DeviceMethods.AppsList, new JsonObject(), CancellationToken.None);

        Assert.Equal("Settings (com.apple.Preferences)", Assert.Single(result!.AsArray())!.GetValue<string>());
    }

    // .NET-only: the translator stands in for agent-device's client. Upstream documents these four calls through device.unstable_raw.client
    // (e2e-inc/e2e 63e207a and 1f57583); the daemon takes the setting and its state, the app, and the button as positionals.
    [Theory]
    [InlineData(
        DeviceMethods.SettingsUpdate,
        """{"setting":"text-size","state":"large"}""",
        "settings",
        """["text-size","large"]"""
    )]
    [InlineData(
        DeviceMethods.SettingsUpdate,
        """{"setting":"animations","state":"off"}""",
        "settings",
        """["animations","off"]"""
    )]
    [InlineData(DeviceMethods.AppsUninstall, """{"app":"com.example.app"}""", "uninstall", """["com.example.app"]""")]
    [InlineData(
        DeviceMethods.CommandHardwareButton,
        """{"button":"volume-up"}""",
        "hardware-button",
        """["volume-up"]"""
    )]
    public async Task Sends_the_raw_client_calls_upstream_documents(
        string method,
        string options,
        string command,
        string positionals
    )
    {
        var daemon = new FakeDaemon();
        using var http = new HttpClient(daemon);
        var client = new AgentDeviceRpcClient(
            "e2e-ios-0",
            new JsonObject(),
            _ => Task.FromResult(new DaemonEndpoint(new Uri("http://127.0.0.1:1/"), null)),
            http
        );

        await client.CallAsync(method, JsonNode.Parse(options)!.AsObject(), CancellationToken.None);

        var sent = Assert.Single(daemon.Requests)["params"]!.AsObject();
        Assert.Equal(command, sent["command"]!.GetValue<string>());
        JsonAssert.Args(positionals, sent["positionals"]);
    }

    [Fact]
    public async Task Sends_the_whole_lease_scope_in_the_meta_of_a_command_bound_to_a_lease()
    {
        // The settings a Limrun lease hands the client: the daemon reads the backend and provider of the scope from meta only.
        var settings = JsonNode
            .Parse(
                """
                {"stateDir":"/state","tenant":"e2e","runId":"run-1","leaseId":"lease-1","leaseBackend":"ios-instance","leaseProvider":"limrun","deviceKey":"key-1","clientId":"worker-0"}
                """
            )!
            .AsObject();
        var daemon = new FakeDaemon();
        var client = new AgentDeviceRpcClient(
            "e2e-ios-0",
            settings,
            _ => Task.FromResult(new DaemonEndpoint(new Uri("http://127.0.0.1:1/"), null)),
            new HttpClient(daemon)
        );

        await client.CallAsync(
            DeviceMethods.DevicesBoot,
            new JsonObject { ["platform"] = "ios" },
            CancellationToken.None
        );
        await client.CallAsync(DeviceMethods.CaptureSnapshot, new JsonObject(), CancellationToken.None);

        Assert.Equal(2, daemon.Requests.Count);
        foreach (var request in daemon.Requests)
        {
            var meta = request["params"]!["meta"]!.AsObject();
            meta.Remove("requestId");
            JsonAssert.Args(
                """{"tenantId":"e2e","runId":"run-1","leaseId":"lease-1","leaseBackend":"ios-instance","leaseProvider":"limrun","deviceKey":"key-1","clientId":"worker-0"}""",
                meta
            );
        }
    }

    /// <summary>
    /// A daemon error's declared details reach the engine as plain values: the refusal reason, whether anything was
    /// dispatched, and the hint, so the error translation can classify the failure.
    /// </summary>
    [Fact]
    public async Task Reads_error_details_as_plain_values_from_a_json_rpc_response()
    {
        const string response = """
            {"jsonrpc":"2.0","id":1,"result":{"ok":false,"error":{"code":"COMMAND_FAILED","message":"Ref @e10 is behind the visible keyboard and cannot be tapped safely","hint":"End editing first.","details":{"reason":"tap_keyboard_occludes_target","dispatched":"no","ref":"@e10"}}}}
            """;
        var daemon = new FakeDaemon(response);
        using var http = new HttpClient(daemon);
        var client = new AgentDeviceRpcClient(
            "e2e-ios-0",
            new JsonObject(),
            _ => Task.FromResult(new DaemonEndpoint(new Uri("http://127.0.0.1:1/"), null)),
            http
        );

        var error = await Assert.ThrowsAsync<AgentDeviceError>(() =>
            client.CallAsync(DeviceMethods.InteractionsPress, new JsonObject(), CancellationToken.None)
        );

        Assert.Equal("COMMAND_FAILED", error.Code);
        Assert.Equal("tap_keyboard_occludes_target", Assert.IsType<string>(error.Details!["reason"]));
        Assert.Equal("no", Assert.IsType<string>(error.Details!["dispatched"]));
        Assert.Equal("End editing first.", Assert.IsType<string>(error.Details!["hint"]));
        Assert.Equal("@e10", Assert.IsType<string>(error.Details!["ref"]));
    }

    // .NET-only: the port's client expands the daemon's `all` on iOS, because the pinned 0.21.36 daemon hands `all` to simctl in one
    // call that current runtimes leave without some privacy services (microphone among them). agent-device 0.22 expands it per service
    // in the daemon; the client reproduces that result, skipping a service the runtime refuses as the daemon does.
    [Fact]
    public async Task Expands_an_iOS_all_grant_into_one_settings_command_per_privacy_service_and_skips_a_refused_service()
    {
        const string refused = """
            {"jsonrpc":"2.0","id":1,"error":{"code":-32000,"message":"Operation not permitted","data":{"code":"COMMAND_FAILED","message":"Operation not permitted","details":{"stderr":"An error was encountered processing the command (domain=NSPOSIXErrorDomain, code=1):\nFailed to create TCC authorization record\nOperation not permitted","exitCode":1,"processExitError":true}}}}
            """;
        var daemon = new FakeDaemon(respond: request =>
            request["params"]!["positionals"]!.AsArray().Last()!.GetValue<string>() == "notifications" ? refused : null
        );
        var client = new AgentDeviceRpcClient(
            "e2e-ios-0",
            new JsonObject(),
            _ => Task.FromResult(new DaemonEndpoint(new Uri("http://127.0.0.1:1/"), null)),
            new HttpClient(daemon)
        );

        var result = await client.CallAsync(
            DeviceMethods.SettingsUpdate,
            new JsonObject
            {
                ["setting"] = "permission",
                ["permission"] = "all",
                ["state"] = "grant",
                ["platform"] = "ios",
                ["app"] = "com.example.app",
            },
            CancellationToken.None
        );

        string[] expected =
        [
            "calendar",
            "camera",
            "contacts",
            "location-always",
            "media-library",
            "microphone",
            "motion",
            "notifications",
            "photos",
            "reminders",
            "siri",
        ];
        var sent = daemon.Requests.Select(request =>
            request["params"]!["positionals"]!.AsArray().Select(item => item!.GetValue<string>()).ToArray()
        );
        Assert.Equal(
            expected,
            sent.Select(positionals =>
            {
                Assert.Equal(["permission", "grant"], positionals[..2]);
                return positionals[2];
            })
        );
        Assert.Equal("com.example.app", daemon.Requests[0]["params"]!["input"]!["app"]!.GetValue<string>());
        Assert.Equal("all", result?["permission"]!.GetValue<string>());
        Assert.DoesNotContain(
            "notifications",
            result!["permissions"]!.AsArray().Select(item => item!.GetValue<string>())
        );
        Assert.Contains("Skipped notifications", result["warnings"]!.AsArray().Single()!.GetValue<string>());
    }

    [Fact]
    public async Task Keeps_an_Android_all_grant_and_an_iOS_reset_as_one_settings_command()
    {
        foreach (
            var options in new[]
            {
                new JsonObject
                {
                    ["setting"] = "permission",
                    ["permission"] = "all",
                    ["state"] = "grant",
                    ["platform"] = "android",
                    ["app"] = "com.example.app",
                },
                new JsonObject
                {
                    ["setting"] = "permission",
                    ["permission"] = "all",
                    ["state"] = "reset",
                    ["platform"] = "ios",
                    ["app"] = "com.example.app",
                },
            }
        )
        {
            var daemon = new FakeDaemon();
            var client = new AgentDeviceRpcClient(
                "e2e-0",
                new JsonObject(),
                _ => Task.FromResult(new DaemonEndpoint(new Uri("http://127.0.0.1:1/"), null)),
                new HttpClient(daemon)
            );

            await client.CallAsync(DeviceMethods.SettingsUpdate, options, CancellationToken.None);

            var positionals = Assert.Single(daemon.Requests)["params"]!["positionals"]!.AsArray();
            Assert.Equal(
                ["permission", options["state"]!.GetValue<string>(), "all"],
                positionals.Select(item => item!.GetValue<string>()).ToArray()
            );
        }
    }

    // .NET-only: the details bag must hold primitives as primitives: a switch expression over JsonValue arms unified on JsonNode and
    // wrapped them back, so `reason` stopped matching the engine's no-session check and a closed app was not APP_NOT_OPEN.
    [Fact]
    public async Task Keeps_the_daemon_details_as_plain_values_so_a_lost_session_translates_to_INVALID_STATE()
    {
        var daemon = new FakeDaemon(
            """
            {"jsonrpc":"2.0","id":1,"error":{"code":-32000,"message":"appstate requires an active session or an explicit device selector (e.g. --platform ios).","data":{"code":"INVALID_ARGS","message":"appstate requires an active session or an explicit device selector (e.g. --platform ios).","details":{"reason":"session_or_device_selector_required","dispatched":"no"}}}}
            """
        );
        var client = new AgentDeviceRpcClient(
            "e2e-ios-0",
            new JsonObject(),
            _ => Task.FromResult(new DaemonEndpoint(new Uri("http://127.0.0.1:1/"), null)),
            new HttpClient(daemon)
        );

        var error = await Assert.ThrowsAsync<AgentDeviceError>(() =>
            client.CallAsync(DeviceMethods.CommandAppState, new JsonObject(), CancellationToken.None)
        );

        Assert.Equal("session_or_device_selector_required", error.Details!["reason"]);
        Assert.Equal("no", error.Details["dispatched"]);
        var translated = Assert.IsType<EngineException>(DeviceErrors.TranslateError(error, "context.foregroundApp"));
        Assert.Equal(EngineErrorCodes.InvalidState, translated.Code);
    }
}
