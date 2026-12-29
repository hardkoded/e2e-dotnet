// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;

namespace E2E.MobileExperimental.Tests.Driver;

/// <summary>
/// The two <c>driver.test.ts</c> tests that send input through the engine. The harness's fake driver takes the native addon's place and
/// records the signal its call ran under, so a cancelled input reaches it through the surface path.
/// </summary>
public sealed class DriverInputTests : HarnessTestBase
{
    [Theory]
    [InlineData("caller abort")]
    [InlineData("input deadline")]
    [InlineData("keyboard dismiss abort")]
    [SlopwatchSuppress("SW003", "As upstream: the hung call resolves when its signal is cancelled")]
    public async Task Cancels_input_pending_in_the_driver_after(string reason)
    {
        var clock = new TestClock();
        var h = NewHarness(
            new HarnessOptions
            {
                Platform = Platform.Ios,
                Transition = 0,
                SkipSettle = true,
                Time = clock,
            }
        );
        await h.OpenHandleAsync();
        clock.ManualTimers = true;
        try
        {
            using var controller = new CancellationTokenSource();
            var given = Harness.Operation(controller.Token, reason == "input deadline" ? 100 : 30_000);
            var method = reason == "keyboard dismiss abort" ? "dismissKeyboard" : "tap";
            var started = new Deferred();
            h.Fake.RespondAsync(method, async args =>
            {
                started.Resolve();
                try
                {
                    await Task.Delay(Timeout.Infinite, args.Call.Signal);
                }
#pragma warning disable CA1031 // As upstream's hung native call, which resolves when cancelled.
                catch (OperationCanceledException) { }
#pragma warning restore CA1031
                return null;
            });
            var target = (await h.Handle.Locate!(EngineHelpers.TestIdQuery("ABOUT"), given))[0];
            var sending =
                method == "tap"
                    ? h.Handle.Perform!(target.Ref, new LocatorAction.Tap(), given)
                    : h.Handle.Keyboard!.Dismiss!(given);
            var rejected = Assert.ThrowsAsync<EngineException>(() => sending);
            await started.Promise.WaitAsync(TimeSpan.FromSeconds(5));
            if (reason == "input deadline")
            {
                clock.Advance(250);
            }
            else
            {
                controller.Cancel();
            }

            var error = await rejected;
            Assert.Equal(reason == "input deadline" ? "ACTION_MAY_HAVE_COMMITTED" : "CANCELLED", error.Code);
            var sent = h.Fake.Calls.Where(call => call.Method == method).ToList();
            var call = Assert.Single(sent);
            Assert.True(call.Signal.IsCancellationRequested);
        }
        finally
        {
            clock.ManualTimers = false;
        }
    }

    [Fact]
    [SlopwatchSuppress("SW003", "As upstream: the hung call resolves when its signal is cancelled")]
    public async Task Cancels_a_hardware_button_press_still_pending_when_the_input_budget_runs_out()
    {
        var clock = new TestClock();
        var h = NewHarness(
            new HarnessOptions
            {
                Platform = Platform.Android,
                Transition = 0,
                SkipSettle = true,
                Time = clock,
            }
        );
        h.Fake.Respond("snapshot", () => ScreenHelpers.AndroidIdSnapshot);
        await h.OpenHandleAsync();
        clock.ManualTimers = true;
        try
        {
            var started = new Deferred();
            h.Fake.RespondAsync("pressButton", async args =>
            {
                started.Resolve();
                try
                {
                    await Task.Delay(Timeout.Infinite, args.Call.Signal);
                }
#pragma warning disable CA1031 // As upstream's hung native call, which resolves when cancelled.
                catch (OperationCanceledException) { }
#pragma warning restore CA1031
                return null;
            });
            var device = EngineHelpers.ContextOn(h.Handle, new TestStepFactory(() => Harness.TestCall(timeoutMs: 100)));
            var pressing = device.PressButtonAsync(HardwareButton.Power);
            var rejected = Assert.ThrowsAsync<EngineException>(() => pressing);
            await started.Promise.WaitAsync(TimeSpan.FromSeconds(5));
            clock.Advance(250);
            var error = await rejected;
            Assert.Equal("ACTION_MAY_HAVE_COMMITTED", error.Code);
            var call = Assert.Single(h.Fake.Calls, item => item.Method == "pressButton");
            Assert.True(call.Signal.IsCancellationRequested);
        }
        finally
        {
            clock.ManualTimers = false;
        }
    }
}
