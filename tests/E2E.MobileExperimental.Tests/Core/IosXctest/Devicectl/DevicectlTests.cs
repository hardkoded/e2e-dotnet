// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosXctest;
using CoreDevicectl = E2E.MobileExperimental.Core.IosXctest.Devicectl;

namespace E2E.MobileExperimental.Tests.Core.IosXctest.Devicectl;

/// <summary>Upstream's <c>ios_xctest/devicectl.rs</c> tests.</summary>
public sealed class DevicectlTests
{
    private static JsonElement Json(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    private static JsonObject Legacy(string udid, string platform, string state, string developerMode) =>
        new()
        {
            ["identifier"] = "11111111-2222-4333-8444-555555555555",
            ["hardwareProperties"] = new JsonObject
            {
                ["platform"] = platform,
                ["udid"] = udid,
                ["marketingName"] = "iPhone 16",
                ["reality"] = "physical",
            },
            ["deviceProperties"] = new JsonObject
            {
                ["name"] = "Old phone",
                ["osVersionNumber"] = "18.5",
                ["developerModeStatus"] = developerMode,
                ["ddiServicesAvailable"] = true,
            },
            ["connectionProperties"] = new JsonObject { ["pairingState"] = "paired", ["tunnelState"] = state },
        };

    private static JsonElement Listed(params JsonNode[] devices) =>
        Json(new JsonObject { ["result"] = new JsonObject { ["devices"] = new JsonArray(devices) } }.ToJsonString());

    [Fact]
    public void A_phone_is_read_from_the_fields_xcode_26_has()
    {
        var phones = CoreDevicectl.PhonesIn(
            Listed(
                Legacy("00008140-0000000000000001", "iOS", "disconnected", "enabled"),
                Legacy("00008140-0000000000000002", "watchOS", "connected", "enabled")
            )
        );
        var phone = Assert.Single(phones);
        var info = phone.Info();
        Assert.Equal(("00008140-0000000000000001", "Old phone", "18.5"), (info.Id, info.Name, info.OsVersion));
        // A phone on a cable has no tunnel until something asks for one.
        Assert.True(info.Booted && phone.Obstacle() is null && phone.DeveloperServices == true);
    }

    [Fact]
    public void A_phone_is_read_from_the_fields_xcode_27_has_and_a_simulator_is_left_out()
    {
        static JsonNode Device(string udid, string reality) =>
            JsonNode.Parse(
                $$"""
                { "properties": {
                    "hardware": { "platform": "iOS", "udid": "{{udid}}", "marketingName": "iPhone 18 Pro", "reality": "{{reality}}" },
                    "software": { "osVersionNumber": { "stringValue": "27.0.1" } },
                    "connection": { "pairingState": "paired", "state": "unavailable" },
                    "state": { "name": "New phone", "developerModeStatus": { "enabled": { "mode": 1 } } }
                } }
                """
            )!;
        var phones = CoreDevicectl.PhonesIn(
            Listed(
                Device("AAAAAAAA-0000-4000-8000-000000000000", "simulated"),
                Device("00008150-0000000000000003", "physical")
            )
        );
        var phone = Assert.Single(phones);
        Assert.Equal(
            ("00008150-0000000000000003", "iPhone 18 Pro", "27.0.1"),
            (phone.Udid, phone.Model, phone.OsVersion)
        );
        Assert.Equal((true, false), (phone.DeveloperMode, phone.Reachable()));
        Assert.Equal("New phone is not connected", phone.Obstacle()!.Message);
    }

    [Fact]
    public void A_phone_says_what_stops_a_session_on_it()
    {
        var off = Phone.Read(Json(Legacy("A", "iOS", "connected", "disabled").ToJsonString()))!;
        Assert.Contains("Developer Mode is off", off.Obstacle()!.Message, StringComparison.Ordinal);
        var stranger = off with { Paired = false };
        Assert.Contains("not paired", stranger.Obstacle()!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_apps_arguments_are_kept_apart_from_devicectls()
    {
        var parameters = new AppOpenParams
        {
            Relaunch = true,
            Arguments = ["-AppleLanguages", "(en)", "--console"],
            Environment = new Dictionary<string, string>(),
        };
        Assert.Equal(
            ["--terminate-existing", "com.example.shop", "--", "-AppleLanguages", "(en)", "--console"],
            CoreDevicectl.LaunchArguments(parameters, "com.example.shop")
        );
    }

    [Fact]
    public void The_tunnel_address_is_found_wherever_the_details_put_it()
    {
        var details = Json("""{ "result": { "connectionProperties": { "tunnelIPAddress": "fd4c:98be:21f7::1" } } }""");
        Assert.Equal(System.Net.IPAddress.Parse("fd4c:98be:21f7::1"), CoreDevicectl.AddressIn(details));
        Assert.Null(CoreDevicectl.AddressIn(Json("""{ "result": {} }""")));
    }

    [Fact]
    public void A_process_that_ended_by_itself_is_told_from_one_that_could_not_be_ended()
    {
        static bool FoundNone(bool ok, string stderr) => CoreDevicectl.FoundNoProcess(new Output(ok, [], stderr));
        static string Failed(string reason) =>
            $"ERROR: The process could not be ended. (com.apple.dt.CoreDeviceError error 10003 (0x2713))\n{reason}\n";
        Assert.True(
            FoundNone(
                false,
                Failed(
                    "       The operation couldn\u2019t be completed. No such process (NSPOSIXErrorDomain error 3 (0x3))"
                )
            )
        );
        string[] others =
        [
            "Operation not permitted (NSPOSIXErrorDomain error 1 (0x1))",
            "Input/output error (NSPOSIXErrorDomain error 35 (0x23))",
            "pid 3",
        ];
        foreach (var reason in others)
        {
            Assert.False(FoundNone(false, Failed(reason)), reason);
        }
    }

    [Fact]
    public void An_app_is_ended_by_the_processes_in_its_folder()
    {
        var apps = CoreDevicectl.AppsIn(
            Json(
                """
                { "result": { "apps": [
                  { "bundleIdentifier": "com.example.shop", "name": "Shop", "version": "1.2", "removable": true, "builtByDeveloper": true,
                    "url": "file:///private/var/containers/Bundle/Application/1A/Shop.app/" },
                  { "bundleIdentifier": "com.apple.Preferences", "name": "Settings", "version": "1.0", "removable": false, "builtByDeveloper": false, "url": "file:///Applications/Preferences.app/" }
                ] } }
                """
            )
        );
        Assert.Equal([false, true], apps.Select(app => app.Info.System));
        var running = Json(
            """
            { "result": { "runningProcesses": [
              { "processIdentifier": 10, "executable": "file:///private/var/containers/Bundle/Application/1A/Shop.app/Shop" },
              { "processIdentifier": 11, "executable": "file:///var/containers/Bundle/Application/1A/Shop.app/PlugIns/Share.appex/Share" },
              { "processIdentifier": 12, "executable": "file:///private/var/containers/Bundle/Application/1A/Shop.app.old/Shop" },
              { "processIdentifier": 13 }
            ] } }
            """
        );
        Assert.Equal([10ul, 11ul], CoreDevicectl.ProcessesOf(running, apps[0].Url));
        Assert.Empty(CoreDevicectl.ProcessesOf(running, ""));
    }
}
