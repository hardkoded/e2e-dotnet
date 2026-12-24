// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;

namespace E2E.Tests.OpenHostLifecycle;

/// <summary>
/// .NET-only (no upstream <c>it</c>): a session started without a host owns the worker its engine's <c>Init</c> started (#3522), where upstream's
/// worker belongs to the <c>WorkerEngine</c> of the run.
/// </summary>
public sealed class DirectSessionWorkerTests
{
    [Fact]
    public async Task Ends_app_log_subscriptions_after_a_direct_session_releases_its_engine()
    {
        EngineAttemptContext? attempt = null;
        var handle = EngineManifest.DefineEngine(
            new EngineSpec
            {
                AppIdentity = (_, _) => "test-app",
                Name = "direct-log",
                Version = "test",
                Platform = "web",
                Logs = true,
                Observe = (_, _) =>
                    Task.FromResult(
                        new EngineSnapshot(
                            new SemanticNode(new NodeRef("root", ""), Role: "document"),
                            new ViewportSize { Width = 0, Height = 0 }
                        )
                    ),
                StartAttempt = context =>
                {
                    attempt = context;
                    return Task.CompletedTask;
                },
                EndAttempt = _ =>
                {
                    attempt!.AppLog(new AppLogEntry(AppLogSource.Console, AppLogLevel.Info, "during engine cleanup"));
                    return Task.CompletedTask;
                },
            }
        );
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions { EngineHandle = handle, TestTitle = "direct log" }
        );
        var seen = new List<string>();
        using var subscription = session.App.Logs.Subscribe(entry => seen.Add(entry.Text));
        await session.Scope.Steps.AppLogs.SettleAsync();

        await session.DisposeAsync();
        attempt!.AppLog(new AppLogEntry(AppLogSource.Console, AppLogLevel.Info, "after disposal"));
        await session.Scope.Steps.AppLogs.SettleAsync();

        Assert.Equal(["during engine cleanup"], seen);
    }

    [Fact]
    public async Task Disposes_the_worker_of_a_direct_session_when_it_closes()
    {
        var fake = new LaunchFailureEngine(withInit: true);
        var session = await E2ESession.StartAsync(
            new E2ESessionOptions { EngineHandle = fake.Handle, TestTitle = "direct" }
        );
        session.Complete();
        await session.DisposeAsync();

        Assert.Equal(1, fake.AttemptsEnded);
        Assert.Equal(1, fake.Disposes);
    }

    [Fact]
    public async Task Disposes_the_worker_of_a_direct_session_whose_launch_failed()
    {
        var fake = new LaunchFailureEngine(
            onStartAttempt: _ => throw new InvalidOperationException("launch broke"),
            withInit: true
        );
        var failed = await Assert.ThrowsAnyAsync<Exception>(() =>
            E2ESession.StartAsync(new E2ESessionOptions { EngineHandle = fake.Handle, TestTitle = "direct" })
        );

        Assert.Contains("launch broke", failed.Message);
        Assert.Equal(1, fake.Disposes);
    }

    [Fact]
    public async Task Leaves_a_handle_with_no_init_to_the_prepared_engines()
    {
        var fake = new LaunchFailureEngine();
        var session = await E2ESession.StartAsync(
            new E2ESessionOptions { EngineHandle = fake.Handle, TestTitle = "direct" }
        );
        session.Complete();
        await session.DisposeAsync();

        Assert.Equal(0, fake.Disposes);
    }
}
