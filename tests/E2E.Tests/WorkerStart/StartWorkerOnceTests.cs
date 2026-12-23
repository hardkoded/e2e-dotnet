// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.WorkerStart;

/// <summary>
/// .NET-only (#3632): a worker start that outlives its launch budget. Upstream's <c>startWorkerOnce</c> disposes it and has no channel for a late
/// failure; the port hands that failure to the host that opened the worker, and decides once who owns a started worker.
/// </summary>
public sealed class StartWorkerOnceTests
{
    [Fact]
    public async Task Hands_the_dispose_failure_of_a_start_that_outlived_its_budget_to_the_host()
    {
        var gate = new TaskCompletionSource();
        var heard = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
        var disposes = 0;
        var handle = EngineManifest.DefineEngine(
            new EngineSpec
            {
                AppIdentity = (_, _) => "test-app",
                Name = "slow-start",
                Version = "1.0.0",
                Platform = "web",
                Init = _ => gate.Task,
                Dispose = _ =>
                {
                    Interlocked.Increment(ref disposes);
                    throw new InvalidOperationException("late dispose failed");
                },
            }
        );
        var sessions = new EngineSessions(
            new EngineSessionsOptions
            {
                Handle = handle,
                TargetName = "kiosk",
                RunId = "run",
                LaunchTimeout = TimeSpan.FromMilliseconds(100),
                CleanupTimeout = TimeSpan.FromSeconds(5),
                OnLateCleanupFailure = failure => heard.TrySetResult(failure),
                Start = new EngineStartOptions { TargetName = "kiosk", RunId = "run" },
            }
        );

        var error = await Assert.ThrowsAsync<EngineException>(() => sessions.StartWorkerOnceAsync());
        Assert.Equal("ENVIRONMENT_UNAVAILABLE", error.Code);

        gate.SetResult();
        var failure = await heard.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Contains("late dispose failed", failure.Message);
        Assert.Equal(1, Volatile.Read(ref disposes));
        Assert.Single(sessions.CollectedRunErrors());
    }

    [Fact]
    public async Task Keeps_a_started_worker_when_the_start_finishes_within_the_budget()
    {
        var disposes = 0;
        var handle = EngineManifest.DefineEngine(
            new EngineSpec
            {
                AppIdentity = (_, _) => "test-app",
                Name = "fast-start",
                Version = "1.0.0",
                Platform = "web",
                Init = _ => Task.CompletedTask,
                Dispose = _ =>
                {
                    Interlocked.Increment(ref disposes);
                    return Task.CompletedTask;
                },
            }
        );
        var sessions = new EngineSessions(
            new EngineSessionsOptions
            {
                Handle = handle,
                TargetName = "kiosk",
                RunId = "run",
                LaunchTimeout = TimeSpan.FromSeconds(10),
                Start = new EngineStartOptions { TargetName = "kiosk", RunId = "run" },
            }
        );

        var worker = await sessions.StartWorkerOnceAsync();

        Assert.NotNull(worker);
        Assert.Equal(0, Volatile.Read(ref disposes));
    }
}
