// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.Reports;
using E2E.Tests.AgentAct;
using E2E.Tests.ReportJson;
using E2E.Tests.RunEvents;
using static E2E.Tests.AgentAct.ExecutorKit;

namespace E2E.Tests.EngineTargets;

/// <summary>
/// An agent step over a toy engine and a hand-rolled executor, with no model and no browser. Not ported, because the port has no such
/// feature: every other test of upstream's file needs the <c>defineEngine</c> hooks (init, state, isolation, fixtures,
/// <c>requires</c>), the runner (workers, the report, notices), or the screen tier over <c>engine.locate</c>. The one that exercises
/// <c>finish</c> is ported through <c>Standalone.OpenAttemptAsync</c> and is partial, so it says what it checks instead.
/// </summary>
public sealed partial class EngineTargetsTests
{
    /// <summary>
    /// Partial: the toy engine's name is <c>toy-device</c> and the report records it. The verbs are the ones the engine's capabilities allow: the port's engines declare capabilities, not action kinds.
    /// </summary>
    [Fact]
    public async Task Partial_Runs_an_agent_step_over_the_adapter_with_lifecycle_and_honest_provenance()
    {
        var toy = new ToyEngine();
        var executor = new TestExecutor("toy-tapper", async (context, _) =>
        {
            // The executor is told which grammar the surface honors: no scroll and no back, since the toy declares neither.
            // It declares no action kinds, so it gets every locator one, and the pointer verbs with them.
            var verbs = string.Join(
                ",",
                context.Target.Verbs.Select(verb => verb.ToString()).Order(StringComparer.Ordinal)
            );
            if (
                context.Target.Platform != "ios"
                || verbs
                    != "Check,Clear,DoubleTap,Drag,Hover,LongPress,Navigate,Press,SecondaryTap,Select,Tap,Type,TypeSecret"
            )
            {
                return Failed("unexpected target " + context.Target.Platform + " " + verbs);
            }

            for (var round = 0; round < 5; round++)
            {
                var observation = await context.ObserveAsync();
                var match = CounterReading().Match(observation.Text);
                if (match.Success && match.Groups["value"].Value == "2")
                {
                    return Passed("counter reached 2 after " + round + " taps");
                }

                await context.Actions.TapAsync(new ExecutorTarget("increment"));
            }

            return Failed("counter never reached 2");
        }) { Version = "1" };
        using var report = new ReportDirectory();
        await using var session = await E2ESession.StartAsync(
            new E2ESessionOptions
            {
                ResultsDirectory = report.Results,
                TargetName = "toy-sim",
                EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(toy),
                AgentExecutor = executor,
                MaxModelCalls = 10,
                CacheEnabled = false,
                TestTitle = "agent drives the toy device",
            }
        );

        var result = await session.Agent.ActAsync("increment the counter to 2");
        session.Complete();

        Assert.Equal(2, toy.Count);
        Assert.Contains("counter reached 2", result.Summary, StringComparison.Ordinal);
        Assert.Equal("ios", toy.Platform);
        Assert.Equal(["init"], toy.Lifecycle);
        await session.DisposeAsync();
        Assert.Equal(["init", "dispose"], toy.Lifecycle);
        Assert.Equal(0, (int)report.Run()["exitCode"]!);
        var reportTarget = report.Run()["targets"]!.AsArray().Single(entry => (string)entry!["id"]! == "toy-sim")!;
        Assert.Equal("toy-device", (string)reportTarget["engine"]!["name"]!);
        Assert.Equal("ios", (string)reportTarget["platform"]!);
    }

    [Fact]
    public async Task Ends_the_run_before_any_worker_starts_when_prepare_fails()
    {
        var toy = new ToyDefinition(failPrepare: true);
        using var capture = new NoticeCapture();
        using var project = new ReportDirectory();

        var outcome = await Runner.RunAsync(
            new RunOptions
            {
                Cwd = project.Output,
                RawConfig = "{ \"targets\": [{ \"name\": \"toy-sim\", \"platform\": \"ios\" }] }",
                NoCache = true,
                Tests = new InMemoryTests(
                    "tests/screen.e2e",
                    [new InMemoryTest("screen and expect drive the toy device over locate", _ => Task.CompletedTask)]
                ),
                DeclaredEngines = new Dictionary<string, Engine<object>> { ["toy-sim"] = toy.Engine },
                Env = new Dictionary<string, string?> { ["CI"] = "" },
            }
        );

        Assert.Equal(ReportRunStatus.Error, outcome.Report.Run.Status);
        Assert.Empty(outcome.Report.Run.Results);
        Assert.Equal(["prepare"], toy.Lifecycle);
        var error = Assert.Single(capture.Events.Select(each => each.Fact).OfType<RunErrorEvent>()).Error;
        Assert.Contains("toolchain missing", error.Message, StringComparison.Ordinal);
        Assert.Equal(E2E.Reports.ErrorPhase.Launch, error.Phase);
    }

    /// <summary>
    /// Partial: the attempt's close reports the abandoned finish as <c>CLEANUP_TIMEOUT</c> instead of hanging. The port has no run to
    /// report it on, so upstream's passed result and its <c>run-error</c> event in the <c>cleanup</c> phase have nothing to check.
    /// </summary>
    [Fact]
    public async Task Partial_Abandons_a_finish_hook_that_outlives_the_cleanup_budget_as_a_cleanup_error_instead_of_hanging_the_run()
    {
        var toy = new ToyEngine(ToyPrepare.HangFinish);
        using var report = new ReportDirectory();
        var attempt = await Standalone.OpenAttemptAsync(
            new E2ESessionOptions
            {
                ResultsDirectory = report.Results,
                TargetName = "toy-sim",
                EngineHandle = E2E.Engine.EngineHandleAdapter.ToHandle(toy),
                CacheEnabled = false,
                CleanupTimeout = TimeSpan.FromMilliseconds(300),
                TestTitle = "screen and expect drive the toy device over locate",
            }
        );
        attempt.Session.Complete();

        var errors = await attempt.CloseAsync().WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(["prepare", "init", "dispose", "finish"], toy.Lifecycle);
        var timeout = Assert.IsAssignableFrom<E2EException>(Assert.Single(errors));
        Assert.Equal("CLEANUP_TIMEOUT", timeout.Code);
    }

    [Fact]
    public async Task Provisions_an_engine_once_in_the_runner_as_a_setup_step_before_the_plan_narrating_through_notice_events()
    {
        var toy = new ToyDefinition();
        using var capture = new NoticeCapture();
        using var project = new ReportDirectory();

        var outcome = await Runner.RunAsync(
            new RunOptions
            {
                Cwd = project.Output,
                RawConfig = "{ \"targets\": [{ \"name\": \"toy-sim\", \"platform\": \"ios\" }] }",
                NoCache = true,
                Tests = new InMemoryTests(
                    "tests/screen.e2e",
                    [new InMemoryTest("screen and expect drive the toy device over locate", async session =>
                        {
                            await session.App.OpenAsync();
                            await session.Screen.GetByRole("button", "Increment").TapAsync();
                            await session.Screen.GetByRole("button", "Increment").TapAsync();
                            await Expect.That(session.Screen.GetByRole("status")).ToHaveTextAsync("2");
                        })]
                ),
                DeclaredEngines = new Dictionary<string, Engine<object>> { ["toy-sim"] = toy.Engine },
                Env = new Dictionary<string, string?> { ["CI"] = "" },
            }
        );

        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal(["prepare", "start", "open", "restart", "close", "dispose", "prepare.dispose"], toy.Lifecycle);
        var target = new PrepareNoticeSource("toy-sim");
        Assert.Equal(
            [
                new NoticeEvent("toy-sim", NoticeLevel.Info, target, "provisioning toy devices for toy-sim"),
                new NoticeEvent(
                    "toy-sim",
                    NoticeLevel.Warning,
                    target,
                    "engine toy-device provisioned 2 resources for a demand of 1. Using the first 1"
                ),
                new NoticeEvent(
                    "toy-sim",
                    NoticeLevel.Info,
                    new WorkerNoticeSource("toy-sim"),
                    "worker 0: booted sim-a"
                ),
            ],
            capture.Notices
        );
        var sequence = capture.Events.Select(each => each.Fact).ToList();
        Assert.True(
            sequence.FindIndex(fact => fact is NoticeEvent { Message: "worker 0: booted sim-a" })
                > sequence.FindIndex(fact => fact is CollectedEvent)
        );
        Assert.Equal("sim-a", toy.Booted);
        Assert.Equal(
            [
                typeof(RunStartedEvent),
                typeof(SetupEvent),
                typeof(NoticeEvent),
                typeof(PlanEvent),
                typeof(CollectedEvent),
                typeof(TestStartedEvent),
            ],
            sequence.Select(fact => fact.GetType()).Distinct().Take(6)
        );
        var setup = sequence.OfType<SetupEvent>().ToList();
        Assert.Equal(
            [
                (typeof(CollectSetupStep), SetupState.Started),
                (typeof(CollectSetupStep), SetupState.Finished),
                (typeof(PrepareSetupStep), SetupState.Started),
                (typeof(PrepareSetupStep), SetupState.Finished),
            ],
            setup.Select(step => (step.Step.GetType(), step.State))
        );
        var prepared = setup[3];
        Assert.Equal("toy-device", ((PrepareSetupStep)prepared.Step).Engine);
        Assert.True(prepared.DurationMs >= 40);
        var noticeAt = capture.Events.First(each => each.Fact is NoticeEvent).At;
        Assert.True(outcome.Report.Run.StartedAt >= noticeAt.AddMilliseconds(40));
    }

    [Fact]
    public async Task Streams_a_start_notice_from_a_worker_process_as_a_notice_naming_the_target()
    {
        var toy = new ToyEngine
        {
            PrepareLog = null,
            OnStart = Booted("watch live at https://example.test/sessions/abc"),
        };
        using var capture = new NoticeCapture();

        var outcome = await RunToyAsync(toy, "hosted", ["go"]);

        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal(
            [
                new NoticeEvent(
                    "hosted",
                    NoticeLevel.Info,
                    new WorkerNoticeSource("hosted"),
                    "worker 0: watch live at https://example.test/sessions/abc"
                ),
            ],
            capture.Notices
        );
    }

    [Fact]
    public async Task Says_once_per_target_that_a_run_wide_video_skips_an_engine_that_cannot_record_one_however_many_workers_open_on_it()
    {
        var toy = new ToyEngine
        {
            Name = "pool-fake",
            PrepareLog = null,
            OnStart = Booted("booted"),
        };
        using var capture = new NoticeCapture();

        var outcome = await RunToyAsync(toy, "pool", ["first", "second"], ", \"video\": \"on\"");

        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal(2, capture.Notices.Count(notice => notice.Message.Contains(": booted", StringComparison.Ordinal)));
        Assert.Equal(
            [
                new NoticeEvent(
                    "pool",
                    NoticeLevel.Info,
                    new WorkerNoticeSource("pool"),
                    "video records only on targets whose engine can record it; target \"pool\" (engine pool-fake) records no video"
                ),
            ],
            capture.Notices.Where(notice => notice.Message.Contains("video", StringComparison.Ordinal))
        );
    }

    private static Func<EngineStartOptions, CancellationToken, Task> Booted(string line) =>
        (options, _) =>
        {
            options.Log?.Invoke(line);
            return Task.CompletedTask;
        };

    private static async Task<RunOutcome> RunToyAsync(
        ToyEngine toy,
        string target,
        IReadOnlyList<string> titles,
        string config = ""
    )
    {
        using var project = new ReportDirectory();
        return await Runner.RunAsync(
            new RunOptions
            {
                Cwd = project.Output,
                RawConfig = "{ \"targets\": [{ \"name\": \"" + target + "\", \"platform\": \"ios\" }]" + config + " }",
                NoCache = true,
                Tests = new InMemoryTests(
                    "tests/screen.e2e",
                    [.. titles.Select(title => new InMemoryTest(title, _ => Task.CompletedTask))]
                ),
                Engine = toy,
                Env = new Dictionary<string, string?> { ["CI"] = "" },
            }
        );
    }

    [GeneratedRegex("status \"count\" text=\"(?<value>\\d+)\"")]
    private static partial Regex CounterReading();
}
