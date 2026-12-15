// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using E2E.Engine;
using WebDriverBiDi;
using WebDriverBiDi.Input;

namespace E2E.Bidi;

/// <summary>A mouse button by name. Upstream's <c>MouseButton</c>.</summary>
internal enum MouseButton
{
    /// <summary>The main button.</summary>
    Left,

    /// <summary>The wheel button.</summary>
    Middle,

    /// <summary>The secondary button.</summary>
    Right,
}

/// <summary>A chord as the keyboard presses it: the key and the modifiers held with it, outermost first. The shape <c>parseChord</c> answers.</summary>
/// <param name="Key">The key pressed under the modifiers.</param>
/// <param name="Modifiers">The modifiers held, outermost first.</param>
internal sealed record KeyChord(string Key, IReadOnlyList<string> Modifiers);

/// <summary>
/// Trusted input through WebDriver BiDi's <c>input.performActions</c>: a mouse and a keyboard per tab. The protocol keeps what is held (a
/// button, a modifier) between calls, as a person's hands do; each class mirrors it so a release is sent for exactly what went down. This
/// holder keeps the key tables and <c>parseChord</c>. Port of upstream's <c>packages/bidi/src/input.ts</c>. .NET-only holder name: C# has no
/// free functions.
/// </summary>
internal static class Input
{
    /// <summary>
    /// The keys the keyboard presses by name, as the WebDriver key codes the protocol takes (WebDriver, "Keyboard actions"): the named keys
    /// of the contract grammar, the modifiers, and the key names the web engine takes beside them (Playwright's: <c>Meta</c>, the numpad,
    /// the left and right modifiers). <c>Enter</c> is the main Enter key (<c></c>, code <c>Enter</c>), not the numpad's (<c></c>,
    /// code <c>NumpadEnter</c>). Upstream's <c>KEY_CODES</c>.
    /// </summary>
    private static readonly Dictionary<string, string> s_keyCodes = new(StringComparer.Ordinal)
    {
        ["Enter"] = "",
        ["NumpadEnter"] = "",
        ["Escape"] = "",
        ["Tab"] = "",
        ["Backspace"] = "",
        ["Delete"] = "",
        ["Insert"] = "",
        ["Space"] = " ",
        ["ArrowUp"] = "",
        ["ArrowDown"] = "",
        ["ArrowLeft"] = "",
        ["ArrowRight"] = "",
        ["Home"] = "",
        ["End"] = "",
        ["PageUp"] = "",
        ["PageDown"] = "",
        ["Pause"] = "",
        ["Help"] = "",
        ["Cancel"] = "",
        ["F1"] = "",
        ["F2"] = "",
        ["F3"] = "",
        ["F4"] = "",
        ["F5"] = "",
        ["F6"] = "",
        ["F7"] = "",
        ["F8"] = "",
        ["F9"] = "",
        ["F10"] = "",
        ["F11"] = "",
        ["F12"] = "",
        ["Shift"] = "",
        ["ShiftLeft"] = "",
        ["ShiftRight"] = "",
        ["Control"] = "",
        ["ControlLeft"] = "",
        ["ControlRight"] = "",
        ["Alt"] = "",
        ["AltLeft"] = "",
        ["AltRight"] = "",
        ["Meta"] = "",
        ["MetaLeft"] = "",
        ["MetaRight"] = "",
        ["Numpad0"] = "",
        ["Numpad1"] = "",
        ["Numpad2"] = "",
        ["Numpad3"] = "",
        ["Numpad4"] = "",
        ["Numpad5"] = "",
        ["Numpad6"] = "",
        ["Numpad7"] = "",
        ["Numpad8"] = "",
        ["Numpad9"] = "",
        ["NumpadMultiply"] = "",
        ["NumpadAdd"] = "",
        ["NumpadSubtract"] = "",
        ["NumpadDecimal"] = "",
        ["NumpadDivide"] = "",
    };

    /// <summary>
    /// The physical keys of a US keyboard named by their code, as the character each types and the character it types with Shift held, as
    /// Playwright's layout names them (<c>KeyA</c>, <c>Digit3</c>, <c>Backquote</c>). Upstream's <c>CODE_KEYS</c>.
    /// </summary>
    private static readonly Dictionary<string, (string Plain, string Shifted)> s_codeKeys = BuildCodeKeys();

    /// <summary>The modifiers a chord may hold before its key. Upstream's <c>MODIFIERS</c>.</summary>
    private static readonly HashSet<string> s_modifiers = new(StringComparer.Ordinal)
    {
        "Shift",
        "Control",
        "Alt",
        "Meta",
        "ControlOrMeta",
    };

    /// <summary>The right-hand key of each modifier, by the left-hand key code its plain name sends. Upstream's <c>RIGHT_MODIFIERS</c>.</summary>
    private static readonly Dictionary<string, string> s_rightModifiers = new(StringComparer.Ordinal)
    {
        [""] = "",
        [""] = "",
        [""] = "",
        [""] = "",
    };

    /// <summary>
    /// Whether the keyboard has a key of this name: a named key, a modifier, a key code, a line break (the Enter key), or a single character
    /// the contract's key grammar takes. A control or private-use character is refused, since the protocol would read a private-use one as a
    /// raw WebDriver key code. Upstream's <c>hasKey</c>.
    /// </summary>
    public static bool HasKey(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (s_keyCodes.ContainsKey(PlatformModifier(name)) || s_codeKeys.ContainsKey(name) || name is "\n" or "\r")
        {
            return true;
        }

        return name.EnumerateRunes().Count() == 1 && KeyGrammar.ParseKey(name) is { Character: not null };
    }

    /// <summary>
    /// Parses a chord such as <c>Shift+Tab</c>, <c>ControlOrMeta+KeyA</c>, or <c>+</c>: the modifiers held, outermost first, and the key pressed
    /// under them. A key named by its code is pressed as the character it types with those modifiers (<c>Shift+Digit3</c> types <c>#</c>).
    /// Null for a chord with an unknown modifier or key. Upstream's <c>parseChord</c>.
    /// </summary>
    public static KeyChord? ParseChord(string chord)
    {
        ArgumentNullException.ThrowIfNull(chord);
        if (chord == "")
        {
            return null;
        }

        // The `+` key itself, alone (`+`) or after modifiers (`Shift++`).
        var parts =
            chord == "+" ? ["+"]
            : chord.EndsWith("++", StringComparison.Ordinal) ? [.. chord[..^2].Split('+'), "+"]
            : chord.Split('+');
        var last = parts[^1];
        if (last == "")
        {
            return null;
        }

        var modifiers = new List<string>();
        foreach (var part in parts[..^1])
        {
            if (!s_modifiers.Contains(part) || modifiers.Contains(part))
            {
                return null;
            }

            modifiers.Add(part);
        }

        if (!HasKey(last))
        {
            return null;
        }

        var key = s_codeKeys.TryGetValue(last, out var code)
            ? modifiers.Contains("Shift")
                ? code.Shifted
                : code.Plain
            : last;
        return new KeyChord(key, modifiers);
    }

    /// <summary>
    /// <c>Math.round</c> as JavaScript rounds: halves go toward positive infinity. .NET-only: <see cref="Math.Round(double)"/> rounds halves to
    /// even, which would send a different point than upstream does.
    /// </summary>
    internal static double Round(double value) => Math.Floor(value + 0.5);

    /// <summary>The value a key action sends for a key name or a character. Upstream's <c>keyValue</c>.</summary>
    internal static string KeyValue(string name)
    {
        // A line break is the Enter key, as a person types it.
        if (name is "\n" or "\r")
        {
            return s_keyCodes["Enter"];
        }

        var resolved = PlatformModifier(name);
        return s_keyCodes.TryGetValue(resolved, out var value) ? value
            : s_codeKeys.TryGetValue(resolved, out var code) ? code.Plain
            : resolved;
    }

    /// <summary>The right-hand key of a plain modifier name's left-hand value, when it has one: the modifier names only. Upstream's <c>RIGHT_MODIFIERS</c> read in <c>holds</c>.</summary>
    internal static string? RightOf(string name, string value) =>
        s_modifiers.Contains(name) && s_rightModifiers.TryGetValue(value, out var right) ? right : null;

    /// <summary><c>ControlOrMeta</c> as the platform reads it: Meta on macOS, Control elsewhere. Upstream's <c>platformModifier</c>.</summary>
    private static string PlatformModifier(string name)
    {
        if (name != "ControlOrMeta")
        {
            return name;
        }

        return OperatingSystem.IsMacOS() ? "Meta" : "Control";
    }

    private static Dictionary<string, (string Plain, string Shifted)> BuildCodeKeys()
    {
        var keys = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
        for (var letter = 'a'; letter <= 'z'; letter += (char)1)
        {
            keys["Key" + char.ToUpperInvariant(letter)] = (letter.ToString(), char.ToUpperInvariant(letter).ToString());
        }

        const string shiftedDigits = ")!@#$%^&*(";
        for (var digit = 0; digit < shiftedDigits.Length; digit += 1)
        {
            keys["Digit" + digit.ToString(CultureInfo.InvariantCulture)] = (
                digit.ToString(CultureInfo.InvariantCulture),
                shiftedDigits[digit].ToString()
            );
        }

        keys["Backquote"] = ("`", "~");
        keys["Minus"] = ("-", "_");
        keys["Equal"] = ("=", "+");
        keys["BracketLeft"] = ("[", "{");
        keys["BracketRight"] = ("]", "}");
        keys["Backslash"] = ("\\", "|");
        keys["Semicolon"] = (";", ":");
        keys["Quote"] = ("'", "\"");
        keys["Comma"] = (",", "<");
        keys["Period"] = (".", ">");
        keys["Slash"] = ("/", "?");
        return keys;
    }
}

/// <summary>The keyboard of one tab. Upstream's <c>Keyboard</c>.</summary>
/// <param name="driver">The protocol session. Upstream's <c>connection</c>.</param>
/// <param name="context">The tab's browsing context, asked for at each send.</param>
internal sealed class Keyboard(BiDiDriver driver, Func<string> context)
{
    private readonly HashSet<string> _held = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    /// <summary>Whether a key (by name) is held down; a plain modifier name is held when either side of it is. Upstream's <c>holds</c>.</summary>
    public bool Holds(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var value = Input.KeyValue(name);
        lock (_gate)
        {
            if (_held.Contains(value))
            {
                return true;
            }

            return Input.RightOf(name, value) is { } right && _held.Contains(right);
        }
    }

    /// <summary>Unique key codes for the modifiers in <paramref name="names"/> that are not currently held. Upstream's <c>unheldValues</c>.</summary>
    public IReadOnlyList<string> UnheldValues(IEnumerable<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        List<string> values = [];
        foreach (var name in names)
        {
            if (Holds(name))
            {
                continue;
            }

            var value = Input.KeyValue(name);
            if (!values.Contains(value, StringComparer.Ordinal))
            {
                values.Add(value);
            }
        }

        return values;
    }

    /// <summary>Presses a key down and holds it. Upstream's <c>down</c>.</summary>
    public async Task DownAsync(string name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);
        var value = Input.KeyValue(name);
        await SendAsync([new KeyDownAction(value)], cancellationToken).ConfigureAwait(false);
        lock (_gate)
        {
            _held.Add(value);
        }
    }

    /// <summary>Releases a key. Upstream's <c>up</c>.</summary>
    public async Task UpAsync(string name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);
        var value = Input.KeyValue(name);
        lock (_gate)
        {
            _held.Remove(value);
        }

        await SendAsync([new KeyUpAction(value)], cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Presses and releases one key. Upstream's <c>press</c>.</summary>
    public async Task PressAsync(string name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);
        var value = Input.KeyValue(name);
        await SendAsync([new KeyDownAction(value), new KeyUpAction(value)], cancellationToken).ConfigureAwait(false);

        // The keyUp released it in the protocol even when the test held it down before.
        lock (_gate)
        {
            _held.Remove(value);
        }
    }

    /// <summary>Presses and releases <paramref name="name"/> while holding any unheld <paramref name="modifiers"/>, in one protocol call. Upstream's <c>pressChord</c>.</summary>
    public async Task PressChordAsync(
        string name,
        IEnumerable<string> modifiers,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(name);
        var value = Input.KeyValue(name);
        var mods = UnheldValues(modifiers);
        List<IKeySourceAction> actions = [];
        foreach (var mod in mods)
        {
            actions.Add(new KeyDownAction(mod));
        }

        actions.Add(new KeyDownAction(value));
        actions.Add(new KeyUpAction(value));
        for (var index = mods.Count - 1; index >= 0; index -= 1)
        {
            actions.Add(new KeyUpAction(mods[index]));
        }

        try
        {
            await SendAsync(actions, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception cause) when (mods.Count > 0)
        {
            // WebDriver BiDi aborts on a failing tick before the trailing keyUp ticks run, leaving the modifiers held.
            try
            {
                await SendAsync([.. mods.Reverse().Select(mod => new KeyUpAction(mod))], CancellationToken.None)
                    .ConfigureAwait(false);
            }
#pragma warning disable CA1031 // Upstream's release is best effort: the failure that brought us here is the one to report.
            catch (Exception release)
#pragma warning restore CA1031
            {
                // The failure to report is the first one; the release's rides along on it.
                cause.Data["modifierRelease"] = release.Message;
            }

            throw;
        }

        lock (_gate)
        {
            _held.Remove(value);
        }
    }

    /// <summary>Types <paramref name="text"/> as key presses, one per character, in one call. Upstream's <c>type</c>.</summary>
    public async Task TypeAsync(string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        var values = text.EnumerateRunes().Select(rune => Input.KeyValue(rune.ToString())).ToList();
        if (values.Count == 0)
        {
            return;
        }

        List<IKeySourceAction> actions = [];
        foreach (var value in values)
        {
            actions.Add(new KeyDownAction(value));
            actions.Add(new KeyUpAction(value));
        }

        await SendAsync(actions, cancellationToken).ConfigureAwait(false);

        // Each keyUp released its key in the protocol, as a press does, even one the test held down before.
        lock (_gate)
        {
            foreach (var value in values)
            {
                _held.Remove(value);
            }
        }
    }

    /// <summary>Forgets what was held: the protocol forgets it too when the tab's document is replaced. Upstream's <c>reset</c>.</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _held.Clear();
        }
    }

    private async Task SendAsync(IEnumerable<IKeySourceAction> actions, CancellationToken cancellationToken)
    {
        var source = new KeySourceActions("e2e-keyboard");
        foreach (var action in actions)
        {
            source.Actions.Add(action);
        }

        var parameters = new PerformActionsCommandParameters(context());
        parameters.Actions.Add(source);
        await driver.Input.PerformActionsAsync(parameters, null, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>The mouse of one tab. Upstream's <c>Mouse</c>.</summary>
/// <param name="driver">The protocol session. Upstream's <c>connection</c>.</param>
/// <param name="context">The tab's browsing context, asked for at each send.</param>
/// <param name="onPointerMove">Told after each move whether the pointer sits at the origin: where Firefox's shared window pointer is.</param>
internal sealed class Mouse(BiDiDriver driver, Func<string> context, Action<bool>? onPointerMove = null)
{
    /// <summary>The pressure a mouse reports while a button is down. Upstream's <c>PRESSED</c>.</summary>
    private const double Pressed = 0.5;

    private readonly HashSet<ulong> _pressed = [];
    private readonly Lock _gate = new();
    private double _x;
    private double _y;

    /// <summary>Where the pointer is, in the tab's viewport: where the last move left it, the top left corner before any. Upstream's <c>position</c>.</summary>
    public Point Position
    {
        get
        {
            lock (_gate)
            {
                return new Point(_x, _y);
            }
        }
    }

    /// <summary>Moves the pointer to a point, over <paramref name="duration"/> when given. Upstream's <c>move</c>.</summary>
    public async Task MoveAsync(
        double x,
        double y,
        TimeSpan? duration = null,
        CancellationToken cancellationToken = default
    )
    {
        var (toX, toY) = (Input.Round(x), Input.Round(y));
        if (toX != 0 || toY != 0)
        {
            onPointerMove?.Invoke(false);
        }

        // A move with a button down carries the pressure a pressed mouse reports, as browsers give one: 0.5.
        bool held;
        lock (_gate)
        {
            held = _pressed.Count > 0;
        }

        var move = new PointerMoveAction
        {
            X = (long)toX,
            Y = (long)toY,
            Origin = Origin.Viewport,
        };
        if (duration is { } wanted && wanted > TimeSpan.Zero)
        {
            move.Duration = TimeSpan.FromMilliseconds(Input.Round(wanted.TotalMilliseconds));
        }

        if (held)
        {
            move.Pressure = Pressed;
        }

        await PointerAsync([move], cancellationToken).ConfigureAwait(false);
        lock (_gate)
        {
            _x = toX;
            _y = toY;
        }

        if (toX == 0 && toY == 0)
        {
            onPointerMove?.Invoke(true);
        }
    }

    /// <summary>Presses a button and holds it. Upstream's <c>down</c>.</summary>
    public async Task DownAsync(MouseButton button = MouseButton.Left, CancellationToken cancellationToken = default)
    {
        var code = (ulong)button;
        await PointerAsync([new PointerDownAction(code) { Pressure = Pressed }], cancellationToken)
            .ConfigureAwait(false);
        lock (_gate)
        {
            _pressed.Add(code);
        }
    }

    /// <summary>Releases a button. Upstream's <c>up</c>.</summary>
    public async Task UpAsync(MouseButton button = MouseButton.Left, CancellationToken cancellationToken = default)
    {
        var code = (ulong)button;
        lock (_gate)
        {
            _pressed.Remove(code);
        }

        await PointerAsync([new PointerUpAction(code)], cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Moves to the point and clicks <paramref name="count"/> times in a row, in one call, so the browser counts them as one multi-click.
    /// Upstream's <c>click</c>.
    /// </summary>
    public async Task ClickAsync(
        double x,
        double y,
        MouseButton button = MouseButton.Left,
        int count = 1,
        IReadOnlyList<string>? modifierValues = null,
        CancellationToken cancellationToken = default
    )
    {
        modifierValues ??= [];
        var code = (ulong)button;
        var (toX, toY) = (Input.Round(x), Input.Round(y));
        if (toX != 0 || toY != 0)
        {
            onPointerMove?.Invoke(false);
        }

        List<IPointerSourceAction> steps = [];
        for (var index = 0; index < modifierValues.Count; index += 1)
        {
            steps.Add(new PauseAction { Duration = TimeSpan.Zero });
        }

        steps.Add(
            new PointerMoveAction
            {
                X = (long)toX,
                Y = (long)toY,
                Origin = Origin.Viewport,
            }
        );
        for (var index = 0; index < count; index += 1)
        {
            steps.Add(new PointerDownAction(code) { Pressure = Pressed });
            steps.Add(new PointerUpAction(code));
        }

        if (modifierValues.Count == 0)
        {
            await PointerAsync(steps, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            List<IKeySourceAction> keys = [];
            foreach (var value in modifierValues)
            {
                keys.Add(new KeyDownAction(value));
            }

            for (var index = 0; index < 1 + (count * 2); index += 1)
            {
                keys.Add(new PauseAction { Duration = TimeSpan.Zero });
            }

            for (var index = modifierValues.Count - 1; index >= 0; index -= 1)
            {
                keys.Add(new KeyUpAction(modifierValues[index]));
            }

            for (var index = 0; index < modifierValues.Count; index += 1)
            {
                steps.Add(new PauseAction { Duration = TimeSpan.Zero });
            }

            try
            {
                var keyboard = new KeySourceActions("e2e-keyboard");
                foreach (var action in keys)
                {
                    keyboard.Actions.Add(action);
                }

                var pointer = PointerSource(steps);
                var parameters = new PerformActionsCommandParameters(context());
                parameters.Actions.Add(keyboard);
                parameters.Actions.Add(pointer);
                await driver.Input.PerformActionsAsync(parameters, null, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception cause)
            {
                // WebDriver BiDi aborts on a failing pointer tick before trailing keyUp ticks run, leaving modifiers held.
                try
                {
                    var release = new KeySourceActions("e2e-keyboard");
                    foreach (var value in modifierValues.Reverse())
                    {
                        release.Actions.Add(new KeyUpAction(value));
                    }

                    var parameters = new PerformActionsCommandParameters(context());
                    parameters.Actions.Add(release);
                    await driver
                        .Input.PerformActionsAsync(parameters, null, CancellationToken.None)
                        .ConfigureAwait(false);
                }
#pragma warning disable CA1031 // Upstream's release is best effort: the failure that brought us here is the one to report.
                catch (Exception release)
#pragma warning restore CA1031
                {
                    // The failure to report is the first one; the release's rides along on it.
                    cause.Data["modifierRelease"] = release.Message;
                }

                throw;
            }
        }

        lock (_gate)
        {
            _x = toX;
            _y = toY;
        }

        if (toX == 0 && toY == 0)
        {
            onPointerMove?.Invoke(true);
        }
    }

    /// <summary>Moves the pointer to <c>(x, y)</c> and scrolls the wheel by <c>(deltaX, deltaY)</c> in one protocol call. Upstream's <c>wheelAt</c>.</summary>
    public async Task WheelAtAsync(
        double x,
        double y,
        double deltaX,
        double deltaY,
        CancellationToken cancellationToken = default
    )
    {
        var (toX, toY) = (Input.Round(x), Input.Round(y));
        if (toX != 0 || toY != 0)
        {
            onPointerMove?.Invoke(false);
        }

        bool held;
        lock (_gate)
        {
            held = _pressed.Count > 0;
        }

        var move = new PointerMoveAction
        {
            X = (long)toX,
            Y = (long)toY,
            Origin = Origin.Viewport,
        };
        if (held)
        {
            move.Pressure = Pressed;
        }

        var wheel = new WheelSourceActions("e2e-wheel");
        wheel.Actions.Add(new PauseAction { Duration = TimeSpan.Zero });
        wheel.Actions.Add(
            new WheelScrollAction
            {
                X = (long)toX,
                Y = (long)toY,
                DeltaX = (long)Input.Round(deltaX),
                DeltaY = (long)Input.Round(deltaY),
                Origin = Origin.Viewport,
            }
        );
        var parameters = new PerformActionsCommandParameters(context());
        parameters.Actions.Add(PointerSource([move]));
        parameters.Actions.Add(wheel);
        await driver.Input.PerformActionsAsync(parameters, null, cancellationToken).ConfigureAwait(false);
        lock (_gate)
        {
            _x = toX;
            _y = toY;
        }

        if (toX == 0 && toY == 0)
        {
            onPointerMove?.Invoke(true);
        }
    }

    /// <summary>Scrolls the wheel by a delta with the pointer at its current point. Upstream's <c>wheel</c>.</summary>
    public async Task WheelAsync(double deltaX, double deltaY, CancellationToken cancellationToken = default)
    {
        var at = Position;
        var source = new WheelSourceActions("e2e-wheel");
        source.Actions.Add(
            new WheelScrollAction
            {
                X = (long)at.X,
                Y = (long)at.Y,
                DeltaX = (long)Input.Round(deltaX),
                DeltaY = (long)Input.Round(deltaY),
                Origin = Origin.Viewport,
            }
        );
        var parameters = new PerformActionsCommandParameters(context());
        parameters.Actions.Add(source);
        await driver.Input.PerformActionsAsync(parameters, null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Forgets what was held: the protocol forgets it too when the tab's document is replaced. Upstream's <c>reset</c>.</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _pressed.Clear();
        }
    }

    private static PointerSourceActions PointerSource(IEnumerable<IPointerSourceAction> actions)
    {
        var source = new PointerSourceActions("e2e-mouse")
        {
            Parameters = new PointerParameters { PointerType = PointerType.Mouse },
        };
        foreach (var action in actions)
        {
            source.Actions.Add(action);
        }

        return source;
    }

    private async Task PointerAsync(IEnumerable<IPointerSourceAction> actions, CancellationToken cancellationToken)
    {
        var parameters = new PerformActionsCommandParameters(context());
        parameters.Actions.Add(PointerSource(actions));
        await driver.Input.PerformActionsAsync(parameters, null, cancellationToken).ConfigureAwait(false);
    }
}
