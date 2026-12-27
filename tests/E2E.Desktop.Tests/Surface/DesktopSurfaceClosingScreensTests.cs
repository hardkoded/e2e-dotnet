// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Desktop;

namespace E2E.Desktop.Tests.Surface;

/// <summary>Ported from <c>describe('DesktopSurface: closing screens')</c> in upstream's <c>packages/desktop/tests/unit/surface.test.ts</c>.</summary>
public sealed class DesktopSurfaceClosingScreensTests : SurfaceTestBase
{
    private static readonly object Mine = new
    {
        id = "w-mine",
        title = "Sign In",
        is_focused = true,
    };

    private static readonly object Panel = new { id = "w-panel", title = "Controls" };

    [Fact]
    public async Task Closes_a_window_through_its_handle_and_leaves_one_that_already_closed_alone()
    {
        var (surface, fake, _) = await Launched(
            new Scenario
            {
                ["listWindows"] = [Windows(_ => [Mine, Panel])],
                ["closeWindow"] = [Ok(new { }), Failure("WINDOW_NOT_FOUND", "not_delivered", "the app has no window")],
            }
        );
        var controls = (await surface.ScreensAsync(Operation()))[1];
        await surface.CloseScreenAsync(controls.Id, Operation());
        Assert.Equal(
            [
                [fake.Pid, "w-panel"],
            ],
            fake.Of("closeWindow").Select(call => call.Args).ToArray()
        );
        await surface.CloseScreenAsync(controls.Id, Operation());
    }

    [Fact]
    public async Task Reports_a_window_that_stayed_open_as_a_close_that_may_have_landed_and_refuses_one_with_no_close_button_or_that_accessibility_cannot_read()
    {
        var (surface, _, _) = await Launched(
            new Scenario
            {
                ["listWindows"] = [Windows(_ => [Mine, Panel])],
                ["closeWindow"] =
                [
                    Failure("ACTION_FAILED", "delivered_unverified", "the window stayed open"),
                    Failure(
                        "WINDOW_NOT_FOUND",
                        "not_delivered",
                        "no accessibility element",
                        new Dictionary<string, object?> { ["kind"] = "window_without_accessibility_element" }
                    ),
                    Failure("ACTION_NOT_SUPPORTED", "not_delivered", "the window has no close button"),
                ],
            }
        );
        await Rejects(surface.CloseWindowAsync("w-panel", Operation()), "ACTION_MAY_HAVE_COMMITTED", "stayed open");
        await Rejects(surface.CloseWindowAsync("w-panel", Operation()), "NOT_ACTIONABLE", "no accessibility element");
        await Rejects(surface.CloseWindowAsync("w-panel", Operation()), "NOT_ACTIONABLE", "no close button");
    }
}
