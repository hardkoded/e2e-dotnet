// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Microsoft.Extensions.Time.Testing;
using WebDriverBiDi.Script;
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

        // Synchronize with the released path itself, not with elapsed time. First wait until the fake has written the visibility
        // response, then take one title read: responses are delivered in the order written, so that read is answered only after the
        // driver dispatched the visibility answer — which queues the released path's continuation. Two thread-pool markers queued
        // after that dispatch run only after that continuation (and, in the failing direction, after the activation it sends is
        // recorded by the fake). Without the hold's `late` flag the activation is recorded by then and the asserts below fail.
        var responsesBefore = fake.AllResponses.Count;
        asked.SetResult(
            FakeAnswer.Success("""{"type":"success","result":{"type":"string","value":"hidden"},"realm":"r"}""")
        );
        await Fake.WaitForAsync(() => fake.AllResponses.Count > responsesBefore);
        await tab.Driver.Script.EvaluateAsync(
            new EvaluateCommandParameters("document.title", new ContextTarget(tab.Context), false)
            {
                ResultOwnership = ResultOwnership.None,
            }
        );
        foreach (var _ in new[] { 1, 2 })
        {
            var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            ThreadPool.QueueUserWorkItem(_ => reached.TrySetResult());
            await reached.Task;
        }

        // The released continuation has no completion handle (upstream's test settles with a 20 ms macrotask because JS drains
        // microtasks before it; .NET has no such drain), so finally wait a bounded window for the activation itself: without the
        // hold's `late` flag it is recorded well inside this window (mutation-checked), with it nothing ever arrives.
        var window = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var timer = new Timer(_ => window.TrySetResult(), null, 2_000, Timeout.Infinite);
        var waiting = Fake.WaitForAsync(
            () => fake.AllSent.Skip(from).Any(each => each.Method == "browsingContext.activate"),
            2_000
        );
        if (await Task.WhenAny(waiting, window.Task) == waiting)
        {
            await waiting;
        }
        Assert.False(gestured);
        Assert.Empty(
            fake.AllSent.Skip(from)
                .Where(each => each.Method == "browsingContext.activate")
                .Select(each => FakePages.ContextOf(each))
        );
    }
}
