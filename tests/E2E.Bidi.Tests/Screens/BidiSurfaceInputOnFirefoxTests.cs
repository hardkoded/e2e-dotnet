// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Extensions.Time.Testing;
using BrowserName = E2E.Bidi.Install.BrowserName;
using Fake = E2E.Bidi.Tests.FakeBrowserSession;

namespace E2E.Bidi.Tests.Screens;

/// <summary>
/// Ported from <c>describe('BidiSurface input on Firefox')</c> in upstream's <c>packages/bidi/tests/unit/screens.test.ts</c>. Only the case
/// upstream's page-library change (tester-army/e2e#2834) added is ported here, and only in part (see the case); the describe's remaining
/// cases are the screens unit tests of tester-army/e2e#2689 (#3146), not yet ported.
/// </summary>
public sealed class BidiSurfaceInputOnFirefoxTests
{
    // A timer can fire a millisecond before the clock reaches the deadline it was set for: the step has ended once its timer fired,
    // whatever the clock says. Partial: upstream freezes `Date.now` and drives the step through `surface.pressKey`; the surface's budget
    // reads the system clock here, so the step is driven through `Foreground.HoldAsync` itself, on a budget whose clock is a
    // `FakeTimeProvider` that never advances. The timer still fires in real time, so the step ends while its deadline clock still reads
    // before expiry (`Budget.Live()` stays true) and only the hold's `late` flag keeps the released visibility answer from moving the
    // front. Removing that flag fails this test.
    [Fact]
    public async Task Partial_Moves_no_front_for_a_step_whose_timer_fired_before_the_clock_reached_its_deadline()
    {
        var fake = await Fake.StartAsync(BrowserName.Firefox);
        FakePages.WithPages(fake);
        var foreground = new Foreground(frontTakesInput: true);
        var forwardStarted = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
        foreground.ForwardStartedForTest = forward => forwardStarted.TrySetResult(forward);
        var tab = new global::E2E.Bidi.Tab(fake.Driver, "tab2");
        var asked = new TaskCompletionSource<FakeAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        fake.Answers["script.evaluate"] = async parameters =>
        {
            if (
                FakePages.ContextOf(parameters) == tab.Context
                && parameters.GetProperty("expression").GetString() == "document.visibilityState"
            )
            {
                return await asked.Task.ConfigureAwait(false);
            }

            return FakeAnswer.Success(
                $$"""{"type":"success","result":{"type":"string","value":"title of {{tab.Context}}"},"realm":"r"}"""
            );
        };
        using var budget = new global::E2E.Bidi.Budget(
            Fake.Operation(50),
            "press key",
            new FakeTimeProvider(DateTimeOffset.UnixEpoch)
        );
        var from = fake.AllSent.Count;
        var gestured = false;
        var hold = foreground.HoldAsync(
            tab,
            () => true,
            budget,
            () => tab,
            () =>
            {
                gestured = true;
                return Task.FromResult(true);
            }
        );

        var failure = await Assert.ThrowsAsync<EngineException>(() => hold);
        Assert.Equal("OPERATION_TIMEOUT", failure.Code);

        // The step ended by its timer, but its deadline clock has not reached the deadline: it is the hold's `late`, not the budget,
        // that now stands between the answer and the front.
        Assert.True(budget.Live());

        // The hold abandoned its forward task when the timer fired, and upstream's test settles that path with a macrotask because
        // JS drains microtasks before it; .NET has no such drain, so await the task itself through the seam: it completes only once
        // the released path has run its sendable check (and, without the `late` flag, sent the activation the asserts below catch).
        var forward = await forwardStarted.Task;
        asked.SetResult(
            FakeAnswer.Success("""{"type":"success","result":{"type":"string","value":"hidden"},"realm":"r"}""")
        );
        await forward;
        Assert.False(gestured);
        Assert.Empty(
            fake.AllSent.Skip(from)
                .Where(each => each.Method == "browsingContext.activate")
                .Select(each => FakePages.ContextOf(each))
        );
    }
}
