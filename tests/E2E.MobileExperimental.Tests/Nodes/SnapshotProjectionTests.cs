// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.Helpers.ScreenHelpers;
using Rect = E2E.MobileExperimental.Core.Rect;
using Subject = E2E.MobileExperimental.Nodes;
using ViewportSize = E2E.MobileExperimental.Core.ViewportSize;

namespace E2E.MobileExperimental.Tests.Nodes;

/// <summary><c>describe('snapshot projection')</c> of <c>packages/mobile-experimental/tests/unit/nodes.test.ts</c>.</summary>
public sealed class SnapshotProjectionTests
{
    [Fact]
    public void Rebuilds_the_tree_from_depth_and_keeps_document_order_in_the_index()
    {
        var projected = Project(SettingsNodes);
        var root = Assert.Single(projected.Roots);
        Assert.Equal("Settings", root.Name);
        Assert.Equal(
            ["General", "About", "Airplane Mode", "Search", "Password", "Hidden", "Scroller"],
            root.Children!.Select(child => child.Name)
        );
        Assert.Equal("Back", root.Children![0].Children![0].Name);
        Assert.Equal(
            Enumerable.Range(1, SettingsNodes.Count).Select(i => $"n{i}"),
            projected.Index.Select(entry => entry.Id)
        );
        Assert.Equal("navigation-bar", projected.Index[2].Parent!.Kind);
    }

    [Fact]
    public void Gives_a_node_as_parent_the_nearest_one_before_it_that_is_less_deep()
    {
        var roots = Project([
            new("Window") { Depth = 0 },
            new("Button") { Depth = 2, Label = "A" },
            new("Button") { Depth = 1, Label = "B" },
            new("Window") { Depth = 0 },
        ]).Roots;
        Assert.Equal(2, roots.Count);
        Assert.Equal(["A", "B"], roots[0].Children!.Select(child => child.Name));
        Assert.Null(roots[1].Children);
    }

    [Fact]
    public void Derives_states_drops_secure_values_and_exposes_identifiers_as_the_test_id_attribute()
    {
        var index = Project(SettingsNodes).Index;
        SemanticNode ByName(string name) => index.First(entry => entry.Node.Name == name).Node;
        Assert.Equal(new SemanticNodeStates(Checked: false), ByName("Airplane Mode").States);
        Assert.Null(Project([new("Switch") { Label = "Brightness", Value = "50%" }]).Index[0].Node.States?.Checked);
        Assert.Equal("About", ByName("About").Text);
        Assert.Equal("wifi", ByName("Search").Value);
        var secure = ByName("Password");
        Assert.Null(secure.Value);
        Assert.Equal(new SemanticNodeStates(Secure: true), secure.States);
        Assert.Equal("password", secure.InputPurpose);
        Assert.Equal(new SemanticNodeStates(Disabled: true, Hidden: true), ByName("Hidden").States);
        Assert.Equal("ABOUT", ByName("About").TestId);
        Assert.Equal("About", ByName("About").Attributes!["label"]);
        Assert.Equal("ABOUT", ByName("About").Attributes!["resource-id"]);
        Assert.False(ByName("About").Attributes!.ContainsKey("placeholder"));
        Assert.Equal("id=ABOUT", ByName("About").Selector);
        Assert.Null(ByName("Search").Selector);
        Assert.Equal(new BoundingBox(0, 47, 390, 44), ByName("Back").Rect);
        var spaced = Project([new("button") { Identifier = "save button" }]).Roots[0];
        Assert.Equal("save button", spaced.TestId);
        Assert.Equal("id=\"save button\"", spaced.Selector);
    }

    [Fact]
    public void Filters_Android_system_bars_and_edge_status_icons_while_keeping_popups_full_screen_shades_and_non_systemui_windows()
    {
        const string SystemUi = "com.android.systemui";
        const string Frame = "android.widget.FrameLayout";
        const string Text = "android.widget.TextView";
        const string Button = "android.widget.Button";
        var tablet = new ViewportSize(1080, 2400);
        var projected = Project(
            [
                new("androidx.compose.ui.platform.ComposeView")
                {
                    Depth = 0,
                    BundleId = SystemUi,
                    Rect = new Rect(0, 0, 1080, 63),
                },
                new(Text)
                {
                    Depth = 1,
                    BundleId = SystemUi,
                    Label = "10:17",
                    Identifier = "com.android.systemui:id/clock",
                    Rect = new Rect(11, 2, 136, 58),
                },
                new(Text)
                {
                    Depth = 0,
                    BundleId = SystemUi,
                    Label = "11:25",
                    Identifier = "com.android.systemui:id/clock",
                    Rect = new Rect(47, 47, 125, 43),
                },
                new(Frame)
                {
                    Depth = 0,
                    BundleId = SystemUi,
                    Label = "Download complete",
                    Rect = new Rect(40, 20, 1000, 150),
                },
                new(Frame)
                {
                    Depth = 0,
                    BundleId = SystemUi,
                    Label = "Heads up",
                    Rect = new Rect(80, 0, 920, 180),
                },
                new(Button)
                {
                    Depth = 1,
                    BundleId = SystemUi,
                    Label = "Reply",
                    Rect = new Rect(700, 100, 200, 60),
                },
                new(Frame)
                {
                    Depth = 0,
                    BundleId = SystemUi,
                    Label = "Screen recording",
                    Rect = new Rect(80, 0, 400, 140),
                },
                new(Button)
                {
                    Depth = 1,
                    BundleId = SystemUi,
                    Label = "Stop",
                    Rect = new Rect(300, 40, 120, 60),
                },
                new(Frame)
                {
                    Depth = 0,
                    BundleId = "dev.e2e.benchmark",
                    Rect = new Rect(0, 0, 1080, 2400),
                },
                new(Text)
                {
                    Depth = 1,
                    BundleId = "dev.e2e.benchmark",
                    Label = "Hello",
                    Rect = new Rect(0, 200, 1080, 60),
                },
                new(Frame)
                {
                    Depth = 0,
                    BundleId = SystemUi,
                    Rect = new Rect(0, 2274, 1080, 126),
                },
                new("android.widget.ImageView")
                {
                    Depth = 1,
                    BundleId = SystemUi,
                    Label = "Back",
                    Rect = new Rect(100, 2290, 100, 100),
                },
            ],
            tablet
        );
        Assert.Equal(
            ["Download complete", "Heads up", "Screen recording", null],
            projected.Roots.Select(root => root.Name)
        );
        var names = projected.Index.Select(entry => entry.Node.Name).ToList();
        Assert.Contains("Reply", names);
        Assert.Contains("Stop", names);
        Assert.Contains("Hello", names);
        Assert.DoesNotContain("10:17", names);
        Assert.DoesNotContain("11:25", names);
        Assert.DoesNotContain("Back", names);

        var shade = Project(
            [
                new(Frame)
                {
                    Depth = 0,
                    BundleId = "dev.e2e.benchmark",
                    Rect = new Rect(0, 0, 1080, 2400),
                },
                new(Frame)
                {
                    Depth = 0,
                    BundleId = SystemUi,
                    Rect = new Rect(0, 0, 1080, 2400),
                },
                new(Text)
                {
                    Depth = 1,
                    BundleId = SystemUi,
                    Label = "No notifications",
                    Rect = new Rect(0, 1000, 1080, 60),
                },
            ],
            tablet
        );
        Assert.Equal(2, shade.Roots.Count);
        Assert.Contains("No notifications", shade.Index.Select(entry => entry.Node.Name));

        var ios = Project([
            new("Window") { Depth = 0, Rect = new Rect(0, 0, 390, 844) },
            new("Window") { Depth = 0, Rect = new Rect(0, 0, 390, 47) },
        ]);
        Assert.Equal(2, ios.Roots.Count);
    }

    [Fact]
    public void Measures_system_bars_against_the_viewport()
    {
        Node[] nodes =
        [
            new("android.widget.FrameLayout")
            {
                Depth = 0,
                BundleId = "dev.e2e.benchmark",
                Rect = new Rect(0, 0, 1080, 1800),
            },
            new("android.widget.FrameLayout")
            {
                Depth = 0,
                BundleId = "com.android.systemui",
                Rect = new Rect(0, 1700, 1080, 100),
            },
        ];
        Assert.Equal(2, Project(nodes, new ViewportSize(1080, 2400)).Roots.Count);
        Assert.Single(Project(nodes, new ViewportSize(1080, 1800)).Roots);
    }

    [Fact]
    public void Normalizes_XCTest_PascalCase_element_types_onto_the_role_vocabulary()
    {
        var projected = Project([
            new("Application")
            {
                Depth = 0,
                Label = "Settings",
                Rect = new Rect(0, 0, 390, 844),
            },
            new("NavigationBar") { Depth = 1, Identifier = "Settings" },
            new("StaticText") { Depth = 2, Label = "Settings" },
            new("CollectionView") { Depth = 1 },
            new("Cell") { Depth = 2 },
            new("Button")
            {
                Depth = 3,
                Label = "General",
                Identifier = "com.apple.settings.general",
            },
            new("SecureTextField")
            {
                Depth = 1,
                Label = "Passcode",
                Value = "1234",
            },
            new("PickerWheel") { Depth = 1 },
        ]);
        Assert.Equal(
            [
                ("application", "application"),
                ("navigation-bar", "navigation"),
                ("static-text", "text"),
                ("collection-view", "collection-view"),
                ("cell", "listitem"),
                ("button", "button"),
                ("secure-text-field", "textbox"),
                ("picker-wheel", "picker-wheel"),
            ],
            projected.Index.Select(entry => (entry.Kind, entry.Node.Role!))
        );
        Assert.Equal(new SemanticNodeStates(Secure: true), projected.Index[6].Node.States);
        Assert.Null(projected.Index[6].Node.Value);
        Assert.Equal("Settings", Subject.ScreenTitle(projected));
    }

    [Fact]
    public void Maps_tab_bar_and_segmented_control_buttons_including_inside_Other_wrappers_and_the_cells_of_a_floating_tab_bar_to_tabs_and_keeps_other_buttons_and_cells_as_they_are()
    {
        var projected = Project([
            new("Application") { Depth = 0, Label = "Rechka" },
            new("TabBar") { Depth = 1, Label = "Tab Bar" },
            new("Other") { Depth = 2, Label = "Recordings" },
            new("Button")
            {
                Depth = 3,
                Label = "Recordings",
                Selected = true,
            },
            new("SegmentedControl") { Depth = 1 },
            new("Other") { Depth = 2 },
            new("Button") { Depth = 3, Label = "Weekly" },
            new("Toolbar") { Depth = 1 },
            new("Button") { Depth = 2, Label = "Share" },
            new("Other") { Depth = 1 },
            new("Button") { Depth = 2, Label = "Save" },
            new("Other") { Depth = 1, Subrole = "_UIFloatingTabBar" },
            new("Cell")
            {
                Depth = 2,
                Subrole = "_UIFloatingTabBarItemCell",
                Label = "Library",
            },
            new("Cell") { Depth = 1, Label = "Row" },
        ]);
        Assert.Equal(
            [
                "application",
                "tablist",
                "other",
                "tab",
                "tablist",
                "other",
                "tab",
                "toolbar",
                "button",
                "other",
                "button",
                "tablist",
                "tab",
                "listitem",
            ],
            projected.Index.Select(entry => entry.Node.Role)
        );
        Assert.Equal(new SemanticNodeStates(Selected: true), projected.Index[3].Node.States);
    }

    [Fact]
    public void Maps_Android_view_classes_Layout_fallbacks_nested_tab_classes_and_unknown_classes_to_roles()
    {
        var projected = Project([
            new("android.widget.ConstraintLayout") { Depth = 0 },
            new("com.google.android.material.tabs.TabLayout") { Depth = 1 },
            new("com.google.android.material.tabs.TabLayout$TabView") { Depth = 2, Label = "Open" },
            new("androidx.recyclerview.widget.RecyclerView") { Depth = 1 },
            new("android.widget.TextView")
            {
                Depth = 2,
                Label = "Airplane mode",
                Identifier = "android:id/title",
            },
            new("android.widget.EditText")
            {
                Depth = 2,
                Label = "Search",
                Value = "wifi",
            },
            new("android.widget.ImageButton") { Depth = 2, Label = "Back" },
            new("com.example.CustomWidget") { Depth = 1 },
        ]);
        Assert.Equal(
            [
                ("constraint-layout", "group"),
                ("tab-layout", "tablist"),
                ("tab-layout$tab-view", "tab"),
                ("recycler-view", "list"),
                ("text-view", "text"),
                ("edit-text", "textbox"),
                ("image-button", "button"),
                ("custom-widget", "custom-widget"),
            ],
            projected.Index.Select(entry => (entry.Kind, entry.Node.Role!))
        );
        Assert.Equal("android:id/title", projected.Index[4].Node.TestId);
    }

    [Fact]
    public void Names_an_Android_node_by_its_content_description_keeps_its_text_and_reads_heading_role_description_checked_and_placeholder()
    {
        var projected = Project([
            new("android.widget.FrameLayout") { Depth = 0 },
            new("android.widget.TextView")
            {
                Depth = 1,
                Label = "Plain controls, every state exposed",
                ContentDescription = "Inventory heading",
                Heading = true,
                Identifier = "inventory-header",
            },
            new("android.view.View") { Depth = 1, RoleDescription = "Tab List" },
            new("android.view.View")
            {
                Depth = 2,
                Label = "Fields",
                RoleDescription = "Tab",
                Selected = true,
            },
            new("android.widget.EditText")
            {
                Depth = 1,
                Label = "Ada Lovelace",
                Value = "Ada Lovelace",
                ContentDescription = "Name field",
                Placeholder = "Type your name",
                Editable = true,
            },
            new("android.widget.EditText")
            {
                Depth = 1,
                Label = "Type your name",
                Value = "Type your name",
                ContentDescription = "Name field",
                Placeholder = "Type your name",
                HintShowing = true,
                Editable = true,
            },
            new("android.widget.Switch")
            {
                Depth = 1,
                Label = "Wi-Fi switch",
                Checked = Checked.False,
            },
            new("android.widget.RadioButton")
            {
                Depth = 1,
                Label = "Medium",
                Checked = Checked.True,
            },
            new("android.view.View")
            {
                Depth = 1,
                Label = "Plain",
                RoleDescription = "Summary",
            },
            new("android.widget.TextView")
            {
                Depth = 1,
                Label = "Total",
                ContentDescription = "",
            },
        ]);
        var nodes = projected.Index.Select(entry => entry.Node).ToList();
        var (header, tablist, tab, filled, empty) = (nodes[1], nodes[2], nodes[3], nodes[4], nodes[5]);
        var (toggle, radio, plain, total) = (nodes[6], nodes[7], nodes[8], nodes[9]);
        Assert.Equal(
            ("heading", "Inventory heading", "Plain controls, every state exposed", "inventory-header"),
            (header.Role, header.Name, header.Text, header.TestId)
        );
        Assert.Equal("tablist", tablist.Role);
        Assert.Equal(("tab", "Fields", "Fields"), (tab.Role, tab.Name, tab.Text));
        Assert.Equal(new SemanticNodeStates(Selected: true), tab.States);
        Assert.Equal(
            ("textbox", "Name field", "Ada Lovelace", "Ada Lovelace"),
            (filled.Role, filled.Name, filled.Text, filled.Value)
        );
        Assert.Equal("Type your name", filled.Attributes!["placeholder"]);
        Assert.Equal(("textbox", "Name field", "Type your name"), (empty.Role, empty.Name, empty.Text));
        Assert.Equal("Type your name", empty.Attributes!["placeholder"]);
        Assert.Null(empty.Value);
        Assert.Equal(("switch", "Wi-Fi switch", false), (toggle.Role, toggle.Name, toggle.States!.Checked!.Value));
        Assert.Equal(("radio", true), (radio.Role, radio.States!.Checked!.Value));
        Assert.Equal(("group", "Plain"), (plain.Role, plain.Name));
        Assert.Equal(("text", "Total", "Total"), (total.Role, total.Name, total.Text));
        Assert.False(total.Attributes!.ContainsKey("placeholder"));
    }

    [Fact]
    public void Reads_an_Android_image_that_takes_a_press_as_a_button_and_any_other_image_as_an_image()
    {
        var projected = Project([
            new("androidx.appcompat.widget.Toolbar") { Depth = 0 },
            new("android.widget.ImageView")
            {
                Depth = 1,
                ContentDescription = "More options",
                Touchable = true,
            },
            new("android.widget.ImageView")
            {
                Depth = 1,
                ContentDescription = "Logo",
                Touchable = false,
            },
            new("android.widget.ImageView")
            {
                Depth = 1,
                ContentDescription = "Help",
                Touchable = true,
                Heading = true,
            },
            new("Image")
            {
                Depth = 1,
                Label = "Photo",
                Touchable = true,
            },
        ]);
        var nodes = projected.Index.Select(entry => entry.Node).ToList();
        var (overflow, logo, heading, photo) = (nodes[1], nodes[2], nodes[3], nodes[4]);
        Assert.Equal(("button", "More options"), (overflow.Role, overflow.Name));
        Assert.Equal("android.widget.ImageView", overflow.Attributes!["class"]);
        Assert.Equal(("image", "Logo"), (logo.Role, logo.Name));
        Assert.Equal("heading", heading.Role);
        Assert.Equal("image", photo.Role);
    }

    [Fact]
    public void Names_an_Android_field_by_its_hint_whether_or_not_it_holds_a_value_and_by_its_text_only_when_it_has_no_hint()
    {
        var projected = Project([
            new("android.widget.FrameLayout") { Depth = 0 },
            new("android.widget.EditText")
            {
                Depth = 1,
                Label = "Name",
                Placeholder = "Name",
                HintShowing = true,
                Editable = true,
            },
            new("android.widget.EditText")
            {
                Depth = 1,
                Label = "Ada",
                Value = "Ada",
                Placeholder = "Name",
                Editable = true,
            },
            new("android.widget.EditText")
            {
                Depth = 1,
                Placeholder = "Password",
                Editable = true,
                Secure = true,
            },
            new("android.widget.EditText")
            {
                Depth = 1,
                Label = "Ada",
                Value = "Ada",
                ContentDescription = "Full name",
                Placeholder = "Name",
                Editable = true,
            },
            new("android.widget.EditText")
            {
                Depth = 1,
                Label = "Ada",
                Value = "Ada",
                Editable = true,
            },
            new("android.widget.TextView")
            {
                Depth = 1,
                Label = "Ada",
                Placeholder = "Name",
            },
            new("android.widget.EditText")
            {
                Depth = 1,
                Label = "Account password",
                Placeholder = "Enter password",
                Editable = true,
                Secure = true,
            },
        ]);
        var nodes = projected.Index.Select(entry => entry.Node).ToList();
        var (empty, filled, password, described) = (nodes[1], nodes[2], nodes[3], nodes[4]);
        var (unhinted, text, describedPassword) = (nodes[5], nodes[6], nodes[7]);
        Assert.Equal(("textbox", "Name"), (empty.Role, empty.Name));
        Assert.Null(empty.Value);
        Assert.Equal(("textbox", "Name", "Ada", "Ada"), (filled.Role, filled.Name, filled.Text, filled.Value));
        Assert.Equal(("textbox", "Password", true), (password.Role, password.Name, password.States!.Secure!.Value));
        Assert.Equal("Full name", described.Name);
        Assert.Equal("Ada", unhinted.Name);
        Assert.Equal(("text", "Ada"), (text.Role, text.Name));
        Assert.Equal("Account password", describedPassword.Name);
    }

    [Fact]
    public void Reads_an_Android_node_described_as_a_Link_as_a_link_once_per_name()
    {
        const string View = "android.view.View";
        const string Button = "android.widget.Button";
        const string Text = "android.widget.TextView";
        const string Link = "Link";
        var projected = Project([
            new("android.widget.FrameLayout") { Depth = 0 },
            new(View)
            {
                Depth = 1,
                Label = "Add note",
                RoleDescription = Link,
            },
            new(View)
            {
                Depth = 1,
                Label = "Go to home screen",
                RoleDescription = Link,
            },
            new(Button)
            {
                Depth = 2,
                Label = "Go to home screen",
                RoleDescription = Link,
            },
            new(Text) { Depth = 1, Label = "Read the terms" },
            new(Button)
            {
                Depth = 2,
                Label = "terms",
                RoleDescription = Link,
            },
            new(View)
            {
                Depth = 1,
                Label = "Order 42",
                RoleDescription = Link,
                Enabled = false,
            },
            new(Button)
            {
                Depth = 2,
                Label = "Track parcel",
                RoleDescription = Link,
            },
            new(View) { Depth = 1, RoleDescription = Link },
            new(Button) { Depth = 2, RoleDescription = Link },
            new(View)
            {
                Depth = 1,
                Label = "Docs",
                RoleDescription = Link,
            },
            new("android.view.ViewGroup") { Depth = 2 },
            new(Button)
            {
                Depth = 3,
                Label = "Docs",
                RoleDescription = Link,
            },
            new(View)
            {
                Depth = 1,
                Label = "Help",
                RoleDescription = Link,
            },
            new(View)
            {
                Depth = 2,
                Label = "Help",
                RoleDescription = Link,
            },
            new(View)
            {
                Depth = 1,
                Label = "Share",
                RoleDescription = Link,
            },
            new(Button) { Depth = 2, Label = "Share" },
            new(View)
            {
                Depth = 1,
                Label = "Home",
                ContentDescription = "Go to home",
                RoleDescription = Link,
            },
            new(Button)
            {
                Depth = 2,
                Label = "Home",
                RoleDescription = Link,
            },
            new(View)
            {
                Depth = 1,
                Label = "Profile",
                RoleDescription = Link,
                Enabled = false,
            },
            new(Button)
            {
                Depth = 2,
                Label = "Profile",
                RoleDescription = Link,
                Enabled = true,
            },
            new(Button)
            {
                Depth = 2,
                Label = "Edit",
                RoleDescription = Link,
                Enabled = true,
            },
            new(Text)
            {
                Depth = 1,
                Label = "Terms",
                Enabled = false,
            },
            new(Button)
            {
                Depth = 2,
                Label = "Terms",
                RoleDescription = Link,
                Enabled = true,
            },
        ]);
        var nodes = projected.Index.Skip(1).Select(entry => $"{entry.Node.Role} {entry.Node.Name}".Trim());
        Assert.Equal(
            [
                "link Add note",
                "group Go to home screen",
                "link Go to home screen",
                "text Read the terms",
                "link terms",
                "link Order 42",
                "link Track parcel",
                "link",
                "link",
                "link Docs",
                "group",
                "link Docs",
                "link Help",
                "link Help",
                "link Share",
                "button Share",
                "group Go to home",
                "link Home",
                "group Profile",
                "link Profile",
                "link Edit",
                "text Terms",
                "link Terms",
            ],
            nodes
        );
        var disabled = projected
            .Index.Where(entry => entry.Node.States?.Disabled == true)
            .Select(entry => $"{entry.Node.Role} {entry.Node.Name}");
        Assert.Equal(["link Order 42", "group Profile", "link Profile", "text Terms"], disabled);
    }

    [Fact]
    public void Reads_the_role_and_state_React_Native_spells_into_an_iOS_accessibility_value_and_reports_the_rest_as_the_value()
    {
        static Node Described(string label, string value, string description) =>
            new("Other")
            {
                Depth = 1,
                Label = label,
                Value = value,
                RoleDescription = description,
            };
        var projected = Project([
            new("Application") { Depth = 0, Label = "Benchmark" },
            Described("Newsletter", "checkbox, unchecked", "checkbox") with
            {
                Checked = Checked.False,
                Identifier = "newsletter-checkbox",
            },
            Described("Newsletter", "checkbox, checked", "checkbox") with
            {
                Checked = Checked.True,
            },
            Described("Small", "radio button, checked", "radio button") with
            {
                Checked = Checked.True,
                Selected = true,
            },
            Described("Medium", "radio button, unchecked", "radio button") with
            {
                Checked = Checked.False,
            },
            Described("Terms", "checkbox, mixed", "checkbox") with
            {
                Checked = Checked.Mixed,
            },
            Described("Filters", "menu, expanded", "menu"),
            Described("More", "menu, collapsed, busy", "menu"),
            Described("Volume", "spin button, 40%", "spin button"),
            Described("Home", "tab", "tab") with
            {
                Selected = true,
            },
            Described("Upload", "progress bar, 3 of 5, almost done", "progress bar"),
            new("Other")
            {
                Depth = 1,
                Label = "Note",
                Value = "checkboxes are fun",
            },
            new("Switch")
            {
                Depth = 1,
                Label = "Wi-Fi",
                Value = "1",
            },
            Described("Tabs", "tab list", "tab list"),
        ]);
        var nodes = projected.Index.Skip(1).Select(entry => entry.Node).ToList();
        Assert.Equal(
            [
                "checkbox",
                "checkbox",
                "radio",
                "radio",
                "checkbox",
                "menu",
                "menu",
                "spinbutton",
                "tab",
                "progressbar",
                "other",
                "switch",
                "tablist",
            ],
            nodes.Select(node => node.Role)
        );
        Assert.Equal(
            [
                new SemanticNodeStates(Checked: false),
                new SemanticNodeStates(Checked: true),
                new SemanticNodeStates(Selected: true, Checked: true),
                new SemanticNodeStates(Checked: false),
                null,
                new SemanticNodeStates(Expanded: true),
                new SemanticNodeStates(Expanded: false),
                null,
                new SemanticNodeStates(Selected: true),
                null,
                null,
                new SemanticNodeStates(Checked: true),
                null,
            ],
            nodes.Select(node => node.States)
        );
        Assert.Equal(
            [
                null,
                null,
                null,
                null,
                "mixed",
                null,
                "busy",
                "40%",
                null,
                "3 of 5, almost done",
                "checkboxes are fun",
                "1",
                null,
            ],
            nodes.Select(node => node.Value)
        );
        Assert.Equal(
            ("Newsletter", "newsletter-checkbox", "id=newsletter-checkbox"),
            (nodes[0].Name, nodes[0].TestId, nodes[0].Selector)
        );
        Assert.Equal("other", projected.Index[1].Kind);
        var android = Project([new("android.widget.TextView") { Label = "Kind", Value = "checkbox, unchecked" }]);
        Assert.Equal(("text", "checkbox, unchecked"), (android.Index[0].Node.Role, android.Index[0].Node.Value));
        var field = Project([new("TextField") { Label = "Kind", Value = "checkbox, unchecked" }]);
        Assert.Equal(("textbox", "checkbox, unchecked"), (field.Index[0].Node.Role, field.Index[0].Node.Value));
        Assert.Null(field.Index[0].Node.States?.Checked);
        var empty = Project([
            new("TextField")
            {
                Label = "Name",
                Value = "Ada Lovelace",
                Placeholder = "Ada Lovelace",
                Identifier = "name",
                HintShowing = true,
                Editable = true,
            },
        ]);
        Assert.Equal(("textbox", "Name"), (empty.Index[0].Node.Role, empty.Index[0].Node.Name));
        Assert.Equal("Ada Lovelace", empty.Index[0].Node.Attributes!["placeholder"]);
        Assert.Null(empty.Index[0].Node.Value);
        var typed = Project([
            new("TextField")
            {
                Label = "Name",
                Value = "Ada",
                Placeholder = "Ada Lovelace",
                Editable = true,
            },
        ]);
        Assert.Equal("Ada", typed.Index[0].Node.Value);
        var text = Project([
            new("StaticText")
            {
                Label = "Hint",
                Value = "Ada Lovelace",
                Placeholder = "Ada Lovelace",
            },
        ]);
        Assert.Equal("Ada Lovelace", text.Index[0].Node.Value);
        Assert.Null(android.Index[0].Node.States);
    }

    [Fact]
    public void Reads_the_placeholder_an_empty_Compose_Multiplatform_field_folds_into_its_label()
    {
        static ProjectedSnapshot Field(string label, Node[] children, Func<Node, Node>? extra = null)
        {
            var text = new Node("TextView")
            {
                Depth = 1,
                Label = label,
                Identifier = "name",
                Editable = true,
            };
            return Project([
                new("Application") { Depth = 0, Label = "with-kotlin-multiplatform" },
                extra is null ? text : extra(text),
                .. children.Select(child => child with { Depth = 2 }),
            ]);
        }

        var hint = new Node("StaticText") { Label = "Ada Lovelace" };
        var empty = Field("Name, Ada Lovelace", [hint]);
        Assert.Equal(["with-kotlin-multiplatform", "Name"], empty.Index.Select(entry => entry.Node.Name));
        Assert.Equal(("textbox", "Name"), (empty.Index[1].Node.Role, empty.Index[1].Node.Name));
        Assert.Equal("Ada Lovelace", empty.Index[1].Node.Attributes!["placeholder"]);
        Assert.Null(empty.Index[1].Node.Children);
        Assert.Equal("Name, Ada Lovelace", empty.Index[1].Node.Attributes!["label"]);
        var typed = Field("Name", [], node => node with { Value = "Grace" });
        Assert.Equal(("Name", "Grace"), (typed.Index[1].Node.Name, typed.Index[1].Node.Value));
        (string Label, Node[] Children, Func<Node, Node>? Extra)[] cases =
        [
            ("Name, Ada Lovelace", [hint], node => node with { Value = "Ada" }),
            ("Name, Ada Lovelace", [hint], node => node with { Editable = false, Role = "Other" }),
            ("Name, Ada Lovelace", [hint, new("Button") { Label = "Clear" }], null),
            ("Name, Ada Lovelace", [new("Image") { Label = "Ada Lovelace" }], null),
            ("Name, Grace Hopper", [hint], null),
            ("Ada Lovelace", [hint], null),
        ];
        foreach (var (label, children, extra) in cases)
        {
            var kept = Field(label, children, extra).Index[1].Node;
            Assert.Equal(label, kept.Name);
            Assert.False(kept.Attributes!.ContainsKey("placeholder"));
            Assert.Equal(children.Length, kept.Children!.Count);
        }
    }

    [Fact]
    public void Keeps_the_value_of_an_iOS_field_whose_text_is_also_its_label_and_drops_only_the_Android_text_view_echo()
    {
        var projected = Project([
            new("Application") { Depth = 0, Label = "Benchmark" },
            new("TextField")
            {
                Depth = 1,
                Label = "tester",
                Value = "tester",
                Identifier = "username-input",
            },
            new("TextView")
            {
                Depth = 1,
                Label = "Notes long enough",
                Value = "Notes long enough",
            },
            new("StaticText")
            {
                Depth = 1,
                Label = "Row 1",
                Value = "Row 1",
            },
            new("android.widget.TextView")
            {
                Depth = 1,
                Label = "Airplane mode",
                Value = "Airplane mode",
            },
            new("android.widget.EditText")
            {
                Depth = 1,
                Label = "tester",
                Value = "tester",
            },
            new("android.widget.TextView")
            {
                Depth = 1,
                Label = "PIN",
                Value = "PIN",
                Editable = true,
            },
            new("android.widget.TextView")
            {
                Depth = 1,
                Label = "Total",
                Value = "42",
            },
        ]);
        Assert.Equal(
            [
                ("textbox", "tester"),
                ("textbox", "Notes long enough"),
                ("text", "Row 1"),
                ("text", null),
                ("textbox", "tester"),
                ("textbox", "PIN"),
                ("text", "42"),
            ],
            projected.Index.Skip(1).Select(entry => (entry.Node.Role!, entry.Node.Value))
        );
    }

    [Fact]
    public void Marks_an_Android_password_EditText_secure_by_attribute_and_leaves_a_plain_EditText_its_value()
    {
        var projected = Project([
            new("android.widget.FrameLayout") { Depth = 0, Rect = new Rect(0, 0, 390, 844) },
            new("android.widget.EditText")
            {
                Depth = 1,
                Label = "Email",
                Value = "oskar@example.com",
                Editable = true,
                Secure = false,
            },
            new("android.widget.EditText")
            {
                Depth = 1,
                Label = "Password",
                Value = "hunter2",
                Editable = true,
                Secure = true,
                Identifier = "com.example:id/password",
                Rect = new Rect(0, 270, 390, 44),
            },
            new("com.example.PinView")
            {
                Depth = 1,
                Label = "PIN",
                Value = "1234",
                Editable = true,
                Secure = true,
            },
            new("android.widget.TextView")
            {
                Depth = 1,
                Label = "Forgot?",
                Editable = false,
            },
        ]);
        var nodes = projected.Index.Select(entry => entry.Node).ToList();
        var (email, password, pin, note) = (nodes[1], nodes[2], nodes[3], nodes[4]);
        Assert.Equal(("textbox", "Email", "oskar@example.com"), (email.Role, email.Name, email.Value));
        Assert.Equal(new SemanticNodeStates(Readonly: false), email.States);
        Assert.Null(email.InputPurpose);
        Assert.Equal(
            ("textbox", "Password", "password", "com.example:id/password"),
            (password.Role, password.Name, password.InputPurpose, password.TestId)
        );
        Assert.True(password.States!.Secure);
        Assert.Null(password.Value);
        Assert.Equal("pin-view", projected.Index[3].Kind);
        Assert.Equal(("textbox", "password"), (pin.Role, pin.InputPurpose));
        Assert.True(pin.States!.Secure);
        Assert.Null(pin.Value);
        Assert.Equal("text", note.Role);
    }

    [Fact]
    public void Reports_a_text_field_read_only_only_where_the_platform_says_whether_it_takes_text()
    {
        var projected = Project([
            new("android.widget.EditText") { Label = "Name", Editable = true },
            new("android.widget.EditText") { Label = "Order id", Editable = false },
            new("TextField") { Label = "City" },
            new("android.widget.Spinner") { Label = "Country", Editable = false },
            new("android.widget.TextView") { Label = "Hint", Editable = false },
            new("android.widget.Spinner") { Label = "Search city", Editable = true },
            new("TextView") { Label = "Terms", Editable = true },
            new("android.widget.EditText") { Label = "Zip" },
        ]);
        var nodes = projected.Index.Select(entry => entry.Node).ToList();
        var (name, orderId, city, country) = (nodes[0], nodes[1], nodes[2], nodes[3]);
        var (hint, searchCity, terms, zip) = (nodes[4], nodes[5], nodes[6], nodes[7]);
        Assert.Equal(("textbox", false), (name.Role, name.States!.Readonly!.Value));
        Assert.Equal(("textbox", true), (orderId.Role, orderId.States!.Readonly!.Value));
        Assert.Equal("textbox", city.Role);
        Assert.Null(city.States?.Readonly);
        Assert.Null(country.States?.Readonly);
        Assert.Null(hint.States?.Readonly);
        Assert.Equal(("combobox", false), (searchCity.Role, searchCity.States!.Readonly!.Value));
        Assert.Equal("textbox", terms.Role);
        Assert.Null(terms.States?.Readonly);
        Assert.Equal("textbox", zip.Role);
        Assert.Null(zip.States?.Readonly);
    }

    [Fact]
    public void Reads_a_field_empty_by_its_value_and_any_other_node_by_the_text_or_value_below_it_on_a_located_node_only()
    {
        var projected = Project([
            new("other") { Depth = 0, Rect = new Rect(0, 0, 390, 844) },
            new("text-field") { Depth = 1, Label = "Email" },
            new("text-field")
            {
                Depth = 1,
                Label = "Name",
                Value = "Ada",
            },
            new("secure-text-field") { Depth = 1, Label = "Password" },
            new("other") { Depth = 1, Identifier = "cart" },
            new("static-text") { Depth = 2, Label = "1 item" },
            new("other") { Depth = 1, Identifier = "toolbar" },
            new("image") { Depth = 2 },
            new("other") { Depth = 1, Identifier = "sign-in" },
            new("text-field") { Depth = 2, Label = "Username" },
            new("secure-text-field")
            {
                Depth = 2,
                Label = "Password",
                Value = "hunter2",
            },
        ]);
        var nodes = projected.Index.Select(entry => entry.Node).ToList();
        var (email, name, password, cart, toolbar, signIn) = (
            nodes[1],
            nodes[2],
            nodes[3],
            nodes[4],
            nodes[6],
            nodes[8]
        );
        Assert.True(Subject.WithEmptyState(email).States!.Empty);
        Assert.False(Subject.WithEmptyState(name).States!.Empty);
        Assert.Null(Subject.WithEmptyState(password).States?.Empty);
        Assert.False(Subject.WithEmptyState(cart).States!.Empty);
        Assert.True(Subject.WithEmptyState(toolbar).States!.Empty);
        Assert.True(Subject.WithEmptyState(signIn).States!.Empty);
        Assert.DoesNotContain(projected.Index, entry => entry.Node.States?.Empty is not null);
    }

    [Fact]
    public void Keeps_a_role_that_already_takes_text_when_the_platform_reports_it_editable_and_trusts_the_flag_on_a_control_role()
    {
        var projected = Project([
            new("searchbox") { Label = "Search", Editable = true },
            new("android.widget.Spinner") { Label = "Country", Editable = true },
            new("android.widget.Button") { Label = "Submit", Editable = true },
            new("android.widget.Button") { Label = "Cancel", Editable = false },
            new("android.widget.Button") { Label = "Later" },
        ]);
        Assert.Equal(
            ["searchbox", "combobox", "textbox", "button", "button"],
            projected.Index.Select(entry => entry.Node.Role)
        );
    }

    [Fact]
    public void Reads_iOS_navigation_bar_titles_only_when_shown_as_child_text_and_Android_toolbar_titles_from_label_or_child_text_never_resource_id()
    {
        static string? Title(params Node[] nodes) => Subject.ScreenTitle(Project(nodes));
        Assert.Equal("General", Subject.ScreenTitle(Project(SettingsNodes)));
        Assert.Equal(
            "Today",
            Title(
                new("NavigationBar")
                {
                    Depth = 0,
                    Label = "Benchmark Examples",
                    Identifier = "Today",
                },
                new("Button") { Depth = 1, Label = "Benchmark Examples" },
                new("StaticText") { Depth = 1, Label = "Today" }
            )
        );
        Assert.Equal(
            "Login Form",
            Title(
                new("NavigationBar") { Depth = 0, Identifier = "Login Form" },
                new("Button") { Depth = 1, Label = "Benchmark Examples" },
                new("StaticText")
                {
                    Depth = 1,
                    Label = "Login Form",
                    Heading = true,
                }
            )
        );
        Assert.Null(
            Title(
                new("NavigationBar") { Depth = 0, Identifier = "MyApp.InboxController" },
                new("Button") { Depth = 1, Label = "Back" }
            )
        );
        Assert.Null(Title(new("navigation-bar") { Depth = 0 }, new("static-text") { Depth = 1, Label = "About" }));
        Assert.Null(Title(new Node("NavigationBar") { Label = "Settings", Identifier = " " }));
        Assert.Null(Title(new Node("button") { Label = "Go" }));

        Assert.Equal(
            "Network & internet",
            Title(
                new Node("android.widget.FrameLayout")
                {
                    Label = "Network & internet",
                    Identifier = "com.android.settings:id/collapsing_toolbar",
                }
            )
        );
        Assert.Equal(
            "Details",
            Title(
                new("android.view.ViewGroup") { Depth = 0, Identifier = "com.example:id/toolbar" },
                new("android.widget.TextView") { Depth = 1, Label = "Details" }
            )
        );
        Assert.Null(Title(new Node("android.view.ViewGroup") { Identifier = "com.example:id/toolbar" }));
    }
}
