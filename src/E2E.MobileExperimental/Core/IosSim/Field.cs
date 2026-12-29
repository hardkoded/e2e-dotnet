// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;

namespace E2E.MobileExperimental.Core.IosSim;

// Replaces what a text field holds by its keys, and makes sure that no other field gets them. Upstream's
// `ios_sim/field.rs`.
//
// The keys go to whatever has the focus, and the app may move that at any time. So the field is looked up again after each
// wait and before anything is selected, deleted, or typed.

internal enum TypedKind
{
    /// <summary>All of it, or what the app made of it.</summary>
    Whole,

    /// <summary>The start of it. Until it stops changing, that is all that has arrived so far.</summary>
    Start,

    /// <summary>Only some of it, or in another order.</summary>
    Garbled,

    /// <summary>Either the form the app gives the text or what is left of it.</summary>
    Unsure,

    /// <summary>What it held before.</summary>
    Old,

    Nothing,

    /// <summary>Nobody knows: the app took the focus away, or gave it to another field.</summary>
    Left,
}

/// <summary>
/// What a field holds, next to what was typed into it. Upstream's <c>Typed</c>: <see cref="Text"/> is what did not follow a
/// start, and what an unsure field shows.
/// </summary>
internal readonly record struct Typed(TypedKind Kind, string? Text = null)
{
    public static Typed Whole => new(TypedKind.Whole);

    public static Typed Garbled => new(TypedKind.Garbled);

    public static Typed Old => new(TypedKind.Old);

    public static Typed Nothing => new(TypedKind.Nothing);

    public static Typed Left => new(TypedKind.Left);

    public static Typed Start(string rest) => new(TypedKind.Start, rest);

    public static Typed Unsure(string now) => new(TypedKind.Unsure, now);
}

/// <summary>What a field is called, which it keeps while it moves and its text changes.</summary>
internal sealed record Name(ushort Kind, bool Secure, string Identifier, string Label, string Placeholder)
{
    public static Name Of(Element element) =>
        new(element.Kind, element.IsSecure(), element.Identifier, element.Label, element.Placeholder);

    /// <summary>
    /// Whether this is the other name, of a field with text, once the field is empty: React Native then adds the placeholder of
    /// a field with several lines to its label.
    /// </summary>
    public bool IsEmptied(Name filled) =>
        Label.StartsWith(filled.Label, StringComparison.Ordinal)
        && (filled.Label.Length == 0 || Label[filled.Label.Length..].StartsWith(' '))
        && this with { Label = filled.Label } == filled;
}

/// <summary>How a field is known again on a later screen.</summary>
/// <param name="Name">What it is called.</param>
/// <param name="Position">Its place among the fields that are called the same.</param>
/// <param name="Address">The element's address.</param>
/// <param name="Filled">Whether it held text.</param>
internal sealed record Naming(Name Name, int Position, string Address, bool Filled)
{
    public static Naming? OfFocused(IReadOnlyList<Element> elements)
    {
        for (var at = 0; at < elements.Count; at++)
        {
            var field = elements[at];
            if (field.IsField() && field.IsFocused())
            {
                var name = Name.Of(field);
                var position = elements.Take(at).Count(element => Name.Of(element) == name);
                return new Naming(name, position, field.Address, field.IsFilled());
            }
        }

        return null;
    }

    /// <summary>The field on a later screen, and null once another one has the focus, or none, or it hides its text no longer.</summary>
    public Element? Find(IReadOnlyList<Element> elements)
    {
        if (OfFocused(elements) is not { } now)
        {
            return null;
        }

        var isCalledTheSame = Name == now.Name && Position == now.Position;
        return isCalledTheSame || (DiffersByHint(now) && IsSameControl(now, elements)) ? Field.Focused(elements) : null;
    }

    private bool DiffersByHint(Naming now) =>
        (Filled, now.Filled) switch
        {
            (true, false) => now.Name.IsEmptied(Name),
            (false, true) => Name.IsEmptied(now.Name),
            _ => false,
        };

    private bool IsSameControl(Naming now, IReadOnlyList<Element> elements)
    {
        if (!(Address.Length == 0 || now.Address.Length == 0))
        {
            return Address == now.Address;
        }

        var identifier = Name.Identifier;
        return identifier.Length != 0
            && elements.Count(element => element.IsField() && element.Identifier == identifier) == 1;
    }

    /// <summary>The field on another screen, whether it has the focus there or not.</summary>
    public Element? Place(IReadOnlyList<Element> elements) =>
        elements.Where(element => Name.Of(element) == Name).ElementAtOrDefault(Position);
}

/// <summary>The field a text is for. A null <see cref="Named"/> is upstream's <c>Target::Hidden</c>.</summary>
internal sealed record Target(Naming? Named)
{
    /// <summary>It hides from accessibility. The keyboard alone shows that it has the focus.</summary>
    public static Target Hidden { get; } = new((Naming?)null);

    public static Target OfFocused(IReadOnlyList<Element> elements) =>
        Naming.OfFocused(elements) is { } named ? new Target(named) : Hidden;

    public bool HasFocus(IReadOnlyList<Element> elements) =>
        Named is { } named ? named.Find(elements) is not null : elements.Count > 0 && Field.Focused(elements) is null;
}

/// <summary>What became of one more character.</summary>
internal enum More
{
    Taken,
    Full,
    Left,
}

/// <summary>A tap that is to give a field the focus.</summary>
/// <param name="Before">What the screen showed before it.</param>
/// <param name="At">Where it is.</param>
/// <param name="Sensitive">Whether the field gets a secret, which may go to no other.</param>
internal sealed record Touch(IReadOnlyList<Element> Before, Point At, bool Sensitive)
{
    public bool IsOn(Element field)
    {
        var (x, y, width, height) = field.Frame;
        return At.X >= x - 1.0 && At.X <= x + width + 1.0 && At.Y >= y - 1.0 && At.Y <= y + height + 1.0;
    }

    public bool IsFor(Target target) => target.Named is { } named && named.Place(Before) is { } field && IsOn(field);
}

/// <summary>What has the focus after a tap.</summary>
/// <param name="Field">
/// How the field looked then. Null when it hides from accessibility, and shows only by its keyboard that it has the focus.
/// </param>
/// <param name="Target">The field a text is for.</param>
/// <param name="Newly">Whether it needed the tap.</param>
internal sealed record Focused(Element? Field, Target Target, bool Newly);

internal static class Field
{
    /// <summary>Between two looks at something that changes in its own time.</summary>
    public static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(40);

    /// <summary>Text this long is pasted, since a field takes about 8 ms for each key.</summary>
    public const int PasteFrom = 300;

    /// <summary><paramref name="before"/> is what the field held before the fill, and <paramref name="old"/> what it held when the text was typed.</summary>
    public static Typed Compare(string text, string before, string old, Element field)
    {
        // A line break at the end may have sent the text off.
        var expected = text.TrimEnd('\n');
        var sent = expected.Length < text.Length;
        if (!field.IsFilled())
        {
            if (field.MayBeFilled() && expected.Length != 0)
            {
                var holdsAll = field.IsSecure() ? Count(field.Value) == Count(expected) : field.Value == expected;
                if (holdsAll)
                {
                    return Typed.Whole;
                }

                if (!field.IsSecure() && field.Value == before)
                {
                    return Typed.Old;
                }
            }

            return expected.Length == 0 || sent ? Typed.Whole : Typed.Nothing;
        }

        var value = field.Value.TrimEnd('\n');
        if (field.IsSecure())
        {
            var rest = string.Concat(expected.EnumerateRunes().Skip(Count(value)));
            return rest.Length == 0 ? Typed.Whole : Typed.Start(rest);
        }

        if (value != expected && value == before.TrimEnd('\n') && !Typing.IsFormOf(value, expected))
        {
            return Typed.Old;
        }

        var kept = Typing.Kept(value, old.TrimEnd('\n'), expected);
        return kept.Kind switch
        {
            KeptKind.Whole => Typed.Whole,
            KeptKind.Unsure => Typed.Unsure(value),
            KeptKind.Old => Typed.Old,
            KeptKind.Start => Typed.Start(kept.Rest!),
            _ => Typed.Garbled,
        };
    }

    public static Element? Focused(IReadOnlyList<Element> elements) =>
        elements.FirstOrDefault(element => element.IsField() && element.IsFocused());

    /// <summary>
    /// Whether the field with the focus has the text that was pasted. <paramref name="isRead"/> tells that the app had the time
    /// to read it, which has to do where nothing shows it: in no field, or in one whose placeholder is the same words.
    /// </summary>
    public static bool TookPaste(Element? before, Element? now, string text, bool isRead)
    {
        if (now is null)
        {
            return isRead;
        }

        return before is null || before.Value != now.Value || (isRead && now.MayBeFilled() && now.Value == text);
    }

    public static string HeldBy(Element field) => field.IsFilled() ? field.Value : string.Empty;

    public static DriverFailureException LostFocus(Call call) =>
        new(
            new DriverFailure(
                DriverErrorCode.ElementNotActionable,
                $"{call.Label}: the field lost the focus, or changed whether it hides its text, before it was seen to hold the text"
            ).WithHint(
                "wait until the form is ready before the fill, and fill fields that move the focus on by themselves one at a time"
            )
        );

    public static bool NeedsShift(string text) =>
        text.EnumerateRunes().Any(rune => Hid.UsKey(rune) is { Shifted: true });

    /// <summary>The keys go to whoever has the focus, so what cannot be typed is refused before anything is touched.</summary>
    public static void CheckTypeable(string text, bool sensitive)
    {
        if (sensitive && text.EnumerateRunes().Any(rune => Hid.UsKey(rune) is null))
        {
            throw new DriverFailureException(
                DriverFailure.Unsupported(
                    "a sensitive text can hold only what a US keyboard types, since other characters go through the clipboard"
                )
            );
        }
    }

    public static bool NeedsPaste(string text, bool sensitive, uint? keyDelayMs) =>
        !sensitive
        && (
            text.EnumerateRunes().Any(rune => Hid.UsKey(rune) is null)
            || (keyDelayMs is null && Count(text) >= PasteFrom)
        );

    private static int Count(string text) => text.EnumerateRunes().Count();
}

/// <summary>A simulator as far as typing goes, and how a field is filled with that. Upstream's trait <c>Keyboard</c>.</summary>
internal abstract class Keyboard
{
    /// <summary>Between two keys while an app brings up the keyboard. Right after a launch, a React Native app lost some at 8 ms.</summary>
    private static readonly TimeSpan s_busyPace = TimeSpan.FromMilliseconds(12);

    /// <summary>Between two keys for an app that lost some.</summary>
    private static readonly TimeSpan s_slowPace = TimeSpan.FromMilliseconds(40);

    /// <summary>How long an app may take to read the keys of a keyboard. The last ones are lost when it is gone before that.</summary>
    private static readonly TimeSpan s_read = TimeSpan.FromMilliseconds(100);

    /// <summary>An app that puts its text back lets the field be empty for a moment.</summary>
    private static readonly TimeSpan s_staysEmpty = TimeSpan.FromMilliseconds(150);

    private static readonly TimeSpan s_shows = TimeSpan.FromMilliseconds(300);

    /// <summary>Everything the app in front shows.</summary>
    public abstract IReadOnlyList<Element> Shown(Call call);

    /// <summary>Whether the software keyboard is among what is shown.</summary>
    public abstract bool ShowsKeyboard(IReadOnlyList<Element> shown);

    /// <summary>Needs Shift.</summary>
    public abstract void SelectAll(Call call);

    /// <summary>Deletes the last line. Needs no Shift.</summary>
    public abstract void DeleteLine(Call call);

    public abstract void Backspace(Call call);

    public abstract void TypeKeys(IEnumerable<Rune> text, TimeSpan pace, Call call);

    /// <summary>Pastes the text, and puts back what the clipboard held.</summary>
    public abstract void Paste(string text, Target? target, Call call);

    /// <summary>Whether the system ignores Shift right now.</summary>
    public abstract bool DropsShift();

    /// <summary>
    /// Runs <paramref name="work"/> with a hardware keyboard attached. The software one is hidden meanwhile, and iOS brings it
    /// back about a second after the other left. This waits for that, since it would cover what the next touch is aimed at.
    /// </summary>
    public abstract T WithHardwareKeyboard<T>(Call call, Func<T> work);

    /// <summary>Looks until <paramref name="done"/>, or for <paramref name="limit"/>, and answers which of them ended it.</summary>
    public bool Until(TimeSpan limit, Call call, Func<bool> done) =>
        call.Until(limit, Field.Poll, () => done() ? new object() : null) is not null;

    /// <summary>
    /// Taps a field unless it has the focus, and answers what has it then, or null when no field took it within
    /// <paramref name="limit"/>. The app may move the focus on before the first look after the tap, so a secret is refused when
    /// that finds it elsewhere.
    /// </summary>
    public Focused? TakeFocus(Touch touch, TimeSpan limit, Call call, Action tap)
    {
        var earlier = Field.Focused(touch.Before);
        var was = Target.OfFocused(touch.Before);
        if (earlier is not null && touch.IsOn(earlier))
        {
            return new Focused(earlier, was, Newly: false);
        }

        var keyboardWas = ShowsKeyboard(touch.Before);
        tap();
        // A tap on a field's label may focus a field that is beside the point.
        bool IsNew(Element field) =>
            earlier is null
            || (field.Identifier, field.Label, field.Frame) != (earlier.Identifier, earlier.Label, earlier.Frame);

        Element? taken = null;
        var target = Target.Hidden;
        var keyboardIs = false;
        Until(limit, call, () =>
        {
            var elements = Shown(call);
            keyboardIs = ShowsKeyboard(elements);
            if (Field.Focused(elements) is not { } now || !(touch.IsOn(now) || IsNew(now)))
            {
                return false;
            }

            var hasIt = Target.OfFocused(elements);
            if (!touch.IsOn(now) && was.HasFocus(elements))
            {
                // The field that had the focus before only moved (for example, a validation message shifted it).
                return false;
            }

            if (touch.Sensitive && !touch.IsFor(hasIt))
            {
                throw Field.LostFocus(call);
            }

            (taken, target) = (now, hasIt);
            return true;
        });
        var took = taken is not null || (!touch.Sensitive && keyboardIs && !keyboardWas);
        return took ? new Focused(taken, target, Newly: true) : null;
    }

    /// <summary>
    /// Refuses to type when nothing would take the keys. A field that hides from accessibility shows by its keyboard alone. An
    /// app that redraws may have no focus for a moment.
    /// </summary>
    public void NeedFocus(Call call)
    {
        var takesKeys = Until(s_shows, call, () =>
        {
            var elements = Shown(call);
            return Field.Focused(elements) is not null || ShowsKeyboard(elements);
        });
        if (!takesKeys)
        {
            throw new DriverFailureException(
                new DriverFailure(
                    DriverErrorCode.ElementNotActionable,
                    $"{call.Label}: no field has the focus"
                ).WithHint("tap the field first, or fill it")
            );
        }
    }

    /// <summary>Refuses to go on once the focus is not in the target. An app that redraws may have none for a moment.</summary>
    public void Confirm(Target target, Call call)
    {
        var holds = false;
        Until(s_shows, call, () =>
        {
            var elements = Shown(call);
            holds = target.HasFocus(elements);
            return holds || Field.Focused(elements) is not null;
        });
        if (!holds)
        {
            throw Field.LostFocus(call);
        }
    }

    /// <summary>
    /// Runs <paramref name="work"/> with a hardware keyboard attached. That takes up to a second, in which the app may move the
    /// focus, so the target has to have it still.
    /// </summary>
    public T Switched<T>(Target? target, Call call, Func<T> work) => WithHardwareKeyboard(call, () =>
        {
            if (target is not null)
            {
                Confirm(target, call);
            }

            return work();
        });

    /// <summary>Runs <paramref name="work"/>, whose keys need Shift if <paramref name="shifts"/> says so, with what the system takes for Shift to count.</summary>
    protected T WithShift<T>(bool shifts, Target? target, Call call, Func<T> work)
    {
        if (!shifts || !DropsShift())
        {
            return work();
        }

        return Switched(target, call, () =>
        {
            var done = work();
            call.Wait(s_read);
            return done;
        });
    }

    /// <summary>Replaces what the field holds, which has the focus.</summary>
    public void FillField(string text, FillParams @params, Focused on, Call call)
    {
        var (field, target) = (on.Field, on.Target);
        // A field that is not known to be empty gets all it holds selected, which takes Shift too.
        // One that shows the words of its placeholder may hold them. That is seen once text is typed after them, and is taken for
        // text here only where nothing would show it.
        bool HidesIt(Element shown) =>
            shown.IsSecure() || text.Length == 0 || Field.NeedsPaste(text, @params.Sensitive, @params.KeyDelayMs);
        var filled = field is null || field.IsFilled() || (field.MayBeFilled() && HidesIt(field));
        if (filled && DropsShift() && !Field.NeedsShift(text) && field is not null && field.HasOneLine())
        {
            filled = !Empties(target, call);
        }

        WithShift(Field.NeedsShift(text) || filled, target, call, () =>
        {
            FillFocused(text, @params, on, filled, call);
            return true;
        });
    }

    /// <summary>Deletes what a field with a single line holds, and answers whether it is empty then. An app may keep its text.</summary>
    private bool Empties(Target target, Call call)
    {
        DeleteLine(call);
        return Until(TimeSpan.FromMilliseconds(200), call, () =>
        {
            if (target.Named is not { } named)
            {
                return false;
            }

            return named.Find(Shown(call)) is { } field ? !field.IsFilled() : throw Field.LostFocus(call);
        });
    }

    /// <summary><paramref name="filled"/> tells whether the field still holds what it did when it got the focus.</summary>
    private void FillFocused(string text, FillParams @params, Focused on, bool filled, Call call)
    {
        var (field, target) = (on.Field, on.Target);
        var pastes = Field.NeedsPaste(text, @params.Sensitive, @params.KeyDelayMs);
        if (filled)
        {
            SelectAll(call);
            if (text.Length == 0 || pastes || field is null || field.IsSecure())
            {
                Clear(target, call);
            }
        }

        if (pastes)
        {
            Paste(text, target, call);
            return;
        }

        var pace = TimeSpan.FromMilliseconds(@params.KeyDelayMs ?? 0);
        // While the keyboard slides in, the app is busy, and one that sets the field's text on each key, as React Native
        // does, can lose some.
        var busyUntil = Call.Now + (on.Newly ? TimeSpan.FromMilliseconds(600) : TimeSpan.Zero);
        var mayLeave = Enter(text, target, @params.Sensitive, busyUntil, pace, call);
        if (target.Named is not { } named || text.Length == 0)
        {
            return;
        }

        var before = field?.Value ?? string.Empty;
        var old = before;
        string? unsure = null;
        var slowly = false;
        var slow = pace > s_slowPace ? pace : s_slowPace;
        while (true)
        {
            var typed = WaitForText(text, before, old, named, call);
            var surely = typed.Kind is TypedKind.Unsure or TypedKind.Old;
            switch (typed.Kind)
            {
                case TypedKind.Whole:
                    return;
                case TypedKind.Left when mayLeave:
                    return;
                case TypedKind.Left:
                    throw Field.LostFocus(call);
                // The app shows the same again, though Shift surely counted and the field was emptied, so that is the form it
                // gives the text.
                case TypedKind.Unsure when unsure == typed.Text:
                    return;
                case TypedKind.Unsure when unsure is null:
                    unsure = typed.Text;
                    break;
                case TypedKind.Old when !slowly:
                    unsure = before.TrimEnd('\n');
                    break;
                case TypedKind.Old:
                    throw new DriverFailureException(Typing.Refused(call.Label));
                case TypedKind.Start:
                    var first = typed.Text!.EnumerateRunes().First();
                    var rest = typed.Text![first.Utf16SequenceLength..];
                    switch (TakesMore([first], named, pace, call))
                    {
                        case More.Full:
                            return;
                        case More.Left when named.Name.Secure || (@params.Sensitive && rest.Length != 0):
                            throw Field.LostFocus(call);
                        case More.Left:
                            return;
                    }

                    // It had room for more, so it lost keys. A password does not tell which.
                    if (!named.Name.Secure)
                    {
                        if (@params.Sensitive)
                        {
                            EnterGuarded(rest.EnumerateRunes(), named, slow, call);
                        }
                        else
                        {
                            TypeKeys(rest.EnumerateRunes(), slow, call);
                        }

                        var then = WaitForText(text, "", "", named, call);
                        if (then.Kind is TypedKind.Whole or TypedKind.Left)
                        {
                            return;
                        }

                        if (then.Kind != TypedKind.Unsure || slowly)
                        {
                            throw new DriverFailureException(Typing.Incomplete(call.Label));
                        }

                        unsure = then.Text;
                    }
                    else if (slowly)
                    {
                        throw new DriverFailureException(Typing.Incomplete(call.Label));
                    }

                    break;
                default:
                    if (slowly)
                    {
                        throw new DriverFailureException(Typing.Incomplete(call.Label));
                    }

                    break;
            }

            slowly = true;
            (string Left, bool MayLeave) Again()
            {
                SelectAll(call);
                var left = Empty(named, call);
                return (left, Enter(text, target, @params.Sensitive, Call.Now, slow, call));
            }

            (old, mayLeave) = surely ? Switched(target, call, () =>
                {
                    var done = Again();
                    call.Wait(s_read);
                    return done;
                }) : WithShift(true, target, call, Again);
        }
    }

    /// <summary>
    /// Types the text, and answers whether the app may take the focus away once it has it, as one does that sends off a code
    /// after its last digit. A password field may only after it was seen to hold all the text but the last key: when the
    /// focus left earlier, the rest went elsewhere.
    /// </summary>
    private bool Enter(string text, Target target, bool sensitive, TimeSpan busyUntil, TimeSpan pace, Call call)
    {
        if (target.Named is { } named)
        {
            if (named.Name.Secure)
            {
                return EnterSecret(text, named, pace, call);
            }

            if (sensitive)
            {
                EnterGuarded(text.EnumerateRunes(), named, pace, call);
                return true;
            }
        }

        var keys = text.EnumerateRunes().ToList();
        var typed = 0;
        while (typed < keys.Count && Call.Now < busyUntil)
        {
            TypeKeys(keys.Skip(typed).Take(4), pace > s_busyPace ? pace : s_busyPace, call);
            typed += 4;
        }

        TypeKeys(keys.Skip(typed), pace, call);
        return true;
    }

    /// <summary>
    /// Types a password, each key only once the field has the focus and shows the one before, so none reaches a field that the
    /// app moved on to. Stops at a key that does not show, since the field is full or the app lost it, and leaves it to the
    /// caller to tell.
    /// </summary>
    private bool EnterSecret(string text, Naming named, TimeSpan pace, Call call)
    {
        var typed = 0;
        foreach (var key in text.EnumerateRunes())
        {
            var before = typed++;
            if (!Shows(named, call, value => value.EnumerateRunes().Count() >= before))
            {
                return false;
            }

            TypeKeys([key], pace, call);
        }

        return true;
    }

    /// <summary>
    /// Types a sensitive text into a field that shows it, each key only once the field has the focus and reacted to the one
    /// before. The app may give the text another form, or drop a key, so one that shows no change does not end it.
    /// </summary>
    private void EnterGuarded(IEnumerable<Rune> keys, Naming named, TimeSpan pace, Call call)
    {
        string? last = null;
        foreach (var key in keys)
        {
            var now = string.Empty;
            Shows(named, call, value =>
            {
                now = value;
                return last != value;
            });
            TypeKeys([key], pace, call);
            last = now;
        }
    }

    /// <summary>
    /// Whether the field, which must still have the focus, comes to hold what <paramref name="fits"/>. An app that redraws may
    /// have no focus for a moment.
    /// </summary>
    private bool Shows(Naming named, Call call, Func<string, bool> fits)
    {
        var gap = TimeSpan.FromMilliseconds(8);
        var hasFocus = true;
        var shows = call.Until(s_shows, gap, () =>
        {
            var elements = Shown(call);
            var field = named.Find(elements);
            hasFocus = field is not null;
            if (field is null)
            {
                return Field.Focused(elements) is not null ? throw Field.LostFocus(call) : null;
            }

            // Dots may be the placeholder or a password, whose length is checked once it is typed.
            var held = field.IsSecure() && field.MayBeFilled() ? field.Value : Field.HeldBy(field);
            return fits(held) ? new object() : null;
        });
        return hasFocus ? shows is not null : throw Field.LostFocus(call);
    }

    /// <summary>Types one more character, and answers whether the field took it. One that is full does not.</summary>
    private More TakesMore(IEnumerable<Rune> next, Naming field, TimeSpan pace, Call call)
    {
        var full = TimeSpan.FromMilliseconds(600);
        string? Value() => field.Find(Shown(call))?.Value;
        var before = Value();
        if (before is null)
        {
            return More.Left;
        }

        TypeKeys(next, pace, call);
        string? now = null;
        var changed = Until(full, call, () =>
        {
            now = Value();
            return now != before;
        });
        return now is null ? More.Left
            : changed ? More.Taken
            : More.Full;
    }

    /// <summary>Deletes what is selected, and waits until the field is empty.</summary>
    private void Clear(Target target, Call call)
    {
        Backspace(call);
        var empty = Until(TimeSpan.FromSeconds(1), call, () =>
        {
            var elements = Shown(call);
            if (target.Named is { } named)
            {
                return named.Find(elements) is { } field ? !field.IsFilled() : throw Field.LostFocus(call);
            }

            return Field.Focused(elements) is not null ? throw Field.LostFocus(call) : true;
        });
        if (!empty)
        {
            throw new DriverFailureException(DriverFailure.Engine("the field did not clear"));
        }
    }

    /// <summary>
    /// Deletes what is selected in a field that is typed into again, and answers what it shows then: nothing, or something
    /// else than it did, as a field for an amount may. One that shows the same refuses every change.
    /// </summary>
    private string Empty(Naming named, Call call)
    {
        string Value() => named.Find(Shown(call)) is { } field ? Field.HeldBy(field) : throw Field.LostFocus(call);
        var before = Value();
        Backspace(call);
        var now = before;
        TimeSpan? since = null;
        var emptied = Until(TimeSpan.FromSeconds(1), call, () =>
        {
            now = Value();
            since = now.Length == 0 ? since ?? Call.Now : null;
            return since is { } emptySince && Call.Now - emptySince >= s_staysEmpty;
        });
        var changed = !named.Name.Secure && now != before;
        return emptied || changed ? now : throw new DriverFailureException(Typing.Refused(call.Label));
    }

    /// <summary>Waits until the field holds what was typed, or no longer changes.</summary>
    private Typed WaitForText(string text, string before, string old, Naming named, Call call)
    {
        var unchanged = TimeSpan.FromMilliseconds(300);
        var emptyFor = TimeSpan.FromMilliseconds(1000);
        (string Value, TimeSpan Since)? last = null;
        var typed = Typed.Garbled;
        Until(TimeSpan.FromSeconds(5), call, () =>
        {
            if (named.Find(Shown(call)) is not { } field)
            {
                typed = Typed.Left;
                return true;
            }

            typed = Field.Compare(text, before, old, field);
            var since = last is { } seen && seen.Value == field.Value ? seen.Since : Call.Now;
            last = (field.Value, since);
            var looksEmpty = typed == Typed.Nothing || (typed == Typed.Old && !field.IsFilled());
            return typed == Typed.Whole || Call.Now - since >= (looksEmpty ? emptyFor : unchanged);
        });
        return typed == Typed.Nothing
            ? throw new DriverFailureException(DriverFailure.Engine("the field did not take the text"))
            : typed;
    }
}
