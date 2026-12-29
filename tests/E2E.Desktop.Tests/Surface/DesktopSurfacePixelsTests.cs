// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Desktop;
using E2E.Engine;
using E2E.Internal;

namespace E2E.Desktop.Tests.Surface;

/// <summary>Ported from <c>describe('DesktopSurface: pixels')</c> in upstream's <c>packages/desktop/tests/unit/surface.test.ts</c>.</summary>
public sealed class DesktopSurfacePixelsTests : SurfaceTestBase
{
    private static readonly ObserveOptions WithPixels = new() { Pixels = true };

    private static Answer Form() => Renamed("macos/sign-in-form", "w-8321", "w-mine");

    private static Answer Plain() => Replaced(Form(), "\"secure\"", "\"required\"");

    private static Answer CaptureOf(Answer answer)
    {
        var (width, height) = TreeSize(answer);
        return Capture(width, height);
    }

    private static object Box(int x, int y, int width, int height) =>
        new
        {
            x,
            y,
            width,
            height,
        };

    [Fact]
    public async Task Captures_a_window_read_whole_though_the_read_of_the_status_items_beside_it_was_cut_short()
    {
        var shot = Plain();
        var items = new JsonObject
        {
            ["snapshot_id"] = "s",
            ["complete"] = false,
            ["tree"] = new JsonObject
            {
                ["role"] = "application",
                ["children"] = new JsonArray(new JsonObject { ["role"] = "menubar" }),
            },
        };
        var (surface, _, _) = await Launched(
            new Scenario
            {
                ["snapshot"] = [shot],
                ["screenshot"] = [CaptureOf(shot)],
                ["statusItems"] = [Ok(items)],
            }
        );
        Open(surface);
        Assert.NotEqual(0, (await surface.ScreenshotAsync(Operation())).Size);
    }

    [Fact]
    public async Task Captures_the_window_as_PNG_bytes_with_every_secure_field_painted_over()
    {
        var shot = Form();
        var (surface, fake, _) = await Launched(
            new Scenario { ["snapshot"] = [shot], ["screenshot"] = [CaptureOf(shot)] }
        );
        Open(surface);
        Assert.NotEqual(0, (await surface.ScreenshotAsync(Operation())).Size);
        // The unmasked capture goes to the worker's private directory, and is removed.
        var file = Last<ScreenshotRequest>(fake, "screenshot")!;
        Assert.Equal("w-mine", file.WindowId);
        Assert.StartsWith(surface.Home!, file.Path, StringComparison.Ordinal);
        Assert.False(File.Exists(file.Path));
        var observed = await surface.ObserveAsync(Operation(), WithPixels);
        var image = ImageOps.DecodePng(observed.Pixels!.Png);
        Assert.Equal((420, 352, 1d), (image.Width, image.Height, observed.Pixels.Scale));
        Assert.Equal(1, observed.Pixels.MaskedRegionCount);
    }

    [Fact]
    public async Task Withholds_a_screenshot_when_the_snapshot_did_not_read_the_whole_window()
    {
        var partial = Merged(Form(), new { complete = false });
        var (surface, _, _) = await Launched(new Scenario { ["snapshot"] = [partial] });
        Open(surface);
        await Rejects(surface.ScreenshotAsync(Operation()), "POLICY_DENIED", "did not read the whole window");
        var observed = await surface.ObserveAsync(Operation(), WithPixels);
        Assert.Null(observed.Pixels);
        // Withheld pixels still report the regions masked, none, so the harness reads unproven masking, not a missing screenshot.
        Assert.Equal(0, observed.MaskedRegionCount);
    }

    [Fact]
    public async Task Captures_a_window_whose_long_list_left_out_items_out_of_view_which_draw_nothing_and_reads_none_of_them_for_the_mask()
    {
        var shot = Form();
        var elided = WithTree(shot, tree => tree["elided"] = 1_000);
        var (surface, fake, _) = await Launched(
            new Scenario { ["snapshot"] = [elided], ["screenshot"] = [CaptureOf(shot)] },
            new LaunchOptions
            {
                Observe = false,
                Options = new DesktopOptions { Snapshot = DesktopSnapshotMode.Interactive },
            }
        );
        var observed = await surface.ObserveAsync(Operation(), WithPixels);
        Assert.NotNull(observed.Pixels);
        Assert.Equal(1, observed.Pixels!.MaskedRegionCount);
        Assert.All(fake.Of("snapshot"), call => Assert.False(((SnapshotRequest)call.Args[0]!).OffscreenItems));
    }

    [Fact]
    public async Task Tries_a_window_with_no_secure_field_again_when_its_read_ran_out_of_time_and_refuses_one_deeper_than_maxDepth()
    {
        var window = Plain();
        var outOfTime = Merged(window, new { complete = false });
        var timed = await Launched(
            new Scenario { ["screenshot"] = [CaptureOf(window)], ["snapshot"] = [window, outOfTime, window] },
            new LaunchOptions { Observe = false }
        );
        var first = await timed.Surface.ObserveAsync(Operation(), WithPixels);
        Assert.Null(first.Pixels);
        Assert.Null(first.MaskedRegionCount);
        var second = await timed.Surface.ObserveAsync(Operation(), WithPixels);
        Assert.NotNull(second.Pixels);
        Assert.Equal(0, second.Pixels.MaskedRegionCount);
        var deep = WithTree(window, tree => tree["children_count"] = 999);
        var (surface, _, _) = await Launched(
            new Scenario { ["screenshot"] = [CaptureOf(window)], ["snapshot"] = [window, deep] },
            new LaunchOptions { Observe = false }
        );
        Open(surface);
        await Rejects(
            surface.ScreenshotAsync(Operation()),
            "POLICY_DENIED",
            @"deeper than desktop\(\{ maxDepth \}\) reads \(24 levels\)"
        );
        Assert.Equal(0, (await surface.ObserveAsync(Operation(), WithPixels)).MaskedRegionCount);
    }

    [Fact]
    public async Task Reports_a_capture_that_failed_as_no_screenshot_not_as_masking_it_could_not_prove()
    {
        var denied = Failure(
            "PERM_DENIED",
            "not_delivered",
            "screencapture could not capture the window; it needs Screen Recording permission"
        );
        var (surface, _, _) = await Launched(new Scenario { ["snapshot"] = [Form()], ["screenshot"] = [denied] });
        Open(surface);
        await Rejects(surface.ScreenshotAsync(Operation()), message: "Screen Recording permission");
        var observed = await surface.ObserveAsync(Operation(), WithPixels);
        Assert.Null(observed.Pixels);
        Assert.Null(observed.MaskedRegionCount);
    }

    [Fact]
    public async Task Fails_an_observation_cancelled_while_its_pixels_are_captured_rather_than_return_it_without_them()
    {
        var (surface, fake, _) = await Launched(
            new Scenario
            {
                ["snapshot"] = [Form()],
                ["screenshot"] = [Answer.Of(new { scale_factor = 1 }) with { SleepMs = 5_000 }],
            }
        );
        using var controller = new CancellationTokenSource();
        var observed = Rejects(surface.ObserveAsync(Operation(signal: controller.Token), WithPixels), "CANCELLED");
        while (fake.Of("screenshot").Count == 0)
        {
            await Task.Delay(10);
        }

        await controller.CancelAsync();
        await observed;
    }

    [Fact]
    public async Task Keeps_no_screenshot_and_returns_no_pixels_for_a_step_cancelled_while_its_capture_is_masked()
    {
        var shot = Form();
        foreach (var take in new[] { "screenshot", "observe" })
        {
            using var controller = new CancellationTokenSource();
            // The read after the capture answers, then the step is cancelled: the masking and encoding that follow find it so.
            var cancelAfterRead = Scripted.From(
                (fake, _) =>
                {
                    if (fake.Of("screenshot").Count > 0)
                    {
                        controller.Cancel();
                    }

                    return shot;
                }
            );
            var (surface, fake, _) = await Launched(
                new Scenario { ["snapshot"] = [shot, cancelAfterRead], ["screenshot"] = [CaptureOf(shot)] },
                new LaunchOptions { Observe = false }
            );
            Open(surface);
            Task taken =
                take == "screenshot"
                    ? surface.ScreenshotAsync(Operation(signal: controller.Token))
                    : surface.ObserveAsync(Operation(signal: controller.Token), WithPixels);
            await Rejects(taken, "CANCELLED");
            Assert.Single(fake.Of("screenshot"));
        }
    }

    [Fact]
    public async Task Refuses_a_screenshot_as_a_policy_when_a_password_field_has_no_bounds_to_mask()
    {
        // The AppKit form's password field was captured with no bounds.
        var (surface, _, _) = await Launched();
        Open(surface);
        await Rejects(surface.ScreenshotAsync(Operation()), "POLICY_DENIED");
        var observed = await surface.ObserveAsync(Operation(), WithPixels);
        Assert.Null(observed.Pixels);
        Assert.Equal(0, observed.MaskedRegionCount);
    }

    [Fact]
    public async Task Withholds_a_screenshot_when_a_secure_field_moved_while_it_was_captured_and_keeps_one_that_did_not()
    {
        var shot = Form();
        var moved = Replaced(shot, "\"y\":675", "\"y\":700", all: false);
        var steady = await Launched(new Scenario { ["screenshot"] = [CaptureOf(shot)], ["snapshot"] = [shot] });
        Open(steady.Surface);
        Assert.NotEqual(0, (await steady.Surface.ScreenshotAsync(Operation())).Size);
        var (surface, _, _) = await Launched(
            new Scenario { ["screenshot"] = [CaptureOf(shot)], ["snapshot"] = [shot, shot, shot, moved] }
        );
        Open(surface);
        await Rejects(surface.ScreenshotAsync(Operation()), "POLICY_DENIED", "window changed while it was captured");
    }

    [Fact]
    public async Task Withholds_a_capture_as_a_policy_when_the_read_after_it_fails_and_a_secure_field_is_on_screen()
    {
        var shot = Form();
        var (surface, _, _) = await Launched(
            new Scenario
            {
                ["screenshot"] = [CaptureOf(shot)],
                ["snapshot"] = [shot, shot, Failure("WINDOW_NOT_FOUND", "not_delivered")],
            },
            new LaunchOptions { Observe = false }
        );
        var observed = await surface.ObserveAsync(Operation(), WithPixels);
        Assert.Null(observed.Pixels);
        Assert.Equal(0, observed.MaskedRegionCount);
    }

    [Fact]
    public async Task Withholds_a_capture_of_the_wrong_size_as_a_policy_when_a_secure_field_is_on_screen()
    {
        var shot = Form();
        var (width, height) = TreeSize(shot);
        var (surface, _, _) = await Launched(
            new Scenario { ["screenshot"] = [Capture(width + 10, height)], ["snapshot"] = [shot] }
        );
        Open(surface);
        await Rejects(surface.ScreenshotAsync(Operation()), "POLICY_DENIED", "does not match the window");
        var observed = await surface.ObserveAsync(Operation(), WithPixels);
        Assert.Null(observed.Pixels);
        Assert.Equal(0, observed.MaskedRegionCount);
    }

    [Fact]
    public async Task Reports_a_window_whose_root_answered_with_an_error_as_read_only_in_part_never_as_running_out_of_time()
    {
        var window = Plain();
        var unread = Merged(window, new { complete = false, root_unread = true });
        var (surface, _, _) = await Launched(
            new Scenario { ["snapshot"] = [window, unread, unread] },
            new LaunchOptions { Observe = false }
        );
        var swipe = await Rejects(
            surface.PerformAsync(
                "root",
                new LocatorAction.Swipe(ScrollDirection.Down, 0.5, TimeSpan.FromMilliseconds(400)),
                Operation()
            ),
            "NODE_STALE",
            "what in it scrolls up and down"
        );
        Assert.True(Assert.IsType<EngineException>(swipe).Retryable);
        Assert.Equal(
            "the window was read only in part, so what in it scrolls up and down cannot be told",
            swipe.Message
        );
        Open(surface);
        var shot = await Rejects(
            surface.ScreenshotAsync(Operation()),
            "ENGINE_FAILURE",
            "it cannot be shown to hold no secure field"
        );
        Assert.Equal("the window was read only in part, so it cannot be shown to hold no secure field", shot.Message);
    }

    [Fact]
    public async Task Reports_a_window_with_no_secure_field_that_changed_size_during_the_capture_as_no_screenshot_so_the_next_capture_may_work()
    {
        var window = Plain();
        var grown = Replaced(window, "\"height\":352", "\"height\":360", all: false);
        var shot = await Launched(
            new Scenario { ["screenshot"] = [CaptureOf(window)], ["snapshot"] = [window, window, window, grown] }
        );
        Open(shot.Surface);
        await Rejects(
            shot.Surface.ScreenshotAsync(Operation()),
            "ENGINE_FAILURE",
            "changed size while it was captured"
        );
        var (surface, _, _) = await Launched(
            new Scenario { ["screenshot"] = [CaptureOf(window)], ["snapshot"] = [window, window, window, grown] }
        );
        var observed = await surface.ObserveAsync(Operation(), WithPixels);
        Assert.Null(observed.Pixels);
        Assert.Null(observed.MaskedRegionCount);
    }

    [Fact]
    public async Task Takes_no_screenshot_with_interactive_snapshots_when_the_window_changed_size_between_the_read_and_the_whole_read()
    {
        static Answer Tree(int width) =>
            Screen(
                "w-mine",
                new
                {
                    name = "Form",
                    bounds = Box(0, 0, width, 100),
                    children = new object[]
                    {
                        new
                        {
                            role = "button",
                            name = "Save",
                            ref_id = "@s:e1",
                            bounds = Box(width - 50, 10, 40, 20),
                        },
                    },
                }
            );
        var (surface, _, _) = await Launched(
            new Scenario { ["snapshot"] = [Tree(100), Tree(100), Tree(200)], ["screenshot"] = [Capture(200, 100)] },
            new LaunchOptions
            {
                Observe = false,
                Options = new DesktopOptions { Snapshot = DesktopSnapshotMode.Interactive },
            }
        );
        var observed = await surface.ObserveAsync(Operation(), WithPixels);
        Assert.Equal(100, observed.Viewport!.Width);
        Assert.Null(observed.Pixels);
        Assert.Null(observed.MaskedRegionCount);
    }

    [Fact]
    public async Task Reads_the_whole_window_for_a_screenshot_even_with_interactive_snapshots()
    {
        var (surface, fake, _) = await Launched(
            new Scenario { ["snapshot"] = [Form()] },
            new LaunchOptions { Options = new DesktopOptions { Snapshot = DesktopSnapshotMode.Interactive } }
        );
        Open(surface);
        try
        {
            await surface.ScreenshotAsync(Operation());
        }
        catch (Exception)
        {
            // As upstream's `.catch(() => undefined)`: the screenshot may be refused; the reads are what this test is about.
        }

        var reads = fake.Of("snapshot").Select(call => ((SnapshotRequest)call.Args[0]!).Interactive).ToArray();
        Assert.False(reads[^1]);
        Assert.Contains(true, reads);
    }

    [Fact]
    public async Task Keeps_the_ids_of_an_interactive_screen_across_the_whole_reads_a_screenshots_mask_takes()
    {
        var field = new
        {
            role = "textfield",
            name = "Name",
            ref_id = "@s:e1",
            bounds = Box(10, 10, 50, 20),
        };
        var window = new { name = "Form", bounds = Box(0, 0, 100, 100) };
        var interactive = Screen(
            "w-mine",
            new
            {
                window.name,
                window.bounds,
                children = new object[] { field },
            }
        );
        var whole = Screen(
            "w-mine",
            new
            {
                window.name,
                window.bounds,
                children = new object[]
                {
                    new
                    {
                        role = "group",
                        name = "Details",
                        children = new object[] { field },
                    },
                },
            }
        );
        var (surface, _, _) = await Launched(
            new Scenario
            {
                ["snapshot"] = [interactive, interactive, interactive, whole, whole, interactive],
                ["screenshot"] = [Capture(100, 100)],
            },
            new LaunchOptions
            {
                Observe = false,
                Options = new DesktopOptions { Snapshot = DesktopSnapshotMode.Interactive },
            }
        );
        Open(surface);
        var before = await surface.ObserveAsync(Operation(), null);
        await surface.ScreenshotAsync(Operation());
        var after = await surface.ObserveAsync(Operation(), null);
        Assert.Equal(before.Roots[0].Children![0].Ref, after.Roots[0].Children![0].Ref);
    }

    [Fact]
    public async Task Cuts_a_screenshot_to_its_clip_widened_to_whole_pixels_and_refuses_a_clip_with_none_of_it_on_the_window()
    {
        var shot = Form();
        var (surface, _, _) = await Launched(
            new Scenario { ["snapshot"] = [shot], ["screenshot"] = [CaptureOf(shot)] }
        );
        Open(surface);
        var cut = await surface.ScreenshotAsync(Operation(), new BoundingBox(10, 20, 100.5, 50));
        var image = ImageOps.DecodePng(await ReadAsync(cut));
        Assert.Equal((101, 50), (image.Width, image.Height));
        var outside = await Assert.ThrowsAnyAsync<E2EException>(() =>
            surface.ScreenshotAsync(Operation(), new BoundingBox(1_000, 1_000, 10, 10))
        );
        Assert.Equal("INVALID_ARGUMENT", outside.Code);
        Assert.Matches("outside the 420x352 window", outside.Message);
    }

    private static async Task<byte[]> ReadAsync(Blob blob) => await blob.ToArrayAsync();

    [Fact]
    public async Task Refuses_a_screenshot_of_an_app_that_runs_on_with_no_window_naming_no_quit()
    {
        var (surface, _, _) = await Launched(
            new Scenario
            {
                ["listWindows"] = [Windows(_ => [new { id = "w-mine", is_focused = true }]), Ok(Array.Empty<object>())],
            },
            new LaunchOptions { Observe = false }
        );
        Open(surface);
        await Rejects(surface.ScreenshotAsync(Operation()), "NOT_ACTIONABLE", "runs but has no window to capture");
    }

    /// <summary>.NET-only: the port's surface refuses a screenshot taken before an attempt starts; upstream's surface has no such state.</summary>
    [Fact]
    public async Task Refuses_a_screenshot_outside_an_attempt()
    {
        var (surface, _, _) = await Launched(
            new Scenario
            {
                ["listWindows"] = [Windows(_ => [new { id = "w-mine", is_focused = true }]), Ok(Array.Empty<object>())],
            },
            new LaunchOptions { Observe = false }
        );
        await Rejects(surface.ScreenshotAsync(Operation()), "INVALID_STATE");
    }
}
