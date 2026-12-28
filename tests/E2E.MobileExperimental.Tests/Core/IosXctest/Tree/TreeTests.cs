// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using System.Text.Json.Nodes;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosXctest;
using CoreTree = E2E.MobileExperimental.Core.IosXctest.Tree;

namespace E2E.MobileExperimental.Tests.Core.IosXctest.Tree;

/// <summary>Upstream's <c>ios_xctest/tree.rs</c> tests.</summary>
public sealed class TreeTests
{
    private static readonly JsonSerializerOptions Wire = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private static Capture CaptureOf(
        string rows,
        string app = "com.example.shop",
        int orientation = 1,
        string screen = "[400.0, 800.0]",
        bool truncated = false,
        bool? keyboardTruncated = null
    )
    {
        var capture = new JsonObject
        {
            ["app"] = app,
            ["orientation"] = orientation,
            ["scale"] = 3.0,
            ["screen"] = JsonNode.Parse(screen),
            ["truncated"] = truncated,
            ["nodes"] = JsonNode.Parse(rows),
        };
        if (keyboardTruncated is { } keyboard)
        {
            capture["keyboardTruncated"] = keyboard;
        }

        return JsonSerializer.Deserialize<Capture>(capture.ToJsonString(), Wire)!;
    }

    private static RawSnapshot Snapshot(int orientation, string rows) =>
        CaptureOf(rows, orientation: orientation).IntoSnapshot(1.0);

    /// <summary>The labels of what a tap reaches.</summary>
    private static List<string> Hittable(RawSnapshot snapshot) =>
        snapshot.Nodes.Where(node => node.Hittable).Select(node => node.Label).OfType<string>().ToList();

    [Fact]
    public void A_row_becomes_a_node_and_its_missing_texts_stay_missing()
    {
        var read = Snapshot(
            1,
            """
            [
              [0, 2, 0, 0, 0, 400, 800, "", "Shop"],
              [1, 9, 3, 10, 20, 100, 40, "buy"],
              [1, 48, 8, 0, 0, 1, 1, "", "Title", "", "", "later"],
              [1, 999, 0, 0, 0, 0, 0]
            ]
            """
        );
        Assert.Equal(("Shop", "com.example.shop"), (read.AppName, read.AppBundleId));
        var button = read.Nodes[1];
        Assert.Equal(("Button", "buy", null, 1u), (button.Role, button.Identifier, button.Label, button.Index));
        Assert.True(!button.Enabled && button.Selected && !button.Hittable);
        Assert.True(read.Nodes[2].Heading);
        Assert.Equal("Other", read.Nodes[3].Role);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Row>("[1, 9, 0, 10]", Wire));
    }

    /// <summary>SpringBoard turns with the device, and the window of its alert does not.</summary>
    [Fact]
    public void A_system_alert_is_where_the_user_sees_it_in_landscape()
    {
        const string Rows = """
            [
              [0, 2, 0, 0, 0, 800, 400],
              [1, 4, 0, 0, 0, 1200, 2400],
              [1, 4, 0, 0, 0, 400, 800],
              [2, 7, 0, 30, 240, 360, 320, "", "Allow location?"],
              [3, 9, 0, 40, 260, 50, 280, "", "Don’t Allow"]
            ]
            """;
        static RawSnapshot Read(string app, int orientation) => CaptureOf(Rows, app, orientation).IntoSnapshot(1.0);
        var left = Read(CoreTree.Springboard, 3);
        Assert.Equal(new Rect(240, 10, 320, 360), left.Nodes[3].Rect);
        Assert.Equal(new Rect(260, 310, 280, 50), left.Nodes[4].Rect);
        Assert.True(left.Nodes[4].Hittable);
        Assert.Equal(new Rect(260, 40, 280, 50), Read(CoreTree.Springboard, 4).Nodes[4].Rect);
        // An app's frames are the user's already.
        Assert.Equal(new Rect(40, 260, 50, 280), Read("com.example.shop", 3).Nodes[4].Rect);
    }

    [Fact]
    public void A_frame_that_is_no_number_costs_its_own_node_and_no_other()
    {
        var read = Snapshot(
            1,
            """
            [
              [0, 2, 0, 0, 0, 400, 800],
              [1, 9, 0, null, 100, 400, 40, "", "Broken"],
              [2, 9, 0, 0, null, null, null, "", "Inside"],
              [1, 9, 0, 0, 200, 400, 40, "", "Fine"]
            ]
            """
        );
        Assert.Equal([0u, 1u, 2u, 1u], read.Nodes.Select(node => node.Depth));
        Assert.Equal((default(Rect), default(Rect)), (read.Nodes[1].Rect, read.Nodes[2].Rect));
        Assert.Equal(["Fine"], Hittable(read));
    }

    [Fact]
    public void A_password_field_tells_how_long_its_content_is()
    {
        static int? Length(string value, string placeholder) =>
            CaptureOf(
                    $"""[[0, 2, 0, 0, 0, 400, 800], [1, 50, 4, 0, 100, 400, 40, "", "", "{value}", "{placeholder}"]]""",
                    app: "a"
                )
                .SecretLength(new Point(1, 1));
        Assert.Equal([3, 0, 0], [Length("•••", "PIN"), Length("PIN", "PIN"), Length("", "")]);
    }

    [Fact]
    public void What_react_native_spells_into_a_value_becomes_a_role_and_a_state()
    {
        static (string?, Checked?, string?) State(int kind, string value)
        {
            var node = Snapshot(1, $"""[[0, {kind}, 0, 0, 0, 10, 10, "", "Label", "{value}"]]""").Nodes[0];
            return (node.RoleDescription, node.Checked, node.Value);
        }

        Checked? on = Checked.True;
        Checked? off = Checked.False;
        Checked? mixed = Checked.Mixed;
        Assert.Equal(("checkbox", on, "checkbox, checked"), State(1, "checkbox, checked"));
        Assert.Equal(mixed, State(1, "checkbox, mixed").Item2);
        Assert.Equal(off, State(1, "radio button, unchecked, busy").Item2);
        // The engine reads `expanded` and what follows from the value, which stays whole.
        Assert.Equal(("combo box", null, "combo box, collapsed, Red"), State(1, "combo box, collapsed, Red"));
        Assert.Equal((null, on, "checked"), State(9, "checked"));
        Assert.Equal((on, off), (State(40, "1").Item2, State(40, "0").Item2));
        // Text that only reads like a state.
        Assert.Null(State(48, "checked").Item2);
        Assert.Null(State(49, "checkbox, checked").Item1);
        Assert.Equal((null, null), (State(39, "Timer").Item1, State(75, "Checked").Item2));
    }

    [Fact]
    public void A_password_is_never_read_and_a_placeholder_is_no_content()
    {
        var fields = Snapshot(
            1,
            """
            [
              [0, 2, 0, 0, 0, 400, 800],
              [1, 50, 0, 0, 0, 9, 9, "", "", "••", "PIN"],
              [1, 49, 0, 0, 0, 9, 9, "", "", "Name", "Name"],
              [1, 49, 0, 0, 0, 9, 9, "", "", "Ada", "Name"],
              [1, 49, 0, 0, 0, 9, 9]
            ]
            """
        ).Nodes;
        Assert.True(fields[1].Secure && fields[1].Value is null && !fields[1].HintShowing);
        Assert.Equal([true, false, false], fields.Skip(2).Select(field => field.HintShowing));
    }

    [Fact]
    public void The_viewport_turns_with_the_interface()
    {
        static (Orientation, double) Turned(int orientation, int width, int height)
        {
            var read = Snapshot(orientation, $"[[0, 2, 0, 0, 0, {width}, {height}]]");
            return (read.Orientation, read.Viewport.Width);
        }

        Assert.Equal((Orientation.Portrait, 400.0), Turned(1, 400, 800));
        Assert.Equal((Orientation.LandscapeLeft, 800.0), Turned(3, 800, 400));
        Assert.Equal((Orientation.LandscapeRight, 800.0), Turned(4, 800, 400));
        // Public XCTest does not say, and the app's own frame does.
        Assert.Equal((Orientation.LandscapeLeft, 800.0), Turned(0, 800, 400));
    }

    [Fact]
    public void A_display_smaller_than_the_app_that_fills_it_hides_nothing_of_it()
    {
        static (double, double, bool, bool) Read(int orientation, string screen, string root)
        {
            var rows = $"""[[0, 2, 0, {root}], [1, 9, 0, 600, 310, 104, 40, "", "Pay"]]""";
            var read = CaptureOf(rows, "a", orientation, screen).IntoSnapshot(1.0);
            return (read.Viewport.Width, read.Viewport.Height, read.Nodes[1].Hittable, read.Nodes[1].Invisible);
        }

        foreach (var orientation in new[] { 3, 4 })
        {
            Assert.Equal((844.0, 390.0, true, false), Read(orientation, "[320.0, 844.0]", "0, 0, 844, 390"));
        }

        // On an iPad the display stays what it is, however large the app's window.
        foreach (var window in new[] { "0, 0, 694, 834", "0, 0, 1194, 500", "100, 60, 900, 700" })
        {
            Assert.Equal((1194.0, 834.0, true, false), Read(4, "[834.0, 1194.0]", window));
        }
    }

    [Fact]
    public void The_keyboard_takes_its_suggestions_along_and_covers_what_is_under_it()
    {
        var read = Snapshot(
            1,
            """
            [
              [0, 2, 0, 0, 0, 400, 800],
              [1, 9, 0, 0, 100, 400, 40, "", "Above"],
              [1, 9, 0, 0, 600, 400, 40, "", "Under"],
              [1, 1, 0, 0, 500, 400, 50, "SystemInputAssistantView"],
              [2, 9, 0, 0, 500, 100, 50, "", "Suggestion"],
              [1, 19, 0, 0, 550, 400, 260],
              [2, 20, 0, 0, 600, 40, 50, "", "q"]
            ]
            """
        );
        Assert.Equal(new KeyboardInfo.Visible(new Rect(0, 500, 400, 300)), read.Keyboard);
        Assert.Equal(["Above", "Suggestion", "q"], Hittable(read));
        Assert.Equal(4, read.Nodes.Count(node => node.OnKeyboard));
        // One that slid off the screen is still in the tree.
        Assert.Equal(
            new KeyboardInfo.Absent(),
            Snapshot(1, "[[0, 2, 0, 0, 0, 400, 800], [1, 19, 0, 0, 800, 400, 260]]").Keyboard
        );
    }

    [Fact]
    public void The_keys_beside_the_keyboard_belong_to_it()
    {
        var read = Snapshot(
            1,
            """
            [
              [0, 2, 0, 0, 0, 400, 800],
              [1, 4, 0, 0, 0, 400, 800],
              [2, 9, 0, 0, 750, 400, 40, "", "Continue"],
              [1, 4, 0, 0, 0, 400, 800],
              [2, 1, 0, 0, 500, 400, 300],
              [3, 9, 0, 0, 450, 400, 40, "", "Done"],
              [3, 19, 0, 0, 500, 400, 230],
              [4, 20, 0, 0, 600, 40, 50, "", "q"],
              [3, 9, 0, 0, 720, 60, 80, "", "Next keyboard"]
            ]
            """
        );
        Assert.Equal(new KeyboardInfo.Visible(new Rect(0, 500, 400, 300)), read.Keyboard);
        Assert.Equal(["Done", "q", "Next keyboard"], Hittable(read));
        Assert.True(!read.Nodes[5].OnKeyboard && read.Nodes[8].OnKeyboard);
    }

    [Fact]
    public void A_floating_keyboard_does_not_fill_its_window()
    {
        const string Rows = """
            [
              [0, 2, 0, 0, 0, 1024, 1366],
              [1, 4, 0, 0, 0, 1024, 1366],
              [2, 9, 0, 50, 500, 140, 44, "", "Keep editing"],
              [1, 4, 0, 0, 0, 1024, 1366],
              [2, 1, 0, 0, 0, 1024, 1366],
              [3, 19, 0, 500, 320, 300, 240],
              [4, 20, 0, 520, 400, 40, 40, "", "q"]
            ]
            """;
        var read = CaptureOf(Rows, "a", screen: "[1024.0, 1366.0]").IntoSnapshot(1.0);
        Assert.Equal(new KeyboardInfo.Visible(new Rect(500, 320, 300, 240)), read.Keyboard);
        Assert.True(read.Nodes[2].Hittable);
        Assert.True(!read.Nodes[3].OnKeyboard && !read.Nodes[4].OnKeyboard);
    }

    [Fact]
    public void What_is_wholly_scrolled_away_is_invisible()
    {
        var read = Snapshot(
            1,
            """
            [
              [0, 2, 0, 0, 0, 400, 800],
              [1, 46, 0, 0, 100, 400, 600],
              [2, 9, 0, 0, -900, 400, 40, "", "Far above"],
              [2, 9, 0, 0, 50, 400, 40, "", "Above the list"],
              [2, 9, 0, 0, 80, 400, 40, "", "Cut"],
              [2, 1, 0, 0, 760, 400, 40, "", "Holds one that shows"],
              [3, 9, 0, 0, 690, 400, 40, "", "Shows"],
              [1, 9, 0, 0, 750, 400, 40, "", "Footer"],
              [1, 9, 0, 400, 300, 400, 40, "", "Next page"]
            ]
            """
        );
        Assert.Equal(
            ["Far above", "Above the list", "Next page"],
            read.Nodes.Where(node => node.Invisible).Select(node => node.Label)
        );
    }

    [Fact]
    public void A_cut_tree_does_not_say_that_the_keyboard_is_gone()
    {
        const string Rows = "[[0, 2, 0, 0, 0, 400, 800]]";
        Assert.Equal(new KeyboardInfo.Unknown(), CaptureOf(Rows, "a", truncated: true).IntoSnapshot(1.0).Keyboard);
        var read = CaptureOf(Rows, "a", truncated: true, keyboardTruncated: false).IntoSnapshot(1.0);
        Assert.True(read.Truncated);
        Assert.Equal(new KeyboardInfo.Absent(), read.Keyboard);
    }

    [Fact]
    public void A_cut_tree_stays_one_when_an_alert_is_put_over_the_app()
    {
        static RawSnapshot Read(bool truncated, int role) =>
            CaptureOf(
                    $"""[[0, 2, 0, 0, 0, 400, 800], [1, {role}, 0, 60, 300, 280, 180, "", "Allow?"]]""",
                    "a",
                    truncated: truncated
                )
                .IntoSnapshot(1.0);
        foreach (var (app, system) in new[] { (false, false), (false, true), (true, false), (true, true) })
        {
            Assert.True(
                CoreTree.Over(Read(app, 9), Read(system, 7), 1).Truncated == (app || system),
                $"app {app}, system {system}"
            );
            Assert.True(CoreTree.Over(null, Read(system, 7), 1).Truncated == system, $"system {system} alone");
        }
    }

    [Fact]
    public void Content_scrolled_out_or_under_a_bar_is_not_hittable()
    {
        var read = Snapshot(
            1,
            """
            [
              [0, 2, 0, 0, 0, 400, 800],
              [1, 4, 0, 0, 0, 400, 800],
              [2, 1, 0, 0, 0, 400, 800],
              [3, 46, 0, 0, 0, 400, 700],
              [4, 9, 0, 0, 40, 400, 20, "", "Under the bar"],
              [4, 9, 0, 0, 300, 400, 40, "", "Row"],
              [4, 9, 0, 0, 740, 400, 40, "", "Below"],
              [4, 1, 0, 390, 0, 10, 700, "", "Vertical scroll bar, 3 pages", "0%"],
              [3, 21, 0, 0, 0, 400, 100],
              [4, 9, 0, 0, 40, 60, 40, "", "Back"],
              [2, 1, 0, 0, 0, 400, 800],
              [3, 46, 0, 0, 0, 400, 800],
              [4, 9, 0, 0, 40, 400, 40, "", "In a sheet"]
            ]
            """
        );
        Assert.Equal(["Row", "Vertical scroll bar, 3 pages", "Back", "In a sheet"], Hittable(read));
        Assert.Equal((false, true), (read.Nodes[3].HiddenAbove, read.Nodes[3].HiddenBelow));
    }

    [Fact]
    public void Only_what_can_be_used_is_kept_and_it_closes_up()
    {
        var nodes = Snapshot(
            1,
            """
            [
              [0, 2, 0, 0, 0, 400, 800],
              [1, 4, 0, 0, 0, 400, 800],
              [2, 48, 0, 0, 0, 400, 20, "", "Text"],
              [2, 75, 0, 0, 100, 400, 60, "row"],
              [3, 1, 0, 0, 100, 400, 60],
              [4, 9, 0, 0, 100, 60, 60, "", "Buy"],
              [2, 1, 0, 0, 200, 400, 60, "", "Pressable"],
              [2, 1, 0, 390, 0, 10, 800, "", "Vertical scroll bar, 1 page", "0%"]
            ]
            """
        ).Nodes;
        var kept = CoreTree.KeepInteractive(nodes).Select(node => (node.Index, node.Depth, node.Role));
        Assert.Equal([(0u, 0u, "Application"), (1u, 1u, "Cell"), (2u, 2u, "Button"), (3u, 1u, "Other")], kept);
    }
}
