// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.MobileExperimental.Core;

// Telling when one element on the screen has stopped moving, and whether a tap reaches it. Upstream's `settle.rs`.

internal enum PlacementKind
{
    /// <summary>It moved, or was read only once so far.</summary>
    Moving,

    /// <summary>It holds still, but its center is off the screen or it has no size, so no tap reaches it.</summary>
    OutOfReach,

    /// <summary>It holds still, but it is disabled, or a tap at its center reaches something else.</summary>
    Blocked,
    Still,
}

/// <summary>Upstream's <c>Placement</c>: <see cref="Reach"/> goes with a blocked one, <see cref="Rect"/> with a still one.</summary>
internal readonly record struct Placement(PlacementKind Kind, Reach Reach = Reach.Open, Rect Rect = default)
{
    public static Placement Moving { get; } = new(PlacementKind.Moving);

    public static Placement OutOfReach { get; } = new(PlacementKind.OutOfReach);

    public static Placement Blocked(Reach reach) => new(PlacementKind.Blocked, reach);

    public static Placement Still(Rect rect) => new(PlacementKind.Still, Rect: rect);
}

/// <summary>Whether a tap at an element's center would act on that element.</summary>
internal enum Reach
{
    Open,
    Disabled,
    Covered,

    /// <summary>The app drops every touch for now, as while a screen comes in.</summary>
    Dropped,
}

/// <summary>One read of an element: where it is, and whether a tap there is one on it.</summary>
internal readonly record struct Seen(Rect Rect, Reach Reach)
{
    public static Seen From(RawNode node) =>
        new(
            node.Rect,
            !node.Enabled ? Reach.Disabled
                : !node.Hittable ? Reach.Covered
                : Reach.Open
        );
}

/// <summary>
/// Decides whether an element holds still, from repeated reads of its bounds. A tree can list a control while it still slides
/// in from off the screen, and a tap at that point misses it.
/// </summary>
internal sealed class BoundsTracker(ViewportSize viewport)
{
    private (Rect Rect, TimeSpan Since)? _first;
    private TimeSpan? _coastsUntil;

    /// <summary>
    /// For an element that a fling may have set in motion, until <paramref name="end"/> at the latest. A list slows down until it
    /// moves less than the drift allowed between two reads, and a touch then still only stops it.
    /// </summary>
    public static BoundsTracker AfterFling(ViewportSize viewport, TimeSpan end) => new(viewport) { _coastsUntil = end };

    /// <summary>
    /// Takes the next read, which took from <paramref name="began"/> to <paramref name="ended"/>. Bounds are still once two reads
    /// <see cref="Settle.BoundsGap"/> apart agree, or after one read of a screen that <paramref name="screenStill"/> says has
    /// settled. Pass null when the element was not there.
    /// </summary>
    public Placement Observe(Seen? seen, TimeSpan began, TimeSpan ended, bool screenStill)
    {
        if (seen is not { } read || read.Reach == Reach.Dropped)
        {
            _first = null;
            return seen is { } dropped ? Placement.Blocked(dropped.Reach) : Placement.Moving;
        }

        var (rect, reach) = read;
        var coasts = _coastsUntil is { } end && began < end;
        TimeSpan since;
        if (_first is { } first && (first.Rect == rect || (!coasts && Settle.InPlace(first.Rect, rect))))
        {
            since = first.Since;
        }
        else
        {
            _first = (rect, ended);
            since = ended;
        }

        if (!screenStill && began - since < (coasts ? Settle.FlingGap : Settle.BoundsGap))
        {
            return Placement.Moving;
        }

        if (rect.IsEmpty || !viewport.Contains(rect.Center()))
        {
            return Placement.OutOfReach;
        }

        return reach == Reach.Open ? Placement.Still(rect) : Placement.Blocked(reach);
    }
}

internal static class Settle
{
    /// <summary>The least time between two reads of an element that prove it stopped: two frames at 60 Hz. Closer reads can see one frame twice.</summary>
    public static readonly TimeSpan BoundsGap = TimeSpan.FromMilliseconds(32);

    /// <summary>The same after a fling. The row of an iPad's list that comes to rest moves by a pixel every 50 ms at the end.</summary>
    internal static readonly TimeSpan FlingGap = TimeSpan.FromMilliseconds(100);

    /// <summary>How far an element may drift between two reads and still count as in place, in the session's unit.</summary>
    private const double BoundsDrift = 0.5;

    /// <summary>Whether two reads of an element's bounds agree.</summary>
    public static bool InPlace(Rect a, Rect b) =>
        Math.Abs(a.X - b.X) <= BoundsDrift
        && Math.Abs(a.Y - b.Y) <= BoundsDrift
        && Math.Abs(a.Width - b.Width) <= BoundsDrift
        && Math.Abs(a.Height - b.Height) <= BoundsDrift;

    /// <summary>
    /// Reads an element's bounds until they hold still, and answers where a tap reaches it. One that never holds still, or holds
    /// still out of reach, disabled, or covered, is <c>ELEMENT_NOT_ACTIONABLE</c> when the call runs out of time; one that is not
    /// there is <c>ELEMENT_NOT_FOUND</c>.
    /// </summary>
    public static Rect WaitUntilInPlace(BoundsTracker tracker, Call call, Func<Seen?> read)
    {
        var hasRead = false;
        Seen? last = null;
        while (true)
        {
            var began = Call.Now;
            Seen? seen;
            try
            {
                seen = read();
            }
            // Most of the wait is spent in here, and what was seen last says why the element took no tap.
            catch (DriverFailureException failure) when (hasRead && failure.Failure.Code == DriverErrorCode.Timeout)
            {
                throw GaveUp(failure, last, tracker.Observe(last, began, began, screenStill: true), call);
            }

            (hasRead, last) = (true, seen);
            var ended = Call.Now;
            var placement = tracker.Observe(seen, began, ended, screenStill: false);
            if (placement.Kind == PlacementKind.Still)
            {
                return placement.Rect;
            }

            try
            {
                call.Wait(BoundsGap - (Call.Now - ended));
            }
            catch (DriverFailureException failure)
            {
                throw GaveUp(failure, seen, placement, call);
            }
        }
    }

    public static DriverFailure Covered(Call call) =>
        new DriverFailure(DriverErrorCode.ElementNotActionable, $"{call.Label}: something covers the element").WithHint(
            "answer the alert or close what is over it first"
        );

    /// <summary>Why an element took no tap by the time the call ran out, from what was seen of it last.</summary>
    private static DriverFailureException GaveUp(
        DriverFailureException failure,
        Seen? seen,
        Placement placement,
        Call call
    )
    {
        if (failure.Failure.Code != DriverErrorCode.Timeout)
        {
            return failure;
        }

        if (seen is null)
        {
            return new DriverFailureException(
                new DriverFailure(DriverErrorCode.ElementNotFound, $"{call.Label}: the element is gone from the screen")
            );
        }

        if (placement.Kind == PlacementKind.Blocked && placement.Reach is Reach.Open or Reach.Covered)
        {
            return new DriverFailureException(Covered(call));
        }

        var why = placement switch
        {
            { Kind: PlacementKind.OutOfReach } => "the element is off the screen",
            { Kind: PlacementKind.Blocked, Reach: Reach.Disabled } => "the element is disabled",
            { Kind: PlacementKind.Blocked } => "the app takes no touches while its screen changes",
            _ => "the element never stopped moving",
        };
        return new DriverFailureException(
            new DriverFailure(DriverErrorCode.ElementNotActionable, $"{call.Label}: {why}")
        );
    }
}
