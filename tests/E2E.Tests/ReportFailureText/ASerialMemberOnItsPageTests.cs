// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Tests.Traces;
using static E2E.Tests.ReportFailureText.FailureTextKit;

namespace E2E.Tests.ReportFailureText;

/// <summary>Upstream's <c>describe('a serial member on its page')</c> (<c>tests/unit/report-failure-text.test.ts</c>).</summary>
public sealed class ASerialMemberOnItsPageTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static Reports.ReportSerialGroup GroupOf(
        IReadOnlyList<string> members,
        Reports.ReportSerialAttempt attempt
    ) =>
        new()
        {
            Id = "g1",
            SerialId = "serial",
            DeclarationIndex = 0,
            File = "tests/a.e2e.ts",
            TitlePath = ["group"],
            TargetId = "web",
            Platform = "web",
            Agent = "default",
            Repeat = 0,
            MemberTestIds = members,
            Status = Reports.ResultStatus.Failed,
            Attempts = [attempt],
        };

    [Fact]
    public void Tells_each_member_its_own_app_log_file_a_member_with_no_step_included_and_none_a_sibling_wrote()
    {
        Reports.ReportResult MemberResult(string testId) =>
            new()
            {
                Id = $"result-{testId}",
                TestId = testId,
                SerialGroupId = "g1",
                Status = Reports.ResultStatus.Passed,
                Attempts = [],
            };
        static Reports.ArtifactRecord Log(string id, string file) =>
            new()
            {
                Id = id,
                Kind = Reports.ArtifactKind.Log,
                MediaType = "application/x-ndjson",
                Path = $"g/logs/{file}",
                Redaction = Reports.ArtifactRedaction.Complete,
                Producer = new Reports.ArtifactProducer { Kind = Reports.ArtifactProducerKind.Attempt },
            };
        static Reports.ReportSerialMember Member(string testId, int index, IReadOnlyList<Reports.ReportStep> steps) =>
            new()
            {
                Id = $"attempt:member:{index}",
                Index = index,
                TestId = testId,
                Status = Reports.AttemptStatus.Passed,
                StartedAt = Start,
                DurationMs = 1,
                Steps = steps,
            };
        var group = GroupOf(
            ["first", "second"],
            new Reports.ReportSerialAttempt
            {
                Id = "attempt",
                Index = 0,
                Status = Reports.AttemptStatus.Passed,
                StartedAt = Start,
                DurationMs = 1,
                Artifacts =
                [
                    Log("attempt:member:0:artifact:0", "m1-default.jsonl"),
                    Log("attempt:member:1:artifact:0", "m2-default.jsonl"),
                ],
                Cleanup = Reports.AttemptCleanup.Complete,
                Members = [Member("first", 0, [ReportBuilders.Public(Step(0))]), Member("second", 1, [])],
            }
        );
        var groups = new Dictionary<string, Reports.ReportSerialGroup> { ["g1"] = group };
        IEnumerable<(string? Path, bool Shared)> Owned(string testId)
        {
            var result = MemberResult(testId);
            return Reports
                .FailureText.ToldAttempt(result, Reports.Outcome.Of(result, groups))
                .Owned.Select(owned => (owned.Artifact.Path, owned.Shared));
        }

        Assert.Equal([("g/logs/m1-default.jsonl", false)], Owned("first"));
        Assert.Equal([("g/logs/m2-default.jsonl", false)], Owned("second"));
    }

    [Fact]
    public void Tells_the_members_own_secondary_errors_and_the_shared_sessions_cleanup_errors()
    {
        var member = new Reports.ReportResult
        {
            Id = "result-member",
            TestId = "member",
            SerialGroupId = "g1",
            Status = Reports.ResultStatus.Failed,
            Attempts = [],
        };
        var group = GroupOf(
            ["member"],
            new Reports.ReportSerialAttempt
            {
                Id = "attempt",
                Index = 0,
                Status = Reports.AttemptStatus.Failed,
                StartedAt = Start,
                DurationMs = 1,
                SecondaryErrors =
                [
                    ReportBuilders.Public(
                        ReportBuilders.Error("ENGINE_FAILURE", "the browser closed early", phase: "cleanup")
                    ),
                ],
                Cleanup = Reports.AttemptCleanup.Failed,
                Members =
                [
                    new Reports.ReportSerialMember
                    {
                        Id = "attempt:member:0",
                        Index = 0,
                        TestId = "member",
                        Status = Reports.AttemptStatus.Failed,
                        StartedAt = Start,
                        DurationMs = 1,
                        Error = ReportBuilders.Public(ReportBuilders.Error()),
                        SecondaryErrors =
                        [
                            ReportBuilders.Public(ReportBuilders.Error("STEP_NOT_AWAITED", "not awaited")),
                        ],
                    },
                ],
            }
        );
        var told = Reports.FailureText.ToldAttempt(
            member,
            Reports.Outcome.Of(member, new Dictionary<string, Reports.ReportSerialGroup> { ["g1"] = group })
        );
        Assert.Equal(["STEP_NOT_AWAITED", "ENGINE_FAILURE"], told.SecondaryErrors.Select(error => error.Code));
    }
}
