// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Desktop;

namespace E2E.Desktop.Tests.Windows;

/// <summary>Ported from <c>describe('PointWindows')</c> in upstream's <c>packages/desktop/tests/unit/windows.test.ts</c>.</summary>
public sealed class PointWindowsTests
{
    [Fact]
    public void Keeps_the_window_of_a_call_that_names_no_screen_apart_from_the_windows_calls_named()
    {
        var points = new PointWindows();
        points.Taken(CallWindow.Active, new PointWindow("101", null));
        points.Taken(CallWindow.Window("102"), new PointWindow("102", "sheet-1"));
        Assert.Equal(new PointWindow("101", null), points.Observed(CallWindow.Active));
        Assert.Equal(new PointWindow("102", "sheet-1"), points.Observed(CallWindow.Window("102")));
        Assert.Null(points.Observed(CallWindow.Window("101")));
        Assert.Null(points.Observed(CallWindow.PendingFirst));
    }

    [Fact]
    public void Forgets_the_active_window_on_a_read_that_found_none_and_keeps_a_named_one()
    {
        var points = new PointWindows();
        points.Taken(CallWindow.Active, new PointWindow("101", null));
        points.Taken(CallWindow.Window("102"), new PointWindow("102", null));
        points.Taken(CallWindow.Active, null);
        points.Taken(CallWindow.Window("102"), null);
        Assert.Null(points.Observed(CallWindow.Active));
        Assert.Equal(new PointWindow("102", null), points.Observed(CallWindow.Window("102")));
    }

    [Fact]
    public void Forgets_the_active_window_alone_the_windows_a_listing_no_longer_has_and_all_of_them()
    {
        var points = new PointWindows();
        points.Taken(CallWindow.Active, new PointWindow("101", null));
        points.Taken(CallWindow.Window("102"), new PointWindow("102", null));
        points.Taken(CallWindow.Window("103"), new PointWindow("103", null));
        points.ForgetActive();
        Assert.Null(points.Observed(CallWindow.Active));
        points.Keep(new HashSet<string> { "102" });
        Assert.NotNull(points.Observed(CallWindow.Window("102")));
        Assert.Null(points.Observed(CallWindow.Window("103")));
        points.Taken(CallWindow.Active, new PointWindow("101", null));
        points.Clear();
        Assert.Null(points.Observed(CallWindow.Active));
        Assert.Null(points.Observed(CallWindow.Window("102")));
    }
}
