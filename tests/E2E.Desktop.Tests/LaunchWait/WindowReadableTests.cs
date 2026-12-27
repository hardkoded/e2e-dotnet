// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using Wait = E2E.Desktop.LaunchWait;

namespace E2E.Desktop.Tests.LaunchWait;

/// <summary>
/// Ported from <c>describe('windowReadable')</c> in upstream's <c>packages/desktop/tests/unit/launch-wait.test.ts</c>. The launch wait on a scripted
/// app whose reads take a set time, on a fake clock: a read the budget cuts off answers <c>OPERATION_TIMEOUT</c>, as the driver's call does, so the
/// wait's last read can be placed a sliver before the deadline every run.
/// </summary>
public sealed class WindowReadableTests
{
    private const string Subject = "SpikeForm launched, but its window cannot be read through accessibility";

    [Fact]
    public async Task Reports_an_unreadable_window_the_same_way_when_the_last_read_starts_with_a_sliver_of_the_wait_left()
    {
        // Reads of 130 ms with the 100 ms poll start the last one 110 ms before the deadline: too little for the read it starts.
        var (app, starts) = FakeApp([new(130, Unreadable())]);
        var outcome = await WaitFor(app);
        AssertEngine(
            outcome,
            "ENGINE_FAILURE",
            $"{Subject}: the last read listed 1 window, 1 unreadable. The window may be off screen"
        );
        // The last read got the slowest finished read's time past the deadline, not the sliver that was left.
        Assert.Equal(240, starts[^1].BudgetMs);
    }

    [Fact]
    public async Task Still_says_a_read_ran_out_of_time_when_a_read_is_slower_than_every_read_before_it()
    {
        var (app, _) = FakeApp([new(50, Unreadable()), new(60_000, Unreadable())]);
        var outcome = await WaitFor(app);
        AssertEngine(
            outcome,
            "ENGINE_FAILURE",
            $"{Subject} (a read ran out of time): the last read that finished listed 1 window, 1 unreadable. The window may be off screen"
        );
    }

    [Fact]
    public async Task Says_no_read_finished_when_the_only_read_of_the_wait_is_cut_off()
    {
        var (app, _) = FakeApp([new(60_000, Unreadable())]);
        var outcome = await WaitFor(app);
        AssertEngine(
            outcome,
            "ENGINE_FAILURE",
            $"{Subject} (a read ran out of time): no read of its windows finished. The window may be off screen"
        );
    }

    [Fact]
    public async Task Opens_when_the_window_becomes_readable_in_the_last_read_the_wait_starts()
    {
        var reads = Enumerable
            .Repeat(new ScriptedRead(130, Unreadable()), 43)
            .Append(new ScriptedRead(130, Readable()))
            .ToList();
        var (app, _) = FakeApp(reads);
        Assert.Null(await WaitFor(app));
    }

    [Fact]
    public async Task Keeps_an_open_that_runs_out_of_its_own_budget_a_timeout_and_gives_no_read_more_than_the_operation_has_left()
    {
        var (app, starts) = FakeApp([new(130, Unreadable())]);
        var outcome = await WaitFor(app, 1_500);
        AssertEngine(
            outcome,
            "OPERATION_TIMEOUT",
            "SpikeForm launched, but the open ran out of time before its window could be read"
        );
        foreach (var start in starts)
        {
            Assert.True(start.BudgetMs <= 1_500 - start.OffsetMs);
        }
    }

    /// <summary>
    /// .NET-only (no upstream <c>it</c>): upstream's <c>if (budgetBound || operation.signal.aborted)</c> keeps a budget that ends a nested read a timeout
    /// even when the operation's budget is longer than the 10 s launch-readiness cap; the port carries the budget's ending in
    /// <see cref="DesktopOperation.TimeoutSignal"/> (#4528).
    /// </summary>
    [Fact]
    public async Task Keeps_a_phase_timeout_that_ends_a_nested_read_a_timeout_not_a_window_failure()
    {
        var (app, _) = FakeApp([
            new(130, new EngineException("OPERATION_TIMEOUT", "list windows timed out", retryable: false)),
        ]);
        using var signal = new CancellationTokenSource();
        using var timeout = new CancellationTokenSource();
        var operation = new DesktopOperation(OperationOrigin.Test, 15_000, signal.Token, null, timeout.Token);
        var settled = Settle(Wait.WindowReadableAsync(operation, app, app.Clock, 15_000));
        _ = Task.Delay(TimeSpan.FromMilliseconds(40), app.Clock)
            .ContinueWith(
                _ =>
                {
                    timeout.Cancel();
                    signal.Cancel();
                },
                TaskScheduler.Default
            );
        await app.Clock.RunAllAsync(settled);
        AssertEngine(
            await settled,
            "OPERATION_TIMEOUT",
            "SpikeForm launched, but the open ran out of time before its window could be read"
        );
    }

    [Fact]
    public async Task Reports_the_same_failure_when_a_10_s_operation_ends_during_the_last_read()
    {
        // A 10 s operation caps the last read at the wait's own deadline: it starts 110 ms before it with 110 ms, less than the slowest finished read, so the operation's deadline cuts it off. The wait still ran its full 10 s, so the failure is the unreadable window the finished reads listed, not a timeout.
        var (app, starts) = FakeApp([new(130, Unreadable())]);
        var outcome = await WaitFor(app, 10_000);
        AssertEngine(
            outcome,
            "ENGINE_FAILURE",
            $"{Subject}: the last read listed 1 window, 1 unreadable. The window may be off screen"
        );
        // The operation's deadline, not the slowest read past the wait's deadline, bounded the last read.
        Assert.Equal(110, starts[^1].BudgetMs);
    }

    [Fact]
    public async Task Opens_an_app_with_no_Dock_icon_on_its_status_items_though_it_lists_no_window()
    {
        var (app, starts) = FakeApp([new(130, StatusItems())], inDock: false);
        Assert.Null(await WaitFor(app));
        Assert.Single(starts);
    }

    [Fact]
    public async Task Waits_for_the_window_of_an_app_with_a_Dock_icon_whose_status_item_shows_first()
    {
        var (app, starts) = FakeApp([new(130, StatusItems()), new(130, StatusItems()), new(130, Readable())]);
        Assert.Null(await WaitFor(app));
        Assert.Equal(3, starts.Count);
    }

    [Fact]
    public async Task Says_an_app_with_a_Dock_icon_that_shows_only_a_status_item_opens_on_a_window()
    {
        var (app, _) = FakeApp([new(130, StatusItems())], foreground: true);
        AssertEngine(
            await WaitFor(app),
            "ENGINE_FAILURE",
            "SpikeForm launched and shows a status item in the menu bar, but opened no window within 10 s. An app with a Dock icon is open once its window can be read; one with none (LSUIElement, or the accessory activation policy) is open on its status item alone"
        );
    }

    [Fact]
    public async Task Keeps_the_hint_to_bring_the_app_forward_for_one_in_the_background_that_shows_only_a_status_item()
    {
        var (app, _) = FakeApp([new(130, StatusItems())]);
        var error = Assert.IsType<EngineException>(await WaitFor(app));
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Matches(
            @"shows a status item in the menu bar, but opened no window.*run with --headed for them, or set desktop\(\{ physicalInput: true \}\)\z",
            error.Message
        );
    }

    [Fact]
    public async Task Says_an_app_with_no_Dock_icon_showed_neither_a_window_nor_a_status_item()
    {
        var (app, _) = FakeApp([new(130, ListedNone())], inDock: false);
        AssertEngine(
            await WaitFor(app),
            "ENGINE_FAILURE",
            "SpikeForm launched, but showed no window and no status item in the menu bar within 10 s"
        );
    }

    [Fact]
    public async Task Says_an_app_that_lists_no_window_did_not_answer_for_its_status_items_never_that_a_window_cannot_be_read()
    {
        var (app, _) = FakeApp([new(130, StatusItemsUnread())], inDock: false);
        AssertEngine(
            await WaitFor(app),
            "ENGINE_FAILURE",
            "SpikeForm launched and listed no window, and did not answer for its status items in the menu bar within 10 s"
        );
    }

    [Fact]
    public async Task Waits_past_status_items_read_only_in_part_which_may_leave_out_every_one()
    {
        var partial = StatusItems();
        var (app, starts) = FakeApp(
            [
                new(
                    130,
                    new WindowsRead(
                        partial.Windows,
                        partial.Candidates,
                        partial.Failures,
                        partial.Screen! with
                        {
                            CutShort = true,
                            Truncated = true,
                        }
                    )
                ),
                new(130, StatusItems()),
            ],
            inDock: false
        );
        Assert.Null(await WaitFor(app));
        Assert.Equal(2, starts.Count);
    }

    [Fact]
    public async Task Says_the_app_showed_no_status_item_once_a_whole_read_finds_none_after_one_that_went_unanswered()
    {
        var (app, _) = FakeApp([new(130, StatusItemsUnread()), new(130, ListedNone())], inDock: false);
        AssertEngine(
            await WaitFor(app),
            "ENGINE_FAILURE",
            "SpikeForm launched, but showed no window and no status item in the menu bar within 10 s"
        );
    }

    [Fact]
    public async Task Still_says_a_background_app_opened_no_window_when_its_reads_list_none()
    {
        var (app, _) = FakeApp([new(130, ListedNone())]);
        var outcome = await WaitFor(app);
        var error = Assert.IsType<EngineException>(outcome);
        Assert.Equal("ENGINE_FAILURE", error.Code);
        Assert.Matches(@"opened no window.*desktop\(\{ physicalInput: true \}\)", error.Message);
    }

    [Fact]
    public async Task Reports_the_same_failure_when_the_last_read_hangs_after_starting_with_less_than_the_slowest_read_left()
    {
        // Steady 130 ms reads give the last one a 240 ms budget, and it starts 110 ms before the deadline: less than the slowest finished read, so core's ReadWindow calls a timeout there the wait ending, not a slow app.
        var reads = Enumerable
            .Repeat(new ScriptedRead(130, Unreadable()), 43)
            .Append(new ScriptedRead(60_000, Unreadable()))
            .ToList();
        var (app, starts) = FakeApp(reads);
        var outcome = await WaitFor(app);
        AssertEngine(
            outcome,
            "ENGINE_FAILURE",
            $"{Subject}: the last read listed 1 window, 1 unreadable. The window may be off screen"
        );
        Assert.Equal(240, starts[^1].BudgetMs);
    }

    [Fact]
    public async Task Does_not_count_a_read_that_failed_retryably_toward_the_slowest_finished_read()
    {
        // A read that throws inside the read itself never finished, so as in core's waits its time does not set the slowest read: the last one gets only what is left of the wait, and a timeout there is a slow read.
        var stale = new EngineException(
            "NODE_STALE",
            "snapshot: the window was replaced while it was read",
            retryable: true,
            new DriverFailure(new DriverError("STALE_REF", "the window was replaced while it was read"))
        );
        var (app, starts) = FakeApp([new(130, stale)]);
        var outcome = await WaitFor(app);
        AssertEngine(
            outcome,
            "ENGINE_FAILURE",
            $"{Subject} (a read ran out of time): the last read that finished failed with STALE_REF (the window was replaced while it was read). The window may be off screen"
        );
        Assert.Equal(110, starts[^1].BudgetMs);
    }

    [Fact]
    public async Task Reports_the_same_failure_when_the_last_read_hangs_after_starting_with_less_than_one_poll_tick_left()
    {
        // Fast 20 ms reads with the 100 ms poll start the last one 40 ms before the deadline: more than the slowest finished read, less than one poll tick, so a timeout there is the wait ending.
        var reads = Enumerable
            .Repeat(new ScriptedRead(20, Unreadable()), 83)
            .Append(new ScriptedRead(60_000, Unreadable()))
            .ToList();
        var (app, starts) = FakeApp(reads);
        var outcome = await WaitFor(app);
        AssertEngine(
            outcome,
            "ENGINE_FAILURE",
            $"{Subject}: the last read listed 1 window, 1 unreadable. The window may be off screen"
        );
        Assert.Equal(60, starts[^1].BudgetMs);
    }

    [Fact]
    public async Task Still_says_a_read_ran_out_of_time_when_no_read_finished_before_the_last_one_was_cut_off()
    {
        // Reads that fail retryably without answering leave no finished read to report: a timeout on the last one, starting 40 ms before the deadline, is not the wait ending on a read before it.
        var stale = new EngineException(
            "NODE_STALE",
            "snapshot: the window was replaced while it was read",
            retryable: true,
            new InvalidOperationException("no window could be read")
        );
        var reads = Enumerable
            .Repeat(new ScriptedRead(20, stale), 83)
            .Append(new ScriptedRead(60_000, Unreadable()))
            .ToList();
        var (app, starts) = FakeApp(reads);
        var outcome = await WaitFor(app);
        AssertEngine(
            outcome,
            "ENGINE_FAILURE",
            $"{Subject} (a read ran out of time): no read of its windows finished. The window may be off screen"
        );
        Assert.Equal(40, starts[^1].BudgetMs);
    }

    [Fact]
    public async Task Keeps_the_failure_a_read_answered_with_when_the_driver_reports_the_read_timed_out()
    {
        var answered = new EngineException(
            "OPERATION_TIMEOUT",
            "list windows: TIMEOUT from the fake",
            retryable: false,
            new DriverFailure(new DriverError("TIMEOUT", "TIMEOUT from the fake"))
        );
        var (app, _) = FakeApp([new(10, answered)]);
        var outcome = await WaitFor(app);
        AssertEngine(
            outcome,
            "ENGINE_FAILURE",
            $"{Subject} (a read ran out of time): the last read failed with TIMEOUT (TIMEOUT from the fake). The window may be off screen"
        );
    }

    [Fact]
    public async Task Opens_an_attached_copy_that_lists_no_window_at_once_on_an_empty_screen()
    {
        var (app, starts) = FakeApp([new(50, ListedNone())], attached: true);
        Assert.Null(await WaitFor(app));
        Assert.Single(starts);
    }

    [Fact]
    public async Task Opens_an_attached_copy_with_a_Dock_icon_that_shows_only_its_status_items_at_once_as_one_with_no_window()
    {
        var (app, starts) = FakeApp([new(50, StatusItems())], attached: true);
        Assert.Null(await WaitFor(app));
        Assert.Single(starts);
    }

    [Fact]
    public async Task Fails_an_attached_copy_whose_window_stays_unreadable_as_a_launch_does_naming_it_as_running()
    {
        var (app, starts) = FakeApp([new(50, Unreadable())], attached: true);
        var outcome = await WaitFor(app);
        AssertEngine(
            outcome,
            "ENGINE_FAILURE",
            "SpikeForm runs, but its window cannot be read through accessibility: the last read listed 1 window, 1 unreadable. The window may be off screen"
        );
        // The wait's own 10 s, not the open's 15 s budget.
        Assert.True(starts[^1].OffsetMs < 10_000);
    }

    [Fact]
    public async Task Says_an_attached_copy_quit_while_the_session_waited_for_its_window_not_that_it_quit_after_a_launch()
    {
        var (app, _) = FakeApp([new(50, Unreadable())], attached: true, exited: true);
        AssertEngine(await WaitFor(app), "ENGINE_FAILURE", "SpikeForm quit while the session attached to it");
    }

    [Fact]
    public async Task Fails_an_attached_copy_that_quit_while_its_windows_were_listed_rather_than_open_on_its_empty_list()
    {
        var (app, starts) = FakeApp([new(50, ListedNone())], attached: true, exited: true);
        AssertEngine(await WaitFor(app), "ENGINE_FAILURE", "SpikeForm quit while the session attached to it");
        Assert.Single(starts);
    }

    private static void AssertEngine(Exception? outcome, string code, string message)
    {
        var error = Assert.IsType<EngineException>(outcome);
        Assert.Equal(code, error.Code);
        Assert.Equal(message, error.Message);
    }

    /// <summary>A screen of a window that could be read.</summary>
    private static ProjectedScreen Screen() =>
        new()
        {
            Root = new SemanticNode(new NodeRef("root", ""), Role: "window"),
            Bindings = new Dictionary<string, NodeBinding>(),
            BindingOrder = [],
            Window = new Rect(0, 0, 800, 600),
            ViewportWidth = 800,
            ViewportHeight = 600,
            SecureRects = [],
            WindowId = "w-mine",
        };

    /// <summary>A read that listed no window and read the app's status items in the menu bar, which are in none.</summary>
    private static WindowsRead StatusItems() =>
        new(
            [],
            0,
            [],
            Screen() with
            {
                WindowId = null,
                Root = new SemanticNode(new NodeRef("root", ""), Role: "application"),
                ViewportWidth = 0,
                ViewportHeight = 0,
            }
        );

    /// <summary>The error of a read that found no window and whose status items the app did not answer for.</summary>
    private static EngineException StatusItemsUnread() =>
        new("NODE_STALE", "status items: the app did not answer in time", retryable: true, Wait.StatusItemsUnread);

    /// <summary>A read that listed one window accessibility cannot read.</summary>
    private static WindowsRead Unreadable() =>
        new(
            [
                new RawWindow
                {
                    Id = "w-mine",
                    Pid = 1,
                    Accessible = false,
                },
            ],
            1,
            []
        );

    /// <summary>A read that listed no window.</summary>
    private static WindowsRead ListedNone() => new([], 0, []);

    /// <summary>A read that listed one window and read it.</summary>
    private static WindowsRead Readable() => new([new RawWindow { Id = "w-mine", Pid = 1 }], 1, [], Screen());

    /// <summary>A launched app on scripted reads, recording the budget of each read the wait starts.</summary>
    private static (FakeLaunchedApp App, List<ReadStart> Starts) FakeApp(
        IReadOnlyList<ScriptedRead> reads,
        bool foreground = false,
        bool attached = false,
        bool exited = false,
        bool inDock = true
    )
    {
        var app = new FakeLaunchedApp(reads, foreground, attached, exited, inDock);
        return (app, app.Starts);
    }

    /// <summary>Runs the launch wait on the fake clock: null when it opens, else the error it threw.</summary>
    private static async Task<Exception?> WaitFor(FakeLaunchedApp app, int timeoutMs = 15_000)
    {
        using var source = new CancellationTokenSource();
        var operation = new DesktopOperation(OperationOrigin.Test, timeoutMs, source.Token);
        var settled = Settle(Wait.WindowReadableAsync(operation, app, app.Clock, timeoutMs));
        await app.Clock.RunAllAsync(settled);
        return await settled;
    }

    private static async Task<Exception?> Settle(Task wait)
    {
        try
        {
            await wait.ConfigureAwait(false);
            return null;
        }
        catch (Exception cause)
        {
            return cause;
        }
    }

    /// <summary>One scripted read: how long it takes, and what it answers (or throws). The last one repeats.</summary>
    private sealed record ScriptedRead(int DurationMs, object Answer);

    /// <summary>The budget and start of one read the wait made, from the wait's first read.</summary>
    private sealed record ReadStart(int BudgetMs, int OffsetMs);

    private sealed class FakeLaunchedApp(
        IReadOnlyList<ScriptedRead> reads,
        bool foreground,
        bool attached,
        bool exited,
        bool inDock
    ) : ILaunchedApp
    {
        private DateTimeOffset? _firstAt;
        private int _index;

        public ManualClock Clock { get; } = new();

        public List<ReadStart> Starts { get; } = [];

        public string App => "SpikeForm";

        public bool Foreground => foreground;

        public bool Attached => attached;

        public IReadOnlyList<int> RunningBefore { get; } = [];

        public async Task<WindowsRead> ReadAsync(TimeSpan timeout)
        {
            var budgetMs = (int)timeout.TotalMilliseconds;
            var now = Clock.GetUtcNow();
            _firstAt ??= now;
            Starts.Add(new ReadStart(budgetMs, (int)(now - _firstAt.Value).TotalMilliseconds));
            var scripted = reads[Math.Min(_index, reads.Count - 1)];
            _index++;
            // Nothing is sent once the budget is spent, as the surface's driver call refuses it.
            if (budgetMs <= 0)
            {
                throw new EngineException(
                    "OPERATION_TIMEOUT",
                    "list windows: the operation's budget ran out before it was sent",
                    retryable: false
                );
            }

            await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(scripted.DurationMs, budgetMs)), Clock);
            // A read still running when its budget runs out is cut off, as the driver's call cuts it.
            if (scripted.DurationMs > budgetMs)
            {
                throw new EngineException("OPERATION_TIMEOUT", "list windows timed out", retryable: false);
            }

            return scripted.Answer switch
            {
                Exception error => throw error,
                WindowsRead read => read,
                _ => throw new InvalidOperationException("a scripted read answers a read or an error"),
            };
        }

        public ProjectedScreen? Readable(WindowsRead read)
        {
            if (read.Screen is not null)
            {
                return read.Screen;
            }

            if (read.Candidates == 0)
            {
                return null;
            }

            throw new EngineException(
                "NODE_STALE",
                "no window of SpikeForm could be read through accessibility, or each closed while it was read",
                retryable: true
            );
        }

        public bool InDock() => inDock;

        public Task<bool> ExitedAsync() => Task.FromResult(exited);

        public bool? ScreenLocked() => false;
    }
}
