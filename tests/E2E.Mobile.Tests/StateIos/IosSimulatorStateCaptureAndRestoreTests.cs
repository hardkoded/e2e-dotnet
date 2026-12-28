// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Mobile.State;
using static E2E.Mobile.Tests.StateFixtures;
using static E2E.Mobile.Tests.StateRunners;
using Archive = E2E.Mobile.State.StateArchive;

namespace E2E.Mobile.Tests.StateIos;

/// <summary>Upstream's <c>describe('iOS simulator state capture and restore')</c> of <c>state-ios.test.ts</c>.</summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class IosSimulatorStateCaptureAndRestoreTests : StateTestBase
{
    private const string AppId = "com.example.app";

    private static async Task<EngineException> Rejection(Task pending) =>
        await Assert.ThrowsAnyAsync<EngineException>(() => pending);

    private static Dictionary<string, FakeSimConfig> Sims(params (string Udid, FakeSimConfig Config)[] sims) =>
        sims.ToDictionary(sim => sim.Udid, sim => sim.Config);

    private static FakeSimConfig Sim(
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

    private static string Tag(string path, int start, int length) =>
        Encoding.UTF8.GetString(File.ReadAllBytes(path), start, length);

    private static bool WalContainsWalOnly(string dbPath)
    {
        var walPath = $"{dbPath}-wal";
        if (!File.Exists(walPath))
        {
            return false;
        }

        return Encoding.Latin1.GetString(File.ReadAllBytes(walPath)).Contains("wal-only", StringComparison.Ordinal);
    }

    private static MobileStateContext Context(string udid, string? kind = null) =>
        new()
        {
            Platform = MobilePlatform.Ios,
            DeviceId = udid,
            DeviceKind = kind,
            AppId = AppId,
            Env = new Dictionary<string, string?>(),
        };

    [Fact]
    public async Task Captures_container_SQLite_WAL_backup_live_preferences_App_Groups_and_keychain_restores_across_simulators_and_scrubs_both_attempts()
    {
        var groupId = "group.com.example.shared";
        var simA = MakeSimulatorLayout("UDID-A", "APP-UUID-A", groupId);
        var simB = MakeSimulatorLayout("UDID-B", "APP-UUID-B", groupId);

        File.WriteAllText(Path.Combine(simA.DataDir, "Documents", "session.json"), "{\"user\":\"alice\"}");
        File.WriteAllText(Path.Combine(simA.DataDir, "Library", "Preferences", "stale-disk-only.plist"), "skip");
        var dbPath = Path.Combine(simA.DataDir, "Library", "Application Support", "app.sqlite");
        File.WriteAllBytes(dbPath, MakeFakeSqlite("base-page"));
        File.WriteAllText($"{dbPath}-wal", "+wal-commit");
        File.WriteAllText($"{dbPath}-shm", "stale-shm");
        File.WriteAllText($"{dbPath}-journal", "stale-rollback-journal");
        File.CreateSymbolicLink(Path.Combine(simA.DataDir, "Documents", "current.json"), "session.json");
        File.CreateSymbolicLink(Path.Combine(simA.DataDir, "Documents", "outside-link"), "/etc/hosts");
        File.WriteAllText(Path.Combine(simA.DataDir, "Library", "Caches", "big.bin"), "cache");
        File.WriteAllText(Path.Combine(simA.GroupDir!, "shared-token.txt"), "group-alice");
        File.WriteAllBytes(simA.KeychainPath, MakeFakeSqlite("kc-alice"));
        File.WriteAllText($"{simA.KeychainPath}-wal", "+kc-wal");

        File.WriteAllText(Path.Combine(simB.DataDir, "Documents", "stale-bob.json"), "bob");
        File.WriteAllText(Path.Combine(simB.DataDir, "tmp", "old.tmp"), "old-tmp");
        File.WriteAllText(Path.Combine(simB.GroupDir!, "stale-group.txt"), "group-bob");
        File.WriteAllBytes(simB.KeychainPath, MakeFakeSqlite("kc-bob"));
        File.WriteAllText($"{simB.KeychainPath}-wal", "bob-wal");

        var plistA = "<?xml version=\"1.0\"?><plist version=\"1.0\"><dict><key>loggedIn</key><true/></dict></plist>";
        var groupPlistA =
            "<?xml version=\"1.0\"?><plist version=\"1.0\"><dict><key>org</key><string>acme</string></dict></plist>";
        var defaultsA = new Dictionary<string, string>
        {
            ["com.example.app.plist"] = plistA,
            [$"{groupId}.plist"] = groupPlistA,
        };
        var suite = "UITest Session 東京.plist";
        defaultsA[suite] = plistA;
        File.WriteAllText(Path.Combine(simA.DataDir, "Library", "Preferences", suite), plistA);
        var defaultsB = new Dictionary<string, string> { ["stale-suite.plist"] = "<plist><dict/></plist>" };
        File.WriteAllText(Path.Combine(simB.DataDir, "Library", "Preferences", "stale-suite.plist"), "stale");

        var ios = CreateIosRunner(
            Sims(
                ("UDID-A", Sim(simA, new() { [groupId] = simA.GroupDir! }, defaultsA)),
                ("UDID-B", Sim(simB, new() { [groupId] = simB.GroupDir! }, defaultsB))
            )
        );

        var hA = await Boot(MobilePlatform.Ios, AppId, deviceId: "UDID-A", runner: ios.Runner);
        var captured = await hA.GetStorageAsync(StateCall());
        Assert.Equal("application/gzip", captured.Data.Type);
        var parsed = (IosAppStateData)await MobileState.ParseMobileAppStateAsync(captured, MobilePlatform.Ios, AppId);
        Assert.Contains(ios.Calls, c =>
            c.Contains(
                $"defaults export {Path.Combine(Archive.RealPath(simA.DataDir), "Library", "Preferences", "com.example.app.plist")} -",
                StringComparison.Ordinal
            )
        );
        Assert.Contains(dbPath, ios.SqliteBackups);
        Assert.Contains(simA.KeychainPath, ios.SqliteBackups);
        Assert.DoesNotContain(ListTarPaths(parsed.ContainerTar), p =>
            p.StartsWith("Library/Preferences", StringComparison.Ordinal)
        );

        await hA.EndAttemptAsync();
        Assert.False(File.Exists(Path.Combine(simA.DataDir, "Documents", "session.json")));
        Assert.False(File.Exists(simA.KeychainPath));
        Assert.Empty(defaultsA);

        var hB = await Boot(MobilePlatform.Ios, AppId, deviceId: "UDID-B", slot: 1, runner: ios.Runner);
        await hB.SetStorageAsync(captured, StateCall());

        Assert.Contains("xcrun simctl terminate UDID-B com.example.app", ios.Calls);
        Assert.DoesNotContain(ios.Calls, c => c.Contains("cfprefsd", StringComparison.Ordinal));
        Assert.Contains(ios.Calls, c =>
            c.Contains("launchctl kickstart -k user/foreground/com.apple.securityd", StringComparison.Ordinal)
        );

        Assert.Equal("{\"user\":\"alice\"}", File.ReadAllText(Path.Combine(simB.DataDir, "Documents", "session.json")));
        Assert.False(File.Exists(Path.Combine(simB.DataDir, "Documents", "stale-bob.json")));
        Assert.False(File.Exists(Path.Combine(simB.DataDir, "Documents", "outside-link")));
        Assert.False(File.Exists(Path.Combine(simB.DataDir, "tmp", "old.tmp")));
        Assert.Equal("session.json", new FileInfo(Path.Combine(simB.DataDir, "Documents", "current.json")).LinkTarget);
        Assert.Equal(
            "+wal-commit",
            Tag(Path.Combine(simB.DataDir, "Library", "Application Support", "app.sqlite"), 200, 11)
        );
        Assert.False(File.Exists(Path.Combine(simB.DataDir, "Library", "Application Support", "app.sqlite-journal")));
        Assert.Equal(
            "meta-APP-UUID-B",
            File.ReadAllText(Path.Combine(simB.DataDir, ".com.apple.mobile_container_manager.metadata.plist"))
        );
        Assert.Equal("group-alice", File.ReadAllText(Path.Combine(simB.GroupDir!, "shared-token.txt")));
        Assert.Equal(plistA, defaultsB["com.example.app.plist"]);
        Assert.Equal(plistA, defaultsB[suite]);
        Assert.Equal(groupPlistA, defaultsB[$"{groupId}.plist"]);
        Assert.False(defaultsB.ContainsKey("stale-suite.plist"));
        Assert.Equal("+kc-wal", Tag(simB.KeychainPath, 200, 7));
        Assert.False(File.Exists($"{simB.KeychainPath}-wal"));

        await hB.EndAttemptAsync();
        Assert.False(File.Exists(Path.Combine(simB.DataDir, "Documents", "session.json")));
        Assert.False(File.Exists(Path.Combine(simB.GroupDir!, "shared-token.txt")));
        Assert.Contains("xcrun simctl keychain UDID-B reset", ios.Calls);
    }

    [Fact]
    public async Task Rejects_symlinked_Preferences_malformed_plists_truncated_keychains_and_oversized_paths_before_mutating()
    {
        var outside = MakeTempDir("e2e-outside-prefs-");
        File.WriteAllText(Path.Combine(outside, "secret.plist"), "<plist><dict/></plist>");

        var sim = MakeSimulatorLayout("UDID-PREFS", "APP-P");
        File.CreateSymbolicLink(
            Path.Combine(sim.DataDir, "Library", "Preferences", "secret.plist"),
            Path.Combine(outside, "secret.plist")
        );
        var prefs = CreateIosRunner(Sims(("UDID-PREFS", Sim(sim, keychain: false))));
        var hCap = await Boot(MobilePlatform.Ios, AppId, deviceId: "UDID-PREFS", runner: prefs.Runner);
        await hCap.GetStorageAsync(StateCall());
        Assert.DoesNotContain(prefs.Calls, c => c.Contains("secret.plist", StringComparison.Ordinal));

        Directory.Delete(Path.Combine(sim.DataDir, "Library"), recursive: true);
        File.CreateSymbolicLink(Path.Combine(sim.DataDir, "Library"), outside);
        var callsBefore = prefs.Calls.Count;
        await hCap.GetStorageAsync(StateCall());
        Assert.DoesNotContain(prefs.Calls.Skip(callsBefore), c =>
            c.Contains("defaults export", StringComparison.Ordinal)
        );

        var simR = MakeSimulatorLayout("UDID-R", "APP-R");
        File.WriteAllText(Path.Combine(simR.DataDir, "Documents", "keep.txt"), "precious");
        var r = CreateIosRunner(Sims(("UDID-R", Sim(simR))));
        var hR = await Boot(MobilePlatform.Ios, AppId, deviceId: "UDID-R", runner: r.Runner);

        var validPlist = Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\"?><plist version=\"1.0\"><dict><key>a</key><true/></dict></plist>"
        );
        var container = new SnapshotFile("container.tar", MakeTar([new TestTarEntry("Documents", "directory")]));
        EngineStorageData Pack(params SnapshotFile[] files) =>
            StateCodec.PackMobileStateBlob(MobilePlatform.Ios, AppId, files);
        var badStates = new List<(EngineStorageData State, string Reason)>
        {
            (
                Pack(
                    new SnapshotFile(
                        "container.tar",
                        MakeTar([
                            new TestTarEntry("Documents", "directory"),
                            new TestTarEntry("Library", "symlink", null, null, "Documents"),
                        ])
                    )
                ),
                "must not replace required directory"
            ),
            (
                Pack(container, new SnapshotFile($"preferences/{new string('p', 260)}.plist", validPlist)),
                "invalid iOS preference file name"
            ),
            (
                Pack(
                    container,
                    new SnapshotFile("preferences/com.example.app.plist", Encoding.UTF8.GetBytes("<plist><broken"))
                ),
                "not a valid plist"
            ),
            (
                Pack(container, new SnapshotFile("keychain.db", [.. StateCodec.SqliteHeader, .. "short"u8.ToArray()])),
                "not a valid SQLite database"
            ),
        };
        foreach (var name in new[] { "Documents", "Library/Caches", "tmp" })
        {
            var data = MakeTar([TestTarEntry.File(name, "not a directory")]);
            badStates.Add((Pack(new SnapshotFile("container.tar", data)), "must not replace required directory"));
        }

        foreach (var (bad, reason) in badStates)
        {
            var refused = await Rejection(hR.SetStorageAsync(bad, StateCall()));
            Assert.Equal("INVALID_STATE", refused.Code);
            Assert.Matches(new Regex(reason, RegexOptions.CultureInvariant), refused.Message);
        }

        await hR.EndAttemptAsync();
        Assert.DoesNotContain(r.Calls, c =>
            c.Contains("terminate", StringComparison.Ordinal) || c.Contains("defaults", StringComparison.Ordinal)
        );
        Assert.Equal("precious", File.ReadAllText(Path.Combine(simR.DataDir, "Documents", "keep.txt")));
    }

    [Fact]
    public async Task Does_not_schedule_a_wipe_when_termination_fails_before_the_first_restore_write()
    {
        var sim = MakeSimulatorLayout("UDID-1", "APP-1");
        var keep = Path.Combine(sim.DataDir, "Documents", "keep.txt");
        File.WriteAllText(keep, "untouched");
        var ios = CreateIosRunner(Sims(("UDID-1", Sim(sim))), new IosRunnerOptions { FailTerminate = true });
        var target = await Boot(MobilePlatform.Ios, AppId, runner: ios.Runner);
        var state = StateCodec.PackMobileStateBlob(MobilePlatform.Ios, AppId, [new SnapshotFile("container.tar", [])]);
        var failure = await Rejection(target.SetStorageAsync(state, StateCall()));
        Assert.Contains("could not terminate", failure.Message, StringComparison.Ordinal);
        await target.EndAttemptAsync();
        Assert.Single(ios.Calls, command => command.Contains("terminate", StringComparison.Ordinal));
        Assert.Equal("untouched", File.ReadAllText(keep));
    }

    [Fact]
    public async Task Evicts_a_replaced_domain_before_import_fails_and_clears_partially_restored_files_at_close()
    {
        var sim = MakeSimulatorLayout("UDID-1", "APP-1");
        var suite = "secondary.plist";
        var defaults = new Dictionary<string, string> { [suite] = "old credentials" };
        File.WriteAllText(Path.Combine(sim.DataDir, "Library", "Preferences", suite), "old credentials");
        var ios = CreateIosRunner(Sims(("UDID-1", Sim(sim, defaults: defaults))));
        var target = await Boot(
            MobilePlatform.Ios,
            AppId,
            runner: ios.Runner with
            {
                ExecWithStdin = (file, args, stdin, options) =>
                    args.Contains("import")
                        ? Task.FromResult(new CommandTextResult(1, "", "import failed"))
                        : ios.Runner.ExecWithStdin(file, args, stdin, options),
            }
        );
        var state = StateCodec.PackMobileStateBlob(
            MobilePlatform.Ios,
            AppId,
            [
                new SnapshotFile("container.tar", MakeTar([TestTarEntry.File("Documents/token", "new credentials")])),
                new SnapshotFile(
                    $"preferences/{suite}",
                    Encoding.UTF8.GetBytes("<plist><dict><key>signedIn</key><true/></dict></plist>")
                ),
            ]
        );
        var failure = await Rejection(target.SetStorageAsync(state, StateCall()));
        Assert.Contains("could not restore iOS preferences", failure.Message, StringComparison.Ordinal);
        Assert.False(defaults.ContainsKey(suite));
        var token = Path.Combine(sim.DataDir, "Documents", "token");
        Assert.Equal("new credentials", File.ReadAllText(token));
        await target.EndAttemptAsync();
        Assert.False(File.Exists(token));
    }

    [Fact]
    public async Task Clears_destination_App_Groups_resets_keychain_and_deletes_stale_preferences_when_restoring_an_empty_snapshot()
    {
        var groupId = "group.com.example.shared";
        var simA = MakeSimulatorLayout("UDID-A", "APP-A");
        var simB = MakeSimulatorLayout("UDID-B", "APP-B", groupId);
        File.WriteAllText(Path.Combine(simB.GroupDir!, "stale.txt"), "secret");
        File.WriteAllBytes(simB.KeychainPath, MakeFakeSqlite("stale-kc"));
        var defaultsB = new Dictionary<string, string> { ["com.example.app.plist"] = "stale" };
        File.WriteAllText(Path.Combine(simB.DataDir, "Library", "Preferences", "com.example.app.plist"), "stale");

        var ios = CreateIosRunner(
            Sims(("UDID-A", Sim(simA)), ("UDID-B", Sim(simB, new() { [groupId] = simB.GroupDir! }, defaultsB)))
        );
        var hA = await Boot(MobilePlatform.Ios, AppId, deviceId: "UDID-A", runner: ios.Runner);
        var emptySnapshot = await hA.GetStorageAsync(StateCall());

        var hB = await Boot(MobilePlatform.Ios, AppId, deviceId: "UDID-B", slot: 1, runner: ios.Runner);
        await hB.SetStorageAsync(emptySnapshot, StateCall());

        Assert.False(File.Exists(Path.Combine(simB.GroupDir!, "stale.txt")));
        Assert.False(Directory.Exists(Path.Combine(simB.GroupDir!, "Library", "Preferences")));
        Assert.Empty(defaultsB);
        Assert.Contains("xcrun simctl keychain UDID-B reset", ios.Calls);
    }

    [Fact]
    public async Task Fails_closed_on_missing_App_Group_keychain_backup_failure_securityd_kickstart_failure_physical_devices_non_macOS_and_missing_apps()
    {
        var groupId = "group.com.example.shared";
        var simA = MakeSimulatorLayout("UDID-A", "APP-A", groupId);
        var simB = MakeSimulatorLayout("UDID-B", "APP-B");
        File.WriteAllText(Path.Combine(simA.GroupDir!, "shared.txt"), "tok");
        File.WriteAllBytes(simA.KeychainPath, MakeFakeSqlite("kc"));

        var failBackup = CreateIosRunner(
            Sims(("UDID-A", new FakeSimConfig { DataDir = simA.DataDir })),
            new IosRunnerOptions { BackupReturnsUndefined = true }
        );
        var hFail = await Boot(MobilePlatform.Ios, AppId, deviceId: "UDID-A", runner: failBackup.Runner);
        Assert.Equal("ENGINE_FAILURE", (await Rejection(hFail.GetStorageAsync(StateCall()))).Code);

        var simAConfig = new FakeSimConfig
        {
            DataDir = simA.DataDir,
            KeychainPath = simA.KeychainPath,
            Groups = new() { [groupId] = simA.GroupDir! },
        };
        var good = CreateIosRunner(
            Sims(("UDID-A", simAConfig), ("UDID-B", new FakeSimConfig { DataDir = simB.DataDir }))
        );
        var hA = await Boot(MobilePlatform.Ios, AppId, deviceId: "UDID-A", runner: good.Runner);
        var captured = await hA.GetStorageAsync(StateCall());

        var hB = await Boot(MobilePlatform.Ios, AppId, deviceId: "UDID-B", slot: 1, runner: good.Runner);
        var missingGroup = await Rejection(hB.SetStorageAsync(captured, StateCall()));
        Assert.Equal("INVALID_STATE", missingGroup.Code);
        Assert.Contains(groupId, missingGroup.Message, StringComparison.Ordinal);

        var fb = CreateIosRunner(Sims(("UDID-A", simAConfig)), new IosRunnerOptions { KickstartFgFails = true });
        var hFb = await Boot(MobilePlatform.Ios, AppId, deviceId: "UDID-A", runner: fb.Runner);
        await hFb.SetStorageAsync(captured, StateCall());
        Assert.Contains(fb.Calls, c =>
            c.Contains("launchctl kickstart -k system/com.apple.securityd", StringComparison.Ordinal)
        );

        var bothFail = CreateIosRunner(
            Sims(("UDID-A", simAConfig)),
            new IosRunnerOptions { KickstartFgFails = true, KickstartSysFails = true }
        );
        var hBoth = await Boot(MobilePlatform.Ios, AppId, deviceId: "UDID-A", runner: bothFail.Runner);
        Assert.Equal("ENGINE_FAILURE", (await Rejection(hBoth.SetStorageAsync(captured, StateCall()))).Code);

        var empty = CreateIosRunner(Sims());
        var hPhysical = await Boot(MobilePlatform.Ios, AppId, deviceKind: "device", runner: empty.Runner);
        Assert.False(hPhysical.DeclaresStorage);
        Assert.Equal(
            "UNSUPPORTED_CAPABILITY",
            (
                await Rejection(
                    IosState.CaptureIosStateAsync(Context("UDID-1", "device"), empty.Runner, CancellationToken.None)
                )
            ).Code
        );

        var linux = CreateIosRunner(Sims(), new IosRunnerOptions { HostPlatform = "linux" });
        var hLinux = await Boot(MobilePlatform.Ios, AppId, runner: linux.Runner);
        Assert.False(hLinux.DeclaresStorage);
        Assert.Equal(
            "UNSUPPORTED_CAPABILITY",
            (
                await Rejection(
                    IosState.CaptureIosStateAsync(Context("UDID-1", "simulator"), linux.Runner, CancellationToken.None)
                )
            ).Code
        );

        var hMissing = await Boot(MobilePlatform.Ios, "com.example.missing", runner: empty.Runner);
        Assert.Equal("INVALID_STATE", (await Rejection(hMissing.GetStorageAsync(StateCall()))).Code);
    }

    [Fact]
    public async Task Enforces_cumulative_compressed_and_uncompressed_limits_across_iOS_capture_and_restore_payloads()
    {
        var groupId = "group.com.example.shared";
        var sim = MakeSimulatorLayout("UDID-LIM", "APP-LIM", groupId);
        File.WriteAllBytes(
            Path.Combine(sim.DataDir, "Documents", "a.bin"),
            Enumerable.Repeat((byte)0x41, 600).ToArray()
        );
        File.WriteAllBytes(Path.Combine(sim.GroupDir!, "b.bin"), Enumerable.Repeat((byte)0x42, 600).ToArray());
        var plist =
            $"<?xml version=\"1.0\"?><plist version=\"1.0\"><dict><key>k</key><string>{new string('v', 400)}</string></dict></plist>";
        var defaults = new Dictionary<string, string> { ["com.example.app.plist"] = plist };
        var ios = CreateIosRunner(
            Sims(
                (
                    "UDID-LIM",
                    new FakeSimConfig
                    {
                        DataDir = sim.DataDir,
                        Groups = new() { [groupId] = sim.GroupDir! },
                        Defaults = defaults,
                    }
                )
            )
        );
        var context = Context("UDID-LIM");
        var signal = CancellationToken.None;

        var captured = await IosState.CaptureIosStateAsync(context, ios.Runner, signal);
        var data = (IosAppStateData)await MobileState.ParseMobileAppStateAsync(captured, MobilePlatform.Ios, AppId);

        Assert.Equal(
            "ENGINE_FAILURE",
            (
                await Rejection(
                    IosState.CaptureIosStateAsync(
                        context,
                        ios.Runner,
                        signal,
                        new SnapshotLimits { MaxUncompressedBytes = 1300 }
                    )
                )
            ).Code
        );

        var compressedLimit = (int)captured.Data.Size - 1;
        Assert.Equal(
            "ENGINE_FAILURE",
            (
                await Rejection(
                    IosState.CaptureIosStateAsync(
                        context,
                        ios.Runner,
                        signal,
                        new SnapshotLimits { MaxCompressedBytes = compressedLimit }
                    )
                )
            ).Code
        );

        var callsBefore = ios.Calls.Count;
        Assert.Equal(
            "INVALID_STATE",
            (
                await Assert.ThrowsAsync<EngineException>(() =>
                    MobileState.ParseMobileAppStateAsync(
                        captured,
                        MobilePlatform.Ios,
                        AppId,
                        new SnapshotLimits { MaxCompressedBytes = compressedLimit }
                    )
                )
            ).Code
        );
        Assert.Equal(
            "INVALID_STATE",
            (
                await Assert.ThrowsAsync<EngineException>(() =>
                    MobileState.ParseMobileAppStateAsync(
                        captured,
                        MobilePlatform.Ios,
                        AppId,
                        new SnapshotLimits { MaxUncompressedBytes = data.ContainerTar.Length + 64 }
                    )
                )
            ).Code
        );
        Assert.Equal(
            "INVALID_STATE",
            (
                await Rejection(
                    IosState.RestoreIosStateAsync(
                        data,
                        context,
                        ios.Runner,
                        signal,
                        new SnapshotLimits { MaxUncompressedBytes = data.ContainerTar.Length + 64 }
                    )
                )
            ).Code
        );
        Assert.DoesNotContain(ios.Calls.Skip(callsBefore), c => c.Contains("terminate", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Removes_the_backup_and_fails_if_SQLite_cannot_switch_to_DELETE_mode()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var directory = MakeTempDir("e2e-sqlite-mode-");
        var source = Path.Combine(directory, "live.db");
        File.WriteAllBytes(source, MakeFakeSqlite("wal"));
        var marker = Path.Combine(directory, "staging-path");
        var script = Path.Combine(directory, "sqlite3");
        File.WriteAllText(
            script,
            "#!/bin/sh\n[ \"$3\" = -cmd ] || exit 1\npwd > \"$MARKER\"\n/bin/cp \"$5\" \"${6#.backup }\"\n"
        );
        File.SetUnixFileMode(script, (UnixFileMode)0x1c0);
        var options = new CommandExecOptions
        {
            Env = new Dictionary<string, string?> { ["PATH"] = directory, ["MARKER"] = marker },
        };
        var failure = await Rejection(DefaultStateCommandRunner.Instance.BackupSqliteAsync(source, options));
        Assert.Matches(new Regex("DELETE journal mode"), failure.Message);
        var stagingPath = File.ReadAllText(marker).Trim();
        Assert.NotEqual(Archive.RealPath(directory), stagingPath);
        Assert.False(Directory.Exists(stagingPath));
        Assert.Equal(
            ["live.db", "sqlite3", "staging-path"],
            Directory.EnumerateFileSystemEntries(directory).Select(Path.GetFileName).Order(StringComparer.Ordinal)
        );
    }

    [Fact]
    public async Task Produces_a_standalone_backup_of_a_WAL_mode_SQLite_database_that_opens_read_only_on_first_launch_without_shm()
    {
        var processEnv = new Dictionary<string, string?>();
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            processEnv[(string)entry.Key] = entry.Value as string;
        }

        var execOptions = new CommandExecOptions { Env = processEnv };
        CommandTextResult? probe;
        try
        {
            probe = await DefaultStateCommandRunner.Instance.ExecTextAsync("sqlite3", ["--version"], execOptions);
        }
        catch (EngineException)
        {
            return;
        }

        if (probe.ExitCode != 0)
        {
            return;
        }

        var srcDir = MakeTempDir("e2e-sqlite-wal-src-");
        var dstDir = MakeTempDir("e2e-sqlite-wal-dst-");
        var config = MakeTempDir("e2e-sqlite-config-");
        var init = ".headers on\n.mode column\n.timer on\n";
        Directory.CreateDirectory(Path.Combine(config, "sqlite3"));
        File.WriteAllText(Path.Combine(config, ".sqliterc"), init);
        File.WriteAllText(Path.Combine(config, "sqlite3", "sqliterc"), init);
        var srcDb = Path.Combine(srcDir, "live.db");

        // The writer stays open, so the WAL is not checkpointed: a sqlite3 shell kept alive on its standard input.
        var info = new ProcessStartInfo("sqlite3")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        info.ArgumentList.Add(srcDb);
        using var writer = Process.Start(info)!;
        byte[]? backup;
        try
        {
            await writer.StandardInput.WriteLineAsync(
                "PRAGMA journal_mode=WAL; PRAGMA wal_autocheckpoint=0; CREATE TABLE items(v TEXT); INSERT INTO items VALUES ('wal-only');"
            );
            await writer.StandardInput.FlushAsync();
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (!WalContainsWalOnly(srcDb) && DateTime.UtcNow < deadline)
            {
                await Task.Delay(20);
            }

            Assert.True(WalContainsWalOnly(srcDb), "the WAL never contained the wal-only data");

            Assert.False(
                Encoding.Latin1.GetString(File.ReadAllBytes(srcDb)).Contains("wal-only", StringComparison.Ordinal)
            );
            Assert.True(
                Encoding
                    .Latin1.GetString(File.ReadAllBytes($"{srcDb}-wal"))
                    .Contains("wal-only", StringComparison.Ordinal)
            );
            File.SetUnixFileMode(srcDir, (UnixFileMode)0x16d);
            backup = await DefaultStateCommandRunner.Instance.BackupSqliteAsync(
                srcDb,
                new CommandExecOptions
                {
                    Env = new Dictionary<string, string?>(processEnv)
                    {
                        ["HOME"] = config,
                        ["XDG_CONFIG_HOME"] = config,
                    },
                }
            );
        }
        finally
        {
            File.SetUnixFileMode(srcDir, (UnixFileMode)0x1c0);
            writer.StandardInput.Close();
            var exitTask = writer.WaitForExitAsync();
            if ((await Task.WhenAny(exitTask, Task.Delay(TimeSpan.FromSeconds(5)))) != exitTask)
            {
                if (!writer.HasExited)
                {
                    writer.Kill();
                }
            }
        }

        Assert.NotNull(backup);
        Assert.Equal(1, backup![18]);
        Assert.Equal(1, backup[19]);

        var restoredDb = Path.Combine(dstDir, "live.db");
        File.WriteAllBytes(restoredDb, backup);
        var readOnly = await DefaultStateCommandRunner.Instance.ExecTextAsync(
            "sqlite3",
            ["-init", "/dev/null", $"file:{restoredDb}?mode=ro", "SELECT v FROM items;"],
            execOptions
        );
        Assert.Equal(0, readOnly.ExitCode);
        Assert.Equal("wal-only", readOnly.Stdout.Trim());
    }
}
