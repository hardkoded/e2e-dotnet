// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using static E2E.Mobile.Tests.RawNodes;

namespace E2E.Mobile.Tests.Nodes;

public sealed class SnapshotProjectionTests
{
    private const string SystemUi = "com.android.systemui";

    private static List<string?> ChildNames(SemanticNode node) =>
        [.. (node.Children ?? []).Select(child => child.Name)];

    private static List<string?> Roles(ProjectedSnapshot projected) =>
        [.. projected.Index.Select(entry => entry.Node.Role)];

    private static List<string?> Names(ProjectedSnapshot projected) =>
        [.. projected.Index.Select(entry => entry.Node.Name)];

    [Fact]
    public void Rebuilds_the_tree_from_parentIndex_and_keeps_document_order_in_the_index()
    {
        var projected = Project(SettingsNodes);
        var root = Assert.Single(projected.Roots);
        Assert.Equal("Settings", root.Name);
        Assert.Equal(
            ["General", "About", "Airplane Mode", "Search", "Password", "Hidden", "Scroller"],
            ChildNames(root)
        );
        Assert.Equal("Back", root.Children![0].Children![0].Name);
        Assert.Equal(
            SettingsNodes.Select((_, position) => $"n{position + 1}"),
            projected.Index.Select(entry => entry.Id)
        );
        Assert.Equal("navigation-bar", projected.Index[2].Parent?.Kind);
    }

    [Fact]
    public void Falls_back_to_depth_nesting_when_parentIndex_is_absent_and_to_flat_roots_without_either()
    {
        var byDepth = Project(
            N("@e1", depth: 0, type: "window"),
            N("@e2", depth: 1, type: "button", label: "A"),
            N("@e3", depth: 2, type: "static-text", label: "inner"),
            N("@e4", depth: 1, type: "button", label: "B")
        );
        var window = Assert.Single(byDepth.Roots);
        Assert.Equal(["A", "B"], ChildNames(window));
        Assert.Equal("inner", window.Children![0].Children![0].Name);

        var flat = Project(N("@e1", type: "button"), N("@e2", type: "button"));
        Assert.Equal(2, flat.Roots.Count);
    }

    [Fact]
    public void Derives_states_drops_secure_values_and_exposes_identifiers_as_the_test_id_attribute()
    {
        var index = Project(SettingsNodes).Index;
        ProjectedNode ByName(string name) => index.First(entry => entry.Node.Name == name);

        Assert.Equal(S(("checked", false)), ByName("Airplane Mode").States);
        Assert.Equal("About", ByName("About").Node.Text);
        Assert.Equal("wifi", ByName("Search").Node.Value);
        var secure = ByName("Password");
        Assert.Null(secure.Node.Value);
        Assert.Equal(S(("secure", true)), secure.States);
        Assert.Equal("password", secure.Node.InputPurpose);
        Assert.Equal(S(("disabled", true), ("hidden", true)), ByName("Hidden").States);
        Assert.Equal("ABOUT", ByName("About").Node.TestId);
        Assert.Equal("About", ByName("About").Node.Attributes!["label"]);
        Assert.Equal("ABOUT", ByName("About").Node.Attributes!["resource-id"]);
        Assert.DoesNotContain("placeholder", ByName("About").Node.Attributes!.Keys);
        Assert.Equal("id=ABOUT", ByName("About").Selector);
        Assert.Null(ByName("Search").Selector);
        Assert.Equal(new BoundingBox(0, 47, 390, 44), ByName("Back").Node.Rect);
    }

    [Fact]
    public void Reports_the_accessibility_identifier_as_the_test_id_and_quotes_identifiers_with_spaces_in_the_selector()
    {
        var projected = SnapshotProjection.ProjectSnapshot([N("@e1", type: "button", identifier: "save button")], () =>
            "n1"
        );
        Assert.Equal("save button", projected.Roots[0].TestId);
        Assert.Equal("id=\"save button\"", projected.Index[0].Selector);
    }

    [Fact]
    public void Strips_the_at_prefix_off_refs_and_leaves_a_node_without_a_ref_unactionable()
    {
        var index = Project(
            N("@e7", type: "button"),
            N("e8", type: "button"),
            N(type: "static-text", label: "x")
        ).Index;
        Assert.Equal(["e7", "e8", ""], index.Select(entry => entry.Ref));
    }

    [Fact]
    public void Reads_the_viewport_off_the_application_node_else_off_the_rect_extent()
    {
        Assert.Equal(new ViewportSize(390, 844), SnapshotProjection.ViewportOf(SettingsNodes));
        Assert.Equal(
            new ViewportSize(110, 70),
            SnapshotProjection.ViewportOf([N(type: "button", rect: R(10, 20, 100, 50))])
        );
        Assert.Null(SnapshotProjection.ViewportOf([N(type: "button")]));
    }

    [Fact]
    public void Measures_system_bars_against_a_published_viewport_where_the_tree_alone_would_end_the_screen_at_its_lowest_window()
    {
        // A panel above the bottom of a 2400 px screen, at the bottom of a tree that reaches only 1800 px.
        RawNode[] nodes =
        [
            N(
                "@e1",
                depth: 0,
                type: "android.widget.FrameLayout",
                bundleId: "dev.e2e.benchmark",
                rect: R(0, 0, 1080, 1800)
            ),
            N("@e2", depth: 0, type: "android.widget.FrameLayout", bundleId: SystemUi, rect: R(0, 1700, 1080, 100)),
        ];
        var published = SnapshotProjection.ProjectSnapshot(nodes, () => "n", new ViewportSize(1080, 2400));
        Assert.Equal(new ViewportSize(1080, 2400), published.Viewport);
        Assert.Equal(2, published.Roots.Count);
        var inferred = SnapshotProjection.ProjectSnapshot(nodes, () => "n");
        Assert.Equal(new ViewportSize(1080, 1800), inferred.Viewport);
        Assert.Single(inferred.Roots);
    }

    [Fact]
    public void Leaves_the_Android_status_bar_and_navigation_bar_out_with_their_children_and_keeps_the_app_window()
    {
        var projected = Project(
            N(
                "@e1",
                depth: 0,
                type: "androidx.compose.ui.platform.ComposeView",
                bundleId: SystemUi,
                rect: R(0, 0, 1080, 63)
            ),
            N(
                "@e2",
                depth: 1,
                type: "android.widget.TextView",
                bundleId: SystemUi,
                label: "10:17",
                identifier: "com.android.systemui:id/clock",
                rect: R(11, 2, 136, 58)
            ),
            N(
                "@e3",
                depth: 1,
                type: "android.widget.FrameLayout",
                bundleId: SystemUi,
                label: "T-Mobile, three bars.",
                identifier: "com.android.systemui:id/mobile_combo",
                rect: R(797, 2, 61, 58)
            ),
            N(
                "@e4",
                depth: 0,
                type: "android.widget.FrameLayout",
                bundleId: "dev.e2e.benchmark",
                rect: R(0, 0, 1080, 2400)
            ),
            N(
                "@e5",
                depth: 1,
                type: "android.widget.TextView",
                bundleId: "dev.e2e.benchmark",
                label: "Hello",
                rect: R(0, 200, 1080, 60)
            ),
            N("@e6", depth: 0, type: "android.widget.FrameLayout", bundleId: SystemUi, rect: R(0, 2274, 1080, 126)),
            N(
                "@e7",
                depth: 1,
                type: "android.widget.ImageView",
                bundleId: SystemUi,
                label: "Back",
                rect: R(100, 2290, 100, 100)
            )
        );
        var window = Assert.Single(projected.Roots);
        Assert.Equal(["Hello"], ChildNames(window));
        Assert.Equal([null, "Hello"], Names(projected));
        Assert.Equal(new ViewportSize(1080, 2400), projected.Viewport);
    }

    [Fact]
    public void Leaves_out_status_icons_agent_device_reports_as_top_level_nodes_of_their_own_and_keeps_a_wide_popup_and_a_narrow_one_with_a_control_in_the_same_band()
    {
        var projected = Project(
            N(
                "@e1",
                type: "android.widget.TextView",
                bundleId: SystemUi,
                label: "11:25",
                identifier: "com.android.systemui:id/clock",
                rect: R(47, 47, 125, 43)
            ),
            N(
                "@e2",
                type: "android.widget.ImageView",
                bundleId: SystemUi,
                label: "Android System notification: ",
                rect: R(172, 1, 58, 135)
            ),
            N(
                "@e3",
                type: "android.widget.FrameLayout",
                bundleId: SystemUi,
                label: "T-Mobile, two bars.",
                identifier: "com.android.systemui:id/mobile_combo",
                rect: R(930, 39, 39, 58)
            ),
            N(
                "@e4",
                type: "android.widget.FrameLayout",
                bundleId: SystemUi,
                label: "Download complete",
                rect: R(40, 20, 1000, 150)
            ),
            N(
                "@e5",
                index: 5,
                depth: 0,
                type: "android.widget.FrameLayout",
                bundleId: SystemUi,
                label: "Screen recording",
                rect: R(80, 0, 400, 140)
            ),
            N(
                "@e6",
                index: 6,
                depth: 1,
                parentIndex: 5,
                type: "android.widget.Button",
                bundleId: SystemUi,
                label: "Stop",
                rect: R(300, 40, 120, 60)
            ),
            N(
                "@e7",
                depth: 0,
                type: "android.widget.FrameLayout",
                bundleId: "dev.e2e.benchmark",
                rect: R(0, 0, 1080, 2400)
            )
        );
        Assert.Equal(["Download complete", "Screen recording", null], projected.Roots.Select(root => root.Name));
        Assert.Contains("Stop", Names(projected));
    }

    [Fact]
    public void Keeps_a_systemui_window_that_covers_the_screen_and_every_window_on_a_platform_that_reports_no_package()
    {
        var shade = Project(
            N(
                "@e1",
                depth: 0,
                type: "android.widget.FrameLayout",
                bundleId: "dev.e2e.benchmark",
                rect: R(0, 0, 1080, 2400)
            ),
            N(
                "@e2",
                depth: 0,
                type: "android.widget.FrameLayout",
                bundleId: "com.android.systemui",
                rect: R(0, 0, 1080, 2400)
            ),
            N(
                "@e3",
                depth: 1,
                type: "android.widget.TextView",
                bundleId: "com.android.systemui",
                label: "No notifications",
                rect: R(0, 1000, 1080, 60)
            )
        );
        Assert.Equal(2, shade.Roots.Count);
        Assert.Contains("No notifications", Names(shade));

        var ios = Project(
            N("@e1", depth: 0, type: "Window", rect: R(0, 0, 390, 844)),
            N("@e2", depth: 0, type: "Window", rect: R(0, 0, 390, 47)),
            N("@e3", depth: 1, type: "StaticText", label: "9:41", rect: R(20, 10, 60, 20))
        );
        Assert.Equal(2, ios.Roots.Count);
    }

    [Fact]
    public void Keeps_a_compact_systemui_popup_at_an_edge_controls_included_while_the_full_width_bar_beside_it_goes()
    {
        var projected = Project(
            N(
                "@e1",
                depth: 0,
                type: "androidx.compose.ui.platform.ComposeView",
                bundleId: SystemUi,
                rect: R(0, 0, 1080, 63)
            ),
            N(
                "@e2",
                depth: 1,
                type: "android.widget.TextView",
                bundleId: SystemUi,
                label: "10:17",
                rect: R(11, 2, 136, 58)
            ),
            N("@e3", depth: 0, type: "android.widget.FrameLayout", bundleId: SystemUi, rect: R(80, 0, 920, 180)),
            N(
                "@e4",
                depth: 1,
                type: "android.widget.Button",
                bundleId: SystemUi,
                label: "Reply",
                rect: R(700, 100, 200, 60)
            ),
            N(
                "@e5",
                depth: 0,
                type: "android.widget.FrameLayout",
                bundleId: "dev.e2e.benchmark",
                rect: R(0, 0, 1080, 2400)
            ),
            N(
                "@e6",
                depth: 1,
                type: "android.widget.TextView",
                bundleId: "dev.e2e.benchmark",
                label: "Hello",
                rect: R(0, 200, 1080, 60)
            )
        );
        Assert.Equal(2, projected.Roots.Count);
        Assert.Contains("Reply", Names(projected));
        Assert.DoesNotContain("10:17", Names(projected));
    }

    [Fact]
    public void Reads_the_screen_off_the_largest_window_so_a_bar_that_is_a_window_itself_still_goes()
    {
        var projected = Project(
            N("@e1", depth: 0, type: "Window", bundleId: SystemUi, rect: R(0, 0, 1080, 63)),
            N(
                "@e2",
                depth: 1,
                type: "android.widget.TextView",
                bundleId: SystemUi,
                label: "10:17",
                rect: R(11, 2, 136, 58)
            ),
            N("@e3", depth: 0, type: "Window", bundleId: "dev.e2e.benchmark", rect: R(0, 0, 1080, 2400)),
            N(
                "@e4",
                depth: 1,
                type: "android.widget.TextView",
                bundleId: "dev.e2e.benchmark",
                label: "Hello",
                rect: R(0, 200, 1080, 60)
            )
        );
        Assert.Equal(new ViewportSize(1080, 2400), projected.Viewport);
        var window = Assert.Single(projected.Roots);
        Assert.Equal(["Hello"], ChildNames(window));
    }

    [Fact]
    public void Normalizes_XCTest_PascalCase_element_types_onto_the_same_vocabulary()
    {
        var projected = Project(
            N("e1", index: 0, depth: 0, type: "Application", label: "Settings", rect: R(0, 0, 390, 844)),
            N("e2", index: 1, parentIndex: 0, depth: 1, type: "NavigationBar", identifier: "Settings"),
            N("e3", index: 2, parentIndex: 1, depth: 2, type: "StaticText", label: "Settings"),
            N("e4", index: 3, parentIndex: 0, depth: 1, type: "CollectionView"),
            N("e5", index: 4, parentIndex: 3, depth: 2, type: "Cell"),
            N(
                "e6",
                index: 5,
                parentIndex: 4,
                depth: 3,
                type: "Button",
                label: "General",
                identifier: "com.apple.settings.general"
            ),
            N("e7", index: 6, parentIndex: 0, depth: 1, type: "SecureTextField", label: "Passcode", value: "1234")
        );
        Assert.Equal(
            ["application", "navigation-bar", "static-text", "collection-view", "cell", "button", "secure-text-field"],
            projected.Index.Select(entry => entry.Kind)
        );
        Assert.Equal(
            ["application", "navigation", "text", "collection-view", "listitem", "button", "textbox"],
            Roles(projected)
        );
        Assert.Equal(S(("secure", true)), projected.Index[6].States);
        Assert.Equal(new ViewportSize(390, 844), projected.Viewport);
        Assert.Equal("Settings", SnapshotProjection.ScreenTitle(projected, MobilePlatform.Ios));
    }

    [Fact]
    public void Reads_the_XCUIElementType_class_names_a_WebDriver_session_reports_as_the_native_XCTest_types()
    {
        RawNode[] native =
        [
            N("e1", index: 0, depth: 0, type: "Application", label: "Profiler", rect: R(0, 0, 390, 844)),
            N("e2", index: 1, parentIndex: 0, depth: 1, type: "NavigationBar", identifier: "Profiler"),
            N("e3", index: 2, parentIndex: 1, depth: 2, type: "StaticText", label: "Profiler"),
            N("e4", index: 3, parentIndex: 0, depth: 1, type: "Button", label: "CPU Load"),
            N("e5", index: 4, parentIndex: 0, depth: 1, type: "TextView", label: "Notes", value: "idle"),
            N("e6", index: 5, parentIndex: 0, depth: 1, type: "TabBar"),
            N("e7", index: 6, parentIndex: 5, depth: 2, type: "Button", label: "Home", selected: true),
            N("e8", index: 7, parentIndex: 5, depth: 2, type: "Button", label: "Settings"),
        ];
        var webDriver = native.Select(node => node with { Type = $"XCUIElementType{node.Type}" }).ToArray();
        static List<(string, string?)> KindsAndRoles(RawNode[] nodes) =>
            [.. Project(nodes).Index.Select(entry => (entry.Kind, entry.Node.Role))];
        Assert.Equal(KindsAndRoles(native), KindsAndRoles(webDriver));
        Assert.Equal(new ViewportSize(390, 844), Project(webDriver).Viewport);
    }

    [Fact]
    public void Reads_a_tab_bar_or_segmented_control_button_nested_in_an_Other_wrapper_as_a_tab()
    {
        var projected = Project(
            N("e1", index: 0, depth: 0, type: "Application", label: "Rechka"),
            N("e2", index: 1, parentIndex: 0, depth: 1, type: "TabBar", label: "Tab Bar"),
            N("e3", index: 2, parentIndex: 1, depth: 2, type: "Other", label: "Recordings"),
            N("e4", index: 3, parentIndex: 2, depth: 3, type: "Button", label: "Recordings", selected: true),
            N("e5", index: 4, parentIndex: 2, depth: 3, type: "Button", label: "Search"),
            N("e6", index: 5, parentIndex: 0, depth: 1, type: "SegmentedControl"),
            N("e7", index: 6, parentIndex: 5, depth: 2, type: "Other"),
            N("e8", index: 7, parentIndex: 6, depth: 3, type: "Button", label: "Weekly"),
            N("e9", index: 8, parentIndex: 0, depth: 1, type: "Other"),
            N("e10", index: 9, parentIndex: 8, depth: 2, type: "Button", label: "Save")
        );
        Assert.Equal(
            ["application", "tablist", "other", "tab", "tab", "tablist", "other", "tab", "other", "button"],
            Roles(projected)
        );
    }

    [Fact]
    public void Maps_iOS_composite_widgets_onto_the_vocabulary_roles_a_browser_reports_for_them()
    {
        var projected = Project(
            N("e1", index: 0, depth: 0, type: "Application", label: "Shop"),
            N("e2", index: 1, parentIndex: 0, depth: 1, type: "TabBar"),
            N("e3", index: 2, parentIndex: 1, depth: 2, type: "Button", label: "Cart", selected: true),
            N("e4", index: 3, parentIndex: 0, depth: 1, type: "SegmentedControl"),
            N("e5", index: 4, parentIndex: 3, depth: 2, type: "Button", label: "Weekly"),
            N("e6", index: 5, parentIndex: 0, depth: 1, type: "ProgressIndicator", label: "Upload", value: "40%"),
            N("e7", index: 6, parentIndex: 0, depth: 1, type: "ActivityIndicator", label: "Loading"),
            N("e8", index: 7, parentIndex: 0, depth: 1, type: "Stepper", label: "Quantity", value: "2"),
            N("e9", index: 8, parentIndex: 0, depth: 1, type: "Toolbar"),
            N("e10", index: 9, parentIndex: 0, depth: 1, type: "Menu"),
            N("e11", index: 10, parentIndex: 9, depth: 2, type: "MenuItem", label: "Copy"),
            N("e12", index: 11, parentIndex: 0, depth: 1, type: "RadioGroup"),
            N("e13", index: 12, parentIndex: 11, depth: 2, type: "RadioButton", label: "Card"),
            N("e14", index: 13, parentIndex: 0, depth: 1, type: "Table"),
            N("e15", index: 14, parentIndex: 13, depth: 2, type: "TableRow"),
            N("e16", index: 15, parentIndex: 0, depth: 1, type: "Group"),
            N("e17", index: 16, parentIndex: 0, depth: 1, type: "Other"),
            N("e18", index: 17, parentIndex: 0, depth: 1, type: "PickerWheel")
        );
        Assert.Equal(
            [
                "application",
                "tablist",
                "tab",
                "tablist",
                "tab",
                "progressbar",
                "status",
                "spinbutton",
                "toolbar",
                "menu",
                "menuitem",
                "radiogroup",
                "radio",
                "table",
                "row",
                "group",
                "other",
                "picker-wheel",
            ],
            Roles(projected)
        );
        Assert.Equal("40%", projected.Index[5].Node.Value);
        Assert.Equal(S(("selected", true)), projected.Index[2].States);

        // Only a tab container's buttons are tabs; the toolbar's stay buttons.
        var toolbar = Project(
            N("e1", index: 0, depth: 0, type: "Toolbar"),
            N("e2", index: 1, parentIndex: 0, depth: 1, type: "Button", label: "Share")
        );
        Assert.Equal(["toolbar", "button"], Roles(toolbar));
    }

    [Fact]
    public void Maps_Android_composite_widgets_including_the_nested_tab_and_bottom_navigation_item_classes()
    {
        var projected = Project(
            N("e1", index: 0, depth: 0, type: "android.widget.FrameLayout"),
            N("e2", index: 1, parentIndex: 0, depth: 1, type: "com.google.android.material.tabs.TabLayout"),
            N(
                "e3",
                index: 2,
                parentIndex: 1,
                depth: 2,
                type: "com.google.android.material.tabs.TabLayout$TabView",
                label: "Open"
            ),
            N(
                "e4",
                index: 3,
                parentIndex: 0,
                depth: 1,
                type: "com.google.android.material.bottomnavigation.BottomNavigationView"
            ),
            N(
                "e5",
                index: 4,
                parentIndex: 3,
                depth: 2,
                type: "com.google.android.material.bottomnavigation.BottomNavigationItemView",
                label: "Home"
            ),
            N("e6", index: 5, parentIndex: 0, depth: 1, type: "android.widget.ProgressBar", label: "Upload"),
            N("e7", index: 6, parentIndex: 0, depth: 1, type: "android.widget.RadioGroup"),
            N("e8", index: 7, parentIndex: 6, depth: 2, type: "android.widget.RadioButton", label: "Card"),
            N("e9", index: 8, parentIndex: 0, depth: 1, type: "androidx.appcompat.widget.Toolbar"),
            N("e10", index: 9, parentIndex: 0, depth: 1, type: "android.widget.NumberPicker"),
            N("e11", index: 10, parentIndex: 0, depth: 1, type: "android.widget.TabWidget"),
            N("e12", index: 11, parentIndex: 0, depth: 1, type: "android.widget.AbsListView", identifier: "fruit-list")
        );
        Assert.Equal(
            [
                "frame-layout",
                "tab-layout",
                "tab-layout$tab-view",
                "bottom-navigation-view",
                "bottom-navigation-item-view",
                "progress-bar",
                "radio-group",
                "radio-button",
                "toolbar",
                "number-picker",
                "tab-widget",
                "abs-list-view",
            ],
            projected.Index.Select(entry => entry.Kind)
        );
        Assert.Equal(
            [
                "group",
                "tablist",
                "tab",
                "tablist",
                "tab",
                "progressbar",
                "radiogroup",
                "radio",
                "toolbar",
                "spinbutton",
                "tablist",
                "list",
            ],
            Roles(projected)
        );
    }

    [Fact]
    public void Names_an_Android_node_by_its_content_description_keeps_its_text_and_reads_heading_role_description_checked_and_placeholder()
    {
        var projected = Project(
            N("e1", index: 0, depth: 0, type: "android.widget.FrameLayout"),
            N(
                "e2",
                index: 1,
                parentIndex: 0,
                depth: 1,
                type: "android.widget.TextView",
                label: "Plain controls, every state exposed",
                contentDescription: "Inventory heading",
                heading: true,
                identifier: "inventory-header"
            ),
            N("e3", index: 2, parentIndex: 0, depth: 1, type: "android.view.View", roleDescription: "Tab List"),
            N(
                "e4",
                index: 3,
                parentIndex: 2,
                depth: 2,
                type: "android.view.View",
                label: "Fields",
                roleDescription: "Tab",
                selected: true
            ),
            N(
                "e5",
                index: 4,
                parentIndex: 0,
                depth: 1,
                type: "android.widget.EditText",
                label: "Ada Lovelace",
                value: "Ada Lovelace",
                contentDescription: "Name field",
                placeholder: "Type your name",
                editable: true
            ),
            N(
                "e6",
                index: 5,
                parentIndex: 0,
                depth: 1,
                type: "android.widget.EditText",
                label: "Type your name",
                value: "Type your name",
                contentDescription: "Name field",
                placeholder: "Type your name",
                hintShowing: true,
                editable: true
            ),
            N(
                "e7",
                index: 6,
                parentIndex: 0,
                depth: 1,
                type: "android.widget.Switch",
                label: "Wi-Fi switch",
                @checked: false
            ),
            N(
                "e8",
                index: 7,
                parentIndex: 0,
                depth: 1,
                type: "android.widget.RadioButton",
                label: "Medium",
                @checked: true
            ),
            N(
                "e9",
                index: 8,
                parentIndex: 0,
                depth: 1,
                type: "android.view.View",
                label: "Plain",
                roleDescription: "Summary"
            ),
            N(
                "e10",
                index: 9,
                parentIndex: 0,
                depth: 1,
                type: "android.widget.TextView",
                label: "Total",
                contentDescription: ""
            )
        );
        var entries = projected.Index;
        var (header, tablist, tab, filled, empty, toggle, radio, plain, total) = (
            entries[1],
            entries[2],
            entries[3],
            entries[4],
            entries[5],
            entries[6],
            entries[7],
            entries[8],
            entries[9]
        );

        Assert.Equal("heading", header.Node.Role);
        Assert.Equal("Inventory heading", header.Node.Name);
        Assert.Equal("Plain controls, every state exposed", header.Node.Text);
        Assert.Equal("inventory-header", header.Node.TestId);
        Assert.Equal("tablist", tablist.Node.Role);
        Assert.Equal("tab", tab.Node.Role);
        Assert.Equal("Fields", tab.Node.Name);
        Assert.Equal("Fields", tab.Node.Text);
        Assert.True(tab.Node.States!.Selected);
        Assert.Equal("textbox", filled.Node.Role);
        Assert.Equal("Name field", filled.Node.Name);
        Assert.Equal("Ada Lovelace", filled.Node.Text);
        Assert.Equal("Ada Lovelace", filled.Node.Value);
        Assert.Equal("Type your name", filled.Node.Attributes!["placeholder"]);

        // An empty field shows its hint as its text; the hint flag says it holds nothing.
        Assert.Equal("textbox", empty.Node.Role);
        Assert.Equal("Name field", empty.Node.Name);
        Assert.Equal("Type your name", empty.Node.Text);
        Assert.Equal("Type your name", empty.Node.Attributes!["placeholder"]);
        Assert.Null(empty.Node.Value);
        Assert.Equal("switch", toggle.Node.Role);
        Assert.Equal("Wi-Fi switch", toggle.Node.Name);
        Assert.Equal(S(("checked", false)), toggle.States);
        Assert.Equal("radio", radio.Node.Role);
        Assert.Equal(S(("checked", true)), radio.States);

        // A role description outside the vocabulary leaves the class role; an empty description leaves the label as the name.
        Assert.Equal("group", plain.Node.Role);
        Assert.Equal("Plain", plain.Node.Name);
        Assert.Equal("text", total.Node.Role);
        Assert.Equal("Total", total.Node.Name);
        Assert.Equal("Total", total.Node.Text);
        Assert.DoesNotContain("placeholder", total.Node.Attributes!.Keys);
    }

    [Fact]
    public void Reads_an_Android_node_described_as_a_Link_as_a_link_once_per_name()
    {
        var projected = Project(
            N("e1", index: 0, depth: 0, type: "android.widget.FrameLayout"),
            N(
                "e2",
                index: 1,
                parentIndex: 0,
                depth: 1,
                type: "android.view.View",
                label: "Add note",
                roleDescription: "Link"
            ),
            N(
                "e3",
                index: 2,
                parentIndex: 0,
                depth: 1,
                type: "android.view.View",
                label: "Go to home screen",
                roleDescription: "Link"
            ),
            N(
                "e4",
                index: 3,
                parentIndex: 2,
                depth: 2,
                type: "android.widget.Button",
                label: "Go to home screen",
                roleDescription: "Link"
            ),
            N("e5", index: 4, parentIndex: 0, depth: 1, type: "android.widget.TextView", label: "Read the terms"),
            N(
                "e6",
                index: 5,
                parentIndex: 4,
                depth: 2,
                type: "android.widget.Button",
                label: "terms",
                roleDescription: "Link"
            ),
            N(
                "e7",
                index: 6,
                parentIndex: 0,
                depth: 1,
                type: "android.view.View",
                label: "Order 42",
                roleDescription: "Link",
                enabled: false
            ),
            N(
                "e8",
                index: 7,
                parentIndex: 6,
                depth: 2,
                type: "android.widget.Button",
                label: "Track parcel",
                roleDescription: "Link"
            ),
            N("e9", index: 8, parentIndex: 0, depth: 1, type: "android.view.View", roleDescription: "Link"),
            N("e10", index: 9, parentIndex: 8, depth: 2, type: "android.widget.Button", roleDescription: "Link"),
            N(
                "e11",
                index: 10,
                parentIndex: 0,
                depth: 1,
                type: "android.view.View",
                label: "Docs",
                roleDescription: "Link"
            ),
            N("e12", index: 11, parentIndex: 10, depth: 2, type: "android.view.ViewGroup"),
            N(
                "e13",
                index: 12,
                parentIndex: 11,
                depth: 3,
                type: "android.widget.Button",
                label: "Docs",
                roleDescription: "Link"
            ),
            N(
                "e14",
                index: 13,
                parentIndex: 0,
                depth: 1,
                type: "android.view.View",
                label: "Help",
                roleDescription: "Link"
            ),
            N(
                "e15",
                index: 14,
                parentIndex: 13,
                depth: 2,
                type: "android.view.View",
                label: "Help",
                roleDescription: "Link"
            ),
            N(
                "e16",
                index: 15,
                parentIndex: 0,
                depth: 1,
                type: "android.view.View",
                label: "Share",
                roleDescription: "Link"
            ),
            N("e17", index: 16, parentIndex: 15, depth: 2, type: "android.widget.Button", label: "Share"),
            N(
                "e18",
                index: 17,
                parentIndex: 0,
                depth: 1,
                type: "android.view.View",
                label: "Home",
                contentDescription: "Go to home",
                roleDescription: "Link"
            ),
            N(
                "e19",
                index: 18,
                parentIndex: 17,
                depth: 2,
                type: "android.widget.Button",
                label: "Home",
                roleDescription: "Link"
            ),
            N(
                "e20",
                index: 19,
                parentIndex: 0,
                depth: 1,
                type: "android.view.View",
                label: "Profile",
                roleDescription: "Link",
                enabled: false
            ),
            N(
                "e21",
                index: 20,
                parentIndex: 19,
                depth: 2,
                type: "android.widget.Button",
                label: "Profile",
                roleDescription: "Link",
                enabled: true
            ),
            N(
                "e22",
                index: 21,
                parentIndex: 0,
                depth: 1,
                type: "android.widget.TextView",
                label: "Terms",
                enabled: false
            ),
            N(
                "e23",
                index: 22,
                parentIndex: 21,
                depth: 2,
                type: "android.widget.Button",
                label: "Terms",
                roleDescription: "Link",
                enabled: true
            ),
            N(
                "e24",
                index: 23,
                parentIndex: 19,
                depth: 2,
                type: "android.widget.Button",
                label: "Edit",
                roleDescription: "Link",
                enabled: true
            )
        );
        var nodes = projected.Index.Skip(1).Select(entry => $"{entry.Node.Role} {entry.Node.Name}".Trim()).ToArray();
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
        bool Disabled(string reference) =>
            projected.Index.First(entry => entry.Ref == reference).Node.States?.Disabled == true;
        Assert.Equal(
            [true, false, true, false, true, false],
            new[] { "e7", "e8", "e21", "e24", "e22", "e23" }.Select(Disabled)
        );
    }

    [Fact]
    public void Reads_the_role_and_state_React_Native_spells_into_an_iOS_accessibility_value_and_reports_the_rest_as_the_value()
    {
        var projected = Project(
            N("e1", index: 0, depth: 0, type: "Application", label: "Benchmark"),
            N(
                "e2",
                index: 1,
                parentIndex: 0,
                depth: 1,
                type: "Other",
                label: "Newsletter",
                value: "checkbox, unchecked",
                identifier: "newsletter-checkbox"
            ),
            N("e3", index: 2, parentIndex: 0, depth: 1, type: "Other", label: "Newsletter", value: "checkbox, checked"),
            N(
                "e4",
                index: 3,
                parentIndex: 0,
                depth: 1,
                type: "Other",
                label: "Small",
                value: "radio button, checked",
                selected: true
            ),
            N(
                "e5",
                index: 4,
                parentIndex: 0,
                depth: 1,
                type: "Other",
                label: "Medium",
                value: "radio button, unchecked"
            ),
            N("e6", index: 5, parentIndex: 0, depth: 1, type: "Other", label: "Terms", value: "checkbox, mixed"),
            N("e7", index: 6, parentIndex: 0, depth: 1, type: "Other", label: "Filters", value: "menu, expanded"),
            N("e8", index: 7, parentIndex: 0, depth: 1, type: "Other", label: "More", value: "menu, collapsed, busy"),
            N("e9", index: 8, parentIndex: 0, depth: 1, type: "Other", label: "Volume", value: "spin button, 40%"),
            N("e10", index: 9, parentIndex: 0, depth: 1, type: "Other", label: "Home", value: "tab", selected: true),
            N(
                "e11",
                index: 10,
                parentIndex: 0,
                depth: 1,
                type: "Other",
                label: "Upload",
                value: "progress bar, 3 of 5, almost done"
            ),
            N("e12", index: 11, parentIndex: 0, depth: 1, type: "Other", label: "Note", value: "checkboxes are fun"),
            N("e13", index: 12, parentIndex: 0, depth: 1, type: "Switch", label: "Wi-Fi", value: "1"),
            N("e14", index: 13, parentIndex: 0, depth: 1, type: "Other", label: "Tabs", value: "tab list")
        );
        var nodes = projected.Index.Skip(1).ToList();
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
            nodes.Select(entry => entry.Node.Role)
        );
        Assert.Equal(
            [
                S(("checked", false)),
                S(("checked", true)),
                S(("selected", true), ("checked", true)),
                S(("checked", false)),
                S(),
                S(("expanded", true)),
                S(("expanded", false)),
                S(),
                S(("selected", true)),
                S(),
                S(),
                S(("checked", true)),
                S(),
            ],
            nodes.Select(entry => entry.States)
        );

        // The descriptor and state words are stripped; a value the app set, and a state the contract has no field for, stay.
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
            nodes.Select(entry => entry.Node.Value)
        );
        Assert.Equal("Newsletter", nodes[0].Node.Name);
        Assert.Equal("newsletter-checkbox", nodes[0].Node.TestId);
        Assert.Equal("id=newsletter-checkbox", nodes[0].Selector);

        // The platform kind is kept for selectors: `role=Other` still finds the view.
        Assert.Equal("other", projected.Index[1].Kind);

        // Android never writes this shape; a value that happens to start with a word from the list is a value.
        var android = Project(N("e1", type: "android.widget.TextView", label: "Kind", value: "checkbox, unchecked"));
        Assert.Equal("text", android.Index[0].Node.Role);
        Assert.Equal("checkbox, unchecked", android.Index[0].Node.Value);

        // A native iOS control's value is content, whatever words it starts with: only an `Other` carries the encoding.
        var field = Project(N("e1", type: "TextField", label: "Kind", value: "checkbox, unchecked"));
        Assert.Equal("textbox", field.Index[0].Node.Role);
        Assert.Equal("checkbox, unchecked", field.Index[0].Node.Value);
        Assert.DoesNotContain("checked", field.Index[0].States.Keys);

        // An empty iOS field reports its placeholder as its value, with no flag saying so (examples/with-expo's TextInput, agent-device 0.21.28, iOS 26.5).
        var empty = Project(
            N(
                "e1",
                type: "TextField",
                label: "Name",
                value: "Ada Lovelace",
                placeholder: "Ada Lovelace",
                identifier: "name",
                editable: true
            )
        );
        Assert.Equal("textbox", empty.Index[0].Node.Role);
        Assert.Equal("Name", empty.Index[0].Node.Name);
        Assert.Equal("Ada Lovelace", empty.Index[0].Node.Attributes!["placeholder"]);
        Assert.Null(empty.Index[0].Node.Value);

        // Typed text that differs from the placeholder is the value.
        var typed = Project(
            N("e1", type: "TextField", label: "Name", value: "Ada", placeholder: "Ada Lovelace", editable: true)
        );
        Assert.Equal("Ada", typed.Index[0].Node.Value);

        // A static text whose value matches some placeholder is not a field showing its hint.
        var text = Project(
            N("e1", type: "StaticText", label: "Hint", value: "Ada Lovelace", placeholder: "Ada Lovelace")
        );
        Assert.Equal("Ada Lovelace", text.Index[0].Node.Value);
        Assert.Empty(android.Index[0].States);
    }

    [Fact]
    public void Reads_the_placeholder_an_empty_Compose_Multiplatform_field_folds_into_its_label()
    {
        // examples/with-kotlin-multiplatform on iOS 27 (agent-device 0.21.33's XCTest tree, Compose Multiplatform 1.12.1):
        // the field has no placeholder attribute; it appends the text it draws to its label.
        static ProjectedSnapshot Field(
            string label,
            IReadOnlyList<RawNode> children,
            string? type = null,
            bool editable = true,
            string? value = null
        ) =>
            Project([
                N("e1", index: 0, depth: 0, type: "Application", label: "with-kotlin-multiplatform"),
                N(
                    "e2",
                    index: 1,
                    parentIndex: 0,
                    depth: 1,
                    type: type ?? "TextView",
                    label: label,
                    identifier: "name",
                    editable: editable,
                    value: value
                ),
                .. children.Select(
                    (child, offset) =>
                        child with
                        {
                            Ref = $"e{3 + offset}",
                            Index = 2 + offset,
                            ParentIndex = 1,
                            Depth = 2,
                        }
                ),
            ]);

        var hint = N(type: "StaticText", label: "Ada Lovelace");
        var empty = Field("Name, Ada Lovelace", [hint]);
        Assert.Equal(["with-kotlin-multiplatform", "Name"], Names(empty));
        Assert.Equal("textbox", empty.Index[1].Node.Role);
        Assert.Equal("Ada Lovelace", empty.Index[1].Node.Attributes!["placeholder"]);
        Assert.Empty(empty.Index[1].Node.Children ?? []);

        // getAttribute('label') is the device's own label, as Appium reads it, not the folded name.
        Assert.Equal("Name, Ada Lovelace", empty.Index[1].Node.Attributes!["label"]);

        // Typed text drops the placeholder from the label and is the value.
        var typed = Field("Name", [], value: "Grace");
        Assert.Equal("Name", typed.Index[1].Node.Name);
        Assert.Equal("Grace", typed.Index[1].Node.Value);

        // Anything but one text that ends the label stays as reported.
        foreach (
            var (label, children, type, editable, value) in new (string, RawNode[], string?, bool, string?)[]
            {
                ("Name, Ada Lovelace", [hint], null, true, "Ada"),
                ("Name, Ada Lovelace", [hint], "Other", false, null),
                ("Name, Ada Lovelace", [hint, N(type: "Button", label: "Clear")], null, true, null),
                ("Name, Ada Lovelace", [N(type: "Image", label: "Ada Lovelace")], null, true, null),
                ("Name, Grace Hopper", [hint], null, true, null),
                // A label equal to the text it holds may be the field's own name (a Material label drawn inside).
                ("Ada Lovelace", [hint], null, true, null),
            }
        )
        {
            var kept = Field(label, children, type, editable, value).Index[1].Node;
            Assert.Equal(label, kept.Name);
            Assert.DoesNotContain("placeholder", kept.Attributes!.Keys);
            Assert.Equal(children.Length, kept.Children!.Count);
        }
    }

    [Fact]
    public void Keeps_the_value_of_an_iOS_field_whose_text_is_also_its_label_and_drops_only_the_Android_text_view_echo()
    {
        var projected = Project(
            N("e1", index: 0, depth: 0, type: "Application", label: "Benchmark"),
            N(
                "e2",
                index: 1,
                parentIndex: 0,
                depth: 1,
                type: "TextField",
                label: "tester",
                value: "tester",
                identifier: "username-input"
            ),
            N(
                "e3",
                index: 2,
                parentIndex: 0,
                depth: 1,
                type: "TextView",
                label: "Notes long enough",
                value: "Notes long enough"
            ),
            N("e4", index: 3, parentIndex: 0, depth: 1, type: "StaticText", label: "Row 1", value: "Row 1"),
            N(
                "e5",
                index: 4,
                parentIndex: 0,
                depth: 1,
                type: "android.widget.TextView",
                label: "Airplane mode",
                value: "Airplane mode"
            ),
            N(
                "e6",
                index: 5,
                parentIndex: 0,
                depth: 1,
                type: "android.widget.EditText",
                label: "tester",
                value: "tester"
            ),
            N(
                "e7",
                index: 6,
                parentIndex: 0,
                depth: 1,
                type: "android.widget.TextView",
                label: "PIN",
                value: "PIN",
                editable: true
            ),
            N("e8", index: 7, parentIndex: 0, depth: 1, type: "android.widget.TextView", label: "Total", value: "42")
        );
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
    public void Maps_Android_view_classes_drops_echoed_values_and_titles_the_screen_from_the_toolbar()
    {
        var projected = Project(
            N("e1", index: 0, depth: 0, type: "android.widget.FrameLayout"),
            N(
                "e2",
                index: 1,
                parentIndex: 0,
                depth: 1,
                type: "android.widget.FrameLayout",
                label: "Network & internet",
                identifier: "com.android.settings:id/collapsing_toolbar"
            ),
            N(
                "e3",
                index: 2,
                parentIndex: 0,
                depth: 1,
                type: "androidx.recyclerview.widget.RecyclerView",
                identifier: "com.android.settings:id/recycler_view"
            ),
            N("e4", index: 3, parentIndex: 2, depth: 2, type: "android.widget.LinearLayout"),
            N(
                "e5",
                index: 4,
                parentIndex: 3,
                depth: 3,
                type: "android.widget.TextView",
                label: "Airplane mode",
                value: "Airplane mode",
                identifier: "android:id/title"
            ),
            N("e6", index: 5, parentIndex: 3, depth: 3, type: "android.widget.Switch"),
            N(
                "e7",
                index: 6,
                parentIndex: 2,
                depth: 2,
                type: "android.widget.EditText",
                label: "Search",
                value: "wifi"
            ),
            N("e8", index: 7, parentIndex: 2, depth: 2, type: "android.widget.ImageButton", label: "Back")
        );
        Assert.Equal(
            [
                "frame-layout",
                "frame-layout",
                "recycler-view",
                "linear-layout",
                "text-view",
                "switch",
                "edit-text",
                "image-button",
            ],
            projected.Index.Select(entry => entry.Kind)
        );
        Assert.Equal(["group", "group", "list", "group", "text", "switch", "textbox", "button"], Roles(projected));
        var title = projected.Index[4].Node;
        Assert.Equal("Airplane mode", title.Name);
        Assert.Null(title.Value);
        Assert.Equal("wifi", projected.Index[6].Node.Value);
        Assert.Equal("android:id/title", title.TestId);
        Assert.Equal("Network & internet", SnapshotProjection.ScreenTitle(projected, MobilePlatform.Android));
        Assert.Null(
            SnapshotProjection.ScreenTitle(
                Project(N("e1", type: "android.widget.FrameLayout", label: "x")),
                MobilePlatform.Android
            )
        );
    }

    [Fact]
    public void Marks_an_Android_password_EditText_secure_by_attribute_and_leaves_a_plain_EditText_its_value()
    {
        var projected = Project(
            N("e1", index: 0, depth: 0, type: "android.widget.FrameLayout", rect: R(0, 0, 390, 844)),
            N(
                "e2",
                index: 1,
                parentIndex: 0,
                depth: 1,
                type: "android.widget.EditText",
                label: "Email",
                value: "oskar@example.com",
                editable: true,
                password: false
            ),
            N(
                "e3",
                index: 2,
                parentIndex: 0,
                depth: 1,
                type: "android.widget.EditText",
                label: "Password",
                value: "hunter2",
                editable: true,
                password: true,
                identifier: "com.example:id/password",
                rect: R(0, 270, 390, 44)
            ),
            N(
                "e4",
                index: 3,
                parentIndex: 0,
                depth: 1,
                type: "com.example.PinView",
                label: "PIN",
                value: "1234",
                editable: true,
                password: true
            ),
            N(
                "e5",
                index: 4,
                parentIndex: 0,
                depth: 1,
                type: "android.widget.TextView",
                label: "Forgot?",
                editable: false
            )
        );
        var (email, password, pin, note) = (
            projected.Index[1],
            projected.Index[2],
            projected.Index[3],
            projected.Index[4]
        );
        Assert.Equal("textbox", email.Node.Role);
        Assert.Equal("Email", email.Node.Name);
        Assert.Equal("oskar@example.com", email.Node.Value);
        Assert.Equal(S(("readonly", false)), email.States);
        Assert.Null(email.Node.InputPurpose);
        Assert.Equal("textbox", password.Node.Role);
        Assert.Equal("Password", password.Node.Name);
        Assert.Equal("password", password.Node.InputPurpose);
        Assert.Equal(S(("secure", true), ("readonly", false)), password.States);
        Assert.Equal("com.example:id/password", password.Node.TestId);
        Assert.Null(password.Node.Value);

        // A custom input class the maps do not know is a textbox once the platform says it is editable.
        Assert.Equal("pin-view", pin.Kind);
        Assert.Equal("textbox", pin.Node.Role);
        Assert.Equal("password", pin.Node.InputPurpose);
        Assert.Equal(S(("secure", true), ("readonly", false)), pin.States);
        Assert.Null(pin.Node.Value);
        Assert.Equal("text", note.Node.Role);
    }

    [Fact]
    public void Reports_a_text_field_read_only_only_where_the_platform_says_whether_it_takes_text()
    {
        var projected = Project(
            N("e1", type: "android.widget.EditText", label: "Name", editable: true),
            N("e2", type: "android.widget.EditText", label: "Order id", editable: false),
            N("e3", type: "TextField", label: "City"),
            N("e4", type: "android.widget.Spinner", label: "Country", editable: false),
            N("e5", type: "android.widget.TextView", label: "Hint", editable: false),
            N("e6", type: "android.widget.Spinner", label: "Search city", editable: true),
            // agent-device 0.21.40 fills in `editable: true` for every iOS text field
            // and text view from the element type, so the flag says nothing there.
            N("e7", type: "TextView", label: "Terms", editable: true),
            N("e8", type: "TextField", label: "Street", editable: true),
            N("e9", type: "android.widget.EditText", label: "Zip")
        );
        var nodes = projected.Index.Select(entry => entry.Node).ToList();
        var (name, orderId, city, country, hint, searchCity, terms, street, zip) = (
            nodes[0],
            nodes[1],
            nodes[2],
            nodes[3],
            nodes[4],
            nodes[5],
            nodes[6],
            nodes[7],
            nodes[8]
        );
        Assert.Equal("textbox", name.Role);
        Assert.Equal(false, name.States!.Readonly);
        Assert.Equal("textbox", orderId.Role);
        Assert.Equal(true, orderId.States!.Readonly);
        // No flag: unknown, so no state, rather than an editable guess.
        Assert.Equal("textbox", city.Role);
        Assert.Null(city.States!.Readonly);
        // A picker takes no typed text, yet is not read-only.
        Assert.Null(country.States!.Readonly);
        Assert.Null(hint.States!.Readonly);
        // A combobox the platform says takes text is editable.
        Assert.Equal("combobox", searchCity.Role);
        Assert.Equal(false, searchCity.States!.Readonly);
        // An iOS flag is a guess from the element type: no state, so a read-only text view does not pass as editable.
        Assert.Equal("textbox", terms.Role);
        Assert.Null(terms.States!.Readonly);
        Assert.Equal("textbox", street.Role);
        Assert.Null(street.States!.Readonly);
        // An Android field with no flag is unknown too, not read-only.
        Assert.Equal("textbox", zip.Role);
        Assert.Null(zip.States!.Readonly);
    }

    [Fact]
    public void Reads_a_field_empty_by_its_value_and_any_other_node_by_the_text_or_value_below_it_on_a_located_node_only()
    {
        var projected = Project(
            N("e1", index: 0, depth: 0, type: "other", rect: new Rect(0, 0, 390, 844)),
            N("e2", index: 1, parentIndex: 0, depth: 1, type: "text-field", label: "Email"),
            N("e3", index: 2, parentIndex: 0, depth: 1, type: "text-field", label: "Name", value: "Ada"),
            N("e4", index: 3, parentIndex: 0, depth: 1, type: "secure-text-field", label: "Password"),
            N("e5", index: 4, parentIndex: 0, depth: 1, type: "other", identifier: "cart"),
            N("e6", index: 5, parentIndex: 4, depth: 2, type: "static-text", label: "1 item"),
            N("e7", index: 6, parentIndex: 0, depth: 1, type: "other", identifier: "toolbar"),
            N("e8", index: 7, parentIndex: 6, depth: 2, type: "image"),
            N("e9", index: 8, parentIndex: 0, depth: 1, type: "other", identifier: "sign-in"),
            N("e10", index: 9, parentIndex: 8, depth: 2, type: "text-field", label: "Username"),
            N(
                "e11",
                index: 10,
                parentIndex: 8,
                depth: 2,
                type: "secure-text-field",
                label: "Password",
                value: "hunter2"
            )
        );
        var nodes = projected.Index.Select(entry => entry.Node).ToList();
        var (email, name, password, cart, toolbar, signIn) = (
            nodes[1],
            nodes[2],
            nodes[3],
            nodes[4],
            nodes[6],
            nodes[8]
        );
        // A field's label is not what it holds.
        Assert.Equal(true, SnapshotProjection.WithEmptyState(email).States?.Empty);
        Assert.Equal(false, SnapshotProjection.WithEmptyState(name).States?.Empty);
        Assert.Null(SnapshotProjection.WithEmptyState(password).States?.Empty);
        // A container shows what its children show.
        Assert.Equal(false, SnapshotProjection.WithEmptyState(cart).States?.Empty);
        Assert.Equal(true, SnapshotProjection.WithEmptyState(toolbar).States?.Empty);
        // A field below counts by its value alone, and a secure one not at all.
        Assert.Equal(true, SnapshotProjection.WithEmptyState(signIn).States?.Empty);
        // The observation tree carries no empty state.
        Assert.DoesNotContain(projected.Index, entry => entry.Node.States?.Empty is not null);
    }

    [Fact]
    public void Keeps_a_role_that_already_takes_text_when_the_platform_reports_it_editable_and_trusts_the_flag_on_a_control_role()
    {
        var projected = Project(
            N("e1", type: "searchbox", label: "Search", editable: true),
            N("e2", type: "android.widget.Spinner", label: "Country", editable: true),
            N("e3", type: "android.widget.Button", label: "Submit", editable: true),
            N("e4", type: "android.widget.Button", label: "Cancel", editable: false),
            N("e5", type: "android.widget.Button", label: "Later")
        );
        Assert.Equal(["searchbox", "combobox", "textbox", "button", "button"], Roles(projected));
    }

    [Fact]
    public void Reads_an_iOS_title_from_the_bar_identifier_only_when_the_bar_shows_that_text()
    {
        Assert.Equal("General", SnapshotProjection.ScreenTitle(Project(SettingsNodes), MobilePlatform.Ios));
        var pushed = Project(
            N("@e1", depth: 0, type: "NavigationBar", label: "Benchmark Examples", identifier: "Today"),
            N("@e2", depth: 1, type: "Button", label: "Benchmark Examples"),
            N("@e3", depth: 1, type: "StaticText", label: "Today")
        );
        Assert.Equal("Today", SnapshotProjection.ScreenTitle(pushed, MobilePlatform.Ios));
        Assert.Null(
            SnapshotProjection.ScreenTitle(
                Project(N("@e1", type: "NavigationBar", identifier: "About")),
                MobilePlatform.Ios
            )
        );
        Assert.Null(
            SnapshotProjection.ScreenTitle(
                Project(
                    N("@e1", depth: 0, type: "NavigationBar", identifier: "MyApp.InboxController"),
                    N("@e2", depth: 1, type: "Button", label: "Back")
                ),
                MobilePlatform.Ios
            )
        );
        var untitled = Project(
            N("@e1", depth: 0, type: "NavigationBar", identifier: "_TtGC7SwiftUI32NavigationStackHosting"),
            N("@e2", depth: 1, type: "Button", label: "Share")
        );
        Assert.Null(SnapshotProjection.ScreenTitle(untitled, MobilePlatform.Ios));
        var textOnly = Project(
            N("@e1", depth: 0, type: "navigation-bar"),
            N("@e2", depth: 1, type: "static-text", label: "About")
        );
        Assert.Null(SnapshotProjection.ScreenTitle(textOnly, MobilePlatform.Ios));
        Assert.Null(
            SnapshotProjection.ScreenTitle(
                Project(N("@e1", type: "NavigationBar", label: "Settings", identifier: " ")),
                MobilePlatform.Ios
            )
        );
        Assert.Null(SnapshotProjection.ScreenTitle(Project(N("@e1", type: "button", label: "Go")), MobilePlatform.Ios));
    }

    [Fact]
    public void Never_reads_an_Android_toolbar_resource_id_as_its_title()
    {
        var untitled = Project(N("e1", type: "android.view.ViewGroup", identifier: "com.example:id/toolbar"));
        Assert.Null(SnapshotProjection.ScreenTitle(untitled, MobilePlatform.Android));
    }

    [Fact]
    public void Uses_a_bare_Heading_as_a_screen_title_only_on_iOS()
    {
        var projected = Project(
            N("e1", type: "Window", rect: new Rect(0, 0, 390, 844)),
            N("e2", type: "Heading", label: "Today", rect: new Rect(20, 80, 100, 30))
        );
        Assert.Null(SnapshotProjection.ScreenTitle(projected, MobilePlatform.Android));
        Assert.Equal("Today", SnapshotProjection.ScreenTitle(projected, MobilePlatform.Ios));
    }

    private static RawNode[] RevylSettingsGeneral() =>
        System.Text.Json.JsonSerializer.Deserialize<RawNode[]>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "revyl-ios-settings-general.json")),
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)
        )!;

    private static Rect Moved(Rect rect, double dy) => rect with { Y = rect.Y + dy };

    [Fact]
    public void Reads_an_iOS_title_from_the_top_heading_of_a_tree_read_through_the_accessibility_service_which_has_no_navigation_bar()
    {
        // Settings > General on a Revyl simulator, read through IDB and flattened as agent-device's Revyl plugin hands it over.
        var nodes = RevylSettingsGeneral();
        Assert.Equal("General", SnapshotProjection.ScreenTitle(Project(nodes), MobilePlatform.Ios));
        var scrolled = nodes
            .Select(node => node.Type == "Heading" ? node with { Rect = Moved(node.Rect!.Value, -400) } : node)
            .ToArray();
        Assert.Null(SnapshotProjection.ScreenTitle(Project(scrolled), MobilePlatform.Ios));
        var lower = nodes
            .Select(node => node.Type == "Heading" ? node with { Rect = Moved(node.Rect!.Value, 400) } : node)
            .ToArray();
        Assert.Null(SnapshotProjection.ScreenTitle(Project(lower), MobilePlatform.Ios));
        RawNode[] barred =
        [
            .. nodes,
            N("e9", index: 8, parentIndex: 0, depth: 1, type: "NavigationBar", identifier: "Keyboard"),
            N("e10", index: 9, parentIndex: 8, depth: 2, type: "StaticText", label: "Keyboard"),
        ];
        Assert.Equal("Keyboard", SnapshotProjection.ScreenTitle(Project(barred), MobilePlatform.Ios));
    }

    [Fact]
    public void Reads_no_heading_title_once_a_scroll_moves_the_title_above_the_screen_even_with_the_subtitle_heading_still_in_the_top_band()
    {
        var nodes = RevylSettingsGeneral();
        string? ScrolledBy(double offset) =>
            SnapshotProjection.ScreenTitle(
                Project(
                    nodes
                        .Select(node =>
                            node.ParentIndex == 2 ? node with { Rect = Moved(node.Rect!.Value, -offset) } : node
                        )
                        .ToArray()
                ),
                MobilePlatform.Ios
            );

        Assert.Equal(["General", "General", "General"], new[] { 0.0, 100, 200 }.Select(ScrolledBy));
        Assert.Equal([null, null, null], new[] { 245.0, 250, 300 }.Select(ScrolledBy));
    }

    [Fact]
    public void Takes_no_heading_title_from_a_heading_that_is_not_drawn_on_the_screen_sits_in_a_web_page_or_is_an_Android_class_nor_without_screen_positions()
    {
        var nodes = RevylSettingsGeneral();
        string? TitleWith(RawNode heading) =>
            SnapshotProjection.ScreenTitle(
                Project([
                    nodes[0],
                    nodes[1],
                    nodes[2],
                    heading with
                    {
                        Index = 8,
                        ParentIndex = 2,
                        Depth = 2,
                    },
                    .. nodes.Skip(3),
                ]),
                MobilePlatform.Ios
            );
        RawNode Heading(string label, Rect rect, string type = "Heading") =>
            N("h1", type: type, label: label, rect: rect);

        Assert.Equal("General", TitleWith(Heading("Hidden", new Rect(40, 120, 80, 26)) with { VisibleToUser = false }));
        Assert.Equal("General", TitleWith(Heading("Zero", new Rect(40, 120, 0, 0))));
        Assert.Equal("General", TitleWith(Heading("Beside", new Rect(480, 120, 80, 26))));
        Assert.Equal("General", TitleWith(Heading("Behind", new Rect(-120, 120, 80, 26))));
        Assert.Equal("General", TitleWith(Heading("   ", new Rect(40, 120, 80, 26))));
        Assert.Equal(
            "General",
            TitleWith(Heading("Android", new Rect(40, 120, 80, 26), "com.example.widgets.Heading"))
        );
        RawNode[] inPage =
        [
            .. nodes.Take(3),
            N("w1", index: 8, parentIndex: 2, depth: 2, type: "WebView", rect: new Rect(0, 100, 440, 800)),
            N(
                "w2",
                index: 9,
                parentIndex: 8,
                depth: 3,
                type: "Heading",
                label: "Article H1",
                rect: new Rect(20, 120, 200, 30)
            ),
            .. nodes.Skip(3),
        ];
        Assert.Equal("General", SnapshotProjection.ScreenTitle(Project(inPage), MobilePlatform.Ios));
        Assert.Null(SnapshotProjection.ScreenTitle(Project(nodes), MobilePlatform.Ios, viewport: null));
    }

    /// <summary>
    /// .NET MAUI's iOS CheckBox and RadioButton are platform classes XCTest calls a button and a switch; their declared
    /// roles answer the role queries the same controls answer on Android.
    /// </summary>
    [Fact]
    public void Maps_Maui_iOS_checkbox_and_radio_platform_classes_to_their_contract_roles()
    {
        var projected = Project(
            N(
                "e1",
                index: 0,
                type: "Button",
                role: "Microsoft_Maui_Platform_MauiCheckBox",
                label: "Newsletter",
                value: "0",
                identifier: "newsletter-checkbox"
            ),
            N(
                "e2",
                index: 1,
                type: "Switch",
                role: "Microsoft_Maui_Platform_SemanticSwitchContentView",
                label: "Medium",
                @checked: true,
                identifier: "size-medium"
            )
        );

        Assert.Equal("checkbox", projected.Index[0].Node.Role);
        Assert.Equal(S(("checked", false)), projected.Index[0].States);
        Assert.Equal("radio", projected.Index[1].Node.Role);
        Assert.Equal(S(("checked", true)), projected.Index[1].States);
    }

    /// <summary>
    /// A node the device reported as `checked: "mixed"` keeps no checked state even when its React Native
    /// accessibility value spells a checked state.
    /// </summary>
    [Fact]
    public void Keeps_a_mixed_node_without_checked_state_even_when_its_value_spell_states_it()
    {
        var projected = Project(
            N("@e1", index: 0, depth: 0, type: "application", label: "Shop", rect: R(0, 0, 390, 844)),
            N(
                "@e2",
                index: 1,
                parentIndex: 0,
                depth: 1,
                type: "Other",
                label: "Choose",
                value: "checkbox, unchecked"
            ) with
            {
                CheckedIsMixed = true,
            }
        );
        var node = projected.Index.Single(entry => entry.Raw.Ref == "@e2");
        Assert.DoesNotContain("checked", node.States.Keys);
    }
}
