// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.EnginePerform.EnginePerformHelpers;
using Rect = E2E.MobileExperimental.Core.Rect;

namespace E2E.MobileExperimental.Tests.EnginePerform;

/// <summary>
/// Upstream's <c>describe('session hooks, viewport swipe, location, artifacts')</c> of
/// <c>packages/mobile-experimental/tests/unit/engine-perform.test.ts</c>.
/// </summary>
public sealed class SessionHooksViewportSwipeLocationArtifactsTests : HarnessTestBase
{
    [Fact]
    public async Task Locates_the_observation_on_the_foreground_app_and_the_screen_title_and_omits_what_it_does_not_know()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        async Task<string?> Location(Harness harnessed) =>
            (await harnessed.Handle.Observe!(null, Harness.Operation())).Location;
        Assert.Equal("app / General", await Location(h));
        h.Fake.Respond("snapshot", () => Snapshot([new("button") { Label = "Go" }]));
        Assert.Equal("app", await Location(h));
        h.Fake.Respond("snapshot", () => ScreenHelpers.SettingsSnapshot with { AppBundleId = "other.app" });
        Assert.Equal("other.app / General", await Location(h));
        var cold = NewHarness(new HarnessOptions { Platform = Platform.Android }, pinned: false);
        await cold.OpenHandleAsync();
        cold.Fake.Respond("openApp", () => new ForegroundAppInfo { BundleId = "" });
        await cold.Handle.Navigate!(new EngineNavigateOptions("https://example.test"), Harness.Operation());
        cold.Fake.Respond("snapshot", () => Snapshot([new("button") { Rect = new Rect(0, 0, 10, 10) }]));
        Assert.Null(await Location(cold));
    }

    [Fact]
    public async Task Masks_secure_fields_in_screenshots_and_refuses_an_unmaskable_one()
    {
        var h = NewHarness();
        var pixels = new byte[130 * 282 * 3];
        Array.Fill(pixels, (byte)200);
        var encoded = PngHelpers.EncodePng(new DecodedPng(130, 282, 3, pixels));
        h.Fake.Respond("screenshot", () => new ScreenshotResult(encoded, 130, 282, 1.0 / 3, ImageFormat.Png));
        await h.OpenHandleAsync();
        var shot = await h.Handle.Artifacts!.Screenshot!(new EngineScreenshotOptions(), Harness.Operation());
        Assert.Equal("image/png", shot.Type);
        var written = PngHelpers.DecodePng(await shot.ToArrayAsync());
        byte[] At(int x, int y)
        {
            var start = ((y * written.Width) + x) * written.Channels;
            return written.Pixels[start..(start + 3)];
        }
        Assert.Equal([0, 0, 0], At(33, 96));
        Assert.Equal([200, 200, 200], At(33, 80));
        var captures = h.Fake.Of("screenshot").Count;
        var fullPage = await Assert.ThrowsAsync<EngineException>(() =>
            h.Handle.Artifacts!.Screenshot!(new EngineScreenshotOptions(FullPage: true), Harness.Operation())
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", fullPage.Code);
        var clip = await Assert.ThrowsAsync<EngineException>(() =>
            h.Handle.Artifacts!.Screenshot!(
                new EngineScreenshotOptions(false, new BoundingBox(0, 0, 10, 10)),
                Harness.Operation()
            )
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", clip.Code);
        Assert.Equal(captures, h.Fake.Of("screenshot").Count);

        h.Fake.Respond("snapshot", () =>
            Snapshot([new("SecureTextField") { Label = "PIN", Rect = new Rect(0, 0, 0, 0) }])
        );
        var leak = await Assert.ThrowsAsync<ConfigurationException>(() =>
            h.Handle.Artifacts!.Screenshot!(new EngineScreenshotOptions(), Harness.Operation())
        );
        Assert.Equal("POLICY_DENIED", leak.Code);
    }

    [Fact]
    public async Task Waits_for_an_abandoned_command_to_settle_before_the_next_attempt_starts_and_its_launch_goes_out()
    {
        var h = NewHarness();
        Func<Task>? release = null;
        var settled = false;
        var tapPending = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Fake.RespondAsync("tap", _ => tapPending.Task);
        release = () =>
        {
            settled = true;
            tapPending.SetResult(null);
            return Task.CompletedTask;
        };
        bool? openedAfterSettle = null;
        h.Fake.Respond("openApp", _ =>
        {
            openedAfterSettle = settled;
            return new ForegroundAppInfo { BundleId = ScreenHelpers.SettingsId };
        });
        await h.OpenHandleAsync();
        var about = await EngineHelpers.Observed(h, "About");
        using var controller = new CancellationTokenSource();
        var pending = h.Handle.Perform!(about.Ref, new LocatorAction.Tap(), Harness.Operation(controller.Token));
        await controller.CancelAsync();
        var cancelled = await Assert.ThrowsAsync<EngineException>(() => pending);
        Assert.Equal("CANCELLED", cancelled.Code);
        await h.Handle.Dispose!(Harness.Cleanup());

        var next = h.OpenAsync();
        var nextDone = false;
        _ = next.ContinueWith(
            _ => nextDone = true,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
        await Task.Delay(20);
        Assert.False(nextDone);
        await release!();
        await next;
        await h.Handle.OpenApp!(new MobileAppOpenOptions { Restart = true }, Harness.Operation());
        Assert.True(openedAfterSettle);

        h.Fake.RespondAsync("tap", _ => new TaskCompletionSource<object?>().Task);
        var stuck = await EngineHelpers.Observed(h, "About");
        using var abort = new CancellationTokenSource();
        var hung = h.Handle.Perform!(stuck.Ref, new LocatorAction.Tap(), Harness.Operation(abort.Token));
        await abort.CancelAsync();
        var abandoned = await Assert.ThrowsAsync<EngineException>(() => hung);
        Assert.Equal("CANCELLED", abandoned.Code);
        await h.Handle.Dispose!(Harness.Cleanup());
        using var launch = new CancellationTokenSource();
        var launching = h.OpenAsync(signal: launch.Token);
        await launch.CancelAsync();
        var launchFailure = await Assert.ThrowsAsync<EngineException>(() => launching);
        Assert.Equal("CANCELLED", launchFailure.Code);
    }
}
