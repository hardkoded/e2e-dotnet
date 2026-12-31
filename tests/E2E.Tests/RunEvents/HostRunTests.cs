// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;
using E2E.Reports;
using E2E.Tests.Reporters;
using E2E.Tests.ScreenTree;

namespace E2E.Tests.RunEvents;

/// <summary>.NET-only (upstream's runner owns the run's start, plan, and errors): what a run fixture tells the process's events.</summary>
[Collection(nameof(ConsoleCollection))]
public sealed class HostRunTests
{
    private static DiscoveredTest Found(
        string typeName,
        string title,
        string? skip = null,
        string @namespace = "App.Tests"
    ) => new($"{@namespace}.{typeName}.{title}", @namespace, typeName, title, [], skip);

    private static readonly E2EConfig Config = E2EConfig.Parse(
        """{ "targets": [{ "name": "web", "platform": "web", "app": { "url": "https://web.test" } }] }""",
        AppContext.BaseDirectory,
        _ => null
    );

    private static List<RunEventFact> Listen(out IDisposable listening)
    {
        var facts = new List<RunEventFact>();
        listening = E2E.RunEvents.Subscribe(new RunEventSubscriber("test", runEvent =>
            {
                lock (facts)
                {
                    facts.Add(runEvent.Fact);
                }
            }));
        return facts;
    }

    [Fact]
    public async Task Tells_what_a_session_writes_to_the_console_and_leaves_it_with_the_framework()
    {
        using var kit = new ReporterRunKit();
        var original = Console.Out;
        await using var written = new StringWriter();
        Console.SetOut(written);
        var printing = new PrintingReporter();
        try
        {
            using (HostRun.Begin([printing]))
            {
                // What a test framework's fixture does before it starts its session.
                Attempts.Reserve();
                await using var session = await kit.StartAsync("prints", offersGuests: true);
                Console.Write("from the test|");
                session.Complete();
            }

            Console.Write("after the run|");

            var said = Assert.Single(printing.Output, each => each.Text == "from the test|");
            Assert.Equal(E2E.Internal.Ids.TestId("E2E.Tests.Reporters.ReporterRun", ["prints"]), said.Pair?.TestId);
            Assert.DoesNotContain(printing.Output, each => each.Text == "after the run|");
            var shown = written.ToString();
            Assert.Contains("from the test|", shown, StringComparison.Ordinal);
            Assert.Contains("reporter saw output|", shown, StringComparison.Ordinal);
            Assert.EndsWith("after the run|", shown, StringComparison.Ordinal);
        }
        finally
        {
            Console.SetOut(original);
        }
    }

    // A reporter that prints while it is told of output: its own line must not come back to it.
    private sealed class PrintingReporter : Reporter
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<OutputEvent> _output = new();

        public override string Name => "printing";

        public IReadOnlyList<OutputEvent> Output => [.. _output];

        public override void OnEvent(RunEvent runEvent)
        {
            if (runEvent.Fact is OutputEvent said && said.Text == "from the test|")
            {
                _output.Enqueue(said);
                Console.Write("reporter saw output|");
            }
            else if (runEvent.Fact is OutputEvent other)
            {
                _output.Enqueue(other);
            }
        }
    }

    [Fact]
    public void Plans_the_tests_that_run_or_skip_and_reports_a_fixme_as_skip_though_its_reason_is_left_out()
    {
        var facts = Listen(out var listening);
        using (listening)
        {
            HostRun.Planned(
                "web",
                [
                    Found("CartTests", "Adds_an_item"),
                    Found("CartTests", "Removes_an_item"),
                    Found("CartTests", "Is_left_out"),
                    Found("CartTests", "Is_fixme") with
                    {
                        SkipReason = "fixme: not yet",
                        Fixme = true,
                    },
                    Found("LoginTests", "Is_ignored", skip: "not yet"),
                    Found("LoginTests", "Signs_in"),
                    Found("Outer+Inner", "Nests", @namespace: "App.Tests"),
                ],
                new Dictionary<string, string>
                {
                    ["App.Tests.CartTests.Is_left_out"] = "did not change",
                    ["App.Tests.CartTests.Is_fixme"] = "fixme: not yet",
                },
                AppContext.BaseDirectory
            );
        }

        Assert.Equal(2, facts.Count);
        var plan = Assert.IsType<PlanEvent>(facts[0]);
        var collected = Assert.IsType<CollectedEvent>(facts[1]);
        Assert.Equal(plan.Files, collected.Files);
        Assert.Equal(
            [
                Disposition.Run,
                Disposition.Run,
                Disposition.Filtered,
                Disposition.Skip,
                Disposition.Skip,
                Disposition.Run,
                Disposition.Run,
            ],
            collected.Tests.Select(test => test.Disposition)
        );
        Assert.Equal(
            ["did not change", "fixme: not yet", "not yet"],
            collected.Tests.Where(test => test.Disposition != Disposition.Run).Select(test => test.Reason)
        );
        Assert.Equal("App.Tests.CartTests::Adds_an_item", collected.Tests[0].TestId);
        Assert.Equal((7, 7), (plan.Total, collected.Total));
        Assert.Equal(
            [
                ("App.Tests.CartTests", "web", 3),
                ("App.Tests.LoginTests", "web", 2),
                ("App.Tests.Outer+Inner", "web", 1),
            ],
            plan.Files
        );
    }

    [Fact]
    public async Task Reports_a_fixme_test_a_filter_left_out_as_filtered_and_leaves_it_out_of_the_plan()
    {
        DiscoveredTest[] discovered =
        [
            Found("CartTests", "Only_one") with
            {
                OnlyMarkers = ["App.Tests.CartTests.Only_one"],
            },
            Found("CartTests", "Is_fixme") with
            {
                SkipReason = "fixme: not yet",
                Fixme = true,
            },
            Found("LoginTests", "Is_ignored", skip: "not yet"),
        ];
        var selection = await HostTestFilters.ExcludeAsync(
            Config,
            [],
            null,
            discovered,
            _ => { },
            CancellationToken.None
        );
        Assert.Equal("not focused by .only", selection.Excluded["App.Tests.CartTests.Is_fixme"]);

        var facts = Listen(out var listening);
        using (listening)
        {
            HostRun.Planned("web", discovered, selection.Excluded, AppContext.BaseDirectory, selection);
        }

        var plan = Assert.IsType<PlanEvent>(facts[0]);
        var collected = Assert.IsType<CollectedEvent>(facts[1]);
        Assert.Equal(
            [Disposition.Run, Disposition.Filtered, Disposition.Filtered],
            collected.Tests.Select(test => test.Disposition)
        );
        Assert.Equal(3, plan.Total);
        Assert.Equal([("App.Tests.CartTests", "web", 1)], plan.Files);
    }

    [Fact]
    public void Plans_a_repeated_test_once_in_collected_and_counts_each_run_in_the_plan()
    {
        var facts = Listen(out var listening);
        using (listening)
        {
            HostRun.Planned(
                "web",
                [Found("CartTests", "Adds_an_item") with { Repeat = 2 }, Found("CartTests", "Removes_an_item")],
                new Dictionary<string, string>(),
                AppContext.BaseDirectory
            );
        }

        var plan = Assert.IsType<PlanEvent>(facts[0]);
        var collected = Assert.IsType<CollectedEvent>(facts[1]);
        Assert.Equal(3, plan.Total);
        Assert.Equal([("App.Tests.CartTests", "web", 3)], plan.Files);
        Assert.Equal(2, collected.RepeatEach);
        Assert.Equal(plan.Files, collected.Files);
        Assert.Equal(2, collected.Tests.Count);
        Assert.Equal("App.Tests.CartTests::Adds_an_item", collected.Tests[0].TestId);
    }

    [Fact]
    public void Warns_once_that_a_retry_only_mode_records_nothing_for_the_tests_the_framework_does_not_retry()
    {
        var config = E2EConfig.Parse(
            """{ "trace": "on-first-retry", "retries": 2 }""",
            Directory.GetCurrentDirectory()
        );
        var facts = Listen(out var listening);
        using (listening)
        {
            HostRun.RunNotices(
                config,
                [
                    Found("CartTests", "Adds_an_item"),
                    Found("CartTests", "Is_retried") with
                    {
                        Retries = 1,
                    },
                    Found("CartTests", "Is_ignored", skip: "not yet"),
                    Found("CartTests", "Is_left_out"),
                ],
                new Dictionary<string, string> { ["App.Tests.CartTests.Is_left_out"] = "did not change" }
            );
        }

        var notice = Assert.IsType<NoticeEvent>(Assert.Single(facts));
        Assert.Equal(NoticeLevel.Warning, notice.Level);
        Assert.Equal(
            "trace: 'on-first-retry' records retries only, and 1 test runs with retries: 0, so no traces will be recorded for it; retry with your test framework, or trace: 'on'",
            notice.Message
        );
    }

    [Fact]
    public void Still_warns_for_an_unplaced_test_left_out_on_the_default_target_alone()
    {
        var config = E2EConfig.Parse(
            """
            {
              "trace": "on-first-retry",
              "targets": [
                { "name": "web", "platform": "web", "app": { "url": "https://web.test" } },
                { "name": "other", "platform": "web", "app": { "url": "https://other.test" } }
              ]
            }
            """,
            Directory.GetCurrentDirectory(),
            _ => null
        );
        var test = Found("CartTests", "Adds_an_item");
        var facts = Listen(out var listening);
        using (listening)
        {
            HostRun.RunNotices(
                config,
                [test],
                new Dictionary<string, string> { [HostTestFilters.LeftOutKey(test.Key, "web")] = "passed last run" }
            );
        }

        var notice = Assert.IsType<NoticeEvent>(Assert.Single(facts));
        Assert.Contains("1 test runs with retries: 0", notice.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Tells_the_step_that_finds_the_tests_with_how_long_it_took()
    {
        var facts = Listen(out var listening);
        using (listening)
        {
            Assert.Equal(7, HostRun.Collect(() => 7));
        }

        Assert.Equal(2, facts.Count);
        Assert.Equal(new SetupEvent(new CollectSetupStep(), SetupState.Started), facts[0]);
        var finished = Assert.IsType<SetupEvent>(facts[1]);
        Assert.Equal(
            (new CollectSetupStep(), SetupState.Finished, null),
            (finished.Step, finished.State, finished.Outcome)
        );
    }

    [Fact]
    public async Task Tells_the_run_start_with_its_targets_and_where_its_artifacts_go()
    {
        var facts = Listen(out var listening);
        var root = Directory.CreateTempSubdirectory("e2e-host-run-").FullName;
        try
        {
            using (listening)
            {
                await HostRun.StartedAsync(E2EConfig.Default(root));
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }

        var started = Assert.IsType<RunStartedEvent>(Assert.Single(facts));
        Assert.Equal((AttemptReport.RunId, root), (started.RunId, started.ProjectRoot));
        Assert.Equal(Path.Combine(root, ".e2e", "results"), started.ArtifactsRoot);
        Assert.NotEmpty(started.Targets);
        Assert.Null(started.Agents);
    }

    [Fact]
    public async Task Describes_the_runner_machine_checkout_and_CI_run_on_run_started_as_the_report_does()
    {
        var facts = Listen(out var listening);
        var root = Directory.CreateTempSubdirectory("e2e-host-run-").FullName;
        try
        {
            using (listening)
            {
                await HostRun.StartedAsync(E2EConfig.Default(root));
            }

            var started = Assert.IsType<RunStartedEvent>(Assert.Single(facts));
            var document = BuildReport.Build(
                new BuildReportOptions
                {
                    RunId = started.RunId,
                    ProjectRoot = root,
                    StartedAt = DateTimeOffset.UtcNow,
                    Status = E2E.ReportRunStatus.Passed,
                    ExitCode = 0,
                    Results = [],
                    Git = await ReportFile.DetectGitSafeAsync(root),
                    Ci = await CiDetection.DetectAsync(Environment.GetEnvironmentVariable),
                }
            );
            Assert.Equal(("e2e", document.Run.RunnerVersion), (started.Runner.Name, started.Runner.Version));
            Assert.Equal(
                new MachineInfo(
                    document.Run.Environment!.Os,
                    document.Run.Environment.Arch,
                    document.Run.Environment.Runtime
                ),
                started.Environment
            );
            Assert.Equal(document.Run.Git, started.Git);
            Assert.Equal(document.Run.Ci, started.Ci);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Tells_a_failure_that_stopped_the_run_as_a_run_error_without_hiding_it()
    {
        var facts = Listen(out var listening);
        var root = Directory.CreateTempSubdirectory("e2e-host-run-").FullName;
        try
        {
            using (listening)
            {
                HostRun.Failed(
                    E2EConfig.Default(root),
                    new ConfigurationException("INVALID_CONFIG", "the filter is wrong")
                );
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }

        var error = Assert.IsType<RunErrorEvent>(Assert.Single(facts)).Error;
        Assert.Equal(
            ("INVALID_CONFIG", "the filter is wrong", ErrorCategory.Configuration),
            (error.Code, error.Message, error.Category)
        );
    }
}
