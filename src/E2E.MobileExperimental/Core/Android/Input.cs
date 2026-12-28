// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;

namespace E2E.MobileExperimental.Core.Android;

// Touches, keys, and text. Upstream's `android/input.rs`.

/// <summary><c>KeyEvent.KEYCODE_*</c>.</summary>
internal static class Keycode
{
    public const int Home = 3;
    public const int Back = 4;
    public const int DpadUp = 19;
    public const int DpadDown = 20;
    public const int DpadLeft = 21;
    public const int DpadRight = 22;
    public const int DpadCenter = 23;
    public const int VolumeUp = 24;
    public const int VolumeDown = 25;
    public const int Power = 26;
    public const int A = 29;
    public const int Tab = 61;
    public const int Enter = 66;
    public const int Del = 67;
    public const int Menu = 82;
    public const int MediaPlayPause = 85;
    public const int MediaStop = 86;
    public const int MediaNext = 87;
    public const int MediaPrevious = 88;
    public const int MediaRewind = 89;
    public const int MediaFastForward = 90;
    public const int Escape = 111;
    public const int ForwardDel = 112;
    public const int MediaPlay = 126;
    public const int MediaPause = 127;
    public const int Sleep = 223;
    public const int Wakeup = 224;
}

/// <summary>The free functions and constants of upstream's <c>android/input.rs</c>.</summary>
internal static class Input
{
    /// <summary>A screen where nothing was drawn for this long is not in the middle of a move.</summary>
    public static readonly TimeSpan Still = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Frames that look the same say nothing of a move for this long after the picture last changed. <c>UNSEEN_MS</c> of
    /// <c>Screen.java</c> is the same limit.
    /// </summary>
    public static readonly TimeSpan Unseen = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// A screen that draws on for longer than any transition has an animation of its own. A dialog takes some 450 ms to come in,
    /// and Android tells where it ended up a few frames after the last one, so a wait cut short finds it where it was.
    /// </summary>
    public static readonly SettleParams StopsDrawing = new() { QuietMs = 64, TimeoutMs = 1_000 };

    /// <summary>
    /// How long an element may be missing before it counts as gone. A window that comes in can drop its elements for a moment,
    /// and an answer with time to spare lets the engine look for the element anew.
    /// </summary>
    public static readonly TimeSpan Gone = TimeSpan.FromSeconds(1);

    /// <summary>Within the time Android takes two taps for a double tap, and past the 40 ms under which it ignores the second.</summary>
    public const uint DoubleTapMs = 80;

    /// <summary>A swipe of just this length is a step through a list, not a fling, unless its caller chose the length.</summary>
    public const uint StepMs = 800;

    /// <summary>
    /// What such a step takes. The finger slows down to a stop, so the list stays where it was dragged. At full speed to the end
    /// it coasts on for longer than half a second.
    /// </summary>
    public const uint StepPaceMs = 400;

    /// <summary>How long a drop target has to notice what is over it.</summary>
    public const uint RestBeforeDropMs = 100;

    /// <summary>How long a field may take to get the focus after a tap on it.</summary>
    public static readonly TimeSpan Focus = TimeSpan.FromSeconds(2);

    /// <summary>How long a field may take to show the text it was given.</summary>
    public static readonly TimeSpan Shows = TimeSpan.FromSeconds(1);

    /// <summary>The keys sent in one request, so a cancelled call stops inside a long text.</summary>
    public const int KeysAtOnce = 32;

    /// <summary>How long an app that redraws may have no focus for.</summary>
    public static readonly TimeSpan FocusMoves = TimeSpan.FromMilliseconds(300);

    public static readonly TimeSpan KeyboardOpens = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan KeyboardCloses = TimeSpan.FromSeconds(2);

    /// <summary>Android starts the app that asks for a permission first, which a busy device takes seconds for.</summary>
    public static readonly TimeSpan AlertAppears = TimeSpan.FromSeconds(10);

    public static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(32);

    /// <summary><c>KeyEvent.META_CTRL_ON | META_CTRL_LEFT_ON</c>.</summary>
    public const int Ctrl = 0x1000 | 0x2000;

    public static int KeyCode(Key key) =>
        key switch
        {
            Key.Enter => Keycode.Enter,
            Key.Backspace => Keycode.Del,
            Key.Delete => Keycode.ForwardDel,
            Key.Tab => Keycode.Tab,
            Key.Escape => Keycode.Escape,
            Key.ArrowUp => Keycode.DpadUp,
            Key.ArrowDown => Keycode.DpadDown,
            Key.ArrowLeft => Keycode.DpadLeft,
            _ => Keycode.DpadRight,
        };

    public static int ButtonCode(HardwareButton button) =>
        button switch
        {
            HardwareButton.VolumeUp => Keycode.VolumeUp,
            HardwareButton.VolumeDown => Keycode.VolumeDown,
            _ => Keycode.Power,
        };

    public static int RemoteCode(RemoteKey key) =>
        key switch
        {
            RemoteKey.Up => Keycode.DpadUp,
            RemoteKey.Down => Keycode.DpadDown,
            RemoteKey.Left => Keycode.DpadLeft,
            RemoteKey.Right => Keycode.DpadRight,
            RemoteKey.Select => Keycode.DpadCenter,
            RemoteKey.Back => Keycode.Back,
            RemoteKey.Menu => Keycode.Menu,
            RemoteKey.Home => Keycode.Home,
            RemoteKey.Play => Keycode.MediaPlay,
            RemoteKey.Pause => Keycode.MediaPause,
            RemoteKey.PlayPause => Keycode.MediaPlayPause,
            RemoteKey.Stop => Keycode.MediaStop,
            RemoteKey.Rewind => Keycode.MediaRewind,
            RemoteKey.FastForward => Keycode.MediaFastForward,
            RemoteKey.Next => Keycode.MediaNext,
            _ => Keycode.MediaPrevious,
        };

    /// <summary>Milliseconds of a wait on the device, which never outlasts the call.</summary>
    public static uint Millis(TimeSpan limit, Call call) =>
        (uint)(limit < call.Remaining ? limit : call.Remaining).TotalMilliseconds;

    /// <summary>The view and the center of the target, if it is a field that has the focus and nothing else looks the same.</summary>
    public static (uint View, Point At)? FocusedTarget(NodeTarget target, IReadOnlyList<RawNode> nodes)
    {
        var isOnly = nodes.Count(target.IsLike) == 1;
        var field = target.Find(nodes);
        return isOnly && field is { Focused: true, Enabled: true, Editable: true, ViewId: { } view }
            ? (view, field.Rect.Center())
            : null;
    }

    /// <summary>The field that has the focus, unless it hides its text.</summary>
    public static Node? FocusedField(Tree tree) =>
        tree
            .Windows.SelectMany(window => window.Nodes)
            .FirstOrDefault(node => node.Has(Bits.Focused) && node.Has(Bits.Editable) && !node.Has(Bits.Password));

    /// <summary>What the field behind a view shows; a hint is nothing. Null when it is gone, hides its text now, or leaves it to its children.</summary>
    public static string? ShownIn(Tree tree, uint view)
    {
        foreach (var window in tree.Windows)
        {
            for (var at = 0; at < window.Nodes.Count; at++)
            {
                var field = window.Nodes[at];
                if (field.View != view)
                {
                    continue;
                }

                var shown = (field.Has(Bits.HintShowing) ? null : field.Text) ?? "";
                var isToldByChildren =
                    shown.Length == 0
                    && window
                        .Nodes.Skip(at + 1)
                        .TakeWhile(node => node.Depth > field.Depth)
                        .Any(node => node.Text is not null);
                return field.Has(Bits.Editable) && !field.Has(Bits.Password) && !isToldByChildren ? shown : null;
            }
        }

        return null;
    }

    /// <summary>Whether a field that held <paramref name="old"/> took the text, in whatever form the app gives it. One that is full keeps its start.</summary>
    public static bool Took(string shown, string old, string text)
    {
        // A line break at the end may have sent the text off.
        var expected = text.TrimEnd('\n');
        if (shown.Length == 0)
        {
            return expected.Length < text.Length || expected.Trim().Length == 0;
        }

        if (expected.Length == 0)
        {
            // A masked field such as currency can render "$0.00" when cleared; only unchanged text means clear was ignored.
            return old.Length != 0 && shown != old;
        }

        return Typing.Kept(shown, old, expected).Kind switch
        {
            KeptKind.Whole or KeptKind.Unsure or KeptKind.Start => true,
            KeptKind.Old => (
                Typing.IsFormOf(shown, expected)
                && Typing.Kept(shown, "", expected).Kind is KeptKind.Whole or KeptKind.Unsure
            ) || Typing.IsFormOf(expected, shown),
            _ => false,
        };
    }

    /// <summary>Splits a text into runs of <paramref name="size"/> characters.</summary>
    public static IEnumerable<string> Runs(string text, int size)
    {
        var at = 0;
        while (at < text.Length)
        {
            var end = at;
            for (var count = 0; count < size && end < text.Length; count++)
            {
                Rune.DecodeFromUtf16(text.AsSpan(end), out _, out var length);
                end += length;
            }

            yield return text[at..end];
            at = end;
        }
    }
}

/// <summary>A screen on which an element is looked for before input goes to it. Upstream's <c>Screen</c>.</summary>
internal interface IScreen
{
    /// <summary>The measures of the last tree.</summary>
    Geometry Geometry { get; }

    /// <summary>When this session last changed something, by whatever way.</summary>
    ref TimeSpan ChangedAt { get; }

    Tree ReadTree(Call call);

    /// <summary>Whether nothing on the screen moved when the tree was read.</summary>
    bool IsQuiet(Tree tree);

    SettleResult WaitStill(SettleParams @params, Call call);

    /// <summary>Adds to a failure what the session knows about it.</summary>
    DriverFailure Explained(DriverFailure failure) => failure;

    /// <summary>The measures of the display that is on.</summary>
    Geometry CurrentGeometry(Call call) => Geometry;
}

/// <summary>The methods upstream's <c>Screen</c> gives every screen.</summary>
internal static class ScreenMethods
{
    /// <summary>Notes that the screen may be about to change, so the next settle and the next aim do not trust how still it was.</summary>
    public static T Changing<TScreen, T>(this TScreen screen, Func<TScreen, T> change)
        where TScreen : IScreen
    {
        try
        {
            return change(screen);
        }
        catch (DriverFailureException failure)
        {
            throw new DriverFailureException(screen.Explained(failure.Failure));
        }
        finally
        {
            screen.ChangedAt = Call.Now;
        }
    }

    public static void Changing<TScreen>(this TScreen screen, Action<TScreen> change)
        where TScreen : IScreen =>
        screen.Changing(changed =>
        {
            change(changed);
            return true;
        });

    /// <summary>Where to act, in pixels: where a tap reaches the target, or the point as given.</summary>
    public static Point Aim(this IScreen screen, Point point, NodeTarget? target, Call call) =>
        target is not null ? screen.AimAt(target, call) : screen.CurrentGeometry(call).Pixels(point);

    /// <summary>
    /// Where a tap reaches the target, in pixels. A control can be listed while it still slides in, so its box has to hold
    /// still first: one read tells on a screen where nothing moves. On any other, boxes that agree are not enough, since a
    /// window that comes in keeps its old ones for a while, and a list that coasts its last pixel takes a tap as a stop.
    /// </summary>
    public static Point AimAt(this IScreen screen, NodeTarget target, Call call)
    {
        var (seen, quiet) = screen.PlaceOf(target, call);
        var viewport = screen.Geometry.Viewport();
        var now = Call.Now;
        if (quiet)
        {
            var placement = new BoundsTracker(viewport).Observe(seen, now, now, screenStill: true);
            if (placement.Kind == PlacementKind.Still)
            {
                return screen.Geometry.Pixels(placement.Rect.Center());
            }
        }

        TimeSpan? missing = seen is null ? Call.Now : null;
        while (true)
        {
            var held = Core.Settle.WaitUntilInPlace(new BoundsTracker(viewport), call, () =>
            {
                var found = screen.PlaceOf(target, call).Seen;
                if (found is not null)
                {
                    missing = null;
                }
                else if (Call.Now - (missing ??= Call.Now) >= Input.Gone)
                {
                    throw new DriverFailureException(
                        new DriverFailure(
                            DriverErrorCode.ElementNotFound,
                            $"{call.Label}: the element is gone from the screen"
                        )
                    );
                }

                return found;
            });
            screen.WaitStill(Input.StopsDrawing, call);
            if (screen.PlaceOf(target, call).Seen is { Reach: Reach.Open } last && Core.Settle.InPlace(held, last.Rect))
            {
                return screen.Geometry.Pixels(held.Center());
            }
        }
    }

    /// <summary>The target's box and whether a tap there reaches it, and whether nothing on the screen moves.</summary>
    public static (Seen? Seen, bool Quiet) PlaceOf(this IScreen screen, NodeTarget target, Call call)
    {
        var tree = screen.ReadTree(call);
        var quiet = screen.IsQuiet(tree);
        var found = target.Find(Tree.Nodes(tree, screen.Geometry));
        return (found is null ? null : Seen.From(found), quiet);
    }

    /// <summary>Waits for an alert, and answers where the button is that <paramref name="action"/> means.</summary>
    public static Point AimAtAlert(this IScreen screen, AlertAction action, Call call)
    {
        var button = call.Until(Input.AlertAppears, Input.Poll, () =>
        {
            var nodes = Tree.Nodes(screen.ReadTree(call), screen.Geometry);
            return Tree.AlertButton(nodes, action) is { } found
                ? new NodeTarget
                {
                    Role = found.Role,
                    Identifier = found.Identifier,
                    Label = found.Label,
                    Rect = found.Rect,
                }
                : null;
        });
        return button is not null
            ? screen.AimAt(button, call)
            : throw new DriverFailureException(
                new DriverFailure(DriverErrorCode.ElementNotFound, $"{call.Label}: no alert is up").WithHint(
                    "a dialog an app draws itself is not an alert: tap its button"
                )
            );
    }
}

internal sealed partial class AndroidSession : IScreen
{
    public ref TimeSpan ChangedAt => ref _changedAt;

    public Tree ReadTree(Call call)
    {
        var tree = Agent.Tree(null, null, forSnapshot: false, call);
        Measure(tree.Display);
        return tree;
    }

    public bool IsQuiet(Tree tree)
    {
        var sinceChange = Call.Now - _changedAt;
        static TimeSpan? Lasted(uint? ms) => ms is { } value ? TimeSpan.FromMilliseconds(value) : null;
        var drewNothing = sinceChange >= Input.Still && Lasted(tree.QuietMs) is { } quiet && quiet >= Input.Still;
        // A picture as old as the last change says that what it leads to did not show yet.
        return drewNothing || (Lasted(tree.UnseenMs) is { } unseen && unseen >= Input.Unseen && unseen < sinceChange);
    }

    public SettleResult WaitStill(SettleParams @params, Call call)
    {
        var started = Call.Now;
        var limit = TimeSpan.FromMilliseconds(@params.TimeoutMs);
        var (frames, first) = (0u, true);
        while (true)
        {
            var passed = Call.Now - started;
            var left = limit > passed ? limit - passed : TimeSpan.Zero;
            left = left < call.Remaining ? left : call.Remaining;
            var idle = (uint)Math.Min((Call.Now - _changedAt).TotalMilliseconds, int.MaxValue);
            var slice = left < AndroidBackend.SettleSlice ? left : AndroidBackend.SettleSlice;
            // Only the first slice starts to look anew.
            var arguments = new Arguments()
                .Count(@params.QuietMs)
                .Count((uint)slice.TotalMilliseconds)
                .Count(idle)
                .Flag(first);
            first = false;
            var answer = Agent.Request(Operation.Settle, arguments, call);
            var step = new Reader(answer).Settled();
            frames += step.Frames;
            if (step.IsSettled || Call.Now - started >= limit)
            {
                return new SettleResult
                {
                    Settled = step.IsSettled,
                    WaitedMs = (Call.Now - started).TotalMilliseconds,
                    Frames = frames,
                };
            }

            call.Check();
        }
    }

    /// <summary>It is read again when another display may have come on.</summary>
    public Geometry CurrentGeometry(Call call)
    {
        if (DisplaySwitched)
        {
            ReadTree(call);
        }

        return Geometry;
    }

    private void Touch(Point at, uint count, uint intervalMs, uint holdMs, Call call)
    {
        var arguments = new Arguments().Float(at.X).Float(at.Y).Count(count).Count(intervalMs).Count(holdMs);
        Agent.Request(Operation.Touch, arguments, call);
    }

    public void TapAt(TapParams @params, Call call)
    {
        var at = this.Aim(@params.Point, @params.Target, call);
        Touch(at, 1, 0, 0, call);
    }

    public void TapTimes(MultiTapParams @params, Call call)
    {
        var at = this.Aim(@params.Point, @params.Target, call);
        Touch(at, @params.Count, @params.IntervalMs ?? Input.DoubleTapMs, 0, call);
    }

    public void PressAt(LongPressParams @params, Call call)
    {
        var at = this.Aim(@params.Point, @params.Target, call);
        Touch(at, 1, 0, @params.DurationMs, call);
    }

    public void HoverAt(Point point, Call call)
    {
        var at = CurrentGeometry(call).Pixels(point);
        Agent.Request(Operation.Hover, new Arguments().Float(at.X).Float(at.Y), call);
    }

    private void MoveFinger(Point from, Point to, (uint Held, uint Moved, uint Rested) times, bool slows, Call call)
    {
        var end = Geometry.Pixels(to);
        var arguments = new Arguments()
            .Float(from.X)
            .Float(from.Y)
            .Float(end.X)
            .Float(end.Y)
            .Count(times.Held)
            .Count(times.Moved)
            .Count(times.Rested)
            .Flag(slows);
        Agent.Request(Operation.Drag, arguments, call);
    }

    public void SwipeBetween(SwipeParams @params, Call call)
    {
        var from = CurrentGeometry(call).Pixels(@params.From);
        var isStep = @params.DurationMs == Input.StepMs;
        var duration = isStep ? Input.StepPaceMs : @params.DurationMs;
        MoveFinger(from, @params.To, (0, duration, 0), isStep, call);
    }

    public void DragBetween(DragParams @params, Call call)
    {
        var from = this.Aim(@params.From, @params.Target, call);
        var times = (@params.HoldMs, @params.DurationMs, Input.RestBeforeDropMs);
        MoveFinger(from, @params.To, times, slows: false, call);
    }

    public void FillField(FillParams @params, Call call)
    {
        if (@params.Target is not { } target || !BindFocused(target, @params.Sensitive, call))
        {
            var at = this.Aim(@params.Point, @params.Target, call);
            var timeout = Input.Millis(Input.Focus, call);
            var arguments = new Arguments().Float(at.X).Float(at.Y).Count(timeout).Flag(@params.Sensitive);
            Agent.Request(Operation.Focus, arguments, call);
        }

        // The tap that gave the field its focus may already have gone out.
        try
        {
            ReplaceText(@params, call);
        }
        catch (DriverFailureException failure)
        {
            throw new DriverFailureException(failure.Failure.AsDelivered());
        }
    }

    /// <summary>
    /// Whether the target has the focus already. It then takes the text without a tap, which something over it, such as the
    /// keyboard, may be in the way of. What the app itself has over it has to go first. Of several that look the same, none is
    /// known to be the target.
    /// </summary>
    private bool BindFocused(NodeTarget target, bool sensitive, Call call)
    {
        var isCovered = false;
        Focused? found;
        try
        {
            found = call.Until(TimeSpan.MaxValue, Input.Poll, () =>
            {
                var tree = ReadTree(call);
                if (Input.FocusedTarget(target, Android.Tree.Nodes(tree, Geometry)) is not var (view, at))
                {
                    return new Focused(null);
                }

                isCovered = Android.Tree.IsCoveredByApp(tree, view);
                return isCovered ? null : new Focused((view, Geometry.Pixels(at)));
            });
        }
        catch (DriverFailureException failure) when (isCovered && failure.Failure.Code == DriverErrorCode.Timeout)
        {
            throw new DriverFailureException(Core.Settle.Covered(call));
        }

        if (found?.Field is not var (field, point))
        {
            return false;
        }

        var arguments = new Arguments().Int(unchecked((int)field)).Float(point.X).Float(point.Y).Flag(sensitive);
        var (_, refused) = Agent.Attempt(Operation.Bind, arguments, call);
        if (refused is not var (refusal, refusedFailure))
        {
            return true;
        }

        return refusal == Refusal.NoField ? false : throw new DriverFailureException(refusedFailure);
    }

    [SlopwatchSuppress("SW003", "As upstream: what the field held before stays unknown")]
    private void ReplaceText(FillParams @params, Call call)
    {
        var whole = @params.KeyDelayMs is null ? @params.Text : "";
        // A secret is bound to its field by the device, and what it shows is never read.
        (uint View, string? Old)? before = null;
        if (!@params.Sensitive && @params.KeyDelayMs is null)
        {
            try
            {
                if (Input.FocusedField(ReadTree(call)) is { } field)
                {
                    before = (field.View, field.Has(Bits.HintShowing) ? null : field.Text);
                }
            }
            catch (DriverFailureException)
            {
                // What the field held stays unknown.
            }
        }

        var arguments = new Arguments().Flag(@params.Sensitive).Text(whole);
        var (_, refused) = Agent.Attempt(Operation.SetText, arguments, call);
        if (refused is not var (refusal, refusedFailure))
        {
            if (@params.KeyDelayMs is null)
            {
                if (before is var (view, old))
                {
                    ConfirmText(view, old ?? "", @params.Text, call);
                }

                return;
            }
        }
        // Some fields take only what a keyboard sends. The keys that empty one go to whatever has the focus, so a secret stops.
        else if (refusal == Refusal.TextRefused && !@params.Sensitive)
        {
            Agent.Key(Keycode.A, Input.Ctrl, call);
            Agent.Key(Keycode.Del, 0, call);
        }
        else
        {
            throw new DriverFailureException(refusedFailure);
        }

        Keys(@params.Text, @params.Sensitive, @params.KeyDelayMs, call);
    }

    /// <summary>Android takes the text for the field, and the app's own filter or watcher may still drop it or put the old one back.</summary>
    private void ConfirmText(uint view, string old, string text, Call call)
    {
        var shows = call.Until(Input.Shows, Input.Poll, () =>
        {
            try
            {
                var tree = ReadTree(call);
                return Input.ShownIn(tree, view) is not { } shown || Input.Took(shown, old, text) ? "" : null;
            }
            // The text is in, and a screen that cannot be read says nothing against that.
            catch (DriverFailureException failure) when (failure.Failure.Code == DriverErrorCode.EngineFailure)
            {
                return "";
            }
        });
        if (shows is null)
        {
            throw new DriverFailureException(
                new DriverFailure(
                    DriverErrorCode.ElementNotActionable,
                    $"{call.Label}: the field did not keep the text it was given"
                ).WithHint("check what the field accepts, and fill it with that")
            );
        }
    }

    public void TypeIntoFocus(TypeParams @params, Call call)
    {
        if (@params.Sensitive)
        {
            throw new DriverFailureException(
                DriverFailure
                    .Unsupported(
                        $"{call.Label}: a secret goes only into a field that is named, and never to whatever has the focus"
                    )
                    .WithHint("fill the field instead of typing into it")
            );
        }

        if (@params.Text.Length == 0)
        {
            return;
        }

        NeedFocus(call);
        Keys(@params.Text, false, @params.KeyDelayMs, call);
    }

    /// <summary>
    /// Refuses to type when nothing would take the keys, which Android drops without a word. A field that hides from
    /// accessibility shows by its keyboard alone.
    /// </summary>
    private void NeedFocus(Call call)
    {
        var takesKeys = call.Until(Input.FocusMoves, Input.Poll, () =>
        {
            static bool IsFocused(Node node) => node.Has(Bits.Focused) && node.Has(Bits.Editable);
            var isReady =
                KeyboardShown(call) || ReadTree(call).Windows.SelectMany(window => window.Nodes).Any(IsFocused);
            return isReady ? "" : null;
        });
        if (takesKeys is null)
        {
            throw new DriverFailureException(
                new DriverFailure(
                    DriverErrorCode.ElementNotActionable,
                    $"{call.Label}: no field has the focus"
                ).WithHint("tap the field first, or fill it")
            );
        }
    }

    /// <summary>Types with keys, and pastes what no key types. A paste goes over the clipboard, which a secret must not.</summary>
    private void Keys(string text, bool sensitive, uint? delayMs, Call call)
    {
        var size =
            delayMs is not null ? 1
            : Ascii.IsValid(text) ? Input.KeysAtOnce
            : int.MaxValue;
        var at = 0;
        foreach (var run in Input.Runs(text, size))
        {
            try
            {
                if (delayMs is { } delay && at > 0)
                {
                    call.Wait(TimeSpan.FromMilliseconds(delay));
                }

                TypeOrPaste(run, sensitive, call);
            }
            catch (DriverFailureException failure) when (at > 0)
            {
                throw new DriverFailureException(failure.Failure.AsDelivered());
            }

            at++;
        }
    }

    private void TypeOrPaste(string text, bool sensitive, Call call)
    {
        var (_, refused) = Agent.Attempt(Operation.Type, new Arguments().Flag(sensitive).Text(text), call);
        if (refused is not var (refusal, failure))
        {
            return;
        }

        if (refusal != Refusal.Unspellable)
        {
            throw new DriverFailureException(failure);
        }

        if (sensitive)
        {
            throw new DriverFailureException(
                DriverFailure
                    .InvalidArgument(
                        $"{call.Label}: no key types some characters of this secret, and a secret is never put on the clipboard"
                    )
                    .WithHint("fill the field instead of typing into it")
            );
        }

        Agent.Request(Operation.Paste, new Arguments().Text(text), call);
    }

    /// <summary>Enter also presses a button that has the focus, as on a TV, and an app may listen for it with no field on the screen.</summary>
    public void Press(Key key, Call call)
    {
        if (key == Core.Key.Backspace)
        {
            NeedFocus(call);
        }

        Agent.Key(Input.KeyCode(key), 0, call);
    }

    public void PressHardware(HardwareButton button, Call call)
    {
        if (IsTv())
        {
            throw new DriverFailureException(
                DriverFailure.Unsupported($"{call.Label}: a TV has no hardware buttons; press its remote's")
            );
        }

        Agent.Key(Input.ButtonCode(button), 0, call);
    }

    public void PressOnRemote(RemoteKey key, Call call)
    {
        if (!IsTv())
        {
            throw new DriverFailureException(
                DriverFailure.Unsupported($"{call.Label}: the device is not an Android TV")
            );
        }

        Agent.Key(Input.RemoteCode(key), 0, call);
    }

    private bool KeyboardShown(Call call)
    {
        var answer = Agent.Request(Operation.Keyboard, new Arguments(), call);
        return new Reader(answer).Flag();
    }

    /// <summary>Whether an app asked for the keyboard, which takes some hundred milliseconds from there to show a window.</summary>
    private bool KeyboardRequested(Call call) =>
        _device
            .Shell("dumpsys input_method | grep -m 1 -o 'mInputShown=true'", call)
            .Text()
            .Contains("mInputShown=true", StringComparison.Ordinal);

    /// <summary>
    /// Goes back once, which closes the keyboard and nothing else while it is up. One that a field just asked for is on its way
    /// in, and would come up after a look that found none.
    /// </summary>
    public void CloseKeyboard(Call call)
    {
        if (!KeyboardShown(call))
        {
            var requested = KeyboardRequested(call);
            if (
                !requested || call.Until(Input.KeyboardOpens, Input.Poll, () => KeyboardShown(call) ? "" : null) is null
            )
            {
                return;
            }
        }

        Agent.Key(Keycode.Back, 0, call);
        var missing = DriverFailure.Engine($"{call.Label}: the keyboard is still up");
        AndroidBackend.Confirm(call, Input.KeyboardCloses, Input.Poll, missing, () => !KeyboardShown(call));
    }

    public void AnswerAlert(AlertAction action, Call call)
    {
        var at = this.AimAtAlert(action, call);
        Touch(at, 1, 0, 0, call);
    }

    // .NET-only: the `Option<Option<(u32, Point)>>` of a look in `BindFocused`.
    private sealed record Focused((uint View, Point At)? Field);
}
