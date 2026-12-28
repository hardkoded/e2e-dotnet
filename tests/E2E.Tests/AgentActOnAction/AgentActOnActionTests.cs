// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using E2E.Engine;
using E2E.Tests.AgentAct;
using E2E.Tests.AgentActPixelTools;
using E2E.Tests.AgentTraceCache;
using static E2E.Tests.AgentAct.ExecutorKit;

namespace E2E.Tests.AgentActOnAction;

/// <summary>
/// Upstream's <c>describe('agent.act onAction')</c> of <c>agent-act-on-action.test.ts</c>: the hook runs after each action on the
/// settled screen, for model-chosen and replayed actions alike; a throw from it fails the step without touching the step's
/// recording; and a replay whose own checks confirm it ends without the executor, even when only assertions inside the hook verify it.
/// Upstream's hook takes a screenshot with <c>screen.screenshot</c>, which the port does not have, so each hook here records its event,
/// and the text it reads, in a list.
/// </summary>
public sealed class AgentActOnActionTests
{
    private const string Title = "screenshots every action";

    // Taps Increment until it has tapped twice, resuming after any replayed prefix.
    private static TestExecutor TwoTapExecutor(Action? onRun = null) =>
        new("two-tap-executor", async (context, token) =>
        {
            onRun?.Invoke();
            for (var tap = context.ReplayedPrefix?.ReplayedActions.Count ?? 0; tap < 2; tap++)
            {
                var observation = await context.ObserveAsync();
                await context.Actions.TapAsync(TargetFor(observation.Text, "button \"Increment\""), token);
            }

            return Passed("tapped Increment twice", StatusExact("Counter", "2"));
        }) { Version = "test" };

    private static Task<E2ESession> StartAsync(string directory, IStepExecutor executor, DocumentWorld? world = null) =>
        E2ESession.StartAsync(
            new E2ESessionOptions
            {
                Definition = E2E.Engine.DocumentEngine.Create(world ?? CounterPage.World()),
                AgentExecutor = executor,
                BaseUrl = "https://counter.test",
                Cache = new FileStepCache(directory),
                CacheEnabled = true,
                CacheMode = CacheMode.ReadWrite,
                TestTitle = Title,
                ActionTimeout = TimeSpan.FromMilliseconds(300),
                ReplayTimeout = TimeSpan.FromMilliseconds(300),
            }
        );

    private static async Task RunAsync(E2ESession session, ActionHook onAction)
    {
        await session.Screen.NavigateAsync("/");
        await session.Agent.ActAsync(TwoTapCounter.Instruction, new ActOptions { OnAction = onAction });
    }

    // Upstream's hook also asserts the event holds no point, from, or to: a tap by id is the base event, not a point event.
    private static string Line(ActionEvent e)
    {
        Assert.Equal(typeof(ActionEvent), e.GetType());
        return Format(e);
    }

    private static string Format(ActionEvent e) =>
        $"{e.Index} {e.Source.ToString().ToLowerInvariant()} {e.Action}: {e.Summary}";

    [Fact]
    public async Task Calls_the_hook_for_each_model_action_then_for_each_replayed_one_with_its_source()
    {
        var directory = TwoTapCounter.NewDirectory();
        var recorded = new List<string>();
        await using (var session = await StartAsync(directory, TwoTapExecutor()))
        {
            await RunAsync(session, async e =>
                recorded.Add(Line(e) + " | " + await session.Screen.GetByRole("status").TextContentAsync())
            );
            await Expect.That(session.Screen.GetByRole("status")).ToHaveTextAsync("2");
            session.Complete();
        }

        Assert.Equal(2, recorded.Count);
        Assert.Matches(@"^1 model tap: .* \| 1$", recorded[0]);
        Assert.Matches(@"^2 model tap: .* \| 2$", recorded[1]);

        var calls = 0;
        var replayed = new List<string>();
        await using (var session = await StartAsync(directory, TwoTapExecutor(() => calls++)))
        {
            await RunAsync(session, e =>
            {
                replayed.Add(Line(e));
                return Task.CompletedTask;
            });
            await Expect.That(session.Screen.GetByRole("status")).ToHaveTextAsync("2");
            session.Complete();
        }

        Assert.Equal(0, calls);
        Assert.Equal(2, replayed.Count);
        Assert.Matches(@"^1 replay tap: ", replayed[0]);
        Assert.Matches(@"^2 replay tap: ", replayed[1]);
    }

    // Upstream's hook also mutates the points it receives, to prove the trace cache does not see it. A C# point is a value, so a hook cannot
    // change what the cache records; the test checks the recorded and replayed events instead.
    [Fact]
    public async Task Partial_exposes_dispatched_viewport_points_and_isolates_hook_mutations_from_replay()
    {
        using var site = await CanvasPages.StartAsync();
        var directory = TwoTapCounter.NewDirectory();
        var calls = 0;
        var executor = new TestExecutor("point-executor", async (context, token) =>
        {
            calls++;
            await context.ObserveAsync(cancellationToken: token);
            await context.Actions.HoverAtAsync(new Point(-10, -20), token);
            await context.Actions.TapAtAsync(new Point(300.4, 60.4), token);
            await context.Actions.DragAtAsync(new Point(300.4, 60.4), new Point(200.4, 100.4), token);
            // On a document platform a swipe along a path is a pointer drag, so it moves the pin again.
            await context.Actions.SwipeAtAsync(new Point(200.4, 100.4), new Point(120.4, 140.4), token);
            return Passed("hovered, tapped, dragged, and swiped the pin", StatusExact("Hit", "moved red to 120,140"));
        }) { Version = "test" };

        async Task<List<ActionEvent>> RunPointsAsync()
        {
            var events = new List<ActionEvent>();
            await using var session = await E2ESession.StartAsync(
                new E2ESessionOptions
                {
                    Definition = EngineDefinitions.Of(WebEngine.Create(new WebEngineOptions { Headless = true })),
                    HookApp = HookApps.At(site.Url),
                    AgentExecutor = executor,
                    BaseUrl = site.Url,
                    Cache = new FileStepCache(directory),
                    CacheEnabled = true,
                    CacheMode = CacheMode.ReadWrite,
                    TestTitle = "captures point geometry",
                    ActionTimeout = TimeSpan.FromSeconds(10),
                    StepTimeout = TimeSpan.FromSeconds(30),
                    TestTimeout = TimeSpan.FromSeconds(60),
                }
            );
            await session.Screen.NavigateAsync("/canvas");
            await session.Agent.ActAsync(
                "hover, tap the red pin, and drag it to the middle",
                new ActOptions
                {
                    OnAction = e =>
                    {
                        events.Add(e);
                        return Task.CompletedTask;
                    },
                }
            );
            await Expect.That(session.Screen.GetByRole("status")).ToHaveTextAsync("moved red to 120,140");
            session.Complete();
            return events;
        }

        foreach (var source in new[] { ActionSource.Model, ActionSource.Replay })
        {
            var events = await RunPointsAsync();
            Assert.Equal(4, events.Count);
            Assert.All(events, e => Assert.Equal(source, e.Source));
            Assert.Equal(new Point(0, 0), Assert.IsType<HoverAtActionEvent>(events[0]).Point);
            Assert.Equal(new Point(300, 60), Assert.IsType<TapAtActionEvent>(events[1]).Point);
            var drag = Assert.IsType<DragAtActionEvent>(events[2]);
            Assert.Equal(new Point(300, 60), drag.From);
            Assert.Equal(new Point(200, 100), drag.To);
            var swipe = Assert.IsType<SwipeAtActionEvent>(events[3]);
            Assert.Equal(new Point(200, 100), swipe.From);
            Assert.Equal(new Point(120, 140), swipe.To);
            Assert.Equal(
                [ActionName.HoverAt, ActionName.TapAt, ActionName.DragAt, ActionName.SwipeAt],
                events.Select(e => e.ActionName)
            );
            // The summary names the point the event carries, a replayed one included.
            Assert.Contains("the point (300, 60)", events[1].Summary, StringComparison.Ordinal);
            Assert.Contains("to the point (200, 100)", events[2].Summary, StringComparison.Ordinal);
        }

        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Replays_a_verified_step_when_the_only_assertions_run_inside_the_hook()
    {
        var directory = TwoTapCounter.NewDirectory();
        var calls = 0;
        for (var run = 0; run < 2; run++)
        {
            await using var session = await StartAsync(directory, TwoTapExecutor(() => calls++));
            await RunAsync(session, e =>
                Expect
                    .That(session.Screen.GetByRole("status"))
                    .ToHaveTextAsync(e.Index.ToString(System.Globalization.CultureInfo.InvariantCulture))
            );
            session.Complete();
        }

        Assert.Equal(1, calls);
        Assert.Single(BillingSession.Entries(directory));
    }

    [Fact]
    public async Task Fails_the_replay_when_the_final_hook_rejects_a_visible_success_without_trying_the_action_again()
    {
        var directory = TwoTapCounter.NewDirectory();
        await using (var session = await StartAsync(directory, TwoTapExecutor()))
        {
            await RunAsync(session, _ => Task.CompletedTask);
            await Expect.That(session.Screen.GetByRole("status")).ToHaveTextAsync("2");
            session.Complete();
        }

        Assert.Single(BillingSession.Entries(directory));
        var replayCalls = 0;
        await using (var session = await StartAsync(directory, TwoTapExecutor(() => replayCalls++)))
        {
            var error = await Assert.ThrowsAsync<AgentException>(() => RunAsync(session, async e =>
                {
                    if (e.Index != 2)
                    {
                        return;
                    }

                    await Expect.That(session.Screen.GetByRole("status")).ToHaveTextAsync("2");
                    if (e.Source == ActionSource.Replay)
                    {
                        throw new InvalidOperationException("Server committed three increments");
                    }
                }));
            session.Complete(error);
            Assert.Contains("Server committed three increments", error.Message, StringComparison.Ordinal);
        }

        Assert.Equal(0, replayCalls);
    }

    [Fact]
    public async Task Keeps_the_recording_when_it_throws_after_a_replay_handed_the_step_over()
    {
        var directory = TwoTapCounter.NewDirectory();
        await using (var session = await StartAsync(directory, TwoTapExecutor()))
        {
            await RunAsync(session, _ => Task.CompletedTask);
            await Expect.That(session.Screen.GetByRole("status")).ToHaveTextAsync("2");
            session.Complete();
        }

        // The second recorded tap no longer finds its button: the replay taps once and hands the step to the executor, whose tap
        // the hook rejects.
        var cache = new FileStepCache(directory);
        var key = RecordingFiles.KeyOf(Directory.GetFiles(directory, RecordingFiles.Pattern).Single());
        var entry = cache.Read(key).Entry!;
        Assert.Equal(["tap", "tap"], entry.Actions.Select(action => action.Kind));
        entry.Actions[1].Name = "No Such Button";
        cache.Write(key, entry);
        var before = TwoTapCounter.FileState(directory);

        var replayed = false;
        await using (var session = await StartAsync(directory, TwoTapExecutor()))
        {
            var error = await Assert.ThrowsAsync<AgentException>(() => RunAsync(session, e =>
                {
                    if (e.Source == ActionSource.Replay)
                    {
                        replayed = true;
                    }
                    else if (replayed)
                    {
                        throw new InvalidOperationException("hook broke after the hand-off");
                    }

                    return Task.CompletedTask;
                }));
            Assert.Contains(
                "agent.act onAction failed: hook broke after the hand-off",
                error.Message,
                StringComparison.Ordinal
            );
            session.Complete(error);
        }

        Assert.Equal(before, TwoTapCounter.FileState(directory));
    }

    [Fact]
    public async Task Waits_for_the_screen_the_action_left_before_calling_the_hook()
    {
        // The second view lands after the tap, as a screen that renders late does.
        var world = new DocumentWorld().Map("/", page =>
        {
            var second = page.Heading("Second view");
            second.Hidden = true;
            page.Button("Continue", () => _ = Task.Run(async () =>
                {
                    await Task.Delay(300);
                    second.Hidden = false;
                }));
        });
        var executor = new TestExecutor("continue-executor", async (context, token) =>
        {
            var observation = await context.ObserveAsync();
            await context.Actions.TapAsync(TargetFor(observation.Text, "button \"Continue\""), token);
            return Passed("tapped Continue");
        });
        var seen = new ConcurrentQueue<string>();
        await using var session = await StartAsync(TwoTapCounter.NewDirectory(), executor, world);
        await session.Screen.NavigateAsync("/");
        await session.Agent.ActAsync(
            "continue to the second view",
            new ActOptions
            {
                OnAction = async _ =>
                    seen.Enqueue(
                        await session.Screen.GetByRole("heading", "Second view").IsVisibleAsync()
                            ? "arrived"
                            : "not yet"
                    ),
            }
        );
        session.Complete();

        Assert.Equal(["arrived"], seen);
    }

    [Fact]
    public async Task Runs_after_a_mutating_project_tool()
    {
        var executor = new TestExecutor("tool-executor", async (context, _) =>
        {
            await context.Budgets.RunToolAsync("seed", true, () => Task.FromResult(true));
            return Passed("seeded");
        });
        var seen = new List<string>();
        await using var session = await StartAsync(TwoTapCounter.NewDirectory(), executor);
        await session.Screen.NavigateAsync("/");
        await session.Agent.ActAsync(
            "seed the data",
            new ActOptions
            {
                OnAction = e =>
                {
                    seen.Add($"{e.Index} {e.Action}: {e.Summary}");
                    Assert.Equal(ActionName.Tool, e.ActionName);
                    Assert.Equal("seed", e.ToolName);
                    return Task.CompletedTask;
                },
            }
        );
        session.Complete();

        Assert.Equal(["1 tool:seed: ran seed"], seen);
    }

    [Fact]
    public async Task Times_out_a_replayed_step_whose_hook_never_completes()
    {
        var directory = TwoTapCounter.NewDirectory();
        await using (var session = await StartAsync(directory, TwoTapExecutor()))
        {
            await RunAsync(session, _ => Task.CompletedTask);
            await Expect.That(session.Screen.GetByRole("status")).ToHaveTextAsync("2");
            session.Complete();
        }

        await using (var session = await StartAsync(directory, TwoTapExecutor()))
        {
            await session.Screen.NavigateAsync("/");
            var error = await Assert.ThrowsAsync<AgentException>(() =>
                session.Agent.ActAsync(
                    TwoTapCounter.Instruction,
                    new ActOptions
                    {
                        Timeout = TimeSpan.FromMilliseconds(700),
                        OnAction = _ => new TaskCompletionSource().Task,
                    }
                )
            );
            Assert.Equal("STEP_TIMEOUT", error.Code);
            session.Complete(error);
        }
    }

    [Fact]
    public async Task Fails_the_step_with_the_hook_error_after_the_first_action()
    {
        await using var session = await StartAsync(TwoTapCounter.NewDirectory(), TwoTapExecutor());
        var error = await Assert.ThrowsAsync<AgentException>(() =>
            RunAsync(session, _ => throw new InvalidOperationException("hook broke"))
        );
        session.Complete(error);

        Assert.Equal("ACTION_FAILED", error.Code);
        Assert.Contains("agent.act onAction failed: hook broke", error.Message, StringComparison.Ordinal);
        var step = session.StepRecords.Single(candidate => candidate.Api == "agent.act");
        Assert.Equal(StepStatus.Failed, step.Status);
        Assert.Equal(1, step.Metrics?.ActionSteps);
    }
}
