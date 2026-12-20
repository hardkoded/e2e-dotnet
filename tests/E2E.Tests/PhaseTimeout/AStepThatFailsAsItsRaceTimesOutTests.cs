// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using Microsoft.Extensions.Time.Testing;

namespace E2E.Tests.PhaseTimeout;

/// <summary>
/// A step that fails as the deadline of the timeout it runs under arrives: the test is timed out and the step is recorded as cut, whichever timer
/// fired first. On a clock that stands still, so a deadline 1 ms away stays within a timer's reach and the test's own timer never fires. Upstream's
/// <c>race</c> is the test's cancellation source here, so the race's <c>onTimeout</c> is that source's cancellation.
/// </summary>
public sealed class AStepThatFailsAsItsRaceTimesOutTests : IDisposable
{
    private readonly CancellationTokenSource _test = new();
    private readonly FakeTimeProvider _clock = new();
    private readonly StepRecorder _steps = new("a");

    public void Dispose() => _test.Dispose();

    [Fact]
    public async Task Times_the_race_out_and_is_recorded_as_cut_over_what_it_failed_with()
    {
        using var timedBy = Timed(TimeSpan.FromMilliseconds(1));

        var cut = await Assert.ThrowsAsync<InfrastructureException>(() => FailingAsync("button"));

        Assert.Equal("CANCELLED", cut.Code);
        Assert.Equal("ACTION_FAILED", Assert.IsType<TestException>(cut.InnerException).Code);
        Assert.True(_test.IsCancellationRequested);
        var record = _steps.All()[0];
        Assert.Equal(StepStatus.Cancelled, record.Status);
        Assert.Equal("CANCELLED", record.Error?.Code);
    }

    [Fact]
    public async Task Keeps_its_failure_with_time_left()
    {
        using var timedBy = Timed(TimeSpan.FromSeconds(60));

        var failure = await Assert.ThrowsAsync<TestException>(() => FailingAsync("button"));

        Assert.Equal("ACTION_FAILED", failure.Code);
        Assert.False(_test.IsCancellationRequested);
        var record = _steps.All()[0];
        Assert.Equal(StepStatus.Failed, record.Status);
        Assert.Equal("ACTION_FAILED", record.Error?.Code);
    }

    [Fact]
    public async Task Keeps_its_failure_while_the_clock_is_stopped()
    {
        var timeout = new AttemptTimeout(_test, TimeSpan.FromMilliseconds(1), _clock, (_, _) => { });
        using var timedBy = _steps.TimedBy(timeout);
        Assert.True(timeout.Stop());

        var failure = await Assert.ThrowsAsync<TestException>(() => FailingAsync("button"));

        Assert.Equal("ACTION_FAILED", failure.Code);
        Assert.False(_test.IsCancellationRequested);
        var record = _steps.All()[0];
        Assert.Equal(StepStatus.Failed, record.Status);
        Assert.Equal("ACTION_FAILED", record.Error?.Code);
    }

    [Fact]
    public async Task Keeps_a_failure_the_work_caught_and_one_that_lands_after_the_attempt_ended()
    {
        // Partial against upstream: the port has no race that settles, so a failure after the work settled the race is one after the attempt ended.
        var timeout = new AttemptTimeout(_test, TimeSpan.FromSeconds(60), _clock, (_, _) => { });
        using var timedBy = _steps.TimedBy(timeout);
        var caught = await Assert.ThrowsAsync<TestException>(() => FailingAsync("caught"));
        Assert.Equal("ACTION_FAILED", caught.Code);

        var ended = new AttemptTimeout(_test, TimeSpan.FromMilliseconds(1), _clock, (_, _) => { });
        using var endedBy = _steps.TimedBy(ended);
        ended.End();
        var late = await Assert.ThrowsAsync<TestException>(() => FailingAsync("late"));

        Assert.Equal("ACTION_FAILED", late.Code);
        Assert.False(_test.IsCancellationRequested);
        Assert.Equal([StepStatus.Failed, StepStatus.Failed], _steps.All().Select(step => step.Status));
    }

    [Fact]
    public async Task Keeps_its_failure_once_the_race_is_over()
    {
        var timeout = new AttemptTimeout(_test, TimeSpan.FromSeconds(60), _clock, (_, _) => { });
        using var timedBy = _steps.TimedBy(timeout);
        await Assert.ThrowsAsync<TestException>(() => FailingAsync("button"));
        timeout.End();
        _clock.Advance(TimeSpan.FromSeconds(60));

        var failure = await Assert.ThrowsAsync<TestException>(() => FailingAsync("late"));

        Assert.Equal("ACTION_FAILED", failure.Code);
        Assert.False(_test.IsCancellationRequested);
    }

    private IDisposable Timed(TimeSpan timeout) =>
        _steps.TimedBy(new AttemptTimeout(_test, timeout, _clock, (_, _) => { }));

    private Task FailingAsync(string label) =>
        _steps.RunAsync(StepKind.Locator, "locator.waitFor", label, () =>
            throw new TestException("ACTION_FAILED", "operation timed out")
        );
}
