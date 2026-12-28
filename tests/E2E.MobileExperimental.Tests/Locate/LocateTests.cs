// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.Helpers.ScreenHelpers;
using static E2E.MobileExperimental.Tests.Locate.LocateHelpers;
using Rect = E2E.MobileExperimental.Core.Rect;
using Subject = E2E.MobileExperimental.Locate;

namespace E2E.MobileExperimental.Tests.Locate;

/// <summary>The tests of <c>packages/mobile-experimental/tests/unit/locate.test.ts</c> outside any <c>describe</c>.</summary>
public sealed class LocateTests
{
    [Fact]
    public void Keeps_the_role_a_selector_gives_a_node_when_a_scope_leaves_out_the_ancestors_that_decide_it_and_matches_none_of_them()
    {
        var rect = new Rect(0, 100, 100, 44);
        var index = Project([
            new("Application")
            {
                Depth = 0,
                Label = "Shop",
                Rect = rect,
            },
            new("TabBar")
            {
                Depth = 1,
                Identifier = "tabs",
                Rect = rect,
            },
            new("Other") { Depth = 2, Rect = rect },
            new("Button")
            {
                Depth = 3,
                Label = "Home",
                Rect = rect,
            },
            new("Cell")
            {
                Depth = 1,
                Identifier = "row",
                Rect = rect,
            },
            new("Button")
            {
                Depth = 2,
                Label = "Buy",
                Rect = rect,
            },
        ]).Index;
        IEnumerable<string?> Within(string value, string first, string? second = null)
        {
            var scope = second is null
                ? Query("testid", first)
                : new LocatorExpression
                {
                    Kind = "union",
                    Left = Query("testid", first),
                    Right = Query("testid", second),
                };
            var expression = new LocatorExpression
            {
                Kind = "custom",
                Type = "selector",
                CustomValue = value,
                Parent = scope,
            };
            return Subject.ResolveExpression(expression, index, Platform.Ios).Select(entry => entry.Node.Name);
        }

        Assert.Equal(["Home"], Within("role=tab", "tabs"));
        Assert.Equal(["Home"], Within("role=tab", "tabs", "row"));
        Assert.Equal(["Home"], Within("role=tab-bar || role=application || label=Home", "tabs"));
    }
}
