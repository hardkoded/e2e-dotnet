// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Mobile.Tests.RawNodes;

namespace E2E.Mobile.Tests.Engine;

public sealed class ObservationTests
{
    private static JsonObject Sparse() =>
        new()
        {
            ["nodes"] = new JsonArray(new JsonObject { ["ref"] = "@e1", ["type"] = "application" }),
            ["snapshotQuality"] = new JsonObject { ["state"] = "sparse" },
        };

    private static SemanticNode Named(SemanticNode root, string name) => Walk(root).First(node => node.Name == name);

    /// <summary>Every node under the root, the root excluded: the device's own tree.</summary>
    private static IEnumerable<SemanticNode> Walk(SemanticNode root)
    {
        foreach (var node in root.Children!)
        {
            yield return node;
            foreach (var inner in Walk(node))
            {
                yield return inner;
            }
        }
    }

    private static async Task<MobileSurface> OpenAttempt(Harness h)
    {
        var session = await h.Boot();
        if (h.App.BundleId is not null || h.App.AppPath is not null)
        {
            await session.RestartAsync(CancellationToken.None);
        }

        return session;
    }

    private static JsonObject Snapshot(JsonObject keyboard)
    {
        var snapshot = FakeDeviceClient.SettingsSnapshot();
        snapshot["keyboard"] = keyboard;
        return snapshot;
    }

    [Fact]
    public async Task Reports_known_keyboard_readings_even_when_the_tree_has_no_key_nodes()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        Assert.Null((await session.ObserveAsync(CancellationToken.None)).KeyboardVisible);

        var frame = new JsonObject
        {
            ["x"] = 0,
            ["y"] = 583,
            ["width"] = 390,
            ["height"] = 261,
        };
        foreach (
            var keyboard in new JsonObject[]
            {
                new() { ["kind"] = "visible", ["frame"] = frame },
                new()
                {
                    ["kind"] = "derived",
                    ["derivation"] = "docked-tree",
                    ["frame"] = frame.DeepClone(),
                },
                new() { ["kind"] = "visibility-only", ["visible"] = true },
                new()
                {
                    ["kind"] = "tree-rejected",
                    ["derivation"] = "docked-tree",
                    ["visible"] = true,
                },
            }
        )
        {
            h.Fake.Respond("capture.snapshot", _ => Snapshot((JsonObject)keyboard.DeepClone()));
            Assert.True((await session.ObserveAsync(CancellationToken.None)).KeyboardVisible);
        }

        h.Fake.Respond("capture.snapshot", _ => Snapshot(new JsonObject { ["kind"] = "absent" }));
        Assert.False((await session.ObserveAsync(CancellationToken.None)).KeyboardVisible);

        h.Fake.Respond("capture.snapshot", _ =>
            Snapshot(new JsonObject { ["kind"] = "unmeasurable", ["reason"] = "keyboard-frame-query-timeout" })
        );
        Assert.Null((await session.ObserveAsync(CancellationToken.None)).KeyboardVisible);
    }

    [Fact]
    public async Task Projects_the_snapshot_under_one_stable_screen_root_with_a_viewport_and_a_fresh_id_generation_each_time_without_the_tap()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var first = await session.ObserveAsync(CancellationToken.None);
        Assert.Equal("app / General", first.Route);

        // The device's application node sits under a root the engine mints: same id every time, the viewport as its box.
        var root = Assert.Single(first.Roots);
        Assert.Equal("root", root.Ref.Id);
        Assert.Equal("screen", root.Role);
        Assert.Equal(new BoundingBox(0, 0, 390, 844), root.Rect);
        Assert.Equal("application", Assert.Single(root.Children!).Role);
        JsonAssert.Args("""{"interactiveOnly":false}""", h.Fake.LastArgs("capture.snapshot"));
        var about = Named(root, "About");

        var second = await session.ObserveAsync(CancellationToken.None);
        Assert.Equal(root.Ref, second.Roots[0].Ref);
        Assert.NotEqual(about.Ref, Named(second.Roots[0], "About").Ref);
    }

    [Fact]
    public async Task Measures_the_screen_in_the_viewport_the_snapshot_publishes_and_in_its_tree_when_it_publishes_none()
    {
        var published = Harness.Create();
        var publishedSession = await OpenAttempt(published);
        // The application node reads 390x844; a published viewport outranks it.
        published.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => WithViewport(402, 874));
        var publishedObservation = await publishedSession.ObserveAsync(CancellationToken.None);
        Assert.Equal(new BoundingBox(0, 0, 402, 874), publishedObservation.Roots[0].Rect);
        Assert.Equal(new TraceViewport(402, 874), publishedObservation.Viewport);
        var tree = Harness.Create();
        var treeSession = await OpenAttempt(tree);
        Assert.Equal(
            new BoundingBox(0, 0, 390, 844),
            (await treeSession.ObserveAsync(CancellationToken.None)).Roots[0].Rect
        );
        Assert.DoesNotContain("capture.screenshot", published.Fake.Methods().Concat(tree.Fake.Methods()));

        // A published size that is not positive is no measurement: the tree decides.
        tree.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => WithViewport(0, 0));
        Assert.Equal(
            new BoundingBox(0, 0, 390, 844),
            (await treeSession.ObserveAsync(CancellationToken.None)).Roots[0].Rect
        );
    }

    private static JsonObject WithViewport(double width, double height)
    {
        var snapshot = FakeDeviceClient.SettingsSnapshot();
        snapshot["viewport"] = new JsonObject { ["width"] = width, ["height"] = height };
        return snapshot;
    }

    [Fact]
    public async Task Keeps_the_known_viewport_for_an_app_drawn_smaller_than_the_screen_and_follows_a_rotation()
    {
        var h = Harness.Create();
        // Calendar behind Notification Center, read live on an iOS 26 simulator: its tree, healthy, clipped to a third of the screen.
        h.Fake.Respond(DeviceMethods.CaptureScreenshot, _ => new JsonObject
        {
            ["logicalWidth"] = 390,
            ["logicalHeight"] = 844,
            ["width"] = 1170,
            ["height"] = 2532,
            ["pixelDensity"] = 3,
        });
        var session = await OpenAttempt(h);
        Assert.Equal(
            new BoundingBox(0, 0, 390, 844),
            (await session.ObserveAsync(CancellationToken.None)).Roots[0].Rect
        );
        int Screenshots() => h.Fake.Methods().Count(method => method == "capture.screenshot");
        var before = Screenshots();
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            var snapshot = WithViewport(130, 281.33);
            snapshot["snapshotQuality"] = new JsonObject { ["state"] = "healthy" };
            return snapshot;
        });
        Assert.Equal(
            new BoundingBox(0, 0, 390, 844),
            (await session.ObserveAsync(CancellationToken.None)).Roots[0].Rect
        );
        Assert.Equal(before + 1, Screenshots());

        // A rotation is the known size transposed: taken as it comes, without asking the device.
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => WithViewport(844, 390));
        Assert.Equal(
            new BoundingBox(0, 0, 844, 390),
            (await session.ObserveAsync(CancellationToken.None)).Roots[0].Rect
        );
        Assert.Equal(before + 1, Screenshots());

        // Any other size replaces the known one when the device's screen agrees.
        h.Fake.Respond(DeviceMethods.CaptureScreenshot, _ => new JsonObject
        {
            ["logicalWidth"] = 402,
            ["logicalHeight"] = 874,
        });
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => WithViewport(402, 874));
        Assert.Equal(
            new BoundingBox(0, 0, 402, 874),
            (await session.ObserveAsync(CancellationToken.None)).Roots[0].Rect
        );
        // A real device's screenshot reports no logical size: the tree's size stands.
        h.Fake.Respond(DeviceMethods.CaptureScreenshot, _ => new JsonObject { ["width"] = 1125, ["height"] = 2001 });
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => WithViewport(375, 667));
        Assert.Equal(
            new BoundingBox(0, 0, 375, 667),
            (await session.ObserveAsync(CancellationToken.None)).Roots[0].Rect
        );
    }

    [Fact]
    public async Task Asks_for_interactive_only_snapshots_when_configured()
    {
        var h = Harness.Create(options => options with { Snapshot = SnapshotMode.Interactive });
        var session = await OpenAttempt(h);
        await session.ObserveAsync(CancellationToken.None);
        JsonAssert.Args("""{"interactiveOnly":true}""", h.Fake.LastArgs("capture.snapshot"));
    }

    [Theory]
    [InlineData("com.example.app")]
    [InlineData("com.example.app.pr123")]
    public async Task Locates_a_screen_of_the_app_under_test_on_app_whatever_its_bundle_id_is(string bundleId)
    {
        var h = Harness.Create(app: app => app with { BundleId = bundleId });
        h.Fake.Respond(DeviceMethods.AppsOpen, _ => new JsonObject
        {
            ["appName"] = "Example",
            ["appBundleId"] = bundleId,
        });
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            var snapshot = FakeDeviceClient.SettingsSnapshot();
            snapshot["appName"] = "Example";
            snapshot["appBundleId"] = bundleId;
            return snapshot;
        });
        var session = await OpenAttempt(h);
        Assert.Equal("app / General", (await session.ObserveAsync(CancellationToken.None)).Route);

        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => FakeDeviceClient.SettingsSnapshot());
        Assert.Equal("com.apple.Preferences / General", (await session.ObserveAsync(CancellationToken.None)).Route);
    }

    [Fact]
    public async Task Keeps_app_on_the_build_under_test_when_another_build_takes_over_its_display_name()
    {
        var h = Harness.Create(app: app => app with { BundleId = "Example" });
        var session = await h.Boot();
        h.Fake.Respond(DeviceMethods.AppsOpen, _ => new JsonObject
        {
            ["appName"] = "Example",
            ["appBundleId"] = "com.example.pr",
        });
        await session.RestartAsync(CancellationToken.None);

        JsonObject Snapshot(string name, string id)
        {
            var snapshot = FakeDeviceClient.SettingsSnapshot();
            snapshot["appName"] = name;
            snapshot["appBundleId"] = id;
            return snapshot;
        }

        // An app whose bundle id is the target's display name is still another app.
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Snapshot("Other", "Example"));
        Assert.Equal("Example / General", (await session.ObserveAsync(CancellationToken.None)).Route);

        h.Fake.Respond(DeviceMethods.AppsOpen, _ => new JsonObject
        {
            ["appName"] = "Example",
            ["appBundleId"] = "com.example.store",
        });
        await session.OpenAppAsync("com.example.store");

        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Snapshot("Example", "com.example.store"));
        Assert.Equal("com.example.store / General", (await session.ObserveAsync(CancellationToken.None)).Route);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => Snapshot("Example", "com.example.pr"));
        Assert.Equal("app / General", (await session.ObserveAsync(CancellationToken.None)).Route);
    }

    [Fact]
    public async Task Retries_a_sparse_snapshot_device_side_before_returning_it()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        var calls = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            ++calls < 2 ? Sparse() : FakeDeviceClient.SettingsSnapshot()
        );
        var snapshot = await session.ObserveAsync(CancellationToken.None);
        Assert.Equal(2, calls);
        Assert.Equal(11, Walk(snapshot.Roots[0]).Count());
        Assert.Equal([TimeSpan.FromMilliseconds(1200)], h.Delays);
    }

    [Fact]
    public async Task Flags_a_tree_agent_device_cut_or_one_still_sparse_after_the_retries_as_truncated_a_whole_tree_carries_no_flag()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        Assert.False((await session.ObserveAsync(CancellationToken.None)).Truncated);

        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            var cut = FakeDeviceClient.SettingsSnapshot();
            cut["truncated"] = true;
            return cut;
        });
        Assert.True((await session.ObserveAsync(CancellationToken.None)).Truncated);

        // One application node after every retry: the screen holds more than the listing shows.
        var calls = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            calls++;
            return Sparse();
        });
        var sparse = await session.ObserveAsync(CancellationToken.None);
        Assert.Equal(3, calls);
        Assert.Single(Walk(sparse.Roots[0]));
        Assert.True(sparse.Truncated);
    }

    [Fact]
    public async Task Holds_the_status_bar_in_a_fixed_state_for_a_screenshot_taken_for_comparison_and_only_then()
    {
        var h = Harness.Create();
        var png = PngCodec.Encode(PngCodec.Solid(195, 422, 4, 255));
        var asked = new List<bool?>();
        h.Fake.Respond(DeviceMethods.CaptureScreenshot, options =>
        {
            asked.Add(options?["normalizeStatusBar"]?.GetValue<bool>());
            File.WriteAllBytes(options!["path"]!.GetValue<string>(), png);
            return new JsonObject { ["path"] = options["path"]!.GetValue<string>() };
        });
        var session = await OpenAttempt(h);
        await session.ObserveAsync(
            new ObserveOptions { Pixels = true },
            TimeSpan.FromSeconds(30),
            CancellationToken.None
        );
        await session.ObserveAsync(
            new ObserveOptions { Pixels = true, Comparable = true },
            TimeSpan.FromSeconds(30),
            CancellationToken.None
        );
        Assert.Equal([null, true], asked);
    }

    [Fact]
    public async Task Counts_the_regions_it_paints_over_secure_fields_in_a_screenshot()
    {
        var h = Harness.Create();
        var png = PngCodec.Encode(PngCodec.Solid(195, 422, 4, 255));
        h.Fake.Respond(DeviceMethods.CaptureScreenshot, options =>
        {
            File.WriteAllBytes(options!["path"]!.GetValue<string>(), png);
            return new JsonObject
            {
                ["path"] = options["path"]!.GetValue<string>(),
                ["logicalWidth"] = 390,
                ["logicalHeight"] = 844,
            };
        });
        var session = await OpenAttempt(h);
        var observation = await session.ObserveAsync(CancellationToken.None);
        var secure = Walk(observation.Roots[0]).Count(node => node.States?.Secure == true);
        Assert.True(secure > 0);
        Assert.Equal(secure, (await session.ScreenshotAsync(CancellationToken.None)).MaskedRegionCount);
    }

    [Fact]
    public async Task Withholds_the_pixels_of_a_screen_with_a_secure_field_when_the_image_cannot_be_read_or_decoded()
    {
        var h = Harness.Create();
        var artifactsDir = Directory.CreateTempSubdirectory("e2e-mobile-artifacts-");
        try
        {
            // A PNG signature and header naming the size, with no image data behind them: the size reads, the decode fails.
            var headerOnly = PngCodec.Encode(PngCodec.Solid(195, 422, 4, 0))[..33];
            byte[] shot = [1, 2, 3];
            h.Fake.Respond(DeviceMethods.CaptureScreenshot, options =>
            {
                File.WriteAllBytes(options!["path"]!.GetValue<string>(), shot);
                return new JsonObject { ["path"] = options["path"]!.GetValue<string>() };
            });
            var session = await Screens.OpenAttempt(h, artifactsDir.FullName);
            foreach (var bytes in new[] { new byte[] { 1, 2, 3 }, headerOnly })
            {
                shot = bytes;
                var observation = await session.ObserveAsync(
                    new ObserveOptions { Pixels = true },
                    TimeSpan.FromSeconds(30),
                    CancellationToken.None
                );
                // No usable image was taken, so none was withheld, and the matcher waits for the next one.
                Assert.Null(observation.Pixels);
                Assert.Single(observation.Roots[0].Children!);
                var withheld = await Assert.ThrowsAsync<EngineException>(() =>
                    session.ScreenshotBlobAsync(
                        null,
                        OperationContext.Test with
                        {
                            Timeout = TimeSpan.FromSeconds(30),
                        },
                        CancellationToken.None
                    )
                );
                Assert.Equal("ENGINE_FAILURE", withheld.Code);
            }

            // A secure field without bounds is unmaskable whatever the device would capture, so no screenshot is taken.
            h.Fake.Respond(DeviceMethods.CaptureScreenshot, _ =>
                throw new AgentDeviceError("COMMAND_FAILED", "screenshot failed")
            );
            h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
                FakeDeviceClient.NodesOnly([
                    N("e1", index: 0, depth: 0, type: "application", label: "Bank", rect: R(0, 0, 390, 844)),
                    N("e2", index: 1, parentIndex: 0, depth: 1, type: "SecureTextField", label: "PIN"),
                ])
            );
            var screenshots = h.Fake.Methods().Count(method => method == "capture.screenshot");
            var unbounded = await session.ObserveAsync(
                new ObserveOptions { Pixels = true },
                TimeSpan.FromSeconds(30),
                CancellationToken.None
            );
            Assert.Null(unbounded.Pixels);
            Assert.Equal(0, unbounded.MaskedRegionCount);
            var denied = await Assert.ThrowsAsync<ConfigurationException>(() =>
                session.ScreenshotBlobAsync(
                    null,
                    OperationContext.Test with
                    {
                        Timeout = TimeSpan.FromSeconds(30),
                    },
                    CancellationToken.None
                )
            );
            Assert.Equal("POLICY_DENIED", denied.Code);
            Assert.Equal(screenshots, h.Fake.Methods().Count(method => method == "capture.screenshot"));
            Assert.False(Directory.Exists(Path.Combine(artifactsDir.FullName, "screenshots")));
        }
        finally
        {
            artifactsDir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Captures_pixels_on_request_masks_every_secure_node_and_degrades_to_tree_only_when_it_cannot()
    {
        var h = Harness.Create();
        // 390x844 viewport at half scale: a small white RGBA image keeps the encode cheap and still proves the bounds are scaled.
        var png = PngCodec.Encode(PngCodec.Solid(195, 422, 4, 255));
        h.Fake.Respond(DeviceMethods.CaptureScreenshot, options =>
        {
            File.WriteAllBytes(options!["path"]!.GetValue<string>(), png);
            return new JsonObject { ["path"] = options["path"]!.GetValue<string>() };
        });
        var session = await OpenAttempt(h);
        var timeout = TimeSpan.FromSeconds(30);
        var observation = await session.ObserveAsync(
            new ObserveOptions { Pixels = true },
            timeout,
            CancellationToken.None
        );
        var pixels = observation.Pixels!;
        Assert.Equal(0.5, pixels.Scale);
        // One secure node on the Settings fixture: the Password field at y=270, 44 tall.
        Assert.Equal(1, pixels.MaskedRegionCount);
        var decoded = PngCodec.Decode(pixels.Png);
        Assert.Equal((195, 422), (decoded.Width, decoded.Height));
        int[] At(DecodedPng image, int x, int y) =>
            [
                image.Pixels[(((y * 195) + x) * 4)],
                image.Pixels[(((y * 195) + x) * 4) + 1],
                image.Pixels[(((y * 195) + x) * 4) + 2],
            ];
        Assert.Equal([0, 0, 0], At(decoded, 100, 290 / 2));
        Assert.Equal([255, 255, 255], At(decoded, 100, 240 / 2));

        // Without the option the observation is the tree alone.
        Assert.Null((await session.ObserveAsync(timeout, CancellationToken.None)).Pixels);

        // Android flags a password EditText by attribute, not by class; it is painted over the same way.
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.NodesOnly([
                N("e1", index: 0, depth: 0, type: "android.widget.FrameLayout", rect: new Rect(0, 0, 390, 844)),
                N(
                    "e2",
                    index: 1,
                    parentIndex: 0,
                    depth: 1,
                    type: "android.widget.EditText",
                    label: "Password",
                    value: "hunter2",
                    password: true,
                    rect: new Rect(0, 270, 390, 44)
                ),
            ])
        );
        var android = await session.ObserveAsync(new ObserveOptions { Pixels = true }, timeout, CancellationToken.None);
        Assert.Equal(1, android.Pixels!.MaskedRegionCount);
        var password = Named(android.Roots[0], "Password");
        Assert.Equal("textbox", password.Role);
        Assert.True(password.States!.Secure);
        Assert.Null(password.Value);
        var androidPixels = PngCodec.Decode(android.Pixels.Png);
        Assert.Equal([0, 0, 0], At(androidPixels, 100, 290 / 2));
        Assert.Equal([255, 255, 255], At(androidPixels, 100, 240 / 2));

        // A secure node without bounds cannot be masked: the tree ships, the image does not, and no region counts as masked.
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.NodesOnly([N("e1", type: "SecureTextField", label: "PIN", value: "1234")])
        );
        var unmaskable = await session.ObserveAsync(
            new ObserveOptions { Pixels = true },
            timeout,
            CancellationToken.None
        );
        Assert.Null(unmaskable.Pixels);
        Assert.Equal(0, unmaskable.MaskedRegionCount);
        Assert.Single(unmaskable.Roots[0].Children!);
        // A snapshot without geometry keeps the viewport the session last learned.
        Assert.Equal(new TraceViewport(390, 844), unmaskable.Viewport);

        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => FakeDeviceClient.SettingsSnapshot());
        h.Fake.Respond(DeviceMethods.CaptureScreenshot, _ =>
            throw new AgentDeviceError("COMMAND_FAILED", "screenshot failed")
        );
        var treeOnly = await session.ObserveAsync(
            new ObserveOptions { Pixels = true },
            timeout,
            CancellationToken.None
        );
        // No screenshot was taken, so none was withheld.
        Assert.Null(treeOnly.Pixels);
        Assert.Null(treeOnly.MaskedRegionCount);
        Assert.NotEmpty(treeOnly.Roots[0].Children!);
    }

    [Fact]
    public async Task Masks_a_secure_field_on_a_screenshot_that_came_back_turned_90_degrees_from_the_screen()
    {
        var h = Harness.Create();
        // An iOS simulator in landscape can capture in portrait: a third of 390x844 for an 844x390 screen.
        var png = PngCodec.Encode(PngCodec.Solid(130, 282, 3, 200));
        h.Fake.Respond(DeviceMethods.CaptureScreenshot, options =>
        {
            File.WriteAllBytes(options!["path"]!.GetValue<string>(), png);
            return new JsonObject { ["path"] = options["path"]!.GetValue<string>() };
        });
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            var snapshot = FakeDeviceClient.NodesOnly([
                N("e1", index: 0, depth: 0, type: "application", label: "Bank", rect: R(0, 0, 844, 390)),
                N(
                    "e2",
                    index: 1,
                    parentIndex: 0,
                    depth: 1,
                    type: "SecureTextField",
                    label: "Password",
                    rect: R(100, 210, 300, 45)
                ),
            ]);
            snapshot["viewport"] = new JsonObject { ["width"] = 844, ["height"] = 390 };
            return snapshot;
        });
        var session = await OpenAttempt(h);

        var capture = await session.ObserveAsync(
            new ObserveOptions { Pixels = true },
            TimeSpan.FromSeconds(30),
            CancellationToken.None
        );
        Assert.Equal(1, capture.Pixels!.MaskedRegionCount);
        var shots = new[] { capture.Pixels.Png, (await session.ScreenshotAsync(CancellationToken.None)).Png };
        foreach (var shot in shots)
        {
            var image = PngCodec.Decode(shot);
            int[] At(int x, int y)
            {
                var at = (y * image.Width + x) * image.Channels;
                return [image.Pixels[at], image.Pixels[at + 1], image.Pixels[at + 2]];
            }

            // The field turned clockwise, then counterclockwise: nothing says which way the image is turned.
            Assert.Equal([0, 0, 0], At(50, 80));
            Assert.Equal([0, 0, 0], At(75, 200));
            Assert.Equal([200, 200, 200], At(50, 200));
            Assert.Equal([200, 200, 200], At(75, 80));
            // Where the field would sit on an upright image is left alone.
            Assert.Equal([200, 200, 200], At(20, 77));
        }
    }

    [Fact]
    public async Task Is_an_empty_screen_before_any_app_is_open_when_no_app_is_pinned_and_a_fault_when_one_is()
    {
        var free = Harness.Create(pinned: false);
        free.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            throw new AgentDeviceError("SESSION_NOT_FOUND", "No active app session")
        );

        // No tree means no geometry: the viewport comes from the device's screenshot metadata, once.
        free.Fake.Respond(DeviceMethods.CaptureScreenshot, _ => new JsonObject
        {
            ["logicalWidth"] = 390,
            ["logicalHeight"] = 844,
            ["width"] = 1170,
            ["height"] = 2532,
            ["pixelDensity"] = 3,
        });
        var session = await OpenAttempt(free);
        var closed = await Assert.ThrowsAsync<EngineException>(() => session.ObserveAsync(CancellationToken.None));
        Assert.Equal("INVALID_STATE", closed.Code);
        free.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => FakeDeviceClient.SettingsSnapshot());
        await session.OpenAppAsync("Settings", cancellationToken: CancellationToken.None);
        free.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            throw new AgentDeviceError("SESSION_NOT_FOUND", "No active app session")
        );
        var empty = await session.ObserveAsync(CancellationToken.None);
        var root = Assert.Single(empty.Roots);
        Assert.Equal("root", root.Ref.Id);
        Assert.Equal("screen", root.Role);
        Assert.Equal(new BoundingBox(0, 0, 390, 844), root.Rect);
        Assert.Empty(root.Children ?? []);
        Assert.Equal("com.apple.Preferences", empty.Route);
        Assert.False(empty.Truncated);
        await session.ObserveAsync(CancellationToken.None);
        Assert.Single(free.Fake.Methods(), method => method == "capture.screenshot");

        // A device that reports no geometry at all cannot be observed: an invented viewport would misplace every tap.
        var blind = Harness.Create(pinned: false);
        blind.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => new JsonObject { ["nodes"] = new JsonArray() });
        blind.Fake.Respond(DeviceMethods.CaptureScreenshot, _ => new JsonObject());
        var blindSession = await OpenAttempt(blind);
        await blindSession.OpenAppAsync("Settings", cancellationToken: CancellationToken.None);
        var unknown = await Assert.ThrowsAsync<EngineException>(() =>
            blindSession.ObserveAsync(CancellationToken.None)
        );
        Assert.Equal("ENGINE_FAILURE", unknown.Code);
        Assert.Contains("viewport is unknown", unknown.Message, StringComparison.Ordinal);

        var pinned = Harness.Create();
        var pinnedSession = await OpenAttempt(pinned);
        pinned.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            throw new AgentDeviceError("SESSION_NOT_FOUND", "No active app session")
        );
        var fault = await Assert.ThrowsAsync<EngineException>(() => pinnedSession.ObserveAsync(CancellationToken.None));
        Assert.Equal("INVALID_STATE", fault.Code);
    }

    // Every input entry runs under its budget; one that went out and timed out is possibly committed, so the runner never repeats it.
    [Theory]
    [InlineData("tap", DeviceMethods.InteractionsPress)]
    [InlineData("screen swipe", DeviceMethods.InteractionsPan)]
    [InlineData("tap at point", DeviceMethods.InteractionsPress)]
    [InlineData("type", DeviceMethods.InteractionsType)]
    [InlineData("press", DeviceMethods.CommandKeyboard)]
    [InlineData("keyboard dismiss", DeviceMethods.CommandKeyboard)]
    [InlineData("back", DeviceMethods.CommandBack)]
    [InlineData("open link", DeviceMethods.AppsOpen)]
    public async Task Ends_an_input_hung_on_its_device_command_at_its_budget_as_possibly_committed(
        string entry,
        string method
    )
    {
        var h = Harness.Create();

        // A budget runs out when the test spends it, like upstream's fake timers. A real 200 ms wait also cuts off the setup's own
        // observation when a loaded runner stretches it.
        h.Clock.ManualTimers = true;
        var session = await Screens.OpenAttempt(h, actionTimeout: TimeSpan.FromMilliseconds(2_000));
        // The launch's transition is over before the input: a budget shorter than the transition is refused, so the input is only sent once it is not in flight.
        h.Clock.Advance(TimeSpan.FromMilliseconds(600));
        var root = await Screens.RootOf(session);
        var about = Named(root, "About");
        var sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Fake.RespondAsync(method, (options, _) =>
        {
            // The status read a key press asks for first is not the input.
            if (options?["action"]?.GetValue<string>() == "status")
            {
                return Task.FromResult<JsonNode?>(new JsonObject());
            }

            sent.TrySetResult();
            return new TaskCompletionSource<JsonNode?>().Task;
        });
        Task hung = entry switch
        {
            "tap" => session.PerformAsync(
                about,
                new LocatorAction.Tap(),
                OperationContext.Test,
                CancellationToken.None
            ),
            "screen swipe" => session.PerformAsync(
                root,
                new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
                OperationContext.Test,
                CancellationToken.None
            ),
            "tap at point" => session.PerformAtAsync(
                new Point(10, 10),
                new PointerAction.Tap(),
                OperationContext.Test,
                CancellationToken.None
            ),
            "type" => session.TypeTextAsync("hi", replace: false, CancellationToken.None),
            "press" => session.PressAsync("Enter", CancellationToken.None),
            "keyboard dismiss" => session.DismissKeyboardAsync(CancellationToken.None),
            "back" => session.BackAsync(OperationContext.Test, CancellationToken.None),
            "open link" => session.OpenLinkAsync(
                "https://example.com/orders/42",
                OperationContext.Test,
                CancellationToken.None
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(entry), entry, null),
        };
        await sent.Task;
        await h.Clock.SpendUntil(hung, TimeSpan.FromMilliseconds(250));
        var failure = await Assert.ThrowsAsync<EngineException>(() => hung);
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", failure.Code);
    }

    [Fact]
    public async Task Sends_nothing_once_a_settling_target_spent_the_budget_and_no_keystroke_once_a_focus_tap_used_it_up()
    {
        var h = Harness.Create(options => options with { TransitionMilliseconds = 120 });

        // The budget runs out when the test spends it; a real 100 ms wait also cuts off the setup's own observations on a loaded runner.
        h.Clock.ManualTimers = true;
        var session = await Screens.OpenAttempt(h, actionTimeout: TimeSpan.FromMilliseconds(100));
        var about = await Screens.Observed(session, "About");

        // The launch's transition is over before the first tap: a budget shorter than the transition is refused, so the tap goes out once it is not in flight.
        h.Clock.Advance(TimeSpan.FromMilliseconds(150));

        // About moves with the tap, so the next tap relocates it first; a slow relocation spends the whole budget.
        await session.PerformAsync(about, new LocatorAction.Tap(), OperationContext.Test, CancellationToken.None);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
            FakeDeviceClient.SnapshotOf(
                RawNodes.SettingsNodes.Select(node =>
                    node.Label == "About" ? node with { Rect = new Rect(0, 400, 390, 44) } : node
                )
            )
        );
        var moved = await Screens.Observed(session, "About");
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            h.Clock.Spend(TimeSpan.FromMilliseconds(400));
            return FakeDeviceClient.SettingsSnapshot();
        });
        int Presses() => h.Fake.Methods().Count(method => method == DeviceMethods.InteractionsPress);
        var before = Presses();
        var late = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(moved, new LocatorAction.Tap(), OperationContext.Test, CancellationToken.None)
        );
        Assert.Equal("OPERATION_TIMEOUT", late.Code);
        Assert.Equal(before, Presses());

        // A key on an unfocused field taps it, then types. The tap answers within its grace but past the budget, so the keystroke is not sent.
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => FakeDeviceClient.SettingsSnapshot());
        var field = await Screens.Observed(session, "Search");
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ =>
        {
            h.Clock.Spend(TimeSpan.FromMilliseconds(170));
            return new JsonObject();
        });
        var cut = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(field, new LocatorAction.Press("a"), OperationContext.Agent, CancellationToken.None)
        );
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", cut.Code);
        Assert.Equal(EngineErrorCodes.OperationTimeout, Assert.IsType<EngineException>(cut.InnerException).Code);
        Assert.DoesNotContain(DeviceMethods.InteractionsType, h.Fake.Methods());
    }

    [Fact]
    public async Task Refuses_a_long_press_that_holds_longer_than_its_timeout_leaves_before_sending_it()
    {
        var h = Harness.Create();
        var session = await Screens.OpenAttempt(h, actionTimeout: TimeSpan.FromSeconds(2));
        var about = await Screens.Observed(session, "About");
        var onNode = await Assert.ThrowsAsync<EngineException>(() =>
            session.LongPressAsync(about, TimeSpan.FromSeconds(3))
        );
        Assert.Equal("NOT_ACTIONABLE", onNode.Code);
        var atPoint = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAtAsync(
                new Point(10, 10),
                new PointerAction.LongPress(TimeSpan.FromSeconds(3)),
                OperationContext.Test,
                CancellationToken.None
            )
        );
        Assert.Equal("NOT_ACTIONABLE", atPoint.Code);
        Assert.DoesNotContain(DeviceMethods.InteractionsLongPress, h.Fake.Methods());
    }

    [Fact]
    public async Task Keeps_a_timed_out_input_in_flight_the_next_attempt_waits_for_the_device_command_to_settle()
    {
        var h = Harness.Create();
        h.Clock.ManualTimers = true;
        var session = await Screens.OpenAttempt(h, actionTimeout: TimeSpan.FromMilliseconds(200));
        var about = await Screens.Observed(session, "About");
        var pressed = new TaskCompletionSource<JsonNode?>();
        var settled = false;
        var sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Fake.RespondAsync(DeviceMethods.InteractionsPress, (_, _) =>
        {
            sent.TrySetResult();
            return pressed.Task;
        });
        var tap = session.PerformAsync(about, new LocatorAction.Tap(), CancellationToken.None);
        await sent.Task;
        await h.Clock.SpendUntil(tap, TimeSpan.FromMilliseconds(250));
        var failure = await Assert.ThrowsAsync<EngineException>(() => tap);
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", failure.Code);
        Assert.False(settled);

        // The attempt ends; the command it abandoned is still running on the device, so the next attempt cannot start yet.
        await session.DisposeAsync();
        var next = h.Boot();
        Assert.False(next.IsCompleted);
        settled = true;
        pressed.SetResult(new JsonObject());
        await next;
        Assert.True(settled);
    }

    [Fact]
    public async Task Cancels_a_snapshot_when_the_operation_aborts()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        h.Fake.RespondAsync(DeviceMethods.CaptureSnapshot, (_, _) => new TaskCompletionSource<JsonNode?>().Task);
        using var controller = new CancellationTokenSource();
        var pending = session.ObserveAsync(controller.Token);
        await controller.CancelAsync();
        var cancelled = await Assert.ThrowsAsync<EngineException>(() => pending);
        Assert.Equal("CANCELLED", cancelled.Code);
    }

    private static readonly LocatorExpression About = LocatorExpression.For(
        "text",
        TextMatch.FromString("About"),
        new TextMatchOptions(),
        "value"
    );

    private static Task<JsonNode?> Never() => new TaskCompletionSource<JsonNode?>().Task;

    // A test that sets ManualTimers below has budgets that run out when it spends them, like upstream's fake timers, so a loaded runner cannot end one early.
    [Fact]
    public async Task Bounds_a_snapshot_by_the_operation_budget()
    {
        var h = Harness.Create();
        h.Clock.ManualTimers = true;
        var session = await Screens.OpenAttempt(h);
        h.Fake.RespondAsync(DeviceMethods.CaptureSnapshot, (_, _) => Never());
        var locate = session.LocateAsync(About, TimeSpan.FromMilliseconds(300), CancellationToken.None);
        await h.Clock.SpendUntil(locate, TimeSpan.FromMilliseconds(350));
        var failure = await Assert.ThrowsAsync<EngineException>(() => locate);
        Assert.Equal("OPERATION_TIMEOUT", failure.Code);
    }

    [Fact]
    public async Task Returns_a_sparse_capture_when_the_budget_cannot_fit_a_retry_instead_of_timing_out()
    {
        var h = Harness.Create();
        h.Clock.ManualTimers = true;
        var session = await Screens.OpenAttempt(h);
        var snapshots = 0;
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ =>
        {
            snapshots++;
            return Sparse();
        });
        Assert.Empty(await session.LocateAsync(About, TimeSpan.FromMilliseconds(500), CancellationToken.None));
        Assert.Equal(1, snapshots);
        Assert.Empty(h.Delays);
    }

    [Fact]
    public async Task Bounds_the_snapshots_of_a_keyboard_dismissal_by_its_budget_and_reports_one_cut_off_after_the_drag_as_possibly_committed()
    {
        var h = Harness.Create();
        h.Clock.ManualTimers = true;
        var session = await Screens.OpenAttempt(h);
        h.Fake.Respond(DeviceMethods.CommandKeyboard, _ =>
            throw new AgentDeviceError(
                "UNSUPPORTED_OPERATION",
                "Unable to dismiss the iOS keyboard: the keyboard exposes no dismiss key"
            )
        );
        var keyboardUp = FakeDeviceClient.SettingsSnapshot();
        keyboardUp["viewport"] = new JsonObject { ["width"] = 390, ["height"] = 844 };
        keyboardUp["keyboard"] = new JsonObject
        {
            ["kind"] = "visible",
            ["frame"] = new JsonObject
            {
                ["x"] = 0,
                ["y"] = 583,
                ["width"] = 390,
                ["height"] = 261,
            },
        };
        var snapshots = 0;
        var dragged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Fake.RespondAsync(DeviceMethods.CaptureSnapshot, (_, _) =>
        {
            if (snapshots++ == 0)
            {
                return Task.FromResult<JsonNode?>(keyboardUp);
            }

            dragged.TrySetResult();
            return Never();
        });
        var dismiss = session.DismissKeyboardAsync(
            CancellationToken.None,
            session.InputBudget("keyboard dismiss", TimeSpan.FromMilliseconds(300), CancellationToken.None)
        );
        await dragged.Task;
        await h.Clock.SpendUntil(dismiss, TimeSpan.FromMilliseconds(350));
        var failure = await Assert.ThrowsAsync<EngineException>(() => dismiss);
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", failure.Code);
        Assert.Single(h.Fake.Calls, call => call.Method == "interactions.swipe");
    }

    [Fact]
    public async Task Lets_a_slow_snapshot_run_for_the_whole_timeout_the_locate_gets()
    {
        var h = Harness.Create();
        h.Clock.ManualTimers = true;
        var session = await Screens.OpenAttempt(h);

        // The snapshot takes 300 ms of the test's clock, so a loaded runner cannot make it outlast the 500 ms the locate gets.
        h.Fake.RespondAsync(DeviceMethods.CaptureSnapshot, (_, _) =>
        {
            h.Clock.Spend(TimeSpan.FromMilliseconds(300));
            return Task.FromResult<JsonNode?>(FakeDeviceClient.SettingsSnapshot());
        });
        Assert.Single(await session.LocateAsync(About, TimeSpan.FromMilliseconds(500), CancellationToken.None));
    }

    [Fact]
    public async Task Takes_no_second_snapshot_for_a_capture_the_budget_abandoned()
    {
        var h = Harness.Create();
        h.Clock.ManualTimers = true;
        var session = await Screens.OpenAttempt(h);
        var snapshots = 0;

        // The budget runs out when the test spends it, and the capture fails only once the test lets it, after the budget has abandoned
        // it: with real waits a loaded runner can let the failure land first.
        var sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var failsNow = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Fake.RespondAsync(DeviceMethods.CaptureSnapshot, async (_, _) =>
        {
            snapshots++;
            sent.TrySetResult();
            try
            {
                await failsNow.Task;
                throw new AgentDeviceError(
                    "COMMAND_FAILED",
                    "regular iOS snapshot presentation requires a valid viewport",
                    new Dictionary<string, object?> { ["reason"] = "invalid-viewport" }
                );
            }
            finally
            {
                failed.SetResult();
            }
        });
        var locating = Assert.ThrowsAsync<EngineException>(() =>
            session.LocateAsync(About, TimeSpan.FromMilliseconds(300), CancellationToken.None)
        );
        await sent.Task;
        await h.Clock.SpendUntil(locating, TimeSpan.FromMilliseconds(300));
        var failure = await locating;
        Assert.Equal("OPERATION_TIMEOUT", failure.Code);
        failsNow.SetResult();
        await failed.Task;

        // Nothing is awaiting the abandoned capture, so a second snapshot would have to come from a retry started on its late failure.
        await Task.Delay(100);
        Assert.Equal(1, snapshots);
    }

    [Fact]
    public async Task Bounds_screenshot_by_operation_budget()
    {
        var h = Harness.Create();
        var artifactsDir = Directory.CreateTempSubdirectory("e2e-mobile-artifacts-");
        try
        {
            var session = await Screens.OpenAttempt(h, artifactsDir.FullName);
            h.Fake.RespondAsync(DeviceMethods.CaptureScreenshot, (_, _) => Never());
            var failure = await Assert.ThrowsAsync<EngineException>(() =>
                session.ScreenshotBlobAsync(
                    null,
                    OperationContext.Test with
                    {
                        Timeout = TimeSpan.FromMilliseconds(300),
                    },
                    CancellationToken.None
                )
            );
            Assert.Equal("OPERATION_TIMEOUT", failure.Code);
        }
        finally
        {
            artifactsDir.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Rethrows_OPERATION_TIMEOUT_from_capturePixels_during_observe()
    {
        var h = Harness.Create();
        var session = await OpenAttempt(h);
        h.Fake.RespondAsync(DeviceMethods.CaptureScreenshot, (_, _) => Never());
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.ObserveAsync(
                new ObserveOptions { Pixels = true },
                TimeSpan.FromMilliseconds(300),
                CancellationToken.None
            )
        );
        Assert.Equal("OPERATION_TIMEOUT", failure.Code);
    }

    [Fact]
    public async Task Shares_one_budget_across_observe_steps_so_screenshot_cannot_take_a_fresh_budget()
    {
        var h = Harness.Create();
        h.Clock.ManualTimers = true;
        var session = await OpenAttempt(h);
        // The snapshot carries its geometry, so the only screenshot is the observation's pixels. The snapshot takes 150 ms of the test's
        // clock, so a loaded runner cannot make it use up the 500 ms budget before the screenshot starts.
        h.Fake.RespondAsync(DeviceMethods.CaptureSnapshot, (_, _) =>
        {
            h.Clock.Spend(TimeSpan.FromMilliseconds(150));
            return Task.FromResult<JsonNode?>(WithViewport(402, 874));
        });
        var screenshots = 0;
        var shot = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Fake.RespondAsync(DeviceMethods.CaptureScreenshot, (_, _) =>
        {
            Interlocked.Increment(ref screenshots);
            shot.TrySetResult();
            return Never();
        });
        var started = h.Clock.GetUtcNow();
        var observing = Assert.ThrowsAsync<EngineException>(() =>
            session.ObserveAsync(
                new ObserveOptions { Pixels = true },
                TimeSpan.FromMilliseconds(500),
                CancellationToken.None
            )
        );
        await shot.Task;
        await h.Clock.SpendUntil(observing, TimeSpan.FromMilliseconds(350));
        var failure = await observing;
        Assert.Equal("OPERATION_TIMEOUT", failure.Code);
        Assert.Equal(1, screenshots);
        // The test may spend several steps before the engine makes the timer that ends the wait, so only the lower bound is exact: the budget never ends early.
        Assert.True(h.Clock.GetUtcNow() - started >= TimeSpan.FromMilliseconds(500));
    }
}
