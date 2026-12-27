// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using static E2E.Mobile.Tests.RawNodes;
using static E2E.Mobile.Tests.Screens;

namespace E2E.Mobile.Tests.KeyboardTaps;

/// <summary>Upstream's <c>describe('keyboard tap safety')</c> of <c>packages/mobile/tests/unit/keyboard-taps.test.ts</c>.</summary>
public sealed class KeyboardTapSafetyTests
{
    private static readonly Rect KeyboardFrame = new(0, 583, 402, 233);

    private static readonly PointerAction Tap = new PointerAction.Tap();

    private static JsonObject Visible(Rect frame) =>
        new()
        {
            ["kind"] = "visible",
            ["frame"] = new JsonObject
            {
                ["x"] = frame.X,
                ["y"] = frame.Y,
                ["width"] = frame.Width,
                ["height"] = frame.Height,
            },
        };

    private static JsonObject Keyboard() => Visible(KeyboardFrame);

    private static JsonObject Absent() => new() { ["kind"] = "absent" };

    private static JsonObject Probe() => new() { ["kind"] = "visibility-only", ["visible"] = true };

    private static JsonObject Rejected() => new() { ["kind"] = "tree-rejected", ["derivation"] = "docked-tree" };

    private static JsonObject Onboarding(JsonObject? keyboard, RawNode[]? nodes = null)
    {
        var snapshot = JsonNode
            .Parse(
                File.ReadAllText(
                    Path.Combine(AppContext.BaseDirectory, "Fixtures", "snapshots", "ios", "sequential-onboarding.json")
                )
            )!
            .AsObject();
        if (nodes is not null)
        {
            snapshot["nodes"] = FakeDeviceClient.NodesOnly(nodes)["nodes"]!.DeepClone();
        }

        snapshot["keyboard"] = keyboard;
        return snapshot;
    }

    private static JsonObject Settings(params (string Key, JsonNode? Value)[] more)
    {
        var snapshot = FakeDeviceClient.SettingsSnapshot();
        foreach (var (key, value) in more)
        {
            snapshot[key] = value;
        }

        return snapshot;
    }

    private static JsonObject Moving() => Settings(("keyboard", Rejected()));

    private static JsonObject Of(RawNode[] nodes, params (string Key, JsonNode? Value)[] more) =>
        FakeDeviceClient.SnapshotOf(nodes, more);

    private static void Answer(Harness h, Func<JsonObject> snapshot) =>
        h.Fake.Respond(DeviceMethods.CaptureSnapshot, _ => snapshot());

    private static async Task<(Harness H, MobileSurface Session)> Open(int? transition = null)
    {
        var h = transition is { } ms
            ? Harness.Create(options => options with { TransitionMilliseconds = ms })
            : Harness.Create();
        var session = await OpenAttempt(h);
        h.SpendOnWaits();
        return (h, session);
    }

    private static OperationContext TestCall(int timeoutMs = 30_000) =>
        new OperationContext(OperationOrigin.Test) { Timeout = TimeSpan.FromMilliseconds(timeoutMs) };

    private static OperationContext Operation() =>
        new OperationContext(OperationOrigin.Agent) { Timeout = TimeSpan.FromSeconds(30) };

    private static async Task<SemanticNode> ByTestId(MobileSurface session, string testId) =>
        (
            await session.LocateAsync(
                LocatorExpression.For("testid", TextMatch.FromString(testId), new TextMatchOptions(), nameof(testId)),
                TimeSpan.FromSeconds(30),
                CancellationToken.None
            )
        )[0];

    private static Task Perform(
        MobileSurface session,
        SemanticNode node,
        LocatorAction action,
        OperationContext context
    ) => session.PerformAsync(node, action, context, CancellationToken.None);

    private static Task PerformAt(
        MobileSurface session,
        double x,
        double y,
        PointerAction action,
        OperationContext context
    ) => session.PerformAtAsync(new Point(x, y), action, context, CancellationToken.None);

    private static async Task Blocked(Func<Task> act)
    {
        var failure = await Assert.ThrowsAsync<EngineException>(act);
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.False(failure.Retryable);
        Assert.Contains("screen.keyboard.dismiss()", failure.Message, StringComparison.Ordinal);
    }

    private static async Task Fails(string code, Func<Task> act)
    {
        var failure = await Assert.ThrowsAsync<EngineException>(act);
        Assert.Equal(code, failure.Code);
    }

    private static async Task Stale(Func<Task> act)
    {
        var failure = await Assert.ThrowsAsync<EngineException>(act);
        Assert.Equal("NODE_STALE", failure.Code);
        Assert.True(failure.Retryable);
    }

    private static int Count(Harness h, string method) => h.Fake.Methods().Count(called => called == method);

    private static string Ref(Harness h, string method) => (string)h.Fake.LastArgs(method)!["ref"]!;

    private static void Point(Harness h, double x, double y)
    {
        var args = h.Fake.LastArgs("interactions.press")!;
        Assert.Equal(x, args["x"]!.GetValue<double>());
        Assert.Equal(y, args["y"]!.GetValue<double>());
    }

    private static bool Hidden(SemanticNode node) => node.States?.Hidden == true;

    [Fact]
    public async Task Blocks_Continue_below_the_XCTest_keys_but_allows_a_key_and_the_keyboard_dock_by_ref()
    {
        var (h, session) = await Open();
        Answer(h, () => Onboarding(Keyboard()));
        var button = await ByTestId(session, "continue-button");
        Assert.True(Hidden(button));
        await Fails("UNSUPPORTED_CAPABILITY", () => Perform(session, button, new LocatorAction.Focus(), TestCall()));
        await Blocked(() => Perform(session, button, new LocatorAction.Tap(), TestCall(500)));
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());
        Answer(h, () =>
        {
            var snapshot = Onboarding(Probe());
            snapshot["truncated"] = true;
            return snapshot;
        });
        foreach (var name in new[] { "q", "Next keyboard", "Dictate" })
        {
            var key = await Observed(session, name);
            Assert.Null(key.States?.Hidden);
            await Perform(session, key, new LocatorAction.Tap(), Operation());
        }

        Assert.Equal(3, Count(h, "interactions.press"));
    }

    [Fact]
    public async Task Waits_for_the_keyboard_to_clear_and_taps_the_newly_located_button_once()
    {
        var (h, session) = await Open(transition: 0);
        JsonObject Snapshot(bool covered) =>
            Settings(
                (
                    "nodes",
                    FakeDeviceClient.NodesOnly([
                        SettingsNodes[0],
                        N(
                            covered ? "@e2" : "@e3",
                            index: 1,
                            parentIndex: 0,
                            type: "Button",
                            identifier: "submit",
                            rect: new Rect(10, 640, 370, 44)
                        ),
                    ])["nodes"]!.DeepClone()
                ),
                ("keyboard", covered ? Keyboard() : Absent())
            );
        Answer(h, () => Snapshot(true));
        var submit = await ByTestId(session, "submit");
        Answer(h, () => Snapshot(false));
        await Perform(session, submit, new LocatorAction.Tap(), TestCall(1_000));
        Assert.Equal(1, Count(h, "interactions.press"));
        Assert.StartsWith("@e3", Ref(h, "interactions.press"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refuses_the_covered_centre_of_a_visible_container_and_allows_an_uncovered_point_on_it()
    {
        var (h, session) = await Open();
        RawNode[] nodes =
        [
            SettingsNodes[0],
            N("e2", index: 1, parentIndex: 0, type: "Cell", label: "Row", rect: new Rect(0, 500, 390, 200)),
            N("e3", index: 2, parentIndex: 1, type: "StaticText", label: "Label", rect: new Rect(20, 510, 50, 20)),
            N("e4", index: 3, parentIndex: 0, type: "Keyboard", rect: KeyboardFrame),
        ];
        Answer(h, () => Of(nodes, ("keyboard", Rejected())));
        var row = await Observed(session, "Row");
        Assert.Null(row.States?.Hidden);
        await Blocked(() => Perform(session, row, new LocatorAction.Tap(), Operation()));
        await Blocked(() => PerformAt(session, 40, 600, Tap, TestCall()));
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());
        await PerformAt(session, 40, 520, Tap, TestCall());
        Point(h, 40, 520);
    }

    [Theory]
    [InlineData("TextField", false, 560)]
    [InlineData("SearchField", true, 650)]
    public async Task Blocks_fill_and_clear_on_a_field_until_its_focus_tap_is_clear_of_the_keyboard(
        string type,
        bool focused,
        double y
    )
    {
        var (h, session) = await Open();
        RawNode[] nodes =
        [
            SettingsNodes[0],
            N(
                "e2",
                index: 1,
                parentIndex: 0,
                type: type,
                focused: focused,
                label: "Notes",
                rect: new Rect(24, y, 340, 60)
            ),
        ];
        Answer(h, () => Onboarding(Keyboard(), nodes));
        var notes = await Observed(session, "Notes");
        Assert.Null(notes.States?.Hidden);
        await Blocked(() => Perform(session, notes, new LocatorAction.Fill("draft"), TestCall()));
        await Blocked(() => Perform(session, notes, new LocatorAction.Clear(), TestCall()));
        Assert.DoesNotContain("interactions.fill", h.Fake.Methods());

        Answer(h, () => Onboarding(Absent(), nodes));
        var exposed = await Observed(session, "Notes");
        await Perform(session, exposed, new LocatorAction.Fill("draft"), TestCall());
        Assert.StartsWith("@e2", Ref(h, "interactions.fill"), StringComparison.Ordinal);
        Assert.Equal("draft", (string)h.Fake.LastArgs("interactions.fill")!["text"]!);
        await Perform(session, exposed, new LocatorAction.Clear(), TestCall());
        Assert.StartsWith("@e2", Ref(h, "interactions.fill"), StringComparison.Ordinal);
        Assert.Equal("", (string)h.Fake.LastArgs("interactions.fill")!["text"]!);
    }

    [Fact]
    public async Task Guards_a_full_width_button_listed_after_inset_keyboard_keys_in_the_same_window()
    {
        var (h, session) = await Open();
        var frame = new Rect(4, 583, 394, 291);
        RawNode[] nodes =
        [
            N(index: 0, type: "Window", rect: new Rect(0, 0, 402, 874)),
            N(index: 1, parentIndex: 0, type: "Keyboard", rect: frame),
            N("e3", index: 2, parentIndex: 0, type: "Button", label: "Submit", rect: new Rect(0, 830, 402, 44)),
        ];
        Answer(h, () => Onboarding(Visible(frame), nodes));
        var button = await Observed(session, "Submit");
        Assert.True(Hidden(button));
        await Blocked(() => PerformAt(session, 1, 850, Tap, TestCall()));
        await Blocked(() => Perform(session, button, new LocatorAction.ScrollIntoView(), TestCall()));
        await Blocked(() => Perform(session, button, new LocatorAction.Tap(), Operation()));
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());
    }

    [Fact]
    public async Task Checks_the_inner_switch_that_receives_a_toggle_press_even_when_the_row_centre_is_clear()
    {
        var (h, session) = await Open();
        RawNode[] nodes =
        [
            SettingsNodes[0],
            N(
                "e2",
                index: 1,
                parentIndex: 0,
                type: "Switch",
                value: "0",
                label: "Alerts",
                rect: new Rect(10, 520, 370, 100)
            ),
            N("e3", index: 2, parentIndex: 1, type: "Switch", value: "0", rect: new Rect(320, 580, 50, 30)),
        ];
        Answer(h, () => Onboarding(Keyboard(), nodes));
        var row = await Observed(session, "Alerts");
        Assert.Null(row.States?.Hidden);
        await Blocked(() => Perform(session, row, new LocatorAction.Check(), Operation()));
        await Blocked(() => Perform(session, row, new LocatorAction.Tap(), Operation()));
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());
    }

    [Fact]
    public async Task Checks_fresh_coordinates_over_the_keys_Globe_and_Dictate_without_sending_any_input()
    {
        var (h, session) = await Open();
        await Observed(session, "About");
        Answer(h, () => Onboarding(Keyboard()));
        await Blocked(() => PerformAt(session, 40, 575, Tap, TestCall()));
        await Blocked(() => PerformAt(session, 25, 620, new PointerAction.LongPress(), Operation()));
        await Blocked(() => PerformAt(session, 40, 835, new PointerAction.DoubleTap(), TestCall()));
        await Blocked(() => PerformAt(session, 350, 835, Tap, TestCall()));
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());
        Assert.DoesNotContain("interactions.longPress", h.Fake.Methods());
    }

    [Theory]
    [InlineData("alone")]
    [InlineData("above the keys")]
    [InlineData("inside the keyboard placeholder")]
    public async Task Allows_an_exposed_offset_when_the_suggestion_strip_appears(string placement)
    {
        var (h, session) = await Open();
        List<RawNode> nodes =
        [
            SettingsNodes[0],
            N("e2", index: 1, parentIndex: 0, type: "Button", label: "Save", rect: new Rect(20, 440, 100, 60)),
            N(index: 2, parentIndex: 0, identifier: "SystemInputAssistantView", rect: new Rect(0, 460, 390, 44)),
            N("e4", index: 3, parentIndex: 0, type: "Button", label: "Cancel", rect: new Rect(180, 476, 210, 44)),
        ];
        if (placement == "inside the keyboard placeholder")
        {
            nodes.Add(
                N(
                    index: 4,
                    parentIndex: 0,
                    type: "Other",
                    role: "_UIRemoteKeyboardPlaceholderView",
                    rect: new Rect(0, 460, 390, 384)
                )
            );
        }

        var inset = placement == "inside the keyboard placeholder" ? 14 : 0;
        var keys = new Rect(inset, 504, 390 - (2 * inset), 340);
        Answer(h, () => placement == "alone" ? Of([.. nodes]) : Of([.. nodes], ("keyboard", Visible(keys))));
        var cancel = await Observed(session, "Cancel");
        Assert.Equal(placement != "alone", Hidden(cancel));
        var save = await Observed(session, "Save");
        await Perform(session, save, new LocatorAction.ScrollIntoView(), TestCall());
        Assert.Null(save.States?.Hidden);
        await Blocked(() => Perform(session, save, new LocatorAction.Tap(), TestCall()));
        await Blocked(() => PerformAt(session, 70, 470, Tap, TestCall()));
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());
        await PerformAt(session, 70, 450, Tap, TestCall());
        Point(h, 70, 450);
    }

    [Fact]
    public async Task Keeps_the_exposed_part_of_a_tab_tappable_when_the_keys_cover_its_centre()
    {
        var (h, session) = await Open();
        RawNode[] nodes =
        [
            SettingsNodes[0],
            N("e2", index: 1, parentIndex: 0, type: "Button", label: "Actions", rect: new Rect(260, 761, 130, 49)),
        ];
        JsonObject Capture(Rect keyboard) =>
            Of(
                nodes,
                ("viewport", new JsonObject { ["width"] = 390, ["height"] = 844 }),
                ("keyboard", Visible(keyboard))
            );
        var frame = new Rect(0, 780, 390, 64);
        Answer(h, () => Capture(frame));
        var actions = await Observed(session, "Actions");
        Assert.Null(actions.States?.Hidden);
        await Perform(session, actions, new LocatorAction.ScrollIntoView(), TestCall());
        await Blocked(() => Perform(session, actions, new LocatorAction.Tap(), TestCall()));
        await Blocked(() => PerformAt(session, 325, 785, Tap, TestCall()));
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());
        await PerformAt(session, 325, 773, Tap, TestCall());
        Point(h, 325, 773);

        var raised = new Rect(0, 500, 390, 265);
        Answer(h, () => Capture(raised));
        await Perform(session, await Observed(session, "Actions"), new LocatorAction.Tap(), TestCall());
        Assert.StartsWith("@e2", Ref(h, "interactions.press"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refuses_both_a_point_and_a_node_when_iOS_reports_a_visible_keyboard_without_bounds()
    {
        var (h, session) = await Open();
        var strip = N(
            index: 11,
            parentIndex: 0,
            identifier: "SystemInputAssistantView",
            rect: new Rect(0, 460, 390, 44)
        );
        Answer(h, () => Of([.. SettingsNodes, strip], ("keyboard", Probe())));
        var about = await Observed(session, "About");
        await Blocked(() => Perform(session, about, new LocatorAction.Tap(), Operation()));
        await Blocked(() => PerformAt(session, 45, 650, Tap, TestCall()));
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());

        var fresh = await Observed(session, "About");
        Answer(h, () => Settings(("keyboard", Keyboard())));
        await Stale(() => Perform(session, fresh, new LocatorAction.Tap(), Operation()));
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());
    }

    [Fact]
    public async Task Lets_the_driver_hit_test_a_hosted_iOS_ref_when_the_truncated_tree_cannot_establish_keyboard_visibility()
    {
        var (h, session) = await Open();
        JsonObject Unmeasurable() => new() { ["kind"] = "unmeasurable", ["reason"] = "keyboard-frame-query-timeout" };
        JsonObject Hosted(bool truncated = false) => Settings(("keyboard", Unmeasurable()), ("truncated", truncated));
        Task At() => PerformAt(session, 30, 805, Tap, TestCall());
        Answer(h, () => Hosted(truncated: true));
        await Blocked(At);
        var hold = await ByTestId(session, "ABOUT");
        await Blocked(() => Perform(session, hold, new LocatorAction.LongPress(null), TestCall()));
        Assert.DoesNotContain("interactions.longPress", h.Fake.Methods());
        var about = await ByTestId(session, "ABOUT");
        await Perform(session, about, new LocatorAction.Tap(), TestCall());
        Assert.StartsWith("@e4", Ref(h, "interactions.press"), StringComparison.Ordinal);
        Answer(h, () => Onboarding(Unmeasurable()));
        await Blocked(At);
        Assert.Equal(1, Count(h, "interactions.press"));
        Answer(h, () => Hosted());
        await Perform(session, await Observed(session, "About"), new LocatorAction.Tap(), Operation());
        Assert.StartsWith("@e4", Ref(h, "interactions.press"), StringComparison.Ordinal);
        await At();
        Point(h, 30, 805);
        await Fails("UNSUPPORTED_CAPABILITY", () => session.KeyboardShownAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Blocks_a_separate_dock_button_without_covering_the_gap_beside_a_floating_keyboard()
    {
        var (h, session) = await Open();
        RawNode[] nodes =
        [
            SettingsNodes[0],
            N("e2", index: 1, parentIndex: 0, type: "Button", label: "Save", rect: new Rect(320, 800, 60, 40)),
            N(
                "e3",
                index: 2,
                parentIndex: 0,
                type: "Button",
                role: "UIKeyboardDockItemButton",
                label: "Dictate",
                rect: new Rect(320, 780, 64, 64)
            ),
        ];
        var frame = new Rect(20, 560, 220, 180);
        Answer(h, () => Of(nodes, ("keyboard", Visible(frame))));
        await Blocked(() => PerformAt(session, 350, 820, Tap, TestCall()));
        var save = await Observed(session, "Save");
        Assert.True(Hidden(save));
        await Blocked(() => Perform(session, save, new LocatorAction.Tap(), Operation()));
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());
        await PerformAt(session, 350, 700, Tap, TestCall());
        Point(h, 350, 700);

        var wider = nodes[1] with { Rect = new Rect(270, 800, 120, 40) };
        Answer(h, () => Of([nodes[0], wider, nodes[2]], ("keyboard", Visible(frame))));
        var partial = await Observed(session, "Save");
        await Perform(session, partial, new LocatorAction.ScrollIntoView(), TestCall());
        Assert.Null(partial.States?.Hidden);
        await Blocked(() => Perform(session, partial, new LocatorAction.Tap(), Operation()));
        await PerformAt(session, 290, 820, Tap, TestCall());
        Point(h, 290, 820);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Does_not_use_a_lone_dock_button_to_clear_a_point_over_the_missing_keys(bool truncated)
    {
        var (h, session) = await Open();
        RawNode[] nodes =
        [
            SettingsNodes[0],
            N(
                "e2",
                index: 1,
                parentIndex: 0,
                type: "Button",
                label: "Dictate",
                role: "UIKeyboardDockItemButton",
                rect: new Rect(320, 805, 64, 39)
            ),
            N("e3", index: 2, parentIndex: 0, type: "Button", label: "Save", rect: new Rect(20, 600, 60, 40)),
        ];
        Answer(h, () => Settings(("truncated", truncated), ("nodes", Of(nodes)["nodes"]!.DeepClone())));
        Assert.True((await session.ObserveAsync(CancellationToken.None)).KeyboardVisible);
        var save = await Observed(session, "Save");
        await Blocked(() => Perform(session, save, new LocatorAction.Tap(), Operation()));
        await Blocked(() => PerformAt(session, 40, 620, Tap, TestCall()));
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());
        var dock = await Observed(session, "Dictate");
        await Perform(session, dock, new LocatorAction.Tap(), Operation());
        Assert.StartsWith("@e2", Ref(h, "interactions.press"), StringComparison.Ordinal);
        Answer(h, () =>
            Settings(("truncated", truncated), ("nodes", Of(nodes)["nodes"]!.DeepClone()), ("keyboard", Keyboard()))
        );
        await PerformAt(session, 40, 120, Tap, TestCall());
        Point(h, 40, 120);
    }

    [Fact]
    public async Task Allows_a_point_on_an_accessibility_empty_screen_when_iOS_confirms_the_keyboard_is_absent()
    {
        var (h, session) = await Open();
        Answer(h, () => new JsonObject
            {
                ["nodes"] = Of([SettingsNodes[0]])["nodes"]!.DeepClone(),
                ["snapshotQuality"] = new JsonObject { ["state"] = "sparse" },
                ["keyboard"] = Absent(),
            });
        await PerformAt(session, 10, 125, Tap, Operation());
        Point(h, 10, 125);
    }

    [Theory]
    [InlineData("sparse")]
    [InlineData("invalid viewport")]
    [InlineData("truncated")]
    [InlineData("missing frame")]
    public async Task Requires_a_fresh_point_tap_after_a_transient_capture_failure(string failure)
    {
        var (h, session) = await Open();
        Task At() => PerformAt(session, 10, 125, Tap, TestCall());
        JsonObject Failed()
        {
            switch (failure)
            {
                case "invalid viewport":
                    throw new AgentDeviceError("IOS_SNAPSHOT_ENGINE_FAILED", "invalid viewport");
                case "truncated":
                    return Settings(("truncated", true));
                case "missing frame":
                    return Settings(("keyboard", Probe()));
                default:
                    return new JsonObject
                    {
                        ["nodes"] = Of([SettingsNodes[0]])["nodes"]!.DeepClone(),
                        ["snapshotQuality"] = new JsonObject { ["state"] = "sparse" },
                    };
            }
        }

        var retry = false;
        Answer(h, () =>
        {
            if (retry)
            {
                return Settings(("keyboard", Keyboard()));
            }

            retry = true;
            return Failed();
        });
        var refused = await Assert.ThrowsAsync<EngineException>(At);
        Assert.Equal(failure == "invalid viewport" ? "ENGINE_FAILURE" : "NOT_ACTIONABLE", refused.Code);
        Assert.False(refused.Retryable);
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());
        await At();
        Point(h, 10, 125);
    }

    [Fact]
    public async Task Requires_screen_aligned_keyboard_bounds_for_an_independent_screen_point()
    {
        var (h, session) = await Open();
        var keys = N(index: 10, parentIndex: 0, type: "Keyboard", rect: new Rect(0, 420, 390, 260));
        Task At() => PerformAt(session, 45, 710, Tap, TestCall());
        Answer(h, () => Of([.. SettingsNodes, keys], ("warnings", new JsonArray(DeviceErrors.OriginWarning))));
        var failure = await Assert.ThrowsAsync<EngineException>(At);
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Contains("window", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());
        Answer(h, () => Settings(("warnings", new JsonArray(DeviceErrors.OriginWarning)), ("keyboard", Absent())));
        await At();
        Point(h, 45, 710);
    }

    [Fact]
    public async Task Withholds_a_moving_box_and_checks_each_explicit_point_against_its_own_screen()
    {
        var (h, session) = await Open();
        Answer(h, Moving);
        async Task<BoundingBox?> Box() => (await ByTestId(session, "ABOUT")).Rect;
        Assert.Null(await Box());
        Task At() => PerformAt(session, 195, 125, Tap, TestCall());
        await Blocked(At);
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());
        Answer(h, () => Settings(("keyboard", Absent())));
        await At();
        Point(h, 195, 125);
        Assert.NotNull(await Box());
    }

    [Theory]
    [InlineData(OperationOrigin.Agent)]
    [InlineData(OperationOrigin.Test)]
    public async Task Leaves_resolution_to_Core_when_only_a_lookalike_remains_after_the_keyboard_settles(
        OperationOrigin origin
    )
    {
        var (h, session) = await Open(transition: 500);
        var first = N(
            "@e2",
            index: 1,
            parentIndex: 0,
            type: "button",
            label: "Delete",
            rect: new Rect(10, 100, 80, 40)
        );
        var second = first with { Ref = "@e3", Index = 2, Rect = new Rect(10, 200, 80, 40) };
        Answer(h, () => Of([SettingsNodes[0], first, second], ("keyboard", Rejected())));
        var selected = await Observed(session, "Delete");
        var reads = 0;
        Answer(h, () =>
            origin == OperationOrigin.Agent && ++reads == 1
                ? Moving()
                : Of([SettingsNodes[0], second], ("keyboard", Absent()))
        );
        var call = origin == OperationOrigin.Test ? TestCall() : Operation();
        await Stale(() => Perform(session, selected, new LocatorAction.Tap(), call));
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());
    }

    [Fact]
    public async Task Sends_Enter_without_a_tap_when_the_field_gains_focus_while_the_keyboard_settles()
    {
        var (h, session) = await Open();
        Answer(h, Moving);
        var search = await Observed(session, "Search");
        RawNode[] nodes =
        [
            .. SettingsNodes.Select(node =>
                node.Label == "Search" ? node with { Focused = true, Rect = new Rect(10, 600, 300, 40) } : node
            ),
        ];
        Answer(h, () => Of(nodes, ("keyboard", Keyboard())));
        var enter = new LocatorAction.Press("Enter");
        await Stale(() => Perform(session, search, enter, Operation()));
        Assert.DoesNotContain("command.keyboard", h.Fake.Methods());
        var focused = await Observed(session, "Search");
        await Perform(session, focused, enter, Operation());
        Assert.Equal("enter", (string)h.Fake.LastArgs("command.keyboard")!["action"]!);
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());
    }

    [Fact]
    public async Task Skips_a_covered_toggle_that_reached_the_requested_state_during_a_transition()
    {
        var (h, session) = await Open(transition: 500);
        var toggle = await Observed(session, "Airplane Mode");
        RawNode[] nodes =
        [
            .. SettingsNodes.Select(node =>
                node.Label == "Airplane Mode" ? node with { Value = "1", Rect = new Rect(10, 600, 300, 40) } : node
            ),
        ];
        Answer(h, () => Of(nodes, ("keyboard", Keyboard())));
        await Perform(session, toggle, new LocatorAction.Check(), TestCall());
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Asks_the_agent_to_refresh_a_tap_after_an_action_changes_the_keyboard(bool visible)
    {
        var (h, session) = await Open();
        Answer(h, () => Onboarding(visible ? Keyboard() : Absent()));
        var button = (
            await session.LocateAsync(
                LocatorExpression.For(
                    "testid",
                    TextMatch.FromString("continue-button"),
                    new TextMatchOptions(),
                    "testId"
                ),
                TimeSpan.FromSeconds(30),
                CancellationToken.None
            )
        )[0];
        if (visible)
        {
            await session.DismissKeyboardAsync(CancellationToken.None);
        }
        else
        {
            await PerformAt(session, 80, 200, Tap, Operation());
        }

        var before = h.Fake.Calls.Count;
        await Stale(() => Perform(session, button, new LocatorAction.Tap(), Operation()));
        Assert.DoesNotContain("interactions.press", h.Fake.Methods().Skip(before));
    }

    [Fact]
    public async Task Sends_nothing_when_the_keyboard_does_not_settle()
    {
        var (h, session) = await Open();
        Answer(h, Moving);
        var about = await Observed(session, "About");
        await Blocked(() => Perform(session, about, new LocatorAction.Tap(), Operation()));
        await Blocked(() => PerformAt(session, 42, 810, Tap, TestCall()));
        Assert.DoesNotContain("interactions.press", h.Fake.Methods());
    }
}
