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
                new EngineNode(
                    new NodeRef("node-1", ""),
                    Role: "button",
                    Name: "Submit",
                    States: new EngineNodeStates { Hidden = true }
                )
            )
        );
        Assert.True(
            LocatorEngineType.IsNodeVisible(
                new EngineNode(
                    new NodeRef("node-1", ""),
                    Role: "button",
                    Name: "Submit",
                    States: new EngineNodeStates { Hidden = false }
                )
            )
        );
        Assert.True(LocatorEngineType.IsNodeVisible(new EngineNode(new NodeRef("node-1", ""), Role: "button")));
    }

    // .NET-only: upstream's tree lists no node with an empty box; the port lists it, marked EmptyBox, and it is not visible.
    [Fact]
    public void Treats_a_node_with_an_empty_box_as_not_visible()
    {
        var node = new SemanticNode
        {
            Ref = "node-1",
            States = new NodeStates { EmptyBox = true },
        };
        Assert.False(LocatorEngineType.IsNodeVisible(EngineHandleAdapter.ToNode(node)));
        Assert.True(
            LocatorEngineType.IsNodeVisible(
                EngineHandleAdapter.ToNode(new SemanticNode { Ref = "node-2", Rect = new BoundingBox(0, 0, 0, 0) })
            )
        );
    }
}
