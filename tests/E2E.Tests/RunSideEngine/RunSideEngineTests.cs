// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.RunSideEngine;

/// <summary>
/// .NET-only (#3849): the run-side entry points (<see cref="Launch.LaunchAsync{TWorkerData}(Engine{TWorkerData}, LaunchOptions, CancellationToken)"/> and
/// <see cref="E2EHost.OpenAsync"/>) take an <see cref="Engine{TWorkerData}"/> and run it as it is, with no <see cref="EngineHandle"/> bridge. Upstream's
/// targets and <c>launch</c> only ever hold a v2 engine, so every upstream test runs one; the port's tests still run the in-tree engines, and no upstream
/// <c>it</c> covers the two paths side by side.
/// </summary>
public sealed class RunSideEngineTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("e2e-run-side-engine-").FullName;

    public void Dispose()
    {
        Directory.Delete(_dir, recursive: true);
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Launches_a_v2_engine_prepared_started_and_disposed_in_order()
    {
        var calls = new List<string>();
        var engine = Recorded(calls);
        var context = await Launch.LaunchAsync(engine, new LaunchOptions { Cwd = _dir, Env = Env() });
        await context.CloseAsync();

        Assert.Equal(
            ["prepare", "start:entry-1", "open", "dispose-handle", "dispose-worker", "dispose-prepare"],
            calls
        );
    }

    [Fact]
    public async Task Opens_a_host_on_a_target_that_declares_a_v2_engine()
    {
        var calls = new List<string>();
        var config = E2EConfig
            .Parse(
                """{ "targets": [{ "name": "kiosk", "platform": "web", "app": { "url": "http://127.0.0.1:4173/" } }] }""",
                _dir
            )
            .WithTarget("kiosk", Recorded(calls));
        var host = await E2EHost.OpenAsync(
            new OpenHostOptions
            {
                Cwd = _dir,
                Config = config,
                Env = Env(),
            }
        );
        try
        {
            var session = await host.OpenSessionAsync(new OpenSessionOptions { Name = "home screen" });
            Assert.Equal("kiosk", session.Target);
            Assert.Empty(await session.CloseAsync());
        }
        finally
        {
            Assert.Empty(await host.CloseAsync());
        }

        Assert.Equal(
            ["prepare", "start:entry-1", "open", "dispose-handle", "dispose-worker", "dispose-prepare"],
            calls
        );
    }

    private static Dictionary<string, string?> Env() => new();

    // An engine with worker data: its prepare hands out one entry, its start receives it, and each call is recorded.
    private static Engine<string> Recorded(List<string> calls) =>
        new()
        {
            AppIdentity = (_, _) => "test-app",
            Name = "recorded",
            Version = "1.0.0",
            Platform = "web",
            Prepare = _ =>
            {
                lock (calls)
                {
                    calls.Add("prepare");
                }

                return Task.FromResult(
                    new EnginePrepareResult<string>
                    {
                        Workers = ["entry-1"],
                        Dispose = _ =>
                        {
                            lock (calls)
                            {
                                calls.Add("dispose-prepare");
                            }

                            return Task.CompletedTask;
                        },
                    }
                );
            },
            Start = start =>
            {
                lock (calls)
                {
                    calls.Add("start:" + start.Worker);
                }

                return Task.FromResult(
                    new EngineWorker
                    {
                        Open = _ =>
                        {
                            lock (calls)
                            {
                                calls.Add("open");
                            }

                            return Task.FromResult(
                                new EngineSessionHandle
                                {
                                    Dispose = _ =>
                                    {
                                        lock (calls)
                                        {
                                            calls.Add("dispose-handle");
                                        }

                                        return Task.CompletedTask;
                                    },
                                }
                            );
                        },
                        Dispose = _ =>
                        {
                            lock (calls)
                            {
                                calls.Add("dispose-worker");
                            }

                            return Task.CompletedTask;
                        },
                    }
                );
            },
        };
}
