// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text.RegularExpressions;
using E2E.Engine;

namespace E2E.Internal;

/// <summary>Upstream's <c>internal/keys.ts</c>: the harness-side check of a <c>press</c> key against the contract's key grammar.</summary>
internal static class Keys
{
    /// <summary>A modifier a chord may hold: the contract's, and <c>AltGraph</c>.</summary>
    private static readonly Regex Modifier = new(
        $"^(?:{string.Join("|", [.. KeyModifiers.Names, "AltGraph"])})\\z",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1)
    );

    /// <summary>
    /// A key a keyboard names: the contract's named keys and modifiers, and the W3C and Playwright key and code names (<c>KeyA</c>,
    /// <c>Digit5</c>, <c>NumpadEnter</c>, <c>F12</c>, <c>ShiftLeft</c>). Never any other capitalized word, which may be text a test types key by key.
    /// </summary>
    private static readonly Regex NamedKey = new(
        $"^(?:{string.Join("|", [.. KeyGrammar.KeyNames, .. KeyModifiers.Names])}|"
            + "Key[A-Z]|Digit[0-9]|Numpad(?:[0-9]|Add|Subtract|Multiply|Divide|Decimal|Enter|Equal|Comma|ParenLeft|ParenRight)|"
            + "F(?:[1-9]|1[0-9]|2[0-4])|Arrow(?:Up|Down|Left|Right)|Page(?:Up|Down)|AudioVolume(?:Mute|Up|Down)|"
            + "Media(?:PlayPause|Stop|TrackNext|TrackPrevious)|(?:Shift|Control|Alt|Meta)(?:Left|Right)|"
            + "AltGraph|CapsLock|NumLock|ScrollLock|PrintScreen|Pause|ContextMenu|Insert|Delete|Home|End|Clear|Help|"
            + "Space|Tab|Enter|Escape|Backspace|Backquote|Minus|Equal|BracketLeft|BracketRight|Backslash|Semicolon|"
            + "Quote|Comma|Period|Slash|IntlBackslash)\\z",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1)
    );

    /// <summary>
    /// A name Playwright's US keyboard layout defines, plus the contract's modifiers and <c>ControlOrMeta</c> (which Playwright resolves to
    /// Control or Meta): the names that reach <c>keyboard.press</c> without pressing a modifier first and failing later. .NET-only.
    /// </summary>
    private static readonly Regex PlaywrightNamedKey = new(
        $"^(?:{string.Join("|", [.. KeyGrammar.KeyNames, .. KeyModifiers.Names])}|"
            + "Key[A-Z]|Digit[0-9]|Numpad(?:[0-9]|Add|Subtract|Multiply|Divide|Decimal|Enter)|"
            + "F(?:[1-9]|1[0-2])|Arrow(?:Up|Down|Left|Right)|Page(?:Up|Down)|AudioVolume(?:Mute|Up|Down)|"
            + "Media(?:PlayPause|Stop|TrackNext|TrackPrevious)|(?:Shift|Control|Alt|Meta)(?:Left|Right)|"
            + "AltGraph|CapsLock|NumLock|ScrollLock|PrintScreen|Pause|ContextMenu|Insert|Delete|Home|End|"
            + "Space|Tab|Enter|Escape|Backspace|Backquote|Minus|Equal|BracketLeft|BracketRight|Backslash|Semicolon|"
            + "Quote|Comma|Period|Slash)\\z",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1)
    );

    /// <summary>
    /// A key as a step's label shows it: a named key or a chord of modifiers and one key (<c>Shift+Tab</c>, <c>ControlOrMeta+KeyA</c>,
    /// <c>Control+a</c>) as written; anything else, a single character or text, as its length, since it can be part of a value typed key by
    /// key. Upstream's <c>keyLabel</c>.
    /// </summary>
    public static string KeyLabel(string key)
    {
        if (NamedKey.IsMatch(key))
        {
            return key;
        }

        var parts = key.Split('+');
        var last = parts[^1];
        var modifiers = parts[..^1];
        if (
            modifiers.Length > 0
            && modifiers.All(part => Modifier.IsMatch(part))
            && (NamedKey.IsMatch(last) || CodePoints(last) == 1)
        )
        {
            return key;
        }

        var length = CodePoints(key);
        return $"{length.ToString(CultureInfo.InvariantCulture)} {(length == 1 ? "char" : "chars")}";
    }

    private static int CodePoints(string text) => text.EnumerateRunes().Count();

    /// <summary>
    /// The refusal of a <see cref="Secret"/> handed to a keyboard: <c>POLICY_DENIED</c>, since a secret is filled into a field with
    /// <c>locator.fill</c> and never typed. Upstream's <c>guardKeyboard</c>; C# types the keyboard's arguments as strings, so the guard is the
    /// <see cref="Secret"/> overloads of <c>type</c> and <c>press</c>.
    /// </summary>
    public static ConfigurationException KeyboardRefusesSecret(string owner, string method) =>
        new("POLICY_DENIED", $"{owner}.keyboard.{method} cannot take a secret: fill it into a field with locator.fill");

    /// <summary>
    /// Throws <c>INVALID_ARGUMENT</c> for a key or chord whose part is not one of Playwright's key names or a single character, before any
    /// part of the chord is pressed. An unknown key in a chord no longer sends its modifiers first (e2e-inc/e2e#3759). .NET-only.
    /// </summary>
    public static void RequirePlaywrightChord(string key, string api)
    {
        var parts =
            key == "+" ? ["+"]
            : key.EndsWith("++", StringComparison.Ordinal) ? [.. key[..^2].Split('+'), "+"]
            : key.Split('+');
        if (
            parts.Length > 0
            && parts.All(part => PlaywrightNamedKey.IsMatch(part) || KeyGrammar.ParseKey(part)?.Character is not null)
        )
        {
            return;
        }

        throw new TestException(
            "INVALID_ARGUMENT",
            api + ": Unknown key; name a key such as \"Enter\", \"Digit5\", or \"ControlOrMeta+KeyA\""
        );
    }

    /// <summary>Throws <c>INVALID_ARGUMENT</c> for anything but a key in the grammar <see cref="KeyGrammar.ParseKey"/> accepts. Upstream's <c>requireKey</c>.</summary>
    public static void RequireKey(string? key)
    {
        if (key is not null && KeyGrammar.ParseKey(key) is not null)
        {
            return;
        }

        throw new TestException(
            "INVALID_ARGUMENT",
            $"press key {(key is null ? "null" : JsonQuote.Of(key))} is not a key: use zero or more modifiers ({string.Join(", ", KeyModifiers.Names)}) "
                + $"and one key joined by \"+\", where the key is a single character or one of {string.Join(", ", KeyGrammar.KeyNames)} "
                + "(for example \"Enter\", \"Control+a\", \"Shift+Tab\")"
        );
    }
}
