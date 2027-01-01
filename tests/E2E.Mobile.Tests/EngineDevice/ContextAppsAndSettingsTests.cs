// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;
using static E2E.Mobile.Tests.RawNodes;
using static E2E.Mobile.Tests.Screens;

namespace E2E.Mobile.Tests.EngineDevice;

/// <summary>Upstream's <c>describe('context apps and settings')</c> in packages/mobile/tests/unit/engine-device-apps.test.ts.</summary>
public sealed class ContextAppsAndSettingsTests
{
    /// <summary>
    /// Upstream's <c>puts the locator, keyboard, navigate, and back on screen and the builds on app, not on context</c>.
    /// Partial: upstream passes an unread fake screen to <c>screen.locator</c> and expects <c>INVALID_LOCATOR</c>; the port's <see cref="Screen"/>
    /// has internal constructors, so no screen outside e2e can exist and the selector is checked on a real screen.
    /// </summary>
    [Fact]
    public async Task Partial_Puts_the_locator_keyboard_navigate_and_back_on_screen_and_the_builds_on_app_not_on_context()
    {
        var harness = Harness.Create();
        var (worker, handle) = await Started(harness);
        try
        {
            var session = Assert.Single(harness.Engine.ActiveSurfaces);
            var screen = new Screen(
                session.ObserveAsync,
                session.PerformAsync,
                () => CancellationToken.None,
                () => { },
                TimeSpan.FromSeconds(5),
                TimeSpan.FromSeconds(5),
                locate: async (expression, timeout, token) =>
                    (await session.LocateAsync(expression, timeout, token)).ToArray()
            );
            var step = new TestEngineSteps();
            var extension = handle.Extend!(step, screen);
            var info = new EngineScreen(OperationContext.FirstScreen, "", false, true);

            var context = Assert.IsType<Device>(extension.Context);
            Assert.NotNull(typeof(Device).GetMethod("SetLocaleAsync", BindingFlags.Public | BindingFlags.Instance));
            var contextMembers = typeof(Device)
                .GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Select(method => method.Name)
                .Concat(
                    typeof(Device)
                        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                        .Select(property => property.Name)
                )
                .ToHashSet(StringComparer.Ordinal);
            Assert.All(
                new[]
                {
                    "ViewportAsync",
                    "Locator",
                    "Keyboard",
                    "DismissKeyboardAsync",
                    "IsKeyboardShownAsync",
                    "BackAsync",
                    "OpenLinkAsync",
                    "OpenAppAsync",
                    "CloseAppAsync",
                    "InstallAppAsync",
                    "UninstallAppAsync",
                    "IsAppInstalledAsync",
                },
                moved => Assert.DoesNotContain(moved, contextMembers)
            );

            var app = Assert.IsType<MobileApp>(extension.App);
            Assert.Equal(
                ["InstallAsync", "IsInstalledAsync", "UninstallAsync"],
                typeof(MobileApp)
                    .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .Select(method => method.Name)
                    .Order(StringComparer.Ordinal)
                    .ToArray()
            );

            var screenMembers = Assert.IsType<MobileScreenMembers>(extension.Screen!(screen, info, step));
            Assert.Equal(
                ["Locator", "ViewportAsync"],
                typeof(MobileScreenMembers)
                    .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .Select(method => method.Name)
                    .Order(StringComparer.Ordinal)
                    .ToArray()
            );
            Assert.IsType<Locator>(screenMembers.Locator("id=ABOUT"));

            // The keyboard keeps core's keys and adds isShown beside them.
            var core = new global::E2E.Keyboard(screen);
            var keyboard = Assert.IsType<MobileKeyboard>(extension.Keyboard!(core, info, step));
            Assert.Contains("IsShownAsync", keyboard.GetType().GetMethods().Select(method => method.Name));
            Assert.Equal(typeof(MobileKeyboard), typeof(MobileKeyboard).GetMethod("IsShownAsync")!.DeclaringType);
            Assert.Equal(
                typeof(global::E2E.Keyboard),
                typeof(MobileKeyboard)
                    .GetMethod("TypeAsync", [typeof(string), typeof(ActionOptions), typeof(CancellationToken)])!
                    .DeclaringType
            );
            Assert.Equal(
                typeof(global::E2E.Keyboard),
                typeof(MobileKeyboard)
                    .GetMethod("PressAsync", [typeof(string), typeof(ActionOptions), typeof(CancellationToken)])!
                    .DeclaringType
            );
            Assert.Equal(
                typeof(global::E2E.Keyboard),
                typeof(MobileKeyboard)
                    .GetMethod("DismissAsync", [typeof(ActionOptions), typeof(CancellationToken)])!
                    .DeclaringType
            );
            Assert.NotNull(app);
        }
        finally
        {
            await Ended(worker, handle);
        }
    }

    private static async Task<(TestWorker Worker, EngineSessionHandle Handle)> Started(Harness harness)
    {
        var worker = await TestWorker.StartAsync(harness);
        return (worker, await worker.OpenAsync());
    }

    private static async Task Ended(TestWorker worker, EngineSessionHandle handle)
    {
        await handle.Dispose!(new EngineDisposeOptions { Timeout = TimeSpan.FromSeconds(5) });
        await worker.DisposeAsync();
    }

    private static Task Tap(MobileSurface session, SemanticNode node) =>
        session.PerformAsync(node, new LocatorAction.Tap(), OperationContext.Test, CancellationToken.None);

    /// <summary>One <c>tv_remote</c> call, as the agent makes it.</summary>
    private static Task<string> RemoteTool(Harness h, string key) =>
        MobileTools
            .TvTools(h.Engine.Definition)["tv_remote"]
            .ExecuteAsync(new JsonObject { ["key"] = key }, CancellationToken.None);

    private static Harness Android(string? bundleId = null, bool pinned = true) =>
        Harness.Create(
            options => options with { Platform = MobilePlatform.Android },
            pinned,
            app => bundleId is null ? app : app with { BundleId = bundleId }
        );

    private static void AssertSelected(JsonObject selection, JsonNode? args)
    {
        foreach (var (key, value) in selection)
        {
            Assert.True(
                JsonNode.DeepEquals(value, args?[key]),
                $"expected {key} {value} in {args?.ToJsonString() ?? "null"}"
            );
        }
    }

    private static async Task NamesThePinnedDevice(Harness h, string artifactsDir, string udid)
    {
        var session = await OpenAttempt(h, artifactsDir);
        var before = h.Fake.Calls.Count;
        try
        {
            var device = session.Device;

            // closeApp ends agent-device's session, so from here on only the selection says which device is meant.
            await device.CloseAppAsync();
            await device.ClearKeychainAsync();
            await device.SetAppearanceAsync(Appearance.Dark);
            await session.StartVideoAsync(CancellationToken.None);
            await session.ClearStateAsync(CancellationToken.None);
            await session.RestartAsync(CancellationToken.None);

            // These read the app the session has open: with a selection, Android would answer for the launcher after a closeApp.
            await device.ForegroundAppAsync();
            await session.ObserveAsync(CancellationToken.None);
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }

        await session.DisposeAsync();
        var selection = "\"platform\":\"ios\",\"udid\":\"" + udid + "\"";
        // Disposing the session stops the recording it started, which is a second record call.
        var recording = h.Fake.Calls.First(call => call.Method == DeviceMethods.RecordingRecord);
        AssertSelected(JsonNode.Parse("{" + selection + "}")!.AsObject(), recording.Args);
        Assert.Equal("start", recording.Args?["action"]?.GetValue<string>());
        JsonAssert.Calls(
            h.Fake.Calls.Where(call => call.Method != DeviceMethods.RecordingRecord),
            before,
            ("apps.close", "{" + selection + ",\"app\":\"Settings\"}"),
            ("settings.update", "{" + selection + ",\"setting\":\"reset-keychain\",\"state\":\"clear\"}"),
            ("settings.update", "{" + selection + ",\"setting\":\"appearance\",\"state\":\"dark\"}"),
            (
                "settings.update",
                "{" + selection + ",\"setting\":\"clear-app-state\",\"state\":\"clear\",\"app\":\"Settings\"}"
            ),
            (
                "settings.update",
                "{"
                    + selection
                    + ",\"setting\":\"permission\",\"permission\":\"all\",\"state\":\"reset\",\"app\":\"Settings\"}"
            ),
            ("apps.open", "{" + selection + ",\"snapshot\":false,\"app\":\"Settings\",\"relaunch\":true}"),
            ("capture.snapshot", """{"interactiveOnly":true}"""),
            ("command.appState", "{}"),
            ("capture.snapshot", """{"interactiveOnly":false}""")
        );
    }

    private static JsonObject LocaleResult(JsonObject? args, string? previous) =>
        new() { ["locale"] = args?["state"]?.DeepClone(), ["previousLocale"] = previous };

    private static string LocaleCalls(Harness h, int skip) =>
        string.Join(
            ",",
            h.Fake.Calls.Skip(skip).Select(call => call.Method + ":" + call.Args?["state"]?.GetValue<string>())
        );

    [Fact]
    public async Task Installs_a_build_from_a_test_replacing_by_default_and_removing_first_on_reinstall()
    {
        // The harness's project root, /project, is not on disk: boot it on a temp directory that holds the build.
        using var project = new TempBuilds();
        project.Create("b/App.app");
        var build = project.Full("b/App.app");
        var h = Harness.Create(projectRoot: project.Root);
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.AppsInstall, _ => new JsonObject
        {
            ["app"] = build,
            ["appPath"] = build,
            ["platform"] = "ios",
            ["bundleId"] = "com.example.app",
        });
        h.Fake.Respond(DeviceMethods.AppsReinstall, args => new JsonObject
        {
            ["app"] = args?["app"]?.DeepClone(),
            ["appPath"] = build,
            ["platform"] = "ios",
        });
        var device = session.Device;
        var before = h.Fake.Calls.Count;
        Assert.Equal(
            new InstalledApp("com.example.app", "com.example.app"),
            await device.InstallAppAsync("./b/App.app")
        );
        Assert.Equal(
            new InstalledApp("Settings"),
            await device.InstallAppAsync(build, new InstallAppOptions { Reinstall = true })
        );
        Assert.Equal(
            new InstalledApp("com.other"),
            await device.InstallAppAsync(build, new InstallAppOptions { App = "com.other", Reinstall = true })
        );
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            ("apps.install", JsonSerializer.Serialize(new { platform = "ios", appPath = build })),
            (
                "apps.reinstall",
                JsonSerializer.Serialize(
                    new
                    {
                        platform = "ios",
                        app = "Settings",
                        appPath = build,
                    }
                )
            ),
            (
                "apps.reinstall",
                JsonSerializer.Serialize(
                    new
                    {
                        platform = "ios",
                        app = "com.other",
                        appPath = build,
                    }
                )
            )
        );

        var free = Harness.Create(pinned: false);
        var freeSession = await OpenAttempt(free);
        var refused = await Assert.ThrowsAsync<EngineException>(() =>
            freeSession.Device.InstallAppAsync(build, new InstallAppOptions { Reinstall = true })
        );
        Assert.Equal("INVALID_STATE", refused.Code);
        Assert.Equal(["devices.boot"], free.Fake.Methods());
    }

    [Fact]
    public async Task Refuses_a_build_path_with_nothing_at_it_as_INVALID_ARGUMENT_before_any_device_command()
    {
        var h = Harness.Create(app: app => app with { AppPath = "../elsewhere/Missing.app" });
        var session = await OpenAttempt(h);
        var device = session.Device;
        var before = h.Fake.Calls.Count;
        foreach (var missing in new[] { "../missing/App.app", "/missing/App.app" })
        {
            var refused = await Assert.ThrowsAsync<TestException>(() => device.InstallAppAsync(missing));
            Assert.Equal("INVALID_ARGUMENT", refused.Code);
            Assert.Equal(
                $"app.install({JsonSerializer.Serialize(missing)}): no build at {Path.GetFullPath(missing, Harness.ProjectRoot)}; the path resolves against the project root",
                refused.Message
            );
            var again = await Assert.ThrowsAsync<TestException>(() =>
                device.InstallAppAsync(missing, new InstallAppOptions { Reinstall = true })
            );
            Assert.Equal("INVALID_ARGUMENT", again.Code);
        }

        var empty = await Assert.ThrowsAsync<TestException>(() => device.InstallAppAsync(""));
        Assert.Equal("INVALID_ARGUMENT", empty.Code);
        Assert.Equal([], h.Fake.Calls.Skip(before).ToList());
    }

    [Fact]
    public async Task Uninstalls_and_looks_up_apps_by_id_or_listed_name_the_pinned_app_by_default()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.AppsUninstall, args => new JsonObject
        {
            ["app"] = args?["app"]?.DeepClone(),
            ["wasInstalled"] = args?["app"]?.GetValue<string>() != "dev.gone",
        });
        h.Fake.Respond(DeviceMethods.AppsList, _ => new JsonArray(
            "Settings (com.apple.Preferences)",
            "e2e Benchmark (dev.e2e.benchmark)",
            "dev.bare.package"
        ));
        var device = session.Device;
        var before = h.Fake.Calls.Count;
        Assert.True(await device.IsAppInstalledAsync("dev.e2e.benchmark"));
        Assert.True(await device.IsAppInstalledAsync("e2e Benchmark"));
        Assert.True(await device.IsAppInstalledAsync("dev.bare.package"));
        Assert.False(await device.IsAppInstalledAsync("dev.e2e"));
        Assert.True(await device.IsAppInstalledAsync());
        Assert.True(await device.UninstallAppAsync("dev.e2e.benchmark"));
        Assert.False(await device.UninstallAppAsync("dev.gone"));
        Assert.True(await device.UninstallAppAsync());
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            ("apps.list", """{"platform":"ios","appsFilter":"all"}"""),
            ("apps.list", """{"platform":"ios","appsFilter":"all"}"""),
            ("apps.list", """{"platform":"ios","appsFilter":"all"}"""),
            ("apps.list", """{"platform":"ios","appsFilter":"all"}"""),
            ("apps.list", """{"platform":"ios","appsFilter":"all"}"""),
            ("apps.uninstall", """{"platform":"ios","app":"dev.e2e.benchmark"}"""),
            ("apps.uninstall", """{"platform":"ios","app":"dev.gone"}"""),
            ("apps.uninstall", """{"platform":"ios","app":"Settings"}""")
        );

        var free = Harness.Create(pinned: false);
        var freeSession = await OpenAttempt(free);
        var uninstall = await Assert.ThrowsAsync<EngineException>(() => freeSession.Device.UninstallAppAsync());
        Assert.Equal("INVALID_STATE", uninstall.Code);
        var lookup = await Assert.ThrowsAsync<EngineException>(() => freeSession.Device.IsAppInstalledAsync());
        Assert.Equal("INVALID_STATE", lookup.Code);
        Assert.Equal(["devices.boot"], free.Fake.Methods());
    }

    [Fact]
    public async Task Issues_one_settings_or_system_command_per_method()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CommandAppState, _ => new JsonObject
        {
            ["platform"] = "ios",
            ["appName"] = "Settings",
            ["appBundleId"] = "com.apple.Preferences",
        });
        h.Fake.Respond(DeviceMethods.CommandLockScreen, args => new JsonObject
        {
            ["action"] = "lock-screen",
            ["state"] = args?["action"]?.GetValue<string>() == "lock" ? "locked" : "unlocked",
            ["message"] = "done",
        });
        h.Fake.Respond(DeviceMethods.CommandClipboard, args =>
            args?["action"]?.GetValue<string>() == "read"
                ? new JsonObject { ["action"] = "read", ["text"] = "pasted" }
                : new JsonObject { ["action"] = "write", ["textLength"] = 1 }
        );
        var device = session.Device;
        var before = h.Fake.Calls.Count;
        await device.SetPermissionAsync(DevicePermission.Camera, PermissionState.Grant);
        await device.SetLocationAsync(new Coordinates(37.3349, -122.009));
        await device.ClearLocationAsync();
        await device.SetAppearanceAsync(Appearance.Dark);
        await device.SetOrientationAsync(DeviceOrientation.LandscapeLeft);
        await device.FoldAsync(FoldPose.HalfOpen);
        await device.SetBiometricsAsync(BiometricSensor.FaceId, BiometricResult.Match);
        await device.SetBiometricsAsync(BiometricSensor.Fingerprint, BiometricResult.NonMatch);
        await device.EnrollBiometricsAsync(BiometricSensor.TouchId, true);
        await device.BackAsync();
        await device.DismissKeyboardAsync();
        await device.OpenAppAsync("Reminders", new OpenAppOptions { Relaunch = true });
        await device.CloseAppAsync();
        Assert.Equal(new ForegroundApp("Settings", "com.apple.Preferences"), await device.ForegroundAppAsync());
        await device.HomeAsync();
        await device.ShakeAsync();
        await device.LockAsync();
        await device.UnlockAsync();
        Assert.False(await device.IsLockedAsync());
        await device.AlertAsync(AlertAction.Accept);
        Assert.Equal("pasted", await device.ClipboardAsync());
        await device.SetClipboardAsync("x");
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            (
                "settings.update",
                """{"setting":"permission","permission":"camera","state":"grant","platform":"ios","app":"Settings"}"""
            ),
            (
                "settings.update",
                """{"platform":"ios","setting":"location","state":"set","latitude":37.3349,"longitude":-122.009}"""
            ),
            ("settings.update", """{"platform":"ios","setting":"location","state":"off"}"""),
            ("settings.update", """{"platform":"ios","setting":"appearance","state":"dark"}"""),
            ("command.orientation", """{"platform":"ios","orientation":"landscape-left"}"""),
            ("command.fold", """{"platform":"ios","pose":"half-open"}"""),
            ("settings.update", """{"platform":"ios","setting":"faceid","state":"match"}"""),
            ("settings.update", """{"platform":"ios","setting":"fingerprint","state":"nonmatch"}"""),
            ("settings.update", """{"platform":"ios","setting":"touchid","state":"enroll"}"""),
            ("command.back", """{"settle":true,"settleQuietMs":150}"""),
            ("command.keyboard", """{"action":"dismiss"}"""),
            ("apps.open", """{"snapshot":false,"app":"Reminders","platform":"ios","relaunch":true}"""),
            ("capture.snapshot", """{"interactiveOnly":true}"""),
            // The close names the pinned app, so agent-device terminates it before the session ends.
            ("apps.close", """{"platform":"ios","app":"Settings"}"""),
            ("command.appState", "{}"),
            ("command.home", """{"platform":"ios"}"""),
            ("command.shake", """{"platform":"ios"}"""),
            ("command.lockScreen", """{"platform":"ios","action":"lock"}"""),
            ("command.lockScreen", """{"platform":"ios","action":"unlock"}"""),
            ("command.lockScreen", """{"platform":"ios","action":"status"}"""),
            ("command.alert", """{"platform":"ios","action":"accept"}"""),
            ("command.clipboard", """{"platform":"ios","action":"read"}"""),
            ("command.clipboard", """{"platform":"ios","action":"write","text":"x"}""")
        );
    }

    [Fact]
    public async Task Changes_a_permission_on_the_pinned_app_by_name_and_on_the_workers_device_with_no_open_first_whatever_the_session_is_on()
    {
        var h = Harness.Create(options => options with { Device = "iPhone 16e" });
        await h.Engine.PrepareAsync(h.PrepareInfo(1), CancellationToken.None);
        var session = await h.Boot("ios", 0);
        var device = session.Device;
        var before = h.Fake.Calls.Count;
        await device.SetPermissionAsync(DevicePermission.Microphone, PermissionState.Reset);
        await device.OpenAppAsync("com.other", new OpenAppOptions { Relaunch = true });
        await device.CloseAppAsync();
        await device.SetPermissionAsync(DevicePermission.Camera, PermissionState.Grant);
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            (
                "settings.update",
                """{"setting":"permission","permission":"microphone","state":"reset","platform":"ios","device":"iPhone 16e","app":"Settings"}"""
            ),
            (
                "apps.open",
                """{"snapshot":false,"app":"com.other","platform":"ios","device":"iPhone 16e","relaunch":true}"""
            ),
            ("capture.snapshot", """{"interactiveOnly":true}"""),
            ("apps.close", """{"platform":"ios","device":"iPhone 16e","app":"Settings"}"""),
            (
                "settings.update",
                """{"setting":"permission","permission":"camera","state":"grant","platform":"ios","device":"iPhone 16e","app":"Settings"}"""
            )
        );
    }

    [Fact]
    public async Task Names_the_pinned_device_on_device_commands_so_the_ones_after_closeApp_still_reach_it_when_other_devices_are_booted_and_leaves_app_commands_to_the_session()
    {
        const string udid = "2BBF3F07-AF66-4F95-82AB-BF442506FC89";
        var h = Harness.Create(options => options with { Device = udid });
        await h.Engine.PrepareAsync(h.PrepareInfo(1), CancellationToken.None);
        h.Fake.Respond(DeviceMethods.CommandAppState, _ => new JsonObject
        {
            ["platform"] = "ios",
            ["appName"] = "Settings",
            ["appBundleId"] = "com.apple.Preferences",
        });
        h.Fake.Respond(DeviceMethods.RecordingRecord, _ => new JsonObject { ["recording"] = "started" });
        var artifactsDir = Directory.CreateTempSubdirectory("e2e-device-fixture-").FullName;
        try
        {
            await NamesThePinnedDevice(h, artifactsDir, udid);
        }
        finally
        {
            Directory.Delete(artifactsDir, recursive: true);
        }
    }

    [Fact]
    public async Task Leaves_the_app_to_agent_devices_session_when_the_target_pins_none()
    {
        var h = Harness.Create(pinned: false);
        var session = await OpenAttempt(h);
        var before = h.Fake.Calls.Count;
        await session.Device.SetPermissionAsync(DevicePermission.Camera, PermissionState.Deny);
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            ("settings.update", """{"setting":"permission","permission":"camera","state":"deny","platform":"ios"}""")
        );
    }

    [Fact]
    public async Task Switches_Android_location_services_on_before_a_fix_since_clearLocation_leaves_them_off_and_reads_the_foreground_package()
    {
        var h = Android("com.android.settings");
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CommandAppState, _ => new JsonObject
        {
            ["platform"] = "android",
            ["package"] = "com.android.settings",
            ["activity"] = ".Main",
        });
        Assert.Equal(
            new ForegroundApp("com.android.settings", "com.android.settings"),
            await session.Device.ForegroundAppAsync()
        );
        var before = h.Fake.Calls.Count;
        var device = session.Device;
        await device.SetLocationAsync(new Coordinates(52.2297, 21.0122));
        await device.ClearLocationAsync();
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            ("settings.update", """{"platform":"android","setting":"location","state":"on"}"""),
            (
                "settings.update",
                """{"platform":"android","setting":"location","state":"set","latitude":52.2297,"longitude":21.0122}"""
            ),
            ("settings.update", """{"platform":"android","setting":"location","state":"off"}""")
        );
    }

    [Fact]
    public async Task Refuses_coordinates_out_of_range_or_not_finite_as_INVALID_ARGUMENT_before_any_device_command()
    {
        var h = Harness.Create(
            options => options with { Platform = MobilePlatform.Android },
            app: app => app with { BundleId = "com.android.settings" }
        );
        var session = await OpenAttempt(h);
        var device = session.Device;
        var before = h.Fake.Calls.Count;
        (Coordinates Coordinates, string Message)[] refused =
        [
            (new Coordinates(152.5, 21.01), "latitude must be a finite number from -90 to 90, got 152.5"),
            (new Coordinates(-90.5, 21.01), "latitude must be a finite number from -90 to 90, got -90.5"),
            (new Coordinates(double.NaN, 21.01), "latitude must be a finite number from -90 to 90, got NaN"),
            (new Coordinates(52.23, 181), "longitude must be a finite number from -180 to 180, got 181"),
            (
                new Coordinates(52.23, double.PositiveInfinity),
                "longitude must be a finite number from -180 to 180, got Infinity"
            ),
        ];
        foreach (var (coordinates, message) in refused)
        {
            var failure = await Assert.ThrowsAsync<TestException>(() => device.SetLocationAsync(coordinates));
            Assert.Equal("INVALID_ARGUMENT", failure.Code);
            Assert.Equal($"context.setLocation: {message}", failure.Message);
        }

        Assert.Equal([], h.Fake.Calls.Skip(before).ToList());

        // The edges themselves are valid.
        await device.SetLocationAsync(new Coordinates(-90, 180));
        JsonAssert.Args(
            """{"platform":"android","setting":"location","state":"set","latitude":-90,"longitude":180}""",
            h.Fake.LastArgs("settings.update")
        );
    }

    [Fact]
    public async Task Opens_a_link_into_the_pinned_app_or_a_named_one_and_the_location_follows_the_app_it_landed_in()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.AppsOpen, _ => new JsonObject
        {
            ["session"] = "s",
            ["appName"] = "Benchmark",
            ["appBundleId"] = "dev.e2e.benchmark",
        });
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => FakeDeviceClient.NodesOnly(RawNodes.SettingsNodes));
        var device = session.Device;
        var before = h.Fake.Calls.Count;
        await device.OpenLinkAsync("e2e-benchmark://orders/42?token=abc");
        await device.OpenLinkAsync("https://example.com/verify", "com.apple.mobilesafari");
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            (
                "apps.open",
                """{"snapshot":false,"platform":"ios","app":"Settings","url":"e2e-benchmark://orders/42?token=abc"}"""
            ),
            (
                "apps.open",
                """{"snapshot":false,"platform":"ios","app":"com.apple.mobilesafari","url":"https://example.com/verify"}"""
            )
        );
        Assert.Equal("app / General", (await session.ObserveAsync(CancellationToken.None)).Route);
    }

    [Fact]
    public async Task Navigate_joins_a_path_on_app_linkBase_and_opens_the_link_in_the_pinned_app_through_session_openLink()
    {
        var h = Harness.Create(app: app => app with { LinkBase = "e2e-benchmark://" });
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.AppsOpen, _ => new JsonObject
        {
            ["session"] = "s",
            ["appName"] = "Benchmark",
            ["appBundleId"] = "dev.e2e.benchmark",
        });
        var before = h.Fake.Calls.Count;
        await session.OpenLinkAsync("e2e-benchmark://orders/42", OperationContext.Agent, CancellationToken.None);
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            ("apps.open", """{"snapshot":false,"platform":"ios","app":"Settings","url":"e2e-benchmark://orders/42"}""")
        );
        var refused = await Assert.ThrowsAsync<ConfigurationException>(() =>
            session.OpenLinkAsync("javascript:alert(1)", OperationContext.Agent, CancellationToken.None)
        );
        Assert.Equal("POLICY_DENIED", refused.Code);
    }

    [Theory]
    [InlineData("myapp://reset?token=SECRET#HASH")]
    [InlineData("/reset?token=SECRET#HASH")]
    [InlineData("/reset#HASH")]
    [InlineData("myapp://user:secret@example/test")]
    [InlineData("/user:secret@example/test")]
    public async Task Redacts_the_label_and_driver_failure_for_link(string link)
    {
        var h = Harness.Create(app: app => app with { LinkBase = "myapp://" });
        var (worker, handle) = await Started(h);
        // Upstream navigationLabel: with a base, relative paths are kept as written and cut at the query and fragment.
        var expected = link switch
        {
            "myapp://reset?token=SECRET#HASH" => "myapp://reset",
            "myapp://user:secret@example/test" => "myapp://example/test",
            "/reset?token=SECRET#HASH" => "/reset",
            "/reset#HASH" => "/reset",
            _ => "/user:secret@example/test",
        };
        Assert.Equal(expected, Urls.NavigationLabel(link, "myapp://"));
        // The cold start of the pinned app succeeds; only the link's open fails.
        h.Fake.Respond(DeviceMethods.AppsOpen, args =>
            args?["url"] is null
                ? new JsonObject { ["session"] = "s", ["appName"] = "Settings" }
                : throw new InvalidOperationException($"ECONNREFUSED {link}")
        );
        var error = await Record.ExceptionAsync(() =>
            handle.Navigate!(new EngineNavigateOptions(link, null), TestWorker.Call)
        );
        var engine = Assert.IsType<EngineException>(error);
        Assert.Equal("ENGINE_FAILURE", engine.Code);
        Assert.Contains("ECONNREFUSED", error.ToString());
        Assert.DoesNotMatch("(?i)secret|HASH|app\\.url|app\\.command", error.ToString());
        Assert.Null(error.InnerException);
        await Ended(worker, handle);
    }

    [Fact]
    public async Task Screen_navigate_without_app_linkBase_opens_a_custom_deep_link_as_given()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.AppsOpen, _ => new JsonObject
        {
            ["session"] = "s",
            ["appName"] = "Benchmark",
            ["appBundleId"] = "dev.e2e.benchmark",
        });
        await session.OpenLinkAsync("e2e-benchmark://orders/42", OperationContext.Test, CancellationToken.None);
        JsonAssert.Args(
            """{"snapshot":false,"platform":"ios","app":"Settings","url":"e2e-benchmark://orders/42"}""",
            h.Fake.LastArgs("apps.open")
        );
    }

    [Fact]
    public async Task Agent_navigate_without_app_linkBase_opens_a_web_link_alone_and_a_path_is_APP_URL_REQUIRED()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var before = h.Fake.Calls.Count;
        var path = await Assert.ThrowsAsync<ConfigurationException>(() =>
            session.OpenLinkAsync("/orders/42", OperationContext.Agent, CancellationToken.None)
        );
        Assert.Equal("APP_URL_REQUIRED", path.Code);
        Assert.Contains("app.linkBase", path.Message, StringComparison.Ordinal);
        var custom = await Assert.ThrowsAsync<ConfigurationException>(() =>
            session.OpenLinkAsync("e2e-benchmark://orders/42", OperationContext.Agent, CancellationToken.None)
        );
        Assert.Equal("POLICY_DENIED", custom.Code);
        Assert.Equal(before, h.Fake.Calls.Count);
        await session.OpenLinkAsync("https://example.com/verify", OperationContext.Agent, CancellationToken.None);
        JsonAssert.Args(
            """{"snapshot":false,"platform":"ios","app":"Settings","url":"https://example.com/verify"}""",
            h.Fake.LastArgs("apps.open")
        );
    }

    [Fact]
    public async Task Lets_Android_route_a_link_without_an_app_and_needs_one_on_iOS_where_an_unbound_open_leaves_no_session()
    {
        var android = Android(pinned: false);
        var androidSession = await OpenAttempt(android);
        android.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => FakeDeviceClient.NodesOnly(RawNodes.SettingsNodes));
        android.Fake.Respond(DeviceMethods.AppsOpen, _ => new JsonObject
        {
            ["session"] = "s",
            ["appName"] = "myapp://orders/42",
        });
        await androidSession.Device.OpenLinkAsync("myapp://orders/42");
        JsonAssert.Args(
            """{"snapshot":false,"platform":"android","app":"myapp://orders/42"}""",
            android.Fake.LastArgs("apps.open")
        );
        Assert.Equal("General", (await androidSession.ObserveAsync(CancellationToken.None)).Route);
        android.Fake.Respond(DeviceMethods.AppsOpen, _ => new JsonObject
        {
            ["session"] = "s",
            ["appName"] = "https://example.com",
            ["appBundleId"] = "com.android.chrome",
        });
        await androidSession.Device.OpenLinkAsync("https://example.com");
        Assert.Equal("com.android.chrome / General", (await androidSession.ObserveAsync(CancellationToken.None)).Route);

        var ios = Harness.Create(pinned: false);
        var iosSession = await OpenAttempt(ios);
        foreach (var url in new[] { "https://example.com/verify", "myapp://orders/42" })
        {
            var refused = await Assert.ThrowsAsync<TestException>(() => iosSession.Device.OpenLinkAsync(url));
            Assert.Equal("INVALID_ARGUMENT", refused.Code);
        }

        Assert.Equal(["devices.boot"], ios.Fake.Methods());
    }

    [Fact]
    public async Task Refuses_forbidden_schemes_anything_but_an_absolute_URL_to_openLink_and_any_link_to_openApp_before_any_device_command_openApp_still_opens_an_app_by_id()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var device = session.Device;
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
            Assert.Equal(
                "POLICY_DENIED",
                (await Assert.ThrowsAsync<ConfigurationException>(() => device.OpenLinkAsync(denied))).Code
            );
            Assert.Equal(
                "POLICY_DENIED",
                (await Assert.ThrowsAsync<ConfigurationException>(() => device.OpenAppAsync(denied))).Code
            );
        }

        foreach (var malformed in new[] { "orders/42", "", "https://" })
        {
            Assert.Equal(
                "INVALID_ARGUMENT",
                (await Assert.ThrowsAsync<TestException>(() => device.OpenLinkAsync(malformed))).Code
            );
        }

        foreach (var link in new[] { "https://example.com/verify", "myapp://orders/42" })
        {
            Assert.Equal(
                "INVALID_ARGUMENT",
                (
                    await Assert.ThrowsAsync<TestException>(() =>
                        device.OpenAppAsync(link, new OpenAppOptions { Relaunch = true })
                    )
                ).Code
            );
        }

        Assert.Equal(before, h.Fake.Calls.Count);
        await device.OpenAppAsync("com.apple.mobilesafari");
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            ("apps.open", """{"snapshot":false,"app":"com.apple.mobilesafari","platform":"ios"}"""),
            ("capture.snapshot", """{"interactiveOnly":true}""")
        );
    }

    [Theory]
    [InlineData(
        "ios",
        "73329AAC-8EB6-4AAD-B33C-8A8E911CD2A6",
        """{"platform":"ios","udid":"73329AAC-8EB6-4AAD-B33C-8A8E911CD2A6"}"""
    )]
    [InlineData("android", "emulator-5554", """{"platform":"android","serial":"emulator-5554"}""")]
    [InlineData("ios", "iPhone 17 Pro", """{"platform":"ios","device":"iPhone 17 Pro"}""")]
    [InlineData("ios", null, """{"platform":"ios"}""")]
    public async Task Keeps_device_commands_on_the_selected_platform_device_after_closeApp_ends_the_previous_session(
        string platformName,
        string? device,
        string selectionJson
    )
    {
        var platform = platformName == "android" ? MobilePlatform.Android : MobilePlatform.Ios;
        var selection = JsonNode.Parse(selectionJson)!.AsObject();
        var h = Harness.Create(
            options => options with { Platform = platform, Device = device },
            app: app => app with { BundleId = "com.example.app" }
        );
        await h.Engine.PrepareAsync(h.PrepareInfo(1), CancellationToken.None);
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CommandAppState, _ => new JsonObject
        {
            ["platform"] = platformName,
            ["appName"] = "Example",
            ["appBundleId"] = "com.example.app",
            ["package"] = platform == MobilePlatform.Android ? "com.example.app" : null,
        });
        h.Fake.Respond(DeviceMethods.CommandClipboard, args =>
            args?["action"]?.GetValue<string>() == "read"
                ? new JsonObject { ["action"] = "read", ["text"] = "pasted" }
                : new JsonObject { ["action"] = "write", ["textLength"] = 1 }
        );
        var selected = session.Device;
        await selected.HomeAsync();
        JsonAssert.Args(selectionJson, h.Fake.LastArgs("command.home"));

        // foregroundApp reads the open session, so it carries no selection.
        await selected.ForegroundAppAsync();
        JsonAssert.Args("{}", h.Fake.LastArgs("command.appState"));
        await selected.CloseAppAsync();
        Func<Task>[] commands =
        [
            () => selected.SetLocationAsync(new Coordinates(37.3349, -122.009)),
            () => selected.ClearLocationAsync(),
            () => selected.SetAppearanceAsync(Appearance.Dark),
            () => selected.SetOrientationAsync(DeviceOrientation.LandscapeLeft),
            () => selected.FoldAsync(FoldPose.HalfOpen),
            () =>
                selected.SetBiometricsAsync(
                    platform == MobilePlatform.Ios ? BiometricSensor.FaceId : BiometricSensor.Fingerprint,
                    BiometricResult.Match
                ),
            () => selected.AlertAsync(AlertAction.Accept),
            // A remote reaches the launcher, so a test presses it with no app open.
            () => selected.PressRemoteAsync(RemoteKey.Home),
            () => RemoteTool(h, "home"),
            () => selected.PressButtonAsync(HardwareButton.VolumeUp),
            () => selected.ClipboardAsync(),
            () => selected.SetClipboardAsync("x"),
            () => selected.SetPermissionAsync(DevicePermission.Camera, PermissionState.Grant),
            // iOS refuses going offline before any command, so the radios are Android's.
            .. platform == MobilePlatform.Ios
                ? new Func<Task>[]
                {
                    () => selected.EnrollBiometricsAsync(BiometricSensor.TouchId, true),
                    () => selected.ClearKeychainAsync(),
                }
                : [() => selected.SetNetworkAsync(NetworkState.Offline), () => selected.SetAirplaneModeAsync(true)],
        ];
        foreach (var command in commands)
        {
            // With no session open, the close itself picks the device from the selection.
            await selected.CloseAppAsync();
            AssertSelected(selection, h.Fake.LastArgs("apps.close"));
            var before = h.Fake.Calls.Count;
            await command();
            Assert.True(h.Fake.Calls.Count > before);
            foreach (var call in h.Fake.Calls.Skip(before))
            {
                AssertSelected(selection, call.Args);
            }
        }

        await selected.CloseAppAsync();
        var beforeReset = h.Fake.Calls.Count;
        await session.ClearStateAsync(CancellationToken.None);
        var resetCalls = h.Fake.Calls.Skip(beforeReset).ToList();
        await session.RestartAsync(CancellationToken.None);
        var reset = new JsonObject
        {
            ["setting"] = "clear-app-state",
            ["state"] = "clear",
            ["app"] = "com.example.app",
        };
        var open = new JsonObject
        {
            ["app"] = "com.example.app",
            ["snapshot"] = false,
            ["relaunch"] = true,
        };
        foreach (var (key, value) in selection)
        {
            reset[key] = value!.DeepClone();
            open[key] = value.DeepClone();
        }

        JsonAssert.Args(reset.ToJsonString(), resetCalls[0].Args);
        var resetSelection = (JsonObject)selection.DeepClone();
        resetSelection["app"] = "com.example.app";
        foreach (var call in resetCalls)
        {
            AssertSelected(resetSelection, call.Args);
        }
        JsonAssert.Args(open.ToJsonString(), h.Fake.LastArgs("apps.open"));
    }

    [Fact]
    public async Task Presets_the_configured_permissions_and_passes_the_launch_arguments_on_every_fresh_launch_of_the_pinned_app_and_on_no_other_open()
    {
        var h = Harness.Create(app: app =>
            app with
            {
                BundleId = "com.example.app",
                LaunchArguments = ["-e2e", "YES"],
                Permissions = new Dictionary<DevicePermission, PermissionState>
                {
                    [DevicePermission.Camera] = PermissionState.Grant,
                    [DevicePermission.Location] = PermissionState.Deny,
                },
            }
        );
        h.Fake.Respond(DeviceMethods.AppsOpen, _ => new JsonObject
        {
            ["session"] = "s",
            ["appName"] = "Example",
            ["appBundleId"] = "com.example.app",
        });
        // The readiness snapshot after each open reports the app it saw, which is the one the session closes.
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            var snapshot = FakeDeviceClient.SettingsSnapshot();
            snapshot["appName"] = "Example";
            snapshot["appBundleId"] = "com.example.app";
            return snapshot;
        });
        var session = await h.Boot();
        var device = session.Device;
        var before = h.Fake.Calls.Count;
        await session.RestartAsync(CancellationToken.None);
        await session.RestartAsync(CancellationToken.None);
        await session.ClearStateAsync(CancellationToken.None);
        await session.RestartAsync(CancellationToken.None);
        await device.OpenAppAsync("com.example.app");
        await device.OpenAppAsync("com.other", new OpenAppOptions { Relaunch = true });
        await device.CloseAppAsync();
        await session.RestartAsync(CancellationToken.None);

        static (string Method, string Args)[] Open(string extra) =>
            [
                ("apps.open", "{\"platform\":\"ios\"," + extra + "}"),
                ("capture.snapshot", """{"interactiveOnly":true}"""),
            ];
        static (string Method, string Args) Permission(string name, string state) =>
            (
                "settings.update",
                $$"""{"setting":"permission","permission":"{{name}}","state":"{{state}}","platform":"ios","app":"com.example.app"}"""
            );
        var fresh = Open(
            "\"app\":\"com.example.app\",\"snapshot\":false,\"relaunch\":true,\"launchArgs\":[\"-e2e\",\"YES\"]"
        );
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            [
                // The permissions name the app, so they go in before the first launch with no open to bind the session.
                Permission("camera", "grant"),
                Permission("location", "deny"),
                .. fresh,
                Permission("camera", "grant"),
                Permission("location", "deny"),
                .. fresh,
                // A state clear resets the permissions with the data. They are put back before the relaunch.
                (
                    "settings.update",
                    """{"platform":"ios","setting":"clear-app-state","state":"clear","app":"com.example.app"}"""
                ),
                Permission("all", "reset"),
                Permission("camera", "grant"),
                Permission("location", "deny"),
                .. fresh,
                // A foreground-only open, and another app, take none of the engine's options.
                .. Open("\"app\":\"com.example.app\",\"snapshot\":false"),
                .. Open("\"app\":\"com.other\",\"snapshot\":false,\"relaunch\":true"),
                ("apps.close", """{"platform":"ios","app":"com.example.app"}"""),
                Permission("camera", "grant"),
                Permission("location", "deny"),
                .. fresh,
            ]
        );
    }

    [Theory]
    [InlineData(MobilePlatform.Ios, "ios")]
    [InlineData(MobilePlatform.Android, "android")]
    public async Task Grants_every_permission_before_each_fresh_launch_with_all_in_one_agent_device_all_on_either_platform_and_for_one_openApp(
        MobilePlatform platform,
        string wire
    )
    {
        var h = Harness.Create(
            configure: options => options with { Platform = platform },
            app: app => app with { BundleId = "com.example.app", AllPermissions = true }
        );
        h.Fake.Respond(DeviceMethods.AppsOpen, _ => new JsonObject
        {
            ["session"] = "s",
            ["appName"] = "Example",
            ["appBundleId"] = "com.example.app",
        });
        var session = await h.Boot();
        var device = session.Device;
        var before = h.Fake.Calls.Count;
        await session.RestartAsync(CancellationToken.None);
        await session.ClearStateAsync(CancellationToken.None);
        await session.RestartAsync(CancellationToken.None);
        await device.OpenAppAsync("com.other", new OpenAppOptions { Relaunch = true, AllPermissions = true });

        // agent-device expands `all` itself: the app's declared permissions on Android, each privacy service on iOS.
        (string Method, string Args) All(string app, string state = "grant") =>
            (
                "settings.update",
                $$"""{"setting":"permission","permission":"all","state":"{{state}}","platform":"{{wire}}","app":"{{app}}"}"""
            );
        (string Method, string Args)[] Open(string app) =>
            [
                ("apps.open", $$"""{"platform":"{{wire}}","app":"{{app}}","snapshot":false,"relaunch":true}"""),
                ("capture.snapshot", """{"interactiveOnly":true}"""),
            ];
        var fresh = Open("com.example.app");
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            [
                All("com.example.app"),
                .. fresh,
                (
                    "settings.update",
                    $$"""{"platform":"{{wire}}","setting":"clear-app-state","state":"clear","app":"com.example.app"}"""
                ),
                .. platform == MobilePlatform.Ios
                    ? new[] { All("com.example.app", "reset") }
                    : Array.Empty<(string Method, string Args)>(),
                All("com.example.app"),
                .. fresh,
                All("com.other"),
                .. Open("com.other"),
            ]
        );
    }

    private static async Task<(Harness H, MobileSurface Session)> WithPermissionFailure(Func<Exception> failure)
    {
        var h = Harness.Create(app: app => app with { BundleId = "com.example.app" });
        var session = await h.Boot();
        h.Fake.Respond(DeviceMethods.SettingsUpdate, args =>
            (string?)args?["setting"] == "permission" ? throw failure() : new JsonObject()
        );
        return (h, session);
    }

    private static void AssertResetSent(Harness h)
    {
        var sent = h.Fake.LastArgs("settings.update")!;
        Assert.Equal("all", sent["permission"]!.GetValue<string>());
        Assert.Equal("reset", sent["state"]!.GetValue<string>());
    }

    [Fact]
    public async Task Clears_storage_on_an_iOS_simulator_runtime_that_refuses_the_permission_reset()
    {
        var (h, session) = await WithPermissionFailure(() =>
            new AgentDeviceError("UNSUPPORTED_OPERATION", "cannot reset all permission on this runtime")
        );
        await session.ClearStateAsync(CancellationToken.None);
        AssertResetSent(h);
    }

    [Fact]
    public async Task Clears_storage_on_a_hosted_iOS_simulator_whose_provider_refuses_the_permission_reset()
    {
        var (h, session) = await WithPermissionFailure(() =>
            new AgentDeviceError(
                "COMMAND_FAILED",
                "Revyl rejected the set_permissions action",
                new Dictionary<string, object?> { ["reason"] = "provider-refused" }
            )
        );
        await session.ClearStateAsync(CancellationToken.None);
        AssertResetSent(h);
    }

    [Fact]
    public async Task Launches_fresh_after_a_storage_clear_whose_iOS_permission_reset_failed()
    {
        var h = Harness.Create(app: app => app with { BundleId = "com.example.app" });
        h.Fake.Respond(DeviceMethods.AppsOpen, _ => new JsonObject
        {
            ["session"] = "s",
            ["appName"] = "Example",
            ["appBundleId"] = "com.example.app",
        });
        var session = await h.Boot();
        await session.RestartAsync(CancellationToken.None);
        h.Fake.Respond(DeviceMethods.SettingsUpdate, args =>
            (string?)args?["setting"] == "permission"
                ? throw new InvalidOperationException("simctl privacy failed")
                : new JsonObject()
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => session.ClearStateAsync(CancellationToken.None));
        Assert.Equal("ENGINE_FAILURE", failure.Code);
        await session.RestartAsync(CancellationToken.None);
        var opened = h.Fake.LastArgs("apps.open")!;
        Assert.Equal("com.example.app", opened["app"]!.GetValue<string>());
        Assert.True(opened["relaunch"]!.GetValue<bool>());
    }

    private const string CrashingApp = "dev.e2e.examples.maui";

    private static JsonObject Buttons(params string[] ids) =>
        FakeDeviceClient.NodesOnly(
            ids.Select(
                (id, position) =>
                    N($"@e{position + 1}", type: "android.widget.Button", label: id, identifier: $"android:id/{id}")
            )
        );

    private static async Task<string> Opened(MobileSurface session)
    {
        try
        {
            await session.OpenRequestedAppAsync(null, OperationContext.Test, CancellationToken.None);
            return "opened";
        }
        catch (EngineException cause)
        {
            return cause.Message;
        }
    }

    // Upstream's /^opened$/ for a success, and /crashed as it started/ for a failure.
    private static bool Matches(string said, string outcome) =>
        outcome == "opened" ? said == outcome : said.Contains(outcome, StringComparison.Ordinal);

    private static Harness CrashHarness(IReadOnlyDictionary<string, LaunchArgumentValue?>? launchArguments = null)
    {
        var h = Harness.Create(
            options => options with { Platform = MobilePlatform.Android },
            app: app => app with { BundleId = CrashingApp, LaunchArgumentValues = launchArguments }
        );
        h.Fake.Respond(DeviceMethods.AppsOpen, _ => new JsonObject
        {
            ["session"] = "s",
            ["appName"] = CrashingApp,
            ["appBundleId"] = CrashingApp,
        });
        return h;
    }

    private static JsonObject AppState(string? package) =>
        new()
        {
            ["platform"] = "android",
            ["package"] = package,
            ["activity"] = ".Main",
        };

    [Theory]
    [InlineData(
        "restarts an Android app that stays behind its crash dialog",
        "com.android.launcher",
        CrashingApp,
        new[] { "aerr_app_info", "aerr_close" },
        new[] { false, true },
        "opened"
    )]
    [InlineData(
        "fails when an Android app crashes again on that restart",
        "com.android.launcher",
        "com.android.launcher",
        new[] { "aerr_app_info", "aerr_close" },
        new[] { false, true },
        "crashed as it started"
    )]
    [InlineData(
        "fails when the crash dialog is still up after that restart and the app in front cannot be read",
        "com.android.launcher",
        null,
        new[] { "aerr_app_info", "aerr_close" },
        new[] { false, true },
        "crashed as it started"
    )]
    [InlineData(
        "leaves an Android app that may still answer as it is",
        "com.android.launcher",
        CrashingApp,
        new[] { "aerr_close", "aerr_wait" },
        new[] { false },
        "opened"
    )]
    [InlineData(
        "leaves an Android app in front as it is behind the crash dialog of another app",
        CrashingApp,
        CrashingApp,
        new[] { "aerr_app_info", "aerr_close" },
        new[] { false },
        "opened"
    )]
    public async Task Handles_an_Android_app_behind_its_crash_dialog(
        string name,
        string front,
        string? frontAfterRestart,
        string[] buttons,
        bool[] relaunches,
        string outcome
    )
    {
        var h = CrashHarness(new Dictionary<string, LaunchArgumentValue?> { ["deviceId"] = "default" });
        var session = await h.Boot();
        await session.OpenRequestedAppAsync(null, OperationContext.Test, CancellationToken.None);
        var before = h.Fake.Calls.Count;
        bool Restarted() =>
            h
                .Fake.Calls.Skip(before)
                .Any(call => call.Method == DeviceMethods.AppsOpen && (bool?)call.Args?["relaunch"] == true);
        h.Fake.Respond(DeviceMethods.CommandAppState, _ => AppState(Restarted() ? frontAfterRestart : front));
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            Restarted() && frontAfterRestart is not null ? FakeDeviceClient.SettingsSnapshot() : Buttons(buttons)
        );

        var said = await Opened(session);

        Assert.True(Matches(said, outcome), $"{name}: {said}");
        var launches = h
            .Fake.Calls.Skip(before)
            .Where(call => call.Method == DeviceMethods.AppsOpen)
            .Select(call => call.Args!)
            .ToList();
        Assert.Equal(relaunches, launches.Select(open => (bool?)open["relaunch"] == true));
        Assert.Equal(relaunches, launches.Select(open => open["launchArgs"] is not null));
    }

    [Theory]
    [InlineData("fails when the app crashes as it starts", "com.android.launcher", "crashed as it started")]
    [InlineData("opens an app that starts behind the crash dialog of another app", CrashingApp, "opened")]
    public async Task Handles_an_Android_app_that_starts_behind_a_crash_dialog(
        string name,
        string inFront,
        string outcome
    )
    {
        var h = CrashHarness();
        h.Fake.Respond(DeviceMethods.CommandAppState, _ => AppState(inFront));
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Buttons("aerr_close"));
        var session = await h.Boot();

        var said = await Opened(session);

        Assert.True(Matches(said, outcome), $"{name}: {said}");
        Assert.Single(h.Fake.Methods(), method => method == DeviceMethods.AppsOpen);
    }

    [Fact]
    public async Task Leaves_the_first_Android_launch_after_a_storage_clear_to_the_test_with_its_own_extras()
    {
        var h = Harness.Create(
            options => options with { Platform = MobilePlatform.Android },
            app: app =>
                app with
                {
                    BundleId = "dev.e2e.examples.maui",
                    LaunchArgumentValues = new Dictionary<string, LaunchArgumentValue?> { ["deviceId"] = "default" },
                }
        );
        var session = await h.Boot();
        var before = h.Fake.Calls.Count;
        await session.ClearStateAsync(CancellationToken.None);
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            (
                "settings.update",
                """{"platform":"android","setting":"clear-app-state","state":"clear","app":"dev.e2e.examples.maui"}"""
            )
        );
        await session.OpenRequestedAppAsync(
            new MobileAppOpenOptions
            {
                LaunchArgumentValues = new Dictionary<string, LaunchArgumentValue?>
                {
                    ["e2e"] = true,
                    ["deviceId"] = "test-device",
                },
            },
            OperationContext.Test,
            CancellationToken.None
        );
        var launch = Assert.Single(h.Fake.Calls, call => call.Method == DeviceMethods.AppsOpen);
        JsonAssert.Args(
            """{"snapshot":false,"platform":"android","app":"dev.e2e.examples.maui","relaunch":true,"launchArgs":["--ez","e2e","true","--es","deviceId","test-device"]}""",
            launch.Args
        );
    }

    [Fact]
    public async Task Passes_configured_Android_launch_arguments_as_extras_when_restarting_the_pinned_app()
    {
        var h = Harness.Create(
            options => options with { Platform = MobilePlatform.Android },
            app: app =>
                app with
                {
                    BundleId = "com.example.app",
                    LaunchArgumentValues = new Dictionary<string, LaunchArgumentValue?> { ["e2e"] = true },
                }
        );
        var session = await OpenAttempt(h);
        await session.RestartAsync(CancellationToken.None);
        JsonAssert.Args(
            """{"snapshot":false,"platform":"android","app":"com.example.app","relaunch":true,"launchArgs":["--ez","e2e","true"]}""",
            h.Fake.LastArgs("apps.open")
        );
    }

    [Fact]
    public async Task Launches_any_app_with_its_own_arguments_a_list_or_an_object_spelled_for_the_platform_and_permissions_set_on_that_app_by_name()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var device = session.Device;
        var before = h.Fake.Calls.Count;
        await device.OpenAppAsync(
            "com.other",
            new OpenAppOptions
            {
                Relaunch = true,
                LaunchArguments = ["--reset-onboarding"],
                Permissions = new Dictionary<DevicePermission, PermissionState>
                {
                    [DevicePermission.Photos] = PermissionState.Reset,
                },
            }
        );

        await device.OpenAppAsync(
            "com.other",
            new OpenAppOptions
            {
                Relaunch = true,
                LaunchArgumentValues = new Dictionary<string, LaunchArgumentValue?>
                {
                    ["AppleLocale"] = "fr_FR",
                    ["resetOnboarding"] = true,
                },
            }
        );

        // No arguments and an empty map send nothing.
        await device.OpenAppAsync(
            "com.other",
            new OpenAppOptions
            {
                LaunchArguments = [],
                Permissions = new Dictionary<DevicePermission, PermissionState>
                {
                    [DevicePermission.Photos] = PermissionState.Reset,
                },
            }
        );
        await device.OpenAppAsync(
            "com.other",
            new OpenAppOptions { Permissions = new Dictionary<DevicePermission, PermissionState>() }
        );
        JsonAssert.Calls(
            h.Fake.Calls,
            before,
            (
                "settings.update",
                """{"setting":"permission","permission":"photos","state":"reset","platform":"ios","app":"com.other"}"""
            ),
            (
                "apps.open",
                """{"snapshot":false,"platform":"ios","app":"com.other","relaunch":true,"launchArgs":["--reset-onboarding"]}"""
            ),
            ("capture.snapshot", """{"interactiveOnly":true}"""),
            (
                "apps.open",
                """{"snapshot":false,"platform":"ios","app":"com.other","relaunch":true,"launchArgs":["-AppleLocale","fr_FR","-resetOnboarding","YES"]}"""
            ),
            ("capture.snapshot", """{"interactiveOnly":true}"""),
            (
                "settings.update",
                """{"setting":"permission","permission":"photos","state":"reset","platform":"ios","app":"com.other"}"""
            ),
            ("apps.open", """{"snapshot":false,"platform":"ios","app":"com.other"}"""),
            ("capture.snapshot", """{"interactiveOnly":true}"""),
            ("apps.open", """{"snapshot":false,"platform":"ios","app":"com.other"}"""),
            ("capture.snapshot", """{"interactiveOnly":true}""")
        );
    }

    [Fact]
    public async Task Refuses_an_iOS_launch_argument_in_Android_openApp_before_any_device_command()
    {
        var h = Android("com.example.app");
        var session = await OpenAttempt(h);
        var before = h.Fake.Calls.Count;
        var refused = await Assert.ThrowsAsync<TestException>(() =>
            session.Device.OpenAppAsync(
                "com.other",
                new OpenAppOptions
                {
                    Relaunch = true,
                    LaunchArgumentValues = new Dictionary<string, LaunchArgumentValue?> { ["AppleLocale"] = "fr_FR" },
                }
            )
        );
        Assert.Equal("INVALID_ARGUMENT", refused.Code);
        Assert.Contains(
            "app.open({ launchArguments }).AppleLocale is an iOS launch argument",
            refused.Message,
            StringComparison.Ordinal
        );
        Assert.Equal(before, h.Fake.Calls.Count);
    }

    // Partial: upstream passes the name `notification` as a string key. DevicePermission is a closed enum, so the name is a cast number (`42`) here, which the
    // refusal quotes in the same words: `context.openApp({ permissions }) has unknown key "42"`.
    [Fact]
    public async Task Partial_Refuses_an_openApp_permission_name_it_does_not_know_before_any_device_command()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var device = session.Device;
        var before = h.Fake.Calls.Count;
        var refused = await Assert.ThrowsAsync<TestException>(() =>
            device.OpenAppAsync(
                "com.other",
                new OpenAppOptions
                {
                    Relaunch = true,
                    Permissions = new Dictionary<DevicePermission, PermissionState>
                    {
                        [(DevicePermission)42] = PermissionState.Grant,
                    },
                }
            )
        );
        Assert.Equal("INVALID_ARGUMENT", refused.Code);
        Assert.Contains("app.open({ permissions }) has unknown key \"42\"", refused.Message);
        Assert.Equal(before, h.Fake.Calls.Count);
    }

    [Fact]
    public async Task Refuses_a_setPermission_name_or_state_it_does_not_know_before_any_device_command_and_still_sends_a_valid_one()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var device = session.Device;
        var before = h.Fake.Calls.Count;
        // The non-string name: a cast number on the enum overload, as the typed API has no other way to pass one.
        var number = await Assert.ThrowsAsync<TestException>(() =>
            device.SetPermissionAsync((DevicePermission)42, PermissionState.Grant)
        );
        Assert.Equal("INVALID_ARGUMENT", number.Code);
        Assert.Matches(
            @"^context\.setPermission permission must be one of camera, .*, got type number\z",
            number.Message
        );
        var cast = await Assert.ThrowsAsync<TestException>(() =>
            device.SetPermissionAsync(DevicePermission.Camera, (PermissionState)42)
        );
        Assert.Equal("INVALID_ARGUMENT", cast.Code);
        Assert.Equal("context.setPermission.camera must be one of grant, deny, reset, got 42", cast.Message);
        var typo = await Assert.ThrowsAsync<TestException>(() => device.SetPermissionAsync("camra", "grant"));
        Assert.Equal("INVALID_ARGUMENT", typo.Code);
        Assert.Equal("context.setPermission has unknown key \"camra\"; did you mean \"camera\"?", typo.Message);
        var allow = await Assert.ThrowsAsync<TestException>(() => device.SetPermissionAsync("camera", "allow"));
        Assert.Equal("INVALID_ARGUMENT", allow.Code);
        Assert.Equal("context.setPermission.camera must be one of grant, deny, reset, got \"allow\"", allow.Message);
        var undefinedState = await Assert.ThrowsAsync<TestException>(() => device.SetPermissionAsync("camera", null));
        Assert.Equal("INVALID_ARGUMENT", undefinedState.Code);
        Assert.Equal(
            "context.setPermission.camera must be one of grant, deny, reset, got undefined",
            undefinedState.Message
        );
        var undefinedName = await Assert.ThrowsAsync<TestException>(() => device.SetPermissionAsync(null, "grant"));
        Assert.Equal(
            "context.setPermission permission must be one of camera, microphone, photos, contacts, notifications, calendar, location, reminders, motion, siri, media-library, got type undefined",
            undefinedName.Message
        );
        Assert.Equal(before, h.Fake.Calls.Count);
        await device.SetPermissionAsync("camera", "deny");
        Assert.Equal(["settings.update"], h.Fake.Methods().Skip(before));
    }

    [Fact]
    public async Task Switches_Wi_Fi_and_airplane_mode_on_Android_and_on_iOS_where_simctl_only_repaints_the_status_bar_refuses_going_offline_and_restores_with_no_device_command()
    {
        var ios = Harness.Create();
        var iosSession = await OpenAttempt(ios);
        var before = ios.Fake.Calls.Count;
        var device = iosSession.Device;
        var offline = await Assert.ThrowsAsync<EngineException>(() => device.SetNetworkAsync(NetworkState.Offline));
        Assert.Equal("UNSUPPORTED_CAPABILITY", offline.Code);
        Assert.Contains("status bar", offline.Message);
        var airplane = await Assert.ThrowsAsync<EngineException>(() => device.SetAirplaneModeAsync(true));
        Assert.Equal("UNSUPPORTED_CAPABILITY", airplane.Code);
        Assert.Contains("status bar", airplane.Message);

        // The restore a cleanup hook shared with Android runs: nothing went offline, so there is nothing to send.
        await device.SetNetworkAsync(NetworkState.Online);
        await device.SetAirplaneModeAsync(false);
        Assert.Equal(before, ios.Fake.Calls.Count);

        var android = Android("com.example.app");
        var androidSession = await OpenAttempt(android);
        var count = android.Fake.Calls.Count;
        await androidSession.Device.SetNetworkAsync(NetworkState.Offline);
        await androidSession.Device.SetNetworkAsync(NetworkState.Online);
        await androidSession.Device.SetAirplaneModeAsync(true);
        await androidSession.Device.SetAirplaneModeAsync(false);
        JsonAssert.Calls(
            android.Fake.Calls,
            count,
            ("settings.update", """{"platform":"android","setting":"wifi","state":"off"}"""),
            ("settings.update", """{"platform":"android","setting":"wifi","state":"on"}"""),
            ("settings.update", """{"platform":"android","setting":"airplane","state":"on"}"""),
            ("settings.update", """{"platform":"android","setting":"airplane","state":"off"}""")
        );
    }

    [Fact]
    public async Task Resets_the_simulator_keychain_on_iOS_and_refuses_on_Android_before_any_device_command()
    {
        var ios = Harness.Create();
        var iosSession = await OpenAttempt(ios);
        var before = ios.Fake.Calls.Count;
        await iosSession.Device.ClearKeychainAsync();
        JsonAssert.Calls(
            ios.Fake.Calls,
            before,
            ("settings.update", """{"platform":"ios","setting":"reset-keychain","state":"clear"}""")
        );

        var android = Android("com.example.app");
        var androidSession = await OpenAttempt(android);
        var count = android.Fake.Calls.Count;
        var refused = await Assert.ThrowsAsync<EngineException>(() => androidSession.Device.ClearKeychainAsync());
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
        Assert.Equal(count, android.Fake.Calls.Count);
    }

    [Fact]
    public async Task Shakes_the_selected_simulator_or_emulator_and_maps_agent_devices_refusal_of_a_physical_device_to_UNSUPPORTED_CAPABILITY_with_its_hint()
    {
        var android = Harness.Create(
            options => options with { Platform = MobilePlatform.Android, Device = "emulator-5554" },
            true,
            app => app with { BundleId = "com.example.app" }
        );
        var androidSession = await OpenAttempt(android);
        await androidSession.Device.ShakeAsync();
        JsonAssert.Args("""{"platform":"android","serial":"emulator-5554"}""", android.Fake.LastArgs("command.shake"));

        var phone = Harness.Create(
            options => options with { Platform = MobilePlatform.Android, Device = "R58M123ABC" },
            true,
            app => app with { BundleId = "com.example.app" }
        );
        var phoneSession = await OpenAttempt(phone);

        // agent-device 0.21.42's own refusal: the message names no reason, the details do.
        const string hint =
            "shake overrides the accelerometer through the Android emulator console; a physical device has no console, so shake it by hand.";
        phone.Fake.Respond(DeviceMethods.CommandShake, _ =>
            throw new AgentDeviceError(
                "UNSUPPORTED_OPERATION",
                "Runtime operation shake is unavailable",
                new Dictionary<string, object?> { ["reason"] = "unsupported-device-kind", ["hint"] = hint }
            )
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => phoneSession.Device.ShakeAsync());
        Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
        Assert.Contains(hint, failure.Message);
    }

    [Fact]
    public async Task Locks_and_unlocks_the_selected_device_through_agent_devices_one_lock_screen_command()
    {
        var android = Harness.Create(
            options => options with { Platform = MobilePlatform.Android, Device = "emulator-5554" },
            true,
            app => app with { BundleId = "com.example.app" }
        );
        var session = await OpenAttempt(android);
        android.Fake.Respond(DeviceMethods.CommandLockScreen, args => new JsonObject
        {
            ["action"] = "lock-screen",
            ["state"] = args?["action"]?.GetValue<string>() == "lock" ? "locked" : "unlocked",
            ["message"] = "done",
        });
        var before = android.Fake.Calls.Count;
        await session.Device.LockAsync();
        await session.Device.UnlockAsync();
        JsonAssert.Calls(
            android.Fake.Calls,
            before,
            ("command.lockScreen", """{"platform":"android","serial":"emulator-5554","action":"lock"}"""),
            ("command.lockScreen", """{"platform":"android","serial":"emulator-5554","action":"unlock"}""")
        );
    }

    [Fact]
    public async Task Maps_agent_devices_lock_screen_refusals_to_UNSUPPORTED_CAPABILITY_with_a_message_that_names_the_cause_and_the_way_out()
    {
        // agent-device 0.21.43's own refusals, as its daemon and the iOS runner raise them.
        (bool Android, bool Lock, string Message, string Reason, string Hint, string Cause)[] refusals =
        [
            (
                false,
                true,
                "Runtime operation lock-screen is unavailable",
                "unsupported-device-kind",
                "lock-screen is supported on iPhone and iPad simulators only.",
                "lock-screen is supported on iPhone and iPad simulators only."
            ),
            (
                true,
                true,
                "The screen lock of Pixel 9 is set to None, so there is no lock screen to show",
                "lock-screen-disabled",
                "Set a screen lock other than None in Settings > Security > Screen lock (Swipe needs no credential), then retry.",
                "set to None"
            ),
            (
                true,
                false,
                "The screen lock of Pixel 9 asks for a credential (pin), which lock-screen unlock does not enter",
                "lock-screen-secure",
                "unlock never enters a credential. Unlock the device by hand, or remove its screen lock in Settings > Security, then retry.",
                "asks for a credential (pin)"
            ),
            (
                false,
                false,
                "The simulator asks for a passcode, which lock-screen unlock does not enter",
                "lock-screen-secure",
                "Enter the passcode by hand, or turn it off in Settings > Face ID & Passcode, then retry.",
                "asks for a passcode"
            ),
        ];
        foreach (var refusal in refusals)
        {
            var h = refusal.Android ? Android("com.example.app") : Harness.Create();
            var session = await OpenAttempt(h);
            h.Fake.Respond(DeviceMethods.CommandLockScreen, _ => throw new AgentDeviceError(
                    "UNSUPPORTED_OPERATION",
                    refusal.Message,
                    new Dictionary<string, object?>
                    {
                        ["reason"] = refusal.Reason,
                        ["dispatched"] = "no",
                        ["hint"] = refusal.Hint,
                    }
                ));
            var failure = await Assert.ThrowsAsync<EngineException>(() =>
                refusal.Lock ? session.Device.LockAsync() : session.Device.UnlockAsync()
            );
            Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
            Assert.Contains(refusal.Cause, failure.Message);
            Assert.Contains($"Hint: {refusal.Hint}", failure.Message);
        }
    }

    [Fact]
    public async Task Reports_a_lock_state_the_device_never_confirmed_as_ENGINE_FAILURE_with_agent_devices_message()
    {
        var h = Android("com.example.app");
        var session = await OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CommandLockScreen, _ =>
            throw new AgentDeviceError(
                "COMMAND_FAILED",
                "Pixel 9 still reports the keyguard hidden",
                new Dictionary<string, object?> { ["reason"] = "lock-screen-unverified", ["dispatched"] = "unknown" }
            )
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() => session.Device.LockAsync());
        Assert.Equal("ENGINE_FAILURE", failure.Code);
        Assert.Contains("still reports the keyguard hidden", failure.Message);
    }

    [Fact]
    public async Task Reads_the_lock_state_through_lock_screen_status_on_Android_and_iOS()
    {
        // Android: the state starts unlocked, then locked.
        var android = Harness.Create(
            options => options with { Platform = MobilePlatform.Android, Device = "emulator-5554" },
            true,
            app => app with { BundleId = "com.example.app" }
        );
        var androidSession = await OpenAttempt(android);
        var locked = false;
        android.Fake.Respond(DeviceMethods.CommandLockScreen, _ => new JsonObject
        {
            ["action"] = "lock-screen",
            ["state"] = locked ? "locked" : "unlocked",
            ["message"] = $"Screen is {locked}",
        });
        var androidBefore = android.Fake.Calls.Count;
        Assert.False(await androidSession.Device.IsLockedAsync());
        locked = true;
        Assert.True(await androidSession.Device.IsLockedAsync());
        JsonAssert.Calls(
            android.Fake.Calls,
            androidBefore,
            ("command.lockScreen", """{"platform":"android","serial":"emulator-5554","action":"status"}"""),
            ("command.lockScreen", """{"platform":"android","serial":"emulator-5554","action":"status"}""")
        );

        // iOS: the simulator's state is locked.
        var ios = Harness.Create(options => options with { Device = "iPhone 16e" });
        var iosSession = await OpenAttempt(ios);
        ios.Fake.Respond(DeviceMethods.CommandLockScreen, _ => new JsonObject
        {
            ["action"] = "lock-screen",
            ["state"] = "locked",
            ["message"] = "Screen is locked",
        });
        Assert.True(await iosSession.Device.IsLockedAsync());
        JsonAssert.Args(
            """{"platform":"ios","device":"iPhone 16e","action":"status"}""",
            ios.Fake.LastArgs("command.lockScreen")
        );
    }

    [Fact]
    public async Task Maps_unsupported_devices_and_pre_0_21_47_daemons_on_isLocked_to_UNSUPPORTED_CAPABILITY_and_keeps_missing_sessions_as_INVALID_STATE()
    {
        (string Code, string Message, Dictionary<string, object?>? Details)[] unsupported =
        [
            (
                "UNSUPPORTED_OPERATION",
                "Runtime operation lock-screen status is unavailable",
                new Dictionary<string, object?>
                {
                    ["reason"] = "unsupported-device-kind",
                    ["hint"] = "lock-screen is supported on iPhone and iPad simulators only.",
                }
            ),
            ("INVALID_ARGS", "lock-screen requires exactly one action: lock, unlock.", null),
            (
                "COMMAND_FAILED",
                "lock-screen has no runtime execution on the generic route",
                new Dictionary<string, object?> { ["reason"] = "generic-route-runtime-missing" }
            ),
        ];
        foreach (var (code, message, details) in unsupported)
        {
            var h = Harness.Create();
            var session = await OpenAttempt(h);
            h.Fake.Respond(DeviceMethods.CommandLockScreen, _ => throw new AgentDeviceError(code, message, details));
            var failure = await Assert.ThrowsAsync<EngineException>(() => session.Device.IsLockedAsync());
            Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
            Assert.Contains(message, failure.Message);
        }

        (string Code, string Message, Dictionary<string, object?>? Details)[] missingSession =
        [
            ("SESSION_NOT_FOUND", "No active session \"e2e-ios-0\". Run open with --session e2e-ios-0 first.", null),
            (
                "INVALID_ARGS",
                "lock-screen requires an active session or an explicit device selector.",
                new Dictionary<string, object?>
                {
                    ["reason"] = "session_or_device_selector_required",
                    ["dispatched"] = "no",
                }
            ),
        ];
        foreach (var (code, message, details) in missingSession)
        {
            var h = Harness.Create();
            var session = await OpenAttempt(h);
            h.Fake.Respond(DeviceMethods.CommandLockScreen, _ => throw new AgentDeviceError(code, message, details));
            var failure = await Assert.ThrowsAsync<EngineException>(() => session.Device.IsLockedAsync());
            Assert.Equal("INVALID_STATE", failure.Code);
        }
    }

    [Fact]
    public async Task Keeps_other_INVALID_ARGS_refusals_on_isLocked_as_ENGINE_FAILURE_with_their_hint_such_as_a_session_selector_conflict()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var device = session.Device;
        h.Fake.Respond(DeviceMethods.CommandLockScreen, _ => throw new AgentDeviceError(
                "INVALID_ARGS",
                "Session \"e2e-ios-0\" is already bound to iPhone 16e, but this request selected device=iPhone 17 Pro.",
                new Dictionary<string, object?>
                {
                    ["session"] = "e2e-ios-0",
                    ["conflicts"] = new object[] { "device=iPhone 17 Pro" },
                    ["hint"] = "To use the selected device, open it with a different --session name.",
                }
            ));
        var conflict = await Assert.ThrowsAsync<EngineException>(() => device.IsLockedAsync());
        Assert.Equal("ENGINE_FAILURE", conflict.Code);
        Assert.Contains(
            "but this request selected device=iPhone 17 Pro. Hint: To use the selected device, open it with a different --session name.",
            conflict.Message
        );
    }

    [Fact]
    public async Task Reports_unreadable_or_unexpected_lock_screen_status_responses_as_ENGINE_FAILURE()
    {
        var h = Android("com.example.app");
        var session = await OpenAttempt(h);
        var device = session.Device;
        h.Fake.Respond(DeviceMethods.CommandLockScreen, _ =>
            throw new AgentDeviceError(
                "COMMAND_FAILED",
                "Unable to read the keyguard state of Pixel 9",
                new Dictionary<string, object?> { ["reason"] = "lock-screen-state-unreadable", ["dispatched"] = "no" }
            )
        );
        var unreadable = await Assert.ThrowsAsync<EngineException>(() => device.IsLockedAsync());
        Assert.Equal("ENGINE_FAILURE", unreadable.Code);
        Assert.Contains("Unable to read the keyguard state", unreadable.Message);

        h.Fake.Respond(DeviceMethods.CommandLockScreen, _ => new JsonObject { ["action"] = "lock-screen" });
        var noState = await Assert.ThrowsAsync<EngineException>(() => device.IsLockedAsync());
        Assert.Equal("ENGINE_FAILURE", noState.Code);
        Assert.Contains("reported no lock state", noState.Message);

        h.Fake.Respond(DeviceMethods.CommandLockScreen, _ => new JsonObject
        {
            ["action"] = "lock-screen",
            ["state"] = "unknown",
        });
        var unexpected = await Assert.ThrowsAsync<EngineException>(() => device.IsLockedAsync());
        Assert.Equal("ENGINE_FAILURE", unexpected.Code);
        Assert.Contains("unexpected lock state \"unknown\"", unexpected.Message);
    }

    [Fact]
    public async Task Measures_toBeInViewport_against_the_unfolded_screen_after_fold()
    {
        var h = Android("com.example.app");
        // A real device's screenshot reports no logical size, so the tree's size stands once it changes.
        h.Fake.Respond(DeviceMethods.CaptureScreenshot, _ => new JsonObject { ["width"] = 1236, ["height"] = 2745 });
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf(
                SettingsNodes,
                ("viewport", new JsonObject { ["width"] = 412, ["height"] = 915 })
            )
        );
        var session = await OpenAttempt(h);
        await session.ObserveAsync(CancellationToken.None);
        await session.Device.FoldAsync(FoldPose.Open);
        var inner = N(
            "@e11",
            index: 11,
            parentIndex: 0,
            depth: 1,
            type: "button",
            label: "Inner pane",
            rect: new Rect(600, 100, 120, 40)
        );
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf(
                [.. SettingsNodes, inner],
                ("viewport", new JsonObject { ["width"] = 841, ["height"] = 701 })
            )
        );
        var node = Assert.Single(
            await session.LocateAsync(
                LocatorExpression.For(
                    "text",
                    TextMatch.FromString("Inner pane"),
                    new TextMatchOptions { Exact = true },
                    "value"
                ),
                TimeSpan.FromSeconds(5),
                CancellationToken.None
            )
        );
        Assert.Equal(
            new ViewportIntersection(true),
            await session.ViewportIntersectionAsync(node, OperationContext.Test, CancellationToken.None)
        );
    }

    [Fact]
    public async Task Folds_an_iOS_simulator_or_an_Android_emulator_through_the_one_device_command_and_maps_a_hingeless_device_to_UNSUPPORTED_CAPABILITY()
    {
        var ios = Harness.Create();
        var iosSession = await OpenAttempt(ios);
        ios.Fake.Respond(DeviceMethods.CommandFold, _ =>
            throw new AgentDeviceError(
                "UNSUPPORTED_OPERATION",
                "fold requires a foldable iOS simulator such as iPhone Duo"
            )
        );
        var hingeless = await Assert.ThrowsAsync<EngineException>(() => iosSession.Device.FoldAsync(FoldPose.Open));
        Assert.Equal("UNSUPPORTED_CAPABILITY", hingeless.Code);

        // agent-device 0.21.25 poses a foldable Android emulator through the emulator console, so Android sends the same command instead of being refused before it.
        var android = Android("com.example.app");
        var androidSession = await OpenAttempt(android);
        var count = android.Fake.Calls.Count;
        await androidSession.Device.FoldAsync(FoldPose.HalfOpen);
        JsonAssert.Calls(android.Fake.Calls, count, ("command.fold", """{"platform":"android","pose":"half-open"}"""));
    }

    [Fact]
    public async Task Fails_an_open_a_clear_state_and_a_permission_change_of_an_app_the_device_does_not_have_as_a_setup_error_in_e2e_words()
    {
        var h = Harness.Create(app: app => app with { BundleId = "Settings" });
        var session = await OpenAttempt(h);
        var device = session.Device;
        const string hint =
            "Run apps --all for the exact bundle id or package name, or install the app, then retry with that id in --app.";
        Func<JsonNode?> missing = () =>
            throw new AgentDeviceError(
                "APP_NOT_INSTALLED",
                "No app found matching \"Settings\"",
                new Dictionary<string, object?> { ["hint"] = hint }
            );
        h.Fake.Respond(DeviceMethods.AppsOpen, _ => missing());
        var restart = await Assert.ThrowsAsync<ConfigurationException>(() =>
            session.RestartAsync(CancellationToken.None)
        );
        Assert.Equal("TEST_SETUP_FAILED", restart.Code);
        Assert.StartsWith(
            "open Settings failed: Settings is not installed on the device ",
            restart.Message,
            StringComparison.Ordinal
        );
        Assert.Contains("app.install(path)", restart.Message, StringComparison.Ordinal);
        Assert.Contains(
            "set the target's app.appPath and call app.install()",
            restart.Message,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(hint, restart.Message, StringComparison.Ordinal);
        var open = await Assert.ThrowsAsync<ConfigurationException>(() =>
            device.OpenAppAsync("Settings", new OpenAppOptions { Relaunch = true })
        );
        Assert.Equal("TEST_SETUP_FAILED", open.Code);
        Assert.StartsWith("open Settings failed: Settings is not installed", open.Message, StringComparison.Ordinal);
        var link = await Assert.ThrowsAsync<ConfigurationException>(() =>
            device.OpenLinkAsync("https://example.com/verify", "Settings")
        );
        Assert.StartsWith("open Settings failed: Settings is not installed", link.Message, StringComparison.Ordinal);
        h.Fake.Respond(DeviceMethods.SettingsUpdate, _ => missing());
        var permission = await Assert.ThrowsAsync<ConfigurationException>(() =>
            device.SetPermissionAsync(DevicePermission.Camera, PermissionState.Grant)
        );
        Assert.StartsWith(
            "permission camera grant for Settings failed: Settings is not installed on the device ",
            permission.Message,
            StringComparison.Ordinal
        );
        var clear = await Assert.ThrowsAsync<ConfigurationException>(() =>
            session.ClearStateAsync(CancellationToken.None)
        );
        Assert.StartsWith(
            "clear app state of Settings failed: Settings is not installed on the device ",
            clear.Message,
            StringComparison.Ordinal
        );
        // Any other launch failure is still the device's.
        h.Fake.Respond(DeviceMethods.AppsOpen, _ =>
            throw new AgentDeviceError(
                "COMMAND_FAILED",
                "Simulator device failed to launch com.example.missing.",
                new Dictionary<string, object?>
                {
                    ["hint"] = "The app bundle is not installed on this simulator. Run install before open.",
                }
            )
        );
        var other = await Assert.ThrowsAsync<EngineException>(() => device.OpenAppAsync("com.example.missing"));
        Assert.Equal("ENGINE_FAILURE", other.Code);
        Assert.Contains("Run install before open.", other.Message, StringComparison.Ordinal);
    }

    // Upstream reads the labels off the declared `openApp`, `openLink`, and `setClipboard` operations. The port records each fixture call as a step, so the labels are read off the steps.
    [Fact]
    public async Task Labels_openApp_and_openLink_steps_without_the_link_query_and_setClipboard_by_length_so_a_token_never_enters_the_report()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var screen = new Screen(
            session.ObserveAsync,
            session.PerformAsync,
            () => CancellationToken.None,
            () => { },
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(5),
            locate: async (expression, timeout, token) =>
                (await session.LocateAsync(expression, timeout, token)).ToArray()
        )
        {
            Steps = new StepRecorder("attempt"),
        };
        var device = TestExtension.Device(session, screen);

        async Task<string> LabelOf(Func<Task> call, string? refusedAs = null)
        {
            // The labelled step is recorded whether or not the call reaches the device: a link is no app id, and a bare path no link.
            var error = await Record.ExceptionAsync(call);
            if (refusedAs is null)
            {
                Assert.Null(error);
            }
            else
            {
                Assert.Equal(refusedAs, Assert.IsType<TestException>(error).Code);
            }

            return screen.Steps!.All()[^1].Label;
        }

        Assert.Equal(
            "<link>",
            await LabelOf(
                () => device.OpenAppAsync("https://user:pw@app.example.com/magic?token=s3cret#frag"),
                "INVALID_ARGUMENT"
            )
        );
        Assert.Equal("com.apple.Preferences", await LabelOf(() => device.OpenAppAsync("com.apple.Preferences")));
        Assert.Equal("myapp://orders/42", await LabelOf(() => device.OpenLinkAsync("myapp://orders/42?ref=mail")));
        Assert.Equal(
            "https://app.example.com/magic",
            await LabelOf(() => device.OpenLinkAsync("https://user:pw@app.example.com/magic?token=s3cret#frag"))
        );
        Assert.Equal("<link>", await LabelOf(() => device.OpenLinkAsync("verify?token=s3cret"), "INVALID_ARGUMENT"));
        Assert.Equal("myapp://orders/42", Urls.NavigationLabel("myapp://orders/42?ref=mail"));
        Assert.Equal(
            "https://app.example.com/magic",
            Urls.NavigationLabel("https://user:pw@app.example.com/magic?token=s3cret#frag")
        );
        Assert.Equal("/verify", Urls.NavigationLabel("/verify?token=s3cret#frag", "myapp://"));
        Assert.Equal(
            "/example-credential@orders/42",
            Urls.NavigationLabel("/example-credential@orders/42", "myapp://")
        );
        // Clipboard text is often a code or token the test copied, never a configured secret the ledger would redact.
        Assert.Equal("6 chars", await LabelOf(() => device.SetClipboardAsync("482913")));
    }
}
