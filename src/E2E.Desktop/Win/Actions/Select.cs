// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.Versioning;

namespace E2E.Desktop.Win;

/// <content>Choosing an option: a list's or a tab view's item through <c>SelectionItem</c>, and a Win32 combo box through its own messages, which select without opening it. Rust's <c>win/actions/select.rs</c>.</content>
internal static unsafe partial class Actions
{
    /// <summary>Chooses the option named <paramref name="option"/> of a list or a combo box: its item's <c>SelectionItem</c>, with the combo box opened first when its items are listed only while it is open, and closed again after.</summary>
    private static void Select(Element element, string option, Guard guard)
    {
        RequireEnabled(element, "select");
        if (element.NativeWindow() is { } combo && Win32Combo(combo))
        {
            SelectInCombo(element, combo, option, guard);
            return;
        }

        var expand = ExpandCollapse(element);
        var opened = false;
        var (item, available) = FindOption(element, option);
        if (
            item is null
            && expand is not null
            && Or<int?>(() => expand.CurrentExpandCollapseState(), null) == UiaIds.Collapsed
        )
        {
            guard.Go("select");
            try
            {
                expand.Expand();
            }
            catch (ComError error)
            {
                throw Uia.Refused(error, "select");
            }

            opened = true;
        }

        // Once the control was opened, the app has had its input, which closing it does not take back.
        Failure Close(Failure failure)
        {
            if (!opened)
            {
                return failure;
            }

            if (expand is not null)
            {
                Ignore(expand.Collapse);
            }

            return failure.Delivered();
        }

        if (opened)
        {
            Until(guard.Deadline, () =>
            {
                try
                {
                    return FindOption(element, option).Item is not null;
                }
                catch (Failure)
                {
                    return false;
                }
            });
            try
            {
                (item, available) = FindOption(element, option);
            }
            catch (Failure failure)
            {
                throw Close(failure);
            }
        }

        if (item is null)
        {
            throw Close(
                Failure.Refused(Codes.ElementNotFound, Failure.MissingOptionMessage("the control", option, available))
            );
        }

        var pick = SelectionItem(item)
            ?? throw Close(Failure.Refused(Codes.ActionNotSupported, $"the option \"{option}\" cannot be selected"));
        try
        {
            guard.Go("select");
        }
        catch (Failure failure)
        {
            throw Close(failure);
        }

        Failure? outcome = null;
        try
        {
            Choose(item, pick);
            NotifySelection(element);
        }
        catch (ComError error)
        {
            outcome = Uia.Failed(error, "select");
        }

        if (opened && expand is not null)
        {
            Ignore(expand.Collapse);
        }

        if (outcome is not null)
        {
            throw opened ? outcome.Delivered() : outcome;
        }
    }

    /// <summary>Whether a window is a Win32 combo box that keeps its options' text, which its own messages find and choose: one drawn by its app with no text of its own (<c>CBS_OWNERDRAW*</c> without <c>CBS_HASSTRINGS</c>) is chosen through UI Automation.</summary>
    private static bool Win32Combo(nint window)
    {
        const uint cbsOwnerDraw = 0x0030;
        const uint cbsHasStrings = 0x0200;
        var style = WindowList.Style(window);
        return WindowList.ClassName(window).Contains("combobox", StringComparison.OrdinalIgnoreCase)
            && ((style & cbsOwnerDraw) == 0 || (style & cbsHasStrings) != 0);
    }

    /// <summary>
    /// The text a Win32 combo box shows for its selection, read with <c>WM_GETTEXT</c>, whose buffer size Windows holds the copy
    /// to: an option's own text (<c>CB_GETLBTEXT</c>) is copied whole into a buffer of a size it is never told. Null when the
    /// combo box did not answer, or claims more text than any option holds.
    /// </summary>
    private static string? ShownText(nint combo)
    {
        const int maxTextUnits = 1 << 20;
        if (Ask(combo, Native.WmGetTextLength, 0, 0) is not { } length || length < 0 || length > maxTextUnits)
        {
            return null;
        }

        var buffer = new char[(int)length + 1];
        fixed (char* text = buffer)
        {
            if (Ask(combo, Native.WmGetText, (nuint)buffer.Length, (nint)text) is not { } read || read < 0)
            {
                return null;
            }

            return new string(buffer, 0, (int)Math.Min(read, length));
        }
    }

    /// <summary>Whether a Win32 combo box is a non-editable drop-down list (<c>CBS_DROPDOWNLIST</c>, no edit control or undo buffer).</summary>
    private static bool Win32DropdownList(nint window)
    {
        const uint cbsDropDownList = 0x0003;
        return (WindowList.Style(window) & cbsDropDownList) == cbsDropDownList;
    }

    /// <summary>
    /// Restores a Win32 combo box's selection index and displayed text after silent <c>CB_SETCURSEL</c> writes, returning
    /// whether both the selection index and text were verified to match what they were before. <c>CB_SETCURSEL</c> tells no one,
    /// so the selection it had goes back unheard; an editable combo box may show text no option holds, which only
    /// <c>WM_SETTEXT</c> puts back.
    /// </summary>
    private static bool RestoreCombo(nint combo, nint selected, string original)
    {
        const uint cbGetCurSel = 0x0147;
        const uint cbSetCurSel = 0x014E;
        _ = Ask(combo, cbSetCurSel, unchecked((nuint)selected), 0);
        if (ShownText(combo) != original)
        {
            var wide = original + "\0";
            fixed (char* back = wide)
            {
                _ = Ask(combo, Native.WmSetText, 0, (nint)back);
            }
        }

        return Ask(combo, cbGetCurSel, 0, 0) == selected && ShownText(combo) == original;
    }

    /// <summary>
    /// Available option labels of a Win32 combo box for missing-option errors: reads UI Automation descendants when present; for a
    /// non-editable <c>CBS_DROPDOWNLIST</c> with no UIA descendants while closed, probes each item silently via
    /// <c>CB_SETCURSEL</c> + <c>WM_GETTEXT</c> (never <c>CB_GETLBTEXT</c>, which takes no buffer size) and verifies restoration.
    /// Editable combo boxes without UIA descendants omit the list rather than rewriting their edit control and clearing undo
    /// history. Never sends restoration writes after cancellation; fails as delivered when prior probe writes cannot be restored.
    /// </summary>
    private static List<string> ComboOptions(Element element, nint combo, string option, long count, Guard guard)
    {
        const uint cbGetCurSel = 0x0147;
        const uint cbSetCurSel = 0x014E;
        // The list is only a diagnostic: a control that cannot be walked has its items probed below.
        List<string> Listed()
        {
            try
            {
                return FindOption(element, option).Available;
            }
            catch (Failure)
            {
                return [];
            }
        }

        if (Listed() is { Count: > 0 } listed)
        {
            return listed;
        }

        if (count == 0 || !Win32DropdownList(combo))
        {
            return [];
        }

        guard.Go("select");
        if (Ask(combo, cbGetCurSel, 0, 0) is not { } selected || ShownText(combo) is not { } original)
        {
            return [];
        }

        guard.Live("select");
        var available = new List<string>((int)Math.Min(count, 64));
        for (long index = 0; index < count; index++)
        {
            if (index > 0)
            {
                try
                {
                    guard.Go("select");
                }
                catch (Failure failure)
                {
                    if (guard.Run.Cancelled())
                    {
                        throw failure.Delivered();
                    }

                    throw RestoreCombo(combo, selected, original) ? failure : failure.Delivered();
                }
            }

            if (Ask(combo, cbSetCurSel, (nuint)index, 0) == (nint)index && ShownText(combo) is { } text)
            {
                available.Add(text);
            }
        }

        if (guard.Run.Cancelled())
        {
            throw Failure.Unconfirmed(
                Codes.Timeout,
                "select: the action was cancelled before the original selection could be restored"
            );
        }

        if (!RestoreCombo(combo, selected, original))
        {
            throw Failure.Unconfirmed(
                Codes.ActionFailed,
                $"{Failure.MissingOptionMessage("the control", option, available)} (the original selection could not be restored)"
            );
        }

        return available;
    }

    /// <summary>
    /// Chooses an option of a Win32 combo box as the user does from its drop-down list, without opening it. The combo box finds the
    /// options whose text is <paramref name="option"/> (its own search ignores case), and each is selected in turn
    /// (<c>CB_SETCURSEL</c>, which tells no one) until the combo box shows exactly <paramref name="option"/>; with none, or once
    /// the run stops, the selection and the text it had are put back. The parent is then told, as the combo box tells it after a
    /// pick (<c>CBN_SELENDOK</c>, then <c>CBN_SELCHANGE</c>), which is what the app acts on. A list that shows its options only
    /// while open offers UI Automation no item to select, and its Value pattern picks the first option that starts with the text,
    /// so neither is used.
    /// </summary>
    private static void SelectInCombo(Element element, nint combo, string option, Guard guard)
    {
        const uint cbGetCount = 0x0146;
        const uint cbGetCurSel = 0x0147;
        const uint cbSetCurSel = 0x014E;
        const uint cbFindStringExact = 0x0158;
        const nuint cbnSelChange = 1;
        const nuint cbnSelEndOk = 9;
        static Failure Unanswered() =>
            Failure
                .Refused(Codes.AppUnresponsive, "select: the combo box did not answer")
                .WithDetails(Failure.Retryable);
        nint Answer(uint message, nuint wparam, nint lparam) =>
            Ask(combo, message, wparam, lparam) ?? throw Unanswered();
        string Shown() =>
            ShownText(combo)
            ?? throw Failure.Refused(Codes.ActionFailed, "select: the combo box's text could not be read");

        var wanted = option.Trim();
        var text = Mod.TextArg(wanted, "select") + "\0";
        var count = Math.Max((long)Answer(cbGetCount, 0, 0), 0);
        Failure Missing()
        {
            try
            {
                return Failure.Refused(
                    Codes.ElementNotFound,
                    Failure.MissingOptionMessage(
                        "the control",
                        option,
                        ComboOptions(element, combo, option, count, guard)
                    )
                );
            }
            catch (Failure failure)
            {
                return failure;
            }
        }
        // Each search starts after the last match and wraps to the top, so it ends once it comes back to the first.
        var matches = new List<nint>();
        var after = nuint.MaxValue;
        for (long at = 0; at < count; at++)
        {
            nint found;
            fixed (char* searched = text)
            {
                found = Answer(cbFindStringExact, after, (nint)searched);
            }

            if (found < 0 || (matches.Count > 0 && matches[0] == found))
            {
                break;
            }

            matches.Add(found);
            after = (nuint)found;
        }

        if (matches.Count == 0)
        {
            throw Missing();
        }

        var selected = Answer(cbGetCurSel, 0, 0);
        var original = Shown();
        if (matches.Contains(selected) && original.Trim() == wanted)
        {
            return;
        }

        // What is put back is read after the wait for the window, as the app may have moved the selection while this waited,
        // and nothing is put back before this action has written one.
        (nint Selected, string Original)? saved = null;
        void GoOrRestore()
        {
            try
            {
                guard.Go("select");
            }
            catch (Failure failure)
            {
                if (saved is not var (was, text))
                {
                    throw;
                }

                if (guard.Run.Cancelled())
                {
                    throw failure.Delivered();
                }

                throw RestoreCombo(combo, was, text) ? failure : failure.Delivered();
            }
        }

        nint? chosen = null;
        foreach (var index in matches)
        {
            GoOrRestore();
            if (saved is null)
            {
                saved = (Answer(cbGetCurSel, 0, 0), Shown());
                guard.Live("select");
            }

            if (Ask(combo, cbSetCurSel, (nuint)index, 0) == index && ShownText(combo)?.Trim() == wanted)
            {
                chosen = index;
                break;
            }
        }

        if (chosen is not { } pick)
        {
            // Only a different case matched.
            if (saved is var (was, shown))
            {
                if (guard.Run.Cancelled())
                {
                    throw Failure.Unconfirmed(
                        Codes.Timeout,
                        "select: the action was cancelled before the original selection could be restored"
                    );
                }

                if (!RestoreCombo(combo, was, shown))
                {
                    throw Failure.Unconfirmed(
                        Codes.ActionFailed,
                        $"the control has no option \"{option}\" (the original selection could not be restored)"
                    );
                }
            }

            throw Missing();
        }

        GoOrRestore();
        // The app acts on the pick in its handlers, which may open a dialog or stop answering: a notification it did not
        // answer in time was taken, and the pick stands only if the app still answers messages.
        var owner = Native.GetParent(combo);
        if (owner != 0)
        {
            var id = (nuint)(uint)Native.GetDlgCtrlID(combo) & 0xFFFF;
            var unanswered = 0;
            foreach (var code in new[] { cbnSelEndOk, cbnSelChange })
            {
                if (Ask(owner, Native.WmCommand, (code << 16) | id, combo) is null)
                {
                    unanswered++;
                }
            }

            if (unanswered > 0)
            {
                Settled(owner, guard.Deadline, "select", "the change of selection");
            }
        }

        if (Ask(combo, cbGetCurSel, 0, 0) != pick)
        {
            throw Failure.Unconfirmed(
                Codes.ActionFailed,
                $"select: the combo box shows another option than \"{option}\""
            );
        }
    }

    /// <summary>The element that holds another in the control view.</summary>
    private static Element? Parent(Element element)
    {
        try
        {
            return Uia.Automation().ControlViewWalker().GetParentElement(element);
        }
        catch (Exception error) when (error is ComError or Failure)
        {
            return null;
        }
    }

    /// <summary>
    /// Tells the app a Win32 list box's selection changed, as the list box does when the user picks an item: UI Automation selects
    /// an item with <c>LB_SETCURSEL</c>, which notifies no one, so an app that acts on the change (Windows Forms'
    /// <c>SelectedIndexChanged</c>) would never hear of it. Sent only for a list box that notifies its parent (<c>LBS_NOTIFY</c>).
    /// </summary>
    private static void NotifySelection(Element? list)
    {
        const uint lbsNotify = 0x0001;
        const nuint lbnSelChange = 1;
        if (
            list?.NativeWindow() is not { } window
            || !WindowList.ClassName(window).Contains("listbox", StringComparison.OrdinalIgnoreCase)
            || (WindowList.Style(window) & lbsNotify) == 0
        )
        {
            return;
        }

        var owner = Native.GetParent(window);
        if (owner == 0)
        {
            return;
        }

        var id = (nuint)(uint)Native.GetDlgCtrlID(window) & 0xFFFF;
        _ = Ask(owner, Native.WmCommand, (lbnSelChange << 16) | id, window);
    }

    /// <summary>The item of a list or a combo box whose name is <paramref name="option"/>, among the element's descendants, along with every selectable descendant's name for missing-option diagnostics.</summary>
    private static (Element? Item, List<string> Available) FindOption(Element element, string option)
    {
        ElementArray items;
        try
        {
            var condition = Uia.Automation().ControlViewCondition();
            items = element.FindAll(Element.ScopeDescendants, condition);
        }
        catch (ComError error)
        {
            throw Uia.Refused(error, "select");
        }

        var length = Or(items.Length, 0);
        var available = new List<string>();
        for (var index = 0; index < length; index++)
        {
            Element item;
            try
            {
                item = items.GetElement(index);
            }
            catch (ComError)
            {
                continue;
            }

            var named = Or<string?>(() => Uia.Current(item, UiaIds.Name).AsText(), null);
            var selectable = Or(
                () => Uia.Current(item, UiaIds.IsSelectionItemPatternAvailable).AsBool() ?? false,
                false
            );
            if (!selectable)
            {
                continue;
            }

            if (named is not null)
            {
                available.Add(named);
            }

            if (named?.Trim() == option.Trim())
            {
                return (item, available);
            }
        }

        return (null, available);
    }
}
