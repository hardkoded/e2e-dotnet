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

    /// <summary>One read of the app's windows, with <paramref name="timeout"/> shared by its calls.</summary>
    Task<WindowsRead> ReadAsync(TimeSpan timeout);

    /// <summary>The screen of a read; throws the retryable <c>NODE_STALE</c> of one that found windows and could read none.</summary>
    ProjectedScreen? Readable(WindowsRead read);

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

    /// <summary>
    /// Waits until the launched app's window can be read: a window exists soon after the launch, but its accessibility element can arrive a moment
    /// later, and an observation then would show the agent an empty screen. A window that stays unreadable for <c>LaunchReadyMs</c> fails the open:
    /// every later step would only time out on an empty screen. The last read gets as long as the slowest finished read, within the operation's
    /// budget, as in core's waits, so a read that runs out of time was slow, not one the wait ended mid-read. Any other failure of a read is
    /// reported as it is. An app in the background is never brought forward: one that opens no window there (a document-based app opens its first
    /// one only when it comes forward) fails the open, and needs <c>physicalInput</c>. Upstream's <c>windowReadable</c>.
    /// </summary>
    public static async Task WindowReadableAsync(
        DesktopOperation operation,
        ILaunchedApp launched,
        TimeProvider? clock = null
    )
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(launched);
        clock ??= TimeProvider.System;
        var app = launched.App;
        var operationMs = operation.TimeoutMs;
        var budgetBound = operationMs < LaunchReadyMs;
        var startedAt = clock.GetUtcNow();
        var deadline = new Deadline(startedAt + TimeSpan.FromMilliseconds(Math.Min(operationMs, LaunchReadyMs)));
        // No read runs past the operation's own deadline: the extra time a last read gets comes from the operation's budget, never beyond it.
        var reads = new ReadWindow(deadline, clock, new Deadline(startedAt + TimeSpan.FromMilliseconds(operationMs)));
        var sawWindow = false;
        // Whether a read finished and listed no window of the app: only that shows it opened none. A read that ran out of time saw nothing.
        var listedNone = false;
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
                throw new EngineException(EngineErrorCodes.Cancelled, $"opening {app} was cancelled", retryable: false);
            }

            ProjectedScreen? screen = null;
            WindowsRead? current = null;
            try
            {
                // Each read may run until the wait's deadline plus the slowest finished read, capped by the operation's deadline, so a slow last read still finishes.
                current = await reads.ReadAsync(timeout => launched.ReadAsync(timeout)).ConfigureAwait(false);
                lastRead = current;
                lastFailure = null;
                screen = launched.Readable(current);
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
                        && reads.CutOff(cause);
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

                if (stale)
                {
                    sawWindow = true;
                }
            }

            // A window whose root the app did not answer for is there but not readable yet, which is what this wait is for.
            if (screen is not null && !screen.RootUnread)
            {
                return;
            }

            if (screen is not null)
            {
                sawWindow = true;
            }
            else if (current is not null)
            {
                listedNone = true;
            }

            // An app that quit (or crashed) on its own never shows a window.
            if (await launched.ExitedAsync().ConfigureAwait(false))
            {
                throw new EngineException(
                    EngineErrorCodes.EngineFailure,
                    $"{app} quit right after it launched, before it showed a window",
                    retryable: false
                );
            }

            var pause = TimeSpan.FromMilliseconds(LaunchOwnership.LaunchPollMs);
            var left = deadline.Remaining(clock.GetUtcNow());
            await SleepAsync(pause < left ? pause : left, clock, operation.Signal).ConfigureAwait(false);
        }

        // The open's own budget ran out first: that is a timeout, not a window that cannot be read.
        if (budgetBound)
        {
            throw new EngineException(
                EngineErrorCodes.OperationTimeout,
                $"{app} launched, but the open ran out of time before its window could be read",
                retryable: false
            );
        }

        // A locked screen hides every window from accessibility: neither read tells it from an app with no window, so macOS is asked.
        if (launched.ScreenLocked() == true)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"{app} launched, but the Mac's screen is locked, so no window can be read through accessibility; unlock it and run again",
                retryable: false
            );
        }

        if (!sawWindow && listedNone && !launched.Foreground)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"{app} launched in the background and opened no window. Some apps, such as document-based ones, show a window only once they come forward; run with --headed for them, or set desktop({{ physicalInput: true }})",
                retryable: false
            );
        }

        // In the foreground there is no background to blame: the app listed no window at all.
        if (!sawWindow && listedNone)
        {
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"{app} launched, but listed no window within {LaunchReadyMs / 1000} s: it may open none (a menu-bar app) or take longer to show its first window",
                retryable: false
            );
        }

        throw new EngineException(
            EngineErrorCodes.EngineFailure,
            $"{app} launched, but its window cannot be read through accessibility{(timedOut ? " (a read ran out of time)" : "")}: {LaunchReport.DescribeLastRead(lastRead, lastFailure, cutOff)}. The window may be off screen",
            retryable: false
        );
    }

    /// <summary>Waits <paramref name="delay"/> on <paramref name="clock"/>, or until the token is cancelled, whichever is first; neither throws. Upstream's <c>sleep</c>.</summary>
    private static async Task SleepAsync(TimeSpan delay, TimeProvider clock, CancellationToken signal)
    {
        if (delay <= TimeSpan.Zero || signal.IsCancellationRequested)
        {
            return;
        }

        try
        {
            await Task.Delay(delay, clock, signal).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // A cancelled wait ends at once, as upstream's does: the caller reads the signal.
        }
    }
}
