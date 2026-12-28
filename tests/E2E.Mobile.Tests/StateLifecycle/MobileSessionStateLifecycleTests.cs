// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Mobile.State;
using static E2E.Mobile.Tests.StateFixtures;
using static E2E.Mobile.Tests.StateRunners;

namespace E2E.Mobile.Tests.StateLifecycle;

/// <summary>Upstream's <c>describe('mobile session state lifecycle')</c> of <c>state-lifecycle.test.ts</c>.</summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class MobileSessionStateLifecycleTests : StateTestBase
{
    private const string AppId = "com.example.app";

    private static async Task<EngineException> Rejection(Task pending) =>
        await Assert.ThrowsAnyAsync<EngineException>(() => pending);

    private static FakeSimConfig Config(
        SimulatorLayout layout,
        Dictionary<string, string>? groups = null,
        Dictionary<string, string>? defaults = null,
        bool keychain = true
    ) =>
        new()
        {
            DataDir = layout.DataDir,
            KeychainPath = keychain ? layout.KeychainPath : null,
            Groups = groups,
            Defaults = defaults,
        };

    [Fact]
    public async Task Retains_the_cleanup_receipt_when_uninstall_hides_a_restored_App_Group()
    {
        var groupId = "group.com.example.shared";
        var sim = MakeSimulatorLayout("UDID-1", "APP-1", groupId);
        var defaults = new Dictionary<string, string>();
        var installed = Config(sim, new() { [groupId] = sim.GroupDir! }, defaults);
        var devices = new Dictionary<string, FakeSimConfig> { ["UDID-1"] = installed };
        var ios = CreateIosRunner(devices);
        var receiptDir = MakeTempDir();
        var target = await Boot(MobilePlatform.Ios, AppId, receiptDir: receiptDir, runner: ios.Runner);
        var snapshot = StateCodec.PackMobileStateBlob(
            MobilePlatform.Ios,
            AppId,
            [
                new SnapshotFile("container.tar", []),
                new SnapshotFile($"app-groups/{groupId}/container.tar", MakeTar([TestTarEntry.File("token", "alice")])),
                new SnapshotFile(
                    $"app-groups/{groupId}/preferences/{groupId}.plist",
                    Encoding.UTF8.GetBytes("<plist><dict><key>loggedIn</key><true/></dict></plist>")
                ),
            ]
        );
        await target.SetStorageAsync(snapshot, StateCall());
        devices.Clear();
        var resets = ios.Calls.Count(call => call.Contains("keychain UDID-1 reset", StringComparison.Ordinal));
        var ended = await Rejection(target.EndAttemptAsync());
        Assert.Equal("ENGINE_FAILURE", ended.Code);
        Assert.Contains("App Group cleanup", ended.Message, StringComparison.Ordinal);
        Assert.Equal(
            resets + 1,
            ios.Calls.Count(call => call.Contains("keychain UDID-1 reset", StringComparison.Ordinal))
        );
        Assert.Equal("ENGINE_FAILURE", (await Rejection(target.DisposeWorkerAsync())).Code);
        var token = Path.Combine(sim.GroupDir!, "token");
        Assert.Equal("alice", File.ReadAllText(token));
        Assert.True(defaults.ContainsKey($"{groupId}.plist"));
        var needsCleanup = await Rejection(
            Boot(MobilePlatform.Ios, AppId, receiptDir: receiptDir, runner: ios.Runner with { HostPlatform = "linux" })
        );
        Assert.Equal("ENGINE_FAILURE", needsCleanup.Code);
        Assert.Contains("needs cleanup", needsCleanup.Message, StringComparison.Ordinal);
        devices["UDID-1"] = installed;
        await Boot(MobilePlatform.Ios, AppId, receiptDir: receiptDir, runner: ios.Runner);
        Assert.False(File.Exists(token));
        Assert.Empty(defaults);
    }

    [Fact]
    public async Task Retries_failed_secondary_preference_deletes_before_the_next_attempt()
    {
        var sim = MakeSimulatorLayout("UDID-PREFS", "APP-PREFS");
        var suite = "UITest Session.plist";
        var defaults = new Dictionary<string, string>
        {
            [suite] = "<plist><dict><key>session</key><true/></dict></plist>",
        };
        File.WriteAllText(Path.Combine(sim.DataDir, "Library", "Preferences", suite), defaults[suite]);
        var ios = CreateIosRunner(
            new Dictionary<string, FakeSimConfig> { ["UDID-PREFS"] = Config(sim, defaults: defaults) },
            new IosRunnerOptions { FailPreferenceDeleteOnce = suite }
        );
        var target = await Boot(MobilePlatform.Ios, AppId, deviceId: "UDID-PREFS", runner: ios.Runner);
        await target.GetStorageAsync(StateCall());
        var failed = await Rejection(target.EndAttemptAsync());
        Assert.Matches("could not clear stale iOS preferences", failed.Message);
        Assert.True(defaults.ContainsKey(suite));
        await target.OpenAsync();
        Assert.False(defaults.ContainsKey(suite));
        Assert.Equal(
            2,
            ios.Calls.Count(call =>
                call.Contains("defaults delete", StringComparison.Ordinal)
                && call.EndsWith(suite, StringComparison.Ordinal)
            )
        );
        await target.EndAttemptAsync();
    }

    [Fact]
    public async Task Retries_failed_cleanup_on_open_scrubs_after_failed_capture_and_scrubs_on_dispose()
    {
        var sim = MakeSimulatorLayout("UDID-RETRY", "APP-RETRY");
        File.WriteAllText(Path.Combine(sim.DataDir, "Documents", "token.txt"), "alice-secret");
        File.WriteAllBytes(sim.KeychainPath, MakeFakeSqlite("kc-alice"));

        var ios = CreateIosRunner(
            new Dictionary<string, FakeSimConfig>
            {
                ["UDID-RETRY"] = new() { DataDir = sim.DataDir, KeychainPath = sim.KeychainPath },
            },
            new IosRunnerOptions { FailKeychainResetCount = [2] }
        );
        var h = await Boot(MobilePlatform.Ios, AppId, deviceId: "UDID-RETRY", runner: ios.Runner);
        await h.GetStorageAsync(StateCall());

        Assert.Equal("ENGINE_FAILURE", (await Rejection(h.EndAttemptAsync())).Code);
        Assert.Equal("ENGINE_FAILURE", (await Rejection(h.OpenAsync())).Code);
        await h.OpenAsync();
        Assert.False(File.Exists(sim.KeychainPath));

        File.WriteAllText(Path.Combine(sim.DataDir, "Documents", "token.txt"), "bob-secret");
        File.WriteAllBytes(sim.KeychainPath, MakeFakeSqlite("kc-bob"));
        var failCap = CreateIosRunner(
            new Dictionary<string, FakeSimConfig>
            {
                ["UDID-RETRY"] = new() { DataDir = sim.DataDir, KeychainPath = sim.KeychainPath },
            },
            new IosRunnerOptions { BackupReturnsUndefined = true }
        );
        var hCap = await Boot(MobilePlatform.Ios, AppId, deviceId: "UDID-RETRY", runner: failCap.Runner);
        Assert.Equal("ENGINE_FAILURE", (await Rejection(hCap.GetStorageAsync(StateCall()))).Code);
        await hCap.EndAttemptAsync();
        Assert.False(File.Exists(sim.KeychainPath));

        File.WriteAllBytes(sim.KeychainPath, MakeFakeSqlite("kc-carol"));
        var failOnce = CreateIosRunner(
            new Dictionary<string, FakeSimConfig>
            {
                ["UDID-RETRY"] = new() { DataDir = sim.DataDir, KeychainPath = sim.KeychainPath },
            },
            new IosRunnerOptions { FailKeychainResetCount = [1] }
        );
        var hDisp = await Boot(MobilePlatform.Ios, AppId, deviceId: "UDID-RETRY", runner: failOnce.Runner);
        await hDisp.GetStorageAsync(StateCall());
        Assert.Equal("ENGINE_FAILURE", (await Rejection(hDisp.EndAttemptAsync())).Code);
        await hDisp.DisposeWorkerAsync();
        Assert.False(File.Exists(sim.KeychainPath));
    }

    [Fact]
    public async Task Retries_failed_cleanup_when_another_session_acquires_the_same_local_device()
    {
        var sim = MakeSimulatorLayout("UDID-1", "APP-1");
        File.WriteAllBytes(sim.KeychainPath, MakeFakeSqlite("secret"));
        var ios = CreateIosRunner(
            new Dictionary<string, FakeSimConfig> { ["UDID-1"] = Config(sim) },
            new IosRunnerOptions { FailKeychainResetCount = [2] }
        );
        var receiptDir = MakeTempDir();
        var first = await Boot(MobilePlatform.Ios, AppId, receiptDir: receiptDir, runner: ios.Runner);
        await first.GetStorageAsync(StateCall());
        Assert.Equal("ENGINE_FAILURE", (await Rejection(first.EndAttemptAsync())).Code);
        Assert.Equal("ENGINE_FAILURE", (await Rejection(first.DisposeWorkerAsync())).Code);
        Assert.True(File.Exists(sim.KeychainPath));
        await Boot(MobilePlatform.Ios, AppId, receiptDir: receiptDir, slot: 1, runner: ios.Runner);
        Assert.False(File.Exists(sim.KeychainPath));
    }

    private static byte[] Gzip(byte[] tar)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            gzip.Write(tar);
        }

        return output.ToArray();
    }

    private static EngineStorageData RawArchive(JsonNode manifest, params (string Name, string Content)[] extra) =>
        new(
            Blob.FromBytes(
                Gzip(
                    MakeTar([
                        TestTarEntry.File("manifest.json", manifest.ToJsonString()),
                        .. extra.Select(e => TestTarEntry.File(e.Name, e.Content)),
                    ])
                )
            )
        );

    [Fact]
    public async Task Rejects_bad_envelopes_remote_daemon_env_display_name_bundleIds_and_unpinned_apps_without_mutating()
    {
        var sim = MakeSimulatorLayout("UDID-1", "APP-1");
        File.WriteAllText(Path.Combine(sim.DataDir, "Documents", "keep.txt"), "original");
        var ios = CreateIosRunner(
            new Dictionary<string, FakeSimConfig> { ["UDID-1"] = new() { DataDir = sim.DataDir } }
        );
        var h = await Boot(MobilePlatform.Ios, AppId, runner: ios.Runner);

        JsonObject Manifest(string format, int version) =>
            new()
            {
                ["format"] = format,
                ["version"] = version,
                ["platform"] = "ios",
                ["appId"] = AppId,
            };
        var badStates = new List<EngineStorageData>
        {
            new(Blob.FromBytes("not gzip"u8.ToArray())),
            RawArchive(Manifest("SECRET_FORMAT_SENTINEL_999", 1)),
            RawArchive(Manifest("mobile-app-state", 99)),
            RawArchive(Manifest("mobile-app-state", 1), ("container.tar", ""), ("secretKeyName.bin", "x")),
        };
        foreach (var bad in badStates)
        {
            var err = await Rejection(h.SetStorageAsync(bad, StateCall()));
            Assert.Equal("INVALID_STATE", err.Code);
            Assert.DoesNotContain("secretKeyName", err.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("SECRET_FORMAT_SENTINEL_999", err.Message, StringComparison.Ordinal);
        }

        var wrongPlatform = StateCodec.PackMobileStateBlob(MobilePlatform.Android, AppId, []);
        var wrongApp = StateCodec.PackMobileStateBlob(MobilePlatform.Ios, "com.secret.SENTINEL_APP_999", []);
        var platform = await Rejection(h.SetStorageAsync(wrongPlatform, StateCall()));
        Assert.Equal("INVALID_STATE", platform.Code);
        Assert.Equal("saved session is for platform \"android\", not \"ios\"", platform.Message);
        var app = await Rejection(h.SetStorageAsync(wrongApp, StateCall()));
        Assert.Equal("INVALID_STATE", app.Code);
        Assert.Equal("saved session is for a different app than \"com.example.app\"", app.Message);
        await h.EndAttemptAsync();
        Assert.Empty(ios.Calls);
        Assert.Equal("original", File.ReadAllText(Path.Combine(sim.DataDir, "Documents", "keep.txt")));

        var hRemote = await Boot(
            MobilePlatform.Ios,
            AppId,
            runner: ios.Runner,
            daemonBaseUrl: "https://daemon.example.test"
        );
        Assert.False(hRemote.DeclaresStorage);

        var hDisplay = await Boot(MobilePlatform.Ios, "Settings", runner: ios.Runner);
        Assert.Equal("UNSUPPORTED_CAPABILITY", (await Rejection(hDisplay.GetStorageAsync(StateCall()))).Code);

        var hUnpinned = await Boot(MobilePlatform.Ios, appPath: "./build/MyApp.app", pinned: false, runner: ios.Runner);
        Assert.Equal("UNSUPPORTED_CAPABILITY", (await Rejection(hUnpinned.GetStorageAsync(StateCall()))).Code);
    }

    [Fact]
    public async Task Round_trips_a_storage_Blob_through_E2E_dev_core_launch_and_honors_cancellation_timeout()
    {
        var sim = MakeSimulatorLayout("UDID-CORE", "APP-CORE");
        File.WriteAllText(Path.Combine(sim.DataDir, "Documents", "auth.txt"), "signed-in-user");
        File.WriteAllBytes(sim.KeychainPath, MakeFakeSqlite("kc-signed-in"));
        var defaults = new Dictionary<string, string>
        {
            ["com.example.core.plist"] =
                "<?xml version=\"1.0\"?><plist version=\"1.0\"><dict><key>user</key><string>alice</string></dict></plist>",
        };
        var ios = CreateIosRunner(
            new Dictionary<string, FakeSimConfig>
            {
                ["UDID-CORE"] = new()
                {
                    DataDir = sim.DataDir,
                    KeychainPath = sim.KeychainPath,
                    Defaults = defaults,
                },
            }
        );

        var h = StateHarness.Create(app: app => app with { BundleId = "com.example.core" }, runner: ios.Runner);
        h.Fake.Respond(DeviceMethods.DevicesBoot, _ => new JsonObject
        {
            ["platform"] = "ios",
            ["target"] = "mobile",
            ["device"] = "iPhone",
            ["id"] = "UDID-CORE",
            ["kind"] = "simulator",
            ["booted"] = true,
        });
        h.Fake.Respond(DeviceMethods.DevicesList, _ => new JsonArray
        {
            new JsonObject
            {
                ["platform"] = "ios",
                ["target"] = "mobile",
                ["kind"] = "simulator",
                ["id"] = "UDID-CORE",
                ["name"] = "iPhone",
                ["booted"] = true,
                ["identifiers"] = new JsonObject(),
            },
        });
        h.Fake.Respond(DeviceMethods.CommandPrepare, _ => new JsonObject
        {
            ["action"] = "ios-runner",
            ["platform"] = "ios",
            ["deviceId"] = "UDID-CORE",
            ["deviceName"] = "iPhone",
            ["kind"] = "simulator",
            ["durationMs"] = 1,
            ["message"] = "ok",
        });

        var dir = MakeTempDir();
        var app = new LaunchApp { BundleId = "com.example.core" };
        Blob storage;
        await using (
            var first = await Launch.LaunchAsync(
                h.H.Engine.Definition,
                new LaunchOptions
                {
                    Cwd = dir,
                    Env = new Dictionary<string, string?>(),
                    App = app,
                }
            )
        )
        {
            storage = await first.Storage.GetAsync();
            await first.CloseAsync();
        }

        Assert.False(File.Exists(Path.Combine(sim.DataDir, "Documents", "auth.txt")));

        await using (
            var second = await Launch.LaunchAsync(
                h.H.Engine.Definition,
                new LaunchOptions
                {
                    Cwd = dir,
                    Env = new Dictionary<string, string?>(),
                    App = app,
                    Storage = storage,
                }
            )
        )
        {
            Assert.Equal("signed-in-user", File.ReadAllText(Path.Combine(sim.DataDir, "Documents", "auth.txt")));
            Assert.Contains("alice", defaults["com.example.core.plist"], StringComparison.Ordinal);
            await second.CloseAsync();
        }

        Assert.False(File.Exists(Path.Combine(sim.DataDir, "Documents", "auth.txt")));

        var hanging = new ScriptedRunner
        {
            HostPlatform = "darwin",
            ExecText = async (_, _, options) =>
            {
                await Task.Delay(Timeout.Infinite, options.Signal);
                return new CommandTextResult(0, "", "");
            },
            ExecBuffer = (_, _, _) => Task.FromResult(new CommandBufferResult(1, [], "")),
            ExecWithStdin = (_, _, _, _) => Task.FromResult(new CommandTextResult(1, "", "")),
            BackupSqlite = (_, _) => Task.FromResult<byte[]?>(null),
        };
        var hHang = await Boot(MobilePlatform.Ios, AppId, runner: hanging);
        using var abort = new CancellationTokenSource();
        await abort.CancelAsync();
        Assert.Equal("CANCELLED", (await Rejection(hHang.GetStorageAsync(StateCall(5_000, abort.Token)))).Code);
        Assert.Equal("OPERATION_TIMEOUT", (await Rejection(hHang.GetStorageAsync(StateCall(25)))).Code);
    }
}
