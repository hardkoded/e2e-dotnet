// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;
using E2E.Tests.Traces;
using static E2E.Tests.ReportFailureText.FailureTextKit;
using FailureText = E2E.Reports.FailureText;
using Outcome = E2E.Reports.Outcome;
using Reports = E2E.Reports;

namespace E2E.Tests.ReportFailureText;

/// <summary>Upstream's <c>describe('evidenceOf')</c> (<c>tests/unit/report-failure-text.test.ts</c>).</summary>
public sealed class EvidenceOfTests
{
    [Fact]
    public void Puts_the_failures_own_screenshot_and_screen_text_first_then_one_artifact_per_kind_and_never_a_log_the_failure_did_not_capture()
    {
        ReportArtifact[] artifacts =
        [
            new("a:0", "video", "t/video.webm"),
            new("a:1", "log", "t/transcript.txt"),
            new("a:2", "screenshot", "t/001-assert.png"),
            new("a:3", "screenshot", "t/002-failure.png"),
            new("a:4", "log", "t/screen-at-failure.txt"),
        ];
        var result = Result(
            attempts:
            [
                Failed(artifacts: artifacts, failure: new E2E.FailureEvidence { Screenshot = "a:3", Screen = "a:4" }),
            ]
        );

        var published = ReportBuilders.Public(result);
        var told = FailureText.ToldAttempt(published, Outcome.Of(published));

        Assert.Equal(["a:3", "a:4", "a:0", "a:2"], FailureText.EvidenceOf(told).Select(artifact => artifact.Id));
    }

    [Fact]
    public void Never_lists_a_serial_siblings_screenshot_as_a_members_evidence_though_it_keeps_the_groups_own_video()
    {
        var at = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var source = new Reports.ReportSource
        {
            File = "unknown",
            Line = 1,
            Column = 1,
        };
        Reports.ArtifactRecord[] artifacts =
        [
            new()
            {
                Id = "g:0",
                Kind = Reports.ArtifactKind.Screenshot,
                MediaType = "image/png",
                Path = "t/001-login-only.png",
                Producer = new Reports.ArtifactProducer
                {
                    Kind = Reports.ArtifactProducerKind.Step,
                    StepId = "login-step",
                },
            },
            new()
            {
                Id = "g:1",
                Kind = Reports.ArtifactKind.Screenshot,
                MediaType = "image/png",
                Path = "t/002-failure.png",
            },
            new()
            {
                Id = "g:2",
                Kind = Reports.ArtifactKind.Log,
                MediaType = "text/plain",
                Path = "t/screen-at-failure.txt",
            },
            new()
            {
                Id = "g:3",
                Kind = Reports.ArtifactKind.Video,
                MediaType = "video/webm",
                Path = "t/video.webm",
                Redaction = Reports.ArtifactRedaction.Incomplete,
            },
        ];
        var error = new Reports.ReportError
        {
            Category = Reports.ErrorCategory.Test,
            Code = "ASSERTION_FAILED",
            Message = "card declined",
        };
        var group = new Reports.ReportSerialGroup
        {
            Id = "g",
            SerialId = "order",
            DeclarationIndex = 0,
            File = "tests/job.e2e.ts",
            Source = source,
            TitlePath = ["order"],
            TargetId = "web",
            Platform = "web",
            Agent = "default",
            Repeat = 0,
            MemberTestIds = ["login", "pay"],
            Status = Reports.ResultStatus.Failed,
            Attempts =
            [
                new Reports.ReportSerialAttempt
                {
                    Id = "g-attempt",
                    Index = 0,
                    Status = Reports.AttemptStatus.Failed,
                    StartedAt = at,
                    DurationMs = 2,
                    Artifacts = artifacts,
                    Cleanup = Reports.AttemptCleanup.Complete,
                    Members =
                    [
                        new Reports.ReportSerialMember
                        {
                            Id = "login-member",
                            Index = 0,
                            TestId = "login",
                            Status = Reports.AttemptStatus.Passed,
                            StartedAt = at,
                            DurationMs = 1,
                            Steps =
                            [
                                new Reports.ReportStep
                                {
                                    Id = "login-step",
                                    Index = 0,
                                    Source = source,
                                    StartedAt = at,
                                },
                            ],
                        },
                        new Reports.ReportSerialMember
                        {
                            Id = "pay-member",
                            Index = 1,
                            TestId = "pay",
                            Status = Reports.AttemptStatus.Failed,
                            StartedAt = at,
                            DurationMs = 1,
                            Error = error,
                            Failure = new Reports.FailureEvidence { Screenshot = "g:1", Screen = "g:2" },
                        },
                    ],
                },
            ],
        };
        var pay = new Reports.ReportResult
        {
            Id = "pay-result",
            TestId = "pay",
            Status = Reports.ResultStatus.Failed,
            SerialGroupId = "g",
            Attempts = [],
        };
        var told = FailureText.ToldAttempt(
            pay,
            Outcome.Of(pay, new Dictionary<string, Reports.ReportSerialGroup> { ["g"] = group })
        );

        Assert.Equal(["g:1", "g:2", "g:3"], FailureText.EvidenceOf(told).Select(artifact => artifact.Id));
    }
}
