// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.AgentAct;
using static E2E.Tests.AgentAct.ExecutorKit;

namespace E2E.Tests.AgentTraceCache;

public sealed class TraceCacheAnEngineIndependentExecutorIsNotGatedByTheCacheTests
{
    private const string Instruction = "do the work with your own tools";

    private static string NewDirectory() =>
        Path.Combine(Path.GetTempPath(), "e2e-engine-independent", Guid.NewGuid().ToString("n"));

    private static Task<E2ESession> StartAsync(Engine<object> engine, IStepExecutor executor, string directory) =>
        E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = engine,
                AgentExecutor = executor,
                BaseUrl = "https://counter.test",
                Cache = new FileStepCache(directory),
                CacheEnabled = true,
                CacheMode = CacheMode.ReadWrite,
                TestTitle = "tools-only step",
            }
        );

    [Fact]
    public async Task Skips_the_end_state_observation_when_the_executor_recorded_no_actions()
    {
        var directory = NewDirectory();
        var executorFinished = false;
        var observationsAfterStep = 0;
        var engine = new ObservingEngine(CounterPage.World(), () =>
        {
            if (executorFinished)
            {
                Interlocked.Increment(ref observationsAfterStep);
            }
        });
        var executor = new TestExecutor("observation-only-executor", async (context, _) =>
        {
            await context.ObserveAsync();
            executorFinished = true;
            return Passed("the screen already matches");
        });
        await using var session = await StartAsync(engine.Engine, executor, directory);
        await session.Screen.NavigateAsync("/");

        await session.Agent.ActAsync(Instruction);
        session.Complete();

        Assert.True(engine.Observations > 0);
        Assert.True(executorFinished);
        Assert.Equal(0, observationsAfterStep);
        Assert.False(Directory.Exists(directory));
    }

    [Fact]
    public async Task Runs_the_executor_with_caching_on_without_an_opened_app_and_stages_nothing()
    {
        var directory = NewDirectory();
        var calls = 0;
        var prefixes = new List<ReplayedPrefix?>();
        // Never observes, never acts: the shape of an executor that only uses its own tools.
        var executor = new TestExecutor("tools-only-executor", (context, _) =>
        {
            calls++;
            prefixes.Add(context.ReplayedPrefix);
            return Task.FromResult(Passed("done without the screen"));
        }) { Version = "test" };
        await using var session = await StartAsync(
            E2E.Engine.DocumentEngine.Create(CounterPage.World()),
            executor,
            directory
        );

        await session.Agent.ActAsync(Instruction);
        session.Complete();

        Assert.Equal(1, calls);
        Assert.Equal([null], prefixes);
        Assert.False(Directory.Exists(directory));
    }

    /// <summary>A document engine that counts, and tells the test about, every observation it makes.</summary>
    private sealed class ObservingEngine
    {
        private readonly Action _onObserve;
        private int _observations;

        public ObservingEngine(DocumentWorld world, Action onObserve)
        {
            _onObserve = onObserve;
            var inner = E2E.Engine.DocumentEngine.Create(world);
            Engine = EngineDefinitionWrap.Wrap(inner, handle =>
            {
                var observe = handle.Observe!;
                var locate = handle.Locate!;
                return handle with
                {
                    Observe = (options, call) =>
                    {
                        Interlocked.Increment(ref _observations);
                        _onObserve();
                        return observe(options, call);
                    },
                    // A locate resolved over a look, as the session this replaces did.
                    Locate = (expression, call) =>
                    {
                        Interlocked.Increment(ref _observations);
                        _onObserve();
                        return locate(expression, call);
                    },
                };
            });
        }

        /// <summary>The engine, over the document engine's.</summary>
        public Engine<object> Engine { get; }

        public int Observations => Volatile.Read(ref _observations);
    }
}
