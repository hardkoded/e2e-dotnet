// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections;
using System.Diagnostics;
using System.Text;

namespace E2E.Electron.Tests.BinaryDownload;

/// <summary>
/// Ported from <c>describe('downloading the Electron binary')</c> in upstream's <c>packages/electron/tests/unit/binary-download.test.ts</c>.
/// Where upstream mocks <c>existsSync</c>, these tests set <c>ElectronExecutable.ExistsOverride</c>. The stand-in <c>install.js</c> stays
/// JavaScript: the port runs it with <c>node</c>, as upstream does.
/// </summary>
public sealed class DownloadingTheElectronBinaryTests : IDisposable
{
    /// <summary>
    /// A stand-in for the <c>electron</c> package's <c>install.js</c>, in the real one's order: it leaves at once when <c>path.txt</c> and the
    /// binary are in place, and writes the binary early, the framework late and <c>path.txt</c> last. It logs <c>extract</c> when it starts,
    /// <c>overlap</c> when a live one is writing already and <c>override</c> when it extracts with <c>ELECTRON_OVERRIDE_DIST_PATH</c> set.
    /// It finishes once the test writes the <c>finish</c> file, or gives up after 45 s.
    /// </summary>
    private const string InstallJs = """
        const fs = require('node:fs');
        const path = require('node:path');
        const log = (line) => fs.appendFileSync(path.join(__dirname, 'install.log'), line + '\n');
        const marker = path.join(__dirname, 'extracting');
        const binary = path.join(__dirname, 'dist', 'electron');
        const alive = (pid) => { try { process.kill(pid, 0); return true; } catch { return false; } };
        if (fs.existsSync(path.join(__dirname, 'path.txt')) && fs.existsSync(binary)) process.exit(0);
        if (fs.existsSync(marker) && alive(Number(fs.readFileSync(marker, 'utf8')))) log('overlap');
        fs.writeFileSync(marker, String(process.pid));
        if (process.env.ELECTRON_OVERRIDE_DIST_PATH) log('override');
        log('extract');
        fs.mkdirSync(path.dirname(binary), { recursive: true });
        fs.writeFileSync(binary, '');
        const started = Date.now();
        const waiting = setInterval(() => {
          if (Date.now() - started > 45000) process.exit(1);
          if (!fs.existsSync(path.join(__dirname, 'finish'))) return;
          clearInterval(waiting);
          fs.writeFileSync(path.join(__dirname, 'dist', 'framework'), '');
          fs.rmSync(marker, { force: true });
          fs.writeFileSync(path.join(__dirname, 'path.txt'), 'electron');
        }, 10);
        """;

    /// <summary>What a run prints while another run's download holds the package's lock.</summary>
    private const string Waits = "waiting for another run that is downloading the Electron binary";

    /// <summary>How long a run's prepare step may take here once its download may finish: process starts on a busy machine.</summary>
    private static readonly TimeSpan s_prepare = TimeSpan.FromSeconds(20);

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "e2e-electron-download-" + Guid.NewGuid().ToString("N")
    );
    private readonly List<Process> _children = [];

    public DownloadingTheElectronBinaryTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        ElectronExecutable.ExistsOverride = null;
        foreach (var child in _children)
        {
            try
            {
                child.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // Exited.
                child.Dispose();
                continue;
            }

            child.Dispose();
        }

        Directory.Delete(_root, true);
    }

    /// <summary>The environment of this process, as upstream's <c>process.env</c>, without the variable that moves the binary out of the package (a Nix shell sets it).</summary>
    private static Dictionary<string, string?> ProcessEnv()
    {
        var env = new Dictionary<string, string?>();
        foreach (DictionaryEntry variable in Environment.GetEnvironmentVariables())
        {
            env[(string)variable.Key] = (string?)variable.Value;
        }

        env.Remove("ELECTRON_OVERRIDE_DIST_PATH");
        return env;
    }

    private static Dictionary<string, string?> ProcessEnvWith(string name, string value)
    {
        var env = ProcessEnv();
        env[name] = value;
        return env;
    }

    private Fixture MakeFixture(string name) => new(_root, name);

    /// <summary>Starts a run's prepare step for <paramref name="project"/> in a process of its own, killed when the test ends.</summary>
    private PrepareRun StartPrepareRun(string project)
    {
        var current = Environment.ProcessPath;
        var host = current is not null && Path.GetFileNameWithoutExtension(current) == "dotnet" ? current : "dotnet";
        var info = new ProcessStartInfo(host)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "E2E.Electron.Tests.PrepareRun.dll"));
        info.ArgumentList.Add(project);
        info.Environment.Remove("ELECTRON_OVERRIDE_DIST_PATH");
        var child = Process.Start(info)!;
        lock (_children)
        {
            _children.Add(child);
        }

        var output = new StringBuilder();
        void Read(string? line)
        {
            if (line is not null)
            {
                lock (output)
                {
                    output.AppendLine(line);
                }
            }
        }

        child.OutputDataReceived += (_, data) => Read(data.Data);
        child.ErrorDataReceived += (_, data) => Read(data.Data);
        child.BeginOutputReadLine();
        child.BeginErrorReadLine();
        string Output()
        {
            lock (output)
            {
                return output.ToString();
            }
        }

        var closed = child
            .WaitForExitAsync()
            .ContinueWith(_ => child.ExitCode == 0 ? "prepared" : "failed: " + Output(), TaskScheduler.Default);
        return new PrepareRun(
            child,
            () => Output().Contains(Waits, StringComparison.Ordinal),
            async () =>
                await await Task.WhenAny(
                    closed,
                    Task.Delay(s_prepare).ContinueWith(_ => "still running", TaskScheduler.Default)
                )
        );
    }

    /// <summary>Whether <paramref name="condition"/> came true within ten seconds: time for two processes to start on a busy machine.</summary>
    private static async Task<bool> Eventually(Func<bool> condition)
    {
        for (var deadline = DateTime.UtcNow.AddSeconds(10); DateTime.UtcNow < deadline && !condition(); )
        {
            await Task.Delay(10);
        }

        return condition();
    }

    private static Task EnsureAsync(
        string project,
        IReadOnlyDictionary<string, string?> env,
        Action<string> log,
        CancellationToken cancellationToken
    ) => ElectronExecutable.EnsureElectronBinaryAsync(project, null, env, log, cancellationToken);

    [Fact]
    public async Task Writes_it_once_when_two_runs_that_share_the_electron_package_start_together()
    {
        var f = MakeFixture("together");
        var runs = f.Projects.Select(StartPrepareRun).ToList();
        Assert.True(await Eventually(() => f.Writer() > 0));
        Assert.True(await Eventually(() => runs.Any(run => run.Waits())));
        f.Finish();
        Assert.Equal(["prepared", "prepared"], await Task.WhenAll(runs.Select(run => run.Exited())));
        Assert.Equal(["extract"], f.Installs());
        Assert.False(f.Locked());
        foreach (var project in f.Projects)
        {
            Assert.Matches(@"electron\z", ElectronExecutable.ResolveExecutable(project, null, ExecutableRootEnv()));
        }
    }

    // Windows ends a run's child processes with the run, so no writer is left there.
    [Fact]
    public async Task Waits_for_a_download_whose_run_was_killed_since_its_install_js_is_still_writing()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var f = MakeFixture("killed-run");
        var first = StartPrepareRun(f.Projects[0]);
        Assert.True(await Eventually(() => f.Writer() > 0));
        // The run only: what a timeout or an out-of-memory kill takes, leaving the process it started.
        first.Child.Kill();
        Assert.StartsWith("failed", await first.Exited());
        var second = StartPrepareRun(f.Projects[1]);
        Assert.True(await Eventually(second.Waits));
        f.Finish();
        Assert.Equal("prepared", await second.Exited());
        Assert.Equal(["extract"], f.Installs());
    }

    // Passes without the lock too, which leaves nothing behind to wait for.
    [Fact]
    public async Task As_a_guard_for_the_lock_downloads_again_after_a_download_that_was_killed_half_way()
    {
        var f = MakeFixture("killed-download");
        var first = StartPrepareRun(f.Projects[0]);
        Assert.True(await Eventually(f.Binary));
        Assert.False(f.Framework());
        KillPid(f.Writer());
        Assert.StartsWith("failed", await first.Exited());
        f.Finish();
        Assert.Equal("prepared", await StartPrepareRun(f.Projects[1]).Exited());
        Assert.Equal(["extract", "extract"], f.Installs());
        Assert.False(f.Locked());
    }

    // Windows reports a process that another one ended as an exit with code 1, so there is no signal to name there.
    [Fact]
    public async Task Names_the_signal_when_the_process_that_writes_the_binary_is_killed()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var f = MakeFixture("killed-message");
        var downloading = EnsureAsync(f.Projects[0], ProcessEnv(), _ => { }, CancellationToken.None);
        Assert.True(await Eventually(f.Binary));
        KillPid(f.Writer());
        var failure = await Assert.ThrowsAsync<InfrastructureException>(() => downloading);
        Assert.Matches(@"install\.js was killed \(SIGKILL\)\z", failure.Message);
    }

    [Fact]
    public async Task Waits_for_the_framework_when_a_path_txt_left_behind_names_a_binary_that_is_half_written()
    {
        var f = MakeFixture("left-path");
        // What deleting only `dist` leaves.
        File.WriteAllText(Path.Combine(f.Electron, "path.txt"), "electron");
        var first = StartPrepareRun(f.Projects[0]);
        Assert.True(await Eventually(f.Binary));
        var lines = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var second = Task.Run(async () =>
        {
            await EnsureAsync(f.Projects[1], ProcessEnv(), lines.Enqueue, CancellationToken.None);
            return f.Framework();
        });
        var waited = Eventually(() => lines.Contains(Waits))
            .ContinueWith(seen => seen.Result ? "waited" : "never waited");
        var winner = await Task.WhenAny(second.ContinueWith(_ => "second"), waited);
        Assert.Equal("waited", await winner);
        f.Finish();
        Assert.True(await second);
        Assert.Equal("prepared", await first.Exited());
        Assert.Equal(["extract"], f.Installs());
    }

    [Fact]
    public void Calls_a_binary_not_ready_when_a_download_began_between_the_read_of_path_txt_and_the_look_for_the_binary()
    {
        var f = MakeFixture("late-reader");
        var pathFile = Path.Combine(f.Electron, "path.txt");
        File.WriteAllText(pathFile, "electron");
        var binary = Path.Combine(ElectronExecutable.RealPath(f.Electron), "dist", "electron");
        // What the download does first, here just before the engine looks for the binary: it removes the path.txt left behind, then writes the binary.
        ElectronExecutable.ExistsOverride = target =>
        {
            if (target == binary && File.Exists(pathFile))
            {
                File.Delete(pathFile);
                Directory.CreateDirectory(Path.GetDirectoryName(binary)!);
                File.WriteAllText(binary, "");
            }

            return File.Exists(target);
        };
        Assert.Equal("warn", ElectronExecutable.DescribeExecutable(f.Projects[0], null, ExecutableRootEnv()).Status);
        Assert.True(File.Exists(binary));
    }

    [Fact]
    public void As_a_guard_for_an_override_keeps_the_binary_ELECTRON_OVERRIDE_DIST_PATH_names_ready_while_a_download_removes_path_txt()
    {
        var f = MakeFixture("late-override");
        var pathFile = Path.Combine(f.Electron, "path.txt");
        File.WriteAllText(pathFile, "electron");
        var @override = Path.Combine(_root, "late-override", "custom-dist");
        Directory.CreateDirectory(@override);
        File.WriteAllText(Path.Combine(@override, "electron"), "");
        // Another project's download removes path.txt just before the engine looks for the override's binary.
        ElectronExecutable.ExistsOverride = target =>
        {
            if (target == Path.Combine(@override, "electron"))
            {
                File.Delete(pathFile);
            }

            return File.Exists(target);
        };
        Assert.Equal(
            "pass",
            ElectronExecutable
                .DescribeExecutable(f.Projects[0], null, ExecutableRootEnv(("ELECTRON_OVERRIDE_DIST_PATH", @override)))
                .Status
        );
        Assert.False(File.Exists(pathFile));
    }

    [Fact]
    public async Task Waits_when_an_override_links_to_the_distribution_the_other_run_is_still_writing()
    {
        var f = MakeFixture("shared-override");
        var first = StartPrepareRun(f.Projects[0]);
        Assert.True(await Eventually(f.Binary));
        var @override = Path.Combine(_root, "linked-dist");
        Directory.CreateSymbolicLink(@override, Path.Combine(f.Electron, "dist"));
        var env = ProcessEnvWith("ELECTRON_OVERRIDE_DIST_PATH", @override);
        var lines = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var second = Task.Run(async () =>
        {
            await EnsureAsync(f.Projects[1], env, lines.Enqueue, CancellationToken.None);
            return f.Framework();
        });
        try
        {
            var seen = Eventually(() => lines.Contains(Waits)).ContinueWith(s => s.Result ? "waiting" : "never waited");
            Assert.Equal("waiting", await await Task.WhenAny(second.ContinueWith(_ => "second"), seen));
        }
        finally
        {
            f.Finish();
            await first.Exited();
        }

        Assert.True(await second);
        Assert.Equal(["extract"], f.Installs());
        Assert.False(File.Exists(Path.Combine(f.Electron, ".e2e-install.incomplete")));
    }

    [Fact]
    public void Calls_a_binary_not_ready_when_an_override_directory_of_its_own_links_it_into_the_distribution_a_download_is_still_writing()
    {
        var f = MakeFixture("linked-binary");
        // What a download has written once its binary is there: the binary, and the mark that dist is incomplete.
        var bundle = Path.Combine(f.Electron, "dist", "Electron.app");
        Directory.CreateDirectory(Path.Combine(bundle, "Contents", "MacOS"));
        File.WriteAllText(Path.Combine(bundle, "Contents", "MacOS", "Electron"), "");
        File.WriteAllText(Path.Combine(f.Electron, ".e2e-install.incomplete"), "");
        var @override = Path.Combine(_root, "linked-binary", "override");
        Directory.CreateDirectory(@override);
        Directory.CreateSymbolicLink(Path.Combine(@override, "Electron.app"), bundle);
        Assert.Equal(
            "warn",
            ElectronExecutable
                .DescribeExecutable(
                    f.Projects[0],
                    null,
                    ExecutableRootEnv(("ELECTRON_OVERRIDE_DIST_PATH", @override)),
                    "darwin"
                )
                .Status
        );
    }

    [Fact]
    public void As_a_guard_for_a_separate_override_keeps_its_own_binary_ready_while_the_packages_download_is_incomplete()
    {
        var f = MakeFixture("separate-override");
        // What a download leaves from its start until it completes.
        Directory.CreateDirectory(Path.Combine(f.Electron, "dist"));
        File.WriteAllText(Path.Combine(f.Electron, ".e2e-install.incomplete"), "");
        // Beside dist, under a name that begins with it: only a path inside dist belongs to the download.
        var @override = Path.Combine(f.Electron, "dist-of-its-own");
        Directory.CreateDirectory(@override);
        File.WriteAllText(Path.Combine(@override, "electron"), "");
        Assert.Equal(
            "pass",
            ElectronExecutable
                .DescribeExecutable(f.Projects[0], null, ExecutableRootEnv(("ELECTRON_OVERRIDE_DIST_PATH", @override)))
                .Status
        );
    }

    [Fact]
    public async Task Repairs_a_failed_extraction_before_an_override_of_the_package_distribution_can_use_it()
    {
        var f = MakeFixture("failed-override");
        var dist = Path.Combine(f.Electron, "dist");
        var script = Path.Combine(f.Electron, "install.js");
        File.WriteAllText(
            script,
            """
            const fs = require('node:fs');
            fs.mkdirSync('dist', { recursive: true });
            fs.writeFileSync('dist/electron', '');
            process.exit(1);
            """
        );
        var failure = await Assert.ThrowsAsync<InfrastructureException>(() =>
            EnsureAsync(f.Projects[0], ProcessEnv(), _ => { }, CancellationToken.None)
        );
        Assert.Equal("ELECTRON_INSTALL_FAILED", failure.Code);
        File.WriteAllText(script, InstallJs);
        f.Finish();
        await EnsureAsync(
            f.Projects[1],
            ProcessEnvWith("ELECTRON_OVERRIDE_DIST_PATH", dist),
            _ => { },
            CancellationToken.None
        );
        Assert.True(f.Framework());
        // The download itself runs without the override: Electron's `install.js` would take `electron.d.ts` from the directory it names.
        Assert.Equal(["extract"], f.Installs());
        Assert.False(f.Locked());
        Assert.False(File.Exists(Path.Combine(f.Electron, ".e2e-install.incomplete")));
    }

    [Fact]
    public async Task Waits_through_the_download_before_extraction_creates_the_executable_at_a_linked_override()
    {
        var f = MakeFixture("early-override");
        var ready = Path.Combine(f.Electron, "downloading");
        File.WriteAllText(
            Path.Combine(f.Electron, "install.js"),
            """
            const fs = require('node:fs');
            fs.writeFileSync('downloading', '');
            const timer = setInterval(() => {
              if (fs.existsSync('finish')) {
                clearInterval(timer);
                require('./extract.cjs');
              }
            }, 10);
            """
        );
        File.WriteAllText(Path.Combine(f.Electron, "extract.cjs"), InstallJs);
        var first = StartPrepareRun(f.Projects[0]);
        Assert.True(await Eventually(() => File.Exists(ready)));
        var @override = Path.Combine(f.Projects[1], "node_modules", "electron", "dist");
        var lines = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var env = ProcessEnvWith("ELECTRON_OVERRIDE_DIST_PATH", @override);
        var second = Task.Run(async () =>
        {
            await EnsureAsync(f.Projects[1], env, lines.Enqueue, CancellationToken.None);
            return f.Framework();
        });
        try
        {
            var seen = Eventually(() => lines.Contains(Waits)).ContinueWith(s => s.Result ? "waiting" : "never waited");
            Assert.Equal("waiting", await await Task.WhenAny(second.ContinueWith(_ => "second"), seen));
        }
        finally
        {
            f.Finish();
            await first.Exited();
        }

        Assert.True(await second);
    }

    [Fact]
    public async Task As_a_guard_for_a_binary_supplied_by_hand_keeps_one_in_the_package_dist_usable_without_path_txt_when_no_download_started()
    {
        var f = MakeFixture("manual-dist");
        var dist = Path.Combine(f.Electron, "dist");
        Directory.CreateDirectory(dist);
        File.WriteAllText(Path.Combine(dist, "electron"), "");
        var env = ProcessEnvWith("ELECTRON_OVERRIDE_DIST_PATH", dist);
        await EnsureAsync(f.Projects[0], env, _ => { }, CancellationToken.None);
        Assert.Equal(Path.Combine(dist, "electron"), ElectronExecutable.ResolveExecutable(f.Projects[0], null, env));
        Assert.Equal([], f.Installs());
    }

    [Fact]
    public void Calls_the_package_not_downloaded_when_an_override_names_its_dist_by_its_resolved_path_and_an_interrupted_download_left_none()
    {
        var f = MakeFixture("removed-dist");
        // What an interrupted download leaves once its dist is deleted.
        File.WriteAllText(Path.Combine(f.Electron, ".e2e-install.incomplete"), "");
        var env = ExecutableRootEnv(
            ("ELECTRON_OVERRIDE_DIST_PATH", Path.Combine(ElectronExecutable.RealPath(f.Electron), "dist"))
        );
        Assert.Equal("warn", ElectronExecutable.DescribeExecutable(f.Projects[0], null, env).Status);
    }

    [Fact]
    public void As_a_guard_for_a_path_txt_that_cannot_be_read_reports_the_error_where_a_missing_one_means_not_downloaded()
    {
        var f = MakeFixture("unreadable-path");
        // A directory is unreadable as a file on every platform and for every user.
        Directory.CreateDirectory(Path.Combine(f.Electron, "path.txt"));
        Assert.ThrowsAny<Exception>(() =>
            ElectronExecutable.DescribeExecutable(f.Projects[0], null, ExecutableRootEnv())
        );
    }

    [Fact]
    public async Task Downloads_again_after_a_cancelled_download_also_when_a_path_txt_left_behind_names_its_half_written_binary()
    {
        var f = MakeFixture("cancelled-download");
        File.WriteAllText(Path.Combine(f.Electron, "path.txt"), "electron");
        using var cancel = new CancellationTokenSource();
        var downloading = EnsureAsync(f.Projects[0], ProcessEnv(), _ => { }, cancel.Token);
        Assert.True(await Eventually(f.Binary));
        cancel.Cancel();
        var failure = await Assert.ThrowsAsync<InfrastructureException>(() => downloading);
        Assert.Equal("ELECTRON_INSTALL_FAILED", failure.Code);
        f.Finish();
        await EnsureAsync(f.Projects[1], ProcessEnv(), _ => { }, CancellationToken.None);
        Assert.True(f.Framework());
        Assert.Equal(["extract", "extract"], f.Installs());
    }

    [Fact]
    public async Task As_a_guard_for_a_binary_in_place_starts_no_process_also_beside_a_lock_a_killed_download_left()
    {
        var f = MakeFixture("in-place");
        Directory.CreateDirectory(Path.Combine(f.Electron, "dist"));
        File.WriteAllText(Path.Combine(f.Electron, "dist", "electron"), "");
        File.WriteAllText(Path.Combine(f.Electron, "path.txt"), "electron");
        File.WriteAllText(Path.Combine(f.Electron, ".e2e-install.lock"), "elsewhere.example 1 other");
        // An install.js that would fail the step if anything ran it.
        File.WriteAllText(Path.Combine(f.Electron, "install.js"), "process.exit(1);");
        var lines = new List<string>();
        await EnsureAsync(f.Projects[0], ProcessEnv(), lines.Add, CancellationToken.None);
        Assert.Equal([], lines);
        Assert.Equal([], f.Installs());
    }

    [Fact]
    public async Task Stops_waiting_for_another_runs_download_when_its_own_run_is_cancelled()
    {
        var f = MakeFixture("cancelled");
        var first = StartPrepareRun(f.Projects[0]);
        Assert.True(await Eventually(() => f.Writer() > 0));
        using var cancel = new CancellationTokenSource();
        var lines = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var outcome = EnsureAsync(f.Projects[1], ProcessEnv(), lines.Enqueue, cancel.Token)
            .ContinueWith(task => task.Exception?.InnerException, TaskScheduler.Default);
        Assert.True(await Eventually(() => lines.Contains(Waits)));
        cancel.Cancel();
        var failure = Assert.IsType<InfrastructureException>(await outcome);
        Assert.Equal("ELECTRON_INSTALL_FAILED", failure.Code);
        f.Finish();
        Assert.Equal("prepared", await first.Exited());
        Assert.Equal(["extract"], f.Installs());
    }

    private static IReadOnlyDictionary<string, string?> ExecutableRootEnv(
        params (string Name, string? Value)[] variables
    ) => ExecutableRoot.Env(variables);

    private static void KillPid(int pid)
    {
        using var process = Process.GetProcessById(pid);
        process.Kill();
    }

    private sealed record PrepareRun(Process Child, Func<bool> Waits, Func<Task<string>> Exited);

    /// <summary>The one <c>electron</c> package, as a package manager's store holds it, and two projects that link to it.</summary>
    private sealed class Fixture
    {
        private readonly string _log;
        private readonly string _marker;

        public Fixture(string root, string name)
        {
            Electron = Path.Combine(root, name, "store", "electron");
            Directory.CreateDirectory(Electron);
            File.WriteAllText(
                Path.Combine(Electron, "package.json"),
                "{\"name\":\"electron\",\"version\":\"45.5.0\",\"main\":\"index.js\"}"
            );
            File.WriteAllText(Path.Combine(Electron, "index.js"), "");
            File.WriteAllText(Path.Combine(Electron, "install.js"), InstallJs);
            // A checkout, and a scratch project that takes its dependencies from the checkout.
            Projects = new[] { "checkout", "scratch" }
                .Select(project =>
                {
                    var directory = Path.Combine(root, name, project);
                    Directory.CreateDirectory(Path.Combine(directory, "node_modules"));
                    File.WriteAllText(Path.Combine(directory, "package.json"), "{}");
                    Directory.CreateSymbolicLink(Path.Combine(directory, "node_modules", "electron"), Electron);
                    return directory;
                })
                .ToArray();
            _log = Path.Combine(Electron, "install.log");
            _marker = Path.Combine(Electron, "extracting");
        }

        public string Electron { get; }

        /// <summary>Two projects that both link to it.</summary>
        public string[] Projects { get; }

        /// <summary>What the stand-in <c>install.js</c> logged, one word per line.</summary>
        public string[] Installs() => File.Exists(_log) ? File.ReadAllText(_log).Trim().Split('\n') : [];

        /// <summary>The pid of the stand-in <c>install.js</c> that is writing the binary, 0 when none has said so yet.</summary>
        public int Writer()
        {
            try
            {
                return File.Exists(_marker) && int.TryParse(File.ReadAllText(_marker), out var pid) ? pid : 0;
            }
            catch (IOException)
            {
                return 0;
            }
        }

        /// <summary>Whether the binary is written: the first part of a download.</summary>
        public bool Binary() => File.Exists(Path.Combine(Electron, "dist", "electron"));

        /// <summary>Whether the framework the binary loads is written: the last part of a download.</summary>
        public bool Framework() => File.Exists(Path.Combine(Electron, "dist", "framework"));

        /// <summary>Lets the stand-in <c>install.js</c> that is writing, and any later one, finish.</summary>
        public void Finish() => File.WriteAllText(Path.Combine(Electron, "finish"), "");

        /// <summary>Whether the package's install lock is there.</summary>
        public bool Locked() => File.Exists(Path.Combine(Electron, ".e2e-install.lock"));
    }
}
