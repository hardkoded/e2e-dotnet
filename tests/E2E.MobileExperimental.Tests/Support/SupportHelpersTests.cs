// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental.Core;
using Microsoft.Extensions.Time.Testing;
using Rect = E2E.MobileExperimental.Core.Rect;
using Subject = E2E.MobileExperimental.Support;

namespace E2E.MobileExperimental.Tests.Support;

/// <summary><c>describe('support helpers')</c> of <c>packages/mobile-experimental/tests/unit/support.test.ts</c>.</summary>
public sealed class SupportHelpersTests
{
    private static readonly TimeSpan s_wait = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task Sends_an_input_with_what_is_left_of_its_budget_and_reports_one_cut_off_as_possibly_committed()
    {
        // Upstream installs fake timers; here the budgets and the devices' answers run on a clock only the test moves.
        var time = new FakeTimeProvider();
        var cut = Assert.ThrowsAsync<EngineException>(() => Budget("tap", 300, time).Send(_ => Hung<int>()));
        time.Advance(TimeSpan.FromMilliseconds(300));
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", (await cut).Code);

        // Sent with almost nothing left, a tap still gets time to answer.
        var late = Budget("tap", 10, time)
            .Send(async _ =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(200), time);
                return Envelope<string>.Success("tapped");
            });
        time.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Equal("tapped", await late.WaitAsync(s_wait));

        // A spent budget sends nothing; after an input went out, the next one is refused as possibly committed.
        var spent = Budget("tap", 100, time);
        time.Advance(TimeSpan.FromMilliseconds(100));
        var dispatched = false;
        var unsent = await Assert.ThrowsAsync<EngineException>(() => spent.Send(_ => Ok(dispatched = true)));
        Assert.Equal("OPERATION_TIMEOUT", unsent.Code);
        Assert.Equal("tap timed out before it was sent", unsent.Message);
        Assert.False(dispatched);
        var twoStep = Budget("press", 100, time);
        await twoStep.Send(_ => Ok(0));
        time.Advance(TimeSpan.FromMilliseconds(100));
        var second = await Assert.ThrowsAsync<EngineException>(() => twoStep.Send(_ => Ok(0)));
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", second.Code);

        Func<DriverCall, Task<Envelope<int>>> Covered(bool delivered) =>
            _ => Refusal<int>(DriverErrorCode.ElementNotActionable, delivered);
        var unsentCovered = Budget("press", 100, time);
        Assert.Equal(
            DriverErrorCode.ElementNotActionable,
            (await Assert.ThrowsAsync<DriverCallException>(() => unsentCovered.Send(Covered(false)))).Failure.Code
        );
        var unknown = Budget("press", 100, time);
        Assert.Equal(
            DriverErrorCode.ElementNotActionable,
            (await Assert.ThrowsAsync<DriverCallException>(() => unknown.Send(Covered(true)))).Failure.Code
        );
        var partial = Budget("press", 100, time);
        await partial.Send(_ => Ok(0));
        Assert.Equal(
            DriverErrorCode.ElementNotActionable,
            (await Assert.ThrowsAsync<DriverCallException>(() => partial.Send(Covered(false)))).Failure.Code
        );
        Assert.True(partial.HasSent);
        time.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Equal(
            "OPERATION_TIMEOUT",
            (await Assert.ThrowsAsync<EngineException>(() => unsentCovered.Send(_ => Ok(0)))).Code
        );
        Assert.Equal(
            "ACTION_MAY_HAVE_COMMITTED",
            (await Assert.ThrowsAsync<EngineException>(() => unknown.Send(_ => Ok(0)))).Code
        );

        // A hold the budget cannot cover is refused unsent, with the reason.
        var held = false;
        var hold = await Assert.ThrowsAsync<EngineException>(() =>
            Budget("longPress", 2_000, time).Send(_ => Ok(held = true), 3_000)
        );
        Assert.Equal("NOT_ACTIONABLE", hold.Code);
        Assert.StartsWith(
            "longPress needs more than 3000 ms, but only 1950 ms of its timeout are left",
            hold.Message,
            StringComparison.Ordinal
        );
        var drag = await Assert.ThrowsAsync<EngineException>(() =>
            Budget("drag", 1_020, time).Send(_ => Ok(held = true), 1_000)
        );
        Assert.Equal("NOT_ACTIONABLE", drag.Code);
        Assert.False(held);
    }

    [Fact]
    public async Task Runs_a_read_with_what_is_left_of_its_budget_and_reports_one_cut_off_after_an_input_as_possibly_committed()
    {
        var time = new FakeTimeProvider();
        Assert.Equal("tree", await Budget("snapshot", 300, time).Read(_ => Ok("tree")));

        var cut = Assert.ThrowsAsync<EngineException>(() => Budget("snapshot", 200, time).Read(_ => Hung<string>()));
        time.Advance(TimeSpan.FromMilliseconds(200));
        var timedOut = await cut;
        Assert.Equal("OPERATION_TIMEOUT", timedOut.Code);
        Assert.Equal("snapshot timed out before the device answered", timedOut.Message);

        var spent = Budget("snapshot", 100, time);
        time.Advance(TimeSpan.FromMilliseconds(100));
        var late = await Assert.ThrowsAsync<EngineException>(() => spent.Read(_ => Ok("late")));
        Assert.Equal("OPERATION_TIMEOUT", late.Code);
        Assert.Equal("snapshot timed out before it was sent", late.Message);

        var dismissal = Budget("keyboard dismiss", 300, time);
        await dismissal.Send(_ => Ok(0));
        var after = Assert.ThrowsAsync<EngineException>(() => dismissal.Read(_ => Hung<string>()));
        time.Advance(TimeSpan.FromMilliseconds(300));
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", (await after).Code);
        var again = await Assert.ThrowsAsync<EngineException>(() => dismissal.Read(_ => Ok("late")));
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", again.Code);

        Task<Envelope<int>> TimedOutCall(DriverCall call) => Refusal<int>(DriverErrorCode.Timeout, false);
        foreach (var read in new[] { true, false })
        {
            var budget = Budget("press", 300, time);
            Task<int> Run() => read ? budget.Read(TimedOutCall) : budget.Send(TimedOutCall);
            Assert.Equal(DriverErrorCode.Timeout, (await Assert.ThrowsAsync<DriverCallException>(Run)).Failure.Code);
            await budget.Send(_ => Ok(0));
            var committed = await Assert.ThrowsAsync<EngineException>(Run);
            Assert.Equal("ACTION_MAY_HAVE_COMMITTED", committed.Code);
            Assert.Equal("OPERATION_TIMEOUT", Assert.IsType<EngineException>(committed.InnerException).Code);
        }
    }

    [Fact]
    public void Reports_the_app_and_the_screen_title_as_a_location_that_is_not_a_URL()
    {
        Assert.Equal("com.apple.Preferences / General", Subject.ScreenLocation("com.apple.Preferences", "General"));
        Assert.Equal("com.apple.Preferences", Subject.ScreenLocation("com.apple.Preferences", null));
        Assert.Equal("General", Subject.ScreenLocation(null, "General"));
        Assert.Null(Subject.ScreenLocation(null, null));
        Assert.Equal("My App / Wi-Fi Settings", Subject.ScreenLocation("My App", " Wi-Fi  Settings "));

        // Two apps with a screen of the same name never share a location.
        Assert.NotEqual(
            Subject.ScreenLocation("com.apple.Preferences", "General"),
            Subject.ScreenLocation("com.example.other", "General")
        );

        // The harness applies its origin policy to anything that parses as a URL; a device location must not.
        Assert.False(
            Uri.TryCreate(Subject.ScreenLocation("com.apple.Preferences", "General"), UriKind.Absolute, out _)
        );
    }

    [Fact]
    public void Starts_each_swipe_drag_a_quarter_in_from_the_edge_the_content_comes_from_centred_on_the_other_axis()
    {
        var box = new Rect(0, 100, 200, 400);
        Assert.Equal([new Drag(100, 400, 0, -200)], Subject.SwipeDrags(box, ScrollDirection.Down, 0.5));
        Assert.Equal([new Drag(100, 200, 0, 200)], Subject.SwipeDrags(box, ScrollDirection.Up, 0.5));
        Assert.Equal([new Drag(150, 300, -100, 0)], Subject.SwipeDrags(box, ScrollDirection.Right, 0.5));
        Assert.Equal([new Drag(50, 300, 100, 0)], Subject.SwipeDrags(box, ScrollDirection.Left, 0.5));
    }

    [Fact]
    public void Drags_0_65_of_the_box_at_most_ending_a_tenth_from_the_far_edge_and_splits_a_longer_distance_into_equal_drags()
    {
        var box = new Rect(0, 100, 200, 400);
        Assert.Equal([new Drag(100, 400, 0, -260)], Subject.SwipeDrags(box, ScrollDirection.Down, 0.65));
        Assert.Equal(
            [new Drag(100, 400, 0, -200), new Drag(100, 400, 0, -200)],
            Subject.SwipeDrags(box, ScrollDirection.Down, 1)
        );
    }

    [Theory]
    [InlineData("caller cancels")]
    [InlineData("budget ends")]
    public async Task Aborts_the_call_in_flight_when_the_how_and_reports_the_partial_input(string how)
    {
        var time = new FakeTimeProvider();
        using var caller = new CancellationTokenSource();
        var budget = Budget("tap", 1_000, time, caller.Token);
        await budget.Send(_ => Ok(0));
        var signal = default(CancellationToken);
        var second = budget.Send(call =>
        {
            signal = call.Signal;
            var answer = new TaskCompletionSource<Envelope<int>>();
            call.Signal.Register(() =>
                answer.TrySetResult(Envelope<int>.Failed(new DriverFailure(DriverErrorCode.Cancelled, "covered")))
            );
            return answer.Task;
        });
        if (how == "caller cancels")
        {
            await caller.CancelAsync();
            var cancelled = await Assert.ThrowsAsync<DriverCallException>(() => second.WaitAsync(s_wait));
            Assert.Equal(DriverErrorCode.Cancelled, cancelled.Failure.Code);
        }
        else
        {
            time.Advance(TimeSpan.FromMilliseconds(1_000));
            var cut = await Assert.ThrowsAsync<EngineException>(() => second.WaitAsync(s_wait));
            Assert.Equal("ACTION_MAY_HAVE_COMMITTED", cut.Code);
        }

        Assert.True(signal.IsCancellationRequested);
        Assert.True(budget.HasSent);
    }

    // .NET-only: upstream's budgets are numbers of milliseconds, where an unlimited one is Infinity.
    [Fact]
    public async Task Never_spends_an_infinite_budget_on_a_read_or_an_input()
    {
        var time = new FakeTimeProvider();
        var budget = new InputBudget("tree", Timeout.InfiniteTimeSpan, static (_, _) => { }, time: time);
        time.Advance(TimeSpan.FromDays(1));
        Assert.Equal("tree", await budget.Read(_ => Ok("tree")));
        Assert.Equal(1, await budget.Send(_ => Ok(1), TimeSpan.FromHours(1).TotalMilliseconds));
        Assert.Equal(double.PositiveInfinity, budget.RemainingMs);
    }

    private static InputBudget Budget(
        string label,
        double timeoutMs,
        TimeProvider time,
        CancellationToken signal = default
    ) => new(label, TimeSpan.FromMilliseconds(timeoutMs), static (_, _) => { }, signal, time: time);

    private static Task<Envelope<T>> Ok<T>(T value) => Task.FromResult(Envelope<T>.Success(value));

    private static Task<Envelope<T>> Hung<T>() => new TaskCompletionSource<Envelope<T>>().Task;

    private static Task<Envelope<T>> Refusal<T>(DriverErrorCode code, bool delivered)
    {
        var failure = new DriverFailure(code, "covered");
        return Task.FromResult(Envelope<T>.Failed(delivered ? failure.AsDelivered() : failure));
    }
}
