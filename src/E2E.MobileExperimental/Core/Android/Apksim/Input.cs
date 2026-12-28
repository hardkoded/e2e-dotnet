// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.Versioning;
using System.Text;

namespace E2E.MobileExperimental.Core.Android.Apksim;

// Touches, keys, and text. Upstream's `android/apksim/input.rs`.

[UnsupportedOSPlatform("windows")]
internal sealed partial class ApksimSession
{
    /// <summary>How far apart a finger tells where it is: once per frame at 60 Hz.</summary>
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(16);

    /// <summary>How long a field may take to show what it was given.</summary>
    private static readonly TimeSpan Shows = TimeSpan.FromSeconds(1);

    /// <summary>How long a field may take to show that it was emptied. What is typed next replaces what is left, so this waits for little.</summary>
    private static readonly TimeSpan Empties = TimeSpan.FromMilliseconds(100);

    private static readonly TimeSpan InputPoll = TimeSpan.FromMilliseconds(8);

    /// <summary>More than any field holds, and little enough to add to a position in it.</summary>
    private const uint All = 1_000_000;

    /// <summary>How many fields and buttons the focus may pass until the keyboard is no longer wanted.</summary>
    private const int MostTabs = 2;

    /// <summary><c>InputType</c> of text that has lines, in which a tab is a character.</summary>
    private const uint MultiLine = 0x2_0000;

    /// <summary>The names <c>KeyEvent.keyCodeFromString</c> takes.</summary>
    private static string KeyName(Key key) =>
        key switch
        {
            Key.Enter => "ENTER",
            Key.Backspace => "DEL",
            Key.Delete => "FORWARD_DEL",
            Key.Tab => "TAB",
            Key.Escape => "ESCAPE",
            Key.ArrowUp => "DPAD_UP",
            Key.ArrowDown => "DPAD_DOWN",
            Key.ArrowLeft => "DPAD_LEFT",
            _ => "DPAD_RIGHT",
        };

    /// <summary>
    /// The pieces of a text that go out one by one, null for a line's end. A field of one line refuses a text with one in it,
    /// and takes the key.
    /// </summary>
    internal static List<string?> Pieces(string text, bool oneByOne)
    {
        var pieces = new List<string?>();
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n', '\r');
        for (var at = 0; at < lines.Length; at++)
        {
            if (at > 0)
            {
                pieces.Add(null);
            }

            if (oneByOne)
            {
                pieces.AddRange(lines[at].EnumerateRunes().Select(rune => rune.ToString()));
            }
            else if (lines[at].Length > 0)
            {
                pieces.Add(lines[at]);
            }
        }

        return pieces;
    }

    /// <summary>The field with the focus and the text it shows, which may be a password.</summary>
    private sealed record Focused(Field Field, string Text);

    private static Focused? FocusedIn(Views views)
    {
        var field = views.Fields.LastOrDefault(field => views.Node(field).Has(Bits.Focused));
        return field is null ? null : new Focused(field, views.Node(field).Text ?? "");
    }

    /// <summary>Where the pieces of a text go. A fill is for this field alone. Typing goes along with the focus, as a keyboard does.</summary>
    private sealed record Goal(Field? Field, bool IsFill)
    {
        public bool IsMetBy(Field? now) => Field is null ? now is null : now is not null && Field.IsSame(now);
    }

    /// <summary>What a field made of a text. The text is a password as often as not, so this says nothing of it.</summary>
    internal static bool IsWhole(string shown, string text)
    {
        if (shown.Length == 0 || text.Length == 0)
        {
            return shown.Length == 0 && text.Length == 0;
        }

        if (shown.All(character => character == '•') && !text.Contains('•', StringComparison.Ordinal))
        {
            return shown.Length == text.EnumerateRunes().Count();
        }

        // The signs in a number are the app's to choose, and its digits are not.
        static string Digits(string value) => string.Concat(value.EnumerateRunes().Where(Rune.IsNumber));
        var isNumber = !text.EnumerateRunes().Any(Typing.IsAlphabetic);
        return Typing.Kept(shown, "", text).Kind switch
        {
            KeptKind.Whole => true,
            KeptKind.Unsure => !isNumber || Digits(shown) == Digits(text),
            _ => false,
        };
    }

    private void Finger(string phase, Point at, Call call) =>
        _control.Act(string.Create(CultureInfo.InvariantCulture, $"input {phase} {(int)at.X} {(int)at.Y}"), call);

    private void TapAt(TapParams parameters, Call call)
    {
        var at = this.Aim(parameters.Point, parameters.Target, call);
        Finger("tap", at, call);
    }

    private void TapTimes(MultiTapParams parameters, Call call)
    {
        var at = this.Aim(parameters.Point, parameters.Target, call);
        var pause = TimeSpan.FromMilliseconds(parameters.IntervalMs ?? Input.DoubleTapMs);
        for (var tap = 0u; tap < parameters.Count; tap++)
        {
            if (tap > 0)
            {
                After(true, () => call.Wait(pause));
            }

            After(tap > 0, () => Finger("tap", at, call));
        }
    }

    /// <summary>
    /// Puts a finger down, and lifts it where <paramref name="path"/> leaves it. One that cannot finish is taken back, so the
    /// app sees no press that never ends.
    /// </summary>
    [SlopwatchSuppress("SW003", "As upstream: what came of it shows elsewhere")]
    private void WithFinger(Point at, Call call, Func<Point> path)
    {
        DriverFailure? failed = null;
        try
        {
            Finger("down", at, call);
        }
        // A finger that may be down is taken back.
        catch (DriverFailureException failure) when (failure.Failure.Delivered)
        {
            failed = failure.Failure;
        }

        if (failed is null)
        {
            try
            {
                Finger("up", path(), call);
                return;
            }
            catch (DriverFailureException failure)
            {
                failed = failure.Failure;
            }
        }

        try
        {
            Finger("cancel", at, call.Cleanup(AndroidBackend.Cleanup));
        }
        catch (DriverFailureException)
        {
            // Nothing more can be done for it.
        }

        throw new DriverFailureException(failed.AsDelivered());
    }

    private void PressAt(LongPressParams parameters, Call call)
    {
        var at = this.Aim(parameters.Point, parameters.Target, call);
        WithFinger(at, call, () =>
        {
            call.Wait(TimeSpan.FromMilliseconds(parameters.DurationMs));
            return at;
        });
    }

    /// <summary>Carries the finger in steps of its own: <c>input swipe</c> keeps the engine's socket until it is over.</summary>
    private void MoveFinger(Point from, Point to, uint holdMs, uint durationMs, uint restMs, Call call)
    {
        var hold = TimeSpan.FromMilliseconds(holdMs);
        var duration = TimeSpan.FromMilliseconds(durationMs);
        var rest = TimeSpan.FromMilliseconds(restMs);
        to = Geometry.Pixels(to);
        WithFinger(from, call, () =>
        {
            call.Wait(hold);
            var started = Call.Now;
            while (true)
            {
                var elapsed = Call.Now - started;
                var part = elapsed >= duration ? 1.0 : elapsed / duration;
                Finger("move", new Point(from.X + ((to.X - from.X) * part), from.Y + ((to.Y - from.Y) * part)), call);
                if (part >= 1.0)
                {
                    break;
                }

                var spent = Call.Now - started - elapsed;
                var step = Step > spent ? Step - spent : TimeSpan.Zero;
                var left = duration - (Call.Now - started);
                call.Wait(step < left ? step : left);
            }

            call.Wait(rest);
            return to;
        });
    }

    private void SwipeBetween(SwipeParams parameters, Call call)
    {
        var from = Geometry.Pixels(parameters.From);
        MoveFinger(from, parameters.To, 0, parameters.DurationMs, 0, call);
    }

    private void DragBetween(DragParams parameters, Call call)
    {
        var from = this.Aim(parameters.From, parameters.Target, call);
        MoveFinger(from, parameters.To, parameters.HoldMs, parameters.DurationMs, Input.RestBeforeDropMs, call);
    }

    private void FillField(FillParams parameters, Call call)
    {
        RefuseSecret(parameters.Sensitive && parameters.Text.Length > 0, call);
        var at = this.Aim(parameters.Point, parameters.Target, call);
        var before = Look(default, call);
        var starts = ReadIme(call).Starts;
        Finger("tap", at, call);
        // The tap may have changed the app from here on.
        After(true, () => ReplaceText(parameters, FocusedIn(before)?.Field, at, starts, call));
    }

    /// <summary>
    /// Waits until the tap gave a field the focus, and the keyboard its side of it. The one that had the focus before keeps it
    /// for some frames.
    /// </summary>
    private (Focused Field, bool FreshIme) WaitForFocus(Field? was, Point at, ulong starts, Call call)
    {
        var (x, y) = ((int)at.X, (int)at.Y);
        var took = call.Until(Input.Focus, InputPoll, () =>
        {
            var views = Look(default, call);
            var ime = ReadIme(call);
            if (FocusedIn(views) is { } focused && ime.Kind != 0)
            {
                var bounds = views.Node(focused.Field).Bounds;
                var isUnder = x >= bounds.Left && x < bounds.Right && y >= bounds.Top && y < bounds.Bottom;
                var isSame = was is not null && was.IsSame(focused.Field);
                if ((isSame && isUnder) || (!isSame && ime.Starts > starts))
                {
                    return Tuple.Create(focused, ime.Starts > starts);
                }
            }

            return null;
        });
        return took is null
            ? throw new DriverFailureException(
                new DriverFailure(DriverErrorCode.ElementNotActionable, $"{call.Label}: no text field took the focus")
            )
            : (took.Item1, took.Item2);
    }

    private void ReplaceText(FillParams parameters, Field? was, Point at, ulong starts, Call call)
    {
        var (field, freshIme) = WaitForFocus(was, at, starts, call);
        var taken = ReadIme(call).Kind;
        if (field.Field.Key is { } typed && freshIme && Secrets.IsSecret(taken))
        {
            Secrets.Learn(typed, taken);
        }

        RefuseSecret(parameters.Text.Length > 0 && (Secrets.IsSecret(taken) || Secrets.IsPassword(field.Field)), call);
        if (field.Text.Length > 0)
        {
            _control.Deliver(
                string.Create(CultureInfo.InvariantCulture, $"input delete {All} {All}"),
                () => Refused(call),
                call
            );
            // That spares a selection, which is a word after a second tap, and all of the text in a field that selects it.
            var left = Shown(Empties, call, text => text.Length == 0);
            if (left is { Fits: false } && left.Value.Now.Field.IsSame(field.Field))
            {
                Press(Key.Backspace, call);
                // A field that keeps a sign of its own is never empty.
                left = Shown(Empties, call, text => text.Length == 0);
            }

            if (parameters.Text.Length > 0 && !(left is { } emptied && emptied.Now.Field.IsSame(field.Field)))
            {
                throw new DriverFailureException(
                    new DriverFailure(
                        DriverErrorCode.ElementNotActionable,
                        $"{call.Label}: the field lost the focus once it was emptied"
                    ).WithHint("the app moved the focus on: take a snapshot, and fill the field that has it now")
                );
            }
        }

        var goal = new Goal(field.Field, IsFill: true);
        var kind = SendText(parameters.Text, parameters.KeyDelayMs, goal, call);
        if (Shown(Shows, call, text => IsWhole(text, parameters.Text)) is not var (after, whole))
        {
            // The app moved on by itself, as one does when a code is complete.
            return;
        }

        if (after.Field.Key != field.Field.Key)
        {
            return;
        }

        if (after.Field.Key is { } key && kind is { } shown && after.Text.Length > 0)
        {
            Secrets.Learn(key, shown);
        }

        if (!whole)
        {
            throw new DriverFailureException(
                DriverFailure
                    .Engine($"{call.Label}: the field kept only a part of the text, or shows its old one")
                    .WithHint("check what the field accepts, and fill it with that")
            );
        }
    }

    /// <summary>Waits until the field with the focus shows what fits, and answers with the field and whether it does.</summary>
    private (Focused Now, bool Fits)? Shown(TimeSpan limit, Call call, Func<string, bool> fits)
    {
        var asked = Call.Now;
        while (true)
        {
            Views views;
            try
            {
                views = Look(default, call);
            }
            catch (DriverFailureException failure) when (failure.Failure.Code == DriverErrorCode.AppNotOpen)
            {
                return null;
            }

            if (FocusedIn(views) is not { } focused)
            {
                return null;
            }

            var fit = fits(focused.Text);
            if (fit || Call.Now - asked >= limit)
            {
                return (focused, fit);
            }

            call.Wait(InputPoll);
        }
    }

    /// <summary>Looks where the next piece of a text would go. The last one can have moved the focus on, be it to a password.</summary>
    private Goal LookAgain(Goal goal, bool afterEnter, Call call)
    {
        var now = FocusedIn(Look(default, call))?.Field;
        var hasMoved = !goal.IsMetBy(now);
        // Enter is a character of a text that has lines. In any other field it can move the focus, and like the keyboard's side
        // of the move that shows some frames late.
        if (!(hasMoved && goal.IsFill) && (hasMoved || (afterEnter && (ReadIme(call).Kind & MultiLine) == 0)))
        {
            call.Wait(Secrets.Lasts);
            now = FocusedIn(Look(default, call))?.Field;
        }

        if (goal.IsFill && !goal.IsMetBy(now))
        {
            throw new DriverFailureException(
                new DriverFailure(
                    DriverErrorCode.ElementNotActionable,
                    $"{call.Label}: the field lost the focus before all of the text was in it"
                ).WithHint("the app moved the focus on: take a snapshot, and fill each field with its own part")
            );
        }

        RefuseSecret(Secrets.IsSecret(ReadIme(call).Kind) || (now is not null && Secrets.IsPassword(now)), call);
        return goal with { Field = now };
    }

    /// <summary>Hands a text to the field with the focus as a keyboard does, and answers with the type of the field that took it.</summary>
    private uint? SendText(string text, uint? delayMs, Goal goal, Call call)
    {
        uint? kind = null;
        var afterEnter = false;
        foreach (var (at, piece) in Pieces(text, delayMs is not null).Index())
        {
            var enterWasSent = afterEnter;
            afterEnter = piece is null;
            After(at > 0, () =>
            {
                if (delayMs is { } delay && at > 0)
                {
                    call.Wait(TimeSpan.FromMilliseconds(delay));
                }

                if (at > 0 && (enterWasSent || delayMs is not null || goal.IsFill))
                {
                    goal = LookAgain(goal, enterWasSent, call);
                }

                if (piece is null)
                {
                    Press(Key.Enter, call);
                }
                else
                {
                    var answer = _control.Deliver($"input text {Posix.Json(piece)}", () => Refused(call), call);
                    kind = Secrets.KindIn(answer);
                }
            });
        }

        return kind;
    }

    /// <summary>
    /// Waits until the keyboard's side of the focus is the focused field's own, and not still the last one's. Answers with the
    /// field, its type, and whether it is known to be no password.
    /// </summary>
    private (Focused? Now, uint Kind, bool IsPlain) SettledFocus(Call call)
    {
        var started = Call.Now;
        (Ime Ime, Goal Goal, TimeSpan At)? since = null;
        while (true)
        {
            var now = FocusedIn(Look(default, call));
            var ime = ReadIme(call);
            var known = now is null ? null : Secrets.MayShow(now.Field);
            if (known == false || (known == true && ime.Kind != 0 && !Secrets.IsSecret(ime.Kind)))
            {
                return (now, ime.Kind, known == true);
            }

            var field = now?.Field;
            var at = since is { } last && last.Ime == ime && last.Goal.IsMetBy(field) ? last.At : Call.Now;
            since = (ime, new Goal(field, IsFill: false), at);
            // A field with no name of its own, or one that hides, is never known, and there the keyboard alone tells.
            var isNameless = now?.Field.Key is null;
            if ((Call.Now - at >= Secrets.Lasts && (isNameless || ime.Kind == 0)) || Call.Now - started >= Input.Focus)
            {
                return (now, ime.Kind, isNameless && !Secrets.IsSecret(ime.Kind));
            }

            call.Wait(InputPoll);
        }
    }

    [SlopwatchSuppress("SW003", "As upstream: what came of it shows elsewhere")]
    private void TypeIntoFocus(TypeParams parameters, Call call)
    {
        void Secret(bool secret) => RefuseSecret(secret && parameters.Text.Length > 0, call);
        Secret(parameters.Sensitive);
        var (before, taken, isPlain) = SettledFocus(call);
        if (taken == 0)
        {
            throw new DriverFailureException(Refused(call));
        }

        Secret(!isPlain);
        var goal = new Goal(before?.Field, IsFill: false);
        var kind = SendText(parameters.Text, parameters.KeyDelayMs, goal, call);
        if (before is null || kind is not { } shown)
        {
            return;
        }

        // The field that shows more than it did is the one whose type came back.
        (Focused Now, bool Fits)? after = null;
        try
        {
            after = Shown(Shows, call.Capped(Shows), text => text != before.Text);
        }
        catch (DriverFailureException)
        {
            // What matters is whether the call itself is over.
        }

        After(true, call.Check);
        if (after is { Fits: true } found && found.Now.Field.Key == before.Field.Key && found.Now.Field.Key is { } key)
        {
            Secrets.Learn(key, shown);
        }
    }

    private void Press(Key key, Call call) => SendKey(KeyName(key), call);

    private void SendKey(string name, Call call) => _control.Act($"input key {name}", call);

    private void PressHardware(HardwareButton button, Call call)
    {
        switch (button)
        {
            case HardwareButton.VolumeUp:
                SendKey("VOLUME_UP", call);
                break;
            case HardwareButton.VolumeDown:
                SendKey("VOLUME_DOWN", call);
                break;
            default:
                throw new DriverFailureException(
                    DriverFailure.Unsupported($"{call.Label}: apksim has no power button")
                );
        }
    }

    /// <summary>Moves the focus on until no field wants a keyboard. Nothing is drawn for one, and going back would leave the screen.</summary>
    private void CloseKeyboard(Call call)
    {
        for (var tab = 0; tab < MostTabs; tab++)
        {
            var ime = After(tab > 0, () => ReadIme(call));
            if (!ime.Requested || ime.Kind == 0 || (ime.Kind & MultiLine) != 0)
            {
                break;
            }

            After(tab > 0, () => SendKey("TAB", call));
        }
    }

    /// <summary>An app ends when it goes back from its first screen, sometimes before it answered.</summary>
    [SlopwatchSuppress("SW003", "As upstream: what came of it shows elsewhere")]
    private void GoBack(Call call)
    {
        try
        {
            _control.Act("back", call);
        }
        catch (DriverFailureException failure)
            when (failure.Failure is { Delivered: true, Code: DriverErrorCode.AppNotOpen })
        {
            // It went.
        }
    }

    private void AnswerAlert(AlertAction action, Call call)
    {
        var at = this.AimAtAlert(action, call);
        Finger("tap", at, call);
    }

    /// <summary>
    /// The engine keeps a log of what is typed and writes it to the disk when the app crashes, whoever started the app. Nothing
    /// turns that off.
    /// </summary>
    private static void RefuseSecret(bool sensitive, Call call)
    {
        if (!sensitive)
        {
            return;
        }

        throw new DriverFailureException(
            DriverFailure
                .Unsupported(
                    $"{call.Label}: apksim writes typed text to its crash reports, so it gets no sensitive text"
                )
                .WithHint(
                    "use an Android emulator for sensitive fields; a field that is no password can count as one until it had the focus, so tap it and try again"
                )
        );
    }

    private static DriverFailure Refused(Call call) =>
        new DriverFailure(
            DriverErrorCode.ElementNotActionable,
            $"{call.Label}: no field with the focus takes the text"
        ).WithHint("tap a text field first, or fill it");
}
