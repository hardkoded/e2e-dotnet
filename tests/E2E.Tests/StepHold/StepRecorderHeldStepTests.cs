// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using E2E.Internal;
using E2E.Tests.StepRecorderKit;

namespace E2E.Tests.StepHold;

/// <summary>
/// The recorder's held steps (upstream's <c>runHeld</c> in <c>run/steps.ts</c>): with <c>hold.steps</c> a top-level step waits at
/// <c>ask</c> before it is recorded, and a step still held when the body returns fails as <c>STEP_NOT_AWAITED</c> without running.
/// .NET-only tests, as in <see cref="StepRecorderPauseTests"/>: no runner in the port sets a hold.
/// </summary>
public sealed class StepRecorderHeldStepTests
{
    private static StepRecorder Recorder(RecorderHold hold, [CallerFilePath] string testFile = "") =>
        new(
            "attempt",
            new StepRecorderOptions
            {
                ProjectRoot = Path.GetDirectoryName(Path.GetDirectoryName(testFile)),
                Hold = hold,
            }
        );

    [Fact]
    public async Task StepWaitsAtTheHoldBeforeItIsRecorded()
    {
        var gate = new Gate();
        StepHoldRequest? asked = null;
        var steps = Recorder(
            new RecorderHold(
                (request, _) =>
                {
                    asked = request;
                    return gate.Task;
                },
                Steps: true
            )
        );
        steps.Holdable = true;
        var ran = false;

        var step = steps.RunAsync(StepKind.App, "app.open", "/", () =>
        {
            ran = true;
            return Task.CompletedTask;
        });

        Assert.False(step.IsCompleted);
        Assert.False(ran);
        Assert.Empty(steps.All());
        Assert.NotNull(asked);
        Assert.Equal(StepHoldKind.Step, asked.Kind);
        Assert.Equal(1, asked.Number);
        Assert.Equal("app.open", asked.Api);
        Assert.Equal("/", asked.Label);

        gate.Open();
        await step;

        Assert.True(ran);
        var record = Assert.Single(steps.All());
        Assert.Equal(StepStatus.Passed, record.Status);
    }

    [Fact]
    public async Task StepThatStaysHeldWhenTheBodyReturnsFailsAsStepNotAwaitedAndNeverRuns()
    {
        var steps = Recorder(
            new RecorderHold(
                async (_, token) => await Task.Delay(Timeout.InfiniteTimeSpan, token).ConfigureAwait(false),
                Steps: true
            )
        );
        steps.Holdable = true;
        var ran = false;

        var step = steps.RunAsync(StepKind.App, "app.open", "/", () =>
        {
            ran = true;
            return Task.CompletedTask;
        });
        var failure = steps.AbandonRunning();

        Assert.NotNull(failure);
        Assert.Equal("STEP_NOT_AWAITED", failure.Code);
        Assert.Equal(
            "the test body returned before app.open \"/\" finished; put `await` in front of every step call",
            failure.Message
        );
        var record = Assert.Single(steps.All());
        Assert.Equal(StepStatus.Failed, record.Status);
        Assert.Equal("STEP_NOT_AWAITED", record.Error?.Code);

        var cancelled = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => step);
        Assert.True(AbandonedWork.IsRejection(cancelled));
        Assert.False(ran);
    }

    [Fact]
    public async Task StepRunsAtOnceWhenTheHoldDoesNotHoldSteps()
    {
        var steps = Recorder(new RecorderHold((_, _) => Task.CompletedTask, Steps: false));
        steps.Holdable = true;

        await steps.RunAsync(StepKind.App, "app.open", "/", () => Task.CompletedTask);

        Assert.Equal(StepStatus.Passed, Assert.Single(steps.All()).Status);
    }
}
