// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;

namespace E2E.Desktop.Win;

/// <summary>
/// The window a point at a screen position was taken in; <paramref name="Sheet"/> is the sheet or dialog it was taken on.
/// </summary>
/// <param name="Pid">The process.</param>
/// <param name="Window">The window's id.</param>
/// <param name="Sheet">The dialog the point was taken on.</param>
/// <param name="Content">The point is on content with no ref: a click there must still hit no control.</param>
internal sealed record PointTarget(int Pid, uint Window, Sheet Sheet, bool Content);

/// <summary>The dialog a point was taken on, which only matters on macOS: on Windows a dialog is a window of its own, so the window under the point already tells the two apart.</summary>
internal enum Sheet
{
    None,
    Any,
}

/// <content>The real pointer: a double click or a hover on a control, and a tap, double tap, secondary tap, or hover at a point, which must still be the target window's when each click goes. Rust's <c>win/actions/pointer.rs</c>.</content>
internal static unsafe partial class Actions
{
    /// <summary>The control types a click acts on, whatever patterns the control offers.</summary>
    private static readonly int[] s_pressedTypes =
    [
        UiaIds.Button,
        UiaIds.CheckBox,
        UiaIds.ComboBox,
        UiaIds.Edit,
        UiaIds.Hyperlink,
        UiaIds.ListItem,
        UiaIds.MenuItem,
        UiaIds.RadioButton,
        UiaIds.Slider,
        UiaIds.Spinner,
        UiaIds.SplitButton,
        UiaIds.TabItem,
        UiaIds.TreeItem,
    ];

    /// <summary>The real pointer at the center of a control: a double click or a hover, which no pattern stands for.</summary>
    private static void PointerOn(Entry entry, Pointer kind, Guard guard)
    {
        var (x, y) = WindowList.Center(
            Bounds(entry.Element) ?? throw Failure.Refused(Codes.ActionFailed, "the control has no place on screen")
        );
        Point(x, y, kind, guard, new PointTarget(entry.Pid, entry.Home.Window!.Value, Sheet.None, false));
    }

    /// <summary>Physical pointer input at a point on screen. With <paramref name="target"/>, the window the point was taken in is brought forward first, and no click goes once another window covers the point.</summary>
    public static void PointerAt(double x, double y, string kind, uint? inputId, Instant deadline, PointTarget? target)
    {
        using var guard = new Guard(inputId, deadline);
        Point(x, y, Input.ParsePointer(kind), guard, target);
    }

    private static void Point(double x, double y, Pointer kind, Guard guard, PointTarget? target)
    {
        nint window = 0;
        if (target is not null)
        {
            window = WindowList.Find(target.Pid, target.Window);
            guard.Go("point");
            BringForward(window, guard);
            // Windows reports the window in front before it shows above the window that was there: the point is given
            // a moment to become its own before the check below refuses it.
            Until(Instant.Min(Instant.Now + TimeSpan.FromMilliseconds(500), guard.Deadline), () =>
            {
                try
                {
                    Over(x, y, target, window);
                    return true;
                }
                catch (Failure)
                {
                    return false;
                }
            });
        }

        // The point must still be the target window's, and the run still going, when the pointer moves there; and, when
        // each click goes, the pointer still there, since the user may have moved it. The move reached the app, so a
        // click that fails after it fails as delivered.
        void Still()
        {
            if (target is not null)
            {
                Covered(x, y, kind, target, window);
            }

            guard.Go("point");
        }

        Still();
        Input.MoveTo(x, y);
        void Ready()
        {
            if (target is not null)
            {
                Covered(x, y, kind, target, window);
            }

            Input.CursorAt(x, y);
            guard.Go("point");
        }

        try
        {
            Input.Click(kind, Ready);
        }
        catch (Failure failure)
        {
            throw failure.Delivered();
        }
    }

    /// <summary>Fails, sending nothing, unless the window under a point is the target's (<see cref="Over"/>); and, for a point on content with no ref, unless no control is under it, read or not.</summary>
    private static void Covered(double x, double y, Pointer kind, PointTarget target, nint window)
    {
        // UI Automation can wait on the app, so the window under the point is read after it.
        if (target.Content && kind != Pointer.Hover)
        {
            ContentFree(() => ControlAt(x, y));
        }

        Over(x, y, target, window);
    }

    /// <summary>Whether a click on content may go, by what the element under the point read as: not when a control is there, and not when it could not be read, since one may be there.</summary>
    internal static void ContentFree(Func<bool> control)
    {
        if (control())
        {
            throw Failure.Refused(Codes.ActionFailed, "a control is now under the point");
        }
    }

    private static NativePoint PointOf(double x, double y) =>
        new((int)Math.Round(x, MidpointRounding.AwayFromZero), (int)Math.Round(y, MidpointRounding.AwayFromZero));

    /// <summary>Fails, sending nothing, unless the window under a point is the target's: the window itself, one it owns, or a popup that shows over it.</summary>
    private static void Over(double x, double y, PointTarget target, nint window)
    {
        var root = WindowList.Root(Native.WindowFromPoint(PointOf(x, y)));
        // A popup of the app takes the click only when it shows over this window, as the snapshot the point came from
        // read it, even when this window owns it: one over another window of the app is no part of this one.
        var ours =
            root == window
            || (
                WindowList.Transient(root)
                    ? WindowList.OwnerPid(root) == target.Pid && WindowList.PopupOf(root, window)
                    : WindowList.RootOwner(root) == window
            );
        if (!ours)
        {
            throw Failure.Refused(Codes.ActionFailed, "another window is over the point");
        }
    }

    /// <summary>Whether the element under a point may take a press of its own (<see cref="TakesPress"/>). An element that cannot be read may be one, so it fails (<see cref="Unread"/>), as on macOS.</summary>
    private static bool ControlAt(double x, double y)
    {
        try
        {
            var element = Uia.Automation().ElementFromPoint(PointOf(x, y));
            int[] patterns =
            [
                UiaIds.IsInvokePatternAvailable,
                UiaIds.IsTogglePatternAvailable,
                UiaIds.IsSelectionItemPatternAvailable,
                UiaIds.IsExpandCollapsePatternAvailable,
            ];
            return TakesPress(patterns.Select(property => Uia.Current(element, property).AsBool() ?? false), () =>
                Uia.Current(element, UiaIds.ControlType).AsInt()
            );
        }
        catch (ComError error)
        {
            throw Unread(error.Code, error.Message);
        }
    }

    /// <summary>
    /// Whether an element takes a press of its own: it offers one of the patterns <paramref name="offers"/> reads in turn (Invoke,
    /// Toggle, SelectionItem, or ExpandCollapse, whatever its role), or its control type is one a click acts on
    /// (<see cref="s_pressedTypes"/>). Each read goes to the app, so the reads stop at the first that answers; one that fails,
    /// fails. A control UI Automation's proxies serve may offer none of those patterns: a Windows Forms combo box offers no
    /// ExpandCollapse, yet a click on it opens its list. This is wider than the controls the snapshot gives a ref for a press, on
    /// purpose: a click this lets through could press one.
    /// </summary>
    internal static bool TakesPress(IEnumerable<bool> offers, Func<int?> controlType)
    {
        foreach (var offered in offers)
        {
            if (offered)
            {
                return true;
            }
        }

        return controlType() is { } type && s_pressedTypes.Contains(type);
    }

    /// <summary>The refusal for an element under the point that could not be read: retryable <c>APP_UNRESPONSIVE</c> when the app did not answer in time, else <c>ACTION_FAILED</c>. Nothing was sent either way.</summary>
    internal static Failure Unread(int code, string message) =>
        Uia.Stalled(code)
            ? Hang.Unresponsive("the app did not answer what is under the point, so no click was sent")
            : Failure.Refused(
                Codes.ActionFailed,
                $"what is under the point could not be read, so no click was sent: {message}"
            );

    /// <summary>Checks during a drag that the point lies on a window of the target's app, not of another.</summary>
    private static void AppOver(double x, double y, PointTarget target)
    {
        var root = WindowList.Root(Native.WindowFromPoint(PointOf(x, y)));
        if (WindowList.OwnerPid(root) != target.Pid)
        {
            throw Failure.Refused(Codes.ActionFailed, "another app's window is over the point");
        }
    }

    /// <summary>Gives a window just brought forward a moment to own the point, as <see cref="Point"/> does.</summary>
    private static void AwaitOver(double x, double y, PointTarget target, nint window, Guard guard) =>
        Until(Instant.Min(Instant.Now + TimeSpan.FromMilliseconds(500), guard.Deadline), () =>
        {
            try
            {
                Over(x, y, target, window);
                return true;
            }
            catch (Failure)
            {
                return false;
            }
        });

    /// <summary>Moves the real pointer to a point on screen, interpolating steps while dragging or when <paramref name="steps"/> is given.</summary>
    public static void MouseMove(
        double x,
        double y,
        int? steps,
        uint holder,
        uint? inputId,
        Instant deadline,
        PointTarget? target
    )
    {
        var to = Mouse.FinitePoint(x, y);
        using var guard = new Guard(inputId, deadline);
        var (drag, from) = Mouse.Snapshot(holder);
        var points = Mouse.Waypoints(from, to, steps, drag is not null);
        nint window = 0;
        if (target is not null)
        {
            window = WindowList.Find(target.Pid, target.Window);
            guard.Go("mouse move");
            if (drag is null)
            {
                BringForward(window, guard);
                AwaitOver(to.X, to.Y, target, window, guard);
                Over(to.X, to.Y, target, window);
            }
            else
            {
                AppOver(to.X, to.Y, target);
            }
        }

        var sent = false;
        for (var index = 0; index < points.Count; index++)
        {
            var (px, py) = points[index];
            try
            {
                if (target is not null)
                {
                    if (drag is not null)
                    {
                        AppOver(px, py, target);
                    }
                    else
                    {
                        Over(px, py, target, window);
                    }
                }

                guard.Go("mouse move");
                // The tracker is held across the last cancel check, the drag check, the move, and the last point, so a timed-out
                // drag waypoint cannot run after `mouseUp`.
                Mouse.WithTracker(tracker =>
                {
                    guard.Go("mouse move");
                    if (drag is not null && tracker.ActiveDrag(holder) != drag)
                    {
                        throw Failure.Refused(Codes.ActionFailed, "the held mouse button was released while dragging");
                    }

                    Input.MoveTo(px, py);
                    tracker.SetLastPoint(holder, (px, py));
                    return 0;
                });
            }
            catch (Failure failure) when (sent)
            {
                throw failure.Delivered();
            }

            sent = true;
            Thread.Sleep(index == points.Count - 1 ? 20 : 8);
        }
    }

    /// <summary>Presses a button down at a point without releasing it, and records it under <paramref name="holder"/>.</summary>
    public static void MouseDown(
        double x,
        double y,
        string button,
        uint holder,
        uint? inputId,
        Instant deadline,
        PointTarget? target
    )
    {
        var to = Mouse.FinitePoint(x, y);
        var pressed = Mouse.ParseButton(button);
        Failure AlreadyDown() =>
            Failure.Refused(
                Codes.ActionFailed,
                $"the {Mouse.NameOf(pressed)} mouse button is already down; release it with screen.mouse.up() first"
            );
        if (Mouse.IsHeld(holder, pressed))
        {
            throw AlreadyDown();
        }

        using var guard = new Guard(inputId, deadline);
        var dragging = Mouse.Snapshot(holder).Drag is not null;
        nint window = 0;
        if (target is not null)
        {
            window = WindowList.Find(target.Pid, target.Window);
            guard.Go("mouse down");
            if (!dragging)
            {
                BringForward(window, guard);
                AwaitOver(to.X, to.Y, target, window, guard);
            }

            // Every press checks the window, so a second button cannot land on an overlay window.
            Over(to.X, to.Y, target, window);
        }

        guard.Go("mouse down");
        Input.MoveTo(to.X, to.Y);
        // Checked again after the move: a popup the move opened, or the user's own movement, must not take the press. The move
        // reached the app, so a failure from here counts as delivered.
        try
        {
            if (target is not null)
            {
                Over(to.X, to.Y, target, window);
            }

            Input.CursorAt(to.X, to.Y);
            // The tracker is held across the last cancel check, the press, and the state change, so a concurrent release never
            // finds it empty before a timed-out press posts.
            Mouse.WithTracker(tracker =>
            {
                if (tracker.IsHeld(holder, pressed))
                {
                    throw AlreadyDown();
                }

                guard.Go("mouse down");
                var eventNumber = tracker.AllocEventNumber();
                Input.ButtonDown(pressed);
                tracker.Press(holder, pressed, eventNumber, to);
                return 0;
            });
        }
        catch (Failure failure)
        {
            throw failure.Delivered();
        }

        Thread.Sleep(20);
    }

    /// <summary>Releases a button <paramref name="holder"/> has down where the pointer is; one it does not hold posts nothing.</summary>
    public static void MouseUp(string button, uint holder, uint? inputId, Instant deadline)
    {
        var released = Mouse.ParseButton(button);
        using var guard = new Guard(inputId, deadline);
        var posted = Mouse.WithTracker(tracker =>
        {
            if (tracker.HeldButtonOf(holder, released) is null)
            {
                return false;
            }

            guard.Go("mouse up");
            Input.ButtonUp(released);
            tracker.ReleaseOne(holder, released, null);
            return true;
        });
        if (posted)
        {
            Thread.Sleep(20);
        }
    }

    /// <summary>Releases every button <paramref name="holder"/> has down, newest first, and forgets its pointer state.</summary>
    public static int ReleasePointer(uint holder)
    {
        var released = Mouse.WithTracker(tracker =>
        {
            var (held, _) = tracker.HeldAll(holder);
            foreach (var item in held)
            {
                Input.ButtonUp(item.Button);
                tracker.ReleaseOne(holder, item.Button, null);
            }

            tracker.ClearHolder(holder);
            return held.Count;
        });
        if (released > 0)
        {
            Thread.Sleep(20);
        }

        return released;
    }
}
