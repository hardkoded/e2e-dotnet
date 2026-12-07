// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using LocatorEngineType = global::E2E.LocatorEngine;

namespace E2E.Tests.LocatorEngine;

/// <summary>Upstream's <c>isNodeVisible</c>.</summary>
public sealed class IsNodeVisibleTests
{
    [Fact]
    public void Treats_missing_nodes_and_hidden_state_correctly()
    {
        Assert.False(LocatorEngineType.IsNodeVisible(null));
        Assert.False(
            LocatorEngineType.IsNodeVisible(
                new SemanticNode(
                    new NodeRef("node-1", ""),
                    Role: "button",
                    Name: "Submit",
                    States: new SemanticNodeStates(Hidden: true)
                )
            )
        );
        Assert.True(
            LocatorEngineType.IsNodeVisible(
                new SemanticNode(
                    new NodeRef("node-1", ""),
                    Role: "button",
                    Name: "Submit",
                    States: new SemanticNodeStates(Hidden: false)
                )
            )
        );
        Assert.True(LocatorEngineType.IsNodeVisible(new SemanticNode(new NodeRef("node-1", ""), Role: "button")));
    }

    // .NET-only: upstream's hidden state includes a box with no size; the port keeps that state to the render rules and reads the box here.
    // The empty state is toBeEmpty's alone.
    [Fact]
    public void Treats_a_node_with_a_box_of_no_size_as_not_visible_and_ignores_the_empty_state()
    {
        Assert.True(
            LocatorEngineType.IsNodeVisible(
                new SemanticNode(new NodeRef("node-1", ""), States: new SemanticNodeStates(Empty: true))
            )
        );
        Assert.False(
            LocatorEngineType.IsNodeVisible(
                new SemanticNode(new NodeRef("node-1", ""), Rect: new BoundingBox(0, 0, 0, 0))
            )
        );
        Assert.True(
            LocatorEngineType.IsNodeVisible(
                new SemanticNode(new NodeRef("node-1", ""), Role: "option", Rect: new BoundingBox(0, 0, 0, 0))
            )
        );
    }
}
