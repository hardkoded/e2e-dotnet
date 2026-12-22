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
            OnPrepareResult = info => new EnginePrepareResult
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
                            var guest = await session.Context.Context!.CreateAsync(
                                new ContextOptions { Name = "guest", Target = "second" }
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
                        ["first"] = new(Engine: engine),
                        ["second"] = new(Engine: engine),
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
    public async Task Cancels_a_worker_start_still_pending_when_its_target_ends()
    {
        var starting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var engine = new Engine<object>
        {
            Name = "slow",
            Version = "1",
            Platform = "web",
            Start = async options =>
            {
                starting.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, options.Signal);
                throw new InvalidOperationException("the start was not cancelled");
            },
        };
        var env = new Dictionary<string, string?>();
        var prepared = new PreparedEngines();
        using var caller = new CancellationTokenSource();
        var start = prepared.StartWorkerOnceAsync(
            engine,
            "first",
            new PrepareScope
            {
                RunId = "run",
                ProjectRoot = Path.GetTempPath(),
                Env = env,
                Notice = (_, _) => { },
            },
            env,
            app: null,
            workerData: null,
            launchTimeout: TimeSpan.FromMinutes(5),
            cleanupTimeout: TimeSpan.FromSeconds(30),
            caller.Token
        );
        await starting.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await caller.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => start);

        var failures = new List<Exception>();
        await prepared
            .DisposeWorkersAsync(
                "first",
                new FinishScope
                {
                    RunId = "run",
                    Env = env,
                    CleanupTimeout = TimeSpan.FromSeconds(30),
                    Notice = (_, _) => { },
                    OnFailure = failures.Add,
                }
            )
            .WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Empty(failures);
    }
}
