// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E;
using E2E.Engine;
using E2E.MobileExperimental;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.EngineInput.EngineInputHelpers;
using CorePoint = E2E.MobileExperimental.Core.Point;
using EnginePoint = E2E.Engine.Point;
using Rect = E2E.MobileExperimental.Core.Rect;
using ViewportSize = E2E.MobileExperimental.Core.ViewportSize;

namespace E2E.MobileExperimental.Tests.EngineInput;

/// <summary>
/// Upstream's <c>describe('deterministic actions')</c> of
/// <c>packages/mobile-experimental/tests/unit/engine-input.test.ts</c>, outside its nested <c>scroll containers</c>
/// describe and outside <c>a covered target</c>.
/// </summary>
public sealed class DeterministicActionsTests : EngineInputTestBase
{
    private static readonly Rect Full = new(0, 0, 390, 844);

    private static readonly Rect ListRect = new(0, 100, 390, 700);

    private static ScreenFixture Composer(bool focused) =>
        ScreenHelpers.SettingsSnapshot with
        {
            Nodes =
            [
                .. ScreenHelpers.SettingsNodes.Select(node =>
                    node.Label == "Search" ? node with { Identifier = "composer", Focused = focused } : node
                ),
            ],
        };

    private static Node Subject => new("text-field") { Label = "Subject", Rect = new Rect(20, 185, 180, 30) };

    private static Node PlainWindow =>
        new("Window")
        {
            Depth = 1,
            Subrole = "UIWindow",
            Rect = Full,
        };

    private static ScreenFixture Staged(IEnumerable<string> controllers, string sheet, params Node[] content)
    {
        var nodes = new List<Node>
        {
            new("Window")
            {
                Depth = 1,
                Subrole = "UIWindow",
                Rect = Full,
            },
            new("Other")
            {
                Depth = 2,
                Subrole = "UITransitionView",
                WindowId = "root",
                Rect = Full,
            },
            new("Other")
            {
                Depth = 3,
                Subrole = "UIViewControllerWrapperView",
                Rect = Full,
            },
        };
        foreach (var windowId in controllers)
        {
            nodes.Add(
                new Node("Other")
                {
                    Depth = 4,
                    WindowId = windowId,
                    Rect = Full,
                }
            );
        }

        if (sheet != "none")
        {
            nodes.Add(
                new Node("Other")
                {
                    Depth = 2,
                    Subrole = "UITransitionView",
                    WindowId = "sheet",
                    Rect = Full,
                }
            );
        }

        if (sheet == "full")
        {
            nodes.Add(SheetButton);
        }

        nodes.AddRange(content);
        return SettingsWith([.. nodes]);
    }

    private static ScreenFixture AndroidStage(
        IReadOnlyDictionary<int, Rect> views,
        string windowId = "app",
        params Node[] content
    )
    {
        var nodes = new List<Node>();
        foreach (var (viewId, rect) in views)
        {
            nodes.Add(
                new Node("android.view.ViewGroup")
                {
                    Depth = 1,
                    ViewId = (uint)viewId,
                    WindowId = windowId,
                    Rect = rect,
                }
            );
        }

        nodes.AddRange(content);
        return SettingsWith([.. nodes]);
    }

    private static Node[] Row(int index, double y)
    {
        var rect = new Rect(40, y, 160, 40);
        return
        [
            new Node("cell")
            {
                Identifier = $"row-{index}",
                Depth = 1,
                Rect = rect,
            },
            new Node("text-field")
            {
                Label = "Quantity",
                Depth = 2,
                Rect = rect,
                Focused = index == 9,
            },
        ];
    }

    private static Node RemoveButton(double y) =>
        new("button")
        {
            Depth = 1,
            Label = "Delete",
            Identifier = "delete",
            Rect = new Rect(0, y, 390, 44),
        };

    private static LocatorAction Swipe(
        ScrollDirection direction = ScrollDirection.Down,
        double distance = 0.5,
        int durationMs = 400,
        bool continuation = false
    ) => new LocatorAction.Swipe(direction, distance, TimeSpan.FromMilliseconds(durationMs), continuation);

    private static TapParams LastTap(Harness h) => Args<TapParams>(h, "tap");

    private static void AssertTapAim(
        TapParams tap,
        double x,
        double y,
        string role,
        Rect rect,
        NodeTargetParent? parent = null
    )
    {
        Assert.Equal(new CorePoint(x, y), tap.Point);
        Assert.NotNull(tap.Target);
        Assert.Equal(role, tap.Target!.Role);
        Assert.Equal(rect, tap.Target.Rect);
        if (parent is not null)
        {
            Assert.Equal(parent.Role, tap.Target.Parent!.Role);
            Assert.Equal(parent.Label, tap.Target.Parent.Label);
            Assert.Equal(parent.Identifier, tap.Target.Parent.Identifier);
        }
        else
        {
            Assert.Null(tap.Target.Parent);
        }
    }

    [Fact]
    public async Task Keeps_the_iOS_caret_on_refocus_but_still_taps_and_switches_fields_without_a_second_wait()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        var form = Composer(true);
        h.Fake.Respond("snapshot", () => form with { Nodes = [.. form.Nodes, Subject] });
        Advance(h, 120);
        var field = Assert.Single(await Locate(h, TestId("composer"), TestCall()));
        await Perform(h, field, new LocatorAction.Focus(), TestCall());
        await Perform(h, field, new LocatorAction.Focus(), TestCall());
        Assert.DoesNotContain("tap", h.Fake.Methods());
        await Perform(h, field, new LocatorAction.Tap(), TestCall());
        Assert.Equal("Search", LastTapLabel(h));
        await Sleep(h, 100);

        var subject = await Observed(h, "Subject");
        var start = Now(h);
        await Perform(h, subject, new LocatorAction.Focus(), TestCall());
        Assert.Equal("Subject", LastTapLabel(h));
        Assert.Equal(0.0, MsSince(h, start));
    }

    [Fact]
    public async Task Preserves_focus_acquired_after_tapping_a_placeholder_even_if_the_first_read_is_slow()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        h.Fake.Respond("snapshot", () => Composer(false));
        var placeholder = await Observed(h, "About");
        await Perform(h, placeholder, new LocatorAction.Tap(), TestCall());
        h.Fake.RespondAsync("snapshot", async () =>
        {
            await Delay(h, 150);
            return Composer(false);
        });
        var field = await Observed(h, "Search");
        h.Fake.Respond("snapshot", () => Composer(true));
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            Perform(h, field, new LocatorAction.Focus(), TestCall())
        );
        Assert.Equal("NODE_STALE", error.Code);
        Assert.True(error.Retryable);
        var current = await Observed(h, "Search");
        await Perform(h, current, new LocatorAction.Focus(), TestCall());
        Assert.Equal("About", LastTapLabel(h));
    }

    [Fact]
    public async Task Refocuses_an_unmoved_field_that_lost_focus_while_the_previous_action_settled()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        h.Fake.Respond("snapshot", () => Composer(true));
        var other = await Observed(h, "About");
        await Perform(h, other, new LocatorAction.Tap(), TestCall());
        var field = await Observed(h, "Search");
        h.Fake.Respond("snapshot", () => Composer(false));
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            Perform(h, field, new LocatorAction.Focus(), TestCall())
        );
        Assert.Equal("NODE_STALE", error.Code);
        Assert.True(error.Retryable);
        var current = await Observed(h, "Search");
        await Perform(h, current, new LocatorAction.Focus(), TestCall());
        Assert.Equal("Search", LastTapLabel(h));
    }

    [Fact]
    public async Task Lets_the_scoped_locator_find_a_second_row_when_another_identical_field_moves_into_its_place()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        var offset = 0.0;
        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                Nodes = [.. ScreenHelpers.SettingsNodes.Take(7), .. Row(7, 220 + offset), .. Row(9, 280 + offset)],
            }
        );
        var before = await Observed(h, "About");
        await Perform(h, before, new LocatorAction.Tap(), TestCall());
        var target = Assert.Single(
            await Locate(
                h,
                new LocatorExpression
                {
                    Parent = TestId("row-9"),
                    Kind = "role",
                    Role = "textbox",
                },
                TestCall()
            )
        );
        offset = 60;
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            Perform(h, target, new LocatorAction.Focus(), TestCall())
        );
        Assert.Equal("NODE_STALE", error.Code);
        Assert.True(error.Retryable);
        var next = Assert.Single(
            await Locate(
                h,
                new LocatorExpression
                {
                    Parent = TestId("row-9"),
                    Kind = "role",
                    Role = "textbox",
                },
                TestCall()
            )
        );
        await Perform(h, next, new LocatorAction.Focus(), TestCall());
        Assert.Single(h.Fake.Methods(), method => method == "tap");
    }

    [Fact]
    public async Task Reports_mobile_debug_phases_without_device_arguments_counting_only_actual_waits_and_dispatches()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        var timings = new List<(string Phase, double Ms)>();
        await Drive(h, h.StartAsync());
        await Drive(h, h.OpenAsync(onTiming: (phase, ms) => timings.Add((phase, ms))));
        await OpenApp(h, new MobileAppOpenOptions { Restart = true }, Operation());
        var root = await RootOf(h);
        await Perform(h, root, Swipe(), TestCall());
        await Sleep(h, 2_000);
        var field = await Observed(h, "Search");
        await Perform(h, field, new LocatorAction.Fill("private-value", Sensitive: true), TestCall());

        var waits = timings.Where(t => t.Phase == "mobile.wait.transition").ToList();
        Assert.Single(waits);
        Assert.Equal(120.0, waits[0].Ms);
        Assert.Equal(h.Fake.Of("snapshot").Count, timings.Count(t => t.Phase == "mobile.snapshot"));
        Assert.Equal(
            ["mobile.launch", "mobile.wait.transition", "mobile.swipe", "mobile.relocate", "mobile.input"],
            timings.Where(t => t.Phase != "mobile.snapshot").Select(t => t.Phase).ToArray()
        );
    }

    [Fact]
    public async Task Keeps_device_errors_intact_when_the_timing_listener_throws()
    {
        var h = NewAuto();
        await Drive(h, h.StartAsync());
        var timings = new List<(string Phase, double Ms)>();
        await Drive(
            h,
            h.OpenAsync(
                onTiming: (phase, ms) =>
                {
                    timings.Add((phase, ms));
                    throw new Exception("diagnostic failure");
                }
            )
        );
        await OpenApp(h, new MobileAppOpenOptions { Restart = true }, Operation());
        var root = await RootOf(h);
        h.Fake.Respond("swipe", () => throw new Exception("scroll failed"));
        var error = await Assert.ThrowsAnyAsync<E2EException>(() => Perform(h, root, Swipe(), Operation()));
        Assert.Contains("scroll failed", error.Message, StringComparison.Ordinal);
        Assert.Contains(timings, t => t.Phase == "mobile.swipe" && double.IsFinite(t.Ms));
    }

    [Fact]
    public async Task Keeps_agent_origin_screen_swipes_immediate_with_driver_settling()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        var screen = await RootOf(h);
        var startedAt = Now(h);
        await Perform(h, screen, Swipe(), Operation());
        Assert.Equal(startedAt, Now(h));
        Assert.Equal(["swipe", "settle"], h.Fake.Methods().TakeLast(2).ToArray());
        Assert.Equal(150u, Args<SettleParams>(h, "settle").QuietMs);
    }

    [Theory]
    [InlineData("tap", "tap")]
    [InlineData("doubleTap", "multiTap")]
    [InlineData("swipeTo", "swipe")]
    public async Task Waits_out_the_remaining_transition_budget_before_a_test_action_at_a_point(
        string name,
        string method
    )
    {
        PointerAction action = name switch
        {
            "tap" => new PointerAction.Tap(),
            "doubleTap" => new PointerAction.DoubleTap(),
            _ => new PointerAction.SwipeTo(new EnginePoint(10, 300)),
        };
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 150);
        var about = await Observed(h, "About");
        await Perform(h, about, new LocatorAction.Tap(), TestCall());
        var tappedAt = Now(h);
        await Sleep(h, 30);
        await PerformAt(h, 10, 20, action, TestCall());
        Assert.Equal(120.0, MsSince(h, tappedAt));
        Assert.Equal(method == "tap" ? 2 : 1, h.Fake.Calls.Count(call => call.Method == method));
    }

    [Fact]
    public async Task Sends_no_point_tap_when_its_timeout_covers_only_the_rest_of_the_transition()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 150);
        var about = await Observed(h, "About");
        await Perform(h, about, new LocatorAction.Tap(), TestCall());
        var tappedAt = Now(h);
        await Sleep(h, 30);
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            PerformAt(h, 10, 20, new PointerAction.Tap(), TestCall(timeoutMs: 90))
        );
        Assert.Equal("OPERATION_TIMEOUT", error.Code);
        Assert.Equal(120.0, MsSince(h, tappedAt));
        Assert.Single(h.Fake.Calls, call => call.Method == "tap");
    }

    [Fact]
    public async Task Refuses_iOS_point_gestures_on_the_keyboard_and_its_dock_while_leaving_adjacent_content_tappable()
    {
        var h = NewAuto(new HarnessOptions { Transition = 0 });
        await OpenHandle(h);
        await Observed(h, "About");
        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                Keyboard = new KeyboardInfo.Visible(new Rect(48, 525, 294, 250)),
                Nodes =
                [
                    .. ScreenHelpers.SettingsNodes,
                    new Node("Other") { OnKeyboard = true, Rect = new Rect(0, 602, 390, 38) },
                    new Node("Group") { OnKeyboard = true, Rect = new Rect(0, 412, 390, 400) },
                    new Node("Button")
                    {
                        Label = "Dictation",
                        OnKeyboard = true,
                        Rect = new Rect(338, 787, 44, 42),
                    },
                ],
            }
        );
        var first = await Assert.ThrowsAnyAsync<EngineException>(() =>
            PerformAt(h, 100, 600, new PointerAction.Tap(), TestCall())
        );
        Assert.Equal("NOT_ACTIONABLE", first.Code);
        var second = await Assert.ThrowsAnyAsync<EngineException>(() =>
            PerformAt(h, 360, 808, new PointerAction.DoubleTap(), Operation())
        );
        Assert.Equal("NOT_ACTIONABLE", second.Code);
        var third = await Assert.ThrowsAnyAsync<EngineException>(() =>
            PerformAt(h, 360, 808, new PointerAction.LongPress(TimeSpan.FromMilliseconds(700)), Operation())
        );
        Assert.Equal("NOT_ACTIONABLE", third.Code);
        Assert.DoesNotContain(h.Fake.Methods(), method => method is "tap" or "multiTap" or "longPress");

        await PerformAt(h, 28, 620, new PointerAction.Tap(), TestCall());
        var tap = LastTap(h);
        Assert.Equal(new CorePoint(28, 620), tap.Point);
        Assert.Null(tap.Target);

        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                Keyboard = new KeyboardInfo.Visible(new Rect(0, 525, 390, 270)),
                Truncated = true,
            }
        );
        var refusedCut = await Assert.ThrowsAnyAsync<EngineException>(() =>
            PerformAt(h, 360, 808, new PointerAction.Tap(), TestCall())
        );
        Assert.Equal("NOT_ACTIONABLE", refusedCut.Code);
        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                Keyboard = new KeyboardInfo.Unknown(),
                Truncated = true,
            }
        );
        var unknown = await Assert.ThrowsAnyAsync<EngineException>(() =>
            PerformAt(h, 28, 620, new PointerAction.Tap(), TestCall())
        );
        Assert.Equal("NOT_ACTIONABLE", unknown.Code);
        Assert.Single(h.Fake.Of("tap"));
    }

    [Fact]
    public async Task Checks_a_rotated_viewport_on_a_guard_read_without_skipping_the_next_transition()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 150);
        var about = await Observed(h, "About");
        await Perform(h, about, new LocatorAction.Tap(), TestCall());
        var tappedAt = Now(h);
        h.Fake.Respond("snapshot", () => ScreenHelpers.SettingsSnapshot with { Viewport = new ViewportSize(844, 390) });
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            PerformAt(h, 195, 700, new PointerAction.Tap(), Operation())
        );
        Assert.Contains("outside the 844x390 screen", error.Message, StringComparison.Ordinal);
        await PerformAt(h, 10, 20, new PointerAction.Tap(), TestCall());
        Assert.Equal(120.0, MsSince(h, tappedAt));
        Assert.Equal(2, h.Fake.Of("tap").Count);
    }

    [Fact]
    public async Task Sends_a_point_at_once_when_the_screen_was_read_after_the_last_action()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 150);
        var about = await Observed(h, "About");
        await Perform(h, about, new LocatorAction.Tap(), TestCall());
        await Observed(h, "About");
        var readAt = Now(h);
        await PerformAt(h, 10, 20, new PointerAction.Tap(), TestCall());
        Assert.True(MsSince(h, readAt) < 60);
        Assert.Equal(2, h.Fake.Calls.Count(call => call.Method == "tap"));
    }

    [Theory]
    [InlineData("distinct labels", "List actions", "list-actions", "More actions", "more-actions")]
    [InlineData("the same label", "More", null, "More", null)]
    public async Task Taps_the_inner_triggers_of_SwiftUI_list_menus(
        string names,
        string firstLabel,
        string? firstIdentifier,
        string secondLabel,
        string? secondIdentifier
    )
    {
        var h = NewAuto(new HarnessOptions { Transition = 0 });
        await OpenHandle(h);
        var trigger = new Rect(32, 144, 87, 20);
        var otherTrigger = new Rect(32, 204, 87, 20);
        h.Fake.Respond("snapshot", () => ScreenHelpers.SettingsSnapshot with { Nodes =
                [
                    ScreenHelpers.SettingsNodes[0],
                    new Node("Cell") { Depth = 1, Rect = new Rect(16, 128, 370, 52) },
                    new Node("PopUpButton")
                    {
                        Depth = 2,
                        Label = firstLabel,
                        Identifier = firstIdentifier,
                        Rect = new Rect(16, 128, 370, 52),
                    },
                    new Node("Button") { Depth = 3, Rect = trigger },
                    new Node("StaticText")
                    {
                        Depth = 4,
                        Label = firstLabel,
                        Rect = trigger,
                    },
                    new Node("Cell") { Depth = 1, Rect = new Rect(16, 188, 370, 52) },
                    new Node("PopUpButton")
                    {
                        Depth = 2,
                        Label = secondLabel,
                        Identifier = secondIdentifier,
                        Rect = new Rect(16, 188, 370, 52),
                    },
                    new Node("Button") { Depth = 3, Rect = otherTrigger },
                    new Node("StaticText")
                    {
                        Depth = 4,
                        Label = secondLabel,
                        Rect = otherTrigger,
                    },
                ] });
        var buttons = await Locate(h, new LocatorExpression { Kind = "role", Role = "button" }, TestCall());
        Assert.Equal(new string?[] { firstLabel, secondLabel }, buttons.Select(node => node.Name).ToArray());

        await Perform(h, buttons[0], new LocatorAction.Tap(), TestCall());
        var firstTap = LastTap(h);
        AssertTapAim(
            firstTap,
            75.5,
            154,
            "Button",
            trigger,
            new NodeTargetParent
            {
                Role = "PopUpButton",
                Label = firstLabel,
                Identifier = firstIdentifier,
            }
        );

        await Perform(h, buttons[1], new LocatorAction.Tap(), TestCall());
        var secondTap = LastTap(h);
        AssertTapAim(
            secondTap,
            75.5,
            214,
            "Button",
            otherTrigger,
            new NodeTargetParent
            {
                Role = "PopUpButton",
                Label = secondLabel,
                Identifier = secondIdentifier,
            }
        );
        await Perform(h, buttons[1], new LocatorAction.MultiTap(2), TestCall());
        var multi = Args<MultiTapParams>(h, "multiTap");
        Assert.Equal(new CorePoint(75.5, 214), multi.Point);
        Assert.Equal(2u, multi.Count);
        Assert.Equal("Button", multi.Target!.Role);
        Assert.Equal(otherTrigger, multi.Target.Rect);
        Assert.Equal("PopUpButton", multi.Target.Parent!.Role);
        Assert.Equal(secondLabel, multi.Target.Parent.Label);
        Assert.Equal(secondIdentifier, multi.Target.Parent.Identifier);
        await Perform(h, buttons[1], new LocatorAction.LongPress(TimeSpan.FromMilliseconds(700)), TestCall());
        var longPress = Args<LongPressParams>(h, "longPress");
        Assert.Equal(new CorePoint(75.5, 214), longPress.Point);
        Assert.Equal(700u, longPress.DurationMs);
        Assert.Equal("Button", longPress.Target!.Role);
        Assert.Equal(otherTrigger, longPress.Target.Rect);
        Assert.Equal("PopUpButton", longPress.Target.Parent!.Role);
        Assert.Equal(secondLabel, longPress.Target.Parent.Label);
        Assert.Equal(secondIdentifier, longPress.Target.Parent.Identifier);
        _ = names;
    }

    [Theory]
    [InlineData("named", "Nested", null, null, false)]
    [InlineData("identified", null, "nested", null, false)]
    [InlineData("hidden", null, null, null, true)]
    [InlineData("empty", null, null, 0.0, false)]
    [InlineData("missing", null, null, null, false)]
    public async Task Taps_the_menu_itself_when_the_inner_button_is(
        string kind,
        string? innerLabel,
        string? innerIdentifier,
        double? innerWidth,
        bool innerInvisible
    )
    {
        var h = NewAuto(new HarnessOptions { Transition = 0 });
        await OpenHandle(h);
        var menu = new Rect(16, 128, 370, 52);
        var nodes = new List<Node>
        {
            ScreenHelpers.SettingsNodes[0],
            new Node("PopUpButton")
            {
                Depth = 1,
                Label = "Actions",
                Identifier = "actions",
                Rect = menu,
            },
        };
        if (kind != "missing")
        {
            nodes.Add(
                new Node("Button")
                {
                    Depth = 2,
                    Label = innerLabel,
                    Identifier = innerIdentifier,
                    Invisible = innerInvisible,
                    Rect = new Rect(32, 144, innerWidth ?? 87, 20),
                }
            );
        }

        h.Fake.Respond("snapshot", () => ScreenHelpers.SettingsSnapshot with { Nodes = nodes.ToArray() });
        var button = Assert.Single(await Locate(h, TestId("actions"), TestCall()));
        await Perform(h, button, new LocatorAction.Tap(), TestCall());
        var tap = LastTap(h);
        Assert.Equal(new CorePoint(201, 154), tap.Point);
        Assert.Equal("PopUpButton", tap.Target!.Role);
        Assert.Equal("actions", tap.Target.Identifier);
        Assert.Equal("Actions", tap.Target.Label);
        Assert.Equal(menu, tap.Target.Rect);
    }

    [Fact]
    public async Task Reports_a_scroll_as_possibly_committed_when_the_driver_runs_out_of_time_in_the_read_after_its_drag()
    {
        var h = NewAuto(new HarnessOptions { Transition = 0 });
        await OpenHandle(h);
        var root = await RootOf(h);
        h.Fake.Respond("swipe", () =>
        {
            h.Fake.Respond("snapshot", () =>
                throw new Refusal(DriverErrorCode.Timeout, "the device did not answer in time")
            );
            return null;
        });
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            Perform(h, root, new LocatorAction.ScrollTo(ScrollEdge.Bottom), TestCall())
        );
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", error.Code);
        var inner = Assert.IsType<EngineException>(error.InnerException);
        Assert.Equal("OPERATION_TIMEOUT", inner.Code);
    }

    [Fact]
    public async Task Waits_out_the_transition_before_a_point_when_the_last_scroll_of_the_screen_failed_after_its_swipe()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 150);
        var root = await RootOf(h);
        h.Fake.Respond("swipe", () =>
        {
            h.Fake.Respond("snapshot", () => throw new Exception("the device stopped answering"));
            return null;
        });
        var error = await Assert.ThrowsAnyAsync<E2EException>(() =>
            Perform(h, root, new LocatorAction.ScrollTo(ScrollEdge.Bottom), TestCall())
        );
        Assert.Equal("ENGINE_FAILURE", error.Code);
        var failedAt = Now(h);
        h.Fake.Respond("snapshot", () => ScreenHelpers.SettingsSnapshot);
        await PerformAt(h, 10, 20, new PointerAction.Tap(), TestCall());
        Assert.Equal(120.0, MsSince(h, failedAt));
    }

    [Fact]
    public async Task Waits_out_the_transition_before_a_point_when_only_a_keyboard_check_read_the_screen_after_the_last_action()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 150);
        await Perform(h, await Observed(h, "About"), new LocatorAction.Tap(), TestCall());
        var tappedAt = Now(h);
        h.Fake.Respond("snapshot", () => ScreenHelpers.SettingsSnapshot with { Keyboard = new KeyboardInfo.Absent() });
        Assert.False(await Drive(h, EngineHelpers.KeyboardOn(h.Handle).IsShownAsync()));
        await PerformAt(h, 10, 20, new PointerAction.Tap(), TestCall());
        Assert.Equal(120.0, MsSince(h, tappedAt));
        Assert.Equal(2, h.Fake.Calls.Count(call => call.Method == "tap"));
    }

    [Fact]
    public async Task Refuses_an_iOS_point_press_that_would_land_on_the_keyboard_and_sends_one_above_it()
    {
        var h = NewAuto(new HarnessOptions { SkipSettle = true, Transition = 0 });
        await OpenHandle(h);
        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                Keyboard = new KeyboardInfo.Visible(new Rect(0, 583, 390, 261)),
            }
        );
        foreach (
            var action in new PointerAction[]
            {
                new PointerAction.Tap(),
                new PointerAction.DoubleTap(),
                new PointerAction.LongPress(),
            }
        )
        {
            var error = await Assert.ThrowsAnyAsync<EngineException>(() => PerformAt(h, 40, 600, action, Operation()));
            Assert.Equal("NOT_ACTIONABLE", error.Code);
            Assert.Contains("under the soft keyboard", error.Message, StringComparison.Ordinal);
        }

        var sent = h.Fake.Sent();
        Assert.Single(sent);
        var entry = sent[0].AsArray();
        Assert.Equal("openApp", entry[0]!.GetValue<string>());
        Assert.NotNull(entry[1]);
        await PerformAt(h, 40, 575, new PointerAction.Tap(), TestCall());
        var tap = LastTap(h);
        Assert.Equal(new CorePoint(40, 575), tap.Point);
        Assert.Null(tap.Target);
    }

    [Fact]
    public async Task Reads_the_keyboard_and_the_screen_size_again_for_an_iOS_point_press_right_after_another_read()
    {
        var h = NewAuto(new HarnessOptions { SkipSettle = true, Transition = 0 });
        await OpenHandle(h);
        await Observed(h, "About");
        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                Viewport = new ViewportSize(844, 390),
                Keyboard = new KeyboardInfo.Visible(new Rect(0, 190, 844, 200)),
            }
        );
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            PerformAt(h, 40, 300, new PointerAction.Tap(), TestCall())
        );
        Assert.Equal("NOT_ACTIONABLE", error.Code);
        Assert.Contains("under the soft keyboard", error.Message, StringComparison.Ordinal);
        await Observed(h, "About");
        h.Fake.Respond("snapshot", () => ScreenHelpers.SettingsSnapshot);
        await PerformAt(h, 40, 500, new PointerAction.Tap(), TestCall());
        Assert.Equal(new CorePoint(40, 500), LastTap(h).Point);
    }

    [Fact]
    public async Task Refuses_an_iOS_point_press_when_the_cut_tree_cannot_place_the_keyboard()
    {
        var h = NewAuto(new HarnessOptions { SkipSettle = true, Transition = 0 });
        await OpenHandle(h);
        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                Truncated = true,
                Keyboard = new KeyboardInfo.Unknown(),
            }
        );
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            PerformAt(h, 40, 600, new PointerAction.Tap(), TestCall())
        );
        Assert.Equal("NOT_ACTIONABLE", error.Code);
        Assert.Contains("the keyboard cannot be placed", error.Message, StringComparison.Ordinal);
        h.Fake.Respond("snapshot", () => SettingsWith(
                new Node("Key")
                {
                    Depth = 1,
                    Label = "q",
                    OnKeyboard = true,
                    Rect = new Rect(4, 590, 39, 54),
                }
            ) with { Truncated = true, Keyboard = new KeyboardInfo.Unknown() });
        var under = await Assert.ThrowsAnyAsync<EngineException>(() =>
            PerformAt(h, 40, 600, new PointerAction.Tap(), TestCall())
        );
        Assert.Equal("NOT_ACTIONABLE", under.Code);
        Assert.Contains("under the soft keyboard; dismiss it first", under.Message, StringComparison.Ordinal);
        Assert.Empty(h.Fake.Of("tap"));
    }

    [Fact]
    public async Task Still_waits_out_the_transition_for_a_point_press_after_one_the_keyboard_refused()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 150);
        await Perform(h, await Observed(h, "About"), new LocatorAction.Tap(), Operation());
        var tappedAt = Now(h);
        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                Keyboard = new KeyboardInfo.Visible(new Rect(0, 583, 390, 261)),
            }
        );
        var refused = await Assert.ThrowsAnyAsync<EngineException>(() =>
            PerformAt(h, 40, 600, new PointerAction.Tap(), Operation())
        );
        Assert.Equal("NOT_ACTIONABLE", refused.Code);
        await PerformAt(h, 40, 500, new PointerAction.Tap(), TestCall());
        Assert.Equal(120.0, MsSince(h, tappedAt));
    }

    [Fact]
    public async Task Takes_no_screen_capture_for_an_iOS_point_action_the_device_cannot_do()
    {
        var h = NewAuto(new HarnessOptions { SkipSettle = true, Transition = 0 });
        await OpenHandle(h);
        var reads = h.Fake.Of("snapshot").Count;
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            PerformAt(h, 40, 600, new PointerAction.SecondaryTap(), Operation())
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", error.Code);
        Assert.Equal(reads, h.Fake.Of("snapshot").Count);
    }

    [Fact]
    public async Task Keeps_agent_origin_point_actions_immediate()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        var startedAt = Now(h);
        await PerformAt(h, 10, 20, new PointerAction.Tap(), Operation());
        Assert.Equal(startedAt, Now(h));
        var tap = LastTap(h);
        Assert.Equal(new CorePoint(10, 20), tap.Point);
        Assert.Null(tap.Target);
        Assert.Equal(["tap", "settle"], h.Fake.Methods().TakeLast(2).ToArray());
    }

    [Fact]
    public async Task Does_not_tap_at_a_point_whose_transition_wait_was_cancelled()
    {
        var h = NewAuto(new HarnessOptions { Transition = 300 });
        await OpenHandle(h);
        using var controller = new CancellationTokenSource();
        var pending = PerformAt(h, 10, 20, new PointerAction.Tap(), Harness.TestCall(controller.Token));
        _ = Delay(h, 20).ContinueWith(_ => controller.Cancel(), TaskScheduler.Default);
        var error = await Assert.ThrowsAnyAsync<EngineException>(() => pending);
        Assert.Equal("CANCELLED", error.Code);
        Assert.DoesNotContain("tap", h.Fake.Methods());
    }

    [Fact]
    public async Task Ends_a_point_tap_transition_at_its_action_budget_without_tapping()
    {
        var h = NewAuto(new HarnessOptions { Transition = 160 });
        await OpenHandle(h);
        var startedAt = Now(h);
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            PerformAt(h, 10, 20, new PointerAction.Tap(), TestCall(timeoutMs: 20))
        );
        Assert.Equal("OPERATION_TIMEOUT", error.Code);
        Assert.Equal(20.0, MsSince(h, startedAt));
        await Sleep(h, 200);
        Assert.DoesNotContain("tap", h.Fake.Methods());
    }

    [Fact]
    public async Task Shortens_only_repeat_swipes_counting_the_read_and_preserving_the_next_transition()
    {
        var h = NewAuto(new HarnessOptions { Transition = 1_500 });
        await OpenHandle(h);
        var screen = await RootOf(h);
        var start = Now(h);
        await Perform(h, screen, Swipe(), TestCall());
        Assert.Equal(1_500.0, MsSince(h, start));
        await Sleep(h, 200);
        await Perform(h, screen, Swipe(continuation: true), TestCall());
        Assert.Equal(2_000.0, MsSince(h, start));
        await Perform(h, screen, Swipe(), TestCall());
        Assert.Equal(3_500.0, MsSince(h, start));
    }

    [Fact]
    public async Task Never_extends_a_transition_shorter_than_the_repeat_interval_for_a_repeat_swipe()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        var screen = await RootOf(h);
        await Perform(h, screen, Swipe(), TestCall());
        var start = Now(h);
        await Perform(h, screen, Swipe(continuation: true), TestCall());
        Assert.Equal(120.0, MsSince(h, start));
    }

    [Fact]
    public async Task Does_not_dispatch_a_repeat_swipe_when_the_remaining_deadline_cannot_fit_the_interval()
    {
        var h = NewAuto(new HarnessOptions { Transition = 1_500 });
        await OpenHandle(h);
        var screen = await RootOf(h);
        await Perform(h, screen, Swipe(), TestCall());
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            Perform(h, screen, Swipe(continuation: true), TestCall(timeoutMs: 200))
        );
        Assert.Equal("OPERATION_TIMEOUT", error.Code);
        Assert.Single(h.Fake.Of("swipe"));
    }

    [Fact]
    public async Task Rejects_an_already_cancelled_screen_swipe_without_starting_its_transition_wait()
    {
        var h = NewAuto(new HarnessOptions { Transition = 300 });
        await OpenHandle(h);
        var screen = await RootOf(h);
        using var controller = new CancellationTokenSource();
        await controller.CancelAsync();
        var startedAt = Now(h);
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            Perform(h, screen, Swipe(), Harness.TestCall(controller.Token))
        );
        Assert.Equal("CANCELLED", error.Code);
        Assert.Equal(startedAt, Now(h));
        Assert.DoesNotContain("swipe", h.Fake.Methods());
    }

    [Fact]
    public async Task Ends_a_screen_swipe_transition_at_its_action_budget_without_sending_a_gesture()
    {
        var h = NewAuto(new HarnessOptions { Transition = 160 });
        await OpenHandle(h);
        var screen = await RootOf(h);
        var startedAt = Now(h);
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            Perform(h, screen, Swipe(), TestCall(timeoutMs: 20))
        );
        Assert.Equal("OPERATION_TIMEOUT", error.Code);
        Assert.Equal(20.0, MsSince(h, startedAt));
        await Sleep(h, 200);
        Assert.DoesNotContain("swipe", h.Fake.Methods());
    }

    /// <summary>
    /// Partial: upstream mocks <c>Date.now</c> to run 1 ms behind the fake timer clock; this port's manual
    /// <see cref="NextTimerClock"/> does not model that clock skew, so it checks the timeout without the
    /// one-millisecond-behind wall-clock assertion.
    /// </summary>
    [Theory]
    [InlineData(20.0)]
    [InlineData(20.5)]
    public async Task Partial_Does_not_send_a_capped_screen_swipe_when_its_timer_wakes_before_the_wall_clock_deadline(
        double timeoutMs
    )
    {
        var h = NewAuto(new HarnessOptions { Transition = 160 });
        await OpenHandle(h);
        var screen = await RootOf(h);
        var startedAt = Now(h);
        var call = new EngineCall(CancellationToken.None, TimeSpan.FromMilliseconds(timeoutMs), OperationOrigin.Test);
        var error = await Assert.ThrowsAnyAsync<EngineException>(() => Perform(h, screen, Swipe(), call));
        Assert.Equal("OPERATION_TIMEOUT", error.Code);
        Assert.False(error.Retryable);
        Assert.True(MsSince(h, startedAt) <= timeoutMs);
        Assert.DoesNotContain("swipe", h.Fake.Methods());
    }

    [Fact]
    public async Task Reports_cancellation_when_the_caller_aborts_a_capped_transition_wait()
    {
        var h = NewAuto(new HarnessOptions { Transition = 160 });
        await OpenHandle(h);
        var screen = await RootOf(h);
        using var controller = new CancellationTokenSource();
        var pending = Perform(h, screen, Swipe(), Harness.TestCall(controller.Token, timeoutMs: 20));
        _ = Delay(h, 10).ContinueWith(_ => controller.Cancel(), TaskScheduler.Default);
        var error = await Assert.ThrowsAnyAsync<EngineException>(() => pending);
        Assert.Equal("CANCELLED", error.Code);
        Assert.DoesNotContain("swipe", h.Fake.Methods());
    }

    [Fact]
    public async Task Ends_an_arriving_control_transition_at_its_action_budget_without_tapping()
    {
        var h = NewAuto(new HarnessOptions { Transition = 160 });
        await OpenHandle(h);
        var about = await Observed(h, "About");
        var startedAt = Now(h);
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            Perform(h, about, new LocatorAction.Tap(), TestCall(timeoutMs: 20))
        );
        Assert.Equal("OPERATION_TIMEOUT", error.Code);
        Assert.Equal(20.0, MsSince(h, startedAt));
        Assert.DoesNotContain("tap", h.Fake.Methods());
    }

    [Fact]
    public async Task Acts_at_once_when_the_screens_layout_did_not_change()
    {
        var h = NewAuto();
        await OpenHandle(h);
        await Observed(h, "About");
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        await Sleep(h, 100);
        var looks = h.Fake.Of("snapshot").Count;
        await TapsAtOnce(h, await Observed(h, "About"));
        Assert.Equal(looks + 1, h.Fake.Of("snapshot").Count);
    }

    [Fact]
    public async Task Holds_a_tap_on_an_unchanged_screen_until_100_ms_after_the_last_action_when_the_control_was_located_sooner()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 150);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        var tappedAt = Now(h);
        var about = await Observed(h, "About");
        var looks = h.Fake.Of("snapshot").Count;
        await Perform(h, about, new LocatorAction.Tap(), TestCall());
        Assert.Equal(100.0, MsSince(h, tappedAt));
        Assert.Equal(looks + 1, h.Fake.Of("snapshot").Count);
        Assert.Equal("About", LastTapLabel(h));
    }

    [Theory]
    [InlineData("ios", true, 0, 850.0)]
    [InlineData("ios", true, 500, 1250.0)]
    [InlineData("ios", true, 700, 1500.0)]
    [InlineData("ios", false, 0, 2000.0)]
    [InlineData("android", true, 0, 600.0)]
    [InlineData("android", true, 500, 900.0)]
    [InlineData("android", false, 0, 2000.0)]
    public async Task Taps_on_a_changed_platform_screen(
        string platform,
        bool settled,
        double changesAt,
        double expected
    )
    {
        var h = NewAuto(
            new HarnessOptions
            {
                Platform = platform == "android" ? Platform.Android : Platform.Ios,
                Transition = 2_000,
            }
        );
        await OpenHandle(h);
        h.Fake.Respond("settle", () => new SettleResult
            {
                Settled = settled,
                WaitedMs = 0,
                Frames = 0,
            });
        await Sleep(h, 2_100);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        var tappedAt = Now(h);
        await Sleep(h, 200);
        h.Fake.Respond("snapshot", () =>
            changesAt > 0 && MsSince(h, tappedAt) >= changesAt
                ? SettingsWith(SheetButton with { Identifier = "moved" })
                : SettingsWith(SheetButton)
        );
        await Observed(h, "About");
        await Sleep(h, 400);
        await Perform(h, await Observed(h, "About"), new LocatorAction.Tap(), TestCall());
        Assert.Equal(expected, MsSince(h, tappedAt));
    }

    private static (ScreenFixture Before, ScreenFixture During, ScreenFixture? After) StagedCase(string name) =>
        name switch
        {
            "100 ms after content changed on the same screen" => (
                Staged(["a"], "none"),
                Staged(["a"], "none", SheetButton),
                null
            ),
            "100 ms after a push let go of the screen before it" => (
                Staged(["a"], "none"),
                Staged(["a", "b"], "none", SheetButton),
                Staged(["b"], "none", SheetButton with { Label = "Next" })
            ),
            "100 ms after the container of a dismissed sheet is gone, not once its content is" => (
                Staged(["a"], "full"),
                Staged(["a"], "empty"),
                Staged(["a"], "none")
            ),
            "650 ms after a sheet came in" => (Staged(["a"], "none"), Staged(["a"], "full"), null),
            "650 ms after an action sheet came in that has no container of its own" => (
                Staged(["a"], "none"),
                Staged(["a"], "none", SheetButton with { Role = "Sheet" }),
                null
            ),
            "650 ms after any change, and once frames stop for 150 ms, when no view has an id" => (
                SettingsWith(PlainWindow),
                SettingsWith(PlainWindow, SheetButton),
                null
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "unknown staged case"),
        };

    [Theory]
    [InlineData("100 ms after content changed on the same screen", 300.0)]
    [InlineData("100 ms after a push let go of the screen before it", 600.0)]
    [InlineData("100 ms after the container of a dismissed sheet is gone, not once its content is", 600.0)]
    [InlineData("650 ms after a sheet came in", 950.0)]
    [InlineData("650 ms after an action sheet came in that has no container of its own", 950.0)]
    [InlineData("650 ms after any change, and once frames stop for 150 ms, when no view has an id", 1000.0)]
    public async Task Taps_on_an_iOS_simulator(string name, double expected)
    {
        var (before, during, after) = StagedCase(name);
        var h = NewAuto(new HarnessOptions { Transition = 2_000 });
        h.Fake.Respond("snapshot", () => before);
        h.Fake.RespondAsync("settle", async args =>
        {
            var quietMs = args.Arg<SettleParams>(0).QuietMs;
            await Delay(h, (int)quietMs);
            return new SettleResult
            {
                Settled = true,
                WaitedMs = quietMs,
                Frames = 0,
            };
        });
        await OpenHandle(h);
        await Sleep(h, 2_100);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        var tappedAt = Now(h);
        h.Fake.Respond("snapshot", () => after is not null && MsSince(h, tappedAt) >= 450 ? after : during);
        await Sleep(h, 200);
        await Perform(h, await Observed(h, "About"), new LocatorAction.Tap(), TestCall());
        Assert.Equal(expected, MsSince(h, tappedAt));
    }

    private static ScreenFixture AndroidStageCase(string name) =>
        name switch
        {
            "150 ms after content was added to the same screen" => AndroidStage(
                new Dictionary<int, Rect>
                {
                    [1] = ListRect,
                    [2] = SheetButtonRect,
                    [3] = SheetButtonRect,
                }
            ),
            "300 ms after another page took the place of the one before it" => AndroidStage(
                new Dictionary<int, Rect> { [7] = ListRect, [8] = ListRect with { Y = 60 } }
            ),
            "300 ms after a page came in over one that stays" => AndroidStage(
                new Dictionary<int, Rect>
                {
                    [1] = ListRect,
                    [2] = SheetButtonRect,
                    [9] = ListRect,
                }
            ),
            "300 ms after a page that waited off the screen moved in" => AndroidStage(
                new Dictionary<int, Rect> { [1] = ListRect with { X = -390 }, [2] = SheetButtonRect }
            ),
            "300 ms after a dialog came in as a window of its own" => AndroidStage(
                new Dictionary<int, Rect> { [1] = ListRect, [2] = SheetButtonRect },
                "app",
                SheetButton with
                {
                    WindowId = "dialog",
                }
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "unknown android stage case"),
        };

    [Theory]
    [InlineData("150 ms after content was added to the same screen", 350.0)]
    [InlineData("300 ms after another page took the place of the one before it", 650.0)]
    [InlineData("300 ms after a page came in over one that stays", 650.0)]
    [InlineData("300 ms after a page that waited off the screen moved in", 650.0)]
    [InlineData("300 ms after a dialog came in as a window of its own", 650.0)]
    public async Task Taps_on_an_Android_emulator(string name, double expected)
    {
        var after = AndroidStageCase(name);
        var h = NewAuto(new HarnessOptions { Platform = Platform.Android, Transition = 2_000 });
        h.Fake.Respond("snapshot", () =>
            AndroidStage(new Dictionary<int, Rect> { [1] = ListRect, [2] = SheetButtonRect })
        );
        h.Fake.RespondAsync("settle", async args =>
        {
            var quietMs = args.Arg<SettleParams>(0).QuietMs;
            await Delay(h, (int)quietMs);
            return new SettleResult
            {
                Settled = true,
                WaitedMs = quietMs,
                Frames = 0,
            };
        });
        await OpenHandle(h);
        await Sleep(h, 2_100);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        var tappedAt = Now(h);
        h.Fake.Respond("snapshot", () => after);
        await Sleep(h, 200);
        await Perform(h, await Observed(h, "About"), new LocatorAction.Tap(), TestCall());
        Assert.Equal(expected, MsSince(h, tappedAt));
    }

    [Fact]
    public async Task Finds_a_control_of_the_screen_a_push_leaves_only_until_the_push_ends_and_one_of_the_next_screen_at_once()
    {
        var h = NewAuto(new HarnessOptions { Transition = 2_000 });
        static Node Page(string identifier) =>
            new("Button")
            {
                Depth = 5,
                Label = identifier,
                Identifier = identifier,
                Rect = new Rect(0, 200, 390, 44),
            };
        static Node View(string windowId) =>
            new("Other")
            {
                Depth = 4,
                WindowId = windowId,
                Rect = Full,
            };
        h.Fake.Respond("snapshot", () => Staged([], "none", View("a"), Page("old")));
        await OpenHandle(h);
        await Sleep(h, 2_100);
        var old = Assert.Single(await Locate(h, TestId("old"), Operation()));
        await Perform(h, old, new LocatorAction.Tap(), TestCall());
        var tappedAt = Now(h);
        h.Fake.Respond("snapshot", () =>
            MsSince(h, tappedAt) < 500
                ? Staged([], "none", View("a"), Page("old"), View("b"), Page("new"))
                : Staged([], "none", View("b"), Page("new"))
        );
        await Sleep(h, 200);
        Assert.Single(await Locate(h, TestId("new"), Operation()));
        Assert.Equal(200.0, MsSince(h, tappedAt));
        Assert.Empty(await Locate(h, TestId("old"), Operation()));
        Assert.Equal(500.0, MsSince(h, tappedAt));
    }

    [Theory]
    [InlineData(
        "holds a tap in a dialog that came in after the transition until 650 ms after it was read",
        "Sheet",
        "settings",
        650.0
    )]
    [InlineData(
        "holds a tap in a dialog that came in after the transition in a window that was there before",
        "Sheet",
        "staged",
        650.0
    )]
    [InlineData("taps at once on other content that came in after the transition", "Other", "settings", 0.0)]
    public async Task Taps_a_dialog_container(string name, string container, string beforeKind, double expected)
    {
        var before = beforeKind == "settings" ? ScreenHelpers.SettingsSnapshot : Staged(["a"], "none");
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        h.Fake.Respond("snapshot", () => before);
        h.Fake.RespondAsync("settle", async args =>
        {
            var quietMs = args.Arg<SettleParams>(0).QuietMs;
            await Delay(h, (int)quietMs);
            return new SettleResult
            {
                Settled = true,
                WaitedMs = quietMs,
                Frames = 0,
            };
        });
        await OpenHandle(h);
        await Sleep(h, 150);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        await Sleep(h, 100);
        await Observed(h, "About");
        await Sleep(h, 100);
        var rect = new Rect(60, 520, 140, 48);
        h.Fake.Respond("snapshot", () => before with { Nodes =
                [
                    .. before.Nodes,
                    new Node(container)
                    {
                        Depth = 2,
                        Label = "Save Password?",
                        Rect = new Rect(40, 320, 320, 260),
                    },
                    new Node("button")
                    {
                        Depth = 3,
                        Label = "Not Now",
                        Rect = rect,
                    },
                ] });
        var readAt = Now(h);
        var notNow = await Observed(h, "Not Now");
        await Perform(h, notNow, new LocatorAction.Tap(), TestCall());
        Assert.Equal(expected, MsSince(h, readAt));
        Assert.Equal("Not Now", LastTapLabel(h));
        _ = name;
    }

    [Fact]
    public async Task Waits_out_the_transition_when_a_read_right_after_the_last_action_still_listed_the_screen_before_it()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 150);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        var tappedAt = Now(h);
        var about = await Observed(h, "About");
        h.Fake.Respond("snapshot", () => SettingsWith(SheetButton));
        await Perform(h, about, new LocatorAction.Tap(), TestCall());
        Assert.Equal(120.0, MsSince(h, tappedAt));
        Assert.Equal("About", LastTapLabel(h));
    }

    [Theory]
    [InlineData("role", true)]
    [InlineData("test id", false)]
    public async Task Waits_out_the_transition_when_a_control_in_an_unchanged_place_has_another(string name, bool role)
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 150);
        await Perform(h, await Observed(h, "About"), new LocatorAction.Tap(), TestCall());
        var tappedAt = Now(h);
        h.Fake.Respond("snapshot", () => ScreenHelpers.SettingsSnapshot with { Nodes =
                [
                    .. ScreenHelpers.SettingsNodes.Select(node =>
                        node.Label == "Back"
                            ? role
                                ? node with
                                {
                                    Role = "switch",
                                }
                                : node with
                                {
                                    Identifier = "CloseButton",
                                }
                            : node
                    ),
                ] });
        await Sleep(h, 100);
        await Perform(h, await Observed(h, "About"), new LocatorAction.Tap(), TestCall());
        Assert.Equal(120.0, MsSince(h, tappedAt));
        _ = name;
    }

    [Theory]
    [InlineData("fill")]
    [InlineData("swipe")]
    public async Task Decides_the_wait_on_the_read_a_fill_or_swipe_takes_for_itself_so_a_control_that_arrived_during_it_is_not_missed(
        string kind
    )
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 150);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        var tappedAt = Now(h);
        await Sleep(h, 100);
        var target = await Observed(h, kind == "fill" ? "Search" : "Scroller");
        h.Fake.Respond("snapshot", () => SettingsWith(SheetButton));
        await Perform(
            h,
            target,
            kind == "fill" ? new LocatorAction.Fill("wifi") : Swipe(ScrollDirection.Up),
            TestCall()
        );
        Assert.Equal(120.0, MsSince(h, tappedAt));
    }

    [Theory]
    [InlineData("back()")]
    [InlineData("alert('dismiss')")]
    public async Task Waits_out_the_transition_before_a_tap_after_back_or_alert_dismiss_when_the_only_read_since_the_tap_before_came_within_100_ms_of_it(
        string kind
    )
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 150);
        await Perform(h, await Observed(h, "About"), new LocatorAction.Tap(), TestCall());
        await Observed(h, "About");
        if (kind == "back()")
        {
            await Back(h, TestCall());
        }
        else
        {
            await Drive(h, ContextOn(h).AlertAsync(AlertAction.Dismiss));
        }

        var closedAt = Now(h);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        Assert.Equal(120.0, MsSince(h, closedAt));
    }

    [Fact]
    public async Task Reads_the_screen_again_before_acting_at_once_when_the_only_read_since_the_last_action_started_right_after_it_however_long_it_took()
    {
        var h = NewAuto(new HarnessOptions { Transition = 500 });
        await OpenHandle(h);
        await Sleep(h, 600);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        var tappedAt = Now(h);
        h.Fake.RespondAsync("snapshot", async () =>
        {
            await Delay(h, 300);
            return ScreenHelpers.SettingsSnapshot;
        });
        var about = await Observed(h, "About");
        await Perform(h, about, new LocatorAction.Tap(), TestCall());
        Assert.Equal(600.0, MsSince(h, tappedAt));
        Assert.Equal("About", LastTapLabel(h));
    }

    [Fact]
    public async Task Waits_out_the_transition_before_a_point_tap_when_the_only_read_since_the_last_action_started_before_it()
    {
        var h = NewAuto(new HarnessOptions { Transition = 500 });
        await OpenHandle(h);
        await Sleep(h, 600);
        var about = await Observed(h, "About");
        var reading = h.Handle.Observe!(null, Harness.Operation());
        Advance(h, 10);
        await Perform(h, about, new LocatorAction.Tap(), TestCall());
        var tappedAt = Now(h);
        await Drive(h, reading);
        h.Fake.Respond("snapshot", () => ScreenHelpers.SettingsSnapshot);
        await PerformAt(h, 10, 20, new PointerAction.Tap(), TestCall());
        Assert.Equal(500.0, MsSince(h, tappedAt));
    }

    [Fact]
    public async Task Waits_out_the_transition_when_the_reads_after_a_swipe_show_a_sheet_that_arrived_after_the_control_was_located()
    {
        var h = NewAuto(new HarnessOptions { Transition = 600 });
        await OpenHandle(h);
        await Sleep(h, 700);
        var root = await RootOf(h);
        await Perform(h, root, Swipe(), TestCall());
        var swipedAt = Now(h);
        await Sleep(h, 100);
        var about = await Observed(h, "About");
        h.Fake.Respond("snapshot", () => SettingsWith(SheetButton));
        await Perform(h, about, new LocatorAction.Tap(), TestCall());
        Assert.Equal(600.0, MsSince(h, swipedAt));
        Assert.Equal("About", LastTapLabel(h));
    }

    [Fact]
    public async Task Decides_a_drags_wait_on_the_read_its_target_was_located_on_where_a_sheet_arrived()
    {
        var h = NewAuto(new HarnessOptions { Transition = 600 });
        await OpenHandle(h);
        await Sleep(h, 700);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        var tappedAt = Now(h);
        await Sleep(h, 100);
        var source = Assert.Single(await Locate(h, TestId("ABOUT"), Operation()));
        h.Fake.Respond("snapshot", () => SettingsWith(SheetButton));
        var destination = Assert.Single(await Locate(h, TestId("BackButton"), Operation()));
        await Perform(h, source, new LocatorAction.DragTo(destination.Ref), TestCall());
        Assert.Equal(600.0, MsSince(h, tappedAt));
    }

    [Fact]
    public async Task Sends_no_scroll_and_asks_for_the_locator_again_when_the_screen_changed_between_the_transition_check_and_the_scrolls_first_read()
    {
        var h = NewAuto(new HarnessOptions { Transition = 600 });
        await OpenHandle(h);
        await Sleep(h, 700);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        await Sleep(h, 100);
        var scroller = await Observed(h, "Scroller");
        h.Fake.Respond("snapshot", () => SettingsWith(SheetButton));
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            Perform(h, scroller, new LocatorAction.ScrollTo(ScrollEdge.Bottom), TestCall())
        );
        Assert.Equal("NODE_STALE", error.Code);
        Assert.True(error.Retryable);
        Assert.DoesNotContain("swipe", h.Fake.Methods());
    }

    [Theory]
    [InlineData("left nodes out")]
    [InlineData("shows the keyboard")]
    public async Task Sends_no_scroll_and_asks_for_the_locator_again_when_the_scrolls_first_read_changes_the_same_layout(
        string name
    )
    {
        var h = NewAuto(new HarnessOptions { Transition = 600 });
        await OpenHandle(h);
        await Sleep(h, 700);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        await Sleep(h, 100);
        var scroller = await Observed(h, "Scroller");
        h.Fake.Respond("snapshot", () =>
            name == "left nodes out"
                ? ScreenHelpers.SettingsSnapshot with
                {
                    Truncated = true,
                }
                : ScreenHelpers.SettingsSnapshot with
                {
                    Keyboard = new KeyboardInfo.Visible(new Rect(0, 583, 390, 261)),
                }
        );
        h.Fake.Respond("swipe", () => throw new Exception("scrolled"));
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            Perform(h, scroller, new LocatorAction.ScrollTo(ScrollEdge.Bottom), TestCall())
        );
        Assert.Equal("NODE_STALE", error.Code);
        Assert.True(error.Retryable);
        Assert.DoesNotContain("swipe", h.Fake.Methods());
    }

    [Fact]
    public async Task Waits_out_the_transition_when_the_read_after_the_last_action_left_nodes_out()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 150);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        var tappedAt = Now(h);
        await Sleep(h, 100);
        h.Fake.Respond("snapshot", () => ScreenHelpers.SettingsSnapshot with { Truncated = true });
        await Perform(h, await Observed(h, "About"), new LocatorAction.Tap(), TestCall());
        Assert.Equal(120.0, MsSince(h, tappedAt));
    }

    [Fact]
    public async Task Acts_at_once_after_alert_dismiss_when_a_read_while_the_alert_was_up_shows_the_screen_it_leaves()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 150);
        await Perform(h, await Observed(h, "About"), new LocatorAction.Tap(), TestCall());
        await Sleep(h, 100);
        await Observed(h, "About");
        await Drive(h, ContextOn(h).AlertAsync(AlertAction.Dismiss));
        await Sleep(h, 100);
        await TapsAtOnce(h, await Observed(h, "About"));
    }

    [Fact]
    public async Task Acts_on_a_control_that_came_with_the_last_action_where_a_fresh_snapshot_lists_it_once_the_budget_has_passed()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        ScreenFixture Submit(double y) =>
            SettingsWith(
                new Node("android.widget.Button")
                {
                    Depth = 1,
                    Label = "Submit",
                    Identifier = "submit",
                    Rect = new Rect(0, y, 390, 44),
                }
            );
        h.Fake.Respond("snapshot", () => Submit(2000));
        var inFlight = await Observed(h, "Submit");
        h.Fake.Respond("snapshot", () => Submit(600));
        await Perform(h, inFlight, new LocatorAction.Tap(), TestCall());
        var tap = LastTap(h);
        Assert.Equal(new CorePoint(195, 622), tap.Point);
        Assert.Equal("Submit", tap.Target!.Label);

        h.Fake.Respond("snapshot", () => ScreenHelpers.SettingsSnapshot);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        h.Fake.Respond("snapshot", () => Submit(600));
        var landed = await Observed(h, "Submit");
        h.Fake.Respond("snapshot", () => ScreenHelpers.SettingsSnapshot);
        var presses = h.Fake.Of("tap").Count;
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            Perform(h, landed, new LocatorAction.Tap(), TestCall())
        );
        Assert.Equal("NODE_STALE", error.Code);
        Assert.True(error.Retryable);
        Assert.Equal(presses, h.Fake.Of("tap").Count);
    }

    [Fact]
    public async Task Does_not_tap_when_a_native_button_becomes_a_tab_during_relocation()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        h.Fake.Respond("snapshot", () => SettingsWith(new Node("button") { Depth = 1, Label = "Chat" }));
        var chat = await Observed(h, "Chat");
        h.Fake.Respond("snapshot", () =>
            SettingsWith(
                new Node("tab-bar") { Depth = 1 },
                new Node("button") { Depth = 2, Label = "Chat" },
                new Node("button") { Depth = 2, Label = "Orders" }
            )
        );
        var presses = h.Fake.Of("tap").Count;
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            Perform(h, chat, new LocatorAction.Tap(), TestCall())
        );
        Assert.Equal("NODE_STALE", error.Code);
        Assert.True(error.Retryable);
        Assert.Equal(presses, h.Fake.Of("tap").Count);
        await Perform(h, await Observed(h, "Chat"), new LocatorAction.Tap(), TestCall());
        Assert.Equal("Chat", LastTapLabel(h));
    }

    [Theory]
    [InlineData("tap", "measured")]
    [InlineData("fill", "measured")]
    [InlineData("type", "measured")]
    [InlineData("focused character", "measured")]
    [InlineData("tap", "tree")]
    public async Task Reobserves_after_action_when_keyboard_state_changes_before_the_control_moves(
        string action,
        string signal
    )
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 150);
        var visible =
            signal == "measured"
                ? ScreenHelpers.SettingsSnapshot with
                {
                    Keyboard = new KeyboardInfo.Visible(new Rect(0, 580, 390, 264)),
                }
                : KeyboardScreenNodes(580, 264);
        var search = await Observed(h, "Search");
        if (action == "type")
        {
            await KeyboardType(h, "blue", false, TestCall());
        }
        else if (action == "focused character")
        {
            await KeyboardPress(h, "a", TestCall());
        }
        else if (action == "fill")
        {
            await Perform(h, search, new LocatorAction.Fill("blue"), TestCall());
        }
        else
        {
            await Perform(h, search, new LocatorAction.Tap(), TestCall());
        }

        h.Fake.Respond("snapshot", () => visible);
        var stale = await Observed(h, "About");
        h.Fake.Respond("snapshot", () =>
            visible with
            {
                Nodes =
                [
                    .. visible.Nodes.Select(node =>
                        node.Identifier == "ABOUT" || node.Label == "About"
                            ? node with
                            {
                                Rect = new Rect(0, 200, 390, 44),
                            }
                            : node
                    ),
                ],
            }
        );
        await Perform(h, stale, new LocatorAction.Tap(), TestCall());
        var tap = LastTap(h);
        Assert.Equal(new CorePoint(195, 222), tap.Point);
        Assert.Equal("About", tap.Target!.Label);
    }

    [Fact]
    public async Task Reobserves_after_a_keyboard_dismiss_hides_the_keyboard_before_the_control_moves()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 150);
        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                Keyboard = new KeyboardInfo.Visible(new Rect(0, 580, 390, 264)),
            }
        );
        await Observed(h, "Search");
        await DismissKeyboard(h, TestCall());
        h.Fake.Respond("snapshot", () => ScreenHelpers.SettingsSnapshot with { Keyboard = new KeyboardInfo.Absent() });
        var stale = await Observed(h, "About");
        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                Keyboard = new KeyboardInfo.Absent(),
                Nodes =
                [
                    .. ScreenHelpers.SettingsNodes.Select(node =>
                        node.Identifier == "ABOUT" || node.Label == "About"
                            ? node with
                            {
                                Rect = new Rect(0, 200, 390, 44),
                            }
                            : node
                    ),
                ],
            }
        );
        await Perform(h, stale, new LocatorAction.Tap(), TestCall());
        var tap = LastTap(h);
        Assert.Equal(new CorePoint(195, 222), tap.Point);
        Assert.Equal("About", tap.Target!.Label);
    }

    [Theory]
    [InlineData("type")]
    [InlineData("fill")]
    public async Task Keeps_unchanged_controls_immediate_after_type_or_fill_when_keyboard_state_is_unchanged(
        string action
    )
    {
        foreach (var visible in new[] { false, true })
        {
            var h = NewAuto(new HarnessOptions { Transition = 120 });
            await OpenHandle(h);
            await Sleep(h, 150);
            h.Fake.Respond("snapshot", () =>
                ScreenHelpers.SettingsSnapshot with
                {
                    Keyboard = visible
                        ? new KeyboardInfo.Visible(new Rect(0, 580, 390, 264))
                        : new KeyboardInfo.Absent(),
                }
            );
            var search = await Observed(h, "Search");
            if (action == "type")
            {
                await KeyboardType(h, "blue", false, TestCall());
            }
            else
            {
                await Perform(h, search, new LocatorAction.Fill("blue"), TestCall());
            }

            await Sleep(h, 100);
            await TapsAtOnce(h, await Observed(h, "About"));
        }
    }

    [Fact]
    public async Task Acts_on_the_alike_control_nearest_where_it_was_when_the_list_around_it_changed()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 150);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        await Sleep(h, 100);
        h.Fake.Respond("snapshot", () => SettingsWith(RemoveButton(200), RemoveButton(300)));
        var rowB = (await Locate(h, TestId("delete"), Operation()))[1];
        h.Fake.Respond("snapshot", () => SettingsWith(RemoveButton(310), RemoveButton(410)));
        await Perform(h, rowB, new LocatorAction.Tap(), TestCall());
        var tap = LastTap(h);
        Assert.Equal(new CorePoint(195, 332), tap.Point);
        Assert.Equal("Delete", tap.Target!.Label);
    }

    [Fact]
    public async Task Swipes_an_Android_scroll_view_when_only_an_unrelated_control_moved_while_the_screen_settled_after_a_launch()
    {
        var h = NewAuto(new HarnessOptions { Platform = Platform.Android, Transition = 0 });
        var captures = 0;
        h.Fake.RespondAsync("snapshot", async () =>
        {
            await Delay(h, 55);
            captures += 1;
            if (captures < 4)
            {
                return AndroidWrappedScroller;
            }

            return AndroidWrappedScroller with
            {
                Nodes =
                [
                    .. AndroidWrappedScroller.Nodes.Select(node =>
                        node.Identifier == "size-small" && node.Rect is { } rect
                            ? node with
                            {
                                Rect = rect with { Y = rect.Y + 12 },
                            }
                            : node
                    ),
                ],
            };
        });
        await OpenHandle(h);
        var root = await RootOf(h);
        var scroller = EngineHelpers.Walk(root).First(IsScroller);
        await Perform(h, scroller, Swipe(ScrollDirection.Up, durationMs: 50), TestCall(timeoutMs: 430));
        Assert.Contains("swipe", h.Fake.Methods());
    }

    [Fact]
    public async Task Taps_an_iOS_text_listed_inside_an_alike_StaticText_at_the_same_bounds()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        h.Fake.Respond("snapshot", () => IosNestedText);
        await OpenHandle(h);
        var hint = await Observed(h, Hint);
        await Perform(h, hint, new LocatorAction.Tap(), TestCall());
        Assert.Equal(new string?[] { hint.Name }, TapLabels(h));
    }

    [Theory]
    [InlineData("an iOS text inside an alike StaticText", "ios", "test")]
    [InlineData("an iOS text inside an alike StaticText", "ios", "agent")]
    [InlineData("an Android scroll view inside unnamed wrappers", "android", "test")]
    [InlineData("an Android scroll view inside unnamed wrappers", "android", "agent")]
    public async Task Swipes_a_target_at_the_same_bounds_for_origin(string name, string platform, string origin)
    {
        var android = platform == "android";
        var h = NewAuto(new HarnessOptions { Platform = android ? Platform.Android : Platform.Ios, Transition = 0 });
        h.Fake.Respond("snapshot", () => android ? AndroidWrappedScroller : IosNestedText);
        await OpenHandle(h);
        var root = await RootOf(h);
        var target = EngineHelpers.Walk(root).First(node => android ? IsScroller(node) : node.Name == Hint);
        await Perform(h, target, Swipe(ScrollDirection.Up), origin == "agent" ? Operation() : TestCall());
        Assert.Contains("swipe", h.Fake.Methods());
        _ = name;
    }

    [Fact]
    public async Task Fills_goes_back_and_taps_at_a_point_without_settling_the_agent_keeps_the_settle_path()
    {
        var h = NewAuto();
        await OpenHandle(h);
        await Sleep(h, 500);
        var search = await Observed(h, "Search");
        await Perform(h, search, new LocatorAction.Fill("blue"), TestCall());
        var fill = Args<FillParams>(h, "fill");
        Assert.Equal("Search", fill.Target!.Label);
        Assert.Equal("blue", fill.Text);
        await Back(h, TestCall());
        Assert.Equal("back", h.Fake.Methods().Last());
        await PerformAt(h, 10, 20, new PointerAction.Tap(), TestCall());
        var tap = LastTap(h);
        Assert.Equal(new CorePoint(10, 20), tap.Point);
        Assert.Null(tap.Target);
        await PerformAt(h, 10, 20, new PointerAction.DoubleTap(), TestCall());
        var multi = Args<MultiTapParams>(h, "multiTap");
        Assert.Equal(new CorePoint(10, 20), multi.Point);
        Assert.Equal(2u, multi.Count);
        Assert.Null(multi.Target);
        await PerformAt(h, 10, 20, new PointerAction.LongPress(TimeSpan.FromMilliseconds(700)), TestCall());
        var longPress = Args<LongPressParams>(h, "longPress");
        Assert.Equal(new CorePoint(10, 20), longPress.Point);
        Assert.Equal(700u, longPress.DurationMs);
        await PerformAt(h, 10, 20, new PointerAction.LongPress(), TestCall());
        Assert.Equal(1000u, Args<LongPressParams>(h, "longPress").DurationMs);
        await PerformAt(h, 10, 20, new PointerAction.SwipeTo(new EnginePoint(10, 300)), TestCall());
        var swipe = Args<SwipeParams>(h, "swipe");
        Assert.Equal(new CorePoint(10, 20), swipe.From);
        Assert.Equal(new CorePoint(10, 300), swipe.To);
        Assert.Equal(300u, swipe.DurationMs);
        await PerformAt(
            h,
            10,
            20,
            new PointerAction.SwipeTo(new EnginePoint(10, 300), TimeSpan.FromMilliseconds(400)),
            TestCall()
        );
        Assert.Equal(400u, Args<SwipeParams>(h, "swipe").DurationMs);
        Assert.Equal(["tap", "doubleTap", "longPress", "swipeTo"], h.Handle.PointerActions!.Kinds.ToArray());
        Assert.DoesNotContain("settle", h.Fake.Methods());

        var about = await Observed(h, "About");
        await Perform(h, about, new LocatorAction.Tap(), Operation());
        Assert.Equal(["tap", "settle"], h.Fake.Methods().TakeLast(2).ToArray());
        var presses = h.Fake.Calls.Where(call => call.Method == "tap").ToList();
        Assert.NotEmpty(presses);
        Assert.All(presses, call => Assert.True(call.Signal.CanBeCanceled));
    }

    [Fact]
    public async Task Re_reads_a_control_until_it_rests_before_a_test_acts_on_it_after_a_gesture_that_skipped_the_stabilization_wait()
    {
        var h = NewAuto(new HarnessOptions { SkipSettle = true, Transition = 0 });
        await OpenHandle(h);
        await Sleep(h, 0);
        var root = await RootOf(h);
        var about = await Observed(h, "About");
        var reads = 0;
        h.Fake.Respond("snapshot", () =>
        {
            reads += 1;
            var y = reads == 1 ? 150.0 : 180.0;
            return ScreenHelpers.SettingsSnapshot with
            {
                Nodes =
                [
                    .. ScreenHelpers.SettingsNodes.Select(node =>
                        node.Role == "Cell" && node.Label == "About"
                            ? node with
                            {
                                Rect = node.Rect!.Value with { Y = y },
                            }
                            : node
                    ),
                ],
            };
        });
        await Perform(h, root, Swipe(), TestCall());
        await Perform(h, about, new LocatorAction.Tap(), TestCall());
        Assert.Equal(3, reads);
        Assert.Equal(["snapshot", "tap"], h.Fake.Methods().TakeLast(2).ToArray());
        reads = 10;
        await Perform(h, about, new LocatorAction.Tap(), TestCall());
        Assert.Equal(10, reads);
    }

    [Fact]
    public async Task Re_reads_a_control_until_it_rests_after_a_split_swipe_that_failed_once_its_first_drag_went_out()
    {
        var h = NewAuto(new HarnessOptions { SkipSettle = true, Transition = 0 });
        await OpenHandle(h);
        await Sleep(h, 0);
        var root = await RootOf(h);
        var about = await Observed(h, "About");
        h.Fake.RespondAsync("swipe", async () =>
        {
            await Delay(h, 700);
            return null;
        });
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            Perform(h, root, Swipe(distance: 1), TestCall(timeoutMs: 1000))
        );
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", error.Code);
        var reads = 0;
        h.Fake.Respond("snapshot", () =>
        {
            reads += 1;
            var y = reads == 1 ? 150.0 : 180.0;
            return ScreenHelpers.SettingsSnapshot with
            {
                Nodes =
                [
                    .. ScreenHelpers.SettingsNodes.Select(node =>
                        node.Role == "Cell" && node.Label == "About"
                            ? node with
                            {
                                Rect = node.Rect!.Value with { Y = y },
                            }
                            : node
                    ),
                ],
            };
        });
        await Perform(h, about, new LocatorAction.Tap(), TestCall());
        Assert.Equal(3, reads);
        Assert.Equal(["snapshot", "tap"], h.Fake.Methods().TakeLast(2).ToArray());
    }

    [Fact]
    public async Task Keeps_the_input_checks_on_every_re_read_so_a_field_that_turned_disabled_after_a_gesture_is_never_filled()
    {
        var h = NewAuto(new HarnessOptions { SkipSettle = true, Transition = 0 });
        await OpenHandle(h);
        await Sleep(h, 0);
        var root = await RootOf(h);
        var search = await Observed(h, "Search");
        var reads = 0;
        h.Fake.Respond("snapshot", () =>
        {
            reads += 1;
            return ScreenHelpers.SettingsSnapshot with
            {
                Nodes =
                [
                    .. ScreenHelpers.SettingsNodes.Select(node =>
                        node.Label == "Search"
                            ? node with
                            {
                                Enabled = reads == 1 ? node.Enabled : false,
                                Rect = node.Rect!.Value with { Y = 220 + (reads * 10) },
                            }
                            : node
                    ),
                ],
            };
        });
        await Perform(h, root, Swipe(), TestCall());
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            Perform(h, search, new LocatorAction.Fill("blue"), TestCall())
        );
        Assert.Equal("NODE_STALE", error.Code);
        Assert.True(error.Retryable);
        Assert.DoesNotContain("fill", h.Fake.Methods());
    }

    [Fact]
    public async Task Stops_re_reading_a_moving_control_once_the_action_budget_cannot_fit_another_poll_and_sends_nothing()
    {
        var h = NewAuto(new HarnessOptions { SkipSettle = true, Transition = 0 });
        await OpenHandle(h);
        await Sleep(h, 0);
        var root = await RootOf(h);
        var about = await Observed(h, "About");
        var reads = 0;
        h.Fake.Respond("snapshot", () =>
        {
            reads += 1;
            return ScreenHelpers.SettingsSnapshot with
            {
                Nodes =
                [
                    .. ScreenHelpers.SettingsNodes.Select(node =>
                        node.Role == "Cell" && node.Label == "About"
                            ? node with
                            {
                                Rect = node.Rect!.Value with { Y = 120 + (reads * 10) },
                            }
                            : node
                    ),
                ],
            };
        });
        await Perform(h, root, Swipe(), TestCall());
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            Perform(h, about, new LocatorAction.Tap(), TestCall(timeoutMs: 150))
        );
        Assert.Equal("OPERATION_TIMEOUT", error.Code);
        Assert.DoesNotContain("tap", h.Fake.Methods());
    }

    [Fact]
    public async Task Re_reads_a_control_before_a_node_swipe_too_so_the_swipe_starts_from_where_the_control_rests()
    {
        var h = NewAuto(new HarnessOptions { SkipSettle = true, Transition = 0 });
        await OpenHandle(h);
        await Sleep(h, 0);
        var root = await RootOf(h);
        var scroller = await Observed(h, "Scroller");
        var reads = 0;
        h.Fake.Respond("snapshot", () =>
        {
            reads += 1;
            return ScreenHelpers.SettingsSnapshot with
            {
                Nodes =
                [
                    .. ScreenHelpers.SettingsNodes.Select(node =>
                        node.Label == "Scroller" ? node with { Rect = node.Rect!.Value with { Y = 350 } } : node
                    ),
                ],
            };
        });
        await Perform(h, root, Swipe(), TestCall());
        await Perform(h, scroller, Swipe(), TestCall());
        Assert.Equal(2, reads);
        var swipe = Args<SwipeParams>(h, "swipe");
        Assert.Equal(new CorePoint(195, 650), swipe.From);
        Assert.Equal(new CorePoint(195, 450), swipe.To);
        Assert.Equal(400u, swipe.DurationMs);
    }

    [Fact]
    public async Task Refuses_a_point_swipe_that_ends_outside_the_screen_the_last_read_showed_and_sends_nothing()
    {
        var h = NewAuto(new HarnessOptions { SkipSettle = true, Transition = 0 });
        await OpenHandle(h);
        await RootOf(h);
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            PerformAt(h, 201, 261, new PointerAction.SwipeTo(new EnginePoint(201, 5000)), TestCall())
        );
        Assert.Equal("NOT_ACTIONABLE", error.Code);
        Assert.False(error.Retryable);
        Assert.Equal(
            "swipeTo at point failed: point (201, 5000) is outside the 390x844 screen. Nothing was sent.",
            error.Message
        );
        Assert.DoesNotContain("swipe", h.Fake.Methods());
    }

    [Fact]
    public async Task Swipes_a_node_inside_the_part_of_its_box_above_the_soft_keyboard()
    {
        var h = NewAuto(new HarnessOptions { SkipSettle = true, Transition = 0 });
        await OpenHandle(h);
        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                Viewport = new ViewportSize(390, 844),
                Keyboard = new KeyboardInfo.Visible(new Rect(0, 583, 390, 261)),
            }
        );
        var scroller = await Observed(h, "Scroller");
        await Perform(h, scroller, Swipe(), TestCall());
        var swipe = Args<SwipeParams>(h, "swipe");
        Assert.Equal(new CorePoint(195, 517.25), swipe.From);
        Assert.Equal(new CorePoint(195, 385.75), swipe.To);
        Assert.Equal(400u, swipe.DurationMs);
    }

    [Fact]
    public async Task Refuses_a_node_swipe_under_a_keyboard_that_covers_the_whole_node_and_sends_nothing()
    {
        var h = NewAuto(new HarnessOptions { SkipSettle = true, Transition = 0 });
        await OpenHandle(h);
        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                Viewport = new ViewportSize(390, 844),
                Keyboard = new KeyboardInfo.Visible(new Rect(0, 300, 390, 544)),
            }
        );
        var scroller = await Observed(h, "Scroller");
        var error = await Assert.ThrowsAnyAsync<EngineException>(() => Perform(h, scroller, Swipe(), TestCall()));
        Assert.Equal("NOT_ACTIONABLE", error.Code);
        Assert.Contains("the soft keyboard covers node", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(h.Fake.Calls, call => call.Method == "swipe");
    }

    [Fact]
    public async Task Does_not_re_read_a_control_after_a_gesture_when_the_agent_made_it()
    {
        var h = NewAuto(new HarnessOptions { SkipSettle = true, Transition = 0 });
        await OpenHandle(h);
        await Sleep(h, 0);
        var root = await RootOf(h);
        var about = await Observed(h, "About");
        var before = h.Fake.Of("snapshot").Count;
        await Perform(h, root, Swipe(), Operation());
        await Perform(h, about, new LocatorAction.Tap(), Operation());
        Assert.Equal(before, h.Fake.Of("snapshot").Count);
    }

    [Theory]
    [InlineData("ios")]
    [InlineData("android")]
    public async Task Treats_every_control_as_arriving_after_a_launch_on_platform_even_one_the_previous_screen_also_had_until_nothing_moves(
        string platform
    )
    {
        var h = NewAuto(
            new HarnessOptions
            {
                Platform = platform == "android" ? Platform.Android : Platform.Ios,
                Transition = 2_000,
            }
        );
        h.Fake.RespondAsync("settle", async args =>
        {
            var quietMs = args.Arg<SettleParams>(0).QuietMs;
            await Delay(h, (int)quietMs);
            return new SettleResult
            {
                Settled = true,
                WaitedMs = quietMs,
                Frames = 0,
            };
        });
        await OpenHandle(h);
        await Sleep(h, 2_100);
        await Observed(h, "About");
        await OpenApp(h, new MobileAppOpenOptions { Restart = true }, TestCall());
        var startedAt = Now(h);
        await Perform(h, await Observed(h, "About"), new LocatorAction.Tap(), TestCall());
        Assert.Equal(100.0, MsSince(h, startedAt));
    }

    [Fact]
    public async Task Waits_before_tapping_a_control_that_stayed_in_place_when_the_last_action_added_controls_to_the_screen()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 150);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        var tappedAt = Now(h);
        h.Fake.Respond("snapshot", () => SettingsWith(SheetButton));
        await Perform(h, await Observed(h, "About"), new LocatorAction.Tap(), TestCall());
        Assert.Equal(120.0, MsSince(h, tappedAt));
        Assert.Equal("About", LastTapLabel(h));
    }

    [Fact]
    public async Task Waits_before_tapping_a_control_that_stayed_in_place_after_an_alerts_controls_went_away()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        h.Fake.Respond("snapshot", () => SettingsWith(
                new Node("alert")
                {
                    Depth = 1,
                    Label = "Saved",
                    Rect = new Rect(40, 300, 310, 160),
                },
                new Node("button")
                {
                    Depth = 2,
                    Label = "OK",
                    Rect = new Rect(40, 410, 310, 50),
                }
            ));
        await Sleep(h, 150);
        await Perform(h, await Observed(h, "OK"), new LocatorAction.Tap(), TestCall());
        var dismissedAt = Now(h);
        h.Fake.Respond("snapshot", () => ScreenHelpers.SettingsSnapshot);
        await Perform(h, await Observed(h, "About"), new LocatorAction.Tap(), TestCall());
        Assert.Equal(120.0, MsSince(h, dismissedAt));
        Assert.Equal("About", LastTapLabel(h));
    }

    [Fact]
    public async Task Waits_before_tapping_a_control_that_stayed_in_place_on_Android_when_the_old_screen_stays_in_the_tree_under_a_pushed_one()
    {
        var h = NewAuto(new HarnessOptions { Platform = Platform.Android, Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 150);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        await Sleep(h, 150);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        var pushedAt = Now(h);
        h.Fake.Respond("snapshot", () => SettingsWith(
                new Node("android.widget.FrameLayout") { Depth = 1, Rect = Full },
                new Node("android.widget.Button")
                {
                    Depth = 2,
                    Label = "Submit",
                    Rect = SheetButtonRect,
                }
            ));
        await Perform(h, await Observed(h, "About"), new LocatorAction.Tap(), TestCall());
        Assert.Equal(120.0, MsSince(h, pushedAt));
        Assert.Equal("About", LastTapLabel(h));
    }

    private static Node ChangedRow(Node row, string change) =>
        change switch
        {
            "swapped a text row for one with another test id" => row with { Identifier = "row-b" },
            "moved a text row with a test id" => row with { Rect = new Rect(0, 650, 80, 44) },
            "changed only the text and width of a text row with a test id" => row with
            {
                Label = "Count 10",
                Rect = new Rect(0, 600, 96, 44),
            },
            _ => throw new ArgumentOutOfRangeException(nameof(change), change, "unknown change"),
        };

    [Theory]
    [InlineData("waits before a tap", "swapped a text row for one with another test id")]
    [InlineData("waits before a tap", "moved a text row with a test id")]
    [InlineData("acts at once", "changed only the text and width of a text row with a test id")]
    public async Task Waits_or_acts_at_once_on_a_control_that_stayed_in_place_on_Android_when_the_last_action_changed_a_text_row(
        string outcome,
        string change
    )
    {
        var h = NewAuto(new HarnessOptions { Platform = Platform.Android, Transition = 120 });
        var row = new Node("android.widget.TextView")
        {
            Depth = 1,
            Label = "Count 1",
            Identifier = "row-a",
            Rect = new Rect(0, 600, 80, 44),
        };
        h.Fake.Respond("snapshot", () => SettingsWith(row));
        await OpenHandle(h);
        for (var press = 0; press < 2; press += 1)
        {
            await Sleep(h, 150);
            await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        }

        var changedAt = Now(h);
        h.Fake.Respond("snapshot", () => SettingsWith(ChangedRow(row, change)));
        await Sleep(h, 100);
        var about = await Observed(h, "About");
        if (outcome == "acts at once")
        {
            await TapsAtOnce(h, about);
            return;
        }

        await Perform(h, about, new LocatorAction.Tap(), TestCall());
        Assert.Equal(120.0, MsSince(h, changedAt));
        Assert.Equal("About", LastTapLabel(h));
    }

    [Theory]
    [InlineData("covered,hittable", 1, "covered,hittable")]
    [InlineData("banner,hittable,covered", 0, "hittable,covered")]
    [InlineData("banner,covered,hittable", 1, "covered,hittable")]
    [InlineData("covered,hittable,covered", 1, "hittable,covered")]
    public async Task Taps_of_identical_controls_at_the_same_place(string beforeSpec, int picked, string afterSpec)
    {
        var h = NewAuto(new HarnessOptions { Transition = 500 });
        ScreenFixture Shown(string kinds) =>
            SettingsWith([
                .. kinds
                    .Split(',')
                    .Select(kind =>
                        kind == "banner"
                            ? new Node("text")
                            {
                                Depth = 1,
                                Label = "Saved",
                                Rect = new Rect(0, 650, 390, 20),
                            }
                            : new Node("button")
                            {
                                Depth = 1,
                                Hittable = kind == "hittable",
                                Label = "Continue",
                                Identifier = "go",
                                Rect = new Rect(0, 700, 390, 44),
                            }
                    ),
            ]);
        h.Fake.Respond("snapshot", () => Shown(beforeSpec));
        await OpenHandle(h);
        await Sleep(h, 600);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        var root = (await Observe(h)).Root;
        var target = EngineHelpers.Walk(root).Where(node => node.Name == "Continue").ElementAt(picked);
        h.Fake.Respond("snapshot", () => Shown(afterSpec));
        await Perform(h, target, new LocatorAction.Tap(), TestCall());
        Assert.Equal(new string?[] { "Back", "Continue" }, TapLabels(h));
    }

    [Fact]
    public async Task Acts_at_once_when_only_text_changed_with_the_last_action()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 150);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                Nodes =
                [
                    .. ScreenHelpers.SettingsNodes.Select(node =>
                        node.Role == "StaticText" && node.Label == "General"
                            ? node with
                            {
                                Label = "General 10",
                                Rect = new Rect(0, 47, 120, 44),
                            }
                            : node
                    ),
                ],
            }
        );
        await Sleep(h, 100);
        await TapsAtOnce(h, await Observed(h, "About"));
    }

    [Fact]
    public async Task Sends_nothing_when_the_actions_timeout_cannot_fit_the_wait_for_a_changed_screen()
    {
        var h = NewAuto(new HarnessOptions { Transition = 160 });
        await OpenHandle(h);
        await Sleep(h, 200);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        h.Fake.Respond("snapshot", () => SettingsWith(SheetButton));
        var about = await Observed(h, "About");
        var presses = h.Fake.Of("tap").Count;
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            Perform(h, about, new LocatorAction.Tap(), TestCall(timeoutMs: 20))
        );
        Assert.Equal("OPERATION_TIMEOUT", error.Code);
        Assert.Equal(presses, h.Fake.Of("tap").Count);
    }

    [Fact]
    public async Task Taps_the_first_control_after_an_Android_launch_once_two_reads_agree_on_the_screen()
    {
        var h = NewAuto(new HarnessOptions { Platform = Platform.Android, Transition = 0 });
        var ys = new Queue<double>([500, 400, 300, 200, 120]);
        h.Fake.Respond("snapshot", () =>
        {
            var y = ys.Count > 1 ? ys.Dequeue() : ys.First();
            return AboutAt(y);
        });
        await OpenHandle(h);
        var startedAt = Now(h);
        await Perform(h, await Observed(h, "About"), new LocatorAction.Tap(), TestCall());
        var tap = LastTap(h);
        Assert.Equal(142.0, tap.Point.Y);
        Assert.Equal("About", tap.Target!.Label);
        Assert.Equal(200.0, MsSince(h, startedAt));
        var reads = h.Fake.Of("snapshot").Count;
        await TapsAtOnce(h, await Observed(h, "About"));
        Assert.Equal(reads + 1, h.Fake.Of("snapshot").Count);
    }

    [Fact]
    public async Task Taps_the_first_control_after_an_Android_launch_on_its_latest_finished_read_when_the_screen_does_not_rest_within_2_seconds_of_the_checks_start()
    {
        var h = NewAuto(new HarnessOptions { Platform = Platform.Android, Transition = 0 });
        var y = 120.0;
        h.Fake.RespondAsync("snapshot", async () =>
        {
            await Delay(h, 300);
            y += 1;
            return AboutAt(y);
        });
        await OpenHandle(h);
        var about = await Observed(h, "About");
        var startedAt = Now(h);
        await Perform(h, about, new LocatorAction.Tap(), TestCall());
        Assert.Equal(2_100.0, MsSince(h, startedAt));
        var tap = LastTap(h);
        Assert.Equal(y + 22, tap.Point.Y);
        Assert.Equal("About", tap.Target!.Label);
    }

    [Fact]
    public async Task Sends_nothing_when_the_actions_timeout_ends_before_the_2_seconds_an_Android_screen_gets_to_rest_after_a_launch()
    {
        var h = NewAuto(new HarnessOptions { Platform = Platform.Android, Transition = 0 });
        var y = 120.0;
        h.Fake.RespondAsync("snapshot", async () =>
        {
            await Delay(h, 300);
            y += 1;
            return AboutAt(y);
        });
        await OpenHandle(h);
        var about = await Observed(h, "About");
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            Perform(h, about, new LocatorAction.Tap(), TestCall(timeoutMs: 1_800))
        );
        Assert.Equal("OPERATION_TIMEOUT", error.Code);
        Assert.DoesNotContain("tap", h.Fake.Methods());
    }

    [Fact]
    public async Task Fails_the_first_tap_after_an_Android_launch_at_once_with_nothing_sent_when_its_timeout_cannot_fit_the_check_that_the_screen_rests()
    {
        var h = NewAuto(new HarnessOptions { Platform = Platform.Android, Transition = 0 });
        h.Fake.RespondAsync("snapshot", async () =>
        {
            await Delay(h, 300);
            return ScreenHelpers.SettingsSnapshot;
        });
        await OpenHandle(h);
        var about = await Observed(h, "About");
        var startedAt = Now(h);
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            Perform(h, about, new LocatorAction.Tap(), TestCall(timeoutMs: 350))
        );
        Assert.Equal("OPERATION_TIMEOUT", error.Code);
        Assert.Equal(0.0, MsSince(h, startedAt));
        Assert.DoesNotContain("tap", h.Fake.Methods());
    }

    [Fact]
    public async Task Sends_nothing_when_the_actions_timeout_runs_out_before_an_Android_screen_rests_after_a_launch()
    {
        var h = NewAuto(new HarnessOptions { Platform = Platform.Android, Transition = 0 });
        var y = 120.0;
        h.Fake.Respond("snapshot", () =>
        {
            y += 1;
            return AboutAt(y);
        });
        await OpenHandle(h);
        var about = await Observed(h, "About");
        var error = await Assert.ThrowsAnyAsync<EngineException>(() =>
            Perform(h, about, new LocatorAction.Tap(), TestCall(timeoutMs: 500))
        );
        Assert.Equal("OPERATION_TIMEOUT", error.Code);
        Assert.DoesNotContain("tap", h.Fake.Methods());
    }

    [Fact]
    public async Task Still_waits_for_the_Android_screen_to_rest_when_the_first_tap_after_a_launch_is_tried_again()
    {
        var h = NewAuto(new HarnessOptions { Platform = Platform.Android, Transition = 0 });
        var captures = 0;
        h.Fake.Respond("snapshot", () =>
        {
            captures += 1;
            return captures == 3
                ? ScreenHelpers.SettingsSnapshot with
                {
                    Nodes =
                    [
                        .. ScreenHelpers.SettingsNodes.Where(node => node.Role != "Cell" || node.Label != "About"),
                    ],
                }
                : ScreenHelpers.SettingsSnapshot;
        });
        await OpenHandle(h);
        var staleAbout = await Observed(h, "About");
        var first = await Assert.ThrowsAnyAsync<EngineException>(() =>
            Perform(h, staleAbout, new LocatorAction.Tap(), TestCall())
        );
        Assert.Equal("NODE_STALE", first.Code);
        Assert.True(first.Retryable);
        var about = await Observed(h, "About");
        var startedAt = Now(h);
        var reads = captures;
        await Perform(h, about, new LocatorAction.Tap(), TestCall());
        Assert.Equal(50.0, MsSince(h, startedAt));
        Assert.Equal(reads + 1, captures);
        Assert.Equal("About", LastTapLabel(h));
    }

    [Fact]
    public async Task Taps_a_text_row_after_an_Android_launch_only_once_the_row_itself_stops_moving()
    {
        var h = NewAuto(new HarnessOptions { Platform = Platform.Android, Transition = 0 });
        var ys = new Queue<double>([500, 400, 300, 200, 120]);
        h.Fake.Respond("snapshot", () =>
        {
            var y = ys.Count > 1 ? ys.Dequeue() : ys.First();
            return ScreenHelpers.SettingsSnapshot with
            {
                Nodes =
                [
                    new Node("android.widget.FrameLayout") { Depth = 0, Rect = Full },
                    new Node("android.widget.TextView")
                    {
                        Depth = 1,
                        Label = "Inbox",
                        Rect = new Rect(0, y, 390, 44),
                    },
                ],
            };
        });
        await OpenHandle(h);
        await Perform(h, await Observed(h, "Inbox"), new LocatorAction.Tap(), TestCall());
        var tap = LastTap(h);
        Assert.Equal(142.0, tap.Point.Y);
        Assert.Equal("Inbox", tap.Target!.Label);
    }

    [Fact]
    public async Task Taps_at_once_after_a_waited_tap_once_the_screen_came_to_rest()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 150);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        ScreenFixture Sheet(double y) =>
            SettingsWith(
                new Node("android.widget.Button")
                {
                    Depth = 1,
                    Label = "Submit",
                    Rect = new Rect(0, y, 390, 44),
                }
            );
        h.Fake.Respond("snapshot", () => Sheet(2000));
        var about = await Observed(h, "About");
        h.Fake.Respond("snapshot", () => Sheet(600));
        await Perform(h, about, new LocatorAction.Tap(), TestCall());
        await Sleep(h, 100);
        await TapsAtOnce(h, await Observed(h, "About"));
    }

    [Fact]
    public async Task Waits_before_a_tap_after_an_alert_closed_when_nothing_read_the_screen_in_between()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 150);
        await Perform(h, await Observed(h, "About"), new LocatorAction.Tap(), TestCall());
        await Sleep(h, 150);
        await Drive(h, ContextOn(h).AlertAsync(AlertAction.Dismiss));
        var dismissedAt = Now(h);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        Assert.Equal(120.0, MsSince(h, dismissedAt));
    }

    [Fact]
    public async Task Acts_at_once_with_the_keyboard_up_when_only_its_keys_changed()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        ScreenFixture Keyboard(double keyWidth) =>
            SettingsWith(
                new Node("keyboard")
                {
                    Depth = 1,
                    OnKeyboard = true,
                    Rect = new Rect(0, 583, 390, 261),
                },
                new Node("key")
                {
                    Depth = 2,
                    Label = "1",
                    OnKeyboard = true,
                    Rect = new Rect(0, 640, keyWidth, 44),
                },
                new Node("other")
                {
                    Depth = 1,
                    Identifier = "SystemInputAssistantView",
                    OnKeyboard = true,
                    Rect = new Rect(0, 540, 390, keyWidth == 39 ? 44 : 0),
                }
            );
        h.Fake.Respond("snapshot", () => Keyboard(39));
        await Sleep(h, 150);
        await Perform(h, await Observed(h, "Search"), new LocatorAction.Tap(), TestCall());
        h.Fake.Respond("snapshot", () => Keyboard(130));
        await Sleep(h, 100);
        await TapsAtOnce(h, await Observed(h, "About"));
    }

    [Fact]
    public async Task Runs_no_launch_check_on_iOS_so_with_no_transition_budget_the_first_tap_after_a_launch_reads_nothing()
    {
        var h = NewAuto(new HarnessOptions { Transition = 0 });
        await OpenHandle(h);
        var about = await Observed(h, "About");
        var reads = h.Fake.Of("snapshot").Count;
        await TapsAtOnce(h, about);
        Assert.Equal(reads, h.Fake.Of("snapshot").Count);
    }

    [Fact]
    public async Task Holds_the_first_tap_after_an_Android_launch_past_the_transition_budget_until_the_screen_reads_as_resting()
    {
        var h = NewAuto(new HarnessOptions { Platform = Platform.Android, Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 100);
        var about = await Observed(h, "About");
        var startedAt = Now(h);
        await Perform(h, about, new LocatorAction.Tap(), TestCall());
        Assert.Equal(70.0, MsSince(h, startedAt));
    }

    [Fact]
    public async Task Reads_the_screen_100_ms_after_a_tap_before_tapping_the_same_control_again_when_nothing_read_it_in_between()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 150);
        var about = await Observed(h, "About");
        await Perform(h, about, new LocatorAction.Tap(), TestCall());
        var tappedAt = Now(h);
        await Perform(h, about, new LocatorAction.Tap(), TestCall());
        Assert.Equal(100.0, MsSince(h, tappedAt));
        Assert.Equal(2, h.Fake.Calls.Count(call => call.Method == "tap"));
    }

    [Fact]
    public async Task Acts_at_once_on_a_control_located_before_the_newest_read_when_the_screens_layout_did_not_change()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 150);
        await Perform(h, await Observed(h, "Back"), new LocatorAction.Tap(), TestCall());
        await Sleep(h, 100);
        var about = Assert.Single(await Locate(h, TestId("ABOUT"), Operation()));
        await Locate(h, TestId("BackButton"), Operation());
        await TapsAtOnce(h, about);
    }

    [Fact]
    public async Task Skips_the_Android_launch_check_when_the_first_action_after_a_launch_is_a_fill_and_for_the_tap_after_it()
    {
        var h = NewAuto(new HarnessOptions { Platform = Platform.Android, Transition = 0 });
        await OpenHandle(h);
        int Reads() => h.Fake.Of("snapshot").Count;
        var search = await Observed(h, "Search");
        var beforeFill = Reads();
        await Perform(h, search, new LocatorAction.Fill("wifi"), TestCall());
        Assert.Equal(beforeFill + 1, Reads());
        await TapsAtOnce(h, await Observed(h, "About"));
    }

    [Fact]
    public async Task Does_not_count_a_toggle_already_in_the_wanted_state_as_an_action()
    {
        var h = NewAuto(new HarnessOptions { Transition = 120 });
        await OpenHandle(h);
        await Sleep(h, 150);
        await Perform(h, await Observed(h, "Airplane Mode"), new LocatorAction.Uncheck(), TestCall());
        Assert.Empty(h.Fake.Of("tap"));
        h.Fake.Respond("snapshot", () => SettingsWith(
                new Node("button")
                {
                    Depth = 1,
                    Label = "Save",
                    Rect = new Rect(0, 600, 390, 44),
                }
            ));
        await TapsAtOnce(h, await Observed(h, "Save"));
    }

    // END_MARKER
}
