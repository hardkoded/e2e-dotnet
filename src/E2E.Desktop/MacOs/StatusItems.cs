// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Desktop.MacOs;

/// <summary>
/// The app's status items: what it puts at the right of the menu bar (an <c>NSStatusItem</c>). Accessibility lists them under the app's
/// <c>AXExtrasMenuBar</c>, in no window: each item, the menu it has, and a popover it shows. They are read as a snapshot of their own, a
/// <c>menubar</c> of one node per item, which the surface puts beside the window's. Rust's <c>status_items.rs</c>.
/// </summary>
internal static class StatusItems
{
    /// <summary>The level of a status item in its snapshot: under the app, and under the <c>menubar</c> that holds the items.</summary>
    private const int ItemLevel = 3;

    /// <summary>
    /// Reads the app's status items; null for an app that shows none. A read the app did not answer in time fails, and can be made
    /// again: it is no proof the app shows none. Upstream's <c>snapshot</c>.
    /// </summary>
    public static RawSnapshot? Take(Snapshot.Request request)
    {
        var app = Element.Application(request.Pid);
        var barRead = app.Attribute("AXExtrasMenuBar");
        if (!barRead.IsOk)
        {
            Answered(barRead.Error);
            return null;
        }

        if (barRead.Value!.Element is not { } bar)
        {
            return null;
        }

        var listed = Children(bar);
        if (!listed.IsOk)
        {
            Answered(listed.Error);
            return null;
        }

        var items = listed.Value!;
        if (items.Count == 0)
        {
            // A list that could not be read is an empty one here, which a lost permission also gives.
            Snapshot.StillTrusted("the status items");
            return null;
        }

        // A menu on screen is a window of the app at the menu level: with none, every status menu is closed, and no item's menu is
        // asked where it is.
        var menusOpen = Windows.OpenMenus(request.Pid) > 0;
        var walk = Snapshot.Walk.Begin(request, Home.StatusItems);
        var nodes = new List<RawNode>();

        // Whether an item was left unread: a hole inside one item's menu cuts that item's children, not the menubar's.
        var cut = false;
        foreach (var item in items)
        {
            // Each read of an item waits on the app, and adds to the node budget: past the deadline, or with the budget spent by an
            // earlier item's menu, the rest are left unread, and the read says so.
            if (walk.Spent())
            {
                cut = true;
                break;
            }

            var holes = walk.Holes;
            bool? open;
            var menuRead = ItemMenu(item, menusOpen);
            if (!menuRead.IsOk)
            {
                if (LeavesHole(menuRead.Error, () => Gone(item)))
                {
                    walk.LoseElement();
                    cut = true;
                }

                continue;
            }

            if (menuRead.Value is { } found)
            {
                open = found.Open;
                if (!found.Open)
                {
                    // A closed menu still lists every item it has, none of them on screen.
                    walk.LeaveOut(found.Menu);
                }
            }
            else
            {
                open = null;
            }

            // Nothing clips a status item: it sits in the menu bar, outside every window.
            var read = walk.Node(item, ItemLevel, false, null, false);
            if (read is null)
            {
                // An item that stalled is still there, unread; one that is gone leaves no hole.
                cut |= walk.Holes > holes;
                continue;
            }

            var node = read;

            // At the depth limit an item's children are counted, not read: its closed menu is none of what was left unread.
            if (open == false)
            {
                node = node with
                {
                    ChildrenCount = node.ChildrenCount is { } count && count - 1 > 0 ? count - 1 : null,
                };
            }

            if (open is { } state)
            {
                node = node with { States = [.. node.States ?? [], state ? "expanded" : "collapsed"] };
            }

            // An item that shows only an image, and gives it no description, has its tooltip for a name, as on the web a `title` names a
            // control with no other name.
            if (node.Name is null)
            {
                node = node with { Name = node.Hint, Hint = null };
            }

            // The deferred read of a long list waits for the node it was met in.
            walk.Replace(read, node);
            nodes.Add(node);
        }

        // A menubar that lists only some of the items: one that looks unique may have a twin left unread, so it takes no item's id, as
        // a window's node whose children a hole or the deadline cut does.
        var menubar = new RawNode
        {
            Role = "menubar",
            Children = nodes,
            SubtreeTruncated = cut ? true : null,
        };
        var tree = new RawNode { Role = "application", Children = [menubar] };

        // The items of a long list out of view, when the request asks for them, as a window's read takes them last.
        walk.Fill();

        // After every read, the late one too: a permission lost during it reads like elements that are not there.
        Snapshot.StillTrusted("the status items");
        return walk.Finish(tree, null);
    }

    /// <summary>
    /// Returns for a failed read that is the element's own answer (the app has no such element, or it is gone); throws the failure of one
    /// the app did not answer in time. Upstream's <c>answered</c>.
    /// </summary>
    private static void Answered(int error)
    {
        if (error != AxError.CannotComplete)
        {
            // Without the Accessibility permission every read fails like an element that is not there.
            Snapshot.StillTrusted("the status items");
            return;
        }

        throw Failure.Refused(Codes.AppUnresponsive, "the app did not answer in time").WithDetails(Failure.Retryable);
    }

    /// <summary>
    /// Whether a failed read of a status item's menu leaves a hole in the read. A menu the app did not answer about is not a closed one,
    /// and a menu gone while its item stays was swapped for another during the read: the item is still there, unread. Only an item that
    /// is gone itself leaves none, as <c>Walk::node</c> skips a gone element. Upstream's <c>leaves_hole</c>.
    /// </summary>
    internal static bool LeavesHole(int error, Func<bool> itemGone) => error == AxError.CannotComplete || !itemGone();

    /// <summary>Whether a status item no longer answers, because it is gone. Upstream's <c>gone</c>.</summary>
    private static bool Gone(Element item) =>
        item.Attribute("AXRole") is { IsOk: false, Error: AxError.InvalidElement };

    /// <summary>
    /// The menu a status item has, and whether it is open; null for an item with no menu, such as one that shows a popover.
    /// <paramref name="menusOpen"/> is whether the app has any menu on screen: with none, the menu is closed, unasked.
    /// </summary>
    private static AxResult<(Element Menu, bool Open)?> ItemMenu(Element item, bool menusOpen)
    {
        var found = Menu(item);
        if (!found.IsOk)
        {
            return AxResult<(Element, bool)?>.Err(found.Error);
        }

        if (found.Value is not { } menu)
        {
            return AxResult<(Element, bool)?>.Ok(null);
        }

        if (!menusOpen)
        {
            return AxResult<(Element, bool)?>.Ok((menu, false));
        }

        var showing = Showing(menu);
        return showing.IsOk
            ? AxResult<(Element, bool)?>.Ok((menu, showing.Value))
            : AxResult<(Element, bool)?>.Err(showing.Error);
    }

    /// <summary>The menu a status item has, open or closed. A stall fails as the AX error. Upstream's <c>menu</c>.</summary>
    public static AxResult<Element?> Menu(Element item)
    {
        var listed = Children(item);
        if (!listed.IsOk)
        {
            return AxResult<Element?>.Err(listed.Error);
        }

        foreach (var child in listed.Value!)
        {
            var role = child.Attribute("AXRole");
            if (role.IsOk)
            {
                if (role.Value!.Text == "AXMenu")
                {
                    return AxResult<Element?>.Ok(child);
                }
            }
            else if (role.Error == AxError.CannotComplete)
            {
                // A child that did not say what it is may be the menu.
                return AxResult<Element?>.Err(role.Error);
            }
        }

        return AxResult<Element?>.Ok(null);
    }

    /// <summary>
    /// Whether a status item's menu is on screen. The item always lists its menu, with every item in it: only one on screen has a place
    /// there. A stall, or an element gone meanwhile, fails as the AX error. Upstream's <c>showing</c>.
    /// </summary>
    public static AxResult<bool> Showing(Element menu)
    {
        var own = menu.ReadFrame();
        if (!own.IsOk)
        {
            return AxResult<bool>.Err(own.Error);
        }

        var frames = new List<(double X, double Y, double Width, double Height)?> { own.Value };
        if (!Placed(frames))
        {
            var entries = Children(menu);
            if (!entries.IsOk)
            {
                return AxResult<bool>.Err(entries.Error);
            }

            foreach (var entry in entries.Value!)
            {
                var frame = entry.ReadFrame();
                if (!frame.IsOk)
                {
                    return AxResult<bool>.Err(frame.Error);
                }

                frames.Add(frame.Value);
            }
        }

        return AxResult<bool>.Ok(Placed(frames));
    }

    private static AxResult<List<Element>> Children(Element element)
    {
        var read = element.Elements("AXChildren", Snapshot.MaxChildren);
        if (read.IsOk || read.Error is AxError.CannotComplete or AxError.InvalidElement)
        {
            return read;
        }

        return AxResult<List<Element>>.Ok([]);
    }

    /// <summary>
    /// Whether a menu has a place on screen, from its frame and its items': a closed one reports no size for any of them, and an open one
    /// can report none for itself while its items have theirs. Upstream's <c>placed</c>.
    /// </summary>
    internal static bool Placed(IReadOnlyList<(double X, double Y, double Width, double Height)?> frames) =>
        frames.Any(frame => frame is { Width: > 0.0, Height: > 0.0 });
}
