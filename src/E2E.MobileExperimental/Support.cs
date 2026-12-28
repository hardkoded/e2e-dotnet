// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;
using E2E.Engine;
using E2E.MobileExperimental.Core;
using Point = E2E.MobileExperimental.Core.Point;
using Rect = E2E.MobileExperimental.Core.Rect;
using ViewportSize = E2E.MobileExperimental.Core.ViewportSize;

namespace E2E.MobileExperimental;

/// <summary>
/// A scroll container, and whether it has content past its top and bottom edges. <c>Hittable</c> is whether a touch reaches
/// it, which <c>nodes.ts</c> reports beside the box.
/// </summary>
internal sealed record ScrollBox(Rect Rect, bool HiddenAbove, bool HiddenBelow, bool Hittable = false);

/// <summary>One drag: where the finger goes down, and how far it moves.</summary>
internal readonly record struct Drag(double X, double Y, double Dx, double Dy);

/// <summary>The unit a box is measured in.</summary>
internal enum BoxUnit
{
    Points,
    Dp,
    Px,
}

/// <summary>
/// Upstream's <c>support.ts</c>. Its <c>Operation</c> is <see cref="EngineCall"/>, of which only the timeout and the signal are
/// read.
/// </summary>
internal static partial class Support
{
    /// <summary>Upstream's <c>DRAG_START</c>.</summary>
    private const double DragStart = 0.25;

    /// <summary>Upstream's <c>MAX_SINGLE_DRAG</c>.</summary>
    private const double MaxSingleDrag = 0.65;

    /// <summary>Upstream's <c>PX_TO_DP_ROUNDING</c>.</summary>
    private const double PxToDpRounding = 0.01;

    /// <summary>A call whose <see cref="DriverCall.TimeoutMs"/> is what is left of the operation when it is read.</summary>
    public static DriverCall BoundedCall(EngineCall operation, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return new LeftDriverCall(Milliseconds(operation.Timeout), operation.Signal, time ?? TimeProvider.System);
    }

    /// <summary>
    /// .NET-only: <paramref name="operation"/> with only what is left of its budget at <paramref name="endsAt"/>.
    /// <see cref="EngineCall.Timeout"/> is fixed where upstream's bounded call reads what is left each time.
    /// </summary>
    public static EngineCall Within(EngineCall operation, DateTimeOffset endsAt, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var left = endsAt - (time ?? TimeProvider.System).GetUtcNow();
        return operation with { Timeout = left > TimeSpan.FromMilliseconds(1) ? left : TimeSpan.FromMilliseconds(1) };
    }

    /// <summary>
    /// .NET-only: a timeout as the number of milliseconds upstream passes, with <see cref="Timeout.InfiniteTimeSpan"/> as its
    /// <c>Infinity</c>.
    /// </summary>
    public static double Milliseconds(TimeSpan timeout) =>
        timeout == Timeout.InfiniteTimeSpan ? double.PositiveInfinity : timeout.TotalMilliseconds;

    /// <summary>.NET-only: what a wait of <paramref name="ms"/> is bounded by; a timer takes no infinite or oversized number.</summary>
    public static TimeSpan Wait(double ms) =>
        ms > int.MaxValue ? Timeout.InfiniteTimeSpan : TimeSpan.FromMilliseconds(Math.Max(ms, 0));

    public static bool MeasuresInDp(MobileOptions options) =>
        options.Platform == Platform.Android && options.Coordinates != AndroidCoordinates.Px;

    public static ViewportSize ShownViewport(ViewportSize size, Platform platform) =>
        platform == Platform.Android
            ? new ViewportSize(
                Math.Round(size.Width, MidpointRounding.AwayFromZero),
                Math.Round(size.Height, MidpointRounding.AwayFromZero)
            )
            : size;

    /// <summary>Whether a point lies inside a rect, edges included.</summary>
    public static bool Contains(Rect rect, Point point) =>
        point.X >= rect.X && point.X <= rect.X + rect.Width && point.Y >= rect.Y && point.Y <= rect.Y + rect.Height;

    public static Point CentreOf(Rect rect) => rect.Center();

    public static bool SameRect(Rect? a, Rect? b) =>
        a is { } left
        && b is { } right
        && Math.Abs(left.X - right.X) < 1
        && Math.Abs(left.Y - right.Y) < 1
        && Math.Abs(left.Width - right.Width) < 1
        && Math.Abs(left.Height - right.Height) < 1;

    public static EngineException InvalidState(string text) =>
        new(EngineErrorCodes.InvalidState, text, retryable: false);

    public static EngineException NotActionable(string text) =>
        new(EngineErrorCodes.NotActionable, text, retryable: false);

    public static string UnderKeyboard(string what) =>
        $"{what} is under the soft keyboard; dismiss it first with screen.keyboard.dismiss(). Nothing was sent.";

    public static EngineException Unsupported(string text) =>
        new(EngineErrorCodes.UnsupportedCapability, text, retryable: false);

    public static IReadOnlyList<Drag> SwipeDrags(Rect box, ScrollDirection direction, double distance)
    {
        var count = (int)Math.Ceiling(distance / MaxSingleDrag);
        var drag = DragWithin(box, direction, distance / count);
        return [.. Enumerable.Repeat(drag, count)];
    }

    public static Drag DragWithin(Rect box, ScrollDirection direction, double distance)
    {
        var vertical = direction is ScrollDirection.Up or ScrollDirection.Down;
        var extent = vertical ? box.Height : box.Width;
        var sign = direction is ScrollDirection.Down or ScrollDirection.Right ? -1 : 1;
        var start = (vertical ? box.Y : box.X) + (extent * (sign < 0 ? 1 - DragStart : DragStart));
        var travel = sign * extent * distance;
        return vertical
            ? new Drag(box.X + (box.Width / 2), start, 0, travel)
            : new Drag(start, box.Y + (box.Height / 2), travel, 0);
    }

    public static IReadOnlyList<Drag> CentringDrags(Rect rect, ScrollBox container, BoxUnit unit, bool covered = false)
    {
        ArgumentNullException.ThrowIfNull(container);
        var box = container.Rect;
        var top = box.Y;
        var bottom = box.Y + box.Height;
        var end = rect.Y + rect.Height;
        var cutAbove = rect.Y < top - 1 || (container.HiddenAbove && rect.Y <= top + PxToDpRounding);
        var cutBelow = end > bottom + 1 || (container.HiddenBelow && end >= bottom - PxToDpRounding);
        if (!covered && !cutAbove && !cutBelow)
        {
            return [];
        }

        var offset =
            rect.Height > box.Height
                ? Math.Max(rect.Y - top, 0) + Math.Min(end - bottom, 0)
                : rect.Y + (rect.Height / 2) - (top + (box.Height / 2));
        var direction = offset > 0 ? ScrollDirection.Down : ScrollDirection.Up;
        if (Math.Abs(offset) < MinCentringMove(unit))
        {
            return [];
        }

        return SwipeDrags(box, direction, Math.Min(Math.Abs(offset) / box.Height, 1));
    }

    public static string? ScreenLocation(string? app, string? title)
    {
        var parts = new[] { app, title }
            .Select(part => part is null ? "" : Whitespace().Replace(part, " ").Trim())
            .Where(part => part.Length > 0)
            .ToList();
        return parts.Count == 0 ? null : string.Join(" / ", parts);
    }

    /// <summary>Waits, and returns early, without throwing, when <paramref name="signal"/> is cancelled.</summary>
    public static async Task Sleep(double ms, CancellationToken signal, TimeProvider? time = null) =>
        await Task.Delay(Wait(ms), time ?? TimeProvider.System, signal)
            .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

    /// <summary>Upstream's <c>MIN_CENTRING_MOVE</c>.</summary>
    private static double MinCentringMove(BoxUnit unit) =>
        unit switch
        {
            BoxUnit.Points => 16,
            BoxUnit.Dp => 12,
            _ => 32,
        };

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    private sealed record LeftDriverCall : DriverCall
    {
        private readonly TimeProvider _time;
        private readonly long _startedAt;
        private readonly double _budgetMs;

        public LeftDriverCall(double budgetMs, CancellationToken signal, TimeProvider time)
            : base(budgetMs, signal)
        {
            _budgetMs = budgetMs;
            _time = time;
            _startedAt = time.GetTimestamp();
        }

        public override double TimeoutMs => Math.Max(1, _budgetMs - _time.GetElapsedTime(_startedAt).TotalMilliseconds);
    }
}

/// <summary>
/// One action's deadline, across every command it sends: a read or an input that does not answer in time is reported as timed out,
/// or as possibly committed once an input went out. Upstream's <c>InputBudget</c>.
/// </summary>
/// <remarks>
/// <paramref name="track"/> takes each command with its kind (<c>read</c>, <c>input</c>, <c>swipe</c>), so one a timeout abandons is
/// still waited for. <paramref name="signal"/> is the cancellation of the whole operation. <paramref name="timeoutSignal"/> is
/// .NET-only: it is cancelled when <paramref name="signal"/> ended because the operation's budget ran out, which upstream reads from
/// the abort reason. <paramref name="time"/> is the .NET stand-in for upstream's fake timers.
/// </remarks>
internal sealed class InputBudget(
    string label,
    TimeSpan timeout,
    Action<Task, string> track,
    CancellationToken signal = default,
    CancellationToken timeoutSignal = default,
    TimeProvider? time = null
)
{
    /// <summary>Upstream's <c>MIN_ANSWER_MS</c>.</summary>
    private const double MinAnswerMs = 250;

    /// <summary>Upstream's <c>ANSWER_MARGIN_MS</c>.</summary>
    private const double AnswerMarginMs = 50;

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly long _startedAt = (time ?? TimeProvider.System).GetTimestamp();

    public bool HasSent { get; private set; }

    public double RemainingMs => Support.Milliseconds(timeout) - _time.GetElapsedTime(_startedAt).TotalMilliseconds;

    public Task<T> Swipe<T>(Func<DriverCall, Task<Envelope<T>>> dispatch, double holdMs = 0) =>
        Send(dispatch, holdMs, "swipe");

    public async Task<T> Send<T>(
        Func<DriverCall, Task<Envelope<T>>> dispatch,
        double minimumMs = 0,
        string kind = "input"
    )
    {
        ArgumentNullException.ThrowIfNull(dispatch);
        var remaining = RemainingMs;
        if (remaining <= 0)
        {
            throw Spent();
        }

        var timeoutMs = AnswerWithin(remaining);
        if (minimumMs >= timeoutMs)
        {
            var left = string.Create(
                CultureInfo.InvariantCulture,
                $"needs more than {minimumMs} ms, but only {Math.Floor(timeoutMs)} ms of its timeout are left"
            );
            throw HasSent
                ? new EngineException(
                    EngineErrorCodes.ActionMayHaveCommitted,
                    $"{label} sent partial input, and the next part {left}. Raise the timeout.",
                    retryable: false,
                    new EngineException(EngineErrorCodes.OperationTimeout, $"{label} {left}", retryable: false)
                )
                : new EngineException(
                    EngineErrorCodes.NotActionable,
                    $"{label} {left}. Raise the timeout.",
                    retryable: false
                );
        }

        var answerMs = Math.Max(remaining, MinAnswerMs);
        using var deadline = new CancellationTokenSource();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(signal, deadline.Token);
        var sentBefore = HasSent;
        var asked = dispatch(new DriverCall(timeoutMs, request.Token));

        // Marked before the answer is read: a refusal that reached nothing takes the mark back.
        HasSent = true;
        var pending = Answer(asked, sentBefore);
        track(pending, kind);
        return await Within(pending, answerMs, deadline, MaybeCommitted).ConfigureAwait(false);
    }

    public async Task<T> Read<T>(Func<DriverCall, Task<Envelope<T>>> dispatch)
    {
        ArgumentNullException.ThrowIfNull(dispatch);
        var remaining = RemainingMs;
        if (remaining <= 0)
        {
            throw Spent();
        }

        using var deadline = new CancellationTokenSource();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(signal, deadline.Token);
        var pending = ReadAnswer(dispatch(new DriverCall(AnswerWithin(remaining), request.Token)));
        track(pending, "read");
        return await Within(pending, remaining, deadline, () =>
                HasSent
                    ? MaybeCommitted()
                    : new EngineException(
                        EngineErrorCodes.OperationTimeout,
                        $"{label} timed out before the device answered",
                        retryable: false
                    )
            )
            .ConfigureAwait(false);
    }

    /// <summary>Reads a failure once the operation's own budget ran out; any other failure passes through.</summary>
    public Exception Settle(Exception cause, bool mutated = false)
    {
        ArgumentNullException.ThrowIfNull(cause);
        if (!signal.IsCancellationRequested || !timeoutSignal.IsCancellationRequested || !IsCancellation(cause))
        {
            return cause;
        }

        return HasSent || mutated
            ? MaybeCommitted()
            : new EngineException(
                EngineErrorCodes.OperationTimeout,
                $"{label} timed out before it was sent",
                retryable: false,
                cause
            );
    }

    private static double AnswerWithin(double remainingMs) =>
        Math.Max(1, remainingMs - Math.Min(AnswerMarginMs, remainingMs / 4));

    private static bool IsCancellation(Exception cause) =>
        cause
            is OperationCanceledException
                or EngineException { Code: EngineErrorCodes.Cancelled or EngineErrorCodes.OperationTimeout };

    private async Task<T> Answer<T>(Task<Envelope<T>> asked, bool sentBefore)
    {
        try
        {
            return Errors.Answered(await asked.ConfigureAwait(false));
        }
        catch (Exception cause)
        {
            if (Errors.DriverFailureOf(cause) is { Delivered: false })
            {
                HasSent = sentBefore;
            }

            if (sentBefore && AfterInput(cause) is var after && !ReferenceEquals(after, cause))
            {
                throw after;
            }

            throw;
        }
    }

    private async Task<T> ReadAnswer<T>(Task<Envelope<T>> asked)
    {
        try
        {
            return Errors.Answered(await asked.ConfigureAwait(false));
        }
        catch (Exception cause)
        {
            if (HasSent && AfterInput(cause) is var after && !ReferenceEquals(after, cause))
            {
                throw after;
            }

            throw;
        }
    }

    // Upstream's `withTimeout`: the command is cancelled when its wait expires, and its late failure is absorbed.
    private async Task<T> Within<T>(
        Task<T> pending,
        double ms,
        CancellationTokenSource deadline,
        Func<Exception> onTimeout
    )
    {
        try
        {
            return await pending.WaitAsync(Support.Wait(ms), _time).ConfigureAwait(false);
        }
        // The wait's own timeout, not one the command failed with: its answer may have arrived since the timer fired.
        catch (TimeoutException timedOut) when (pending.Exception?.InnerException != timedOut)
        {
            _ = pending.ContinueWith(
                static abandoned => abandoned.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default
            );
            await deadline.CancelAsync().ConfigureAwait(false);
            throw onTimeout();
        }
    }

    private Exception Spent() =>
        HasSent
            ? MaybeCommitted()
            : new EngineException(
                EngineErrorCodes.OperationTimeout,
                $"{label} timed out before it was sent",
                retryable: false
            );

    private Exception AfterInput(Exception cause) =>
        Errors.DriverFailureOf(cause)?.Code == DriverErrorCode.Timeout ? MaybeCommitted(cause) : cause;

    private EngineException MaybeCommitted() => MaybeCommitted(null);

    private EngineException MaybeCommitted(Exception? cause) =>
        new(
            EngineErrorCodes.ActionMayHaveCommitted,
            $"{label} timed out before the device answered; its input may have been dispatched",
            retryable: false,
            cause is null
                ? new EngineException(EngineErrorCodes.OperationTimeout, $"{label} timed out", retryable: false)
                : new EngineException(EngineErrorCodes.OperationTimeout, $"{label} timed out", retryable: false, cause)
        );
}
