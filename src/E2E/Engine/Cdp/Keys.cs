// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;

namespace E2E.Engine.Cdp;

/// <summary>One of the modifier keys. Upstream's <c>Modifier</c>.</summary>
public enum Modifier
{
    /// <summary>Alt.</summary>
    Alt,

    /// <summary>Control.</summary>
    Control,

    /// <summary>Meta.</summary>
    Meta,

    /// <summary>Shift.</summary>
    Shift,
}

/// <summary>One key as a key event describes it. Upstream's <c>KeyDescription</c>.</summary>
public sealed record KeyDescription(
    string Key,
    int KeyCode,
    int KeyCodeWithoutLocation,
    string Code,
    string Text,
    int Location,
    KeyDescription? Shifted = null
);

/// <summary>
/// The keys of a US keyboard as Chromium's <c>Input.dispatchKeyEvent</c> takes them, and the editing commands macOS runs only when a
/// key event names them. Characters outside this layout have no key: they are inserted as text. Port of upstream's
/// <c>cdp/keys.ts</c>.
/// </summary>
public static class Keys
{
    private static readonly (string Code, KeyRow Row)[] s_usLayout =
    [
        ("Escape", new(27, "Escape", null, null, null, null, null)),
        ("F1", new(112, "F1", null, null, null, null, null)),
        ("F2", new(113, "F2", null, null, null, null, null)),
        ("F3", new(114, "F3", null, null, null, null, null)),
        ("F4", new(115, "F4", null, null, null, null, null)),
        ("F5", new(116, "F5", null, null, null, null, null)),
        ("F6", new(117, "F6", null, null, null, null, null)),
        ("F7", new(118, "F7", null, null, null, null, null)),
        ("F8", new(119, "F8", null, null, null, null, null)),
        ("F9", new(120, "F9", null, null, null, null, null)),
        ("F10", new(121, "F10", null, null, null, null, null)),
        ("F11", new(122, "F11", null, null, null, null, null)),
        ("F12", new(123, "F12", null, null, null, null, null)),
        ("Backquote", new(192, "`", "~", null, null, null, null)),
        ("Digit1", new(49, "1", "!", null, null, null, null)),
        ("Digit2", new(50, "2", "@", null, null, null, null)),
        ("Digit3", new(51, "3", "#", null, null, null, null)),
        ("Digit4", new(52, "4", "$", null, null, null, null)),
        ("Digit5", new(53, "5", "%", null, null, null, null)),
        ("Digit6", new(54, "6", "^", null, null, null, null)),
        ("Digit7", new(55, "7", "&", null, null, null, null)),
        ("Digit8", new(56, "8", "*", null, null, null, null)),
        ("Digit9", new(57, "9", "(", null, null, null, null)),
        ("Digit0", new(48, "0", ")", null, null, null, null)),
        ("Minus", new(189, "-", "_", null, null, null, null)),
        ("Equal", new(187, "=", "+", null, null, null, null)),
        ("Backslash", new(220, "\\", "|", null, null, null, null)),
        ("Backspace", new(8, "Backspace", null, null, null, null, null)),
        ("Tab", new(9, "Tab", null, null, null, null, null)),
        ("KeyQ", new(81, "q", "Q", null, null, null, null)),
        ("KeyW", new(87, "w", "W", null, null, null, null)),
        ("KeyE", new(69, "e", "E", null, null, null, null)),
        ("KeyR", new(82, "r", "R", null, null, null, null)),
        ("KeyT", new(84, "t", "T", null, null, null, null)),
        ("KeyY", new(89, "y", "Y", null, null, null, null)),
        ("KeyU", new(85, "u", "U", null, null, null, null)),
        ("KeyI", new(73, "i", "I", null, null, null, null)),
        ("KeyO", new(79, "o", "O", null, null, null, null)),
        ("KeyP", new(80, "p", "P", null, null, null, null)),
        ("BracketLeft", new(219, "[", "{", null, null, null, null)),
        ("BracketRight", new(221, "]", "}", null, null, null, null)),
        ("CapsLock", new(20, "CapsLock", null, null, null, null, null)),
        ("KeyA", new(65, "a", "A", null, null, null, null)),
        ("KeyS", new(83, "s", "S", null, null, null, null)),
        ("KeyD", new(68, "d", "D", null, null, null, null)),
        ("KeyF", new(70, "f", "F", null, null, null, null)),
        ("KeyG", new(71, "g", "G", null, null, null, null)),
        ("KeyH", new(72, "h", "H", null, null, null, null)),
        ("KeyJ", new(74, "j", "J", null, null, null, null)),
        ("KeyK", new(75, "k", "K", null, null, null, null)),
        ("KeyL", new(76, "l", "L", null, null, null, null)),
        ("Semicolon", new(186, ";", ":", null, null, null, null)),
        ("Quote", new(222, "'", "\"", null, null, null, null)),
        ("Enter", new(13, "Enter", null, null, "\r", null, null)),
        ("ShiftLeft", new(160, "Shift", null, 1, null, 16, null)),
        ("KeyZ", new(90, "z", "Z", null, null, null, null)),
        ("KeyX", new(88, "x", "X", null, null, null, null)),
        ("KeyC", new(67, "c", "C", null, null, null, null)),
        ("KeyV", new(86, "v", "V", null, null, null, null)),
        ("KeyB", new(66, "b", "B", null, null, null, null)),
        ("KeyN", new(78, "n", "N", null, null, null, null)),
        ("KeyM", new(77, "m", "M", null, null, null, null)),
        ("Comma", new(188, ",", "<", null, null, null, null)),
        ("Period", new(190, ".", ">", null, null, null, null)),
        ("Slash", new(191, "/", "?", null, null, null, null)),
        ("ShiftRight", new(161, "Shift", null, 2, null, 16, null)),
        ("ControlLeft", new(162, "Control", null, 1, null, 17, null)),
        ("MetaLeft", new(91, "Meta", null, 1, null, null, null)),
        ("AltLeft", new(164, "Alt", null, 1, null, 18, null)),
        ("Space", new(32, " ", null, null, null, null, null)),
        ("AltRight", new(165, "Alt", null, 2, null, 18, null)),
        ("AltGraph", new(225, "AltGraph", null, null, null, null, null)),
        ("MetaRight", new(92, "Meta", null, 2, null, null, null)),
        ("ContextMenu", new(93, "ContextMenu", null, null, null, null, null)),
        ("ControlRight", new(163, "Control", null, 2, null, 17, null)),
        ("PrintScreen", new(44, "PrintScreen", null, null, null, null, null)),
        ("ScrollLock", new(145, "ScrollLock", null, null, null, null, null)),
        ("Pause", new(19, "Pause", null, null, null, null, null)),
        ("PageUp", new(33, "PageUp", null, null, null, null, null)),
        ("PageDown", new(34, "PageDown", null, null, null, null, null)),
        ("Insert", new(45, "Insert", null, null, null, null, null)),
        ("Delete", new(46, "Delete", null, null, null, null, null)),
        ("Home", new(36, "Home", null, null, null, null, null)),
        ("End", new(35, "End", null, null, null, null, null)),
        ("ArrowLeft", new(37, "ArrowLeft", null, null, null, null, null)),
        ("ArrowUp", new(38, "ArrowUp", null, null, null, null, null)),
        ("ArrowRight", new(39, "ArrowRight", null, null, null, null, null)),
        ("ArrowDown", new(40, "ArrowDown", null, null, null, null, null)),
        ("AudioVolumeMute", new(173, "AudioVolumeMute", null, null, null, null, null)),
        ("AudioVolumeDown", new(174, "AudioVolumeDown", null, null, null, null, null)),
        ("AudioVolumeUp", new(175, "AudioVolumeUp", null, null, null, null, null)),
        ("MediaTrackNext", new(176, "MediaTrackNext", null, null, null, null, null)),
        ("MediaTrackPrevious", new(177, "MediaTrackPrevious", null, null, null, null, null)),
        ("MediaPlayPause", new(179, "MediaPlayPause", null, null, null, null, null)),
        ("NumLock", new(144, "NumLock", null, null, null, null, null)),
        ("NumpadDivide", new(111, "/", null, 3, null, null, null)),
        ("NumpadMultiply", new(106, "*", null, 3, null, null, null)),
        ("NumpadSubtract", new(109, "-", null, 3, null, null, null)),
        ("Numpad7", new(36, "Home", "7", 3, null, null, 103)),
        ("Numpad8", new(38, "ArrowUp", "8", 3, null, null, 104)),
        ("Numpad9", new(33, "PageUp", "9", 3, null, null, 105)),
        ("Numpad4", new(37, "ArrowLeft", "4", 3, null, null, 100)),
        ("Numpad5", new(12, "Clear", "5", 3, null, null, 101)),
        ("Numpad6", new(39, "ArrowRight", "6", 3, null, null, 102)),
        ("NumpadAdd", new(107, "+", null, 3, null, null, null)),
        ("Numpad1", new(35, "End", "1", 3, null, null, 97)),
        ("Numpad2", new(40, "ArrowDown", "2", 3, null, null, 98)),
        ("Numpad3", new(34, "PageDown", "3", 3, null, null, 99)),
        ("Numpad0", new(45, "Insert", "0", 3, null, null, 96)),
        ("NumpadDecimal", new(46, "Delete", ".", 3, null, null, 110)),
        ("NumpadEnter", new(13, "Enter", null, 3, "\r", null, null)),
    ];

    private static readonly Dictionary<string, string[]> s_keyAliases = new()
    {
        ["ShiftLeft"] = ["Shift"],
        ["ControlLeft"] = ["Control"],
        ["AltLeft"] = ["Alt"],
        ["MetaLeft"] = ["Meta"],
        ["Enter"] = ["\n", "\r"],
    };

    /// <summary>Every key the keyboard has, by each name it is pressed by. Upstream's <c>KEY_LAYOUT</c>.</summary>
    public static IReadOnlyDictionary<string, KeyDescription> KeyLayout { get; } = BuildLayout();

    private const int KeypadLocation = 3;

    /// <summary>
    /// Editing commands macOS Chromium only runs when the key event names them; <c>insert*</c> commands are left to <c>text</c>.
    /// Upstream's <c>MAC_EDITING_COMMANDS</c>.
    /// </summary>
    private static IReadOnlyDictionary<string, string[]> MacEditingCommands { get; } =
        new Dictionary<string, string[]>
        {
            ["Backspace"] = ["deleteBackward"],
            ["Enter"] = ["insertNewline"],
            ["NumpadEnter"] = ["insertNewline"],
            ["Escape"] = ["cancelOperation"],
            ["ArrowUp"] = ["moveUp"],
            ["ArrowDown"] = ["moveDown"],
            ["ArrowLeft"] = ["moveLeft"],
            ["ArrowRight"] = ["moveRight"],
            ["F5"] = ["complete"],
            ["Delete"] = ["deleteForward"],
            ["Home"] = ["scrollToBeginningOfDocument"],
            ["End"] = ["scrollToEndOfDocument"],
            ["PageUp"] = ["scrollPageUp"],
            ["PageDown"] = ["scrollPageDown"],
            ["Shift+Backspace"] = ["deleteBackward"],
            ["Shift+Enter"] = ["insertNewline"],
            ["Shift+NumpadEnter"] = ["insertNewline"],
            ["Shift+Escape"] = ["cancelOperation"],
            ["Shift+ArrowUp"] = ["moveUpAndModifySelection"],
            ["Shift+ArrowDown"] = ["moveDownAndModifySelection"],
            ["Shift+ArrowLeft"] = ["moveLeftAndModifySelection"],
            ["Shift+ArrowRight"] = ["moveRightAndModifySelection"],
            ["Shift+F5"] = ["complete"],
            ["Shift+Delete"] = ["deleteForward"],
            ["Shift+Home"] = ["moveToBeginningOfDocumentAndModifySelection"],
            ["Shift+End"] = ["moveToEndOfDocumentAndModifySelection"],
            ["Shift+PageUp"] = ["pageUpAndModifySelection"],
            ["Shift+PageDown"] = ["pageDownAndModifySelection"],
            ["Shift+Numpad5"] = ["delete"],
            ["Control+Tab"] = ["selectNextKeyView"],
            ["Control+Enter"] = ["insertLineBreak"],
            ["Control+NumpadEnter"] = ["insertLineBreak"],
            ["Control+Quote"] = ["insertSingleQuoteIgnoringSubstitution"],
            ["Control+KeyA"] = ["moveToBeginningOfParagraph"],
            ["Control+KeyB"] = ["moveBackward"],
            ["Control+KeyD"] = ["deleteForward"],
            ["Control+KeyE"] = ["moveToEndOfParagraph"],
            ["Control+KeyF"] = ["moveForward"],
            ["Control+KeyH"] = ["deleteBackward"],
            ["Control+KeyK"] = ["deleteToEndOfParagraph"],
            ["Control+KeyL"] = ["centerSelectionInVisibleArea"],
            ["Control+KeyN"] = ["moveDown"],
            ["Control+KeyO"] = ["insertNewlineIgnoringFieldEditor", "moveBackward"],
            ["Control+KeyP"] = ["moveUp"],
            ["Control+KeyT"] = ["transpose"],
            ["Control+KeyV"] = ["pageDown"],
            ["Control+KeyY"] = ["yank"],
            ["Control+Backspace"] = ["deleteBackwardByDecomposingPreviousCharacter"],
            ["Control+ArrowUp"] = ["scrollPageUp"],
            ["Control+ArrowDown"] = ["scrollPageDown"],
            ["Control+ArrowLeft"] = ["moveToLeftEndOfLine"],
            ["Control+ArrowRight"] = ["moveToRightEndOfLine"],
            ["Shift+Control+Enter"] = ["insertLineBreak"],
            ["Shift+Control+NumpadEnter"] = ["insertLineBreak"],
            ["Shift+Control+Tab"] = ["selectPreviousKeyView"],
            ["Shift+Control+Quote"] = ["insertDoubleQuoteIgnoringSubstitution"],
            ["Shift+Control+KeyA"] = ["moveToBeginningOfParagraphAndModifySelection"],
            ["Shift+Control+KeyB"] = ["moveBackwardAndModifySelection"],
            ["Shift+Control+KeyE"] = ["moveToEndOfParagraphAndModifySelection"],
            ["Shift+Control+KeyF"] = ["moveForwardAndModifySelection"],
            ["Shift+Control+KeyN"] = ["moveDownAndModifySelection"],
            ["Shift+Control+KeyP"] = ["moveUpAndModifySelection"],
            ["Shift+Control+KeyV"] = ["pageDownAndModifySelection"],
            ["Shift+Control+Backspace"] = ["deleteBackwardByDecomposingPreviousCharacter"],
            ["Shift+Control+ArrowUp"] = ["scrollPageUp"],
            ["Shift+Control+ArrowDown"] = ["scrollPageDown"],
            ["Shift+Control+ArrowLeft"] = ["moveToLeftEndOfLineAndModifySelection"],
            ["Shift+Control+ArrowRight"] = ["moveToRightEndOfLineAndModifySelection"],
            ["Alt+Backspace"] = ["deleteWordBackward"],
            ["Alt+Enter"] = ["insertNewlineIgnoringFieldEditor"],
            ["Alt+NumpadEnter"] = ["insertNewlineIgnoringFieldEditor"],
            ["Alt+Escape"] = ["complete"],
            ["Alt+ArrowUp"] = ["moveBackward", "moveToBeginningOfParagraph"],
            ["Alt+ArrowDown"] = ["moveForward", "moveToEndOfParagraph"],
            ["Alt+ArrowLeft"] = ["moveWordLeft"],
            ["Alt+ArrowRight"] = ["moveWordRight"],
            ["Alt+Delete"] = ["deleteWordForward"],
            ["Alt+PageUp"] = ["pageUp"],
            ["Alt+PageDown"] = ["pageDown"],
            ["Shift+Alt+Backspace"] = ["deleteWordBackward"],
            ["Shift+Alt+Enter"] = ["insertNewlineIgnoringFieldEditor"],
            ["Shift+Alt+NumpadEnter"] = ["insertNewlineIgnoringFieldEditor"],
            ["Shift+Alt+Escape"] = ["complete"],
            ["Shift+Alt+ArrowUp"] = ["moveParagraphBackwardAndModifySelection"],
            ["Shift+Alt+ArrowDown"] = ["moveParagraphForwardAndModifySelection"],
            ["Shift+Alt+ArrowLeft"] = ["moveWordLeftAndModifySelection"],
            ["Shift+Alt+ArrowRight"] = ["moveWordRightAndModifySelection"],
            ["Shift+Alt+Delete"] = ["deleteWordForward"],
            ["Shift+Alt+PageUp"] = ["pageUp"],
            ["Shift+Alt+PageDown"] = ["pageDown"],
            ["Control+Alt+KeyB"] = ["moveWordBackward"],
            ["Control+Alt+KeyF"] = ["moveWordForward"],
            ["Control+Alt+Backspace"] = ["deleteWordBackward"],
            ["Shift+Control+Alt+KeyB"] = ["moveWordBackwardAndModifySelection"],
            ["Shift+Control+Alt+KeyF"] = ["moveWordForwardAndModifySelection"],
            ["Shift+Control+Alt+Backspace"] = ["deleteWordBackward"],
            ["Meta+NumpadSubtract"] = ["cancel"],
            ["Meta+Backspace"] = ["deleteToBeginningOfLine"],
            ["Meta+ArrowUp"] = ["moveToBeginningOfDocument"],
            ["Meta+ArrowDown"] = ["moveToEndOfDocument"],
            ["Meta+ArrowLeft"] = ["moveToLeftEndOfLine"],
            ["Meta+ArrowRight"] = ["moveToRightEndOfLine"],
            ["Shift+Meta+NumpadSubtract"] = ["cancel"],
            ["Shift+Meta+Backspace"] = ["deleteToBeginningOfLine"],
            ["Shift+Meta+ArrowUp"] = ["moveToBeginningOfDocumentAndModifySelection"],
            ["Shift+Meta+ArrowDown"] = ["moveToEndOfDocumentAndModifySelection"],
            ["Shift+Meta+ArrowLeft"] = ["moveToLeftEndOfLineAndModifySelection"],
            ["Shift+Meta+ArrowRight"] = ["moveToRightEndOfLineAndModifySelection"],
            ["Meta+KeyA"] = ["selectAll"],
            ["Meta+KeyC"] = ["copy"],
            ["Meta+KeyX"] = ["cut"],
            ["Meta+KeyV"] = ["paste"],
            ["Meta+KeyZ"] = ["undo"],
            ["Shift+Meta+KeyZ"] = ["redo"],
        };

    /// <summary><c>ControlOrMeta</c> is Meta on macOS and Control elsewhere. Upstream's <c>platformKey</c>.</summary>
    internal static string PlatformKey(string key) =>
        key == "ControlOrMeta" ? (OperatingSystem.IsMacOS() ? "Meta" : "Control") : key;

    /// <summary>Whether a key name is one of the modifiers. Upstream's <c>isModifier</c>.</summary>
    internal static bool IsModifier(string key) => TryModifier(key, out _);

    /// <summary><see cref="IsModifier"/> with the modifier, as upstream's type guard narrows it. .NET-only name.</summary>
    internal static bool TryModifier(string key, out Modifier modifier)
    {
        switch (key)
        {
            case "Alt":
                modifier = Modifier.Alt;
                return true;
            case "Control":
                modifier = Modifier.Control;
                return true;
            case "Meta":
                modifier = Modifier.Meta;
                return true;
            case "Shift":
                modifier = Modifier.Shift;
                return true;
            default:
                modifier = default;
                return false;
        }
    }

    /// <summary>The <c>Input.*</c> modifiers bit mask. Upstream's <c>modifiersMask</c>.</summary>
    internal static int ModifiersMask(IEnumerable<Modifier> modifiers)
    {
        var bits = 0;
        foreach (var modifier in modifiers)
        {
            bits |= modifier switch
            {
                Modifier.Alt => 1,
                Modifier.Control => 2,
                Modifier.Meta => 4,
                Modifier.Shift => 8,
                _ => 0,
            };
        }

        return bits;
    }

    /// <summary>
    /// The key a name presses with <paramref name="modifiers"/> held. With <paramref name="anyCharacter"/>, a printable character
    /// off the US layout is a key that types it. Throws <c>INVALID_ARGUMENT</c> for any other unknown name. Upstream's <c>describeKey</c>.
    /// </summary>
    internal static KeyDescription DescribeKey(string name, IReadOnlySet<Modifier> modifiers, bool anyCharacter)
    {
        var key = PlatformKey(name);
        if (!KeyLayout.TryGetValue(key, out var description))
        {
            if (
                !anyCharacter
                || key.Length == 0
                || !Rune.TryGetRuneAt(key, 0, out var rune)
                || rune.Utf16SequenceLength != key.Length
                || Rune.IsControl(rune)
            )
            {
                throw new TestException("INVALID_ARGUMENT", "Unknown key name");
            }

            description = new KeyDescription(key, 0, 0, "", key, 0);
        }

        if (modifiers.Contains(Modifier.Shift) && description.Shifted is not null)
        {
            description = description.Shifted;
        }

        // A key pressed with Control, Alt, or Meta held types nothing.
        return (ModifiersMask(modifiers) & 7) == 0 ? description : description with { Text = "" };
    }

    /// <summary>The <c>Input.dispatchKeyEvent</c> parameters of a key going down. Upstream's <c>keyDownParams</c>.</summary>
    internal static object KeyDownParams(
        KeyDescription key,
        IReadOnlySet<Modifier> modifiers,
        bool autoRepeat,
        bool? macEditingCommands = null
    )
    {
        string[] commands = [];
        if (macEditingCommands ?? OperatingSystem.IsMacOS())
        {
            var chord = string.Join(
                "+",
                new[] { Modifier.Shift, Modifier.Control, Modifier.Alt, Modifier.Meta }
                    .Where(modifiers.Contains)
                    .Select(modifier => modifier.ToString())
                    .Append(key.Code)
            );
            if (MacEditingCommands.TryGetValue(chord, out var named))
            {
                commands = [.. named.Where(command => !command.StartsWith("insert", StringComparison.Ordinal))];
            }
        }

        return new
        {
            type = key.Text.Length == 0 && key.Code.Length != 0 ? "rawKeyDown" : "keyDown",
            modifiers = ModifiersMask(modifiers),
            windowsVirtualKeyCode = key.KeyCodeWithoutLocation,
            code = key.Code,
            key = key.Key,
            text = key.Text,
            unmodifiedText = key.Text,
            commands,
            autoRepeat,
            location = key.Location,
            isKeypad = key.Location == KeypadLocation,
        };
    }

    /// <summary>The <c>Input.dispatchKeyEvent</c> parameters of a key going up. Upstream's <c>keyUpParams</c>.</summary>
    internal static object KeyUpParams(KeyDescription key, IReadOnlySet<Modifier> modifiers) =>
        new
        {
            type = "keyUp",
            modifiers = ModifiersMask(modifiers),
            key = key.Key,
            windowsVirtualKeyCode = key.KeyCodeWithoutLocation,
            code = key.Code,
            location = key.Location,
            isKeypad = key.Location == KeypadLocation,
        };

    /// <summary>Expands the layout into every name a key is pressed by: its code, its key, and its shifted key.</summary>
    private static Dictionary<string, KeyDescription> BuildLayout()
    {
        var layout = new Dictionary<string, KeyDescription>();
        foreach (var (code, row) in s_usLayout)
        {
            var location = row.Location ?? 0;
            var plain = new KeyDescription(
                row.Key,
                row.KeyCode,
                row.KeyCodeWithoutLocation ?? row.KeyCode,
                code,
                row.Key.Length == 1 ? row.Key : (row.Text ?? ""),
                location
            );
            var shifted = row.ShiftKey is null
                ? null
                : plain with
                {
                    Key = row.ShiftKey,
                    Text = row.ShiftKey,
                    KeyCode = row.ShiftKeyCode ?? plain.KeyCode,
                    KeyCodeWithoutLocation = row.ShiftKeyCode ?? plain.KeyCodeWithoutLocation,
                };
            layout[code] = shifted is null ? plain : plain with { Shifted = shifted };
            if (s_keyAliases.TryGetValue(code, out var aliases))
            {
                foreach (var alias in aliases)
                {
                    layout[alias] = plain;
                }
            }

            if (location != 0)
            {
                continue;
            }

            if (row.Key.Length == 1)
            {
                layout[row.Key] = plain;
            }

            if (shifted is not null)
            {
                layout[shifted.Key] = shifted;
            }
        }

        return layout;
    }

    /// <summary>One row of the layout: <c>code: [keyCode, key, shiftKey?, location?, text?, keyCodeWithoutLocation?, shiftKeyCode?]</c>.</summary>
    private sealed record KeyRow(
        int KeyCode,
        string Key,
        string? ShiftKey = null,
        int? Location = null,
        string? Text = null,
        int? KeyCodeWithoutLocation = null,
        int? ShiftKeyCode = null
    );
}
