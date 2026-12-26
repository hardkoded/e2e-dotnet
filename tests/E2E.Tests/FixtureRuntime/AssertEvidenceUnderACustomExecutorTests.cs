// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.Agent;
using E2E.Tests.AgentAct;
using static E2E.Tests.AgentAct.ExecutorKit;

namespace E2E.Tests.FixtureRuntime;

/// <summary>
/// The screenshot the engine delivers after an executor's verdict. The port has no step record, so it reads the file the
/// attempt kept and the engine's own count, where upstream reads the step's artifacts and the artifact registry.
/// </summary>
public sealed class AssertEvidenceUnderACustomExecutorTests
{
    private static readonly TestExecutor Judging = new("judging", (_, _) => Task.FromResult(Passed("holds")))
    {
        Version = "1",
    };

    [Fact]
    public async Task Attaches_the_screenshot_the_engine_delivers_after_the_verdict()
    {
        var root = TempRoot();
        var engine = new ScreenshotEngine(new DocumentWorld().Map("/", page => page.Paragraph("holds")), _ =>
            ScreenshotEngine.Png()
        );
        await using var session = await StartAsync(engine.Engine, root, TimeSpan.FromMilliseconds(300));
        await session.Screen.NavigateAsync("/");

        await session.Agent.AssertAsync("the screen holds");
        session.Complete();

        Assert.Equal(1, engine.Screenshots);
        var kept = Directory.GetFiles(Path.Combine(root, ".e2e"), "*-assert.png", SearchOption.AllDirectories);
        Assert.Equal(ScreenshotEngine.Png(), await File.ReadAllBytesAsync(Assert.Single(kept)));
    }

    [Fact]
    public async Task Passes_explicit_vision_false_to_a_vision_capable_executor_but_omits_the_default()
    {
        var seen = new List<VisionMode?>();
        var executor = new TestExecutor("vision", (context, _) =>
        {
            seen.Add(context.Step.Vision);
            return Task.FromResult(Passed("holds"));
        }) { Vision = true };
        var engine = new ScreenshotEngine(new DocumentWorld().Map("/", page => page.Paragraph("holds")), _ =>
            ScreenshotEngine.Png()
        );
        await using var session = await StartAsync(engine.Engine, TempRoot(), TimeSpan.FromMilliseconds(300), executor);
        await session.Screen.NavigateAsync("/");

        await session.Agent.AssertAsync("the screen holds");
        await session.Agent.AssertAsync("the screen is tree-only", new AssertOptions { Vision = VisionMode.Off });
        await session.Agent.AssertAsync("the screen is pixels only", new AssertOptions { Vision = VisionMode.Only });
        session.Complete();

        Assert.Equal([null, VisionMode.Off, VisionMode.Only], seen);
    }

    /// <summary>
    /// Partial: the port reads the time the assertion took from a clock, where upstream advances fake timers: the capture is
    /// abandoned at the action timeout, 300 ms here, long before the 20 s of the assertion's own timeout.
    /// </summary>
    [Fact]
    public async Task Partial_Abandons_a_screenshot_the_engine_never_delivers_at_the_operation_budget_not_the_step_timeout_and_keeps_the_verdict()
    {
        var root = TempRoot();
        var engine = new HungScreenshotEngine(new DocumentWorld().Map("/", page => page.Paragraph("holds")));
        await using var session = await StartAsync(engine.Engine, root, TimeSpan.FromMilliseconds(300));
        await session.Screen.NavigateAsync("/");
        var watch = System.Diagnostics.Stopwatch.StartNew();

        await session.Agent.AssertAsync("the screen holds", new AssertOptions { Timeout = TimeSpan.FromSeconds(20) });
        session.Complete();

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), "settled after " + watch.Elapsed);
        Assert.Equal(1, engine.Screenshots);
        Assert.Empty(
            Directory.Exists(Path.Combine(root, ".e2e"))
                ? Directory.GetFiles(Path.Combine(root, ".e2e"), "*.png", SearchOption.AllDirectories)
                : []
        );
    }

    private static string TempRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "e2e-evidence-budget-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static Task<E2ESession> StartAsync(
        Engine<object> engine,
        string root,
        TimeSpan actionTimeout,
        IStepExecutor? executor = null
    ) =>
        E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = engine,
                AgentExecutor = executor ?? Judging,
                BaseUrl = "https://app.test",
                ProjectRoot = root,
                TestTitle = "evidence budget",
                ActionTimeout = actionTimeout,
            }
        );

    /// <summary>A document engine that takes a screenshot request and never answers it, whatever token it carries.</summary>
    private sealed class HungScreenshotEngine
    {
        private int _screenshots;

        public HungScreenshotEngine(DocumentWorld world)
        {
            var inner = E2E.Engine.DocumentEngine.Create(world);
            Engine = EngineDefinitionWrap.Wrap(inner, handle => handle with { Artifacts = new EngineArtifacts
                    {
                        // Upstream's `artifacts.screenshot`, which the engine never answers.
                        Screenshot = (_, _) =>
                        {
                            Interlocked.Increment(ref _screenshots);
                            return new TaskCompletionSource<Blob>().Task;
                        },
                    } });
        }

        /// <summary>The engine, over the document engine's.</summary>
        public Engine<object> Engine { get; }

        public int Screenshots => Volatile.Read(ref _screenshots);
    }
}
