// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ResolveExpression;

/// <summary>
/// Port-only: <see cref="ResolveExpressionOptions.Mixed"/> (upstream's <c>ResolveExpressionOptions.mixed</c>, e2e-inc/e2e#3184). Upstream has
/// no <c>it</c> that reaches it outside the direct-CDP reader the port does not have; the Electron and tree engines read it from here.
/// </summary>
public sealed class MixedStateTests
{
    [Fact]
    public void A_role_query_that_requires_checked_or_pressed_leaves_out_a_mixed_node()
    {
        SemanticNode[] nodes =
        [
            new(
                new NodeRef("root", ""),
                Role: "document",
                Children:
                [
                    new(new NodeRef("on", ""), Role: "checkbox", States: new SemanticNodeStates(Checked: true)),
                    new(new NodeRef("mixed", ""), Role: "checkbox", States: new SemanticNodeStates(Checked: false)),
                    new(new NodeRef("off", ""), Role: "checkbox", States: new SemanticNodeStates(Checked: false)),
                ]
            ),
        ];
        var options = new ResolveExpressionOptions { Mixed = node => node.Ref.Id == "mixed" };
        static string[] Ids(IEnumerable<SemanticNode> found) => [.. found.Select(node => node.Ref.Id)];

        Assert.Equal(
            ["off"],
            Ids(
                ExpressionResolution.ResolveExpression(
                    new LocatorExpression
                    {
                        Kind = "role",
                        Role = "checkbox",
                        Checked = false,
                    },
                    nodes,
                    options
                )
            )
        );
        Assert.Equal(
            ["on"],
            Ids(
                ExpressionResolution.ResolveExpression(
                    new LocatorExpression
                    {
                        Kind = "role",
                        Role = "checkbox",
                        Checked = true,
                    },
                    nodes,
                    options
                )
            )
        );
        Assert.Equal(
            ["on", "mixed", "off"],
            Ids(
                ExpressionResolution.ResolveExpression(
                    new LocatorExpression { Kind = "role", Role = "checkbox" },
                    nodes,
                    options
                )
            )
        );
    }
}
