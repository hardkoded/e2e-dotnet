// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.Android;
using CoreTree = E2E.MobileExperimental.Core.Android.Tree;

namespace E2E.MobileExperimental.Tests.Core.Tree;

/// <summary>Upstream's <c>android/tree/tests.rs</c>.</summary>
public sealed class TreeTests
{
    private const byte Application = CoreTree.Application;
    private const byte InputMethod = CoreTree.InputMethod;
    private const uint Shown = Bits.Visible | Bits.Enabled;

    private static readonly Display Phone = new(1080, 2400, 420, 0);
    private static readonly Bounds Whole = new(0, 0, 1080, 2400);

    private static Node MakeNode(uint depth, uint bits, int[] bounds) =>
        new()
        {
            Depth = depth,
            Bits = bits | Shown,
            Bounds = new Bounds(bounds[0], bounds[1], bounds[2], bounds[3]),
            Class = "android.widget.TextView",
        };

    private static Window MakeWindow(byte kind, int layer, string package, Bounds bounds, params Node[] nodes) =>
        new()
        {
            Id = layer,
            Kind = kind,
            Layer = layer,
            Bounds = bounds,
            Touchable = bounds,
            Nodes = nodes.Select(node => node with { Package = package }).ToList(),
        };

    private static CoreTree MakeTree(params Window[] windows) => new(Phone, null, null, false, windows);

    private static RawSnapshot Read(CoreTree tree, bool interactiveOnly)
    {
        var geometry = new Geometry(tree.Display, AndroidCoordinates.Dp);
        return CoreTree.Snapshot(
            tree,
            geometry,
            new SnapshotParams { InteractiveOnly = interactiveOnly },
            new Dictionary<string, string?>(),
            1.0
        );
    }

    [Fact]
    public void Dp_divide_by_the_density_and_px_stay()
    {
        var (dp, px) = (new Geometry(Phone, AndroidCoordinates.Dp), new Geometry(Phone, AndroidCoordinates.Px));
        var bounds = new Bounds(105, 210, 315, 1260);
        Assert.Equal(
            (2.625, CoordinateUnit.Dp, new Rect(40.0, 80.0, 80.0, 400.0)),
            (dp.Scale(), dp.Unit(), dp.Rect(bounds))
        );
        Assert.Equal(
            (1.0, CoordinateUnit.Px, new Rect(105.0, 210.0, 210.0, 1050.0)),
            (px.Scale(), px.Unit(), px.Rect(bounds))
        );
        Assert.Equal(new Point(105.0, 210.0), dp.Pixels(new Point(40.0, 80.0)));
    }

    [Fact]
    public void A_row_that_is_scrolled_out_of_its_list_has_no_height_on_either_side()
    {
        var px = new Geometry(Phone, AndroidCoordinates.Px);
        Rect Row(int top, int bottom) => px.Rect(new Bounds(0, top, 1080, bottom));
        // The list shows from 210 to 1260, and cuts off the end of a row alone.
        Assert.Equal(new Rect(0.0, 210.0, 1080.0, 0.0), Row(210, 105)); // above
        Assert.Equal(new Rect(0.0, 1500.0, 1080.0, 0.0), Row(1500, 1260)); // below
    }

    [Fact]
    public void A_rotation_and_its_orientation_undo_each_other_on_phones_and_tablets()
    {
        foreach (var (first, second) in new[] { (1080, 2400), (2560, 1600) })
        {
            for (var rotation = 0; rotation < 4; rotation++)
            {
                var (width, height) = rotation % 2 == 0 ? (first, second) : (second, first);
                var geometry = new Geometry(new Display(width, height, 420, rotation), AndroidCoordinates.Dp);
                var upright = geometry.Orientation() is Orientation.Portrait or Orientation.PortraitUpsideDown;
                Assert.Equal((width, height, rotation, height > width), (width, height, rotation, upright));
                Assert.Equal((width, height, rotation), (width, height, geometry.RotationFor(geometry.Orientation())));
            }
        }
    }

    [Fact]
    public void A_prompt_over_an_app_does_not_take_its_place()
    {
        var app = MakeWindow(Application, 1, "dev.app", Whole, MakeNode(0, 0, [0, 0, 1080, 2400]));
        var prompt = MakeWindow(
            Application,
            2,
            "com.android.permissioncontroller",
            Whole,
            MakeNode(0, 0, [0, 900, 1080, 1500])
        ) with
        {
            Active = true,
        };
        var both = Read(MakeTree(prompt, app), false);
        Assert.Equal("dev.app", both.AppBundleId);
        var owners = both.Nodes.Select(node => node.BundleId);
        // The app's window comes first and needs no name.
        Assert.Equal([null, "com.android.permissioncontroller"], owners);
        Assert.Equal("com.android.permissioncontroller", Read(MakeTree(prompt), false).AppBundleId);
    }

    [Fact]
    public void A_tap_reaches_what_nothing_covers()
    {
        static Node Button(ushort order, int[] bounds) =>
            MakeNode(1, Bits.Clickable, bounds) with
            {
                DrawingOrder = order,
            };
        var app = MakeWindow(
            Application,
            1,
            "dev.app",
            Whole,
            MakeNode(0, 0, [0, 0, 1080, 2400]),
            // Under the footer, which is listed first but drawn last.
            Button(2, [0, 2200, 1080, 2400]),
            Button(1, [0, 2250, 1080, 2350]),
            // A label in its own button is not covered by it.
            Button(1, [0, 1000, 1080, 1100]),
            MakeNode(2, 0, [100, 1020, 400, 1080]),
            // Under the keyboard's keys, and beside them where the keyboard's window lets touches through.
            Button(1, [0, 1700, 1080, 1800]),
            Button(1, [0, 1400, 1080, 1500]),
            // Scrolled off the screen.
            Button(1, [0, 2390, 1080, 2500])
        );
        var keyboard = MakeWindow(InputMethod, 2, "ime", Whole) with { Touchable = new Bounds(0, 1600, 1080, 2100) };
        var read = Read(MakeTree(app, keyboard), false);
        Assert.Equal([true, true, false, true, true, false, true, false], read.Nodes.Select(node => node.Hittable));
        var visible = Assert.IsType<KeyboardInfo.Visible>(read.Keyboard);
        Assert.Equal((1600.0 / 2.625, 500.0 / 2.625), (visible.Frame.Y, visible.Frame.Height));
    }

    [Fact]
    public void A_keyboard_that_slid_out_is_absent_although_its_window_stays()
    {
        var keyboard = MakeWindow(InputMethod, 2, "ime", Whole, MakeNode(0, 0, [0, 2400, 1080, 3200])) with
        {
            Touchable = new Bounds(0, 2400, 1080, 3200),
        };
        Assert.Equal(new KeyboardInfo.Absent(), Read(MakeTree(keyboard), false).Keyboard);
        Assert.Equal(new KeyboardInfo.Unknown(), Read(MakeTree(), false).Keyboard);
    }

    [Fact]
    public void A_field_shows_its_value_unless_it_is_a_hint_or_a_secret()
    {
        static Node Field(uint bits, string text) =>
            MakeNode(0, bits | Bits.Editable, [0, 0, 100, 100]) with
            {
                Text = text,
                Hint = "Email",
            };
        Node[] fields = [Field(0, "a@b.c"), Field(Bits.HintShowing, "Email"), Field(Bits.Password, "hunter2")];
        var values = fields.Select(field =>
        {
            var read = Read(MakeTree(MakeWindow(Application, 1, "dev.app", Whole, field)), false);
            return (read.Nodes[0].Value, read.Nodes[0].Secure);
        });
        Assert.Equal([("a@b.c", false), (null, false), (null, true)], values);

        // Android calls a field that is disabled or read-only not editable.
        static Node Locked(string name) => MakeNode(0, 0, [0, 0, 100, 100]) with { Class = name, Text = "Locked" };
        string[] classes =
        [
            "android.widget.EditText",
            "android.widget.AutoCompleteTextView",
            "android.widget.TextView",
        ];
        var locked = classes.Select(Locked).ToArray();
        var nodes = Read(MakeTree(MakeWindow(Application, 1, "dev.app", Whole, locked)), false).Nodes;
        Assert.Equal(["Locked", "Locked", null], nodes.Select(node => node.Value));
    }

    [Fact]
    public void Interactive_nodes_hang_under_the_nearest_one_kept()
    {
        Node[] nodes =
        [
            MakeNode(0, 0, [0, 0, 1080, 2400]),
            MakeNode(1, Bits.Scrollable, [0, 0, 1080, 2400]),
            MakeNode(2, 0, [0, 0, 1080, 100]),
            MakeNode(3, Bits.Clickable, [0, 0, 1080, 100]),
            MakeNode(4, 0, [0, 0, 500, 100]),
            MakeNode(1, Bits.Editable, [0, 200, 1080, 300]),
        ];
        var read = Read(MakeTree(MakeWindow(Application, 1, "dev.app", Whole, nodes)), true);
        Assert.Equal([(0u, 0u), (1u, 1u), (2u, 0u)], read.Nodes.Select(node => (node.Index, node.Depth)));
    }

    [Fact]
    public void A_tree_with_children_left_out_or_no_answer_is_truncated()
    {
        var partial = MakeWindow(Application, 1, "dev.app", Whole, MakeNode(0, Bits.Partial, [0, 0, 1080, 2400]));
        Assert.True(Read(MakeTree(partial), false).Truncated);
        var silent = Read(MakeTree(MakeWindow(Application, 1, "dev.app", Whole)), false);
        Assert.True(silent.Truncated && silent.Warnings.Count > 0);
        var app = MakeWindow(Application, 1, "dev.app", Whole, MakeNode(0, 0, [0, 0, 1080, 2400]));
        var keyboard = MakeWindow(InputMethod, 2, "ime", Whole, MakeNode(0, Bits.Partial, [0, 1600, 1080, 2400]));
        // Keys that come and go are no part of the app.
        Assert.False(Read(MakeTree(app, keyboard), false).Truncated);
    }

    [Fact]
    public void A_bar_that_answers_does_not_stand_in_for_the_app_that_does_not()
    {
        var bar = MakeWindow(3, 5, "com.android.systemui", Whole, MakeNode(0, 0, [0, 0, 1080, 63]));
        static Window App(bool active, Node[] nodes) =>
            MakeWindow(Application, 1, "dev.app", Whole, nodes) with
            {
                Active = active,
            };
        static Node[] Content() => [MakeNode(0, 0, [0, 0, 1080, 2400])];
        static (bool Truncated, bool Unanswered) Told(params Window[] windows)
        {
            var tree = MakeTree(windows);
            return (Read(tree, false).Truncated, CoreTree.Unanswered(tree) is not null);
        }

        Assert.Equal((true, true), Told(App(true, []), bar));
        // No app is up that could have answered.
        Assert.Equal((true, false), Told(bar));
        Assert.Equal((false, false), Told(App(true, Content()), bar));
        var dialog = MakeWindow(Application, 2, "dev.app", Whole, Content()) with { Active = true };
        // The app behind a dialog can be seen too.
        Assert.Equal((true, false), Told(App(false, []), dialog, bar));
        var other = MakeWindow(Application, 2, "dev.other", Whole, Content());
        // A split-screen neighbor does not stand in for the active app.
        Assert.Equal((true, true), Told(App(true, []), other, bar));
        var lockScreen = bar with { Active = true };
        Assert.Equal((false, false), Told(lockScreen));
    }

    private static string? Answered(string[] ids, AlertAction action)
    {
        var nodes = ids.Select(
                (id, index) =>
                    RawNode.New((uint)index, 0, "android.widget.Button") with
                    {
                        Identifier = id,
                        Enabled = true,
                        Rect = new Rect(0.0, 0.0, 10.0, 10.0),
                    }
            )
            .ToList();
        return CoreTree.AlertButton(nodes, action)?.Identifier;
    }

    [Fact]
    public void An_alert_is_answered_with_the_button_that_means_it()
    {
        const AlertAction Accept = AlertAction.Accept;
        const AlertAction Dismiss = AlertAction.Dismiss;
        const string Asks = "com.android.permissioncontroller:id/";
        static string[] Ids(params string[] names) => names.Select(name => Asks + name).ToArray();
        var prompt = Ids(
            "permission_message",
            "permission_allow_foreground_only_button",
            "permission_allow_one_time_button",
            "permission_deny_button"
        );
        Assert.Equal($"{Asks}permission_allow_foreground_only_button", Answered(prompt, Accept));
        Assert.Equal($"{Asks}permission_deny_button", Answered(prompt, Dismiss));

        // What Android asks of an app that has some photos already, or the location only while it is open.
        string[] refusals =
        [
            "permission_dont_allow_more_selected_button",
            "permission_no_upgrade_button",
            "permission_no_upgrade_and_dont_ask_again_button",
        ];
        foreach (var refuses in refusals)
        {
            var only = Ids("permission_message", refuses);
            Assert.Equal(Asks + refuses, Answered(only, Dismiss));
        }

        string[] dialog = ["android:id/button2", "android:id/button1"];
        Assert.Equal(
            ("android:id/button1", "android:id/button2"),
            (Answered(dialog, Accept), Answered(dialog, Dismiss))
        );
        // A dialog with one button.
        Assert.Equal("android:id/button1", Answered(["android:id/button1"], Dismiss));
        Assert.Equal("android:id/aerr_close", Answered(["android:id/aerr_restart", "android:id/aerr_close"], Dismiss));
        // An app may name a button of its own like one of the system's.
        Assert.Null(Answered(["dev.app:id/permission_allow_button"], Accept));
    }

    [Fact]
    public void A_compose_control_takes_the_class_of_its_role()
    {
        static Node View(uint depth, uint bits, int[] bounds) =>
            MakeNode(depth, bits, bounds) with
            {
                Class = "android.view.View",
            };
        static Node Role(uint depth, int[] bounds) =>
            MakeNode(depth, 0, bounds) with
            {
                Class = "android.widget.CheckBox",
            };
        static Node Text(uint depth) => MakeNode(depth, 0, [100, 0, 500, 100]) with { Text = "Accept terms" };
        static IReadOnlyList<RawNode> Folded(params Node[] nodes) =>
            Read(CoreTree.FoldRoles(MakeTree(MakeWindow(Application, 1, "dev.app", Whole, nodes))), false).Nodes;
        int[] wholeRow = [0, 0, 1080, 100];
        int[] box = [0, 0, 100, 100];
        var row = View(1, Bits.Clickable | Bits.Checkable | Bits.Checked, wholeRow);

        var nodes = Folded(View(0, 0, [0, 0, 1080, 2400]), row, Role(2, box), Text(2), row, Text(2), Role(2, box));
        var read = nodes.Select(node => (node.Index, node.Depth, node.Role, node.Checked, node.Label));
        var (control, label) = ("android.widget.CheckBox", "android.widget.TextView");
        Checked? isChecked = Checked.True;
        Assert.Equal(
            [
                (0u, 0u, "android.view.View", null, null),
                (1u, 1u, control, isChecked, null),
                (2u, 2u, label, null, "Accept terms"),
                (3u, 1u, control, isChecked, null),
                (4u, 2u, label, null, "Accept terms"),
            ],
            read
        );

        // A segment whose neighbour covers its edge, and a switch and a tab, whose role is in words.
        Node Words(string words) => Role(2, wholeRow) with { Class = "android.view.View", RoleDescription = words };
        nodes = Folded(
            View(0, 0, [0, 0, 1080, 2400]),
            View(1, Bits.Checkable, [97, 0, 180, 100]),
            Role(2, [96, 10, 181, 90]) with
            {
                Class = "android.widget.RadioButton",
            },
            row,
            Words("Switch"),
            View(1, Bits.Clickable, wholeRow),
            Words("Tab"),
            View(1, Bits.Selected, wholeRow),
            Words("Tab")
        );
        var roles = nodes.Skip(1).Select(node => (node.Role, node.RoleDescription));
        var tab = ("android.view.View", (string?)"Tab");
        Assert.Equal([("android.widget.RadioButton", null), ("android.view.View", "Switch"), tab, tab], roles);

        // A control of its own, in a container that is one too or only looks like it.
        foreach (
            var (why, container, children) in new (string, Node, Node[])[]
            {
                ("the container takes no input", View(1, 0, wholeRow), [Role(2, box)]),
                ("the container is a native one", row with { Class = "android.widget.LinearLayout" }, [Role(2, box)]),
                ("another class", row, [Role(2, box) with { Class = "android.widget.ImageView" }]),
                ("it takes input", row, [Role(2, box) with { Bits = Shown | Bits.Checkable }]),
                ("it takes text", row, [Role(2, box) with { Bits = Shown | Bits.Editable }]),
                ("it is hidden", row, [Role(2, box) with { Bits = Bits.Enabled }]),
                ("it has a text", row, [Role(2, box) with { Text = "On" }]),
                ("it has a description", row, [Role(2, box) with { Description = "On" }]),
                ("it has an id", row, [Role(2, box) with { ResourceId = "box" }]),
                ("it has a child", row, [Role(2, box), Text(3)]),
                ("it is beside the container", row, [Role(2, [0, 100, 100, 200])]),
                ("there are two", row, [Role(2, box), Role(2, box)]),
                ("it is no direct child", row, [View(2, 0, wholeRow), Role(3, box)]),
            }
        )
        {
            Node[] all = [View(0, 0, [0, 0, 1080, 2400]), container, .. children];
            var classes = string.Join(' ', all.Select(node => node.Class));
            Assert.Equal((why, classes), (why, string.Join(' ', Folded(all).Select(node => node.Role))));
        }
    }
}
