// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E;
using E2E.Engine;
using E2E.MobileExperimental;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.Helpers.ScreenHelpers;

namespace E2E.MobileExperimental.Tests.EngineLifecycle;

/// <summary>
/// Upstream's <c>describe('lifecycle')</c> of <c>packages/mobile-experimental/tests/unit/engine-lifecycle.test.ts</c>.
/// </summary>
public sealed class LifecycleTests : HarnessTestBase
{
    private const string IPhoneId = FakeDriver.IPhoneId;

    private static string IosSession(int slot = 0) => $"e2e-run_1-{Harness.IosTarget}-{slot}";

    private static Refusal NotOpen() => new(DriverErrorCode.AppNotOpen, "app 'com.apple.Preferences' is not running");

    private static DeviceInfo Device(string name, string? id = null, bool booted = true) =>
        FakeDriver.DeviceInfoOf(Platform.Ios, id: id ?? name, name: name, booted: booted);

    private static EngineOpenOptions LaunchOptions(object? overrides = null, CancellationToken signal = default) =>
        new()
        {
            AttemptId = Guid.NewGuid().ToString("N"),
            Overrides = overrides,
            Signal = signal,
            OnEvent = _ => { },
        };

    private static async Task<EngineSessionHandle> LaunchOn(
        Harness h,
        object? overrides = null,
        CancellationToken signal = default
    ) => await h.Worker.Open(LaunchOptions(overrides, signal));

    private static async Task<EngineSessionHandle> OpenHandleAsync(Harness h)
    {
        await h.StartAsync();
        var handle = await h.OpenAsync();
        if (h.Runtime.App.BundleId is not null || h.Runtime.App.AppPath is not null)
        {
            await handle.OpenApp!(null, Harness.Operation());
        }

        return handle;
    }

    private static async Task<EngineSessionHandle> OpenHandleAsync(Harness h, MobileResource resource)
    {
        await h.StartAsync(resource);
        var handle = await h.OpenAsync();
        if (h.Runtime.App.BundleId is not null || h.Runtime.App.AppPath is not null)
        {
            await handle.OpenApp!(null, Harness.Operation());
        }

        return handle;
    }

    private static async Task<EngineSessionHandle> OpenHandleUnpreparedAsync(Harness h)
    {
        await h.StartUnpreparedAsync();
        var handle = await h.OpenAsync();
        if (h.Runtime.App.BundleId is not null || h.Runtime.App.AppPath is not null)
        {
            await handle.OpenApp!(null, Harness.Operation());
        }

        return handle;
    }

    private static async Task<E2EException> Rejects(Task task, string code, string? messageContains = null)
    {
        var error = await Assert.ThrowsAnyAsync<E2EException>(() => task);
        Assert.Equal(code, error.Code);
        if (messageContains is not null)
        {
            Assert.Contains(messageContains, error.Message, StringComparison.Ordinal);
        }

        return error;
    }

    private static void AssertOpenSession(object?[]? args, Platform platform, string deviceId)
    {
        Assert.NotNull(args);
        var config = Assert.IsType<DeviceSessionConfig>(args![0]);
        Assert.Equal(platform, config.Platform);
        Assert.Equal(deviceId, config.DeviceId);
    }

    private static void AssertOpenApp(
        object?[]? args,
        string bundleId,
        bool relaunch = true,
        string[]? arguments = null,
        string? url = null
    )
    {
        Assert.NotNull(args);
        var open = Assert.IsType<AppOpenParams>(args![0]);
        Assert.Equal(bundleId, open.BundleId);
        Assert.Equal(relaunch, open.Relaunch);
        Assert.Equal(arguments ?? [], open.Arguments);
        Assert.Equal(url, open.Url);
        Assert.Empty(open.Environment);
    }

    private static void AssertInstallApp(object?[]? args, string path, bool reinstall, string? bundleId)
    {
        Assert.NotNull(args);
        var install = Assert.IsType<AppInstallParams>(args![0]);
        Assert.Equal(path, install.Path);
        Assert.Equal(reinstall, install.Reinstall);
        Assert.Equal(bundleId, install.BundleId);
    }

    private static void AssertSetPermission(
        object?[]? args,
        string bundleId,
        Permission permission,
        PermissionState state
    )
    {
        Assert.NotNull(args);
        var permissionArgs = Assert.IsType<PermissionParams>(args![0]);
        Assert.Equal(bundleId, permissionArgs.BundleId);
        Assert.Equal(permission, permissionArgs.Permission);
        Assert.Equal(state, permissionArgs.State);
    }

    private static void AssertSwipe(
        object?[]? args,
        double fromX,
        double fromY,
        double toX,
        double toY,
        uint durationMs
    )
    {
        Assert.NotNull(args);
        var swipe = Assert.IsType<SwipeParams>(args![0]);
        Assert.Equal(fromX, swipe.From.X, 6);
        Assert.Equal(fromY, swipe.From.Y, 6);
        Assert.Equal(toX, swipe.To.X, 6);
        Assert.Equal(toY, swipe.To.Y, 6);
        Assert.Equal(durationMs, swipe.DurationMs);
    }

    private static async Task WaitForAsync(Func<bool> condition, int timeoutMs = 5_000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline)
            {
                throw new TimeoutException("condition was not met in time");
            }

            await Task.Delay(5);
        }
    }

    /// <summary>
    /// .NET-only: advances a manual <see cref="TestClock"/> in small steps so timers a continuation creates during the window fire
    /// as they come due, as vitest's <c>advanceTimersByTimeAsync</c> does.
    /// </summary>
    private static async Task AdvanceAsync(TestClock clock, int ms)
    {
        var step = ms <= 1_000 ? 10 : 25;
        for (var left = ms; left > 0; left -= step)
        {
            clock.Advance(Math.Min(step, left));
            await Task.Yield();
            await Task.Delay(1);
        }
    }

    private static string[] CloseDevices(Harness h) =>
        [.. h.Fake.Calls.Where(call => call.Method == "close").Select(call => call.Device ?? string.Empty)];

    private static CancellationTokenSource CancelAfter(TestClock clock, int ms)
    {
        var source = new CancellationTokenSource();
        clock.CreateTimer(_ => source.Cancel(), null, TimeSpan.FromMilliseconds(ms), Timeout.InfiniteTimeSpan);
        return source;
    }

    [Fact]
    public async Task Opens_the_device_once_per_worker_under_the_session_it_was_handed_launches_the_app_only_when_asked_and_closes_on_dispose()
    {
        var h = NewHarness();
        await OpenHandleAsync(h);
        Assert.Equal(new BoundDevice(IosSession(), IPhoneId, "iPhone 17"), h.Surface.BoundDevice);
        Assert.Equal(["openSession", "openApp", "snapshot"], h.Fake.Methods());
        AssertOpenSession(h.Fake.LastArgs("openSession"), Platform.Ios, IPhoneId);
        AssertOpenApp(h.Fake.LastArgs("openApp"), SettingsId);

        await h.Handle.Dispose!(Harness.Cleanup());
        await h.Handle.Dispose!(Harness.Cleanup());
        await h.OpenAsync();
        Assert.Single(h.Fake.Of("openApp"));

        await h.Worker.Dispose(Harness.Cleanup());
        Assert.Equal("close", h.Fake.Methods()[^1]);
        await h.Worker.Dispose(Harness.Cleanup());
        Assert.Single(h.Fake.Of("close"));

        await h.StartAsync(new MobileResource(new SlotBinding("B", "B"), "e2e-second"));
        Assert.Equal("e2e-second", h.Surface.BoundDevice.Session);
        Assert.Equal("B", h.Surface.BoundDevice.DeviceId);
    }

    [Fact]
    public async Task App_open_starts_the_pinned_app_fresh_once_brings_it_forward_after_relaunches_on_restart_and_starts_fresh_again_after_close()
    {
        var h = NewHarness(new HarnessOptions { BundleId = "Settings" });
        await h.StartAsync();
        var handle = await h.OpenAsync();
        int Opens() => h.Fake.Of("openApp").Count;
        await Rejects(handle.Keyboard!.Press!(new EnginePressOptions("Enter"), Harness.Operation()), "INVALID_STATE");
        await handle.OpenApp!(null, Harness.Operation());
        AssertOpenApp(h.Fake.LastArgs("openApp"), SettingsId);
        await handle.OpenApp!(null, Harness.Operation());
        Assert.Equal(2, Opens());
        AssertOpenApp(h.Fake.LastArgs("openApp"), SettingsId, relaunch: false);
        await Rejects(
            handle.OpenApp!(new MobileAppOpenOptions { LaunchArguments = ["-flag"] }, Harness.Operation()),
            "INVALID_ARGUMENT",
            "the app is already running; pass { restart: true } or call app.close() first"
        );
        Assert.Equal(2, Opens());
        await handle.OpenApp!(
            new MobileAppOpenOptions { Restart = true, LaunchArguments = ["-flag"] },
            Harness.Operation()
        );
        AssertOpenApp(h.Fake.LastArgs("openApp"), SettingsId, relaunch: true, arguments: ["-flag"]);
        await handle.CloseApp!(Harness.Operation());
        Assert.Equal(SettingsId, h.Fake.LastArgs("closeApp")![0]);
        await Rejects(handle.Observe!(null, Harness.Operation()), "INVALID_STATE");
        await handle.OpenApp!(new MobileAppOpenOptions { LaunchArguments = ["-flag"] }, Harness.Operation());
        AssertOpenApp(h.Fake.LastArgs("openApp"), SettingsId, relaunch: true, arguments: ["-flag"]);
        await handle.OpenApp!(new MobileAppOpenOptions { App = SettingsId }, Harness.Operation());
        AssertOpenApp(h.Fake.LastArgs("openApp"), SettingsId, relaunch: false);
        await handle.CloseApp!(Harness.Operation());
        Assert.Equal([SettingsId, SettingsId], h.Fake.Of("closeApp").Select(args => (string)args[0]!));
        await Rejects(handle.OpenApp!(new MobileAppOpenOptions { App = "" }, Harness.Operation()), "INVALID_ARGUMENT");
        await handle.Dispose!(Harness.Cleanup());

        var unpinned = NewHarness(new HarnessOptions(), pinned: false);
        await unpinned.StartAsync();
        var bare = await unpinned.OpenAsync();
        await Rejects(bare.OpenApp!(null, Harness.Operation()), "UNSUPPORTED_CAPABILITY");
        Assert.DoesNotContain("openApp", unpinned.Fake.Methods());
    }

    [Fact]
    public async Task Opens_another_app_for_one_call_and_guards_launch_options_per_app()
    {
        var h = NewHarness();
        await h.StartAsync();
        var handle = await h.OpenAsync();
        const string app = "com.example.other";
        await handle.OpenApp!(null, Harness.Operation());
        await handle.OpenApp!(new MobileAppOpenOptions { App = app }, Harness.Operation());
        AssertOpenApp(h.Fake.LastArgs("openApp"), app, relaunch: true);
        await Rejects(
            handle.OpenApp!(
                new MobileAppOpenOptions { App = app, Permissions = LaunchPermissions.All },
                Harness.Operation()
            ),
            "INVALID_ARGUMENT"
        );
        await Rejects(
            handle.OpenApp!(new MobileAppOpenOptions { App = app, LaunchArguments = ["-flag"] }, Harness.Operation()),
            "INVALID_ARGUMENT"
        );
        await handle.OpenApp!(
            new MobileAppOpenOptions
            {
                App = app,
                Restart = true,
                Permissions = LaunchPermissions.All,
                LaunchArguments = ["-flag"],
            },
            Harness.Operation()
        );
        AssertSetPermission(h.Fake.LastArgs("setPermission"), app, Permission.All, PermissionState.Grant);
        AssertOpenApp(h.Fake.LastArgs("openApp"), app, relaunch: true, arguments: ["-flag"]);
        await handle.CloseApp!(Harness.Operation());
        Assert.Equal(SettingsId, h.Fake.LastArgs("closeApp")![0]);
        await handle.OpenApp!(null, Harness.Operation());
        AssertOpenApp(h.Fake.LastArgs("openApp"), SettingsId, relaunch: true);
        await handle.OpenApp!(new MobileAppOpenOptions { App = app }, Harness.Operation());
        await handle.Reset!(Harness.Operation());
        var tail = h.Fake.Sent().TakeLast(2).ToList();
        Assert.Equal(2, tail.Count);
        Assert.True(
            JsonNode.DeepEquals(JsonNode.Parse("""["clearAppData","com.apple.Preferences"]"""), tail[0]),
            tail[0].ToJsonString()
        );
        Assert.True(
            JsonNode.DeepEquals(
                JsonNode.Parse(
                    """["setPermission",{"bundleId":"com.apple.Preferences","permission":"all","state":"reset"}]"""
                ),
                tail[1]
            ),
            tail[1].ToJsonString()
        );
        await handle.Dispose!(Harness.Cleanup());
    }

    [Fact]
    public async Task Leaves_the_app_closed_after_a_storage_clear_so_app_open_launches_it_fresh_again()
    {
        var h = NewHarness();
        await h.StartAsync();
        var handle = await h.OpenAsync();
        await handle.OpenApp!(null, Harness.Operation());
        await handle.Reset!(Harness.Operation());
        Assert.Equal(SettingsId, h.Fake.LastArgs("clearAppData")![0]);
        await Rejects(handle.Observe!(null, Harness.Operation()), "INVALID_STATE");
        Assert.Single(h.Fake.Of("openApp"));
        await handle.OpenApp!(null, Harness.Operation());
        AssertOpenApp(h.Fake.LastArgs("openApp"), SettingsId);
    }

    [Fact]
    public async Task Screen_navigate_starts_a_closed_pinned_app_with_its_first_link_then_delivers_links_to_it_as_it_runs()
    {
        var h = NewHarness(
            new HarnessOptions
            {
                Permissions = LaunchPermissions.Of(
                    new Dictionary<Permission, PermissionState> { [Permission.Camera] = PermissionState.Grant }
                ),
            }
        );
        await h.StartAsync();
        var handle = await h.OpenAsync();
        Task Navigate(string url, object? options = null) =>
            handle.Navigate!(new EngineNavigateOptions(url, options), Harness.TestCall());
        await Navigate("myapp://orders/42");
        AssertSetPermission(h.Fake.LastArgs("setPermission"), SettingsId, Permission.Camera, PermissionState.Grant);
        Assert.Contains("setPermission", h.Fake.Methods());
        var opens = h.Fake.Of("openApp");
        var first = Assert.Single(opens);
        AssertOpenApp(first, SettingsId, relaunch: true, url: "myapp://orders/42");
        Assert.DoesNotContain("snapshot", h.Fake.Methods());
        await Navigate("https://example.com/verify");
        var later = h.Fake.Of("openApp");
        var second = Assert.Single(later.Skip(1));
        AssertOpenApp(second, SettingsId, relaunch: false, url: "https://example.com/verify");
        foreach (
            var refused in new[]
            {
                "file:///etc/passwd",
                "intent://scan#Intent;end",
                "content://contacts/people/1",
                "javascript:alert(1)",
            }
        )
        {
            await Rejects(Navigate(refused), "POLICY_DENIED");
        }

        await Rejects(Navigate("/orders/42"), "APP_URL_REQUIRED");
        await Rejects(Navigate("myapp://x", new { Bogus = true }), "INVALID_ARGUMENT");
    }

    [Fact]
    public async Task Screen_navigate_starts_an_app_that_has_launch_arguments_before_it_sends_the_first_link()
    {
        var h = NewHarness(new HarnessOptions { LaunchArguments = ["--fresh"] });
        await h.StartAsync();
        var handle = await h.OpenAsync();
        Task Navigate(string url, object? options = null) =>
            handle.Navigate!(new EngineNavigateOptions(url, options), Harness.TestCall());
        await Navigate("myapp://orders/42");
        var opens = h.Fake.Of("openApp");
        Assert.Equal(2, opens.Count);
        AssertOpenApp(opens[0], SettingsId, relaunch: true, arguments: ["--fresh"]);
        AssertOpenApp(opens[1], SettingsId, relaunch: false, url: "myapp://orders/42");
    }

    [Fact]
    public async Task Never_lets_a_stale_handle_disposed_again_close_the_handle_that_replaced_it_on_the_workers_device()
    {
        var h = NewHarness();
        var first = await OpenHandleAsync(h);
        await first.Dispose!(Harness.Cleanup());
        var second = await h.OpenAsync();
        var primary = Handle.SurfaceOf(second)!;
        await first.Dispose!(Harness.Cleanup());
        Assert.Contains(primary, h.Runtime.Open);
        Assert.Null(Handle.SurfaceOf(first));
        await Rejects(first.Observe!(null, Harness.TestCall()), "INVALID_STATE", "this mobile handle was disposed");
        await second.Dispose!(Harness.Cleanup());
        Assert.DoesNotContain(primary, h.Runtime.Open);
    }

    [Fact]
    public async Task Honours_an_explicit_session_and_device_and_does_not_open_anything_without_a_pinned_app()
    {
        var h = NewHarness(new HarnessOptions { Session = "qa-run", Device = ["iPhone 16e"] }, pinned: false);
        h.Fake.List("iPhone 17", "iPhone 16e");
        var prepared = await h.PrepareAsync();
        var preparedCount = h.Fake.Calls.Count;
        await OpenHandleAsync(h, prepared.Resources![0]);
        Assert.Equal(
            new BoundDevice($"qa-run-run_1-{Harness.IosTarget}-0", "iPhone 16e", "iPhone 16e"),
            h.Surface.BoundDevice
        );
        Assert.Equal(["openSession"], h.Fake.Methods(preparedCount));
    }

    [Fact]
    public async Task Starts_each_worker_on_the_device_prepare_bound_it_in_this_process_or_another_under_its_slots_session()
    {
        var pool = new[] { "iPhone 17", "iPhone 17 Pro" };
        var h = NewHarness(new HarnessOptions { Device = pool, Session = "qa" });
        h.Fake.List("iPhone 17", "iPhone 17 Pro");
        var prepared = await h.PrepareAsync(demand: 2);
        Assert.Equal(
            [$"qa-run_1-{Harness.IosTarget}-0", $"qa-run_1-{Harness.IosTarget}-1"],
            prepared.Resources!.Select(resource => resource.Session)
        );

        var second = NewHarness(new HarnessOptions { Device = pool, Session = "qa" });
        await second.StartAsync(prepared.Resources![1]);
        var openSessions = second.Fake.Of("openSession");
        Assert.Single(openSessions);
        AssertOpenSession(openSessions[0], Platform.Ios, "iPhone 17 Pro");
        Assert.Equal($"qa-run_1-{Harness.IosTarget}-1", second.Surface.BoundDevice.Session);
    }

    [Fact]
    public async Task Partial_Reports_extra_context_cleanup_failures_after_disposing_every_device()
    {
        var target = NewHarness(new HarnessOptions { Device = ["iPhone 17", "iPhone 17 Pro", "iPhone 16"] });
        target.Fake.List("iPhone 17", "iPhone 17 Pro", "iPhone 16");
        await OpenHandleAsync(target);
        var second = await LaunchOn(target);
        var third = await LaunchOn(target);
        var finish = new Deferred();
        target.Fake.RespondAsync("setLocale", async args =>
        {
            var locale = args.Arg<string>(0);
            if (locale == "en-US")
            {
                if (args.Device == "iPhone 17")
                {
                    throw new Refusal(DriverErrorCode.EngineFailure, "scrub failed");
                }

                if (args.Device == "iPhone 17 Pro")
                {
                    await finish.Promise;
                    return new LocaleChange { Previous = null };
                }
            }

            return new LocaleChange { Previous = "en-US" };
        });
        await EngineHelpers.ContextOn(second).SetLocaleAsync("fr-FR");
        await EngineHelpers.ContextOn(third).SetLocaleAsync("fr-FR");
        var disposal = target.Worker.Dispose(Harness.Cleanup());
        await Task.Delay(20);
        Assert.False(disposal.IsCompleted);
        finish.Resolve();
        var error = await Assert.ThrowsAnyAsync<E2EException>(() => disposal);
        Assert.Contains("scrub failed", error.Message, StringComparison.Ordinal);
        Assert.Single(target.Fake.Calls, call => call.Method == "close" && call.Device == IPhoneId);
        Assert.Empty(target.Runtime.Open);
    }

    [Fact]
    public async Task Opens_a_second_handle_on_another_free_device_of_the_pool_and_refuses_one_when_none_is_free()
    {
        var h = NewHarness(new HarnessOptions { Device = ["iPhone 17", "iPhone 17 Pro"] });
        h.Fake.List(Device("iPhone 17", IPhoneId), "iPhone 17 Pro");
        await OpenHandleAsync(h);
        var second = await LaunchOn(h);
        var bound = Handle.SurfaceOf(second)!.BoundDevice;
        Assert.Matches($@"^e2e-run_1-{Regex.Escape(Harness.IosTarget)}-0-ctx-[0-9a-f]{{8}}\z", bound.Session);
        Assert.Equal("iPhone 17 Pro", bound.DeviceId);
        Assert.Equal("iPhone 17 Pro", bound.DeviceName);
        await second.Dispose!(Harness.Cleanup());
        Assert.Equal(["iPhone 17 Pro"], h.Fake.Calls.Where(call => call.Method == "close").Select(call => call.Device));
        await (await LaunchOn(h)).Dispose!(Harness.Cleanup());

        var single = NewHarness(new HarnessOptions { Device = ["iPhone 17"] });
        await OpenHandleAsync(single);
        await Rejects(LaunchOn(single), "UNSUPPORTED_CAPABILITY", "another context needs another ios device");
    }

    [Fact]
    public async Task Gives_a_context_the_device_that_another_one_is_still_letting_go_of()
    {
        var h = NewHarness(new HarnessOptions { Device = ["A", "B"] });
        h.Fake.List("A", "B");
        await OpenHandleAsync(h, new MobileResource(new SlotBinding("A", "A"), "e2e-run-1-0"));
        var second = await LaunchOn(h);
        var finish = new Deferred<object?>();
        h.Fake.RespondAsync("close", () => finish.Promise);
        var leaving = second.Dispose!(Harness.Cleanup());
        await WaitForAsync(() => h.Fake.Of("close").Count == 1);
        var third = LaunchOn(h, new MobileLaunchOptions { Device = "B" });
        Assert.Contains("B", h.Fake.Reserved);
        finish.Resolve(null);
        Assert.Equal("B", Handle.SurfaceOf(await third)!.BoundDevice.DeviceId);
        await leaving;

        var first = h.Handle.Dispose!(Harness.Cleanup());
        Assert.Equal("A", Handle.SurfaceOf(await h.OpenAsync())!.BoundDevice.DeviceId);
        await first;
        await h.Worker.Dispose(Harness.Cleanup());
        Assert.Empty(h.Fake.Reserved);
    }

    [Fact]
    public async Task Gives_two_waiting_contexts_the_devices_of_one_that_closes_and_one_that_starts_to_meanwhile()
    {
        var h = NewHarness(new HarnessOptions { Device = ["A", "B", "C"] });
        h.Fake.List("A", "B", "C");
        await OpenHandleAsync(h, new MobileResource(new SlotBinding("A", "A"), "e2e-run-1-0"));
        var second = await LaunchOn(h);
        var third = await LaunchOn(h);
        var closes = new Dictionary<string, Deferred<object?>>
        {
            ["B"] = new Deferred<object?>(),
            ["C"] = new Deferred<object?>(),
        };
        h.Fake.RespondAsync("close", args => closes[args.Device].Promise);
        var listedDevices = new DeviceList { Devices = [Device("A"), Device("B"), Device("C")], Warnings = [] };
        var releaseSecondList = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var listCalls = 0;
        h.Fake.RespondAsync("listDevices", _ =>
            Interlocked.Increment(ref listCalls) == 1
                ? Task.FromResult<object?>(listedDevices)
                : releaseSecondList.Task.ContinueWith(_ => (object?)listedDevices, TaskScheduler.Default)
        );
        h.Fake.Respond("openSession", args =>
        {
            _ = args;
            releaseSecondList.TrySetResult();
            return null;
        });
        var leaving = new List<Task> { second.Dispose!(Harness.Cleanup()) };
        var waiting = Task.WhenAll(LaunchOn(h), LaunchOn(h));
        leaving.Add(third.Dispose!(Harness.Cleanup()));
        closes["B"].Resolve(null);
        await leaving[0];
        await Task.Delay(20);
        closes["C"].Resolve(null);
        var devices = (await waiting)
            .Select(handle => Handle.SurfaceOf(handle)!.BoundDevice.DeviceId)
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(["B", "C"], devices);
        await Task.WhenAll(leaving);
    }

    [Fact]
    public async Task Opens_a_named_device_that_is_free_while_another_context_still_closes()
    {
        var h = NewHarness(new HarnessOptions { Device = ["A", "B", "C"] });
        h.Fake.List("A", "B", "C");
        await OpenHandleAsync(h, new MobileResource(new SlotBinding("A", "A"), "e2e-run-1-0"));
        var second = await LaunchOn(h);
        var finish = new Deferred<object?>();
        h.Fake.RespondAsync("close", args => args.Device == "B" ? finish.Promise : Task.FromResult<object?>(null));
        var leaving = second.Dispose!(Harness.Cleanup());
        var third = await LaunchOn(h, new MobileLaunchOptions { Device = "C" });
        Assert.Equal("C", Handle.SurfaceOf(third)!.BoundDevice.DeviceId);
        Assert.Contains("B", h.Fake.Reserved);
        finish.Resolve(null);
        await leaving;
    }

    [Fact]
    public async Task Is_disposed_once_a_context_that_was_closing_has_let_go_of_its_device()
    {
        var h = NewHarness(new HarnessOptions { Device = ["A", "B"] });
        h.Fake.List("A", "B");
        await OpenHandleAsync(h, new MobileResource(new SlotBinding("A", "A"), "e2e-run-1-0"));
        var second = await LaunchOn(h);
        var finish = new Deferred<object?>();
        h.Fake.RespondAsync("close", args => args.Device == "B" ? finish.Promise : Task.FromResult<object?>(null));
        var leaving = second.Dispose!(Harness.Cleanup());
        var disposed = h.Worker.Dispose(Harness.Cleanup());
        await WaitForAsync(() => h.Fake.Of("close").Count == 2);
        await Task.Delay(20);
        finish.Resolve(null);
        await disposed;
        Assert.Empty(h.Fake.Reserved);
        await leaving;
    }

    [Fact]
    public async Task Refuses_an_open_whose_signal_already_aborted_taking_neither_the_workers_device_nor_another_one()
    {
        var h = NewHarness(new HarnessOptions { Device = ["iPhone 17", "iPhone 17 Pro"] });
        h.Fake.List(Device("iPhone 17", IPhoneId), "iPhone 17 Pro");
        await h.StartAsync();
        var calls = h.Fake.Calls.Count;
        var aborted = new CancellationToken(canceled: true);
        var error = await Rejects(LaunchOn(h, signal: aborted), "CANCELLED");
        Assert.False(Assert.IsType<EngineException>(error).Retryable);
        Assert.Empty(h.Fake.Calls.Skip(calls));
        var first = await LaunchOn(h);
        await Rejects(LaunchOn(h, signal: aborted), "CANCELLED");
        var second = await LaunchOn(h);
        Assert.NotSame(Handle.SurfaceOf(first), Handle.SurfaceOf(second));
        await second.Dispose!(Harness.Cleanup());
        await first.Dispose!(Harness.Cleanup());
    }

    [Fact]
    public async Task Gives_two_contexts_opened_at_once_distinct_devices_booting_each_shut_down_simulator_once()
    {
        var h = NewHarness(new HarnessOptions { Device = ["iPhone 17", "iPhone 17 Pro", "iPhone Air"] });
        h.Fake.List(
            Device("iPhone 17", IPhoneId),
            Device("iPhone 17 Pro", booted: false),
            Device("iPhone Air", booted: false)
        );
        await OpenHandleAsync(h);
        var handles = await Task.WhenAll(LaunchOn(h), LaunchOn(h));
        var boots = h
            .Fake.Of("bootDevice")
            .Select(args => $"{(Platform)args[0]!} {args[1]}")
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(["Ios iPhone 17 Pro", "Ios iPhone Air"], boots);
        var devices = handles
            .Select(handle => Handle.SurfaceOf(handle)!.BoundDevice.DeviceId)
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(["iPhone 17 Pro", "iPhone Air"], devices);
        await handles[0].Dispose!(Harness.Cleanup());
        await handles[1].Dispose!(Harness.Cleanup());
    }

    [Theory]
    [InlineData("bootDevice", true, "its device boots")]
    [InlineData("openSession", true, "its device opens")]
    [InlineData("openSession", false, "its device opens, and never answers")]
    public async Task Stops_a_second_context_opening_when_the_worker_is_disposed_while_its_device_boots_or_opens(
        string hung,
        bool answers,
        string what
    )
    {
        _ = what;
        var h = NewHarness(new HarnessOptions { Device = ["iPhone 17", "iPhone 17 Pro"] });
        h.Fake.List(Device("iPhone 17", IPhoneId), Device("iPhone 17 Pro", booted: false));
        await OpenHandleAsync(h);
        var reached = new Deferred();
        var finish = new Deferred();
        h.Fake.RespondAsync(hung, async args =>
        {
            reached.Resolve();
            await finish.Promise;
            return hung == "bootDevice" ? Device("iPhone 17 Pro") : null;
        });
        var opening = LaunchOn(h);
        var refused = Rejects(opening, "INVALID_STATE", "this mobile worker was disposed while a context opened on it");
        await reached.Promise;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await h.Worker.Dispose(new EngineDisposeOptions { Signal = timeout.Token, Timeout = TimeSpan.FromSeconds(5) });
        if (answers)
        {
            finish.Resolve();
        }

        await refused;
        var expected = answers && hung == "openSession" ? new[] { IPhoneId, "iPhone 17 Pro" } : new[] { IPhoneId };
        await WaitForAsync(() => CloseDevices(h).SequenceEqual(expected));
        Assert.Empty(h.Runtime.Open);
        await Rejects(LaunchOn(h), "INVALID_STATE");
    }

    [Fact]
    public async Task Fails_context_device_members_kept_past_their_handle_with_INVALID_STATE_instead_of_driving_the_next_handle()
    {
        var h = NewHarness();
        await OpenHandleAsync(h);
        var device = EngineHelpers.ContextOn(h.Handle);
        await device.HomeAsync();
        await h.Handle.Dispose!(Harness.Cleanup());
        await h.OpenAsync();
        var homes = h.Fake.Of("home").Count;
        await Rejects(device.HomeAsync(), "INVALID_STATE");
        var raw = Assert.ThrowsAny<E2EException>(() => _ = device.UnstableRaw);
        Assert.Equal("INVALID_STATE", raw.Code);
        Assert.Equal(homes, h.Fake.Of("home").Count);
        await EngineHelpers.ContextOn(h.Handle).HomeAsync();
        Assert.Equal(homes + 1, h.Fake.Of("home").Count);
    }

    [Fact]
    public async Task Never_hands_a_second_context_the_device_the_first_one_drives_under_the_session_option()
    {
        var h = NewHarness(new HarnessOptions { Device = null, Session = "qa" });
        h.Fake.List("A");
        await OpenHandleUnpreparedAsync(h);
        var bound = h.Surface.BoundDevice;
        Assert.Matches($@"^qa-[0-9a-f_]{{36}}-t[0-9a-f]{{8}}-0\z", bound.Session);
        Assert.Equal("A", bound.DeviceId);
        await Rejects(LaunchOn(h), "UNSUPPORTED_CAPABILITY");

        h.Fake.List("A", "B");
        var second = await LaunchOn(h);
        var secondBound = Handle.SurfaceOf(second)!.BoundDevice;
        Assert.Matches($@"^qa-[0-9a-f_]{{36}}-t[0-9a-f]{{8}}-0-ctx-[0-9a-f]{{8}}\z", secondBound.Session);
        Assert.Equal("B", secondBound.DeviceId);
        await second.Dispose!(Harness.Cleanup());
    }

    [Fact]
    public async Task Binds_a_worker_to_the_device_E2E_DEVICE_names_and_a_second_context_to_another_free_one()
    {
        var previous = Environment.GetEnvironmentVariable("E2E_DEVICE");
        Environment.SetEnvironmentVariable("E2E_DEVICE", "A");
        try
        {
            var h = NewHarness(new HarnessOptions { Device = null });
            h.Fake.List("B", "A");
            await OpenHandleUnpreparedAsync(h);
            Assert.Equal("A", h.Surface.BoundDevice.DeviceId);
            var second = await LaunchOn(h);
            Assert.Equal("B", Handle.SurfaceOf(second)!.BoundDevice.DeviceId);
            await second.Dispose!(Harness.Cleanup());
        }
        finally
        {
            Environment.SetEnvironmentVariable("E2E_DEVICE", previous);
        }
    }

    [Fact]
    public async Task Opens_a_second_context_on_a_UDID_given_in_lowercase_which_booting_answers_in_uppercase()
    {
        const string udid = "6F1C7E2A-8D4B-4F3A-9C1E-2B7D5A9E0F13";
        var h = NewHarness(new HarnessOptions { Device = ["A"] });
        h.Fake.List("A", Device("iPhone 17 Pro", udid));
        h.Fake.Respond("bootDevice", () => Device("iPhone 17 Pro", udid));
        await OpenHandleAsync(h);
        var second = await LaunchOn(h, new MobileLaunchOptions { Device = udid.ToLowerInvariant() });
        Assert.Equal(udid, Handle.SurfaceOf(second)!.BoundDevice.DeviceId);
        await second.Dispose!(Harness.Cleanup());
    }

    [Fact]
    public async Task Opens_the_first_context_on_the_workers_own_device_when_a_launch_spells_its_name_with_an_underscore()
    {
        var h = NewHarness(new HarnessOptions { Device = ["iPhone 17"] });
        h.Fake.List(Device("iPhone 17", "U-17"));
        var prepared = await h.PrepareAsync();
        await h.StartAsync(prepared.Resources![0]);
        await h.OpenAsync(overrides: new MobileLaunchOptions { Device = "iphone_17" });
        Assert.Equal("U-17", h.Surface.BoundDevice.DeviceId);
    }

    [Fact]
    public async Task Waits_for_a_device_that_is_listed_as_booted_to_finish_booting_before_a_second_context_opens_on_it()
    {
        var h = NewHarness(new HarnessOptions { Device = ["A", "B"] });
        h.Fake.List("A", "B");
        await OpenHandleAsync(h, new MobileResource(new SlotBinding("A", "A"), "e2e-run-1-0"));
        var steps = new List<string>();
        h.Fake.RespondAsync("bootDevice", async args =>
        {
            steps.Add("boot started");
            await Task.Yield();
            steps.Add("boot finished");
            var id = args.Arg<string>(1);
            return Device(id);
        });
        h.Fake.Respond("openSession", args =>
        {
            steps.Add($"opened {args.Arg<DeviceSessionConfig>(0).DeviceId}");
            return null;
        });
        var second = await h.OpenAsync();
        Assert.Equal(["boot started", "boot finished", "opened B"], steps);
        await second.Dispose!(Harness.Cleanup());
    }

    [Fact]
    public async Task Starts_a_worker_without_prepare_on_the_first_device_no_other_session_holds_under_a_run_id_of_its_own()
    {
        var pool = new[] { "iPhone 17", "iPhone 17 Pro" };
        var h = NewHarness(new HarnessOptions { Device = pool });
        h.Fake.List("iPhone 17", "iPhone 17 Pro");
        h.Fake.HoldElsewhere("iPhone 17");
        await h.StartUnpreparedAsync();
        var bound = h.Surface.BoundDevice;
        Assert.Matches($@"^e2e-[0-9a-f_]{{36}}-t[0-9a-f]{{8}}-0\z", bound.Session);
        Assert.Equal("iPhone 17 Pro", bound.DeviceId);
        Assert.Equal("iPhone 17 Pro", bound.DeviceName);

        var taken = NewHarness(new HarnessOptions { Device = pool });
        taken.Fake.List("iPhone 17", "iPhone 17 Pro");
        taken.Fake.HoldElsewhere("iPhone 17", "iPhone 17 Pro");
        var error = await Rejects(taken.StartUnpreparedAsync(), "ENGINE_FAILURE", "no free ios device for this worker");
        Assert.False(Assert.IsType<EngineException>(error).Retryable);
    }

    [Fact]
    public async Task Lets_a_replacement_worker_open_the_device_again_since_a_worker_closes_its_own_driver_alone()
    {
        var h = NewHarness();
        foreach (var reuse in new[] { true, false })
        {
            await h.StartAsync();
            await h.Worker.Dispose(Harness.Cleanup(reuse));
        }

        Assert.Equal(["openSession", "close", "openSession", "close"], h.Fake.Methods());
    }

    [Fact]
    public async Task Partial_Carries_the_configured_settle_window_on_actions_and_none_when_settle_is_false_both_budgets_are_non_negative_integers()
    {
        var slow = NewHarness(new HarnessOptions { Settle = 600, Transition = 0 });
        await OpenHandleAsync(slow);
        var node = await EngineHelpers.Observed(slow, "About");
        await slow.Handle.Perform!(node.Ref, new LocatorAction.Tap(), Harness.Operation());
        var settle = Assert.IsType<SettleParams>(slow.Fake.LastArgs("settle")![0]);
        Assert.Equal(600u, settle.QuietMs);

        var none = NewHarness(new HarnessOptions { SkipSettle = true });
        await OpenHandleAsync(none);
        var target = await EngineHelpers.Observed(none, "About");
        await none.Handle.Perform!(target.Ref, new LocatorAction.Tap(), Harness.Operation());
        await none.Handle.Back!(Harness.Operation());
        var screen = await EngineHelpers.ScreenRootOf(none);
        await none.Handle.Perform!(
            screen.Ref,
            new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
            Harness.Operation()
        );
        AssertSwipe(none.Fake.LastArgs("swipe"), 195, 633, 195, 211, 400);
        Assert.DoesNotContain("settle", none.Fake.Methods());

        var step = Harness.TestCall();
        var slowScreen = await EngineHelpers.ScreenRootOf(slow);
        var settles = slow.Fake.Of("settle").Count;
        await slow.Handle.Perform!(
            slowScreen.Ref,
            new LocatorAction.Swipe(ScrollDirection.Up, 0.25, TimeSpan.FromMilliseconds(400)),
            step
        );
        AssertSwipe(slow.Fake.LastArgs("swipe"), 195, 211, 195, 422, 400);
        Assert.Equal(settles, slow.Fake.Of("settle").Count);

        foreach (var expected in new[] { "settle", "transition" })
        {
            var options =
                expected == "settle" ? new HarnessOptions { Settle = -1 } : new HarnessOptions { Transition = -5 };
            var error = Assert.Throws<ConfigurationException>(() => NewHarness(options));
            Assert.Equal("INVALID_CONFIG", error.Code);
            Assert.Matches(new Regex("non-negative integer"), error.Message);
        }
    }

    [Theory]
    [InlineData("blank")]
    [InlineData("list blank")]
    [InlineData("empty")]
    public void Partial_Rejects_a_blank_device_name_an_empty_pool_or_a_device_provider_at_config_time(string kind)
    {
        var options = kind switch
        {
            "blank" => new HarnessOptions { Device = [""] },
            "list blank" => new HarnessOptions { Device = ["iPhone 17", " "] },
            _ => new HarnessOptions { Device = [] },
        };
        var error = Assert.Throws<ConfigurationException>(() => NewHarness(options));
        Assert.Equal("INVALID_CONFIG", error.Code);
        if (kind == "empty")
        {
            Assert.Contains("empty pool", error.Message, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains("must not be blank", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Partial_Rejects_invalid_session_snapshot_and_videoTouches_values()
    {
        var snapshot = Assert.Throws<ConfigurationException>(() =>
            NewHarness(new HarnessOptions { Snapshot = (SnapshotMode)99 })
        );
        Assert.Equal("INVALID_CONFIG", snapshot.Code);
        Assert.Equal("mobile: `snapshot` must be 'full' or 'interactive', got 99", snapshot.Message);
    }

    [Fact]
    public void Partial_Takes_coordinates_on_Android_only_as_dp_or_px()
    {
        var invalid = Assert.Throws<ConfigurationException>(() =>
            NewHarness(new HarnessOptions { Platform = Platform.Android, Coordinates = (AndroidCoordinates)99 })
        );
        Assert.Equal("INVALID_CONFIG", invalid.Code);
        Assert.Equal("mobile: `coordinates` must be 'dp' or 'px', got 99", invalid.Message);
        var ios = Assert.Throws<ConfigurationException>(() =>
            NewHarness(new HarnessOptions { Platform = Platform.Ios, Coordinates = AndroidCoordinates.Dp })
        );
        Assert.Equal("INVALID_CONFIG", ios.Code);
        Assert.Equal("mobile: `coordinates` is Android only; iOS always uses points, so leave it out", ios.Message);
    }

    [Fact]
    public async Task Keeps_worker_slots_reserved_and_rechecks_dedicated_clients_before_each_device_acquisition()
    {
        var h = NewHarness(new HarnessOptions { Device = null });
        h.Fake.List("A", "B");
        var prepared = await h.PrepareAsync(demand: 2);
        var worker0 = NewHarness(new HarnessOptions { Device = null });
        worker0.Fake.List("A", "B", "C");
        var reserved = new List<string>([.. prepared.ReservedResources!, "C"]);
        await worker0.StartAsync(prepared.Resources![0], getReservedResources: _ =>
            Task.FromResult<IReadOnlyList<string>>([.. reserved])
        );
        await worker0.OpenAsync();
        await Rejects(worker0.OpenAsync(), "UNSUPPORTED_CAPABILITY");
        await Rejects(worker0.OpenAsync(overrides: new MobileLaunchOptions { Device = "C" }), "UNSUPPORTED_CAPABILITY");
        reserved.RemoveAt(reserved.Count - 1);
        reserved.Add("D");
        worker0.Fake.List("D", "E", "C");
        await Rejects(worker0.OpenAsync(overrides: new MobileLaunchOptions { Device = "D" }), "UNSUPPORTED_CAPABILITY");
        await worker0.OpenAsync(overrides: new MobileLaunchOptions { Device = "C" });
        Assert.Equal("C", worker0.Surface.BoundDevice.DeviceId);
    }

    [Fact]
    public async Task Partial_Installs_nothing_on_its_own_app_install_with_no_path_installs_the_engine_build_and_pins_what_it_installed()
    {
        var root = Path.Combine(Path.GetTempPath(), $"e2e-mobile-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(root, "build", "App.app"));
        Directory.CreateDirectory(Path.Combine(root, "other", "Other.app"));
        var h = NewHarness(new HarnessOptions { AppPath = "./build/App.app" }, pinned: false);
        var info = FakeDriver.DeviceInfoOf(Platform.Ios);
        var binding = new SlotBinding(h.Options.Device?.FirstOrDefault() ?? info.Name, info.Id);
        var resource = new MobileResource(binding, h.Runtime.Pool.SessionFor("run-1", 0, "ios"));
        EngineWorker? worker = null;
        EngineSessionHandle? handle = null;
        try
        {
            worker = await h.Engine.Start!(
                new EngineStartOptions<MobileResource>
                {
                    ProjectRoot = root,
                    Worker = resource,
                    Signal = CancellationToken.None,
                    OnEvent = _ => { },
                }
            );
            handle = await worker.Open(LaunchOptions());
            var surface = Handle.SurfaceOf(handle)!;
            Assert.Equal(["openSession"], h.Fake.Methods());

            var installed = await surface.InstallApp(null, new InstallAppOptions(), Harness.Operation());
            Assert.Equal(new InstalledApp("com.example.app", "com.example.app"), installed);
            AssertInstallApp(
                h.Fake.LastArgs("installApp"),
                Path.Combine(root, "build", "App.app"),
                reinstall: false,
                bundleId: null
            );
            await handle.OpenApp!(new MobileAppOpenOptions { Restart = true }, Harness.Operation());
            AssertOpenApp(h.Fake.LastArgs("openApp"), "com.example.app");
            await handle.Reset!(Harness.Operation());
            Assert.Equal("com.example.app", h.Fake.LastArgs("clearAppData")![0]);
            Assert.Single(h.Fake.Of("installApp"));

            await surface.InstallApp("build/App.app", new InstallAppOptions(), Harness.Operation());
            AssertInstallApp(
                h.Fake.LastArgs("installApp"),
                Path.Combine(root, "build", "App.app"),
                reinstall: false,
                bundleId: null
            );
            await surface.InstallApp("other/Other.app", new InstallAppOptions(), Harness.Operation());
            AssertInstallApp(
                h.Fake.LastArgs("installApp"),
                Path.Combine(root, "other", "Other.app"),
                reinstall: false,
                bundleId: null
            );
            Assert.Equal("com.example.app", surface.PinnedApp);
        }
        finally
        {
            try
            {
                if (handle is not null)
                {
                    await handle.Dispose!(Harness.Cleanup());
                }
            }
            finally
            {
                try
                {
                    if (worker is not null)
                    {
                        await worker.Dispose(Harness.Cleanup());
                    }
                }
                finally
                {
                    Directory.Delete(root, recursive: true);
                }
            }
        }
    }

    [Fact]
    public async Task Unpins_the_build_installApp_pinned_once_uninstallApp_removes_it()
    {
        var h = NewHarness(new HarnessOptions { AppPath = "./build/App.app" }, pinned: false);
        await h.StartAsync();
        await h.OpenAsync();
        await h.Surface.InstallApp(null, new InstallAppOptions(), Harness.Operation());
        Assert.Equal("com.example.app", h.Surface.PinnedApp);
        Assert.True(await h.Surface.UninstallApp(null, Harness.Operation()));
        Assert.Equal("com.example.app", h.Fake.LastArgs("uninstallApp")![0]);
        Assert.Null(h.Surface.PinnedApp);
        await Rejects(
            h.Handle.OpenApp!(new MobileAppOpenOptions { Restart = true }, Harness.Operation()),
            "UNSUPPORTED_CAPABILITY",
            "app.install()"
        );
        Assert.DoesNotContain("openApp", h.Fake.Methods());
    }

    [Fact]
    public async Task Unpins_the_installed_build_when_uninstallApp_is_given_its_display_name()
    {
        var h = NewHarness(new HarnessOptions { AppPath = "./build/App.app" }, pinned: false);
        h.Fake.Respond("listApps", () => new List<InstalledAppInfo>
            {
                new()
                {
                    BundleId = "com.example.app",
                    Name = "Example",
                    System = false,
                },
            });
        await h.StartAsync();
        await h.OpenAsync();
        await h.Surface.InstallApp(null, new InstallAppOptions(), Harness.Operation());
        Assert.True(await h.Surface.UninstallApp("Example", Harness.Operation()));
        Assert.Null(h.Surface.PinnedApp);
    }

    [Fact]
    public async Task Drops_a_handle_located_before_uninstallApp()
    {
        var h = NewHarness();
        await OpenHandleAsync(h);
        h.Fake.Respond("snapshot", () => SettingsSnapshot with { AppBundleId = "com.example.app" });
        h.Fake.Respond("listApps", () => new List<InstalledAppInfo>
            {
                new()
                {
                    BundleId = "com.example.app",
                    Name = "Example",
                    System = false,
                },
            });
        var about = await EngineHelpers.Observed(h, "About");
        await h.Surface.UninstallApp("Example", Harness.Operation());
        await Rejects(h.Handle.Perform!(about.Ref, new LocatorAction.Tap(), Harness.Operation()), "NODE_STALE");
    }

    [Fact]
    public async Task Pins_the_package_an_Android_install_reports_or_the_one_the_caller_names()
    {
        var h = NewHarness(
            new HarnessOptions { AppPath = "./build/app.apk", Platform = Platform.Android },
            pinned: false
        );
        h.Fake.Respond("installApp", args =>
        {
            var bundleId = args.Arg<AppInstallParams>(0).BundleId ?? "dev.example.app";
            return new InstalledAppInfo { BundleId = bundleId, System = false };
        });
        await h.StartAsync();
        await h.OpenAsync();
        var installed = await h.Surface.InstallApp(null, new InstallAppOptions(), Harness.Operation());
        Assert.Equal(new InstalledApp("dev.example.app", "dev.example.app"), installed);
        await h.Handle.OpenApp!(new MobileAppOpenOptions { Restart = true }, Harness.Operation());
        AssertOpenApp(h.Fake.LastArgs("openApp"), "dev.example.app");
        await h.Surface.InstallApp(null, new InstallAppOptions { App = "dev.example.named" }, Harness.Operation());
        AssertInstallApp(
            h.Fake.LastArgs("installApp"),
            "/project/build/app.apk",
            reinstall: false,
            bundleId: "dev.example.named"
        );
        Assert.Equal("dev.example.named", h.Surface.PinnedApp);
    }

    [Fact]
    public async Task Installs_the_engine_build_under_the_pinned_app_and_keeps_opening_the_pinned_app()
    {
        var h = NewHarness(
            new HarnessOptions
            {
                BundleId = "com.example.app",
                AppPath = "/builds/app.apk",
                Platform = Platform.Android,
            }
        );
        await OpenHandleAsync(h);
        Assert.Equal(["openSession", "openApp", "snapshot"], h.Fake.Methods());
        await h.Surface.InstallApp(null, new InstallAppOptions(), Harness.Operation());
        AssertInstallApp(
            h.Fake.LastArgs("installApp"),
            "/builds/app.apk",
            reinstall: false,
            bundleId: "com.example.app"
        );
        AssertOpenApp(h.Fake.LastArgs("openApp"), "com.example.app");
    }

    [Fact]
    public async Task Refuses_installApp_without_a_build_and_reports_a_build_that_does_not_install_as_the_install_step()
    {
        var none = NewHarness();
        await OpenHandleAsync(none);
        await Rejects(none.Surface.InstallApp(null, new InstallAppOptions(), Harness.Operation()), "INVALID_STATE");
        var h = NewHarness(new HarnessOptions { AppPath = "./missing.app" }, pinned: false);
        h.Fake.Respond("installApp", new Func<object?>(() => throw new Exception("no such file: missing.app")));
        await h.StartAsync();
        await Rejects(h.Surface.InstallApp(null, new InstallAppOptions(), Harness.Operation()), "ENGINE_FAILURE");
        Assert.Equal(["openSession", "installApp"], h.Fake.Methods());
    }

    [Fact]
    public async Task Refuses_a_second_open_on_one_surface_and_treats_a_cold_workers_dispose_as_a_no_op()
    {
        var h = NewHarness();
        await h.StartAsync();
        await h.OpenAsync();
        await Rejects(h.Surface.Open(new EngineOpenOptions { Signal = CancellationToken.None }), "INVALID_STATE");

        var cold = NewHarness();
        await cold.StartAsync();
        await cold.Worker.Dispose(Harness.Cleanup());
        await cold.Worker.Dispose(Harness.Cleanup());
    }

    [Fact]
    public async Task Gives_up_on_a_session_close_that_outlives_the_cleanup_budget_a_workers_or_a_second_contexts()
    {
        var h = NewHarness(new HarnessOptions { Device = ["iPhone 17", "iPhone 17 Pro"] });
        h.Fake.List(Device("iPhone 17", IPhoneId), "iPhone 17 Pro");
        await OpenHandleAsync(h);
        var second = await LaunchOn(h);
        h.Fake.RespondAsync("close", () => new TaskCompletionSource<object?>().Task);
        var aborted = new CancellationToken(canceled: true);
        await second.Dispose!(new EngineDisposeOptions { Signal = aborted });
        await h.Worker.Dispose(new EngineDisposeOptions { Signal = aborted });
    }

    [Fact]
    public async Task App_open_fails_at_once_on_a_non_transient_readiness_snapshot_error()
    {
        var h = NewHarness();
        h.Fake.Respond(
            "snapshot",
            new Func<object?>(() => throw new Refusal(DriverErrorCode.EngineFailure, "the runner stopped answering"))
        );
        await h.StartAsync();
        await h.OpenAsync();
        await Rejects(h.Handle.OpenApp!(null, Harness.Operation()), "ENGINE_FAILURE", "the runner stopped answering");
        Assert.Equal(["openSession", "openApp", "snapshot"], h.Fake.Methods());
    }

    [Theory]
    [InlineData("ios")]
    [InlineData("android")]
    public async Task App_open_on_each_platform_reads_again_after_a_transient_readiness_refusal(string platform)
    {
        var clock = new TestClock { ManualTimers = true };
        var ios = platform == "ios";
        var h = NewHarness(new HarnessOptions { Platform = ios ? Platform.Ios : Platform.Android, Time = clock });
        var snapshots = 0;
        h.Fake.Respond("snapshot", () =>
        {
            snapshots += 1;
            if (snapshots <= 2)
            {
                throw ios ? NotOpen() : FakeDriver.Unreadable();
            }

            return SettingsSnapshot;
        });
        await h.StartAsync();
        await h.OpenAsync();
        var opened = h.Handle.OpenApp!(null, Harness.Operation(timeoutMs: 2_000));
        await AdvanceAsync(clock, 500);
        await opened;
        Assert.Equal(3, snapshots);
        Assert.Single(h.Fake.Of("openApp"));
        var snapshot = Assert.IsType<SnapshotParams>(h.Fake.LastArgs("snapshot")![0]);
        Assert.True(snapshot.InteractiveOnly);
    }

    [Fact]
    public async Task App_open_aborts_the_driver_call_on_a_stalled_capture_so_the_worker_can_open_a_new_handle_cleanly()
    {
        var clock = new TestClock { ManualTimers = true };
        var h = NewHarness(new HarnessOptions { Time = clock });
        var aborted = false;
        h.Fake.RespondAsync("snapshot", async args =>
        {
            var cancelled = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = args.Call.Signal.Register(() =>
            {
                aborted = true;
                cancelled.TrySetResult(SettingsSnapshot);
            });
            return await cancelled.Task;
        });
        await h.StartAsync();
        var first = await h.OpenAsync();
        var stalled = first.OpenApp!(null, Harness.Operation(timeoutMs: 350));
        var rejected = Assert.ThrowsAnyAsync<E2EException>(() => stalled);
        await AdvanceAsync(clock, 400);
        var error = await rejected;
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Contains(
            "launched the app, but its screen could not be read before the timeout",
            error.Message,
            StringComparison.Ordinal
        );
        Assert.True(aborted);
        await first.Dispose!(Harness.Cleanup());

        h.Fake.Respond("snapshot", () => SettingsSnapshot);
        var second = await h.OpenAsync();
        await second.OpenApp!(null, Harness.Operation());
    }

    [Fact]
    public async Task App_open_anchors_the_10_s_APP_NOT_OPEN_cap_at_the_first_failure_and_lets_slow_Android_launch_screens_use_the_full_timeout()
    {
        var clock = new TestClock { ManualTimers = true };
        var ios = NewHarness(new HarnessOptions { Time = clock });
        var iosCalls = 0;
        ios.Fake.RespondAsync("snapshot", async () =>
        {
            iosCalls += 1;
            if (iosCalls == 1)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(9_800), clock);
                throw NotOpen();
            }

            return SettingsSnapshot;
        });
        await ios.StartAsync();
        await ios.OpenAsync();
        var slowFirst = ios.Handle.OpenApp!(null, Harness.Operation(timeoutMs: 25_000));
        await AdvanceAsync(clock, 10_500);
        await slowFirst;
        Assert.Equal(2, iosCalls);
        await ios.Worker.Dispose(Harness.Cleanup());

        var android = NewHarness(new HarnessOptions { Platform = Platform.Android, Time = clock });
        var startedAt = clock.GetUtcNow();
        android.Fake.Respond("snapshot", () =>
        {
            if ((clock.GetUtcNow() - startedAt).TotalMilliseconds < 12_000)
            {
                throw FakeDriver.Unreadable();
            }

            return SettingsSnapshot;
        });
        await android.StartAsync();
        await android.OpenAsync();
        var slowAndroid = android.Handle.OpenApp!(null, Harness.Operation(timeoutMs: 20_000));
        await AdvanceAsync(clock, 13_000);
        await slowAndroid;
        await android.Worker.Dispose(Harness.Cleanup());
    }

    [Fact]
    public async Task App_open_bounds_a_stalled_first_capture_and_slow_retry_before_a_deadline_bound_signal_aborts()
    {
        var clock = new TestClock { ManualTimers = true };
        var h = NewHarness(new HarnessOptions { Time = clock });
        h.Fake.RespondAsync("snapshot", () => new TaskCompletionSource<object?>().Task);
        await h.StartAsync();
        await h.OpenAsync();
        using (var firstTimeout = CancelAfter(clock, 350))
        {
            var stalled = h.Handle.OpenApp!(null, Harness.Operation(firstTimeout.Token, timeoutMs: 350));
            var rejected = Assert.ThrowsAnyAsync<E2EException>(() => stalled);
            await AdvanceAsync(clock, 400);
            var error = await rejected;
            Assert.Equal("ENGINE_FAILURE", error.Code);
            Assert.Contains(
                "launched the app, but its screen could not be read before the timeout",
                error.Message,
                StringComparison.Ordinal
            );
        }

        var retryCalls = 0;
        h.Fake.RespondAsync("snapshot", () =>
        {
            retryCalls += 1;
            if (retryCalls == 1)
            {
                throw NotOpen();
            }

            return new TaskCompletionSource<object?>().Task;
        });
        using (var retryTimeout = CancelAfter(clock, 350))
        {
            var stuck = h.Handle.OpenApp!(
                new MobileAppOpenOptions { Restart = true },
                Harness.Operation(retryTimeout.Token, timeoutMs: 350)
            );
            var rejected = Assert.ThrowsAnyAsync<E2EException>(() => stuck);
            await AdvanceAsync(clock, 400);
            var error = await rejected;
            Assert.Equal("ENGINE_FAILURE", error.Code);
            Assert.Contains(
                "launched the app, but its screen stayed unreadable",
                error.Message,
                StringComparison.Ordinal
            );
        }
    }

    [Fact]
    public async Task App_open_caps_transient_startup_retries_at_10_s_without_burning_a_60_s_test_timeout()
    {
        var clock = new TestClock { ManualTimers = true };
        var h = NewHarness(new HarnessOptions { Time = clock });
        h.Fake.Respond("snapshot", new Func<object?>(() => throw NotOpen()));
        await h.StartAsync();
        await h.OpenAsync();
        var started = clock.GetUtcNow();
        var opening = h.Handle.OpenApp!(null, Harness.Operation(timeoutMs: 60_000));
        var rejected = Assert.ThrowsAnyAsync<E2EException>(() => opening);
        await AdvanceAsync(clock, 11_000);
        var error = await rejected;
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Contains("launched the app, but its screen stayed unreadable", error.Message, StringComparison.Ordinal);
        Assert.True((clock.GetUtcNow() - started).TotalMilliseconds <= 11_000);
    }

    [Fact]
    public async Task App_open_does_not_dispatch_a_readiness_snapshot_on_a_new_handle_if_disposed_and_reopened_during_retry_sleep()
    {
        var clock = new TestClock { ManualTimers = true };
        var h = NewHarness(new HarnessOptions { Time = clock });
        var snapshots = 0;
        h.Fake.Respond("snapshot", () =>
        {
            snapshots += 1;
            if (snapshots == 1)
            {
                throw NotOpen();
            }

            return SettingsSnapshot;
        });
        await h.StartAsync();
        var first = await h.OpenAsync();
        var opening = first.OpenApp!(null, Harness.Operation(timeoutMs: 5_000));
        var rejected = Assert.ThrowsAnyAsync<E2EException>(() => opening);
        await AdvanceAsync(clock, 50);
        await first.Dispose!(Harness.Cleanup());
        await h.OpenAsync();
        await AdvanceAsync(clock, 300);
        var error = await rejected;
        Assert.Equal("INVALID_STATE", error.Code);
        Assert.Equal(1, snapshots);
    }

    [Fact]
    public async Task App_open_stops_retrying_and_stops_taking_snapshots_on_caller_cancellation()
    {
        var clock = new TestClock { ManualTimers = true };
        var h = NewHarness(new HarnessOptions { Time = clock });
        var snapshots = 0;
        h.Fake.Respond("snapshot", () =>
        {
            snapshots += 1;
            if (snapshots == 1)
            {
                throw NotOpen();
            }

            return SettingsSnapshot;
        });
        await h.StartAsync();
        await h.OpenAsync();
        using var controller = new CancellationTokenSource();
        var opening = h.Handle.OpenApp!(null, Harness.Operation(controller.Token, timeoutMs: 5_000));
        var cancelledCheck = Assert.ThrowsAnyAsync<E2EException>(() => opening);
        await AdvanceAsync(clock, 50);
        await controller.CancelAsync();
        var error = await cancelledCheck;
        Assert.Equal("CANCELLED", error.Code);
        await AdvanceAsync(clock, 1_000);
        Assert.Equal(1, snapshots);
    }
}
