// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Tests.Support;

namespace E2E.Electron.Tests.Input;

/// <summary>Ported from <c>describe('drawing hidden windows')</c> in upstream's <c>packages/electron/tests/unit/input.test.ts</c>.</summary>
public sealed class DrawingHiddenWindowsTests
{
    [Fact]
    public async Task Shares_a_screencast_across_a_gesture_and_screenshot_yielding_to_video_until_it_stops()
    {
        var target = new InputRecorder();
        var page = new PageTarget("1", target.Session, "file:///1.html");
        var release = page.KeepDrawing();
        await page.CapturedAsync(() =>
        {
            page.SetRecording(true);
            release();
            page.SetRecording(false);
            return Task.FromResult(true);
        });
        Assert.Equal(
            ["Page.startScreencast", "Page.stopScreencast", "Page.startScreencast", "Page.stopScreencast"],
            target.Events.Select(@event => @event["method"]!.GetValue<string>())
        );
    }
}
