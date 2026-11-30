// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Desktop;
using E2E.Engine;

namespace E2E.Desktop.Tests.Surface;

/// <summary>Ported from <c>describe('DesktopSurface: windows')</c> in upstream's <c>packages/desktop/tests/unit/surface.test.ts</c>.</summary>
public sealed class DesktopSurfaceWindowsTests : SurfaceTestBase
{
    [Fact]
    public async Task Reads_only_the_window_a_test_made_active_whichever_has_focus_and_marks_it_in_the_list()
    {
        var (surface, fake, _) = await Launched(
            new Scenario
            {
                ["listWindows"] =
                [
                    Windows(_ =>
                        [
                            new
                            {
                                id = "w-mine",
                                title = "Mine",
                                is_focused = true,
                            },
                            new
                            {
                                id = "w-panel",
                                title = "Panel",
                                is_focused = false,
                            },
                        ]
                    ),
                ],
            }
        );
        Assert.Equal(
            [new OpenWindow("w-mine", "Mine", true, true), new OpenWindow("w-panel", "Panel", false, true)],
            await surface.WindowsAsync(Operation(timeoutMs: 5_000))
        );
        await Rejects(
            surface.ActivateWindowAsync("w-gone", Operation(timeoutMs: 5_000)),
            "NOT_ACTIONABLE",
            "has closed"
        );
        await surface.ActivateWindowAsync("w-panel", Operation(timeoutMs: 5_000));
        await surface.ObserveAsync(Operation(), null);
        Assert.Equal("w-panel", Last<SnapshotRequest>(fake, "snapshot")!.WindowId);
        Assert.Equal(
            [new OpenWindow("w-mine", "Mine", false, true), new OpenWindow("w-panel", "Panel", true, true)],
            await surface.WindowsAsync(Operation(timeoutMs: 5_000))
        );
        await surface.ActivateWindowAsync("w-mine", Operation(timeoutMs: 5_000));
        await surface.ObserveAsync(Operation(), null);
        Assert.Equal("w-mine", Last<SnapshotRequest>(fake, "snapshot")!.WindowId);
    }

    [Fact]
    public async Task Acts_on_no_node_read_in_another_window_than_the_one_a_test_made_active()
    {
        var (surface, fake, byTestId) = await Launched(
            new Scenario
            {
                ["snapshot"] = [Renamed("macos/appkit-form", "w-8032", "w-mine")],
                ["listWindows"] = [Windows(_ => [new { id = "w-mine", is_focused = true }, new { id = "w-panel" }])],
            }
        );
        await surface.ActivateWindowAsync("w-panel", Operation(timeoutMs: 5_000));
        await Rejects(
            surface.PerformAsync(byTestId("sign-in"), new LocatorAction.Tap(), Operation()),
            "NODE_STALE",
            retryable: true
        );
        Assert.Empty(Inputs(fake));
    }

    [Fact]
    public async Task Reads_again_never_another_window_or_an_empty_screen_when_the_active_window_closed_between_the_list_and_the_read()
    {
        var (surface, fake, _) = await Launched(
            new Scenario
            {
                ["listWindows"] = [Windows(_ => [new { id = "w-mine", is_focused = true }, new { id = "w-panel" }])],
                ["snapshot"] =
                [
                    SnapshotAnswer("macos/appkit-form"),
                    SnapshotAnswer("macos/appkit-form"),
                    Failure("WINDOW_NOT_FOUND", "not_delivered"),
                ],
            }
        );
        await surface.ActivateWindowAsync("w-panel", Operation(timeoutMs: 5_000));
        await Rejects(surface.LocateAsync(TestId("nowhere"), Operation()), "NODE_STALE", "could be read", true);
        Assert.Equal("w-panel", Last<SnapshotRequest>(fake, "snapshot")!.WindowId);
    }

    [Fact]
    public async Task Follows_the_focused_window_again_once_the_active_window_closed_as_a_closed_tab_hands_the_screen_on()
    {
        var both = Windows(_ => [new { id = "w-mine", is_focused = true }, new { id = "w-panel" }]);
        var (surface, fake, _) = await Launched(
            new Scenario
            {
                ["listWindows"] = [both, both, both, Windows(_ => [new { id = "w-mine", is_focused = true }])],
            }
        );
        await surface.ActivateWindowAsync("w-panel", Operation(timeoutMs: 5_000));
        await surface.LocateAsync(TestId("nowhere"), Operation());
        Assert.Equal("w-mine", Last<SnapshotRequest>(fake, "snapshot")!.WindowId);
        Assert.Equal(
            [new OpenWindow("w-mine", "", true, true)],
            await surface.WindowsAsync(Operation(timeoutMs: 5_000))
        );
        await surface.PressKeyAsync("Enter", Operation());
        Assert.Equal("w-mine", Last<PressRequest>(fake, "press")!.WindowId);
    }
}
