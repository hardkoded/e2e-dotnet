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
        var shot = Form();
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
    public async Task Captures_the_window_as_PNG_bytes_with_a_secure_field_on_screen_though_only_part_of_the_window_was_read()
    {
        var shot = Form();
        var (surface, fake, _) = await Launched(
            new Scenario { ["snapshot"] = [Merged(shot, new { complete = false })], ["screenshot"] = [CaptureOf(shot)] }
        );
        Open(surface);
        Assert.NotEqual(0, (await surface.ScreenshotAsync(Operation())).Size);
        // The capture goes to the worker's private directory, and is removed.
        var file = Last<ScreenshotRequest>(fake, "screenshot")!;
        Assert.Equal("w-mine", file.WindowId);
        Assert.StartsWith(surface.Home!, file.Path, StringComparison.Ordinal);
        Assert.False(File.Exists(file.Path));
        var observed = await surface.ObserveAsync(Operation(), WithPixels);
        var image = ImageOps.DecodePng(observed.Pixels!.Png);
        Assert.Equal((420, 352, 1d), (image.Width, image.Height, observed.Pixels.Scale));
    }

    [Fact]
    public async Task Fails_a_screenshot_whose_capture_failed_and_observes_the_window_with_no_pixels()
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
    public async Task Fails_a_capture_of_the_wrong_size()
    {
        var shot = Form();
        var (width, height) = TreeSize(shot);
        var (surface, _, _) = await Launched(
            new Scenario { ["screenshot"] = [Capture(width + 10, height)], ["snapshot"] = [shot] }
        );
        Open(surface);
        await Rejects(surface.ScreenshotAsync(Operation()), "ENGINE_FAILURE", "does not match the window");
        Assert.Null((await surface.ObserveAsync(Operation(), WithPixels)).Pixels);
    }

    [Fact]
    public async Task Reports_a_window_whose_root_answered_with_an_error_as_read_only_in_part_never_as_running_out_of_time()
    {
        var window = Form();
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
