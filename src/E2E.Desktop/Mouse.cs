// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Desktop;

/// <summary>A physical mouse button, as the drivers know it. Rust's <c>MouseButton</c> (<c>mouse.rs</c>).</summary>
internal enum MouseButton
{
    Left,
    Right,
    Middle,
}

/// <summary>One held button of a holder, with the event number its press carried. Rust's <c>HeldButton</c>.</summary>
internal readonly record struct HeldButton(MouseButton Button, long EventNumber);

/// <summary>Per-holder mouse state across the process. Rust's <c>MouseTracker</c>. Not thread safe: reached through <see cref="Mouse.WithTracker{T}"/>.</summary>
internal sealed class MouseTracker
{
    private readonly Dictionary<uint, HolderState> _holders = [];
    private long _nextEventNumber = 1;

    private sealed class HolderState
    {
        public List<HeldButton> Held { get; } = [];

        public (double X, double Y)? LastPoint { get; set; }
    }

    /// <summary>Whether <paramref name="holder"/> currently holds <paramref name="button"/> down.</summary>
    public bool IsHeld(uint holder, MouseButton button) => HeldButtonOf(holder, button) is not null;

    /// <summary>The held entry for <paramref name="button"/>, if <paramref name="holder"/> holds it down. Rust's <c>held_button</c>.</summary>
    public HeldButton? HeldButtonOf(uint holder, MouseButton button)
    {
        if (!_holders.TryGetValue(holder, out var state))
        {
            return null;
        }

        var index = state.Held.FindIndex(entry => entry.Button == button);
        return index < 0 ? null : state.Held[index];
    }

    /// <summary>The most recently pressed button of <paramref name="holder"/>, which determines the drag event type on macOS.</summary>
    public HeldButton? ActiveDrag(uint holder) =>
        _holders.TryGetValue(holder, out var state) && state.Held.Count > 0 ? state.Held[^1] : null;

    /// <summary>The last screen coordinates posted for <paramref name="holder"/>, if any.</summary>
    public (double X, double Y)? LastPoint(uint holder) =>
        _holders.TryGetValue(holder, out var state) ? state.LastPoint : null;

    /// <summary>Updates the last screen coordinates posted for <paramref name="holder"/>.</summary>
    public void SetLastPoint(uint holder, (double X, double Y) point) => State(holder).LastPoint = point;

    /// <summary>A fresh monotonic event number for a down, dragged, and up sequence.</summary>
    public long AllocEventNumber()
    {
        var number = _nextEventNumber;
        _nextEventNumber = _nextEventNumber == long.MaxValue ? 1 : _nextEventNumber + 1;
        return number;
    }

    /// <summary>Records that <paramref name="holder"/> pressed <paramref name="button"/> at <paramref name="point"/>.</summary>
    public void Press(uint holder, MouseButton button, long eventNumber, (double X, double Y) point)
    {
        var state = State(holder);
        state.Held.RemoveAll(entry => entry.Button == button);
        state.Held.Add(new HeldButton(button, eventNumber));
        state.LastPoint = point;
    }

    /// <summary>Removes <paramref name="button"/> from the holder's held set and updates the last point when <paramref name="point"/> is given.</summary>
    public HeldButton? ReleaseOne(uint holder, MouseButton button, (double X, double Y)? point)
    {
        if (HeldButtonOf(holder, button) is not { } removed)
        {
            return null;
        }

        var state = _holders[holder];
        state.Held.Remove(removed);
        state.LastPoint = point ?? state.LastPoint;
        return removed;
    }

    /// <summary>Every button still held by <paramref name="holder"/> in reverse press order, alongside its last point.</summary>
    public (IReadOnlyList<HeldButton> Held, (double X, double Y)? LastPoint) HeldAll(uint holder)
    {
        if (!_holders.TryGetValue(holder, out var state))
        {
            return ([], null);
        }

        var held = state.Held.ToList();
        held.Reverse();
        return (held, state.LastPoint);
    }

    /// <summary>Drops the holder's entry once its cleanup is finished.</summary>
    public void ClearHolder(uint holder) => _holders.Remove(holder);

    private HolderState State(uint holder)
    {
        if (!_holders.TryGetValue(holder, out var state))
        {
            _holders[holder] = state = new HolderState();
        }

        return state;
    }
}

/// <summary>
/// Physical mouse button state and move interpolation shared by the macOS and Windows drivers. Each desktop surface names itself
/// with a holder id (from <c>inputId</c>): <c>mouseDown</c> records the button, its event number, and the last point posted;
/// <c>mouseMove</c> reads whether the holder has a button down to choose between moves and drags; <c>releasePointer</c> releases
/// every button the holder still has down, so the host's mouse button never stays stuck. Rust's <c>mouse.rs</c>.
/// </summary>
internal static class Mouse
{
    /// <summary>The most steps a <c>mouseMove</c> takes. Rust's <c>MAX_STEPS</c>.</summary>
    public const int MaxSteps = 1_000;

    private static readonly Lock s_lock = new();
    private static readonly MouseTracker s_tracker = new();

    /// <summary>
    /// Runs <paramref name="work"/> with the process-wide tracker to itself, so a last cancel check, a button post, and the state
    /// change happen together against a concurrent release. Rust's <c>with_tracker</c>.
    /// </summary>
    public static T WithTracker<T>(Func<MouseTracker, T> work)
    {
        lock (s_lock)
        {
            return work(s_tracker);
        }
    }

    public static bool IsHeld(uint holder, MouseButton button) =>
        WithTracker(tracker => tracker.IsHeld(holder, button));

    /// <summary>The holder's active drag button and last screen point, read together. Rust's <c>snapshot</c>.</summary>
    public static (HeldButton? Drag, (double X, double Y)? LastPoint) Snapshot(uint holder) =>
        WithTracker(tracker => (tracker.ActiveDrag(holder), tracker.LastPoint(holder)));

    /// <summary>A button by the name the engine gives it. Rust's <c>MouseButton::parse</c>.</summary>
    public static MouseButton ParseButton(string name) =>
        name switch
        {
            "left" => MouseButton.Left,
            "right" => MouseButton.Right,
            "middle" => MouseButton.Middle,
            _ => throw Failure.Refused(
                Codes.InvalidArgs,
                $"unknown mouse button \"{name}\"; expected left, right, or middle"
            ),
        };

    /// <summary>The button's name, for messages. Rust's <c>as_str</c>.</summary>
    public static string NameOf(MouseButton button) =>
        button switch
        {
            MouseButton.Left => "left",
            MouseButton.Right => "right",
            _ => "middle",
        };

    /// <summary>A coordinate pair held to finite numbers. Rust's <c>finite_point</c>.</summary>
    public static (double X, double Y) FinitePoint(double x, double y) =>
        double.IsFinite(x) && double.IsFinite(y)
            ? (x, y)
            : throw Failure.Refused(Codes.InvalidArgs, "mouse coordinates must be finite numbers");

    /// <summary>
    /// The points from <paramref name="from"/> to <paramref name="to"/>. With no <paramref name="steps"/>, one, except while
    /// dragging from a known point more than half a point away: 2 to 10 then, so drag recognizers see the motion. With no
    /// <paramref name="from"/> (the holder's first move), only the destination, so a move never sweeps in from wherever the host
    /// cursor sat.
    /// </summary>
    public static IReadOnlyList<(double X, double Y)> Waypoints(
        (double X, double Y)? from,
        (double X, double Y) to,
        int? steps,
        bool dragging
    )
    {
        var count = 1;
        if (steps is { } asked)
        {
            count = asked switch
            {
                < 1 => throw Failure.Refused(Codes.InvalidArgs, "steps must be at least 1"),
                > MaxSteps => throw Failure.Refused(Codes.InvalidArgs, $"steps must be at most {MaxSteps}"),
                _ => asked,
            };
        }
        else if (dragging && from is { } origin)
        {
            var distance = double.Hypot(to.X - origin.X, to.Y - origin.Y);
            count = distance > 0.5 ? Math.Clamp((int)Math.Ceiling(distance / 15.0), 2, 10) : 1;
        }

        if (from is not { } start || count <= 1)
        {
            return [to];
        }

        var points = new List<(double X, double Y)>(count);
        for (var step = 1; step < count; step++)
        {
            var ratio = step / (double)count;
            points.Add((start.X + ((to.X - start.X) * ratio), start.Y + ((to.Y - start.Y) * ratio)));
        }

        points.Add(to);
        return points;
    }
}
