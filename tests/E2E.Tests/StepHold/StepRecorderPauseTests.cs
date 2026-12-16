// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.CompilerServices;
using E2E.Internal;
using E2E.Tests.StepRecorderKit;

namespace E2E.Tests.StepHold;

/// <summary>
/// The recorder's half of <c>screen.pause()</c> (upstream's <c>StepRecorder.pause</c> in <c>run/steps.ts</c>, exercised there by
/// <c>step-hold.test.ts</c>): without a hold it returns right away, with one it waits at <c>ask</c>, and it refuses outside a holdable
/// part of the attempt or inside another step or poll read. .NET-only tests: the port has no runner to hold a test, so the recorder is
/// driven directly, as upstream's unit step tests drive it.
/// </summary>
public sealed class StepRecorderPauseTests
{
    private static StepRecorder Recorder(RecorderHold? hold, [CallerFilePath] string testFile = "") =>
        new(
            "attempt",
            new StepRecorderOptions
            {
                ProjectRoot = Path.GetDirectoryName(Path.GetDirectoryName(testFile)),
                Hold = hold,
            }
        );

    [Fact]
    public async Task ReturnsRightAwayWithoutAHold()
    {
        var steps = Recorder(null);
        await steps.PauseAsync();
        Assert.Empty(steps.All());
    }

    [Fact]
    public async Task WaitsAtTheHoldWhenHoldable()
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
                Steps: false
            )
        );
        steps.Holdable = true;

        var pause = steps.PauseAsync();
        Assert.False(pause.IsCompleted);
        Assert.NotNull(asked);
        Assert.Equal(StepHoldKind.Pause, asked.Kind);
        Assert.Equal(0, asked.Number);
        Assert.Equal("screen.pause", asked.Api);
        Assert.Equal("", asked.Label);

        gate.Open();
        await pause;
        Assert.Empty(steps.All());
    }

    [Fact]
    public async Task RefusesWhenNotHoldable()
    {
        var steps = Recorder(new RecorderHold((_, _) => Task.CompletedTask, Steps: false));

        var refused = await Assert.ThrowsAsync<TestException>(() => steps.PauseAsync());

        Assert.Equal("INVALID_ARGUMENT", refused.Code);
        Assert.Equal(
            "screen.pause() was called after the test body ended (in an afterEach hook, a fixture teardown, or code the test did not await); "
                + "call it in fixture setup, a beforeEach hook, or the test body, and await it",
            refused.Message
        );
    }

    [Fact]
    public async Task RefusesInsideAnotherStep()
    {
        var steps = Recorder(new RecorderHold((_, _) => Task.CompletedTask, Steps: false));
        steps.Holdable = true;

        var refused = await Assert.ThrowsAsync<TestException>(() =>
            steps.RunAsync(StepKind.Screen, "screen.tree", "whole screen", () => steps.PauseAsync())
        );

        Assert.Equal("INVALID_ARGUMENT", refused.Code);
        Assert.Equal(
            "screen.pause() was called inside another step (an onAction hook or a project tool), an expect.poll read, or a toPass block; "
                + "call it between steps in fixture setup, a beforeEach hook, or the test body",
            refused.Message
        );
    }

    [Fact]
    public async Task RefusesInsideAPollRead()
    {
        var steps = Recorder(new RecorderHold((_, _) => Task.CompletedTask, Steps: false));
        steps.Holdable = true;

        var refused = await Assert.ThrowsAsync<TestException>(() =>
            PollScopes.PollReadAsync<bool>(async () =>
            {
                await steps.PauseAsync().ConfigureAwait(false);
                return true;
            })
        );

        Assert.Equal("INVALID_ARGUMENT", refused.Code);
        Assert.Contains("inside another step", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnawaitedPauseIsAbandonedAsStepNotAwaited()
    {
        var steps = Recorder(
            new RecorderHold(
                async (_, token) => await Task.Delay(Timeout.InfiniteTimeSpan, token).ConfigureAwait(false),
                Steps: false
            )
        );
        steps.Holdable = true;

        var pause = steps.PauseAsync();
        var failure = steps.AbandonRunning();

        Assert.NotNull(failure);
        Assert.Equal("STEP_NOT_AWAITED", failure.Code);
        Assert.Equal(
            "the test body returned before screen.pause() finished; put `await` in front of screen.pause()",
            failure.Message
        );
        var cancelled = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pause);
        Assert.True(AbandonedWork.IsRejection(cancelled));
        Assert.Null(steps.AbandonRunning());
    }
}
