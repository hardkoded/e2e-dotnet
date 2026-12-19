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

    /// <summary>
    /// Upstream's <c>describe('in a frame that overflows the frame around it')</c>. The outer frame's content box starts at (105, 55)
    /// and is 100 wide. The inner frame sits 90 into the outer document, so only its first 10px show.
    /// </summary>
    public sealed class InAFrameThatOverflowsTheFrameAroundIt
    {
        private static readonly LocatedFrameBox Outer = new(
            new BoundingBox(100, 50, 110, 90),
            new BoundingBox(5, 5, 100, 80)
        );
        private static readonly BoundingBox InnerInOuter = new(90, 10, 60, 60);
        private static readonly BoundingBox Inset = new(0, 0, 60, 60);
        private static readonly LocatedFrame Inner = new(new BoundingBox(195, 65, 60, 60), Inset, [Outer]);

        private static RawObservedNode RawAt(BoundingBox box) =>
            new()
            {
                Role = "button",
                Name = "Buy",
                Rect = new RawRect
                {
                    X = box.X,
                    Y = box.Y,
                    Width = box.Width,
                    Height = box.Height,
                },
            };

        /// <summary>The node as <c>observe</c> reports it: read in the inner document, then placed through both frames.</summary>
        private static SemanticNode Observed(BoundingBox rect)
        {
            var root = new RawObservedNode { Parent = -1 };
            SemanticNode DocumentOf(RawObservedNode node, FrameChild? child)
            {
                node.Parent = 0;
                return ProjectTree.AssembleTree(
                    [root, node],
                    ["root", "node"],
                    [],
                    child is null ? null : new Dictionary<int, FrameChild> { [1] = child }
                );
            }

            RawObservedNode Frame(BoundingBox box)
            {
                var frame = RawAt(box);
                frame.Role = "iframe";
                frame.Name = null;
                return frame;
            }

            var innerDocument = DocumentOf(RawAt(rect), null);
            var outerDocument = DocumentOf(Frame(InnerInOuter), new FrameChild(innerDocument, Inset));
            var host = DocumentOf(Frame(Outer.Border), new FrameChild(outerDocument, Outer.Inset));
            // Host root, outer frame, outer root, inner frame, inner root, then the node.
            var node = host;
            for (var depth = 0; depth < 5; depth++)
            {
                node = node.Children![0];
            }

            return node;
        }

        [Fact]
        public void Drops_the_box_of_a_node_the_outer_frame_hides_as_the_observed_tree_does()
        {
            var rect = new BoundingBox(20, 10, 30, 20);

            var located = ProjectTree.LocatedNode(Reference, RawAt(rect), Inner, framed: true);

            Assert.Null(located.Rect);
            Assert.Null(located.Origin);
            Assert.Null(Observed(rect).Rect);
        }

        [Fact]
        public void Clips_a_node_the_outer_frame_cuts_to_the_part_showing_as_the_observed_tree_does()
        {
            var rect = new BoundingBox(0, 10, 30, 20);

            var located = ProjectTree.LocatedNode(Reference, RawAt(rect), Inner, framed: true);

            Assert.Equal(new BoundingBox(195, 75, 10, 20), located.Rect);
            Assert.Equal(Observed(rect).Rect, located.Rect);
            Assert.Equal(Observed(rect).Origin, located.Origin);
        }

        [Fact]
        public void Keeps_the_unclipped_corner_as_the_origin_when_the_outer_frame_clips_it_away()
        {
            var cut = new LocatedFrame(new BoundingBox(55, 65, 60, 60), Inset, [Outer]);

            var node = ProjectTree.LocatedNode(Reference, RawAt(new BoundingBox(40, 10, 20, 20)), cut, framed: true);

            Assert.Equal(new BoundingBox(105, 75, 10, 20), node.Rect);
            Assert.Equal(new Point(95, 75), node.Origin);
        }

        [Fact]
        public void Leaves_a_node_without_a_box_when_the_outer_frame_shows_nothing_of_its_frame()
        {
            var away = new LocatedFrame(new BoundingBox(400, 65, 60, 60), Inset, [Outer]);

            Assert.Null(ProjectTree.LocatedNode(Reference, Raw, away, framed: true).Rect);
        }
    }
}
