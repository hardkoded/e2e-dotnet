// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.State;
using static E2E.MobileExperimental.Tests.StateFixtures;
using Archive = E2E.MobileExperimental.State.StateArchive;

namespace E2E.MobileExperimental.Tests.StateIos;

/// <summary>Upstream's <c>describe('iOS simulator state capture and restore')</c> of <c>state-ios.test.ts</c>.</summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class IosSimulatorStateCaptureAndRestoreTests : StateTestBase
{
    private const string AppId = "com.example.app";
    private const string GroupId = "group.com.example.shared";

    private static readonly Dictionary<string, string?> NoEnvironment = new(StringComparer.Ordinal);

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

    private static Dictionary<string, FakeSimConfig> Sims(params (string Udid, FakeSimConfig Sim)[] sims) =>
        sims.ToDictionary(pair => pair.Udid, pair => pair.Sim, StringComparer.Ordinal);

    private static Dictionary<string, string> Map(params (string Key, string Value)[] entries) =>
        entries.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    private static string Slice(string file, int start, int end) =>
        Encoding.UTF8.GetString(File.ReadAllBytes(file)[start..end]);

    private static EngineStorageData Pack(params SnapshotFile[] files) =>
        StateCodec.PackMobileStateBlob(Platform.Ios, AppId, files);

    private static async Task<EngineException> RejectsAsync(Func<Task> action, string code)
    {
        var refused = await Assert.ThrowsAsync<EngineException>(action);
        Assert.Equal(code, refused.Code);
        return refused;
    }

    [Fact]
    public async Task Captures_container_SQLite_WAL_backup_live_preferences_App_Groups_and_keychain_restores_across_simulators_and_scrubs_both_attempts()
    {
        var simA = MakeSimulatorLayout("UDID-A", "APP-UUID-A", GroupId);
        var simB = MakeSimulatorLayout("UDID-B", "APP-UUID-B", GroupId);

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

        const string plistA =
            "<?xml version=\"1.0\"?><plist version=\"1.0\"><dict><key>loggedIn</key><true/></dict></plist>";
        const string groupPlistA =
            "<?xml version=\"1.0\"?><plist version=\"1.0\"><dict><key>org</key><string>acme</string></dict></plist>";
        var defaultsA = Map(($"{AppId}.plist", plistA), ($"{GroupId}.plist", groupPlistA));
        const string suite = "UITest Session 東京.plist";
        defaultsA[suite] = plistA;
        File.WriteAllText(Path.Combine(simA.DataDir, "Library", "Preferences", suite), plistA);
        var defaultsB = Map(("stale-suite.plist", "<plist><dict/></plist>"));
        File.WriteAllText(Path.Combine(simB.DataDir, "Library", "Preferences", "stale-suite.plist"), "stale");

        var (runner, calls, sqliteBackups) = StateRunners.CreateIosRunner(
            Sims(
                ("UDID-A", Sim(simA, Map((GroupId, simA.GroupDir!)), defaultsA)),
                ("UDID-B", Sim(simB, Map((GroupId, simB.GroupDir!)), defaultsB))
            )
        );

        var hA = await BootStateHarnessAsync(runner, deviceId: "UDID-A");
        var captured = await hA.Handle.Storage!.Get!(StateCall());
        Assert.Equal("application/gzip", captured.Data.Type);
        var parsed = (IosAppStateData)await MobileState.ParseMobileAppStateAsync(captured, Platform.Ios, AppId);
        var exported = Path.Combine(Archive.RealPath(simA.DataDir), "Library", "Preferences", $"{AppId}.plist");
        Assert.Contains(calls, c => c.Contains($"defaults export {exported} -", StringComparison.Ordinal));
        Assert.Contains(dbPath, sqliteBackups);
        Assert.Contains(simA.KeychainPath, sqliteBackups);
        Assert.DoesNotContain(ListTarPaths(parsed.ContainerTar), p =>
            p.StartsWith("Library/Preferences", StringComparison.Ordinal)
        );

        await EndAttemptAsync(hA);
        Assert.False(File.Exists(Path.Combine(simA.DataDir, "Documents", "session.json")));
        Assert.False(File.Exists(simA.KeychainPath));
        Assert.Empty(defaultsA);

        var hB = await BootStateHarnessAsync(runner, deviceId: "UDID-B", slot: 1);
        await hB.Handle.Storage!.Set!(captured, StateCall());

        Assert.Contains($"xcrun simctl terminate UDID-B {AppId}", calls);
        Assert.DoesNotContain(calls, c => c.Contains("cfprefsd", StringComparison.Ordinal));
        Assert.Contains(calls, c =>
            c.Contains("launchctl kickstart -k user/foreground/com.apple.securityd", StringComparison.Ordinal)
        );

        var documents = Path.Combine(simB.DataDir, "Documents");
        var support = Path.Combine(simB.DataDir, "Library", "Application Support");
        Assert.Equal("{\"user\":\"alice\"}", File.ReadAllText(Path.Combine(documents, "session.json")));
        Assert.False(File.Exists(Path.Combine(documents, "stale-bob.json")));
        Assert.False(Path.Exists(Path.Combine(documents, "outside-link")));
        Assert.False(File.Exists(Path.Combine(simB.DataDir, "tmp", "old.tmp")));
        Assert.Equal("session.json", new FileInfo(Path.Combine(documents, "current.json")).LinkTarget);
        Assert.Equal("+wal-commit", Slice(Path.Combine(support, "app.sqlite"), 200, 211));
        Assert.False(File.Exists(Path.Combine(support, "app.sqlite-journal")));
        Assert.Equal(
            "meta-APP-UUID-B",
            File.ReadAllText(Path.Combine(simB.DataDir, ".com.apple.mobile_container_manager.metadata.plist"))
        );
        Assert.Equal("group-alice", File.ReadAllText(Path.Combine(simB.GroupDir!, "shared-token.txt")));
        Assert.Equal(plistA, defaultsB[$"{AppId}.plist"]);
        Assert.Equal(plistA, defaultsB[suite]);
        Assert.Equal(groupPlistA, defaultsB[$"{GroupId}.plist"]);
        Assert.False(defaultsB.ContainsKey("stale-suite.plist"));
        Assert.Equal("+kc-wal", Slice(simB.KeychainPath, 200, 207));
        Assert.False(File.Exists($"{simB.KeychainPath}-wal"));

        await EndAttemptAsync(hB);
        Assert.False(File.Exists(Path.Combine(documents, "session.json")));
        Assert.False(File.Exists(Path.Combine(simB.GroupDir!, "shared-token.txt")));
        Assert.Contains("xcrun simctl keychain UDID-B reset", calls);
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
        var (runner, calls, _) = StateRunners.CreateIosRunner(Sims(("UDID-PREFS", Sim(sim, keychain: false))));
        var hCap = await BootStateHarnessAsync(runner, deviceId: "UDID-PREFS");
        await hCap.Handle.Storage!.Get!(StateCall());
        Assert.DoesNotContain(calls, c => c.Contains("secret.plist", StringComparison.Ordinal));

        Directory.Delete(Path.Combine(sim.DataDir, "Library"), recursive: true);
        Directory.CreateSymbolicLink(Path.Combine(sim.DataDir, "Library"), outside);
        var callsBefore = calls.Count;
        await hCap.Handle.Storage!.Get!(StateCall());
        Assert.DoesNotContain(calls.Skip(callsBefore), c => c.Contains("defaults export", StringComparison.Ordinal));

        var simR = MakeSimulatorLayout("UDID-R", "APP-R");
        var keep = Path.Combine(simR.DataDir, "Documents", "keep.txt");
        File.WriteAllText(keep, "precious");
        var r = StateRunners.CreateIosRunner(Sims(("UDID-R", Sim(simR))));
        var hR = await BootStateHarnessAsync(r.Runner, deviceId: "UDID-R");

        var validPlist = Bytes(
            "<?xml version=\"1.0\"?><plist version=\"1.0\"><dict><key>a</key><true/></dict></plist>"
        );
        var container = new SnapshotFile("container.tar", MakeTar([new("Documents", "directory")]));
        List<(EngineStorageData State, string Reason)> badStates =
        [
            (
                Pack(
                    new SnapshotFile(
                        "container.tar",
                        MakeTar([new("Documents", "directory"), new("Library", "symlink", LinkName: "Documents")])
                    )
                ),
                "must not replace required directory"
            ),
            (
                Pack(container, new SnapshotFile($"preferences/{new string('p', 260)}.plist", validPlist)),
                "invalid iOS preference file name"
            ),
            (
                Pack(container, new SnapshotFile($"preferences/{AppId}.plist", Bytes("<plist><broken"))),
                "not a valid plist"
            ),
            (
                Pack(container, new SnapshotFile("keychain.db", [.. StateCodec.SqliteHeader, .. Bytes("short")])),
                "not a valid SQLite database"
            ),
        ];
        foreach (var name in new[] { "Documents", "Library/Caches", "tmp" })
        {
            var data = MakeTar([TestTarEntry.File(name, "not a directory")]);
            badStates.Add((Pack(new SnapshotFile("container.tar", data)), "must not replace required directory"));
        }

        foreach (var (bad, reason) in badStates)
        {
            var refused = await RejectsAsync(
                () => hR.Handle.Storage!.Set!(bad, StateCall()),
                EngineErrorCodes.InvalidState
            );
            Assert.Matches(new Regex(reason, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)), refused.Message);
        }

        await EndAttemptAsync(hR);
        Assert.DoesNotContain(r.Calls, c =>
            c.Contains("terminate", StringComparison.Ordinal) || c.Contains("defaults", StringComparison.Ordinal)
        );
        Assert.Equal("precious", File.ReadAllText(keep));
    }

    [Fact]
    public async Task Does_not_schedule_a_wipe_when_termination_fails_before_the_first_restore_write()
    {
        var sim = MakeSimulatorLayout("UDID-1", "APP-1");
        var keep = Path.Combine(sim.DataDir, "Documents", "keep.txt");
        File.WriteAllText(keep, "untouched");
        var (runner, calls, _) = StateRunners.CreateIosRunner(
            Sims(("UDID-1", Sim(sim))),
            new IosRunnerOptions { FailTerminate = true }
        );
        var target = await BootStateHarnessAsync(runner);
        var state = Pack(new SnapshotFile("container.tar", []));
        var refused = await Assert.ThrowsAsync<EngineException>(() => target.Handle.Storage!.Set!(state, StateCall()));
        Assert.Contains("could not terminate", refused.Message, StringComparison.Ordinal);
        await EndAttemptAsync(target);
        Assert.Single(calls, command => command.Contains("terminate", StringComparison.Ordinal));
        Assert.Equal("untouched", File.ReadAllText(keep));
    }

    [Fact]
    public async Task Evicts_a_replaced_domain_before_import_fails_and_clears_partially_restored_files_at_close()
    {
        var sim = MakeSimulatorLayout("UDID-1", "APP-1");
        const string suite = "secondary.plist";
        var defaults = Map((suite, "old credentials"));
        File.WriteAllText(Path.Combine(sim.DataDir, "Library", "Preferences", suite), "old credentials");
        var (runner, _, _) = StateRunners.CreateIosRunner(Sims(("UDID-1", Sim(sim, defaults: defaults))));
        var target = await BootStateHarnessAsync(
            runner with
            {
                ExecWithStdin = (file, args, stdin, options) =>
                    args.Contains("import")
                        ? Task.FromResult(new CommandTextResult(1, "", "import failed"))
                        : runner.ExecWithStdin(file, args, stdin, options),
            }
        );
        var state = Pack(
            new SnapshotFile("container.tar", MakeTar([TestTarEntry.File("Documents/token", "new credentials")])),
            new SnapshotFile($"preferences/{suite}", Bytes("<plist><dict><key>signedIn</key><true/></dict></plist>"))
        );
        var refused = await Assert.ThrowsAsync<EngineException>(() => target.Handle.Storage!.Set!(state, StateCall()));
        Assert.Contains("could not restore iOS preferences", refused.Message, StringComparison.Ordinal);
        Assert.False(defaults.ContainsKey(suite));
        var token = Path.Combine(sim.DataDir, "Documents", "token");
        Assert.Equal("new credentials", File.ReadAllText(token));
        await EndAttemptAsync(target);
        Assert.False(File.Exists(token));
    }

    [Fact]
    public async Task Clears_destination_App_Groups_resets_keychain_and_deletes_stale_preferences_when_restoring_an_empty_snapshot()
    {
        var simA = MakeSimulatorLayout("UDID-A", "APP-A");
        var simB = MakeSimulatorLayout("UDID-B", "APP-B", GroupId);
        File.WriteAllText(Path.Combine(simB.GroupDir!, "stale.txt"), "secret");
        File.WriteAllBytes(simB.KeychainPath, MakeFakeSqlite("stale-kc"));
        var defaultsB = Map(($"{AppId}.plist", "stale"));
        File.WriteAllText(Path.Combine(simB.DataDir, "Library", "Preferences", $"{AppId}.plist"), "stale");

        var (runner, calls, _) = StateRunners.CreateIosRunner(
            Sims(("UDID-A", Sim(simA)), ("UDID-B", Sim(simB, Map((GroupId, simB.GroupDir!)), defaultsB)))
        );
        var hA = await BootStateHarnessAsync(runner, deviceId: "UDID-A");
        var emptySnapshot = await hA.Handle.Storage!.Get!(StateCall());

        var hB = await BootStateHarnessAsync(runner, deviceId: "UDID-B", slot: 1);
        await hB.Handle.Storage!.Set!(emptySnapshot, StateCall());

        Assert.False(File.Exists(Path.Combine(simB.GroupDir!, "stale.txt")));
        Assert.False(Path.Exists(Path.Combine(simB.GroupDir!, "Library", "Preferences")));
        Assert.Empty(defaultsB);
        Assert.Contains("xcrun simctl keychain UDID-B reset", calls);
    }

    [Fact]
    public async Task Fails_closed_on_missing_App_Group_keychain_backup_failure_securityd_kickstart_failure_physical_devices_non_macOS_and_missing_apps()
    {
        var simA = MakeSimulatorLayout("UDID-A", "APP-A", GroupId);
        var simB = MakeSimulatorLayout("UDID-B", "APP-B");
        File.WriteAllText(Path.Combine(simA.GroupDir!, "shared.txt"), "tok");
        File.WriteAllBytes(simA.KeychainPath, MakeFakeSqlite("kc"));
        var groups = Map((GroupId, simA.GroupDir!));

        var failBackup = StateRunners.CreateIosRunner(
            Sims(("UDID-A", Sim(simA, keychain: false))),
            new IosRunnerOptions { BackupReturnsUndefined = true }
        );
        var hFail = await BootStateHarnessAsync(failBackup.Runner, deviceId: "UDID-A");
        await RejectsAsync(() => hFail.Handle.Storage!.Get!(StateCall()), EngineErrorCodes.EngineFailure);

        var good = StateRunners.CreateIosRunner(
            Sims(("UDID-A", Sim(simA, groups)), ("UDID-B", Sim(simB, keychain: false)))
        );
        var hA = await BootStateHarnessAsync(good.Runner, deviceId: "UDID-A");
        var captured = await hA.Handle.Storage!.Get!(StateCall());

        var hB = await BootStateHarnessAsync(good.Runner, deviceId: "UDID-B", slot: 1);
        var missingGroup = await RejectsAsync(
            () => hB.Handle.Storage!.Set!(captured, StateCall()),
            EngineErrorCodes.InvalidState
        );
        Assert.Contains(GroupId, missingGroup.Message, StringComparison.Ordinal);

        var fb = StateRunners.CreateIosRunner(
            Sims(("UDID-A", Sim(simA, groups))),
            new IosRunnerOptions { KickstartFgFails = true }
        );
        var hFallback = await BootStateHarnessAsync(fb.Runner, deviceId: "UDID-A");
        await hFallback.Handle.Storage!.Set!(captured, StateCall());
        Assert.Contains(fb.Calls, c =>
            c.Contains("launchctl kickstart -k system/com.apple.securityd", StringComparison.Ordinal)
        );

        var bothFail = StateRunners.CreateIosRunner(
            Sims(("UDID-A", Sim(simA, groups))),
            new IosRunnerOptions { KickstartFgFails = true, KickstartSysFails = true }
        );
        var hBoth = await BootStateHarnessAsync(bothFail.Runner, deviceId: "UDID-A");
        await RejectsAsync(() => hBoth.Handle.Storage!.Set!(captured, StateCall()), EngineErrorCodes.EngineFailure);

        var empty = StateRunners.CreateIosRunner(Sims());
        var hPhysical = await BootStateHarnessAsync(empty.Runner, deviceKind: DeviceKind.Device);
        Assert.Null(hPhysical.Handle.Storage);
        await RejectsAsync(
            () => IosState.CaptureIosStateAsync(Context("device"), empty.Runner, CancellationToken.None),
            EngineErrorCodes.UnsupportedCapability
        );

        var linux = StateRunners.CreateIosRunner(Sims(), new IosRunnerOptions { HostPlatform = "linux" });
        var hLinux = await BootStateHarnessAsync(linux.Runner);
        Assert.Null(hLinux.Handle.Storage);
        await RejectsAsync(
            () => IosState.CaptureIosStateAsync(Context("simulator"), linux.Runner, CancellationToken.None),
            EngineErrorCodes.UnsupportedCapability
        );

        var hMissing = await BootStateHarnessAsync(empty.Runner, bundleId: "com.example.missing");
        await RejectsAsync(() => hMissing.Handle.Storage!.Get!(StateCall()), EngineErrorCodes.InvalidState);
    }

    private static MobileStateContext Context(string deviceKind, string deviceId = "UDID-1") =>
        new()
        {
            Platform = Platform.Ios,
            DeviceId = deviceId,
            DeviceKind = deviceKind,
            AppId = AppId,
            Env = NoEnvironment,
        };

    [Fact]
    public async Task Enforces_cumulative_compressed_and_uncompressed_limits_across_iOS_capture_and_restore_payloads()
    {
        var sim = MakeSimulatorLayout("UDID-LIM", "APP-LIM", GroupId);
        File.WriteAllBytes(Path.Combine(sim.DataDir, "Documents", "a.bin"), [.. Enumerable.Repeat((byte)0x41, 600)]);
        File.WriteAllBytes(Path.Combine(sim.GroupDir!, "b.bin"), [.. Enumerable.Repeat((byte)0x42, 600)]);
        var plist =
            $"<?xml version=\"1.0\"?><plist version=\"1.0\"><dict><key>k</key><string>{new string('v', 400)}</string></dict></plist>";
        var defaults = Map(($"{AppId}.plist", plist));
        var (runner, calls, _) = StateRunners.CreateIosRunner(
            Sims(("UDID-LIM", Sim(sim, Map((GroupId, sim.GroupDir!)), defaults, keychain: false)))
        );
        var context = Context("simulator", "UDID-LIM") with { DeviceKind = null };
        var signal = CancellationToken.None;

        var captured = await IosState.CaptureIosStateAsync(context, runner, signal);
        var data = (IosAppStateData)await MobileState.ParseMobileAppStateAsync(captured, Platform.Ios, AppId);

        await RejectsAsync(
            () =>
                IosState.CaptureIosStateAsync(
                    context,
                    runner,
                    signal,
                    new SnapshotLimits { MaxUncompressedBytes = 1300 }
                ),
            EngineErrorCodes.EngineFailure
        );

        var compressedLimit = (int)(captured.Data.Size - 1);
        await RejectsAsync(
            () =>
                IosState.CaptureIosStateAsync(
                    context,
                    runner,
                    signal,
                    new SnapshotLimits { MaxCompressedBytes = compressedLimit }
                ),
            EngineErrorCodes.EngineFailure
        );

        var callsBefore = calls.Count;
        var compressed = await Assert.ThrowsAsync<EngineException>(() =>
            MobileState.ParseMobileAppStateAsync(
                captured,
                Platform.Ios,
                AppId,
                new SnapshotLimits { MaxCompressedBytes = compressedLimit }
            )
        );
        Assert.Equal(EngineErrorCodes.InvalidState, compressed.Code);
        var uncompressed = await Assert.ThrowsAsync<EngineException>(() =>
            MobileState.ParseMobileAppStateAsync(
                captured,
                Platform.Ios,
                AppId,
                new SnapshotLimits { MaxUncompressedBytes = data.ContainerTar.Length + 64 }
            )
        );
        Assert.Equal(EngineErrorCodes.InvalidState, uncompressed.Code);
        await RejectsAsync(
            () =>
                IosState.RestoreIosStateAsync(
                    data,
                    context,
                    runner,
                    signal,
                    new SnapshotLimits { MaxUncompressedBytes = data.ContainerTar.Length + 64 }
                ),
            EngineErrorCodes.InvalidState
        );
        Assert.DoesNotContain(calls.Skip(callsBefore), c => c.Contains("terminate", StringComparison.Ordinal));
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
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var options = new CommandExecOptions { Env = Map(("PATH", directory), ("MARKER", marker))! };
        var refused = await Assert.ThrowsAsync<EngineException>(() =>
            DefaultStateCommandRunner.Instance.BackupSqliteAsync(source, options)
        );
        Assert.Contains("DELETE journal mode", refused.Message, StringComparison.Ordinal);
        var stagingPath = File.ReadAllText(marker).Trim();
        Assert.NotEqual(Archive.RealPath(directory), stagingPath);
        Assert.False(Path.Exists(stagingPath));
        Assert.Equal(
            ["live.db", "sqlite3", "staging-path"],
            Directory.EnumerateFileSystemEntries(directory).Select(Path.GetFileName).Order(StringComparer.Ordinal)
        );
    }

    [Fact]
    public async Task Produces_a_standalone_backup_of_a_WAL_mode_SQLite_database_that_opens_read_only_on_first_launch_without_shm()
    {
        var environment = Environment
            .GetEnvironmentVariables()
            .Cast<System.Collections.DictionaryEntry>()
            .ToDictionary(pair => (string)pair.Key, pair => (string?)pair.Value, StringComparer.Ordinal);
        var execOptions = new CommandExecOptions { Env = environment };
        CommandTextResult probe;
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
        const string init = ".headers on\n.mode column\n.timer on\n";
        Directory.CreateDirectory(Path.Combine(config, "sqlite3"));
        File.WriteAllText(Path.Combine(config, ".sqliterc"), init);
        File.WriteAllText(Path.Combine(config, "sqlite3", "sqliterc"), init);
        var srcDb = Path.Combine(srcDir, "live.db");

        // Upstream writes with `node:sqlite`; the port keeps a `sqlite3` shell open, so the WAL stays unmerged.
        var info = new System.Diagnostics.ProcessStartInfo("sqlite3")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
        };
        info.ArgumentList.Add("-init");
        info.ArgumentList.Add("/dev/null");
        info.ArgumentList.Add(srcDb);
        using var writer = System.Diagnostics.Process.Start(info)!;
        byte[]? backup;
        try
        {
            await writer.StandardInput.WriteAsync(
                "PRAGMA journal_mode=WAL; PRAGMA wal_autocheckpoint=0; CREATE TABLE items(v TEXT); INSERT INTO items VALUES ('wal-only');\nSELECT 'written';\n"
            );
            await writer.StandardInput.FlushAsync(CancellationToken.None);
            while (await writer.StandardOutput.ReadLineAsync(CancellationToken.None) is { } line && line != "written")
            { }

            Assert.Equal(-1, ReadShared(srcDb).AsSpan().IndexOf("wal-only"u8));
            Assert.NotEqual(-1, ReadShared($"{srcDb}-wal").AsSpan().IndexOf("wal-only"u8));
            File.SetUnixFileMode(srcDir, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            var env = new Dictionary<string, string?>(environment, StringComparer.Ordinal)
            {
                ["HOME"] = config,
                ["XDG_CONFIG_HOME"] = config,
            };
            backup = await DefaultStateCommandRunner.Instance.BackupSqliteAsync(srcDb, execOptions with { Env = env });
        }
        finally
        {
            File.SetUnixFileMode(srcDir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            writer.StandardInput.Close();
            await writer.WaitForExitAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(30));
        }

        Assert.NotNull(backup);
        Assert.Equal(1, backup[18]);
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

    private static byte[] ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
