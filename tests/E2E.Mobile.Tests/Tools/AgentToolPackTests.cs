// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile.Tests.Tools;

public sealed class AgentToolPackTests
{
    private static Engine<object> ForeignEngine() =>
        new()
        {
            Name = "foreign",
            Version = "1",
            Platform = "other",
            AppIdentity = (_, _) => "test-app",
        };

    private static Harness Android() =>
        Harness.Create(options => options with { Platform = MobilePlatform.Android, Device = "emulator-5554" });

    private static Task<string> Run(IReadOnlyDictionary<string, AgentTool> tools, string name, string input) =>
        tools[name].ExecuteAsync((JsonObject)JsonNode.Parse(input)!, CancellationToken.None);

    [Fact]
    public void Scopes_every_tool_to_the_platforms_of_its_engines_and_rejects_a_foreign_handle()
    {
        var ios = Harness.Create().Engine.Definition;
        var android = Android().Engine.Definition;
        var tools = MobileTools.Create(ios);
        Assert.Equal(["alert", "open_app"], tools.Keys.Order());
        Assert.All(tools.Values, tool => Assert.Equal(["ios"], tool.Platforms));
        Assert.All(MobileTools.Create(ios, android).Values, tool => Assert.Equal(["ios", "android"], tool.Platforms));
        var foreign = Assert.Throws<EngineException>(() => MobileTools.Create(ForeignEngine()));
        Assert.Equal("INVALID_STATE", foreign.Code);
        Assert.Contains("use MobileEngine.Create and MobileTools from the E2E.Mobile namespace", foreign.Message);
    }

    [Fact]
    public async Task Keeps_the_TV_remote_in_a_pack_of_its_own_which_presses_the_button_on_the_running_device_once_per_press()
    {
        var tv = Android();
        Assert.DoesNotContain("tv_remote", MobileTools.Create(tv.Engine.Definition).Keys);
        var tools = MobileTools.TvTools(tv.Engine.Definition);
        Assert.Equal(["tv_remote"], tools.Keys);
        Assert.Equal(["android"], tools["tv_remote"].Platforms);
        Assert.True(tools["tv_remote"].Mutates);
        var foreign = Assert.Throws<EngineException>(() => MobileTools.TvTools(ForeignEngine()));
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
        await session.CloseAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
    }

    [Fact]
    public async Task Keeps_the_hinge_in_a_pack_of_its_own_which_folds_the_running_device_to_the_pose()
    {
        var duo = Harness.Create(options => options with { Device = "iPhone Duo" });
        Assert.DoesNotContain("fold", MobileTools.Create(duo.Engine.Definition).Keys);
        var tools = MobileTools.FoldTools(duo.Engine.Definition);
        Assert.Equal(["fold"], tools.Keys);
        Assert.Equal(["ios"], tools["fold"].Platforms);
        Assert.True(tools["fold"].Mutates);
        var foreign = Assert.Throws<EngineException>(() => MobileTools.FoldTools(ForeignEngine()));
        Assert.Equal("INVALID_STATE", foreign.Code);

        var idle = await Assert.ThrowsAsync<EngineException>(() => Run(tools, "fold", """{"pose":"open"}"""));
        Assert.Equal("INVALID_STATE", idle.Code);

        var session = await duo.Boot("ios");
        var before = duo.Fake.Calls.Count;
        Assert.Equal(
            "Unfolded the device flat; the app is on the inner display.",
            await Run(tools, "fold", """{"pose":"open"}""")
        );
        Assert.Equal(
            "Folded the device half-open; the app is on the inner display.",
            await Run(tools, "fold", """{"pose":"half-open"}""")
        );
        Assert.Equal(
            "Folded the device closed; the app is on the outer display.",
            await Run(tools, "fold", """{"pose":"closed"}""")
        );
        const string selection = "\"platform\":\"ios\",\"device\":\"iPhone Duo\"";
        var folds = duo.Fake.Calls.Skip(before).Where(call => call.Method == DeviceMethods.CommandFold).ToList();
        Assert.Collection(
            folds,
            call => JsonAssert.Args("{" + selection + ",\"pose\":\"open\"}", call.Args),
            call => JsonAssert.Args("{" + selection + ",\"pose\":\"half-open\"}", call.Args),
            call => JsonAssert.Args("{" + selection + ",\"pose\":\"closed\"}", call.Args)
        );

        // .NET-only: upstream's zod schema refuses another pose before execute runs.
        var count = duo.Fake.Calls.Count;
        var invalid = await Assert.ThrowsAsync<TestException>(() => Run(tools, "fold", """{"pose":"tent"}"""));
        Assert.Equal("INVALID_ARGUMENT", invalid.Code);
        Assert.Equal(count, duo.Fake.Calls.Count);

        duo.Fake.Respond(DeviceMethods.CommandFold, _ =>
            throw new AgentDeviceError("UNSUPPORTED_OPERATION", "fold is not supported on this device")
        );
        var refused = await Assert.ThrowsAsync<EngineException>(() => Run(tools, "fold", """{"pose":"open"}"""));
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
        await session.CloseAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
    }

    [Fact]
    public async Task Dispatches_to_the_engine_with_a_handle_open_and_refuses_with_none()
    {
        var iosHarness = Harness.Create();
        var androidHarness = Android();
        iosHarness.Fake.Respond(DeviceMethods.AppsOpen, _ => new JsonObject { ["appName"] = "Reminders" });
        androidHarness.Fake.Respond(DeviceMethods.AppsOpen, _ => new JsonObject { ["appName"] = "Clock" });
        var tools = MobileTools.Create(iosHarness.Engine.Definition, androidHarness.Engine.Definition);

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
        await androidSession.CloseAsync(TimeSpan.FromSeconds(5), CancellationToken.None);

        await iosHarness.Boot("ios");
        Assert.Equal("Opened Reminders.", await Run(tools, "open_app", """{"app":"Reminders"}"""));
        JsonAssert.Args(
            """{"snapshot":false,"app":"Reminders","platform":"ios"}""",
            iosHarness.Fake.LastArgs("apps.open")
        );
    }

    [Fact]
    public async Task Picks_the_surface_of_the_calling_attempt_when_several_are_open()
    {
        var h = Harness.Create();
        var tools = MobileTools.Create(h.Engine.Definition);

        await using var first = await h.Boot("ios", workerSlot: 0, attemptId: "attempt-1");
        await using var second = await h.Boot("ios", workerSlot: 1, attemptId: "attempt-2");

        // Two surfaces are open, so outside an attempt the tools refuse.
        var idle = await Assert.ThrowsAsync<EngineException>(() => Run(tools, "alert", """{"action":"dismiss"}"""));
        Assert.Equal("INVALID_STATE", idle.Code);

        using (var published = Attempts.PublishAttempt(new PublishedAttempt { AttemptId = "attempt-1" }))
        {
            // Inside the attempt-1 flow the tools pick its surface, not the other one.
            var raw = MobileTools.UnstableDeviceSession(h.Engine.Definition);
            Assert.Equal(MobilePlatform.Ios, raw.Platform);
            Assert.Equal(Harness.SessionFor("ios", 0), raw.Session);
            Assert.Same(first.Client, raw.Client);
        }

        using (var published = Attempts.PublishAttempt(new PublishedAttempt { AttemptId = "attempt-2" }))
        {
            var raw = MobileTools.UnstableDeviceSession(h.Engine.Definition);
            Assert.Equal(MobilePlatform.Ios, raw.Platform);
            Assert.Equal(Harness.SessionFor("ios", 1), raw.Session);
            Assert.Same(second.Client, raw.Client);
        }

        // An attempt with no open surface still refuses.
        using (var published = Attempts.PublishAttempt(new PublishedAttempt { AttemptId = "no-such-attempt" }))
        {
            var none = Assert.Throws<EngineException>(() => MobileTools.UnstableDeviceSession(h.Engine.Definition));
            Assert.Equal("INVALID_STATE", none.Code);
            Assert.Contains("no mobile device is open for the calling attempt", none.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Routes_a_serial_group_member_to_the_surface_of_its_group_when_several_are_open()
    {
        var h = Harness.Create();
        var tools = MobileTools.Create(h.Engine.Definition);

        // Two parallel serial groups: each group's shared session is open.
        await using var first = await h.Boot("ios", workerSlot: 0, attemptId: "group-1");
        await using var second = await h.Boot("ios", workerSlot: 1, attemptId: "group-2");

        // Two surfaces are open, so outside an attempt the tools refuse.
        var idle = await Assert.ThrowsAsync<EngineException>(() => Run(tools, "alert", """{"action":"dismiss"}"""));
        Assert.Equal("INVALID_STATE", idle.Code);

        // A serial group member of group 1: its attempt id is the member's, prefixed by the group's id.
        using (var published = Attempts.PublishAttempt(new PublishedAttempt { AttemptId = "group-1:member:0" }))
        {
            var raw = MobileTools.UnstableDeviceSession(h.Engine.Definition);
            Assert.Equal(MobilePlatform.Ios, raw.Platform);
            Assert.Equal(Harness.SessionFor("ios", 0), raw.Session);
            Assert.Same(first.Client, raw.Client);

            // The member calls a device tool, so the call goes to its group's device.
            Assert.Equal("Alert dismissed.", await Run(tools, "alert", """{"action":"dismiss"}"""));
            JsonAssert.Args("""{"platform":"ios","action":"dismiss"}""", h.Fake.LastArgs("command.alert"));
        }

        // A member of no open group still refuses.
        using (var published = Attempts.PublishAttempt(new PublishedAttempt { AttemptId = "group-3:member:0" }))
        {
            var none = Assert.Throws<EngineException>(() => MobileTools.UnstableDeviceSession(h.Engine.Definition));
            Assert.Equal("INVALID_STATE", none.Code);
            Assert.Contains("no mobile device is open for the calling attempt", none.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Routes_to_the_only_open_surface_when_the_calling_attempt_has_no_own_surface()
    {
        var h = Harness.Create();

        await using var first = await h.Boot("ios", workerSlot: 0, attemptId: "shared-1");

        // A serial group's member attempt has its own id, so the only open surface is still the answer.
        using (var published = Attempts.PublishAttempt(new PublishedAttempt { AttemptId = "member-1" }))
        {
            var raw = MobileTools.UnstableDeviceSession(h.Engine.Definition);
            Assert.Equal(MobilePlatform.Ios, raw.Platform);
            Assert.Equal(Harness.SessionFor("ios", 0), raw.Session);
            Assert.Same(first.Client, raw.Client);
        }
    }

    [Fact]
    public async Task Hands_a_custom_tool_the_open_handles_session_and_client()
    {
        var iosHarness = Harness.Create();
        var androidHarness = Android();
        var ios = iosHarness.Engine.Definition;
        var android = androidHarness.Engine.Definition;

        Assert.Equal(
            "INVALID_STATE",
            Assert.Throws<EngineException>(() => MobileTools.UnstableDeviceSession(ios, android)).Code
        );

        var androidSession = await androidHarness.Boot("android");
        var raw = MobileTools.UnstableDeviceSession(ios, android);
        Assert.Equal(MobilePlatform.Android, raw.Platform);
        Assert.Equal(Harness.SessionFor("android", 0), raw.Session);
        Assert.Same(androidSession.Client, raw.Client);

        var iosSession = await iosHarness.Boot("ios");
        var several = Assert.Throws<EngineException>(() => MobileTools.UnstableDeviceSession(ios, android));
        Assert.Equal("INVALID_STATE", several.Code);
        Assert.Contains("several mobile devices are open", several.Message, StringComparison.Ordinal);

        await iosSession.CloseAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        await androidSession.CloseAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        Assert.Equal(
            "INVALID_STATE",
            Assert.Throws<EngineException>(() => MobileTools.UnstableDeviceSession(ios, android)).Code
        );

        await iosSession.DisposeAsync();
        await androidSession.DisposeAsync();
        Assert.Equal("INVALID_STATE", Assert.Throws<EngineException>(() => raw.Client).Code);
        Assert.Equal(
            "INVALID_STATE",
            Assert.Throws<EngineException>(() => MobileTools.UnstableDeviceSession(ForeignEngine())).Code
        );
    }

    [Fact]
    public async Task Refuses_a_link_the_model_hands_to_open_app_before_the_device_sees_it()
    {
        var h = Harness.Create();
        h.Fake.Respond(DeviceMethods.AppsOpen, _ => new JsonObject { ["appName"] = "Settings" });
        await h.Boot("ios");
        var tools = MobileTools.Create(h.Engine.Definition);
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
        var tools = MobileTools.Create(h.Engine.Definition);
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
