// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Tests.TraceReplay;
using static E2E.Tests.StepCache.StepCacheHarness;

namespace E2E.Tests.StepCache;

/// <summary>Upstream's <c>describe('destination path settling')</c> of <c>step-cache.test.ts</c>.</summary>
public sealed class DestinationPathSettlingTests
{
    [Fact]
    public async Task Allows_an_issued_number_in_a_verified_mobile_title_only_on_the_recorded_app()
    {
        const string EndPath = "com.example / Order #4821";
        Task<StepVerdict?> Replay(string path, string text, string? startPath = null)
        {
            startPath ??= "com.example / Cart";
            return MakeSession(
                    EntryContext(
                        startPath: startPath,
                        endPath: EndPath,
                        verify:
                        [
                            new ReplayCheck
                            {
                                Role = "heading",
                                Check = "pattern",
                                Expected = "Order #{integer}",
                            },
                        ]
                    ),
                    MakeHost([startPath, path], [], [SavedMarker with { Role = "heading", Text = text }])
                )
                .BeginAsync();
        }

        Assert.Equal(StepVerdictStatus.Passed, (await Replay("com.example / Order #4822", "Order #4822"))?.Status);
        Assert.Null(await Replay("com.other / Order #4822", "Order #4822"));
        Assert.Null(await Replay("com.example / Order #4822", "Order #4822", EndPath));
        Assert.Null(await Replay("com.example / Order #4822", "Order #4823"));
        Assert.Null(await Replay("com.example / Order #4822", "Order cancelled"));
    }

    [Fact]
    public async Task Polls_for_a_late_destination_up_to_the_assertion_timeout_and_respects_a_tighter_step_budget()
    {
        StepHost HostFor(AutoAdvanceClock clock, double arrivesMs, int remainingMs)
        {
            var start = clock.GetUtcNow();
            var host = MakeHost(clock, []);
            host.Capture = _ =>
            {
                var elapsed = (clock.GetUtcNow() - start).TotalMilliseconds;
                return new Observation
                {
                    Route = elapsed < arrivesMs ? "/pricing" : "/customers",
                    Roots = elapsed < arrivesMs ? [] : [SavedMarker],
                };
            };
            host.Remaining = remainingMs;
            return host;
        }

        var arrivedClock = new AutoAdvanceClock();
        var arrived = await MakeSession(
                EntryContext(endPath: "/customers"),
                HostFor(arrivedClock, 8_000, 60_000),
                assertionTimeout: TimeSpan.FromSeconds(9)
            )
            .BeginAsync();
        Assert.Equal(StepVerdictStatus.Passed, arrived?.Status);
        Assert.Contains("zero-turn", arrived?.Summary, StringComparison.Ordinal);

        var neverClock = new AutoAdvanceClock();
        var neverHost = HostFor(neverClock, double.PositiveInfinity, 60_000);
        var neverStart = neverClock.GetUtcNow();
        var timedOut = MakeSession(EntryContext(endPath: "/customers"), neverHost);
        Assert.Null(await timedOut.BeginAsync());
        Assert.Equal(ReplayHandOffReason.EndMismatch, timedOut.ReplayedPrefix?.StopReason);
        Assert.Equal(TimeSpan.FromSeconds(5), neverClock.GetUtcNow() - neverStart);

        var tightClock = new AutoAdvanceClock();
        var tightHost = HostFor(tightClock, double.PositiveInfinity, 250);
        var tightStart = tightClock.GetUtcNow();
        var tight = MakeSession(EntryContext(endPath: "/customers"), tightHost);
        Assert.Null(await tight.BeginAsync());
        Assert.Equal(ReplayHandOffReason.EndMismatch, tight.ReplayedPrefix?.StopReason);
        Assert.True(tightClock.GetUtcNow() - tightStart < TimeSpan.FromSeconds(1));
    }
}
