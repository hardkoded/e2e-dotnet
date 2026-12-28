// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Reports;
using E2E.Tests.Reporters;
using E2E.Tests.ScreenTree;

namespace E2E.Tests.RunEvents;

/// <summary>.NET-only (upstream's runner emits a test's events; a session is one attempt of a test): what a session tells the process's events.</summary>
[Collection(nameof(ConsoleCollection))]
public sealed class SessionEventsTests : IDisposable
{
    private const string Title = "cart > keeps the item";
    private const string File = "E2E.Tests.Reporters.ReporterRun";

    private readonly ReporterRunKit _kit = new();

    public void Dispose()
    {
        _kit.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Tells_a_test_start_its_steps_and_its_result_with_the_attempt_the_report_holds()
    {
        var events = new List<RunEvent>();
        using var listening = E2E.RunEvents.Subscribe(new RunEventSubscriber("test", events.Add));

        await _kit.PassAsync(Title);

        var facts = events.Select(runEvent => runEvent.Fact).ToList();
        var started = Assert.IsType<TestStartedEvent>(facts[0]);
        var testId = E2E.Internal.Ids.TestId(File, [Title]);
        Assert.Equal(new TestStartedEvent(testId, "default", 0, Title, File, null, "document"), started);
        var finished = Assert.IsType<TestFinishedEvent>(facts[^1]).Result;
        Assert.Equal(new AttemptStartedEvent(testId, "default", 0, "document", 0), facts[1]);
        var attemptFinished = Assert.IsType<AttemptFinishedEvent>(facts[^2]);
        Assert.Equal(
            (testId, "default", 0, "document"),
            (attemptFinished.TestId, attemptFinished.Agent, attemptFinished.Repeat, attemptFinished.Target)
        );
        Assert.Equal(RunEventAttempt.Of(finished.Attempts[0]), attemptFinished.Attempt);
        Assert.All(facts[2..^2], fact =>
            Assert.Equal(
                new StepProgressEvent(testId, "default", 0, "document", ((StepProgressEvent)fact).Progress),
                fact
            )
        );
        Assert.NotEmpty(facts[2..^2]);
        Assert.Equal([Title], finished.Test.TitlePath);
        Assert.Equal((testId, File, 0), (finished.Test.Id, finished.Test.File, finished.Test.DeclarationIndex));
        Assert.Equal(("document", "document"), finished.Target);
        Assert.Equal(Reports.ResultStatus.Passed, finished.Status);
        Assert.Equal(AttemptReport.ResultId(File, Title, "document"), finished.ResultId);
        var attempt = Assert.Single(finished.Attempts);
        Assert.Equal(AttemptStatus.Passed, attempt.Status);
        Assert.Contains(attempt.Steps, step => step.Api == "screen.navigate");
        Assert.NotNull(finished.Recorded);
    }

    [Fact]
    public async Task Tells_a_repeated_tests_start_steps_and_result_with_its_repeat()
    {
        var events = new List<RunEvent>();
        using var listening = E2E.RunEvents.Subscribe(new RunEventSubscriber("test", events.Add));

        await using (var repeated = await _kit.StartAsync(Title, repeat: 2))
        {
            await repeated.Screen.NavigateAsync("/");
            repeated.Complete();
        }

        var facts = events.Select(runEvent => runEvent.Fact).ToList();
        var testId = E2E.Internal.Ids.TestId(File, [Title]);
        Assert.Equal(
            new TestStartedEvent(testId, "default", 2, Title, File, null, "document"),
            Assert.IsType<TestStartedEvent>(facts[0])
        );
        Assert.Equal(
            new AttemptStartedEvent(testId, "default", 2, "document", 0),
            Assert.IsType<AttemptStartedEvent>(facts[1])
        );
        Assert.All(facts[2..^2], fact =>
            Assert.Equal(
                new StepProgressEvent(
                    testId,
                    "default",
                    2,
                    "document",
                    Assert.IsType<StepProgressEvent>(fact).Progress
                ),
                fact
            )
        );
        var attemptFinished = Assert.IsType<AttemptFinishedEvent>(facts[^2]);
        Assert.Equal(
            (testId, "default", 2, "document"),
            (attemptFinished.TestId, attemptFinished.Agent, attemptFinished.Repeat, attemptFinished.Target)
        );
        var finished = Assert.IsType<TestFinishedEvent>(facts[^1]).Result;
        Assert.Equal(2, finished.Repeat);
        Assert.Equal(AttemptReport.ResultId(File, Title, "document", repeat: 2), finished.ResultId);
    }

    [Fact]
    public async Task Tells_a_start_for_each_member_of_a_serial_group_with_the_groups_id()
    {
        var starts = new List<TestStartedEvent>();
        using var listening = E2E.RunEvents.Subscribe(new RunEventSubscriber("test", runEvent =>
            {
                if (runEvent.Fact is TestStartedEvent started)
                {
                    starts.Add(started);
                }
            }));

        await using (var session = await _kit.StartAsync(Title, serialGroup: true, method: "first"))
        {
            session.StartSerialMember("cart > second", "second");
            session.Complete();
        }

        var serialId = AttemptReport.SerialIdOf(File);
        Assert.Equal(
            [
                new TestStartedEvent(
                    E2E.Internal.Ids.TestId(File, ["first"]),
                    "default",
                    0,
                    Title,
                    File,
                    serialId,
                    "document"
                ),
                new TestStartedEvent(
                    E2E.Internal.Ids.TestId(File, ["second"]),
                    "default",
                    0,
                    "cart > second",
                    File,
                    serialId,
                    "document"
                ),
            ],
            starts
        );
    }

    [Fact]
    public async Task Tells_each_attempt_of_a_retried_test_with_every_attempt_so_far()
    {
        var finished = new List<RunEventResult>();
        var starts = 0;
        using var listening = E2E.RunEvents.Subscribe(new RunEventSubscriber("test", runEvent =>
            {
                switch (runEvent.Fact)
                {
                    case TestStartedEvent:
                        starts++;
                        break;
                    case TestFinishedEvent done:
                        finished.Add(done.Result);
                        break;
                }
            }));

        await using (var failing = await _kit.StartAsync(Title))
        {
            failing.Complete(new TestException("TEST_FAILED", "nope"));
        }

        await using (var passing = await _kit.StartAsync(Title, attempt: 2))
        {
            passing.Complete();
        }

        Assert.Equal(2, starts);
        Assert.Equal(
            [Reports.ResultStatus.Failed, Reports.ResultStatus.Flaky],
            finished.Select(result => result.Status)
        );
        Assert.Equal([1, 2], finished.Select(result => result.Attempts.Count));
    }

    [Fact]
    public async Task Partial_Brackets_each_ordinary_attempt_before_its_test_finishes_and_carries_the_outcome_test_finished_holds()
    {
        var events = new List<RunEventFact>();
        using var listening = E2E.RunEvents.Subscribe(
            new RunEventSubscriber("test", runEvent => events.Add(runEvent.Fact))
        );

        await using (var failing = await _kit.StartAsync(Title))
        {
            failing.Complete(new TestException("TEST_FAILED", "nope"));
        }

        await using (var passing = await _kit.StartAsync(Title, attempt: 2))
        {
            passing.Complete();
        }

        var testId = E2E.Internal.Ids.TestId(File, [Title]);
        var bracket = events
            .Where(fact => fact is AttemptStartedEvent or AttemptFinishedEvent)
            .Select(fact =>
                fact switch
                {
                    AttemptStartedEvent started => ("attempt-started", started.TestId, started.Index),
                    AttemptFinishedEvent done => ("attempt-finished", done.TestId, done.Attempt.Index),
                    _ => throw new InvalidOperationException(),
                }
            )
            .ToList();
        Assert.Equal(
            [
                ("attempt-started", testId, 0),
                ("attempt-finished", testId, 0),
                ("attempt-started", testId, 1),
                ("attempt-finished", testId, 1),
            ],
            bracket
        );
        // Each attempt is told before the test it belongs to finishes, and carries the outcome the later result holds for it.
        var finished = events.OfType<TestFinishedEvent>().Select(done => done.Result).ToList();
        var lastFinishedAttempt = events.FindLastIndex(fact => fact is AttemptFinishedEvent);
        Assert.True(lastFinishedAttempt < events.FindLastIndex(fact => fact is TestFinishedEvent));
        var told = events.OfType<AttemptFinishedEvent>().Select(done => done.Attempt).ToList();
        Assert.Equal(finished[^1].Attempts.Select(RunEventAttempt.Of), told);
    }

    [Fact]
    public async Task Tells_nothing_for_a_session_that_is_not_a_test_such_as_an_exploration()
    {
        var events = new List<RunEvent>();
        using var listening = E2E.RunEvents.Subscribe(new RunEventSubscriber("test", events.Add));

        await using (var session = await _kit.StartAsync(Title, emitRunEvents: false))
        {
            session.Complete();
        }

        Assert.Empty(events);
    }
}
