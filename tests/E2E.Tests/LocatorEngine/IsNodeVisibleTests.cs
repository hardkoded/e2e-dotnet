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
}
