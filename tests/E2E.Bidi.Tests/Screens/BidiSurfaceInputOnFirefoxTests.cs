// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using BrowserName = E2E.Bidi.Install.BrowserName;

namespace E2E.Bidi.Tests.Screens;

/// <summary>
/// Ported from <c>describe('BidiSurface input on Firefox')</c> in upstream's <c>packages/bidi/tests/unit/screens.test.ts</c>. Only the case
/// upstream's page-library change (tester-army/e2e#2834) added is ported here; the describe's remaining cases are the screens unit tests
/// of tester-army/e2e#2689 (#3146), not yet ported.
/// </summary>
public sealed class BidiSurfaceInputOnFirefoxTests
{
    // A timer can fire a millisecond before the clock reaches the deadline it was set for: the step has ended once its timer fired,
    // whatever the clock says. .NET-only: upstream freezes `Date.now` so its 50 ms timer fires while the clock still reads before the
    // deadline; here the visibility answer is simply resolved after the step's own timeout has fired, which is the same door: the
    // answer arrives once the step ended, and must move no front.
    [Fact]
    public async Task Moves_no_front_for_a_step_whose_timer_fired_before_the_clock_reached_its_deadline()
    {
        var (fake, surface, second, _, other) = await FakePages.WithTwoTabsAsync(BrowserName.Firefox);
        var visibility = fake.Answers["script.evaluate"];
        var asked = new TaskCompletionSource<FakeAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        fake.Answers["script.evaluate"] = parameters =>
            FakePages.ContextOf(parameters) == other
            && parameters.GetProperty("expression").GetString() == "document.visibilityState"
                ? asked.Task
                : visibility(parameters);
        var from = fake.AllSent.Count;

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            surface.PressKeyAsync("Enter", FakeBrowserSession.Operation(50, second.Id))
        );
        Assert.Equal("OPERATION_TIMEOUT", failure.Code);

        asked.SetResult(
            FakeAnswer.Success("""{"type":"success","result":{"type":"string","value":"hidden"},"realm":"r"}""")
        );
        await Task.Delay(50);
        Assert.Empty(
            fake.AllSent.Skip(from)
                .Where(each => each.Method == "browsingContext.activate")
                .Select(each => FakePages.ContextOf(each))
        );
        await surface.DisposeAsync(FakeBrowserSession.Cleanup);
    }
}
