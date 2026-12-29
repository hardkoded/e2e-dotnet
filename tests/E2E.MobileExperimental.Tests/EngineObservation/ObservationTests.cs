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

/// <summary>Upstream's <c>describe('observation')</c> of <c>engine-observation.test.ts</c>.</summary>
public sealed class ObservationTests : HarnessTestBase
{
    [Fact]
    public async Task Projects_the_snapshot_under_one_stable_screen_root_with_a_viewport_and_a_fresh_id_generation_each_time()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        var first = await Observe(h);
        Assert.Equal(new ReportViewportSize { Width = 390, Height = 844 }, first.Viewport);
        Assert.Equal("app / General", first.Location);
        Assert.Equal("root", first.Root.Ref.Id);
        Assert.Equal("screen", first.Root.Role);
        Assert.Equal(new BoundingBox(0, 0, 390, 844), first.Root.Rect);
        var child = Assert.Single(first.Root.Children!);
        Assert.Equal("application", child.Role);
        var snapshotArgs = (SnapshotParams)h.Fake.LastArgs("snapshot")![0]!;
        Assert.False(snapshotArgs.InteractiveOnly);
        var about = EngineHelpers.Named(first.Root, "About");

        var second = await Observe(h);
        Assert.Equal(first.Root.Ref.Id, second.Root.Ref.Id);
        var aboutAgain = EngineHelpers.Named(second.Root, "About");
        Assert.NotEqual(about.Ref.Id, aboutAgain.Ref.Id);
        var stale = await Assert.ThrowsAsync<EngineException>(() => Perform(h, about.Ref, new LocatorAction.Tap()));
        Assert.Equal("NODE_STALE", stale.Code);
        Assert.True(stale.Retryable);

        var interactive = NewHarness(new HarnessOptions { Snapshot = SnapshotMode.Interactive });
        await interactive.OpenHandleAsync();
        await Observe(interactive);
        var interactiveArgs = (SnapshotParams)interactive.Fake.LastArgs("snapshot")![0]!;
        Assert.True(interactiveArgs.InteractiveOnly);
    }

    [Fact]
    public async Task Locates_a_screen_of_the_build_installed_from_app_appPath_on_app()
    {
        var h = NewHarness(new HarnessOptions { AppPath = "./build/App.app" }, pinned: false);
        h.Fake.Respond("installApp", () => new InstalledAppInfo { BundleId = "com.example.app", System = false });
        h.Fake.Respond("openApp", () => new ForegroundAppInfo { Name = "Example", BundleId = "com.example.app" });
        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                AppName = "Example",
                AppBundleId = "com.example.app",
            }
        );
        await h.StartAsync();
        await h.OpenAsync();
        await h.Surface.InstallApp(null, new InstallAppOptions(), Harness.Operation());
        await h.Handle.OpenApp!(null, Harness.Operation());
        Assert.Equal("app / General", (await Observe(h)).Location);
    }

    [Fact]
    public async Task Keeps_app_on_the_build_under_test_when_another_build_takes_over_its_display_name()
    {
        var h = NewHarness(new HarnessOptions { BundleId = "Example" });
        h.Fake.Respond("listApps", () => (IReadOnlyList<InstalledAppInfo>)
                [
                    new InstalledAppInfo
                    {
                        BundleId = "com.example.pr",
                        Name = "Example",
                        System = false,
                    },
                ]);
        await h.OpenHandleAsync();
        h.Fake.Respond("openApp", () => new ForegroundAppInfo { Name = "Example", BundleId = "com.example.pr" });
        await h.Handle.OpenApp!(null, Harness.Operation());
        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                AppName = "Other",
                AppBundleId = "Example",
            }
        );
        Assert.Equal("Example / General", (await Observe(h)).Location);

        h.Fake.Respond("openApp", () => new ForegroundAppInfo { Name = "Example", BundleId = "com.example.store" });
        await h.Handle.OpenApp!(new MobileAppOpenOptions { App = "com.example.store" }, Harness.Operation());

        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                AppName = "Example",
                AppBundleId = "com.example.store",
            }
        );
        Assert.Equal("com.example.store / General", (await Observe(h)).Location);
        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                AppName = "Example",
                AppBundleId = "com.example.pr",
            }
        );
        Assert.Equal("app / General", (await Observe(h)).Location);
    }

    [Fact]
    public async Task Flags_a_tree_the_driver_cut_as_truncated()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        Assert.False((await Observe(h)).Truncated);

        h.Fake.Respond("snapshot", () => ScreenHelpers.SettingsSnapshot with { Truncated = true });
        Assert.True((await Observe(h)).Truncated);
    }

    [Fact]
    public async Task Reports_the_viewport_the_driver_measured_follows_a_rotation_and_refuses_a_screen_with_no_size()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        Assert.Equal(new ReportViewportSize { Width = 390, Height = 844 }, (await Observe(h)).Viewport);

        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                Viewport = new CoreViewportSize(844, 390),
            }
        );
        Assert.Equal(new ReportViewportSize { Width = 844, Height = 390 }, (await Observe(h)).Viewport);

        h.Fake.Respond("snapshot", () => new ScreenFixture { Nodes = [], Viewport = new CoreViewportSize(0, 0) });
        var refused = await Assert.ThrowsAsync<EngineException>(() => Observe(h));
        Assert.Equal("ENGINE_FAILURE", refused.Code);
        Assert.Contains("reported no screen size", refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("screenshot", h.Fake.Methods());
    }

    [Fact]
    public async Task Reports_the_keyboard_state_the_capture_measured_and_nothing_when_it_measured_none()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        var frame = new CoreRect(0, 583, 390, 261);
        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                Keyboard = new KeyboardInfo.Visible(frame),
            }
        );
        Assert.Equal(true, (await Observe(h)).KeyboardVisible);

        h.Fake.Respond("snapshot", () => ScreenHelpers.SettingsSnapshot with { Keyboard = new KeyboardInfo.Absent() });
        Assert.Equal(false, (await Observe(h)).KeyboardVisible);

        h.Fake.Respond("snapshot", () => ScreenHelpers.SettingsSnapshot with { Keyboard = new KeyboardInfo.Unknown() });
        Assert.Null((await Observe(h)).KeyboardVisible);
    }

    [Fact]
    public async Task Fails_an_observation_as_INVALID_STATE_before_a_launch_and_once_the_app_is_gone()
    {
        Refusal Gone() => new(DriverErrorCode.AppNotOpen, "no app is open");
        var free = NewHarness(new HarnessOptions(), pinned: false);
        await free.OpenHandleAsync();
        var beforeLaunch = await Assert.ThrowsAsync<EngineException>(() => Observe(free));
        Assert.Equal("INVALID_STATE", beforeLaunch.Code);
        Assert.DoesNotContain("snapshot", free.Fake.Methods());

        await free.Surface.OpenApp("Settings", false, Harness.Operation());
        free.Fake.Respond("snapshot", () => throw Gone());
        var gone = await Assert.ThrowsAsync<EngineException>(() => Observe(free));
        Assert.Equal("INVALID_STATE", gone.Code);
    }

    [Fact]
    public async Task Captures_pixels_on_request_masks_every_secure_node_normalizes_status_bar_only_for_comparable_shots_and_degrades_to_tree_only_on_failure()
    {
        var h = NewHarness();
        Shoot(h, SolidPng(195, 422, 4));
        await h.OpenHandleAsync();
        var snapshot = await Observe(h, new ObserveOptions { Pixels = true });
        Assert.NotNull(snapshot.Pixels);
        Assert.Equal("image/png", snapshot.Pixels!.MediaType);
        Assert.NotEmpty(snapshot.Pixels.Data);
        Assert.Equal(1, snapshot.MaskedRegionCount);
        var decoded = PngHelpers.DecodePng(snapshot.Pixels.Data);
        Assert.Equal((195, 422), (decoded.Width, decoded.Height));
        Assert.Equal([0, 0, 0], PixelAt(decoded, 100, 290 / 2));
        Assert.Equal([255, 255, 255], PixelAt(decoded, 100, 240 / 2));

        await Observe(h, new ObserveOptions { Pixels = true, Comparable = true });
        var shots = h.Fake.Of("screenshot");
        Assert.Equal(2, shots.Count);
        Assert.False(((ScreenshotParams)shots[0][0]!).NormalizeStatusBar);
        Assert.True(((ScreenshotParams)shots[1][0]!).NormalizeStatusBar);

        h.Fake.Respond("snapshot", () => new ScreenFixture
            {
                Nodes =
                [
                    new Node("android.widget.FrameLayout") { Depth = 0, Rect = new CoreRect(0, 0, 390, 844) },
                    new Node("android.widget.EditText")
                    {
                        Depth = 1,
                        Label = "Password",
                        Value = "hunter2",
                        Secure = true,
                        Rect = new CoreRect(0, 270, 390, 44),
                    },
                ],
            });
        var android = await Observe(h, new ObserveOptions { Pixels = true });
        Assert.Equal(1, android.MaskedRegionCount);
        var password = EngineHelpers.Named(android.Root, "Password");
        Assert.Equal("textbox", password.Role);
        Assert.Equal("password", password.InputPurpose);
        Assert.Equal(true, password.States?.Secure);
        Assert.Null(password.Value);
        var androidPixels = PngHelpers.DecodePng(android.Pixels!.Data);
        Assert.Equal([0, 0, 0], PixelAt(androidPixels, 100, 290 / 2));
        Assert.Equal([255, 255, 255], PixelAt(androidPixels, 100, 240 / 2));

        h.Fake.Respond("snapshot", () => ScreenHelpers.SettingsSnapshot);
        h.Fake.Respond("screenshot", () => throw new Refusal(DriverErrorCode.EngineFailure, "screenshot failed"));
        var treeOnly = await Observe(h, new ObserveOptions { Pixels = true });
        Assert.Null(treeOnly.Pixels);
        Assert.Null(treeOnly.MaskedRegionCount);
        Assert.Single(treeOnly.Root.Children!);
    }

    [Fact]
    public async Task Fails_an_observation_whose_screenshot_was_cancelled_or_lost_its_handle_where_a_tree_alone_would_hide_that()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        using var controller = new CancellationTokenSource();
        h.Fake.Respond("screenshot", () =>
        {
            controller.Cancel();
            throw new Refusal(DriverErrorCode.EngineFailure, "screenshot failed");
        });
        var cancelled = await Assert.ThrowsAsync<EngineException>(() =>
            Observe(h, new ObserveOptions { Pixels = true }, Harness.Operation(controller.Token))
        );
        Assert.Equal("CANCELLED", cancelled.Code);
        h.Fake.Respond("screenshot", () => throw new Refusal(DriverErrorCode.AppNotOpen, "the app closed"));
        var invalid = await Assert.ThrowsAsync<EngineException>(() => Observe(h, new ObserveOptions { Pixels = true }));
        Assert.Equal("INVALID_STATE", invalid.Code);
    }

    [Fact]
    public async Task Withholds_the_pixels_of_a_screen_with_a_secure_field_when_the_image_cannot_be_read_or_decoded_or_when_a_secure_field_has_no_bounds()
    {
        var h = NewHarness();
        var headerOnly = PngHelpers.EncodePng(new DecodedPng(195, 422, 4, new byte[195 * 422 * 4]))[..33];
        await h.OpenHandleAsync();
        foreach (var bytes in new[] { new byte[] { 1, 2, 3 }, headerOnly })
        {
            Shoot(h, bytes);
            var observation = await Observe(h, new ObserveOptions { Pixels = true });
            Assert.Null(observation.Pixels);
            Assert.Null(observation.MaskedRegionCount);
            Assert.Single(observation.Root.Children!);
            var shotError = await Assert.ThrowsAsync<EngineException>(() => Screenshot(h));
            Assert.Equal("ENGINE_FAILURE", shotError.Code);
        }

        h.Fake.Respond("screenshot", () => throw new Exception("screenshot failed"));
        h.Fake.Respond("snapshot", () => new ScreenFixture
            {
                Nodes =
                [
                    new Node("application")
                    {
                        Depth = 0,
                        Label = "Bank",
                        Rect = new CoreRect(0, 0, 390, 844),
                    },
                    new Node("SecureTextField")
                    {
                        Depth = 1,
                        Label = "PIN",
                        Secure = true,
                        Rect = Nowhere,
                    },
                ],
            });
        var screenshots = h.Fake.Of("screenshot").Count;
        var unbounded = await Observe(h, new ObserveOptions { Pixels = true });
        Assert.Null(unbounded.Pixels);
        Assert.Equal(0, unbounded.MaskedRegionCount);
        var policy = await Assert.ThrowsAsync<ConfigurationException>(() => Screenshot(h));
        Assert.Equal("POLICY_DENIED", policy.Code);
        Assert.Equal(screenshots, h.Fake.Of("screenshot").Count);
    }

    [Fact]
    public async Task Withholds_the_pixels_of_a_cut_tree_which_may_leave_out_a_secure_field_and_keeps_those_of_a_small_complete_one()
    {
        var h = NewHarness();
        Shoot(h, SolidPng(195, 422, 4));
        await h.OpenHandleAsync();
        Node[] nodes = [new Node("Application") { Depth = 0, Label = "Bank" }];

        h.Fake.Respond("snapshot", () => new ScreenFixture { Nodes = nodes, Truncated = true });
        var cut = await Observe(h, new ObserveOptions { Pixels = true });
        Assert.True(cut.Truncated);
        Assert.Equal(0, cut.MaskedRegionCount);
        Assert.Null(cut.Pixels);
        var policy = await Assert.ThrowsAsync<ConfigurationException>(() => Screenshot(h));
        Assert.Equal("POLICY_DENIED", policy.Code);
        Assert.Empty(h.Fake.Of("screenshot"));

        h.Fake.Respond("snapshot", () => new ScreenFixture { Nodes = nodes, Truncated = false });
        Assert.NotNull((await Observe(h, new ObserveOptions { Pixels = true })).Pixels);
        Assert.NotNull(await Screenshot(h));
    }

    [Fact]
    public async Task Masks_a_secure_field_that_moves_during_a_capture_where_a_second_one_finds_it_and_withholds_the_image_while_it_keeps_moving()
    {
        var h = NewHarness();
        Shoot(h, SolidPng(195, 422, 4));
        await h.OpenHandleAsync();
        var tops = new List<int>();
        int Shift()
        {
            var first = tops[0];
            tops.RemoveAt(0);
            return first;
        }

        void ShowAt(params int[] next)
        {
            tops.Clear();
            tops.AddRange(next);
            h.Fake.Respond("snapshot", () =>
            {
                var y = tops.Count > 1 ? Shift() : tops[0];
                return new ScreenFixture
                {
                    Nodes =
                    [
                        new Node("Application")
                        {
                            Depth = 0,
                            Label = "Bank",
                            Rect = new CoreRect(0, 0, 390, 844),
                        },
                        new Node("SecureTextField")
                        {
                            Depth = 1,
                            Label = "PIN",
                            Secure = true,
                            Rect = new CoreRect(0, y, 390, 40),
                        },
                    ],
                };
            });
        }

        static void AssertColors(byte[] data, int expectedTop, int expectedBottom)
        {
            var image = PngHelpers.DecodePng(data);
            Assert.Equal([expectedTop, expectedTop, expectedTop], PixelAt(image, 100, 120 / 2));
            Assert.Equal([expectedBottom, expectedBottom, expectedBottom], PixelAt(image, 100, 620 / 2));
        }

        ShowAt(100, 600);
        var moved = await Observe(h, new ObserveOptions { Pixels = true });
        Assert.Equal(1, moved.MaskedRegionCount);
        Assert.Equal(600d, EngineHelpers.Named(moved.Root, "PIN").Rect!.Y);
        AssertColors(moved.Pixels!.Data, 255, 0);
        ShowAt(100, 600);
        var written = await Screenshot(h);
        AssertColors(await BytesOf(written), 255, 0);

        ShowAt(100, 300, 600);
        var moving = await Observe(h, new ObserveOptions { Pixels = true });
        Assert.Null(moving.Pixels);
        var before = h.Fake.Of("screenshot").Count;
        ShowAt(100, 300, 600);
        var movedError = await Assert.ThrowsAsync<EngineException>(() => Screenshot(h));
        Assert.Equal("ENGINE_FAILURE", movedError.Code);
        Assert.Contains("moved", movedError.Message, StringComparison.Ordinal);
        Assert.Equal(before + 2, h.Fake.Of("screenshot").Count);
    }

    [Fact]
    public async Task Masks_both_places_of_a_secure_field_that_moved_by_less_than_a_dp_around_the_image()
    {
        var h = NewHarness(new HarnessOptions { Platform = Platform.Android });
        Shoot(
            h,
            PngHelpers.EncodePng(new DecodedPng(1170, 2532, 3, [.. Enumerable.Repeat((byte)255, 1170 * 2532 * 3)]))
        );
        await h.OpenHandleAsync();
        var left = 10.0;
        h.Fake.Respond("snapshot", () =>
        {
            var rect = new CoreRect(left, 100, 100, 40);
            left = 10 + (2.0 / 3.0);
            return new ScreenFixture
            {
                Scale = 3,
                Nodes =
                [
                    new Node("android.widget.FrameLayout") { Depth = 0, Rect = new CoreRect(0, 0, 390, 844) },
                    new Node("android.widget.EditText")
                    {
                        Depth = 1,
                        Label = "PIN",
                        Secure = true,
                        Rect = rect,
                    },
                ],
            };
        });
        var seen = await Observe(h, new ObserveOptions { Pixels = true });
        Assert.Equal(1, seen.MaskedRegionCount);
        var image = PngHelpers.DecodePng(seen.Pixels!.Data);
        Assert.Equal(
            new[] { 255, 0, 0, 255 },
            new[] { 29, 30, 331, 332 }.Select(x => PixelAt(image, x, 360)[0]).ToArray()
        );
    }

    [Fact]
    public async Task Masks_a_secure_field_that_appears_only_while_the_image_is_taken_and_withholds_one_that_keeps_coming_and_going()
    {
        var h = NewHarness();
        Shoot(h, SolidPng(195, 422, 4));
        await h.OpenHandleAsync();
        var queue = new List<bool>();
        bool Shift()
        {
            var first = queue[0];
            queue.RemoveAt(0);
            return first;
        }

        void ShowSecure(params bool[] next)
        {
            queue.Clear();
            queue.AddRange(next);
            h.Fake.Respond("snapshot", () =>
            {
                var shown = queue.Count > 1 ? Shift() : queue[0];
                var app = new Node("Application")
                {
                    Depth = 0,
                    Label = "Bank",
                    Rect = new CoreRect(0, 0, 390, 844),
                };
                var pin = new Node("SecureTextField")
                {
                    Depth = 1,
                    Label = "PIN",
                    Secure = true,
                    Rect = new CoreRect(0, 600, 390, 40),
                };
                return new ScreenFixture { Nodes = shown ? [app, pin] : [app] };
            });
        }

        ShowSecure(false, true);
        var seen = await Observe(h, new ObserveOptions { Pixels = true });
        Assert.Equal(1, seen.MaskedRegionCount);
        Assert.Equal([0, 0, 0], PixelAt(PngHelpers.DecodePng(seen.Pixels!.Data), 100, 310));
        ShowSecure(false, true);
        var written = await Screenshot(h);
        var writtenBytes = await BytesOf(written);
        Assert.Equal(new[] { 0, 0, 0 }, PixelAt(PngHelpers.DecodePng(writtenBytes), 100, 310));

        ShowSecure(false, true, false);
        Assert.Null((await Observe(h, new ObserveOptions { Pixels = true })).Pixels);
        ShowSecure(false, true, false);
        var withheld = await Assert.ThrowsAsync<EngineException>(() => Screenshot(h));
        Assert.Equal("ENGINE_FAILURE", withheld.Code);
        Assert.Contains("withheld", withheld.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Masks_a_secure_field_on_a_screenshot_that_came_back_turned_90_degrees_from_the_screen()
    {
        var h = NewHarness();
        Shoot(h, SolidPng(130, 282, 3, 200));
        h.Fake.Respond("snapshot", () => new ScreenFixture
            {
                Viewport = new CoreViewportSize(844, 390),
                Nodes =
                [
                    new Node("application")
                    {
                        Depth = 0,
                        Label = "Bank",
                        Rect = new CoreRect(0, 0, 844, 390),
                    },
                    new Node("SecureTextField")
                    {
                        Depth = 1,
                        Label = "Password",
                        Secure = true,
                        Rect = new CoreRect(100, 210, 300, 45),
                    },
                ],
            });
        await h.OpenHandleAsync();
        var capture = await Observe(h, new ObserveOptions { Pixels = true });
        Assert.Equal(1, capture.MaskedRegionCount);
        var shots = new List<byte[]> { capture.Pixels!.Data, await BytesOf(await Screenshot(h)) };
        foreach (var shot in shots)
        {
            var image = PngHelpers.DecodePng(shot);
            Assert.Equal([0, 0, 0], PixelAt(image, 50, 80));
            Assert.Equal([0, 0, 0], PixelAt(image, 75, 200));
            Assert.Equal([200, 200, 200], PixelAt(image, 50, 200));
            Assert.Equal([200, 200, 200], PixelAt(image, 75, 80));
            Assert.Equal([200, 200, 200], PixelAt(image, 20, 77));
        }
    }

    [Theory]
    [InlineData("tap", "tap")]
    [InlineData("screen swipe", "swipe")]
    [InlineData("keyboard dismissal", "dismissKeyboard")]
    [InlineData("open link", "openApp")]
    public async Task Ends_the_input_hung_on_the_driver_at_its_budget_as_possibly_committed(string entry, string method)
    {
        var clock = new TestClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        await h.OpenHandleAsync();
        clock.ManualTimers = true;
        try
        {
            h.Fake.RespondAsync(method, () => new TaskCompletionSource<object?>().Task);
            var op = Harness.TestCall(timeoutMs: 2_000);
            Func<Task> call = entry switch
            {
                "tap" => async () =>
                {
                    var about = await EngineHelpers.Observed(h, "About");
                    await Perform(h, about.Ref, new LocatorAction.Tap(), op);
                },
                "screen swipe" => async () =>
                {
                    var snapshot = await h.Handle.Observe!(new ObserveOptions(), Harness.Operation());
                    await Perform(
                        h,
                        snapshot.Root.Ref,
                        new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
                        op
                    );
                },
                "keyboard dismissal" => () => h.Handle.Keyboard!.Dismiss!(op),
                "open link" => () => h.Handle.Navigate!(new EngineNavigateOptions("https://example.com/orders/42"), op),
                _ => throw new InvalidOperationException(entry),
            };
            var hung = call();
            var outcome = Assert.ThrowsAsync<EngineException>(() => hung);
            await DriveUntil(outcome, clock, maxMs: 6_000);
            var error = await outcome;
            Assert.Equal("ACTION_MAY_HAVE_COMMITTED", error.Code);
        }
        finally
        {
            clock.ManualTimers = false;
        }
    }

    [Fact]
    public async Task Sends_nothing_once_a_settling_target_spent_the_budget_and_no_keystroke_once_a_focus_tap_used_it_up()
    {
        static void AssertCauseCode(Exception error, string code)
        {
            for (Exception? inner = error.InnerException; inner is not null; inner = inner.InnerException)
            {
                if (inner is E2EException classified)
                {
                    Assert.Equal(code, classified.Code);
                    return;
                }
            }

            Assert.Fail("the error had no classified cause");
        }

        var clock = new TestClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        await h.OpenHandleAsync();
        var about = await EngineHelpers.Observed(h, "About");
        clock.ManualTimers = true;
        try
        {
            var firstTap = Perform(h, about.Ref, new LocatorAction.Tap(), Harness.TestCall());
            await DriveUntil(firstTap, clock, maxMs: 5_000);
            await firstTap;
            h.Fake.Respond("snapshot", () =>
                ScreenHelpers.SettingsSnapshot with
                {
                    Nodes =
                    [
                        .. ScreenHelpers.SettingsNodes.Select(node =>
                            node is { Label: "About", Role: "Cell" }
                                ? node with
                                {
                                    Rect = new CoreRect(0, 400, 390, 44),
                                }
                                : node
                        ),
                    ],
                }
            );
            var moved = await EngineHelpers.Observed(h, "About");
            h.Fake.RespondAsync("snapshot", async () =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(3_000), clock, CancellationToken.None);
                return ScreenHelpers.SettingsSnapshot;
            });
            int Presses() => h.Fake.Of("tap").Count;
            var before = Presses();
            var timedOut = Perform(h, moved.Ref, new LocatorAction.Tap(), Harness.TestCall(timeoutMs: 2_000));
            var timeoutCheck = Assert.ThrowsAsync<EngineException>(() => timedOut);
            await DriveUntil(timeoutCheck, clock, maxMs: 5_000);
            var timeoutError = await timeoutCheck;
            Assert.Equal("OPERATION_TIMEOUT", timeoutError.Code);
            Assert.Equal(before, Presses());

            h.Fake.Respond("snapshot", () => ScreenHelpers.SettingsSnapshot);
            var field = await EngineHelpers.Observed(h, "Search");
            h.Fake.RespondAsync("tap", async () =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(200), clock, CancellationToken.None);
                return null;
            });
            var pressTask = Perform(h, field.Ref, new LocatorAction.Press("a"), Harness.Operation(timeoutMs: 100));
            var pressCheck = Assert.ThrowsAsync<EngineException>(() => pressTask);
            await DriveUntil(pressCheck, clock, maxMs: 2_000);
            var pressError = await pressCheck;
            Assert.Equal("ACTION_MAY_HAVE_COMMITTED", pressError.Code);
            AssertCauseCode(pressError, "OPERATION_TIMEOUT");
            Assert.DoesNotContain("typeText", h.Fake.Methods());

            var again = await EngineHelpers.Observed(h, "Search");
            Refusal Late() => new(DriverErrorCode.Timeout, "the device did not answer in time");
            h.Fake.Respond("tap", () =>
            {
                h.Fake.Respond("snapshot", () => throw Late());
                h.Fake.Respond("typeText", () => throw Late());
                return null;
            });
            var lateTask = Perform(h, again.Ref, new LocatorAction.Press("a"), Harness.Operation());
            var lateCheck = Assert.ThrowsAsync<EngineException>(() => lateTask);
            await DriveUntil(lateCheck, clock, maxMs: 5_000);
            var lateError = await lateCheck;
            Assert.Equal("ACTION_MAY_HAVE_COMMITTED", lateError.Code);
            AssertCauseCode(lateError, "OPERATION_TIMEOUT");
        }
        finally
        {
            clock.ManualTimers = false;
        }
    }

    [Fact]
    public async Task Refuses_a_long_press_that_holds_longer_than_its_timeout_leaves_before_sending_it()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        var about = await EngineHelpers.Observed(h, "About");
        var op = Harness.TestCall(timeoutMs: 2_000);
        var duration = TimeSpan.FromMilliseconds(3_000);
        var nodeError = await Assert.ThrowsAsync<EngineException>(() =>
            Perform(h, about.Ref, new LocatorAction.LongPress(duration), op)
        );
        Assert.Equal("NOT_ACTIONABLE", nodeError.Code);
        var pointError = await Assert.ThrowsAsync<EngineException>(() =>
            PerformAt(h, new EnginePoint(10, 10), new PointerAction.LongPress(duration), op)
        );
        Assert.Equal("NOT_ACTIONABLE", pointError.Code);
        Assert.DoesNotContain("longPress", h.Fake.Methods());
    }

    [Fact]
    public async Task Keeps_a_timed_out_input_in_flight_the_next_attempt_waits_for_the_device_command_to_settle()
    {
        var clock = new TestClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        await h.OpenHandleAsync();
        var about = await EngineHelpers.Observed(h, "About");
        clock.ManualTimers = true;
        try
        {
            var settled = false;
            h.Fake.RespondAsync("tap", async () =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(5_000), clock, CancellationToken.None);
                settled = true;
                return null;
            });
            var hung = Perform(h, about.Ref, new LocatorAction.Tap(), Harness.Operation(timeoutMs: 2_000));
            var outcome = Assert.ThrowsAsync<EngineException>(() => hung);
            await DriveUntil(outcome, clock, maxMs: 3_000);
            var error = await outcome;
            Assert.Equal("ACTION_MAY_HAVE_COMMITTED", error.Code);
            Assert.False(settled);
            await h.Handle.Dispose!(Harness.Cleanup());
            var reopened = h.OpenAsync();
            await DriveUntil(reopened, clock, maxMs: 10_000);
            await reopened;
            Assert.True(settled);
        }
        finally
        {
            clock.ManualTimers = false;
        }
    }

    [Fact]
    public async Task Bounds_snapshot_and_screenshot_reads_by_the_operation_budget_while_allowing_slow_reads_that_fit()
    {
        var clock = new TestClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        await h.OpenHandleAsync();
        clock.ManualTimers = true;
        try
        {
            var about = TextQuery("About");
            h.Fake.RespondAsync("snapshot", async () =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(5_000), clock, CancellationToken.None);
                return ScreenHelpers.SettingsSnapshot;
            });
            var timedOut = h.Handle.Locate!(about, Harness.Operation(timeoutMs: 1_000));
            var timedOutCheck = Assert.ThrowsAsync<EngineException>(() => timedOut);
            await DriveUntil(timedOutCheck, clock, maxMs: 2_000);
            var timeoutError = await timedOutCheck;
            Assert.Equal("OPERATION_TIMEOUT", timeoutError.Code);

            h.Fake.RespondAsync("snapshot", async () =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(3_000), clock, CancellationToken.None);
                return ScreenHelpers.SettingsSnapshot;
            });
            var fits = h.Handle.Locate!(about, Harness.Operation(timeoutMs: 3_500));
            await DriveUntil(fits, clock, maxMs: 4_000);
            Assert.Single(await fits);

            h.Fake.Respond("snapshot", () => ScreenHelpers.SettingsSnapshot);
            h.Fake.RespondAsync("screenshot", async () =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(5_000), clock, CancellationToken.None);
                return new ScreenshotResult([], 0, 0, 3, ImageFormat.Png);
            });
            var shot = Screenshot(h, Harness.Operation(timeoutMs: 1_000));
            var shotCheck = Assert.ThrowsAsync<EngineException>(() => shot);
            await DriveUntil(shotCheck, clock, maxMs: 2_000);
            var shotError = await shotCheck;
            Assert.Equal("OPERATION_TIMEOUT", shotError.Code);
        }
        finally
        {
            clock.ManualTimers = false;
        }
    }

    [Fact]
    public async Task Shares_one_budget_across_observe_steps_so_screenshot_cannot_take_a_fresh_budget()
    {
        var clock = new TestClock();
        var h = NewHarness(new HarnessOptions { Time = clock });
        await h.OpenHandleAsync();
        clock.ManualTimers = true;
        try
        {
            var started = new Deferred();
            h.Fake.RespondAsync("snapshot", async () =>
            {
                var delay = Task.Delay(TimeSpan.FromMilliseconds(1_500), clock, CancellationToken.None);
                started.Resolve();
                await delay;
                return ScreenHelpers.SettingsSnapshot with { Viewport = new CoreViewportSize(390, 844) };
            });
            var screenshots = 0;
            var never = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
            h.Fake.RespondAsync("screenshot", () =>
            {
                screenshots += 1;
                return never.Task;
            });
            var before = clock.GetUtcNow();
            var obs = h.Handle.Observe!(new ObserveOptions { Pixels = true }, Harness.Operation(timeoutMs: 2_000));
            var assertion = Assert.ThrowsAsync<EngineException>(() => obs);
            await started.Promise;
            var timers = clock.TimerCreateCount;
            clock.Advance(1_500);
            await WaitFor(() => screenshots == 1, "screenshot was not requested");
            await WaitFor(
                () => clock.TimerCreateCount > timers && clock.PendingCount > 0,
                "screenshot timeout was not registered"
            );
            clock.Advance(500);
            var error = await assertion;
            Assert.Equal("OPERATION_TIMEOUT", error.Code);
            Assert.Equal(1, screenshots);
            Assert.Equal(TimeSpan.FromMilliseconds(2_000), clock.GetUtcNow() - before);
        }
        finally
        {
            clock.ManualTimers = false;
        }
    }

    [Fact]
    public async Task Cancels_a_snapshot_when_the_operation_aborts()
    {
        var h = NewHarness();
        await h.OpenHandleAsync();
        h.Fake.RespondAsync("snapshot", () => new TaskCompletionSource<object?>().Task);
        using var controller = new CancellationTokenSource();
        var pending = h.Handle.Observe!(new ObserveOptions(), Harness.Operation(controller.Token));
        controller.Cancel();
        var error = await Assert.ThrowsAsync<EngineException>(() => pending);
        Assert.Equal("CANCELLED", error.Code);
    }
}
