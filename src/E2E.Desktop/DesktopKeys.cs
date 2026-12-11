// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Desktop;

/// <summary>
/// The contract's <c>press</c> grammar spelled as a native driver key combo. .NET-only holder name: upstream's <c>toCombo</c> and its tables in
/// <c>keys.ts</c>.
/// </summary>
public static partial class DesktopKeys
{
    /// <summary>
    /// The driver's name for each contract key. Its <c>delete</c> is the key that deletes backwards, as a Mac labels it, so the forward Delete is
    /// <c>forwarddelete</c>. Insert has no key on a Mac keyboard: only the Windows driver presses it (<c>WINDOWS_KEY_NAMES</c>). Upstream's
    /// <c>KEY_NAMES</c>.
    /// </summary>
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

    /// <summary><see cref="KeyNames"/> with <c>Insert</c> named, as a Windows keyboard has it. Upstream's <c>WINDOWS_KEY_NAMES</c>.</summary>
    private static readonly Dictionary<string, string?> WindowsKeyNames = new(KeyNames, StringComparer.Ordinal)
    {
        ["Insert"] = "insert",
    };

    /// <summary>
    /// The characters the driver's macOS key map presses besides letters and digits. Any other one (<c>!</c>, <c>é</c>) has no key of its own there,
    /// and is refused before a locator's press focuses its control. <c>+</c> is not one: the combo syntax uses it as the separator. Upstream's <c>PUNCTUATION</c>.
    /// </summary>
    private static readonly HashSet<string> Punctuation = [",", ".", "/", ";", "'", "[", "]", "\\", "-", "=", "`"];

    /// <summary>
    /// The shortcuts the engine refuses to press, per platform: they quit, log out, force-quit, lock the session, or switch away from the app. It
    /// refuses any combo with one's key and at least its modifiers, so <c>cmd+q</c> stands for <c>cmd+shift+q</c> and <c>ctrl+cmd+q</c> too. The
    /// Windows driver refuses its own list again. Upstream's <c>REFUSED_SHORTCUTS</c>.
    /// </summary>
    private static readonly Dictionary<string, (string Key, string[] Modifiers)[]> RefusedShortcutsByPlatform = new(
        StringComparer.Ordinal
    )
    {
        ["macos"] = [("q", ["cmd"]), ("escape", ["cmd", "alt"]), ("backspace", ["cmd", "shift"])],
        ["windows"] =
        [
            ("f4", ["alt"]),
            ("forwarddelete", ["ctrl", "alt"]),
            ("tab", ["alt"]),
            ("escape", ["alt"]),
            ("escape", ["ctrl", "shift"]),
        ],
    };

    /// <summary>
    /// Modifiers whose every combo the engine refuses: on Windows, each shortcut with the Windows key is the OS's own (show the desktop, Run,
    /// lock), never the app's. Upstream's <c>REFUSED_MODIFIERS</c>.
    /// </summary>
    private static readonly Dictionary<string, string[]> RefusedModifiersByPlatform = new(StringComparer.Ordinal)
    {
        ["macos"] = [],
        ["windows"] = ["win"],
    };

    /// <summary>The driver's name for a modifier: <c>ControlOrMeta</c> is Command on a Mac and Control on Windows, where <c>Meta</c> is the Windows key.</summary>
    private static string ModifierName(string modifier, string platform) =>
        modifier switch
        {
            "Shift" => "shift",
            "Control" => "ctrl",
            "Alt" => "alt",
            "Meta" => platform == "windows" ? "win" : "cmd",
            "ControlOrMeta" => platform == "windows" ? "ctrl" : "cmd",
            _ => throw new ArgumentOutOfRangeException(nameof(modifier), modifier, "Unknown modifier."),
        };

    /// <summary>The combo for macOS: upstream's <c>toCombo(key, 'macos')</c>. .NET-only overload, kept for callers that drive a Mac.</summary>
    public static string ToCombo(string key) => ToCombo(key, "macos");

    /// <summary>
    /// The combo the driver's <c>press</c> takes for one contract key on <paramref name="platform"/>: <c>Enter</c> is <c>return</c>,
    /// <c>ControlOrMeta+a</c> is <c>cmd+a</c> on a Mac and <c>ctrl+a</c> on Windows. A key the driver has no name for is
    /// <c>UNSUPPORTED_CAPABILITY</c>, and so is <c>+</c>, which its combo syntax uses as the separator, and a shortcut it refuses. Upstream's
    /// <c>toCombo</c>.
    /// </summary>
    public static string ToCombo(string key, string platform)
    {
        var parsed = KeyGrammar.ParseKey(key)
            ?? throw new EngineException(
                "UNSUPPORTED_CAPABILITY",
                $"\"{key}\" is not a key in the press grammar",
                retryable: false
            );
        string? name = null;
        if (parsed.Name is { } named)
        {
            name = (platform == "windows" ? WindowsKeyNames : KeyNames).GetValueOrDefault(named);
        }
        else if (parsed.Character == " ")
        {
            name = "space";
        }
        else if (
            parsed.Character is { } character
            && (AlphanumericKey().IsMatch(character) || Punctuation.Contains(character))
        )
        {
            // The driver adds Shift for a lone capital letter, so a capital needs no help.
            name = character;
        }

        if (name is null)
        {
            throw new EngineException(
                "UNSUPPORTED_CAPABILITY",
                $"the desktop engine cannot press \"{key}\" on {(platform == "windows" ? "Windows" : "macOS")}",
                retryable: false
            );
        }

        // A capital letter under Command, Control, Option, or Alt is its key alone, as on the web: ControlOrMeta+A is Select All.
        // The driver adds Shift only for a capital with no such modifier.
        var modifiers = parsed.Modifiers.Select(modifier => ModifierName(modifier, platform)).ToList();

        var pressed = name.ToLowerInvariant();
        if (
            RefusedShortcutsByPlatform[platform == "windows" ? "windows" : "macos"]
                .Any(shortcut =>
                    shortcut.Key == pressed && shortcut.Modifiers.All(modifier => modifiers.Contains(modifier))
                )
        )
        {
            throw new EngineException(
                "UNSUPPORTED_CAPABILITY",
                $"the desktop engine refuses to press \"{key}\", a shortcut that quits, logs out, force-quits, locks the session, or switches away from the app; end the app with desktop.closeApp()",
                retryable: false
            );
        }

        if (
            modifiers.Any(modifier =>
                RefusedModifiersByPlatform[platform == "windows" ? "windows" : "macos"].Contains(modifier)
            )
        )
        {
            throw new EngineException(
                "UNSUPPORTED_CAPABILITY",
                $"the desktop engine refuses to press \"{key}\": a shortcut with the Windows key is Windows' own, not the app's",
                retryable: false
            );
        }

        return string.Join('+', [.. modifiers, name]);
    }

    [GeneratedRegex(@"\A[A-Za-z0-9]\z")]
    private static partial Regex AlphanumericKey();
}
