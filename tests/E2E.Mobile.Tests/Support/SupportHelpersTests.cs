// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;
using Microsoft.Extensions.Time.Testing;

namespace E2E.Mobile.Tests.Support;

public sealed class SupportHelpersTests
{
    [Fact]
    public async Task Sends_an_input_with_what_is_left_of_its_budget_and_reports_one_cut_off_as_possibly_committed()
    {
        // Upstream installs fake timers; here the budgets and the devices' answers run on a clock only the test moves.
        var time = new FakeTimeProvider();
        var never = () => new TaskCompletionSource<int>().Task;
        var cut = Assert.ThrowsAsync<EngineException>(() =>
            new InputBudget("tap", TimeSpan.FromMilliseconds(300), static _ => { }, time).SendAsync(
                _ => never(),
                CancellationToken.None
            )
        );
        time.Advance(TimeSpan.FromMilliseconds(300));
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", (await cut).Code);

        // Sent with almost nothing left, a tap still gets time to answer.
        var late = new InputBudget("tap", TimeSpan.FromMilliseconds(10), static _ => { }, time).SendAsync(
            async _ =>
            {
                await Task.Delay(TimeSpan.FromMilliseconds(200), time);
                return "tapped";
            },
            CancellationToken.None
        );
        time.Advance(TimeSpan.FromMilliseconds(200));
        Assert.Equal("tapped", await late);

        // A spent budget sends nothing; after an input went out, the next one is refused as possibly committed.
        var spent = new InputBudget("tap", TimeSpan.FromMilliseconds(100), static _ => { }, time);
        time.Advance(TimeSpan.FromMilliseconds(100));
        var dispatched = false;
        var unsent = await Assert.ThrowsAsync<EngineException>(() =>
            spent.SendAsync(_ => Task.FromResult(dispatched = true), CancellationToken.None)
        );
        Assert.Equal("OPERATION_TIMEOUT", unsent.Code);
        Assert.Equal("tap timed out before it was sent", unsent.Message);
        Assert.False(dispatched);
        var twoStep = new InputBudget("press", TimeSpan.FromMilliseconds(100), static _ => { }, time);
        await twoStep.SendAsync(_ => Task.FromResult(0), CancellationToken.None);
        time.Advance(TimeSpan.FromMilliseconds(100));
        var second = await Assert.ThrowsAsync<EngineException>(() =>
            twoStep.SendAsync(_ => Task.FromResult(0), CancellationToken.None)
        );
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", second.Code);

        // A command that throws before it is sent does not count as sent.
        var refused = new InputBudget("press", TimeSpan.FromMilliseconds(100), static _ => { }, time);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            refused.SendAsync<int>(_ => throw new InvalidOperationException("no target"), CancellationToken.None)
        );
        time.Advance(TimeSpan.FromMilliseconds(100));
        var unsentAfter = await Assert.ThrowsAsync<EngineException>(() =>
            refused.SendAsync(_ => Task.FromResult(0), CancellationToken.None)
        );
        Assert.Equal("OPERATION_TIMEOUT", unsentAfter.Code);

        // A refusal that proved nothing was dispatched withdraws the input; one that may have sent it keeps the mark.
        AgentDeviceError Covered(string dispatched) =>
            new(
                "COMMAND_FAILED",
                "covered",
                new Dictionary<string, object?> { ["reason"] = "target_covered", ["dispatched"] = dispatched }
            );
        var coveredUnsent = new InputBudget("press", TimeSpan.FromMilliseconds(100), static _ => { }, time);
        Assert.Equal(
            "COMMAND_FAILED",
            (
                await Assert.ThrowsAsync<AgentDeviceError>(() =>
                    coveredUnsent.SendAsync<object>(
                        _ => Task.FromException<object>(Covered("no")),
                        CancellationToken.None
                    )
                )
            ).Code
        );
        var unknown = new InputBudget("press", TimeSpan.FromMilliseconds(100), static _ => { }, time);
        Assert.Equal(
            "COMMAND_FAILED",
            (
                await Assert.ThrowsAsync<AgentDeviceError>(() =>
                    unknown.SendAsync<object>(
                        _ => Task.FromException<object>(Covered("unknown")),
                        CancellationToken.None
                    )
                )
            ).Code
        );
        var partial = new InputBudget("press", TimeSpan.FromMilliseconds(100), static _ => { }, time);
        await partial.SendAsync(_ => Task.FromResult(0), CancellationToken.None);
        Assert.Equal(
            "COMMAND_FAILED",
            (
                await Assert.ThrowsAsync<AgentDeviceError>(() =>
                    partial.SendAsync<object>(_ => Task.FromException<object>(Covered("no")), CancellationToken.None)
                )
            ).Code
        );
        Assert.True(partial.Sent);
        time.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Equal(
            "OPERATION_TIMEOUT",
            (
                await Assert.ThrowsAsync<EngineException>(() =>
                    coveredUnsent.SendAsync(_ => Task.FromResult(0), CancellationToken.None)
                )
            ).Code
        );
        Assert.Equal(
            "ACTION_MAY_HAVE_COMMITTED",
            (
                await Assert.ThrowsAsync<EngineException>(() =>
                    unknown.SendAsync(_ => Task.FromResult(0), CancellationToken.None)
                )
            ).Code
        );

        // A hold the budget cannot cover is refused unsent, with the reason.
        var held = false;
        var hold = await Assert.ThrowsAsync<EngineException>(() =>
            new InputBudget("longPress", TimeSpan.FromSeconds(2), static _ => { }, time).SendAsync(
                _ => Task.FromResult(held = true),
                CancellationToken.None,
                TimeSpan.FromSeconds(3)
            )
        );
        Assert.Equal("NOT_ACTIONABLE", hold.Code);
        Assert.StartsWith(
            "longPress needs more than 3000 ms, but only 2000 ms of its timeout are left",
            hold.Message,
            StringComparison.Ordinal
        );
        Assert.False(held);
    }

    [Fact]
    public async Task Runs_a_read_with_what_is_left_of_its_budget_and_reports_one_cut_off_after_an_input_as_possibly_committed()
    {
        var time = new FakeTimeProvider();
        var hung = () => new TaskCompletionSource<string>().Task;
        Assert.Equal(
            "tree",
            await new InputBudget("snapshot", TimeSpan.FromMilliseconds(300), static _ => { }, time).ReadAsync(
                () => Task.FromResult("tree"),
                CancellationToken.None
            )
        );

        var cut = Assert.ThrowsAsync<EngineException>(() =>
            new InputBudget("snapshot", TimeSpan.FromMilliseconds(200), static _ => { }, time).ReadAsync(
                hung,
                CancellationToken.None
            )
        );
        time.Advance(TimeSpan.FromMilliseconds(200));
        var timedOut = await cut;
        Assert.Equal("OPERATION_TIMEOUT", timedOut.Code);
        Assert.Equal("snapshot timed out before the device answered", timedOut.Message);

        var spent = new InputBudget("snapshot", TimeSpan.FromMilliseconds(100), static _ => { }, time);
        time.Advance(TimeSpan.FromMilliseconds(100));
        var late = await Assert.ThrowsAsync<EngineException>(() =>
            spent.ReadAsync(() => Task.FromResult("late"), CancellationToken.None)
        );
        Assert.Equal("OPERATION_TIMEOUT", late.Code);
        Assert.Equal("snapshot timed out before it was sent", late.Message);

        // After a swipe went out, a read that does not answer must not let a replay send the swipe again.
        var dismissal = new InputBudget("keyboard dismiss", TimeSpan.FromMilliseconds(300), static _ => { }, time);
        await dismissal.SendAsync(_ => Task.FromResult(0), CancellationToken.None);
        var after = Assert.ThrowsAsync<EngineException>(() => dismissal.ReadAsync(hung, CancellationToken.None));
        time.Advance(TimeSpan.FromMilliseconds(300));
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", (await after).Code);
        var again = await Assert.ThrowsAsync<EngineException>(() =>
            dismissal.ReadAsync(() => Task.FromResult("late"), CancellationToken.None)
        );
        Assert.Equal("ACTION_MAY_HAVE_COMMITTED", again.Code);
    }

    // Upstream sends through agent-device's own client over a transport that answers after 180 ms; the fake client stands in for that boundary.
    [Theory]
    [InlineData("press")]
    [InlineData("type")]
    public async Task Preserves_the_acknowledgement_allowance_for_command_at_the_SDK_boundary(string command)
    {
        var delivered = 0;
        var time = new FakeTimeProvider();
        var answering = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new FakeDeviceClient();
        fake.RespondAsync(
            command == "press" ? DeviceMethods.InteractionsPress : DeviceMethods.InteractionsType,
            async (_, token) =>
            {
                Interlocked.Increment(ref delivered);
                // The 180 ms answer runs on the fake clock, so a busy machine cannot push it past the 250 ms allowance.
                var answer = Task.Delay(TimeSpan.FromMilliseconds(180), time, token);
                answering.TrySetResult();
                await answer;
                return command == "type"
                    ? throw new AgentDeviceError("UNSUPPORTED_OPERATION", "Typing is unavailable")
                    : new JsonObject();
            }
        );
        var budget = new InputBudget(
            command,
            TimeSpan.FromMilliseconds(100),
            static _ => { },
            time,
            CancellationToken.None
        );
        if (command == "press")
        {
            var pressing = budget.PressAsync(fake, new JsonObject { ["x"] = 20, ["y"] = 20 });
            await answering.Task.WaitAsync(TimeSpan.FromSeconds(30));
            time.Advance(TimeSpan.FromMilliseconds(180));
            Assert.NotNull(await pressing.WaitAsync(TimeSpan.FromSeconds(30)));
        }
        else
        {
            var sending = budget.SendAsync(
                token => fake.CallAsync(DeviceMethods.InteractionsType, new JsonObject { ["text"] = "hello" }, token),
                CancellationToken.None
            );
            await answering.Task.WaitAsync(TimeSpan.FromSeconds(30));
            time.Advance(TimeSpan.FromMilliseconds(180));
            var typing = await Assert.ThrowsAsync<AgentDeviceError>(() => sending.WaitAsync(TimeSpan.FromSeconds(30)));
            Assert.Equal("UNSUPPORTED_OPERATION", typing.Code);
            Assert.Equal("Typing is unavailable", typing.Message);
        }

        Assert.Equal(1, delivered);
    }

    [Fact]
    public async Task Keeps_caller_cancellation_on_later_inputs_from_the_same_operation()
    {
        using var caller = new CancellationTokenSource();
        var held = new TaskCompletionSource();
        var started = new TaskCompletionSource();
        var finished = new TaskCompletionSource();
        var requests = 0;
        var delivered = 0;
        var fake = new FakeDeviceClient();
        fake.RespondAsync(DeviceMethods.InteractionsPress, async (_, token) =>
        {
            var request = Interlocked.Increment(ref requests);
            if (request == 2)
            {
                started.SetResult();
                await held.Task;
            }

            if (!token.IsCancellationRequested)
            {
                Interlocked.Increment(ref delivered);
            }

            if (request == 2)
            {
                finished.SetResult();
            }

            return new JsonObject();
        });
        var budget = new InputBudget("tap", TimeSpan.FromSeconds(30), static _ => { }, signal: caller.Token);
        try
        {
            await budget.PressAsync(fake, new JsonObject { ["x"] = 20, ["y"] = 20 });
            var second = budget.PressAsync(fake, new JsonObject { ["x"] = 30, ["y"] = 30 });
            var canceled = Assert.ThrowsAnyAsync<OperationCanceledException>(() => second);
            await started.Task;
            await caller.CancelAsync();
            await canceled;
            held.SetResult();
            await finished.Task;
            Assert.Equal(1, delivered);
        }
        finally
        {
            held.TrySetResult();
        }
    }

    // .NET-only: upstream's budgets are numbers of milliseconds, and an infinite timeout (screen.tree with no timeout) has none.
    [Fact]
    public async Task Never_spends_an_infinite_budget_on_a_read_or_an_input()
    {
        var time = new FakeTimeProvider();
        var budget = new InputBudget("tree", Timeout.InfiniteTimeSpan, static _ => { }, time);
        time.Advance(TimeSpan.FromDays(1));
        Assert.Equal("tree", await budget.ReadAsync(() => Task.FromResult("tree"), CancellationToken.None));
        Assert.Equal(1, await budget.SendAsync(_ => Task.FromResult(1), CancellationToken.None, TimeSpan.FromHours(1)));
        Assert.True(budget.Remaining > TimeSpan.FromDays(1000));
    }

    [Fact]
    public void Reports_the_app_and_the_screen_title_as_a_location_that_is_not_a_URL()
    {
        Assert.Equal(
            "com.apple.Preferences / General",
            DeviceSupport.ScreenLocation("com.apple.Preferences", "General")
        );
        Assert.Equal("com.apple.Preferences", DeviceSupport.ScreenLocation("com.apple.Preferences", null));
        Assert.Equal("General", DeviceSupport.ScreenLocation(null, "General"));
        Assert.Null(DeviceSupport.ScreenLocation(null, null));
        Assert.Equal("My App / Wi-Fi Settings", DeviceSupport.ScreenLocation("My App", " Wi-Fi  Settings "));

        // Two apps with a screen of the same name never share a location.
        Assert.NotEqual(
            DeviceSupport.ScreenLocation("com.apple.Preferences", "General"),
            DeviceSupport.ScreenLocation("com.example.other", "General")
        );

        // The harness applies its origin policy to anything that parses as a URL; a device location must not.
        Assert.False(
            Uri.TryCreate(DeviceSupport.ScreenLocation("com.apple.Preferences", "General"), UriKind.Absolute, out _)
        );
    }

    [Fact]
    public void Starts_each_swipe_drag_a_quarter_in_from_the_edge_the_content_comes_from_centred_on_the_other_axis()
    {
        var box = new Rect(0, 100, 200, 400);
        Assert.Equal([new Drag(100, 400, 0, -200)], DeviceSupport.SwipeDrags(box, ScrollDirection.Down, 0.5));
        Assert.Equal([new Drag(100, 200, 0, 200)], DeviceSupport.SwipeDrags(box, ScrollDirection.Up, 0.5));
        Assert.Equal([new Drag(150, 300, -100, 0)], DeviceSupport.SwipeDrags(box, ScrollDirection.Right, 0.5));
        Assert.Equal([new Drag(50, 300, 100, 0)], DeviceSupport.SwipeDrags(box, ScrollDirection.Left, 0.5));
    }

    [Fact]
    public void Drags_0_65_of_the_box_at_most_ending_a_tenth_from_the_far_edge_and_splits_a_longer_distance_into_equal_drags()
    {
        var box = new Rect(0, 100, 200, 400);
        Assert.Equal([new Drag(100, 400, 0, -260)], DeviceSupport.SwipeDrags(box, ScrollDirection.Down, 0.65));
        Assert.Equal(
            [new Drag(100, 400, 0, -200), new Drag(100, 400, 0, -200)],
            DeviceSupport.SwipeDrags(box, ScrollDirection.Down, 1)
        );
    }

    private static readonly ScrollBox List = new(0, 100, 200, 400, HiddenAbove: true, HiddenBelow: true);

    [Fact]
    public void Leaves_a_node_inside_its_container_where_it_is_however_far_from_the_middle()
    {
        Assert.Empty(DeviceSupport.CentringDrags(new Rect(0, 120, 200, 40), List, BoxUnit.Points));
        Assert.Empty(DeviceSupport.CentringDrags(new Rect(0, 280, 200, 40), List, BoxUnit.Points));
    }

    [Fact]
    public void Drags_a_node_cut_off_at_an_edge_to_the_middle()
    {
        Assert.Equal(
            [new Drag(100, 400, 0, -200)],
            DeviceSupport.CentringDrags(new Rect(0, 480, 200, 40), List, BoxUnit.Points)
        );
        Assert.Equal(
            [new Drag(100, 200, 0, 200)],
            DeviceSupport.CentringDrags(new Rect(0, 80, 200, 40), List, BoxUnit.Points)
        );
    }

    [Fact]
    public void Counts_a_row_flush_with_an_edge_that_has_content_past_it_as_cut_off_and_one_at_a_list_end_as_inside()
    {
        Assert.Single(DeviceSupport.CentringDrags(new Rect(0, 460, 200, 40), List, BoxUnit.Points));
        Assert.Empty(
            DeviceSupport.CentringDrags(new Rect(0, 460, 200, 40), List with { HiddenBelow = false }, BoxUnit.Points)
        );

        static double Dp(double px) => px / 2.625;
        var listWithRoundedUpBottom = new ScrollBox(0, Dp(283), Dp(1080), Dp(1925), false, true);
        Assert.Single(
            DeviceSupport.CentringDrags(
                new Rect(Dp(42), Dp(2091), Dp(482), Dp(117)),
                listWithRoundedUpBottom,
                BoxUnit.Dp
            )
        );
    }

    [Fact]
    public void Leaves_a_row_a_fraction_of_a_pixel_past_the_top_of_a_list_at_its_top_where_it_is()
    {
        var atTop = List with { HiddenAbove = false };
        Assert.Empty(DeviceSupport.CentringDrags(new Rect(0, 99.99, 200, 40), atTop, BoxUnit.Points));
        Assert.Empty(
            DeviceSupport.CentringDrags(new Rect(0, 460.01, 200, 40), List with { HiddenBelow = false }, BoxUnit.Points)
        );
    }

    [Fact]
    public void Moves_a_node_taller_than_its_container_only_to_fill_the_container_the_shorter_way()
    {
        Assert.Equal(
            [new Drag(100, 400, 0, -200)],
            DeviceSupport.CentringDrags(new Rect(0, 300, 200, 900), List, BoxUnit.Points)
        );
        Assert.Equal(
            [new Drag(100, 200, 0, 100)],
            DeviceSupport.CentringDrags(new Rect(0, -500, 200, 900), List, BoxUnit.Points)
        );
        Assert.Empty(DeviceSupport.CentringDrags(new Rect(0, 0, 200, 900), List, BoxUnit.Points));
    }

    [Fact]
    public void Never_scrolls_more_than_the_container_in_one_move()
    {
        Assert.Equal(
            [new Drag(100, 400, 0, -200), new Drag(100, 400, 0, -200)],
            DeviceSupport.CentringDrags(new Rect(0, 1400, 200, 40), List, BoxUnit.Points)
        );
    }

    [Fact]
    public void Sends_nothing_for_a_move_shorter_than_the_touch_slop_in_iOS_points_Android_dp_or_Android_pixels()
    {
        Assert.Empty(DeviceSupport.CentringDrags(new Rect(0, 115, 200, 420), List, BoxUnit.Points));
        Assert.Equal(
            [new Drag(100, 400, 0, -16)],
            DeviceSupport.CentringDrags(new Rect(0, 116, 200, 420), List, BoxUnit.Points)
        );
        Assert.Empty(DeviceSupport.CentringDrags(new Rect(0, 111, 200, 420), List, BoxUnit.Dp));
        Assert.Equal(
            [new Drag(100, 400, 0, -12)],
            DeviceSupport.CentringDrags(new Rect(0, 112, 200, 420), List, BoxUnit.Dp)
        );
        Assert.Empty(DeviceSupport.CentringDrags(new Rect(0, 131, 200, 420), List, BoxUnit.Px));
        Assert.Equal(
            [new Drag(100, 400, 0, -32)],
            DeviceSupport.CentringDrags(new Rect(0, 132, 200, 420), List, BoxUnit.Px)
        );
    }

    [Fact]
    public void Constrains_labels_to_safe_filenames()
    {
        Assert.Equal("after_checkout_1", DeviceSupport.SanitizeFilename("after checkout/1"));
        Assert.Equal("artifact", DeviceSupport.SanitizeFilename(""));
        Assert.Equal(64, DeviceSupport.SanitizeFilename(new string('x', 100)).Length);
    }
}
