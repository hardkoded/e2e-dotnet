// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.EngineDevice;
using E2E.MobileExperimental.Tests.Helpers;

namespace E2E.MobileExperimental.Tests.Tools;

/// <summary>Upstream's <c>describe('agent tool pack')</c> of <c>tools.test.ts</c>.</summary>
public sealed class AgentToolPackTests : HarnessTestBase
{
    private async Task<Harness> Started(HarnessOptions options, string? bundleId = null)
    {
        var h = NewHarness(options with { BundleId = bundleId }, pinned: false);
        await h.StartAsync();
        return h;
    }

    private static Engine<object> ForeignEngine() =>
        new()
        {
            Name = "other",
            Version = "1",
            Platform = "other",
            AppIdentity = (_, _) => "other",
        };

    private static Task<string> Run(IReadOnlyDictionary<string, AgentTool> tools, string name, string input) =>
        tools[name].ExecuteAsync((JsonObject)JsonNode.Parse(input)!, CancellationToken.None);

    private static HarnessOptions Android() => new() { Platform = Platform.Android, Device = ["emulator-5554"] };

    [Fact]
    public void Scopes_every_tool_to_the_platforms_of_its_engines_and_rejects_a_foreign_handle()
    {
        var ios = NewHarness().Engine;
        var android = NewHarness(new HarnessOptions { Platform = Platform.Android }).Engine;
        var tools = MobileTools.Create(ios);
        Assert.Equal(["alert", "open_app"], tools.Keys.Order());
        Assert.All(tools.Values, tool => Assert.Equal(["ios"], tool.Platforms));
        Assert.All(MobileTools.Create(ios, android).Values, tool => Assert.Equal(["ios", "android"], tool.Platforms));
        var foreign = Assert.Throws<EngineException>(() => MobileTools.Create(ForeignEngine()));
        Assert.Equal("INVALID_STATE", foreign.Code);
        Assert.Contains(
            "use MobileEngine.Create and MobileTools from the E2E.MobileExperimental namespace",
            foreign.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Dispatches_to_the_engine_with_a_handle_open_and_refuses_with_none()
    {
        var iosH = await Started(new HarnessOptions());
        var androidH = await Started(Android());
        iosH.Fake.Respond("listApps", () => Apps("com.apple.reminders", "Reminders"));
        androidH.Fake.Respond("listApps", () => Apps("com.android.deskclock", "Clock"));
        var tools = MobileTools.Create(iosH.Engine, androidH.Engine);

        var idle = await Assert.ThrowsAsync<EngineException>(() => Run(tools, "alert", """{"action":"dismiss"}"""));
        Assert.Equal("INVALID_STATE", idle.Code);

        await androidH.OpenAsync();
        Assert.Equal("Opened Clock.", await Run(tools, "open_app", """{"app":"Clock","relaunch":true}"""));
        Assert.Equal("Alert dismissed.", await Run(tools, "alert", """{"action":"dismiss"}"""));
        Assert.Equal(["openSession", "listApps", "openApp", "snapshot", "alert"], androidH.Fake.Methods());
        var clock = Assert.IsType<AppOpenParams>(androidH.Fake.LastArgs("openApp")![0]);
        Assert.Equal("com.android.deskclock", clock.BundleId);
        Assert.True(clock.Relaunch);
        Assert.Equal(AlertAction.Dismiss, androidH.Fake.LastArgs("alert")![0]);
        Assert.Equal(["openSession"], iosH.Fake.Methods());
        await androidH.Handle.Dispose!(Harness.Cleanup());

        await iosH.OpenAsync();
        Assert.Equal("Opened Reminders.", await Run(tools, "open_app", """{"app":"Reminders"}"""));
        var reminders = Assert.IsType<AppOpenParams>(iosH.Fake.LastArgs("openApp")![0]);
        Assert.Equal("com.apple.reminders", reminders.BundleId);
        Assert.False(reminders.Relaunch);
    }

    private static IReadOnlyList<InstalledAppInfo> Apps(string bundleId, string name) =>
        [
            new InstalledAppInfo
            {
                BundleId = bundleId,
                Name = name,
                System = true,
            },
        ];

    [Fact]
    public async Task Keeps_the_TV_remote_in_a_pack_of_its_own_which_presses_the_button_on_the_running_device_once_per_press()
    {
        var h = NewHarness(Android(), pinned: false);
        var (tv, fake) = (h.Engine, h.Fake);
        Assert.DoesNotContain("tv_remote", MobileTools.Create(tv).Keys);
        var tools = MobileTools.TvTools(tv);
        Assert.Equal(["tv_remote"], tools.Keys);
        Assert.True(tools["tv_remote"].Mutates);
        Assert.Equal(["android"], tools["tv_remote"].Platforms);
        var foreign = Assert.Throws<EngineException>(() => MobileTools.TvTools(ForeignEngine()));
        Assert.Equal("INVALID_STATE", foreign.Code);

        await h.StartAsync();
        var idle = await Assert.ThrowsAsync<EngineException>(() => Run(tools, "tv_remote", """{"key":"down"}"""));
        Assert.Equal("INVALID_STATE", idle.Code);

        await h.OpenAsync();
        var before = fake.Calls.Count;
        Assert.Equal("Pressed play-pause on the remote.", await Run(tools, "tv_remote", """{"key":"play-pause"}"""));
        Assert.Equal(
            "Pressed down on the remote 3 times.",
            await Run(tools, "tv_remote", """{"key":"down","times":3}""")
        );
        Assert.Equal(
            """[["pressRemote","play-pause"],["pressRemote","down"],["pressRemote","down"],["pressRemote","down"]]""",
            fake.SentJson(before)
        );

        fake.Respond("pressRemote", () =>
            throw new Refusal(DriverErrorCode.UnsupportedCapability, "tv-remote is not supported on this device")
        );
        var refused = await Assert.ThrowsAsync<EngineException>(() => Run(tools, "tv_remote", """{"key":"menu"}"""));
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
    }

    [Fact]
    public async Task Keeps_the_hinge_in_a_pack_of_its_own_which_folds_the_running_device_to_the_pose()
    {
        var h = NewHarness(new HarnessOptions { Device = ["iPhone Duo"] }, pinned: false);
        var (duo, fake) = (h.Engine, h.Fake);
        Assert.DoesNotContain("fold", MobileTools.Create(duo).Keys);
        var tools = MobileTools.FoldTools(duo);
        Assert.Equal(["fold"], tools.Keys);
        Assert.True(tools["fold"].Mutates);
        Assert.Equal(["ios"], tools["fold"].Platforms);
        var foreign = Assert.Throws<EngineException>(() => MobileTools.FoldTools(ForeignEngine()));
        Assert.Equal("INVALID_STATE", foreign.Code);

        await h.StartAsync();
        var idle = await Assert.ThrowsAsync<EngineException>(() => Run(tools, "fold", """{"pose":"open"}"""));
        Assert.Equal("INVALID_STATE", idle.Code);

        await h.OpenAsync();
        var before = fake.Calls.Count;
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
        Assert.Equal(
            [FoldPose.Open, FoldPose.HalfOpen, FoldPose.Closed],
            fake.Of("fold", before).Select(args => (FoldPose)args[0]!)
        );

        fake.Respond("fold", () =>
            throw new Refusal(DriverErrorCode.UnsupportedCapability, "fold is not supported on this device")
        );
        var refused = await Assert.ThrowsAsync<EngineException>(() => Run(tools, "fold", """{"pose":"open"}"""));
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
    }

    [Fact]
    public async Task Hands_a_custom_tool_the_open_handles_device_and_driver()
    {
        var iosH = await Started(new HarnessOptions());
        var androidH = await Started(Android());
        var (ios, android) = (iosH.Engine, androidH.Engine);

        var none = Assert.Throws<EngineException>(() => MobileTools.UnstableDeviceSession(ios, android));
        Assert.Equal("INVALID_STATE", none.Code);
        var foreign = Assert.Throws<EngineException>(() => MobileTools.UnstableDeviceSession(ForeignEngine()));
        Assert.Equal("INVALID_STATE", foreign.Code);

        await androidH.OpenAsync();
        var session = MobileTools.UnstableDeviceSession(ios, android);
        Assert.Equal(Platform.Android, session.Platform);
        Assert.Equal($"e2e-run_1-{Harness.IosTarget}-0", session.Session);
        Assert.Equal("emulator-5554", session.DeviceId);
        Assert.Equal("Pixel 9", session.DeviceName);
        var locked = await session.Driver.IsLocked(new DriverCall(1_000, CancellationToken.None));
        Assert.True(locked.Ok);
        Assert.False(locked.Value);
        Assert.Contains("isLocked", androidH.Fake.Methods());

        await iosH.OpenAsync();
        var several = Assert.Throws<EngineException>(() => MobileTools.UnstableDeviceSession(ios, android));
        Assert.Equal("INVALID_STATE", several.Code);
        Assert.Contains("several mobile devices are open", several.Message, StringComparison.Ordinal);
        await iosH.Handle.Dispose!(Harness.Cleanup());
        await androidH.Handle.Dispose!(Harness.Cleanup());
        var closed = Assert.Throws<EngineException>(() => MobileTools.UnstableDeviceSession(ios, android));
        Assert.Equal("INVALID_STATE", closed.Code);
        await iosH.Worker.Dispose(Harness.Cleanup());
        await androidH.Worker.Dispose(Harness.Cleanup());
    }

    [Fact]
    public async Task Refuses_a_link_the_model_hands_to_open_app_before_the_device_sees_it()
    {
        var h = await Started(new HarnessOptions());
        await h.OpenAsync();
        var (ios, fake) = (h.Engine, h.Fake);
        var tools = MobileTools.Create(ios);
        Task<string> Open(string app) => Run(tools, "open_app", new JsonObject { ["app"] = app }.ToJsonString());
        var before = fake.Calls.Count;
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
            var failure = await Assert.ThrowsAnyAsync<E2EException>(() => Open(denied));
            Assert.Equal("POLICY_DENIED", failure.Code);
        }

        foreach (var link in new[] { "https://example.com/verify", "myapp://orders/42" })
        {
            var failure = await Assert.ThrowsAnyAsync<E2EException>(() => Open(link));
            Assert.Equal("INVALID_ARGUMENT", failure.Code);
            Assert.Contains("screen.navigate", failure.Message, StringComparison.Ordinal);
        }

        Assert.Equal(before, fake.Calls.Count);
        Assert.Contains("not a URL", tools["open_app"].Description, StringComparison.Ordinal);
        Assert.Equal("Opened com.apple.Preferences.", await Open("com.apple.Preferences"));
        var opened = Assert.IsType<AppOpenParams>(fake.LastArgs("openApp")![0]);
        Assert.Equal(ScreenHelpers.SettingsId, opened.BundleId);
        Assert.False(opened.Relaunch);
    }

    private async Task<(Func<string, Task<string>> Open, FakeDriver Fake)> OpenTools(
        Action<Harness> script,
        string? bundleId
    )
    {
        var h = await Started(new HarnessOptions(), bundleId);
        script(h);
        await h.OpenAsync();
        var tools = MobileTools.Create(h.Engine);
        return (input => Run(tools, "open_app", input), h.Fake);
    }

    [Fact]
    public async Task Returns_to_the_app_under_test_when_open_app_names_no_app()
    {
        var (open, fake) = await OpenTools(_ => { }, "dev.e2e.benchmark");
        Assert.Equal("Opened the app under test (dev.e2e.benchmark).", await open("{}"));
        var first = Assert.IsType<AppOpenParams>(fake.LastArgs("openApp")![0]);
        Assert.Equal("dev.e2e.benchmark", first.BundleId);
        Assert.False(first.Relaunch);
        Assert.Equal("Opened the app under test (dev.e2e.benchmark).", await open("""{"relaunch":true}"""));
        var second = Assert.IsType<AppOpenParams>(fake.LastArgs("openApp")![0]);
        Assert.Equal("dev.e2e.benchmark", second.BundleId);
        Assert.True(second.Relaunch);
    }

    [Fact]
    public async Task Asks_for_an_app_when_the_target_pins_none()
    {
        var (open, fake) = await OpenTools(_ => { }, null);
        var before = fake.Calls.Count;
        var failure = await Assert.ThrowsAsync<EngineException>(() => open("{}"));
        Assert.Equal("INVALID_STATE", failure.Code);
        Assert.Contains("needs the app", failure.Message, StringComparison.Ordinal);
        Assert.Equal(before, fake.Calls.Count);
    }

    [Theory]
    [InlineData("e2eBenchmark")]
    [InlineData("dev.e2e.benchmrk")]
    public async Task Points_a_name_which_no_installed_app_matches_at_the_app_under_test(string app)
    {
        var (open, _) = await OpenTools(
            h =>
                h.Fake.Respond("openApp", a =>
                    throw new Refusal(
                        DriverErrorCode.AppNotInstalled,
                        $"{a.Arg<AppOpenParams>(0).BundleId} is not installed"
                    )
                ),
            "dev.e2e.benchmark"
        );
        var failure = await Assert.ThrowsAsync<TestException>(() =>
            open(new JsonObject { ["app"] = app }.ToJsonString())
        );
        Assert.Equal("INVALID_ARGUMENT", failure.Code);
        Assert.Contains("Omit app to return to the app under test", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reports_a_setup_error_when_the_app_under_test_is_not_installed()
    {
        var (open, _) = await OpenTools(
            h =>
                h.Fake.Respond("openApp", () =>
                    throw new Refusal(DriverErrorCode.AppNotInstalled, "No app found matching \"dev.e2e.benchmark\"")
                ),
            "dev.e2e.benchmark"
        );
        var failure = await Assert.ThrowsAnyAsync<E2EException>(() => open("{}"));
        Assert.Equal("TEST_SETUP_FAILED", failure.Code);
        Assert.Contains("dev.e2e.benchmark is not installed on the device", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Omit app", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bounds_readiness_retries_in_open_app_when_the_caller_passes_no_abort_deadline()
    {
        var clock = new TestClock();
        var h = await Started(new HarnessOptions { Time = clock }, "dev.e2e.benchmark");
        h.Fake.Respond("snapshot", () =>
            throw new Refusal(DriverErrorCode.AppNotOpen, "dev.e2e.benchmark is not running")
        );
        await h.OpenAsync();
        var tools = MobileTools.Create(h.Engine);
        // The test drives the clock in small steps: a clock that advances itself can end a read's budget before the read answers.
        clock.ManualTimers = true;
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            EngineDeviceHelpers.DrivenAsync(Run(tools, "open_app", "{}"), clock, stepMs: 20)
        );
        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.Contains(
            "launched the app, but its screen stayed unreadable",
            failure.Message,
            StringComparison.Ordinal
        );
    }
}
