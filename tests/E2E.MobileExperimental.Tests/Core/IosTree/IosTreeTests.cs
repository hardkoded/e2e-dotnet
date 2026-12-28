// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using CoreTree = E2E.MobileExperimental.Core.IosTree;

namespace E2E.MobileExperimental.Tests.Core.IosTree;

/// <summary>Upstream's <c>ios_tree.rs</c> tests.</summary>
public sealed class IosTreeTests
{
    /// <summary>From <c>XCUIElementType.h</c>.</summary>
    [Fact]
    public void A_type_has_the_number_xctest_gives_it()
    {
        (ElementType Kind, uint Raw)[] numbers =
        [
            (ElementType.Any, 0),
            (ElementType.Button, 9),
            (ElementType.TabBar, 22),
            (ElementType.StatusBar, 25),
            (ElementType.PickerWheel, 39),
            (ElementType.Icon, 44),
            (ElementType.StaticText, 48),
            (ElementType.Map, 57),
            (ElementType.Cell, 75),
            (ElementType.StatusItem, 82),
        ];
        foreach (var (kind, raw) in numbers)
        {
            Assert.Equal((raw, kind), ((uint)kind, CoreTree.FromRaw(raw)));
        }

        Assert.Equal(
            (83, ElementType.Other, "TabBar"),
            (Enum.GetValues<ElementType>().Length, CoreTree.FromRaw(83), ElementType.TabBar.ToString())
        );
    }

    [Fact]
    public void A_subtree_ends_at_the_next_node_that_is_no_deeper()
    {
        var nodes = new uint[] { 0, 1, 2, 3, 1, 1, 2 }
            .Select(depth => new Node(depth))
            .ToArray();
        Assert.Equal([7, 4, 4, 4, 5, 7, 7], CoreTree.SubtreeEnds(nodes));
        Assert.Empty(CoreTree.SubtreeEnds([]));
    }

    [Fact]
    public void A_state_is_found_among_the_words_after_the_role()
    {
        foreach (
            var (value, role, state) in new (string, string?, Checked?)[]
            {
                ("checkbox, checked", "checkbox", Checked.True),
                ("Radio Button, Unchecked, busy", "radio button", Checked.False),
                ("checkbox, busy, mixed", "checkbox", Checked.Mixed),
                ("menu item, expanded, checked, 3 items", "menu item", Checked.True),
                ("combo box, collapsed, Red, checked", "combo box", null),
                ("checked", null, Checked.True),
                ("Red, checked", null, null),
                ("", null, null),
            }
        )
        {
            Assert.Equal(new SpokenValue(role, state), CoreTree.Spoken(value));
        }

        Assert.Equal(
            [Checked.False, Checked.True, Checked.Mixed, Checked.True, null],
            new[] { "0", "1", "2", "checked", "50%" }.Select(CoreTree.Toggled)
        );
    }

    [Fact]
    public void An_alert_is_answered_by_the_words_people_go_by()
    {
        foreach (
            var (labels, accepts, dismisses) in new (string[], int?, int?)[]
            {
                (["Don\u2019t Allow", "Allow"], 1, 0),
                (["Allow Paste", "Don't Allow Paste"], 0, 1),
                (["Allow Once", "Allow While Using App", "Don\u2019t Allow"], 1, 2),
                (["Ask App Not to Track", "Allow"], 1, 0),
                (["Cancel", "Delete"], 1, 0),
                (["No", "Cancel", "Yes"], 2, 1),
                (["OK"], 0, null),
                (["Cancel"], null, 0),
                (["Abbrechen", "Weiter"], null, null),
                ([], null, null),
            }
        )
        {
            Assert.Equal(
                (accepts, dismisses),
                (CoreTree.AlertButton(labels, AlertAction.Accept), CoreTree.AlertButton(labels, AlertAction.Dismiss))
            );
        }
    }

    private sealed record Node(uint Depth) : INested;
}
