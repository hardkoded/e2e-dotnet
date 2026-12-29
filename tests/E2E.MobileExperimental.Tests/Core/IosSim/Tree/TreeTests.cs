// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosSim;
using CoreHid = E2E.MobileExperimental.Core.IosSim.Hid;
using ScreenTree = E2E.MobileExperimental.Core.IosSim.Tree;

namespace E2E.MobileExperimental.Tests.Core.IosSim.Tree;

/// <summary>Upstream's <c>ios_sim/tree.rs</c> tests.</summary>
public sealed class TreeTests
{
    private static readonly ViewportSize Screen = new(390, 844);

    private static readonly SnapshotParams All = new() { InteractiveOnly = false };

    private static Element El(uint depth, ushort kind, string label, double[] frame) =>
        new()
        {
            Depth = depth,
            Kind = kind,
            Label = label,
            Frame = Box(frame),
        };

    private static Rect Box(double[] frame) => new(frame[0], frame[1], frame[2], frame[3]);

    private static RawNode Node(ScreenTree tree, string label) => tree.Nodes.First(node => node.Label == label);

    private static List<Element> App() =>
        [El(0, Kinds.Application, "App", [0, 0, 390, 844]), El(1, Kinds.Window, "", [0, 0, 390, 844])];

    private static Point? Tap(ScreenTree tree, string label)
    {
        var at = tree.Nodes.ToList().FindIndex(node => node.Label == label);
        Assert.True(at >= 0, $"no {label}");
        return tree.Nodes[at].Hittable ? tree.Taps[at] : null;
    }

    [Fact]
    public void A_field_is_one_of_a_page_only_inside_its_web_view()
    {
        var elements = App();
        elements.Add(El(2, Kinds.WebView, "", [0, 100, 390, 300]));
        elements.Add(El(3, Kinds.Other, "", [0, 100, 390, 300]));
        elements.Add(El(4, Kinds.TextField, "Coupon", [20, 120, 200, 40]));
        elements.Add(El(2, Kinds.TextField, "Email", [20, 500, 200, 40]));
        Assert.True(ScreenTree.IsFieldOfPage(elements, new Point(100, 140)));
        Assert.False(ScreenTree.IsFieldOfPage(elements, new Point(100, 300)), "beside the field");
        Assert.False(ScreenTree.IsFieldOfPage(elements, new Point(100, 520)), "a field of the app");
    }

    [Fact]
    public void A_type_comes_from_uikit_or_from_the_traits()
    {
        static string Name(ushort automation, ulong traits, string cls) =>
            ScreenTree.Name(ScreenTree.ElementKind(automation, traits, cls));

        Assert.Equal("Application", Name(1, 0, ""));
        Assert.Equal("Button", Name(9, 0, ""));
        Assert.Equal("Alert", Name(3, 1UL << 56, ""));
        Assert.Equal("TextField", Name(0, 1UL << 18, ""));
        Assert.Equal("SecureTextField", Name(0, (1UL << 18) | (1UL << 24), ""));
        Assert.Equal("StaticText", Name(0, 1UL << 6, ""));
        Assert.Equal("Switch", Name(9, 1UL | (1UL << 53), "NSObject"));
        Assert.Equal("Button", Name(9, 1UL | (1UL << 53), "UIButton"));
        Assert.Equal("Button", Name(0, 1UL << 28, "_UIFloatingTabBarItemView"));
        Assert.Equal("Other", Name(0, 0, ""));
        // Content of another process has no name of its own.
        Assert.Equal("Other", Name(8, 0, ""));
        // `kAXLaunchIconTrait`, for which XCTest answers Icon as well.
        Assert.Equal("Icon", Name(0, 1UL << 22, ""));
        Assert.Equal("TabBar", Name(22, 0, ""));
    }

    [Fact]
    public void The_key_that_hides_the_keyboard_is_the_last_one_of_a_docked_ipad_keyboard()
    {
        var pad = new ViewportSize(1032, 1376);
        static Element Key(string identifier, string label, double[] frame) =>
            El(6, Kinds.Key, label, frame) with
            {
                Identifier = identifier,
            };
        var keyboard = El(5, Kinds.Keyboard, "", [0, 1028, 1032, 345]);
        Element[] docked =
        [
            keyboard with
            { },
            Key("Return", "zeilenschalter", [907, 1154, 126, 68]),
            Key("", "Umschalt", [872, 1222, 161, 69]),
            Key("", "Tastatur ausblenden", [932, 1290, 100.5, 68]),
            Key("more", "Zahlen", [832, 1290.5, 100.5, 68]),
        ];
        Assert.Equal(docked[3].Frame.Center(), ScreenTree.HidesKeyboard(docked, pad));
        Element[] floating = [keyboard, Key("", "p", [600, 900, 30, 40]), Key("Return", "return", [560, 1000, 70, 40])];
        Assert.Null(ScreenTree.HidesKeyboard(floating, pad));
        var dismissed = docked.Select(key => key with { Frame = key.Frame with { Y = key.Frame.Y + 400 } }).ToArray();
        Assert.Null(ScreenTree.HidesKeyboard(dismissed, pad));
    }

    [Fact]
    public void The_strip_above_the_keys_of_an_ipad_covers_what_is_under_it_also_while_it_is_empty()
    {
        var pad = new ViewportSize(1032, 1376);
        foreach (var name in ScreenTree.Assistant)
        {
            Element[] shown =
            [
                El(1, Kinds.Window, "", [0, 0, 1032, 1376]),
                El(2, Kinds.Button, "Send", [68, 974, 896, 41]),
                El(1, Kinds.Window, "", [0, 0, 1032, 1376]) with
                {
                    Class = ScreenTree.KeyboardWindow,
                },
                El(2, Kinds.Other, "", [0, 973, 1032, 403]),
                El(3, Kinds.Other, "", [0, 973, 1032, 55]) with
                {
                    Identifier = name,
                },
                El(3, Kinds.Keyboard, "", [0, 1028, 1032, 345]),
            ];
            var tree = ScreenTree.Read(shown, pad, All);
            Assert.Equal(new KeyboardInfo.Visible(new Rect(0, 973, 1032, 400)), tree.Keyboard);
            Assert.False(Node(tree, "Send").Hittable, name);
        }
    }

    [Fact]
    public void The_popover_with_the_digits_of_an_ipad_is_a_keyboard()
    {
        var pad = new ViewportSize(1032, 1376);
        double[] popover = [10, 217, 267, 261];
        Element[] shown =
        [
            El(1, Kinds.Window, "", [0, 0, 1032, 1376]),
            El(2, Kinds.Button, "Continue", [24, 1309, 984, 44]),
            El(1, Kinds.Window, "", [0, 0, 1032, 1376]) with
            {
                Class = ScreenTree.KeyboardWindow,
            },
            El(2, Kinds.Other, "", [0, 0, 1032, 1376]),
            El(3, Kinds.Popover, "", popover),
            El(4, Kinds.Key, "1", [25, 245, 81, 56]),
            El(4, Kinds.Key, "Delete", [187, 413, 81, 56]),
        ];
        var tree = ScreenTree.Read(shown, pad, All);
        Assert.Equal(new KeyboardInfo.Visible(Box(popover)), tree.Keyboard);
        Assert.Equal(
            [(false, true), (true, true)],
            new[] { "Continue", "1" }.Select(label => (Node(tree, label).OnKeyboard, Node(tree, label).Hittable))
        );
        Assert.True(ScreenTree.ShowsNumberPopover(shown, pad));
        // The last key deletes.
        Assert.Null(ScreenTree.HidesKeyboard(shown, pad));
    }

    [Fact]
    public void The_home_screen_of_an_ipad_held_upside_down_is_where_the_user_sees_it()
    {
        var pad = new ViewportSize(1032, 1376);
        Element[] elements =
        [
            El(0, Kinds.Application, "", [0, 0, 1032, 1376]),
            El(3, Kinds.Button, "Allow", [372, 573, 140, 48]),
        ];
        ScreenTree.FaceUser(elements, Orientation.PortraitUpsideDown, pad);
        Assert.Equal(
            [new Rect(0, 0, 1032, 1376), new Rect(520, 755, 140, 48)],
            elements.Select(element => element.Frame)
        );
    }

    [Fact]
    public void A_react_native_value_names_the_role_and_the_state()
    {
        static (string? Role, Checked? Checked, string? Value) Read(string value, ushort kind)
        {
            var element = El(2, kind, "x", [0, 0, 10, 10]) with { Value = value };
            var node = Node(ScreenTree.Read([.. App(), element], Screen, All), "x");
            return (node.RoleDescription, node.Checked, node.Value);
        }

        Assert.Equal(("checkbox", Checked.True, "checkbox, checked"), Read("checkbox, checked", Kinds.Other));
        Assert.Equal(Checked.Mixed, Read("checkbox, mixed", Kinds.Other).Checked);
        Assert.Equal(("tab", null, "tab, expanded"), Read("tab, expanded", Kinds.Other));
        // A button has its role from UIKit, and says its state alone.
        Assert.Equal((null, Checked.True, "checked"), Read("checked", Kinds.Button));
        Assert.Null(Read("Red", Kinds.Button).Checked);
        // What a user typed is no role.
        Assert.Null(Read("menu, checked", Kinds.TextField).Role);
        // Nor is what a native control shows.
        foreach (
            var (value, kind) in new[]
            {
                ("Timer", Kinds.PickerWheel),
                ("Alert", Kinds.Cell),
                ("Checked", Kinds.Cell),
                ("Mixed", Kinds.Image),
            }
        )
        {
            Assert.Equal((null, null, value), Read(value, kind));
        }

        Assert.Equal(
            (Checked.True, Checked.False, (Checked?)null),
            (Read("1", Kinds.Switch).Checked, Read("0", Kinds.Switch).Checked, Read("1", Kinds.Slider).Checked)
        );
    }

    [Fact]
    public void A_password_is_never_in_the_tree()
    {
        var elements = App();
        elements.Add(
            El(2, Kinds.SecureTextField, "PIN", [0, 100, 200, 40]) with
            {
                Value = "••••",
                Traits = 1UL << 24,
            }
        );
        elements.Add(El(2, Kinds.TextField, "Name", [0, 200, 200, 40]) with { Value = "Name", Placeholder = "Name" });
        Assert.True(elements[2].IsFilled());
        Assert.False(elements[3].IsFilled());
        var tree = ScreenTree.Read(elements, Screen, All);
        var pin = Node(tree, "PIN");
        Assert.True(pin.Secure);
        Assert.Null(pin.Value);
        Assert.True(Node(tree, "Name").HintShowing);
    }

    [Fact]
    public void Only_a_node_a_tap_reaches_is_hittable()
    {
        var elements = App();
        elements.Add(El(2, Kinds.NavigationBar, "bar", [0, 47, 390, 54]));
        elements.Add(El(3, Kinds.Button, "back", [16, 47, 44, 44]) with { Address = "0xback" });
        elements.Add(El(2, Kinds.ScrollView, "list", [0, 0, 390, 700]));
        elements.Add(El(3, Kinds.Button, "under the bar", [0, 50, 390, 40]));
        elements.Add(El(3, Kinds.Button, "shown", [0, 300, 390, 40]));
        elements.Add(El(3, Kinds.Button, "scrolled out", [0, 720, 390, 40]));
        elements.Add(El(3, Kinds.Button, "disabled", [0, 400, 390, 40]) with { Traits = 1UL << 8 });
        elements.Add(El(2, Kinds.Button, "back twin", [16, 47, 44, 44]) with { Address = "0xback" });
        elements.Add(El(2, Kinds.Button, "off screen", [400, 300, 44, 44]));
        elements.Add(El(2, Kinds.Button, "no size", [10, 300, 0, 0]));
        // UIKit's floating bars sit in a container as large as the screen.
        elements.Add(El(2, Kinds.Toolbar, "container", [0, 0, 390, 844]));
        var tree = ScreenTree.Read(elements, Screen, All);
        var hittable = tree.Nodes.Where(node => node.Hittable && node.Role == "Button").Select(node => node.Label);
        Assert.Equal(["back", "shown", "back twin"], hittable);
    }

    /// <summary>Frames of a menu picker in a SwiftUI form on iOS 26.5, which opens only by its value on the right.</summary>
    [Fact]
    public void A_tap_goes_where_the_app_says_the_element_takes_it_unless_that_is_covered()
    {
        static Element Picker(ushort kind) =>
            El(2, kind, "Fruit", [20, 185, 350, 34]) with
            {
                Activation = new Point(310, 17),
            };
        static Point? At(ushort kind, params Element[] over) =>
            Tap(ScreenTree.Read([.. App(), Picker(kind), .. over], Screen, All), "Fruit");
        var (value, center) = (new Point(330, 202), new Point(195, 202));
        Assert.Equal(value, At(Kinds.Button));
        Assert.Equal(center, At(Kinds.Button, El(2, Kinds.Popover, "", [300, 150, 90, 100])));
        // The thumb of a slider.
        Assert.Equal(center, At(Kinds.Slider));
    }

    [Fact]
    public void The_words_of_a_link_or_a_heading_of_a_page_are_not_another_one()
    {
        const ulong title = 1UL << TraitBit.Heading;
        const ulong words = 1UL << TraitBit.StaticText;
        const ulong anchor = 1UL << TraitBit.Link;
        var elements = App();
        elements.Add(El(2, Kinds.WebView, "", [0, 100, 390, 600]));
        foreach (
            var (depth, traits, label, y) in new (uint, ulong, string, double)[]
            {
                (3, title, "Title", 120),
                (4, title | words, "Title", 120),
                (3, anchor, "Read more", 200),
                (4, anchor | words, "Read", 200),
                (3, title, "News", 300),
                (4, title | anchor, "News", 300),
                (5, title | anchor | words, "News", 300),
            }
        )
        {
            var kind = ScreenTree.ElementKind(0, traits, "NSObject");
            elements.Add(El(depth, kind, label, [20, y, 200, 30]) with { Traits = traits });
        }

        var tree = ScreenTree.Read(elements, Screen, All);
        var page = tree
            .Nodes.SkipWhile(node => node.Role != "WebView")
            .Skip(1)
            .Select(node => (node.Role, node.Heading));
        Assert.Equal(
            [
                ("Other", true),
                ("StaticText", false),
                ("Link", false),
                ("StaticText", false),
                ("Other", true),
                ("Link", false),
                ("StaticText", false),
            ],
            page
        );
    }

    [Fact]
    public void A_row_that_is_not_laid_out_yet_is_not_where_its_table_starts()
    {
        var elements = App();
        elements.Add(El(2, Kinds.Table, "table", [0, 150, 390, 694]));
        foreach (
            var (cell, label, text) in new (double[], string, double[])[]
            {
                ([20, 200, 350, 70], "shown", [36, 216, 58, 20]),
                ([20, 1012, 350, 70], "below", [0, 150, 65, 20]),
            }
        )
        {
            elements.Add(El(3, Kinds.Cell, "", cell));
            elements.Add(El(4, Kinds.StaticText, label, text));
            elements.Add(El(4, Kinds.Button, $"{label} button", text));
        }

        var labels = ScreenTree.Read(elements, Screen, All).Nodes.Select(node => node.Label).OfType<string>();
        Assert.Equal(["App", "table", "shown", "shown button"], labels);
    }

    [Fact]
    public void A_control_in_front_of_a_list_takes_the_tap_of_the_row_behind_it()
    {
        var list = El(2, Kinds.ScrollView, "list", [0, 0, 390, 761]);
        static Element Row(double[] frame) => El(3, Kinds.Button, "row", frame);
        static Element[] Footer(ushort kind) =>
            [El(2, Kinds.Other, "", [0, 677, 390, 84]), El(3, kind, "Checkout", [0, 685, 390, 76])];
        static Point? Seen(params Element[][] parts) =>
            Tap(ScreenTree.Read([.. App(), .. parts.SelectMany(part => part)], Screen, All), "row");
        Element[] halfCovered = [list, Row([0, 672, 390, 36])];
        // The part above the footer.
        Assert.Equal(new Point(195, 678.5), Seen(halfCovered, Footer(Kinds.Button)));
        // All of it is behind the footer.
        Assert.Null(Seen([list, Row([0, 690, 390, 36])], Footer(Kinds.Button)));
        Element[] SameFrame(string label) =>
            [list, Row([0, 685, 390, 76]), El(2, Kinds.Button, label, [0, 685, 390, 76])];
        // Another control that fills the same frame.
        Assert.Null(Seen(SameFrame("Checkout")));
        // The same control, listed twice.
        Assert.Equal(new Point(195, 723), Seen(SameFrame("row")));
        var holder = El(3, Kinds.Other, "row", [0, 672, 390, 36]);
        Element[] withOwn = [list, holder, El(4, Kinds.Button, "More", [150, 672, 90, 13])];
        // Beside its own button.
        Assert.Equal(new Point(315, 678.5), Seen(withOwn, Footer(Kinds.Button)));

        var center = new Point(195, 690);
        // A view that only holds others.
        Assert.Equal(center, Seen(halfCovered, Footer(Kinds.Other)));
        Element[] cell =
        [
            list,
            El(3, Kinds.Cell, "", [0, 672, 390, 36]),
            El(4, Kinds.ScrollView, "", [0, 672, 390, 36]),
            El(5, Kinds.StaticText, "row", [0, 672, 390, 36]),
            El(4, Kinds.Switch, "Notify", [150, 675, 90, 30]),
        ];
        // A control of the same cell.
        Assert.Equal(center, Seen(cell));
        Element[] inside = [list, Row([0, 672, 390, 36]), El(4, Kinds.Button, "Edit", [150, 675, 90, 30])];
        // A control inside it.
        Assert.Equal(center, Seen(inside));
        var around = El(2, Kinds.Button, "dismiss popup", [0, 0, 390, 844]) with
        {
            Identifier = "PopoverDismissRegion",
        };
        // What dismisses the popover that the list is in.
        Assert.Equal(center, Seen(halfCovered, [around]));
        var above = El(2, Kinds.ScrollView, "", [0, 0, 390, 600]);
        // A row that another list hides.
        Assert.Equal(center, Seen(halfCovered, [above, El(3, Kinds.Button, "scrolled out", [0, 680, 390, 40])]));
    }

    /// <summary>Frames of the first screen of Settings on an iPhone 17 Pro with iOS 27.</summary>
    [Fact]
    public void A_tap_stays_clear_of_what_a_floating_search_bar_takes_beyond_its_frame()
    {
        var phone = new ViewportSize(402, 874);
        double[] full = [0, 0, 402, 874];
        Point? Seen(double y, double[] bar, ushort kind)
        {
            Element[] elements =
            [
                El(0, Kinds.Application, "Settings", full),
                El(1, Kinds.Window, "", full),
                El(2, Kinds.CollectionView, "", full),
                El(3, Kinds.Cell, "General", [16, y, 370, 52]),
                El(2, Kinds.Toolbar, "", full),
                El(3, Kinds.Other, "", [0, 62, 0, 0]),
                El(4, Kinds.Other, "", bar),
                El(5, kind, "Search", [bar[0], bar[1] + 10, bar[2], 28]),
            ];
            return Tap(ScreenTree.Read(elements, phone, All), "General");
        }

        double[] floating = [28, 798, 346, 48];
        Assert.Equal(new Point(201, 761.5), Seen(755, floating, Kinds.SearchField));
        // Clear of the bar.
        Assert.Equal(new Point(201, 726), Seen(700, floating, Kinds.SearchField));
        // No part of it is clear.
        Assert.Null(Seen(766, floating, Kinds.SearchField));
        // A toolbar without a search field.
        Assert.Equal(new Point(201, 781), Seen(755, floating, Kinds.Button));
        // A bar that does not float.
        Assert.Equal(new Point(201, 781), Seen(755, [0, 798, 402, 76], Kinds.SearchField));
    }

    /// <summary>Frames and classes of New Contact in Contacts on iOS 27: a sheet over a list, whose own bar is where the sheet's is.</summary>
    [Fact]
    public void A_sheet_is_in_front_of_the_bars_of_the_screen_behind_it()
    {
        double[] full = [0, 0, 390, 844];
        double[] sheet = [0, 47, 390, 797];
        static Element Of(string cls, Element element) => element with { Class = cls };
        var elements = App();
        elements.AddRange([
            Of(ScreenTree.Presentation, El(2, Kinds.Other, "", full)),
            Of(ScreenTree.Presented, El(3, Kinds.Other, "", full)),
            El(4, Kinds.NavigationBar, "Contacts", [0, 47, 390, 54]),
            El(5, Kinds.Button, "Back", [16, 47, 44, 44]),
            El(4, Kinds.CollectionView, "", full),
            El(5, Kinds.Button, "Kate Bell", [2, 242, 372, 65]),
            Of(ScreenTree.Presentation, El(2, Kinds.Other, "", full)),
            El(3, Kinds.Other, "dimming", [-390, -844, 1170, 2532]),
            Of(ScreenTree.Presented, El(3, Kinds.Other, "", sheet)),
            El(4, Kinds.Button, "Sheet Grabber", [145, 43, 100, 24]),
            El(4, Kinds.Other, "", sheet),
            El(5, Kinds.NavigationBar, "New Contact", [0, 63, 390, 54]),
            El(6, Kinds.Button, "close", [20, 67, 36, 36]),
            El(6, Kinds.Button, "Done", [334, 67, 36, 36]),
            El(5, Kinds.Other, "", sheet),
            El(6, Kinds.Table, "", sheet),
            El(7, Kinds.Button, "add address", [16, 63, 358, 51]),
            El(7, Kinds.Button, "add date", [2, 242, 372, 65]),
            // Empty, and behind the navigation bar.
            El(6, Kinds.Toolbar, "Toolbar", [0, 68, 390, 48]),
        ]);
        static List<string> Hittable(IReadOnlyList<Element> elements) =>
            [
                .. ScreenTree
                    .Read(elements, Screen, All)
                    .Nodes.Where(node => node.Hittable && node.Role == "Button")
                    .Select(node => node.Label)
                    .OfType<string>(),
            ];
        Assert.Equal(["Sheet Grabber", "close", "Done", "add date"], Hittable(elements));
        // Without the sheet the list is in front again.
        Assert.Equal(["Back", "Kate Bell"], Hittable(elements[..8]));
        // A window over the app may let touches through, so its views hide nothing in the window before.
        Element[] overlay =
        [
            El(1, Kinds.Window, "", full),
            Of(ScreenTree.Presentation, El(2, Kinds.Other, "", full)),
            Of(ScreenTree.Presented, El(3, Kinds.Other, "", full)),
        ];
        Assert.Equal(["Back", "Kate Bell"], Hittable([.. elements[..8], .. overlay]));
        // The poster on a contact's card is a scene of its own, with the same views as a sheet.
        Element[] poster =
        [
            Of("_UIScenePresentationView", El(5, Kinds.Other, "", full)),
            Of(ScreenTree.Presentation, El(6, Kinds.Other, "", full)),
            Of(ScreenTree.Presented, El(7, Kinds.Other, "", full)),
        ];
        Assert.Equal(["Back", "Kate Bell"], Hittable([.. elements[..8], .. poster]));
        // A sheet of half the height leaves what it does not reach, and has its content further down.
        foreach (var element in elements.Skip(10))
        {
            element.Frame = element.Frame with { Y = element.Frame.Y + 375 };
        }

        Assert.Contains("Kate Bell", Hittable(elements));
    }

    /// <summary>Frames and classes of Bluesky on iOS 26.2, whose composer is a sheet that was just closed.</summary>
    [Fact]
    public void A_sheet_that_goes_away_keeps_the_touches_until_its_presentation_is_gone()
    {
        double[] full = [0, 0, 402, 874];
        static Element Of(string cls, Element element) => element with { Class = cls };
        var elements = App();
        elements.AddRange([
            Of(ScreenTree.Presentation, El(2, Kinds.Other, "", full)),
            Of(ScreenTree.Presented, El(3, Kinds.Other, "", full)),
            El(4, Kinds.Button, "Sign out", [380, 120, 6, 6]),
            Of(ScreenTree.Presentation, El(2, Kinds.Other, "", full)),
            Of(ScreenTree.Dimming, El(3, Kinds.Other, "", [-402, -874, 1206, 2622])),
            Of(ScreenTree.Presented, El(3, Kinds.Other, "", [0, 874, 402, 812])),
            El(4, Kinds.Button, "Publish", [310, 882, 76, 34]),
        ]);
        static bool Hittable(IReadOnlyList<Element> elements) =>
            Node(ScreenTree.Read(elements, Screen, All), "Sign out").Hittable;
        Assert.False(Hittable(elements), "the sheet left, and what held it did not");
        Assert.False(Hittable(elements[..6]), "a full screen that dims nothing");
        Assert.True(Hittable(elements[..5]));
        // A tab bar controller holds the screen of its tab in a view of the same class, after the bar.
        Element[] tabs =
        [
            El(2, Kinds.Other, "", full),
            El(3, Kinds.Button, "Sign out", [0, 791, 402, 83]),
            Of(ScreenTree.Presentation, El(3, Kinds.Other, "", full)),
        ];
        Assert.True(Hittable([.. App(), .. tabs]));
    }

    [Fact]
    public void Touches_are_dropped_while_a_view_controller_comes_or_goes_but_not_while_a_tab_does()
    {
        static Element Part(uint depth, string cls) =>
            El(depth, Kinds.Other, "", [0, 0, 1032, 1376]) with
            {
                Class = cls,
                InTransition = true,
            };
        static Element Window() => Part(1, "UIWindow") with { };
        static List<Element> Of(params Element[] parts) =>
            [
                Part(0, "UIApplication"),
                Window() with
                {
                    Kind = Kinds.Window,
                },
                Part(2, ScreenTree.Presentation),
                .. parts,
            ];
        static Element[] Switches() =>
            [Part(6, ScreenTree.Tabs), Part(6, ScreenTree.Presentation), Part(7, "UINavigationTransitionView")];
        Assert.False(ScreenTree.DropsTouches(Of(Switches())));
        Assert.True(ScreenTree.DropsTouches(Of([.. Switches(), Part(8, ScreenTree.Pushed)])), "pushed in a tab");
        Assert.True(
            ScreenTree.DropsTouches(Of([.. Switches(), Part(2, ScreenTree.Presentation)])),
            "presented over the tabs"
        );
        Assert.True(ScreenTree.DropsTouches(Of()), "no tabs");
        var settled = Of(Part(2, ScreenTree.Presentation)).Select(part => part with { InTransition = false }).ToList();
        Assert.False(ScreenTree.DropsTouches(settled));
    }

    /// <summary>Frames and classes of a popover on an iPad, on iOS 26.5.</summary>
    [Fact]
    public void A_popover_takes_the_taps_around_it()
    {
        var pad = new ViewportSize(1032, 1376);
        double[] full = [0, 0, 1032, 1376];
        static Element Of(string cls, Element element) => element with { Class = cls };
        Element[] elements =
        [
            El(1, Kinds.Window, "", full),
            Of(ScreenTree.Presentation, El(2, Kinds.Other, "", full)),
            El(3, Kinds.Button, "Behind", [490, 268, 53, 21]),
            Of(ScreenTree.Presentation, El(2, Kinds.Other, "", full)),
            El(3, Kinds.Other, "dismiss popup", full) with
            {
                Identifier = ScreenTree.AroundPopover,
            },
            El(3, Kinds.Popover, "", [423, 88, 186, 136]),
            El(4, Kinds.Button, "Pop action", [476, 151, 81, 21]),
        ];
        bool Hittable(IReadOnlyList<Element> shown, string label) =>
            Node(ScreenTree.Read(shown, pad, All), label).Hittable;
        Assert.True(Hittable(elements, "Pop action"));
        Assert.True(Hittable(elements, "dismiss popup"));
        Assert.False(Hittable(elements, "Behind"));
        Assert.True(Hittable(elements[..3], "Behind"));
    }

    /// <summary>Frames and classes of a menu that a button opened, on iOS 26.5.</summary>
    [Fact]
    public void A_menu_has_each_item_once_and_takes_the_taps_around_it()
    {
        static Element Of(string cls, Element element) => element with { Class = cls };
        Element[] elements =
        [
            El(2, Kinds.Button, "Behind", [139, 363, 125, 80]),
            Of("UIKit._UIMorphAnimationContainerView", El(2, Kinds.Other, "", [0, 0, 390, 844])),
            Of(ScreenTree.Morph, El(3, Kinds.Other, "", [76, 110, 250, 272])),
            Of("UIAccessibilityElement", El(4, Kinds.Other, "Copy", [76, 120, 250, 42])),
            Of(ScreenTree.Menu, El(2, Kinds.Other, "", [0, 0, 390, 844])),
            El(3, Kinds.Button, "Copy", [76, 120, 250, 42]),
        ];
        var tree = ScreenTree.Read([.. App(), .. elements], Screen, All);
        // A tap around the menu dismisses it.
        Assert.True(Node(tree, "Copy").Hittable);
        Assert.False(Node(tree, "Behind").Hittable);
        Assert.Equal(["Button"], tree.Nodes.Where(node => node.Label == "Copy").Select(node => node.Role));
    }

    /// <summary>Frames of the home screen of Bluesky on iOS 26.2, and of General in Settings.</summary>
    [Fact]
    public void A_navigation_bar_covers_the_rows_under_it_only_when_it_shows_something()
    {
        double[] header = [0, 62, 390, 54];
        var elements = App();
        elements.Add(El(2, Kinds.NavigationBar, "", header));
        elements.Add(El(3, Kinds.Other, "", [0, 0, 0, 0]));
        elements.Add(El(2, Kinds.Button, "Open drawer menu", [13, 67.7, 33, 33]));
        Assert.True(Node(ScreenTree.Read(elements, Screen, All), "Open drawer menu").Hittable);
        foreach (
            var shown in new[]
            {
                El(3, Kinds.Button, "Settings", [16, 62, 44, 44]),
                El(3, Kinds.StaticText, "General", [170, 73.7, 62, 20.7]),
            }
        )
        {
            elements[3] = shown;
            Assert.False(
                Node(ScreenTree.Read(elements, Screen, All), "Open drawer menu").Hittable,
                $"{elements[3].Label} is on the bar"
            );
        }
    }

    /// <summary>Frames and classes of an iPad Air on iOS 26.5, with a screen pushed in a tab of Router Tester.</summary>
    [Fact]
    public void A_floating_tab_bar_is_in_front_of_the_navigation_bar_it_shares_the_top_with()
    {
        var tablet = new ViewportSize(1024, 1366);
        double[] full = [0, 0, 1024, 1366];
        static Element Of(string cls, Element element) => element with { Class = cls };
        Element[] elements =
        [
            El(0, Kinds.Application, "Router Tester", full),
            El(1, Kinds.Window, "", full),
            Of("_UIFloatingTabBar", El(2, Kinds.Other, "", [0, 32, 1024, 44])),
            Of("_UIFloatingTabBarItemCell", El(3, Kinds.Cell, "Home", [429.25, 36, 78.5, 36])),
            El(2, Kinds.NavigationBar, "Library details", [0, 32, 1024, 100]),
            El(3, Kinds.Button, "Library root", [10, 32, 143, 44]),
            El(2, Kinds.ScrollView, "", full),
            El(3, Kinds.Cell, "Row", [0, 80, 1024, 44]),
        ];
        var tree = ScreenTree.Read(elements, tablet, All);
        Assert.Equal(
            [true, true, false],
            new[] { "Home", "Library root", "Row" }.Select(label => Node(tree, label).Hittable)
        );

        Element Window() => El(1, Kinds.Window, "", full);
        Element Presentation() => Of(ScreenTree.Presentation, El(2, Kinds.Other, "", full));
        Element[][] overs =
        [
            [Presentation()],
            [Window(), Presentation()],
            [Window()],
        ];
        foreach (var over in overs)
        {
            Element[] bar =
            [
                El(3, Kinds.NavigationBar, "Over it", [0, 32, 1024, 100]),
                El(4, Kinds.Button, "Done", [900, 36, 80, 36]),
            ];
            var covered = ScreenTree.Read([.. elements, .. over, .. bar], tablet, All);
            Assert.Equal([false, true], new[] { "Home", "Done" }.Select(label => Node(covered, label).Hittable));
        }
    }

    /// <summary>Frames and classes of an iPad Air on iOS 26.5, with the split view of Expo Router.</summary>
    [Fact]
    public void A_navigation_bar_in_a_split_view_covers_nothing_in_the_columns_that_float_over_its_own()
    {
        var tablet = new ViewportSize(1024, 1366);
        double[] full = [0, 0, 1024, 1366];
        static Element Column(double[] frame) =>
            El(2, Kinds.Other, "", frame) with
            {
                Class = "_UISplitViewControllerAdaptiveColumnView",
            };
        Element[] elements =
        [
            El(0, Kinds.Application, "Router Tester", full),
            El(1, Kinds.Window, "", full),
            Column([10, 32, 320, 1324]),
            El(3, Kinds.NavigationBar, "Sidebar", [10, 32, 320, 54]),
            El(4, Kinds.Button, "Hide Sidebar", [272, 36, 54, 36]),
            El(3, Kinds.Cell, "Sidebar row", [30, 40, 280, 38]),
            Column(full),
            El(3, Kinds.NavigationBar, "Detail", [0, 32, 1024, 54]),
            El(4, Kinds.StaticText, "Detail", [659, 44, 46, 21]),
            El(3, Kinds.Cell, "Detail row", [350, 54, 654, 17]),
        ];
        var tree = ScreenTree.Read(elements, tablet, All);
        Assert.Equal(
            [true, false, false],
            new[] { "Hide Sidebar", "Sidebar row", "Detail row" }.Select(label => Node(tree, label).Hittable)
        );
    }

    [Fact]
    public void A_push_shows_by_the_view_that_a_navigation_controller_holds()
    {
        double[] full = [0, 0, 390, 844];
        static Element At(string address, string cls, Element element) =>
            element with
            {
                Address = address,
                Class = cls,
            };
        var holder = At("holder", ScreenTree.ControllerHolder, El(2, Kinds.Other, "", full));
        // The first screen has a navigation controller of its own.
        Element[] first =
        [
            At("first", "UIView", El(3, Kinds.Other, "", full)),
            At("inner", ScreenTree.ControllerHolder, El(4, Kinds.Other, "", full)),
            At("tab", "UIView", El(5, Kinds.Other, "", full)),
        ];
        Element[] second =
        [
            At("second", "UIView", El(3, Kinds.Other, "", full)),
            At("button", "UIButton", El(4, Kinds.Button, "Continue", full)),
        ];
        IEnumerable<string> Screens(params Element[] views) =>
            ScreenTree
                .Read([.. App(), holder, .. views], Screen, All)
                .Nodes.Select(node => node.WindowId)
                .OfType<string>();
        Assert.Equal(["first", "tab"], Screens(first));
        Assert.Equal(["first", "tab", "second"], Screens([.. first, .. second]));
        Assert.Equal(["second"], Screens(second));
    }

    [Fact]
    public void A_sheet_that_only_authenticates_has_nothing_to_press()
    {
        double[] all = [0, 0, 390, 844];
        List<Element> elements =
        [
            El(0, Kinds.Application, "", all),
            El(1, Kinds.Other, "", all) with
            {
                Identifier = "authentication_ui",
            },
            El(2, Kinds.StaticText, "Face ID", all),
        ];
        Assert.True(ScreenTree.OnlyAuthenticates(elements));
        elements.Add(El(2, Kinds.Button, "Try Face ID Again", all));
        Assert.False(ScreenTree.OnlyAuthenticates(elements));
        Assert.False(ScreenTree.OnlyAuthenticates(elements[..1]));
    }

    [Fact]
    public void What_is_off_the_screen_is_left_out()
    {
        var elements = App();
        elements.Add(El(2, Kinds.ScrollView, "list", [0, 100, 390, 500]));
        elements.Add(El(3, Kinds.Other, "content", [0, -900, 390, 9000]));
        elements.Add(El(4, Kinds.Button, "scrolled past", [0, 40, 390, 56]));
        elements.Add(El(4, Kinds.Button, "cut by the edge", [0, 580, 390, 56]));
        elements.Add(El(4, Kinds.Button, "rendered ahead", [0, 640, 390, 56]));
        elements.Add(El(5, Kinds.Other, "of no size, ahead", [0, 0, 0, 0]));
        elements.Add(El(2, Kinds.Other, "of no size, here", [0, 0, 0, 0]));
        elements.Add(El(2, Kinds.Other, "moved out", [0, 900, 390, 50]));
        elements.Add(El(3, Kinds.Button, "hangs over", [0, 800, 390, 150]));
        var tree = ScreenTree.Read(elements, Screen, All);
        Assert.Equal(
            ["App", "list", "content", "cut by the edge", "of no size, here", "moved out", "hangs over"],
            tree.Nodes.Select(node => node.Label).OfType<string>()
        );
        Assert.False(tree.Truncated);
        Assert.True(Node(tree, "list").HiddenAbove);
        Assert.True(Node(tree, "list").HiddenBelow);
    }

    [Fact]
    public void An_alert_takes_every_touch_until_it_is_answered()
    {
        var elements = App();
        elements.Add(El(2, Kinds.Button, "behind", [0, 700, 390, 40]));
        elements.Add(El(2, Kinds.Alert, "Open?", [50, 300, 290, 200]));
        elements.Add(El(3, Kinds.Button, "Cancel", [60, 440, 130, 44]));
        elements.Add(El(3, Kinds.Button, "Open", [200, 440, 130, 44]));
        elements.Add(El(2, Kinds.Button, "Open", [200, 440, 130, 44]));
        var tree = ScreenTree.Read(elements, Screen, All);
        Assert.False(Node(tree, "behind").Hittable);
        Assert.Equal(2, tree.Nodes.Count(node => node.Hittable && node.Label == "Open"));
    }

    [Fact]
    public void A_keyboard_covers_what_is_behind_it_only_while_it_is_on_screen()
    {
        static ScreenTree With(double y)
        {
            var elements = App();
            elements.Add(El(2, Kinds.Button, "submit", [0, 700, 390, 40]));
            elements.Add(El(1, Kinds.Window, "", [0, 0, 390, 844]) with { Class = ScreenTree.KeyboardWindow });
            elements.Add(El(2, Kinds.Other, "holder", [0, 0, 390, 844]));
            elements.Add(El(3, Kinds.Keyboard, "", [0, y, 390, 227]));
            elements.Add(El(4, Kinds.Key, "a", [5, y + 5, 30, 50]));
            elements.Add(El(3, Kinds.Button, "Dictate", [313, y + 216, 68, 69]));
            return ScreenTree.Read(elements, Screen, All);
        }

        var shown = With(559);
        Assert.Equal(new KeyboardInfo.Visible(new Rect(0, 559, 390, 285)), shown.Keyboard);
        Assert.False(Node(shown, "submit").Hittable);
        Assert.True(Node(shown, "a").Hittable);
        Assert.True(Node(shown, "Dictate").OnKeyboard);
        Assert.False(Node(shown, "submit").OnKeyboard);
        Assert.False(Node(shown, "holder").OnKeyboard, "a list above the keys can still be swiped");
        var gone = With(888);
        Assert.Equal(new KeyboardInfo.Absent(), gone.Keyboard);
        Assert.True(Node(gone, "submit").Hittable);
    }

    [Fact]
    public void A_keyboard_that_was_dismissed_is_hidden_whichever_way_the_device_is_turned()
    {
        var sideways = new ViewportSize(844, 390);
        static bool Shown(double y, ViewportSize viewport)
        {
            Element[] elements =
            [
                El(0, Kinds.Application, "App", [0, 0, 844, 390]),
                El(2, Kinds.Keyboard, "", [75, y, 694, 180]),
            ];
            var snapshot = ScreenTree.Read(elements, viewport, All).Keyboard is KeyboardInfo.Visible;
            // Both answer alike.
            Assert.Equal(snapshot, ScreenTree.ShowsKeyboard(elements, viewport));
            return snapshot;
        }

        Assert.True(Shown(210, sideways));
        // It waits just below the screen, whose longer side would still hold it.
        Assert.False(Shown(390, sideways));
        Assert.False(Shown(844, Screen));
    }

    /// <summary>
    /// Frames of a permission prompt on an iPhone held in landscape. Turning the device once more leaves the windows of
    /// SpringBoard upright and turns only the application.
    /// </summary>
    [Fact]
    public void A_system_alert_is_where_the_user_sees_it_in_landscape()
    {
        const ushort window = 0;
        static Element[] Alert(double[] application) =>
            [
                El(0, Kinds.Application, "SpringBoard", application),
                El(1, window, "", [0, 0, 1170, 2532]),
                El(1, window, "", [0, 0, 390, 844]),
                El(2, Kinds.Alert, "Allow “Maps” to use your location?", [29, 262, 353, 320]),
                El(3, Kinds.Button, "Allow Once", [100, 278, 48, 288]),
                El(3, Kinds.Button, "Don’t Allow", [45, 278, 48, 288]),
            ];
        double[] upright = [0, 0, 390, 844];
        double[] sideways = [0, 0, 844, 390];
        foreach (var application in new[] { upright, sideways })
        {
            foreach (
                var (orientation, frame) in new[]
                {
                    (Orientation.LandscapeLeft, new Rect(262, 8, 320, 353)),
                    (Orientation.LandscapeRight, new Rect(262, 29, 320, 353)),
                }
            )
            {
                var elements = Alert(application);
                ScreenTree.FaceUser(elements, orientation, Screen);
                Assert.Equal(new Rect(0, 0, 844, 390), elements[0].Frame);
                Assert.Equal(frame, elements[3].Frame);
                var button = ScreenTree.AlertButton(elements, AlertAction.Dismiss);
                Assert.NotNull(button);
                var drawn = Alert(application)[5].Frame.Center();
                // The finger lands where it is drawn.
                Assert.Equal(drawn, CoreHid.Upright(button.Frame.Center(), orientation, Screen));
                var viewport = new ViewportSize(Screen.Height, Screen.Width);
                Assert.True(Node(ScreenTree.Read(elements, viewport, All), "Don’t Allow").Hittable);
            }
        }

        var heldUpright = Alert(upright);
        ScreenTree.FaceUser(heldUpright, Orientation.Portrait, Screen);
        Assert.Equal(Alert(upright)[3].Frame, heldUpright[3].Frame);
    }

    [Fact]
    public void A_window_of_the_home_screen_that_turned_already_stays_beside_one_that_did_not()
    {
        Element[] elements =
        [
            El(0, Kinds.Application, "SpringBoard", [0, 0, 844, 390]),
            El(1, 0, "", [0, 0, 844, 390]),
            El(2, Kinds.Button, "Icon", [400, 300, 100, 44]),
            El(1, 0, "", [0, 0, 390, 844]),
            // A window that does not fill the screen is listed as the one before it.
            El(1, 0, "", [0, 0, 390, 50]),
        ];
        ScreenTree.FaceUser(elements, Orientation.LandscapeLeft, Screen);
        Assert.Equal(new Rect(400, 300, 100, 44), elements[2].Frame);
        Assert.Equal(new Rect(0, 0, 50, 390), elements[4].Frame);
    }

    [Fact]
    public void An_alert_with_the_same_buttons_that_asks_something_else_is_another_one()
    {
        static List<Element> Asks(string title) =>
            [
                .. App(),
                El(2, Kinds.Alert, title, [50, 300, 290, 200]),
                El(3, Kinds.Button, "Don’t Allow", [60, 440, 130, 44]),
            ];
        var camera = Asks("“App” Would Like to Access the Camera");
        Assert.True(ScreenTree.SameAlert(camera, Asks("“App” Would Like to Access the Camera")));
        Assert.False(ScreenTree.SameAlert(Asks("“App” Would Like to Access the Microphone"), camera));
        Assert.False(ScreenTree.SameAlert(App(), camera));
        Assert.False(ScreenTree.SameAlert(App(), App()));
        var button = ScreenTree.AlertButton(camera, AlertAction.Dismiss);
        Assert.NotNull(button);
        var moved = camera.Select(element => element with { }).ToList();
        moved[3].Frame = moved[3].Frame with { Y = moved[3].Frame.Y + 40 };
        Assert.Equal(moved[3], ScreenTree.SameButton(moved, camera, button));
        // It came up while the first one settled.
        Assert.Null(ScreenTree.SameButton(Asks("“App” Would Like to Access the Microphone"), camera, button));
    }

    [Fact]
    public void Only_the_question_whether_to_open_a_link_is_answered_in_any_language()
    {
        var german = new LinkPrompt("In „%@“ öffnen?", "Die App „%@“ möchte „%@“ öffnen", "Öffnen");
        LinkPrompt[] prompts = [german, LinkPrompt.English()];
        string? Answered(string title, string cancel, string open)
        {
            var elements = App();
            elements.Add(El(2, Kinds.Alert, title, [50, 300, 290, 200]));
            elements.Add(El(3, Kinds.Button, cancel, [60, 440, 130, 44]));
            elements.Add(El(3, Kinds.Button, open, [200, 440, 130, 44]));
            return ScreenTree.LinkButton(elements, prompts)?.Label;
        }

        Assert.Equal("Open", Answered("Open in “Bench”?", "Cancel", "Open"));
        Assert.Equal("Öffnen", Answered("In „Bench“ öffnen?", "Abbrechen", "Öffnen"));
        Assert.Equal("Open", Answered("“Safari” wants to open “Bench”", "Cancel", "Open"));
        Assert.Null(Answered("“Bench” Would Like to Send You Notifications", "Don’t Allow", "Allow"));
        Assert.Null(Answered("„Bench“ möchte dir Mitteilungen senden", "Nicht erlauben", "Erlauben"));
        Assert.Null(Answered("Allow “Bench” to paste?", "Don’t Allow Paste", "Allow Paste"));
        Assert.Null(Answered("Open in “”?", "Cancel", "Open"));
        Assert.Null(Answered("Open in “Bench”?", "Cancel", "Allow"));
    }

    [Fact]
    public void A_scroller_tells_what_it_hides()
    {
        static (bool Above, bool Below) Read(params Element[] parts)
        {
            var list = El(2, Kinds.ScrollView, "list", [0, 100, 390, 500]);
            var tree = ScreenTree.Read([.. App(), list, .. parts], Screen, All);
            Assert.All(tree.Nodes, node => Assert.NotEqual(ScreenTree.ScrollIndicator, node.Subrole));
            var shown = Node(tree, "list");
            return (shown.HiddenAbove, shown.HiddenBelow);
        }

        static Element Indicator(string label, string value) =>
            El(3, Kinds.Other, label, [357, 100, 30, 500]) with
            {
                Class = ScreenTree.ScrollIndicator,
                Value = value,
            };

        Assert.Equal((false, true), Read(Indicator("Vertical scroll bar, 3 pages", "0%")));
        Assert.Equal((true, true), Read(Indicator("Vertical scroll bar, 3 pages", "40%")));
        Assert.Equal((true, false), Read(Indicator("Vertical scroll bar, 3 pages", "100%")));
        Assert.Equal((false, false), Read(Indicator("Vertical scroll bar, 1 page", "0%")));
        Assert.Equal(
            (true, false),
            Read(El(3, Kinds.Button, "above", [0, 40, 390, 50]), El(3, Kinds.Button, "shown", [0, 200, 390, 50]))
        );
        // A list that is turned over says 0% at its bottom.
        static Element Row(double y) => El(3, Kinds.Button, "row", [0, y, 390, 50]);
        static (bool, bool) Turned(string value, double y) =>
            Read(Row(300), Row(y), Indicator("Vertical scroll bar, 3 pages", value));
        Assert.Equal(
            [(true, false), (true, true), (false, true)],
            new[] { Turned("0%", 20), Turned("40%", 20), Turned("100%", 700) }
        );
        Assert.Equal([(false, true), (true, false)], new[] { Turned("0%", 700), Turned("100%", 20) });
        // A list in the scroller keeps its own rows above both.
        Assert.Equal(
            (false, true),
            Read(
                El(3, Kinds.ScrollView, "inner", [0, 100, 390, 200]),
                El(4, Kinds.Button, "row", [0, 20, 390, 50]),
                Indicator("Vertical scroll bar, 3 pages", "0%")
            )
        );
        // The next card of a carousel is beside the screen, not below it.
        Assert.Equal((false, false), Read(El(3, Kinds.Button, "card", [400, 700, 300, 50])));
    }

    [Fact]
    public void Leaving_out_layout_keeps_each_control_under_its_nearest_kept_ancestor()
    {
        var elements = App();
        elements.Add(El(2, Kinds.ScrollView, "list", [0, 0, 390, 844]));
        elements.Add(El(3, Kinds.Other, "", [0, 0, 390, 100]));
        elements.Add(El(4, Kinds.Button, "deep", [0, 0, 390, 50]));
        elements.Add(El(2, Kinds.Other, "", [0, 0, 390, 100]));
        elements.Add(El(3, Kinds.Button, "beside", [0, 0, 390, 50]));
        var tree = ScreenTree.Read(elements, Screen, All with { InteractiveOnly = true });
        Assert.Equal(
            [(0u, 0u, "App"), (1u, 1u, "list"), (2u, 2u, "deep"), (3u, 1u, "beside")],
            tree.Nodes.Select(node => (node.Index, node.Depth, node.Label ?? ""))
        );
        static bool Kept(ushort kind) => ScreenTree.IsInteractive(El(2, kind, "", [0, 0, 10, 10]));
        ushort[] dropped =
        [
            Kinds.Any,
            Kinds.Group,
            Kinds.StatusBar,
            Kinds.PageIndicator,
            Kinds.ProgressIndicator,
            Kinds.ActivityIndicator,
            Kinds.Image,
            Kinds.StaticText,
            Kinds.Remote,
        ];
        Assert.DoesNotContain(dropped, Kept);
        ushort[] interactive =
        [
            Kinds.Icon,
            Kinds.TabBar,
            Kinds.Link,
            Kinds.PickerWheel,
            (ushort)ElementType.TableColumn,
            (ushort)ElementType.Splitter,
        ];
        Assert.All(interactive, kind => Assert.True(Kept(kind)));
        var cut = ScreenTree.Read(elements, Screen, All with { MaxDepth = 2 });
        Assert.True(cut.Truncated);
        Assert.All(cut.Nodes, node => Assert.True(node.Depth <= 2));
        Assert.False(tree.Truncated);
    }

    [Fact]
    public void An_alert_is_answered_by_name_and_else_by_place()
    {
        static string? Answer(AlertAction action, params (string Label, double[] Frame)[] buttons)
        {
            var elements = App();
            elements.Add(El(2, Kinds.Alert, "Allow?", [50, 300, 290, 200]));
            elements.AddRange(buttons.Select(button => El(3, Kinds.Button, button.Label, button.Frame)));
            return ScreenTree.AlertButton(elements, action)?.Label;
        }

        double[] left = [60, 440, 130, 44];
        double[] right = [200, 440, 130, 44];
        (string, double[])[] row = [("Abbrechen", left), ("Öffnen", right)];
        Assert.Equal("Öffnen", Answer(AlertAction.Accept, row));
        Assert.Equal("Abbrechen", Answer(AlertAction.Dismiss, row));
        (string, double[])[] stack =
        [
            ("Allow Once", [60, 340, 270, 44]),
            ("Allow While Using App", [60, 390, 270, 44]),
            ("Don’t Allow", [60, 440, 270, 44]),
        ];
        Assert.Equal("Allow While Using App", Answer(AlertAction.Accept, stack));
        Assert.Equal("Don’t Allow", Answer(AlertAction.Dismiss, stack));
        // A label that says no leaves the other one, wherever it is.
        (string, double[])[] paste = [("Allow Paste", left), ("Don’t Allow Paste", right)];
        Assert.Equal("Allow Paste", Answer(AlertAction.Accept, paste));
        // The only button does both.
        Assert.Equal("OK", Answer(AlertAction.Dismiss, ("OK", left)));
        Assert.Null(ScreenTree.AlertButton(App(), AlertAction.Accept));
    }

    [Fact]
    public void A_bar_button_of_another_name_covers_the_one_behind_it()
    {
        var elements = App();
        elements.Add(El(2, Kinds.Button, "Save", [16, 47, 44, 44]));
        elements.Add(El(2, Kinds.NavigationBar, "", [0, 47, 390, 44]));
        elements.Add(El(3, Kinds.Button, "Cancel", [16, 47, 44, 44]));
        var tree = ScreenTree.Read(elements, Screen, All);
        var save = tree.Nodes.First(node => node.Label == "Save");
        Assert.False(
            save.Hittable,
            "a bar button with a different label and the same frame covers the button behind it"
        );
    }
}
