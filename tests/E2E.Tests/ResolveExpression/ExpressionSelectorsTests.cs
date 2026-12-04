// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Tests.ResolveExpression;

/// <summary>Ported from <c>describe('expressionSelectors')</c> in upstream's <c>packages/e2e/tests/unit/resolve-expression.test.ts</c>.</summary>
public sealed class ExpressionSelectorsTests
{
    private static LocatorExpression Selector(string selector, LocatorExpression? scope = null) =>
        new()
        {
            Kind = "selector",
            Selector = selector,
            Parent = scope,
        };

    [Fact]
    public void Lists_every_selector_an_expression_names_once_in_the_order_the_resolve_meets_them()
    {
        var expression = new LocatorExpression
        {
            Kind = "union",
            Left = new LocatorExpression
            {
                Kind = "index",
                Index = 0,
                Source = new LocatorExpression
                {
                    Kind = "filter",
                    Source = new LocatorExpression
                    {
                        Kind = "role",
                        Role = "button",
                        Parent = Selector("#form"),
                    },
                    Has = Selector(".icon"),
                    HasNot = Selector(".spinner"),
                },
            },
            Right = Selector("button.primary"),
        };
        Assert.Equal(
            ["#form", ".icon", ".spinner", "button.primary"],
            ExpressionResolution.ExpressionSelectors(expression)
        );
        // A selector named twice is listed once.
        Assert.Equal(
            ["#form"],
            ExpressionResolution.ExpressionSelectors(
                new LocatorExpression
                {
                    Kind = "union",
                    Left = Selector("#form"),
                    Right = Selector("#form"),
                }
            )
        );
        // A selector's scope is resolved before the selector, so its selectors come first.
        var scoped = Selector(
            "td.price",
            new LocatorExpression
            {
                Kind = "filter",
                Source = Selector("tr"),
                Has = Selector(".grace"),
            }
        );
        Assert.Equal(["tr", ".grace", "td.price"], ExpressionResolution.ExpressionSelectors(scoped));
    }

    [Fact]
    public void Leaves_out_a_frame_which_the_resolve_refuses()
    {
        Assert.Empty(
            ExpressionResolution.ExpressionSelectors(
                new LocatorExpression
                {
                    Kind = "frame",
                    Selector = "iframe",
                    Source = Selector("button"),
                }
            )
        );
    }
}
