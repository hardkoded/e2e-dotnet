// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.Core;

namespace E2E.Tests.CliRun;

/// <summary>
/// .NET-only: a .NET run can hand one engine object to two targets, and no upstream <c>it</c> covers that. Each planned target is still prepared,
/// shut down and finished on its own, as upstream's <c>provisionEngines</c> does per plan (<c>run/runner.ts</c>).
/// </summary>
public sealed class OneEngineObjectOnTwoTargetsTests
{
    [Fact]
    public async Task Prepares_each_target_before_the_first_test_and_tells_a_guest_what_both_reserved()
    {
        var log = new List<string>();
        void Log(string line)
        {
            lock (log)
            {
                log.Add(line);
            }
        }

        var engine = new CoreFakeEngine
        {
            OnPrepare = info => Log($"prepare {info.TargetName} [{string.Join(",", info.ReservedResources)}]"),
            OnPrepareResult = info => new EnginePrepareResult<object>
            {
                ReservedResources = [new[] { "A", "B", "C" }.First(id => !info.ReservedResources.Contains(id))],
            },
        };
        var project = RunProject.CreateProject();
        try
        {
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new("on the first target", async session =>
                        {
                            Log("first test");
                            var guest = await session.LaunchAsync(
                                new TestLaunchOptions { Name = "guest", Target = "second" }
                            );
                            await guest.CloseAsync();
                        }) { Targets = ["first"] }, new("on the second target", session =>
                        {
                            // Two shutdowns so far: the guest host's, and the first target's worker. What was prepared for that target is still held.
                            Log($"second test, {engine.WorkerDisposes} worker disposed");
                            return session.App.OpenAsync();
                        }) { Targets = ["second"] }],
                    TargetEngines = new Dictionary<string, InMemoryTargetEngine>(StringComparer.Ordinal)
                    {
                        ["first"] = new(Definition: engine.Engine),
                        ["second"] = new(Definition: engine.Engine),
                    },
                    Config = """
                    {
                      "cache": "off",
                      "targets": [
                        { "name": "first", "app": { "url": "https://counter.test" } },
                        { "name": "second", "app": { "url": "https://counter.test" } }
                      ]
                    }
                    """,
                    BaseUrl = "https://counter.test",
                }
            );

            Assert.Equal(0, outcome.ExitCode);
            Assert.Equal(
                [
                    "prepare first []",
                    "prepare second [A]",
                    "first test",
                    "prepare second [A,B]",
                    "second test, 2 worker disposed",
                ],
                log
            );
            // One worker shutdown for the guest and one per target, and one finish for each of the three prepares.
            Assert.Equal(3, engine.WorkerDisposes);
            Assert.Equal(3, engine.Stats().Disposes);
        }
        finally
        {
            project.Cleanup();
        }
    }

    [Fact]
    public Task Cancels_a_worker_start_still_pending_when_its_target_ends() =>
        EndsATargetWhoseStartIsPendingAsync(
            (prepared, scope, start, token) =>
                prepared.StartWorkerOnceAsync(
                    new Engine<object>
                    {
                        AppIdentity = (_, _) => "test-app",
                        Name = "slow",
                        Version = "1",
                        Platform = "web",
                        Start = async options =>
                        {
                            await start(options.Signal);
                            throw new InvalidOperationException("the start was not cancelled");
                        },
                    },
                    "first",
                    scope,
                    scope.Env,
                    app: null,
                    workerData: null,
                    launchTimeout: TimeSpan.FromMinutes(5),
                    cleanupTimeout: TimeSpan.FromSeconds(30),
                    token
                )
        );

    [Fact]
    public Task Cancels_a_pending_init_of_a_handle_that_has_no_other_hook_when_its_target_ends() =>
        EndsATargetWhoseStartIsPendingAsync(
            (prepared, scope, start, token) =>
                prepared.StartWorkerOnceAsync(
                    EngineManifest.DefineEngine(
                        new EngineSpec
                        {
                            AppIdentity = (_, _) => "test-app",
                            Name = "slow",
                            Version = "1.0.0",
                            Platform = "web",
                            Init = info => start(info.Signal),
                        }
                    ),
                    "first",
                    scope,
                    scope.Env,
                    app: null,
                    launchTimeout: TimeSpan.FromMinutes(5),
                    cleanupTimeout: TimeSpan.FromSeconds(30),
                    token
                )
        );

    [Fact]
    public async Task Reports_a_cancellation_callback_that_outlives_the_cleanup_timeout()
    {
        using var release = new ManualResetEventSlim();
        try
        {
            var failures = await EndTargetAsync(
                (prepared, scope, start, token) =>
                    prepared.StartWorkerOnceAsync(
                        EngineManifest.DefineEngine(
                            new EngineSpec
                            {
                                AppIdentity = (_, _) => "test-app",
                                Name = "stuck",
                                Version = "1.0.0",
                                Platform = "web",
                                Init = async info =>
                                {
                                    // Left registered: disposing it could drop the callback before it runs.
                                    _ = info.Signal.Register(() => release.Wait());
                                    await start(info.Signal);
                                },
                            }
                        ),
                        "first",
                        scope,
                        scope.Env,
                        app: null,
                        launchTimeout: TimeSpan.FromMinutes(5),
                        cleanupTimeout: TimeSpan.FromSeconds(30),
                        token
                    ),
                TimeSpan.FromSeconds(1)
            );

            Assert.Equal("CLEANUP_TIMEOUT", Assert.IsType<EngineException>(Assert.Single(failures)).Code);
        }
        finally
        {
            release.Set();
        }
    }

    // Starts a worker that stays pending, cancels its caller, and ends its target.
    private static async Task EndsATargetWhoseStartIsPendingAsync(
        Func<PreparedEngines, PrepareScope, Func<CancellationToken, Task>, CancellationToken, Task> startWorker
    )
    {
        var failures = await EndTargetAsync(startWorker, TimeSpan.FromSeconds(30));
        Assert.Empty(failures);
    }

    private static async Task<IReadOnlyList<Exception>> EndTargetAsync(
        Func<PreparedEngines, PrepareScope, Func<CancellationToken, Task>, CancellationToken, Task> startWorker,
        TimeSpan cleanupTimeout
    )
    {
        var starting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task Start(CancellationToken signal)
        {
            starting.TrySetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, signal);
            }
            catch (OperationCanceledException)
            {
                cancelled.TrySetResult();
                throw;
            }
        }

        var env = new Dictionary<string, string?>();
        var scope = new PrepareScope
        {
            RunId = "run",
            ProjectRoot = Path.GetTempPath(),
            Env = env,
            Notice = (_, _, _) => { },
        };
        var failures = new List<Exception>();
        var finish = new FinishScope
        {
            RunId = "run",
            Env = env,
            CleanupTimeout = cleanupTimeout,
            Notice = (_, _) => { },
            OnFailure = failures.Add,
        };
        var prepared = new PreparedEngines();
        using var caller = new CancellationTokenSource();
        try
        {
            var start = startWorker(prepared, scope, Start, caller.Token);
            await starting.Task.WaitAsync(TimeSpan.FromSeconds(30));
            await caller.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => start);

            await prepared.DisposeWorkersAsync("first", finish).WaitAsync(TimeSpan.FromSeconds(30));
            if (failures.Count == 0)
            {
                await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(30));
            }

            return failures;
        }
        finally
        {
            await prepared.FinishAsync(finish).WaitAsync(TimeSpan.FromSeconds(30));
        }
    }
}
