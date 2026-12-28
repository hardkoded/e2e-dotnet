// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Reports;
using E2E.Tests.RunEvents;
using static E2E.Tests.Explore.ExploreHarness;
using Explorer = E2E.Explore;

namespace E2E.Tests.Explore;

/// <summary>
/// .NET-only: what <c>--trace</c>, <c>--video</c>, and <c>--ai-trace</c> of <c>e2e explore</c> do to the files an exploration leaves.
/// Upstream reads them from the run's report and artifacts; the port has neither, so these read the files. Upstream's only
/// <c>it</c> for the flags, the retry-mode notice, is in <see cref="E2eExploreTests"/>.
/// </summary>
[Collection(ExploreCollection.Name)]
public sealed class ExploreRecordingTests
{
    private static ExploreModel Finishing() =>
        new(_ => ExploreModel.Finish("Looked."), _ => ExploreModel.Done("passed", "unused"));

    private static IEnumerable<string> Pages(string root) =>
        Files(root).Where(file => Path.GetFileName(file) == "trace.md");

    [Fact]
    public async Task Writes_no_trace_page_of_a_passing_exploration_by_default()
    {
        var root = TempRoot();
        await Explorer.ExploreAsync(Options(root, Finishing().Model, []));

        Assert.Empty(Pages(root));
    }

    [Fact]
    public async Task Writes_a_trace_page_of_a_passing_exploration_with_trace_on()
    {
        var root = TempRoot();
        await Explorer.ExploreAsync(Options(root, Finishing().Model, [], trace: RecordingMode.On));

        Assert.Single(Pages(root));
    }

    [Fact]
    public async Task Leaves_no_trace_page_for_a_verdict_its_findings_already_tell()
    {
        var plans = 0;
        var model = new ExploreModel(
            _ =>
                ++plans == 1 ? ExploreModel.Step("Counter", "Look at the counter") : ExploreModel.Finish("One defect."),
            call =>
                call.Turn == 1
                    ? ExploreModel.ReportFinding(ExploreModel.CounterFinding())
                    : ExploreModel.Done("passed", "Looked")
        );
        var root = TempRoot();

        // A page an earlier run left for the same goal is removed, not left as evidence of this one.
        var earlier = Path.Combine(
            root,
            ".e2e",
            "results",
            AttemptReport.ResultSegmentOf(E2E.Explore.ExploreFile, "Explore the home page and find bugs", "web")
        );
        Directory.CreateDirectory(earlier);
        await File.WriteAllTextAsync(Path.Combine(earlier, "trace.md"), "stale");
        var outcome = await Explorer.ExploreAsync(Options(root, model.Model, [], trace: RecordingMode.On));

        Assert.Equal(1, outcome.ExitCode);
        Assert.Empty(Pages(root));
    }

    [Fact]
    public async Task Says_nothing_of_a_video_the_engine_cannot_record_unless_the_flag_asked_for_it()
    {
        using var capture = new NoticeCapture();
        await Explorer.ExploreAsync(Options(TempRoot(), Finishing().Model, []));
        Assert.Empty(capture.Notices);

        await Explorer.ExploreAsync(Options(TempRoot(), Finishing().Model, [], video: RecordingMode.On));
        var notice = Assert.Single(capture.Notices);
        Assert.Equal(new WorkerNoticeSource("web"), notice.Source);
        Assert.Equal(
            "video records only on targets whose engine can record it; target \"web\" (engine "
                + ExploreHarness.Engine().Engine.Platform
                + ") records no video",
            notice.Message
        );
    }

    [Fact]
    public void Says_to_pass_trace_on_when_a_retry_mode_would_keep_nothing()
    {
        var notices = RecordingNotices.Of([(RecordingMode.OnAllRetries, RecordingMode.Off, 0)], explore: true);

        Assert.Equal(
            [
                "trace: 'on-all-retries' records retries only, and explore runs its goal once, so no traces will be recorded; pass --trace on",
            ],
            notices
        );
    }

    [Fact]
    public async Task Records_every_model_call_next_to_the_results_directory_with_ai_trace()
    {
        var root = TempRoot();
        await Explorer.ExploreAsync(Options(root, Finishing().Model, [], aiTrace: true));

        Assert.Contains(Files(root), file =>
            Path.GetFileName(file).StartsWith("ai-trace-", StringComparison.Ordinal)
            && file.EndsWith(".json", StringComparison.Ordinal)
        );
    }
}
