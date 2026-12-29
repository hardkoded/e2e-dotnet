// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E;
using E2E.Engine;
using E2E.MobileExperimental;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;

namespace E2E.MobileExperimental.Tests.EngineDeviceApps;

/// <summary>
/// Upstream's <c>describe('context apps and settings')</c> in
/// <c>packages/mobile-experimental/tests/unit/engine-device-apps.test.ts</c>.
/// </summary>
public sealed class ContextAppsAndSettingsTests : HarnessTestBase
{
    private static readonly JsonSerializerOptions s_json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private static Device ContextFor(Harness h) => new RecordedExtensions().ContextFor(h);

    private static MobileApp AppFor(Harness h) => new RecordedExtensions().AppFor(h);

    private static Task Navigate(Harness h, string url, MobileNavigateOptions? options = null) =>
        EngineHelpers.NavigatorFor(h)(url, options);

    private static void AssertSent(Harness h, int from, params JsonNode[] expected)
    {
        JsonArray actual = [.. h.Fake.Sent(from).Select(node => node.DeepClone())];
        JsonArray wanted = [.. expected.Select(node => node.DeepClone())];
        Assert.True(
            JsonNode.DeepEquals(wanted, actual),
            $"expected {wanted.ToJsonString()}, got {actual.ToJsonString()}"
        );
    }

    private static void AssertSentContains(Harness h, int from, JsonNode expected)
    {
        Assert.True(
            h.Fake.Sent(from).Any(node => JsonNode.DeepEquals(node, expected)),
            $"expected {expected.ToJsonString()} in {h.Fake.SentJson(from)}"
        );
    }

    private static void AssertArgs(string? expectedJson, object?[] args)
    {
        var actual = ArgsNode(args);
        if (expectedJson is null)
        {
            Assert.Null(actual);
            return;
        }

        var expected = JsonNode.Parse(expectedJson);
        Assert.True(
            JsonNode.DeepEquals(expected, actual),
            $"expected {expectedJson}, got {actual?.ToJsonString() ?? "null"}"
        );
    }

    private static JsonNode? ArgsNode(object?[] args)
    {
        if (args.Length == 0)
        {
            return null;
        }

        if (args.Length == 1)
        {
            return args[0] is null ? null : JsonSerializer.SerializeToNode(args[0], args[0]!.GetType(), s_json);
        }

        return new JsonArray([
            .. args.Select(arg => arg is null ? null : JsonSerializer.SerializeToNode(arg, arg.GetType(), s_json)),
        ]);
    }

    private static JsonNode SentCall(string method, params JsonNode?[] args)
    {
        JsonArray entry = [JsonValue.Create(method), .. args];
        return entry;
    }

    private static JsonNode Opening(
        string bundleId,
        bool relaunch = true,
        IReadOnlyList<string>? arguments = null,
        string? url = null
    )
    {
        var obj = new JsonObject
        {
            ["bundleId"] = bundleId,
            ["relaunch"] = relaunch,
            ["arguments"] = new JsonArray([.. (arguments ?? []).Select(value => (JsonNode?)JsonValue.Create(value))]),
            ["environment"] = new JsonObject(),
        };
        if (url is not null)
        {
            obj["url"] = url;
        }

        return SentCall("openApp", obj);
    }

    private static JsonNode InstallNode(string path, bool reinstall, string? bundleId = null)
    {
        var obj = new JsonObject { ["path"] = path, ["reinstall"] = reinstall };
        if (bundleId is not null)
        {
            obj["bundleId"] = bundleId;
        }

        return SentCall("installApp", obj);
    }

    private static JsonNode UninstallNode(string bundleId) => SentCall("uninstallApp", JsonValue.Create(bundleId));

    private static JsonNode PermissionNode(string bundleId, string permission, string state) =>
        SentCall(
            "setPermission",
            new JsonObject
            {
                ["bundleId"] = bundleId,
                ["permission"] = permission,
                ["state"] = state,
            }
        );

    private static AppOpenParams AppOpen(object?[]? args) => (AppOpenParams)args![0]!;

    private static LaunchPermissions PermissionsOf(params (Permission Permission, PermissionState State)[] entries)
    {
        var named = new Dictionary<Permission, PermissionState>();
        foreach (var (permission, state) in entries)
        {
            named[permission] = state;
        }

        return LaunchPermissions.Of(named);
    }

    private static async Task Eventually(Func<bool> condition, int timeoutMs = 5_000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (!condition())
        {
            if (Environment.TickCount64 >= deadline)
            {
                throw new TimeoutException("the condition did not hold in time");
            }

            await Task.Delay(5).ConfigureAwait(false);
        }
    }

    private static async Task DriveUntilAsync(TestClock clock, Task task)
    {
        var deadline = Environment.TickCount64 + 10_000;
        while (!task.IsCompleted)
        {
            if (Environment.TickCount64 >= deadline)
            {
                throw new TimeoutException("the task did not finish in time");
            }

            clock.Advance(5);
            await Task.Delay(1).ConfigureAwait(false);
        }

        await task.ConfigureAwait(false);
    }

    /// <summary>
    /// .NET-only: the test assembly cannot reach core's internal <c>Urls.NavigationLabel</c>, which upstream's test imports
    /// as <c>navigationLabel</c>.
    /// </summary>
    private static string NavigationLabel(string? input, string? baseHref = null) =>
        (string)
            typeof(E2E.Internal.Urls)
                .GetMethod("NavigationLabel", BindingFlags.NonPublic | BindingFlags.Static)!
                .Invoke(null, [input, baseHref])!;

    /// <summary>
    /// .NET-only: the shared <see cref="Harness"/> hardcodes <c>/project</c>, which is not on disk (upstream mocks
    /// <c>node:fs</c>'s <c>existsSync</c> for it). This points the started surface at a temporary project root so
    /// <c>app.install</c> can find a build.
    /// </summary>
    private static void SetProjectRoot(Harness h, string root)
    {
        var surface = h.Surface;
        var apps = surface
            .GetType()
            .GetField("_apps", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(surface)!;
        apps.GetType().GetProperty("ProjectRoot")!.SetValue(apps, root);
    }

    private static async Task<EngineSessionHandle> OpenHandleAtRootAsync(Harness h, string root)
    {
        await h.StartAsync();
        SetProjectRoot(h, root);
        var handle = await h.OpenAsync();
        if (h.Runtime.App.BundleId is not null || h.Runtime.App.AppPath is not null)
        {
            await handle.OpenApp!(null, Harness.TestCall());
        }

        return handle;
    }

    private sealed class TempBuilds : IDisposable
    {
        public string Root { get; } = Directory.CreateTempSubdirectory("e2e-builds").FullName;

        public string Create(string relative)
        {
            Directory.CreateDirectory(Path.Combine(Root, relative));
            return relative;
        }

        public string Full(string relative) => Path.GetFullPath(relative, Root);

        public void Dispose() => Directory.Delete(Root, true);
    }

    /// <summary>
    /// .NET-only: records each step's options when the extension builds them, as upstream's <c>recordedExtensions</c> does.
    /// The shared <see cref="RecordedExtensions"/> records only on invocation, and <see cref="Device"/> builds its options per call.
    /// </summary>
    private sealed class RecordingOnlyFactory : EngineStepFactory
    {
        private readonly Dictionary<string, EngineStepOptions> _steps = new(StringComparer.Ordinal);

        public IReadOnlyDictionary<string, EngineStepOptions> Steps => _steps;

        public string? LabelOf(string name, params object?[] args) =>
            _steps.TryGetValue(name, out var options) ? options.Label?.Invoke(args) : null;

        public override Func<Task<TResult>> Step<TResult>(
            EngineStepOptions options,
            Func<EngineCall, Task<TResult>> run
        )
        {
            _steps[options.Name] = options;
            return () => Task.FromResult(default(TResult)!);
        }

        public override Func<T1, Task<TResult>> Step<T1, TResult>(
            EngineStepOptions options,
            Func<EngineCall, T1, Task<TResult>> run
        )
        {
            _steps[options.Name] = options;
            return _ => Task.FromResult(default(TResult)!);
        }

        public override Func<T1, T2, Task<TResult>> Step<T1, T2, TResult>(
            EngineStepOptions options,
            Func<EngineCall, T1, T2, Task<TResult>> run
        )
        {
            _steps[options.Name] = options;
            return (_, _) => Task.FromResult(default(TResult)!);
        }
    }

    /// <summary>
    /// Partial: upstream's JS object comparisons (<c>Object.keys</c>, <c>toHaveProperty</c>) and the unread fake screen's
    /// <c>INVALID_LOCATOR</c> at <c>screen.locator('id=ABOUT')</c> become C# reflection and member checks; the port's
    /// <c>EngineExtend.CustomLocator</c> accepts the uninitialized screen and returns a <c>Locator</c>.
    /// </summary>
    [Fact]
    public async Task Partial_Puts_the_locator_keyboard_navigate_and_back_on_screen_and_the_builds_on_app_not_on_context()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        var step = new TestStepFactory();
        var info = new EngineScreen("first", "", false, true);
        var extension = h.Handle.Extend!(step, EngineHelpers.UnreadScreen());

        Assert.IsType<Device>(extension.Context);
        Assert.NotNull(typeof(Device).GetMethod("SetLocaleAsync", BindingFlags.Public | BindingFlags.Instance));
        var members = typeof(Device)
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
            moved => Assert.DoesNotContain(moved, members)
        );

        Assert.IsType<MobileApp>(extension.App);
        Assert.Equal(
            ["InstallAsync", "IsInstalledAsync", "UninstallAsync"],
            typeof(MobileApp)
                .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Select(method => method.Name)
                .Order(StringComparer.Ordinal)
                .ToArray()
        );

        var screen = Assert.IsType<MobileScreenMembers>(extension.Screen!(EngineHelpers.UnreadScreen(), info, step));
        Assert.Equal(
            ["Locator", "ViewportAsync"],
            typeof(MobileScreenMembers)
                .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Select(method => method.Name)
                .Order(StringComparer.Ordinal)
                .ToArray()
        );
        Assert.IsType<Locator>(screen.Locator("id=ABOUT"));

        var core = (E2E.Keyboard)RuntimeHelpers.GetUninitializedObject(typeof(E2E.Keyboard));
        var keyboard = Assert.IsType<MobileKeyboard>(extension.Keyboard!(core, info, step));
        Assert.Contains(
            "IsShownAsync",
            typeof(MobileKeyboard).GetMethods(BindingFlags.Public | BindingFlags.Instance).Select(method => method.Name)
        );
        Assert.Equal(typeof(MobileKeyboard), typeof(MobileKeyboard).GetMethod("IsShownAsync")!.DeclaringType);
        Assert.Equal(
            typeof(E2E.Keyboard),
            typeof(MobileKeyboard)
                .GetMethod("TypeAsync", [typeof(string), typeof(ActionOptions), typeof(CancellationToken)])!
                .DeclaringType
        );
        Assert.Equal(
            typeof(E2E.Keyboard),
            typeof(MobileKeyboard)
                .GetMethod("PressAsync", [typeof(string), typeof(ActionOptions), typeof(CancellationToken)])!
                .DeclaringType
        );
        Assert.Equal(
            typeof(E2E.Keyboard),
            typeof(MobileKeyboard)
                .GetMethod("DismissAsync", [typeof(ActionOptions), typeof(CancellationToken)])!
                .DeclaringType
        );
    }

    /// <summary>
    /// Partial: the harness's <c>/project</c> is not on disk (upstream mocks <c>node:fs</c>'s <c>existsSync</c>), so the
    /// build is a temporary directory's.
    /// </summary>
    [Fact]
    public async Task Partial_Forgets_every_launch_alias_when_reinstalling_by_bundle_id_and_allows_fresh_launch_arguments()
    {
        using var builds = new TempBuilds();
        builds.Create("b/App.app");
        var h = NewHarness();
        h.Fake.Respond("openApp", () =>
            new ForegroundAppInfo { Name = "Settings", BundleId = ScreenHelpers.SettingsId }
        );
        var handle = await h.OpenHandleAsync();
        h.Fake.Respond("installApp", () =>
            new InstalledAppInfo { BundleId = ScreenHelpers.SettingsId, System = false }
        );
        await AppFor(h)
            .InstallAsync(
                builds.Full("b/App.app"),
                new InstallAppOptions { App = ScreenHelpers.SettingsId, Reinstall = true }
            );

        var observed = await Assert.ThrowsAnyAsync<E2EException>(() => handle.Observe!(null, Harness.Operation()));
        Assert.Equal("INVALID_STATE", observed.Code);

        await handle.OpenApp!(new MobileAppOpenOptions { LaunchArguments = ["--fresh"] }, Harness.Operation());
        var args = AppOpen(h.Fake.LastArgs("openApp"));
        Assert.Equal(ScreenHelpers.SettingsId, args.BundleId);
        Assert.True(args.Relaunch);
        Assert.Equal(["--fresh"], args.Arguments);
    }

    /// <summary>
    /// Partial: the harness's <c>/project</c> is not on disk (upstream mocks <c>node:fs</c>'s <c>existsSync</c>), so the
    /// builds are temporary directories'.
    /// </summary>
    [Fact]
    public async Task Partial_Launches_the_pinned_app_afresh_after_an_upgrade_of_it_and_not_after_an_install_of_another_app()
    {
        using var builds = new TempBuilds();
        builds.Create("b/Helper.app");
        builds.Create("b/App.app");
        var helper = builds.Full("b/Helper.app");
        var appBuild = builds.Full("b/App.app");
        var h = NewHarness(new HarnessOptions { LaunchArguments = ["-Mode", "audit"] });
        h.Fake.Respond("openApp", () =>
            new ForegroundAppInfo { Name = "Settings", BundleId = ScreenHelpers.SettingsId }
        );
        var handle = await h.OpenHandleAsync();
        var extensions = new RecordedExtensions();

        async Task<AppOpenParams> Open(MobileAppOpenOptions? options = null)
        {
            await handle.OpenApp!(options, Harness.Operation());
            return AppOpen(h.Fake.LastArgs("openApp"));
        }

        h.Fake.Respond("installApp", () => new InstalledAppInfo { BundleId = "com.example.helper", System = false });
        await extensions.AppFor(h).InstallAsync(helper);
        await handle.Observe!(null, Harness.Operation());
        var afterOther = await Open();
        Assert.False(afterOther.Relaunch);
        Assert.Empty(afterOther.Arguments);

        h.Fake.Respond("installApp", () =>
            new InstalledAppInfo { BundleId = ScreenHelpers.SettingsId, System = false }
        );
        await extensions.AppFor(h).InstallAsync(appBuild);
        var observed = await Assert.ThrowsAnyAsync<E2EException>(() => handle.Observe!(null, Harness.Operation()));
        Assert.Equal("INVALID_STATE", observed.Code);
        var afterUpgrade = await Open();
        Assert.True(afterUpgrade.Relaunch);
        Assert.Equal(["-Mode", "audit"], afterUpgrade.Arguments);

        await extensions.AppFor(h).InstallAsync(appBuild);
        var afterFresh = await Open(new MobileAppOpenOptions { LaunchArguments = ["--fresh"] });
        Assert.True(afterFresh.Relaunch);
        Assert.Equal(["--fresh"], afterFresh.Arguments);
    }

    [Fact]
    public async Task Starts_an_app_that_a_permission_change_may_have_ended_with_its_launch_arguments_without_restarting_one_that_still_runs()
    {
        var h = NewHarness(
            new HarnessOptions
            {
                LaunchArguments = ["-Mode", "audit"],
                Permissions = PermissionsOf((Permission.Camera, PermissionState.Grant)),
            }
        );
        var handle = await h.OpenHandleAsync();
        var extensions = new RecordedExtensions();

        void Show(string? front) =>
            h.Fake.Respond("foregroundApp", () =>
                (object?)(front is null ? null : new ForegroundAppInfo { BundleId = front })
            );

        async Task<int> Change(string? after, string? before = ScreenHelpers.SettingsId)
        {
            Show(before);
            h.Fake.Respond("setPermission", () =>
            {
                Show(after);
                return null;
            });
            await extensions.ContextFor(h).SetPermissionAsync(Permission.Camera, PermissionState.Deny);
            return h.Fake.Calls.Count;
        }

        string[] launchArguments = ["--fresh"];
        var before = await Change(ScreenHelpers.SettingsId);
        var rejectedRunning = await Assert.ThrowsAnyAsync<E2EException>(() =>
            handle.OpenApp!(new MobileAppOpenOptions { LaunchArguments = launchArguments }, Harness.Operation())
        );
        Assert.Equal("INVALID_ARGUMENT", rejectedRunning.Code);
        await handle.OpenApp!(null, Harness.Operation());
        AssertSent(h, before, Opening(ScreenHelpers.SettingsId, relaunch: false));

        before = await Change(null);
        await handle.OpenApp!(null, Harness.Operation());
        AssertSent(h, before, Opening(ScreenHelpers.SettingsId, relaunch: false, arguments: ["-Mode", "audit"]));

        before = await Change(null);
        await handle.OpenApp!(new MobileAppOpenOptions { LaunchArguments = launchArguments }, Harness.Operation());
        AssertSent(h, before, Opening(ScreenHelpers.SettingsId, relaunch: false, arguments: launchArguments));

        before = await Change("com.example.other", "com.example.other");
        var mayStillRun = await Assert.ThrowsAnyAsync<E2EException>(() =>
            handle.OpenApp!(new MobileAppOpenOptions { LaunchArguments = launchArguments }, Harness.Operation())
        );
        Assert.Equal("INVALID_ARGUMENT", mayStillRun.Code);
        Assert.Contains("may still be running", mayStillRun.Message, StringComparison.Ordinal);
        Assert.Empty(h.Fake.Sent(before));
        await handle.OpenApp!(
            new MobileAppOpenOptions { LaunchArguments = launchArguments, Restart = true },
            Harness.Operation()
        );
        var restarted = AppOpen(h.Fake.LastArgs("openApp"));
        Assert.True(restarted.Relaunch);
        Assert.Equal(launchArguments, restarted.Arguments);

        before = await Change(null);
        await Navigate(h, "myapp://orders/42");
        AssertSent(
            h,
            before,
            Opening(ScreenHelpers.SettingsId, relaunch: false, arguments: ["-Mode", "audit"]),
            Opening(ScreenHelpers.SettingsId, relaunch: false, url: "myapp://orders/42")
        );

        before = h.Fake.Calls.Count;
        await handle.OpenApp!(null, Harness.Operation());
        Assert.Empty(h.Fake.Of("foregroundApp", before));
    }

    [Fact]
    public async Task Closes_only_a_pinned_app_the_handle_launched_once_even_across_an_unfinished_launch()
    {
        var h = NewHarness();
        await h.StartAsync();
        await h.OpenAsync();
        await h.Handle.CloseApp!(Harness.Operation());
        var launch = new Deferred<object?>();
        h.Fake.RespondAsync("openApp", () => launch.Promise);
        var opened = h.Handle.OpenApp!(null, Harness.Operation());
        await Eventually(() => h.Fake.Methods().Contains("openApp"));
        var closed = h.Handle.CloseApp!(Harness.Operation());
        Assert.DoesNotContain("closeApp", h.Fake.Methods());
        launch.Resolve(new ForegroundAppInfo { Name = "Settings", BundleId = ScreenHelpers.SettingsId });
        await Task.WhenAll(opened, closed);
        await h.Handle.CloseApp!(Harness.Operation());
        Assert.Single(h.Fake.Of("closeApp"));
        var observed = await Assert.ThrowsAnyAsync<E2EException>(() => h.Handle.Observe!(null, Harness.Operation()));
        Assert.Equal("INVALID_STATE", observed.Code);
        await h.Handle.CloseApp!(Harness.Operation());
        Assert.Single(h.Fake.Of("closeApp"));
    }

    [Fact]
    public async Task Ends_a_session_opened_by_a_link_to_another_app_without_terminating_either_app()
    {
        var h = NewHarness();
        await h.StartAsync();
        await h.OpenAsync();
        h.Fake.Respond("openApp", () => new ForegroundAppInfo { BundleId = "com.example.other" });
        await Navigate(h, "https://example.com", new MobileNavigateOptions { App = "com.example.other" });
        var before = h.Fake.Calls.Count;
        await h.Handle.CloseApp!(Harness.Operation());
        await h.Handle.CloseApp!(Harness.Operation());
        Assert.Empty(h.Fake.Methods(before));
        var observed = await Assert.ThrowsAnyAsync<E2EException>(() => h.Handle.Observe!(null, Harness.Operation()));
        Assert.Equal("INVALID_STATE", observed.Code);
        var pressed = await Assert.ThrowsAnyAsync<E2EException>(() =>
            h.Handle.Keyboard!.Press!(new EnginePressOptions("Enter"), Harness.Operation())
        );
        Assert.Equal("INVALID_STATE", pressed.Code);
    }

    [Theory]
    [InlineData("close")]
    [InlineData("uninstall")]
    public async Task Waits_for_a_pending_launch_before_action(string action)
    {
        var h = NewHarness();
        await h.StartAsync();
        await h.OpenAsync();
        var launch = new Deferred<object?>();
        h.Fake.RespondAsync("openApp", () => launch.Promise);
        using var controller = new CancellationTokenSource();
        var call = Harness.Operation(controller.Token) with { TimeoutSignal = controller.Token };
        var pending = h.Handle.OpenApp!(null, call);
        await Eventually(() => h.Fake.Methods().Contains("openApp"));
        E2EException? openedFailure = null;
        if (action == "close")
        {
            await controller.CancelAsync();
            openedFailure = await Assert.ThrowsAnyAsync<E2EException>(() => pending);
        }

        Task ending = action == "close" ? h.Handle.CloseApp!(Harness.Operation()) : AppFor(h).UninstallAsync();
        await Task.Delay(10);
        Assert.DoesNotContain($"{action}App", h.Fake.Methods());
        launch.Resolve(new ForegroundAppInfo { Name = "Settings", BundleId = ScreenHelpers.SettingsId });
        if (action == "close")
        {
            Assert.NotNull(openedFailure);
            Assert.Equal("ACTION_MAY_HAVE_COMMITTED", openedFailure!.Code);
        }
        else
        {
            await pending;
        }

        await ending;
        Assert.Equal(ScreenHelpers.SettingsId, (string?)h.Fake.LastArgs($"{action}App")![0]);
        var observed = await Assert.ThrowsAnyAsync<E2EException>(() => h.Handle.Observe!(null, Harness.Operation()));
        Assert.Equal("INVALID_STATE", observed.Code);
        await h.Handle.CloseApp!(Harness.Operation());
        Assert.Equal(action == "close" ? 1 : 0, h.Fake.Of("closeApp").Count);
    }

    [Fact]
    public async Task Keeps_a_timed_out_link_launch_ahead_of_close_until_the_driver_answers()
    {
        var clock = new TestClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        var handle = await h.OpenHandleAsync();
        var link = new Deferred<object?>();
        h.Fake.RespondAsync("openApp", () => link.Promise);
        clock.ManualTimers = true;
        var pending = handle.Navigate!(
            new EngineNavigateOptions("https://example.test/reset", null),
            Harness.Operation(timeoutMs: 100)
        );
        await Eventually(() => h.Fake.Methods().Contains("openApp"));
        var timedOut = Assert.ThrowsAnyAsync<E2EException>(() => pending);
        await DriveUntilAsync(clock, timedOut);
        var error = await timedOut;
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", error.Code);
        Assert.Equal("https://example.test/reset", AppOpen(h.Fake.LastArgs("openApp")).Url);

        var closing = handle.CloseApp!(Harness.Operation());
        clock.Advance(1);
        await Task.Delay(10);
        Assert.DoesNotContain("closeApp", h.Fake.Methods());
        link.Resolve(new ForegroundAppInfo { BundleId = ScreenHelpers.SettingsId });
        await closing;
        Assert.Equal(ScreenHelpers.SettingsId, (string?)h.Fake.LastArgs("closeApp")![0]);
    }

    [Fact]
    public async Task Partial_Installs_a_build_from_a_test_replacing_by_default_and_removing_first_on_reinstall()
    {
        using var builds = new TempBuilds();
        builds.Create("b/App.app");
        var build = builds.Full("b/App.app");
        var h = NewHarness();
        await OpenHandleAtRootAsync(h, builds.Root);
        h.Fake.Respond("installApp", a => new InstalledAppInfo
        {
            BundleId = a.Arg<AppInstallParams>(0).BundleId ?? "com.example.app",
            System = false,
        });
        var app = AppFor(h);
        var before = h.Fake.Calls.Count;
        Assert.Equal(new InstalledApp("com.example.app", "com.example.app"), await app.InstallAsync("./b/App.app"));
        Assert.Equal(
            new InstalledApp(ScreenHelpers.SettingsId, ScreenHelpers.SettingsId),
            await app.InstallAsync(build, new InstallAppOptions { Reinstall = true })
        );
        Assert.Equal(
            new InstalledApp("com.other", "com.other"),
            await app.InstallAsync(build, new InstallAppOptions { App = "com.other", Reinstall = true })
        );
        AssertSent(
            h,
            before,
            InstallNode(build, false),
            InstallNode(build, true, ScreenHelpers.SettingsId),
            InstallNode(build, true, "com.other")
        );

        var free = NewHarness(new HarnessOptions(), pinned: false);
        await OpenHandleAtRootAsync(free, builds.Root);
        var refused = await Assert.ThrowsAnyAsync<E2EException>(() =>
            AppFor(free).InstallAsync(build, new InstallAppOptions { Reinstall = true })
        );
        Assert.Equal("INVALID_STATE", refused.Code);
        Assert.Equal(["openSession"], free.Fake.Methods());
    }

    [Fact]
    public async Task Refuses_a_build_path_with_nothing_at_it_as_INVALID_ARGUMENT_before_any_device_command()
    {
        var h = NewHarness(new HarnessOptions { AppPath = "../elsewhere/Missing.app" });
        await h.OpenHandleAsync();
        var extensions = new RecordedExtensions();
        var app = extensions.AppFor(h);
        var before = h.Fake.Calls.Count;
        foreach (var missing in new[] { "../missing/App.app", "/missing/App.app" })
        {
            var refused = await Assert.ThrowsAnyAsync<E2EException>(() => app.InstallAsync(missing));
            Assert.Equal("INVALID_ARGUMENT", refused.Code);
            Assert.Equal(
                $"app.install(\"{missing}\"): no build at /missing/App.app; the path resolves against the project root",
                refused.Message
            );
            var again = await Assert.ThrowsAnyAsync<E2EException>(() =>
                app.InstallAsync(missing, new InstallAppOptions { Reinstall = true })
            );
            Assert.Equal("INVALID_ARGUMENT", again.Code);
        }

        var empty = await Assert.ThrowsAnyAsync<E2EException>(() => app.InstallAsync(""));
        Assert.Equal("INVALID_ARGUMENT", empty.Code);
        Assert.Empty(h.Fake.Calls.Skip(before));
    }

    [Fact]
    public async Task Uninstalls_and_looks_up_apps_by_id_or_listed_name_the_pinned_app_by_default()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        h.Fake.Respond("uninstallApp", a => (string?)a.Args[0] != "dev.gone");
        h.Fake.Respond("listApps", () => new List<InstalledAppInfo>
            {
                new()
                {
                    BundleId = ScreenHelpers.SettingsId,
                    Name = "Settings",
                    System = true,
                },
                new()
                {
                    BundleId = "dev.e2e.benchmark",
                    Name = "e2e Benchmark",
                    System = false,
                },
                new() { BundleId = "dev.bare.package", System = false },
            });
        var extensions = new RecordedExtensions();
        var app = extensions.AppFor(h);
        var before = h.Fake.Calls.Count;
        Assert.True(await app.IsInstalledAsync("dev.e2e.benchmark"));
        Assert.True(await app.IsInstalledAsync("e2e Benchmark"));
        Assert.True(await app.IsInstalledAsync("dev.bare.package"));
        Assert.False(await app.IsInstalledAsync("dev.e2e"));
        Assert.True(await app.IsInstalledAsync());
        Assert.True(await app.UninstallAsync("dev.e2e.benchmark"));
        Assert.False(await app.UninstallAsync("dev.gone"));
        Assert.True(await app.UninstallAsync());
        AssertSent(
            h,
            before,
            UninstallNode("dev.e2e.benchmark"),
            UninstallNode("dev.gone"),
            UninstallNode(ScreenHelpers.SettingsId)
        );
        Assert.True(extensions.Steps.ContainsKey("app.uninstall"));
        Assert.Equal("app.uninstall", extensions.Steps["app.uninstall"].Name);
        Assert.Equal(ScreenHelpers.SettingsId, extensions.LabelOf("app.isInstalled", (object?)null));

        var free = NewHarness(new HarnessOptions(), pinned: false);
        await free.OpenHandleAsync();
        var freeApp = AppFor(free);
        var uninstall = await Assert.ThrowsAnyAsync<E2EException>(() => freeApp.UninstallAsync());
        Assert.Equal("INVALID_STATE", uninstall.Code);
        var lookup = await Assert.ThrowsAnyAsync<E2EException>(() => freeApp.IsInstalledAsync());
        Assert.Equal("INVALID_STATE", lookup.Code);
        Assert.Equal(["openSession"], free.Fake.Methods());
    }

    /// <summary>
    /// Partial: upstream also runs one command through the <c>tv_remote</c> tool (<c>remoteTool(h, 'home')</c>);
    /// tools from <c>tools.ts</c> are deferred to #4831. <c>context.pressRemote</c> still covers the same driver command.
    /// </summary>
    [Theory]
    [InlineData(Platform.Ios, "73329AAC-8EB6-4AAD-B33C-8A8E911CD2A6")]
    [InlineData(Platform.Android, "emulator-5556")]
    public async Task Partial_Sends_one_driver_command_per_method_to_the_selected_platform_device_before_the_app_opens_and_after_it_closes_without_opening_it(
        Platform platform,
        string device
    )
    {
        var h = NewHarness(
            new HarnessOptions
            {
                Platform = platform,
                Device = [device],
                BundleId = "com.example.app",
            }
        );
        h.Fake.Respond("listDevices", () =>
            new DeviceList { Devices = [FakeDriver.DeviceInfoOf(platform, id: device)], Warnings = [] }
        );
        var resource = new MobileResource(new SlotBinding(device, device), "s");
        await h.StartAsync(resource);
        await h.OpenAsync();
        var selected = ContextFor(h);
        var foreground = new ForegroundAppInfo { Name = "Settings", BundleId = ScreenHelpers.SettingsId };
        h.Fake.Respond("foregroundApp", () => foreground);
        h.Fake.Respond("readClipboard", () => "pasted");
        var sensor = platform == Platform.Ios ? "faceid" : "fingerprint";
        var sensorValue = platform == Platform.Ios ? BiometricSensor.FaceId : BiometricSensor.Fingerprint;

        DeviceCommand Command(string method, string? args, Func<Task> run) => new(method, args, null, async () =>
            {
                await run();
                return null;
            });

        var commands = new List<DeviceCommand>
        {
            Command(
                "setPermission",
                """{"bundleId":"com.example.app","permission":"microphone","state":"reset"}""",
                () => selected.SetPermissionAsync(Permission.Microphone, PermissionState.Reset)
            ),
            Command("setLocation", """{"latitude":37.3349,"longitude":-122.009}""", () =>
                selected.SetLocationAsync(new Coordinates(37.3349, -122.009))
            ),
            Command("clearLocation", null, () => selected.ClearLocationAsync()),
            Command("setAppearance", "\"dark\"", () => selected.SetAppearanceAsync(Appearance.Dark)),
            Command("setOrientation", "\"landscape-left\"", () =>
                selected.SetOrientationAsync(DeviceOrientation.LandscapeLeft)
            ),
            Command("fold", "\"half-open\"", () => selected.FoldAsync(FoldPose.HalfOpen)),
            Command("biometric", $$"""{"sensor":"{{sensor}}","result":"match"}""", () =>
                selected.SetBiometricsAsync(sensorValue, BiometricMatch.Match)
            ),
            Command("biometric", $$"""{"sensor":"{{sensor}}","result":"nonmatch"}""", () =>
                selected.SetBiometricsAsync(sensorValue, BiometricMatch.Nonmatch)
            ),
            Command("home", null, () => selected.HomeAsync()),
            Command("lock", null, () => selected.LockAsync()),
            Command("unlock", null, () => selected.UnlockAsync()),
            Command("shake", null, () => selected.ShakeAsync()),
            new DeviceCommand("isLocked", null, false, async () => await selected.IsLockedAsync()),
            new DeviceCommand(
                "foregroundApp",
                null,
                new ForegroundApp("Settings", ScreenHelpers.SettingsId),
                async () => await selected.ForegroundAppAsync()
            ),
            Command("alert", "\"accept\"", () => selected.AlertAsync(AlertAction.Accept)),
            new DeviceCommand("readClipboard", null, "pasted", async () => await selected.ClipboardAsync()),
            Command("writeClipboard", "\"x\"", () => selected.SetClipboardAsync("x")),
            Command("pressRemote", "\"home\"", () => selected.PressRemoteAsync(RemoteKey.Home)),
            Command("pressButton", "\"volume-up\"", () => selected.PressButtonAsync(HardwareButton.VolumeUp)),
        };
        if (platform == Platform.Ios)
        {
            commands.Add(
                Command("enrollBiometric", """{"sensor":"touchid","enrolled":true}""", () =>
                    selected.EnrollBiometricsAsync(BiometricSensor.TouchId, true)
                )
            );
            commands.Add(Command("clearKeychain", null, () => selected.ClearKeychainAsync()));
        }
        else
        {
            commands.Add(Command("setWifi", "false", () => selected.SetNetworkAsync(NetworkState.Offline)));
            commands.Add(Command("setAirplaneMode", "true", () => selected.SetAirplaneModeAsync(true)));
        }

        async Task RunAllAsync()
        {
            foreach (var command in commands)
            {
                var before = h.Fake.Calls.Count;
                var answer = await command.Run();
                Assert.Equal(command.Answer, answer);
                var recorded = Assert.Single(h.Fake.Calls.Skip(before));
                Assert.Equal(device, recorded.Device);
                Assert.Equal(command.Method, recorded.Method);
                AssertArgs(command.ArgsJson, recorded.Args);
            }

            var error = await Assert.ThrowsAnyAsync<E2EException>(() => h.Handle.Observe!(null, Harness.Operation()));
            Assert.Equal("INVALID_STATE", error.Code);
            Assert.Contains("the app is not open", error.Message, StringComparison.Ordinal);
        }

        await RunAllAsync();
        Assert.DoesNotContain("openApp", h.Fake.Methods());
        await h.Handle.OpenApp!(null, Harness.Operation());
        await h.Handle.CloseApp!(Harness.Operation());
        await RunAllAsync();
        Assert.Single(h.Fake.Of("openApp"));
    }

    [Fact]
    public async Task Refuses_a_permission_change_when_the_target_pins_no_app()
    {
        var h = NewHarness(new HarnessOptions(), pinned: false);
        await h.OpenHandleAsync();
        var before = h.Fake.Calls.Count;
        var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
            ContextFor(h).SetPermissionAsync(Permission.Camera, PermissionState.Deny)
        );
        Assert.Equal("INVALID_STATE", error.Code);
        Assert.Equal(before, h.Fake.Calls.Count);
    }

    [Fact]
    public async Task Names_an_Android_foreground_app_by_its_package_and_fails_when_no_app_is_in_front()
    {
        var h = NewHarness(new HarnessOptions { Platform = Platform.Android, BundleId = "com.android.settings" });
        await h.OpenHandleAsync();
        h.Fake.Respond("foregroundApp", () => new ForegroundAppInfo { BundleId = "com.android.settings" });
        Assert.Equal(
            new ForegroundApp("com.android.settings", "com.android.settings"),
            await ContextFor(h).ForegroundAppAsync()
        );
        h.Fake.Respond("foregroundApp", () => null);
        var error = await Assert.ThrowsAnyAsync<E2EException>(() => ContextFor(h).ForegroundAppAsync());
        Assert.Equal("INVALID_STATE", error.Code);
    }

    /// <summary>
    /// Partial: upstream also passes a string latitude, an object latitude, and <c>undefined</c> (<c>as never</c>);
    /// a C# <see cref="Coordinates"/> holds two doubles, so those JavaScript values cannot reach the method.
    /// </summary>
    [Fact]
    public async Task Partial_Refuses_coordinates_out_of_range_or_not_finite_as_INVALID_ARGUMENT_before_any_device_command()
    {
        var h = NewHarness(new HarnessOptions { Platform = Platform.Android, BundleId = "com.android.settings" });
        await h.OpenHandleAsync();
        var device = ContextFor(h);
        var before = h.Fake.Calls.Count;
        var refused = new (Coordinates Coordinates, string Message)[]
        {
            (new Coordinates(152.5, 21.01), "latitude must be a finite number from -90 to 90, got 152.5"),
            (new Coordinates(double.NaN, 21.01), "latitude must be a finite number from -90 to 90, got NaN"),
            (new Coordinates(52.23, 181), "longitude must be a finite number from -180 to 180, got 181"),
            (
                new Coordinates(52.23, double.PositiveInfinity),
                "longitude must be a finite number from -180 to 180, got Infinity"
            ),
        };
        foreach (var (coordinates, message) in refused)
        {
            var error = await Assert.ThrowsAnyAsync<E2EException>(() => device.SetLocationAsync(coordinates));
            Assert.Equal("INVALID_ARGUMENT", error.Code);
            Assert.Equal($"context.setLocation: {message}", error.Message);
        }

        Assert.Empty(h.Fake.Calls.Skip(before));
        await device.SetLocationAsync(new Coordinates(-90, 180));
        var args = Assert.IsType<LocationParams>(h.Fake.LastArgs("setLocation")![0]);
        Assert.Equal(-90.0, args.Latitude);
        Assert.Equal(180.0, args.Longitude);
    }

    [Fact]
    public async Task Redacts_link_labels_and_driver_failures_for_query_fragment_userinfo_and_bare_scheme_credentials()
    {
        var h = NewHarness(new HarnessOptions { LinkBase = "myapp://" });
        await h.OpenHandleAsync();
        var cases = new (string Link, string ExpectedLabel)[]
        {
            ("myapp://reset?token=SECRET#HASH", "myapp://reset"),
            ("/reset?token=SECRET#HASH", "/reset"),
            ("myapp://user:secret@example/test", "myapp://example/test"),
            ("/user:secret@example/test", ""),
        };
        foreach (var (link, expectedLabel) in cases)
        {
            Assert.Equal(expectedLabel, NavigationLabel(link));
            h.Fake.Respond("openApp", () => throw new Exception($"ECONNREFUSED {link}"));
            var error = await Assert.ThrowsAnyAsync<E2EException>(() => Navigate(h, link));
            Assert.Equal("ENGINE_FAILURE", error.Code);
            Assert.Contains("ECONNREFUSED", error.Message, StringComparison.Ordinal);
            Assert.False(Regex.IsMatch(error.Message, "secret|HASH|app\\.url|app\\.command", RegexOptions.IgnoreCase));
            Assert.Null(error.InnerException);
        }
    }

    [Fact]
    public async Task Screen_navigate_opens_a_link_into_the_pinned_app_or_a_named_one_and_the_location_follows_the_app_it_landed_in()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        h.Fake.Respond("snapshot", () => new ScreenFixture { Nodes = ScreenHelpers.SettingsNodes });
        var before = h.Fake.Calls.Count;
        await Navigate(h, "e2e-benchmark://orders/42?token=abc");
        h.Fake.Respond("openApp", () => new ForegroundAppInfo { Name = "Safari", BundleId = "com.apple.mobilesafari" });
        await Navigate(h, "https://example.com/verify", new MobileNavigateOptions { App = "com.apple.mobilesafari" });
        AssertSent(
            h,
            before,
            Opening(ScreenHelpers.SettingsId, relaunch: false, url: "e2e-benchmark://orders/42?token=abc"),
            Opening("com.apple.mobilesafari", relaunch: false, url: "https://example.com/verify")
        );
        var snapshot = await h.Handle.Observe!(null, Harness.Operation());
        Assert.Equal("com.apple.mobilesafari / General", snapshot.Location);
    }

    [Fact]
    public async Task Agent_navigate_joins_paths_on_app_LinkBase_restricts_schemes_and_requires_linkBase_for_paths()
    {
        var withBase = NewHarness(new HarnessOptions { LinkBase = "e2e-benchmark://" });
        await withBase.OpenHandleAsync();
        withBase.Fake.Respond("openApp", () =>
            new ForegroundAppInfo { Name = "Benchmark", BundleId = "dev.e2e.benchmark" }
        );
        var before = withBase.Fake.Calls.Count;
        await withBase.Handle.Navigate!(new EngineNavigateOptions("/orders/42", null), Harness.Operation());
        await withBase.Handle.Navigate!(
            new EngineNavigateOptions(" e2e-benchmark://orders/7 ", null),
            Harness.Operation()
        );
        await withBase.Handle.Navigate!(
            new EngineNavigateOptions("https://example.com/verify", null),
            Harness.Operation()
        );
        AssertSent(
            withBase,
            before,
            Opening(ScreenHelpers.SettingsId, relaunch: false, url: "e2e-benchmark://orders/42"),
            Opening(ScreenHelpers.SettingsId, relaunch: false, url: "e2e-benchmark://orders/7"),
            Opening(ScreenHelpers.SettingsId, relaunch: false, url: "https://example.com/verify")
        );
        var denied = await Assert.ThrowsAnyAsync<E2EException>(() =>
            withBase.Handle.Navigate!(new EngineNavigateOptions("otherapp://pay", null), Harness.Operation())
        );
        Assert.Equal("POLICY_DENIED", denied.Code);
        Assert.Equal(before + 3, withBase.Fake.Calls.Count);

        var noBase = NewHarness();
        await noBase.OpenHandleAsync();
        var noBaseBefore = noBase.Fake.Calls.Count;
        var required = await Assert.ThrowsAnyAsync<E2EException>(() =>
            noBase.Handle.Navigate!(new EngineNavigateOptions("/orders/42", null), Harness.Operation())
        );
        Assert.Equal("APP_URL_REQUIRED", required.Code);
        Assert.Contains("app.linkBase", required.Message, StringComparison.Ordinal);
        var refused = await Assert.ThrowsAnyAsync<E2EException>(() =>
            noBase.Handle.Navigate!(new EngineNavigateOptions("e2e-benchmark://orders/42", null), Harness.Operation())
        );
        Assert.Equal("POLICY_DENIED", refused.Code);
        Assert.Equal(noBaseBefore, noBase.Fake.Calls.Count);
        await noBase.Handle.Navigate!(
            new EngineNavigateOptions("https://example.com/verify", null),
            Harness.Operation()
        );
        var args = AppOpen(noBase.Fake.LastArgs("openApp"));
        Assert.Equal(ScreenHelpers.SettingsId, args.BundleId);
        Assert.Equal("https://example.com/verify", args.Url);
    }

    [Fact]
    public async Task Lets_Android_route_a_link_without_an_app_and_needs_one_on_iOS_where_the_link_names_no_app_to_observe()
    {
        var android = NewHarness(new HarnessOptions { Platform = Platform.Android }, pinned: false);
        await android.OpenHandleAsync();
        android.Fake.Respond("snapshot", () => new ScreenFixture { Nodes = ScreenHelpers.SettingsNodes });
        android.Fake.Respond("openApp", () => new ForegroundAppInfo { BundleId = "" });
        await Navigate(android, "myapp://orders/42");
        var routed = AppOpen(android.Fake.LastArgs("openApp"));
        Assert.Null(routed.BundleId);
        Assert.Equal("myapp://orders/42", routed.Url);
        Assert.False(routed.Relaunch);
        Assert.Empty(routed.Arguments);
        Assert.Equal("General", (await android.Handle.Observe!(null, Harness.Operation())).Location);
        android.Fake.Respond("openApp", () =>
            new ForegroundAppInfo { Name = "https://example.com", BundleId = "com.android.chrome" }
        );
        await Navigate(android, "https://example.com");
        Assert.Equal(
            "com.android.chrome / General",
            (await android.Handle.Observe!(null, Harness.Operation())).Location
        );

        var ios = NewHarness(new HarnessOptions(), pinned: false);
        await ios.OpenHandleAsync();
        foreach (var url in new[] { "https://example.com/verify", "myapp://orders/42" })
        {
            var error = await Assert.ThrowsAnyAsync<E2EException>(() => Navigate(ios, url));
            Assert.Equal("INVALID_ARGUMENT", error.Code);
        }

        Assert.Equal(["openSession"], ios.Fake.Methods());
    }

    [Fact]
    public async Task Refuses_forbidden_schemes_and_malformed_links_to_screen_navigate_and_any_link_to_openApp_before_any_device_command_openApp_still_opens_an_app_by_id()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        var before = h.Fake.Calls.Count;
        foreach (var denied in new[] { "file:///etc/passwd", "intent://scan#Intent;end" })
        {
            var navigation = await Assert.ThrowsAnyAsync<E2EException>(() => Navigate(h, denied));
            Assert.Equal("POLICY_DENIED", navigation.Code);
            var opened = await Assert.ThrowsAnyAsync<E2EException>(() =>
                h.Handle.OpenApp!(new MobileAppOpenOptions { App = denied }, Harness.Operation())
            );
            Assert.Equal("POLICY_DENIED", opened.Code);
        }

        var malformed = await Assert.ThrowsAnyAsync<E2EException>(() => Navigate(h, "https://"));
        Assert.Equal("INVALID_ARGUMENT", malformed.Code);
        var required = await Assert.ThrowsAnyAsync<E2EException>(() => Navigate(h, "orders/42"));
        Assert.Equal("APP_URL_REQUIRED", required.Code);
        var refused = await Assert.ThrowsAnyAsync<E2EException>(() =>
            h.Handle.OpenApp!(
                new MobileAppOpenOptions { App = "myapp://orders/42", Restart = true },
                Harness.Operation()
            )
        );
        Assert.Equal("INVALID_ARGUMENT", refused.Code);
        Assert.Equal(before, h.Fake.Calls.Count);
        await h.Handle.OpenApp!(new MobileAppOpenOptions { App = "com.apple.mobilesafari" }, Harness.Operation());
        AssertSent(h, before, Opening("com.apple.mobilesafari"));
    }

    [Fact]
    public async Task Presets_the_configured_permissions_and_passes_the_launch_arguments_on_every_fresh_launch_of_the_pinned_app_and_on_no_other_open()
    {
        var h = NewHarness(
            new HarnessOptions
            {
                BundleId = "com.example.app",
                LaunchArguments = ["-e2e", "YES"],
                Permissions = PermissionsOf(
                    (Permission.Camera, PermissionState.Grant),
                    (Permission.Location, PermissionState.Deny)
                ),
            }
        );
        h.Fake.Respond("openApp", () => new ForegroundAppInfo { Name = "Example", BundleId = "com.example.app" });
        await h.StartAsync();
        await h.OpenAsync();
        var before = h.Fake.Calls.Count;
        await h.Handle.OpenApp!(new MobileAppOpenOptions { Restart = true }, Harness.Operation());
        await h.Handle.OpenApp!(new MobileAppOpenOptions { Restart = true }, Harness.Operation());
        await h.Handle.Reset!(Harness.Operation());
        await h.Handle.OpenApp!(new MobileAppOpenOptions { App = "com.example.app" }, Harness.Operation());
        await h.Handle.OpenApp!(new MobileAppOpenOptions { App = "com.example.app" }, Harness.Operation());
        await h.Handle.OpenApp!(new MobileAppOpenOptions { App = "com.other", Restart = true }, Harness.Operation());
        await h.Handle.CloseApp!(Harness.Operation());
        await h.Handle.OpenApp!(new MobileAppOpenOptions { Restart = true }, Harness.Operation());
        var fresh = Opening("com.example.app", arguments: ["-e2e", "YES"]);
        AssertSent(
            h,
            before,
            PermissionNode("com.example.app", "camera", "grant"),
            PermissionNode("com.example.app", "location", "deny"),
            fresh,
            PermissionNode("com.example.app", "camera", "grant"),
            PermissionNode("com.example.app", "location", "deny"),
            fresh,
            SentCall("clearAppData", JsonValue.Create("com.example.app")),
            PermissionNode("com.example.app", "all", "reset"),
            PermissionNode("com.example.app", "camera", "grant"),
            PermissionNode("com.example.app", "location", "deny"),
            fresh,
            Opening("com.example.app", relaunch: false),
            Opening("com.other"),
            SentCall("closeApp", JsonValue.Create("com.example.app")),
            PermissionNode("com.example.app", "camera", "grant"),
            PermissionNode("com.example.app", "location", "deny"),
            fresh
        );
    }

    [Fact]
    public async Task Grants_every_permission_before_each_fresh_launch_with_all_in_one_command_on_either_platform_and_for_one_openApp()
    {
        foreach (var platform in new[] { Platform.Ios, Platform.Android })
        {
            var h = NewHarness(
                new HarnessOptions
                {
                    Platform = platform,
                    BundleId = "com.example.app",
                    Permissions = LaunchPermissions.All,
                }
            );
            h.Fake.Respond("openApp", () => new ForegroundAppInfo { Name = "Example", BundleId = "com.example.app" });
            await h.StartAsync();
            await h.OpenAsync();
            var before = h.Fake.Calls.Count;
            await h.Handle.OpenApp!(new MobileAppOpenOptions { Restart = true }, Harness.Operation());
            await h.Handle.Reset!(Harness.Operation());
            await h.Handle.OpenApp!(
                new MobileAppOpenOptions
                {
                    App = "com.other",
                    Restart = true,
                    Permissions = LaunchPermissions.All,
                },
                Harness.Operation()
            );
            var expected = new List<JsonNode>
            {
                PermissionNode("com.example.app", "all", "grant"),
                Opening("com.example.app"),
                SentCall("clearAppData", JsonValue.Create("com.example.app")),
            };
            if (platform == Platform.Ios)
            {
                expected.Add(PermissionNode("com.example.app", "all", "reset"));
            }

            expected.Add(PermissionNode("com.other", "all", "grant"));
            expected.Add(Opening("com.other"));
            AssertSent(h, before, expected.ToArray());
        }
    }

    [Fact]
    public async Task Reports_completed_Android_permission_presets_when_the_locked_device_refuses_to_launch()
    {
        var h = NewHarness(
            new HarnessOptions { Platform = Platform.Android, BundleId = ScreenHelpers.AndroidAppPackage }
        );
        h.Fake.Respond("openApp", () => throw new Refusal(DriverErrorCode.AppNotOpen, "the Android screen is locked"));
        await h.StartAsync();
        var handle = await h.OpenAsync();
        var before = h.Fake.Calls.Count;
        var locked = await Assert.ThrowsAnyAsync<E2EException>(() =>
            handle.OpenApp!(
                new MobileAppOpenOptions { Permissions = PermissionsOf((Permission.Camera, PermissionState.Grant)) },
                Harness.Operation()
            )
        );
        Assert.Equal("INVALID_STATE", locked.Code);
        Assert.Matches(new Regex("screen is locked[\\s\\S]*permission presets ran"), locked.Message);
        AssertSentContains(h, before, PermissionNode(ScreenHelpers.AndroidAppPackage, "camera", "grant"));

        var emptyPreset = await Assert.ThrowsAnyAsync<E2EException>(() =>
            handle.OpenApp!(
                new MobileAppOpenOptions
                {
                    Permissions = LaunchPermissions.Of(new Dictionary<Permission, PermissionState>()),
                },
                Harness.Operation()
            )
        );
        Assert.Equal("INVALID_STATE", emptyPreset.Code);
        Assert.DoesNotContain("permission presets ran", emptyPreset.Message, StringComparison.Ordinal);

        h.Fake.Respond("openApp", () =>
            throw new Refusal(DriverErrorCode.Timeout, "checking the Android screen lock timed out")
        );
        var timedOut = await Assert.ThrowsAnyAsync<E2EException>(() =>
            handle.OpenApp!(
                new MobileAppOpenOptions { Permissions = PermissionsOf((Permission.Camera, PermissionState.Grant)) },
                Harness.Operation()
            )
        );
        Assert.Equal("OPERATION_TIMEOUT", timedOut.Code);
        Assert.Matches(new Regex("screen lock timed out[\\s\\S]*permission presets ran"), timedOut.Message);
    }

    [Fact]
    public async Task Clears_storage_on_an_iOS_simulator_runtime_that_refuses_the_permission_reset()
    {
        var h = NewHarness(new HarnessOptions { BundleId = "com.example.app" });
        await h.StartAsync();
        var handle = await h.OpenAsync();
        h.Fake.Respond("setPermission", () =>
            throw new Refusal(DriverErrorCode.UnsupportedCapability, "cannot reset all permission on this runtime")
        );
        await handle.Reset!(Harness.Operation());
        var args = Assert.IsType<PermissionParams>(h.Fake.LastArgs("setPermission")![0]);
        Assert.Equal(Permission.All, args.Permission);
        Assert.Equal(PermissionState.Reset, args.State);
    }

    [Fact]
    public async Task Launches_fresh_after_a_storage_clear_whose_iOS_permission_reset_failed()
    {
        var h = NewHarness(new HarnessOptions { BundleId = "com.example.app" });
        h.Fake.Respond("openApp", () => new ForegroundAppInfo { Name = "Example", BundleId = "com.example.app" });
        await h.StartAsync();
        var handle = await h.OpenAsync();
        await handle.OpenApp!(null, Harness.Operation());
        h.Fake.Respond("setPermission", () => throw new Exception("simctl privacy failed"));
        var error = await Assert.ThrowsAnyAsync<E2EException>(() => handle.Reset!(Harness.Operation()));
        Assert.Equal("ENGINE_FAILURE", error.Code);
        await handle.OpenApp!(null, Harness.Operation());
        var args = AppOpen(h.Fake.LastArgs("openApp"));
        Assert.Equal("com.example.app", args.BundleId);
        Assert.True(args.Relaunch);
    }

    [Fact]
    public async Task Leaves_the_first_Android_launch_after_a_storage_clear_to_the_test_with_its_own_extras()
    {
        var h = NewHarness(
            new HarnessOptions
            {
                Platform = Platform.Android,
                BundleId = ScreenHelpers.AndroidAppPackage,
                LaunchArgumentValues = new Dictionary<string, LaunchArgumentValue?>
                {
                    ["deviceId"] = (LaunchArgumentValue)"default",
                },
            }
        );
        await h.StartAsync();
        var handle = await h.OpenAsync();
        var before = h.Fake.Calls.Count;
        await handle.Reset!(Harness.Operation());
        AssertSent(h, before, SentCall("clearAppData", JsonValue.Create(ScreenHelpers.AndroidAppPackage)));
        await handle.OpenApp!(
            new MobileAppOpenOptions
            {
                LaunchArgumentValues = new Dictionary<string, LaunchArgumentValue?>
                {
                    ["e2e"] = (LaunchArgumentValue)true,
                    ["deviceId"] = (LaunchArgumentValue)"test-device",
                },
            },
            Harness.Operation()
        );
        var open = Assert.Single(h.Fake.Of("openApp"));
        AssertArgs(
            """{"bundleId":"dev.e2e.examples.maui","relaunch":true,"arguments":["--ez","e2e","true","--es","deviceId","test-device"],"environment":{}}""",
            open
        );
    }

    /// <summary>
    /// Partial: upstream passes the unknown permission name <c>"notification"</c>; a C# <see cref="Permission"/> dictionary cannot
    /// hold a name outside the enum, so an out-of-range value stands in for the unknown key.
    /// </summary>
    [Fact]
    public async Task Partial_Launches_any_app_with_per_call_launch_arguments_and_permissions_and_refuses_unknown_permissions_before_any_device_command()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        var before = h.Fake.Calls.Count;
        await h.Handle.OpenApp!(
            new MobileAppOpenOptions
            {
                App = "com.other",
                Restart = true,
                LaunchArguments = ["--reset-onboarding"],
                Permissions = PermissionsOf((Permission.Photos, PermissionState.Reset)),
            },
            Harness.Operation()
        );
        await h.Handle.OpenApp!(
            new MobileAppOpenOptions
            {
                App = "com.other",
                Restart = true,
                LaunchArgumentValues = new Dictionary<string, LaunchArgumentValue?>
                {
                    ["AppleLocale"] = (LaunchArgumentValue)"fr_FR",
                    ["resetOnboarding"] = (LaunchArgumentValue)true,
                },
            },
            Harness.Operation()
        );
        await h.Handle.OpenApp!(
            new MobileAppOpenOptions
            {
                App = "com.other",
                Restart = true,
                LaunchArguments = [],
                Permissions = LaunchPermissions.Of(new Dictionary<Permission, PermissionState>()),
            },
            Harness.Operation()
        );
        AssertSent(
            h,
            before,
            PermissionNode("com.other", "photos", "reset"),
            Opening("com.other", arguments: ["--reset-onboarding"]),
            Opening("com.other", arguments: ["-AppleLocale", "fr_FR", "-resetOnboarding", "YES"]),
            Opening("com.other")
        );
        var afterValid = h.Fake.Calls.Count;
        var refused = await Assert.ThrowsAnyAsync<E2EException>(() =>
            h.Handle.OpenApp!(
                new MobileAppOpenOptions
                {
                    App = "com.other",
                    Restart = true,
                    Permissions = PermissionsOf(((Permission)999, PermissionState.Grant)),
                },
                Harness.Operation()
            )
        );
        Assert.Equal("INVALID_ARGUMENT", refused.Code);
        Assert.Contains("app.open({ permissions }) has unknown key \"999\"", refused.Message, StringComparison.Ordinal);
        Assert.Equal(afterValid, h.Fake.Calls.Count);
    }

    /// <summary>
    /// Partial: upstream passes the unknown names <c>"camra"</c>, <c>"allow"</c>, and <c>undefined</c> (<c>as never</c>);
    /// C# <see cref="Permission"/> and <see cref="PermissionState"/> enums hold no such text or undefined, so out-of-range
    /// values stand in for them.
    /// </summary>
    [Fact]
    public async Task Partial_Refuses_a_setPermission_name_or_state_it_does_not_know_before_any_device_command_and_still_sends_a_valid_one()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        var device = ContextFor(h);
        var before = h.Fake.Calls.Count;
        var unknownName = await Assert.ThrowsAnyAsync<E2EException>(() =>
            device.SetPermissionAsync((Permission)999, PermissionState.Grant)
        );
        Assert.Equal("INVALID_ARGUMENT", unknownName.Code);
        Assert.Contains("context.setPermission has unknown key \"999\"", unknownName.Message, StringComparison.Ordinal);
        var invalidState = await Assert.ThrowsAnyAsync<E2EException>(() =>
            device.SetPermissionAsync(Permission.Camera, (PermissionState)99)
        );
        Assert.Equal("INVALID_ARGUMENT", invalidState.Code);
        Assert.Equal("context.setPermission.camera must be one of grant, deny, reset, got 99", invalidState.Message);
        var numberName = await Assert.ThrowsAnyAsync<E2EException>(() =>
            device.SetPermissionAsync((Permission)42, PermissionState.Grant)
        );
        Assert.Equal("INVALID_ARGUMENT", numberName.Code);
        Assert.Contains("context.setPermission has unknown key \"42\"", numberName.Message, StringComparison.Ordinal);
        Assert.Equal(before, h.Fake.Calls.Count);
        await device.SetPermissionAsync(Permission.Camera, PermissionState.Deny);
        Assert.Equal(["foregroundApp", "setPermission", "foregroundApp"], h.Fake.Steps(before));
    }

    [Fact]
    public async Task Switches_Wi_Fi_and_airplane_mode_on_Android_and_on_iOS_where_the_simulator_shares_the_network_refuses_going_offline_and_restores_with_no_device_command()
    {
        var ios = NewHarness();
        await ios.OpenHandleAsync();
        var before = ios.Fake.Calls.Count;
        var device = ContextFor(ios);
        var offline = await Assert.ThrowsAnyAsync<E2EException>(() => device.SetNetworkAsync(NetworkState.Offline));
        Assert.Equal("UNSUPPORTED_CAPABILITY", offline.Code);
        Assert.Contains("shares the Mac's network", offline.Message, StringComparison.Ordinal);
        var airplane = await Assert.ThrowsAnyAsync<E2EException>(() => device.SetAirplaneModeAsync(true));
        Assert.Equal("UNSUPPORTED_CAPABILITY", airplane.Code);
        Assert.Contains("shares the Mac's network", airplane.Message, StringComparison.Ordinal);
        await device.SetNetworkAsync(NetworkState.Online);
        await device.SetAirplaneModeAsync(false);
        Assert.Equal(before, ios.Fake.Calls.Count);

        var android = NewHarness(new HarnessOptions { Platform = Platform.Android, BundleId = "com.example.app" });
        await android.OpenHandleAsync();
        var count = android.Fake.Calls.Count;
        var radios = ContextFor(android);
        await radios.SetNetworkAsync(NetworkState.Offline);
        await radios.SetNetworkAsync(NetworkState.Online);
        await radios.SetAirplaneModeAsync(true);
        await radios.SetAirplaneModeAsync(false);
        AssertSent(
            android,
            count,
            SentCall("setWifi", JsonValue.Create(false)),
            SentCall("setWifi", JsonValue.Create(true)),
            SentCall("setAirplaneMode", JsonValue.Create(true)),
            SentCall("setAirplaneMode", JsonValue.Create(false))
        );
    }

    [Fact]
    public async Task Resets_the_simulator_keychain_on_iOS_and_refuses_on_Android_before_any_device_command()
    {
        var ios = NewHarness();
        await ios.OpenHandleAsync();
        var before = ios.Fake.Calls.Count;
        await ContextFor(ios).ClearKeychainAsync();
        AssertSent(ios, before, SentCall("clearKeychain"));

        var android = NewHarness(new HarnessOptions { Platform = Platform.Android, BundleId = "com.example.app" });
        await android.OpenHandleAsync();
        var count = android.Fake.Calls.Count;
        var error = await Assert.ThrowsAnyAsync<E2EException>(() => ContextFor(android).ClearKeychainAsync());
        Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
        Assert.Equal(count, android.Fake.Calls.Count);
    }

    [Fact]
    public async Task Measures_toBeInViewport_against_the_unfolded_screen_after_fold()
    {
        var h = NewHarness(new HarnessOptions { Platform = Platform.Android, BundleId = "com.example.app" });
        h.Fake.Respond("snapshot", () => ScreenHelpers.SettingsSnapshot with { Viewport = new ViewportSize(412, 915) });
        await h.OpenHandleAsync();
        await h.Handle.Observe!(null, Harness.Operation());
        await ContextFor(h).FoldAsync(FoldPose.Open);
        var inner = new Node("button")
        {
            Depth = 1,
            Label = "Inner pane",
            Rect = new Rect(600, 100, 120, 40),
        };
        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                Nodes = [.. ScreenHelpers.SettingsNodes, inner],
                Viewport = new ViewportSize(841, 701),
            }
        );
        var nodes = await h.Handle.Locate!(
            new LocatorExpression
            {
                Kind = "text",
                Value = TextMatch.FromString("Inner pane"),
                Exact = true,
            },
            Harness.Operation()
        );
        var node = Assert.Single(nodes);
        Assert.Equal(
            new ViewportIntersection(true),
            await h.Handle.MeasureViewportIntersection!(node.Ref, Harness.Operation())
        );
    }

    [Fact]
    public async Task Fails_an_open_a_clear_state_and_a_permission_change_of_an_app_the_device_does_not_have_as_a_setup_error_in_e2e_words()
    {
        const string Hint = "List the apps for the exact bundle id or package name, or install the app, then retry.";
        var h = NewHarness();
        await h.OpenHandleAsync();
        var device = ContextFor(h);

        object? Missing() =>
            throw new Refusal(DriverErrorCode.AppNotInstalled, "no app with that id is installed", hint: Hint);

        h.Fake.Respond("openApp", () => Missing());
        var restart = await Assert.ThrowsAnyAsync<ConfigurationException>(() =>
            h.Handle.OpenApp!(new MobileAppOpenOptions { Restart = true }, Harness.Operation())
        );
        Assert.Equal("TEST_SETUP_FAILED", restart.Code);
        Assert.StartsWith(
            $"open {ScreenHelpers.SettingsId} failed: {ScreenHelpers.SettingsId} is not installed on the device ",
            restart.Message,
            StringComparison.Ordinal
        );
        Assert.Contains("app.install(path)", restart.Message, StringComparison.Ordinal);
        Assert.Contains(
            "set the engine's app.appPath and call app.install()",
            restart.Message,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(Hint, restart.Message, StringComparison.Ordinal);

        var again = await Assert.ThrowsAnyAsync<ConfigurationException>(() =>
            h.Handle.OpenApp!(
                new MobileAppOpenOptions { App = ScreenHelpers.SettingsId, Restart = true },
                Harness.Operation()
            )
        );
        Assert.Equal("TEST_SETUP_FAILED", again.Code);
        Assert.StartsWith(
            $"open {ScreenHelpers.SettingsId} failed: {ScreenHelpers.SettingsId} is not installed on the device ",
            again.Message,
            StringComparison.Ordinal
        );

        var link = await Assert.ThrowsAnyAsync<ConfigurationException>(() =>
            Navigate(h, "https://example.com/verify", new MobileNavigateOptions { App = "Other" })
        );
        Assert.Equal("TEST_SETUP_FAILED", link.Code);
        Assert.Contains("Other is not installed", link.Message, StringComparison.Ordinal);

        h.Fake.Respond("setPermission", () => Missing());
        h.Fake.Respond("clearAppData", () => Missing());
        var permission = await Assert.ThrowsAnyAsync<ConfigurationException>(() =>
            device.SetPermissionAsync(Permission.Camera, PermissionState.Grant)
        );
        Assert.Equal("TEST_SETUP_FAILED", permission.Code);
        Assert.StartsWith(
            $"permission camera grant for {ScreenHelpers.SettingsId} failed: {ScreenHelpers.SettingsId} is not installed on the device ",
            permission.Message,
            StringComparison.Ordinal
        );
        var clear = await Assert.ThrowsAnyAsync<ConfigurationException>(() => h.Handle.Reset!(Harness.Operation()));
        Assert.Equal("TEST_SETUP_FAILED", clear.Code);
        Assert.StartsWith(
            $"clear app state of {ScreenHelpers.SettingsId} failed: {ScreenHelpers.SettingsId} is not installed on the device ",
            clear.Message,
            StringComparison.Ordinal
        );

        h.Fake.Respond("openApp", () =>
            throw new Refusal(
                DriverErrorCode.EngineFailure,
                "Simulator device failed to launch com.example.missing.",
                hint: "The app bundle is not installed on this simulator. Run install before open."
            )
        );
        var engine = await Assert.ThrowsAnyAsync<E2EException>(() =>
            h.Handle.OpenApp!(new MobileAppOpenOptions { App = "com.example.missing" }, Harness.Operation())
        );
        Assert.Equal("ENGINE_FAILURE", engine.Code);
        Assert.Contains("Run install before open.", engine.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Labels_app_uninstall_and_screen_navigate_steps_without_the_link_query_and_setClipboard_by_length_so_a_token_never_enters_the_report()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        var recorder = new RecordingOnlyFactory();
        var extension = h.Handle.Extend!(recorder, EngineHelpers.UnreadScreen());
        Assert.IsType<MobileApp>(extension.App);
        Assert.IsType<Device>(extension.Context);
        Assert.Equal(
            "<link>",
            recorder.LabelOf("app.uninstall", "https://user:pw@app.example.com/magic?token=s3cret#frag")
        );
        Assert.Equal("com.apple.Preferences", recorder.LabelOf("app.uninstall", "com.apple.Preferences"));
        Assert.Equal("myapp://orders/42", NavigationLabel("myapp://orders/42?ref=mail"));
        Assert.Equal(
            "https://app.example.com/magic",
            NavigationLabel("https://user:pw@app.example.com/magic?token=s3cret#frag")
        );
        await ((Device)extension.Context!).SetClipboardAsync("482913");
        Assert.Equal("6 chars", recorder.LabelOf("context.setClipboard", "482913"));
    }

    private sealed record DeviceCommand(string Method, string? ArgsJson, object? Answer, Func<Task<object?>> Run);

    // END_MARKER
}
