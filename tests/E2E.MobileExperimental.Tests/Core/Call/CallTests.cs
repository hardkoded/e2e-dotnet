// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using CoreCall = E2E.MobileExperimental.Core.Call;

namespace E2E.MobileExperimental.Tests.Core.Call;

/// <summary>Upstream's <c>call.rs</c> tests.</summary>
public sealed class CallTests
{
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(60);

    [Fact]
    public async Task A_cancel_ends_a_wait_long_before_its_time()
    {
        var token = new CancelToken();
        var call = new CoreCall("tap", Long, token);
        var waiting = Task.Run(() =>
        {
            var started = CoreCall.Now;
            var failure = Record.Exception(() => call.Wait(Long));
            return (Failure: failure, Took: CoreCall.Now - started);
        });
        token.Cancel();
        var (failure, took) = await waiting;
        Assert.Equal(DriverErrorCode.Cancelled, Assert.IsType<DriverFailureException>(failure).Failure.Code);
        Assert.True(took < TimeSpan.FromSeconds(30));
    }

    [Fact]
    public void A_wait_past_the_deadline_is_a_timeout_that_delivered_nothing()
    {
        var call = new CoreCall("snapshot", TimeSpan.Zero, new CancelToken());
        var failure = Assert.Throws<DriverFailureException>(() => call.Wait(Long)).Failure;
        Assert.Equal((DriverErrorCode.Timeout, false), (failure.Code, failure.Delivered));
        Assert.Equal("snapshot ran out of time", failure.Message);
    }

    [Fact]
    public void A_look_is_taken_once_with_no_time_and_again_until_it_answers()
    {
        var call = new CoreCall("home", Long, new CancelToken());
        var looks = 0;
        string? Look(int answersAt) => ++looks >= answersAt ? $"{looks}" : null;
        Assert.Null(call.Until(TimeSpan.Zero, Long, () => Look(2)));
        Assert.Equal("4", call.Until(Long, TimeSpan.Zero, () => Look(4)));
        var failed = Assert.Throws<DriverFailureException>(() =>
            call.Until<string>(Long, TimeSpan.Zero, () =>
                throw new DriverFailureException(DriverFailure.Engine("lost"))
            )
        );
        Assert.Equal("lost", failed.Message);
    }

    [Fact]
    public void A_gap_longer_than_the_limit_ends_with_it_and_a_last_look()
    {
        var call = new CoreCall("home", Long, new CancelToken());
        var (started, looks) = (CoreCall.Now, 0);
        Assert.Equal("", call.Until(TimeSpan.FromMilliseconds(20), Long, () => ++looks == 2 ? "" : null));
        Assert.True(CoreCall.Now - started < TimeSpan.FromSeconds(30));
    }

    [Fact]
    public void Cleaning_up_outlives_a_cancel_and_a_shorter_call_does_not()
    {
        var call = new CoreCall("home", Long, new CancelToken());
        var (cleanup, capped) = (call.Cleanup(TimeSpan.FromSeconds(5)), call.Capped(TimeSpan.FromSeconds(5)));
        Assert.True(capped.Remaining <= TimeSpan.FromSeconds(5));
        Assert.True(call.Capped(TimeSpan.FromSeconds(600)).Remaining <= Long);
        call.Token.Cancel();
        cleanup.Check();
        Assert.Equal(DriverErrorCode.Cancelled, Assert.Throws<DriverFailureException>(capped.Check).Failure.Code);
    }
}
