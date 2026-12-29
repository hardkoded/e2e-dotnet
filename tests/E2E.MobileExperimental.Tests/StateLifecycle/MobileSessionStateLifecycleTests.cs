// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.State;
using static E2E.MobileExperimental.Tests.StateFixtures;
using static E2E.MobileExperimental.Tests.StateRunners;

namespace E2E.MobileExperimental.Tests.StateLifecycle;

/// <summary>Upstream's <c>describe('mobile session state lifecycle')</c> of <c>state-lifecycle.test.ts</c>.</summary>
public sealed class MobileSessionStateLifecycleTests : StateTestBase
{
    private const string AppId = "com.example.app";

    private static async Task<EngineException> RejectsAsync(Func<Task> action, string code)
    {
        var refused = await Assert.ThrowsAsync<EngineException>(action);
        Assert.Equal(code, refused.Code);
        return refused;
    }

    private static Dictionary<string, FakeSimConfig> Sims(string udid, FakeSimConfig sim) =>
        new(StringComparer.Ordinal) { [udid] = sim };

    [Fact]
    public async Task Retains_the_cleanup_receipt_when_uninstall_hides_a_restored_App_Group()
    {
        const string groupId = "group.com.example.shared";
        var sim = MakeSimulatorLayout("UDID-1", "APP-1", groupId);
        var defaults = new Dictionary<string, string>(StringComparer.Ordinal);
        var installed = new FakeSimConfig
        {
            DataDir = sim.DataDir,
            KeychainPath = sim.KeychainPath,
            Groups = new(StringComparer.Ordinal) { [groupId] = sim.GroupDir! },
            Defaults = defaults,
        };
        var devices = Sims("UDID-1", installed);
        var (runner, calls, _) = CreateIosRunner(devices);
        var receiptDir = MakeTempDir();
        var target = await BootStateHarnessAsync(runner, receiptDir: receiptDir);
        var snapshot = StateCodec.PackMobileStateBlob(
            Platform.Ios,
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
        await target.Handle.Storage!.Set!(snapshot, StateCall());
        devices.Clear();
        var resets = calls.Count(call => call.Contains("keychain UDID-1 reset", StringComparison.Ordinal));
        var ended = await RejectsAsync(() => EndAttemptAsync(target), EngineErrorCodes.EngineFailure);
        Assert.Contains("App Group cleanup", ended.Message, StringComparison.Ordinal);
        Assert.Equal(resets + 1, calls.Count(call => call.Contains("keychain UDID-1 reset", StringComparison.Ordinal)));
        await RejectsAsync(() => target.Worker.Dispose(Budget(10_000)), EngineErrorCodes.EngineFailure);
        var token = Path.Combine(sim.GroupDir!, "token");
        Assert.Equal("alice", File.ReadAllText(token));
        Assert.True(defaults.ContainsKey($"{groupId}.plist"));
        var refused = await RejectsAsync(
            () => BootStateHarnessAsync(runner with { HostPlatform = "linux" }, receiptDir: receiptDir),
            EngineErrorCodes.EngineFailure
        );
        Assert.Contains("needs cleanup", refused.Message, StringComparison.Ordinal);
        devices["UDID-1"] = installed;
        await BootStateHarnessAsync(runner, receiptDir: receiptDir);
        Assert.False(File.Exists(token));
        Assert.Empty(defaults);
    }

    [Fact]
    public async Task Retries_failed_secondary_preference_deletes_before_the_next_attempt()
    {
        var sim = MakeSimulatorLayout("UDID-PREFS", "APP-PREFS");
        const string suite = "UITest Session.plist";
        var defaults = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [suite] = "<plist><dict><key>session</key><true/></dict></plist>",
        };
        File.WriteAllText(Path.Combine(sim.DataDir, "Library", "Preferences", suite), defaults[suite]);
        var (runner, calls, _) = CreateIosRunner(
            Sims(
                "UDID-PREFS",
                new()
                {
                    DataDir = sim.DataDir,
                    KeychainPath = sim.KeychainPath,
                    Defaults = defaults,
                }
            ),
            new IosRunnerOptions { FailPreferenceDeleteOnce = suite }
        );
        var target = await BootStateHarnessAsync(runner, deviceId: "UDID-PREFS");
        await target.Handle.Storage!.Get!(StateCall());
        var refused = await Assert.ThrowsAsync<EngineException>(() => EndAttemptAsync(target));
        Assert.Contains("could not clear stale iOS preferences", refused.Message, StringComparison.Ordinal);
        Assert.True(defaults.ContainsKey(suite));
        await StartAttemptAsync(target);
        Assert.False(defaults.ContainsKey(suite));
        Assert.Equal(
            2,
            calls.Count(call =>
                call.Contains("defaults delete", StringComparison.Ordinal)
                && call.EndsWith(suite, StringComparison.Ordinal)
            )
        );
        await EndAttemptAsync(target);
    }

    [Fact]
    public async Task Retries_failed_cleanup_on_open_scrubs_after_failed_capture_and_scrubs_on_dispose()
    {
        var sim = MakeSimulatorLayout("UDID-RETRY", "APP-RETRY");
        File.WriteAllText(Path.Combine(sim.DataDir, "Documents", "token.txt"), "alice-secret");
        File.WriteAllBytes(sim.KeychainPath, MakeFakeSqlite("kc-alice"));
        Dictionary<string, FakeSimConfig> Retry() =>
            Sims("UDID-RETRY", new() { DataDir = sim.DataDir, KeychainPath = sim.KeychainPath });

        var (runner, _, _) = CreateIosRunner(Retry(), new IosRunnerOptions { FailKeychainResetCount = [2] });
        var h = await BootStateHarnessAsync(runner, deviceId: "UDID-RETRY");
        await h.Handle.Storage!.Get!(StateCall());

        await RejectsAsync(() => EndAttemptAsync(h), EngineErrorCodes.EngineFailure);
        await RejectsAsync(() => StartAttemptAsync(h), EngineErrorCodes.EngineFailure);
        await StartAttemptAsync(h);
        Assert.False(File.Exists(sim.KeychainPath));

        File.WriteAllText(Path.Combine(sim.DataDir, "Documents", "token.txt"), "bob-secret");
        File.WriteAllBytes(sim.KeychainPath, MakeFakeSqlite("kc-bob"));
        var failCapture = CreateIosRunner(Retry(), new IosRunnerOptions { BackupReturnsUndefined = true });
        var hCapture = await BootStateHarnessAsync(failCapture.Runner, deviceId: "UDID-RETRY");
        await RejectsAsync(() => hCapture.Handle.Storage!.Get!(StateCall()), EngineErrorCodes.EngineFailure);
        await EndAttemptAsync(hCapture);
        Assert.False(File.Exists(sim.KeychainPath));

        File.WriteAllBytes(sim.KeychainPath, MakeFakeSqlite("kc-carol"));
        var failOnce = CreateIosRunner(Retry(), new IosRunnerOptions { FailKeychainResetCount = [1] });
        var hDispose = await BootStateHarnessAsync(failOnce.Runner, deviceId: "UDID-RETRY");
        await hDispose.Handle.Storage!.Get!(StateCall());
        await RejectsAsync(() => EndAttemptAsync(hDispose), EngineErrorCodes.EngineFailure);
        await hDispose.Worker.Dispose(Budget(10_000));
        Assert.False(File.Exists(sim.KeychainPath));
    }

    [Fact]
    public async Task Retries_failed_cleanup_when_another_session_acquires_the_same_local_device()
    {
        var sim = MakeSimulatorLayout("UDID-1", "APP-1");
        File.WriteAllBytes(sim.KeychainPath, MakeFakeSqlite("secret"));
        var (runner, _, _) = CreateIosRunner(
            Sims("UDID-1", new() { DataDir = sim.DataDir, KeychainPath = sim.KeychainPath }),
            new IosRunnerOptions { FailKeychainResetCount = [2] }
        );
        var receiptDir = MakeTempDir();
        var first = await BootStateHarnessAsync(runner, receiptDir: receiptDir);
        await first.Handle.Storage!.Get!(StateCall());
        await RejectsAsync(() => EndAttemptAsync(first), EngineErrorCodes.EngineFailure);
        await RejectsAsync(() => first.Worker.Dispose(Budget(10_000)), EngineErrorCodes.EngineFailure);
        Assert.True(File.Exists(sim.KeychainPath));
        await BootStateHarnessAsync(runner, receiptDir: receiptDir, slot: 1);
        Assert.False(File.Exists(sim.KeychainPath));
    }

    [Fact]
    public async Task Rejects_bad_envelopes_display_name_bundleIds_and_unpinned_apps_without_mutating()
    {
        var sim = MakeSimulatorLayout("UDID-1", "APP-1");
        var keep = Path.Combine(sim.DataDir, "Documents", "keep.txt");
        File.WriteAllText(keep, "original");
        var (runner, calls, _) = CreateIosRunner(Sims("UDID-1", new() { DataDir = sim.DataDir }));
        var h = await BootStateHarnessAsync(runner);

        List<EngineStorageData> badStates =
        [
            new(Blob.FromBytes("not gzip"u8.ToArray(), "application/gzip")),
            RawArchive(Manifest("SECRET_FORMAT_SENTINEL_999", 1)),
            RawArchive(Manifest("mobile-app-state", 99)),
            RawArchive(
                Manifest("mobile-app-state", 1),
                TestTarEntry.File("container.tar", ""),
                TestTarEntry.File("secretKeyName.bin", "x")
            ),
        ];
        foreach (var bad in badStates)
        {
            var refused = await RejectsAsync(
                () => h.Handle.Storage!.Set!(bad, StateCall()),
                EngineErrorCodes.InvalidState
            );
            Assert.DoesNotContain("secretKeyName", refused.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("SECRET_FORMAT_SENTINEL_999", refused.Message, StringComparison.Ordinal);
        }

        var wrongPlatform = StateCodec.PackMobileStateBlob(Platform.Android, AppId, []);
        var wrongApp = StateCodec.PackMobileStateBlob(Platform.Ios, "com.secret.SENTINEL_APP_999", []);
        var platform = await RejectsAsync(
            () => h.Handle.Storage!.Set!(wrongPlatform, StateCall()),
            EngineErrorCodes.InvalidState
        );
        Assert.Equal("saved session is for platform \"android\", not \"ios\"", platform.Message);
        var app = await RejectsAsync(
            () => h.Handle.Storage!.Set!(wrongApp, StateCall()),
            EngineErrorCodes.InvalidState
        );
        Assert.Equal("saved session is for a different app than \"com.example.app\"", app.Message);
        await EndAttemptAsync(h);
        Assert.Empty(calls);
        Assert.Equal("original", File.ReadAllText(keep));

        var hDisplay = await BootStateHarnessAsync(runner, bundleId: "Settings");
        await RejectsAsync(() => hDisplay.Handle.Storage!.Get!(StateCall()), EngineErrorCodes.UnsupportedCapability);

        var hUnpinned = await BootStateHarnessAsync(
            runner,
            bundleId: null,
            appPath: "./build/MyApp.app",
            pinned: false
        );
        await RejectsAsync(() => hUnpinned.Handle.Storage!.Get!(StateCall()), EngineErrorCodes.UnsupportedCapability);
    }

    [Fact]
    public async Task Round_trips_a_storage_Blob_through_E2E_dev_core_launch_and_honors_cancellation_timeout()
    {
        var sim = MakeSimulatorLayout("UDID-CORE", "APP-CORE");
        var auth = Path.Combine(sim.DataDir, "Documents", "auth.txt");
        File.WriteAllText(auth, "signed-in-user");
        File.WriteAllBytes(sim.KeychainPath, MakeFakeSqlite("kc-signed-in"));
        var defaults = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["com.example.core.plist"] =
                "<?xml version=\"1.0\"?><plist version=\"1.0\"><dict><key>user</key><string>alice</string></dict></plist>",
        };
        var (runner, _, _) = CreateIosRunner(
            Sims(
                "UDID-CORE",
                new()
                {
                    DataDir = sim.DataDir,
                    KeychainPath = sim.KeychainPath,
                    Defaults = defaults,
                }
            )
        );

        var h = NewHarness(new() { BundleId = "com.example.core" }, stateRunner: runner);
        h.Fake.List("UDID-CORE");

        var cwd = MakeTempDir();
        E2E.LaunchOptions Options(EngineStorageData? storage = null) =>
            new()
            {
                Cwd = cwd,
                Env = new Dictionary<string, string?>(StringComparer.Ordinal),
                App = new LaunchApp { BundleId = "com.example.core" },
                Storage = storage?.Data,
            };

        Blob captured;
        await using (var first = await Launch.LaunchAsync(h.Engine, Options()))
        {
            captured = await first.Storage.GetAsync();
            await first.CloseAsync();
        }

        Assert.False(File.Exists(auth));

        await using (var second = await Launch.LaunchAsync(h.Engine, Options(new(captured))))
        {
            Assert.Equal("signed-in-user", File.ReadAllText(auth));
            Assert.Contains("alice", defaults["com.example.core.plist"], StringComparison.Ordinal);
            await second.CloseAsync();
        }

        Assert.False(File.Exists(auth));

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
        var hHang = await BootStateHarnessAsync(hanging);
        using var abort = new CancellationTokenSource();
        await abort.CancelAsync();
        await RejectsAsync(() => hHang.Handle.Storage!.Get!(StateCall(5_000, abort.Token)), EngineErrorCodes.Cancelled);
        await RejectsAsync(() => hHang.Handle.Storage!.Get!(StateCall(25)), EngineErrorCodes.OperationTimeout);
    }

    private static JsonObject Manifest(string format, int version) =>
        new()
        {
            ["format"] = format,
            ["version"] = version,
            ["platform"] = "ios",
            ["appId"] = AppId,
        };

    private static EngineStorageData RawArchive(JsonObject manifest, params TestTarEntry[] extra)
    {
        var tar = MakeTar([TestTarEntry.File("manifest.json", manifest.ToJsonString()), .. extra]);
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(tar);
        }

        return new(Blob.FromBytes(output.ToArray(), "application/gzip"));
    }
}
