// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.EngineDevice.EngineDeviceHelpers;
using Rect = E2E.MobileExperimental.Core.Rect;
using ViewportSize = E2E.MobileExperimental.Core.ViewportSize;

namespace E2E.MobileExperimental.Tests.EngineDevice;

/// <summary>
/// Upstream's <c>describe('viewport')</c> under <c>describe('context device members')</c> of
/// <c>packages/mobile-experimental/tests/unit/engine-device.test.ts</c>.
/// </summary>
public sealed class ContextDeviceMembersViewportTests : HarnessTestBase
{
    private readonly RecordedExtensions _extensions = new();

    private static ScreenFixture SettingsWithViewport(double width, double height) =>
        ScreenHelpers.SettingsSnapshot with
        {
            Viewport = new ViewportSize(width, height),
        };

    [Fact]
    public async Task Reads_the_iOS_viewport_without_pixels_preserves_fractional_points_isolates_the_returned_object_and_follows_rotation()
    {
        var h = NewHarness();
        h.Fake.Respond("snapshot", () => SettingsWithViewport(507.5, 694.5));
        await h.OpenHandleAsync();
        var screen = _extensions.ScreenFor(h);
        var before = h.Fake.Calls.Count;

        var portrait = await screen.ViewportAsync();
        Assert.Equal(new ViewportSize(507.5, 694.5), portrait);
        Assert.Equal("screen.viewport", _extensions.Steps["screen.viewport"].Name);
        Assert.Equal(["snapshot"], h.Fake.Methods(before));

        // A readonly record struct is copied on return, so there is no shared object to mutate (upstream's Object.assign).
        var mutated = new ViewportSize(1, 1);
        Assert.Equal(new ViewportSize(1, 1), mutated);
        Assert.Equal(new ViewportSize(507.5, 694.5), await screen.ViewportAsync());

        await _extensions.ContextFor(h).SetOrientationAsync(DeviceOrientation.LandscapeLeft);
        h.Fake.Respond("snapshot", () => SettingsWithViewport(694.5, 507.5));
        Assert.Equal(new ViewportSize(694.5, 507.5), await screen.ViewportAsync());
        Assert.DoesNotContain("screenshot", h.Fake.Methods());
    }

    [Fact]
    public async Task Reads_the_Android_viewport_in_whole_dp_without_pixels_and_adopts_a_rotated_window_that_omits_a_system_bar()
    {
        var h = NewHarness(new HarnessOptions { Platform = Platform.Android });
        static ScreenFixture Window(double width, double height) =>
            ScreenHelpers.SettingsSnapshot with
            {
                Nodes = [new Node("android.widget.FrameLayout") { Depth = 0, Rect = new Rect(0, 0, width, height) }],
                Viewport = new ViewportSize(width, height),
            };
        h.Fake.Respond("snapshot", () => Window(1080 / 2.625, 2400 / 2.625));
        await h.OpenHandleAsync();
        var screen = _extensions.ScreenFor(h);
        var before = h.Fake.Calls.Count;

        Assert.Equal(new ViewportSize(411, 914), await screen.ViewportAsync());
        Assert.Equal(["snapshot"], h.Fake.Methods(before));

        h.Fake.Respond("snapshot", () => Window(914, 387));
        Assert.Equal(new ViewportSize(914, 387), await screen.ViewportAsync());
    }

    [Fact]
    public async Task Bounds_the_read_by_the_current_action_budget_read_again_per_call()
    {
        var clock = new TestClock { ManualTimers = true };
        var h = NewHarness(new HarnessOptions { Time = clock });
        await h.OpenHandleAsync();
        var firstDelay = new Deferred();
        var secondDelay = new Deferred();
        var reads = 0;
        h.Fake.RespondAsync("snapshot", async () =>
        {
            var delay = Task.Delay(TimeSpan.FromMilliseconds(120), clock, CancellationToken.None);
            reads += 1;
            (reads == 1 ? firstDelay : secondDelay).Resolve();
            await delay;
            return ScreenHelpers.SettingsSnapshot;
        });
        var timeoutMs = 100;
        var screen = _extensions.ScreenFor(h, () => Harness.TestCall(timeoutMs: timeoutMs));
        var timedOut = screen.ViewportAsync();
        await firstDelay.Promise;
        clock.Advance(100);
        var error = await Assert.ThrowsAsync<EngineException>(() => timedOut);
        Assert.Equal("OPERATION_TIMEOUT", error.Code);
        Assert.Contains("screen.viewport", error.Message, StringComparison.Ordinal);
        clock.Advance(20);

        timeoutMs = 200;
        var next = screen.ViewportAsync();
        await secondDelay.Promise;
        clock.Advance(120);
        Assert.Equal(new ViewportSize(390, 844), await next);
    }

    [Fact]
    public async Task Cancels_a_pending_read_and_follows_the_same_fixture_into_a_fresh_teardown_signal()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        using var firstController = new CancellationTokenSource();
        var controller = firstController;
        var release = new Deferred();
        var started = new Deferred();
        h.Fake.RespondAsync("snapshot", async () =>
        {
            started.Resolve();
            await release.Promise;
            return ScreenHelpers.SettingsSnapshot;
        });
        var screen = _extensions.ScreenFor(h, () => Harness.TestCall(controller.Token, 5_000));
        var cancelled = screen.ViewportAsync();
        await started.Promise;
        await controller.CancelAsync();
        var error = await Assert.ThrowsAsync<EngineException>(() => cancelled);
        Assert.Equal("CANCELLED", error.Code);
        release.Resolve();
        var before = h.Fake.Calls.Count;
        var again = await Assert.ThrowsAsync<EngineException>(() => screen.ViewportAsync());
        Assert.Equal("CANCELLED", again.Code);
        Assert.Equal(before, h.Fake.Calls.Count);

        using var secondController = new CancellationTokenSource();
        controller = secondController;
        h.Fake.Respond("snapshot", ScreenHelpers.SettingsSnapshot);
        Assert.Equal(new ViewportSize(390, 844), await screen.ViewportAsync());
    }

    [Fact]
    public async Task Does_not_start_a_new_transition_wait_for_controls_that_appear_after_the_read()
    {
        var clock = new TestClock { ManualTimers = true };
        var h = NewHarness(new HarnessOptions { Transition = 120, Time = clock });
        await h.OpenHandleAsync();
        await EngineHelpers.Observed(h, "Back");
        clock.Advance(150);
        var startedAt = clock.GetUtcNow();
        await DrivenAsync(_extensions.ScreenFor(h).ViewportAsync(), clock, stepMs: 1);
        h.Fake.Respond(
            "snapshot",
            ScreenHelpers.SettingsSnapshot with
            {
                Nodes = [.. ScreenHelpers.SettingsNodes, Submit()],
            }
        );
        var submit = await EngineHelpers.Observed(h, "Submit");
        await DrivenAsync(h.Handle.Perform!(submit.Ref, new LocatorAction.Tap(), Harness.TestCall()), clock, stepMs: 1);

        Assert.True(clock.GetUtcNow() - startedAt < TimeSpan.FromMilliseconds(120));
    }
}
