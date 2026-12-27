// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using System.Text.Json;
using E2E.Engine;
using E2E.Reports;
using E2E.Tests.AgentAct;
using E2E.Tests.ScreenTree;
using static E2E.Tests.AgentAct.ExecutorKit;

namespace E2E.Tests.RunEvents;

/// <summary>
/// Upstream's <c>describe('run events')</c>, over the port's in-memory run and a document page with upstream's counter.
/// </summary>
[Collection(nameof(ConsoleCollection))]
public sealed class RunEventsTests(RunEventsTests.Lifecycle lifecycle) : IClassFixture<RunEventsTests.Lifecycle>
{
    private const string SuiteFile = RunProject.SuiteFile;

    private IReadOnlyList<RunEvent> Events => lifecycle.Events;

    private RunOutcome Outcome => lifecycle.Outcome;

    [Fact]
    public void Passes_and_emits_the_full_lifecycle_in_order()
    {
        Assert.Equal(0, Outcome.ExitCode);
        var types = Events.Select(each => each.Fact.GetType()).ToList();
        Assert.Equal(typeof(RunStartedEvent), types[0]);
        var planIndex = types.IndexOf(typeof(PlanEvent));
        Assert.True(planIndex > 0);
        Assert.Equal(typeof(CollectedEvent), types[planIndex + 1]);
        var plan = (PlanEvent)Events[planIndex].Fact;
        var collected = (CollectedEvent)Events[planIndex + 1].Fact;
        Assert.Equal(collected.Total, plan.Total);
        Assert.Equal(collected.Files, plan.Files);
        var beforePlan = types[1..planIndex];
        Assert.DoesNotContain(beforePlan, type => type != typeof(SetupEvent) && type != typeof(NoticeEvent));
        Assert.Contains(typeof(SetupEvent), beforePlan);
        Assert.Equal(typeof(RunFinishedEvent), types[^1]);
        Assert.True(types.IndexOf(typeof(TestStartedEvent)) < types.IndexOf(typeof(StepProgressEvent)));
        Assert.True(types.IndexOf(typeof(StepProgressEvent)) < types.IndexOf(typeof(TestFinishedEvent)));
    }

    [Fact]
    public void Lists_every_test_before_the_first_one_starts_and_names_the_line_each_step_was_called_from()
    {
        var collected = Events.Select(each => each.Fact).OfType<CollectedEvent>().First();
        Assert.Equal((1, 1), (collected.Total, collected.RepeatEach));
        Assert.Equal([(SuiteFile, "web", 1)], collected.Files);
        var test = Assert.Single(collected.Tests);
        Assert.Equal(Outcome.Report.Run.Results[0].TestId, test.TestId);
        Assert.Equal(
            ("default", SuiteFile, TestKind.Test, "increments once", Disposition.Run),
            (test.Agent, test.File, test.Kind, test.Title, test.Disposition)
        );
        Assert.Equal(["increments once"], test.TitlePath);
        Assert.Empty(test.Tags);
        var declared = Outcome.Report.Run.Results[0].Source;
        Assert.Equal("RunEvents/RunEventsTests.cs", declared.File);
        Assert.Equal(
            (declared.File, declared.Line, declared.Column),
            (test.Source!.File, test.Source.Line, test.Source.Column)
        );
        Assert.True(
            Events.First(each => each.Fact is CollectedEvent).Seq
                < Events.First(each => each.Fact is TestStartedEvent).Seq
        );
        var started = Events
            .Select(each => each.Fact)
            .OfType<StepProgressEvent>()
            .Select(each => each.Progress)
            .Where(progress => progress.Phase == Reports.StepProgressPhase.Start)
            .ToList();
        var recorded = Outcome.Report.Run.Results[0].Attempts[0].Steps;
        Assert.Equal(
            recorded.Select(step => (step.Source.File, step.Source.Line, step.Source.Column)),
            started.Select(progress => (progress.Source!.File, progress.Source.Line, progress.Source.Column))
        );
        Assert.All(started, progress => Assert.Equal("RunEvents/RunEventsTests.cs", progress.Source!.File));
        Assert.Equal(3, started.Count);
    }

    [Fact]
    public async Task Lists_a_repeated_test_once_with_how_many_times_it_runs()
    {
        var output = Path.Combine(lifecycle.Root, "bin", "run-events", Guid.NewGuid().ToString("n"));
        try
        {
            using var capture = new NoticeCapture();
            var again = await RunProject.RunExistingAsync(
                new FixtureProject(lifecycle.Root),
                new RunProjectOptions
                {
                    Output = output,
                    Tests = Lifecycle.Suite(),
                    EngineDefinition = DocumentEngine.Create(CounterPage.World()),
                    Config = """{ "cache": { "mode": "off" } }""",
                    Agents = new Dictionary<string, AgentOptions>
                    {
                        ["default"] = new AgentOptions { Executor = Lifecycle.OneTapExecutor() },
                    },
                    RepeatEach = 2,
                }
            );
            Assert.Equal(0, again.ExitCode);
            var facts = capture.Events.Select(each => each.Fact).ToList();
            var collected = Assert.Single(facts.OfType<CollectedEvent>());
            Assert.Equal((2, 2), (collected.Total, collected.RepeatEach));
            Assert.Equal([(SuiteFile, "web", 2)], collected.Files);
            Assert.Single(collected.Tests);
            Assert.Equal(2, facts.OfType<TestStartedEvent>().Count());
        }
        finally
        {
            if (Directory.Exists(output))
            {
                Directory.Delete(output, recursive: true);
            }
        }
    }

    [Fact]
    public void Starts_the_run_clock_with_the_collected_tests()
    {
        DateTimeOffset At<T>() => Events.First(each => each.Fact is T).At;
        var startedAt = Outcome.Report.Run.StartedAt;
        // The report keeps milliseconds, as upstream's timestamps do.
        static long Millis(DateTimeOffset at) => at.ToUnixTimeMilliseconds();
        Assert.True(Millis(startedAt) >= Millis(At<RunStartedEvent>()));
        Assert.True(Millis(startedAt) <= Millis(At<CollectedEvent>()));
    }

    [Fact]
    public void Describes_the_runner_machine_and_checkout_on_run_started_as_the_report_does()
    {
        var started = Assert.IsType<RunStartedEvent>(Events[0].Fact);
        var run = Outcome.Report.Run;
        Assert.Equal((run.Runner.Name, run.Runner.Version), (started.Runner.Name, started.Runner.Version));
        Assert.Equal(
            (run.Environment.Os, run.Environment.Arch, run.Environment.Runtime),
            (started.Environment.Os, started.Environment.Arch, started.Environment.Runtime)
        );
        Assert.Equal(JsonSerializer.Serialize(run.Git), JsonSerializer.Serialize(started.Git));
        Assert.Equal(JsonSerializer.Serialize(run.Ci), JsonSerializer.Serialize(started.Ci));
    }

    [Fact]
    public void Stamps_a_strictly_increasing_seq()
    {
        var seqs = Events.Select(each => each.Seq).ToList();
        Assert.Equal(seqs.Order(), seqs);
        Assert.Equal(seqs.Count, seqs.Distinct().Count());
    }

    [Fact]
    public void Emits_only_JSON_serializable_payloads()
    {
        foreach (var each in Events)
        {
            var json = JsonSerializer.Serialize(each);
            var read = JsonSerializer.Deserialize<RunEvent>(json)!;
            Assert.Equal(each.Fact.GetType(), read.Fact.GetType());
            Assert.Equal(json, JsonSerializer.Serialize(read));
            Assert.DoesNotContain("{}", json, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Carries_redacted_prose_detail_on_engine_action_events()
    {
        var engineEvents = Events
            .Select(each => each.Fact)
            .OfType<StepProgressEvent>()
            .Select(each => each.Progress)
            .Where(progress => progress.Phase == Reports.StepProgressPhase.Event)
            .Select(progress => progress.Event!)
            .Where(stepEvent => stepEvent.Kind == Reports.StepEventKind.Engine)
            .ToList();
        Assert.NotEmpty(engineEvents);
        Assert.Equal("tap button \"Increment\"", engineEvents[0].Detail);
    }

    [Fact]
    public void Streams_step_phases_for_the_agent_step()
    {
        var phases = Events
            .Select(each => each.Fact)
            .OfType<StepProgressEvent>()
            .Where(each => each.Progress.Api == "agent.act")
            .Select(each => each.Progress.Phase)
            .ToList();
        Assert.Equal(Reports.StepProgressPhase.Start, phases[0]);
        Assert.Equal(Reports.StepProgressPhase.End, phases[^1]);
    }

    [Fact]
    public void Flattens_the_test_finished_target_to_its_stable_identity()
    {
        var finished = Events.Select(each => each.Fact).OfType<TestFinishedEvent>().First();
        // The platform is the engine's: the document page's, where upstream's web engine says web.
        Assert.Equal(("web", "document"), finished.Result.Target);
        Assert.Equal(Reports.ResultStatus.Passed, finished.Result.Status);
    }

    [Fact]
    public void Mirrors_run_finished_onto_the_outcome()
    {
        var finished = Assert.IsType<RunFinishedEvent>(Events[^1].Fact);
        Assert.Equal(Outcome.Report.Run.Status, finished.Status);
        Assert.Equal(Outcome.ExitCode, finished.ExitCode);
        Assert.NotNull(Outcome.ReportPath);
        Assert.Equal(Outcome.ReportPath, finished.ReportPath);
    }

    /// <summary>Upstream's <c>beforeAll</c>: one run of the suite, whose events every test reads.</summary>
    public sealed class Lifecycle : IAsyncLifetime
    {
        private FixtureProject? _output;

        public string Root { get; private set; } = "";

        public IReadOnlyList<RunEvent> Events { get; private set; } = [];

        internal RunOutcome Outcome { get; private set; } = null!;

        public async Task InitializeAsync()
        {
            // The project root is this test project, so the steps' call sites are in it; the run writes under bin.
            Root = Path.GetDirectoryName(SourceDirectory())!;
            _output = new FixtureProject(Path.Combine(Root, "bin", "run-events", Guid.NewGuid().ToString("n")));
            using var capture = new NoticeCapture();
            Outcome = await RunProject.RunExistingAsync(
                new FixtureProject(Root),
                new RunProjectOptions
                {
                    Output = _output.Dir,
                    Tests = Suite(),
                    EngineDefinition = DocumentEngine.Create(CounterPage.World()),
                    Config = """{ "cache": { "mode": "off" } }""",
                    Agents = new Dictionary<string, AgentOptions>
                    {
                        ["default"] = new AgentOptions { Executor = OneTapExecutor() },
                    },
                }
            );
            Events = capture.Events;
        }

        internal static IReadOnlyList<InMemoryTest> Suite() => [new InMemoryTest("increments once", async session =>
                {
                    await session.App.OpenAsync();
                    await session.Agent.ActAsync("increment the counter");
                    await Expect.That(session.Screen.GetByRole("status")).ToHaveTextAsync("1");
                })];

        public Task DisposeAsync()
        {
            _output?.Cleanup();
            return Task.CompletedTask;
        }

        private static string SourceDirectory([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;

        internal static TestExecutor OneTapExecutor() => new("one-tap-executor", async (context, _) =>
            {
                var observation = await context.ObserveAsync();
                await context.Actions.TapAsync(TargetFor(observation.Text, "button \"Increment\""));
                return Passed("tapped increment once");
            });
    }
}
