// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Mobile.Tests.Doctor;

/// <summary>
/// <c>describe('doctor')</c> of upstream <c>packages/mobile/tests/unit/doctor.test.ts</c>: <c>e2e doctor</c> for a mobile target over a
/// scripted client. agent-device's doctor per configured device, mapped to e2e checks, and the build check.
/// </summary>
public sealed class DoctorTests : IDisposable
{
    private static readonly JsonArray Machine =
    [
        Check("agent-device", "pass", "agent-device 0.21.35"),
        Check("toolchain", "pass", "Apple toolchain: Xcode 27.0."),
        Check("session", "info", "No active session."),
        Check("metro", "fail", "React Native dev server is not reachable."),
    ];

    internal const string SimulatorUdid = "0F5D8E2A-6B7C-4D3E-9A1B-2C3D4E5F6A7B";

    private const string DeviceUdid = "00008110-001A2B3C4D5E6F70";

    private string? _dir;

    public void Dispose()
    {
        if (_dir is not null)
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private static JsonArray Inventory(params (string Name, string Id, string Kind)[] entries) =>
        [.. entries.Select(entry => (JsonNode)InventoryEntry(entry.Name, entry.Id, entry.Kind))];

    private static JsonObject InventoryEntry(string name, string id, string kind, string? claimedBy = null)
    {
        var entry = new JsonObject
        {
            ["platform"] = "ios",
            ["id"] = id,
            ["name"] = name,
            ["kind"] = kind,
            ["booted"] = true,
        };
        if (claimedBy is not null)
        {
            entry["claimedBy"] = new JsonObject { ["session"] = claimedBy };
        }

        return entry;
    }

    private string NewDir() => _dir = Directory.CreateTempSubdirectory("e2e-mobile-doctor-").FullName;

    private static string WriteAppBundle(string root, string name, byte[] plist)
    {
        var appDir = Path.Combine(root, name);
        Directory.CreateDirectory(appDir);
        File.WriteAllBytes(Path.Combine(appDir, "Info.plist"), plist);
        return appDir;
    }

    internal static string WriteAppBundle(string root, string name, string plist) =>
        WriteAppBundle(root, name, Encoding.UTF8.GetBytes(plist));

    internal static string XmlPlist(string bundleId, params string[] platforms) =>
        $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
              <key>CFBundleIdentifier</key>
              <string>{bundleId}</string>
              <key>CFBundleSupportedPlatforms</key>
              <array>{string.Concat(platforms.Select(platform => $"<string>{platform}</string>"))}</array>
            </dict>
            </plist>
            """;

    private static EngineDoctorCheck AppPath(EngineDoctorStatus status, string message) =>
        new("app-path", status, message);

    private async Task<EngineDoctorCheck> BuildCheck(Harness harness, string dir, CancellationToken token = default) =>
        (await harness.Engine.DoctorAsync(Info(harness, dir), token))[0];

    private static byte[] Trailer(int offsetIntSize, int objectRefSize, long objects, long top, long offsetTable)
    {
        var trailer = new byte[32];
        trailer[6] = (byte)offsetIntSize;
        trailer[7] = (byte)objectRefSize;
        BinaryPrimitives.WriteInt64BigEndian(trailer.AsSpan(8), objects);
        BinaryPrimitives.WriteInt64BigEndian(trailer.AsSpan(16), top);
        BinaryPrimitives.WriteInt64BigEndian(trailer.AsSpan(24), offsetTable);
        return trailer;
    }

    private static byte[] Concat(params IEnumerable<byte[]> parts) => [.. parts.SelectMany(part => part)];

    private static readonly byte[] Magic = Encoding.ASCII.GetBytes("bplist00");

    /// <summary>Encodes a small string/string-array dictionary as a valid <c>bplist00</c> binary plist.</summary>
    private static byte[] BinaryPlistDict(params (string Key, object Value)[] entries)
    {
        var objects = new List<byte[]>();
        int AddObject(byte[] bytes)
        {
            objects.Add(bytes);
            return objects.Count - 1;
        }

        int AddString(string value)
        {
            var raw = Encoding.ASCII.GetBytes(value);
            if (raw.Length < 0x0f)
            {
                return AddObject([(byte)(0x50 | raw.Length), .. raw]);
            }

            byte[] length =
                raw.Length <= 0xff ? [0x10, (byte)raw.Length] : [0x11, (byte)(raw.Length >> 8), (byte)raw.Length];
            return AddObject([0x5f, .. length, .. raw]);
        }

        var keyRefs = entries.Select(entry => AddString(entry.Key)).ToList();
        var valRefs = entries
            .Select(entry =>
            {
                if (entry.Value is string text)
                {
                    return AddString(text);
                }

                var itemRefs = ((string[])entry.Value).Select(AddString).ToList();
                return AddObject([(byte)(0xa0 | itemRefs.Count), .. itemRefs.Select(item => (byte)item)]);
            })
            .ToList();
        var top = AddObject([
            (byte)(0xd0 | entries.Length),
            .. keyRefs.Select(item => (byte)item),
            .. valRefs.Select(item => (byte)item),
        ]);

        var offsets = new List<int>();
        var cursor = 8;
        foreach (var bytes in objects)
        {
            offsets.Add(cursor);
            cursor += bytes.Length;
        }

        var offsetIntSize = cursor <= 0xff ? 1 : 2;
        var table = new byte[offsets.Count * offsetIntSize];
        for (var i = 0; i < offsets.Count; i++)
        {
            if (offsetIntSize == 1)
            {
                table[i] = (byte)offsets[i];
            }
            else
            {
                BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(i * 2), (ushort)offsets[i]);
            }
        }

        return Concat([Magic, .. objects, table, Trailer(offsetIntSize, 1, objects.Count, top, cursor)]);
    }

    private static JsonObject Check(string id, string status, string summary, string? hint = null)
    {
        var check = new JsonObject
        {
            ["id"] = id,
            ["status"] = status,
            ["summary"] = summary,
        };
        if (hint is not null)
        {
            check["hint"] = hint;
        }

        return check;
    }

    /// <summary>A harness whose doctor answers per selected device: found when its name is in <paramref name="known"/>.</summary>
    internal static Harness DoctorHarness(
        Func<MobileOptions, MobileOptions>? configure = null,
        Func<MobileAppDeclaration, MobileAppDeclaration>? app = null,
        Func<CancellationToken, Task>? startDaemon = null,
        params string[] known
    )
    {
        var harness = Harness.Create(configure, true, app, startDaemon: startDaemon);
        // agent-device's inventory: one booted iPhone simulator, so the build check knows the target drives simulators.
        harness.Fake.Respond(DeviceMethods.DevicesList, _ => Inventory(("iPhone 17", SimulatorUdid, "simulator")));
        harness.Fake.Respond(DeviceMethods.CommandDoctor, args =>
        {
            var device = args?["device"]?.GetValue<string>();
            var targetApp = args?["targetApp"]?.GetValue<string>();
            var found = device is null || known.Contains(device);
            var checks = new JsonArray([.. Machine.Select(item => item!.DeepClone())]);
            if (found)
            {
                checks.Add(Check("ios-runner-cache", "pass", "iOS runner artifact cached."));
                checks.Add(Check("device", "pass", "1 iOS device available; 1 booted."));
            }
            else
            {
                checks.Add(Check("device", "fail", "No iOS devices found.", "Start or create a simulator."));
            }

            if (targetApp is not null && found)
            {
                checks.Add(
                    device is null
                        ? Check("target-app-device", "fail", "Target app check needs one booted device; 4 matched.")
                        : Check("target-app", "pass", $"Target app is launchable: {targetApp}")
                );
            }

            return new JsonObject { ["status"] = found ? "pass" : "fail", ["checks"] = checks };
        });
        return harness;
    }

    private static JsonArray Listed(
        params (string Platform, string Id, string Name, string Kind, bool Booted)[] devices
    ) =>
        [
            .. devices.Select(device =>
                (JsonNode?)
                    new JsonObject
                    {
                        ["platform"] = device.Platform,
                        ["id"] = device.Id,
                        ["name"] = device.Name,
                        ["kind"] = device.Kind,
                        ["booted"] = device.Booted,
                    }
            ),
        ];

    internal static EngineDoctorInfo Info(Harness harness, string? projectRoot = null) =>
        new()
        {
            TargetName = "ios-simulator",
            ProjectRoot = projectRoot ?? Harness.ProjectRoot,
            App = new EngineAppInfo { BundleId = harness.App.BundleId, AppPath = harness.App.AppPath },
            Env = new Dictionary<string, string?>(),
            Headed = false,
            OnEvent = _ => { },
        };

    internal const string DaemonVersion = "0.22.11";
    internal const string ClientVersion = "0.22.9";
    internal const string StopCommand = "agent-device daemon stop";

    /// <summary>Upstream's <c>versionConflict()</c>.</summary>
    internal static AgentDeviceError VersionConflict() =>
        new(
            "COMMAND_FAILED",
            "The running daemon cannot serve this client.",
            new Dictionary<string, object?>
            {
                ["reason"] = "daemon-incompatible",
                ["daemon"] = new Dictionary<string, object?> { ["pid"] = 123, ["version"] = DaemonVersion },
                ["client"] = new Dictionary<string, object?> { ["version"] = ClientVersion },
                ["hint"] = $"Stop it with {StopCommand} --state-dir /shared/agent-device, then retry.",
            }
        );

    [Fact]
    public async Task Still_checks_the_app_path_when_the_running_daemon_cannot_serve_this_client()
    {
        const string AppPathName = "Missing.app";
        var h = DoctorHarness(
            app: app => app with { AppPath = AppPathName },
            startDaemon: _ => Task.FromException(VersionConflict())
        );
        var checks = await h.Engine.DoctorAsync(Info(h), CancellationToken.None);
        Assert.Equal(2, checks.Count);
        Assert.Equal(("daemon-version", EngineDoctorStatus.Fail), (checks[0].Id, checks[0].Status));
        Assert.Equal(("app-path", EngineDoctorStatus.Fail), (checks[1].Id, checks[1].Status));
        Assert.Contains($"{AppPathName} does not exist", checks[1].Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reports_a_daemon_startup_failure_as_an_actionable_agent_device_check_naming_macOS_when_iOS_runs_on_Windows()
    {
        var h = DoctorHarness(
            configure: options => options with { Platform = MobilePlatform.Android },
            startDaemon: _ => Task.FromException(new InvalidOperationException("socket refused"))
        );
        Assert.Equal(
            [
                new EngineDoctorCheck(
                    "agent-device",
                    EngineDoctorStatus.Fail,
                    "agent-device daemon failed to start: socket refused; try \"npx agent-device daemon stop\" and re-run \"e2e doctor\""
                ),
            ],
            await h.Engine.DoctorAsync(Info(h), CancellationToken.None)
        );

        var ios = DoctorHarness(startDaemon: _ => Task.FromException(new InvalidOperationException("xcrun not found")));
        ios.Engine.Runtime.StateRunner = new ScriptedRunner
        {
            HostPlatform = "win32",
            ExecText = (_, _, _) => throw new InvalidOperationException("doctor runs no command"),
            ExecBuffer = (_, _, _) => throw new InvalidOperationException("doctor runs no command"),
            ExecWithStdin = (_, _, _, _) => throw new InvalidOperationException("doctor runs no command"),
            BackupSqlite = (_, _) => throw new InvalidOperationException("doctor runs no command"),
        };
        var check = Assert.Single(await ios.Engine.DoctorAsync(Info(ios), CancellationToken.None));
        Assert.Equal(("agent-device", EngineDoctorStatus.Fail), (check.Id, check.Status));
        Assert.Contains(
            "local iOS simulators require macOS (this machine is win32)",
            check.Message,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Maps_agent_device_findings_dropping_evidence_Metro_and_an_app_check_with_no_single_booted_device()
    {
        var harness = DoctorHarness();
        Assert.Equal(
            [
                new EngineDoctorCheck("agent-device", EngineDoctorStatus.Pass, "agent-device 0.21.35"),
                new EngineDoctorCheck("toolchain", EngineDoctorStatus.Pass, "Apple toolchain: Xcode 27.0."),
                new EngineDoctorCheck("ios-runner-cache", EngineDoctorStatus.Pass, "iOS runner artifact cached."),
                new EngineDoctorCheck("device", EngineDoctorStatus.Pass, "1 iOS device available; 1 booted."),
            ],
            await harness.Engine.DoctorAsync(Info(harness), CancellationToken.None)
        );
        JsonAssert.Args(
            """{"platform":"ios","targetApp":"Settings"}""",
            harness.Fake.LastArgs(DeviceMethods.CommandDoctor)
        );
        Assert.Equal(["e2e-doctor"], harness.Sessions);
    }

    [Fact]
    public async Task Checks_each_configured_device_machine_checks_once_and_names_the_device_it_found_missing()
    {
        var harness = DoctorHarness(options => options with { Devices = ["Gone", "iPhone 17"] }, known: "iPhone 17");
        Assert.Equal(
            [
                new EngineDoctorCheck("agent-device", EngineDoctorStatus.Pass, "agent-device 0.21.35"),
                new EngineDoctorCheck("toolchain", EngineDoctorStatus.Pass, "Apple toolchain: Xcode 27.0."),
                new EngineDoctorCheck(
                    "device",
                    EngineDoctorStatus.Fail,
                    "\"Gone\": No iOS devices found. Start or create a simulator."
                ),
                new EngineDoctorCheck("ios-runner-cache", EngineDoctorStatus.Pass, "iOS runner artifact cached."),
                new EngineDoctorCheck(
                    "device",
                    EngineDoctorStatus.Pass,
                    "\"iPhone 17\": 1 iOS device available; 1 booted."
                ),
                new EngineDoctorCheck(
                    "target-app",
                    EngineDoctorStatus.Pass,
                    "\"iPhone 17\": Target app is launchable: Settings"
                ),
            ],
            await harness.Engine.DoctorAsync(Info(harness), CancellationToken.None)
        );
    }

    [Fact]
    public async Task Selects_a_device_by_UDID()
    {
        const string Udid = "78D5CEB4-D3A1-48E2-9AFD-6F8A99A824DA";
        var harness = DoctorHarness(options => options with { Device = Udid });
        await harness.Engine.DoctorAsync(Info(harness), CancellationToken.None);
        JsonAssert.Args(
            $$"""{"platform":"ios","udid":"{{Udid}}","targetApp":"Settings"}""",
            harness.Fake.LastArgs(DeviceMethods.CommandDoctor)
        );
    }

    [Fact]
    public async Task Checks_a_phone_named_by_its_UDID_or_adb_serial_under_that_id_as_prepare_binds_it_and_keeps_a_name_when_listing_fails()
    {
        var iphone = DoctorHarness(options => options with { Device = "00008030-001a2b3c0e12802e" });
        iphone.Fake.Respond(DeviceMethods.DevicesList, _ =>
            Listed(("ios", "00008030-001A2B3C0E12802E", "iPhone", "device", true))
        );
        await iphone.Engine.DoctorAsync(Info(iphone), CancellationToken.None);
        var iphoneArgs = iphone.Fake.LastArgs(DeviceMethods.CommandDoctor);
        Assert.Equal("ios", iphoneArgs?["platform"]?.GetValue<string>());
        Assert.Equal("00008030-001A2B3C0E12802E", iphoneArgs?["udid"]?.GetValue<string>());
        Assert.False(iphoneArgs?.ContainsKey("device"));

        var phones = DoctorHarness(options =>
            options with
            {
                Platform = MobilePlatform.Android,
                Devices = ["R58M12ABCDE", "Pixel 8"],
            }
        );
        phones.Fake.Respond(DeviceMethods.DevicesList, _ =>
            Listed(("android", "R58M12ABCDE", "Pixel 8", "device", true))
        );
        await phones.Engine.DoctorAsync(Info(phones), CancellationToken.None);
        var checkedAs = phones
            .Fake.Calls.Where(call => call.Method == DeviceMethods.CommandDoctor)
            .Select(call => call.Args)
            .ToList();
        Assert.Equal(2, checkedAs.Count);
        Assert.Equal("android", checkedAs[0]?["platform"]?.GetValue<string>());
        Assert.Equal("R58M12ABCDE", checkedAs[0]?["serial"]?.GetValue<string>());
        Assert.Equal("android", checkedAs[1]?["platform"]?.GetValue<string>());
        Assert.Equal("Pixel 8", checkedAs[1]?["device"]?.GetValue<string>());

        // Without a listing, agent-device's doctor reports what it could not reach; the check runs under the name.
        var offline = DoctorHarness(options =>
            options with
            {
                Platform = MobilePlatform.Android,
                Device = "R58M12ABCDE",
            }
        );
        offline.Fake.Respond(DeviceMethods.DevicesList, _ => throw new InvalidOperationException("adb is missing"));
        await offline.Engine.DoctorAsync(Info(offline), CancellationToken.None);
        var offlineArgs = offline.Fake.LastArgs(DeviceMethods.CommandDoctor);
        Assert.Equal("android", offlineArgs?["platform"]?.GetValue<string>());
        Assert.Equal("R58M12ABCDE", offlineArgs?["device"]?.GetValue<string>());
    }

    [Fact]
    public async Task Checks_the_build_appPath_names_instead_of_an_installed_app()
    {
        _dir = Directory.CreateTempSubdirectory("e2e-mobile-doctor-").FullName;
        File.WriteAllText(Path.Combine(_dir, "App.app"), "");
        var present = DoctorHarness(app: _ => new MobileAppDeclaration
        {
            AppPath = "App.app",
            BundleId = "com.example.app",
        });
        var checks = await present.Engine.DoctorAsync(Info(present, _dir), CancellationToken.None);
        Assert.Equal(
            new EngineDoctorCheck("app-path", EngineDoctorStatus.Pass, Path.Combine(_dir, "App.app")),
            checks[0]
        );
        Assert.False(present.Fake.LastArgs(DeviceMethods.CommandDoctor)!.ContainsKey("targetApp"));

        var missing = DoctorHarness(app: _ => new MobileAppDeclaration { AppPath = "Missing.app" });
        var failed = (await missing.Engine.DoctorAsync(Info(missing, _dir), CancellationToken.None))[0];
        Assert.Equal(("app-path", EngineDoctorStatus.Fail), (failed.Id, failed.Status));
    }

    [Fact]
    public async Task Skips_the_device_and_the_build_for_a_providers_leases_without_calling_agent_device()
    {
        var harness = DoctorHarness(
            options => options with { Provider = new CloudProvider() },
            app: _ => new MobileAppDeclaration { AppPath = "hosted.app" }
        );
        Assert.Equal(
            [
                new EngineDoctorCheck(
                    "device",
                    EngineDoctorStatus.Skip,
                    "devices and the build come from the \"cloud\" provider"
                ),
            ],
            await harness.Engine.DoctorAsync(Info(harness), CancellationToken.None)
        );
        Assert.Empty(harness.Fake.Methods());
    }

    [Fact]
    public async Task Passes_an_iOS_simulator_app_with_matching_XML_Info_plist()
    {
        var dir = NewDir();
        var appDir = WriteAppBundle(dir, "Simulator.app", XmlPlist("com.example.app", "iPhoneSimulator"));
        var harness = DoctorHarness(app: _ => new MobileAppDeclaration
        {
            AppPath = "Simulator.app",
            BundleId = "com.example.app",
        });
        Assert.Equal(AppPath(EngineDoctorStatus.Pass, appDir), await BuildCheck(harness, dir));
    }

    [Fact]
    public async Task Passes_an_iOS_simulator_app_with_matching_binary_bplist00_Info_plist()
    {
        var dir = NewDir();
        var appDir = WriteAppBundle(
            dir,
            "BinarySim.app",
            BinaryPlistDict(
                ("CFBundleIdentifier", "com.example.app"),
                ("CFBundleSupportedPlatforms", new[] { "iPhoneSimulator" })
            )
        );
        var harness = DoctorHarness(app: _ => new MobileAppDeclaration
        {
            AppPath = "BinarySim.app",
            BundleId = "com.example.app",
        });
        Assert.Equal(AppPath(EngineDoctorStatus.Pass, appDir), await BuildCheck(harness, dir));
    }

    [Fact]
    public async Task Fails_when_an_iOS_app_is_a_device_build_iPhoneOS_for_a_simulator_target()
    {
        var dir = NewDir();
        var appDir = WriteAppBundle(dir, "Device.app", XmlPlist("com.example.app", "iPhoneOS"));
        var harness = DoctorHarness(app: _ => new MobileAppDeclaration
        {
            AppPath = "Device.app",
            BundleId = "com.example.app",
        });
        Assert.Equal(
            AppPath(
                EngineDoctorStatus.Fail,
                $"app.appPath {appDir} is a device build (iPhoneOS); build for the simulator (-sdk iphonesimulator) or point app.appPath at a Debug-iphonesimulator build"
            ),
            await BuildCheck(harness, dir)
        );
    }

    [Fact]
    public async Task Fails_when_a_binary_bplist00_app_is_a_device_build_iPhoneOS()
    {
        var dir = NewDir();
        var appDir = WriteAppBundle(
            dir,
            "BinaryDevice.app",
            BinaryPlistDict(
                ("CFBundleIdentifier", "com.example.app"),
                ("CFBundleSupportedPlatforms", new[] { "iPhoneOS" })
            )
        );
        var harness = DoctorHarness(app: _ => new MobileAppDeclaration
        {
            AppPath = "BinaryDevice.app",
            BundleId = "com.example.app",
        });
        var check = await BuildCheck(harness, dir);
        Assert.Equal(EngineDoctorStatus.Fail, check.Status);
        Assert.Contains("is a device build (iPhoneOS)", check.Message);
        Assert.Contains(appDir, check.Message);
    }

    [Fact]
    public async Task Fails_when_CFBundleIdentifier_differs_from_app_bundleId_and_passes_when_app_bundleId_is_unset()
    {
        var dir = NewDir();
        var appDir = WriteAppBundle(dir, "Mismatch.app", XmlPlist("com.example.other", "iPhoneSimulator"));
        var mismatch = DoctorHarness(app: _ => new MobileAppDeclaration
        {
            AppPath = "Mismatch.app",
            BundleId = "com.example.app",
        });
        Assert.Equal(
            AppPath(
                EngineDoctorStatus.Fail,
                $"app.appPath {appDir} has CFBundleIdentifier com.example.other, but app.bundleId is com.example.app"
            ),
            await BuildCheck(mismatch, dir)
        );

        var unpinned = DoctorHarness(app: _ => new MobileAppDeclaration { AppPath = "Mismatch.app" });
        var unpinnedInfo = Info(unpinned, dir) with { App = new EngineAppInfo { AppPath = "Mismatch.app" } };
        Assert.Equal(
            AppPath(EngineDoctorStatus.Pass, appDir),
            (await unpinned.Engine.DoctorAsync(unpinnedInfo, CancellationToken.None))[0]
        );
    }

    [Fact]
    public async Task Skips_the_iPhoneSimulator_platform_check_for_physical_iOS_device_targets()
    {
        var dir = NewDir();
        var appDir = WriteAppBundle(dir, "Phone.app", XmlPlist("com.example.app", "iPhoneOS"));
        foreach (var device in new[] { DeviceUdid, "iPhone 15" })
        {
            var harness = DoctorHarness(
                options => options with { Device = device },
                app: _ => new MobileAppDeclaration { AppPath = "Phone.app", BundleId = "com.example.app" }
            );
            harness.Fake.Respond(DeviceMethods.DevicesList, _ => Inventory(("iPhone 15", DeviceUdid, "device")));
            Assert.Equal(AppPath(EngineDoctorStatus.Pass, appDir), await BuildCheck(harness, dir));
        }
    }

    [Fact]
    public async Task Handles_missing_or_malformed_Info_plist_gracefully_without_crashing_doctor()
    {
        var dir = NewDir();
        var missingDir = Path.Combine(dir, "NoPlist.app");
        Directory.CreateDirectory(missingDir);
        var badXmlDir = WriteAppBundle(dir, "BadXml.app", "<plist><dict><key>CFBundleIdentifier</plist>");
        var badBinDir = WriteAppBundle(dir, "BadBin.app", Encoding.ASCII.GetBytes("bplist00corrupt"));
        foreach (
            var (name, expected) in new[]
            {
                ("NoPlist.app", missingDir),
                ("BadXml.app", badXmlDir),
                ("BadBin.app", badBinDir),
            }
        )
        {
            var harness = DoctorHarness(app: _ => new MobileAppDeclaration
            {
                AppPath = name,
                BundleId = "com.example.app",
            });
            Assert.Equal(AppPath(EngineDoctorStatus.Pass, expected), await BuildCheck(harness, dir));
        }
    }

    [Fact]
    public async Task Skips_the_simulator_platform_check_when_devices_list_fails_unknown_target_kind()
    {
        var dir = NewDir();
        var appDir = WriteAppBundle(dir, "UnknownTarget.app", XmlPlist("com.example.app", "iPhoneOS"));
        var harness = DoctorHarness(
            options => options with { Device = "iPhone 15" },
            app: _ => new MobileAppDeclaration { AppPath = "UnknownTarget.app", BundleId = "com.example.app" }
        );
        harness.Fake.Respond(DeviceMethods.DevicesList, _ => throw new InvalidOperationException("daemon unavailable"));
        Assert.Equal(AppPath(EngineDoctorStatus.Pass, appDir), await BuildCheck(harness, dir));
    }

    [Fact]
    public async Task Counts_a_tvOS_simulator_build_as_a_simulator_build_and_names_the_tvOS_SDK_for_a_tvOS_device_build()
    {
        var dir = NewDir();
        var tvSimulator = WriteAppBundle(dir, "TvSim.app", XmlPlist("com.example.tv", "AppleTVSimulator"));
        var sim = DoctorHarness(app: _ => new MobileAppDeclaration
        {
            AppPath = "TvSim.app",
            BundleId = "com.example.tv",
        });
        Assert.Equal(AppPath(EngineDoctorStatus.Pass, tvSimulator), await BuildCheck(sim, dir));

        var tvDevice = WriteAppBundle(dir, "TvDevice.app", XmlPlist("com.example.tv", "AppleTVOS"));
        var device = DoctorHarness(app: _ => new MobileAppDeclaration
        {
            AppPath = "TvDevice.app",
            BundleId = "com.example.tv",
        });
        Assert.Equal(
            AppPath(
                EngineDoctorStatus.Fail,
                $"app.appPath {tvDevice} is a device build (AppleTVOS); build for the simulator (-sdk appletvsimulator) or point app.appPath at a Debug-appletvsimulator build"
            ),
            await BuildCheck(device, dir)
        );
    }

    [Fact]
    public async Task Skips_the_simulator_platform_check_when_the_booted_pool_is_ambiguous_mixed_simulator_and_physical_device_or_all_claimed()
    {
        var dir = NewDir();
        var appDir = WriteAppBundle(dir, "Mixed.app", XmlPlist("com.example.app", "iPhoneOS"));
        JsonArray[] inventories =
        [
            [
                InventoryEntry("iPhone 17", SimulatorUdid, "simulator"),
                InventoryEntry("iPhone 15", DeviceUdid, "device"),
            ],
            [InventoryEntry("iPhone 17", SimulatorUdid, "simulator", "other-run")],
        ];
        foreach (var inventory in inventories)
        {
            var harness = DoctorHarness(app: _ => new MobileAppDeclaration
            {
                AppPath = "Mixed.app",
                BundleId = "com.example.app",
            });
            harness.Fake.Respond(DeviceMethods.DevicesList, _ => inventory.DeepClone());
            Assert.Equal(AppPath(EngineDoctorStatus.Pass, appDir), await BuildCheck(harness, dir));
        }
    }

    [Fact]
    public async Task Passes_a_plist_nested_past_the_parser_stack_as_malformed_instead_of_failing_doctor()
    {
        var dir = NewDir();
        var appDir = WriteAppBundle(
            dir,
            "Deep.app",
            $"""<?xml version="1.0"?><plist><dict><key>a</key>{string.Concat(Enumerable.Repeat("<array>", 200_000))}</dict></plist>"""
        );
        var harness = DoctorHarness(app: _ => new MobileAppDeclaration
        {
            AppPath = "Deep.app",
            BundleId = "com.example.app",
        });
        Assert.Equal(AppPath(EngineDoctorStatus.Pass, appDir), await BuildCheck(harness, dir));
    }

    [Fact]
    public async Task Trusts_the_build_when_the_configured_device_is_not_in_the_inventory()
    {
        var dir = NewDir();
        var appDir = WriteAppBundle(dir, "Unlisted.app", XmlPlist("com.example.app", "iPhoneOS"));
        var harness = DoctorHarness(
            options => options with { Device = "iPhone 99" },
            app: _ => new MobileAppDeclaration { AppPath = "Unlisted.app", BundleId = "com.example.app" }
        );
        Assert.Equal(AppPath(EngineDoctorStatus.Pass, appDir), await BuildCheck(harness, dir));
    }

    [Fact]
    public async Task Stops_when_the_doctor_is_cancelled_while_it_reads_the_inventory()
    {
        var dir = NewDir();
        WriteAppBundle(dir, "Cancelled.app", XmlPlist("com.example.app", "iPhoneOS"));
        var harness = DoctorHarness(app: _ => new MobileAppDeclaration
        {
            AppPath = "Cancelled.app",
            BundleId = "com.example.app",
        });
        using var cancellation = new CancellationTokenSource();
        harness.Fake.Respond(DeviceMethods.DevicesList, _ =>
        {
            cancellation.Cancel();
            throw new OperationCanceledException("aborted");
        });
        var error = await Assert.ThrowsAsync<EngineException>(() =>
            harness.Engine.DoctorAsync(Info(harness, dir), cancellation.Token)
        );
        // The cancel surfaces from the inventory read itself, not from a later command that found the token cancelled.
        Assert.Equal(EngineErrorCodes.Cancelled, error.Code);
        Assert.StartsWith("devices ", error.Message);
    }

    [Fact]
    public void Reads_a_binary_Info_plist_that_plutil_wrote_with_UTF_16_strings_and_nested_containers()
    {
        // Fixtures/plist/tvos-simulator-utf16.plist: `plutil -convert binary1` output, not this suite's encoder.
        var dict = Plist.ParsePlistDict(
            File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "plist", "tvos-simulator-utf16.plist"))
        )!;
        Assert.Equal("dev.e2e.café", dict["CFBundleIdentifier"]);
        Assert.Equal("Café ✓ Résumé", dict["CFBundleDisplayName"]);
        Assert.Equal(new List<object> { "AppleTVSimulator" }, (List<object>)dict["CFBundleSupportedPlatforms"]);
        var icons =
            (Dictionary<string, object>)((Dictionary<string, object>)dict["CFBundleIcons"])["CFBundlePrimaryIcon"];
        var files = (List<object>)icons["CFBundleIconFiles"];
        Assert.Equal("AppIcon60x60", files[0]);
        Assert.Equal(new List<object> { "nested" }, (List<object>)files[1]);
        Assert.Equal("26.0", dict["MinimumOSVersion"]);
    }

    [Fact]
    public async Task Compares_dotted_app_bundleId_against_CFBundleIdentifier_and_non_dotted_app_bundleId_case_insensitively_against_CFBundleDisplayName_or_CFBundleName()
    {
        var dir = NewDir();
        const string WithDisplayPlist = """
            <?xml version="1.0" encoding="UTF-8"?>
            <plist version="1.0">
            <dict>
              <key>CFBundleIdentifier</key>
              <string>dev.e2e.examples.swiftui</string>
              <key>CFBundleDisplayName</key>
              <string>With-SwiftUI</string>
              <key>CFBundleName</key>
              <string>HelloApp</string>
              <key>CFBundleSupportedPlatforms</key>
              <array><string>iPhoneSimulator</string></array>
            </dict>
            </plist>
            """;
        var appDir = WriteAppBundle(dir, "SwiftUI.app", WithDisplayPlist);

        var byDisplayName = DoctorHarness(app: _ => new MobileAppDeclaration
        {
            AppPath = "SwiftUI.app",
            BundleId = "  with-swiftui  ",
        });
        Assert.Equal(AppPath(EngineDoctorStatus.Pass, appDir), await BuildCheck(byDisplayName, dir));

        var rejectedBundleName = DoctorHarness(app: _ => new MobileAppDeclaration
        {
            AppPath = "SwiftUI.app",
            BundleId = "HelloApp",
        });
        Assert.Equal(
            AppPath(
                EngineDoctorStatus.Fail,
                $"app.appPath {appDir} has CFBundleDisplayName With-SwiftUI, but app.bundleId is HelloApp"
            ),
            await BuildCheck(rejectedBundleName, dir)
        );

        const string WithoutDisplayPlist = """
            <?xml version="1.0" encoding="UTF-8"?>
            <plist version="1.0">
            <dict>
              <key>CFBundleIdentifier</key>
              <string>dev.e2e.examples.swiftui</string>
              <key>CFBundleName</key>
              <string>HelloApp</string>
              <key>CFBundleSupportedPlatforms</key>
              <array><string>iPhoneSimulator</string></array>
            </dict>
            </plist>
            """;
        var fallbackDir = WriteAppBundle(dir, "Fallback.APP", WithoutDisplayPlist);
        var byBundleName = DoctorHarness(app: _ => new MobileAppDeclaration
        {
            AppPath = "Fallback.APP",
            BundleId = "helloapp",
        });
        Assert.Equal(AppPath(EngineDoctorStatus.Pass, fallbackDir), await BuildCheck(byBundleName, dir));
    }

    [Fact]
    public async Task Normalizes_device_names_when_matching_inventory_and_handles_uppercase_APP_bundles()
    {
        var dir = NewDir();
        var appDir = WriteAppBundle(dir, "Phone.APP", XmlPlist("com.example.app", "iPhoneOS"));
        var harness = DoctorHarness(
            options => options with { Device = "iphone_15" },
            app: _ => new MobileAppDeclaration { AppPath = "Phone.APP", BundleId = "com.example.app" }
        );
        harness.Fake.Respond(DeviceMethods.DevicesList, _ => Inventory(("iPhone 15", DeviceUdid, "device")));
        Assert.Equal(AppPath(EngineDoctorStatus.Pass, appDir), await BuildCheck(harness, dir));
    }

    [Fact]
    public void Decodes_large_UTF_16BE_binary_plist_strings_ignores_proto_pollution_and_clamps_out_of_range_XML_entities()
    {
        var longText = new string('A', 200_000);
        var utf16Payload = Encoding.BigEndianUnicode.GetBytes(longText);
        byte[] lenBytes =
        [
            0x12,
            (byte)(longText.Length >> 24),
            (byte)(longText.Length >> 16),
            (byte)(longText.Length >> 8),
            (byte)longText.Length,
        ];
        var strObj = Concat([0x6f], lenBytes, utf16Payload);
        var offsetTable = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(offsetTable, 8);
        var bplist = Concat(Magic, strObj, offsetTable, Trailer(4, 1, 1, 0, 8 + strObj.Length));
        Assert.Equal(longText, Plist.ParsePlist(bplist));

        var protoXml = Encoding.UTF8.GetBytes(
            "<plist version=\"1.0\"><dict><key>__proto__</key><dict><key>polluted</key><true/></dict><key>ok</key><string>&#x110000;hi&#65;</string></dict></plist>"
        );
        var parsed = (Dictionary<string, object>)Plist.ParsePlist(protoXml)!;
        Assert.False(new Dictionary<string, object>().ContainsKey("polluted"));
        Assert.Equal("hiA", parsed["ok"]);
    }

    [Fact]
    public void Decodes_a_binary_plist_whose_containers_share_one_child_once_per_object_not_once_per_reference()
    {
        // Each array holds its successor twice: decoded per reference this is 2^24 visits; object identity at each level proves the decode cache is used.
        const int Depth = 24;
        var objects = Enumerable
            .Range(0, Depth)
            .Select(i => new byte[] { 0xa2, (byte)(i + 1), (byte)(i + 1) })
            .ToList();
        objects.Add([0x51, 0x78]);
        var offsets = new List<byte>();
        var position = 8;
        foreach (var bytes in objects)
        {
            offsets.Add((byte)position);
            position += bytes.Length;
        }

        var bplist = Concat([Magic, .. objects, [.. offsets], Trailer(1, 1, objects.Count, 0, position)]);
        object? value = Plist.ParsePlist(bplist);
        for (var i = 0; i < Depth; i++)
        {
            var level = (List<object>)value!;
            Assert.Same(level[0], level[1]);
            value = level[1];
        }

        Assert.Equal("x", value);
    }

    [Fact]
    public void Decodes_the_bytes_several_offset_table_entries_share_once_not_once_per_entry()
    {
        // 20000 entries name one 20000-item array: decoded per entry that is 4e8 items.
        const int N = 20_000;
        byte[] Ref(int index) => [(byte)(index >> 8), (byte)index];
        byte[] ArrayOf(IEnumerable<int> refs) =>
            Concat([
                [0xaf, 0x11, unchecked((byte)(N >> 8)), unchecked((byte)N)],
                .. refs.Select(Ref),
            ]);
        var top = ArrayOf(Enumerable.Range(1, N));
        var shared = ArrayOf(Enumerable.Repeat(N + 1, N));
        byte[] leaf = [0x51, 0x78];
        var offsets = new List<int> { 8 };
        offsets.AddRange(Enumerable.Repeat(8 + top.Length, N));
        offsets.Add(8 + top.Length + shared.Length);
        var table = new byte[offsets.Count * 4];
        for (var i = 0; i < offsets.Count; i++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(table.AsSpan(i * 4), (uint)offsets[i]);
        }

        var bplist = Concat(
            Magic,
            top,
            shared,
            leaf,
            table,
            Trailer(4, 2, offsets.Count, 0, 8 + top.Length + shared.Length + leaf.Length)
        );
        var value = (List<object>)Plist.ParsePlist(bplist)!;
        Assert.Equal(N, value.Count);
        Assert.Equal("x", ((List<object>)value[N - 1])[N - 1]);
    }

    [Fact]
    public void Treats_a_binary_plist_with_a_dictionary_that_contains_itself_as_malformed()
    {
        byte[] dict = [0xd1, 0x01, 0x00];
        byte[] key = [0x51, 0x6b];
        var bplist = Concat(
            Magic,
            dict,
            key,
            [8, (byte)(8 + dict.Length)],
            Trailer(1, 1, 2, 0, 8 + dict.Length + key.Length)
        );
        Assert.Null(Plist.ParsePlist(bplist));
    }

    [Fact]
    public void Parses_a_large_XML_plist_in_time_linear_in_its_size()
    {
        var entries = string.Concat(
            Enumerable.Range(0, 32_000).Select(i => $"<key>k{i}</key><string>value {i}</string>")
        );
        var xml = Encoding.UTF8.GetBytes($"""<plist version="1.0"><dict>{entries}</dict></plist>""");
        var started = System.Diagnostics.Stopwatch.StartNew();
        var parsed = (Dictionary<string, object>)Plist.ParsePlist(xml)!;
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(10));
        Assert.Equal("value 31999", parsed["k31999"]);
    }

    [Fact]
    public void Rejects_a_binary_plist_whose_overlapping_container_offsets_exceed_the_decode_work_budget()
    {
        // 80 overlapping 14-item array headers (0xae = 14 items; 0xae = 174 is also a valid ref to leaf).
        const int HeaderCount = 80;
        const int RefCount = 14;
        byte[] leaf = [0x51, 0x78];
        var top = Concat([0xaf, 0x10, HeaderCount], [.. Enumerable.Range(1, HeaderCount).Select(i => (byte)i)]);
        var overlappingHeaders = Enumerable.Repeat((byte)0xae, HeaderCount).ToArray();
        var sharedRefs = Enumerable.Repeat((byte)0xae, RefCount).ToArray();
        var body = Concat(top, overlappingHeaders, sharedRefs, leaf);
        var leafOffset = 8 + top.Length + overlappingHeaders.Length + sharedRefs.Length;
        var offsets = new List<int> { 8 };
        offsets.AddRange(Enumerable.Range(0, HeaderCount).Select(i => 8 + top.Length + i));
        offsets.AddRange(Enumerable.Repeat(leafOffset, 175 - HeaderCount));
        var table = new byte[offsets.Count * 2];
        for (var i = 0; i < offsets.Count; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(i * 2), (ushort)offsets[i]);
        }

        var bplist = Concat(Magic, body, table, Trailer(2, 1, offsets.Count, 0, 8 + body.Length));
        Assert.Null(Plist.ParsePlist(bplist));
    }

    [Fact]
    public void Reads_a_CDATA_section_in_an_XML_plist_as_literal_text()
    {
        var xml = Encoding.UTF8.GetBytes(
            "<plist version=\"1.0\"><dict><key>CFBundleSupportedPlatforms</key><array><string><![CDATA[iPhoneSimulator]]></string></array><key>mixed</key><string>a &amp; <![CDATA[&amp;]]></string><key>nested</key><string><![CDATA[</string>]]></string></dict></plist>"
        );
        var parsed = (Dictionary<string, object>)Plist.ParsePlist(xml)!;
        Assert.Equal(new List<object> { "iPhoneSimulator" }, (List<object>)parsed["CFBundleSupportedPlatforms"]);
        Assert.Equal("a & &amp;", parsed["mixed"]);
        Assert.Equal("</string>", parsed["nested"]);
    }

    private sealed class CloudProvider : IDeviceProvider
    {
        public string Name => "cloud";

        public Task<DeviceLease> AcquireAsync(DeviceRequest request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("unused");

        public Task ReleaseAsync(
            DeviceLease lease,
            DeviceReleaseContext context,
            CancellationToken cancellationToken
        ) => Task.CompletedTask;
    }
}
