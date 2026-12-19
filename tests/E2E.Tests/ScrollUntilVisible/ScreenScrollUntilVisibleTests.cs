// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.Engine;

namespace E2E.Tests.ScrollUntilVisible;

/// <summary>
/// Upstream's <c>describe('screen.scrollUntilVisible')</c> and <c>describe('screen.swipe and locator.swipe')</c>
/// (<c>tests/unit/scroll-until-visible.test.ts</c>): polls the target through the trajectory engine and swipes the viewport
/// between polls, stepping 0.65 of the scroll container over 800 ms in the requested direction, until the target reads as
/// visible or the deadline passes. The visible target is then brought into view when the engine can do it, on the first read
/// too. Every swipe is bounded by that deadline.
/// <para>
/// Partial, with the reason in each test's comment: a typed <c>Locator</c> parameter cannot be anything but a locator, and
/// the removed <c>momentum</c> option cannot be passed as a typed option. The port writes a scoped locator description as a
/// chain, <c>parent.child</c>, where upstream writes <c>parent &gt;&gt; child</c>.
/// </para>
/// </summary>
public sealed class ScreenScrollUntilVisibleTests
{
    private static readonly SemanticNode Target = ScrollScreen.Target;

    private static readonly Swipe Step = new("root", ScrollDirection.Down, 0.65, TimeSpan.FromMilliseconds(800));

    private static readonly Swipe FeedStep = Step with { Ref = "feed" };

    private static ScrollUntilVisibleOptions Options(TimeSpan timeout) => new() { Timeout = timeout };

    private static ScrollUntilVisibleOptions Options(
        ScrollDirection direction,
        double? distance = null,
        TimeSpan? duration = null,
        TimeSpan? timeout = null
    ) =>
        new()
        {
            Direction = direction,
            Distance = distance,
            Duration = duration,
            Timeout = timeout,
        };

    [Fact]
    public async Task On_a_locator_swipes_that_node_instead_of_the_viewport_so_a_scroll_container_pages()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [ScrollScreen.Feed()],
                    [ScrollScreen.Feed()],
                    [ScrollScreen.Feed(Target)],
                ],
            }
        );
        var screen = scroll.Screen;
        await screen.GetByRole("list", "Feed").ScrollUntilVisibleAsync(screen.GetByText("Accept"));
        Assert.Equal([FeedStep, FeedStep], scroll.Swipes);
    }

    [Fact]
    public async Task Takes_a_direction_a_distance_and_a_duration_for_each_step_on_the_screen_and_on_a_locator()
    {
        var viewport = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [],
                    [Target],
                ],
            }
        );
        await viewport.Screen.ScrollUntilVisibleAsync(
            viewport.Screen.GetByText("Accept"),
            Options(ScrollDirection.Up, distance: 0.4, duration: TimeSpan.FromMilliseconds(150))
        );
        Assert.Equal([new Swipe("root", ScrollDirection.Up, 0.4, TimeSpan.FromMilliseconds(150))], viewport.Swipes);

        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [ScrollScreen.Feed()],
                    [ScrollScreen.Feed(Target)],
                ],
            }
        );
        var screen = scroll.Screen;
        await screen
            .GetByRole("list", "Feed")
            .ScrollUntilVisibleAsync(
                screen.GetByText("Accept"),
                Options(ScrollDirection.Right, duration: TimeSpan.FromMilliseconds(1500))
            );
        Assert.Equal([new Swipe("feed", ScrollDirection.Right, 0.65, TimeSpan.FromMilliseconds(1500))], scroll.Swipes);
    }

    public static TheoryData<string, ScrollUntilVisibleOptions> InvalidScrollOptions =>
        new()
        {
            { "a distance of 0", Options(ScrollDirection.Down, distance: 0) },
            { "a distance above 1", Options(ScrollDirection.Down, distance: 1.5) },
            { "a duration below 16 ms", Options(ScrollDirection.Down, duration: TimeSpan.FromMilliseconds(10)) },
            {
                "a duration that is not a whole number",
                Options(ScrollDirection.Down, duration: TimeSpan.FromMilliseconds(400.5))
            },
            { "a direction that is not up, down, left, or right", Options((ScrollDirection)99) },
        };

    [Theory]
    [MemberData(nameof(InvalidScrollOptions))]
    public async Task Refuses_invalid_options_before_any_swipe(string label, ScrollUntilVisibleOptions options)
    {
        _ = label;
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [],
                    [Target],
                ],
            }
        );
        var failure = await Assert.ThrowsAsync<TestException>(() =>
            scroll.Screen.ScrollUntilVisibleAsync(scroll.Screen.GetByText("Accept"), options)
        );
        Assert.Equal("INVALID_ARGUMENT", failure.Code);
        Assert.Empty(scroll.Swipes);

        var feed = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [ScrollScreen.Feed()],
                    [ScrollScreen.Feed(Target)],
                ],
            }
        );
        var scoped = await Assert.ThrowsAsync<TestException>(() =>
            feed.Screen.GetByRole("list", "Feed").ScrollUntilVisibleAsync(feed.Screen.GetByText("Accept"), options)
        );
        Assert.Equal("INVALID_ARGUMENT", scoped.Code);
        Assert.Empty(feed.Swipes);
    }

    [Fact]
    public async Task Returns_at_once_when_the_target_is_already_visible_with_no_swipe()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [Target],
                ],
            }
        );
        await scroll.Screen.ScrollUntilVisibleAsync(scroll.Screen.GetByText("Accept"));
        Assert.Empty(scroll.Swipes);
    }

    [Fact]
    public async Task Brings_a_target_visible_on_the_first_read_into_view_without_swiping_acting_on_the_node_it_just_read()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [Target],
                ],
                BringsIntoView = true,
            }
        );
        await scroll.Screen.ScrollUntilVisibleAsync(scroll.Screen.GetByText("Accept"));
        Assert.Empty(scroll.Swipes);
        Assert.Equal(["target"], scroll.BroughtIntoView);
        Assert.Equal(["target"], scroll.Located);
    }

    [Fact]
    public async Task Brings_the_target_into_view_after_a_step()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [],
                    [Target],
                ],
                BringsIntoView = true,
            }
        );
        await scroll.Screen.ScrollUntilVisibleAsync(scroll.Screen.GetByText("Accept"));
        Assert.Equal([Step], scroll.Swipes);
        Assert.Equal(["target"], scroll.BroughtIntoView);
    }

    [Fact]
    public async Task Locates_the_target_again_when_the_node_it_read_went_stale()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [Target],
                ],
                BringsIntoView = true,
                IntoViewFails = IntoViewFailure.Stale,
            }
        );
        await scroll.Screen.ScrollUntilVisibleAsync(scroll.Screen.GetByText("Accept"));
        Assert.Equal(["target"], scroll.BroughtIntoView);
        Assert.Equal(["target", "target"], scroll.Located);
    }

    [Fact]
    public async Task Passes_once_the_target_is_visible_when_bringing_it_into_view_no_longer_fits_the_time_left()
    {
        var first = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [Target],
                ],
                BringsIntoView = true,
                IntoViewFails = IntoViewFailure.Timeout,
            }
        );
        await first.Screen.ScrollUntilVisibleAsync(first.Screen.GetByText("Accept"));

        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [],
                    [Target],
                ],
                BringsIntoView = true,
                IntoViewFails = IntoViewFailure.Timeout,
            }
        );
        await scroll.Screen.ScrollUntilVisibleAsync(scroll.Screen.GetByText("Accept"));
        Assert.Equal([Step], scroll.Swipes);
    }

    [Fact]
    public async Task Passes_once_the_target_is_visible_when_a_later_drag_bringing_it_into_view_no_longer_fits_the_time_left()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [],
                    [Target],
                ],
                BringsIntoView = true,
                IntoViewFails = IntoViewFailure.Budget,
            }
        );
        await scroll.Screen.ScrollUntilVisibleAsync(scroll.Screen.GetByText("Accept"));
        Assert.Equal([Step], scroll.Swipes);
    }

    [Fact]
    public async Task Passes_once_the_target_still_reads_as_visible_when_the_deadline_cuts_off_a_drag_bringing_it_into_view_that_may_have_committed()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [],
                    [Target],
                ],
                BringsIntoView = true,
                IntoViewFails = IntoViewFailure.Cut,
            }
        );
        await scroll.Screen.ScrollUntilVisibleAsync(
            scroll.Screen.GetByText("Accept"),
            Options(TimeSpan.FromMilliseconds(300))
        );
        Assert.Equal([Step], scroll.Swipes);
        Assert.Equal(["target", "target"], scroll.Located);
    }

    [Fact]
    public async Task Passes_once_the_target_is_visible_when_the_engine_refuses_to_bring_it_into_view_because_it_keeps_moving()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [],
                    [Target],
                ],
                BringsIntoView = true,
                IntoViewFails = IntoViewFailure.Moving,
            }
        );
        await scroll.Screen.ScrollUntilVisibleAsync(scroll.Screen.GetByText("Accept"));
        Assert.Equal([Step], scroll.Swipes);
    }

    [Fact]
    public async Task Gives_up_bringing_a_visible_target_that_never_stops_moving_into_view_after_10_seconds_and_passes()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [Target],
                ],
                BringsIntoView = true,
                IntoViewFails = IntoViewFailure.Hang,
                AttemptMs = TimeSpan.FromSeconds(60),
            }
        );
        var started = Stopwatch.StartNew();
        await scroll.Screen.ScrollUntilVisibleAsync(
            scroll.Screen.GetByText("Accept"),
            Options(TimeSpan.FromSeconds(30))
        );
        Assert.InRange(started.Elapsed, TimeSpan.FromSeconds(9.9), TimeSpan.FromSeconds(11));
    }

    [Fact]
    public async Task Gives_up_bringing_a_visible_target_that_never_stops_moving_into_view_when_a_shorter_timeout_ends_and_passes_once_it_still_reads_as_visible()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [Target],
                ],
                BringsIntoView = true,
                IntoViewFails = IntoViewFailure.Hang,
                AttemptMs = TimeSpan.FromSeconds(60),
            }
        );
        var started = Stopwatch.StartNew();
        await scroll.Screen.ScrollUntilVisibleAsync(
            scroll.Screen.GetByText("Accept"),
            Options(TimeSpan.FromSeconds(3))
        );
        Assert.InRange(started.Elapsed, TimeSpan.FromSeconds(2.9), TimeSpan.FromSeconds(4));
        Assert.Equal(["target", "target"], scroll.Located);
    }

    [Fact]
    public async Task Fails_with_the_read_timeout_when_the_read_after_a_failed_scroll_into_view_times_out_before_the_search_timeout()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [Target],
                ],
                BringsIntoView = true,
                IntoViewFails = IntoViewFailure.Moving,
                ReadTimesOutAfterIntoView = true,
            }
        );
        var failure = await Assert.ThrowsAnyAsync<Exception>(() =>
            scroll.Screen.ScrollUntilVisibleAsync(scroll.Screen.GetByText("Accept"), Options(TimeSpan.FromSeconds(5)))
        );
        var test = Assert.IsType<TestException>(failure);
        Assert.NotEqual("LOCATOR_NOT_FOUND", test.Code);
        Assert.Equal(EngineErrorCodes.OperationTimeout, Assert.IsType<EngineException>(test.InnerException).Code);
    }

    [Fact]
    public async Task Fails_as_LOCATOR_NOT_FOUND_when_the_read_after_a_scroll_into_view_that_used_up_the_timeout_times_out()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [Target],
                ],
                BringsIntoView = true,
                IntoViewFails = IntoViewFailure.Hang,
                ReadTimesOutAfterIntoView = true,
                AttemptMs = TimeSpan.FromSeconds(60),
            }
        );
        var failure = await Assert.ThrowsAsync<TestException>(() =>
            scroll.Screen.ScrollUntilVisibleAsync(scroll.Screen.GetByText("Accept"), Options(TimeSpan.FromSeconds(3)))
        );
        Assert.Equal("LOCATOR_NOT_FOUND", failure.Code);
    }

    [Fact]
    public async Task Fails_as_LOCATOR_NOT_FOUND_on_a_target_hidden_while_bringing_it_into_view_uses_up_the_timeout()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [Target],
                ],
                BringsIntoView = true,
                IntoViewFails = IntoViewFailure.HiddenHang,
                AttemptMs = TimeSpan.FromSeconds(60),
            }
        );
        var failure = await Assert.ThrowsAsync<TestException>(() =>
            scroll.Screen.ScrollUntilVisibleAsync(scroll.Screen.GetByText("Accept"), Options(TimeSpan.FromSeconds(3)))
        );
        Assert.Equal("LOCATOR_NOT_FOUND", failure.Code);
        Assert.Empty(scroll.Swipes);
    }

    [Fact]
    public async Task Keeps_searching_for_a_target_hidden_after_it_was_read_visible_when_bringing_it_into_view_fails()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [Target],
                ],
                BringsIntoView = true,
                IntoViewFails = IntoViewFailure.Hidden,
            }
        );
        var failure = await Assert.ThrowsAsync<TestException>(() =>
            scroll.Screen.ScrollUntilVisibleAsync(
                scroll.Screen.GetByText("Accept"),
                Options(TimeSpan.FromMilliseconds(250))
            )
        );
        Assert.Equal("LOCATOR_NOT_FOUND", failure.Code);
        Assert.True(scroll.Swipes.Count >= 1);
    }

    [Fact]
    public async Task Fails_as_CANCELLED_when_the_test_is_cancelled_while_the_visible_target_is_brought_into_view()
    {
        using var abort = new CancellationTokenSource();
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [Target],
                ],
                BringsIntoView = true,
                IntoViewFails = IntoViewFailure.Aborted,
                Abort = abort,
            }
        );
        var failure = await Assert.ThrowsAnyAsync<Exception>(() =>
            scroll.Screen.ScrollUntilVisibleAsync(scroll.Screen.GetByText("Accept"))
        );
        Assert.Equal("CANCELLED", ErrorSerializer.Classify(failure).Code);
    }

    [Fact]
    public async Task Keeps_bringing_the_target_into_view_that_may_have_committed_for_another_reason_as_the_failure_it_is()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [Target],
                ],
                BringsIntoView = true,
                IntoViewFails = IntoViewFailure.Committed,
            }
        );
        var failure = await Assert.ThrowsAsync<TestException>(() =>
            scroll.Screen.ScrollUntilVisibleAsync(scroll.Screen.GetByText("Accept"), Options(TimeSpan.FromSeconds(15)))
        );
        Assert.Equal("ACTION_FAILED", failure.Code);
        Assert.Equal(
            EngineErrorCodes.ActionMayHaveCommitted,
            Assert.IsType<EngineException>(failure.InnerException).Code
        );
    }

    [Fact]
    public async Task Passes_on_a_target_that_a_step_past_the_deadline_showed_without_bringing_it_into_view()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [],
                    [Target],
                ],
                BringsIntoView = true,
                IntoViewFails = IntoViewFailure.Gone,
                SwipeMs = TimeSpan.FromMilliseconds(150),
            }
        );
        await scroll.Screen.ScrollUntilVisibleAsync(
            scroll.Screen.GetByText("Accept"),
            Options(TimeSpan.FromMilliseconds(100))
        );
        Assert.Equal([Step], scroll.Swipes);
        Assert.Empty(scroll.BroughtIntoView);
    }

    [Fact]
    public async Task Fails_as_LOCATOR_NOT_FOUND_when_the_visible_target_leaves_the_screen_before_it_is_brought_into_view()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [Target],
                ],
                BringsIntoView = true,
                IntoViewFails = IntoViewFailure.Gone,
            }
        );
        var failure = await Assert.ThrowsAsync<TestException>(() =>
            scroll.Screen.ScrollUntilVisibleAsync(
                scroll.Screen.GetByText("Accept"),
                Options(TimeSpan.FromMilliseconds(250))
            )
        );
        Assert.Equal("LOCATOR_NOT_FOUND", failure.Code);
        Assert.True(scroll.Swipes.Count >= 1);
    }

    [Fact]
    public async Task Fails_as_CANCELLED_when_bringing_the_visible_target_into_view_is_cancelled()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [Target],
                ],
                BringsIntoView = true,
                IntoViewFails = IntoViewFailure.Cancelled,
            }
        );
        var failure = await Assert.ThrowsAnyAsync<Exception>(() =>
            scroll.Screen.ScrollUntilVisibleAsync(scroll.Screen.GetByText("Accept"))
        );
        Assert.Equal("CANCELLED", ErrorSerializer.Classify(failure).Code);
    }

    [Fact]
    public async Task Marks_only_repeat_swipes_within_the_same_viewport_search()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [],
                    [],
                    [Target],
                    [ScrollScreen.Feed()],
                ],
            }
        );
        await scroll.Screen.ScrollUntilVisibleAsync(scroll.Screen.GetByText("Accept"));
        await scroll.Screen.ScrollUntilVisibleAsync(scroll.Screen.GetByRole("list"));
        Assert.Equal([Step, Step with { Continuation = true }, Step], scroll.Swipes);
    }

    [Fact]
    public async Task Keeps_scrolling_past_a_target_the_engine_reports_hidden()
    {
        var hidden = ScrollScreen.HiddenTarget;
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [hidden],
                    [hidden],
                    [Target],
                ],
            }
        );
        await scroll.Screen.ScrollUntilVisibleAsync(scroll.Screen.GetByText("Accept"));
        Assert.Equal(2, scroll.Swipes.Count);
    }

    [Fact]
    public async Task Fails_as_LOCATOR_NOT_FOUND_naming_the_locator_once_the_deadline_passes_and_records_the_failed_step()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [],
                ],
            }
        );
        var failure = await Assert.ThrowsAsync<TestException>(() =>
            scroll.Screen.ScrollUntilVisibleAsync(
                scroll.Screen.GetByText("Accept"),
                Options(TimeSpan.FromMilliseconds(250))
            )
        );
        Assert.Equal("LOCATOR_NOT_FOUND", failure.Code);
        Assert.Equal("target did not become visible while scrolling: getByText(\"Accept\")", failure.Message);
        Assert.Equal("getByText(\"Accept\")", failure.Details?.Locator);
        Assert.Equal("Accept", failure.Details?.Name);
        Assert.NotNull(failure.Details?.WaitedMs);
        Assert.True(scroll.Swipes.Count >= 1);
        var step = Assert.Single(scroll.Steps.All());
        Assert.Equal(StepKind.Screen, step.Kind);
        Assert.Equal("screen.scrollUntilVisible", step.Api);
        Assert.Equal("getByText(\"Accept\")", step.Label);
        Assert.Equal(StepStatus.Failed, step.Status);
        Assert.Equal("LOCATOR_NOT_FOUND", step.Error?.Code);
    }

    [Fact]
    public async Task Bounds_a_viewport_swipe_by_its_own_deadline_a_hung_swipe_is_LOCATOR_NOT_FOUND_within_the_scroll_timeout_not_the_action_timeout()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [],
                ],
                Hang = true,
                ActionTimeout = TimeSpan.FromSeconds(5),
            }
        );
        var started = Stopwatch.StartNew();
        var failure = await Assert.ThrowsAsync<TestException>(() =>
            scroll.Screen.ScrollUntilVisibleAsync(
                scroll.Screen.GetByText("Accept"),
                Options(TimeSpan.FromMilliseconds(250))
            )
        );
        Assert.Equal("LOCATOR_NOT_FOUND", failure.Code);
        Assert.Equal("target did not become visible while scrolling: getByText(\"Accept\")", failure.Message);
        Assert.Equal(EngineErrorCodes.OperationTimeout, Assert.IsType<EngineException>(failure.InnerException).Code);
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(2));
        var step = Assert.Single(scroll.Steps.All());
        Assert.Equal("screen.scrollUntilVisible", step.Api);
        Assert.Equal(StepStatus.Failed, step.Status);
    }

    [Fact]
    public async Task Bounds_a_locator_swipe_by_the_same_deadline()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [ScrollScreen.Feed()],
                ],
                Hang = true,
                ActionTimeout = TimeSpan.FromSeconds(5),
            }
        );
        var screen = scroll.Screen;
        var started = Stopwatch.StartNew();
        var failure = await Assert.ThrowsAsync<TestException>(() =>
            screen
                .GetByRole("list", "Feed")
                .ScrollUntilVisibleAsync(screen.GetByText("Accept"), Options(TimeSpan.FromMilliseconds(250)))
        );
        Assert.Equal("LOCATOR_NOT_FOUND", failure.Code);
        Assert.Equal("target did not become visible while scrolling: getByText(\"Accept\")", failure.Message);
        var action = Assert.IsType<TestException>(failure.InnerException);
        Assert.Equal("ACTION_FAILED", action.Code);
        Assert.Equal(EngineErrorCodes.OperationTimeout, Assert.IsType<EngineException>(action.InnerException).Code);
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(2));
        var step = Assert.Single(scroll.Steps.All());
        Assert.Equal(StepStatus.Failed, step.Status);
        Assert.Equal("LOCATOR_NOT_FOUND", step.Error?.Code);
    }

    [Fact]
    public async Task Owns_the_outcome_whichever_timer_fires_first_a_swipe_timing_out_on_the_budget_the_deadline_left_it_is_LOCATOR_NOT_FOUND()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [],
                ],
                HangFor = TimeSpan.FromMilliseconds(110),
                ActionTimeout = TimeSpan.FromSeconds(5),
            }
        );
        var failure = await Assert.ThrowsAsync<TestException>(() =>
            scroll.Screen.ScrollUntilVisibleAsync(
                scroll.Screen.GetByText("Accept"),
                Options(TimeSpan.FromMilliseconds(200))
            )
        );
        Assert.Equal("LOCATOR_NOT_FOUND", failure.Code);
        Assert.Equal(EngineErrorCodes.OperationTimeout, Assert.IsType<EngineException>(failure.InnerException).Code);
    }

    [Fact]
    public async Task Still_swipes_with_less_than_a_poll_interval_of_the_budget_left()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [],
                    [Target],
                ],
            }
        );
        await scroll.Screen.ScrollUntilVisibleAsync(
            scroll.Screen.GetByText("Accept"),
            Options(TimeSpan.FromMilliseconds(50))
        );
        Assert.Equal([Step], scroll.Swipes);
    }

    [Theory]
    [InlineData(ScrollRefuse.Unsent)]
    [InlineData(ScrollRefuse.Part)]
    public async Task Fails_with_LOCATOR_NOT_FOUND_on_screen_and_locator_when_a_two_drag_step_no_longer_fits_before_the_deadline(
        ScrollRefuse refuse
    )
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [ScrollScreen.Feed()],
                ],
                Refuse = refuse,
            }
        );
        var screen = scroll.Screen;
        var target = screen.GetByText("Accept");
        var failure = await Assert.ThrowsAsync<TestException>(() =>
            screen.ScrollUntilVisibleAsync(
                target,
                Options(ScrollDirection.Down, distance: 1, timeout: TimeSpan.FromSeconds(1))
            )
        );
        Assert.Equal("LOCATOR_NOT_FOUND", failure.Code);
        var scoped = await Assert.ThrowsAsync<TestException>(() =>
            screen
                .GetByRole("list", "Feed")
                .ScrollUntilVisibleAsync(
                    target,
                    Options(ScrollDirection.Down, distance: 1, timeout: TimeSpan.FromSeconds(1))
                )
        );
        Assert.Equal("LOCATOR_NOT_FOUND", scoped.Code);
        Assert.Empty(scroll.Swipes);
    }

    [Fact]
    public async Task Keeps_a_swipe_that_may_have_committed_for_another_reason_as_the_failure_it_is_with_a_long_step()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [ScrollScreen.Feed()],
                ],
                Refuse = ScrollRefuse.Committed,
            }
        );
        var screen = scroll.Screen;
        var target = screen.GetByText("Accept");
        var failure = await Assert.ThrowsAsync<TestException>(() =>
            screen.ScrollUntilVisibleAsync(
                target,
                Options(
                    ScrollDirection.Down,
                    distance: 1,
                    duration: TimeSpan.FromSeconds(10),
                    timeout: TimeSpan.FromSeconds(15)
                )
            )
        );
        Assert.Equal("ACTION_FAILED", failure.Code);
        Assert.Equal(
            EngineErrorCodes.ActionMayHaveCommitted,
            Assert.IsType<EngineException>(failure.InnerException).Code
        );

        var scopedFailure = await Assert.ThrowsAsync<TestException>(() =>
            screen
                .GetByRole("list", "Feed")
                .ScrollUntilVisibleAsync(
                    target,
                    Options(
                        ScrollDirection.Down,
                        distance: 1,
                        duration: TimeSpan.FromSeconds(10),
                        timeout: TimeSpan.FromSeconds(15)
                    )
                )
        );
        Assert.Equal("ACTION_FAILED", scopedFailure.Code);
        Assert.Equal(
            EngineErrorCodes.ActionMayHaveCommitted,
            Assert.IsType<EngineException>(scopedFailure.InnerException).Code
        );
        Assert.Empty(scroll.Swipes);
    }

    [Fact]
    public async Task Preserves_non_timeout_swipe_errors_even_near_the_deadline()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [ScrollScreen.Feed()],
                ],
                Refuse = ScrollRefuse.Always,
            }
        );
        var screen = scroll.Screen;
        var target = screen.GetByText("Accept");
        var failure = await Assert.ThrowsAsync<TestException>(() =>
            screen.ScrollUntilVisibleAsync(target, Options(TimeSpan.FromMilliseconds(500)))
        );
        Assert.Equal("ACTION_FAILED", failure.Code);
        Assert.Equal(EngineErrorCodes.NotActionable, Assert.IsType<EngineException>(failure.InnerException).Code);
        var scoped = await Assert.ThrowsAsync<TestException>(() =>
            screen.GetByRole("list", "Feed").ScrollUntilVisibleAsync(target, Options(TimeSpan.FromMilliseconds(500)))
        );
        Assert.Equal("ACTION_FAILED", scoped.Code);
        Assert.Equal(EngineErrorCodes.NotActionable, Assert.IsType<EngineException>(scoped.InnerException).Code);
    }

    [Fact]
    public async Task Keeps_an_engine_timeout_far_from_the_deadline_as_the_action_failure_it_is()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [ScrollScreen.Feed()],
                ],
                HangFor = TimeSpan.FromMilliseconds(20),
                ActionTimeout = TimeSpan.FromSeconds(5),
            }
        );
        var screen = scroll.Screen;
        var failure = await Assert.ThrowsAsync<TestException>(() =>
            screen
                .GetByRole("list", "Feed")
                .ScrollUntilVisibleAsync(screen.GetByText("Accept"), Options(TimeSpan.FromSeconds(30)))
        );
        Assert.Equal("ACTION_FAILED", failure.Code);
        Assert.Equal("operation timed out: getByRole(\"list\", \"Feed\")", failure.Message);
        Assert.Equal(EngineErrorCodes.OperationTimeout, Assert.IsType<EngineException>(failure.InnerException).Code);
        var step = Assert.Single(scroll.Steps.All());
        Assert.Equal(StepStatus.Failed, step.Status);
        Assert.Equal("ACTION_FAILED", step.Error?.Code);
    }

    /// <summary>Partial: a typed <c>Locator</c> parameter cannot be anything but a locator, so this checks <c>null</c>, before any step or swipe.</summary>
    [Fact]
    public async Task Partial_Rejects_a_target_that_is_not_an_e2e_locator_before_recording_a_step()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [Target],
                ],
            }
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() => scroll.Screen.ScrollUntilVisibleAsync(null!));
        Assert.Empty(scroll.Steps.All());
        Assert.Empty(scroll.Swipes);
    }

    /// <summary>Partial: the port writes a scoped locator description as a chain, <c>parent.child</c>, where upstream writes <c>parent &gt;&gt; child</c>, so the step label differs.</summary>
    [Fact]
    public async Task Partial_On_a_locator_labels_the_step_with_the_target_whose_description_carries_the_scope_once()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [ScrollScreen.Feed()],
                    [ScrollScreen.Feed(Target)],
                ],
            }
        );
        var container = scroll.Screen.GetByRole("list", "Feed");
        await container.ScrollUntilVisibleAsync(container.GetByText("Accept"));
        var step = Assert.Single(scroll.Steps.All());
        Assert.Equal("screen.scrollUntilVisible", step.Api);
        // The port writes a scoped description as a chain, `parent.child`, where upstream writes `parent >> child`.
        Assert.Equal("getByRole(\"list\", \"Feed\").getByText(\"Accept\")", step.Label);
        Assert.Equal(StepStatus.Passed, step.Status);
    }

    [Fact]
    public async Task Needs_the_swipe_action_only_once_it_has_to_scroll_a_visible_target_passes_on_an_engine_without_one()
    {
        var visible = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [Target],
                ],
                Swipeable = false,
            }
        );
        await visible.Screen.ScrollUntilVisibleAsync(visible.Screen.GetByText("Accept"));
        var absent = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [],
                ],
                Swipeable = false,
            }
        );
        var failure = await Assert.ThrowsAsync<EngineException>(() =>
            absent.Screen.ScrollUntilVisibleAsync(absent.Screen.GetByText("Accept"))
        );
        Assert.Equal("UNSUPPORTED_CAPABILITY", failure.Code);
    }

    [Fact]
    public async Task Screen_swipe_and_locator_swipe_send_half_the_box_over_400_ms_by_default_or_the_distance_and_duration_given()
    {
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [ScrollScreen.Feed()],
                ],
            }
        );
        await scroll.Screen.SwipeAsync(new SwipeOptions { Direction = ScrollDirection.Up });
        await scroll.Screen.SwipeAsync(
            new SwipeOptions
            {
                Direction = ScrollDirection.Down,
                Distance = 1,
                Duration = TimeSpan.FromMilliseconds(1500),
            }
        );
        await scroll
            .Screen.GetByRole("list", "Feed")
            .SwipeAsync(
                new SwipeOptions
                {
                    Direction = ScrollDirection.Left,
                    Distance = 0.25,
                    Duration = TimeSpan.FromMilliseconds(150),
                }
            );
        Assert.Equal(
            [
                new Swipe("root", ScrollDirection.Up, 0.5, TimeSpan.FromMilliseconds(400)),
                new Swipe("root", ScrollDirection.Down, 1, TimeSpan.FromMilliseconds(1500)),
                new Swipe("feed", ScrollDirection.Left, 0.25, TimeSpan.FromMilliseconds(150)),
            ],
            scroll.Swipes
        );
    }

    public static TheoryData<string, SwipeOptions> InvalidSwipeOptions =>
        new()
        {
            {
                "a distance of 0",
                new SwipeOptions { Direction = ScrollDirection.Down, Distance = 0 }
            },
            {
                "a distance above 1",
                new SwipeOptions { Direction = ScrollDirection.Down, Distance = 1.01 }
            },
            {
                "a duration above 10000 ms",
                new SwipeOptions { Direction = ScrollDirection.Down, Duration = TimeSpan.FromMilliseconds(10_001) }
            },
            {
                "a duration below 16 ms",
                new SwipeOptions { Direction = ScrollDirection.Down, Duration = TimeSpan.FromMilliseconds(10) }
            },
        };

    [Theory]
    [MemberData(nameof(InvalidSwipeOptions))]
    public async Task Swipe_refuses_invalid_options_before_any_swipe(string label, SwipeOptions options)
    {
        _ = label;
        var scroll = new ScrollScreen(
            new ScrollScript
            {
                Screens =
                [
                    [ScrollScreen.Feed()],
                ],
            }
        );
        var failure = await Assert.ThrowsAsync<TestException>(() => scroll.Screen.SwipeAsync(options));
        Assert.Equal("INVALID_ARGUMENT", failure.Code);
        var list = scroll.Screen.GetByRole("list", "Feed");
        var scoped = await Assert.ThrowsAsync<TestException>(() => list.SwipeAsync(options));
        Assert.Equal("INVALID_ARGUMENT", scoped.Code);
        Assert.Empty(scroll.Swipes);
    }
}
