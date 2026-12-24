// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;
using E2E.Tests.EngineTargets;
using E2E.Tests.ReportJson;
using E2E.Tests.RunEvents;

namespace E2E.Tests.EngineContract;

/// <summary>Ported from the <c>video capability and plan notices</c> describe of upstream's <c>engine-contract.test.ts</c>, over an in-memory run.</summary>
public sealed class VideoCapabilityAndPlanNoticesTests
{
    [Fact]
    public async Task Applies_a_config_video_best_effort_with_a_notice_and_the_default_quietly()
    {
        var (set, setNotices) = await RunWithNoticesAsync(Silent(), ", \"video\": \"on\"");
        Assert.Equal(RunStatus.Passed, set.Status);
        Assert.Equal(
            [
                "worker info: video records only on targets whose engine can record it; target \"fake\" (engine fake) records no video",
            ],
            setNotices
        );

        var (fallback, fallbackNotices) = await RunWithNoticesAsync(Silent());
        Assert.Equal(RunStatus.Passed, fallback.Status);
        Assert.Empty(fallbackNotices);
    }

    [Fact]
    public async Task Warns_at_plan_time_that_a_retry_mode_with_no_retries_records_no_videos()
    {
        var recording = new ToyEngine
        {
            Name = "fake",
            PrepareLog = null,
            Capabilities = EngineCapabilities.Observation | EngineCapabilities.Actions | EngineCapabilities.Video,
        };

        var (outcome, notices) = await RunWithNoticesAsync(
            recording,
            ", \"video\": \"on-all-retries\", \"retries\": 0"
        );

        Assert.Equal(RunStatus.Passed, outcome.Status);
        Assert.Equal(
            [
                "run warning: video: 'on-all-retries' records retries only, and 1 test runs with retries: 0, so no videos will be recorded for it; set retries, or video: 'on'",
            ],
            notices
        );
        Assert.Equal(0, recording.VideoStarts);
    }

    private static ToyEngine Silent() => new() { Name = "fake", PrepareLog = null };

    private static async Task<(RunOutcome Outcome, IReadOnlyList<string> Notices)> RunWithNoticesAsync(
        IEngine engine,
        string config = ""
    )
    {
        using var project = new ReportDirectory();
        using var capture = new NoticeCapture();
        var outcome = await Runner.RunAsync(
            new RunOptions
            {
                Cwd = project.Output,
                RawConfig = "{ \"targets\": [{ \"name\": \"fake\", \"platform\": \"ios\" }]" + config + " }",
                NoCache = true,
                Tests = new InMemoryTests("tests/a.e2e", [new InMemoryTest("passes", _ => Task.CompletedTask)]),
                Engine = engine,
                Env = new Dictionary<string, string?> { ["CI"] = "" },
            }
        );
        return (
            outcome,
            [
                .. capture.Notices.Select(notice =>
                    $"{(notice.Source is RunNoticeSource ? "run" : "worker")} {(notice.Level == NoticeLevel.Info ? "info" : "warning")}: {notice.Message}"
                ),
            ]
        );
    }
}
