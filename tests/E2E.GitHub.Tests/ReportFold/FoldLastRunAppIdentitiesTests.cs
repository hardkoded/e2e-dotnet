// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Reports;
using static E2E.GitHub.Tests.Fixtures;
using Folding = E2E.GitHub.Merge;

namespace E2E.GitHub.Tests.ReportFold;

/// <summary>Upstream's <c>describe('foldLastRun app identities')</c> (<c>packages/e2e/tests/unit/report-fold.test.ts</c>).</summary>
public sealed class FoldLastRunAppIdentitiesTests
{
    private const string App = "https://shop.test/";
    private const string Preview = "https://preview.shop.test/";

    private static ReportTarget Target(string appIdentity, string id = "web", int index = 0) =>
        new()
        {
            Id = id,
            Index = index,
            Platform = "web",
            AppIdentity = appIdentity,
        };

    private static Report Document(
        ReportRunStatus status,
        IReadOnlyList<ReportTarget> targets,
        IReadOnlyList<ReportResult> results,
        ReportCarried? carried = null
    )
    {
        var report = ReportOf(status, results, carried: carried);
        return report with { Run = report.Run with { Targets = targets } };
    }

    private static Report Run(ResultStatus status, string appIdentity) =>
        Document(
            status == ResultStatus.Passed ? ReportRunStatus.Passed : ReportRunStatus.Failed,
            [Target(appIdentity)],
            [
                Result(
                    "checkout",
                    status,
                    attempts: [Attempt(status == ResultStatus.Passed ? AttemptStatus.Passed : AttemptStatus.Failed)]
                ),
            ]
        );

    private static ReportResult Row(string id, string target, ResultStatus status) =>
        Result(
            id,
            status,
            target: target,
            attempts:
            [
                Attempt(status == ResultStatus.Passed ? AttemptStatus.Passed : AttemptStatus.Failed) with
                {
                    Id = $"{id}-{status}",
                },
            ]
        );

    private static ReportResult LeftOut(string id, string target) =>
        Result(
            id,
            ResultStatus.Skipped,
            target: target,
            selected: false,
            skip: new SkipInfo { Cause = SkipCause.Filtered, Reason = "not selected" }
        );

    [Fact]
    public void Folds_a_rerun_of_the_same_app()
    {
        var folded = Folding.FoldLastRun(Run(ResultStatus.Passed, App), Run(ResultStatus.Failed, App));
        Assert.Equal([ResultStatus.Flaky], folded.Run.Results.Select(result => result.Status));
    }

    [Fact]
    public void Keeps_the_history_and_app_of_a_target_the_rerun_left_out_until_a_rerun_runs_its_new_app()
    {
        var first = Document(
            ReportRunStatus.Failed,
            [Target(App), Target(App, "admin", 1)],
            [Row("web", "web", ResultStatus.Failed), Row("admin", "admin", ResultStatus.Failed)]
        );
        IReadOnlyList<ReportTarget> targets = [Target(App), Target(Preview, "admin", 1)];
        var second = Folding.FoldLastRun(
            Document(
                ReportRunStatus.Passed,
                targets,
                [Row("web", "web", ResultStatus.Passed), LeftOut("admin", "admin")],
                new ReportCarried
                {
                    Results = [Row("admin", "admin", ResultStatus.Failed)],
                    SerialGroups = [],
                    Errors = [],
                }
            ),
            first
        );
        Assert.Equal(
            [("web", ResultStatus.Flaky), ("admin", ResultStatus.Failed)],
            second.Run.Results.Select(result => (result.TargetId, result.Status))
        );
        Assert.Equal([App, App], second.Run.Targets.Select(target => target.AppIdentity));

        var third = Document(
            ReportRunStatus.Passed,
            targets,
            [LeftOut("web", "web"), Row("admin", "admin", ResultStatus.Passed)]
        );
        Assert.Same(third.Run.Results, Folding.FoldLastRun(third, second).Run.Results);
    }

    [Fact]
    public void Leaves_a_rerun_against_another_app_unfolded()
    {
        var rerun = Run(ResultStatus.Passed, Preview);
        Assert.Equal(rerun, Folding.FoldLastRun(rerun, Run(ResultStatus.Failed, App)));
    }

    [Fact]
    public void Never_folds_the_failures_another_app_left_into_a_later_rerun_of_the_new_app()
    {
        var first = Document(
            ReportRunStatus.Failed,
            [Target(App)],
            [Row("x", "web", ResultStatus.Failed), Row("y", "web", ResultStatus.Failed)]
        );
        var second = Folding.FoldLastRun(
            Document(
                ReportRunStatus.Passed,
                [Target(Preview)],
                [Row("x", "web", ResultStatus.Passed)],
                new ReportCarried
                {
                    Results = [Row("y", "web", ResultStatus.Failed)],
                    SerialGroups = [],
                    Errors = [],
                }
            ),
            first
        );
        var third = Folding.FoldLastRun(
            Document(ReportRunStatus.Passed, [Target(Preview)], [Row("y", "web", ResultStatus.Passed)]),
            second
        );
        var y = third.Run.Results.Single(result => result.TitlePath[0] == "y");
        Assert.Null(second.Run.Carried);
        Assert.Equal(ResultStatus.Passed, y.Status);
        Assert.Equal(["y-Passed"], y.Attempts.Select(attempt => attempt.Id));
    }
}
