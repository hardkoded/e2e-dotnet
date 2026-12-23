// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ContextCreate;

/// <summary>
/// .NET-only (#3851): a test on a v2 <see cref="Engine{TWorkerData}"/> reads the engine's <see cref="Engine{TWorkerData}.Sibling"/> for
/// <c>context.create()</c>, the way <see cref="EngineSpec.Sibling"/> serves an engine handle: the made context runs on a fresh engine with a worker of
/// its own, so its <c>prepare</c>, <c>start</c>, and <c>finish</c> hooks run once per <c>context.create()</c>. Upstream has no sibling on a v2
/// engine (a worker opens each context's handle itself), so no upstream <c>it</c> covers this.
/// </summary>
public sealed class ContextCreateOnAV2EngineTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "e2e-v2-sibling");

    private static Engine<object> EngineOf(List<string> calls, string label, Func<Engine<object>>? sibling = null) =>
        new()
        {
            AppIdentity = (_, _) => "test-app",
            Name = "v2-sibling",
            Version = "1.0.0",
            Platform = "web",
            Sibling = sibling,
            Prepare = _ =>
            {
                lock (calls)
                {
                    calls.Add("prepare:" + label);
                }

                return Task.FromResult(
                    new EnginePrepareResult<object>
                    {
                        Workers = [label + "-lease"],
                        Dispose = _ =>
                        {
                            lock (calls)
                            {
                                calls.Add("finish:" + label);
                            }

                            return Task.CompletedTask;
                        },
                    }
                );
            },
            Start = options =>
            {
                lock (calls)
                {
                    calls.Add("start:" + label + ":" + (options.Worker as string ?? "none"));
                }

                return Task.FromResult(
                    new EngineWorker
                    {
                        Open = _ =>
                        {
                            lock (calls)
                            {
                                calls.Add("open:" + label);
                            }

                            return Task.FromResult(
                                new EngineSessionHandle
                                {
                                    Dispose = _ =>
                                    {
                                        lock (calls)
                                        {
                                            calls.Add("dispose:" + label);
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
                                calls.Add("stop:" + label);
                            }

                            return Task.CompletedTask;
                        },
                    }
                );
            },
        };

    [Fact]
    public async Task Hosts_the_made_context_on_the_v2_engines_sibling_with_a_worker_of_its_own()
    {
        var calls = new List<string>();
        var engine = EngineOf(calls, "test", () => EngineOf(calls, "sibling"));
        var directory = Path.Combine(Root, Guid.NewGuid().ToString("n"));
        Directory.CreateDirectory(directory);
        try
        {
            var session = await E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    Definition = engine,
                    TestTitle = "creates a context on a v2 engine's sibling",
                    ProjectRoot = directory,
                    ResultsDirectory = directory,
                    OffersGuests = true,
                    CleanupTimeout = TimeSpan.FromSeconds(10),
                    LaunchTimeout = TimeSpan.FromSeconds(10),
                }
            );
            try
            {
                Assert.Equal(["start:test:none", "open:test"], calls);

                var context = await session.Context.Context!.CreateAsync(new ContextOptions { Name = "second" });
                string[] during;
                lock (calls)
                {
                    during = [.. calls];
                }

                Assert.Equal(
                    ["start:test:none", "open:test", "prepare:sibling", "start:sibling:sibling-lease", "open:sibling"],
                    during
                );

                await context.CloseAsync();
                string[] closed;
                lock (calls)
                {
                    closed = [.. calls];
                }

                Assert.Equal(
                    [
                        "start:test:none",
                        "open:test",
                        "prepare:sibling",
                        "start:sibling:sibling-lease",
                        "open:sibling",
                        "dispose:sibling",
                        "stop:sibling",
                        "finish:sibling",
                    ],
                    closed
                );
            }
            finally
            {
                session.Complete();
                await session.DisposeAsync();
            }

            Assert.Equal("dispose:test", calls[^2]);
            Assert.Equal("stop:test", calls[^1]);
            Assert.DoesNotContain("prepare:test", calls);
            Assert.Equal(1, calls.Count(call => call.StartsWith("start:test", StringComparison.Ordinal)));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Opens_a_second_handle_on_the_tests_worker_when_the_v2_engine_declares_no_sibling()
    {
        var calls = new List<string>();
        var engine = EngineOf(calls, "test");
        var directory = Path.Combine(Root, Guid.NewGuid().ToString("n"));
        Directory.CreateDirectory(directory);
        try
        {
            var session = await E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    Definition = engine,
                    TestTitle = "creates a context on a v2 engine without a sibling",
                    ProjectRoot = directory,
                    ResultsDirectory = directory,
                    OffersGuests = true,
                    CleanupTimeout = TimeSpan.FromSeconds(10),
                    LaunchTimeout = TimeSpan.FromSeconds(10),
                }
            );
            try
            {
                var context = await session.Context.Context!.CreateAsync(new ContextOptions { Name = "second" });
                Assert.Equal(["start:test:none", "open:test", "open:test"], calls);

                await context.CloseAsync();
                // The borrowed worker stays the test's: only the context's own handle closes.
                Assert.Equal(["start:test:none", "open:test", "open:test", "dispose:test"], calls);
            }
            finally
            {
                session.Complete();
                await session.DisposeAsync();
            }

            Assert.Equal(1, calls.Count(call => call.StartsWith("start:test", StringComparison.Ordinal)));
            Assert.Equal(2, calls.Count(call => call == "open:test"));
            Assert.Equal("stop:test", calls[^1]);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Opens_a_session_of_a_v2_engine_with_no_start_on_the_empty_worker()
    {
        // An engine for tests that drive no UI: its handle declares nothing beside dispose (EngineManifest.StartEmpty).
        var engine = new Engine<object>
        {
            AppIdentity = (_, _) => "test-app",
            Name = "v2-empty",
            Version = "1.0.0",
            Platform = "web",
        };
        var directory = Path.Combine(Root, Guid.NewGuid().ToString("n"));
        Directory.CreateDirectory(directory);
        try
        {
            var session = await E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    Definition = engine,
                    TestTitle = "opens a v2 engine with no start",
                    ProjectRoot = directory,
                    ResultsDirectory = directory,
                    CleanupTimeout = TimeSpan.FromSeconds(10),
                    LaunchTimeout = TimeSpan.FromSeconds(10),
                }
            );
            session.Complete();
            await session.DisposeAsync();
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}
