// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.EngineSessionsDirect;

/// <summary>
/// .NET-only (#3850): <see cref="EngineSessions"/> opens an <see cref="Engine{TWorkerData}"/> directly, with no <see cref="EngineHandle"/> bridge. Upstream's
/// <c>EngineSessions</c> only ever holds a v2 engine, so no upstream <c>it</c> covers the port's two paths side by side.
/// </summary>
public sealed class EngineSessionsDirectTests
{
    [Fact]
    public async Task Launches_settles_and_ends_a_session_of_a_v2_only_engine_through_its_session_handle()
    {
        var calls = new List<string>();
        var engine = new Engine<object>
        {
            AppIdentity = (_, _) => "test-app",
            Name = "direct",
            Version = "1.0.0",
            Platform = "web",
            Start = _ =>
                Task.FromResult(
                    new EngineWorker
                    {
                        Open = open =>
                        {
                            calls.Add("open:" + open.AttemptId);
                            return Task.FromResult(
                                new EngineSessionHandle
                                {
                                    Flush = _ =>
                                    {
                                        calls.Add("flush");
                                        return Task.CompletedTask;
                                    },
                                    Dispose = _ =>
                                    {
                                        calls.Add("dispose");
                                        return Task.CompletedTask;
                                    },
                                }
                            );
                        },
                        Dispose = _ => Task.CompletedTask,
                    }
                ),
        };
        var sessions = new EngineSessions(
            new EngineSessionsOptions
            {
                Definition = engine,
                TargetName = "direct",
                RunId = "run",
                CleanupTimeout = TimeSpan.FromSeconds(5),
                Start = new EngineStartOptions { TargetName = "direct", RunId = "run" },
            }
        );

        var launched = await sessions.LaunchSessionAsync(
            new SessionPlan(),
            "attempt-1",
            Path.GetTempPath(),
            new EngineAttemptSinks
            {
                AppLog = _ => { },
                Navigation = _ => { },
                Environment = _ => { },
                Ledger = [],
            },
            CancellationToken.None
        );

        Assert.Null(launched.Starter);
        Assert.Null(launched.Engine);
        Assert.NotNull(launched.Handle.Flush);
        Assert.Equal(["open:attempt-1"], calls);

        await sessions.SettleAttemptAsync(launched);
        await sessions.EndAttemptAsync(launched, "attempt-1");

        Assert.Equal(["open:attempt-1", "flush", "dispose"], calls);
    }

    [Fact]
    public async Task Refuses_options_that_set_two_engines()
    {
        var sessions = new EngineSessions(
            new EngineSessionsOptions
            {
                Definition = new Engine<object>
                {
                    AppIdentity = (_, _) => "test-app",
                    Name = "direct",
                    Version = "1.0.0",
                    Platform = "web",
                },
                Handle = EngineManifest.DefineEngine(
                    new EngineSpec
                    {
                        AppIdentity = (_, _) => "test-app",
                        Name = "both",
                        Version = "1.0.0",
                        Platform = "web",
                    }
                ),
                TargetName = "direct",
                RunId = "run",
                Start = new EngineStartOptions { TargetName = "direct", RunId = "run" },
            }
        );

        await Assert.ThrowsAsync<ArgumentException>(() =>
            sessions.LaunchSessionAsync(
                new SessionPlan(),
                "attempt-1",
                Path.GetTempPath(),
                new EngineAttemptSinks
                {
                    AppLog = _ => { },
                    Navigation = _ => { },
                    Environment = _ => { },
                    Ledger = [],
                },
                CancellationToken.None
            )
        );
    }
}
