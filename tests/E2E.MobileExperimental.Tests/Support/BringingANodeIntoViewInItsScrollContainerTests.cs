// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using Rect = E2E.MobileExperimental.Core.Rect;
using Subject = E2E.MobileExperimental.Support;

namespace E2E.MobileExperimental.Tests.Support;

/// <summary>
/// <c>describe('bringing a node into view in its scroll container')</c> of
/// <c>packages/mobile-experimental/tests/unit/support.test.ts</c>.
/// </summary>
public sealed class BringingANodeIntoViewInItsScrollContainerTests
{
    private static readonly ScrollBox List = new(new Rect(0, 100, 200, 400), HiddenAbove: true, HiddenBelow: true);

    [Fact]
    public void Leaves_a_node_inside_its_container_where_it_is_however_far_from_the_middle()
    {
        Assert.Empty(Subject.CentringDrags(new Rect(0, 120, 200, 40), List, BoxUnit.Points));
        Assert.Empty(Subject.CentringDrags(new Rect(0, 280, 200, 40), List, BoxUnit.Points));
    }

    [Fact]
    public void Drags_a_node_cut_off_at_an_edge_to_the_middle()
    {
        Assert.Equal(
            [new Drag(100, 400, 0, -200)],
            Subject.CentringDrags(new Rect(0, 480, 200, 40), List, BoxUnit.Points)
        );
        Assert.Equal(
            [new Drag(100, 200, 0, 200)],
            Subject.CentringDrags(new Rect(0, 80, 200, 40), List, BoxUnit.Points)
        );
    }

    [Fact]
    public void Counts_a_row_flush_with_an_edge_that_has_content_past_it_as_cut_off_and_one_at_a_list_end_as_inside()
    {
        Assert.Single(Subject.CentringDrags(new Rect(0, 460, 200, 40), List, BoxUnit.Points));
        Assert.Empty(
            Subject.CentringDrags(new Rect(0, 460, 200, 40), List with { HiddenBelow = false }, BoxUnit.Points)
        );

        static double Dp(double px) => px / 2.625;
        var listWithRoundedUpBottom = new ScrollBox(new Rect(0, Dp(283), Dp(1080), Dp(1925)), false, true);
        Assert.Single(
            Subject.CentringDrags(new Rect(Dp(42), Dp(2091), Dp(482), Dp(117)), listWithRoundedUpBottom, BoxUnit.Dp)
        );
    }

    [Fact]
    public void Leaves_a_row_a_fraction_of_a_pixel_past_the_top_of_a_list_at_its_top_where_it_is_so_the_list_is_not_pulled_to_refresh()
    {
        var atTop = List with { HiddenAbove = false };
        Assert.Empty(Subject.CentringDrags(new Rect(0, 99.99, 200, 40), atTop, BoxUnit.Points));
        Assert.Empty(
            Subject.CentringDrags(new Rect(0, 460.01, 200, 40), List with { HiddenBelow = false }, BoxUnit.Points)
        );
    }

    [Fact]
    public void Moves_a_node_taller_than_its_container_only_to_fill_the_container_the_shorter_way()
    {
        Assert.Equal(
            [new Drag(100, 400, 0, -200)],
            Subject.CentringDrags(new Rect(0, 300, 200, 900), List, BoxUnit.Points)
        );
        Assert.Equal(
            [new Drag(100, 200, 0, 100)],
            Subject.CentringDrags(new Rect(0, -500, 200, 900), List, BoxUnit.Points)
        );
        Assert.Empty(Subject.CentringDrags(new Rect(0, 0, 200, 900), List, BoxUnit.Points));
    }

    [Fact]
    public void Never_scrolls_more_than_the_container_in_one_move()
    {
        Assert.Equal(
            [new Drag(100, 400, 0, -200), new Drag(100, 400, 0, -200)],
            Subject.CentringDrags(new Rect(0, 1400, 200, 40), List, BoxUnit.Points)
        );
    }

    [Fact]
    public void Sends_nothing_for_a_move_shorter_than_the_touch_slop_in_iOS_points_Android_dp_or_Android_pixels()
    {
        Assert.Empty(Subject.CentringDrags(new Rect(0, 115, 200, 420), List, BoxUnit.Points));
        Assert.Equal(
            [new Drag(100, 400, 0, -16)],
            Subject.CentringDrags(new Rect(0, 116, 200, 420), List, BoxUnit.Points)
        );
        Assert.Empty(Subject.CentringDrags(new Rect(0, 111, 200, 420), List, BoxUnit.Dp));
        Assert.Equal([new Drag(100, 400, 0, -12)], Subject.CentringDrags(new Rect(0, 112, 200, 420), List, BoxUnit.Dp));
        Assert.Empty(Subject.CentringDrags(new Rect(0, 131, 200, 420), List, BoxUnit.Px));
        Assert.Equal([new Drag(100, 400, 0, -32)], Subject.CentringDrags(new Rect(0, 132, 200, 420), List, BoxUnit.Px));
    }
}
