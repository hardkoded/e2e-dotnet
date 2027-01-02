// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using CoreCall = E2E.MobileExperimental.Core.Call;
using CorePlacement = E2E.MobileExperimental.Core.Placement;
using CoreSettle = E2E.MobileExperimental.Core.Settle;

namespace E2E.MobileExperimental.Tests.Core.Settle;

/// <summary>Upstream's <c>settle/tests.rs</c>.</summary>
public sealed class SettleTests
{
    private static readonly ViewportSize Viewport = new(400.0, 800.0);

    private static CoreCall CallWith(int ms) => new("tap", TimeSpan.FromMilliseconds(ms), new CancelToken());

    private static Rect Button(double x) => new(x, 700.0, 100.0, 44.0);

    private static Seen? Open(Rect rect) => new Seen(rect, Reach.Open);

    private static TimeSpan At(int ms) => TimeSpan.FromMilliseconds(ms);

    [Fact]
    public void Bounds_hold_still_after_two_equal_reads_far_enough_apart()
    {
        var tracker = new BoundsTracker(Viewport);
        Assert.Equal(CorePlacement.Moving, tracker.Observe(Open(Button(10.0)), At(0), At(0), false));
        // Both reads may be of one frame.
        Assert.Equal(CorePlacement.Moving, tracker.Observe(Open(Button(10.0)), At(5), At(5), false));
        Assert.Equal(CorePlacement.Moving, tracker.Observe(Open(Button(40.0)), At(40), At(40), false));
        // Less than half a point is rounding.
        Assert.Equal(CorePlacement.Still(Button(40.3)), tracker.Observe(Open(Button(40.3)), At(72), At(72), false));
        Assert.Equal(CorePlacement.Moving, tracker.Observe(null, At(80), At(80), false));
        // It went away, so it starts over.
        Assert.Equal(CorePlacement.Moving, tracker.Observe(Open(Button(40.0)), At(120), At(120), false));
        // The frames already proved it.
        Assert.Equal(
            CorePlacement.Still(Button(10.0)),
            new BoundsTracker(Viewport).Observe(Open(Button(10.0)), At(0), At(0), true)
        );
    }

    [Fact]
    public void The_time_a_read_takes_is_no_time_in_place()
    {
        var bounds = new BoundsTracker(Viewport);
        Assert.Equal(CorePlacement.Moving, bounds.Observe(Open(Button(10.0)), At(0), At(100), false));
        Assert.Equal(CorePlacement.Moving, bounds.Observe(Open(Button(10.0)), At(131), At(140), false));
        Assert.Equal(CorePlacement.Still(Button(10.0)), bounds.Observe(Open(Button(10.0)), At(132), At(140), false));
    }

    [Fact]
    public void A_row_that_creeps_to_a_stop_still_coasts_until_its_last_pixel()
    {
        var tracker = BoundsTracker.AfterFling(Viewport, At(3000));
        // The end of a gentle flick on an iPad, as it was read there.
        (int Ms, double X)[] tail =
        [
            (2302, 301.0),
            (2343, 300.5),
            (2387, 300.0),
            (2434, 299.5),
            (2486, 299.0),
            (2530, 299.0),
            (2580, 299.0),
        ];
        foreach (var (ms, x) in tail)
        {
            Assert.Equal((ms, CorePlacement.Moving), (ms, tracker.Observe(Open(Button(x)), At(ms), At(ms + 5), false)));
        }

        Assert.Equal(
            CorePlacement.Still(Button(299.0)),
            tracker.Observe(Open(Button(299.0)), At(2591), At(2596), false)
        );
        Assert.Equal(CorePlacement.Moving, tracker.Observe(Open(Button(10.0)), At(2968), At(2968), false));
        // What drifts now does so by itself.
        Assert.Equal(CorePlacement.Still(Button(10.3)), tracker.Observe(Open(Button(10.3)), At(3000), At(3000), false));
    }

    [Fact]
    public void An_element_a_tap_cannot_reach_never_counts_as_in_place()
    {
        foreach (var rect in new[] { Button(-90.0), Button(400.0), Button(10.0) with { Width = 0.0 } })
        {
            Assert.Equal(CorePlacement.OutOfReach, new BoundsTracker(Viewport).Observe(Open(rect), At(0), At(0), true));
        }
    }

    [Fact]
    public void An_element_that_never_gets_in_place_fails_with_the_reason()
    {
        static (DriverErrorCode, string) Fails(Func<Seen?> read)
        {
            var failure = Assert
                .Throws<DriverFailureException>(() =>
                    // Upstream gives 120 ms. A loaded macOS runner can take longer than that between two reads.
                    CoreSettle.WaitUntilInPlace(new BoundsTracker(Viewport), CallWith(2000), read)
                )
                .Failure;
            return (failure.Code, failure.Message);
        }

        var x = 0.0;
        Assert.Equal(
            (DriverErrorCode.ElementNotActionable, "tap: the element never stopped moving"),
            Fails(() => Open(Button(x += 3.0)))
        );
        Assert.Equal(
            (DriverErrorCode.ElementNotActionable, "tap: the element is off the screen"),
            Fails(() => Open(Button(-100.0)))
        );
        Assert.Equal((DriverErrorCode.ElementNotFound, "tap: the element is gone from the screen"), Fails(() => null));
        Assert.Equal(
            Button(10.0),
            CoreSettle.WaitUntilInPlace(new BoundsTracker(Viewport), CallWith(60_000), () => Open(Button(10.0)))
        );
    }

    [Fact]
    public void An_element_that_is_disabled_or_covered_is_waited_for_and_never_tapped()
    {
        static Seen? Shut(Reach reach) => new Seen(Button(10.0), reach);
        static DriverFailure Fails(int ms, Func<Seen?> read) =>
            Assert
                .Throws<DriverFailureException>(() =>
                    CoreSettle.WaitUntilInPlace(new BoundsTracker(Viewport), CallWith(ms), read)
                )
                .Failure;
        static Seen? OutOfTime() =>
            throw new DriverFailureException(new DriverFailure(DriverErrorCode.Timeout, "tap: out of time"));

        foreach (
            var (reach, why) in new[]
            {
                (Reach.Disabled, "the element is disabled"),
                (Reach.Covered, "something covers the element"),
                (Reach.Dropped, "the app takes no touches while its screen changes"),
            }
        )
        {
            Assert.Equal(
                CorePlacement.Blocked(reach),
                new BoundsTracker(Viewport).Observe(Shut(reach), At(0), At(0), true)
            );
            // Upstream gives 120 ms, which a loaded macOS runner can spend before the second read.
            var failure = Fails(2000, () => Shut(reach));
            Assert.Equal((DriverErrorCode.ElementNotActionable, false), (failure.Code, failure.Delivered));
            Assert.Contains(why, failure.Message, StringComparison.Ordinal);
        }

        // The call runs out inside a read, with one behind it.
        var first = true;
        var late = Fails(60_000, () =>
        {
            if (!first)
            {
                return OutOfTime();
            }

            first = false;
            return Shut(Reach.Covered);
        });
        Assert.Equal(
            (DriverErrorCode.ElementNotActionable, "tap: something covers the element"),
            (late.Code, late.Message)
        );
        // Nothing was seen.
        Assert.Equal(DriverErrorCode.Timeout, Fails(60_000, OutOfTime).Code);
        // The alert over it closes after a few reads.
        var reads = 0;
        Assert.Equal(
            Button(10.0),
            CoreSettle.WaitUntilInPlace(new BoundsTracker(Viewport), CallWith(60_000), () =>
                ++reads < 4 ? Shut(Reach.Covered) : Open(Button(10.0))
            )
        );
        Assert.True(reads >= 4);
    }
}
