// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Desktop;

/// <summary>What the launch wait asks of the surface that launched the app. Upstream's <c>LaunchedApp</c>.</summary>
internal interface ILaunchedApp
{
    string App { get; }

    /// <summary>Whether the app was launched in the foreground.</summary>
    bool Foreground { get; }

    /// <summary>Whether the app is a copy the user already ran, which an <c>e2e mcp</c> session attached to instead of launching one.</summary>
    bool Attached { get; }

    /// <summary>The copies of the app that ran before the launch.</summary>
    IReadOnlyList<int> RunningBefore { get; }

    /// <summary>One read of the app's windows, with <paramref name="timeout"/> shared by its calls.</summary>
    Task<WindowsRead> ReadAsync(TimeSpan timeout);

    /// <summary>The screen of a read; throws the retryable <c>NODE_STALE</c> of one that found windows and could read none, and <c>LockedScreen</c> on a locked screen.</summary>
    ProjectedScreen? Readable(WindowsRead read);

    /// <summary>
    /// Whether the app shows in the Dock. One that does not, such as a menu bar app, may never open a window, so its status items alone are a
    /// screen to open on. Upstream's <c>inDock</c>.
    /// </summary>
    bool InDock();

    /// <summary>Whether the launched process is gone, which the surface has then forgotten.</summary>
    Task<bool> ExitedAsync();

    bool? ScreenLocked();
}

/// <summary>The launch wait of the desktop surface. Upstream's <c>launch-wait.ts</c>.</summary>
internal static class LaunchWait
{
    /// <summary>How long a launch waits for its process, and then for the app's window to become readable, before it reports why it did not. Upstream's <c>LAUNCH_READY_MS</c>.</summary>
    public const int LaunchReadyMs = 10_000;

    /// <summary>The cause of a read of an app that quit since it launched. Upstream's <c>QUIT</c>.</summary>
    public static readonly Exception Quit = new InvalidOperationException("the app quit");

    /// <summary>The cause of a read that found no window and whose status items the app did not answer for. Upstream's <c>STATUS_ITEMS_UNREAD</c>.</summary>
    public static readonly Exception StatusItemsUnread = new InvalidOperationException(
        "the status items could not be read"
    );

    /// <summary>
    /// Waits until the launched app's window can be read: a window exists soon after the launch, but its accessibility element can arrive a moment
    /// later, and an observation then would show the agent an empty screen. A window that stays unreadable for <c>LaunchReadyMs</c> fails the open:
    /// every later step would only time out on an empty screen. The last read gets as long as the slowest finished read, within the operation's
    /// budget, as in core's waits, so a read that runs out of time was slow, not one the wait ended mid-read. Any other failure of a read is
    /// reported as it is. An app in the background is never brought forward: one that opens no window there (a document-based app opens its first
    /// one only when it comes forward) fails the open, and needs <c>physicalInput</c>. An app with no Dock icon is open once its status items can be read: it may never open a window. One with a Dock icon still waits for its window, which can come a moment after its status item. A copy the session attached to has no window to wait for: with none open it opens with no window, as after a test closes its last one, and one it has must be readable as a launched app's must. Upstream's <c>windowReadable</c>.
    /// </summary>
    public static async Task WindowReadableAsync(
        DesktopOperation operation,
        ILaunchedApp launched,
        TimeProvider? clock = null,
        int? operationMs = null
    )
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(launched);
        clock ??= TimeProvider.System;
        var app = launched.App;
        var opened = launched.Attached ? "runs" : "launched";
        // .NET-only: the operation counts its budget down on the real clock, so a test on a fake clock hands the budget in.
        var budgetMs = operationMs ?? operation.TimeoutMs;
        var budgetBound = budgetMs < LaunchReadyMs;
        var startedAt = clock.GetUtcNow();
        var deadline = new Deadline(startedAt + TimeSpan.FromMilliseconds(Math.Min(budgetMs, LaunchReadyMs)));
        // No read runs past the operation's own deadline: the extra time a last read gets comes from the operation's budget, never beyond it.
        var reads = new ReadWindow(deadline, clock, new Deadline(startedAt + TimeSpan.FromMilliseconds(budgetMs)));
        var sawWindow = false;
        // Whether a read found the app's status items and no window.
        var sawStatusItems = false;
        // Whether a read finished and listed no window of the app: only that shows it opened none. A read that ran out of time saw nothing.
        var listedNone = false;
        var itemsUnread = false;
        var timedOut = false;
        // Whether the read that ran out of time gave no answer, so the last one is a read before it.
        var cutOff = false;
        // What the newest read that finished came to, for the error of a window that never became readable: a read, or the failure a read answered with.
        WindowsRead? lastRead = null;
        DriverFailure? lastFailure = null;
        while (!deadline.Expired(clock.GetUtcNow()))
        {
            if (operation.Signal.IsCancellationRequested)
            {
                // The call's own budget ending it is a timeout (upstream's `callAborted`), the caller stopping it a cancel.
                throw Timing.CallAborted(operation.Signal, operation.TimeoutSignal, $"opening {app}").Code
                == EngineErrorCodes.OperationTimeout
                    ? new EngineException(
                        EngineErrorCodes.OperationTimeout,
                        $"opening {app} timed out",
                        retryable: false
                    )
                    : new EngineException(EngineErrorCodes.Cancelled, $"opening {app} was cancelled", retryable: false);
            }

            ProjectedScreen? screen = null;
            // Whether this read finished and the app showed no window to read: its status items alone are none.
            var noWindow = false;
            WindowsRead? current = null;
            try
            {
                // Each read may run until the wait's deadline plus the slowest finished read, capped by the operation's deadline, so a slow last read still finishes.
                current = await reads.ReadAsync(timeout => launched.ReadAsync(timeout)).ConfigureAwait(false);
                lastRead = current;
                lastFailure = null;
                screen = launched.Readable(current);
                noWindow = screen?.WindowId is null;
            }
            catch (EngineException cause)
            {
                var answered = cause.InnerException as DriverFailure;
                if (current is null && answered is not null)
                {
                    lastRead = null;
                    lastFailure = answered;
                }

                // The last read ran out of budget: the window never became readable in time.
                if (cause.Code == EngineErrorCodes.OperationTimeout)
                {
                    // A read that started with less than one poll tick, or the slowest finished read, of the wait left and that gave no answer timed out because the wait did, not because the app stopped answering: the read before it stays the last one reported. A read that started with more and still timed out was slower than every finished read.
                    var waitEnded =
                        current is null
                        && answered is null
                        && (lastRead is not null || lastFailure is not null)
                        && reads.CutOff();
                    timedOut = !waitEnded;
                    // A read the deadline cut off answered nothing, so the newest read that finished stays the one reported.
                    cutOff = current is null && answered is null && !waitEnded;
                    break;
                }

                // A window not readable yet, or one replaced while it was read, is what this wait looks at below; so is an app that quit.
                var stale = cause.Code == EngineErrorCodes.NodeStale && cause.Retryable;
                if (!(stale || ReferenceEquals(cause.InnerException, Quit)))
                {
                    throw;
                }

                // Status items the app did not answer for, with no window listed, are no window that cannot be read.
                if (ReferenceEquals(cause.InnerException, StatusItemsUnread))
                {
                    itemsUnread = true;
                }
                else if (stale)
                {
                    sawWindow = true;
                }
            }

            // A read that finished says anew whether the status items went unread.
            if (current is not null)
            {
                itemsUnread = false;
            }

            if (screen is not null && screen.WindowId is null)
            {
                // A screen with no window is the app's status items alone: all there is to wait for in an app with no Dock icon.
                // A read of them cut short may have left out every one: no screen to open on yet.
                if (!launched.InDock() && screen.CutShort)
                {
                    itemsUnread = true;
                }
                else if (!launched.InDock())
                {
                    return;
                }
                else
                {
                    sawStatusItems = listedNone = true;
                }
            }
            else if (screen is not null)
            {
                // A window whose root the app did not answer for is there but not readable yet, which is what this wait is for.
                if (!screen.RootUnread)
                {
                    return;
                }

                sawWindow = true;
            }
            else if (current is not null)
            {
                listedNone = true;
            }

            // An app that quit (or crashed) on its own never shows a window.
            if (await launched.ExitedAsync().ConfigureAwait(false))
            {
                var quit = launched.Attached
                    ? $"{app} quit while the session attached to it"
                    : $"{app} quit right after it launched, before it showed a window{LaunchReport.HandOffClause(": ", launched.RunningBefore)}";
                throw new EngineException(EngineErrorCodes.EngineFailure, quit, retryable: false);
            }

            // Only once the copy still runs: one that quit during the read lists no window too, and is no empty screen.
            if (launched.Attached && noWindow)
            {
                return;
            }

            var left = (int)Math.Ceiling(deadline.Remaining(clock.GetUtcNow()).TotalMilliseconds);
            await LaunchOwnership
                .SleepAsync(Math.Min(LaunchOwnership.LaunchPollMs, left), operation.Signal, clock)
                .ConfigureAwait(false);
        }

        // The open's own budget ran out first: that is a timeout, not a window that cannot be read.
        if (budgetBound)
        {
            throw new EngineException(
                EngineErrorCodes.OperationTimeout,
                $"{app} {opened}, but the open ran out of time before its window could be read",
                retryable: false
            );
        }

        // The surface's read refuses a locked screen, but a read that ran out of time never got that far, so macOS is asked.
        if (launched.ScreenLocked() == true)
        {
            throw DesktopWindows.LockedScreen(app);
        }

        if (!sawWindow && itemsUnread && !sawStatusItems)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"{app} {opened} and listed no window, and did not answer for its status items in the menu bar within {LaunchReadyMs / 1000} s",
                retryable: false
            );
        }

        if (!sawWindow && listedNone)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                OpenedNoWindow(app, sawStatusItems, launched.InDock(), launched.Foreground),
                retryable: false
            );
        }

        throw new EngineException(
            EngineErrorCodes.EngineFailure,
            $"{app} {opened}, but its window cannot be read through accessibility{(timedOut ? " (a read ran out of time)" : "")}: {LaunchReport.DescribeLastRead(lastRead, lastFailure, cutOff)}. The window may be off screen",
            retryable: false
        );
    }

    /// <summary>Why an app that launched and listed no window is not open, from what the wait saw of it. Upstream's <c>openedNoWindow</c>.</summary>
    private static string OpenedNoWindow(string app, bool statusItems, bool inDock, bool foreground)
    {
        var within = $"within {LaunchReadyMs / 1000} s";
        if (!inDock)
        {
            return $"{app} launched, but showed no window and no status item in the menu bar {within}";
        }

        // An app in the background is never brought forward, and some open their first window only there.
        const string Forward =
            "Some apps, such as document-based ones, show a window only once they come forward; run with --headed for them, or set desktop({ physicalInput: true })";
        if (statusItems)
        {
            return $"{app} launched and shows a status item in the menu bar, but opened no window {within}. An app with a Dock icon is open once its window can be read; one with none (LSUIElement, or the accessory activation policy) is open on its status item alone{(foreground ? "" : $". {Forward}")}";
        }

        if (!foreground)
        {
            return $"{app} launched in the background and opened no window. {Forward}";
        }

        // In the foreground there is no background to blame: the app listed no window at all.
        return $"{app} launched, but listed no window {within}: it may open none or take longer to show its first window";
    }

    /// <summary>
    /// The reads of one launch wait. Each read runs until the wait's deadline plus the longest read the wait has finished, capped by
    /// <c>cap</c> (the open's own deadline), so a slow last read still finishes. Reads past the deadline share that extra time instead of
    /// each getting it again. Upstream's private <c>ReadWindow</c> in <c>launch-wait.ts</c>: unlike core's, a read that failed retryably
    /// did not finish, so its time does not set the longest read.
    /// </summary>
    private sealed class ReadWindow
    {
        private readonly TimeProvider _clock;
        private readonly Deadline _deadline;
        private readonly Deadline _cap;
        private TimeSpan _slowest = TimeSpan.Zero;
        private TimeSpan _lastStartedWith = TimeSpan.MaxValue;

        public ReadWindow(Deadline deadline, TimeProvider clock, Deadline cap)
        {
            _deadline = deadline;
            _clock = clock;
            _cap = cap;
        }

        /// <summary>Runs one read on the budget left, never under 1 ms, timing it when it answers.</summary>
        public async Task<T> ReadAsync<T>(Func<TimeSpan, Task<T>> call)
        {
            var startedAt = _clock.GetUtcNow();
            _lastStartedWith = _deadline.Remaining(startedAt);
            var left = _deadline.EndsAt + _slowest - startedAt;
            var capped = _cap.Remaining(startedAt);
            var budget = capped < left ? capped : left;
            var least = TimeSpan.FromMilliseconds(1);
            var timeout =
                budget > Time.Unbounded ? Time.Unbounded
                : budget > least ? budget
                : least;
            var value = await call(timeout).ConfigureAwait(false);
            var took = _clock.GetUtcNow() - startedAt;
            if (took > _slowest)
            {
                _slowest = took;
            }

            return value;
        }

        /// <summary>
        /// Whether the latest read's timeout is the deadline cutting it off: it started with less than one poll tick, or the longest read
        /// this wait finished, of the deadline left. A read that started with more and still timed out hung.
        /// </summary>
        public bool CutOff()
        {
            var tick = TimeSpan.FromMilliseconds(LaunchOwnership.LaunchPollMs);
            return _lastStartedWith < (tick > _slowest ? tick : _slowest);
        }
    }
}
