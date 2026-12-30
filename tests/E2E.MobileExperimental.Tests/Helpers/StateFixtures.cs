// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Formats.Tar;
using System.Text;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.State;
using E2E.MobileExperimental.Tests.Helpers;

namespace E2E.MobileExperimental.Tests;

/// <summary>Removes the temporary directories a test made. Upstream's <c>afterEach(cleanupTempDirs)</c>; a test class derives from it.</summary>
public abstract class StateTestBase : IAsyncLifetime
{
    private readonly List<string> _tempDirs = [];
    private readonly List<Harness> _harnesses = [];

    /// <summary>A harness the test disposes. Upstream's <c>harness</c> with its <c>afterEach(disposeHarnesses)</c>.</summary>
    internal Harness NewHarness(
        HarnessOptions? options = null,
        bool pinned = true,
        IStateCommandRunner? stateRunner = null,
        Func<IStorageBackend>? createLocalStorageBackend = null
    )
    {
        var harness = Harness.Create(options, pinned, stateRunner, createLocalStorageBackend);
        lock (_harnesses)
        {
            _harnesses.Add(harness);
        }

        return harness;
    }

    /// <summary>A started worker with one open handle on a scripted device. Upstream's <c>bootStateHarness</c>.</summary>
    internal async Task<Harness> BootStateHarnessAsync(
        IStateCommandRunner runner,
        Platform platform = Platform.Ios,
        string? bundleId = "com.example.app",
        string? appPath = null,
        bool pinned = true,
        string? deviceId = null,
        DeviceKind? deviceKind = null,
        string? receiptDir = null,
        int slot = 0
    )
    {
        var h = NewHarness(
            new HarnessOptions
            {
                Platform = platform,
                BundleId = bundleId,
                AppPath = appPath,
            },
            pinned,
            runner
        );
        var id = deviceId ?? (platform == Platform.Ios ? "UDID-1" : "emulator-5554");
        var kind = deviceKind ?? (platform == Platform.Ios ? DeviceKind.Simulator : DeviceKind.Emulator);
        h.Fake.Respond("openSession", FakeDriver.DeviceInfoOf(platform, id: id, name: "Test Device", kind: kind));
        await h.StartAsync(
            new MobileResource(
                new SlotBinding("Test Device", id),
                h.Runtime.Pool.SessionFor(Guid.NewGuid().ToString(), slot, StateCodec.WireName(platform)),
                receiptDir ?? MakeTempDir()
            )
        );
        await h.OpenAsync();
        return h;
    }

    /// <summary>Upstream's <c>startAttempt</c>.</summary>
    internal static Task StartAttemptAsync(Harness h) => h.OpenAsync();

    /// <summary>Upstream's <c>endAttempt</c>.</summary>
    internal static Task EndAttemptAsync(Harness h) => h.Handle.Dispose!(Budget(10_000));

    /// <summary>A dispose with a cleanup budget: upstream's <c>{ timeoutMs, signal }</c>.</summary>
    internal static EngineDisposeOptions Budget(int timeoutMs) =>
        new() { Timeout = TimeSpan.FromMilliseconds(timeoutMs) };

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await Harness.DisposeAllAsync(_harnesses);
        _harnesses.Clear();
        RemoveTempDirs();
    }

    /// <summary>A temporary directory the test removes. Upstream's <c>makeTempDir</c>.</summary>
    protected string MakeTempDir(string prefix = "e2e-mobile-state-test-")
    {
        var dir = Directory.CreateTempSubdirectory(prefix).FullName;
        lock (_tempDirs)
        {
            _tempDirs.Add(dir);
        }

        return dir;
    }

    /// <summary>Upstream's <c>makeSimulatorLayout</c>.</summary>
    internal SimulatorLayout MakeSimulatorLayout(string udid, string appUuid, string? groupId = null)
    {
        var root = MakeTempDir($"e2e-sim-{udid}-");
        var simDataRoot = Path.Combine(root, "Devices", udid, "data");
        var dataDir = Path.Combine(simDataRoot, "Containers", "Data", "Application", appUuid);
        foreach (
            var rel in new[]
            {
                "Documents",
                "Library/Preferences",
                "Library/Application Support",
                "Library/Caches",
                "SystemData",
                "tmp",
            }
        )
        {
            Directory.CreateDirectory(Path.Combine(dataDir, rel));
        }

        File.WriteAllText(
            Path.Combine(dataDir, ".com.apple.mobile_container_manager.metadata.plist"),
            $"meta-{appUuid}"
        );
        File.WriteAllText(Path.Combine(dataDir, "SystemData", "system.bin"), "keep-me");
        string? groupDir = null;
        if (groupId is not null)
        {
            groupDir = Path.Combine(simDataRoot, "Containers", "Shared", "AppGroup", $"GRP-{appUuid}");
            Directory.CreateDirectory(Path.Combine(groupDir, "Library", "Caches"));
            Directory.CreateDirectory(Path.Combine(groupDir, "tmp"));
            File.WriteAllText(
                Path.Combine(groupDir, ".com.apple.mobile_container_manager.metadata.plist"),
                $"group-meta-{appUuid}"
            );
        }

        var keychainPath = Path.Combine(simDataRoot, "Library", "Keychains", "keychain-2-debug.db");
        Directory.CreateDirectory(Path.GetDirectoryName(keychainPath)!);
        return new SimulatorLayout(simDataRoot, dataDir, groupDir, keychainPath);
    }

    private void RemoveTempDirs()
    {
        lock (_tempDirs)
        {
            foreach (var dir in _tempDirs)
            {
                MakeWritable(dir);
                Directory.Delete(dir, recursive: true);
            }

            _tempDirs.Clear();
        }
    }

    private static void MakeWritable(string dir)
    {
        if (OperatingSystem.IsWindows() || !Directory.Exists(dir))
        {
            return;
        }

        foreach (var path in Directory.EnumerateDirectories(dir, "*", SearchOption.AllDirectories).Prepend(dir))
        {
            if (new DirectoryInfo(path).LinkTarget is null)
            {
                File.SetUnixFileMode(path, (UnixFileMode)0x1ff);
            }
        }
    }
}

internal sealed record SimulatorLayout(string SimDataRoot, string DataDir, string? GroupDir, string KeychainPath);

/// <summary>One entry of <see cref="StateFixtures.MakeTar"/>. Upstream's <c>TestTarEntry</c>.</summary>
internal sealed record TestTarEntry(
    string Name,
    string Type = "file",
    int? Mode = null,
    byte[]? Content = null,
    string? LinkName = null
)
{
    /// <summary>A file named <paramref name="name"/> holding <paramref name="content"/>: upstream's <c>{ name, content }</c>.</summary>
    public static TestTarEntry File(string name, string content) =>
        new(name, "file", null, Encoding.UTF8.GetBytes(content));
}

/// <summary>What the state tests share. Upstream's <c>helpers/state-fixtures.ts</c>.</summary>
internal static class StateFixtures
{
    /// <summary>A SQLite file header with a page size and journal modes, and a tag. Upstream's <c>makeFakeSqlite</c>.</summary>
    public static byte[] MakeFakeSqlite(string tag)
    {
        var page = new byte[512];
        StateCodec.SqliteHeader.CopyTo(page, 0);
        page[16] = 2;
        page[17] = 0;
        page[18] = 2;
        page[19] = 2;
        Encoding.UTF8.GetBytes(tag).CopyTo(page, 100);
        return page;
    }

    /// <summary>The call a test's storage read or write is given. Upstream's <c>stateCall</c>.</summary>
    public static EngineCall StateCall(int timeoutMs = 10_000, CancellationToken signal = default) =>
        new(signal, TimeSpan.FromMilliseconds(timeoutMs), OperationOrigin.Test);

    public static async Task<byte[]> MakeTarAsync(IEnumerable<TestTarEntry> entries) =>
        await Task.FromResult(MakeTar(entries));

    /// <summary>Writes the entries as a tar: pax headers where a name does not fit a ustar one. Upstream's <c>makeTar</c>.</summary>
    public static byte[] MakeTar(IEnumerable<TestTarEntry> entries)
    {
        var list = entries.ToList();
        if (list.Count == 0)
        {
            return [];
        }

        using var stream = new MemoryStream();
        using (var writer = new TarWriter(stream, TarEntryFormat.Pax, leaveOpen: true))
        {
            foreach (var e in list)
            {
                var type = e.Type switch
                {
                    "directory" => TarEntryType.Directory,
                    "symlink" => TarEntryType.SymbolicLink,
                    "link" => TarEntryType.HardLink,
                    _ => TarEntryType.RegularFile,
                };
                var mode = e.Type switch
                {
                    "directory" => 0x1ed,
                    "symlink" => 0x1ff,
                    _ => 0x1a4,
                };
                var plain =
                    Encoding.UTF8.GetByteCount(e.Name) <= 100
                    && (e.LinkName is null || Encoding.UTF8.GetByteCount(e.LinkName) <= 100);
                TarEntry entry = plain ? new UstarTarEntry(type, e.Name) : new PaxTarEntry(type, e.Name);
                if (e.LinkName is not null)
                {
                    entry.LinkName = e.LinkName;
                }

                entry.Mode = (UnixFileMode)(e.Mode ?? mode);
                entry.ModificationTime = DateTimeOffset.UnixEpoch;
                if (e.Type == "file")
                {
                    entry.DataStream = new MemoryStream(e.Content ?? []);
                }

                writer.WriteEntry(entry);
            }
        }

        return stream.ToArray();
    }

    /// <summary>The paths of a tar's entries, without a leading <c>./</c> or a trailing <c>/</c>. Upstream's <c>listTarPaths</c>.</summary>
    public static List<string> ListTarPaths(byte[] input)
    {
        using var stream = new MemoryStream(input);
        using var reader = new TarReader(stream);
        var paths = new List<string>();
        while (reader.GetNextEntry() is { } entry)
        {
            paths.Add(StateCodec.NormalizeEntryPath(entry.Name));
        }

        return paths;
    }
}

/// <summary>A runner a test scripts: each member is a delegate, so a test replaces one with a wrapper of the rest. Upstream's <c>{ ...runner, execWithStdin }</c>.</summary>
internal sealed record ScriptedRunner : IStateCommandRunner
{
    public string HostPlatform { get; init; } = "darwin";

    public required Func<
        string,
        IReadOnlyList<string>,
        CommandExecOptions,
        Task<CommandTextResult>
    > ExecText { get; init; }

    public required Func<
        string,
        IReadOnlyList<string>,
        CommandExecOptions,
        Task<CommandBufferResult>
    > ExecBuffer { get; init; }

    public required Func<
        string,
        IReadOnlyList<string>,
        byte[],
        CommandExecOptions,
        Task<CommandTextResult>
    > ExecWithStdin { get; init; }

    public required Func<string, CommandExecOptions, Task<byte[]?>> BackupSqlite { get; init; }

    Task<CommandTextResult> IStateCommandRunner.ExecTextAsync(
        string file,
        IReadOnlyList<string> args,
        CommandExecOptions options
    ) => ExecText(file, args, options);

    Task<CommandBufferResult> IStateCommandRunner.ExecBufferAsync(
        string file,
        IReadOnlyList<string> args,
        CommandExecOptions options
    ) => ExecBuffer(file, args, options);

    Task<CommandTextResult> IStateCommandRunner.ExecWithStdinAsync(
        string file,
        IReadOnlyList<string> args,
        byte[] stdin,
        CommandExecOptions options
    ) => ExecWithStdin(file, args, stdin, options);

    Task<byte[]?> IStateCommandRunner.BackupSqliteAsync(string dbPath, CommandExecOptions options) =>
        BackupSqlite(dbPath, options);
}

/// <summary>One simulator of a scripted iOS runner. Upstream's <c>FakeSimConfig</c>.</summary>
internal sealed class FakeSimConfig
{
    public required string DataDir { get; init; }

    public string? KeychainPath { get; init; }

    public Dictionary<string, string>? Groups { get; init; }

    public Dictionary<string, string>? Defaults { get; init; }
}

/// <summary>What a scripted iOS runner is told to do wrong. Upstream's options of <c>createIosRunner</c>.</summary>
internal sealed class IosRunnerOptions
{
    public string HostPlatform { get; init; } = "darwin";

    public bool KickstartFgFails { get; init; }

    public bool KickstartSysFails { get; init; }

    public bool BackupReturnsUndefined { get; init; }

    public bool FailTerminate { get; init; }

    public string? FailPreferenceDeleteOnce { get; init; }

    public int[]? FailKeychainResetCount { get; init; }
}

internal sealed record IosRunner(ScriptedRunner Runner, List<string> Calls, List<string> SqliteBackups);

internal sealed record AndroidRunner(
    ScriptedRunner Runner,
    List<string> Calls,
    List<string> Executables,
    Func<byte[]?> GetRestoredTar
);

internal static class StateRunners
{
    private static CommandTextResult Text(int exitCode, string stdout, string stderr) => new(exitCode, stdout, stderr);

    private static string Joined(string file, IReadOnlyList<string> args) => string.Join(' ', args.Prepend(file));

    /// <summary>A runner over scripted simulators. Upstream's <c>createIosRunner</c>.</summary>
    public static IosRunner CreateIosRunner(
        IReadOnlyDictionary<string, FakeSimConfig> sims,
        IosRunnerOptions? options = null
    )
    {
        options ??= new IosRunnerOptions();
        var calls = new List<string>();
        var sqliteBackups = new List<string>();
        var failDelete = options.FailPreferenceDeleteOnce;

        void Record(string file, IReadOnlyList<string> args)
        {
            lock (calls)
            {
                calls.Add(Joined(file, args));
            }
        }

        var runner = new ScriptedRunner
        {
            HostPlatform = options.HostPlatform,
            ExecText = (file, given, _) =>
            {
                Record(file, given);
                IReadOnlyList<string> args = given is [_, "--set", ..] ? ["simctl", .. given.Skip(3)] : given;
                if (file == "xcrun" && args[0] == "simctl" && args[1] == "get_app_container")
                {
                    if (!sims.TryGetValue(args[2], out var sim))
                    {
                        return Task.FromResult(Text(1, "", "No such file or directory"));
                    }

                    if (args[4] == "data")
                    {
                        return Task.FromResult(Text(0, sim.DataDir + "\n", ""));
                    }

                    var lines = (sim.Groups ?? []).Select(pair => $"{pair.Key}\t{pair.Value}").ToList();
                    return Task.FromResult(Text(0, lines.Count == 0 ? "" : string.Join('\n', lines) + "\n", ""));
                }

                if (file == "xcrun" && args[1] == "terminate")
                {
                    return Task.FromResult(Text(options.FailTerminate ? 1 : 0, "", ""));
                }

                if (file == "xcrun" && args[1] == "keychain" && args[3] == "reset")
                {
                    if (options.FailKeychainResetCount is { } remaining && remaining[0] > 0)
                    {
                        remaining[0]--;
                        return Task.FromResult(Text(1, "", "temporary keychain reset failure"));
                    }

                    if (sims.TryGetValue(args[2], out var sim) && sim.KeychainPath is { } keychain)
                    {
                        foreach (var suffix in new[] { "", "-wal", "-shm" })
                        {
                            File.Delete(keychain + suffix);
                        }
                    }

                    return Task.FromResult(Text(0, "", ""));
                }

                if (file == "xcrun" && args[3] == "launchctl")
                {
                    var target = args.Count > 6 ? args[6] : "";
                    if (target.StartsWith("user/foreground/", StringComparison.Ordinal) && options.KickstartFgFails)
                    {
                        return Task.FromResult(Text(113, "", "Could not find service"));
                    }

                    if (target.StartsWith("system/", StringComparison.Ordinal) && options.KickstartSysFails)
                    {
                        return Task.FromResult(Text(113, "", "Could not find service"));
                    }

                    return Task.FromResult(Text(0, "", ""));
                }

                if (file == "xcrun" && args[3] == "defaults" && args[4] == "delete")
                {
                    if (failDelete == Path.GetFileName(args[5]))
                    {
                        failDelete = null;
                        return Task.FromResult(Text(1, "", "temporary failure"));
                    }

                    if (sims.TryGetValue(args[2], out var sim))
                    {
                        sim.Defaults?.Remove(Path.GetFileName(args[5]));
                    }

                    if (File.Exists(args[5]))
                    {
                        File.Delete(args[5]);
                    }

                    return Task.FromResult(Text(0, "", ""));
                }

                return Task.FromResult(Text(1, "", $"unexpected: {file} {string.Join(' ', args)}"));
            },
            ExecBuffer = (file, args, _) =>
            {
                Record(file, args);
                if (file == "xcrun" && args[3] == "defaults" && args[4] == "export")
                {
                    var xml = "<?xml version=\"1.0\"?><plist version=\"1.0\"><dict/></plist>";
                    if (
                        sims.TryGetValue(args[2], out var sim)
                        && sim.Defaults?.GetValueOrDefault(Path.GetFileName(args[5])) is { } found
                    )
                    {
                        xml = found;
                    }

                    return Task.FromResult(new CommandBufferResult(0, Encoding.UTF8.GetBytes(xml), ""));
                }

                return Task.FromResult(new CommandBufferResult(1, [], "unexpected"));
            },
            ExecWithStdin = (file, args, stdin, _) =>
            {
                Record(file, args);
                if (file == "plutil" && args[0] == "-lint")
                {
                    var text = Encoding.UTF8.GetString(stdin);
                    var valid =
                        (stdin.Length >= 8 && Encoding.ASCII.GetString(stdin, 0, 8) == "bplist00")
                        || (
                            text.Contains("<plist", StringComparison.Ordinal)
                            && text.Contains("</plist>", StringComparison.Ordinal)
                        );
                    return Task.FromResult(Text(valid ? 0 : 1, "", valid ? "" : "invalid plist"));
                }

                if (file == "xcrun" && args[3] == "defaults" && args[4] == "import")
                {
                    var xml = Encoding.UTF8.GetString(stdin);
                    if (sims.TryGetValue(args[2], out var sim) && sim.Defaults is { } defaults)
                    {
                        defaults[Path.GetFileName(args[5])] = xml;
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(args[5])!);
                    File.WriteAllText(args[5], xml);
                    return Task.FromResult(Text(0, "", ""));
                }

                return Task.FromResult(Text(1, "", "unexpected"));
            },
            BackupSqlite = (dbPath, _) =>
            {
                lock (sqliteBackups)
                {
                    sqliteBackups.Add(dbPath);
                }

                if (options.BackupReturnsUndefined)
                {
                    return Task.FromResult<byte[]?>(null);
                }

                var baseBytes = File.ReadAllBytes(dbPath);
                if (File.Exists(dbPath + "-wal"))
                {
                    Encoding.UTF8.GetBytes(File.ReadAllText(dbPath + "-wal")).CopyTo(baseBytes, 200);
                }

                return Task.FromResult<byte[]?>(baseBytes);
            },
        };
        return new IosRunner(runner, calls, sqliteBackups);
    }

    /// <summary>A runner over a scripted Android device. Upstream's <c>createAndroidRunner</c>.</summary>
    public static AndroidRunner CreateAndroidRunner(
        string? currentUser = null,
        bool installed = true,
        bool offline = false,
        string access = "run-as",
        byte[]? captureStdout = null
    )
    {
        var calls = new List<string>();
        var executables = new List<string>();
        byte[]? restoredTar = null;

        void Record(string file, IReadOnlyList<string> args)
        {
            lock (calls)
            {
                calls.Add(Joined(file, args));
                executables.Add(file);
            }
        }

        var runner = new ScriptedRunner
        {
            HostPlatform = "linux",
            ExecText = (file, args, _) =>
            {
                Record(file, args);
                if (offline)
                {
                    return Task.FromResult(Text(1, "", "adb: device offline"));
                }

                if (args.Contains("get-current-user"))
                {
                    return Task.FromResult(Text(0, currentUser ?? "0", ""));
                }

                if (args.Contains("pm") && args.Contains("path"))
                {
                    return Task.FromResult(installed ? Text(0, "package:/data/app/base.apk\n", "") : Text(1, "", ""));
                }

                if (args.Contains("run-as") && args.Contains("pwd"))
                {
                    return Task.FromResult(
                        access == "run-as"
                            ? Text(0, "/data/user/0/com.example.app\n", "")
                            : Text(1, "", "run-as: package not debuggable")
                    );
                }

                if (args.Contains("id") && !args.Contains("su"))
                {
                    return Task.FromResult(Text(0, access == "root" ? "0\n" : "2000\n", ""));
                }

                if (args.Contains("su") && args.Contains("id"))
                {
                    return Task.FromResult(access == "su-root" ? Text(0, "0\n", "") : Text(1, "", "su: not found"));
                }

                if (args.Any(a => a.Contains("stat -c", StringComparison.Ordinal)))
                {
                    return Task.FromResult(Text(0, "10214:10214\n", ""));
                }

                return Task.FromResult(Text(0, "", ""));
            },
            ExecBuffer = (file, args, _) =>
            {
                Record(file, args);
                return Task.FromResult(new CommandBufferResult(0, captureStdout ?? [], ""));
            },
            ExecWithStdin = (file, args, stdin, _) =>
            {
                Record(file, args);
                restoredTar = [.. stdin];
                return Task.FromResult(Text(0, "", ""));
            },
            BackupSqlite = (_, _) => Task.FromResult<byte[]?>(null),
        };
        return new AndroidRunner(runner, calls, executables, () => restoredTar);
    }
}
