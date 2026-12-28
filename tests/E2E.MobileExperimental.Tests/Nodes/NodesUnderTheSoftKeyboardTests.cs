// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.Helpers.ScreenHelpers;
using Rect = E2E.MobileExperimental.Core.Rect;
using ViewportSize = E2E.MobileExperimental.Core.ViewportSize;

namespace E2E.MobileExperimental.Tests.Nodes;

/// <summary><c>describe('nodes under the soft keyboard')</c> of <c>packages/mobile-experimental/tests/unit/nodes.test.ts</c>.</summary>
public sealed class NodesUnderTheSoftKeyboardTests
{
    private static readonly Rect s_keyboard = new(0, 566, 402, 308);

    private static readonly Node s_shop = new("Application")
    {
        Depth = 0,
        Label = "Shop",
        Rect = new Rect(0, 0, 402, 874),
    };

    private static readonly Node[] s_form =
    [
        s_shop,
        new("Window")
        {
            Depth = 1,
            OnKeyboard = true,
            Rect = new Rect(0, 0, 402, 874),
        },
        new("Other") { Depth = 2, Rect = new Rect(0, 566, 402, 308) },
        new("Keyboard") { Depth = 3, Rect = new Rect(0, 583, 402, 233) },
        new("Key")
        {
            Depth = 4,
            Label = "q",
            Rect = new Rect(4, 590, 39, 54),
        },
        new("Button")
        {
            Depth = 4,
            Label = "return",
            Rect = new Rect(300, 752, 99, 54),
        },
        new("Button")
        {
            Depth = 3,
            Label = "Dictate",
            Rect = new Rect(325, 805, 68, 68),
        },
        new("Button")
        {
            Depth = 3,
            Label = "Next keyboard",
            Rect = new Rect(8, 805, 68, 68),
        },
        new("Other")
        {
            Depth = 1,
            Label = "Form",
            Rect = new Rect(0, 116, 402, 758),
        },
        new("TextField")
        {
            Depth = 2,
            Label = "Product name",
            Rect = new Rect(24, 200, 354, 44),
        },
        new("TextField")
        {
            Depth = 2,
            Label = "Brand",
            Identifier = "brand",
            Rect = new Rect(24, 600, 354, 44),
        },
        new("Other")
        {
            Depth = 2,
            Label = "Continue",
            Rect = new Rect(24, 806, 354, 44),
        },
        new("StaticText")
        {
            Depth = 3,
            Label = "Continue",
            Rect = new Rect(160, 818, 80, 20),
        },
        new("Cell")
        {
            Depth = 2,
            Label = "Notes",
            Rect = new Rect(0, 520, 402, 120),
        },
        new("StaticText")
        {
            Depth = 3,
            Label = "Notes",
            Rect = new Rect(24, 528, 80, 20),
        },
    ];

    [Fact]
    public void Hides_only_app_nodes_covered_by_the_keyboard_with_no_visible_child_and_hides_nothing_outside_or_without_a_band()
    {
        Assert.Equal(["Brand", "Continue", "Continue"], HiddenNames(s_keyboard, s_form));
        Assert.Empty(HiddenNames(null, s_form));
        Assert.Empty(HiddenNames(new Rect(0, 566, 150, 308), s_form));
    }

    [Fact]
    public void Keeps_an_iOS_node_visible_while_any_of_it_shows_above_the_keyboard_and_hides_an_Android_one_by_its_centre()
    {
        bool Covered(string role, double y, double height) =>
            HiddenNames(
                s_keyboard,
                [
                    s_shop,
                    new(role)
                    {
                        Depth = 1,
                        Label = "Notes",
                        Rect = new Rect(24, y, 354, height),
                    },
                ]
            ).Count == 1;
        Assert.False(Covered("TextView", 400, 474));
        Assert.True(Covered("TextView", 566, 400));
        Assert.True(Covered("TextView", 864, 52));
        Assert.False(Covered("TextView", 874, 52));
        Assert.True(Covered("android.widget.EditText", 400, 474));
    }

    [Fact]
    public void Keeps_an_iOS_node_visible_while_any_of_it_shows_beside_a_floating_keyboard()
    {
        bool Covered(double x, double width) =>
            HiddenNames(
                new Rect(100, 566, 302, 250),
                [
                    s_shop,
                    new("Button")
                    {
                        Depth = 1,
                        Label = "Buy",
                        Rect = new Rect(x, 600, width, 44),
                    },
                ]
            ).Count == 1;
        Assert.False(Covered(24, 354));
        Assert.True(Covered(120, 200));
        Assert.True(Covered(120, 400));
    }

    [Fact]
    public void Keeps_the_keyboards_own_dock_and_the_focused_field_under_it_beside_app_content_it_hides()
    {
        Assert.Equal(
            ["Passwords"],
            HiddenNames(
                new Rect(0, 590, 402, 284),
                [
                    new("Application")
                    {
                        Depth = 0,
                        Label = "Settings",
                        Rect = new Rect(0, 0, 402, 874),
                    },
                    new("Button")
                    {
                        Depth = 1,
                        Label = "Passwords",
                        Rect = new Rect(16, 718, 370, 52),
                    },
                    new("SearchField")
                    {
                        Depth = 1,
                        Label = "Search",
                        Focused = true,
                        Rect = new Rect(26, 789, 344, 28),
                    },
                    new("Keyboard")
                    {
                        Depth = 1,
                        OnKeyboard = true,
                        Rect = new Rect(0, 590, 402, 226),
                    },
                    new("Button")
                    {
                        Depth = 1,
                        Label = "Next keyboard",
                        OnKeyboard = true,
                        Rect = new Rect(8, 805, 68, 68),
                    },
                ]
            )
        );
    }

    private static List<string?> HiddenNames(Rect? keyboard, Node[] nodes) =>
        [
            .. Project(nodes, new ViewportSize(402, 874), keyboard)
                .Index.Where(entry => entry.Node.States?.Hidden == true)
                .Select(entry => entry.Node.Name),
        ];
}
