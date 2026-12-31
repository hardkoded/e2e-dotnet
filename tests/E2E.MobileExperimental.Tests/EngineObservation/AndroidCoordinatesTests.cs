// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.EngineObservation.EngineObservationHelpers;
using CoreRect = E2E.MobileExperimental.Core.Rect;
using CoreViewportSize = E2E.MobileExperimental.Core.ViewportSize;
using EnginePoint = E2E.Engine.Point;
using ReportViewportSize = E2E.Reports.ViewportSize;

namespace E2E.MobileExperimental.Tests.EngineObservation;

/// <summary>Upstream's <c>describe('Android coordinates')</c> of <c>engine-observation.test.ts</c>.</summary>
public sealed class AndroidCoordinatesTests : HarnessTestBase
{
    [Fact]
    public async Task Reports_element_dp_bounds_rounds_screen_viewport_to_whole_dp_and_sends_swipe_points_unconverted()
    {
        var h = NewHarness(new HarnessOptions { Platform = Platform.Android });
        await h.OpenHandleAsync();
        TapPad(h);
        var snapshot = await Observe(h);
        var pad = EngineHelpers.Named(snapshot.Root, "Pad");
        Assert.Equal(240, pad.Rect!.Width, 6);
        Assert.Equal(new ReportViewportSize { Width = 411, Height = 914 }, snapshot.Viewport);

        await PerformAt(h, new EnginePoint(160, 450), new PointerAction.SwipeTo(new EnginePoint(40, 400)));
        var swipe = (SwipeParams)h.Fake.LastArgs("swipe")![0]!;
        Assert.Equal(160, swipe.From.X);
        Assert.Equal(450, swipe.From.Y);
        Assert.Equal(40, swipe.To.X);
        Assert.Equal(400, swipe.To.Y);
    }

    [Fact]
    public async Task Reads_a_landscape_screenshot_at_the_display_density_when_the_window_beside_a_side_navigation_bar_is_narrower_than_the_image()
    {
        var h = NewHarness(new HarnessOptions { Platform = Platform.Android });
        ScreenshotOf(h, 2400, 1080, 2.625);
        await h.OpenHandleAsync();
        h.Fake.Respond("snapshot", () => Screen(2274, 1080, 2.625));

        var snapshot = await Observe(h, new ObserveOptions { Pixels = true });
        Assert.Equal(new ReportViewportSize { Width = 866, Height = 411 }, snapshot.Viewport);
        Assert.Equal(2.625, ResolvedScale(snapshot));
    }

    [Fact]
    public async Task Keeps_physical_pixel_bounds_and_viewport_with_coordinates_px_and_sends_points_as_given()
    {
        var h = NewHarness(new HarnessOptions { Platform = Platform.Android, Coordinates = AndroidCoordinates.Px });
        ScreenshotOf(h, 1080, 2400);
        await h.OpenHandleAsync();
        h.Fake.Respond("snapshot", () => new ScreenFixture
            {
                Nodes =
                [
                    new Node("android.widget.FrameLayout") { Depth = 0, Rect = new CoreRect(0, 0, 1080, 2400) },
                    new Node("android.widget.EditText")
                    {
                        Depth = 1,
                        Label = "Password",
                        Secure = true,
                        Rect = new CoreRect(0, 2100, 1080, 150),
                    },
                    new Node("android.widget.Button")
                    {
                        Depth = 1,
                        Label = "Pad",
                        Rect = new CoreRect(105, 1050, 630, 263),
                    },
                ],
                Viewport = new CoreViewportSize(1080, 2400),
                AppBundleId = ScreenHelpers.AndroidAppPackage,
            });

        var snapshot = await Observe(h, new ObserveOptions { Pixels = true });
        Assert.Equal(new ReportViewportSize { Width = 1080, Height = 2400 }, snapshot.Viewport);
        Assert.Equal(new BoundingBox(105, 1050, 630, 263), EngineHelpers.Named(snapshot.Root, "Pad").Rect);
        Assert.Equal(1, ResolvedScale(snapshot));

        await PerformAt(h, new EnginePoint(420, 1181), new PointerAction.Tap(), Harness.TestCall());
        var tap = (TapParams)h.Fake.LastArgs("tap")![0]!;
        Assert.Equal(420, tap.Point.X);
        Assert.Equal(1181, tap.Point.Y);
        await PerformAt(
            h,
            new EnginePoint(420, 1181),
            new PointerAction.SwipeTo(new EnginePoint(105, 1050)),
            Harness.TestCall()
        );
        var swipe = (SwipeParams)h.Fake.LastArgs("swipe")![0]!;
        Assert.Equal(420, swipe.From.X);
        Assert.Equal(1181, swipe.From.Y);
        Assert.Equal(105, swipe.To.X);
        Assert.Equal(1050, swipe.To.Y);
    }

    [Fact]
    public async Task Leaves_out_an_edge_to_edge_navigation_bar_at_a_fractional_density_and_keeps_a_wide_popup_that_ends_a_pixel_above_the_edge()
    {
        var h = NewHarness(new HarnessOptions { Platform = Platform.Android });
        await h.OpenHandleAsync();
        const double density = 2.625;
        h.Fake.Respond("snapshot", () => new ScreenFixture
            {
                Nodes =
                [
                    new Node("android.widget.FrameLayout")
                    {
                        Depth = 0,
                        BundleId = ScreenHelpers.AndroidAppPackage,
                        Rect = Dp(new CoreRect(0, 0, 1080, 2400), density),
                    },
                    new Node("android.widget.Button")
                    {
                        Depth = 1,
                        Label = "Pay",
                        BundleId = ScreenHelpers.AndroidAppPackage,
                        Rect = Dp(new CoreRect(100, 1000, 880, 150), density),
                    },
                    new Node("android.widget.FrameLayout")
                    {
                        Depth = 0,
                        BundleId = "com.android.systemui",
                        Rect = Dp(new CoreRect(0, 2304, 1080, 96), density),
                    },
                    new Node("android.widget.Button")
                    {
                        Depth = 1,
                        Label = "Back",
                        BundleId = "com.android.systemui",
                        Rect = Dp(new CoreRect(100, 2304, 200, 96), density),
                    },
                    new Node("android.widget.FrameLayout")
                    {
                        Depth = 0,
                        BundleId = "com.android.systemui",
                        Rect = Dp(new CoreRect(0, 1900, 1080, 499), density),
                    },
                    new Node("android.widget.Button")
                    {
                        Depth = 1,
                        Label = "Reply",
                        BundleId = "com.android.systemui",
                        Rect = Dp(new CoreRect(100, 2000, 300, 120), density),
                    },
                ],
                Viewport = new CoreViewportSize(1080 / density, 2400 / density),
                Unit = CoordinateUnit.Dp,
                Scale = density,
            });

        var snapshot = await Observe(h);
        var names = EngineHelpers
            .Walk(snapshot.Root)
            .Select(node => node.Name)
            .Where(name => name is not null)
            .ToList();
        Assert.Contains("Pay", names);
        Assert.Contains("Reply", names);
        Assert.DoesNotContain("Back", names);
    }
}
