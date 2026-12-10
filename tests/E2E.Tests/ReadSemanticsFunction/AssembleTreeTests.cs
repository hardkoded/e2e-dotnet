// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ReadSemanticsFunction;

/// <summary>
/// .NET-only: no upstream <c>it</c> calls <c>assembleTree</c> directly (its frame placement is
/// <c>FramePlacementTests</c>); these pin the host assembly the shared reader's flat list needs before #3171 reads through it:
/// children rebuilt in document order, a child document under its iframe node with its boxes placed, a hidden or boxless
/// iframe's document hidden and unplaced.
/// </summary>
public sealed class AssembleTreeTests
{
    private static SemanticNode FrameTree(string name, BoundingBox rect) =>
        new(new NodeRef("child", ""), Role: "button", Name: name, Rect: rect);

    [Fact]
    public void Rebuilds_children_in_document_order_under_the_root()
    {
        RawObservedNode[] nodes =
        [
            new() { Role = "document", Parent = -1 },
            new()
            {
                Role = "button",
                Name = "One",
                Parent = 0,
            },
            new()
            {
                Role = "button",
                Name = "Two",
                Parent = 0,
            },
            new()
            {
                Role = "text",
                Name = "One",
                Parent = 1,
            },
        ];

        var root = ProjectTree.AssembleTree(nodes, ["r", "a", "b", "c"], null);

        Assert.Equal("r", root.Ref.Id);
        Assert.Equal(["a", "b"], root.Children!.Select(child => child.Ref.Id));
        Assert.Equal("c", Assert.Single(root.Children![0].Children!).Ref.Id);
    }

    [Fact]
    public void Places_a_child_document_in_its_frame_content_box()
    {
        RawObservedNode[] nodes =
        [
            new() { Role = "document", Parent = -1 },
            new()
            {
                Role = "iframe",
                Parent = 0,
                Rect = new RawRect
                {
                    X = 30,
                    Y = 20,
                    Width = 320,
                    Height = 170,
                },
            },
        ];
        var frameChildren = new Dictionary<int, FrameChild>
        {
            [1] = new(FrameTree("Buy", new BoundingBox(10, 20, 50, 40)), new BoundingBox(10, 10, 300, 150)),
        };

        var root = ProjectTree.AssembleTree(nodes, ["r", "f"], null, frameChildren);
        var iframe = Assert.Single(root.Children!);

        Assert.Equal(new BoundingBox(50, 50, 50, 40), Assert.Single(iframe.Children!).Rect);
    }

    [Fact]
    public void Hides_the_document_of_a_hidden_iframe_and_unplaces_a_boxless_one()
    {
        RawObservedNode[] nodes =
        [
            new() { Role = "document", Parent = -1 },
            new()
            {
                Role = "iframe",
                Parent = 0,
                Hidden = true,
                Rect = new RawRect
                {
                    X = 30,
                    Y = 20,
                    Width = 320,
                    Height = 170,
                },
            },
            new() { Role = "iframe", Parent = 0 },
        ];
        var frameChildren = new Dictionary<int, FrameChild>
        {
            [1] = new(FrameTree("Buy", new BoundingBox(10, 20, 50, 40)), new BoundingBox(10, 10, 300, 150)),
            [2] = new(FrameTree("Buy", new BoundingBox(10, 20, 50, 40)), new BoundingBox(10, 10, 300, 150)),
        };

        var root = ProjectTree.AssembleTree(nodes, ["r", "f1", "f2"], null, frameChildren);
        var hidden = Assert.Single(root.Children![0].Children!);
        var boxless = Assert.Single(root.Children![1].Children!);

        Assert.True(hidden.States!.Hidden);
        Assert.NotNull(hidden.Rect);
        Assert.True(boxless.States!.Hidden);
        Assert.Null(boxless.Rect);
    }
}
