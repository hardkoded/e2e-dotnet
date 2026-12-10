// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.FramePlacement;

/// <summary>Upstream's <c>describe('locatedNode')</c> of <c>packages/dom/tests/unit/frame-placement.test.ts</c>.</summary>
public sealed class LocatedNodeTests
{
    private static readonly RawObservedNode Raw = new()
    {
        Role = "button",
        Name = "Buy",
        Rect = new RawRect
        {
            X = 10,
            Y = 20,
            Width = 50,
            Height = 40,
        },
    };

    private static readonly NodeRef Reference = new("n1", "");

    [Fact]
    public void Keeps_the_box_of_a_node_in_the_top_level_document()
    {
        var node = ProjectTree.LocatedNode(Reference, Raw, frame: null, framed: false);

        Assert.Equal(Raw.Rect!.Box, node.Rect);
    }

    [Fact]
    public void Places_the_box_in_the_frame_content_box_past_its_border_and_padding()
    {
        var frame = new LocatedFrame(new BoundingBox(30, 20, 320, 170), new BoundingBox(10, 10, 300, 150));

        var node = ProjectTree.LocatedNode(Reference, Raw, frame, framed: true);

        Assert.Equal(new BoundingBox(50, 50, 50, 40), node.Rect);
    }

    [Fact]
    public void Leaves_a_node_of_a_frame_with_no_box_without_one()
    {
        var node = ProjectTree.LocatedNode(Reference, Raw, frame: null, framed: true);

        Assert.Null(node.Rect);
    }
}
