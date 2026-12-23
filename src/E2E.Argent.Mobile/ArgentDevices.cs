// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Mobile;
using E2E.Mobile.Lease;

namespace E2E.Argent.Mobile;

/// <summary>What a test swaps in <see cref="ArgentDevices"/>: the lease's daemon, the machine's processes, the client package, and where files and downloads go. .NET-only: upstream's tests mock modules instead.</summary>
internal sealed class ArgentDevicesHost
{
    public static ArgentDevicesHost Default { get; } = new();

    public IArgentDaemon Daemon { get; init; } = ArgentDaemon.Instance;

    public LeaseTeardown Teardown { get; init; } = LeaseTeardown.Default;

    /// <summary>The <c>argent-cloud</c> executable the package installs for this machine, given the cache directory (upstream's <c>binaryPath()</c> of the <c>argent-cloud</c> package).</summary>
    public Func<string, CancellationToken, Task<string>> PackagedClient { get; init; } =
        ArgentCloudPackage.BinaryPathAsync;

    public HttpClient Http { get; init; } = ArgentDevices.SharedHttp;

    /// <summary>sha256 of agent-device's prebuilt iOS simulator runner, by agent-device version.</summary>
    public IDictionary<string, string> RunnerSha256 { get; init; } = ArgentDevices.RunnerSha256;

    /// <summary>Where lease directories are made (upstream's <c>tmpdir()</c>).</summary>
    public string LeaseRoot { get; init; } = Path.GetTempPath();
}

/// <summary>
/// One Argent Cloud machine and simulator per worker slot, driven by a local agent-device daemon whose <c>xcrun simctl</c> and runner
/// launch go to the cloud through <c>argent-cloud</c>, the same way Argent Cloud runs Maestro (upstream's <c>argent()</c>,
/// <c>provider.ts</c>). It runs iOS simulators only, on macOS and Linux. Each worker logs in its own <c>argent-cloud</c> session, acquires
/// a machine, installs the build, and releases the machine when the run ends; a watchdog releases it if the test host dies first.
/// </summary>
public sealed partial class ArgentDevices : IDeviceProvider
{
    private static readonly string[] ShimNames = ["xcodebuild", "xcrun", "plutil"];

    private readonly ArgentDevicesOptions _options;
    private readonly ArgentDevicesHost _host;
    private readonly ConcurrentDictionary<string, Held> _held = new(StringComparer.Ordinal);

    /// <summary>The emulator acquisition in flight, so workers that start together ask for one emulator at a time.</summary>
    private Task _lastEmulator = Task.CompletedTask;

    /// <summary>Creates the provider; throws <c>INVALID_CONFIG</c> for an option it cannot use.</summary>
    public ArgentDevices(ArgentDevicesOptions? options = null)
        : this(options, ArgentDevicesHost.Default) { }

    internal ArgentDevices(ArgentDevicesOptions? options, ArgentDevicesHost host)
    {
        _options = options ?? new ArgentDevicesOptions();
        _host = host;
        if (_options.Device is not null && string.IsNullOrWhiteSpace(_options.Device))
        {
            throw Invalid(
                $"ArgentDevices: Device must be a simulator name, such as 'iPhone 17 Pro', or an Android preset id, such as 'pixel_10', not {JsonSerializer.Serialize(_options.Device)}"
            );
        }

        if (_options.ApiLevel is <= 0)
        {
            throw Invalid($"ArgentDevices: ApiLevel must be an Android API level, such as 36, not {_options.ApiLevel}");
        }

        if (_options.ArgentCloud is not null && string.IsNullOrWhiteSpace(_options.ArgentCloud))
        {
            throw Invalid(
                $"ArgentDevices: ArgentCloud must be the path to an argent-cloud executable, not {JsonSerializer.Serialize(_options.ArgentCloud)}"
            );
        }

        if (_options.AcquireTimeout is <= 0)
        {
            throw Invalid(
                $"ArgentDevices: AcquireTimeout must be a positive whole number of seconds, not {_options.AcquireTimeout}"
            );
        }

        if (_options.ReversePorts?.Any(static port => port is <= 0 or >= 65_536) == true)
        {
            throw Invalid(
                $"ArgentDevices: ReversePorts must be port numbers, not [{string.Join(", ", _options.ReversePorts)}]"
            );
        }
    }

    /// <inheritdoc />
    public string Name => "Argent Cloud";

    /// <summary>What <see cref="AcquireAsync"/> holds for one lease until release.</summary>
    private sealed class Held(
        string dir,
        string cache,
        string stateDir,
        CloudSession session,
        Dictionary<string, string?> daemonEnv
    )
    {
        public string Dir { get; } = dir;

        /// <summary>The cache directory of the run's environment.</summary>
        public string Cache { get; } = cache;

        public string StateDir { get; } = stateDir;

        public CloudSession Session { get; } = session;

        public Dictionary<string, string?> DaemonEnv { get; } = daemonEnv;

        public CancellationTokenSource KeepaliveAbort { get; } = new();

        /// <summary>The keepalive loop, which release stops and waits for.</summary>
        public Task? Keepalive { get; set; }

        public bool DaemonStarted { get; set; }

        /// <summary>Set once <c>argent-cloud login</c> succeeded: only then is there a session to log out.</summary>
        public bool LoggedIn { get; set; }

        /// <summary>The adb bound to the leased Android emulator, null on an iOS lease.</summary>
        public AdbBound? Adb { get; set; }
    }

    /// <inheritdoc />
    public async Task<DeviceLease> AcquireAsync(DeviceRequest request, CancellationToken cancellationToken)
    {
        var android = request.Platform == MobilePlatform.Android;
        if (!android && _options.ApiLevel is not null)
        {
            throw Invalid("argent(): apiLevel is for Android targets; pick an iOS simulator by name with device");
        }

        if (OperatingSystem.IsWindows())
        {
            throw Invalid(
                "ArgentDevices runs on macOS and Linux only; its shims are POSIX shell scripts and argent-cloud has no Windows build"
            );
        }

        var apiKey = request.Env.GetValueOrDefault("ARGENT_CLOUD_API_KEY")?.Trim();
        if (string.IsNullOrEmpty(apiKey))
        {
            throw Invalid("ArgentDevices requires ARGENT_CLOUD_API_KEY in the run environment");
        }

        var installed = AgentDeviceVersion.Pinned;
        if (installed != request.AgentDeviceVersion)
        {
            throw Invalid(
                $"E2E.Argent.Mobile uses agent-device {installed}, but E2E.Mobile uses {request.AgentDeviceVersion}. Install matching versions."
            );
        }

        if (request.AppPath is not null && !File.Exists(request.AppPath) && !Directory.Exists(request.AppPath))
        {
            throw Invalid($"ArgentDevices: the app at AppPath {request.AppPath} does not exist; build it first");
        }

        // Android reaches its emulators through the local adb; find it in the run's PATH or Android SDK.
        var adbBin = android ? await AndroidAdb.FindAdbAsync(request.Env, cancellationToken) : null;
        if (android && adbBin is null)
        {
            throw Invalid(
                "argent() reaches Android emulators through adb, which it cannot find. Install the Android SDK Platform-Tools, then put adb on PATH or set ANDROID_HOME"
            );
        }

        // agent-device sends a DEVELOPER_DIR from the run with every command, over the daemon's stand-in Xcode.
        var developerDir = request.Env.GetValueOrDefault("DEVELOPER_DIR")?.Trim();
        if (!android && !string.IsNullOrEmpty(developerDir) && !XcodeReadable(developerDir))
        {
            throw Invalid(
                $"ArgentDevices: DEVELOPER_DIR is {developerDir}, where agent-device finds no Xcode version files. Unset it: without an Xcode the provider uses a stand-in"
            );
        }

        var hostPath = request.Env.GetValueOrDefault("PATH") ?? "";
        var cache = CacheDir(request.Env);

        // Private whatever the umask: agent-device refuses the stand-in Xcode in it if others could change it.
        Directory.CreateDirectory(cache, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.SetUnixFileMode(cache, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var standIn = !android && (!OperatingSystem.IsMacOS() || !XcodeReadable(developerDir));

        // agent-device also refuses it under a directory others can change: found now, not after leasing.
        var exposed = standIn ? await OpenAncestorAsync(Path.GetDirectoryName(cache)!).ConfigureAwait(false) : null;
        if (exposed is not null)
        {
            throw Invalid(
                $"ArgentDevices keeps a stand-in Xcode in {cache}, but {exposed} above it can be changed by other users, so agent-device would refuse it. Make {exposed} writable only by you{(OperatingSystem.IsMacOS() ? "" : ", or set XDG_CACHE_HOME to a directory only you can change")}"
            );
        }

        var configured = _options.ArgentCloud ?? request.Env.GetValueOrDefault("ARGENT_CLOUD_BIN")?.Trim();

        // A path is relative to the project, not to this process's directory; every later process gets it absolute.
        var bin = string.IsNullOrEmpty(configured)
            ? await PackagedClientAsync(cache, cancellationToken).ConfigureAwait(false)
            : Path.GetFullPath(configured, request.ProjectRoot);
        if (!File.Exists(bin) || !IsExecutable(bin))
        {
            throw Invalid(
                $"ArgentDevices cannot run argent-cloud: {bin} is not an executable{(configured is not null && !configured.Contains('/', StringComparison.Ordinal) ? " (a bare name is a file in the project root; PATH is not searched)" : "")}. Fix ARGENT_CLOUD_BIN or the ArgentCloud option, or unset both to use the client E2E.Argent.Mobile installs"
            );
        }

        // Before leasing: a machine that can't reach GitHub holds no cloud machine; an Android lease reaches its
        // emulators through adb, not through the iOS runner.
        var runnerApp = android
            ? null
            : await SharedRunnerAsync(installed, cache, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var logs = LogsDir(cache);
        var dir = MakeLeaseDirectory(_host.LeaseRoot);
        var name = $"e2e-{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(dir)))[..12]}";
        Held? resource = null;
        try
        {
            // Every argent-cloud call of the lease, the shims' and the watchdog's too, starts the client by this link: the client
            // picks its commands by the name it is started as, and this one is argent-cloud.
            var clientLink = Path.Combine(dir, "argent-cloud");
            File.CreateSymbolicLink(clientLink, bin);
            var sessionEnv = DefinedEnv(request.Env);

            // An ARGENT_CLOUD_SESSION left in the run's environment would put every lease in one session.
            sessionEnv["ARGENT_CLOUD_SESSION"] = name;
            sessionEnv["ARGENT_CLOUD_API_KEY"] = apiKey;
            sessionEnv["ARGENT_CLOUD_CLIENT"] = Client;
            var session = new CloudSession(clientLink, sessionEnv);
            var binDir = Path.Combine(dir, "bin");
            var clientShims = Path.Combine(dir, "argent-cloud-shims");
            var hostScript = Path.Combine(dir, "agent-device-host.cjs");
            var daemonEnv = WithoutAgentDeviceSettings(sessionEnv);
            if (adbBin is not null)
            {
                // An Android lease's daemon only finds adb on its PATH.
                daemonEnv["PATH"] = $"{Path.GetDirectoryName(adbBin)}:{hostPath}";
            }
            else
            {
                daemonEnv["PATH"] = $"{binDir}:{hostPath}";
                daemonEnv["ARGENT_HOST_PATH"] = hostPath;
                daemonEnv["ARGENT_CLOUD_SHIMS"] = clientShims;
                daemonEnv["ARGENT_CLOUD_BIN"] = clientLink;
                daemonEnv["ARGENT_LEASE_DIR"] = dir;
                daemonEnv["AGENT_DEVICE_HOME"] = Path.Combine(dir, "home");

                // Copied out by release for a lease that went wrong.
                daemonEnv["ARGENT_SHIM_LOG"] = Path.Combine(dir, "shims.log");

                // The daemon must outlive idle stretches: a worker that found it gone would start one without the shims.
                daemonEnv["AGENT_DEVICE_DAEMON_IDLE_TIMEOUT_MS"] = "0";

                // Where the shim lays out the release runner as agent-device's build.
                daemonEnv["AGENT_DEVICE_IOS_RUNNER_DERIVED_PATH"] = Path.Combine(dir, "derived");

                // agent-device keys its runner leases on the simulator's udid alone, which two machines may share.
                daemonEnv["AGENT_DEVICE_IOS_RUNNER_LEASE_DIR"] = Path.Combine(dir, "runner-leases");

                // The daemon believes it runs on a Mac, whose xcrun, xcodebuild and plutil are the shims.
                daemonEnv["NODE_OPTIONS"] = string.Join(
                    ' ',
                    new[]
                    {
                        sessionEnv.GetValueOrDefault("NODE_OPTIONS"),
                        $"--require {JsonSerializer.Serialize(hostScript)}",
                    }.Where(static part => !string.IsNullOrEmpty(part))
                );
            }
            resource = new Held(dir, cache, Path.Combine(dir, "state"), session, daemonEnv);
            _held[name] = resource;
            WriteShimResource("agent-device-host.cjs", hostScript);

            // With this process's start time, so that the watchdog takes no later process with its pid for it.
            var ownerStart = (await _host.Teardown.IdentifyAsync(Environment.ProcessId).ConfigureAwait(false))?.Start;
            var watchdogEnv = new Dictionary<string, string?>(sessionEnv, StringComparer.Ordinal)
            {
                ["NODE_OPTIONS"] = null,
                ["ARGENT_LEASE_DIR"] = dir,
                ["ARGENT_LEASE_OWNER"] = Environment.ProcessId.ToString(CultureInfo.InvariantCulture),
                ["ARGENT_LEASE_OWNER_START"] = ownerStart,
                ["ARGENT_SHIM_LOG"] = Path.Combine(logs, $"{name}.watchdog.log"),
            };
            await StartWatchdogAsync(dir, hostPath, watchdogEnv, cancellationToken).ConfigureAwait(false);
            await ArgentCloudClient.LoginAsync(session, cancellationToken).ConfigureAwait(false);
            resource.LoggedIn = true;
            if (android)
            {
                return await AcquireAndroidAsync(name, request, resource, adbBin!, daemonEnv, cancellationToken)
                    .ConfigureAwait(false);
            }

            var machine = await ArgentCloudClient
                .AcquireAsync(session, _options.AcquireTimeout ?? 600, cancellationToken)
                .ConfigureAwait(false);
            request.Log($"{name}: acquired {machine}");
            resource.Keepalive = KeepaliveAsync(name, resource, request.Log);

            var simulator = ArgentCloudClient.PickSimulator(
                await ArgentCloudClient.SimulatorsAsync(session, cancellationToken).ConfigureAwait(false),
                _options.Device
            );
            if (simulator is null)
            {
                throw Invalid(
                    _options.Device is null
                        ? $"Argent Cloud machine {machine} has no iPhone simulator"
                        : $"Argent Cloud machine {machine} has no simulator named \"{_options.Device}\""
                );
            }

            if (simulator.State != "Booted")
            {
                request.Log($"{name}: booting {simulator.Name}");
            }

            await ArgentCloudClient.BootAsync(session, simulator.Udid, cancellationToken).ConfigureAwait(false);
            Directory.CreateDirectory(binDir);
            foreach (var shim in ShimNames)
            {
                WriteShimResource(shim, Path.Combine(binDir, shim), executable: true);
            }

            WriteShimResource("xctestconfiguration.plist", Path.Combine(binDir, "xctestconfiguration.plist"));

            // The node shims run on this runtime, not on whichever node comes first on the host's PATH.
            File.CreateSymbolicLink(Path.Combine(binDir, "node"), NodePath(hostPath));
            await ArgentCloudClient.InstallShimsAsync(session, clientShims, cancellationToken).ConfigureAwait(false);
            if (runnerApp is not null)
            {
                daemonEnv["ARGENT_RUNNER_APP"] = runnerApp;
            }
            if (standIn)
            {
                daemonEnv["DEVELOPER_DIR"] = StandInXcode(cache);
            }

            foreach (var port in _options.ReversePorts ?? [])
            {
                await ArgentCloudClient
                    .ReverseAsync(session, simulator.Udid, port, cancellationToken)
                    .ConfigureAwait(false);
            }

            resource.DaemonStarted = true;
            await _host
                .Daemon.StartAsync(
                    new DriverRequest(resource.StateDir, MobilePlatform.Ios, simulator.Udid),
                    daemonEnv,
                    cancellationToken
                )
                .ConfigureAwait(false);
            request.Log($"{name}: {simulator.Name} ({simulator.Udid})");
            var lease = new DeviceLease
            {
                Id = name,
                Client = new JsonObject { ["stateDir"] = resource.StateDir },
                DeviceId = simulator.Udid,
            };
            if (request.AppPath is null)
            {
                return lease;
            }

            // Install the build here, as hosted providers do, so the suite needs no install fixture.
            await ArgentCloudClient
                .CallAsync(
                    session,
                    ["simctl", "install", simulator.Udid, request.AppPath],
                    cancellationToken,
                    TimeSpan.FromMinutes(10)
                )
                .ConfigureAwait(false);
            string installedApp;
            try
            {
                installedApp = await BundleIdAsync(request.AppPath, daemonEnv, binDir, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception) when (request.App is not null && !cancellationToken.IsCancellationRequested)
            {
                installedApp = request.App;
            }

            request.Log($"{name}: installed {installedApp}");
            return new DeviceLease
            {
                Id = lease.Id,
                Client = lease.Client,
                DeviceId = lease.DeviceId,
                InstalledApp = installedApp,
            };
        }
        catch (Exception cause)
        {
            using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            try
            {
                if (resource is null)
                {
                    TryDeleteDirectory(dir);
                }
                else
                {
                    await ReleaseAsync(name, resource, bound.Token, request.Log, failed: true).ConfigureAwait(false);
                }
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(
                    $"Argent Cloud lease failed: {cause.Message}; cleanup also failed: {cleanup.Message}",
                    cause,
                    cleanup
                );
            }

            throw;
        }
    }

    /// <summary>Starts the adb server and acquires one Android emulator through the cloud client; one at a time.</summary>
    private async Task<AndroidEmulatorInfo> AcquireEmulatorAsync(
        AdbTool tool,
        Held resource,
        CancellationToken cancellationToken
    )
    {
        // One emulator at a time: workers that start together do not race to start adb or to lease a local port.
        await _lastEmulator.ConfigureAwait(false);
        await AndroidAdb.StartServerAsync(tool, cancellationToken).ConfigureAwait(false);
        return await AndroidEmulator
            .AcquireAsync(
                resource.Session,
                _options.Device,
                _options.ApiLevel,
                _options.AcquireTimeout ?? 600,
                cancellationToken
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Acquires an Android emulator through the local adb, connects it, opens the reverse ports, starts the daemon for its
    /// serial, and installs the build (upstream's android branch of <c>provider.ts</c>).
    /// </summary>
    private async Task<DeviceLease> AcquireAndroidAsync(
        string name,
        DeviceRequest request,
        Held resource,
        string adbBin,
        Dictionary<string, string?> daemonEnv,
        CancellationToken cancellationToken
    )
    {
        var tool = new AdbTool(adbBin, DefinedEnv(request.Env));

        // One emulator at a time: workers that start together do not race to start adb or to lease a local port.
        var emulatorTask = AcquireEmulatorAsync(tool, resource, cancellationToken);
        _lastEmulator = emulatorTask;

        var emulator = await emulatorTask.ConfigureAwait(false);
        request.Log($"{name}: acquired {emulator.Label} ({emulator.Serial})");
        resource.Adb = new AdbBound(tool, emulator.Serial);
        await AndroidAdb.ConnectAsync(tool, emulator.Serial, cancellationToken).ConfigureAwait(false);
        resource.Keepalive = TouchKeepaliveAsync(name, resource, tool, emulator.Serial, request.Log);

        foreach (var port in _options.ReversePorts ?? [])
        {
            await AndroidAdb.ReversePortAsync(tool, emulator.Serial, port, cancellationToken).ConfigureAwait(false);
        }

        resource.DaemonStarted = true;
        await _host
            .Daemon.StartAsync(
                new DriverRequest(resource.StateDir, MobilePlatform.Android, emulator.Serial),
                daemonEnv,
                cancellationToken
            )
            .ConfigureAwait(false);

        var lease = new DeviceLease
        {
            Id = name,
            Client = new JsonObject { ["stateDir"] = resource.StateDir },
            DeviceId = emulator.Serial,
        };
        if (request.AppPath is not null)
        {
            // Install the build through the lease's daemon, as hosted providers do (upstream's installLeasedApp).
            DeviceClientFactory connect = static (string session, DeviceConnection? connection) =>
                DeviceClientConfig.For(session, connection).Connect();
            lease = await AgentDeviceLeases
                .InstallLeasedAppAsync(connect, request, lease, cancellationToken)
                .ConfigureAwait(false);
            if (lease.InstalledApp is not null)
            {
                request.Log($"{name}: installed {lease.InstalledApp}");
            }
        }

        return lease;
    }

    /// <summary>The keepalive of an Android lease: touches the emulator every 60 seconds (upstream's <c>stayAwake</c> with <c>touch</c>).</summary>
    [SlopwatchSuppress("SW003", "A cancel on release stops the keepalive loop; the release owns its outcome")]
    private Task TouchKeepaliveAsync(string name, Held resource, AdbTool tool, string serial, Action<string> log)
    {
        return Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(60));
            try
            {
                while (await timer.WaitForNextTickAsync(resource.KeepaliveAbort.Token).ConfigureAwait(false))
                {
                    try
                    {
                        await AndroidAdb.TouchAsync(tool, serial, resource.KeepaliveAbort.Token).ConfigureAwait(false);
                    }
                    catch (Exception error)
                    {
                        log($"{name}: keepalive failed: {error.Message}");
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Released.
            }
        });
    }

    /// <inheritdoc />
    public async Task ReleaseAsync(DeviceLease lease, DeviceReleaseContext context, CancellationToken cancellationToken)
    {
        if (_held.TryGetValue(lease.Id, out var resource))
        {
            await ReleaseAsync(lease.Id, resource, cancellationToken, context.Log).ConfigureAwait(false);
        }
    }

    /// <summary><paramref name="failed"/>: the lease's acquire failed, so its logs are kept.</summary>
    [SlopwatchSuppress(
        "SW003",
        "Best-effort cleanup or probe: a failure of it is secondary to the caller's own outcome"
    )]
    private async Task ReleaseAsync(
        string id,
        Held resource,
        CancellationToken cancellationToken,
        Action<string> log,
        bool failed = false
    )
    {
        await resource.KeepaliveAbort.CancelAsync().ConfigureAwait(false);
        if (resource.Keepalive is not null)
        {
            await resource.Keepalive.ConfigureAwait(false);
        }

        resource.KeepaliveAbort.Dispose();

        var errors = new List<Exception>();
        if (resource.DaemonStarted)
        {
            try
            {
                await _host
                    .Daemon.StopAsync(resource.StateDir, resource.DaemonEnv, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception error)
            {
                errors.Add(error);
            }
        }

        // The runner's xcodebuild shim tears its tunnel down through the session's daemon, and an argent-cloud
        // call after `daemon stop` would start another one: wait while the shim or its janitor still runs.
        for (
            var deadline = Environment.TickCount64 + 10_000;
            Environment.TickCount64 < deadline
                && !cancellationToken.IsCancellationRequested
                && await _host.Teardown.ShimRunningAsync(resource.Dir).ConfigureAwait(false);

        )
        {
            await Task.Delay(250, CancellationToken.None).ConfigureAwait(false);
        }

        // The Android emulator is reached through the local adb: forget it before the lease's directory goes.
        if (resource.Adb is not null)
        {
            await AndroidAdb.DisconnectAsync(resource.Adb.Tool, resource.Adb.Serial).ConfigureAwait(false);
        }

        // From here on the shim's teardown makes no argent-cloud call; the tunnel goes with the session's daemon.
        try
        {
            await File.WriteAllTextAsync(Path.Combine(resource.Dir, "released"), "", CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            // The directory is gone already.
            System.Diagnostics.Debug.WriteLine(cause.Message);
        }

        // Logging out releases the machine; the orchestrator erases its simulators for the next tenant. On a budget of its own: the
        // release's may be spent by now, and this is what stops the machine's billing.
        var loggedOut = true;
        if (resource.LoggedIn)
        {
            using var logoutBound = new CancellationTokenSource(TimeSpan.FromSeconds(70));
            try
            {
                await ArgentCloudClient.LogoutAsync(resource.Session, logoutBound.Token).ConfigureAwait(false);
            }
            catch (Exception error)
            {
                errors.Add(error);
                loggedOut = false;
            }
        }

        try
        {
            await ArgentCloudClient.StopSessionAsync(resource.Session).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            errors.Add(error);
        }

        if (failed || errors.Count > 0)
        {
            KeepLogs(id, resource.Dir, resource.Cache, log);
        }

        // Kept when logout failed, and handed to the lease's watchdog, which logs out now and removes it.
        if (loggedOut)
        {
            TryDeleteDirectory(resource.Dir);
        }
        else
        {
            try
            {
                await File.WriteAllTextAsync(
                        Path.Combine(resource.Dir, LeaseTeardown.Unreleased),
                        "",
                        CancellationToken.None
                    )
                    .ConfigureAwait(false);
            }
            catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
            {
                // The directory is gone already.
                System.Diagnostics.Debug.WriteLine(cause.Message);
            }
        }

        _held.TryRemove(id, out _);
        if (errors.Count > 0)
        {
            throw new AggregateException(
                $"Could not fully release Argent Cloud session {id}: {string.Join("; ", errors.Select(static error => error.Message))}",
                errors
            );
        }
    }

    [SlopwatchSuppress(
        "SW003",
        "Best-effort cleanup or probe: a failure of it is secondary to the caller's own outcome"
    )]
    private Task KeepaliveAsync(string name, Held resource, Action<string> log) =>
        Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(60));
            try
            {
                while (await timer.WaitForNextTickAsync(resource.KeepaliveAbort.Token).ConfigureAwait(false))
                {
                    try
                    {
                        await ArgentCloudClient
                            .CallAsync(resource.Session, ["keepalive"], resource.KeepaliveAbort.Token)
                            .ConfigureAwait(false);
                    }
                    catch (Exception error) when (error is not OperationCanceledException)
                    {
                        log($"{name}: keepalive failed: {error.Message}");
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Released.
                System.Diagnostics.Debug.WriteLine("ignored");
            }
        });

    private static ConfigurationException Invalid(string message) => new("INVALID_CONFIG", message);

    [SlopwatchSuppress(
        "SW003",
        "Best-effort cleanup or probe: a failure of it is secondary to the caller's own outcome"
    )]
    private static void TryDeleteDirectory(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            // Not removable now: the watchdog, or the next run's temp cleanup, finds it.
            System.Diagnostics.Debug.WriteLine(cause.Message);
        }
    }
}
