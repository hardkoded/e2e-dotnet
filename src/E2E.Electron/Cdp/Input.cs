// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.Electron.Cdp;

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

/// <summary>A mouse button. Upstream's <c>MouseButton</c>; the wire names are <c>left</c>, <c>right</c> and <c>middle</c>.</summary>
public enum MouseButton
{
    /// <summary>The left button.</summary>
    Left,

    /// <summary>The right button.</summary>
    Right,

    /// <summary>The middle button.</summary>
    Middle,
}

/// <summary>The page input is sent to. Upstream's <c>InputTarget</c>.</summary>
public interface IInputTarget
{
    /// <summary>The session of the page's target.</summary>
    Session Session { get; }
}

/// <summary>
/// Trusted input over <c>Input.*</c>: a keyboard, a mouse, and a touchscreen for one page, sharing what <c>context.keyboard.down</c> and
/// <c>context.mouse.down</c> hold across the app's windows while keeping a gesture's own chords and presses on its page. Port of
/// upstream's <c>cdp/input.ts</c>; this holder carries its free functions (<c>hasKey</c>).
/// </summary>
public static class Input
{
    internal const int KeypadLocation = 3;

    /// <summary>Whether the keyboard has a key by this name: a key code (<c>Enter</c>, <c>Space</c>) or a character of the US layout. Upstream's <c>hasKey</c>.</summary>
    public static bool HasKey(string key) => Keys.KeyLayout.ContainsKey(PlatformKey(key));

    internal static bool IsModifier(string key) => TryModifier(key, out _);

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

    /// <summary>The <c>Input.*</c> modifiers bit mask.</summary>
    internal static int ModifiersMask(IReadOnlySet<Modifier> modifiers) =>
        (modifiers.Contains(Modifier.Alt) ? 1 : 0)
        | (modifiers.Contains(Modifier.Control) ? 2 : 0)
        | (modifiers.Contains(Modifier.Meta) ? 4 : 0)
        | (modifiers.Contains(Modifier.Shift) ? 8 : 0);

    /// <summary>The <c>Input.dispatchMouseEvent</c> buttons bit mask.</summary>
    internal static int ButtonsMask(IReadOnlySet<MouseButton> buttons) =>
        (buttons.Contains(MouseButton.Left) ? 1 : 0)
        | (buttons.Contains(MouseButton.Right) ? 2 : 0)
        | (buttons.Contains(MouseButton.Middle) ? 4 : 0);

    internal static string ButtonName(MouseButton? button) =>
        button switch
        {
            MouseButton.Left => "left",
            MouseButton.Right => "right",
            MouseButton.Middle => "middle",
            _ => "none",
        };

    /// <summary><c>ControlOrMeta</c> is Meta on macOS and Control elsewhere.</summary>
    internal static string PlatformKey(string key) =>
        key == "ControlOrMeta" ? (OperatingSystem.IsMacOS() ? "Meta" : "Control") : key;

    /// <summary>Records <paramref name="target"/> as an owner of <paramref name="key"/>.</summary>
    internal static void AddOwner<TKey>(Dictionary<TKey, HashSet<IInputTarget>> map, TKey key, IInputTarget target)
        where TKey : notnull
    {
        if (map.TryGetValue(key, out var existing))
        {
            existing.Add(target);
        }
        else
        {
            map[key] = [target];
        }
    }

    /// <summary>Removes <paramref name="target"/> from <c>map[key]</c>, deleting the key once no owner remains.</summary>
    internal static void RemoveOwner<TKey>(Dictionary<TKey, HashSet<IInputTarget>> map, TKey key, IInputTarget target)
        where TKey : notnull
    {
        if (!map.TryGetValue(key, out var owners))
        {
            return;
        }

        owners.Remove(target);
        if (owners.Count == 0)
        {
            map.Remove(key);
        }
    }

    /// <summary>The modifier a key code is (<c>ShiftRight</c> is <c>Shift</c>), if it is one.</summary>
    internal static Modifier? ModifierOf(string code) =>
        Keys.KeyLayout.TryGetValue(code, out var description) && TryModifier(description.Key, out var modifier)
            ? modifier
            : null;
}

/// <summary>Keys and mouse buttons <c>context.keyboard.down</c> and <c>context.mouse.down</c> hold across an app's windows. Upstream's <c>HeldInput</c>.</summary>
public sealed class HeldInput
{
    private int _writes;

    /// <summary>The modifiers held, with the pages holding each.</summary>
    public Dictionary<Modifier, HashSet<IInputTarget>> Modifiers { get; } = [];

    /// <summary>The key codes held, with the pages holding each.</summary>
    public Dictionary<string, HashSet<IInputTarget>> Keys { get; } = [];

    /// <summary>The buttons held, with the pages holding each.</summary>
    public Dictionary<MouseButton, HashSet<IInputTarget>> Buttons { get; } = [];

    /// <summary>The button of the newest press, or <c>null</c> (upstream's <c>none</c>) after a release.</summary>
    public MouseButton? LastButton { get; private set; }

    /// <summary>Sets the last button and returns the write's number, which a failed press compares to undo only its own write.</summary>
    public int SetLastButton(MouseButton? button)
    {
        LastButton = button;
        _writes += 1;
        return _writes;
    }

    /// <summary>Whether no write came after the one numbered <paramref name="write"/>.</summary>
    public bool IsLastWrite(int write) => _writes == write;
}

/// <summary>A page's keyboard. Upstream's <c>Keyboard</c>.</summary>
public sealed class Keyboard(IInputTarget target, HeldInput shared)
{
    private readonly HashSet<Modifier> _localModifiers = [];
    private readonly HashSet<string> _localKeys = [];
    private readonly HashSet<Modifier> _pinnedModifiers = [];

    /// <summary>The modifiers held now, across the app and by an in-flight gesture on this page.</summary>
    public IReadOnlySet<Modifier> Modifiers() =>
        new HashSet<Modifier>([.. shared.Modifiers.Keys, .. _localModifiers, .. _pinnedModifiers]);

    /// <summary>Whether a modifier is held now, by any name it is pressed by (<c>ControlOrMeta</c> too).</summary>
    public bool Holds(string modifier) =>
        Input.TryModifier(Input.PlatformKey(modifier), out var key) && Modifiers().Contains(key);

    /// <summary>Keeps an already-held modifier active on this page for the duration of a chord, even if another window closes.</summary>
    public void PinModifier(string modifier)
    {
        if (Input.TryModifier(Input.PlatformKey(modifier), out var key))
        {
            _pinnedModifiers.Add(key);
        }
    }

    /// <summary>Releases the chord pin placed by <see cref="PinModifier"/>.</summary>
    public void UnpinModifier(string modifier)
    {
        if (Input.TryModifier(Input.PlatformKey(modifier), out var key))
        {
            _pinnedModifiers.Remove(key);
        }
    }

    /// <summary>Forgets the keys held on this page once it closes or its renderer crashes.</summary>
    public void Reset()
    {
        _localModifiers.Clear();
        _localKeys.Clear();
        _pinnedModifiers.Clear();
        foreach (var modifier in shared.Modifiers.Keys.ToArray())
        {
            Input.RemoveOwner(shared.Modifiers, modifier, target);
        }

        foreach (var code in shared.Keys.Keys.ToArray())
        {
            Input.RemoveOwner(shared.Keys, code, target);
        }
    }

    /// <summary>Presses a key down and leaves it held; <paramref name="local"/> keeps a gesture's own press on this page alone.</summary>
    public async Task DownAsync(string key, bool local = false)
    {
        var description = Describe(key);
        Modifier? modifier = Input.TryModifier(description.Key, out var parsed) ? parsed : null;
        var autoRepeat = shared.Keys.ContainsKey(description.Code) || _localKeys.Contains(description.Code);
        var hadLocalKey = _localKeys.Contains(description.Code);
        var hadLocalMod = modifier is { } m1 && _localModifiers.Contains(m1);
        var hadSharedKey = shared.Keys.TryGetValue(description.Code, out var keyOwners) && keyOwners.Contains(target);
        var hadSharedMod =
            modifier is { } m2 && shared.Modifiers.TryGetValue(m2, out var modOwners) && modOwners.Contains(target);
        if (local)
        {
            _localKeys.Add(description.Code);
            if (modifier is { } added)
            {
                _localModifiers.Add(added);
            }
        }
        else
        {
            Input.AddOwner(shared.Keys, description.Code, target);
            if (modifier is { } added)
            {
                Input.AddOwner(shared.Modifiers, added, target);
            }
        }

        var modifiers = Modifiers();
        try
        {
            await target
                .Session.SendAsync(
                    "Input.dispatchKeyEvent",
                    new
                    {
                        type = description.Text.Length == 0 ? "rawKeyDown" : "keyDown",
                        modifiers = Input.ModifiersMask(modifiers),
                        windowsVirtualKeyCode = description.KeyCodeWithoutLocation,
                        code = description.Code,
                        commands = EditingCommands(description.Code, modifiers),
                        key = description.Key,
                        text = description.Text,
                        unmodifiedText = description.Text,
                        autoRepeat,
                        location = description.Location,
                        isKeypad = description.Location == Input.KeypadLocation,
                    }
                )
                .ConfigureAwait(false);
        }
        catch
        {
            if (local)
            {
                if (!hadLocalKey)
                {
                    _localKeys.Remove(description.Code);
                }

                if (modifier is { } rolledBack && !hadLocalMod)
                {
                    _localModifiers.Remove(rolledBack);
                }
            }
            else
            {
                if (!hadSharedKey)
                {
                    Input.RemoveOwner(shared.Keys, description.Code, target);
                }

                if (modifier is { } rolledBack && !hadSharedMod)
                {
                    Input.RemoveOwner(shared.Modifiers, rolledBack, target);
                }
            }

            throw;
        }
    }

    /// <summary>
    /// Releases a key <see cref="DownAsync"/> pressed. A shared release commits before its event is sent, as one keyboard's would: a
    /// send that fails on a closing window still releases the key everywhere, as a send that lands does.
    /// </summary>
    public async Task UpAsync(string key, bool local = false)
    {
        var description = Describe(key);
        Modifier? modifier = Input.TryModifier(description.Key, out var parsed) ? parsed : null;
        if (local)
        {
            _localKeys.Remove(description.Code);
            if (modifier is { } released)
            {
                _localModifiers.Remove(released);
            }
        }
        else
        {
            Release(description.Code, modifier is { } named && Input.PlatformKey(key) == named.ToString());
        }

        await target
            .Session.SendAsync(
                "Input.dispatchKeyEvent",
                new
                {
                    type = "keyUp",
                    modifiers = Input.ModifiersMask(Modifiers()),
                    key = description.Key,
                    windowsVirtualKeyCode = description.KeyCodeWithoutLocation,
                    code = description.Code,
                    location = description.Location,
                    isKeypad = description.Location == Input.KeypadLocation,
                }
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Forgets a shared hold on a key pressed and released outside this keyboard (a native press through the OS), sending
    /// nothing: the key went up there, as <see cref="PressAsync"/> releases it here. Upstream's <c>forget</c>.
    /// </summary>
    public void Forget(string key)
    {
        if (Keys.KeyLayout.TryGetValue(Input.PlatformKey(key), out var description))
        {
            Release(description.Code, false);
        }
    }

    /// <summary>Presses a key down and releases it on this page, releasing a shared hold on that key once the press answers.</summary>
    public async Task PressAsync(string key)
    {
        await DownAsync(key, local: true).ConfigureAwait(false);
        var description = Describe(key);
        _localKeys.Remove(description.Code);
        if (Input.TryModifier(description.Key, out var modifier))
        {
            _localModifiers.Remove(modifier);
        }

        await UpAsync(key).ConfigureAwait(false);
    }

    /// <summary>Types one character: its key when the layout has one, else the character inserted as text.</summary>
    public async Task TypeAsync(string character)
    {
        if (Keys.KeyLayout.ContainsKey(character))
        {
            await PressAsync(character).ConfigureAwait(false);
        }
        else
        {
            await InsertTextAsync(character).ConfigureAwait(false);
        }
    }

    /// <summary>Inserts text as an input method's commit would: input events and no key events.</summary>
    public async Task InsertTextAsync(string text) =>
        await target.Session.SendAsync("Input.insertText", new { text }).ConfigureAwait(false);

    /// <summary>
    /// Forgets a shared hold on <paramref name="code"/>. A modifier stays held while another key of it is (<c>ShiftRight</c> after
    /// <c>ShiftLeft</c> goes up), except when released by its plain name: <c>up('Shift')</c> releases both sides, as on <c>main</c>.
    /// </summary>
    private void Release(string code, bool byModifierName)
    {
        if (Input.ModifierOf(code) is not { } modifier)
        {
            shared.Keys.Remove(code);
            return;
        }

        foreach (var held in shared.Keys.Keys.ToArray())
        {
            if (held == code || (byModifierName && Input.ModifierOf(held) == modifier))
            {
                shared.Keys.Remove(held);
            }
        }

        HashSet<IInputTarget> owners = [];
        foreach (var (held, holders) in shared.Keys)
        {
            if (Input.ModifierOf(held) == modifier)
            {
                owners.UnionWith(holders);
            }
        }

        if (owners.Count > 0)
        {
            shared.Modifiers[modifier] = owners;
        }
        else
        {
            shared.Modifiers.Remove(modifier);
        }
    }

    private KeyDescription Describe(string name)
    {
        var key = Input.PlatformKey(name);
        if (!Keys.KeyLayout.TryGetValue(key, out var description))
        {
            throw new InvalidOperationException($"the keyboard has no key \"{key}\"");
        }

        var modifiers = Modifiers();
        if (modifiers.Contains(Modifier.Shift) && description.Shifted is not null)
        {
            description = description.Shifted;
        }

        // A key pressed with Control, Alt, or Meta held types nothing.
        var onlyShift = modifiers.Count == 1 && modifiers.Contains(Modifier.Shift);
        return modifiers.Count > 0 && !onlyShift ? description with { Text = "" } : description;
    }

    /// <summary>The editing commands macOS runs for this key with the held modifiers; text insertion is left to the event's <c>text</c>.</summary>
    private static string[] EditingCommands(string code, IReadOnlySet<Modifier> modifiers)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return [];
        }

        var chord = string.Join(
            "+",
            new[] { Modifier.Shift, Modifier.Control, Modifier.Alt, Modifier.Meta }
                .Where(modifiers.Contains)
                .Select(modifier => modifier.ToString())
                .Append(code)
        );
        return Keys.MacEditingCommands.TryGetValue(chord, out var commands)
            ? [.. commands.Where(command => !command.StartsWith("insert", StringComparison.Ordinal))]
            : [];
    }
}

/// <summary>
/// The page's mouse, in viewport CSS pixels. A press that moves over a draggable element starts an HTML drag, which Chromium carries
/// through from these events alone: the moves after it are its <c>dragover</c>, and the release its <c>drop</c>. Upstream's
/// <c>Mouse</c>.
/// </summary>
public sealed class Mouse(IInputTarget target, Keyboard keyboard, HeldInput shared)
{
    private readonly HashSet<MouseButton> _localButtons = [];
    private double _x;
    private double _y;
    private MouseButton? _localLastButton;

    /// <summary>Forgets the buttons held on this page once it closes or its renderer crashes.</summary>
    public void Reset()
    {
        _localButtons.Clear();
        _localLastButton = null;
        foreach (var button in shared.Buttons.Keys.ToArray())
        {
            Input.RemoveOwner(shared.Buttons, button, target);
        }

        if (shared.LastButton is { } last && !shared.Buttons.ContainsKey(last))
        {
            shared.SetLastButton(null);
        }
    }

    /// <summary>Moves the pointer.</summary>
    public async Task MoveAsync(double x, double y)
    {
        _x = x;
        _y = y;
        var button = _localLastButton ?? shared.LastButton;
        await target
            .Session.SendAsync(
                "Input.dispatchMouseEvent",
                new
                {
                    type = "mouseMoved",
                    button = Input.ButtonName(button),
                    buttons = Input.ButtonsMask(HeldButtons()),
                    x,
                    y,
                    modifiers = Input.ModifiersMask(keyboard.Modifiers()),
                }
            )
            .ConfigureAwait(false);
    }

    /// <summary>Presses a button where the pointer is; <paramref name="local"/> keeps a gesture's own press on this page alone.</summary>
    public async Task DownAsync(MouseButton button = MouseButton.Left, int clickCount = 1, bool local = false)
    {
        var hadLocal = _localButtons.Contains(button);
        var previousLocalLast = _localLastButton;
        var hadShared = shared.Buttons.TryGetValue(button, out var owners) && owners.Contains(target);
        var previousSharedLast = shared.LastButton;
        var write = 0;
        if (local)
        {
            _localButtons.Add(button);
            _localLastButton = button;
        }
        else
        {
            Input.AddOwner(shared.Buttons, button, target);
            write = shared.SetLastButton(button);
        }

        try
        {
            await target
                .Session.SendAsync(
                    "Input.dispatchMouseEvent",
                    new
                    {
                        type = "mousePressed",
                        button = Input.ButtonName(button),
                        buttons = Input.ButtonsMask(HeldButtons()),
                        x = _x,
                        y = _y,
                        modifiers = Input.ModifiersMask(keyboard.Modifiers()),
                        clickCount,
                    }
                )
                .ConfigureAwait(false);
        }
        catch
        {
            if (local)
            {
                if (!hadLocal)
                {
                    _localButtons.Remove(button);
                }

                _localLastButton = previousLocalLast;
            }
            else
            {
                if (!hadShared)
                {
                    Input.RemoveOwner(shared.Buttons, button, target);
                }

                // Only this press's own write is rolled back, and only to a button still held: a later press or release keeps its own.
                if (shared.IsLastWrite(write))
                {
                    shared.SetLastButton(
                        previousSharedLast is { } previous && shared.Buttons.ContainsKey(previous)
                            ? previousSharedLast
                            : null
                    );
                }
            }

            throw;
        }
    }

    /// <summary>
    /// Releases a button where the pointer is. The release commits before its event is sent, and a gesture's own (<c>local</c>)
    /// release also releases the button the test holds, as a tap does: one mouse serves every window.
    /// </summary>
    public async Task UpAsync(MouseButton button = MouseButton.Left, int clickCount = 1, bool local = false)
    {
        if (local)
        {
            _localButtons.Remove(button);
            _localLastButton = null;
        }

        shared.Buttons.Remove(button);
        shared.SetLastButton(null);
        await target
            .Session.SendAsync(
                "Input.dispatchMouseEvent",
                new
                {
                    type = "mouseReleased",
                    button = Input.ButtonName(button),
                    buttons = Input.ButtonsMask(HeldButtons()),
                    x = _x,
                    y = _y,
                    modifiers = Input.ModifiersMask(keyboard.Modifiers()),
                    clickCount,
                }
            )
            .ConfigureAwait(false);
    }

    /// <summary>Moves to a point and clicks <paramref name="clickCount"/> times, the events sent back to back as one gesture.</summary>
    public async Task ClickAsync(double x, double y, MouseButton button = MouseButton.Left, int clickCount = 1)
    {
        var events = new List<Task> { MoveAsync(x, y) };
        for (var count = 1; count <= clickCount; count += 1)
        {
            events.Add(DownAsync(button, count));
            events.Add(UpAsync(button, count));
        }

        await Task.WhenAll(events).ConfigureAwait(false);
    }

    /// <summary>A wheel event where the pointer is.</summary>
    public async Task WheelAsync(double deltaX, double deltaY) =>
        await target
            .Session.SendAsync(
                "Input.dispatchMouseEvent",
                new
                {
                    type = "mouseWheel",
                    x = _x,
                    y = _y,
                    buttons = Input.ButtonsMask(HeldButtons()),
                    modifiers = Input.ModifiersMask(keyboard.Modifiers()),
                    deltaX,
                    deltaY,
                }
            )
            .ConfigureAwait(false);

    private HashSet<MouseButton> HeldButtons() => [.. shared.Buttons.Keys, .. _localButtons];
}

/// <summary>
/// The page's touchscreen, one finger, in viewport CSS pixels. Each event carries the modifiers the keyboard holds, as the mouse's do. A
/// finger that is down is lifted with <see cref="EndAsync"/>, or <see cref="CancelAsync"/> when the gesture fails, so the app never reads
/// the failed gesture as a tap. Upstream's <c>Touchscreen</c>.
/// </summary>
public sealed class Touchscreen(IInputTarget target, Keyboard keyboard)
{
    /// <summary>How long after the last planned time the lift of a paced gesture is reported. Upstream's <c>LIFT_MS</c>.</summary>
    private const double LiftMs = 1;

    private int _touches;
    private double? _lastAt;

    /// <summary>How many touches started; the last one owns the finger. Upstream's <c>started</c>.</summary>
    public int Started => Volatile.Read(ref _touches);

    /// <summary>Puts the finger down at a point, as the next touch. Upstream's <c>start</c>.</summary>
    public Task StartAsync(double x, double y, double? at = null)
    {
        Interlocked.Increment(ref _touches);
        _lastAt = at;
        return SendAsync("touchStart", [new { x, y }], at);
    }

    /// <summary>Moves the finger to a point. Upstream's <c>move</c>.</summary>
    public async Task MoveAsync(double x, double y, double? at = null)
    {
        _lastAt = at;
        await SendAsync("touchMove", [new { x, y }], at).ConfigureAwait(false);
    }

    /// <summary>Lifts the finger. Upstream's <c>end</c>.</summary>
    public async Task EndAsync() => await SendAsync("touchEnd", [], _lastAt + LiftMs).ConfigureAwait(false);

    /// <summary>Cancels the touch, as the system does when it takes a gesture over. Upstream's <c>cancel</c>.</summary>
    public async Task CancelAsync() => await SendAsync("touchCancel", []).ConfigureAwait(false);

    // `at` is the planned time of the event in epoch milliseconds, sent as CDP's seconds.
    private async Task SendAsync(string type, object[] touchPoints, double? at = null)
    {
        var parameters = new Dictionary<string, object>
        {
            ["type"] = type,
            ["touchPoints"] = touchPoints,
            ["modifiers"] = Input.ModifiersMask(keyboard.Modifiers()),
        };
        if (at is { } milliseconds)
        {
            parameters["timestamp"] = milliseconds / 1000;
        }

        await target.Session.SendAsync("Input.dispatchTouchEvent", parameters).ConfigureAwait(false);
    }
}
