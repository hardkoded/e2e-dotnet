// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosSim;
using CoreCall = E2E.MobileExperimental.Core.Call;

namespace E2E.MobileExperimental.Tests.Core.IosSim.Session;

/// <summary>Upstream's <c>ios_sim/session.rs</c> tests.</summary>
public sealed class SessionTests
{
    private static CoreCall Call(string label, int milliseconds) =>
        new(label, TimeSpan.FromMilliseconds(milliseconds), new CancelToken());

    [Fact]
    public void a_status_bar_is_shown_once_its_icons_are_in_place()
    {
        // The last frames an iPad drew after its status bar was set, in ms. One taken at the first pause was not yet the final one.
        uint[] drawn = [583, 596, 627, 645, 666, 762];
        uint? shown = null;
        for (uint now = 0; now < 5000; now++)
        {
            var before = drawn.Where(at => at <= now).ToArray();
            if (
                E2E.MobileExperimental.Core.IosSim.Session.ShowsStatusBar(
                    (ulong)before.Length,
                    TimeSpan.FromMilliseconds(now - before.LastOrDefault())
                )
            )
            {
                shown = now;
                break;
            }
        }

        Assert.True(shown is > 762 and < 1500, $"{shown}");
    }

    [Fact]
    public void a_fixed_status_bar_is_set_once_for_all_screenshots_and_freed_once()
    {
        var sent = new List<bool>();
        var bar = new E2E.MobileExperimental.Core.IosSim.Session.StatusBar(fixedBar => sent.Add(fixedBar));
        Assert.Equal(new[] { true, false }, new[] { bar.Fix(), bar.Fix() });
        Assert.Equal(new[] { true, false }, new[] { bar.Free(), bar.Free() });
        Assert.True(bar.Fix());
        bar.Dispose();
        Assert.Equal(new[] { true, false, true, false }, sent);

        var tries = 0;
        var failsOnce = new E2E.MobileExperimental.Core.IosSim.Session.StatusBar(_ =>
        {
            if (tries++ == 0)
            {
                throw new DriverFailureException(DriverFailure.Engine("no answer"));
            }
        })
        {
            Fixed = true,
        };
        Assert.NotNull(Record.Exception(() => failsOnce.Free()));
        Assert.True(failsOnce.Free());
        Assert.False(failsOnce.Free());
    }

    [Fact]
    public void shift_needs_a_hardware_keyboard_before_ios_27()
    {
        Assert.Equal(
            new[] { true, true, true, false, false },
            new[] { "18.6", "26.2", "26.5.1", "27.0", "28" }.Select(
                E2E.MobileExperimental.Core.IosSim.Session.DropsShift
            )
        );
    }

    private static Keyboards Emoji() => new(List: "(emoji)");

    /// <summary>The keyboards a device had, and what was put back so far. The first <paramref name="failures"/> tries fail.</summary>
    private static (
        E2E.MobileExperimental.Core.IosSim.Session.FirstKeyboards First,
        List<Keyboards> PutBack
    ) KeyboardsWithFailures(int failures)
    {
        var putBack = new List<Keyboards>();
        var tries = 0;
        var first = new E2E.MobileExperimental.Core.IosSim.Session.FirstKeyboards(
            (keyboards, _) =>
            {
                tries++;
                if (tries <= failures)
                {
                    throw new DriverFailureException(DriverFailure.Engine("no answer"));
                }

                putBack.Add(keyboards);
            }
        )
        {
            Saved = Emoji(),
        };
        return (first, putBack);
    }

    [Fact]
    public void keyboards_that_were_put_back_stay_so_and_a_failed_try_is_told_and_made_again()
    {
        var call = Call("close", 60_000);
        var (first, putBack) = KeyboardsWithFailures(0);
        first.Restore(call);
        first.Dispose();
        Assert.Equal(new[] { Emoji() }, putBack);
        var (failing, putBackAgain) = KeyboardsWithFailures(1);
        var failure = Assert.Throws<DriverFailureException>(() => failing.Restore(call));
        Assert.Equal("the keyboards the device had could not be put back: no answer", failure.Failure.Message);
        failing.Dispose();
        Assert.Single(putBackAgain);
    }

    [Fact]
    public async Task a_close_that_ends_behind_a_stuck_call_still_puts_the_keyboards_back_before_the_device_is_free()
    {
        var held = new Held();
        var putBack = Mpsc.Channel<int>(10);
        var firstKeyboards = new E2E.MobileExperimental.Core.IosSim.Session.FirstKeyboards(
            (_, _) => putBack.Sender.Send(held.Disposed ? 0 : 1)
        )
        {
            Saved = new Keyboards(),
        };
        using var worker = Worker<E2E.MobileExperimental.Core.IosSim.Session.FirstKeyboards>.Start(
            "test",
            new AtomicBool(),
            held,
            Call("close", 5000),
            _ => firstKeyboards
        );
        using var started = new ManualResetEventSlim();
        using var stuck = new ManualResetEventSlim();
        var cancel = new CancelToken();
        var stopper = Task.Run(() =>
        {
            Assert.True(started.Wait(TimeSpan.FromSeconds(5)), "the action starts");
            cancel.Cancel();
        });
        var actionCall = new CoreCall("action", TimeSpan.FromSeconds(5), cancel);
        var failure = Assert.Throws<DriverFailureException>(() => worker.Act(actionCall, (_, _) =>
            {
                started.Set();
                stuck.Wait();
                return true;
            }));
        Assert.Equal(DriverErrorCode.Cancelled, failure.Failure.Code);
        var closed = Assert.Throws<DriverFailureException>(() => worker.Read(Call("close", 30), (first, budget) =>
            {
                first.Restore(budget);
                return true;
            }));
        Assert.Equal(DriverErrorCode.Timeout, closed.Failure.Code);
        worker.Stop(TimeSpan.Zero);
        Assert.NotEqual(Mpsc.RecvKind.Received, putBack.Receiver.RecvTimeout(TimeSpan.Zero).Kind);
        stuck.Set();
        var received = putBack.Receiver.RecvTimeout(TimeSpan.FromSeconds(5));
        Assert.Equal((Mpsc.RecvKind.Received, 1), (received.Kind, received.Value));
        await stopper.WaitAsync(TimeSpan.FromSeconds(5));
        putBack.Sender.Dispose();
    }

    [Fact]
    public void a_device_that_turns_while_its_target_is_found_is_read_again()
    {
        var call = Call("tap", 60_000);
        // It turns once during a read that notices, and once during one that does not.
        var faces = new Queue<Orientation>([Orientation.LandscapeRight, Orientation.LandscapeRight]);
        Orientation Facing() => faces.Count > 0 ? faces.Dequeue() : Orientation.Portrait;
        var read = new List<Orientation>();
        var found = E2E.MobileExperimental.Core.IosSim.Session.FacingOneWay<Point>(call, Facing, orientation =>
        {
            read.Add(orientation);
            // The point is on the screen either way, so only the orientation tells that it is stale.
            return (read.Count > 1, new Point(200.0, 300.0));
        });
        Assert.Equal((Orientation.Portrait, new Point(200.0, 300.0)), found);
        Assert.Equal(new[] { Orientation.LandscapeRight, Orientation.LandscapeRight, Orientation.Portrait }, read);
    }

    private sealed class Held : IDisposable
    {
        public bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }
}
