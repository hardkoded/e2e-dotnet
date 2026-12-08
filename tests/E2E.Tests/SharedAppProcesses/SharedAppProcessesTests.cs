// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Globalization;
using E2E.Internal;
using E2E.Tests.ManagedProcess;
using SharedPool = E2E.SharedAppProcesses;

namespace E2E.Tests.SharedAppProcesses;

/// <summary>
/// <c>tests/integration/shared-app-processes.test.ts</c>: <c>SharedAppProcesses</c> under <c>StartDeclaredProcessesAsync</c>, the one flow a run
/// and a live session both start app processes through: attempts on fresh loads of one config share its app command, whatever else each opens, a
/// process that is stopping is started afresh only once it is gone, and a shared start outlives the attempt that began it. The port runs one
/// target per config, so a "load" here is the list of targets (a name and a resolved app) that upstream's <c>resolveConfig</c> would give; a
/// cancelled attempt surfaces as <see cref="OperationCanceledException"/> where upstream throws <c>CANCELLED</c>.
/// </summary>
public sealed class SharedAppProcessesTests : IAsyncLifetime
{
    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-shared-apps-").FullName;
    private readonly int _port = AppProgram.FreePort();

    // Actual processes, with each stop shared by the pool and teardown.
    private readonly ConcurrentQueue<IAppProcesses> _started = [];

    // Calls waiting on the pool, which may reject before their processes stop.
    private readonly ConcurrentQueue<Task> _starting = [];

    // Actual starts, including the cleanup they await when aborted.
    private readonly ConcurrentQueue<Task> _launching = [];

    // Aborts the starts a failed test left waiting.
    private readonly CancellationTokenSource _teardown = new();
    private readonly ConcurrentQueue<CancellationTokenSource> _scopes = [];
    private readonly string _url;
    private readonly CommandConfig _command;

    public SharedAppProcessesTests()
    {
        _url = "http://127.0.0.1:" + _port.ToString(CultureInfo.InvariantCulture);
        _command = Command();
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await StopProcesses();
        Directory.Delete(_dir, true);
    }

    // Stops both acquired processes and starts abandoned by their callers, whatever the test asserted.
    private async Task StopProcesses()
    {
        await _teardown.CancelAsync();
        await Task.WhenAll(_starting.Select(Settled));
        await Task.WhenAll(_launching.Select(Settled));
        try
        {
            foreach (var processes in _started)
            {
                await processes.StopAsync(_ => { });
            }
        }
        finally
        {
            foreach (var scope in _scopes)
            {
                scope.Dispose();
            }
        }
    }

    private static async Task Settled(Task task)
    {
        try
        {
            await task;
        }
        catch (Exception)
        {
            // Like allSettled: a failure is the test's to assert, not teardown's.
        }
    }

    [Fact]
    public async Task Shares_the_app_command_sessions_on_fresh_loads_both_declare_whatever_page_each_opens()
    {
        // A fresh load of one config: t0 opens the app's root, t1 a page of it, on one command.
        IReadOnlyList<(string Name, ResolvedApp App)> Config() =>
            Load(
                new AppConfig { Url = _url, Command = _command },
                new AppConfig { Url = _url + "/m", Command = _command }
            );
        var pool = new SharedPool();
        var first = await Start(pool, Config());
        var second = await Start(pool, Config(), "t1");
        var third = await Start(pool, Config());
        Assert.Equal("app\n", StartupLog());
        await first.StopAsync(_ => { });
        Assert.True(await Serving());
        await third.StopAsync(_ => { });
        Assert.True(await Serving());
        await second.StopAsync(_ => { });
        Assert.False(await Serving());
    }

    [Fact]
    public async Task Waits_for_a_process_that_is_stopping_before_it_starts_it_again()
    {
        var config = Load(new AppConfig { Url = _url, Command = _command });
        var pool = new SharedPool();
        var first = await Start(pool, config);
        var stopping = first.StopAsync(_ => { });
        var second = await Start(pool, config);
        await stopping;
        Assert.Equal("app\napp\n", StartupLog());
        Assert.True(await Serving());
        await second.StopAsync(_ => { });
        Assert.False(await Serving());
    }

    [Fact]
    public async Task Starts_a_process_afresh_once_it_exits_while_sessions_still_hold_it()
    {
        var config = Load(new AppConfig { Url = _url, Command = Command(args: "serve-crash") });
        var pool = new SharedPool();
        var exited = new TaskCompletionSource<IReadOnlyList<string>>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var first = await Start(
            pool,
            config,
            hooks: new ManagedProcessHooks { Ci = false, CommandExited = (targets, _) => exited.TrySetResult(targets) }
        );
        var second = await Start(pool, config);
        await File.WriteAllTextAsync(Path.Combine(_dir, "crash"), "");
        Assert.Equal(["t0"], await exited.Task.WaitAsync(TimeSpan.FromSeconds(20)));
        File.Delete(Path.Combine(_dir, "crash"));

        // Both sessions still hold the dead process; the next one gets a live one.
        var third = await Start(pool, config);
        Assert.Equal("app\napp\n", StartupLog());
        Assert.True(await Serving());
        await first.StopAsync(_ => { });
        await second.StopAsync(_ => { });
        Assert.True(await Serving());
        await third.StopAsync(_ => { });
        Assert.False(await Serving());
    }

    [Fact]
    public async Task Stops_the_rest_of_a_shared_command_process_group_on_exit_0_before_starting_afresh()
    {
        if (OperatingSystem.IsWindows())
        {
            // Upstream skips it there (it.skipIf(win32)): a process group is a POSIX notion.
            return;
        }

        var config = Load(new AppConfig { Url = _url, Command = Command(args: "serve-launcher") });
        var pool = new SharedPool();
        var exited = new TaskCompletionSource<IReadOnlyList<string>>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var first = await Start(
            pool,
            config,
            hooks: new ManagedProcessHooks { Ci = false, CommandExited = (targets, _) => exited.TrySetResult(targets) }
        );
        Assert.True(await Serving());
        await File.WriteAllTextAsync(Path.Combine(_dir, "exit-leader"), "");
        Assert.Equal(["t0"], await exited.Task.WaitAsync(TimeSpan.FromSeconds(20)));

        // Wait for the pool to drain the exited leader's process group so the forked child stops.
        await pool.DrainedAsync();
        Assert.False(await Serving());
        File.Delete(Path.Combine(_dir, "exit-leader"));

        // Without stopping the orphaned child, a fresh start on the same port fails with APP_ALREADY_RUNNING.
        var second = await Start(pool, config);
        Assert.Equal("app\napp\n", StartupLog());
        Assert.True(await Serving());
        await first.StopAsync(_ => { });
        Assert.True(await Serving());
        await second.StopAsync(_ => { });
        Assert.False(await Serving());
    }

    [Fact]
    public async Task Keeps_waiting_on_an_earlier_drain_when_a_newer_drain_settles_first_on_the_same_key()
    {
        var pool = new SharedPool();
        Action triggerExit = () => { };
        var firstStopStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstStopGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopCalls = 0;
        var first = await pool.AcquireAsync(
            "app:join-drain",
            (_, exited) =>
            {
                triggerExit = exited;
                return Task.FromResult<IAppProcesses>(
                    new FakeProcesses(async _ =>
                    {
                        if (Interlocked.Increment(ref stopCalls) == 1)
                        {
                            firstStopStarted.SetResult();
                            await firstStopGate.Task;
                        }
                    })
                );
            },
            CancellationToken.None
        );

        // Exited starts the slow drain (stop #1); releasing the hold starts a second, instant drain (stop #2) on the same key.
        triggerExit();
        await firstStopStarted.Task.WaitAsync(TimeSpan.FromSeconds(20));
        await first.StopAsync(_ => { });
        var secondStarts = 0;
        var second = pool.AcquireAsync(
            "app:join-drain",
            (_, _) =>
            {
                Interlocked.Increment(ref secondStarts);
                return Task.FromResult<IAppProcesses>(new FakeProcesses(_ => Task.CompletedTask));
            },
            CancellationToken.None
        );
        var drainedDone = false;
        var drained = pool.DrainedAsync().ContinueWith(_ => drainedDone = true, TaskScheduler.Default);
        await Task.Delay(50);
        Assert.Equal(0, secondStarts);
        Assert.False(drainedDone);
        firstStopGate.SetResult();
        var held = await second;
        await drained;
        Assert.Equal(1, secondStarts);
        Assert.True(drainedDone);
        await held.StopAsync(_ => { });
    }

    /// <summary>.NET-only: no upstream <c>it</c> covers a process that exited before its exit callback ran, which the port's output drain makes possible.</summary>
    [Fact]
    public async Task Does_not_hand_out_a_process_that_exited_before_its_exit_callback_ran()
    {
        var pool = new SharedPool();
        var starts = 0;
        var dead = new FakeProcesses(_ => Task.CompletedTask);
        var first = await pool.AcquireAsync(
            "app:dead",
            (_, _) =>
            {
                Interlocked.Increment(ref starts);
                return Task.FromResult<IAppProcesses>(dead);
            },
            CancellationToken.None
        );
        dead.Running = false;
        var second = await pool.AcquireAsync(
            "app:dead",
            (_, _) =>
            {
                Interlocked.Increment(ref starts);
                return Task.FromResult<IAppProcesses>(new FakeProcesses(_ => Task.CompletedTask));
            },
            CancellationToken.None
        );
        Assert.Equal(2, starts);
        Assert.True(second.Running);
        await first.StopAsync(_ => { });
        await second.StopAsync(_ => { });
        await pool.DrainedAsync();
    }

    [Fact]
    public async Task Keeps_starting_a_shared_process_when_the_attempt_that_began_it_is_aborted_while_another_waits()
    {
        var config = Load(new AppConfig { Url = _url, Command = _command });
        var pool = new SharedPool();
        using var aborted = new CancellationTokenSource();
        var first = Start(pool, config, "t0", aborted.Token);
        var second = Start(pool, config);
        await aborted.CancelAsync();

        // The attempt that gave up stops waiting at once; the start goes on for the other.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        await second;
        Assert.True(await Serving());
        await (await second).StopAsync(_ => { });
        Assert.False(await Serving());
    }

    [Fact]
    public async Task Aborts_a_hung_start_once_every_attempt_waiting_on_it_gave_up_stopping_the_process_it_started()
    {
        // The server answers, but the readiness probe never does: the start hangs with the process up.
        var config = Load(
            new AppConfig
            {
                Url = _url,
                ReadyUrl = "http://127.0.0.1:1/",
                Command = Command(TimeSpan.FromMilliseconds(600_000)),
            }
        );
        var pool = new SharedPool();
        using var cancel = new CancellationTokenSource();
        var opening = Start(pool, config, "t0", cancel.Token);
        await Poll(true);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => opening);

        // Nobody holds the abandoned start, so the pool stops what it spawned.
        await Task.WhenAll(_launching.Select(Settled));
        await Poll(false);

        // The next attempt starts it afresh rather than waiting on the abandoned start.
        using var retry = new CancellationTokenSource();
        var again = Start(pool, config, "t0", retry.Token);
        await Poll(true);
        await retry.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => again);
        await Task.WhenAll(_launching.Select(Settled));
        await Poll(false);
        Assert.Equal("app\napp\n", StartupLog());
    }

    [Fact]
    public async Task Waits_for_a_stop_already_running_in_the_pool_when_teardown_begins()
    {
        if (OperatingSystem.IsWindows())
        {
            // Upstream skips it there (it.skipIf(win32)): Windows has no SIGTERM handler to hold the shutdown.
            return;
        }

        var stoppingFile = Path.Combine(_dir, "stopping");
        var releaseFile = Path.Combine(_dir, "release-stop");
        var config = Load(new AppConfig { Url = _url, Command = ShutdownCommand("serve-hold") });
        var first = await Start(new SharedPool(), config);
        var stopping = first.StopAsync(_ => { });
        Task? cleaning = null;
        try
        {
            await Poll(() => File.Exists(stoppingFile), true);
            var cleaned = false;
            cleaning = StopProcesses().ContinueWith(_ => cleaned = true, TaskScheduler.Default);

            // An HTTP round trip also lets a prematurely completed teardown finish its continuations.
            Assert.True(await Serving());
            Assert.False(cleaned);
        }
        finally
        {
            await File.WriteAllTextAsync(releaseFile, "released");
            await stopping;
            if (cleaning is not null)
            {
                await cleaning;
            }
        }

        Assert.False(await Serving());
    }

    [Fact]
    public async Task Keeps_the_project_until_shutdown_completes_in_the_actual_afterEach_hook()
    {
        if (OperatingSystem.IsWindows())
        {
            // Upstream skips it there (it.skipIf(win32)): Windows has no SIGTERM handler to delay the shutdown.
            return;
        }

        // The actual hook is DisposeAsync of a test instance: it runs here as the runner would run it, and the checks follow it.
        var evidence = Directory.CreateTempSubdirectory("e2e-shared-apps-shutdown-").FullName;
        var receipt = Path.Combine(evidence, "shutdown.json");
        var test = new SharedAppProcessesTests();
        try
        {
            var config = test.Load(
                new AppConfig
                {
                    Url = test._url,
                    ReadyUrl = "http://127.0.0.1:1/",
                    Command = test.ShutdownCommand("serve-receipt", receipt, test._dir),
                }
            );
            _ = test.Start(new SharedPool(), config);
            await test.Poll(true);
            await test.DisposeAsync();
            Assert.False(await test.Serving());
            Assert.False(Directory.Exists(test._dir));
            Assert.Equal("{\"projectExists\":true}", await File.ReadAllTextAsync(receipt));
        }
        finally
        {
            await test.StopProcesses();
            if (Directory.Exists(test._dir))
            {
                Directory.Delete(test._dir, true);
            }

            Directory.Delete(evidence, true);
        }
    }

    [Fact]
    public async Task Cancels_a_queued_acquire_immediately_while_an_earlier_stop_is_draining_without_calling_start()
    {
        var pool = new SharedPool(waitForAbandonedStart: true);
        var firstStopGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = await pool.AcquireAsync(
            "app:queued",
            (_, _) => Task.FromResult<IAppProcesses>(new FakeProcesses(_ => firstStopGate.Task)),
            CancellationToken.None
        );
        var stoppingFirst = first.StopAsync(_ => { });

        var secondStartCalls = 0;
        using var cancel = new CancellationTokenSource();
        var second = pool.AcquireAsync(
            "app:queued",
            (_, _) =>
            {
                Interlocked.Increment(ref secondStartCalls);
                return Task.FromResult<IAppProcesses>(new FakeProcesses(_ => Task.CompletedTask));
            },
            cancel.Token
        );
        await Task.Delay(20);
        await cancel.CancelAsync();

        var outcome = await Task.WhenAny(second, Task.Delay(250)) == second ? "settled" : "still-blocked";

        firstStopGate.SetResult();
        await stoppingFirst;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second);
        await pool.DrainedAsync();

        Assert.Equal("settled", outcome);
        Assert.Equal(0, secondStartCalls);
    }

    [Fact]
    public async Task Waits_for_stop_and_never_double_stops_when_abort_fires_in_the_microtask_right_as_start_resolves()
    {
        var pool = new SharedPool(waitForAbandonedStart: true);
        using var cancel = new CancellationTokenSource();
        var stopCalls = 0;
        var stopFinished = false;
        var stopGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var held = new FakeProcesses(async _ =>
        {
            if (Interlocked.Increment(ref stopCalls) == 1)
            {
                await stopGate.Task;
                stopFinished = true;
            }
        });

        var pending = pool.AcquireAsync(
            "app:race",
            (_, _) =>
            {
                // Right as the start resolves: the one attempt waiting on it gives up.
                cancel.Cancel();
                return Task.FromResult<IAppProcesses>(held);
            },
            cancel.Token
        );
        using var releaseTimer = new Timer(_ => stopGate.TrySetResult(), null, 150, Timeout.Infinite);

        // The cancelled path waited for the abandoned stop, so it throws; a start that won the race hands the hold back to stop.
        var failure = await Record.ExceptionAsync(async () =>
        {
            var proc = await pending;
            if (cancel.IsCancellationRequested)
            {
                await proc.StopAsync(_ => { });
            }
        });
        stopGate.TrySetResult();
        Assert.True(failure is null or OperationCanceledException);

        Assert.True(stopFinished);
        Assert.Equal(1, stopCalls);
        await pool.DrainedAsync();
    }

    [Fact]
    public async Task Stops_a_process_whose_start_settled_one_microtask_before_the_abort_won_the_wait()
    {
        var pool = new SharedPool(waitForAbandonedStart: true);
        using var cancel = new CancellationTokenSource();
        var stopCalls = 0;
        var startGate = new TaskCompletionSource<IAppProcesses>(TaskCreationOptions.RunContinuationsAsynchronously);

        // The abort lands right after the start settled, before the wait on it ends.
        pool.WaitOnStartAsync = async (started, token) =>
        {
            await started.ConfigureAwait(false);
            cancel.Cancel();
            token.ThrowIfCancellationRequested();
            return await started.ConfigureAwait(false);
        };
        var pending = pool.AcquireAsync("app:late-race", (_, _) => startGate.Task, cancel.Token);
        await Task.Delay(10);
        startGate.SetResult(
            new FakeProcesses(_ =>
            {
                Interlocked.Increment(ref stopCalls);
                return Task.CompletedTask;
            })
        );

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.Equal(1, stopCalls);

        var freshStarts = 0;
        pool.WaitOnStartAsync = static (started, token) => started.WaitAsync(token);
        var fresh = await pool.AcquireAsync(
            "app:late-race",
            (_, _) =>
            {
                freshStarts++;
                return Task.FromResult<IAppProcesses>(new FakeProcesses(_ => Task.CompletedTask));
            },
            CancellationToken.None
        );
        await fresh.StopAsync(_ => { });
        Assert.Equal(1, freshStarts);
        Assert.Equal(1, stopCalls);
        await pool.DrainedAsync();
    }

    [Fact]
    public async Task Clears_settled_abandoned_starts_from_draining_so_ephemeral_keys_are_not_retained()
    {
        var pool = new SharedPool(waitForAbandonedStart: true);
        for (var index = 0; index < 3; index++)
        {
            using var cancel = new CancellationTokenSource();
            var pending = pool.AcquireAsync(
                "app:ephemeral-" + index.ToString(CultureInfo.InvariantCulture),
                async (scope, _) =>
                {
                    var aborted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    using var registration = scope.Register(() => aborted.TrySetResult());
                    await aborted.Task;
                    return new FakeProcesses(_ => Task.CompletedTask);
                },
                cancel.Token
            );
            await Task.Delay(10);
            await cancel.CancelAsync();
            await Settled(pending);
        }

        await pool.DrainedAsync();
        var draining = (System.Collections.IDictionary)
            typeof(SharedPool)
                .GetField(
                    "_draining",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic
                )!
                .GetValue(pool)!;
        Assert.Empty(draining);
    }

    // Held processes whose stop is the test's own.
    private sealed class FakeProcesses(Func<Action<Exception>, Task> stop) : IAppProcesses
    {
        public bool Running { get; set; } = true;

        public Task StopAsync(Action<Exception> onFailure, CancellationToken force = default) => stop(onFailure);
    }

    private CommandConfig Command(TimeSpan? startupTimeout = null, string args = "serve-logged") =>
        new()
        {
            Executable = AppProgram.Executable,
            Args = [args, _port.ToString(CultureInfo.InvariantCulture)],
            StartupTimeout = startupTimeout,
            InheritEnv = ["DOTNET_ROOT"],
        };

    // A server whose SIGTERM handler holds the shutdown (serve-hold) or records its project (serve-receipt).
    private CommandConfig ShutdownCommand(params string[] mode) =>
        new()
        {
            Executable = AppProgram.Executable,
            Args = [mode[0], _port.ToString(CultureInfo.InvariantCulture), .. mode.Skip(1)],
            InheritEnv = ["DOTNET_ROOT"],
        };

    // One config load, as a live session loads it: one target per declaration, named t0, t1, and so on.
    private IReadOnlyList<(string Name, ResolvedApp App)> Load(params AppConfig[] declared) =>
        [
            .. declared.Select(
                (app, index) =>
                    (
                        "t" + index.ToString(CultureInfo.InvariantCulture),
                        TargetApps.ResolveTargetApp("t" + index.ToString(CultureInfo.InvariantCulture), app, _dir)
                    )
            ),
        ];

    private async Task<IAppProcesses> Start(
        SharedPool pool,
        IReadOnlyList<(string Name, ResolvedApp App)> config,
        string name = "t0",
        CancellationToken cancellationToken = default,
        ManagedProcessHooks? hooks = null
    )
    {
        var scope = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _teardown.Token);
        _scopes.Enqueue(scope);
        var opening = Provision.StartDeclaredProcessesAsync(
            config.Where(target => target.Name == name),
            _dir,
            () => hooks ?? new ManagedProcessHooks { Ci = false },
            new DebugTrace(false),
            scope.Token,
            new TrackingPool(pool, this)
        );
        _starting.Enqueue(opening);
        return await opening;
    }

    // Tracks the pool's actual starts and shares each stop with teardown.
    private sealed class TrackingPool(SharedPool pool, SharedAppProcessesTests test) : IProcessPool
    {
        public Task<IAppProcesses> AcquireAsync(
            string key,
            Func<CancellationToken, Action, Task<IAppProcesses>> start,
            CancellationToken cancellationToken
        ) =>
            pool.AcquireAsync(
                key,
                async (scope, exited) =>
                {
                    var pending = start(scope, exited);
                    test._launching.Enqueue(pending);
                    var tracked = new SharedStop(await pending);
                    test._started.Enqueue(tracked);
                    return tracked;
                },
                cancellationToken
            );
    }

    private sealed class SharedStop(IAppProcesses processes) : IAppProcesses
    {
        private readonly Lock _gate = new();
        private Task? _stopping;

        public bool Running => processes.Running;

        public Task StopAsync(Action<Exception> onFailure, CancellationToken force = default)
        {
            lock (_gate)
            {
                return _stopping ??= processes.StopAsync(onFailure);
            }
        }
    }

    private string StartupLog() => File.ReadAllText(Path.Combine(_dir, "startup.log"));

    private Task<bool> Serving() => AppProgram.IsReachable(_url);

    // Polls until the server answers (or stops answering), for at most 20 seconds.
    private async Task Poll(bool expected)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (await Serving() != expected && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
        }

        Assert.Equal(expected, await Serving());
    }

    // Polls until the condition holds, for at most 20 seconds.
    private static async Task Poll(Func<bool> condition, bool expected)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (condition() != expected && DateTime.UtcNow < deadline)
        {
            await Task.Delay(50);
        }

        Assert.Equal(expected, condition());
    }
}
