// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Desktop.MacOs;

/// <summary>
/// What a click does to the menus on screen, and the waits for it: a menu a press opened, a pick from a status item's menu, and the status
/// item's own toggle. Rust's <c>actions/menu_clicks.rs</c>.
/// </summary>
internal static partial class Actions
{
    /// <summary>
    /// Waits a moment for a menu an action opened to show, so the next read finds it; an action that opens none waits it out and is still
    /// done. Upstream's <c>menu_clicks::shown</c>.
    /// </summary>
    private static void MenuShown(int pid, int before, Instant deadline) =>
        Until(Instant.Min(deadline, Instant.After(s_menuShowWait)), () => Windows.OpenMenus(pid) > before);

    /// <summary>
    /// Waits a moment for what a press on an item of a status menu does to the menus on screen, <paramref name="before"/> of them: a pick
    /// closes every one, a moment after it lands, and an item with a submenu shows it. What comes next (a read, a press that opens the menu
    /// again) then does not find a menu still closing, or a submenu not shown yet. An item that changes neither waits it out and is still
    /// done. Upstream's <c>menu_clicks::settled</c>.
    /// </summary>
    private static void MenuSettled(int pid, int before, Instant deadline) =>
        Until(Instant.Min(deadline, Instant.After(s_menuShowWait)), () =>
        {
            var open = Windows.OpenMenus(pid);
            return open == 0 || open > before;
        });

    /// <summary>
    /// A click on a status item, as the pointer's: it opens the item's menu, and closes the menu when it is open. A press sent to an item
    /// whose menu is open leaves the menu on screen, so that menu is closed in its place, as a pop-up's is. An item with no menu (one that
    /// shows a popover, or acts by itself) takes the press and nothing is waited for. Upstream's <c>menu_clicks::click_status_item</c>.
    /// </summary>
    private static void ClickStatusItem(Element item, int pid, Instant deadline)
    {
        var found = StatusItems.Menu(item);
        if (!found.IsOk)
        {
            throw Unread(found.Error, "click");
        }

        if (found.Value is not { } menu)
        {
            Perform(item, "AXPress", "click");
            return;
        }

        var showing = StatusItems.Showing(menu);
        if (!showing.IsOk)
        {
            throw Unread(showing.Error, "click");
        }

        if (!showing.Value)
        {
            Perform(item, "AXPress", "click");
            Until(Instant.Min(deadline, Instant.After(s_menuShowWait)), () =>
                StatusItems.Showing(menu) is { IsOk: true, Value: true }
            );
            return;
        }

        // The reads above wait on the app: an action that ran out of time or was cancelled meanwhile sends nothing.
        Go("click");
        if (CloseMenu(pid, menu))
        {
            return;
        }

        throw Failure.Unconfirmed(Codes.ActionFailed, "the status item's menu stayed open");
    }

    /// <summary>
    /// The window an element was read in, which physical input and typing go through. A control of a status item (in its menu, or a
    /// popover it shows) is in none: it takes what accessibility sends to the element itself, and nothing else. Upstream's <c>window_of</c>.
    /// </summary>
    private static Element WindowOf(Entry entry, string what) =>
        entry.Home.Window is { } window
            ? Windows.Find(entry.Pid, window)
            : throw Failure.Refused(
                Codes.ActionNotSupported,
                $"the control belongs to a status item, in no window, and {what} goes through a window"
            );
}
