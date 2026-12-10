// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;

namespace E2E.Desktop.MacOs;

/// <summary>A menu item found for a shortcut: its titles from the menu bar down, whether it was enabled when read, and its element, to read that again.</summary>
internal sealed record MenuItem(IReadOnlyList<string> Path, bool Enabled, Element Element);

/// <summary>
/// The menu bar item a key shortcut stands for. An app in the background has no key window, so AppKit disables the menu items that
/// act on a window's content (Bold, Close, Save) and their shortcuts do nothing. A key sent to the process still arrives, so without
/// this check such a press succeeds and changes nothing. Rust's <c>actions/menus.rs</c>.
/// </summary>
internal sealed class Menus
{
    /// <summary>A menu item's key equivalent bit that says Command is not held (<c>kAXMenuItemModifierNoCommand</c>).</summary>
    private const long NoCommand = 8;

    /// <summary>How deep the walk goes below a menu bar item: Format › Font › Bold is two levels below Format.</summary>
    private const int Depth = 3;

    /// <summary>At most this many menus in the bar are read.</summary>
    private const int MenuLimit = 32;

    /// <summary>At most this many items in one menu are read.</summary>
    private const int ItemLimit = 200;

    private readonly Rune _character;
    private readonly long _modifiers;
    private readonly Instant _deadline;
    private MenuItem? _disabled;

    /// <summary>The walk stopped at <see cref="Depth"/>, <see cref="MenuLimit"/>, or <see cref="ItemLimit"/> with more to read.</summary>
    private bool _partial;

    private Menus(Rune character, long modifiers, Instant deadline)
    {
        _character = character;
        _modifiers = modifiers;
        _deadline = deadline;
    }

    /// <summary>
    /// Whether an item's key equivalent is Command with <paramref name="character"/> and the <paramref name="modifiers"/> bits, the
    /// character compared without case (a menu lists <c>B</c> for Command-B). Upstream's <c>matches</c> over its <c>Equivalent</c>.
    /// </summary>
    internal static bool Matches(string? listed, long listedModifiers, Rune character, long modifiers)
    {
        if (listed is null)
        {
            return false;
        }

        var runes = listed.EnumerateRunes().Take(2).ToList();
        return runes.Count == 1
            && (listedModifiers & NoCommand) == 0
            && Rune.ToLowerInvariant(runes[0]) == Rune.ToLowerInvariant(character)
            && listedModifiers == modifiers;
    }

    /// <summary>
    /// Finds the item of <paramref name="pid"/>'s menu bar whose shortcut is Command with <paramref name="character"/> and the
    /// <paramref name="modifiers"/> bits (<see cref="Input.MenuShift"/>, <see cref="Input.MenuOption"/>, <see cref="Input.MenuControl"/>):
    /// the first enabled one, else the first disabled one, since AppKit passes a key over a disabled item to the next item that lists it.
    /// Null when no item lists it, the app has no menu bar, a read fails, the menu bar holds more than the walk reads, or
    /// <paramref name="deadline"/> passes first: the key is then sent as before, since this check only explains a key that would do nothing.
    /// </summary>
    public static MenuItem? Find(int pid, Rune character, long modifiers, Instant deadline)
    {
        var search = new Menus(character, modifiers, deadline);
        if (
            search.Read(Element.Application(pid), app => app.Attribute("AXMenuBar"))
                is not { IsOk: true, Value: { } barValue }
            || barValue.Element is not { } bar
            || search.Read(bar, element => element.Elements("AXChildren", MenuLimit))
                is not { IsOk: true, Value: { } tops }
        )
        {
            return null;
        }

        search._partial |= tops.Count == MenuLimit;

        // The first item is the Apple menu, which lists no shortcut of the app's.
        foreach (var top in tops.Skip(1))
        {
            var title = search.Read(top, element => element.Attribute("AXTitle")) is { IsOk: true, Value: { } value }
                ? value.Text
                : null;
            var path = new List<string> { title ?? string.Empty };
            switch (search.Walk(top, path, Depth, out var found))
            {
                case WalkEnd.Enabled:
                    return found;
                case WalkEnd.Unread:
                    return null;
            }
        }

        // A disabled item proves the key does nothing only if no enabled one could be in what the walk did not read.
        return search._partial ? null : search._disabled;
    }

    /// <summary>How a walk of one menu ended.</summary>
    private enum WalkEnd
    {
        /// <summary>An enabled item lists the shortcut.</summary>
        Enabled,

        /// <summary>A read failed or the deadline passed: what was found so far proves nothing.</summary>
        Unread,

        /// <summary>The menu was read whole, or as deep and as far as the walk goes.</summary>
        Done,
    }

    /// <summary>
    /// Reads <paramref name="element"/> within the time left: an app that answers slowly cannot hold the walk past its deadline, which
    /// counts as an app that did not answer (<see cref="AxError.CannotComplete"/>).
    /// </summary>
    private AxResult<T> Read<T>(Element element, Func<Element, AxResult<T>> read)
    {
        var left = _deadline.Remaining;
        if (left <= TimeSpan.Zero)
        {
            return AxResult<T>.Err(AxError.CannotComplete);
        }

        element.SetTimeout((float)left.TotalSeconds);
        try
        {
            return read(element);
        }
        finally
        {
            element.SetTimeout(0f);
        }
    }

    /// <summary>
    /// What a menu or an item holds, at most <paramref name="max"/> elements. An item with no submenu and an empty menu (TextEdit's
    /// File › Import From Device with no device near) answer <see cref="AxError.IllegalArgument"/>, since the read asks for elements
    /// from index 0: they hold nothing. Null for any other error, such as an app that did not answer or an element that went away: what
    /// it holds is unknown.
    /// </summary>
    private List<Element>? Children(Element element, int max)
    {
        var result = Read(element, e => e.Elements("AXChildren", max));
        if (result.IsOk)
        {
            return result.Value;
        }

        return result.Error is AxError.IllegalArgument or AxError.NoValue or AxError.AttributeUnsupported ? [] : null;
    }

    /// <summary>Looks through the menu <paramref name="parent"/> opens, and the submenus below it down to <paramref name="depth"/> levels.</summary>
    private WalkEnd Walk(Element parent, List<string> path, int depth, out MenuItem? found)
    {
        found = null;
        if (Children(parent, 1) is not { } menus)
        {
            return WalkEnd.Unread;
        }

        if (menus.Count == 0)
        {
            return WalkEnd.Done;
        }

        var menu = menus[0];
        if (depth == 0)
        {
            _partial = true;
            return WalkEnd.Done;
        }

        if (Children(menu, ItemLimit) is not { } items)
        {
            return WalkEnd.Unread;
        }

        _partial |= items.Count == ItemLimit;
        foreach (var item in items)
        {
            var read = Read(item, e =>
                e.Attributes(["AXTitle", "AXMenuItemCmdChar", "AXMenuItemCmdModifiers", "AXEnabled"])
            );
            if (!read.IsOk || read.Value is not { } values)
            {
                return WalkEnd.Unread;
            }

            var title = values[0]?.Text ?? string.Empty;
            var listed = values[1]?.Text;
            var listedModifiers = values[2] is AxValue.NumberValue number ? (long)number.Value : 0;
            path.Add(title);
            if (Matches(listed, listedModifiers, _character, _modifiers))
            {
                var enabled = values[3]?.Boolean != false;
                var match = new MenuItem([.. path], enabled, item);
                if (enabled)
                {
                    found = match;
                    return WalkEnd.Enabled;
                }

                _disabled ??= match;
            }

            var ended = Walk(item, path, depth - 1, out found);
            if (ended != WalkEnd.Done)
            {
                return ended;
            }

            path.RemoveAt(path.Count - 1);
        }

        return WalkEnd.Done;
    }
}
