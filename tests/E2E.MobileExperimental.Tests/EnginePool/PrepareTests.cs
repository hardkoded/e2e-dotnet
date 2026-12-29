// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using E2E.MobileExperimental;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.EnginePool.EnginePoolHelpers;

namespace E2E.MobileExperimental.Tests.EnginePool;

/// <summary>Upstream's <c>describe('prepare')</c> of <c>engine-pool.test.ts</c>, outside its <c>in CI</c> block.</summary>
[Collection("EnginePool")]
public sealed class PrepareTests : HarnessTestBase
{
    [Fact]
    public async Task Binds_one_device_per_slot_from_a_configured_pool_held_until_the_run_is_over_and_opens_nothing_on_it()
    {
        using var env = new PoolEnvironment();
        var h = NewHarness(new HarnessOptions { Device = ["iPhone 17e", "iPhone 17 Pro", "iPhone Air"] });
        h.Fake.List(E17, P17, "iPhone Air");
        var notices = new Notices();
        // .NET-only: boot continuations run on the pool, so hold the second boot until the first slot reports ready, as upstream's
        // single-threaded queue reports them.
        h.Fake.RespondAsync("bootDevice", async args =>
        {
            var id = args.Arg<string>(1);
            if (id == "U-17P")
            {
                await WaitFor(
                    () =>
                        notices.Lines.Any(line =>
                            line.StartsWith("iPhone 17e (U-17E) is ready", StringComparison.Ordinal)
                        ),
                    "the first device was not ready"
                );
            }

            return id == "U-17E" ? E17 with { Booted = true } : P17 with { Booted = true };
        });
        var prepared = await h.PrepareAsync(demand: 2, onEvent: notices.OnEvent);
        var resources = prepared.Resources!;
        Assert.Equal(2, resources.Count);
        Assert.Equal(new SlotBinding("iPhone 17e", "U-17E"), resources[0].Binding);
        Assert.Equal($"e2e-run_1-{Harness.IosTarget}-0", resources[0].Session);
        Assert.False(string.IsNullOrEmpty(resources[0].ReceiptDir));
        Assert.Equal(new SlotBinding("iPhone 17 Pro", "U-17P"), resources[1].Binding);
        Assert.Equal($"e2e-run_1-{Harness.IosTarget}-1", resources[1].Session);
        Assert.Equal(resources[0].ReceiptDir, resources[1].ReceiptDir);
        var roundTrip = JsonSerializer.Deserialize<List<MobileResource>>(
            JsonSerializer.Serialize(resources, JsonSerializerOptions.Web),
            JsonSerializerOptions.Web
        );
        Assert.Equal(resources.ToArray(), roundTrip!.ToArray());
        Assert.Equal(["U-17E", "U-17P"], prepared.ReservedResources);
        Assert.Equal(["listDevices", "bootDevice", "bootDevice"], h.Fake.Methods());
        Assert.Equal(3, notices.Lines.Count);
        Assert.Matches(@"\AiPhone 17e \(U-17E\) is ready after \d+\.\ds\z", notices.Lines[0]);
        Assert.Matches(@"\AiPhone 17 Pro \(U-17P\) is ready after \d+\.\ds\z", notices.Lines[1]);
        Assert.Equal("driving 2 ios device(s); not driving iPhone Air", notices.Lines[2]);
        var refused = await Assert.ThrowsAsync<ConfigurationException>(() =>
            h.PrepareAsync(overrides: new MobileLaunchOptions { Device = "iPhone 17e" })
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
        await prepared.Dispose!(Harness.Cleanup());
        Assert.Empty(h.Fake.Reserved);
    }

    [Fact]
    public async Task Boots_a_device_that_is_shut_down_and_binds_the_id_it_has_once_it_runs()
    {
        using var env = new PoolEnvironment();
        var h = NewHarness(new HarnessOptions { Device = ["Pixel_9"], Platform = Platform.Android });
        h.Fake.List(AndroidDevice("Pixel 9", id: "Pixel_9", booted: false));
        h.Fake.Respond("bootDevice", () => AndroidDevice("Pixel 9", id: "emulator-5556"));
        var notices = new Notices();
        var prepared = await h.PrepareAsync(onEvent: notices.OnEvent);
        var booted = h.Fake.Of("bootDevice");
        Assert.Single(booted);
        Assert.Equal(Platform.Android, booted[0][0]);
        Assert.Equal("Pixel_9", booted[0][1]);
        Assert.Equal(["emulator-5556"], Driven(prepared.Resources));
        Assert.Equal(["emulator-5556"], h.Fake.Reserved);
        Assert.Equal(2, notices.Lines.Count);
        Assert.Equal("booting Pixel 9 (Pixel_9)", notices.Lines[0]);
        Assert.Contains("Pixel 9 (Pixel_9) is ready", notices.Lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Chooses_an_apksim_instance_only_when_device_a_list_or_E2E_DEVICE_names_it()
    {
        using var env = new PoolEnvironment();
        var demo = AndroidDevice("apksim:demo", kind: DeviceKind.Simulator, backend: DeviceBackend.Apksim);
        var unnamed = NewHarness(new HarnessOptions { Platform = Platform.Android });
        unnamed.Fake.List(demo, AndroidDevice("Pixel 9", id: "emulator-5554"));
        Assert.Equal(["emulator-5554"], Driven((await unnamed.PrepareAsync(demand: 2)).Resources));

        foreach (var booted in new[] { true, false })
        {
            var alone = NewHarness(new HarnessOptions { Platform = Platform.Android });
            alone.Fake.List(demo with { Booted = booted });
            var refused = await Assert.ThrowsAsync<ConfigurationException>(() => alone.PrepareAsync());
            Assert.Equal("TEST_SETUP_FAILED", refused.Code);
            Assert.Contains("set `device` to use apksim:demo", refused.Message, StringComparison.Ordinal);
            Assert.Equal(["listDevices"], alone.Fake.Methods());
        }

        // Upstream's `device: 'apksim:demo'` and `device: ['apksim:demo']` are one list here.
        for (var form = 0; form < 2; form++)
        {
            var named = NewHarness(new HarnessOptions { Platform = Platform.Android, Device = ["apksim:demo"] });
            Assert.Equal(["apksim:demo"], Driven((await named.PrepareAsync()).Resources));
            Assert.DoesNotContain("listDevices", named.Fake.Methods());
        }

        env.Device("apksim:demo");
        var fromEnvironment = NewHarness(new HarnessOptions { Platform = Platform.Android });
        Assert.Equal(["apksim:demo"], Driven((await fromEnvironment.PrepareAsync()).Resources));
    }

    [Fact]
    public async Task Tells_apksim_instances_apart_by_case_from_the_device_list_and_from_a_launch_override()
    {
        using var env = new PoolEnvironment();
        DeviceInfo[] instances =
        [
            AndroidDevice("apksim:demo"),
            AndroidDevice("apksim:Demo"),
            AndroidDevice("Pixel", id: "emulator-5554"),
        ];
        var pooled = NewHarness(new HarnessOptions { Platform = Platform.Android, Device = ["apksim:Demo", "Pixel"] });
        pooled.Fake.List(instances);
        Assert.Equal(["apksim:Demo", "emulator-5554"], Driven((await pooled.PrepareAsync(demand: 2)).Resources));

        var h = NewHarness(new HarnessOptions { Platform = Platform.Android, Device = ["apksim:demo"] });
        h.Fake.List(instances);
        var prepared = await h.PrepareAsync();
        await h.StartAsync(prepared.Resources![0]);
        await h.OpenAsync(new MobileLaunchOptions { Device = "apksim:Demo" });
        Assert.Equal("apksim:Demo", h.Surface.BoundDevice.DeviceId);
    }

    [Fact]
    public void Names_each_slot_s_session_after_the_run_the_target_and_the_slot_or_after_the_session_option()
    {
        using var env = new PoolEnvironment();
        var pool = NewHarness().Runtime.Pool;
        Assert.Equal(
            $"e2e-0193a5b2_7c4d_7e8f_9a0b_1c2d3e4f5a6b-{Harness.IosTarget}-1",
            pool.SessionFor("0193a5b2-7c4d-7e8f-9a0b-1c2d3e4f5a6b", 1, "ios")
        );
        Assert.Equal($"e2e-run_1_a-{Harness.IosTarget}-0", pool.SessionFor("run:1/a", 0, "ios"));
        Assert.NotEqual(pool.SessionFor("run-1", 0, "ios"), pool.SessionFor("run-1", 0, "android"));
        Assert.Equal(
            $"qa-run_1-{Harness.IosTarget}-0",
            NewHarness(new HarnessOptions { Session = "qa" }).Runtime.Pool.SessionFor("run-1", 0, "ios")
        );
    }

    [Fact]
    public async Task Prepares_only_the_requested_device_for_a_dedicated_launch_and_excludes_it_from_later_targets()
    {
        using var env = new PoolEnvironment();
        env.Device("iPhone 17e");
        var h = NewHarness();
        h.Fake.List(E17, P17);
        var overrides = new MobileLaunchOptions { Device = "iPhone 17 Pro" };
        var prepared = await h.PrepareAsync(overrides: overrides);
        Assert.Equal(["U-17P"], prepared.ReservedResources);
        await h.StartAsync(prepared.Resources![0]);
        await h.OpenAsync(overrides);
        Assert.Equal("U-17P", h.Surface.BoundDevice.DeviceId);
        var refused = await Assert.ThrowsAsync<ConfigurationException>(() =>
            h.PrepareAsync(targetName: "other", overrides: overrides, reservedResources: prepared.ReservedResources!)
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
        var booted = h.Fake.Of("bootDevice");
        Assert.Single(booted);
        Assert.Equal(Platform.Ios, booted[0][0]);
        Assert.Equal("U-17P", booted[0][1]);
    }

    [Fact]
    public async Task Binds_the_one_device_E2E_DEVICE_names_over_a_configured_pool_or_the_booted_devices()
    {
        using var env = new PoolEnvironment();
        env.Device("iPhone 17 Pro");
        var configuredCases = new IReadOnlyList<string>?[] { new[] { "iPhone 17e", "iPad Pro 11-inch" }, null };
        foreach (var configured in configuredCases)
        {
            var h = NewHarness(new HarnessOptions { Device = configured });
            h.Fake.List(E17, P17);
            Assert.Equal(["U-17P"], Driven((await h.PrepareAsync(demand: 2)).Resources));
            await h.DisposeAsync();
        }

        env.Device(" ");
        var blank = NewHarness(new HarnessOptions { Device = ["iPhone 17e"] });
        blank.Fake.List(E17, P17);
        Assert.Equal(["U-17E"], Driven((await blank.PrepareAsync()).Resources));
    }

    [Fact]
    public async Task Discovers_every_booted_device_of_the_platform_when_no_device_is_named_and_binds_as_many_as_there_are()
    {
        using var env = new PoolEnvironment();
        var h = NewHarness();
        h.Fake.List(
            IosDevice("iPhone 17 Pro Max", booted: false),
            E17,
            P17,
            IosDevice("iPhone 15", kind: DeviceKind.Device, booted: false)
        );
        var prepared = await h.PrepareAsync(demand: 4);
        var list = h.Fake.Of("listDevices");
        Assert.Single(list);
        Assert.Equal(Platform.Ios, list[0][0]);
        Assert.Equal(["U-17E", "U-17P"], Driven(prepared.Resources));
    }

    [Fact]
    public async Task With_nothing_booted_boots_the_phone_on_the_newest_OS_before_a_tablet_or_a_TV()
    {
        using var env = new PoolEnvironment();
        var h = NewHarness();
        h.Fake.List(
            IosDevice("Apple TV 4K", kind: DeviceKind.Tv, osVersion: "27.0", booted: false),
            IosDevice("iPad Air", osVersion: "27.0", booted: false),
            IosDevice("iPhone 16", osVersion: "9.3", booted: false),
            IosDevice("iPhone 17", osVersion: "26.2", booted: false)
        );
        Assert.Equal(["iPhone 17"], Driven((await h.PrepareAsync(demand: 2)).Resources));
    }

    [Fact]
    public async Task Boots_a_virtual_device_rather_than_a_phone_out_of_reach_or_an_emulator_that_adb_lists_as_offline()
    {
        using var env = new PoolEnvironment();
        var phone = IosDevice("iPhone 18 Pro", id: "PHONE", kind: DeviceKind.Device, osVersion: "28.0", booted: false);
        var ios = NewHarness();
        ios.Fake.List(phone, IosDevice("iPhone 16", osVersion: "26.2", booted: false));
        Assert.Equal(["iPhone 16"], Driven((await ios.PrepareAsync()).Resources));

        var android = NewHarness(new HarnessOptions { Platform = Platform.Android });
        android.Fake.List(AndroidDevice("emulator-5554", booted: false), AndroidDevice("Pixel_9", booted: false));
        Assert.Equal(["Pixel_9"], Driven((await android.PrepareAsync()).Resources));

        var none = NewHarness();
        none.Fake.List(phone);
        var refused = await Assert.ThrowsAsync<ConfigurationException>(() => none.PrepareAsync());
        Assert.Equal("TEST_SETUP_FAILED", refused.Code);
        Assert.Contains("iPhone 18 Pro (PHONE) cannot be reached", refused.Message, StringComparison.Ordinal);
        Assert.Equal(["listDevices"], none.Fake.Methods());
    }

    [Fact]
    public async Task Says_what_the_driver_knows_when_no_device_is_here_or_none_has_the_configured_name()
    {
        using var env = new PoolEnvironment();
        var none = NewHarness();
        none.Fake.Respond("listDevices", () => new DeviceList { Devices = [], Warnings = ["adb was not found"] });
        var noDevice = await Assert.ThrowsAsync<ConfigurationException>(() => none.PrepareAsync());
        Assert.Equal("TEST_SETUP_FAILED", noDevice.Code);
        Assert.Matches(@"\Ano ios device is here to drive.*adb was not found\z", noDevice.Message);

        var typo = NewHarness(new HarnessOptions { Device = ["iPhone 71"] });
        typo.Fake.List(E17);
        var typoError = await Assert.ThrowsAsync<ConfigurationException>(() => typo.PrepareAsync());
        Assert.Equal("INVALID_CONFIG", typoError.Code);
        Assert.Equal(
            "mobile: no device is named \"iPhone 71\"; the ios devices here are iPhone 17e (U-17E)",
            typoError.Message
        );
    }

    [Fact]
    public async Task Locally_drives_the_first_booted_devices_and_logs_the_ones_it_leaves_alone()
    {
        using var env = new PoolEnvironment();
        foreach (var ci in new[] { "", "0", "false", "False" })
        {
            env.Ci(ci);
            var h = NewHarness();
            h.Fake.List(E17, P17);
            var notices = new Notices();
            var prepared = await h.PrepareAsync(onEvent: notices.OnEvent);
            Assert.Equal(["U-17E"], Driven(prepared.Resources));
            Assert.Equal("driving 1 ios device(s); not driving iPhone 17 Pro (U-17P)", notices.Lines[^1]);
            await h.DisposeAsync();
        }
    }

    [Fact]
    public async Task Reads_a_configured_entry_as_a_device_id_first_then_as_a_name_case_and_separators_aside_one_device_per_entry()
    {
        using var env = new PoolEnvironment();
        var h = NewHarness(
            new HarnessOptions
            {
                Platform = Platform.Android,
                Device = ["r58m12abcde", "Pixel_8", "pixel 8", "Pixel 9"],
            }
        );
        h.Fake.List(
            AndroidDevice("Pixel 8", id: "R58M12ABCDE"),
            AndroidDevice("Pixel 8", id: "1A2B3C4D"),
            AndroidDevice("Pixel 8", id: "5E6F7A8B", booted: false),
            AndroidDevice("Pixel_9", id: "emulator-5554")
        );
        Assert.Equal(
            ["R58M12ABCDE", "1A2B3C4D", "5E6F7A8B", "emulator-5554"],
            Driven((await h.PrepareAsync(demand: 4)).Resources)
        );
    }

    [Fact]
    public async Task Knows_an_iPhone_that_is_reserved_for_this_run_by_its_UDID_in_either_case()
    {
        using var env = new PoolEnvironment();
        var h = NewHarness(new HarnessOptions { Device = ["iPhone 17"] });
        h.Fake.List(IosDevice("iPhone 17", id: "00008150-001A2B3C4D5E6F70", kind: DeviceKind.Device));
        var refused = await Assert.ThrowsAsync<ConfigurationException>(() =>
            h.PrepareAsync(reservedResources: ["00008150-001a2b3c4d5e6f70"])
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", refused.Code);
    }

    [Fact]
    public async Task Lists_no_devices_for_a_target_that_names_its_device_by_simulator_UDID_or_emulator_serial()
    {
        using var env = new PoolEnvironment();
        (string Device, Platform Platform)[] cases = [("emulator-5556", Platform.Android), (HeldUdid, Platform.Ios)];
        foreach (var (device, platform) in cases)
        {
            var h = NewHarness(new HarnessOptions { Device = [device], Platform = platform });
            Assert.Equal([device], Driven((await h.PrepareAsync()).Resources));
            Assert.DoesNotContain("listDevices", h.Fake.Methods());
        }
    }

    [Theory]
    [InlineData("listDevices")]
    [InlineData("bootDevice")]
    public async Task Ends_the_run_when_listDevices_or_bootDevice_fails_without_trying_another_device(string method)
    {
        using var env = new PoolEnvironment();
        var h = NewHarness();
        h.Fake.List(E17, P17);
        h.Fake.Respond(method, () => throw new Refusal(DriverErrorCode.EngineFailure, "simctl failed"));
        var refused = await Assert.ThrowsAsync<EngineException>(() => h.PrepareAsync());
        Assert.Equal("ENGINE_FAILURE", refused.Code);
        Assert.Contains("simctl failed", refused.Message, StringComparison.Ordinal);
        Assert.Single(h.Fake.Of(method));
    }

    [Fact]
    [SlopwatchSuppress("SW003", "As upstream: the abort resolves the deferred and returns undefined")]
    public async Task Boots_the_devices_of_all_slots_at_once_and_lets_go_of_every_one_when_a_boot_fails()
    {
        using var env = new PoolEnvironment();
        var h = NewHarness(new HarnessOptions { Device = ["A", "B"] });
        h.Fake.List("A", "B");
        h.Fake.RespondAsync("bootDevice", async args =>
        {
            var id = args.Arg<string>(1);
            if (id == "B")
            {
                throw new Refusal(DriverErrorCode.EngineFailure, "simctl failed");
            }

            try
            {
                await Task.Delay(Timeout.Infinite, args.Call.Signal);
            }
#pragma warning disable CA1031 // As upstream's abort listener, which resolves the deferred and returns undefined.
            catch (OperationCanceledException) { }
#pragma warning restore CA1031
            return null;
        });
        var refused = await Assert.ThrowsAsync<EngineException>(() => h.PrepareAsync(demand: 2));
        Assert.Equal("ENGINE_FAILURE", refused.Code);
        Assert.Contains("simctl failed", refused.Message, StringComparison.Ordinal);
        Assert.Empty(h.Fake.Reserved);
    }

    [Fact]
    public async Task Is_cancelled_once_the_driver_is_done_with_the_boot_with_the_device_free_for_the_next_run()
    {
        using var env = new PoolEnvironment();
        var h = NewHarness(new HarnessOptions { Device = ["A"] });
        h.Fake.List("A");
        var booted = new Deferred<object?>();
        h.Fake.RespondAsync("bootDevice", () => booted.Promise);
        using var cancel = new CancellationTokenSource();
        var refused = CaptureFailure(h.PrepareAsync(signal: cancel.Token), h);
        await WaitFor(() => h.Fake.Methods().Contains("bootDevice"), "bootDevice was not called");
        cancel.Cancel();
        await Task.Delay(10);
        Assert.Equal(["A"], h.Fake.Reserved);
        booted.Resolve(null);
        var outcome = await refused;
        Assert.NotNull(outcome.Cause);
        Assert.Equal("CANCELLED", ((E2EException)outcome.Cause!).Code);
        Assert.Empty(outcome.Reserved);
    }

    [Fact]
    public async Task Lets_go_of_a_device_whose_reservation_ends_after_the_run_was_cancelled()
    {
        using var env = new PoolEnvironment();
        var h = NewHarness(new HarnessOptions { Device = ["A"] });
        h.Fake.List("A");
        var asked = new Deferred();
        var answered = new Deferred<object?>();
        h.Fake.RespondAsync("reserveDevice", () =>
        {
            asked.Resolve();
            return answered.Promise;
        });
        using var cancel = new CancellationTokenSource();
        var refused = CaptureFailure(h.PrepareAsync(signal: cancel.Token), h);
        await asked.Promise;
        cancel.Cancel();
        answered.Resolve(null);
        var outcome = await refused;
        Assert.NotNull(outcome.Cause);
        Assert.Equal("CANCELLED", ((E2EException)outcome.Cause!).Code);
        Assert.Empty(outcome.Reserved);
        Assert.DoesNotContain("bootDevice", h.Fake.Methods());
    }
}
