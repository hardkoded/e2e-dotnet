// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile.Tests.Tools;

public sealed class AgentToolPackTests
{
    private sealed class ForeignEngine : IEngine
    {
        public string AppIdentity(EngineAppDeclaration app, string projectRoot) => "test-app";

        public string Platform => "other";

        public string Version => "1";

        public EngineCapabilities Capabilities => default;

        public Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private static Harness Android() =>
        Harness.Create(options => options with { Platform = MobilePlatform.Android, Device = "emulator-5554" });

    private static Task<string> Run(IReadOnlyDictionary<string, AgentTool> tools, string name, string input) =>
        tools[name].ExecuteAsync((JsonObject)JsonNode.Parse(input)!, CancellationToken.None);

    [Fact]
    public void Scopes_every_tool_to_the_platforms_of_its_engines_and_rejects_a_foreign_handle()
    {
        var ios = Harness.Create().Engine;
        var android = Android().Engine;
        var tools = MobileTools.Create(ios);
        Assert.Equal(["alert", "open_app"], tools.Keys.Order());
        Assert.All(tools.Values, tool => Assert.Equal(["ios"], tool.Platforms));
        Assert.All(MobileTools.Create(ios, android).Values, tool => Assert.Equal(["ios", "android"], tool.Platforms));
        var foreign = Assert.Throws<EngineException>(() => MobileTools.Create(new ForeignEngine()));
        Assert.Equal("INVALID_STATE", foreign.Code);
    }

    [Fact]
    public async Task Keeps_the_TV_remote_in_a_pack_of_its_own_which_presses_the_button_on_the_running_device_once_per_press()
    {
        var tv = Android();
        Assert.DoesNotContain("tv_remote", MobileTools.Create(tv.Engine).Keys);
        var tools = MobileTools.TvTools(tv.Engine);
        Assert.Equal(["tv_remote"], tools.Keys);
        Assert.Equal(["android"], tools["tv_remote"].Platforms);
        Assert.True(tools["tv_remote"].Mutates);
        var foreign = Assert.Throws<EngineException>(() => MobileTools.TvTools(new ForeignEngine()));
        Assert.Equal("INVALID_STATE", foreign.Code);

        var idle = await Assert.ThrowsAsync<EngineException>(() => Run(tools, "tv_remote", """{"key":"down"}"""));
        Assert.Equal("INVALID_STATE", idle.Code);

        var session = await tv.Boot("android");
        var before = tv.Fake.Calls.Count;
        Assert.Equal("Pressed play-pause on the remote.", await Run(tools, "tv_remote", """{"key":"play-pause"}"""));
        Assert.Equal(
            "Pressed down on the remote 3 times.",
            await Run(tools, "tv_remote", """{"key":"down","times":3}""")
        );
        const string selection = "\"platform\":\"android\",\"serial\":\"emulator-5554\"";
        JsonAssert.Calls(
            tv.Fake.Calls,
            before,
            ("command.tvRemote", "{" + selection + ",\"button\":\"media-play-pause\"}"),
            ("command.tvRemote", "{" + selection + ",\"button\":\"down\"}"),
            ("command.tvRemote", "{" + selection + ",\"button\":\"down\"}"),
            ("command.tvRemote", "{" + selection + ",\"button\":\"down\"}")
        );

        tv.Fake.Respond(DeviceMethods.CommandTvRemote, _ =>
            throw new AgentDeviceError("UNSUPPORTED_OPERATION", "tv-remote is not supported on this device")
        );
        var count = tv.Fake.Calls.Count;
        foreach (var times in new[] { "null", "2.5", "\"3\"", "0", "21" })
        {
            var invalid = await Assert.ThrowsAsync<TestException>(() =>
                Run(tools, "tv_remote", $$"""{"key":"down","times":{{times}}}""")
            );
            Assert.Equal("INVALID_ARGUMENT", invalid.Code);
        }

        Assert.Equal(count, tv.Fake.Calls.Count);
        var refused = await Assert.ThrowsAsync<EngineException>(() => Run(tools, "tv_remote", """{"key":"menu"}"""));
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
        await session.Surface.CloseAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
    }

    [Fact]
    public async Task Dispatches_to_the_engine_whose_attempt_is_running_and_refuses_outside_an_attempt()
    {
        var iosHarness = Harness.Create();
        var androidHarness = Android();
        iosHarness.Fake.Respond(DeviceMethods.AppsOpen, _ => new JsonObject { ["appName"] = "Reminders" });
        androidHarness.Fake.Respond(DeviceMethods.AppsOpen, _ => new JsonObject { ["appName"] = "Clock" });
        var tools = MobileTools.Create(iosHarness.Engine, androidHarness.Engine);

        var idle = await Assert.ThrowsAsync<EngineException>(() => Run(tools, "alert", """{"action":"dismiss"}"""));
        Assert.Equal("INVALID_STATE", idle.Code);

        var androidSession = await androidHarness.Boot("android");
        Assert.Equal("Opened Clock.", await Run(tools, "open_app", """{"app":"Clock","relaunch":true}"""));
        Assert.Equal("Alert dismissed.", await Run(tools, "alert", """{"action":"dismiss"}"""));
        Assert.Equal(["devices.boot", "apps.open", "capture.snapshot", "command.alert"], androidHarness.Fake.Methods());
        JsonAssert.Args(
            """{"snapshot":false,"app":"Clock","platform":"android","serial":"emulator-5554","relaunch":true}""",
            androidHarness.Fake.LastArgs("apps.open")
        );

        // The alert carries the worker's device, as it can run with no app open.
        JsonAssert.Args(
            """{"platform":"android","serial":"emulator-5554","action":"dismiss"}""",
            androidHarness.Fake.LastArgs("command.alert")
        );
        Assert.Empty(iosHarness.Fake.Methods());
        await androidSession.Surface.CloseAsync(TimeSpan.FromSeconds(5), CancellationToken.None);

        await iosHarness.Boot("ios");
        Assert.Equal("Opened Reminders.", await Run(tools, "open_app", """{"app":"Reminders"}"""));
        JsonAssert.Args(
            """{"snapshot":false,"app":"Reminders","platform":"ios"}""",
            iosHarness.Fake.LastArgs("apps.open")
        );
    }

    // Partial: upstream also hands unstable_deviceSession an engine handle that mobile() did not return and expects INVALID_STATE. The port
    // takes MobileEngineAdapter, so the compiler refuses that handle.
    [Fact]
    public async Task Partial_Hands_a_custom_tool_the_running_attempts_session_and_client()
    {
        var iosHarness = Harness.Create();
        var androidHarness = Android();
        var ios = iosHarness.Engine;
        var android = androidHarness.Engine;

        Assert.Equal(
            "INVALID_STATE",
            Assert.Throws<EngineException>(() => MobileTools.UnstableDeviceSession(ios, android)).Code
        );

        var androidSession = await androidHarness.Boot("android");
        var raw = MobileTools.UnstableDeviceSession(ios, android);
        Assert.Equal(MobilePlatform.Android, raw.Platform);
        Assert.Equal(Harness.SessionFor("android", 0), raw.Session);
        Assert.Same(androidSession.Surface.Client, raw.Client);

        var iosSession = await iosHarness.Boot("ios");
        var several = Assert.Throws<EngineException>(() => MobileTools.UnstableDeviceSession(ios, android));
        Assert.Equal("INVALID_STATE", several.Code);
        Assert.Contains("several mobile attempts", several.Message, StringComparison.Ordinal);

        await iosSession.Surface.CloseAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        await androidSession.Surface.CloseAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        Assert.Equal(
            "INVALID_STATE",
            Assert.Throws<EngineException>(() => MobileTools.UnstableDeviceSession(ios, android)).Code
        );

        await iosSession.DisposeAsync();
        await androidSession.DisposeAsync();
        Assert.Equal("INVALID_STATE", Assert.Throws<EngineException>(() => raw.Client).Code);
    }

    [Fact]
    public async Task Refuses_a_link_the_model_hands_to_open_app_before_the_device_sees_it()
    {
        var h = Harness.Create();
        h.Fake.Respond(DeviceMethods.AppsOpen, _ => new JsonObject { ["appName"] = "Settings" });
        await h.Boot("ios");
        var tools = MobileTools.Create(h.Engine);
        var before = h.Fake.Calls.Count;
        foreach (
            var denied in new[]
            {
                "file:///etc/passwd",
                "data:text/html,hi",
                "javascript:alert(1)",
                "view-source:file:///etc/passwd",
            }
        )
        {
            var failure = await Assert.ThrowsAsync<ConfigurationException>(() =>
                Run(tools, "open_app", $$"""{"app":"{{denied}}"}""")
            );
            Assert.Equal("POLICY_DENIED", failure.Code);
        }

        foreach (var link in new[] { "https://example.com/verify", "myapp://orders/42" })
        {
            var failure = await Assert.ThrowsAsync<TestException>(() =>
                Run(tools, "open_app", $$"""{"app":"{{link}}"}""")
            );
            Assert.Equal("INVALID_ARGUMENT", failure.Code);
            Assert.Contains("screen.navigate", failure.Message, StringComparison.Ordinal);
        }

        Assert.Equal(before, h.Fake.Calls.Count);
        Assert.Contains("not a URL", tools["open_app"].Description, StringComparison.Ordinal);
        Assert.Equal(
            "Opened com.apple.Preferences.",
            await Run(tools, "open_app", """{"app":"com.apple.Preferences"}""")
        );
        JsonAssert.Args(
            """{"snapshot":false,"app":"com.apple.Preferences","platform":"ios"}""",
            h.Fake.LastArgs("apps.open")
        );
    }

    private static async Task<(Harness Harness, Func<string, Task<string>> Open)> AttemptTools(
        Func<MobileAppDeclaration, MobileAppDeclaration>? app = null,
        bool pinned = true
    )
    {
        var h = Harness.Create(pinned: pinned, app: app);
        await h.Boot("ios");
        var tools = MobileTools.Create(h.Engine);
        return (h, input => Run(tools, "open_app", input));
    }

    [Fact]
    public async Task Returns_to_the_app_under_test_when_open_app_names_no_app()
    {
        var (h, open) = await AttemptTools(app => app with { BundleId = "dev.e2e.benchmark" });
        h.Fake.Respond(DeviceMethods.AppsOpen, _ => new JsonObject { ["appBundleId"] = "dev.e2e.benchmark" });
        Assert.Equal("Opened the app under test (dev.e2e.benchmark).", await open("{}"));
        JsonAssert.Args(
            """{"snapshot":false,"app":"dev.e2e.benchmark","platform":"ios"}""",
            h.Fake.LastArgs("apps.open")
        );
        Assert.Equal("Opened the app under test (dev.e2e.benchmark).", await open("""{"relaunch":true}"""));
        JsonAssert.Args(
            """{"snapshot":false,"app":"dev.e2e.benchmark","platform":"ios","relaunch":true}""",
            h.Fake.LastArgs("apps.open")
        );
    }

    [Fact]
    public async Task Asks_for_an_app_when_the_target_pins_none()
    {
        var (h, open) = await AttemptTools(pinned: false);
        var before = h.Fake.Calls.Count;
        var failure = await Assert.ThrowsAsync<EngineException>(() => open("{}"));
        Assert.Equal("INVALID_STATE", failure.Code);
        Assert.Contains("needs the app", failure.Message, StringComparison.Ordinal);
        Assert.Equal(before, h.Fake.Calls.Count);
    }

    [Fact]
    public async Task Points_a_name_no_installed_app_matches_at_the_app_under_test_without_CLI_advice()
    {
        var (h, open) = await AttemptTools(app => app with { BundleId = "dev.e2e.benchmark" });
        h.Fake.Respond(DeviceMethods.AppsOpen, _ =>
            throw new AgentDeviceError(
                "APP_NOT_INSTALLED",
                "No app found matching \"e2eBenchmark\"",
                new Dictionary<string, object?>
                {
                    ["hint"] =
                        "Run apps to discover the exact installed package or bundle id, or install the app before open.",
                }
            )
        );
        var failure = await Assert.ThrowsAsync<TestException>(() => open("""{"app":"e2eBenchmark"}"""));
        Assert.Equal("INVALID_ARGUMENT", failure.Code);
        Assert.Contains("Omit app to return to the app under test", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Run apps", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reports_a_setup_error_when_the_app_under_test_is_not_installed()
    {
        var (h, open) = await AttemptTools(app => app with { BundleId = "dev.e2e.benchmark" });
        h.Fake.Respond(DeviceMethods.AppsOpen, _ =>
            throw new AgentDeviceError("APP_NOT_INSTALLED", "No app found matching \"dev.e2e.benchmark\"")
        );
        var failure = await Assert.ThrowsAsync<ConfigurationException>(() => open("{}"));
        Assert.Equal("TEST_SETUP_FAILED", failure.Code);
        Assert.Contains("dev.e2e.benchmark is not installed on the device", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Omit app", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rejects_an_explicit_null_app_instead_of_returning_to_the_app_under_test()
    {
        var (h, open) = await AttemptTools(app => app with { BundleId = "dev.e2e.benchmark" });
        var before = h.Fake.Calls.Count;
        var failure = await Assert.ThrowsAsync<TestException>(() => open("""{"app":null,"relaunch":true}"""));
        Assert.Equal("INVALID_ARGUMENT", failure.Code);
        Assert.Equal(before, h.Fake.Calls.Count);
    }

    [Fact]
    public async Task Bounds_readiness_retries_in_open_app_when_the_caller_passes_no_abort_deadline()
    {
        var (h, open) = await AttemptTools(app => app with { BundleId = "dev.e2e.benchmark" });
        h.Fake.Respond(DeviceMethods.AppsOpen, _ => new JsonObject { ["appBundleId"] = "dev.e2e.benchmark" });
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            throw new AgentDeviceError(
                "COMMAND_FAILED",
                "app 'dev.e2e.benchmark' is not running",
                new Dictionary<string, object?> { ["runnerErrorCode"] = "APP_NOT_RUNNING" }
            )
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => open("{}"));
        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.Contains(
            "launched the app, but its screen stayed unreadable",
            failure.Message,
            StringComparison.Ordinal
        );
    }
}
