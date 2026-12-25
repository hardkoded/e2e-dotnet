// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Formats.Tar;
using System.Text;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Mobile.State;

namespace E2E.Mobile.Tests;

/// <summary>Removes the temporary directories a test made. Upstream's <c>afterEach(cleanupTempDirs)</c>; a test class derives from it.</summary>
public abstract class StateTestBase : IDisposable
{
    private readonly List<string> _tempDirs = [];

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

    /// <summary>Upstream's <c>bootStateHarness</c>, with a receipt directory the test removes unless it names one.</summary>
    internal Task<StateHarness> Boot(
        MobilePlatform platform,
        string? bundleId = null,
        string? appPath = null,
        bool pinned = true,
        string? deviceId = null,
        string? deviceKind = null,
        string? receiptDir = null,
        int slot = 0,
        IStateCommandRunner? runner = null,
        Func<IReadOnlyDictionary<string, string?>>? stateEnvironment = null,
        string? daemonBaseUrl = null,
        string? device = null
    ) =>
        StateHarness.BootAsync(
            platform,
            bundleId,
            appPath,
            pinned,
            deviceId,
            deviceKind,
            receiptDir ?? MakeTempDir(),
            slot,
            runner,
            stateEnvironment: stateEnvironment,
            daemonBaseUrl: daemonBaseUrl,
            device: device
        );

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

    public void Dispose()
    {
        GC.SuppressFinalize(this);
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

    /// <summary>A storage payload a provider hands back. Upstream's <c>blobState</c> of <c>state-lifecycle.test.ts</c>.</summary>
    public static EngineStorageData BlobState(JsonNode payload, string? expiresAt = null) =>
        new(Encoding.UTF8.GetBytes(payload.ToJsonString()), expiresAt);

    /// <summary>The call a test's storage read or write is given. Upstream's <c>stateCall</c>.</summary>
    public static OperationContext StateCall(int timeoutMs = 10_000, CancellationToken signal = default) =>
        new(OperationOrigin.Test) { Signal = signal, Timeout = TimeSpan.FromMilliseconds(timeoutMs) };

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
            ExecText = (file, args, _) =>
            {
                Record(file, args);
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

/// <summary>Upstream's <c>helpers/harness.ts</c> as the state tests use it: the engine handle over a scripted client, with its worker and attempt started and ended by hand.</summary>
internal sealed class StateHarness
{
    private readonly string _target;
    private readonly string _runId;
    private int _attempts;
    private IReadOnlyDictionary<string, string?> _env = new Dictionary<string, string?>();

    private StateHarness(Harness harness, string target, string runId)
    {
        H = harness;
        _target = target;
        _runId = runId;
        Handle = MobileEngine.BuildHandle(harness.Engine.Runtime);
    }

    public Harness H { get; }

    public EngineHandle Handle { get; }

    public FakeDeviceClient Fake => H.Fake;

    public MobileRuntime Runtime => H.Engine.Runtime;

    /// <summary>The surface of the attempt open now. Upstream's <c>h.surface</c>.</summary>
    public MobileSurface Surface => Runtime.ActiveSurfaces.Single();

    /// <summary>Whether the opened handle declares storage. Upstream's <c>handle.storage !== undefined</c>.</summary>
    public bool DeclaresStorage =>
        EngineHandleBridge.ToSessionHandle(Handle, _runId, $"a{_attempts}").Storage is not null;

    /// <summary>The names of the hooks the opened handle's storage declares. Upstream's <c>Object.keys(handle.storage)</c>.</summary>
    public IReadOnlyList<string> StorageKeys
    {
        get
        {
            var storage = EngineHandleBridge.ToSessionHandle(Handle, _runId, $"a{_attempts}").Storage;
            return
            [
                .. new[] { storage?.Get is null ? null : "get", storage?.Set is null ? null : "set" }
                    .OfType<string>()
                    .Order(StringComparer.Ordinal),
            ];
        }
    }

    public static StateHarness Create(
        Func<MobileOptions, MobileOptions>? configure = null,
        bool pinned = true,
        Func<MobileAppDeclaration, MobileAppDeclaration>? app = null,
        IStateCommandRunner? runner = null,
        string target = "ios",
        string runId = "run-1"
    )
    {
        var h = Harness.Create(configure, pinned, app);
        h.Engine.Runtime.StateRunner = runner;
        return new StateHarness(h, target, runId);
    }

    /// <summary>Upstream's <c>bootStateHarness</c>: a harness on one device, started and opened.</summary>
    public static async Task<StateHarness> BootAsync(
        MobilePlatform platform,
        string? bundleId = null,
        string? appPath = null,
        bool pinned = true,
        string? deviceId = null,
        string? deviceKind = null,
        string? receiptDir = null,
        int slot = 0,
        IStateCommandRunner? runner = null,
        Func<string, string?>? readEnvironment = null,
        Func<IReadOnlyDictionary<string, string?>>? stateEnvironment = null,
        string? receiptRoot = null,
        string? daemonBaseUrl = null,
        string? device = null
    )
    {
        var h = Create(
            options => options with { Platform = platform, Device = device },
            pinned,
            app => app with { BundleId = bundleId ?? (pinned ? "Settings" : null), AppPath = appPath },
            runner,
            platform.WireName()
        );
        if (readEnvironment is not null)
        {
            h.Runtime.ReadEnvironment = readEnvironment;
        }

        if (stateEnvironment is not null)
        {
            h.Runtime.StateEnvironment = stateEnvironment;
        }

        if (daemonBaseUrl is not null)
        {
            h.H.Environment["AGENT_DEVICE_DAEMON_BASE_URL"] = daemonBaseUrl;
        }

        var id = deviceId ?? (platform == MobilePlatform.Ios ? "UDID-1" : "emulator-5554");
        var kind = deviceKind ?? (platform == MobilePlatform.Ios ? "simulator" : "emulator");
        h.Fake.Respond(DeviceMethods.DevicesBoot, _ => new JsonObject
        {
            ["platform"] = platform.WireName(),
            ["target"] = "mobile",
            ["device"] = "Test Device",
            ["id"] = id,
            ["kind"] = kind,
            ["booted"] = true,
        });
        await h.StartAsync(slot, receiptDir ?? receiptRoot, device).ConfigureAwait(false);
        await h.OpenAsync().ConfigureAwait(false);
        return h;
    }

    /// <summary>A worker's data for one device bound to slot 0, as <c>prepare</c> leaves it. Upstream's <c>resource</c> of <c>h.start</c>.</summary>
    public static MobileWorkerData WorkerData(string target, string receiptDir, string? device = null) =>
        new()
        {
            RunId = "run-1",
            TargetName = target,
            WorkerSlot = 0,
            Env = new Dictionary<string, string>
            {
                [DeviceBindings.Variable(target)] = DeviceBindings.Encode([new SlotBinding { Device = device }]),
                [DeviceBindings.ReceiptVariable(target)] = receiptDir,
            },
        };

    /// <summary>Starts a worker of the v2 engine and opens one handle on it. Upstream's <c>engine.start!(…)</c> then <c>worker.launch(…)</c>.</summary>
    public static async Task<(EngineWorker Worker, EngineSessionHandle Handle)> LaunchAsync(
        Engine<MobileWorkerData> engine,
        MobileWorkerData data,
        string projectRoot
    )
    {
        var worker = await engine
            .Start!(
                new EngineStartOptions<MobileWorkerData>
                {
                    Worker = data,
                    ProjectRoot = projectRoot,
                    OnNotice = _ => { },
                }
            )
            .ConfigureAwait(false);
        try
        {
            return (worker, await worker.Open(new EngineOpenOptions { AttemptId = "a1" }).ConfigureAwait(false));
        }
        catch
        {
            await worker.Dispose(new EngineDisposeOptions()).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Starts the worker of a slot: its bindings and receipt directory travel in the environment, as <c>prepare</c> leaves them. Upstream's <c>h.start({ resource })</c>.</summary>
    public Task StartAsync(int slot = 0, string? receiptDir = null, string? device = null)
    {
        var env = new Dictionary<string, string?>
        {
            [DeviceBindings.Variable(_target)] = DeviceBindings.Encode([
                .. Enumerable.Range(0, slot + 1).Select(_ => new SlotBinding { Device = device }),
            ]),
        };
        if (receiptDir is not null)
        {
            env[DeviceBindings.ReceiptVariable(_target)] = receiptDir;
        }

        return StartAsync(env, slot);
    }

    /// <summary>Starts the worker a <c>prepare</c> prepared. Upstream's <c>h.start({ resource })</c>.</summary>
    public Task StartAsync(MobilePrepareResult prepared, int slot = 0, string? receiptDir = null)
    {
        var env = new Dictionary<string, string?>(Harness.WorkerEnv(prepared));
        var directory = receiptDir ?? prepared.ReceiptDir;
        if (directory is not null)
        {
            env[DeviceBindings.ReceiptVariable(_target)] = directory;
        }

        return StartAsync(env, slot);
    }

    private async Task StartAsync(IReadOnlyDictionary<string, string?> env, int slot)
    {
        _env = env;
        await Handle
            .Init!(
                new EngineInitInfo
                {
                    RunId = _runId,
                    TargetName = _target,
                    WorkerSlot = slot,
                    Env = env,
                    ProjectRoot = H.Root,
                    Log = _ => { },
                }
            )
            .ConfigureAwait(false);
    }

    /// <summary>Starts an attempt. Upstream's <c>h.open()</c>.</summary>
    public async Task OpenAsync()
    {
        _attempts++;
        await Handle
            .StartAttempt!(
                new EngineAttemptContext
                {
                    AttemptId = $"a{_attempts}",
                    ArtifactsDir = Path.Combine(H.Root, "artifacts"),
                    ResolveSecret = (_, _) => throw new InvalidOperationException("no secrets"),
                    AppLog = _ => { },
                    Navigation = _ => { },
                    Environment = _ => { },
                }
            )
            .ConfigureAwait(false);
    }

    /// <summary>Ends the attempt. Upstream's <c>handle.dispose()</c> (<c>endAttempt</c>).</summary>
    public Task EndAttemptAsync(int timeoutMs = 10_000, CancellationToken signal = default) =>
        Handle.EndAttempt!(
            new EngineCleanupContext(signal, TimeSpan.FromMilliseconds(timeoutMs)) { AttemptId = $"a{_attempts}" }
        );

    /// <summary>Disposes the worker. Upstream's <c>h.worker.dispose()</c>.</summary>
    public Task DisposeWorkerAsync(
        int timeoutMs = 10_000,
        CancellationToken? reuse = null,
        CancellationToken signal = default
    ) =>
        Handle.Dispose!(
            new EngineDisposeContext
            {
                CleanupTimeout = TimeSpan.FromMilliseconds(timeoutMs),
                Signal = signal,
                ReuseSignal = reuse,
            }
        );

    /// <summary>Upstream's <c>handle.storage.get(call)</c>.</summary>
    public Task<EngineStorageData> GetStorageAsync(OperationContext call) => Handle.State!.Capture!(call);

    /// <summary>Upstream's <c>handle.storage.set(state, call)</c>.</summary>
    public Task SetStorageAsync(EngineStorageData state, OperationContext call) => Handle.State!.Restore!(state, call);

    /// <summary>Upstream's <c>handle.openApp(options, call)</c>.</summary>
    public Task OpenAppAsync(OperationContext call) => Handle.Session!.OpenApp!(null, call);

    /// <summary>Upstream's <c>handle.observe({}, call)</c>.</summary>
    public Task ObserveAsync(OperationContext call) => Handle.Observe!(call, null);
}

/// <summary>A device provider with storage hooks a test scripts. Upstream's object literals of <c>DeviceProvider</c> in the state tests.</summary>
internal sealed class StorageTestProvider : IDeviceProvider
{
    public StorageTestProvider(
        string name,
        string leaseId = "leased",
        string? device = null,
        StorageHooks? storage = null,
        Func<DeviceLease>? leaseFactory = null
    )
    {
        Name = name;
        LeaseId = leaseId;
        LeaseDevice = device;
        Storage = storage;
        LeaseFactory = leaseFactory;
    }

    public string Name { get; }

    public string LeaseId { get; }

    public string? LeaseDevice { get; }

    public IDeviceProviderStorage? Storage { get; }

    private Func<DeviceLease>? LeaseFactory { get; }

    public Task<DeviceLease> AcquireAsync(DeviceRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(
            LeaseFactory is not null
                ? LeaseFactory()
                : new DeviceLease
                {
                    Id = LeaseId,
                    Device = LeaseDevice,
                    Daemon = new DeviceDaemon("https://farm.example.test"),
                }
        );

    public Task ReleaseAsync(DeviceLease lease, DeviceReleaseContext context, CancellationToken cancellationToken) =>
        Task.CompletedTask;
}

/// <summary>The three hooks of a provider's storage, each a delegate. Upstream's <c>storage: { get, set, clear }</c>.</summary>
internal sealed class StorageHooks : IDeviceProviderStorage
{
    public Func<DeviceLease, DeviceStorageContext, CancellationToken, Task<EngineStorageData>> Get { get; init; } =
        (_, _, _) => Task.FromResult(StateFixtures.BlobState(new JsonObject()));

    public Func<DeviceLease, EngineStorageData, DeviceStorageContext, CancellationToken, Task> Set { get; init; } =
        (_, _, _, _) => Task.CompletedTask;

    public Func<DeviceLease, DeviceStorageContext, CancellationToken, Task> Clear { get; init; } =
        (_, _, _) => Task.CompletedTask;

    Task<EngineStorageData> IDeviceProviderStorage.GetAsync(
        DeviceLease lease,
        DeviceStorageContext context,
        CancellationToken cancellationToken
    ) => Get(lease, context, cancellationToken);

    Task IDeviceProviderStorage.SetAsync(
        DeviceLease lease,
        EngineStorageData storage,
        DeviceStorageContext context,
        CancellationToken cancellationToken
    ) => Set(lease, storage, context, cancellationToken);

    Task IDeviceProviderStorage.ClearAsync(
        DeviceLease lease,
        DeviceStorageContext context,
        CancellationToken cancellationToken
    ) => Clear(lease, context, cancellationToken);
}
