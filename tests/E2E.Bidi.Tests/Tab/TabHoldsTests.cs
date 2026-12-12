// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Bidi.Tests.Tab;

/// <summary>Ported from <c>describe('Tab.holds')</c> in upstream's <c>packages/bidi/tests/unit/tab.test.ts</c>.</summary>
public sealed class TabHoldsTests
{
    private static E2E.Bidi.Tab Tab() => new(SilentDriver.Create(), "top");

    [Fact]
    public void Holds_its_own_context_and_the_frames_the_browser_created_inside_it()
    {
        var subject = Tab();
        subject.AddFrame("frame-1");
        Assert.True(subject.Holds("top"));
        Assert.True(subject.Holds("frame-1"));
        Assert.False(subject.Holds("elsewhere"));
    }

    [Fact]
    public void Holds_a_frame_a_read_linked_and_forgets_a_destroyed_one()
    {
        var subject = Tab();
        subject.LinkFrame("frame-2", "top", "iframe");
        Assert.True(subject.Holds("frame-2"));
        subject.AddFrame("frame-3");
        subject.DropFrame("frame-3");
        subject.DropFrame("frame-2");
        Assert.False(subject.Holds("frame-3"));
        Assert.False(subject.Holds("frame-2"));
    }

    [Fact]
    public void Never_takes_a_node_id_for_a_context()
    {
        var subject = Tab();
        subject.Remember("top", ["42"]);
        Assert.True(subject.Owns("42"));
        Assert.False(subject.Holds("42"));
    }
}
