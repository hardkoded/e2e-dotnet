// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;

namespace E2E.Desktop.MacOs;

/// <summary>
/// An app's menu bar, read through its accessibility tree, and one of its items pressed. The menus are read closed: a Cocoa app
/// lists every item of its main menu whether or not the menu is open, and presses one the same way, so nothing opens on screen
/// and the app may stay in the background. Port of upstream's <c>menu.rs</c> in the <c>e2e-desktop-napi</c> crate.
/// </summary>
internal static class Menu
{
    /// <summary>How deep submenus are followed, past the menu bar: a cycle in a broken tree stops here, far below any app's nesting.</summary>
    private const int MaxDepth = 32;

    /// <summary>The modifier bits of <c>AXMenuItemCmdModifiers</c>. With none of them, the key goes with Command alone.</summary>
    private const long ModifierShift = 1;

    private const long ModifierOption = 1 << 1;

    private const long ModifierControl = 1 << 2;

    private const long ModifierNoCommand = 1 << 3;

    /// <summary>The bits above name keys the <c>press</c> grammar cannot (Fn, the globe key): such a key equivalent is left out.</summary>
    private const long ModifiersNamed = ModifierShift | ModifierOption | ModifierControl | ModifierNoCommand;

    private static readonly string[] ItemAttributes =
    [
        "AXRole",
        "AXTitle",
        "AXEnabled",
        "AXMenuItemMarkChar",
        "AXMenuItemCmdChar",
        "AXMenuItemCmdGlyph",
        "AXMenuItemCmdModifiers",
    ];

    /// <summary>The key equivalents' names, by their glyph.</summary>
    private static readonly string[] FunctionKeys =
    [
        "F1",
        "F2",
        "F3",
        "F4",
        "F5",
        "F6",
        "F7",
        "F8",
        "F9",
        "F10",
        "F11",
        "F12",
    ];

    /// <summary>One item's facts; its shortcut only with a read that names shortcuts. A separator has no title and no facts.</summary>
    private sealed record ItemFacts(string Title, bool Enabled, bool Checked, string? Shortcut, bool HasSubmenu);

    /// <summary>
    /// The current keyboard layout's key tables, read once per menu read: a native press of a shortcut with Command, Control, or
    /// Alt needs the key that types its character on this layout (<c>Input.ParseCombo</c>), in the Command layer when Command is
    /// held. A table that cannot be read has no keys, as the press then refuses.
    /// </summary>
    private sealed class Keys(List<(ushort Code, Rune Character)>? command, List<(ushort Code, Rune Character)>? plain)
    {
        public static Keys Read() => new(Layout.Characters(Layer.Command), Layout.Characters(Layer.Plain));

        public bool Has(Rune character, bool withCommand)
        {
            var table = withCommand ? command : plain;
            return table is not null && Layout.CodeFor(Rune.ToLowerInvariant(character), table) is not null;
        }
    }

    /// <summary>The key a menu shows as a glyph rather than a character (<c>AXMenuItemCmdGlyph</c>), by its name in the <c>press</c> grammar.</summary>
    private static string? GlyphKey(long glyph) =>
        glyph switch
        {
            0x02 => "Tab",
            0x04 => "Enter",
            0x09 => "Space",
            0x0A => "Delete",
            0x0B => "Enter",
            0x17 => "Backspace",
            0x1B => "Escape",
            0x62 => "PageUp",
            0x64 => "ArrowLeft",
            0x65 => "ArrowRight",
            0x66 => "Home",
            0x68 => "ArrowUp",
            0x69 => "End",
            0x6A => "ArrowDown",
            0x6B => "PageDown",
            >= 0x6F and <= 0x7A => FunctionKey(glyph - 0x6F + 1),
            _ => null,
        };

    private static string? FunctionKey(long number) => number is >= 1 and <= 12 ? FunctionKeys[number - 1] : null;

    /// <summary>
    /// The key a menu names by a character from Unicode's private range for function keys (<c>NSUpArrowFunctionKey</c> and the
    /// rest), or by a control character. A printed character is named only when a native press can press it: a letter, a digit,
    /// or unshifted US punctuation. Shifted punctuation (<c>?</c>, <c>!</c>) is left out, as is <c>+</c>, the grammar's separator.
    /// </summary>
    private static string? CharacterKey(Rune character)
    {
        var value = character.Value;
        switch (value)
        {
            case 0xF700:
                return "ArrowUp";
            case 0xF701:
                return "ArrowDown";
            case 0xF702:
                return "ArrowLeft";
            case 0xF703:
                return "ArrowRight";
            case >= 0xF704 and <= 0xF70F:
                return FunctionKey(value - 0xF704 + 1);
            case 0xF728:
                return "Delete";
            case 0xF729:
                return "Home";
            case 0xF72B:
                return "End";
            case 0xF72C:
                return "PageUp";
            case 0xF72D:
                return "PageDown";
            case 0x08 or 0x7F:
                return "Backspace";
            case 0x09:
                return "Tab";
            case 0x0D or 0x03:
                return "Enter";
            case 0x1B:
                return "Escape";
            case 0x20:
                return "Space";
            default:
                if (value < 128 && (char.IsAsciiLetterOrDigit((char)value) || ",./;'[]\\-=`".Contains((char)value)))
                {
                    return character.ToString();
                }

                return null;
        }
    }

    /// <summary>
    /// A key equivalent in the <c>press</c> grammar: Control, Alt, Shift, and Meta, in the order macOS shows them, then the key.
    /// <paramref name="hasKey"/> says whether this Mac's layout has a key for a character with Command held or not; a shortcut
    /// whose character has none (<c>Control+2</c> on AZERTY, where the digits need Shift) is left out.
    /// </summary>
    internal static string? Shortcut(string? character, long? glyph, long modifiers, Func<Rune, bool, bool> hasKey)
    {
        if ((modifiers & ~ModifiersNamed) != 0)
        {
            return null;
        }

        var command = (modifiers & ModifierNoCommand) == 0;
        string key;
        if (!string.IsNullOrEmpty(character))
        {
            var characters = character.EnumerateRunes().Take(2).ToList();
            if (characters.Count != 1)
            {
                return null;
            }

            var named = CharacterKey(characters[0]);
            if (named is null)
            {
                return null;
            }

            var printed = named.Length == 1 && characters[0].Value is > 0x20 and < 0x7F;
            if (
                printed
                && (command || (modifiers & (ModifierControl | ModifierOption)) != 0)
                && !hasKey(characters[0], command)
            )
            {
                return null;
            }

            key = named;
        }
        else
        {
            var named = glyph is { } value ? GlyphKey(value) : null;
            if (named is null)
            {
                return null;
            }

            key = named;
        }

        var parts = new List<string>();
        if ((modifiers & ModifierControl) != 0)
        {
            parts.Add("Control");
        }

        if ((modifiers & ModifierOption) != 0)
        {
            parts.Add("Alt");
        }

        if ((modifiers & ModifierShift) != 0)
        {
            parts.Add("Shift");
        }

        if ((modifiers & ModifierNoCommand) == 0)
        {
            parts.Add("Meta");
        }

        // A menu shows a letter capitalized. With no Control, Alt, or Meta, a native press of a capital adds Shift, so a
        // key equivalent of the letter alone is named in lower case.
        if (key.Length == 1 && parts.All(part => part == "Shift"))
        {
            key = key.ToLowerInvariant();
        }

        parts.Add(key);
        return string.Join('+', parts);
    }

    /// <summary>
    /// Every item of the app's menu bar, with their submenus, from the menu named for the app on. Items macOS adds to an app's
    /// menus (in Edit and Window) are listed too, in the system's language. Items with no title (a separator, an icon-only item),
    /// hidden items, and the Apple menu are not.
    /// </summary>
    public static IReadOnlyList<RawMenuItem> Read(int pid, Instant deadline) =>
        OfLiveApp(pid, () => ReadItems(MenuBar(pid), true, 0, Keys.Read(), deadline));

    /// <summary>
    /// The items of the menu <paramref name="path"/> opens, one exact title per level from the menu bar down (an empty path: the
    /// menu bar's own). Only the menus on the path are read, however large the others are. A title that is missing, that two items
    /// share, or whose item opens no submenu is refused.
    /// </summary>
    public static IReadOnlyList<RawMenuLevelItem> Level(int pid, IReadOnlyList<string> path, Instant deadline) =>
        OfLiveApp(pid, () => LevelOf(pid, path, deadline));

    /// <summary>
    /// Presses the menu item <paramref name="path"/> names, one title per level from the menu bar down, each the one item with
    /// exactly that title. <paramref name="titles"/> holds, per level, the titles of every item the caller read there: the caller
    /// chose the path on that read (by a pattern, say), so a level that now reads otherwise is refused and the caller reads again.
    /// It must run something: an item that opens a submenu, a disabled one, or a title two items share is refused too, and nothing
    /// is pressed. The press runs the item's action as choosing it from the open menu does.
    /// </summary>
    public static void Click(
        int pid,
        IReadOnlyList<string> path,
        IReadOnlyList<IReadOnlyList<string>> titles,
        uint? inputId,
        Instant deadline
    )
    {
        if (path.Count == 0)
        {
            throw Failure.Refused(Codes.InvalidArgs, "name a menu item by its path from the menu bar");
        }

        if (titles.Count != path.Count)
        {
            throw Failure.Refused(Codes.InvalidArgs, "give the titles read at each level of the path");
        }

        OfLiveApp(pid, () => Actions.Guarded(inputId, deadline, () =>
            {
                var current = MenuBar(pid);
                var inMenuBar = true;
                var walked = new List<string>();
                for (var index = 0; index < path.Count; index++)
                {
                    walked.Add(path[index]);
                    var items = LevelItems(current, inMenuBar, deadline);
                    if (!items.Select(item => item.Facts.Title).SequenceEqual(titles[index]))
                    {
                        var at = index == 0 ? "the menu bar" : Quoted(walked[..index]);
                        throw Failure.Refused(Codes.ActionFailed, $"{at} changed since it was read");
                    }

                    var found = Find(items, path[index], walked)
                        ?? throw Failure.Refused(Codes.ElementNotFound, $"the menu has no item {Quoted(walked)}");
                    var (element, facts) = found;
                    var last = index == path.Count - 1;
                    if (!last && !facts.HasSubmenu)
                    {
                        throw Failure.Refused(Codes.ElementNotFound, $"{Quoted(walked)} opens no submenu");
                    }

                    if (last && facts.HasSubmenu)
                    {
                        throw Failure.Refused(
                            Codes.ActionFailed,
                            $"{Quoted(walked)} opens a submenu: name an item in it"
                        );
                    }

                    if (last && !facts.Enabled)
                    {
                        throw Failure.Refused(Codes.ActionFailed, $"{Quoted(walked)} is disabled");
                    }

                    current = element;
                    inMenuBar = false;
                }

                // An error answer cannot show the item did not run (it may have rebuilt the menu as it ran):
                // `Perform` reads the item again to tell, and reports an unclear answer as delivered, so the
                // caller does not press it twice.
                Actions.Perform(current, "AXPress", "press the menu item");
                return 0;
            }));
    }

    /// <summary>The items of the menu <paramref name="path"/> opens, without the check that a failure is not an app that quit.</summary>
    private static IReadOnlyList<RawMenuLevelItem> LevelOf(int pid, IReadOnlyList<string> path, Instant deadline)
    {
        var current = MenuBar(pid);
        var inMenuBar = true;
        var walked = new List<string>();
        foreach (var title in path)
        {
            if (Instant.Now >= deadline)
            {
                throw Failure.TimedOut("read a menu");
            }

            walked.Add(title);
            var found = Find(LevelItems(current, inMenuBar, deadline), title, walked)
                ?? throw Failure.Refused(Codes.ElementNotFound, $"the menu has no item {Quoted(walked)}");
            if (!found.Facts.HasSubmenu)
            {
                throw Failure.Refused(Codes.ElementNotFound, $"{Quoted(walked)} opens no submenu");
            }

            current = found.Element;
            inMenuBar = false;
        }

        return
        [
            .. LevelItems(current, inMenuBar, deadline)
                .Select(item => new RawMenuLevelItem(item.Facts.Title, item.Facts.Enabled, item.Facts.HasSubmenu)),
        ];
    }

    /// <summary>
    /// The outcome of a call on the app <paramref name="pid"/>, unless it failed with nothing sent and the app is gone: a read of
    /// a menu of an app that quit fails as a stall or a gone element, which the caller would read again until its time ran out.
    /// </summary>
    private static T OfLiveApp<T>(int pid, Func<T> work)
    {
        try
        {
            return work();
        }
        catch (Failure failure) when (failure.Delivery == Delivery.NotDelivered && !ProcessInfo.Alive(pid))
        {
            throw Failure.Refused(Codes.AppNotFound, $"no process {pid} is running");
        }
    }

    /// <summary>The app's menu bar element. An app with none (an agent app, or one still starting) fails as <c>ELEMENT_NOT_FOUND</c>.</summary>
    private static Element MenuBar(int pid)
    {
        var bar = Element.Application(pid).Attribute("AXMenuBar");
        if (bar.IsOk)
        {
            return bar.Value?.Element ?? throw Failure.Refused(Codes.ElementNotFound, "the app has no menu bar");
        }

        return bar.Error is AxError.NoValue or AxError.AttributeUnsupported
            ? throw Failure.Refused(Codes.ElementNotFound, "the app has no menu bar")
            : throw Actions.Unread(bar.Error, "read the app's menu bar");
    }

    /// <summary>
    /// The items of a menu bar, or of the menu an item opens: the menu bar's own children, or the items of an item's one
    /// <c>AXMenu</c> child. The menu bar leaves out its first menu, the system's Apple menu (Restart, Shut Down, Log Out), which
    /// belongs to no app. AppKit puts it first in every app's menu bar, so its place names it, whatever the title reads in the
    /// system's language; <c>actions/menus.rs</c> skips it the same way.
    /// </summary>
    private static List<Element> ItemsOf(Element element, bool menuBar)
    {
        var children = AllChildren(element);
        if (menuBar)
        {
            return children.Skip(1).ToList();
        }

        return children.Count > 0 ? AllChildren(children[0]) : [];
    }

    /// <summary>Every child of a menu, however many it has.</summary>
    private static List<Element> AllChildren(Element element)
    {
        var count = element.Count("AXChildren");
        if (!count.IsOk)
        {
            throw Actions.Unread(count.Error, "read a menu");
        }

        if (count.Value == 0)
        {
            return [];
        }

        var children = element.Elements("AXChildren", count.Value);
        return children.IsOk ? children.Value! : throw Actions.Unread(children.Error, "read a menu");
    }

    private static List<RawMenuItem> ReadItems(Element element, bool menuBar, int depth, Keys keys, Instant deadline)
    {
        var items = new List<RawMenuItem>();
        foreach (var item in ItemsOf(element, menuBar))
        {
            if (Instant.Now >= deadline)
            {
                throw Failure.TimedOut("read the menu bar");
            }

            var facts = Facts(item, menuBar, keys);
            if (facts is null)
            {
                continue;
            }

            var submenu =
                facts.HasSubmenu && depth < MaxDepth ? ReadItems(item, false, depth + 1, keys, deadline) : null;
            items.Add(new RawMenuItem(facts.Title, facts.Enabled, facts.Checked, facts.Shortcut, submenu));
        }

        return items;
    }

    /// <summary>An item's facts, null for a separator: an item with no title.</summary>
    private static ItemFacts? Facts(Element element, bool inMenuBar, Keys? keys)
    {
        var read = element.Attributes(ItemAttributes);
        if (!read.IsOk)
        {
            throw Actions.Unread(read.Error, "read a menu item");
        }

        var values = read.Value!;
        string? Text(int index) => values[index]?.Text;

        long? Number(int index) => values[index] is AxValue.NumberValue number ? (long)number.Value : null;

        var title = Text(1) ?? string.Empty;
        if (title.Length == 0)
        {
            return null;
        }

        // A leaf item has no children to count; any other failure is a read that did not complete.
        var hasSubmenu = inMenuBar || HasSubmenu(element);
        return new ItemFacts(
            title,
            values[2]?.Boolean ?? true,
            Text(3) is { Length: > 0 },
            keys is not null && !hasSubmenu ? Shortcut(Text(4), Number(5), Number(6) ?? 0, keys.Has) : null,
            hasSubmenu
        );
    }

    private static bool HasSubmenu(Element element)
    {
        var count = element.Count("AXChildren");
        if (count.IsOk)
        {
            return count.Value > 0;
        }

        return count.Error is AxError.NoValue or AxError.AttributeUnsupported
            ? false
            : throw Actions.Unread(count.Error, "read a menu item");
    }

    /// <summary>The items of one menu with their facts, separators left out, read until the deadline.</summary>
    private static List<(Element Element, ItemFacts Facts)> LevelItems(Element parent, bool menuBar, Instant deadline)
    {
        var items = new List<(Element, ItemFacts)>();
        foreach (var item in ItemsOf(parent, menuBar))
        {
            if (Instant.Now >= deadline)
            {
                throw Failure.TimedOut("read a menu");
            }

            if (Facts(item, menuBar, null) is { } facts)
            {
                items.Add((item, facts));
            }
        }

        return items;
    }

    /// <summary>The one item of a menu with exactly <paramref name="title"/>. Two such items are refused: pressing the first could run another command than the one the caller meant.</summary>
    private static (Element Element, ItemFacts Facts)? Find(
        List<(Element Element, ItemFacts Facts)> items,
        string title,
        IReadOnlyList<string> walked
    )
    {
        (Element Element, ItemFacts Facts)? found = null;
        foreach (var item in items)
        {
            if (item.Facts.Title != title)
            {
                continue;
            }

            if (found is not null)
            {
                throw Failure.Refused(Codes.ActionFailed, $"the menu has more than one item {Quoted(walked)}");
            }

            found = item;
        }

        return found;
    }

    private static string Quoted(IEnumerable<string> path) => string.Join(" > ", path.Select(title => $"\"{title}\""));
}
