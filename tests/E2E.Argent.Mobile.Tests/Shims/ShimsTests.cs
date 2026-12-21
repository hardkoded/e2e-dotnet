// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using E2E.Mobile;

namespace E2E.Argent.Mobile.Tests.Shims;

/// <summary>
/// Ports <c>packages/argent-cloud/tests/unit/shims.test.ts</c>: the embedded shims and the lease watchdog, run as upstream runs them.
/// </summary>
public sealed class ShimsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("argent-shim-").FullName;

    [SlopwatchSuppress(
        "SW003",
        "Best-effort cleanup: a failure here is secondary to the outcome the test already asserted"
    )]
    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that failed may leave a process holding a file in the tree; the temp dir is still removed by the OS.
        }
    }

    private static string Node()
    {
        foreach (
            var entry in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(
                ':',
                StringSplitOptions.RemoveEmptyEntries
            )
        )
        {
            var candidate = Path.Combine(entry, "node");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return "node";
    }

    private static ProcessStartInfo StartInfo(
        string program,
        IEnumerable<string> arguments,
        IReadOnlyDictionary<string, string?>? env = null
    )
    {
        var start = new ProcessStartInfo(program) { UseShellExecute = false };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        if (env is not null)
        {
            start.Environment.Clear();
            foreach (var (key, value) in env)
            {
                if (value is not null)
                {
                    start.Environment[key] = value;
                }
            }
        }

        return start;
    }

    private static (int Code, string Stdout, string Stderr) RunSync(
        string program,
        IEnumerable<string> arguments,
        IReadOnlyDictionary<string, string?>? env = null
    ) => RunAsync(program, arguments, env).GetAwaiter().GetResult();

    private static async Task<(int Code, string Stdout, string Stderr)> RunAsync(
        string program,
        IEnumerable<string> arguments,
        IReadOnlyDictionary<string, string?>? env = null,
        int timeoutSeconds = 30
    )
    {
        var start = StartInfo(program, arguments, env);
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        using var process = Process.Start(start)!;
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        var output = process.StandardOutput.ReadToEndAsync(bound.Token);
        var error = process.StandardError.ReadToEndAsync(bound.Token);
        try
        {
            await process.WaitForExitAsync(bound.Token);
            return (process.ExitCode, await output, await error);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                try
                {
                    await process.WaitForExitAsync(stop.Token);
                }
                catch (OperationCanceledException)
                {
                    throw new TimeoutException($"`{Path.GetFileName(program)}` did not exit after being killed");
                }
            }

            throw new TimeoutException($"`{Path.GetFileName(program)}` did not exit within {timeoutSeconds} s");
        }
    }

    private static async Task WaitForExitAsync(Process process, int seconds, string what)
    {
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        try
        {
            await process.WaitForExitAsync(bound.Token);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                try
                {
                    await process.WaitForExitAsync(stop.Token);
                }
                catch (OperationCanceledException)
                {
                    throw new TimeoutException($"{what} did not exit after being killed");
                }
            }

            throw new TimeoutException($"{what} did not exit within {seconds} s");
        }
    }

    private sealed class Detached(Process wrapper, int pid, string exitFile) : IDisposable
    {
        private readonly Process _wrapper = wrapper;
        private readonly string _exitFile = exitFile;
        private bool _exited;

        public int Pid { get; } = pid;

        /// <summary>The exit code of the process (<see langword="null"/> when a signal killed it), once it exits.</summary>
        public async Task<int?> ExitAsync(int withinSeconds = 10)
        {
            using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(withinSeconds));
            try
            {
                await _wrapper.WaitForExitAsync(bound.Token);
            }
            catch (OperationCanceledException)
            {
                if (Posix.Exists(Pid))
                {
                    Posix.Kill(-Pid, Posix.Sigkill);
                    Posix.Kill(Pid, Posix.Sigkill);
                }

                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                try
                {
                    await _wrapper.WaitForExitAsync(stop.Token);
                }
                catch (OperationCanceledException)
                {
                    if (!_wrapper.HasExited)
                    {
                        _wrapper.Kill(entireProcessTree: true);
                    }

                    throw new TimeoutException("the detached launcher did not exit after its child was stopped");
                }

                _exited = true;
                throw new TimeoutException($"the detached process did not exit within {withinSeconds} s");
            }

            _exited = true;
            using var document = JsonDocument.Parse(File.ReadAllText(_exitFile));
            var code = document.RootElement.GetProperty("code");
            return code.ValueKind == JsonValueKind.Null ? null : code.GetInt32();
        }

        public void Signal(int signal) => Posix.Kill(Pid, signal);

        public void KillGroup() => Posix.Kill(-Pid, Posix.Sigkill);

        [SlopwatchSuppress(
            "SW003",
            "Best-effort cleanup: a failure here is secondary to the outcome the test already asserted"
        )]
        public void Dispose()
        {
            if (!_exited)
            {
                KillGroup();
                if (Posix.Exists(Pid))
                {
                    Posix.Kill(Pid, Posix.Sigkill);
                }
            }

            try
            {
                _wrapper.WaitForExit(2000);
            }
            catch (InvalidOperationException)
            {
                // The launcher already exited.
            }

            if (!_wrapper.HasExited)
            {
                _wrapper.Kill(entireProcessTree: true);
            }

            _wrapper.Dispose();
            try
            {
                File.Delete(_exitFile);
            }
            catch (IOException)
            {
                // No temp file left.
            }
        }
    }

    /// <summary>Starts <paramref name="program"/> detached, leading its own process group, as Node's <c>spawn(..., { detached: true })</c>.</summary>
    private async Task<Detached> StartDetachedAsync(
        string program,
        IReadOnlyList<string> arguments,
        IReadOnlyDictionary<string, string?>? env = null
    )
    {
        const string Launcher = """
            const { spawn } = require('node:child_process');
            const fs = require('node:fs');
            const [pidFile, exitFile, program, ...args] = process.argv.slice(1);
            const child = spawn(program, args, { detached: true, stdio: 'ignore', env: process.env });
            if (!child.pid) { process.stderr.write('spawn failed\n'); process.exit(1); }
            try {
              fs.writeFileSync(pidFile, String(child.pid));
            } catch (error) {
              try { process.kill(-child.pid, 'SIGKILL'); } catch {}
              try { child.kill('SIGKILL'); } catch {}
              process.stderr.write(String(error) + '\n');
              process.exit(1);
            }
            child.on('exit', (code, signal) => {
              try { fs.writeFileSync(exitFile, JSON.stringify({ code, signal })); } catch {}
              process.exit(0);
            });
            """;
        var stem = Path.Combine(_root, $"detached-{Guid.NewGuid():N}");
        var pidFile = stem + ".pid";
        var exitFile = stem + ".exit";
        var launcherArgs = new List<string> { "-e", Launcher, pidFile, exitFile, program };
        launcherArgs.AddRange(arguments);
        var wrapper = Process.Start(StartInfo(Node(), launcherArgs, env))
            ?? throw new InvalidOperationException("the detached launcher did not start");
        try
        {
            await UntilAsync("the detached process", () =>
                (File.Exists(pidFile) && new FileInfo(pidFile).Length > 0) || wrapper.HasExited
            );
            if (!File.Exists(pidFile) || new FileInfo(pidFile).Length == 0)
            {
                throw new InvalidOperationException("the detached launcher exited before publishing the child's pid");
            }

            var pid = int.Parse(File.ReadAllText(pidFile), CultureInfo.InvariantCulture);
            return new Detached(wrapper, pid, exitFile);
        }
        catch (Exception)
        {
            if (!wrapper.HasExited)
            {
                wrapper.Kill(entireProcessTree: true);
            }

            wrapper.Dispose();
            throw;
        }
    }

    private static async Task UntilAsync(string what, Func<bool> check, int seconds = 10)
    {
        for (var deadline = Environment.TickCount64 + seconds * 1000L; !check(); )
        {
            if (Environment.TickCount64 > deadline)
            {
                throw new TimeoutException($"timed out waiting for {what}");
            }

            await Task.Delay(50);
        }
    }

    private static void StopGroup(int pid) => Posix.Kill(-pid, Posix.Sigkill);

    private static string ExtractShim(string directory, string name, bool executable = false)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, name);
        using (
            var resource = typeof(ArgentDevices).Assembly.GetManifestResourceStream($"E2E.Argent.Mobile.Shims.{name}")
                ?? throw new InvalidOperationException($"E2E.Argent.Mobile carries no shim {name}")
        )
        using (var file = File.Create(path))
        {
            resource.CopyTo(file);
        }

        File.SetUnixFileMode(
            path,
            executable
                ? UnixFileMode.UserRead
                    | UnixFileMode.UserWrite
                    | UnixFileMode.UserExecute
                    | UnixFileMode.GroupRead
                    | UnixFileMode.GroupExecute
                    | UnixFileMode.OtherRead
                    | UnixFileMode.OtherExecute
                : UnixFileMode.UserRead | UnixFileMode.UserWrite
        );
        return path;
    }

    private string Shims() => Path.Combine(_root, "shims");

    private string Shim(string name, bool executable = false) => ExtractShim(Shims(), name, executable);

    private static int DeadPid()
    {
        using var process = Process.Start(StartInfo(Node(), ["-e", ""]))!;
        WaitForExitAsync(process, 10, "the dead pid process").GetAwaiter().GetResult();
        return process.Id;
    }

    // On a Mac the platform is darwin already.
    [LinuxOnlyFact]
    public async Task Partial_TellsAgentDeviceAndTheLeaseDriverTheyRunOnAMacAndNoOtherNodeScript()
    {
        var host = Shim("agent-device-host.cjs");
        var printer = Path.Combine(_root, "print-platform.cjs");
        File.WriteAllText(printer, "console.log(process.platform); process.exit(0);\n");
        // The printer exits before the entry runs, so the entry is only named.
        string Platform(string entry) =>
            RunSync(Node(), ["--require", host, "--require", printer, entry]).Stdout.Trim();

        Assert.Equal("darwin", Platform((await AgentDeviceDaemon.AgentDeviceAsync()).Bin));
        // The upstream driver is a Node script of argent-cloud; the port runs it in process (still partial: only the path shape is checked).
        Assert.Equal("darwin", Platform(Path.Combine(_root, "argent-cloud", "src", "driver.ts")));
        // Installed from npm, the driver runs from the package's own directory, not the workspace's.
        Assert.Equal(
            "darwin",
            Platform(Path.Combine(_root, "node_modules", "@e2e-dev", "argent-cloud", "dist", "driver.js"))
        );
        Assert.Equal("linux", Platform(printer));
    }

    // Only Linux has /proc to read a process group from without `ps`.
    [LinuxOnlyFact]
    public async Task StopsTheLeasesAgentDeviceDaemonAfterTheOwnerDiedWithoutPs()
    {
        var lease = Path.Combine(_root, "lease");
        var state = Path.Combine(lease, "state");
        Directory.CreateDirectory(state);
        var client = Path.Combine(lease, "argent-cloud");
        File.WriteAllText(client, "#!/bin/sh\nexit 0\n");
        File.SetUnixFileMode(client, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        // Started for the lease's state directory, leading its own process group as agent-device's daemon does.
        using var daemon = await StartDetachedAsync(
            Node(),
            ["-e", "setInterval(() => {}, 1000)"],
            new Dictionary<string, string?> { ["AGENT_DEVICE_STATE_DIR"] = state }
        );
        try
        {
            File.WriteAllText(Path.Combine(state, "daemon.json"), JsonSerializer.Serialize(new { pid = daemon.Pid }));
            var owner = DeadPid();
            using var watchdog = Process.Start(
                StartInfo(
                    Node(),
                    [Shim("lease-watchdog.mjs")],
                    new Dictionary<string, string?>
                    {
                        // No `ps` on PATH, as in a slim container.
                        ["PATH"] = _root,
                        ["HOME"] = _root,
                        ["ARGENT_LEASE_DIR"] = lease,
                        ["ARGENT_LEASE_OWNER"] = owner.ToString(CultureInfo.InvariantCulture),
                        ["ARGENT_CLOUD_SESSION"] = "test",
                    }
                )
            )!;
            await WaitForExitAsync(watchdog, 10, "the watchdog");
            await daemon.ExitAsync(withinSeconds: 1);
            Assert.False(Directory.Exists(lease));
        }
        finally
        {
            daemon.Signal(Posix.Sigkill);
        }
    }

    /// <summary>
    /// Runs the lease watchdog for the stand-in daemon <paramref name="pid"/>, if any, once its owner has died, until it exits,
    /// failing after 10 s; <paramref name="env"/> adds to its environment. Returns the lease directory.
    /// </summary>
    private async Task<string> RunWatchdogAsync(
        int? pid = null,
        IReadOnlyDictionary<string, string?>? env = null,
        string logout = "exit 0",
        Func<string, Task>? before = null
    )
    {
        var lease = Path.Combine(_root, "lease");
        var state = Path.Combine(lease, "state");
        Directory.CreateDirectory(state);
        // Where the provider links the client.
        var client = Path.Combine(lease, "argent-cloud");
        File.WriteAllText(client, $"#!/bin/sh\n[ \"$1\" = logout ] && {logout}\nexit 0\n");
        File.SetUnixFileMode(client, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        if (pid is not null)
        {
            File.WriteAllText(Path.Combine(state, "daemon.json"), JsonSerializer.Serialize(new { pid = pid.Value }));
        }

        if (before is not null)
        {
            await before(lease);
        }

        var owner = DeadPid();
        var variables = new Dictionary<string, string?>
        {
            ["PATH"] = Environment.GetEnvironmentVariable("PATH"),
            ["HOME"] = _root,
            ["ARGENT_LEASE_DIR"] = lease,
            ["ARGENT_LEASE_OWNER"] = owner.ToString(CultureInfo.InvariantCulture),
            ["ARGENT_CLOUD_SESSION"] = "test",
        };
        if (env is not null)
        {
            foreach (var (key, value) in env)
            {
                variables[key] = value;
            }
        }

        using var child = Process.Start(StartInfo(Node(), [Shim("lease-watchdog.mjs")], variables))!;
        await WaitForExitAsync(child, 10, "the watchdog");
        return lease;
    }

    [Fact]
    public async Task ReleasesTheLeaseOnceItsOwnersPidIsAnotherProcess()
    {
        // Runs under the owner's pid, but started at another time than the owner did.
        using var other = Process.Start(StartInfo(Node(), ["-e", "setInterval(() => {}, 1000)"]))!;
        try
        {
            var lease = await RunWatchdogAsync(
                env: new Dictionary<string, string?>
                {
                    ["ARGENT_LEASE_OWNER"] = other.Id.ToString(CultureInfo.InvariantCulture),
                    ["ARGENT_LEASE_OWNER_START"] = "Thu Jan  1 00:00:00 1970",
                }
            );
            Assert.False(Directory.Exists(lease));
        }
        finally
        {
            other.Kill(entireProcessTree: true);
            other.WaitForExit(5000);
        }
    }

    [Fact]
    public async Task KeepsTheLeaseDirectoryWhenLogoutFails()
    {
        var lease = await RunWatchdogAsync(
            env: new Dictionary<string, string?> { ["ARGENT_SHIM_LOG"] = Path.Combine(_root, "watchdog.log") },
            logout: "exit 1"
        );
        Assert.True(Directory.Exists(lease));
        Assert.Contains("logout failed 3 times", File.ReadAllText(Path.Combine(_root, "watchdog.log")));
    }

    [Fact]
    public async Task LogsOutAtOnceWhileItsOwnerStillRunsALeaseWhoseReleaseCouldNotLogOut()
    {
        var calls = Path.Combine(_root, "calls");
        var lease = await RunWatchdogAsync(
            env: new Dictionary<string, string?>
            {
                ["ARGENT_LEASE_OWNER"] = Environment.ProcessId.ToString(CultureInfo.InvariantCulture),
                ["FAKE_CALLS"] = calls,
            },
            logout: "echo out >>\"$FAKE_CALLS\"; exit 0",
            before: dir =>
            {
                File.WriteAllText(Path.Combine(dir, "unreleased"), "");
                return Task.CompletedTask;
            }
        );
        Assert.Equal("out\n", File.ReadAllText(calls));
        Assert.False(Directory.Exists(lease));
    }

    [Fact]
    public async Task StopsAProcessLeftInTheDaemonsGroupOnceItsOwnerDied()
    {
        using var fake = await FakeDaemon.StartAsync(_root, FakeDaemon.When.Now, Path.Combine(_root, "lease", "state"));
        try
        {
            var recorder = await fake.ChildAsync();
            await RunWatchdogAsync(fake.Pid);
            Assert.False(FakeDaemon.Running(recorder));
        }
        finally
        {
            fake.Kill();
            fake.KillChildIfStarted();
        }
    }

    [Fact]
    public async Task SignalsNoLeaderlessGroupThatHasNoneOfTheProcessesItHadWhileTheDaemonRanAfterItsOwnerDied()
    {
        // The process the daemon starts as it exits stands for one of another group that took over its id.
        using var fake = await FakeDaemon.StartAsync(
            _root,
            FakeDaemon.When.OnSigterm,
            Path.Combine(_root, "lease", "state")
        );
        try
        {
            await RunWatchdogAsync(fake.Pid);
            var bystander = await fake.ChildAsync();
            await Task.Delay(500);
            Assert.True(FakeDaemon.Running(bystander));
        }
        finally
        {
            fake.Kill();
            fake.KillChildIfStarted();
        }
    }

    // An argent-cloud for the runner shim: its log stream prints a line of noise at once and its banner after FAKE_BANNER_MS, then
    // reports each runner launched after that: the first fails to listen when FAKE_FIRST_LISTEN_FAILS is set, the others listen.
    // A launch before the banner goes unseen.
    private const string FakeRunnerHost = """
        #!/usr/bin/env node
        const fs = require('node:fs');
        const args = process.argv.slice(2);
        const dir = process.env.FAKE_DIR;
        const record = (line) => fs.appendFileSync(dir + '/calls', line + '\n');
        const launches = () => fs.readFileSync(dir + '/launches', 'utf8').split('\n').filter(Boolean);
        record(args[0] === 'spawn' ? 'spawn log stream' : args.join(' '));
        if (args[0] === 'spawn') {
          process.on('SIGTERM', () => { record('stream stopped'); process.exit(0); });
          console.log('getpwuid_r did not find a match for uid 603');
          setTimeout(() => {
            record('stream started');
            let seen = launches().length;
            let reported = 0;
            if (process.env.FAKE_STREAM_EXITS) {
              const watch = setInterval(() => {
                if (launches().length > seen) {
                  clearInterval(watch);
                  console.log('authenticated with ' + process.env.ARGENT_CLOUD_API_KEY);
                  process.exit(0);
                }
              }, 10);
            }
            console.log('Filtering the log data using "process == Runner"');
            if (!process.env.FAKE_STREAM_EXITS) {
              setInterval(() => {
                for (const port of launches().slice(seen)) {
                  seen++;
                  const failed = reported++ === 0 && process.env.FAKE_FIRST_LISTEN_FAILS;
                  console.log('AGENT_DEVICE_RUNNER_LISTENER_' + (failed ? 'FAILED' : 'READY') + ' port=' + port);
                }
              }, 50);
            }
          }, Number(process.env.FAKE_BANNER_MS));
        } else if (args[0] === 'simctl' && args[1] === 'listapps') {
          const app = '/Users/host/Library/Developer/CoreSimulator/Devices/U1/data/Containers/Bundle/Application/A/Runner.app';
          console.log(JSON.stringify({ 'dev.runner': { Path: app } }));
        } else if (args[0] === 'simctl' && args[1] === 'launch') {
          fs.appendFileSync(dir + '/launches', process.env.SIMCTL_CHILD_AGENT_DEVICE_RUNNER_PORT + '\n');
        } else if (args[0] === 'forward' && args[1] === 'start' && process.env.FAKE_FORWARD_HANGS) {
          setInterval(() => {}, 1000);
        }
        """;

    private sealed class Runner(Detached shim, string root, string lease) : IDisposable
    {
        public int Pid => shim.Pid;

        public Task<int?> Exited => shim.ExitAsync();

        public string Lease { get; } = lease;

        public string[] Calls() =>
            File.Exists(Path.Combine(root, "calls"))
                ? File.ReadAllText(Path.Combine(root, "calls"))
                    .Split('\n')
                    .Where(static line => line.Length > 0)
                    .ToArray()
                : [];

        public string[] Launched() =>
            File.Exists(Path.Combine(root, "launches"))
                ? File.ReadAllText(Path.Combine(root, "launches"))
                    .Split('\n')
                    .Where(static line => line.Length > 0)
                    .ToArray()
                : [];

        public string[] Work() =>
            Directory.Exists(Lease)
                ? Directory
                    .EnumerateFileSystemEntries(Lease)
                    .Select(Path.GetFileName)
                    .Where(static name =>
                        name is not null && name.StartsWith("argent-xcodebuild-", StringComparison.Ordinal)
                    )
                    .Select(static name => name!)
                    .ToArray()
                : [];

        public void Signal(int signal) => shim.Signal(signal);

        public void KillGroup() => shim.KillGroup();

        public void Dispose()
        {
            shim.KillGroup();
            shim.Dispose();
        }
    }

    /// <summary>
    /// Starts the xcodebuild shim's <c>test-without-building</c> for a runner whose xctestrun names local port 41234, against
    /// <see cref="FakeRunnerHost"/>, and waits until it forwards that port. Plists are JSON, which a stand-in plutil prints as they are.
    /// </summary>
    private async Task<Runner> StartRunnerAsync(IReadOnlyDictionary<string, string?>? env = null, bool forwards = true)
    {
        var bin = Path.Combine(_root, "bin");
        var lease = Path.Combine(_root, "lease");
        var products = Path.Combine(_root, "products");
        Directory.CreateDirectory(bin);
        Directory.CreateDirectory(lease);
        Directory.CreateDirectory(Path.Combine(products, "Runner.app"));
        File.WriteAllText(Path.Combine(_root, "calls"), "");
        File.WriteAllText(Path.Combine(_root, "launches"), "");
        var client = Path.Combine(bin, "argent-cloud");
        File.WriteAllText(client, FakeRunnerHost);
        var plutil = Path.Combine(bin, "plutil");
        File.WriteAllText(plutil, "#!/bin/sh\n[ \"$5\" = - ] && exec cat\nexec cat \"$5\"\n");
        const UnixFileMode mode =
            UnixFileMode.UserRead
            | UnixFileMode.UserWrite
            | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead
            | UnixFileMode.GroupExecute
            | UnixFileMode.OtherRead
            | UnixFileMode.OtherExecute;
        File.SetUnixFileMode(client, mode);
        File.SetUnixFileMode(plutil, mode);
        File.WriteAllText(
            Path.Combine(products, "Runner.app", "Info.plist"),
            JsonSerializer.Serialize(
                new Dictionary<string, string>
                {
                    ["CFBundleIdentifier"] = "dev.runner",
                    ["CFBundleExecutable"] = "Runner",
                }
            )
        );
        var xctestrun = Path.Combine(products, "Runner.xctestrun");
        File.WriteAllText(
            xctestrun,
            JsonSerializer.Serialize(
                new Dictionary<string, object>
                {
                    ["RunnerUITests"] = new Dictionary<string, object>
                    {
                        ["TestHostPath"] = "__TESTROOT__/Runner.app",
                        ["TestBundlePath"] = "__TESTHOST__/PlugIns/RunnerUITests.xctest",
                        ["UITargetAppPath"] = "__TESTROOT__/Runner.app",
                        ["EnvironmentVariables"] = new Dictionary<string, string>
                        {
                            ["AGENT_DEVICE_RUNNER_PORT"] = "41234",
                        },
                    },
                }
            )
        );
        var variables = new Dictionary<string, string?>
        {
            ["PATH"] = $"{bin}:{Environment.GetEnvironmentVariable("PATH")}",
            ["ARGENT_CLOUD_BIN"] = client,
            ["ARGENT_LEASE_DIR"] = lease,
            ["ARGENT_SHIM_LOG"] = Path.Combine(_root, "shims.log"),
            ["FAKE_DIR"] = _root,
            ["FAKE_BANNER_MS"] = "0",
        };
        if (env is not null)
        {
            foreach (var (key, value) in env)
            {
                variables[key] = value;
            }
        }

        Shim("xctestconfiguration.plist");
        var shim = await StartDetachedAsync(
            Node(),
            [
                Shim("xcodebuild"),
                "test-without-building",
                "-xctestrun",
                xctestrun,
                "-destination",
                "platform=iOS Simulator,id=U1",
            ],
            variables
        );
        var runner = new Runner(shim, _root, lease);
        try
        {
            if (forwards)
            {
                await UntilAsync("the forward", () =>
                    runner.Calls().Any(static call => call.StartsWith("forward start", StringComparison.Ordinal))
                );
            }

            return runner;
        }
        catch (Exception)
        {
            runner.Dispose();
            throw;
        }
    }

    [Fact]
    public async Task LaunchesTheRunnerOnceItsLogStreamHasStartedOnAnotherPortAfterAFailedListenerAndForwardsAgentDevicesPortToIt()
    {
        // Later than the shim's former fixed wait.
        using var runner = await StartRunnerAsync(
            new Dictionary<string, string?> { ["FAKE_BANNER_MS"] = "3500", ["FAKE_FIRST_LISTEN_FAILS"] = "1" }
        );
        try
        {
            var made = runner.Calls();
            var started = Array.IndexOf(made, "stream started");
            Assert.True(started > -1);
            Assert.True(
                started
                    < Array.FindIndex(made, static call => call.StartsWith("simctl launch", StringComparison.Ordinal))
            );
            var ports = runner.Launched();
            Assert.Equal(2, ports.Length);
            Assert.Equal(
                [$"forward start U1 41234:{ports[1]}"],
                made.Where(static call => call.StartsWith("forward start", StringComparison.Ordinal))
            );
        }
        finally
        {
            runner.Signal(Posix.Sigterm);
            await runner.Exited;
        }
    }

    [Fact]
    public async Task FailsAtOnceWhenTheRunnersLogStreamExitsAfterItsBannerNotAfterTheRunnersStartupTimeAndLogsItsOutputWithoutTheKey()
    {
        using var runner = await StartRunnerAsync(
            new Dictionary<string, string?>
            {
                ["FAKE_STREAM_EXITS"] = "1",
                ["ARGENT_CLOUD_API_KEY"] = "sk-sentinel-key",
            },
            forwards: false
        );
        Assert.Equal(1, await runner.Exited);
        Assert.Contains(runner.Calls(), static call => call.StartsWith("simctl launch", StringComparison.Ordinal));
        Assert.DoesNotContain(runner.Calls(), static call =>
            call.StartsWith("forward start", StringComparison.Ordinal)
        );
        var logged = File.ReadAllText(Path.Combine(runner.Lease, "..", "shims.log"));
        Assert.Contains("the runner's log stream exited", logged);
        Assert.Contains("authenticated with [ARGENT_CLOUD_API_KEY]", logged);
        Assert.DoesNotContain("sk-sentinel-key", logged);
    }

    [Fact]
    public void LogsAPlistItCannotReadWithoutTheKeyBeforeTheRunnerStarts()
    {
        var plutil = Path.Combine(_root, "plutil");
        File.WriteAllText(plutil, "#!/bin/sh\necho \"denied for $ARGENT_CLOUD_API_KEY\" >&2\nexit 1\n");
        File.SetUnixFileMode(plutil, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var result = RunSync(
            Node(),
            [Shim("xcodebuild"), "test-without-building", "-xctestrun", Path.Combine(_root, "Runner.xctestrun")],
            new Dictionary<string, string?>
            {
                ["PATH"] = $"{_root}:{Environment.GetEnvironmentVariable("PATH")}",
                ["ARGENT_CLOUD_API_KEY"] = "sk-sentinel-key",
            }
        );
        Assert.Equal(1, result.Code);
        var output = result.Stdout + result.Stderr;
        Assert.Contains("denied for [ARGENT_CLOUD_API_KEY]", output);
        Assert.DoesNotContain("sk-sentinel-key", output);
    }

    [Fact]
    public async Task TearsTheTunnelTheRunnerAndTheLogStreamDownAfterTheRunnerShimIsSigkilled()
    {
        using var runner = await StartRunnerAsync();
        runner.Signal(Posix.Sigkill);
        await runner.Exited;
        await UntilAsync("the janitor's teardown", () =>
            runner.Work().Length == 0 && runner.Calls().Contains("stream stopped")
        );
        var made = runner.Calls();
        Assert.Contains("forward stop 41234", made);
        Assert.Contains("simctl terminate U1 dev.runner", made);
        Assert.Contains("stream stopped", made);
    }

    [Fact]
    public async Task StopsTheTunnelAfterTheRunnerShimsGroupIsSigkilledWhileTheForwardStarts()
    {
        using var runner = await StartRunnerAsync(new Dictionary<string, string?> { ["FAKE_FORWARD_HANGS"] = "1" });
        // As agent-device stops the runner: the hung `forward start` dies with the shim.
        runner.KillGroup();
        await runner.Exited;
        await UntilAsync("the janitor's teardown", () => runner.Work().Length == 0);
        Assert.Contains("forward stop 41234", runner.Calls());
    }

    [Fact]
    public async Task MakesNoArgentCloudCallInTheTeardownOfAReleasedLeaseWhoseSessionIsLoggingOut()
    {
        using var runner = await StartRunnerAsync();
        File.WriteAllText(Path.Combine(runner.Lease, "released"), "");
        runner.Signal(Posix.Sigkill);
        await runner.Exited;
        await UntilAsync("the janitor's teardown", () =>
            runner.Work().Length == 0 && runner.Calls().Contains("stream stopped")
        );
        var made = runner.Calls();
        Assert.Contains("stream stopped", made);
        Assert.DoesNotContain(made, static call =>
            call.StartsWith("forward stop", StringComparison.Ordinal)
            || call.StartsWith("simctl terminate", StringComparison.Ordinal)
        );
    }

    [Fact]
    public void LaysTheReleaseRunnerOutWhereAgentDeviceLooksForItsBuildForTestingProducts()
    {
        var release = Path.Combine(_root, "Runner.app");
        Directory.CreateDirectory(release);
        File.WriteAllText(Path.Combine(release, "Info.plist"), "runner info");
        foreach (var symroot in new string?[] { null, Path.Combine(_root, "symroot") })
        {
            var derived = Path.Combine(_root, "derived");
            var products = symroot ?? Path.Combine(derived, "Build", "Products");
            Directory.CreateDirectory(products);
            File.WriteAllText(Path.Combine(products, "stale.xctestrun"), "");
            var arguments = new List<string> { Shim("xcodebuild"), "build-for-testing", "-derivedDataPath", derived };
            if (symroot is not null)
            {
                arguments.Add($"SYMROOT={symroot}");
            }

            var result = RunSync(
                Node(),
                arguments,
                new Dictionary<string, string?>
                {
                    ["PATH"] = Environment.GetEnvironmentVariable("PATH"),
                    ["ARGENT_RUNNER_APP"] = release,
                }
            );
            Assert.Equal(0, result.Code);
            var xctestruns = Directory
                .EnumerateFileSystemEntries(products)
                .Select(Path.GetFileName)
                .Where(static entry => entry is not null && entry.EndsWith(".xctestrun", StringComparison.Ordinal))
                .ToArray();
            Assert.Single(xctestruns);
            var xctestrun = File.ReadAllText(Path.Combine(products, xctestruns[0]!));
            foreach (var key in new[] { "TestHostPath", "UITargetAppPath" })
            {
                var match = Regex.Match(xctestrun, $"<key>{key}</key><string>__TESTROOT__/([^<]+)</string>");
                Assert.True(match.Success, $"no {key} in {xctestrun}");
                var app = Path.Combine(products, match.Groups[1].Value);
                Assert.Equal("runner info", File.ReadAllText(Path.Combine(app, "Info.plist")));
            }
        }
    }

    // An argent-cloud recorder: it reports "Recording started" after FAKE_START_MS, ignoring SIGINT until then as argent-cloud does
    // under a shell; on SIGINT it writes the movie to its last argument and exits. Under FAKE_HELD, it reports only once the test
    // creates the calls file's `.released` sibling.
    private const string FakeRecorder = """
        #!/usr/bin/env node
        const fs = require('node:fs');
        const out = process.argv[process.argv.length - 1];
        const record = (line) => fs.appendFileSync(process.env.FAKE_CALLS, line + '\n');
        record('running');
        process.on('SIGINT', () => {});
        process.on('SIGTERM', () => { record('SIGTERM'); process.exit(143); });
        setTimeout(() => {
          process.removeAllListeners('SIGINT');
          process.on('SIGINT', () => { record('SIGINT'); setTimeout(() => { fs.writeFileSync(out, 'movie'); process.exit(0); }, 300); });
          // Handling SIGINT now, before it says so.
          fs.writeFileSync(process.env.FAKE_CALLS + '.armed', '');
          const announce = setInterval(() => {
            if (!process.env.FAKE_HELD || fs.existsSync(process.env.FAKE_CALLS + '.released')) {
              clearInterval(announce);
              console.log('Recording started');
            }
          }, 10);
        }, Number(process.env.FAKE_START_MS));
        setInterval(() => {}, 1000);
        """;

    private sealed class Recording(Detached shim, string movie) : IDisposable
    {
        public int Pid => shim.Pid;

        public Task<int?> Exited => shim.ExitAsync();

        public string Movie { get; } = movie;

        public void Signal(int signal) => shim.Signal(signal);

        public void Dispose()
        {
            shim.KillGroup();
            shim.Dispose();
        }
    }

    private string[] RecordingCalls() =>
        File.Exists(Path.Combine(_root, "calls"))
            ? File.ReadAllText(Path.Combine(_root, "calls")).Split('\n').Where(static line => line.Length > 0).ToArray()
            : [];

    private async Task<Recording> StartRecordingAsync(int startMs, bool held = false)
    {
        var recorder = Path.Combine(_root, "argent-cloud");
        File.WriteAllText(recorder, FakeRecorder);
        var mode =
            UnixFileMode.UserRead
            | UnixFileMode.UserWrite
            | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead
            | UnixFileMode.GroupExecute
            | UnixFileMode.OtherRead
            | UnixFileMode.OtherExecute;
        File.SetUnixFileMode(recorder, mode);
        var calls = Path.Combine(_root, "calls");
        File.WriteAllText(calls, "");
        var movie = Path.Combine(_root, "out.mp4");
        var env = new Dictionary<string, string?>
        {
            ["PATH"] = Environment.GetEnvironmentVariable("PATH"),
            ["ARGENT_CLOUD_BIN"] = recorder,
            ["ARGENT_LEASE_DIR"] = _root,
            ["FAKE_CALLS"] = calls,
            ["FAKE_START_MS"] = startMs.ToString(CultureInfo.InvariantCulture),
        };
        if (held)
        {
            env["FAKE_HELD"] = "1";
        }

        var shim = await StartDetachedAsync(
            Shim("xcrun", executable: true),
            ["simctl", "io", "U1", "recordVideo", "--codec=h264", "--force", movie],
            env
        );
        return new Recording(shim, movie);
    }

    [Fact]
    public async Task CreatesTheRecordingFileOnceArgentCloudRecordsAndOnSigintStopsArgentCloudAndWaitsForItToWriteTheMovie()
    {
        using var recording = await StartRecordingAsync(200);
        // agent-device waits for the file to appear before it takes the recording as started.
        await UntilAsync("the recording file", () => File.Exists(recording.Movie));
        recording.Signal(Posix.Sigint);
        Assert.Equal(0, await recording.Exited);
        Assert.Equal("movie", File.ReadAllText(recording.Movie));
        Assert.Equal(["running", "SIGINT"], RecordingCalls());
    }

    [Fact]
    public async Task StopsARecordingThatWasStoppedBeforeArgentCloudReportedItStarted()
    {
        using var recording = await StartRecordingAsync(3000);
        // The shell has set its trap and started argent-cloud, which has not started recording yet.
        await UntilAsync("argent-cloud", () => RecordingCalls().Length > 0);
        Assert.False(File.Exists(Path.Combine(_root, "calls.armed")));
        recording.Signal(Posix.Sigint);
        Assert.Equal(0, await recording.Exited);
        Assert.Equal("movie", File.ReadAllText(recording.Movie));
        Assert.Equal(["running", "SIGINT"], RecordingCalls());
    }

    [Fact]
    public async Task SendsOneSigintToARecordingStoppedAfterArgentCloudBeganHandlingItButBeforeItReportedThat()
    {
        using var recording = await StartRecordingAsync(200, held: true);
        await UntilAsync("argent-cloud to handle SIGINT", () =>
            File.Exists(Path.Combine(Path.GetDirectoryName(recording.Movie)!, "calls.armed"))
        );
        recording.Signal(Posix.Sigint);
        File.WriteAllText(Path.Combine(_root, "calls.released"), "");
        Assert.Equal(0, await recording.Exited);
        Assert.Equal("movie", File.ReadAllText(recording.Movie));
        // A second SIGINT may force-quit argent-cloud before it writes the movie.
        Assert.Equal(["running", "SIGINT"], RecordingCalls());
    }

    [Fact]
    public void ExtractsAValueWithThePlutilShimOffMacosAndWritesItToO()
    {
        var clientShims = Path.Combine(_root, "client-shims");
        Directory.CreateDirectory(clientShims);
        // argent-cloud's plutil, converting a plist that is JSON already.
        var clientPlutil = Path.Combine(clientShims, "plutil");
        File.WriteAllText(clientPlutil, "#!/bin/sh\nexec cat \"$5\"\n");
        File.SetUnixFileMode(clientPlutil, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var info = Path.Combine(_root, "Info.plist");
        File.WriteAllText(
            info,
            JsonSerializer.Serialize(
                new Dictionary<string, object>
                {
                    ["CFBundleIdentifier"] = "dev.app",
                    ["Nested"] = new Dictionary<string, string> { ["Key"] = "v" },
                }
            )
        );
        // A copy without the Mac's plutil branch: on a Mac the shim would run /usr/bin/plutil.
        string source;
        using (
            var resource = typeof(ArgentDevices).Assembly.GetManifestResourceStream("E2E.Argent.Mobile.Shims.plutil")
                ?? throw new InvalidOperationException("E2E.Argent.Mobile carries no plutil shim")
        )
        using (var reader = new StreamReader(resource))
        {
            source = reader.ReadToEnd();
        }

        var shim = Path.Combine(_root, "plutil");
        File.WriteAllText(
            shim,
            source.Replace("[ -x /usr/bin/plutil ] && exec /usr/bin/plutil \"$@\"\n", "", StringComparison.Ordinal)
        );
        File.SetUnixFileMode(shim, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var variables = new Dictionary<string, string?>
        {
            ["PATH"] = Environment.GetEnvironmentVariable("PATH"),
            ["ARGENT_CLOUD_SHIMS"] = clientShims,
        };
        (int Code, string Stdout, string Stderr) Run(params string[] arguments) => RunSync(shim, arguments, variables);

        Assert.Equal("dev.app\n", Run("-extract", "CFBundleIdentifier", "raw", info).Stdout);
        var output = Path.Combine(_root, "out");
        Assert.Equal(0, Run("-extract", "Nested.Key", "raw", "-o", output, info).Code);
        Assert.Equal("v\n", File.ReadAllText(output));
        // Not a property of every object, and not a flag to node.
        Assert.Equal(1, Run("-extract", "toString", "raw", info).Code);
        Assert.Contains("No value at that key path", Run("-extract", "--version", "raw", info).Stderr);
    }
}
