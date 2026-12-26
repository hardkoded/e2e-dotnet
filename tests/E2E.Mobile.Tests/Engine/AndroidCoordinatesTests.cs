// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Mobile.Tests.PngCodec;
using static E2E.Mobile.Tests.RawNodes;
using static E2E.Mobile.Tests.Screens;

namespace E2E.Mobile.Tests.Engine;

/// <summary>Upstream's <c>describe('Android coordinates')</c> in packages/mobile/tests/unit/engine-observation.test.ts (e2e-inc/e2e#2173).</summary>
public sealed class AndroidCoordinatesTests : IDisposable
{
    private readonly List<DirectoryInfo> _artifacts = [];

    public void Dispose()
    {
        foreach (var directory in _artifacts)
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Launches the app of an attempt that keeps its screenshots in a directory of its own.</summary>
    private Task<MobileSurface> OpenAsync(Harness h)
    {
        var directory = Directory.CreateTempSubdirectory("e2e-mobile-artifacts-");
        _artifacts.Add(directory);
        return OpenAttempt(h, directory.FullName);
    }

    private const string AndroidAppPackage = "com.example.app";

    private const string FrameLayout = "android.widget.FrameLayout";

    private static readonly LocatorExpression Buttons = LocatorExpression.ForRole("button", null, new RoleOptions());

    /// <summary>An Android engine over the scripted client, launched on <see cref="AndroidAppPackage"/>.</summary>
    private static Harness AndroidHarness(Func<MobileOptions, MobileOptions>? configure = null, bool still = false)
    {
        var h = Harness.Create(
            options =>
            {
                options = options with
                {
                    Platform = MobilePlatform.Android,
                    TargetName = "android",
                    App = new MobileAppDeclaration { BundleId = AndroidAppPackage },
                };
                if (still)
                {
                    options = options with { Settle = false, TransitionMilliseconds = 0 };
                }

                return configure?.Invoke(options) ?? options;
            },
            app: _ => new MobileAppDeclaration { BundleId = AndroidAppPackage }
        );
        h.Fake.Respond(DeviceMethods.AppsOpen, _ => new JsonObject
        {
            ["session"] = "s",
            ["appName"] = "App",
            ["appBundleId"] = AndroidAppPackage,
        });
        return h;
    }

    /// <summary>A rect agent-device measured in physical pixels, as it reports it in dp at <paramref name="density"/>.</summary>
    private static Rect Dp(Rect rect, double density) =>
        new(rect.X / density, rect.Y / density, rect.Width / density, rect.Height / density);

    private static JsonObject Label(double? density = null, string unit = "dp")
    {
        var label = new JsonObject { ["unit"] = unit };
        if (density is { } value)
        {
            label["pixelDensity"] = value;
        }

        return label;
    }

    private static JsonObject Viewport(double width, double height) => new() { ["width"] = width, ["height"] = height };

    /// <summary>A whole-screen capture of <paramref name="width"/> by <paramref name="height"/> physical pixels, in dp at <paramref name="density"/>.</summary>
    private static JsonObject Screen(
        double width,
        double height,
        double density,
        IEnumerable<RawNode> nodes,
        JsonNode? keyboard = null
    )
    {
        var snapshot = new JsonObject
        {
            ["nodes"] = System.Text.Json.JsonSerializer.SerializeToNode(
                new[]
                {
                    N("e1", index: 0, depth: 0, type: FrameLayout, rect: Dp(new Rect(0, 0, width, height), density)),
                }.Concat(nodes),
                new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)
                {
                    DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
                }
            ),
            ["viewport"] = Viewport(width / density, height / density),
            ["coordinates"] = Label(density),
        };
        if (keyboard is not null)
        {
            snapshot["keyboard"] = keyboard;
        }

        return snapshot;
    }

    /// <summary>A capture of these nodes, answered with the app's identity.</summary>
    private static JsonObject Capture(
        IEnumerable<RawNode> nodes,
        JsonObject? viewport = null,
        JsonObject? coordinates = null,
        bool app = true
    )
    {
        var snapshot = FakeDeviceClient.NodesOnly(nodes);
        if (viewport is not null)
        {
            snapshot["viewport"] = viewport;
        }

        if (coordinates is not null)
        {
            snapshot["coordinates"] = coordinates;
        }

        if (app)
        {
            snapshot["appBundleId"] = AndroidAppPackage;
        }

        return snapshot;
    }

    /// <summary>Answers every screenshot with a white PNG of this size.</summary>
    private static void ScreenshotOf(Harness h, int width, int height, double? density = null)
    {
        var png = Encode(Solid(width, height, 3, 255));
        h.Fake.Respond(DeviceMethods.CaptureScreenshot, options =>
        {
            var file = options!["path"]!.GetValue<string>();
            File.WriteAllBytes(file, png);
            var shot = new JsonObject { ["path"] = file };
            if (density is { } value)
            {
                shot["coordinates"] = Label(value);
            }

            return shot;
        });
    }

    /// <summary>Answers every capture with a password field at <paramref name="rect"/> physical pixels on that screen.</summary>
    private static void PasswordAt(Harness h, double width, double height, double density, Rect rect) =>
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            Screen(
                width,
                height,
                density,
                [
                    N(
                        "e2",
                        index: 1,
                        parentIndex: 0,
                        depth: 1,
                        type: "android.widget.EditText",
                        label: "Password",
                        password: true,
                        rect: Dp(rect, density)
                    ),
                ]
            )
        );

    /// <summary>The RGB of the pixel at column <paramref name="x"/>, row <paramref name="y"/> of a decoded image.</summary>
    private static byte[] PixelAt(DecodedPng image, int x, int y) =>
        image.Pixels[(((y * image.Width) + x) * image.Channels)..((((y * image.Width) + x) * image.Channels) + 3)];

    private static readonly byte[] Black = [0, 0, 0];

    private static readonly byte[] White = [255, 255, 255];

    /// <summary>The 240 by 100 dp tap pad of the mobile benchmark on a 1080x2400 screen at 420 dpi.</summary>
    private static void TapPad(Harness h) =>
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            Screen(
                1080,
                2400,
                2.625,
                [
                    N(
                        "e2",
                        index: 1,
                        parentIndex: 0,
                        depth: 1,
                        type: "android.widget.Button",
                        label: "Pad",
                        rect: Dp(new Rect(105, 1050, 630, 263), 2.625)
                    ),
                ]
            )
        );

    private static async Task<DecodedPng> WrittenAsync(MobileSurface session)
    {
        var blob = await session.ScreenshotBlobAsync(null, OperationContext.Test, CancellationToken.None)
            ?? throw new InvalidOperationException("no screenshot");
        return Decode(await blob.ToArrayAsync());
    }

    private static Task<Observation> WithPixelsAsync(MobileSurface session) =>
        session.ObserveAsync(new ObserveOptions { Pixels = true }, TimeSpan.FromSeconds(30), CancellationToken.None);

    private static Task<Blob?> ShotAsync(MobileSurface session) =>
        session.ScreenshotBlobAsync(null, OperationContext.Test, CancellationToken.None);

    private static void RefusedWithPixelsOption(EngineException failure)
    {
        Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
        Assert.Contains(DeviceErrors.PixelsOption, failure.Message, StringComparison.Ordinal);
    }

    private static async Task<MobileSurface> StartTracedAsync(Harness h, List<Observation> screens)
    {
        var session = await h.Engine.StartAsync(
            new MobileStartInfo
            {
                RunId = "run-1",
                TargetName = "android",
                ProjectRoot = Harness.ProjectRoot,
                Screen = screens.Add,
            },
            CancellationToken.None
        );
        await session.RestartAsync(CancellationToken.None);
        return session;
    }

    [Fact]
    public async Task Reports_an_element_at_the_size_in_dp_the_app_laid_it_out_at()
    {
        var h = AndroidHarness();
        var session = await OpenAsync(h);
        TapPad(h);

        var snapshot = await session.ObserveAsync(CancellationToken.None);

        Assert.Equal(240, Named(snapshot.Roots[0], "Pad").Rect!.Width, 6);
    }

    [Fact]
    public async Task Reports_the_screen_size_rounded_to_whole_dp()
    {
        var h = AndroidHarness();
        var session = await OpenAsync(h);
        TapPad(h);

        var snapshot = await session.ObserveAsync(CancellationToken.None);

        Assert.Equal(new TraceViewport(411, 914), snapshot.Viewport);
    }

    [Fact]
    public async Task Swipes_between_the_points_in_dp_a_test_gives_unconverted()
    {
        var h = AndroidHarness();
        var session = await OpenAsync(h);
        TapPad(h);
        await session.ObserveAsync(CancellationToken.None);

        await session.PerformAtAsync(
            new Point(160, 450),
            new PointerAction.SwipeTo(new Point(40, 400)),
            OperationContext.Test,
            CancellationToken.None
        );

        var args = h.Fake.LastArgs("interactions.swipe")!;
        Assert.Equal(160, args["from"]!["x"]!.GetValue<double>());
        Assert.Equal(450, args["from"]!["y"]!.GetValue<double>());
        Assert.Equal(40, args["to"]!["x"]!.GetValue<double>());
        Assert.Equal(400, args["to"]!["y"]!.GetValue<double>());
    }

    [Fact]
    public async Task Keeps_the_screen_size_it_knows_when_a_later_capture_reports_no_screen_bounds_and_shows_only_a_dialog()
    {
        var h = AndroidHarness();
        var session = await OpenAsync(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Screen(1080, 2400, 2.625, []));

        Assert.Equal(new TraceViewport(411, 914), (await session.ObserveAsync(CancellationToken.None)).Viewport);

        // agent-device 0.22.4 leaves the bounds out when the display changes during the dump.
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            Capture(
                [N("e1", index: 0, depth: 0, type: FrameLayout, label: "Dialog", rect: new Rect(55, 357, 300, 200))],
                coordinates: Label(2.625),
                app: false
            )
        );

        Assert.Equal(new TraceViewport(411, 914), (await session.ObserveAsync(CancellationToken.None)).Viewport);
        Assert.Equal(new TraceViewport(411, 914), (await session.ObserveAsync(CancellationToken.None)).Viewport);
    }

    [Fact]
    public async Task Adopts_and_traces_the_rotated_size_of_captures_that_report_no_screen_bounds_as_their_nodes_span_it()
    {
        var h = AndroidHarness();
        var screens = new List<Observation>();
        var session = await StartTracedAsync(h, screens);

        // A capture with no screen bounds whose window spans `width` by `height` dp.
        Func<JsonNode?> Unbounded(double width, double height) =>
            () =>
                Capture(
                    [N("e1", index: 0, depth: 0, type: FrameLayout, rect: new Rect(0, 0, width, height))],
                    coordinates: Label(2.625),
                    app: false
                );
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Unbounded(411, 914)());
        await session.LocateAsync(Buttons, TimeSpan.FromSeconds(5), CancellationToken.None);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Unbounded(914, 411)());

        await session.LocateAsync(Buttons, TimeSpan.FromSeconds(5), CancellationToken.None);

        Assert.Equal(
            [new TraceViewport(411, 914), new TraceViewport(914, 411)],
            screens.Select(screen => screen.Viewport)
        );
        Assert.Equal(new TraceViewport(914, 411), (await session.ObserveAsync(CancellationToken.None)).Viewport);
    }

    [Fact]
    public async Task Scrolls_the_whole_screen_it_knows_when_a_capture_with_no_screen_bounds_shows_only_a_dialog()
    {
        var h = AndroidHarness(still: true);
        var session = await OpenAsync(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Screen(1080, 2400, 2.625, []));
        var snapshot = await session.ObserveAsync(CancellationToken.None);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            Capture(
                [N("e1", index: 0, depth: 0, type: FrameLayout, label: "Dialog", rect: new Rect(55, 357, 300, 200))],
                coordinates: Label(2.625),
                app: false
            )
        );

        await session.PerformAsync(
            snapshot.Roots[0],
            new LocatorAction.ScrollTo(ScrollEdge.Bottom),
            OperationContext.Test,
            CancellationToken.None
        );

        var args = h.Fake.LastArgs("interactions.swipe")!;
        var low = Math.Max(args["from"]!["y"]!.GetValue<double>(), args["to"]!["y"]!.GetValue<double>());
        // Past the dialog's 557 dp bottom edge, inside the 914 dp screen.
        Assert.True(low > 557, $"{low}");
        Assert.True(low < 914, $"{low}");
    }

    [Fact]
    public async Task Withholds_a_screenshot_with_a_secure_field_on_a_left_side_bar_landscape_window_that_reports_no_screen_bounds()
    {
        var h = AndroidHarness();
        // The whole display is 2400x1080; the window starts right of a 126 pixel bar on the left.
        ScreenshotOf(h, 2400, 1080, 2.625);
        var session = await OpenAsync(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Screen(1080, 2274, 2.625, []));
        await session.ObserveAsync(CancellationToken.None);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            Capture(
                [
                    N("e1", index: 0, depth: 0, type: FrameLayout, rect: Dp(new Rect(126, 0, 2274, 1080), 2.625)),
                    N(
                        "e2",
                        index: 1,
                        parentIndex: 0,
                        depth: 1,
                        type: "android.widget.EditText",
                        label: "Password",
                        password: true,
                        rect: Dp(new Rect(600, 500, 800, 100), 2.625)
                    ),
                ],
                coordinates: Label(2.625),
                app: false
            )
        );

        var withheld = await Assert.ThrowsAsync<EngineException>(() => ShotAsync(session));
        Assert.Equal("ENGINE_FAILURE", withheld.Code);
        var snapshot = await WithPixelsAsync(session);
        Assert.Null(snapshot.Pixels);
        Assert.Equal(0, snapshot.MaskedRegionCount);
    }

    [Fact]
    public async Task Masks_a_secure_field_on_its_physical_pixel_rows_with_a_pixel_scale_that_divides_back_to_the_viewport()
    {
        var h = AndroidHarness();
        ScreenshotOf(h, 1080, 2400, 2.625);
        var session = await OpenAsync(h);
        PasswordAt(h, 1080, 2400, 2.625, new Rect(0, 2100, 1080, 150));

        var snapshot = await WithPixelsAsync(session);

        Assert.Equal(1, snapshot.Pixels!.MaskedRegionCount);
        var decoded = Decode(snapshot.Pixels!.Png);
        Assert.Equal(Black, PixelAt(decoded, 540, 2100));
        Assert.Equal(Black, PixelAt(decoded, 540, 2249));
        Assert.Equal(White, PixelAt(decoded, 540, 2090));
        Assert.Equal(White, PixelAt(decoded, 540, 2260));
        var scale = snapshot.Pixels.Scale;
        Assert.Equal(2.625, scale);
        Assert.Equal(
            (411, 914),
            ((int)Math.Floor((decoded.Width / scale) + 0.5), (int)Math.Floor((decoded.Height / scale) + 0.5))
        );
    }

    [Fact]
    public async Task Reads_a_landscape_screenshot_at_the_display_density_when_the_window_beside_a_side_navigation_bar_is_narrower_than_the_image()
    {
        var h = AndroidHarness();
        // The 2400x1080 display in landscape, with a 126 pixel navigation bar on the right that the window leaves out.
        ScreenshotOf(h, 2400, 1080, 2.625);
        var session = await OpenAsync(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Screen(2274, 1080, 2.625, []));

        var snapshot = await WithPixelsAsync(session);

        Assert.Equal(new TraceViewport(866, 411), snapshot.Viewport);
        Assert.Equal(2.625, snapshot.Pixels!.Scale);
    }

    [Fact]
    public async Task Withholds_a_screenshot_with_a_secure_field_when_the_screen_size_is_read_off_the_nodes_and_the_image_is_larger()
    {
        var h = AndroidHarness();
        ScreenshotOf(h, 1080, 2400, 2);
        var session = await OpenAsync(h);
        // No viewport and no window node, so the screen is the nodes' 450 by 450 dp extent, while the screenshot is the whole 1080 by 2400 pixel screen.
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            Capture(
                [
                    N(
                        "e1",
                        index: 0,
                        depth: 0,
                        type: "android.widget.EditText",
                        label: "Password",
                        password: true,
                        rect: new Rect(0, 300, 400, 80)
                    ),
                    N(
                        "e2",
                        index: 1,
                        depth: 0,
                        type: "android.widget.Button",
                        label: "Sign in",
                        rect: new Rect(0, 400, 450, 50)
                    ),
                ],
                coordinates: Label(2),
                app: false
            )
        );

        var withheld = await Assert.ThrowsAsync<EngineException>(() => ShotAsync(session));
        Assert.Equal("ENGINE_FAILURE", withheld.Code);
        var snapshot = await WithPixelsAsync(session);
        Assert.Null(snapshot.Pixels);
        Assert.Equal(0, snapshot.MaskedRegionCount);
    }

    [Fact]
    public async Task Withholds_a_screenshot_with_a_secure_field_on_a_landscape_window_beside_a_side_navigation_bar_which_is_narrower_than_the_image()
    {
        var h = AndroidHarness();
        // The whole display is 2400x1080; the window leaves out a 126 pixel bar on one side, which dp does not say.
        ScreenshotOf(h, 2400, 1080, 2.625);
        var session = await OpenAsync(h);
        PasswordAt(h, 2274, 1080, 2.625, new Rect(600, 500, 800, 100));

        var withheld = await Assert.ThrowsAsync<EngineException>(() => ShotAsync(session));
        Assert.Equal("ENGINE_FAILURE", withheld.Code);
        Assert.EndsWith(
            $"If the app window sits beside a side navigation bar, {DeviceErrors.PixelsOption} masks it",
            withheld.Message,
            StringComparison.Ordinal
        );
        var snapshot = await WithPixelsAsync(session);
        Assert.Null(snapshot.Pixels);
        Assert.Equal(0, snapshot.MaskedRegionCount);
    }

    [Fact]
    public async Task Masks_a_secure_field_at_density_scale_on_a_screenshot_taller_than_the_viewport_whose_rows_below_are_a_system_bar()
    {
        var h = AndroidHarness();
        // The window leaves out the bottom navigation bar; the screenshot is the whole display.
        ScreenshotOf(h, 1080, 2400, 2.625);
        var session = await OpenAsync(h);
        PasswordAt(h, 1080, 2274, 2.625, new Rect(0, 1500, 1080, 150));

        var snapshot = await WithPixelsAsync(session);
        var written = await WrittenAsync(session);

        Assert.Equal(1, snapshot.Pixels!.MaskedRegionCount);
        foreach (var image in new[] { Decode(snapshot.Pixels!.Png), written })
        {
            Assert.Equal(Black, PixelAt(image, 540, 1500));
            Assert.Equal(Black, PixelAt(image, 540, 1649));
            Assert.Equal(White, PixelAt(image, 540, 1490));
            Assert.Equal(White, PixelAt(image, 540, 1660));
        }
    }

    [Fact]
    public async Task Withholds_a_screenshot_with_a_secure_field_when_the_display_density_changed_between_the_capture_and_the_screenshot()
    {
        var h = AndroidHarness();
        ScreenshotOf(h, 1080, 2400, 3);
        var session = await OpenAsync(h);
        PasswordAt(h, 1080, 2400, 2.625, new Rect(0, 1500, 1080, 150));

        var withheld = await Assert.ThrowsAsync<EngineException>(() => ShotAsync(session));
        Assert.Equal("ENGINE_FAILURE", withheld.Code);
        Assert.Contains("display density changed", withheld.Message, StringComparison.Ordinal);
        var snapshot = await WithPixelsAsync(session);
        Assert.Null(snapshot.Pixels);
        Assert.Equal(0, snapshot.MaskedRegionCount);
    }

    [Fact]
    public async Task Observes_without_pixels_on_a_device_whose_backend_takes_no_screenshot()
    {
        var h = AndroidHarness();
        var session = await OpenAsync(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Screen(1080, 2400, 2.625, []));
        h.Fake.Respond(DeviceMethods.CaptureScreenshot, _ =>
            throw new AgentDeviceError("UNSUPPORTED_OPERATION", "screenshot is not supported by this backend")
        );

        var snapshot = await WithPixelsAsync(session);

        Assert.Null(snapshot.Pixels);
        Assert.Equal(new TraceViewport(411, 914), snapshot.Viewport);
    }

    [Fact]
    public async Task Fails_an_observation_a_locate_a_screenshot_and_an_observation_with_pixels_as_UNSUPPORTED_CAPABILITY_that_names_coordinates_px_when_agent_device_reads_no_display_density()
    {
        var h = AndroidHarness();
        var session = await OpenAsync(h);
        // agent-device read no density for these requests, so it labels them px.
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            Capture(
                [N("e1", index: 0, depth: 0, type: FrameLayout, rect: new Rect(0, 0, 1080, 2400))],
                viewport: Viewport(1080, 2400),
                coordinates: Label(unit: "px"),
                app: false
            )
        );
        h.Fake.Respond(DeviceMethods.CaptureScreenshot, _ => new JsonObject { ["coordinates"] = Label(unit: "px") });

        RefusedWithPixelsOption(
            await Assert.ThrowsAsync<EngineException>(() => session.ObserveAsync(CancellationToken.None))
        );
        RefusedWithPixelsOption(
            await Assert.ThrowsAsync<EngineException>(() =>
                session.LocateAsync(Buttons, TimeSpan.FromSeconds(5), CancellationToken.None)
            )
        );

        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Screen(1080, 2400, 2.625, []));

        RefusedWithPixelsOption(await Assert.ThrowsAsync<EngineException>(() => ShotAsync(session)));
        RefusedWithPixelsOption(await Assert.ThrowsAsync<EngineException>(() => WithPixelsAsync(session)));
    }

    [Fact]
    public async Task Traces_a_locate_after_a_rotation_at_the_landscape_window_size_agent_device_reports_not_the_portrait_one()
    {
        var h = AndroidHarness();
        var screens = new List<Observation>();
        var session = await StartTracedAsync(h, screens);
        // Portrait leaves out the bottom navigation bar, landscape the side one.
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Screen(1080, 2274, 2.625, []));
        await session.LocateAsync(Buttons, TimeSpan.FromSeconds(5), CancellationToken.None);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Screen(2274, 954, 2.625, []));

        await session.LocateAsync(Buttons, TimeSpan.FromSeconds(5), CancellationToken.None);

        Assert.Equal(
            [new TraceViewport(411, 866), new TraceViewport(866, 363)],
            screens.Select(screen => screen.Viewport)
        );
    }

    [Fact]
    public async Task Masks_a_secure_field_at_its_own_pixels_with_coordinates_px_on_a_landscape_window_beside_a_side_navigation_bar_at_a_pixel_scale_of_1()
    {
        var h = AndroidHarness(options => options with { Coordinates = MobileCoordinates.Px });
        // The whole display is 2400x1080; the window starts right of a 126 pixel bar on the left.
        ScreenshotOf(h, 2400, 1080);
        var session = await OpenAsync(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            Capture(
                [
                    N("e1", index: 0, depth: 0, type: FrameLayout, rect: new Rect(126, 0, 2274, 1080)),
                    N(
                        "e2",
                        index: 1,
                        parentIndex: 0,
                        depth: 1,
                        type: "android.widget.EditText",
                        label: "Password",
                        password: true,
                        rect: new Rect(600, 500, 800, 100)
                    ),
                ],
                viewport: Viewport(2274, 1080)
            )
        );

        var snapshot = await WithPixelsAsync(session);
        var written = await WrittenAsync(session);

        Assert.Equal(1, snapshot.Pixels!.MaskedRegionCount);
        Assert.Equal(1, snapshot.Pixels!.Scale);
        foreach (var image in new[] { Decode(snapshot.Pixels.Png), written })
        {
            Assert.Equal(Black, PixelAt(image, 600, 500));
            Assert.Equal(Black, PixelAt(image, 1399, 599));
            Assert.Equal(White, PixelAt(image, 1000, 490));
            Assert.Equal(White, PixelAt(image, 1450, 550));
        }
    }

    [Fact]
    public async Task Masks_a_secure_field_at_its_own_pixels_with_coordinates_px_when_no_capture_reported_the_screen_bounds_at_a_pixel_scale_of_1()
    {
        var h = AndroidHarness(options => options with { Coordinates = MobileCoordinates.Px });
        ScreenshotOf(h, 1080, 2400);
        var session = await OpenAsync(h);
        // Captures with no screen bounds: a dialog, so its nodes span less than the screen.
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            Capture([
                N("e1", index: 0, depth: 0, type: FrameLayout, rect: new Rect(100, 100, 900, 800)),
                N(
                    "e2",
                    index: 1,
                    parentIndex: 0,
                    depth: 1,
                    type: "android.widget.EditText",
                    label: "Password",
                    password: true,
                    rect: new Rect(200, 300, 600, 100)
                ),
            ])
        );

        var snapshot = await WithPixelsAsync(session);
        var written = await WrittenAsync(session);

        Assert.Equal(1, snapshot.Pixels!.MaskedRegionCount);
        Assert.Equal(1, snapshot.Pixels!.Scale);
        foreach (var image in new[] { Decode(snapshot.Pixels.Png), written })
        {
            Assert.Equal(Black, PixelAt(image, 200, 300));
            Assert.Equal(Black, PixelAt(image, 799, 399));
            Assert.Equal(White, PixelAt(image, 500, 290));
            Assert.Equal(White, PixelAt(image, 500, 410));
        }
    }

    [Fact]
    public async Task Masks_a_secure_field_against_the_reported_screen_when_a_later_capture_with_no_screen_bounds_has_nodes_a_pixel_narrower()
    {
        var h = AndroidHarness();
        ScreenshotOf(h, 1080, 2400, 2.625);
        var session = await OpenAsync(h);
        PasswordAt(h, 1080, 2400, 2.625, new Rect(0, 1500, 1080, 150));
        await session.ObserveAsync(CancellationToken.None);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            Capture(
                [
                    N("e1", index: 0, depth: 0, type: FrameLayout, rect: Dp(new Rect(0, 0, 1079, 2400), 2.625)),
                    N(
                        "e2",
                        index: 1,
                        parentIndex: 0,
                        depth: 1,
                        type: "android.widget.EditText",
                        label: "Password",
                        password: true,
                        rect: Dp(new Rect(0, 1500, 1079, 150), 2.625)
                    ),
                ],
                coordinates: Label(2.625),
                app: false
            )
        );

        var written = await WrittenAsync(session);
        var snapshot = await WithPixelsAsync(session);

        Assert.Equal(1, snapshot.Pixels!.MaskedRegionCount);
        foreach (var image in new[] { Decode(snapshot.Pixels!.Png), written })
        {
            Assert.Equal(Black, PixelAt(image, 540, 1500));
            Assert.Equal(White, PixelAt(image, 540, 1490));
        }
    }

    [Fact]
    public async Task Withholds_a_screenshot_with_a_secure_field_under_coordinates_px_when_the_image_is_smaller_than_the_screen()
    {
        var h = AndroidHarness(options => options with { Coordinates = MobileCoordinates.Px });
        // A portrait image of a screen captured in landscape just before it turned.
        ScreenshotOf(h, 1080, 2400);
        var session = await OpenAsync(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            Capture(
                [
                    N("e1", index: 0, depth: 0, type: FrameLayout, rect: new Rect(0, 0, 2400, 1080)),
                    N(
                        "e2",
                        index: 1,
                        parentIndex: 0,
                        depth: 1,
                        type: "android.widget.EditText",
                        label: "Password",
                        password: true,
                        rect: new Rect(600, 500, 800, 100)
                    ),
                ],
                viewport: Viewport(2400, 1080)
            )
        );

        var withheld = await Assert.ThrowsAsync<EngineException>(() => ShotAsync(session));
        Assert.Equal("ENGINE_FAILURE", withheld.Code);
        var snapshot = await WithPixelsAsync(session);
        Assert.Null(snapshot.Pixels);
        Assert.Equal(0, snapshot.MaskedRegionCount);
    }

    [Fact]
    public async Task Keeps_physical_pixel_bounds_and_viewport_with_coordinates_px_sends_points_as_given_and_masks_secure_fields()
    {
        var h = AndroidHarness(options => options with { Coordinates = MobileCoordinates.Px });
        ScreenshotOf(h, 1080, 2400);
        var session = await OpenAsync(h);
        // With no unit asked for, agent-device answers in physical pixels and labels no unit.
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            Capture(
                [
                    N("e1", index: 0, depth: 0, type: FrameLayout, rect: new Rect(0, 0, 1080, 2400)),
                    N(
                        "e2",
                        index: 1,
                        parentIndex: 0,
                        depth: 1,
                        type: "android.widget.EditText",
                        label: "Password",
                        password: true,
                        rect: new Rect(0, 2100, 1080, 150)
                    ),
                    N(
                        "e3",
                        index: 2,
                        parentIndex: 0,
                        depth: 1,
                        type: "android.widget.Button",
                        label: "Pad",
                        rect: new Rect(105, 1050, 630, 263)
                    ),
                ],
                viewport: Viewport(1080, 2400)
            )
        );

        var snapshot = await WithPixelsAsync(session);

        Assert.Equal(new TraceViewport(1080, 2400), snapshot.Viewport);
        var pad = Named(snapshot.Roots[0], "Pad").Rect!;
        Assert.Equal((105d, 1050d, 630d, 263d), (pad.X, pad.Y, pad.Width, pad.Height));
        Assert.Equal(1, snapshot.Pixels!.MaskedRegionCount);
        var decoded = Decode(snapshot.Pixels!.Png);
        Assert.Equal((1080, 2400, 1d), (decoded.Width, decoded.Height, snapshot.Pixels.Scale));
        Assert.Equal(Black, PixelAt(decoded, 540, 2100));
        Assert.Equal(Black, PixelAt(decoded, 540, 2249));
        Assert.Equal(White, PixelAt(decoded, 540, 2090));
        Assert.Equal(White, PixelAt(decoded, 540, 2260));
        var written = await WrittenAsync(session);
        Assert.Equal(Black, PixelAt(written, 540, 2100));
        Assert.Equal(White, PixelAt(written, 540, 2090));

        await session.PerformAtAsync(
            new Point(420, 1181),
            new PointerAction.Tap(),
            OperationContext.Test,
            CancellationToken.None
        );
        var press = h.Fake.LastArgs("interactions.press")!;
        Assert.Equal((420d, 1181d), (press["x"]!.GetValue<double>(), press["y"]!.GetValue<double>()));
        await session.PerformAtAsync(
            new Point(420, 1181),
            new PointerAction.SwipeTo(new Point(105, 1050)),
            OperationContext.Test,
            CancellationToken.None
        );
        var swipe = h.Fake.LastArgs("interactions.swipe")!;
        Assert.Equal(
            (420d, 1181d, 105d, 1050d),
            (
                swipe["from"]!["x"]!.GetValue<double>(),
                swipe["from"]!["y"]!.GetValue<double>(),
                swipe["to"]!["x"]!.GetValue<double>(),
                swipe["to"]!["y"]!.GetValue<double>()
            )
        );
    }

    private const string GestureHint =
        "Use the coordinate units snapshot reports: points on Apple platforms, physical pixels on Android (dp under coordinateUnit dp), not screenshot pixels. Move the gesture away from the edge or reduce its translation, scale, or rotation.";

    private const string TestHint =
        "Use the density-independent pixels (dp) the screen reports, not screenshot pixels, and move the gesture away from the edge.";

    /// <summary>
    /// agent-device's refusal of a path that ends below a 1080x2400 screen, at (399, 2415), the (152, 920) dp a test sends: it checks the path in
    /// physical pixels and words the refusal in them, then converts only the details to dp at <paramref name="density"/>. <paramref name="top"/> is a bar above the area it checks.
    /// </summary>
    private static Func<JsonNode?> OutOfBounds(double density, double top = 0) =>
        () =>
            throw new AgentDeviceError(
                "INVALID_ARGS",
                $"Gesture point (399, 2415) is outside the usable area of the 1080x{2400 - top} viewport",
                new Dictionary<string, object?>
                {
                    ["reason"] = "GESTURE_TRAJECTORY_OUT_OF_BOUNDS",
                    ["viewport"] = new JsonObject
                    {
                        ["x"] = 0,
                        ["y"] = top / density,
                        ["width"] = 1080 / density,
                        ["height"] = (2400 - top) / density,
                    },
                    ["sample"] = new JsonObject
                    {
                        ["offsetMs"] = 100,
                        ["point"] = new JsonObject { ["x"] = 399 / density, ["y"] = 2415 / density },
                    },
                    ["coordinates"] = Label(density),
                    ["hint"] = GestureHint,
                }
            )
            {
                Reported = true,
            };

    public static TheoryData<string, double, double, bool, string> OutOfBoundsRefusals() =>
        new()
        {
            {
                "in dp, to a test",
                2.625,
                0,
                false,
                $"Gesture point (152, 920) is outside the usable area of the 411.43x914.29 dp viewport. Hint: Nothing was sent. {TestHint}"
            },
            {
                "in dp, to the agent",
                2.625,
                0,
                true,
                "Gesture point (152, 920) is outside the usable area of the 411.43x914.29 dp viewport. Hint: Nothing was sent. Choose a point farther inside the screenshot, away from its edges."
            },
            {
                "in dp below a status bar, naming where its area starts",
                2.625,
                63,
                false,
                $"Gesture point (152, 920) is outside the usable area of the 411.43x890.29 dp viewport at (0, 24). Hint: Nothing was sent. {TestHint}"
            },
        };

    [Theory]
    [MemberData(nameof(OutOfBoundsRefusals))]
    public async Task Words_a_swipe_agent_device_refused_as_out_of_bounds(
        string refusal,
        double density,
        double top,
        bool agent,
        string message
    )
    {
        Assert.NotEmpty(refusal);
        var h = AndroidHarness(still: true);
        var session = await OpenAsync(h);
        h.Fake.Respond(DeviceMethods.InteractionsSwipe, _ => OutOfBounds(density, top)());

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAtAsync(
                new Point(100, 200),
                new PointerAction.SwipeTo(new Point(152, 920)),
                agent ? OperationContext.Agent : OperationContext.Test,
                CancellationToken.None
            )
        );

        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Equal($"swipeTo at point failed: {message}", failure.Message);
    }

    /// <summary>agent-device's refusal of a request in dp on a device that answered no density read.</summary>
    private static JsonNode? DensityUnknown() =>
        throw new AgentDeviceError(
            "UNSUPPORTED_OPERATION",
            "No display density could be read for this request, so its dp coordinates cannot be converted.",
            new Dictionary<string, object?>
            {
                ["reason"] = "coordinate_unit_density_unknown",
                ["dispatched"] = "no",
                ["coordinates"] = Label(unit: "px"),
                ["hint"] =
                    "This device answered no density read. Send coordinateDensity with the pixelDensity of an earlier coordinates label, or send this request with coordinateUnit native and physical pixels.",
            }
        )
        {
            Reported = true,
        };

    public static TheoryData<string, string, string> DensityUnknownPointActions() =>
        new()
        {
            { "tapAt", "tap", "interactions.press" },
            { "doubleTapAt", "doubleTap", "interactions.press" },
            { "a long press at a point", "longPress", "interactions.longPress" },
            { "swipe({ from, to })", "swipeTo", "interactions.swipe" },
            { "swipe({ from, to, duration })", "swipeToTimed", "interactions.pan" },
        };

    [Theory]
    [MemberData(nameof(DensityUnknownPointActions))]
    public async Task Fails_an_action_on_a_device_that_reports_no_density_as_UNSUPPORTED_CAPABILITY_that_names_coordinates_px(
        string name,
        string kind,
        string method
    )
    {
        Assert.NotEmpty(name);
        var h = AndroidHarness(still: true);
        var session = await OpenAsync(h);
        h.Fake.Respond(method, _ => DensityUnknown());
        PointerAction action = kind switch
        {
            "tap" => new PointerAction.Tap(),
            "doubleTap" => new PointerAction.DoubleTap(),
            "longPress" => new PointerAction.LongPress(),
            "swipeTo" => new PointerAction.SwipeTo(new Point(100, 400)),
            _ => new PointerAction.SwipeTo(new Point(100, 400), TimeSpan.FromMilliseconds(500)),
        };

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAtAsync(new Point(100, 200), action, OperationContext.Test, CancellationToken.None)
        );

        RefusedWithPixelsOption(failure);
        Assert.DoesNotContain("coordinateDensity", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>A 1080x2400 screen in dp at 2.625, with the soft keyboard at <paramref name="keyboard"/> physical pixels when given.</summary>
    private static void InDp(Harness h, IReadOnlyList<RawNode> nodes, Rect? keyboard = null) =>
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            var snapshot = Screen(
                1080,
                2400,
                2.625,
                nodes,
                keyboard is { } frame
                    ? new JsonObject
                    {
                        ["kind"] = "visible",
                        ["frame"] = System.Text.Json.JsonSerializer.SerializeToNode(
                            Dp(frame, 2.625),
                            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)
                        ),
                    }
                    : null
            );
            snapshot["appBundleId"] = AndroidAppPackage;
            return snapshot;
        });

    private static RawNode Pad() =>
        N(
            "e2",
            index: 1,
            parentIndex: 0,
            depth: 1,
            type: "android.widget.Button",
            label: "Pad",
            rect: Dp(new Rect(105, 1050, 630, 263), 2.625)
        );

    [Fact]
    public async Task Fails_a_locator_swipe_and_a_scrollTo_that_agent_device_reads_no_display_density_for_as_UNSUPPORTED_CAPABILITY_that_names_coordinates_px()
    {
        var h = AndroidHarness(still: true);
        var session = await OpenAsync(h);
        InDp(h, [Pad()]);
        var snapshot = await session.ObserveAsync(CancellationToken.None);
        h.Fake.Respond(DeviceMethods.InteractionsPan, _ => DensityUnknown());
        h.Fake.Respond(DeviceMethods.InteractionsSwipe, _ => DensityUnknown());

        RefusedWithPixelsOption(
            await Assert.ThrowsAsync<EngineException>(() =>
                session.PerformAsync(
                    Named(snapshot.Roots[0], "Pad"),
                    new LocatorAction.Swipe(ScrollDirection.Left, 0.5, TimeSpan.FromMilliseconds(400)),
                    OperationContext.Test,
                    CancellationToken.None
                )
            )
        );
        RefusedWithPixelsOption(
            await Assert.ThrowsAsync<EngineException>(() =>
                session.PerformAsync(
                    snapshot.Roots[0],
                    new LocatorAction.ScrollTo(ScrollEdge.Bottom),
                    OperationContext.Test,
                    CancellationToken.None
                )
            )
        );
    }

    [Fact]
    public async Task Fails_screen_keyboard_dismiss_when_agent_device_reads_no_display_density_for_the_drag_the_keyboard_needs_as_UNSUPPORTED_CAPABILITY_that_names_coordinates_px()
    {
        var h = AndroidHarness(still: true);
        var session = await OpenAsync(h);
        h.Fake.Respond(DeviceMethods.CommandKeyboard, _ =>
            throw new AgentDeviceError("UNSUPPORTED_OPERATION", "The keyboard cannot be dismissed automatically")
        );
        InDp(h, [], new Rect(0, 1500, 1080, 900));
        h.Fake.Respond(DeviceMethods.InteractionsSwipe, _ => DensityUnknown());

        RefusedWithPixelsOption(await Assert.ThrowsAsync<EngineException>(() => session.Device.DismissKeyboardAsync()));
        Assert.Contains("interactions.swipe", h.Fake.Methods());
    }

    [Fact]
    public async Task Leaves_out_an_edge_to_edge_navigation_bar_at_a_fractional_density_and_keeps_a_wide_popup_that_ends_a_pixel_above_the_edge()
    {
        var h = AndroidHarness();
        var session = await OpenAsync(h);
        // At density 2.625 the 96 pixel bar's bottom edge converts to 914.2857142857142 dp, one floating-point step short of the screen.
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            Screen(
                1080,
                2400,
                2.625,
                [
                    N(
                        "e2",
                        index: 1,
                        parentIndex: 0,
                        depth: 1,
                        type: "android.widget.Button",
                        label: "Pay",
                        bundleId: AndroidAppPackage,
                        rect: Dp(new Rect(100, 1000, 880, 150), 2.625)
                    ),
                    N(
                        "e3",
                        index: 2,
                        depth: 0,
                        type: FrameLayout,
                        bundleId: "com.android.systemui",
                        rect: Dp(new Rect(0, 2304, 1080, 96), 2.625)
                    ),
                    N(
                        "e4",
                        index: 3,
                        parentIndex: 2,
                        depth: 1,
                        type: "android.widget.Button",
                        label: "Back",
                        bundleId: "com.android.systemui",
                        rect: Dp(new Rect(100, 2304, 200, 96), 2.625)
                    ),
                    N(
                        "e5",
                        index: 4,
                        depth: 0,
                        type: FrameLayout,
                        bundleId: "com.android.systemui",
                        rect: Dp(new Rect(0, 1900, 1080, 499), 2.625)
                    ),
                    N(
                        "e6",
                        index: 5,
                        parentIndex: 4,
                        depth: 1,
                        type: "android.widget.Button",
                        label: "Reply",
                        bundleId: "com.android.systemui",
                        rect: Dp(new Rect(100, 2000, 300, 120), 2.625)
                    ),
                ]
            )
        );

        var snapshot = await session.ObserveAsync(CancellationToken.None);

        var names = Walk(snapshot.Roots[0]).Select(node => node.Name).Where(name => name is not null).ToList();
        Assert.Contains("Pay", names);
        Assert.Contains("Reply", names);
        Assert.DoesNotContain("Back", names);
    }

    [Fact]
    public async Task Names_the_open_keyboard_and_duration_for_a_swipe_in_physical_pixels_refused_below_a_viewport_the_keyboard_cut()
    {
        var h = AndroidHarness(options => options with { Coordinates = MobileCoordinates.Px }, still: true);
        var session = await OpenAsync(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            Capture(
                [N("e1", index: 0, depth: 0, type: FrameLayout, rect: new Rect(0, 0, 780, 1688))],
                viewport: Viewport(780, 1688)
            )
        );
        await session.ObserveAsync(CancellationToken.None);
        h.Fake.Respond(DeviceMethods.InteractionsSwipe, _ => throw new AgentDeviceError(
                "INVALID_ARGS",
                "Gesture point (400, 1200) is outside the usable area of the 780x1000 viewport",
                new Dictionary<string, object?>
                {
                    ["reason"] = "GESTURE_TRAJECTORY_OUT_OF_BOUNDS",
                    ["viewport"] = new JsonObject
                    {
                        ["x"] = 0,
                        ["y"] = 0,
                        ["width"] = 780,
                        ["height"] = 1000,
                    },
                    ["sample"] = new JsonObject
                    {
                        ["offsetMs"] = 100,
                        ["point"] = new JsonObject { ["x"] = 400, ["y"] = 1200 },
                    },
                }
            )
            {
                Reported = true,
            });

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAtAsync(
                new Point(200, 400),
                new PointerAction.SwipeTo(new Point(400, 1200)),
                OperationContext.Test,
                CancellationToken.None
            )
        );

        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Equal(
            "swipeTo at point failed: Gesture point (400, 1200) is outside the usable area of the 780x1000 viewport Hint: Nothing was sent. The open soft keyboard cuts the 1688-point screen to that viewport for a swipe with no duration; pass duration to send the path as given, across the keyboard.",
            failure.Message
        );
    }

    [Fact]
    public async Task Names_the_open_keyboard_and_duration_in_dp_for_a_swipe_refused_below_a_viewport_the_keyboard_cut()
    {
        var h = AndroidHarness(still: true);
        var session = await OpenAsync(h);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Screen(1080, 2400, 2.625, []));
        await session.ObserveAsync(CancellationToken.None);
        h.Fake.Respond(DeviceMethods.InteractionsSwipe, _ => throw new AgentDeviceError(
                "INVALID_ARGS",
                "Gesture point (399, 1848) is outside the usable area of the 1080x1575 viewport",
                new Dictionary<string, object?>
                {
                    ["reason"] = "GESTURE_TRAJECTORY_OUT_OF_BOUNDS",
                    ["viewport"] = new JsonObject
                    {
                        ["x"] = 0,
                        ["y"] = 0,
                        ["width"] = 1080 / 2.625,
                        ["height"] = 600,
                    },
                    ["sample"] = new JsonObject
                    {
                        ["offsetMs"] = 100,
                        ["point"] = new JsonObject { ["x"] = 152, ["y"] = 704 },
                    },
                    ["coordinates"] = Label(2.625),
                }
            )
            {
                Reported = true,
            });

        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAtAsync(
                new Point(150, 300),
                new PointerAction.SwipeTo(new Point(152, 704)),
                OperationContext.Test,
                CancellationToken.None
            )
        );

        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Equal(
            "swipeTo at point failed: Gesture point (152, 704) is outside the usable area of the 411.43x600 dp viewport. Hint: Nothing was sent. The open soft keyboard cuts the 914-dp screen to that viewport for a swipe with no duration; pass duration to send the path as given, across the keyboard.",
            failure.Message
        );
    }
}
