// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Mobile.Tests.RawNodes;
using static E2E.Mobile.Tests.Screens;

namespace E2E.Mobile.Tests.EngineInput;

/// <summary>
/// Upstream's <c>describe('scroll containers')</c> of <c>packages/mobile/tests/unit/engine-input.test.ts</c>: a screen swipe
/// drags the scroll container under the screen centre, and <c>scrollIntoView</c> drags a node clipped by its container into
/// the middle, leaving a node already inside it where it is.
/// </summary>
public sealed class ScrollContainersTests
{
    private static readonly RawNode[] ListNodes =
    [
        N("@e1", index: 0, depth: 0, type: "application", label: "Settings", rect: R(0, 0, 390, 844)),
        N("@e2", index: 1, parentIndex: 0, depth: 1, type: "ScrollView", rect: R(0, 100, 390, 600)),
        N("@e3", index: 2, parentIndex: 1, depth: 2, type: "button", label: "Row 5", rect: R(0, 380, 390, 40)),
        N("@e4", index: 3, parentIndex: 1, depth: 2, type: "button", label: "Row 9", rect: R(0, 650, 390, 40)),
        N("@e5", index: 4, parentIndex: 0, depth: 1, type: "button", label: "Continue", rect: R(0, 760, 390, 60)),
        // Rows flush with the list's top and bottom edges.
        N("@e6", index: 5, parentIndex: 1, depth: 2, type: "button", label: "Row 12", rect: R(0, 680, 390, 20)),
        N("@e7", index: 6, parentIndex: 1, depth: 2, type: "button", label: "Row 1", rect: R(0, 100, 390, 40)),
        // A row that reaches past the list's bottom edge.
        N("@e8", index: 7, parentIndex: 1, depth: 2, type: "button", label: "Row 13", rect: R(0, 680, 390, 40)),
        // A tall card that shows only its top 50.
        N("@e9", index: 8, parentIndex: 1, depth: 2, type: "button", label: "Card", rect: R(0, 650, 390, 400)),
    ];

    private static readonly string[] ListDownArgs = ["""{"x":195,"y":550,"dx":0,"dy":-300,"durationMs":400}"""];

    private static RawNode[] MovedList(double y, double height) =>
        [.. ListNodes.Select(node => node.Ref == "@e2" ? node with { Rect = R(0, y, 390, height) } : node)];

    private static RawNode[] HiddenPast(bool above, bool below) =>
        [
            .. ListNodes.Select(node =>
                node.Ref == "@e2" ? node with { HiddenContentAbove = above, HiddenContentBelow = below } : node
            ),
        ];

    private static JsonObject Snap(RawNode[] nodes, JsonNode? keyboard = null, double width = 390, double height = 844)
    {
        var more = new List<(string, JsonNode?)>
        {
            ("viewport", new JsonObject { ["width"] = width, ["height"] = height }),
        };
        if (keyboard is not null)
        {
            more.Add(("keyboard", keyboard));
        }

        return FakeDeviceClient.SnapshotOf(nodes, [.. more]);
    }

    private static JsonObject VisibleKeyboard(double y, double height) =>
        new()
        {
            ["kind"] = "visible",
            ["frame"] = new JsonObject
            {
                ["x"] = 0,
                ["y"] = y,
                ["width"] = 390,
                ["height"] = height,
            },
        };

    private static async Task<(Harness H, DeviceSession Session)> ListHarness(
        JsonObject? snapshot = null,
        int transition = 0
    )
    {
        var h = Harness.Create(options => options with { Settle = false, TransitionMilliseconds = transition });
        var snap = snapshot ?? Snap(ListNodes);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => snap.DeepClone());
        var session = await OpenAttempt(h);
        return (h, session);
    }

    private static Task Perform(
        DeviceSession session,
        SemanticNode node,
        LocatorAction action,
        OperationContext context
    ) => session.PerformAsync(node, action, context, CancellationToken.None);

    private static LocatorAction.Swipe Swipe(
        ScrollDirection direction,
        double distance = 0.5,
        double durationMs = 400
    ) => new(direction, distance, TimeSpan.FromMilliseconds(durationMs));

    private static JsonObject[] Pans(Harness h) =>
        [.. h.Fake.Calls.Where(call => call.Method == DeviceMethods.InteractionsPan).Select(call => call.Args!)];

    private static void AssertPans(Harness h, params string[] expected)
    {
        var actual = Pans(h);
        Assert.Equal(expected.Length, actual.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            Assert.True(
                JsonNode.DeepEquals(JsonNode.Parse(expected[index]), actual[index]),
                $"pan {index}: expected {expected[index]} but was {actual[index].ToJsonString()}"
            );
        }
    }

    [Fact]
    public async Task Swipes_the_scroll_container_under_the_screen_centre_on_a_screen_swipe()
    {
        var (h, session) = await ListHarness();
        var root = await RootOf(session);
        await Perform(session, root, Swipe(ScrollDirection.Down), OperationContext.Agent);
        AssertPans(h, ListDownArgs);
    }

    [Fact]
    public async Task Swipes_a_node_across_its_box_whether_it_is_inside_a_scroll_container_or_not()
    {
        var (h, session) = await ListHarness();
        await Perform(session, await Observed(session, "Row 5"), Swipe(ScrollDirection.Down), OperationContext.Agent);
        await Perform(
            session,
            await Observed(session, "Continue"),
            Swipe(ScrollDirection.Down),
            OperationContext.Agent
        );
        AssertPans(
            h,
            """{"x":195,"y":410,"dx":0,"dy":-20,"durationMs":400}""",
            """{"x":195,"y":805,"dx":0,"dy":-30,"durationMs":400}"""
        );
    }

    [Fact]
    public async Task Reads_the_screen_again_for_its_containers_when_an_action_came_after_the_last_read()
    {
        var (h, session) = await ListHarness();
        var root = await RootOf(session);
        await Perform(session, await Observed(session, "Continue"), new LocatorAction.Tap(), OperationContext.Agent);
        // The tap opened a sheet with a shorter list, from y 400 to 800.
        var moved = Snap(MovedList(400, 400));
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => moved.DeepClone());
        await Perform(session, root, Swipe(ScrollDirection.Down), OperationContext.Agent);
        AssertPans(h, """{"x":195,"y":700,"dx":0,"dy":-200,"durationMs":400}""");
    }

    [Fact]
    public async Task Reads_the_screen_again_for_its_containers_when_the_last_read_is_more_than_half_a_second_old()
    {
        var (h, session) = await ListHarness();
        var root = await RootOf(session);
        var moved = Snap(MovedList(400, 400));
        // The app moved the list to y 400 to 800 with no input, such as a banner sliding in above it.
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => moved.DeepClone());
        h.Clock.Advance(TimeSpan.FromMilliseconds(500));
        await Perform(session, root, Swipe(ScrollDirection.Down), OperationContext.Agent);
        AssertPans(h, ListDownArgs);

        var original = Snap(ListNodes);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => original.DeepClone());
        await RootOf(session);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => moved.DeepClone());
        h.Clock.Advance(TimeSpan.FromMilliseconds(501));
        await Perform(session, root, Swipe(ScrollDirection.Down), OperationContext.Agent);
        AssertPans(h, ListDownArgs[0], """{"x":195,"y":700,"dx":0,"dy":-200,"durationMs":400}""");
    }

    [Fact]
    public async Task Swipes_the_visible_scroll_container_under_the_centre_past_a_hidden_one_and_one_with_no_height()
    {
        var nodes = ListNodes
            .Concat([
                N(
                    "@e10",
                    index: 9,
                    parentIndex: 1,
                    depth: 2,
                    type: "ScrollView",
                    visibleToUser: false,
                    rect: R(0, 300, 390, 200)
                ),
                N("@e11", index: 10, parentIndex: 1, depth: 2, type: "ScrollView", rect: R(0, 422, 390, 0)),
            ])
            .ToArray();
        var (h, session) = await ListHarness(Snap(nodes));
        await Perform(session, await RootOf(session), Swipe(ScrollDirection.Down), OperationContext.Agent);
        AssertPans(h, ListDownArgs);
    }

    [Fact]
    public async Task Swipes_a_native_list_that_fills_part_of_the_screen_and_brings_its_rows_into_view_within_it()
    {
        RawNode[] nodes =
        [
            N("@e1", index: 0, depth: 0, type: "application", label: "Settings", rect: R(0, 0, 390, 844)),
            N("@e2", index: 1, parentIndex: 0, depth: 1, type: "RecyclerView", rect: R(0, 300, 390, 300)),
            N("@e3", index: 2, parentIndex: 1, depth: 2, type: "button", label: "Row 8", rect: R(0, 580, 390, 40)),
        ];
        var (h, session) = await ListHarness(Snap(nodes));
        var root = await RootOf(session);
        await Perform(session, root, Swipe(ScrollDirection.Down), OperationContext.Agent);
        await Perform(
            session,
            await Observed(session, "Row 8"),
            new LocatorAction.ScrollIntoView(),
            OperationContext.Agent
        );
        AssertPans(
            h,
            """{"x":195,"y":525,"dx":0,"dy":-150,"durationMs":400}""",
            """{"x":195,"y":525,"dx":0,"dy":-150,"durationMs":800}"""
        );
    }

    [Fact]
    public async Task Measures_the_screen_after_reading_it_again_so_a_rotated_screen_is_swiped_across_its_new_size()
    {
        var h = Harness.Create(options => options with { Settle = false, TransitionMilliseconds = 0 });
        var session = await OpenAttempt(h);
        var root = await RootOf(session);
        await Perform(session, await Observed(session, "About"), new LocatorAction.Tap(), OperationContext.Agent);
        var rotated = Snap(
            [N("@e1", index: 0, depth: 0, type: "application", label: "Settings", rect: R(0, 0, 844, 390))],
            width: 844,
            height: 390
        );
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => rotated.DeepClone());
        await Perform(session, root, Swipe(ScrollDirection.Down), OperationContext.Agent);
        AssertPans(h, """{"x":422,"y":292.5,"dx":0,"dy":-195,"durationMs":400}""");
    }

    [Fact]
    public async Task Sends_no_drag_of_a_split_swipe_when_its_budget_does_not_have_room_for_every_drag()
    {
        var (h, session) = await ListHarness();
        var root = await RootOf(session);
        // A distance of 1 is two drags of 400 ms, so 600 ms has room for only one.
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            Perform(
                session,
                root,
                Swipe(ScrollDirection.Down, distance: 1),
                OperationContext.Agent with
                {
                    Timeout = TimeSpan.FromMilliseconds(600),
                }
            )
        );
        Assert.Equal(EngineErrorCodes.OperationTimeout, failure.Code);
        Assert.Equal(EngineErrorCodes.OperationTimeout, Assert.IsType<EngineException>(failure.InnerException).Code);
        Assert.Empty(Pans(h));
    }

    [Fact]
    public async Task Reports_a_split_swipe_whose_later_drag_no_longer_fits_its_budget_as_possibly_committed_and_reads_the_screen_again_after_it()
    {
        var (h, session) = await ListHarness();
        var root = await RootOf(session);
        // The first drag is acknowledged late, so too little of the budget is left for the second.
        h.Fake.RespondAsync(DeviceMethods.InteractionsPan, (_, _) =>
        {
            h.Clock.Spend(TimeSpan.FromMilliseconds(700));
            return Task.FromResult<JsonNode?>(new JsonObject());
        });
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            Perform(
                session,
                root,
                Swipe(ScrollDirection.Down, distance: 1),
                OperationContext.Agent with
                {
                    Timeout = TimeSpan.FromMilliseconds(1_000),
                }
            )
        );
        Assert.Equal(EngineErrorCodes.ActionMayHaveCommitted, failure.Code);
        Assert.Equal(EngineErrorCodes.OperationTimeout, Assert.IsType<EngineException>(failure.InnerException).Code);
        Assert.Single(Pans(h));

        h.Fake.Respond(DeviceMethods.InteractionsPan, _ => new JsonObject());
        var moved = Snap(MovedList(400, 400));
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => moved.DeepClone());
        await Perform(session, root, Swipe(ScrollDirection.Down), OperationContext.Agent);
        JsonAssert.Args(
            """{"x":195,"y":700,"dx":0,"dy":-200,"durationMs":400}""",
            h.Fake.LastArgs(DeviceMethods.InteractionsPan)
        );
    }

    [Fact]
    public async Task Does_not_drag_a_node_inside_its_scroll_container_or_a_node_outside_any_container()
    {
        var (h, session) = await ListHarness();
        foreach (var name in new[] { "Row 9", "Row 5", "Row 1", "Row 12", "Continue" })
        {
            await Perform(
                session,
                await Observed(session, name),
                new LocatorAction.ScrollIntoView(),
                OperationContext.Agent
            );
        }

        Assert.Empty(Pans(h));
    }

    [Fact]
    public async Task Drags_a_node_that_reaches_past_its_scroll_container_edge_to_the_middle()
    {
        var (h, session) = await ListHarness();
        await Perform(
            session,
            await Observed(session, "Row 13"),
            new LocatorAction.ScrollIntoView(),
            OperationContext.Agent
        );
        // Row 13's centre is 300 below the list's middle.
        AssertPans(h, """{"x":195,"y":550,"dx":0,"dy":-300,"durationMs":800}""");
    }

    [Fact]
    public async Task Drags_every_part_of_a_move_longer_than_one_drag()
    {
        var (h, session) = await ListHarness();
        await Perform(
            session,
            await Observed(session, "Card"),
            new LocatorAction.ScrollIntoView(),
            OperationContext.Agent
        );
        // The card's centre is 450 below the list's middle, 0.75 of the list, so two drags of 225.
        AssertPans(
            h,
            """{"x":195,"y":550,"dx":0,"dy":-225,"durationMs":800}""",
            """{"x":195,"y":550,"dx":0,"dy":-225,"durationMs":800}"""
        );
    }

    [Fact]
    public async Task Drags_a_row_flush_with_an_edge_that_has_content_hidden_past_it_since_a_row_is_clipped_to_the_screen()
    {
        var (h, session) = await ListHarness(Snap(HiddenPast(false, true)));
        foreach (var name in new[] { "Row 12", "Row 1" })
        {
            await Perform(
                session,
                await Observed(session, name),
                new LocatorAction.ScrollIntoView(),
                OperationContext.Agent
            );
        }

        // Row 12's centre is 290 below the list's middle. Nothing is hidden above Row 1.
        AssertPans(h, """{"x":195,"y":550,"dx":0,"dy":-290,"durationMs":800}""");
    }

    [Fact]
    public async Task Does_not_drag_a_node_inside_its_scroll_container_far_from_the_middle_even_with_content_hidden_past_that_edge()
    {
        var (h, session) = await ListHarness(Snap(HiddenPast(true, true)));
        foreach (var name in new[] { "Row 9", "Row 5" })
        {
            await Perform(
                session,
                await Observed(session, name),
                new LocatorAction.ScrollIntoView(),
                OperationContext.Agent
            );
        }

        // Row 9's centre is 270 below the list's middle, but its box is inside the list.
        Assert.Empty(Pans(h));
    }

    [Fact]
    public async Task Swipes_the_vertical_scroll_container_under_the_screen_centre_on_a_vertical_screen_swipe_past_a_horizontal_one()
    {
        var nodes = ListNodes
            .Concat([
                N("@e10", index: 9, parentIndex: 1, depth: 2, type: "HorizontalScrollView", rect: R(0, 360, 390, 120)),
            ])
            .ToArray();
        var (h, session) = await ListHarness(Snap(nodes));
        var root = await RootOf(session);
        await Perform(session, root, Swipe(ScrollDirection.Down), OperationContext.Agent);
        await Perform(session, root, Swipe(ScrollDirection.Left), OperationContext.Agent);
        AssertPans(h, ListDownArgs[0], """{"x":97.5,"y":420,"dx":195,"dy":0,"durationMs":400}""");
    }

    [Fact]
    public async Task Sends_no_further_drag_of_a_split_swipe_once_it_is_cancelled()
    {
        var (h, session) = await ListHarness();
        var root = await RootOf(session);
        using var controller = new CancellationTokenSource();
        h.Fake.RespondAsync(DeviceMethods.InteractionsPan, async (_, _) =>
        {
            await controller.CancelAsync();
            await Task.Delay(10);
            return new JsonObject();
        });
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            session.PerformAsync(
                root,
                Swipe(ScrollDirection.Down, distance: 1),
                OperationContext.Agent,
                controller.Token
            )
        );
        Assert.Equal(EngineErrorCodes.Cancelled, failure.Code);
        await Task.Delay(50);
        Assert.Single(Pans(h));
    }

    [Fact]
    public async Task Drags_a_node_behind_the_soft_keyboard_into_the_part_of_its_scroll_container_above_the_keyboard()
    {
        // The keyboard covers the screen from y 500, so the list shows y 100..500.
        var (h, session) = await ListHarness(Snap(ListNodes, VisibleKeyboard(500, 344)));
        await Perform(
            session,
            await Observed(session, "Row 9"),
            new LocatorAction.ScrollIntoView(),
            OperationContext.Agent
        );
        // Row 9's centre is 370 below the middle of the part above the keyboard,
        // so two drags of 185 that start a quarter up from the keyboard.
        AssertPans(
            h,
            """{"x":195,"y":400,"dx":0,"dy":-185,"durationMs":800}""",
            """{"x":195,"y":400,"dx":0,"dy":-185,"durationMs":800}"""
        );
    }

    [Fact]
    public async Task Leaves_a_node_where_it_is_when_the_soft_keyboard_is_up_with_unknown_bounds()
    {
        var unknown = new JsonObject { ["kind"] = "visibility-only", ["visible"] = true };
        var (h, session) = await ListHarness(Snap(ListNodes, unknown));
        await Perform(
            session,
            await Observed(session, "Row 13"),
            new LocatorAction.ScrollIntoView(),
            OperationContext.Agent
        );
        Assert.Empty(Pans(h));
    }

    [Fact]
    public async Task Reads_its_scroll_container_from_a_full_capture_when_snapshots_keep_interactive_nodes_only()
    {
        var h = Harness.Create(options =>
            options with
            {
                Settle = false,
                TransitionMilliseconds = 0,
                Snapshot = SnapshotMode.Interactive,
            }
        );
        var full = Snap(ListNodes);
        var interactiveNodes = ListNodes
            .Where(node => node.Ref != "@e2")
            .Select(node =>
                node.Index == 0 ? node : node with { ParentIndex = 0, Depth = 1, Index = node.Index!.Value - 1 }
            )
            .ToArray();
        var interactive = Snap(interactiveNodes);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, args =>
            args?["interactiveOnly"]?.GetValue<bool>() == true ? interactive.DeepClone() : full.DeepClone()
        );
        var session = await OpenAttempt(h);
        await Perform(
            session,
            await Observed(session, "Row 13"),
            new LocatorAction.ScrollIntoView(),
            OperationContext.Agent
        );
        AssertPans(h, """{"x":195,"y":550,"dx":0,"dy":-300,"durationMs":800}""");
    }

    [Fact]
    public async Task Reads_the_screen_again_for_a_screen_swipe_after_an_input_that_failed()
    {
        var (h, session) = await ListHarness();
        var root = await RootOf(session);
        h.Fake.Respond(DeviceMethods.InteractionsPress, _ => throw new InvalidOperationException("press failed"));
        var continueButton = await Observed(session, "Continue");
        await Assert.ThrowsAnyAsync<Exception>(() =>
            Perform(session, continueButton, new LocatorAction.Tap(), OperationContext.Agent)
        );
        // The tap may have opened a sheet with a shorter list, from y 400 to 800.
        var moved = Snap(MovedList(400, 400));
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => moved.DeepClone());
        await Perform(session, root, Swipe(ScrollDirection.Down), OperationContext.Agent);
        AssertPans(h, """{"x":195,"y":700,"dx":0,"dy":-200,"durationMs":400}""");
    }

    [Fact]
    public async Task Swipes_above_a_soft_keyboard_that_a_keyboard_check_saw_after_the_last_read()
    {
        var (h, session) = await ListHarness();
        var root = await RootOf(session);
        // The keyboard came up from y 500 after the screen was read.
        var keyboard = Snap(ListNodes, VisibleKeyboard(500, 344));
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => keyboard.DeepClone());
        Assert.True(await session.Surface.KeyboardShownAsync(CancellationToken.None));
        await Perform(session, root, Swipe(ScrollDirection.Down), OperationContext.Agent);
        // The list shows y 100..500 above the keyboard.
        AssertPans(h, """{"x":195,"y":400,"dx":0,"dy":-200,"durationMs":400}""");
    }

    [Fact]
    public async Task Reads_the_screen_again_for_a_screen_swipe_after_waiting_out_a_transition()
    {
        var (h, session) = await ListHarness(transition: 120);
        var root = await RootOf(session);
        await Perform(session, root, Swipe(ScrollDirection.Down), OperationContext.Test);
        await RootOf(session);
        // The list moves while the transition plays out, to y 400 to 800.
        var moved = Snap(MovedList(400, 400));
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => moved.DeepClone());
        await Perform(session, root, Swipe(ScrollDirection.Down), OperationContext.Test);
        AssertPans(h, ListDownArgs[0], """{"x":195,"y":700,"dx":0,"dy":-200,"durationMs":400}""");
    }

    [Fact]
    public async Task Taps_a_control_that_the_screen_showed_right_before_a_screen_swipe_after_one_re_read_100_ms_later()
    {
        var (h, session) = await ListHarness(transition: 120);
        var root = await RootOf(session);
        await Perform(session, await Observed(session, "Continue"), new LocatorAction.Tap(), OperationContext.Test);
        // The tap shows a Done button, and the transition has passed by the swipe.
        var withDone = Snap([
            .. ListNodes,
            N("@e10", index: 9, parentIndex: 0, depth: 1, type: "button", label: "Done", rect: R(0, 40, 390, 40)),
        ]);
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => withDone.DeepClone());
        h.Clock.Advance(TimeSpan.FromMilliseconds(150));
        await Perform(session, root, Swipe(ScrollDirection.Down), OperationContext.Test);
        h.Clock.Advance(TimeSpan.FromMilliseconds(100));
        var done = await Observed(session, "Done");
        var startedAt = h.Clock.GetUtcNow();
        await Perform(session, done, new LocatorAction.Tap(), OperationContext.Test);
        Assert.Equal(TimeSpan.FromMilliseconds(100), h.Clock.GetUtcNow() - startedAt);
    }

    [Fact]
    public async Task Does_not_count_a_scrollIntoView_that_sends_no_drag_as_an_action()
    {
        var (h, session) = await ListHarness();
        var root = await RootOf(session);
        await Perform(
            session,
            await Observed(session, "Row 5"),
            new LocatorAction.ScrollIntoView(),
            OperationContext.Test
        );
        var reads = h.Fake.Methods().Count(method => method == DeviceMethods.CaptureSnapshot);
        await Perform(session, root, Swipe(ScrollDirection.Down), OperationContext.Test);
        Assert.Equal(reads, h.Fake.Methods().Count(method => method == DeviceMethods.CaptureSnapshot));
        AssertPans(h, ListDownArgs);
    }
}
