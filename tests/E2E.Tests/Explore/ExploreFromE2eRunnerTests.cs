// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.Reports;
using E2E.Tests.Agent;
using static E2E.Tests.Explore.ExploreHarness;
using Explorer = E2E.Explore;

namespace E2E.Tests.Explore;

/// <summary>Ported from the <c>explore from e2e/runner</c> describe of upstream's <c>explore.test.ts</c>.</summary>
[Collection(ExploreCollection.Name)]
public sealed class ExploreFromE2eRunnerTests
{
    private static ExploreModel WarningModel()
    {
        var plans = 0;
        return new ExploreModel(
            _ =>
                ++plans == 1
                    ? ExploreModel.Step("Counter", "Look at the counter")
                    : ExploreModel.Finish("Only polish items."),
            call =>
                call.Turn == 1
                    ? ExploreModel.ReportFinding(ExploreModel.CounterFinding(kind: "warning", severity: 1))
                    : ExploreModel.Done("passed", "Looked")
        );
    }

    private static string ReportFileOf(string root) => Path.Combine(root, ".e2e", "report.json");

    private static async Task<JsonNode> ReadReportAsync(string root) =>
        JsonNode.Parse(await File.ReadAllTextAsync(ReportFileOf(root)))!;

    [Fact]
    public async Task Explores_from_a_runtime_config_streams_its_progress_and_returns_the_report_and_record_without_live_handles()
    {
        var model = new ExploreModel(
            instruction =>
                instruction.Contains("(none yet", StringComparison.Ordinal)
                    ? ExploreModel.Step("Counter", "Look at the counter")
                    : ExploreModel.Finish("One defect on the home page."),
            call =>
                call.Turn == 1
                    ? ExploreModel.ReportFinding(ExploreModel.CounterFinding())
                    : ExploreModel.Done("passed", "Looked")
        );
        var root = TempRoot();
        var events = new ConcurrentQueue<RunEvent>();

        var outcome = await Explorer.ExploreAsync(Options(root, model.Model, null, onEvent: events.Enqueue));

        Assert.Equal(1, outcome.ExitCode);
        Assert.Equal(RunStatus.Failed, outcome.Status);
        Assert.Equal("Explore the home page and find bugs", outcome.Explore.Goal);
        Assert.Equal(ReportExploreEnded.Finished, outcome.Explore.Ended);
        Assert.Equal("One defect on the home page.", outcome.Explore.Summary);
        Assert.Equal(
            ["Counter starts at 0 with no label of what it counts"],
            outcome.Explore.Findings.Select(finding => finding.Title)
        );
        Assert.NotNull(outcome.Report);
        Assert.Equivalent(outcome.Explore, outcome.Report.Run.Explore, strict: true);
        var phases = events.Select(runEvent => runEvent.Fact).OfType<ExploreEvent>().Select(fact => fact.Progress);
        Assert.Contains(phases, progress => progress is ExploreProgress.Started);
        Assert.Contains(phases, progress => progress is ExploreProgress.StepStarted);
        Assert.Contains(phases, progress => progress is ExploreProgress.FindingReported);
        Assert.Contains(phases, progress => progress is ExploreProgress.StepFinished);
        Assert.Contains(phases, progress => progress is ExploreProgress.Finished);
        var last = Assert.IsType<RunFinishedEvent>(events.Last().Fact);
        Assert.Equal(1, last.ExitCode);
        Assert.Equal(ReportRunStatus.Failed, last.Status);
        Assert.Equal(ReportFileOf(root), outcome.ReportPath);
        var document = await ReadReportAsync(root);
        Assert.Equivalent(ReportSerializer.Read(document.AsObject()), outcome.Report, strict: true);
        Assert.Null(typeof(ExploreOutcome).GetProperty("Config"));
        Assert.Null(typeof(ExploreOutcome).GetProperty("Results"));
        ReportSchema.AssertValidReport(document);
    }

    // Upstream's call resolves with the interrupted outcome; the port's throws, as a cancelled .NET call does, so the report is read from its file.
    [Fact]
    public async Task Partial_Interrupts_through_its_signal_finishes_cleanup_without_exiting_the_caller_and_permits_the_next_exploration()
    {
        var model = new ExploreModel(
            _ => ExploreModel.Step("Counter", "Look at the counter"),
            _ => ModelResponses.Call("observe", new { })
        );
        var root = TempRoot();
        using var controller = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Explorer.ExploreAsync(Options(root, model.Model, null, onEvent: runEvent =>
                {
                    if (runEvent.Fact is ExploreEvent { Progress: ExploreProgress.StepStarted })
                    {
                        controller.Cancel();
                    }
                }), controller.Token)
        );

        var document = await ReadReportAsync(root);
        var report = ReportSerializer.Read(document.AsObject());
        Assert.Equal(130, report.Run.ExitCode);
        Assert.Equal(ReportRunStatus.Interrupted, report.Run.Status);
        Assert.Empty(report.Run.Explore!.Findings);
        Assert.Equal("complete", (string?)document["run"]!["results"]![0]!["attempts"]![0]!["cleanup"]);
        ReportSchema.AssertValidReport(document);
        var next = await Explorer.ExploreAsync(
            Options(TempRoot(), WarningModel().Model, null, goal: null, maxSteps: 1)
        );
        Assert.Equal(0, next.ExitCode);
        Assert.Equal(RunStatus.Passed, next.Status);
    }

    // Upstream's overlapping call is a public run; the port has none, so it is a second exploration.
    [Fact]
    public async Task Partial_Rejects_options_out_of_range_before_anything_starts_and_shares_the_public_run_reservation()
    {
        var range = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Explorer.ExploreAsync(Options(TempRoot(), WarningModel().Model, null, maxSteps: 0))
        );
        Assert.Equal("INVALID_CONFIG", range.Code);
        var unknown = await Assert.ThrowsAsync<ConfigurationException>(() =>
            Explorer.ExploreAsync(Options(TempRoot(), WarningModel().Model, null, target: "missing"))
        );
        Assert.Equal("UNKNOWN_TARGET", unknown.Code);

        Task<ExploreOutcome>? overlap = null;
        var outcome = await Explorer.ExploreAsync(
            Options(TempRoot(), WarningModel().Model, null, maxSteps: 1, onEvent: runEvent =>
            {
                if (runEvent.Fact is RunStartedEvent)
                {
                    overlap = Explorer.ExploreAsync(Options(TempRoot(), WarningModel().Model, null));
                }
            })
        );
        Assert.Equal(0, outcome.ExitCode);
        var busy = await Assert.ThrowsAsync<ConfigurationException>(() => overlap!);
        Assert.Equal("RUNNER_BUSY", busy.Code);
        Assert.Equal("a public run is already in progress; await it before starting another", busy.Message);
    }

    [Fact]
    public async Task Delivers_the_notices_decided_before_the_run_through_onEvent_and_ignores_options_outside_its_type()
    {
        var model = WarningModel();
        var root = TempRoot();
        var config = E2EConfig.Parse(
            "{ \"targets\": [{ \"name\": \"web\", \"platform\": \"web\", \"app\": { \"url\": \""
                + ExploreHarness.Url
                + "\" } }, { \"name\": \"other\", \"platform\": \"web\", \"app\": { \"url\": \""
                + ExploreHarness.Url
                + "\" } }] }",
            root
        );
        var events = new ConcurrentQueue<RunEvent>();
        // Upstream passes keys outside its option type; C# has none to pass.
        var outcome = await Explorer.ExploreAsync(
            Options(root, model.Model, null, goal: null, maxSteps: 1, config: config, onEvent: events.Enqueue)
        );

        Assert.Equal(0, outcome.ExitCode);
        var all = events.Select(runEvent => runEvent.Fact).ToList();
        var notice = Assert.Single(all.OfType<NoticeEvent>(), each => each.Target == "run");
        Assert.Equal(
            new NoticeEvent(
                "run",
                NoticeLevel.Info,
                new RunNoticeSource(),
                "exploring target \"web\"; pass --target to explore another"
            ),
            notice
        );
        var at = all.IndexOf(notice);
        Assert.Contains(all.Take(at), fact => fact is RunStartedEvent);
        Assert.Equal(ReportFileOf(root), outcome.ReportPath);
        Assert.Equal(["web"], outcome.Report!.Run.Results.Select(result => result.TargetId));
    }
}
