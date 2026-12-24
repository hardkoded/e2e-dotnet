// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.Reports;
using E2E.Tests.RunEvents;
using static E2E.Tests.Explore.ExploreHarness;
using Explorer = E2E.Explore;

namespace E2E.Tests.Explore;

/// <summary>Ported from the <c>explore from e2e/runner</c> describe of upstream's <c>explore.test.ts</c>.</summary>
public sealed class ExploreFromE2eRunnerTests
{
    [Fact]
    public async Task Partial_Delivers_the_notices_decided_before_the_run_through_onEvent_and_ignores_options_outside_its_type()
    {
        var plans = 0;
        var model = new ExploreModel(
            _ =>
                ++plans == 1
                    ? ExploreModel.Step("Counter", "Look at the counter")
                    : ExploreModel.Finish("Only polish items."),
            call =>
                call.Turn == 1
                    ? ExploreModel.ReportFinding(ExploreModel.CounterFinding(kind: "warning", severity: 1))
                    : ExploreModel.Done("passed", "Looked")
        );
        var root = TempRoot();
        var config = E2EConfig.Parse(
            "{ \"targets\": [{ \"name\": \"web\", \"platform\": \"web\", \"app\": { \"url\": \""
                + ExploreHarness.Url
                + "\" } }, { \"name\": \"other\", \"platform\": \"web\", \"app\": { \"url\": \""
                + ExploreHarness.Url
                + "\" } }] }",
            root
        );
        var events = new System.Collections.Concurrent.ConcurrentQueue<RunEventFact>();
        using var capture = new NoticeCapture();
        using var listening = E2E.RunEvents.Subscribe(
            new RunEventSubscriber("test", runEvent => events.Enqueue(runEvent.Fact))
        );
        // Upstream passes keys outside its option type; C# has none to pass.
        var outcome = await Explorer.ExploreAsync(
            Options(root, model.Model, null, goal: null, maxSteps: 1, config: config)
        );

        Assert.Equal(0, outcome.ExitCode);
        var notice = capture.Notices.First(each => each.Target == "run");
        Assert.Equal(
            new NoticeEvent(
                "run",
                NoticeLevel.Info,
                new RunNoticeSource(),
                "exploring target \"web\"; pass --target to explore another"
            ),
            notice
        );
        var all = events.ToList();
        var at = all.IndexOf(notice);
        Assert.Contains(all.Take(at), fact => fact is RunStartedEvent);
        using var report = JsonDocument.Parse(
            await File.ReadAllTextAsync(Assert.Single(Files(root), file => Path.GetFileName(file) == "report.json"))
        );
        Assert.Equal(
            ["web"],
            report
                .RootElement.GetProperty("run")
                .GetProperty("results")
                .EnumerateArray()
                .Select(result => result.GetProperty("targetId").GetString())
        );
    }
}
