// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using static E2E.Tests.ReportCtrf.CtrfKit;
using P = E2E.Reports;

namespace E2E.Tests.ReportCtrf;

/// <summary>
/// Upstream's <c>describe('outcome')</c> (<c>tests/unit/report-ctrf.test.ts</c>).
/// </summary>
public sealed class OutcomeTests
{
    [Fact]
    public void Works_out_no_artifacts_for_a_serial_member_the_group_attempt_never_reached_not_even_the_group_video()
    {
        var video = Artifact("group-video", P.ArtifactKind.Video, "video/webm");
        P.ReportSerialMember Member(
            string id,
            int index,
            string testId,
            P.AttemptStatus status,
            long durationMs,
            P.SkipInfo? skip = null
        ) =>
            new()
            {
                Id = id,
                Index = index,
                TestId = testId,
                Status = status,
                StartedAt = At,
                DurationMs = durationMs,
                Skip = skip,
            };
        var serial = new P.ReportSerialGroup
        {
            Id = "group-1",
            SerialId = "s",
            DeclarationIndex = 0,
            File = "tests/checkout.e2e.ts",
            Source = new P.ReportSource
            {
                File = "tests/checkout.e2e.ts",
                Line = 1,
                Column = 1,
            },
            TitlePath = ["s"],
            TargetId = "web",
            Platform = "web",
            Agent = "default",
            Repeat = 0,
            MemberTestIds = ["test-1", "test-2"],
            Status = P.ResultStatus.Failed,
            Attempts =
            [
                new P.ReportSerialAttempt
                {
                    Id = "g1",
                    Index = 0,
                    Status = P.AttemptStatus.Failed,
                    StartedAt = At,
                    DurationMs = 1,
                    Members =
                    [
                        Member("m1", 0, "test-1", P.AttemptStatus.Failed, 1),
                        Member(
                            "m2",
                            1,
                            "test-2",
                            P.AttemptStatus.Skipped,
                            0,
                            skip: new P.SkipInfo
                            {
                                Cause = P.SkipCause.SerialPredecessorFailed,
                                Reason = "earlier failed",
                            }
                        ),
                    ],
                    Artifacts = [video],
                    Cleanup = P.AttemptCleanup.Complete,
                },
            ],
        };
        var groups = new Dictionary<string, P.ReportSerialGroup> { [serial.Id] = serial };

        var ran = P
            .Outcome.Of(
                Result(testId: "test-1", serialGroupId: "group-1", status: P.ResultStatus.Failed, attempts: []),
                groups
            )
            .Attempts[0];
        var unreached = P
            .Outcome.Of(
                Result(testId: "test-2", serialGroupId: "group-1", status: P.ResultStatus.Skipped, attempts: []),
                groups
            )
            .Attempts[0];

        Assert.Equal([new P.OwnedArtifact(video, true)], ran.Owned);
        Assert.False(unreached.Ran);
        Assert.Empty(unreached.Owned);
    }

    [Fact]
    public void Lists_a_result_in_a_CI_file_when_the_run_selected_it_or_a_test_filter_left_it_out()
    {
        Assert.True(P.Outcome.ListedInCi(Result()));
        Assert.True(
            P.Outcome.ListedInCi(
                Result(
                    selected: false,
                    skip: new P.SkipInfo
                    {
                        Cause = P.SkipCause.Filtered,
                        Reason = "r",
                        Filter = "jev",
                    }
                )
            )
        );
        Assert.False(
            P.Outcome.ListedInCi(
                Result(selected: false, skip: new P.SkipInfo { Cause = P.SkipCause.Filtered, Reason = "r" })
            )
        );
    }
}
