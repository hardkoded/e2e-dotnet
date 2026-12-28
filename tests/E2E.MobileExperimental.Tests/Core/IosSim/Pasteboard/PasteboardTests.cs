// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosSim;
using CoreCall = E2E.MobileExperimental.Core.Call;
using CorePasteboard = E2E.MobileExperimental.Core.IosSim.Pasteboard;

namespace E2E.MobileExperimental.Tests.Core.IosSim.Pasteboard;

/// <summary>Upstream's <c>ios_sim/pasteboard.rs</c> tests.</summary>
public sealed class PasteboardTests
{
    [Fact]
    public void a_text_that_was_pushed_counts_although_reading_it_back_was_cancelled()
    {
        var (touched, token, pushed) = (new AtomicBool(), new CancelToken(), 0);
        var call = new CoreCall("writeClipboard", TimeSpan.FromSeconds(60), token);
        var link = 0;
        var cancelled = Assert.Throws<DriverFailureException>(() =>
            CorePasteboard.PushUntilTaken(
                ref link,
                () => 0,
                touched,
                call,
                _ => pushed++,
                _ =>
                {
                    token.Cancel();
                    return false;
                }
            )
        );
        Assert.Equal(DriverErrorCode.Cancelled, cancelled.Failure.Code);
        Assert.Equal((true, 1), (touched.Load(), pushed)); // and it is not pushed again
    }

    [Fact]
    public void a_text_that_a_broken_link_lost_goes_over_a_new_one()
    {
        var (touched, opened, pushed) = (new AtomicBool(), 0, new List<int>());
        var call = new CoreCall("writeClipboard", TimeSpan.FromSeconds(60), new CancelToken());
        int Renew() => ++opened;
        void Push(int link) => pushed.Add(link);
        var link = 0;
        // The second link works.
        CorePasteboard.PushUntilTaken(ref link, Renew, touched, call, Push, current => current == 1);
        Assert.Equal((1, "0,1"), (link, string.Join(",", pushed))); // and it is kept for the next call
        pushed.Clear();
        Assert.Throws<DriverFailureException>(() =>
            CorePasteboard.PushUntilTaken(ref link, Renew, touched, call, Push, _ => false)
        );
        Assert.Equal([1, 2, 3], pushed);
    }
}
