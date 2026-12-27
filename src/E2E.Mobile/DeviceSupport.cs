// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Mobile;

/// <summary>A box on the screen, in the device's logical points.</summary>
public readonly record struct Rect(double X, double Y, double Width, double Height)
{
    /// <summary>This box with the pair of flags a scroll container carries, as <see cref="ScrollBox"/>.</summary>
    public ScrollBox WithHidden(bool hiddenAbove, bool hiddenBelow) =>
        new(X, Y, Width, Height, hiddenAbove, hiddenBelow);
}

/// <summary>
/// A scroll container's box, and whether agent-device reports content hidden above or below it. Upstream's <c>ScrollBox</c>.
/// </summary>
public readonly record struct ScrollBox(
    double X,
    double Y,
    double Width,
    double Height,
    bool HiddenAbove,
    bool HiddenBelow
)
{
    public Rect Rect => new(X, Y, Width, Height);
}

/// <summary>One finger drag in logical pixels for agent-device's <c>pan</c>, with a start point and travel delta. Upstream's <c>Drag</c>.</summary>
public readonly record struct Drag(double X, double Y, double Dx, double Dy);

/// <summary>Coordinate unit for device node bounds: iOS points, Android dp, or physical pixels under <c>coordinates: 'px'</c>. Upstream's <c>BoxUnit</c>.</summary>
public enum BoxUnit
{
    Points,
    Dp,
    Px,
}

/// <summary>The logical size of the screen, in points.</summary>
public readonly record struct ViewportSize(double Width, double Height);

/// <summary>
/// The unit agent-device labels a capture's geometry with on Android: <c>dp</c> with the display density it divided by, or <c>px</c> when it read
/// none. Upstream's <c>coordinates</c> of <c>CaptureSnapshotResult</c> and <c>CaptureScreenshotResult</c>.
/// </summary>
public sealed record CoordinateLabel(string Unit, double? PixelDensity = null);

/// <summary>The screenshot fields a viewport probe and masking read off the device client's response.</summary>
public sealed record RawScreenshotResult
{
    public string? Path { get; init; }

    public double? Width { get; init; }

    public double? Height { get; init; }

    public double? LogicalWidth { get; init; }

    public double? LogicalHeight { get; init; }

    public double? PixelDensity { get; init; }

    /// <summary>The unit of the capture's geometry, when agent-device labels it (Android under dp).</summary>
    public CoordinateLabel? Coordinates { get; init; }
}

/// <summary>Shared helpers for the device engine: error constructors, filenames, PNG headers, gestures, the screen location and size.</summary>
public static partial class DeviceSupport
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];

    /// <summary>Reports one phase to a debug listener. A diagnostic callback cannot fail the action it observes, so a throw is dropped.</summary>
    internal static void ReportTiming(Action<string, double> timing, string phase, double milliseconds)
    {
        try
        {
            timing("mobile." + phase, milliseconds);
        }
        catch (Exception)
        {
            return;
        }
    }

    public static EngineException Cancelled(string text) => new(EngineErrorCodes.Cancelled, text, retryable: false);

    public static EngineException InvalidState(string text) =>
        new(EngineErrorCodes.InvalidState, text, retryable: false);

    public static EngineException NotActionable(string text) =>
        new(EngineErrorCodes.NotActionable, text, retryable: false);

    public static EngineException Unsupported(string text) =>
        new(EngineErrorCodes.UnsupportedCapability, text, retryable: false);

    /// <summary>Constrains a caller-supplied artifact label to a safe filename.</summary>
    public static string SanitizeFilename(string name)
    {
        var safe = UnsafeFilenameCharacters().Replace(name, "_");
        safe = safe.Length > 64 ? safe[..64] : safe;
        return safe.Length == 0 ? "artifact" : safe;
    }

    /// <summary>Reads the dimensions out of a PNG's IHDR chunk; null for anything else.</summary>
    public static (int Width, int Height)? ReadPngSize(ReadOnlySpan<byte> data)
    {
        if (data.Length < 24 || !data[..PngSignature.Length].SequenceEqual(PngSignature))
        {
            return null;
        }

        return (ReadBigEndian(data[16..]), ReadBigEndian(data[20..]));
    }

    /// <summary>Whether a point lies inside a rect, edges included. Upstream's <c>contains</c>.</summary>
    public static bool Contains(Rect rect, Point point) =>
        point.X >= rect.X && point.X <= rect.X + rect.Width && point.Y >= rect.Y && point.Y <= rect.Y + rect.Height;

    /// <summary>Fraction of the box inset from the edge the content scrolls in from where a drag starts. Upstream's <c>DRAG_START</c>.</summary>
    private const double DragStart = 0.25;

    /// <summary>Maximum fraction of the box one drag covers, ending 10% before the far edge. Upstream's <c>MAX_SINGLE_DRAG</c>.</summary>
    private const double MaxSingleDrag = 0.65;

    /// <summary>The slack a dp box can lose to the division from pixels, so a box ending at its container's edge still counts as at it. Upstream's <c>PX_TO_DP_ROUNDING</c>.</summary>
    private const double PxToDpRounding = 0.01;

    /// <summary>
    /// Minimum vertical distance for a centring drag, roughly 1.5x platform touch slop (11 to 12 pt on iOS, 8 dp or 21 to 28 px on
    /// Android). Shorter drags register as taps or barely move the list while still paying a full pan. Upstream's <c>MIN_CENTRING_MOVE</c>.
    /// </summary>
    private static double MinCentringMove(BoxUnit unit) =>
        unit switch
        {
            BoxUnit.Points => 16,
            BoxUnit.Dp => 12,
            _ => 32,
        };

    /// <summary>
    /// Splits a scroll of <paramref name="distance"/> of <paramref name="box"/> in <paramref name="direction"/> into equal drags, each
    /// covering at most 0.65 of the box. Upstream's <c>swipeDrags</c>.
    /// </summary>
    public static IReadOnlyList<Drag> SwipeDrags(Rect box, ScrollDirection direction, double distance)
    {
        var count = (int)Math.Ceiling(distance / MaxSingleDrag);
        var drag = DragWithin(box, direction, distance / count);
        return [.. Enumerable.Repeat(drag, count)];
    }

    /// <summary>
    /// Builds one drag that scrolls <paramref name="box"/> in <paramref name="direction"/> by <paramref name="distance"/>, matching
    /// Appium's WebDriverAgent. Scrolling down reveals content below, so the finger moves up. The drag starts a quarter in from that edge,
    /// centred on the cross axis, to stay clear of footers and tab bars. Upstream's <c>dragWithin</c>.
    /// </summary>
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

    /// <summary>
    /// Returns vertical drags to move <paramref name="rect"/> toward the middle of <paramref name="container"/>, or an empty list when the
    /// node should stay put:
    /// <list type="bullet">
    /// <item>A node already inside its container within 1 pixel stays put. A pull-to-refresh list treats a drag on its first row as a refresh,
    /// and row bounds can sit a fraction of a pixel past the top edge. A row flush with an edge that has hidden content past it still counts
    /// as clipped because agent-device clips row bounds to the screen.</item>
    /// <item>A node taller than its container moves only far enough to fill it, aligning whichever edge is closer.</item>
    /// </list>
    /// Drags are vertical only because rows in vertical lists are often off-center horizontally, and a sideways drag can trigger a row swipe
    /// action. Moves shorter than the unit's touch slop are skipped, and no move exceeds the container's height. Upstream's
    /// <c>centringDrags</c>.
    /// </summary>
    public static IReadOnlyList<Drag> CentringDrags(Rect rect, ScrollBox container, BoxUnit unit)
    {
        var top = container.Y;
        var bottom = container.Y + container.Height;
        var end = rect.Y + rect.Height;
        var cutAbove = rect.Y < top - 1 || (container.HiddenAbove && rect.Y <= top + PxToDpRounding);
        var cutBelow = end > bottom + 1 || (container.HiddenBelow && end >= bottom - PxToDpRounding);
        if (!cutAbove && !cutBelow)
        {
            return [];
        }

        var offset =
            rect.Height > container.Height
                ? Math.Max(rect.Y - top, 0) + Math.Min(end - bottom, 0)
                : rect.Y + (rect.Height / 2) - (top + (container.Height / 2));
        var direction = offset > 0 ? ScrollDirection.Down : ScrollDirection.Up;
        if (Math.Abs(offset) < MinCentringMove(unit))
        {
            return [];
        }

        return SwipeDrags(container.Rect, direction, Math.Min(Math.Abs(offset) / container.Height, 1));
    }

    /// <summary>
    /// The location a device surface reports in a snapshot: the foreground app and the screen shown,
    /// <c>&lt;app&gt; / &lt;screen title&gt;</c>. A simulator has no address bar, so this is an opaque
    /// address the harness shows to the model and the report and anchors trace replay on; it changes
    /// exactly when the app or its screen changes. It is deliberately not a URL: no scheme, no colon,
    /// so the harness never mistakes it for one and applies an origin policy to it. Null when neither
    /// the app nor a title is known.
    /// </summary>
    public static string? ScreenLocation(string? app, string? title)
    {
        var parts = new[] { app, title }
            .Select(part => part is null ? "" : Whitespace().Replace(part, " ").Trim())
            .Where(part => part.Length > 0)
            .ToList();
        return parts.Count == 0 ? null : string.Join(" / ", parts);
    }

    /// <summary>
    /// The device's logical screen size as its screenshot reports it, in points: the logical dimensions
    /// when given, else the pixel dimensions over the density. Null when the response carries neither.
    /// </summary>
    public static ViewportSize? LogicalScreenSize(RawScreenshotResult result)
    {
        ViewportSize? logical =
            result.LogicalWidth is { } logicalWidth && result.LogicalHeight is { } logicalHeight
                ? new ViewportSize(logicalWidth, logicalHeight)
            : result is { Width: { } width, Height: { } height, PixelDensity: > 0 and var density }
                ? new ViewportSize(width / density, height / density)
            : null;
        return logical is { Width: > 0, Height: > 0 } ? logical : null;
    }

    private static int ReadBigEndian(ReadOnlySpan<byte> data) =>
        (data[0] << 24) | (data[1] << 16) | (data[2] << 8) | data[3];

    [GeneratedRegex("[^A-Za-z0-9._-]")]
    private static partial Regex UnsafeFilenameCharacters();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}

/// <summary>
/// One operation's budget, which the harness's token does not enforce: an input's <c>actionTimeout</c>, or the <c>timeout</c> a
/// locate gets. Every device command the operation sends runs under it: the inputs through <see cref="SendAsync{T}"/>, the
/// snapshots through <see cref="ReadAsync{T}(Func{CancellationToken, Task{T}}, CancellationToken)"/>. Upstream's <c>InputBudget</c> in <c>support.ts</c>.
/// </summary>
/// <remarks>
/// <paramref name="track"/> keeps the device command itself in flight, past a timeout that abandons it, until it settles. The
/// callers' own tracking settles with the race, so this is the registration the next attempt waits on. Upstream's <c>track</c>
/// returns the promise it is given; the port's registers the task and the budget keeps its own reference, so it returns nothing.
/// <paramref name="signal"/> is the cancellation of the whole operation, shared by every input it sends (upstream's <c>signal</c>). An input that
/// takes it is cancelled when the operation is, and when its wait for an answer expires.
/// <paramref name="timeoutSignal"/> is .NET-only: <see cref="OperationContext.TimeoutSignal"/>, cancelled when <paramref name="signal"/> ended because the
/// operation's budget ran out (upstream tells it by the abort reason of <c>signal</c>), so a read that ended with it is a timeout, not a cancel.
/// Its <paramref name="time"/> is the .NET stand-in for the fake timers upstream's tests install (<c>vi.useFakeTimers()</c>): the budget and the wait for an answer both run on it, so a test drives them without real time.
/// </remarks>
internal sealed class InputBudget(
    string label,
    TimeSpan timeout,
    Action<Task> track,
    TimeProvider? time = null,
    CancellationToken signal = default,
    Action<string, double>? timing = null,
    CancellationToken timeoutSignal = default,
    Action? mutated = null
)
{
    /// <summary>The least time an input gets to answer once sent, however little budget was left: a tap that lands is then not reported as cut off.</summary>
    private static readonly TimeSpan MinAnswer = TimeSpan.FromMilliseconds(250);

    /// <summary>.NET-only: the token that cancels when the operation's budget ran out, as opposed to its caller stopping it.</summary>
    public CancellationToken TimeoutSignal => timeoutSignal;

    /// <summary>Whether an input of this operation went out, so a timeout after it may have landed.</summary>
    public bool Sent => _sent;

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly long _startedAt = (time ?? TimeProvider.System).GetTimestamp();
    private bool _sent;
    private TimeSpan? _firstSendReserve;
    private Func<Exception>? _firstSendFailure;

    /// <summary>
    /// Runs one step that may send an input. A failure <paramref name="refused"/> says reached nothing leaves <see cref="Sent"/>
    /// as it was before the step. Upstream's <c>attempt</c>.
    /// </summary>
    public async Task AttemptAsync(Func<Task> run, Func<Exception, bool> refused)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(refused);
        var previous = _sent;
        try
        {
            await run().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            if (refused(error))
            {
                _sent = previous;
            }

            throw;
        }
    }

    /// <summary>
    /// Reserves <paramref name="ms"/> of the budget for the first send of a covered retry, so a retry whose capture left too little
    /// time for another attempt as slow as the one that timed out fails with <paramref name="failure"/> instead of sending. Upstream's
    /// <c>reserveFirstSend</c>.
    /// </summary>
    public void ReserveFirstSend(TimeSpan ms, Func<Exception> failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        _firstSendReserve = ms;
        _firstSendFailure = failure;
    }

    /// <summary>
    /// Sends a press request. It receives the operation's cancellation and is cancelled when this wait expires, including its
    /// existing acknowledgement allowance. Upstream's <c>press</c>.
    /// </summary>
    public Task<JsonNode?> PressAsync(IDeviceClient client, JsonObject? options)
    {
        ArgumentNullException.ThrowIfNull(client);
        return SendAsync(
            token => client.CallAsync(DeviceMethods.InteractionsPress, options, token),
            CancellationToken.None
        );
    }

    /// <summary>
    /// Sends one input with what is left of the budget. With none left it sends nothing: <c>OPERATION_TIMEOUT</c>, or
    /// <c>ACTION_MAY_HAVE_COMMITTED</c> once an earlier input of this operation went out. An input whose hold or typing
    /// delays (<paramref name="minimum"/>) consume the remaining budget would be cut off mid-action, so it is refused
    /// unsent. An input that does not answer in time may have landed, so it is <c>ACTION_MAY_HAVE_COMMITTED</c> and the
    /// runner never repeats it.
    /// </summary>
    public Task<T> SendAsync<T>(
        Func<CancellationToken, Task<T>> dispatch,
        CancellationToken cancellationToken,
        TimeSpan? minimum = null
    ) => SendCoreAsync(dispatch, cancellationToken, minimum, "input");

    /// <summary>One swipe command, including a timed pan or a batch of drags toward an edge. Upstream's <c>swipe</c>.</summary>
    public Task<T> SwipeAsync<T>(
        Func<CancellationToken, Task<T>> dispatch,
        CancellationToken cancellationToken,
        TimeSpan? minimum = null
    ) => SendCoreAsync(dispatch, cancellationToken, minimum, "swipe");

    private async Task<T> SendCoreAsync<T>(
        Func<CancellationToken, Task<T>> dispatch,
        CancellationToken cancellationToken,
        TimeSpan? minimum,
        string kind
    )
    {
        ArgumentNullException.ThrowIfNull(dispatch);
        var remaining = Remaining;
        if (remaining <= TimeSpan.Zero)
        {
            throw Spent();
        }

        if (!_sent && _firstSendReserve is { } reserve && (minimum ?? TimeSpan.Zero) + reserve >= remaining)
        {
            throw _firstSendFailure!();
        }

        if (minimum is { } held && held >= remaining)
        {
            var left =
                $"needs more than {(long)held.TotalMilliseconds} ms, but only {Math.Floor(remaining.TotalMilliseconds)} ms of its timeout are left";
            throw _sent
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

        using var caller = CancellationTokenSource.CreateLinkedTokenSource(signal, cancellationToken);
        using var deadline = new CancellationTokenSource();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(signal, cancellationToken, deadline.Token);
        var pending = dispatch(request.Token);
        track(pending);
        Observe(kind, pending);
        mutated?.Invoke();

        // An input counts as sent only once its command was dispatched, so one that throws first is not.
        var sentBefore = _sent;
        _sent = true;
        try
        {
            return await pending
                .WaitAsync(Bound(remaining > MinAnswer ? remaining : MinAnswer), _time, caller.Token)
                .ConfigureAwait(false);
        }
        catch (Exception cause)
            when (cause is AgentDeviceError error && error.Details?.GetValueOrDefault("dispatched") is "no")
        {
            // A refusal that proved nothing was dispatched withdraws the input, as upstream's send does.
            _sent = sentBefore;
            throw;
        }
        catch (Exception ex) when (!pending.IsCompleted && ex is TimeoutException or OperationCanceledException)
        {
            // The abandoned command may still fail later; nothing is left to read it.
            _ = pending.ContinueWith(
                static abandoned => abandoned.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default
            );

            // The request is cancelled before it is let go of: the wait's own registration on the caller's token can run first, and
            // leaving disposes the linked source, so the request would never see the cancel.
            await deadline.CancelAsync().ConfigureAwait(false);
            if (ex is TimeoutException)
            {
                throw MaybeCommitted();
            }

            // An input the operation's own budget cancelled may have landed, as one that ran out of time; a caller's cancel stays a cancel.
            if (Timing.CallAborted(signal, timeoutSignal, label).Code == EngineErrorCodes.OperationTimeout)
            {
                throw MaybeCommitted();
            }

            throw;
        }
    }

    /// <summary>
    /// Reads a failure once the operation's own budget ran out: a cancellation with no input sent is <c>OPERATION_TIMEOUT</c>, and one
    /// after input went out is <c>ACTION_MAY_HAVE_COMMITTED</c>; any other failure passes through. Upstream's <c>settle</c>.
    /// </summary>
    public Exception Settle(Exception cause, bool mutated = false)
    {
        ArgumentNullException.ThrowIfNull(cause);
        if (!signal.IsCancellationRequested || !timeoutSignal.IsCancellationRequested)
        {
            return cause;
        }

        if (
            cause is not OperationCanceledException
            && cause is not EngineException { Code: EngineErrorCodes.Cancelled or EngineErrorCodes.OperationTimeout }
        )
        {
            return cause;
        }

        return _sent || mutated
            ? MaybeCommitted()
            : new EngineException(
                EngineErrorCodes.OperationTimeout,
                $"{label} timed out before it was sent",
                retryable: false,
                cause
            );
    }

    /// <summary>
    /// Reports how long <paramref name="pending"/> took under <c>mobile.{phase}</c>. It observes the command without awaiting it, so timing
    /// cannot change an input's deadline or hide a device failure, and a listener that throws never fails the action it observes.
    /// Upstream's <c>timed</c> in <c>surface.ts</c>.
    /// </summary>
    private void Observe(string phase, Task pending)
    {
        if (timing is null)
        {
            return;
        }

        var started = _time.GetTimestamp();
        _ = pending.ContinueWith(
            _ =>
            {
                DeviceSupport.ReportTiming(timing, phase, _time.GetElapsedTime(started).TotalMilliseconds);
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
    }

    /// <summary>The budget left, zero or less once it is spent. Upstream's <c>remainingMs</c>.</summary>
    public TimeSpan Remaining =>
        timeout == Timeout.InfiniteTimeSpan ? TimeSpan.MaxValue : timeout - _time.GetElapsedTime(_startedAt);

    /// <summary>What a wait is bounded by: the budget left, or nothing for an infinite timeout (.NET-only: upstream's budgets are numbers of milliseconds).</summary>
    private TimeSpan Bound(TimeSpan remaining) =>
        timeout == Timeout.InfiniteTimeSpan ? Timeout.InfiniteTimeSpan : remaining;

    /// <summary>
    /// Runs one device read with what is left of the budget. With none left it reads nothing. A read that does not answer in time is
    /// <c>OPERATION_TIMEOUT</c>, or <c>ACTION_MAY_HAVE_COMMITTED</c> once an input of this operation went out, so the runner never
    /// repeats that input. Upstream's <c>read</c>.
    /// </summary>
    public Task<T> ReadAsync<T>(Func<Task<T>> dispatch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dispatch);
        return ReadAsync(_ => dispatch(), cancellationToken);
    }

    /// <summary>
    /// <see cref="ReadAsync{T}(Func{Task{T}}, CancellationToken)"/> for a command that takes the request's token: it is cancelled with the
    /// operation, and when this wait expires, so a stalled command is aborted rather than left to hold the session. Upstream's <c>read</c>.
    /// </summary>
    public async Task<T> ReadAsync<T>(Func<CancellationToken, Task<T>> dispatch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(dispatch);
        var remaining = Remaining;
        if (remaining <= TimeSpan.Zero)
        {
            throw Spent();
        }

        using var deadline = new CancellationTokenSource();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(signal, cancellationToken, deadline.Token);
        var pending = dispatch(request.Token);
        track(pending);
        try
        {
            return await pending.WaitAsync(Bound(remaining), _time, cancellationToken).ConfigureAwait(false);
        }
        catch (EngineException cancelled)
            when (cancelled.Code == EngineErrorCodes.Cancelled
                && pending.IsCompleted
                && Timing.CallAborted(signal, timeoutSignal, label).Code == EngineErrorCodes.OperationTimeout
            )
        {
            // The command itself ended as cancelled, but the operation's own budget did it: a timeout (upstream's `callAborted`).
            throw _sent
                ? MaybeCommitted()
                : new EngineException(
                    EngineErrorCodes.OperationTimeout,
                    $"{label} timed out before the device answered",
                    retryable: false
                );
        }
        catch (Exception ex) when (!pending.IsCompleted && ex is TimeoutException or OperationCanceledException)
        {
            // The abandoned command may still fail later; nothing is left to read it.
            _ = pending.ContinueWith(
                static abandoned => abandoned.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default
            );

            // Aborted before it is let go of, so the stalled request ends (upstream's `deadline.abort()`).
            await deadline.CancelAsync().ConfigureAwait(false);
            if (ex is TimeoutException)
            {
                throw _sent
                    ? MaybeCommitted()
                    : new EngineException(
                        EngineErrorCodes.OperationTimeout,
                        $"{label} timed out before the device answered",
                        retryable: false
                    );
            }

            // A read the operation's own budget cancelled (upstream's `callAborted`) timed out; one the caller cancelled is a cancel.
            if (Timing.CallAborted(signal, timeoutSignal, label).Code == EngineErrorCodes.OperationTimeout)
            {
                throw _sent
                    ? MaybeCommitted()
                    : new EngineException(
                        EngineErrorCodes.OperationTimeout,
                        $"{label} timed out before the device answered",
                        retryable: false
                    );
            }

            // A read the caller cancelled is a cancel, as the command itself reports it.
            throw new EngineException(EngineErrorCodes.Cancelled, $"{label} cancelled", retryable: false, ex);
        }
    }

    /// <summary>The failure of a command the spent budget did not send.</summary>
    private EngineException Spent() =>
        _sent
            ? MaybeCommitted()
            : new EngineException(
                EngineErrorCodes.OperationTimeout,
                $"{label} timed out before it was sent",
                retryable: false
            );

    private EngineException MaybeCommitted() =>
        new(
            EngineErrorCodes.ActionMayHaveCommitted,
            $"{label} timed out before the device answered; its input may have been dispatched",
            retryable: false,
            new EngineException(EngineErrorCodes.OperationTimeout, $"{label} timed out", retryable: false)
        );
}
