// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Desktop;
using E2E.Engine;

namespace E2E.Desktop.Tests.Screens;

/// <summary>Ported from <c>describe('desktop screens')</c> in upstream's <c>packages/desktop/tests/unit/screens.test.ts</c>.</summary>
public sealed class DesktopScreensTests : ScreensTestBase
{
    [Fact]
    public async Task Recovers_the_first_window_by_id_after_a_listing_omits_it_even_with_a_replacement_of_the_same_title()
    {
        var (surface, _, app, _) = await LaunchedApp([Main, Panel]);
        // The first window is Main.
        var screens = await surface.ScreensAsync(OperationOn());
        Assert.Equal(["101", "102"], screens.Select(screen => screen.Id));
        Assert.Equal("Main", screens.Single(screen => screen.First).Title);

        // The first window disappears from a listing while another stays open.
        app.Open = [Panel];
        Assert.Single(await surface.ScreensAsync(OperationOn()));
        await Rejects(
            surface.ObserveAsync(OperationOn(OperationContext.FirstScreen), null),
            "ACTION_FAILED",
            FirstClosed
        );

        // A replacement of the first window's title with a new id does not take its place.
        var replacement = With(Main, ("id", "103"));
        app.Open = [Panel, replacement];
        await Rejects(
            surface.ObserveAsync(OperationOn(OperationContext.FirstScreen), null),
            "ACTION_FAILED",
            FirstClosed
        );

        // The same id returns, with a new title: it is the first window again.
        var renamed = With(Main, ("title", "Renamed"), ("is_focused", false));
        app.Open = [Panel, replacement, renamed];
        var recovered = await surface.ScreensAsync(OperationOn());
        Assert.Equal(["101", "102", "103"], recovered.Select(screen => screen.Id));
        Assert.Equal(["Renamed", "Panel", "Main"], recovered.Select(screen => screen.Title));
        Assert.Equal("Renamed", recovered.Single(screen => screen.First).Title);
    }
}
