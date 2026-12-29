// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;

namespace E2E.MobileExperimental.Tests.Errors;

/// <summary>Upstream's <c>describe('driver failures through the engine')</c> of <c>errors.test.ts</c>.</summary>
public sealed class DriverFailuresThroughTheEngineTests : HarnessTestBase
{
    private static readonly string Where = $"(session e2e-run_1-{Harness.IosTarget}-0 on iPhone 17)";

    [Fact]
    public async Task Names_the_session_and_device_when_a_node_action_or_the_screen_scroll_fails_and_sends_neither_again()
    {
        var h = NewHarness(new HarnessOptions { Device = ["iPhone 17"] });
        await h.OpenHandleAsync();
        var screen = await EngineHelpers.ScreenRootOf(h);
        var about = EngineHelpers.Named(screen, "About");
        Refusal Refuse() => new(DriverErrorCode.EngineFailure, "the runner is busy");
        h.Fake.Respond("tap", () => throw Refuse());
        h.Fake.Respond("swipe", () => throw Refuse());
        var tapError = await Assert.ThrowsAsync<EngineException>(() =>
            h.Handle.Perform!(about.Ref, new LocatorAction.Tap(), Harness.Operation())
        );
        Assert.Equal("ENGINE_FAILURE", tapError.Code);
        Assert.False(tapError.Retryable);
        Assert.Equal($"perform tap failed {Where}: the runner is busy", tapError.Message);
        var swipeError = await Assert.ThrowsAsync<EngineException>(() =>
            h.Handle.Perform!(
                screen.Ref,
                new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
                Harness.Operation()
            )
        );
        Assert.Equal("ENGINE_FAILURE", swipeError.Code);
        Assert.Contains($"{Where}: the runner is busy", swipeError.Message, StringComparison.Ordinal);
        Assert.Single(h.Fake.Of("tap"));
        Assert.Single(h.Fake.Of("swipe"));
    }

    [Fact]
    public async Task Reads_a_failed_observation_once()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        foreach (
            var refusal in new[]
            {
                FakeDriver.Unreadable(),
                new Refusal(DriverErrorCode.EngineFailure, "the runner is busy"),
            }
        )
        {
            var fixedRefusal = refusal;
            h.Fake.Respond("snapshot", () => throw fixedRefusal);
            var before = h.Fake.Calls.Count;
            var error = await Assert.ThrowsAsync<EngineException>(() =>
                h.Handle.Observe!(new ObserveOptions(), Harness.Operation())
            );
            Assert.Equal("ENGINE_FAILURE", error.Code);
            Assert.Equal($"snapshot failed {Where}: {fixedRefusal.Message}", error.Message);
            Assert.Equal(["snapshot"], h.Fake.Methods(before));
        }
    }
}
