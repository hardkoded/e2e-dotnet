// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Desktop.MacOs;

namespace E2E.Desktop.Tests.MacOsDriver;

/// <summary>Ported from the <c>tests</c> module of <c>crates/e2e-desktop-napi/src/status_items.rs</c>.</summary>
public sealed class StatusItemsTests
{
    [Fact]
    public void Leaves_a_hole_for_a_stalled_or_swapped_menu_and_none_for_a_gone_item()
    {
        Assert.True(StatusItems.LeavesHole(AxError.CannotComplete, () => true));
        Assert.True(StatusItems.LeavesHole(AxError.CannotComplete, () => false));

        // The menu was replaced during the read, and its item still answers: it is there, unread.
        Assert.True(StatusItems.LeavesHole(AxError.InvalidElement, () => false));
        Assert.False(StatusItems.LeavesHole(AxError.InvalidElement, () => true));
    }

    [Fact]
    public void Reads_a_menu_as_open_only_while_it_or_an_item_has_a_place_on_screen()
    {
        // Closed: macOS parks the menu and its items at the bottom of the screen with no size.
        Assert.False(StatusItems.Placed([(0.0, 1080.0, 0.0, 0.0), (0.0, 1080.0, 0.0, 0.0)]));
        Assert.True(StatusItems.Placed([(1406.0, 31.0, 136.0, 117.0)]));

        // An open menu that reports no frame of its own, as macOS 27 does for some, still has items with theirs.
        Assert.True(StatusItems.Placed([(0.0, 1080.0, 0.0, 0.0), (1406.0, 36.0, 136.0, 24.0)]));
        Assert.False(StatusItems.Placed([null, null]));
        Assert.False(StatusItems.Placed([]));
    }
}
