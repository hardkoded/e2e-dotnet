// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Cdp;
using E2E.Engine;

namespace E2E.Electron;

/// <summary>
/// A key of the <c>press</c> grammar spelled as the desktop driver's key combo, for <c>electron.keyboard.press(key, native: true)</c>.
/// The driver's names are a Mac's: its <c>delete</c> deletes backwards, so the forward Delete is <c>forwarddelete</c>, and Insert
/// has no key there. Port of upstream's <c>native-keys.ts</c>; <c>nativeCombo</c> is a static member because C# has no free functions
/// (.NET-only holder name), and the held modifiers are <see cref="Modifier"/>s, which is how the page keyboard holds them.
/// </summary>
internal static class NativeKeys
{
    /// <summary>The driver's name for each named key; null where it has none.</summary>
    private static readonly Dictionary<string, string?> KeyNames = new(StringComparer.Ordinal)
    {
        ["Enter"] = "return",
        ["Escape"] = "escape",
        ["Tab"] = "tab",
        ["Backspace"] = "backspace",
        ["Delete"] = "forwarddelete",
        ["Insert"] = null,
        ["Space"] = "space",
        ["ArrowUp"] = "up",
        ["ArrowDown"] = "down",
        ["ArrowLeft"] = "left",
        ["ArrowRight"] = "right",
        ["Home"] = "home",
        ["End"] = "end",
        ["PageUp"] = "pageup",
        ["PageDown"] = "pagedown",
        ["F1"] = "f1",
        ["F2"] = "f2",
        ["F3"] = "f3",
        ["F4"] = "f4",
        ["F5"] = "f5",
        ["F6"] = "f6",
        ["F7"] = "f7",
        ["F8"] = "f8",
        ["F9"] = "f9",
        ["F10"] = "f10",
        ["F11"] = "f11",
        ["F12"] = "f12",
    };

    /// <summary>The characters the driver presses besides letters and digits; <c>+</c> is not one, since the combo syntax splits on it.</summary>
    private static readonly HashSet<string> Punctuation = [",", ".", "/", ";", "'", "[", "]", "\\", "-", "=", "`"];

    /// <summary>Shortcuts that quit, log out, or force-quit on macOS, refused with any modifiers beyond their own. The driver refuses Command-Q itself.</summary>
    private static readonly (string Key, string[] Modifiers)[] Refused =
    [
        ("q", ["cmd"]),
        ("escape", ["cmd", "alt"]),
        ("backspace", ["cmd", "shift"]),
    ];

    /// <summary>The driver's name for a held modifier.</summary>
    private static string ModifierName(Modifier modifier) =>
        modifier switch
        {
            Modifier.Shift => "shift",
            Modifier.Control => "ctrl",
            Modifier.Alt => "alt",
            Modifier.Meta => "cmd",
            _ => throw new ArgumentOutOfRangeException(nameof(modifier), modifier, "Unknown modifier."),
        };

    /// <summary>The driver's name for a modifier of the key as written: <c>ControlOrMeta</c> is Command, as the driver runs on macOS only.</summary>
    private static string ModifierName(string modifier) =>
        modifier switch
        {
            "Shift" => "shift",
            "Control" => "ctrl",
            "Alt" => "alt",
            "Meta" or "ControlOrMeta" => "cmd",
            _ => throw new ArgumentOutOfRangeException(nameof(modifier), modifier, "Unknown modifier."),
        };

    /// <summary>
    /// The driver's combo for one key: <c>ControlOrMeta+K</c> is <c>cmd+k</c>, <c>Shift+F5</c> is <c>shift+f5</c>. The modifiers
    /// <paramref name="held"/> (by <c>keyboard.down</c>) go with it, as they go with a key sent to the page. A key the driver has
    /// no name for, <c>+</c>, and a shortcut that would end the app or the session are <c>UNSUPPORTED_CAPABILITY</c>. Upstream's
    /// <c>nativeCombo</c>.
    /// </summary>
    public static string NativeCombo(string key, IEnumerable<Modifier>? held = null)
    {
        var parsed = KeyGrammar.ParseKey(key)
            ?? throw ElectronErrors.Unsupported($"\"{key}\" is not a key in the press grammar");
        string? name = null;
        if (parsed.Name is { } named)
        {
            name = KeyNames.GetValueOrDefault(named);
        }
        else if (parsed.Character == " ")
        {
            name = "space";
        }
        else if (
            parsed.Character is { } character
            && ((character.Length == 1 && char.IsAsciiLetterOrDigit(character[0])) || Punctuation.Contains(character))
        )
        {
            name = character;
        }

        if (name is null)
        {
            throw ElectronErrors.Unsupported(
                $"a native key press cannot press \"{key}\": name a letter, a digit, US punctuation, or a key such as \"Enter\" or \"F5\""
            );
        }

        var modifiers = new List<string>();
        foreach (var modifier in held ?? [])
        {
            modifiers.Add(ModifierName(modifier));
        }

        modifiers.AddRange(parsed.Modifiers.Select(ModifierName));
        var pressed = name.ToLowerInvariant();
        if (Refused.Any(shortcut => shortcut.Key == pressed && shortcut.Modifiers.All(modifiers.Contains)))
        {
            throw ElectronErrors.Unsupported(
                $"a native key press refuses \"{key}\", a shortcut that quits, logs out, or force-quits; to run the app's Quit item, use electron.menu.click()"
            );
        }

        return string.Join('+', [.. modifiers.Distinct(), name]);
    }
}
