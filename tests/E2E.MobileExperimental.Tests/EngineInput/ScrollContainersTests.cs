// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Tests.EnginePerform;
using E2E.MobileExperimental.Tests.Helpers;
using static E2E.MobileExperimental.Tests.EnginePerform.EnginePerformHelpers;
using Point = E2E.MobileExperimental.Core.Point;
using Rect = E2E.MobileExperimental.Core.Rect;

namespace E2E.MobileExperimental.Tests.EngineInput;

/// <summary>
/// Upstream's nested <c>describe('scroll containers')</c> of
/// <c>packages/mobile-experimental/tests/unit/engine-input.test.ts</c>.
/// </summary>
public sealed class ScrollContainersTests : HarnessTestBase
{
    private static readonly IReadOnlyList<Node> ListNodes =
    [
        new("application")
        {
            Depth = 0,
            Label = "Settings",
            Rect = new Rect(0, 0, 390, 844),
        },
        new("ScrollView") { Depth = 1, Rect = new Rect(0, 100, 390, 600) },
        new("button")
        {
            Depth = 2,
            Label = "Row 5",
            Rect = new Rect(0, 380, 390, 40),
        },
        new("button")
        {
            Depth = 2,
            Label = "Row 9",
            Rect = new Rect(0, 650, 390, 40),
        },
        new("button")
        {
            Depth = 2,
            Label = "Row 12",
            Rect = new Rect(0, 680, 390, 20),
        },
        new("button")
        {
            Depth = 2,
            Label = "Row 1",
            Rect = new Rect(0, 100, 390, 40),
        },
        new("button")
        {
            Depth = 2,
            Label = "Row 13",
            Rect = new Rect(0, 680, 390, 40),
        },
        new("button")
        {
            Depth = 2,
            Label = "Card",
            Rect = new Rect(0, 650, 390, 400),
        },
        new("button")
        {
            Depth = 1,
            Label = "Continue",
            Rect = new Rect(0, 760, 390, 60),
        },
    ];

    private static readonly ScreenFixture ListSnapshot = ScreenHelpers.SettingsSnapshot with { Nodes = ListNodes };

    private static readonly SwipeParams ListDown = Pan(195, 550, 195, 250, 400);

    private static ScreenFixture HiddenPast(bool above, bool below) =>
        ScreenHelpers.SettingsSnapshot with
        {
            Nodes =
            [
                .. ListNodes.Select(node =>
                    node.Role == "ScrollView" ? node with { HiddenAbove = above, HiddenBelow = below } : node
                ),
            ],
        };

    private async Task<Harness> ListHarness(ScreenFixture? snapshot = null, int transition = 0)
    {
        var clock = new FakeClock();
        var h = NewHarness(
            new HarnessOptions
            {
                SkipSettle = true,
                Transition = transition,
                Time = clock,
            }
        );
        var snap = snapshot ?? ListSnapshot;
        h.Fake.Respond("snapshot", () => snap);
        await h.OpenHandleAsync();
        return h;
    }

    private static FakeClock Clock(Harness h) => (FakeClock)h.Clock;

    private static SwipeParams[] Pans(Harness h) =>
        [.. h.Fake.Of("swipe").Select(args => Assert.IsType<SwipeParams>(args[0]))];

    private static SwipeParams LastSwipe(Harness h) => Assert.IsType<SwipeParams>(h.Fake.LastArgs("swipe")![0]);

    private static void AssertPans(Harness h, params SwipeParams[] expected) => Assert.Equal(expected, Pans(h));

    private static SwipeParams Pan(double fromX, double fromY, double toX, double toY, uint durationMs) =>
        new()
        {
            From = new Point(fromX, fromY),
            To = new Point(toX, toY),
            DurationMs = durationMs,
        };

    private static LocatorAction.Swipe Swipe(
        ScrollDirection direction = ScrollDirection.Down,
        double distance = 0.5,
        double durationMs = 400
    ) => new(direction, distance, TimeSpan.FromMilliseconds(durationMs));

    private static IReadOnlyList<Node> RowAt(
        IReadOnlyList<Node> source,
        string label,
        double y,
        double? height = null
    ) =>
        [
            .. source.Select(node =>
                node.Label == label && node.Rect is { } rect
                    ? node with
                    {
                        Rect = rect with { Y = y, Height = height ?? rect.Height },
                    }
                    : node
            ),
        ];

    private static ScreenFixture WithKeyboard(IReadOnlyList<Node> nodes, KeyboardInfo keyboard) =>
        ScreenHelpers.SettingsSnapshot with
        {
            Nodes = nodes,
            Keyboard = keyboard,
        };

    private static ScreenFixture Covered(IEnumerable<Node> nodes, params string?[] labels) =>
        ScreenHelpers.SettingsSnapshot with
        {
            Nodes =
            [
                .. nodes.Select(node =>
                    labels.Contains(node.Label, StringComparer.Ordinal) ? node with { Hittable = false } : node
                ),
            ],
        };

    private static ScreenFixture CardAt(double x, string role = "ScrollView")
    {
        var row = new Rect(0, 200, 390, 120);
        return Settings([
            new("application")
            {
                Depth = 0,
                Label = "Shop",
                Rect = new Rect(0, 0, 390, 844),
            },
            new(role)
            {
                Depth = 1,
                Rect = row,
                HiddenBelow = true,
            },
            new("button")
            {
                Depth = 2,
                Label = "Card",
                Rect = row with { X = x, Width = 120 },
            },
        ]);
    }

    private static ScreenFixture MovedList() =>
        ScreenHelpers.SettingsSnapshot with
        {
            Nodes =
            [
                .. ListNodes.Select(node =>
                    node.Role == "ScrollView" ? node with { Rect = new Rect(0, 400, 390, 400) } : node
                ),
            ],
        };

    [Fact]
    public async Task Swipes_a_node_across_its_box_whether_it_is_inside_a_scroll_container_or_not()
    {
        var h = await ListHarness();
        var swipe = Swipe();
        await Clock(h).DriveAsync(Perform(h, await EngineHelpers.Observed(h, "Row 5"), swipe));
        await Clock(h).DriveAsync(Perform(h, await EngineHelpers.Observed(h, "Continue"), swipe));
        AssertPans(h, Pan(195, 410, 195, 390, 400), Pan(195, 805, 195, 775, 400));
    }

    [Fact]
    public async Task Reads_the_screen_again_for_its_containers_when_an_action_came_after_the_last_read()
    {
        var h = await ListHarness();
        var root = await EngineHelpers.ScreenRootOf(h);
        await Clock(h).DriveAsync(Perform(h, await EngineHelpers.Observed(h, "Continue"), new LocatorAction.Tap()));
        h.Fake.Respond("snapshot", () => MovedList());
        await Clock(h).DriveAsync(Perform(h, root, Swipe()));
        AssertPans(h, Pan(195, 700, 195, 500, 400));
    }

    [Fact]
    public async Task Reads_the_screen_again_for_its_containers_when_the_last_read_is_more_than_half_a_second_old()
    {
        var h = await ListHarness();
        var moved = MovedList();
        var root = await EngineHelpers.ScreenRootOf(h);
        h.Fake.Respond("snapshot", () => moved);
        Clock(h).Advance(500);
        await Clock(h).DriveAsync(Perform(h, root, Swipe()));
        AssertPans(h, ListDown);

        h.Fake.Respond("snapshot", () => ListSnapshot);
        await EngineHelpers.ScreenRootOf(h);
        h.Fake.Respond("snapshot", () => moved);
        Clock(h).Advance(501);
        await Clock(h).DriveAsync(Perform(h, root, Swipe()));
        AssertPans(h, ListDown, Pan(195, 700, 195, 500, 400));
    }

    [Fact]
    public async Task Swipes_the_visible_scroll_container_under_the_centre_past_a_hidden_one_and_one_with_no_height()
    {
        var h = await ListHarness(
            Settings([
                .. ListNodes,
                new("ScrollView")
                {
                    Depth = 2,
                    Invisible = true,
                    Rect = new Rect(0, 300, 390, 200),
                },
                new("ScrollView") { Depth = 2, Rect = new Rect(0, 422, 390, 0) },
            ])
        );
        await Clock(h).DriveAsync(Perform(h, await EngineHelpers.ScreenRootOf(h), Swipe()));
        AssertPans(h, ListDown);
    }

    [Fact]
    public async Task Measures_the_screen_after_reading_it_again_so_a_rotated_screen_is_swiped_across_its_new_size()
    {
        var clock = new FakeClock();
        var h = NewHarness(
            new HarnessOptions
            {
                SkipSettle = true,
                Transition = 0,
                Time = clock,
            }
        );
        await h.OpenHandleAsync();
        var root = await EngineHelpers.ScreenRootOf(h);
        await clock.DriveAsync(Perform(h, await EngineHelpers.Observed(h, "About"), new LocatorAction.Tap()));
        h.Fake.Respond("snapshot", () =>
            ScreenHelpers.SettingsSnapshot with
            {
                Viewport = new ViewportSize(844, 390),
                Nodes =
                [
                    new("application")
                    {
                        Depth = 0,
                        Label = "Settings",
                        Rect = new Rect(0, 0, 844, 390),
                    },
                ],
            }
        );
        await clock.DriveAsync(Perform(h, root, Swipe()));
        Assert.Equal(Pan(422, 292.5, 422, 97.5, 400), LastSwipe(h));
    }

    [Fact]
    public async Task Sends_no_drag_of_a_split_swipe_when_its_budget_does_not_have_room_for_every_drag()
    {
        var h = await ListHarness();
        var root = await EngineHelpers.ScreenRootOf(h);
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            Clock(h).DriveAsync(Perform(h, root, Swipe(distance: 1), Operation(timeoutMs: 600)))
        );
        Assert.Equal("OPERATION_TIMEOUT", failure.Code);
        Assert.Equal("OPERATION_TIMEOUT", Assert.IsType<EngineException>(failure.InnerException).Code);
        Assert.Empty(Pans(h));
    }

    [Fact]
    public async Task Reports_a_split_swipe_whose_later_drag_no_longer_fits_its_budget_as_possibly_committed_and_reads_the_screen_again_after_it()
    {
        var h = await ListHarness();
        var root = await EngineHelpers.ScreenRootOf(h);
        h.Fake.RespondAsync("swipe", async _ =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(700), Clock(h), CancellationToken.None);
            return null;
        });
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            Clock(h).DriveAsync(Perform(h, root, Swipe(distance: 1), Operation(timeoutMs: 1_000)))
        );
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", failure.Code);
        Assert.Equal("OPERATION_TIMEOUT", Assert.IsType<EngineException>(failure.InnerException).Code);
        Assert.Single(Pans(h));

        h.Fake.Respond("swipe", () => null);
        h.Fake.Respond("snapshot", () => MovedList());
        await Clock(h).DriveAsync(Perform(h, root, Swipe()));
        Assert.Equal(Pan(195, 700, 195, 500, 400), LastSwipe(h));
    }

    [Fact]
    public async Task Does_not_drag_a_node_inside_its_scroll_container_or_a_node_outside_any_container()
    {
        var h = await ListHarness();
        foreach (var name in new[] { "Row 9", "Row 5", "Row 1", "Row 12", "Continue" })
        {
            await Clock(h)
                .DriveAsync(Perform(h, await EngineHelpers.Observed(h, name), new LocatorAction.ScrollIntoView()));
        }
        Assert.Empty(Pans(h));
    }

    [Fact]
    public async Task Drags_a_row_that_something_in_front_of_its_scroll_container_covers_to_the_middle_unless_the_container_is_covered_too()
    {
        var h = await ListHarness(Covered(ListNodes, "Row 9"));
        await Clock(h)
            .DriveAsync(Perform(h, await EngineHelpers.Observed(h, "Row 9"), new LocatorAction.ScrollIntoView()));
        AssertPans(h, Pan(195, 550, 195, 280, 800));

        var behindSheet = await ListHarness(Covered(ListNodes, "Row 9", null));
        await Clock(behindSheet)
            .DriveAsync(
                Perform(
                    behindSheet,
                    await EngineHelpers.Observed(behindSheet, "Row 9"),
                    new LocatorAction.ScrollIntoView()
                )
            );
        Assert.Empty(Pans(behindSheet));
    }

    [Fact]
    public async Task Drags_a_node_that_reaches_past_its_scroll_container_edge_to_the_middle()
    {
        var h = await ListHarness();
        await Clock(h)
            .DriveAsync(Perform(h, await EngineHelpers.Observed(h, "Row 13"), new LocatorAction.ScrollIntoView()));
        AssertPans(h, Pan(195, 550, 195, 250, 800));
    }

    [Theory]
    [InlineData("above", 100, 0, 300)]
    [InlineData("below", 1_200, 0, -300)]
    public async Task Scrolls_until_a_row_clipped_to_nothing_on_the_side_its_container_shows_and_fails_when_it_never_does(
        string side,
        double outY,
        double outHeight,
        double dy
    )
    {
        Assert.NotEmpty(side);
        var clippedNodes = RowAt(ListNodes, "Row 5", outY, outHeight)
            .Select(node => node.Role == "ScrollView" ? node with { HiddenAbove = true, HiddenBelow = true } : node)
            .ToArray();
        var h = await ListHarness(Settings(clippedNodes));
        var row = await EngineHelpers.Observed(h, "Row 5");
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            Clock(h).DriveAsync(Perform(h, row, new LocatorAction.ScrollIntoView()))
        );
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Contains("still out of view", failure.Message, StringComparison.Ordinal);

        var already = Pans(h).Length;
        h.Fake.Respond("snapshot", () =>
        {
            var passes = Pans(h).Length - already;
            IReadOnlyList<Node> shown =
                passes < 3
                    ?
                    [
                        .. clippedNodes.Select(node =>
                            node.Label == "Row 9" && node.Rect is { } rect
                                ? node with
                                {
                                    Rect = rect with { Y = 300 + (10 * passes) },
                                }
                                : node
                        ),
                    ]
                    : RowAt(ListNodes, "Row 5", 390);
            return Settings(shown);
        });
        await Clock(h)
            .DriveAsync(Perform(h, await EngineHelpers.Observed(h, "Row 5"), new LocatorAction.ScrollIntoView()));
        var drags = Pans(h).Skip(already).ToArray();
        Assert.True(drags.Length >= 3);
        Assert.All(drags, drag => Assert.Equal(Math.Sign(dy), Math.Sign(drag.To.Y - drag.From.Y)));
    }

    [Fact]
    public async Task Drags_every_part_of_a_move_longer_than_one_drag()
    {
        var h = await ListHarness();
        await Clock(h)
            .DriveAsync(Perform(h, await EngineHelpers.Observed(h, "Card"), new LocatorAction.ScrollIntoView()));
        AssertPans(h, Pan(195, 550, 195, 325, 800), Pan(195, 550, 195, 325, 800));
    }

    [Fact]
    public async Task Drags_a_row_flush_with_an_edge_that_has_content_hidden_past_it_since_a_row_is_clipped_to_the_screen()
    {
        var h = await ListHarness(HiddenPast(false, true));
        foreach (var name in new[] { "Row 12", "Row 1" })
        {
            await Clock(h)
                .DriveAsync(Perform(h, await EngineHelpers.Observed(h, name), new LocatorAction.ScrollIntoView()));
        }
        AssertPans(h, Pan(195, 550, 195, 260, 800));
    }

    [Fact]
    public async Task Does_not_drag_a_node_inside_its_scroll_container_far_from_the_middle_even_with_content_hidden_past_that_edge()
    {
        var h = await ListHarness(HiddenPast(true, true));
        foreach (var name in new[] { "Row 9", "Row 5" })
        {
            await Clock(h)
                .DriveAsync(Perform(h, await EngineHelpers.Observed(h, name), new LocatorAction.ScrollIntoView()));
        }
        Assert.Empty(Pans(h));
    }

    [Fact]
    public async Task Drags_a_card_whose_middle_is_past_the_side_of_its_scroll_container_to_the_middle_and_stops_when_that_hardly_moves_it()
    {
        var h = await ListHarness(CardAt(340));
        h.Fake.Respond("snapshot", () => CardAt(Pans(h).Length == 0 ? 340 : 140));
        await Clock(h)
            .DriveAsync(Perform(h, await EngineHelpers.Observed(h, "Card"), new LocatorAction.ScrollIntoView()));
        var drag = Pan(292.5, 260, 87.5, 260, 800);
        AssertPans(h, drag);

        var last = await ListHarness(CardAt(340));
        last.Fake.Respond("snapshot", () => CardAt(340 - Pans(last).Length));
        await Clock(last)
            .DriveAsync(Perform(last, await EngineHelpers.Observed(last, "Card"), new LocatorAction.ScrollIntoView()));
        AssertPans(last, drag);

        var covered = CardAt(340);
        var behindSheet = await ListHarness(
            covered with
            {
                Nodes = [.. covered.Nodes.Select(node => node.Depth == 0 ? node : node with { Hittable = false })],
            }
        );
        await Clock(behindSheet)
            .DriveAsync(
                Perform(
                    behindSheet,
                    await EngineHelpers.Observed(behindSheet, "Card"),
                    new LocatorAction.ScrollIntoView()
                )
            );
        Assert.Empty(Pans(behindSheet));

        foreach (
            var role in new[] { "Table", "android.widget.ScrollView", "androidx.recyclerview.widget.RecyclerView" }
        )
        {
            var vertical = await ListHarness(CardAt(340, role));
            await Clock(vertical)
                .DriveAsync(
                    Perform(
                        vertical,
                        await EngineHelpers.Observed(vertical, "Card"),
                        new LocatorAction.ScrollIntoView()
                    )
                );
            Assert.Empty(Pans(vertical));
        }
    }

    [Fact]
    public async Task Swipes_the_vertical_scroll_container_under_the_screen_centre_on_a_vertical_screen_swipe_past_a_horizontal_one()
    {
        var h = await ListHarness(
            Settings([.. ListNodes, new("HorizontalScrollView") { Depth = 2, Rect = new Rect(0, 360, 390, 120) }])
        );
        var root = await EngineHelpers.ScreenRootOf(h);
        await Clock(h).DriveAsync(Perform(h, root, Swipe(ScrollDirection.Down)));
        await Clock(h).DriveAsync(Perform(h, root, Swipe(ScrollDirection.Left)));
        AssertPans(h, ListDown, Pan(97.5, 420, 292.5, 420, 400));
    }

    [Fact]
    public async Task Sends_no_further_drag_of_a_split_swipe_once_it_is_cancelled()
    {
        var h = await ListHarness();
        var root = await EngineHelpers.ScreenRootOf(h);
        using var controller = new CancellationTokenSource();
        h.Fake.RespondAsync("swipe", async _ =>
        {
            await controller.CancelAsync();
            await Task.Delay(TimeSpan.FromMilliseconds(10), Clock(h), CancellationToken.None);
            return null;
        });
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            Clock(h).DriveAsync(Perform(h, root, Swipe(distance: 1), Harness.Operation(controller.Token)))
        );
        Assert.Equal("CANCELLED", failure.Code);
        Clock(h).Advance(50);
        Assert.Single(Pans(h));
    }

    [Fact]
    public async Task Drags_a_node_behind_the_soft_keyboard_into_the_part_of_its_scroll_container_above_the_keyboard()
    {
        var keyboard = new KeyboardInfo.Visible(new Rect(0, 500, 390, 344));
        var h = await ListHarness(WithKeyboard(ListNodes, keyboard));
        var row = await EngineHelpers.Observed(h, "Row 9");
        h.Fake.Respond("snapshot", () =>
            WithKeyboard(RowAt(ListNodes, "Row 9", 650 - (185 * Pans(h).Length)), keyboard)
        );
        await Clock(h).DriveAsync(Perform(h, row, new LocatorAction.ScrollIntoView()));
        AssertPans(h, Pan(195, 400, 195, 215, 800), Pan(195, 400, 195, 215, 800));
    }

    [Fact]
    public async Task Scrolls_above_the_keys_of_an_Android_keyboard_whose_window_is_as_tall_as_the_screen()
    {
        var frame = new Rect(0, 500, 390, 344);
        var keyboard = new KeyboardInfo.Visible(frame);
        IReadOnlyList<Node> nodes =
        [
            new("android.widget.FrameLayout") { Depth = 0, Rect = new Rect(0, 0, 390, 844) },
            new("android.widget.ScrollView")
            {
                Depth = 1,
                Scrollable = true,
                Rect = new Rect(0, 0, 390, 500),
            },
            new("android.widget.FrameLayout")
            {
                Depth = 0,
                OnKeyboard = true,
                Rect = new Rect(0, 0, 390, 844),
            },
            new("android.inputmethodservice.SoftInputWindow")
            {
                Depth = 1,
                OnKeyboard = true,
                Rect = frame,
            },
        ];
        var h = await ListHarness(WithKeyboard(nodes, keyboard));
        await Clock(h).DriveAsync(Perform(h, await EngineHelpers.ScreenRootOf(h), Swipe()));
        AssertPans(h, Pan(195, 375, 195, 125, 400));
    }

    private static ScreenFixture SubmitBehindKeyboard(bool enabled = true)
    {
        var nodes = new List<Node>
        {
            new("Application") { Depth = 0 },
            new("Button")
            {
                Depth = 1,
                Label = "Submit",
                Hittable = false,
                Enabled = enabled,
                Rect = new Rect(0, 700, 390, 44),
            },
        };
        return ScreenHelpers.SettingsSnapshot with
        {
            Nodes = nodes,
            Keyboard = new KeyboardInfo.Visible(new Rect(0, 500, 390, 344)),
        };
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Refuses_to_scroll_to_a_node_behind_the_iOS_keyboard_that_nothing_can_scroll(bool enabled)
    {
        var h = await ListHarness(SubmitBehindKeyboard(enabled));
        var submit = await EngineHelpers.Observed(h, "Submit");
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            Clock(h).DriveAsync(Perform(h, submit, new LocatorAction.ScrollIntoView()))
        );
        Assert.Equal("NOT_ACTIONABLE", failure.Code);
        Assert.Contains("under the soft keyboard", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Leaves_a_node_behind_the_Android_keyboard_that_nothing_can_scroll_where_it_is()
    {
        var clock = new FakeClock();
        var h = NewHarness(
            new HarnessOptions
            {
                Platform = Platform.Android,
                SkipSettle = true,
                Transition = 0,
                Time = clock,
            }
        );
        var fixture = SubmitBehindKeyboard();
        h.Fake.Respond("snapshot", () =>
            fixture with
            {
                Nodes = [.. fixture.Nodes.Select(node => node with { Role = "android.widget.Button" })],
            }
        );
        await h.OpenHandleAsync();
        await clock.DriveAsync(
            Perform(h, await EngineHelpers.Observed(h, "Submit"), new LocatorAction.ScrollIntoView())
        );
        Assert.Empty(Pans(h));
    }

    [Fact]
    public async Task Reads_its_scroll_container_from_a_full_capture_when_snapshots_keep_interactive_nodes_only()
    {
        var clock = new FakeClock();
        var h = NewHarness(
            new HarnessOptions
            {
                SkipSettle = true,
                Transition = 0,
                Snapshot = SnapshotMode.Interactive,
                Time = clock,
            }
        );
        var interactive = Settings([
            .. ListNodes
                .Where(node => node.Role != "ScrollView")
                .Select((node, index) => node with { Depth = (uint)(index == 0 ? 0 : 1) }),
        ]);
        h.Fake.Respond("snapshot", args => args.Arg<SnapshotParams>(0).InteractiveOnly ? interactive : ListSnapshot);
        await h.OpenHandleAsync();
        await clock.DriveAsync(
            Perform(h, await EngineHelpers.Observed(h, "Row 13"), new LocatorAction.ScrollIntoView())
        );
        AssertPans(h, Pan(195, 550, 195, 250, 800));
    }

    [Fact]
    public async Task Reads_the_screen_again_for_a_screen_swipe_after_an_input_that_failed()
    {
        var h = await ListHarness();
        var root = await EngineHelpers.ScreenRootOf(h);
        h.Fake.Respond("tap", () => throw new InvalidOperationException("press failed"));
        var continueButton = await EngineHelpers.Observed(h, "Continue");
        await Assert.ThrowsAnyAsync<Exception>(() =>
            Clock(h).DriveAsync(Perform(h, continueButton, new LocatorAction.Tap()))
        );
        h.Fake.Respond("snapshot", () => MovedList());
        await Clock(h).DriveAsync(Perform(h, root, Swipe()));
        AssertPans(h, Pan(195, 700, 195, 500, 400));
    }

    [Fact]
    public async Task Swipes_above_a_soft_keyboard_that_a_keyboard_check_saw_after_the_last_read()
    {
        var h = await ListHarness();
        var root = await EngineHelpers.ScreenRootOf(h);
        h.Fake.Respond("snapshot", () => WithKeyboard(ListNodes, new KeyboardInfo.Visible(new Rect(0, 500, 390, 344))));
        var op = Harness.Operation();
        Assert.True(await h.Surface.KeyboardShown(op, h.Surface.InputBudget("keyboard check", op)));
        await Clock(h).DriveAsync(Perform(h, root, Swipe()));
        AssertPans(h, Pan(195, 400, 195, 200, 400));
    }

    [Fact]
    public async Task Swipes_above_keyboard_views_still_drawn_while_the_keyboard_reads_as_absent()
    {
        var h = await ListHarness(
            WithKeyboard(
                [
                    .. ListNodes,
                    new("Other")
                    {
                        Depth = 1,
                        Label = "Suggestions",
                        OnKeyboard = true,
                        Rect = new Rect(0, 500, 390, 44),
                    },
                ],
                new KeyboardInfo.Absent()
            )
        );
        await Clock(h).DriveAsync(Perform(h, await EngineHelpers.ScreenRootOf(h), Swipe()));
        AssertPans(h, Pan(195, 400, 195, 200, 400));
    }

    [Fact]
    public async Task Reads_the_screen_again_for_a_screen_swipe_after_waiting_out_a_transition()
    {
        var h = await ListHarness(ListSnapshot, transition: 120);
        var root = await EngineHelpers.ScreenRootOf(h);
        await Clock(h).DriveAsync(Perform(h, root, Swipe(), TestCall()));
        await EngineHelpers.ScreenRootOf(h);
        h.Fake.Respond("snapshot", () => MovedList());
        await Clock(h).DriveAsync(Perform(h, root, Swipe(), TestCall()));
        AssertPans(h, ListDown, Pan(195, 700, 195, 500, 400));
    }

    [Fact]
    public async Task Taps_a_control_that_the_screen_showed_right_before_a_screen_swipe_after_one_re_read_100_ms_later()
    {
        var h = await ListHarness(ListSnapshot, transition: 120);
        var root = await EngineHelpers.ScreenRootOf(h);
        await Clock(h)
            .DriveAsync(Perform(h, await EngineHelpers.Observed(h, "Continue"), new LocatorAction.Tap(), TestCall()));
        h.Fake.Respond("snapshot", () => Settings([
                .. ListNodes,
                new("button")
                {
                    Depth = 1,
                    Label = "Done",
                    Rect = new Rect(0, 40, 390, 40),
                },
            ]));
        Clock(h).Advance(150);
        await Clock(h).DriveAsync(Perform(h, root, Swipe(), TestCall()));
        Clock(h).Advance(100);
        var done = await EngineHelpers.Observed(h, "Done");
        var startedAt = Clock(h).GetUtcNow();
        await Clock(h).DriveAsync(Perform(h, done, new LocatorAction.Tap(), TestCall()));
        Assert.Equal(TimeSpan.FromMilliseconds(100), Clock(h).GetUtcNow() - startedAt);
    }

    [Fact]
    public async Task Does_not_count_a_scrollIntoView_that_sends_no_drag_as_an_action()
    {
        var h = await ListHarness();
        var root = await EngineHelpers.ScreenRootOf(h);
        await Clock(h)
            .DriveAsync(
                Perform(h, await EngineHelpers.Observed(h, "Row 5"), new LocatorAction.ScrollIntoView(), TestCall())
            );
        var reads = h.Fake.Of("snapshot").Count;
        await Clock(h).DriveAsync(Perform(h, root, Swipe(), TestCall()));
        Assert.Equal(reads, h.Fake.Of("snapshot").Count);
        AssertPans(h, ListDown);
    }
}
