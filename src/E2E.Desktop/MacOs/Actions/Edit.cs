// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;

namespace E2E.Desktop.MacOs;

/// <summary>A text edit a Command shortcut stands for. Upstream's <c>Edit</c> in <c>actions/edit.rs</c>.</summary>
internal enum Edit
{
    SelectAll,
    Copy,
    Cut,
    Paste,
}

/// <summary>
/// Whether a press may do Select All, Copy, Cut, and Paste on the focused text of an app in the background through accessibility, and
/// what a Paste then inserts. Upstream's <c>BackgroundEdits</c>.
/// </summary>
internal abstract record BackgroundEdits
{
    /// <summary>The key goes to the app as before: for a caller that keeps no copied text, which a Cut done this way would lose.</summary>
    public sealed record Off : BackgroundEdits;

    /// <summary>The edits are done through accessibility, and a Paste inserts <paramref name="Paste"/>, the text the caller copied last.</summary>
    public sealed record On(string? Paste) : BackgroundEdits;
}

/// <summary>
/// Select All, Copy, Cut, and Paste in an app in the background, done through the focused text's accessibility attributes. AppKit
/// disables those menu items while the app has no key window (<c>Menus</c>), so their keys would do nothing, but the attributes still
/// answer. Copied text is handed back to the engine's session and never put on the system clipboard, which is the user's. Upstream's
/// <c>actions/edit.rs</c>.
/// </summary>
internal static partial class Actions
{
    /// <summary>The edit a combo stands for: Command with A, C, X, or V and no other modifier. Upstream's <c>Edit::of</c>.</summary>
    internal static Edit? EditOf(Input.Combo combo) =>
        combo.MenuEquivalent() is { } equivalent ? EditFor(equivalent) : null;

    /// <summary>The edit for a menu key equivalent: its character and its modifiers besides Command. Upstream's <c>edit_for</c>.</summary>
    internal static Edit? EditFor((Rune Character, long Modifiers) equivalent) =>
        equivalent switch
        {
            ({ Value: 'a' }, 0) => Edit.SelectAll,
            ({ Value: 'c' }, 0) => Edit.Copy,
            ({ Value: 'x' }, 0) => Edit.Cut,
            ({ Value: 'v' }, 0) => Edit.Paste,
            _ => null,
        };

    private static string Label(this Edit edit) =>
        edit switch
        {
            Edit.SelectAll => "select all",
            Edit.Copy => "copy",
            Edit.Cut => "cut",
            _ => "paste",
        };

    /// <summary>
    /// How long a text is, in UTF-16 units, as the app answers it: its character count, else its value's length. A stall fails as one; a
    /// text that answers neither has no length to read.
    /// </summary>
    private static int? TextLength(Element element, string what)
    {
        var counted = element.Attribute("AXNumberOfCharacters");
        if (counted.IsOk && counted.Value is AxValue.NumberValue count && count.Value >= 0.0)
        {
            return (int)count.Value;
        }

        if (!counted.IsOk && counted.Error == AxError.CannotComplete)
        {
            throw Unread(AxError.CannotComplete, what);
        }

        return ValueText(element)?.Length;
    }

    /// <summary>Whether a text is a password field, whose text AppKit never copies.</summary>
    private static bool Secure(Element element) =>
        element.Text("AXRole") == "AXSecureTextField" || element.Text("AXSubrole") == "AXSecureTextField";

    /// <summary>
    /// Does <paramref name="edit"/> on the text that holds the focus of <paramref name="pid"/>, an app in the background whose key window the
    /// caller checked. The text must be in <paramref name="window"/>, the window the key is for: the app can move its focus to another window
    /// after that check. <paramref name="control"/>, a locator's, must be that text. <paramref name="paste"/> is what a Paste inserts: the text the
    /// session copied last.
    /// <para>
    /// False when the focused element is not a text this can edit (no text selection, or one it cannot read or write): the caller then sends the
    /// key as before. True when the edit is done; <paramref name="copied"/> holds the text a Copy or Cut took. Upstream's <c>in_background</c>.
    /// </para>
    /// </summary>
    private static bool InBackground(
        int pid,
        Element window,
        Edit edit,
        Element? control,
        string? paste,
        Instant deadline,
        out string? copied
    )
    {
        copied = null;
        var what = edit.Label();
        if (ElementAttribute(Element.Application(pid), "AXFocusedUIElement", what) is not { } text)
        {
            return false;
        }

        // A text that names no window gets the key, whose route checks the key window again. A sheet or alert on the window counts as it, as
        // for the key window: some toolkits answer the sheet for a field in it.
        if (ElementAttribute(text, "AXWindow", what) is not { } own)
        {
            return false;
        }

        if (!Holds(own, window, what))
        {
            throw Failure.Refused(
                Codes.ActionFailed,
                $"{what}: the focused field moved to another window of the app before the edit, so nothing was sent"
            );
        }

        if (control is not null && !Element.Same(control, text))
        {
            throw Failure.Refused(
                Codes.ActionFailed,
                "the control lost keyboard focus before the key was sent, so nothing was sent"
            );
        }

        var range = text.Attribute("AXSelectedTextRange");
        if (!range.IsOk && range.Error == AxError.CannotComplete)
        {
            throw Unread(AxError.CannotComplete, what);
        }

        if (range.Value is not AxValue.RangeValue(var start, var selected))
        {
            return false;
        }

        // AppKit never copies a password field's text, and takes no text into one through accessibility: its selected text cannot be set. A key
        // would do nothing either, so it is refused here, not sent.
        if (edit != Edit.SelectAll && Secure(text))
        {
            var why =
                edit == Edit.Paste
                    ? "takes no pasted text in the background; use fill()"
                    : "never gives its text to be copied";
            throw Failure
                .Refused(
                    Codes.ActionFailed,
                    $"{what}: the focused field is a password field, which {why}; nothing was sent"
                )
                .WithDetail("cause", "password_field");
        }

        switch (edit)
        {
            case Edit.SelectAll:
                try
                {
                    SelectAll(text, deadline);
                    return true;
                }
                catch (Failure failure)
                    when (failure is { Code: Codes.ActionNotSupported, Delivery: Delivery.NotDelivered })
                {
                    // A text whose selection cannot be set gets the key, as before.
                    return false;
                }

            case Edit.Copy
            or Edit.Cut:
            {
                if (selected == 0)
                {
                    throw Failure
                        .Refused(
                            Codes.ActionFailed,
                            $"{what}: no text is selected in the focused field, so there is nothing to {what}; nothing was sent. Select text first, for example with ControlOrMeta+a"
                        )
                        .WithDetail("cause", "nothing_selected");
                }

                var read = Stalled(text.Attribute("AXSelectedText"));
                if (!read.IsOk)
                {
                    throw Unread(read.Error, what);
                }

                if (read.Value is not AxValue.TextValue { Value: { Length: > 0 } taken })
                {
                    return false;
                }

                if (edit == Edit.Cut)
                {
                    if (!Settable(text, "AXSelectedText", what))
                    {
                        return false;
                    }

                    var before = TextLength(text, what);
                    ReplaceSelection(text, "", start, selected, before, deadline, what);
                }

                copied = taken;
                return true;
            }

            default:
            {
                if (!Settable(text, "AXSelectedText", what))
                {
                    return false;
                }

                if (paste is null)
                {
                    throw Failure
                        .Refused(
                            Codes.ActionFailed,
                            "paste: nothing was copied in this session, so nothing was sent. In an app in the background, Paste inserts only text this session copied or cut there (ControlOrMeta+c or ControlOrMeta+x), never the system clipboard: use type() or fill() to enter other text"
                        )
                        .WithDetail("cause", "nothing_copied");
                }

                var before = TextLength(text, what);
                ReplaceSelection(text, paste, start, selected, before, deadline, what);
                return true;
            }
        }
    }

    /// <summary>
    /// Replaces the <paramref name="selected"/> units of <paramref name="text"/> at <paramref name="start"/> with <paramref name="with"/>,
    /// and waits for the text to show it: its length moves by the difference, or, when it has none to read or the new text is as long as the
    /// old, the caret lands after the new text. Upstream's <c>replace_selection</c>.
    /// </summary>
    private static void ReplaceSelection(
        Element text,
        string with,
        long start,
        long selected,
        int? before,
        Instant deadline,
        string what
    )
    {
        var inserted = with.Length;
        Go(what);
        var written = text.SetText("AXSelectedText", with);
        if (written != AxError.Success)
        {
            throw WriteFailed(written, what);
        }

        bool done;
        if (before is { } length && inserted != selected)
        {
            var after = Math.Max(length + inserted - selected, 0);
            done = Until(deadline, () =>
                text.Attribute("AXNumberOfCharacters") is { IsOk: true, Value: AxValue.NumberValue count }
                    && (long)count.Value == after
                || ValueText(text) is { } value && value.Length == after
            );
        }
        else
        {
            done = Until(deadline, () =>
                text.Attribute("AXSelectedTextRange") is { IsOk: true, Value: AxValue.RangeValue { Length: 0 } caret }
                && caret.Start == start + inserted
            );
        }

        if (!done)
        {
            throw Failure.Unconfirmed(Codes.ActionFailed, $"{what}: the field's text did not change as expected");
        }
    }
}
