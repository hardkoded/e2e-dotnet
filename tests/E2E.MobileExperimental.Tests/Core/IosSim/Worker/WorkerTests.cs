// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosSim;
using CoreCall = E2E.MobileExperimental.Core.Call;
using CoreWorker = E2E.MobileExperimental.Core.IosSim.Worker;

namespace E2E.MobileExperimental.Tests.Core.IosSim.Worker;

/// <summary>Upstream's <c>ios_sim/worker.rs</c> tests.</summary>
public sealed class WorkerTests
{
    private static CoreCall Call(int milliseconds) =>
        new("tap", TimeSpan.FromMilliseconds(milliseconds), new CancelToken());

    private static Worker<AtomicBool> Start(AtomicBool touched) =>
        Worker<AtomicBool>.Start("test", touched, null, Call(5000), _ => touched);

    private static DriverFailure Fails<T>(Func<T> step) =>
        Assert.Throws<DriverFailureException>(() => _ = step()).Failure;

    [Fact]
    public void a_failure_is_delivered_only_after_the_device_was_touched()
    {
        using var worker = Start(new AtomicBool());
        bool Refused(bool touch) => Fails(() => worker.Act<bool>(Call(5000), (touched, _) =>
                {
                    touched.Store(touch);
                    throw new DriverFailureException(DriverFailure.Engine("refused"));
                })).Delivered;

        Assert.True(Refused(true));
        // The first call's touch does not stick to the next one.
        Assert.False(Refused(false));
    }

    [Fact]
    public void a_stuck_call_ends_with_its_budget_and_the_next_one_never_starts()
    {
        using var worker = Start(new AtomicBool());
        using var release = new ManualResetEventSlim();
        var failure = Fails(() => worker.Act(Call(30), (_, _) =>
            {
                release.Wait();
                return true;
            }));
        Assert.Equal((DriverErrorCode.Timeout, true), (failure.Code, failure.Delivered));
        var late = Fails(() => worker.Act(Call(30), (_, _) => true));
        Assert.Equal((DriverErrorCode.Timeout, false), (late.Code, late.Delivered));
        release.Set();
        Assert.True(worker.Read(Call(5000), (_, _) => true), "the thread is free again");
    }

    [Fact]
    public void a_change_counts_from_its_start_and_is_not_made_for_a_call_that_ended()
    {
        using var worker = Start(new AtomicBool());
        bool Failing(params DriverErrorCode?[] codes) => Fails(() => worker.Act(Call(5000), (touched, call) =>
                {
                    foreach (var code in codes)
                    {
                        CoreWorker.Change(touched, call, () =>
                        {
                            if (code is { } refused)
                            {
                                throw new DriverFailureException(new DriverFailure(refused, "refused"));
                            }
                        });
                    }

                    return true;
                })).Delivered;

        Assert.True(Failing(DriverErrorCode.EngineFailure), "it may have been made");
        Assert.False(Failing(DriverErrorCode.AppNotInstalled));
        Assert.True(Failing(null, DriverErrorCode.UnsupportedCapability), "the first of two was made");

        // A permission can be several of the simulator's, and a cancel comes between two.
        var token = new CancelToken();
        var cancelled = new CoreCall("setPermission", TimeSpan.FromSeconds(5), token);
        var wasSet = new List<int>();
        var failure = Fails(() => worker.Act(cancelled, (touched, call) =>
            {
                foreach (var service in (int[])[1, 2])
                {
                    CoreWorker.Change(touched, call, () =>
                    {
                        wasSet.Add(service);
                        token.Cancel();
                    });
                }

                return true;
            }));
        Assert.Equal((DriverErrorCode.Cancelled, true), (failure.Code, failure.Delivered));
        Assert.Equal([1], wasSet);
    }

    [Fact]
    public void a_stuck_call_keeps_the_device_after_its_session_and_changes_nothing_once_it_goes_on()
    {
        using var device = new Held();
        var worker = Worker<object>.Start("test", new AtomicBool(), device, Call(5000), _ => new object());
        using var found = new ManualResetEventSlim();
        var removed = false;
        var token = new CancelToken();
        var started = new CoreCall("uninstallApp", TimeSpan.FromSeconds(5), token);
        var stuck = Fails(() => worker.Act(started, (_, call) =>
            {
                // Cancelled from inside the work, so the call has started when its caller gives up.
                token.Cancel();
                found.Wait();
                CoreWorker.Change(new AtomicBool(), call, () => removed = true);
                return true;
            }));
        Assert.Equal(DriverErrorCode.Cancelled, stuck.Code);
        worker.Stop(TimeSpan.Zero);
        Assert.False(device.Disposed, "no other session may have the device yet");
        found.Set();
        // Upstream waits 5 s. A stalled macOS runner can take longer to run the thread.
        Assert.True(worker.Ended.Wait(TimeSpan.FromSeconds(30)), "the thread ends");
        Assert.True(device.Disposed);
        Assert.False(removed, "the app is still there");
    }

    [Fact]
    public void a_panic_reaches_the_caller()
    {
        using var worker = Start(new AtomicBool());
        var caught = Assert.Throws<InvalidOperationException>(() =>
            worker.Read<bool>(Call(5000), (_, _) => throw new InvalidOperationException("a bug"))
        );
        Assert.Equal("a bug", caught.Message);
    }

    private sealed class Held : IDisposable
    {
        public bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }
}
