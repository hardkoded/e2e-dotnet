// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;
using E2E.Tests.AgentAct;
using static E2E.Tests.AgentAct.ExecutorKit;

namespace E2E.Tests.RunEvents;

/// <summary>Upstream's <c>describe('run events: attempt and step identity')</c>.</summary>
public sealed class RunEventsAttemptAndStepIdentityTests
{
    /// <summary>Partial: upstream's <c>it.each</c> also runs through worker processes, which the port's in-memory run does not have.</summary>
    [Fact]
    public async Task Partial_Joins_retries_and_serial_members_to_their_report_records_through_in_process()
    {
        var executor = new TestExecutor("retry-once", (context, _) =>
            Task.FromResult(
                context.Step.Instruction == "retry me" && context.Attempt.Index == 0
                    ? Failed("first attempt fails")
                    : Passed("recovered")
            )
        );
        var serial = new InMemoryScope([], [], "group") { Serial = true };
        var project = RunProject.CreateProject();
        try
        {
            using var capture = new NoticeCapture();
            var outcome = await RunProject.RunExistingAsync(
                project,
                new RunProjectOptions
                {
                    Tests = [new InMemoryTest("retry", async session =>
                        {
                            await session.App.OpenAsync();
                            await session.Agent.ActAsync("retry me");
                        }) { File = "tests/retry.e2e" }, new InMemoryTest("first", async session =>
                        {
                            await session.App.OpenAsync();
                            await session.Agent.ActAsync("pass");
                        }) { File = "tests/serial.e2e", Scopes = [serial] }, new InMemoryTest("second", session => session.Agent.ActAsync("retry me")) { File = "tests/serial.e2e", Scopes = [serial] }],
                    EngineDefinition = DocumentEngine.Create(CounterPage.World()),
                    Config = """{ "cache": { "mode": "off" }, "retries": 1 }""",
                    Agents = new Dictionary<string, AgentOptions>
                    {
                        ["default"] = new AgentOptions { Executor = executor },
                    },
                }
            );
            var events = capture.Events.Select(each => each.Fact).ToList();

            Assert.True(
                E2E.ReportRunStatus.Passed == outcome.Report.Run.Status,
                System.Text.Json.JsonSerializer.Serialize(
                    new
                    {
                        outcome.Report.Run.Errors,
                        outcome.Report.Run.Results,
                        outcome.Report.Run.SerialGroups,
                    }
                )
            );
            var ordinary = outcome.Report.Run.Results.Single(result => result.SerialGroupId is null);
            var group = outcome.Report.Run.SerialGroups[0];
            Assert.Equal(Reports.ResultStatus.Flaky, ordinary.Status);
            Assert.Equal(Reports.ResultStatus.Flaky, group.Status);
            Assert.Equal([0, 1], ordinary.Attempts.Select(attempt => attempt.Index));
            Assert.Equal([0, 1], group.Attempts.Select(attempt => attempt.Index));
            var records = ordinary
                .Attempts.SelectMany(attempt =>
                    attempt.Steps.Select(step => (AttemptId: attempt.Id, attempt.Index, Step: step, ordinary.TestId))
                )
                .Concat(
                    group.Attempts.SelectMany(attempt =>
                        attempt.Members.SelectMany(member =>
                            member.Steps.Select(step =>
                                (AttemptId: attempt.Id, attempt.Index, Step: step, member.TestId)
                            )
                        )
                    )
                )
                .ToList();
            var attemptEvents = events.Where(fact => fact is AttemptStartedEvent or AttemptFinishedEvent).ToList();
            Assert.Equal(
                [
                    (typeof(AttemptStartedEvent), ordinary.TestId, 0),
                    (typeof(AttemptFinishedEvent), ordinary.TestId, 0),
                    (typeof(AttemptStartedEvent), ordinary.TestId, 1),
                    (typeof(AttemptFinishedEvent), ordinary.TestId, 1),
                ],
                attemptEvents.Select(fact =>
                    fact is AttemptStartedEvent start
                        ? (fact.GetType(), start.TestId, start.Index)
                        : (
                            fact.GetType(),
                            ((AttemptFinishedEvent)fact).TestId,
                            ((AttemptFinishedEvent)fact).Attempt.Index
                        )
                )
            );
            var ordinaryFinished = events.FindLastIndex(fact =>
                fact is TestFinishedEvent done && done.Result.Test.Id == ordinary.TestId
            );
            Assert.True(events.IndexOf(attemptEvents[^1]) < ordinaryFinished);
            // A retry is another attempt, not another result: the test starts and finishes once (upstream's test-started/test-finished).
            Assert.Single(events, fact => fact is TestStartedEvent started && started.TestId == ordinary.TestId);
            Assert.Single(events, fact => fact is TestFinishedEvent done && done.Result.Test.Id == ordinary.TestId);
            var finished = ((TestFinishedEvent)events[ordinaryFinished]).Result;
            Assert.Equal(
                finished.Attempts.Select(RunEventAttempt.Of),
                attemptEvents.OfType<AttemptFinishedEvent>().Select(fact => fact.Attempt)
            );
            var stepEvents = events.OfType<StepProgressEvent>().ToList();
            Assert.Equal(
                records.Count,
                stepEvents.Count(each => each.Progress.Phase == Reports.StepProgressPhase.Start)
            );
            Assert.Equal(records.Count, stepEvents.Count(each => each.Progress.Phase == Reports.StepProgressPhase.End));
            foreach (var each in stepEvents)
            {
                var record = Assert.Single(records, record => record.Step.Id == each.Progress.Identity?.StepId);
                Assert.Equal(record.TestId, each.TestId);
                var identity = each.Progress.Identity!;
                Assert.Equal(
                    (record.AttemptId, record.Index, record.Step.Id, record.Step.Index),
                    (identity.AttemptId, identity.AttemptIndex, identity.StepId, identity.StepIndex)
                );
            }

            foreach (var end in stepEvents.Where(each => each.Progress.Phase == Reports.StepProgressPhase.End))
            {
                var record = records.Single(record => record.Step.Id == end.Progress.Identity?.StepId);
                Assert.Equal(record.Step.Status, end.Progress.Status);
                Assert.Equal(record.Step.Error?.Message, end.Progress.Error?.Message);
                Assert.Equal(record.Step.Explanation, end.Progress.Explanation);
            }
        }
        finally
        {
            project.Cleanup();
        }
    }
}
