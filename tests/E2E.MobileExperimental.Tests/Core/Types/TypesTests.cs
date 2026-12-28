// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json;
using E2E.MobileExperimental.Core;

namespace E2E.MobileExperimental.Tests.Core.Types;

/// <summary>
/// Upstream's <c>types/tests.rs</c>, without <c>wire_ts_is_what_these_types_say</c>: the port has one definition of each shape,
/// and writes no <c>wire.ts</c>.
/// </summary>
public sealed class TypesTests
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    [Fact]
    public void An_envelope_has_a_value_or_an_error_and_never_both()
    {
        Assert.Equal("""{"ok":true,"value":null}""", JsonSerializer.Serialize(Envelope<object?>.Success(null), Wire));
        var failed = Envelope<bool>.Failed(DriverFailure.Engine("adb went away").AsRetryable().AsDelivered());
        Assert.Equal(
            """{"ok":false,"error":{"code":"ENGINE_FAILURE","message":"adb went away","delivered":true,"retryable":false}}""",
            JsonSerializer.Serialize(failed, Wire)
        );
    }

    [Fact]
    public void A_secret_stays_out_of_debug_output()
    {
        var fill = new FillParams
        {
            Point = default,
            Text = "hunter2",
            Sensitive = true,
        };
        var typed = new TypeParams { Text = "hunter2", Sensitive = true };
        Assert.DoesNotContain("hunter2", $"{fill} {typed}", StringComparison.Ordinal);
    }

    [Fact]
    public void A_target_is_found_again_as_the_nearest_of_the_rows_that_look_like_it()
    {
        static RawNode Row(uint index, string label, double y) =>
            RawNode.New(index, 1, "Cell") with
            {
                Label = label,
                Rect = new Rect(0.0, y, 100.0, 40.0),
            };
        RawNode[] nodes = [Row(0, "Delete", 0.0), Row(1, "Delete", 200.0), Row(2, "Edit", 90.0)];
        static NodeTarget Target(string label, double y) =>
            new()
            {
                Role = "Cell",
                Label = label,
                Rect = new Rect(0.0, y, 100.0, 40.0),
            };
        Assert.Equal(1u, Target("Delete", 170.0).Find(nodes)?.Index);
        Assert.Null(Target("Share", 0.0).Find(nodes));
    }

    private static RawNode Trigger(uint index, double y, uint depth) =>
        RawNode.New(index, depth, "Button") with
        {
            Rect = new Rect(20.0, y, 80.0, 20.0),
        };

    [Fact]
    public void An_anonymous_trigger_follows_its_menu_when_rows_move()
    {
        static RawNode Menu(uint index, string id) => RawNode.New(index, 1, "PopUpButton") with { Identifier = id };
        RawNode[] wrong = [Menu(0, "other"), Trigger(1, 100.0, 2)];
        RawNode[] right =
        [
            Menu(2, "actions"),
            RawNode.New(3, 2, "Group"),
            Trigger(4, 200.0, 3),
            Menu(5, "nested") with
            {
                Depth = 2,
            },
            Trigger(6, 101.0, 3),
        ];
        var target = new NodeTarget
        {
            Role = "Button",
            Rect = Trigger(3, 100.0, 2).Rect,
            Parent = new NodeTargetParent { Role = "PopUpButton", Identifier = "actions" },
        };
        Assert.Null(target.Find(wrong));
        Assert.Equal(4u, target.Find([.. wrong, .. right])?.Index);
    }

    [Fact]
    public void A_more_menu_trigger_is_found_in_the_nearest_matching_row()
    {
        static RawNode Row(uint index) => RawNode.New(index, 1, "Cell");
        static RawNode Menu(uint index) => RawNode.New(index, 2, "PopUpButton") with { Label = "More" };
        RawNode[] nodes =
        [
            Row(0),
            Menu(1),
            Trigger(2, 100.0, 3),
            Row(3),
            Menu(4),
            Trigger(5, 170.0, 3) with
            {
                Invisible = true,
            },
            Trigger(6, 175.0, 3),
        ];
        var target = new NodeTarget
        {
            Role = "Button",
            Rect = Trigger(6, 170.0, 3).Rect,
            Parent = new NodeTargetParent { Role = "PopUpButton", Label = "More" },
        };
        Assert.Equal(6u, target.Find(nodes)?.Index);
        var first = target with { Rect = Trigger(2, 104.0, 3).Rect };
        Assert.Equal(2u, first.Find(nodes)?.Index);
    }

    [Fact]
    public void Rectangles_meet_only_where_they_share_some_area()
    {
        var screen = new ViewportSize(100.0, 200.0).Rect();
        var halfOut = new Rect(-20.0, 150.0, 60.0, 100.0);
        Assert.Equal(new Rect(0.0, 150.0, 40.0, 50.0), halfOut.Clip(screen));
        Assert.Equal(new Rect(-20.0, 0.0, 120.0, 250.0), halfOut.Union(screen));
        var beside = new Rect(100.0, 0.0, 10.0, 10.0);
        // A shared edge is no area.
        Assert.True(halfOut.Overlaps(screen));
        Assert.False(beside.Overlaps(screen));
        Assert.Equal((20_000.0, 0.0), (screen.Area(), beside.Clip(screen).Area()));
        Assert.True(screen.Contains(new Point(0.0, 199.0)));
        Assert.False(screen.Contains(new Point(100.0, 0.0)));
    }
}
