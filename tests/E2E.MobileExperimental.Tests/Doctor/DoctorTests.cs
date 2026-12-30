// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.State;
using E2E.MobileExperimental.Tests.Core.IosXctest;
using E2E.MobileExperimental.Tests.Helpers;

namespace E2E.MobileExperimental.Tests.Doctor;

/// <summary>Upstream's <c>describe('doctor')</c> of <c>doctor.test.ts</c>. In the pool collection, as it changes <c>E2E_DEVICE</c>.</summary>
[Collection("EnginePool")]
public sealed class DoctorTests : HarnessTestBase, IDisposable
{
    private const string SimulatorUdid = "0F5D8E2A-6B7C-4D3E-9A1B-2C3D4E5F6A7B";

    private const string PhoneUdid = "00008110-001A2B3C4D5E6F70";

    private static readonly DoctorCheck Toolchain = new()
    {
        Name = "Xcode",
        Status = DoctorStatus.Pass,
        Detail = "Xcode 27.0",
    };

    private static readonly EngineDoctorCheck ToolchainCheck = new("xcode", EngineDoctorStatus.Pass, "Xcode 27.0");

    private readonly string? _device = Environment.GetEnvironmentVariable("E2E_DEVICE");

    private readonly string _dir;

    public DoctorTests()
    {
        Environment.SetEnvironmentVariable("E2E_DEVICE", "");
        _dir = Directory.CreateTempSubdirectory("e2e-mobile-doctor-").FullName;
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("E2E_DEVICE", _device);
        Directory.Delete(_dir, recursive: true);
    }

    private Harness DoctorHarness(HarnessOptions options, IStateCommandRunner? runner = null)
    {
        var h = NewHarness(options, options.AppPath is null, runner ?? new FakePlutil());
        h.Fake.List(Simulator(SimulatorUdid, "iPhone 17"));
        h.Fake.Respond("doctor", a =>
        {
            var id = (string?)a.Args[1];
            var missing = id is not null && id != SimulatorUdid;
            var device = new DoctorCheck
            {
                Name = "device",
                Status = missing ? DoctorStatus.Fail : DoctorStatus.Pass,
                Detail = missing ? "No iOS device matches." : "1 iOS device available; 1 booted.",
                Hint = missing ? "Start or create a simulator." : "unused on a pass",
                OnDevice = true,
            };
            return new DoctorReport { Ok = !missing, Checks = [Toolchain, device] };
        });
        return h;
    }

    private static DeviceInfo Simulator(string id, string name) =>
        FakeDriver.DeviceInfoOf(Platform.Ios, id: id, name: name);

    private static DeviceInfo Phone(string id, string name) =>
        FakeDriver.DeviceInfoOf(Platform.Ios, id: id, name: name, kind: DeviceKind.Device);

    private static DoctorReport Report(params DoctorCheck[] checks) =>
        new() { Ok = checks.All(check => check.Status != DoctorStatus.Fail), Checks = checks };

    private static Task<IReadOnlyList<EngineDoctorCheck>> Run(
        Harness h,
        string projectRoot = Harness.ProjectRoot,
        CancellationToken signal = default
    ) =>
        h.Engine.Doctor!(
            new EngineDoctorInfo
            {
                TargetName = "ios",
                ProjectRoot = projectRoot,
                App = new EngineAppInfo(),
                Env = new Dictionary<string, string?>(StringComparer.Ordinal),
                Headed = false,
                OnEvent = _ => { },
                Signal = signal,
            }
        );

    private static async Task<EngineDoctorCheck> First(Harness h, string projectRoot) => (await Run(h, projectRoot))[0];

    private static EngineDoctorCheck AppPass(string message) => new("app-path", EngineDoctorStatus.Pass, message);

    private static EngineDoctorCheck AppFail(string message) => new("app-path", EngineDoctorStatus.Fail, message);

    [Fact]
    public async Task Reports_the_drivers_checks_with_the_hint_of_a_check_that_did_not_pass()
    {
        var h = DoctorHarness(new HarnessOptions());
        h.Fake.Respond("doctor", () => Report(
                Toolchain,
                new DoctorCheck
                {
                    Name = "iOS runner",
                    Status = DoctorStatus.Warn,
                    Detail = "The runner is not built.",
                    Hint = "It builds on the first run.",
                }
            ));
        Assert.Equal(
            [
                ToolchainCheck,
                new EngineDoctorCheck(
                    "ios-runner",
                    EngineDoctorStatus.Warn,
                    "The runner is not built. It builds on the first run."
                ),
            ],
            await Run(h)
        );
        var asked = Assert.Single(h.Fake.Of("doctor"));
        Assert.Equal([Platform.Ios, null], asked);
    }

    [Fact]
    public async Task Checks_each_configured_device_machine_checks_once_and_names_the_one_that_is_not_here()
    {
        var h = DoctorHarness(new HarnessOptions { Device = ["Gone", "iPhone 17"] });
        Assert.Equal(
            [
                new EngineDoctorCheck(
                    "device",
                    EngineDoctorStatus.Fail,
                    $"no device is named \"Gone\"; the ios devices here are iPhone 17 ({SimulatorUdid})"
                ),
                ToolchainCheck,
                new EngineDoctorCheck(
                    "device",
                    EngineDoctorStatus.Pass,
                    "\"iPhone 17\": 1 iOS device available; 1 booted."
                ),
            ],
            await Run(h)
        );
    }

    [Fact]
    public async Task Lists_no_device_when_each_one_it_names_is_apksims_which_needs_no_ADB_server()
    {
        var h = DoctorHarness(
            new HarnessOptions { Platform = Platform.Android, Device = ["apksim:demo", "apksim:other"] }
        );
        h.Fake.Respond("listDevices", () => throw new Refusal(DriverErrorCode.EngineFailure, "no ADB server answers"));
        h.Fake.Respond("doctor", () => Report(
                new DoctorCheck
                {
                    Name = "apksim",
                    Status = DoctorStatus.Pass,
                    Detail = "apksim answers",
                }
            ));
        Assert.Equal([new EngineDoctorCheck("apksim", EngineDoctorStatus.Pass, "apksim answers")], await Run(h));
    }

    [Fact]
    public async Task Checks_a_named_device_under_the_id_it_is_listed_with_and_under_its_name_when_listing_fails()
    {
        async Task<(IReadOnlyList<string?> Ids, IReadOnlyList<EngineDoctorCheck> Checks)> Asked(
            HarnessOptions options,
            Action<Harness> prepare
        )
        {
            var h = DoctorHarness(options);
            prepare(h);
            h.Fake.Respond("doctor", () => Report());
            var checks = await Run(h);
            return ([.. h.Fake.Of("doctor").Select(args => (string?)args[1])], checks);
        }

        var iphone = await Asked(new HarnessOptions { Device = ["00008030-001a2b3c0e12802e"] }, h =>
            h.Fake.List(Phone("00008030-001A2B3C0E12802E", "iPhone"))
        );
        Assert.Equal(["00008030-001A2B3C0E12802E"], iphone.Ids);

        var phones = await Asked(
            new HarnessOptions { Platform = Platform.Android, Device = ["emulator-5554", "Pixel 8"] },
            h =>
                h.Fake.List(
                    "emulator-5554",
                    FakeDriver.DeviceInfoOf(
                        Platform.Android,
                        id: "R58M12ABCDE",
                        name: "Pixel 8",
                        kind: DeviceKind.Device
                    )
                )
        );
        Assert.Equal(["emulator-5554", "R58M12ABCDE"], phones.Ids);

        var offline = await Asked(new HarnessOptions { Platform = Platform.Android, Device = ["R58M12ABCDE"] }, h =>
            h.Fake.Respond("listDevices", () => throw new InvalidOperationException("adb is missing"))
        );
        Assert.Equal(["R58M12ABCDE"], offline.Ids);
        var check = Assert.Single(offline.Checks);
        Assert.Equal(("devices", EngineDoctorStatus.Fail), (check.Id, check.Status));
        Assert.Contains("adb is missing", check.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Checks_the_build_appPath_names_instead_of_an_installed_app()
    {
        await File.WriteAllTextAsync(Path.Combine(_dir, "App.app"), "");
        var present = DoctorHarness(new HarnessOptions { AppPath = "App.app", BundleId = "com.example.app" });
        Assert.Equal(AppPass(Path.Combine(_dir, "App.app")), await First(present, _dir));

        var missing = DoctorHarness(new HarnessOptions { AppPath = "Missing.app" });
        var check = await First(missing, _dir);
        Assert.Equal(("app-path", EngineDoctorStatus.Fail), (check.Id, check.Status));
    }

    [Fact]
    public async Task Fails_when_an_iOS_app_is_a_device_build_iPhoneOS_for_a_simulator_target()
    {
        var appDir = WriteAppBundle("Device.app", InfoPlist("com.example.app", ["iPhoneOS"]));
        var h = DoctorHarness(new HarnessOptions { AppPath = "Device.app", BundleId = "com.example.app" });
        Assert.Equal(
            AppFail(
                $"app.appPath {appDir} is a device build (iPhoneOS); build for the simulator (-sdk iphonesimulator) or point app.appPath at a Debug-iphonesimulator build"
            ),
            await First(h, _dir)
        );
    }

    [Fact]
    public async Task Fails_when_CFBundleIdentifier_differs_from_app_bundleId_and_passes_when_app_bundleId_is_unset()
    {
        var appDir = WriteAppBundle("Mismatch.app", InfoPlist("com.example.other", ["iPhoneSimulator"]));
        var mismatch = DoctorHarness(new HarnessOptions { AppPath = "Mismatch.app", BundleId = "com.example.app" });
        Assert.Equal(
            AppFail(
                $"app.appPath {appDir} has CFBundleIdentifier com.example.other, but app.bundleId is com.example.app"
            ),
            await First(mismatch, _dir)
        );

        var unpinned = DoctorHarness(new HarnessOptions { AppPath = "Mismatch.app" });
        Assert.Equal(AppPass(appDir), await First(unpinned, _dir));
    }

    [Fact]
    public async Task Skips_the_iPhoneSimulator_platform_check_for_a_physical_iOS_device_target()
    {
        var appDir = WriteAppBundle("Phone.app", InfoPlist("com.example.app", ["iPhoneOS"]));
        var byUdid = DoctorHarness(
            new HarnessOptions
            {
                Device = [PhoneUdid],
                AppPath = "Phone.app",
                BundleId = "com.example.app",
            }
        );
        byUdid.Fake.List(Phone(PhoneUdid, "iPhone 15"));
        Assert.Equal(AppPass(appDir), await First(byUdid, _dir));
    }

    [Fact]
    public async Task Fails_when_an_iOS_app_is_a_simulator_build_and_a_target_is_a_phone_and_passes_it_when_the_target_is_unknown()
    {
        var appDir = WriteAppBundle("Sim.app", InfoPlist("com.example.app", ["iPhoneSimulator"]));
        async Task<EngineDoctorCheck> Checked(params string[] device)
        {
            var h = DoctorHarness(
                new HarnessOptions
                {
                    Device = device,
                    AppPath = "Sim.app",
                    BundleId = "com.example.app",
                }
            );
            h.Fake.List(Simulator(SimulatorUdid, "iPhone 17"), Phone(PhoneUdid, "My iPhone"));
            return await First(h, _dir);
        }

        var refused = AppFail(
            $"app.appPath {appDir} is a simulator build (iPhoneSimulator); build for the device (-sdk iphoneos) or point app.appPath at a Debug-iphoneos build"
        );
        Assert.Equal(refused, await Checked("My iPhone"));
        Assert.Equal(refused, await Checked("iPhone 17", "My iPhone"));
        Assert.Equal(AppPass(appDir), await Checked("iPhone 99"));
    }

    [Fact]
    public async Task Checks_the_device_E2E_DEVICE_names_and_the_build_for_it_over_the_configured_one()
    {
        var appDir = WriteAppBundle("Phone.app", InfoPlist("com.example.app", ["iPhoneOS"]));
        Environment.SetEnvironmentVariable("E2E_DEVICE", "My iPhone");
        var h = DoctorHarness(
            new HarnessOptions
            {
                Device = ["iPhone 17"],
                AppPath = "Phone.app",
                BundleId = "com.example.app",
            }
        );
        h.Fake.List(Simulator(SimulatorUdid, "iPhone 17"), Phone(PhoneUdid, "My iPhone"));
        Assert.Equal(AppPass(appDir), await First(h, _dir));
        var asked = Assert.Single(h.Fake.Of("doctor"));
        Assert.Equal([Platform.Ios, PhoneUdid], asked);
    }

    [Fact]
    public async Task Handles_missing_or_malformed_Info_plist_gracefully_without_crashing_doctor()
    {
        var missingDir = Directory.CreateDirectory(Path.Combine(_dir, "NoPlist.app")).FullName;
        var missing = DoctorHarness(new HarnessOptions { AppPath = "NoPlist.app", BundleId = "com.example.app" });
        Assert.Equal(AppPass(missingDir), await First(missing, _dir));

        var badBinDir = WriteAppBundle("BadBin.app", "bplist00corrupt");
        var badBin = DoctorHarness(new HarnessOptions { AppPath = "BadBin.app", BundleId = "com.example.app" });
        Assert.Equal(AppPass(badBinDir), await First(badBin, _dir));
    }

    [Fact]
    public async Task Skips_the_simulator_platform_check_when_the_devices_cannot_be_listed_unknown_target_kind()
    {
        var appDir = WriteAppBundle("UnknownTarget.app", InfoPlist("com.example.app", ["iPhoneOS"]));
        foreach (var device in new string[]?[] { ["iPhone 15"], null })
        {
            var h = DoctorHarness(
                new HarnessOptions
                {
                    Device = device,
                    AppPath = "UnknownTarget.app",
                    BundleId = "com.example.app",
                }
            );
            h.Fake.Respond("listDevices", () => throw new InvalidOperationException("unavailable"));
            Assert.Contains(AppPass(appDir), await Run(h, _dir));
        }
    }

    [Fact]
    public async Task Counts_a_tvOS_simulator_build_as_a_simulator_build_and_names_the_tvOS_SDK_for_a_tvOS_device_build()
    {
        var tvSimulator = WriteAppBundle("TvSim.app", InfoPlist("com.example.tv", ["AppleTVSimulator"]));
        var sim = DoctorHarness(new HarnessOptions { AppPath = "TvSim.app", BundleId = "com.example.tv" });
        Assert.Equal(AppPass(tvSimulator), await First(sim, _dir));

        var tvDevice = WriteAppBundle("TvDevice.app", InfoPlist("com.example.tv", ["AppleTVOS"]));
        var device = DoctorHarness(new HarnessOptions { AppPath = "TvDevice.app", BundleId = "com.example.tv" });
        Assert.Equal(
            AppFail(
                $"app.appPath {tvDevice} is a device build (AppleTVOS); build for the simulator (-sdk appletvsimulator) or point app.appPath at a Debug-appletvsimulator build"
            ),
            await First(device, _dir)
        );
    }

    [Fact]
    public async Task Skips_the_simulator_platform_check_when_the_booted_pool_is_ambiguous_simulator_and_physical_device()
    {
        var appDir = WriteAppBundle("Mixed.app", InfoPlist("com.example.app", ["iPhoneOS"]));
        var mixed = DoctorHarness(new HarnessOptions { AppPath = "Mixed.app", BundleId = "com.example.app" });
        mixed.Fake.List(Simulator(SimulatorUdid, "iPhone 17"), Phone(PhoneUdid, "iPhone 15"));
        Assert.Equal(AppPass(appDir), await First(mixed, _dir));
    }

    [Fact]
    public async Task Trusts_the_build_when_the_configured_device_is_not_in_the_inventory()
    {
        var appDir = WriteAppBundle("Unlisted.app", InfoPlist("com.example.app", ["iPhoneOS"]));
        var h = DoctorHarness(
            new HarnessOptions
            {
                Device = ["iPhone 99"],
                AppPath = "Unlisted.app",
                BundleId = "com.example.app",
            }
        );
        Assert.Equal(AppPass(appDir), await First(h, _dir));
    }

    [Fact]
    public async Task Stops_when_the_doctor_is_cancelled_while_it_reads_the_inventory()
    {
        WriteAppBundle("Cancelled.app", InfoPlist("com.example.app", ["iPhoneOS"]));
        var h = DoctorHarness(new HarnessOptions { AppPath = "Cancelled.app", BundleId = "com.example.app" });
        using var controller = new CancellationTokenSource();
        // The listing stays unanswered. Upstream's rejects, after its abort listener has already won; here a failed task could
        // finish before the wait sees the cancel.
        h.Fake.RespondAsync("listDevices", () =>
        {
            controller.Cancel();
            return new TaskCompletionSource<object?>().Task;
        });
        var error = await Assert.ThrowsAsync<EngineException>(() => Run(h, _dir, controller.Token));
        Assert.Equal("CANCELLED", error.Code);
        Assert.StartsWith("list devices ", error.Message, StringComparison.Ordinal);
    }

    [FactMac]
    public async Task Reads_an_XML_and_a_binary_Info_plist_with_the_plutil_of_this_Mac()
    {
        var appDir = WriteAppBundle(
            "Device.app",
            "<plist version=\"1.0\"><dict><key>CFBundleSupportedPlatforms</key><array><string>iPhoneOS</string></array><key>CFBundleName</key><string>Café</string></dict></plist>"
        );
        async Task<IReadOnlyList<EngineDoctorCheck>> Checked()
        {
            var h = DoctorHarness(
                new HarnessOptions
                {
                    Device = [PhoneUdid],
                    AppPath = "Device.app",
                    BundleId = "tea",
                },
                DefaultStateCommandRunner.Instance
            );
            h.Fake.List(Phone(PhoneUdid, "iPhone 15"), Simulator(SimulatorUdid, "iPhone 17"));
            var simulator = DoctorHarness(
                new HarnessOptions { AppPath = "Device.app", BundleId = "tea" },
                DefaultStateCommandRunner.Instance
            );
            return [await First(h, _dir), await First(simulator, _dir)];
        }

        async Task AssertRefusedAsync()
        {
            var checks = await Checked();
            Assert.Equal(AppFail($"app.appPath {appDir} has CFBundleName Café, but app.bundleId is tea"), checks[0]);
            Assert.Equal(("app-path", EngineDoctorStatus.Fail), (checks[1].Id, checks[1].Status));
            Assert.Contains("is a device build (iPhoneOS)", checks[1].Message, StringComparison.Ordinal);
        }

        await AssertRefusedAsync();
        using var convert = System.Diagnostics.Process.Start(
            "plutil",
            ["-convert", "binary1", Path.Combine(appDir, "Info.plist")]
        );
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            await convert.WaitForExitAsync(limit.Token);
        }
        finally
        {
            if (!convert.HasExited)
            {
                convert.Kill(entireProcessTree: true);
            }
        }

        Assert.Equal(0, convert.ExitCode);
        await AssertRefusedAsync();
    }

    [Fact]
    public async Task Compares_dotted_app_bundleId_against_CFBundleIdentifier_and_non_dotted_app_bundleId_case_insensitively_against_CFBundleDisplayName_or_CFBundleName()
    {
        var named = InfoPlist("dev.e2e.examples.swiftui", ["iPhoneSimulator"]);
        named["CFBundleName"] = "HelloApp";
        var appDir = WriteAppBundle(
            "SwiftUI.app",
            new Dictionary<string, object>(named) { ["CFBundleDisplayName"] = "With-SwiftUI" }
        );

        var byDisplayName = DoctorHarness(
            new HarnessOptions { AppPath = "SwiftUI.app", BundleId = "  with-swiftui  " }
        );
        Assert.Equal(AppPass(appDir), await First(byDisplayName, _dir));

        var rejectedBundleName = DoctorHarness(new HarnessOptions { AppPath = "SwiftUI.app", BundleId = "HelloApp" });
        Assert.Equal(
            AppFail($"app.appPath {appDir} has CFBundleDisplayName With-SwiftUI, but app.bundleId is HelloApp"),
            await First(rejectedBundleName, _dir)
        );

        var fallbackDir = WriteAppBundle("Fallback.APP", named);
        var byBundleName = DoctorHarness(new HarnessOptions { AppPath = "Fallback.APP", BundleId = "helloapp" });
        Assert.Equal(AppPass(fallbackDir), await First(byBundleName, _dir));
    }

    [Fact]
    public async Task Warns_that_the_app_was_not_checked_when_plutil_does_not_answer_for_one_of_its_keys()
    {
        var plist = InfoPlist("dev.e2e.examples.swiftui", ["iPhoneSimulator"]);
        plist["CFBundleDisplayName"] = "With-SwiftUI";
        plist["CFBundleName"] = "HelloApp";
        var appDir = WriteAppBundle("SwiftUI.app", plist);
        var h = DoctorHarness(
            new HarnessOptions { AppPath = "SwiftUI.app", BundleId = "with-swiftui" },
            new FakePlutil(unanswered: "CFBundleDisplayName")
        );
        Assert.Equal(
            new EngineDoctorCheck(
                "app-path",
                EngineDoctorStatus.Warn,
                $"app.appPath {appDir} was not checked against the target: plutil could not read its Info.plist (timed out)"
            ),
            await First(h, _dir)
        );
    }

    private string WriteAppBundle(string name, object plist)
    {
        var appDir = Directory.CreateDirectory(Path.Combine(_dir, name)).FullName;
        File.WriteAllText(Path.Combine(appDir, "Info.plist"), plist as string ?? JsonSerializer.Serialize(plist));
        return appDir;
    }

    private static Dictionary<string, object> InfoPlist(string bundleId, string[] platforms) =>
        new(StringComparer.Ordinal) { ["CFBundleIdentifier"] = bundleId, ["CFBundleSupportedPlatforms"] = platforms };

    /// <summary>Upstream's <c>plutil</c>: a runner that reads a JSON <c>Info.plist</c>, as on a Mac.</summary>
    private sealed class FakePlutil(string? unanswered = null) : IStateCommandRunner
    {
        public string HostPlatform => "darwin";

        public async Task<CommandTextResult> ExecTextAsync(
            string file,
            IReadOnlyList<string> args,
            CommandExecOptions options
        )
        {
            var (key, format) = (args[1], args[2]);
            if (key == unanswered)
            {
                throw new TimeoutException("timed out");
            }

            try
            {
                using var document = JsonDocument.Parse(await File.ReadAllTextAsync(args[^1], options.Signal));
                if (document.RootElement.TryGetProperty(key, out var value))
                {
                    var text = format == "json" ? value.GetRawText() : value.GetString();
                    return new CommandTextResult(0, $"{text}\n", "");
                }
            }
            catch (Exception error) when (error is IOException or JsonException)
            {
                return new CommandTextResult(1, "Could not extract value", "");
            }

            return new CommandTextResult(1, "Could not extract value", "");
        }

        public Task<CommandBufferResult> ExecBufferAsync(
            string file,
            IReadOnlyList<string> args,
            CommandExecOptions options
        ) => throw new NotSupportedException();

        public Task<CommandTextResult> ExecWithStdinAsync(
            string file,
            IReadOnlyList<string> args,
            byte[] stdin,
            CommandExecOptions options
        ) => throw new NotSupportedException();

        public Task<byte[]?> BackupSqliteAsync(string dbPath, CommandExecOptions options) =>
            throw new NotSupportedException();
    }
}
