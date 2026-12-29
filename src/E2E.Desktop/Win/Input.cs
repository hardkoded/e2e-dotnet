// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace E2E.Desktop.Win;

/// <summary>A modifier of a combo.</summary>
internal enum Modifier
{
    Control,
    Shift,
    Alt,
    Windows,
}

/// <summary>A parsed combo: its modifiers and one key.</summary>
/// <param name="Modifiers">The modifiers, in the order they go down.</param>
/// <param name="Key">The virtual key code.</param>
/// <param name="Character">
/// The character a key alone types. A posted key holds no Shift, so a capital letter is posted as its character (<c>WM_CHAR</c>);
/// any other key is posted as the key, which the app's keyboard layout and Caps Lock turn into a character, as they do for a key
/// typed on it.
/// </param>
internal sealed record Combo(IReadOnlyList<Modifier> Modifiers, ushort Key, Rune? Character)
{
    /// <summary>Whether the combo holds a modifier the app reads from the keyboard's state, which a posted message cannot set: any but the Shift of a capital letter, which goes as the capital itself.</summary>
    public bool Held()
    {
        var capital = Character is { IsAscii: true } character && char.IsAsciiLetterUpper((char)character.Value);
        return Modifiers.Any(modifier => modifier != Modifier.Shift || !capital);
    }
}

/// <summary>One key event's worth of text to type: one character, or Return or Tab.</summary>
internal abstract record Piece
{
    public sealed record Char(Rune Value) : Piece;

    public sealed record Return : Piece;

    public sealed record Tab : Piece;
}

/// <summary>Where typed text goes: posted to one window (the control that holds its thread's focus), or through <c>SendInput</c>, as physical input.</summary>
internal readonly record struct Route(nint? Window)
{
    public static Route Physical => new(null);

    public static Route ToWindow(nint window) => new(window);
}

/// <summary>What a pointer action does at its point.</summary>
internal enum Pointer
{
    Tap,
    DoubleTap,
    SecondaryTap,
    Hover,
}

/// <summary>
/// Keyboard and pointer input. A key or text either goes to one window as messages posted to its thread's queue, which the app
/// handles as typed while it stays in the background, or, with physical input, through <c>SendInput</c> like a real keyboard.
/// Pointer events are always physical: a click carries only a point on screen. Rust's <c>win/input.rs</c>.
/// </summary>
[SupportedOSPlatform("windows")]
internal static unsafe class Input
{
    public const ushort VkBack = 0x08;
    public const ushort VkTab = 0x09;
    public const ushort VkReturn = 0x0D;
    public const ushort VkShift = 0x10;
    public const ushort VkControl = 0x11;
    public const ushort VkMenu = 0x12;
    public const ushort VkEscape = 0x1B;
    public const ushort VkSpace = 0x20;
    public const ushort VkPrior = 0x21;
    public const ushort VkNext = 0x22;
    public const ushort VkEnd = 0x23;
    public const ushort VkHome = 0x24;
    public const ushort VkLeft = 0x25;
    public const ushort VkUp = 0x26;
    public const ushort VkRight = 0x27;
    public const ushort VkDown = 0x28;
    public const ushort VkInsert = 0x2D;
    public const ushort VkDelete = 0x2E;
    public const ushort VkLeftWindows = 0x5B;
    public const ushort VkF1 = 0x70;

    private const uint InputMouse = 0;
    private const uint InputKeyboard = 1;
    private const uint KeyExtended = 0x0001;
    private const uint KeyUp = 0x0002;
    private const uint KeyUnicode = 0x0004;
    private const uint MouseMove = 0x0001;
    private const uint MouseLeftDown = 0x0002;
    private const uint MouseLeftUp = 0x0004;
    private const uint MouseRightDown = 0x0008;
    private const uint MouseRightUp = 0x0010;
    private const uint MouseMiddleDown = 0x0020;
    private const uint MouseMiddleUp = 0x0040;

    private static ushort Code(Modifier modifier) =>
        modifier switch
        {
            Modifier.Control => VkControl,
            Modifier.Shift => VkShift,
            Modifier.Alt => VkMenu,
            _ => VkLeftWindows,
        };

    private static ushort? NamedKey(string name)
    {
        switch (name)
        {
            case "return" or "enter":
                return VkReturn;
            case "tab":
                return VkTab;
            case "space":
                return VkSpace;
            case "backspace" or "delete":
                return VkBack;
            case "escape" or "esc":
                return VkEscape;
            case "forwarddelete":
                return VkDelete;
            case "insert":
                return VkInsert;
            case "home":
                return VkHome;
            case "end":
                return VkEnd;
            case "pageup":
                return VkPrior;
            case "pagedown":
                return VkNext;
            case "left":
                return VkLeft;
            case "right":
                return VkRight;
            case "down":
                return VkDown;
            case "up":
                return VkUp;
            default:
                return
                    name.StartsWith('f')
                    && ushort.TryParse(name.AsSpan(1), System.Globalization.NumberStyles.None, null, out var number)
                    && number is >= 1 and <= 12
                    ? (ushort)(VkF1 + number - 1)
                    : null;
        }
    }

    /// <summary>The keys Windows marks as extended: the navigation block and the arrows, which share scan codes with the keypad.</summary>
    private static bool Extended(ushort key) =>
        key
            is VkInsert
                or VkDelete
                or VkHome
                or VkEnd
                or VkPrior
                or VkNext
                or VkLeft
                or VkRight
                or VkUp
                or VkDown
                or VkLeftWindows;

    /// <summary>The key that types <paramref name="character"/> on the keyboard layout of this thread, and whether it needs Shift.</summary>
    private static (ushort Key, bool Shift)? LayoutKey(Rune character)
    {
        if (character.Utf16SequenceLength != 1)
        {
            return null;
        }

        var scanned = Native.VkKeyScanEx((ushort)character.Value, Native.GetKeyboardLayout(0));
        if (scanned == -1)
        {
            return null;
        }

        var shiftState = ((ushort)scanned >> 8) & 0xFF;
        // A key that needs Control or AltGr is no key of its own.
        return (shiftState & ~1) != 0 ? null : ((ushort)(scanned & 0xFF), (shiftState & 1) != 0);
    }

    /// <summary>Checks that a key combo can be pressed on this keyboard layout, and sends nothing.</summary>
    public static void CheckCombo(string combo) => ParseCombo(combo);

    /// <summary>
    /// Parses <c>ctrl+shift+a</c>: modifiers, then one key. A capital letter adds Shift, so it types a capital, but not under
    /// Control, Alt, or Windows, where it is its key alone, as on the web: <c>ctrl+A</c> is Control-A.
    /// </summary>
    public static Combo ParseCombo(string combo)
    {
        var parts = combo.Split('+');
        var last = parts[^1];
        var modifiers = new List<Modifier>();
        foreach (var name in parts[..^1])
        {
            var modifier = AsciiLower(name) switch
            {
                "ctrl" or "control" => Modifier.Control,
                "shift" => Modifier.Shift,
                "alt" or "option" => Modifier.Alt,
                "win" or "cmd" or "command" or "meta" => Modifier.Windows,
                var other => throw Failure.Refused(Codes.InvalidArgs, $"\"{other}\" is not a modifier"),
            };
            if (!modifiers.Contains(modifier))
            {
                modifiers.Add(modifier);
            }
        }

        var shortcut = modifiers.Any(modifier => modifier != Modifier.Shift);
        ushort key;
        Rune? typed = null;
        if (
            Rune.DecodeFromUtf16(last, out var character, out var consumed) == System.Buffers.OperationStatus.Done
            && consumed == last.Length
        )
        {
            var ascii = character.IsAscii ? (char)character.Value : '\0';
            if (char.IsAsciiLetterUpper(ascii) && !shortcut && !modifiers.Contains(Modifier.Shift))
            {
                modifiers.Add(Modifier.Shift);
            }

            var lower = char.IsAsciiLetterUpper(ascii) ? new Rune(char.ToLowerInvariant(ascii)) : character;
            if (lower.IsAscii && char.IsAsciiLetterOrDigit((char)lower.Value))
            {
                key = char.ToUpperInvariant((char)lower.Value);
            }
            else
            {
                var (layoutKey, needsShift) = LayoutKey(lower)
                    ?? throw Failure.Refused(
                        Codes.ActionNotSupported,
                        $"\"{character}\" has no key of its own on this keyboard layout"
                    );
                if (needsShift && !modifiers.Contains(Modifier.Shift))
                {
                    modifiers.Add(Modifier.Shift);
                }

                key = layoutKey;
            }

            if (!shortcut)
            {
                typed = modifiers.Contains(Modifier.Shift) ? Shifted(lower) : lower;
            }
        }
        else
        {
            key = NamedKey(AsciiLower(last))
                ?? throw Failure.Refused(Codes.ActionNotSupported, $"\"{last}\" is not a key");
        }

        var parsed = new Combo(modifiers, key, typed);
        RefuseSessionShortcut(parsed);
        return parsed;
    }

    private static string AsciiLower(string text) => string.Create(text.Length, text, static (span, source) =>
        {
            for (var index = 0; index < source.Length; index++)
            {
                var unit = source[index];
                span[index] = char.IsAsciiLetterUpper(unit) ? (char)(unit + 32) : unit;
            }
        });

    /// <summary>What a key types with Shift held, on the US layout; null for one the layout must work out.</summary>
    private static Rune? Shifted(Rune character) =>
        character.IsAscii && char.IsAsciiLetterLower((char)character.Value)
            ? new Rune(char.ToUpperInvariant((char)character.Value))
            : null;

    /// <summary>
    /// Refuses a shortcut that closes the app's window, locks the session, opens the security screen or the Task Manager, or
    /// switches to another app or the desktop: none of them acts on the app under test. Every combo with the Windows key is one of
    /// Windows' own (show the desktop, Run, minimize every window), so all are refused. The engine ends the app itself, with
    /// <c>closeApp</c>.
    /// </summary>
    private static void RefuseSessionShortcut(Combo combo)
    {
        bool Has(Modifier modifier) => combo.Modifiers.Contains(modifier);
        if (Has(Modifier.Windows))
        {
            throw Failure.Refused(Codes.PolicyDenied, "a shortcut with the Windows key is Windows' own, not the app's");
        }

        if (combo.Key is VkTab or VkEscape && Has(Modifier.Alt))
        {
            throw Failure.Refused(Codes.PolicyDenied, "Alt-Tab and Alt-Escape switch to another app");
        }

        if (combo.Key == VkEscape && Has(Modifier.Control) && Has(Modifier.Shift))
        {
            throw Failure.Refused(Codes.PolicyDenied, "Control-Shift-Escape opens the Task Manager");
        }

        if (combo.Key == VkF1 + 3 && Has(Modifier.Alt))
        {
            throw Failure.Refused(Codes.PolicyDenied, "Alt-F4 closes the app's window; end the app with closeApp");
        }

        if (combo.Key == VkDelete && Has(Modifier.Control) && Has(Modifier.Alt))
        {
            throw Failure.Refused(Codes.PolicyDenied, "Control-Alt-Delete opens the security screen");
        }
    }

    private static ushort ScanCode(ushort key)
    {
        const uint virtualKeyToScanCode = 0;
        return (ushort)Native.MapVirtualKey(key, virtualKeyToScanCode);
    }

    /// <summary>The <c>lParam</c> of a posted key message: one repeat, the key's scan code, whether it is extended, and for a release the bits that say the key was down and goes up.</summary>
    private static nint KeyLParam(ushort key, bool down)
    {
        var bits = 1u | ((uint)ScanCode(key) << 16);
        if (Extended(key))
        {
            bits |= 1u << 24;
        }

        if (!down)
        {
            bits |= (1u << 30) | (1u << 31);
        }

        return unchecked((int)bits);
    }

    private static void Post(nint window, uint message, nuint wparam, nint lparam)
    {
        if (!Native.PostMessage(window, message, wparam, lparam))
        {
            var error = Marshal.GetLastPInvokeErrorMessage();
            throw Failure.Refused(Codes.ActionFailed, $"the key could not be sent: {error}");
        }
    }

    /// <summary>Posts a key's release: the press is already in the app's queue, so a failure reached the app.</summary>
    private static void PostRelease(nint window, ushort key)
    {
        try
        {
            Post(window, Native.WmKeyUp, key, KeyLParam(key, false));
        }
        catch (Failure failure)
        {
            throw failure.Delivered();
        }
    }

    /// <summary>Posts one key to a window: its press and release, which the app's message loop turns into the character it types. A combo with a modifier cannot be posted; <see cref="PressPhysical"/> sends one.</summary>
    public static void PostKey(nint window, Combo combo)
    {
        if (combo.Character is { IsAscii: true } character && char.IsAsciiLetterUpper((char)character.Value))
        {
            // The app reads Shift from the keyboard, which a posted key does not hold: the capital goes as the character.
            Post(window, Native.WmChar, (nuint)character.Value, KeyLParam(combo.Key, true));
            return;
        }

        Post(window, Native.WmKeyDown, combo.Key, KeyLParam(combo.Key, true));
        PostRelease(window, combo.Key);
    }

    private static InputEvent Keyboard(ushort key, ushort scan, uint flags) =>
        new()
        {
            Type = InputKeyboard,
            Union = new InputUnion
            {
                Keyboard = new KeyboardInput
                {
                    Key = key,
                    Scan = scan,
                    Flags = flags,
                },
            },
        };

    private static InputEvent Keyed(ushort key, bool up) =>
        Keyboard(key, ScanCode(key), (Extended(key) ? KeyExtended : 0) | (up ? KeyUp : 0));

    private static void Send(ReadOnlySpan<InputEvent> inputs)
    {
        uint sent;
        fixed (InputEvent* first = inputs)
        {
            sent = Native.SendInput((uint)inputs.Length, first, sizeof(InputEvent));
        }

        if (sent == inputs.Length)
        {
            return;
        }

        if (sent == 0)
        {
            throw Failure.Refused(
                Codes.ActionFailed,
                "Windows refused the input: another app with higher integrity, or the secure desktop, has the keyboard"
            );
        }

        throw Failure.Unconfirmed(Codes.ActionFailed, "Windows took only part of the input");
    }

    /// <summary>Presses and releases one combo through the real keyboard: its modifiers down, the key, its modifiers up, in one call, so no key of the user's falls between them.</summary>
    public static void PressPhysical(Combo combo)
    {
        var inputs = new List<InputEvent>();
        inputs.AddRange(combo.Modifiers.Select(modifier => Keyed(Code(modifier), false)));
        inputs.Add(Keyed(combo.Key, false));
        inputs.Add(Keyed(combo.Key, true));
        inputs.AddRange(combo.Modifiers.Reverse().Select(modifier => Keyed(Code(modifier), true)));
        Send(CollectionsMarshal.AsSpan(inputs));
    }

    /// <summary>
    /// Cuts text into key events, one per character as a keyboard sends them; a line break is Return (<c>\r\n</c> is one) and a tab
    /// is Tab. A character outside the basic plane goes as its two UTF-16 units, as Windows sends it, in one piece, so a cancel
    /// never falls between them.
    /// </summary>
    internal static List<Piece> Pieces(string text)
    {
        var pieces = new List<Piece>();
        var afterReturn = false;
        foreach (var character in text.EnumerateRunes())
        {
            if (!(afterReturn && character.Value == '\n'))
            {
                pieces.Add(
                    character.Value switch
                    {
                        '\r' or '\n' => new Piece.Return(),
                        '\t' => new Piece.Tab(),
                        _ => new Piece.Char(character),
                    }
                );
            }

            afterReturn = character.Value == '\r';
        }

        return pieces;
    }

    /// <summary>
    /// Types text one key at a time. <paramref name="still"/> is checked before each key, so a field that lost focus takes no
    /// more; a cancel stops it too, checked again after <paramref name="still"/>, which can wait on the app. The failure says
    /// whether any key went.
    /// </summary>
    public static void TypeText(string text, Route route, Runs.TypingRun run, Instant deadline, Action still)
    {
        var sent = false;
        void Going()
        {
            if (run.Cancelled())
            {
                throw Failure.Refused(Codes.Timeout, "the typing was cancelled");
            }

            if (Instant.Now >= deadline)
            {
                throw Failure.Refused(Codes.Timeout, "the typing ran out of time");
            }
        }

        try
        {
            foreach (var piece in Pieces(text))
            {
                Going();
                still();
                Going();
                Type(route, piece);
                sent = true;
                Pause(TimeSpan.FromMilliseconds(2));
            }
        }
        catch (Failure failure) when (sent)
        {
            throw failure.Delivered();
        }
    }

    /// <summary>
    /// .NET-only: Rust's <c>thread::sleep</c>, which waits on a high-resolution timer. <see cref="Thread.Sleep(int)"/> rounds up to
    /// the system timer's tick, about 16 ms, which would make typing a long text several times slower than upstream's.
    /// </summary>
    private static void Pause(TimeSpan time)
    {
        const uint highResolution = 0x2;
        const uint timerAllAccess = 0x1F0003;
        var timer = Native.CreateWaitableTimerEx(0, 0, highResolution, timerAllAccess);
        if (timer == 0)
        {
            Thread.Sleep(time);
            return;
        }

        try
        {
            // Negative is a time from now, in units of 100 ns.
            var due = -time.Ticks;
            if (Native.SetWaitableTimer(timer, &due, 0, 0, 0, false))
            {
                _ = Native.WaitForTimer(timer, (uint)time.TotalMilliseconds + 1_000);
            }
        }
        finally
        {
            _ = Native.CloseHandle(timer);
        }
    }

    private static void Type(Route route, Piece piece)
    {
        ushort? key = piece switch
        {
            Piece.Return => VkReturn,
            Piece.Tab => VkTab,
            _ => null,
        };
        Span<char> units = stackalloc char[2];
        var length = piece is Piece.Char one ? one.Value.EncodeToUtf16(units) : 0;
        if (route.Window is { } window)
        {
            if (key is { } code)
            {
                Post(window, Native.WmKeyDown, code, KeyLParam(code, true));
                PostRelease(window, code);
                return;
            }

            for (var index = 0; index < length; index++)
            {
                try
                {
                    Post(window, Native.WmChar, units[index], 1);
                }
                // Once the first unit went, the character is under way: a failure of the second reached the app.
                catch (Failure failure) when (index > 0)
                {
                    throw failure.Delivered();
                }
            }

            return;
        }

        if (key is { } pressed)
        {
            Send([Keyed(pressed, false), Keyed(pressed, true)]);
            return;
        }

        var events = new List<InputEvent>();
        for (var index = 0; index < length; index++)
        {
            events.Add(Keyboard(0, units[index], KeyUnicode));
            events.Add(Keyboard(0, units[index], KeyUnicode | KeyUp));
        }

        Send(CollectionsMarshal.AsSpan(events));
    }

    private static InputEvent Mouse(uint flags) =>
        new()
        {
            Type = InputMouse,
            Union = new InputUnion { Mouse = new MouseInput { Flags = flags } },
        };

    /// <summary>A pointer action by its name. Upstream's <c>Pointer::parse</c>.</summary>
    public static Pointer ParsePointer(string kind) =>
        kind switch
        {
            "tap" => Pointer.Tap,
            "doubleTap" => Pointer.DoubleTap,
            "secondaryTap" => Pointer.SecondaryTap,
            "hover" => Pointer.Hover,
            _ => throw Failure.Refused(Codes.InvalidArgs, $"no pointer action \"{kind}\""),
        };

    private static int Pixel(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);

    /// <summary>Moves the real pointer to a point on screen, in physical pixels.</summary>
    public static void MoveTo(double x, double y)
    {
        if (!Native.SetCursorPos(Pixel(x), Pixel(y)))
        {
            var error = Marshal.GetLastPInvokeErrorMessage();
            throw Failure.Refused(Codes.ActionFailed, $"the pointer could not be moved: {error}");
        }

        // A move event, so the app under the pointer hears it moved there. `SetCursorPos` already moved the host cursor, so a
        // `SendInput` failure after it counts as delivered rather than refused.
        try
        {
            Send([Mouse(MouseMove)]);
        }
        catch (Failure failure)
        {
            throw failure.Delivered();
        }
    }

    /// <summary>Fails, sending nothing, unless the real pointer is still at a point on screen, in physical pixels: a click goes wherever the pointer is, and the user may have moved it.</summary>
    public static void CursorAt(double x, double y)
    {
        var at = default(NativePoint);
        if (!Native.GetCursorPos(&at))
        {
            var error = Marshal.GetLastPInvokeErrorMessage();
            throw Failure.Refused(Codes.ActionFailed, $"the pointer could not be read: {error}");
        }

        if (at.X != Pixel(x) || at.Y != Pixel(y))
        {
            throw Failure.Refused(Codes.ActionFailed, "the pointer moved away from the point");
        }
    }

    /// <summary>
    /// Clicks at the pointer's place: once, twice within the double-click time, or with the secondary button. A hover clicks
    /// nothing. Each click goes only once <paramref name="ready"/> passes: the window under the pointer, the pointer, or the run
    /// may have changed since the last check. The second click of a double tap fails as delivered, since the first went.
    /// </summary>
    public static void Click(Pointer kind, Action ready)
    {
        if (kind == Pointer.Hover)
        {
            return;
        }

        var (down, up) = kind == Pointer.SecondaryTap ? (MouseRightDown, MouseRightUp) : (MouseLeftDown, MouseLeftUp);
        ready();
        Send([Mouse(down), Mouse(up)]);
        if (kind == Pointer.DoubleTap)
        {
            Thread.Sleep((int)Math.Min(Native.GetDoubleClickTime(), 500) / 5);
            try
            {
                ready();
                Send([Mouse(down), Mouse(up)]);
            }
            catch (Failure failure)
            {
                throw failure.Delivered();
            }
        }
    }

    /// <summary>A button's down and up flags. Rust's <c>button_flags</c>.</summary>
    private static (uint Down, uint Up) ButtonFlags(MouseButton button) =>
        button switch
        {
            MouseButton.Left => (MouseLeftDown, MouseLeftUp),
            MouseButton.Right => (MouseRightDown, MouseRightUp),
            _ => (MouseMiddleDown, MouseMiddleUp),
        };

    /// <summary>Presses a button down without releasing it. Rust's <c>button_down</c>.</summary>
    public static void ButtonDown(MouseButton button) => Send([Mouse(ButtonFlags(button).Down)]);

    /// <summary>Releases a button. Rust's <c>button_up</c>.</summary>
    public static void ButtonUp(MouseButton button) => Send([Mouse(ButtonFlags(button).Up)]);
}
