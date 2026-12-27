// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Electron.Cdp;
using E2E.Engine;
using E2E.Internal;

namespace E2E.Electron;

/// <summary>
/// The keyboard of one window of an Electron app: core's keyboard whose <c>PressAsync</c> takes <see cref="ElectronPressOptions"/> and
/// <c>TypeAsync</c> takes <see cref="ElectronTypeOptions"/>, with <see cref="DownAsync(string, CancellationToken)"/>,
/// <see cref="UpAsync(string, CancellationToken)"/> and <see cref="InsertTextAsync(string, CancellationToken)"/>. Keys go to the screen's own
/// window, for whatever holds focus there. Read it as <c>(ElectronKeyboard)screen.Keyboard</c>. Each call is a
/// <c>screen.keyboard.&lt;method&gt;</c> step. Upstream's <c>ElectronKeyboard</c> (<c>fixtures.ts</c>), built by <c>createKeyboard</c> of
/// <c>input-members.ts</c>.
/// </summary>
public sealed class ElectronKeyboard : Keyboard
{
    private readonly Func<string, ActionOptions?, CancellationToken, Task> _press;
    private readonly Func<string, ActionOptions?, CancellationToken, Task> _type;
    private readonly Func<string, CancellationToken, Task> _down;
    private readonly Func<string, CancellationToken, Task> _up;
    private readonly Func<string, CancellationToken, Task> _insertText;

    private ElectronKeyboard(Keyboard core, ElectronSurface surface, EngineStepFactory step)
        : base(core)
    {
        _press = Pressing(surface, step);
        _type = Typing(surface, step);
        _down = Holding(surface, step, "down");
        _up = Holding(surface, step, "up");
        _insertText = Inserting(surface, step);
    }

    /// <summary>The keyboard of one screen over <paramref name="core"/>. Upstream's <c>createKeyboard</c>.</summary>
    internal static ElectronKeyboard Create(Keyboard core, ElectronSurface surface, EngineStepFactory step)
    {
        ArgumentNullException.ThrowIfNull(core);
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(step);
        return new ElectronKeyboard(core, surface, step);
    }

    /// <summary>
    /// Presses one key, with its modifiers: <c>Escape</c>, <c>ControlOrMeta+A</c>, <c>Shift+Tab</c>. Pass an
    /// <see cref="ElectronPressOptions"/> for a <see cref="ElectronPressOptions.Native"/> press. Upstream's <c>press</c>.
    /// </summary>
    public override Task PressAsync(
        string key,
        ActionOptions? options = null,
        CancellationToken cancellationToken = default
    ) => _press(key, options, cancellationToken);

    /// <summary>
    /// Types plain text key by key. Pass an <see cref="ElectronTypeOptions"/> with <see cref="ElectronTypeOptions.Delay"/> to wait between keys; a
    /// paced type runs on the test's timeout instead of the action timeout. Upstream's <c>type</c>.
    /// </summary>
    public override Task TypeAsync(
        string text,
        ActionOptions? options = null,
        CancellationToken cancellationToken = default
    ) => _type(text, options, cancellationToken);

    /// <summary>Holds one key until <see cref="UpAsync(string, CancellationToken)"/>; a held modifier applies to the keys and mouse events after it. Upstream's <c>down</c>.</summary>
    public Task DownAsync(string key, CancellationToken cancellationToken = default) => _down(key, cancellationToken);

    /// <summary>Releases a held key. Upstream's <c>up</c>.</summary>
    public Task UpAsync(string key, CancellationToken cancellationToken = default) => _up(key, cancellationToken);

    /// <summary>Inserts text as an input method's commit would: input events and no key events. Upstream's <c>insertText</c>.</summary>
    public Task InsertTextAsync(string text, CancellationToken cancellationToken = default) =>
        _insertText(text, cancellationToken);

    /// <summary>Refuses a <see cref="Secret"/> with <c>POLICY_DENIED</c>: a secret is filled into a field, never keyed.</summary>
    public Task DownAsync(Secret secret, CancellationToken cancellationToken = default) =>
        Task.FromException(E2E.Internal.Keys.KeyboardRefusesSecret("screen", "down"));

    /// <summary>Refuses a <see cref="Secret"/> with <c>POLICY_DENIED</c>, as <see cref="DownAsync(Secret, CancellationToken)"/> does.</summary>
    public Task UpAsync(Secret secret, CancellationToken cancellationToken = default) =>
        Task.FromException(E2E.Internal.Keys.KeyboardRefusesSecret("screen", "up"));

    /// <summary>Refuses a <see cref="Secret"/> with <c>POLICY_DENIED</c>, as <see cref="DownAsync(Secret, CancellationToken)"/> does.</summary>
    public Task InsertTextAsync(Secret secret, CancellationToken cancellationToken = default) =>
        Task.FromException(E2E.Internal.Keys.KeyboardRefusesSecret("screen", "insertText"));

    private static string PlainText(string? value, string method) =>
        value ?? throw new TestException("INVALID_ARGUMENT", $"screen.keyboard.{method} takes a string");

    private static string CharsLabel(object? value) => $"{(value as string)?.EnumerateRunes().Count() ?? 0} chars";

    private static EngineStepBudget Budgeted(ActionOptions? options, EngineStepBudget otherwise) =>
        options?.Timeout is { } timeout ? EngineStepBudget.Of(timeout) : otherwise;

    private static Func<string, ActionOptions?, CancellationToken, Task> Pressing(
        ElectronSurface surface,
        EngineStepFactory step
    )
    {
        var run = step.Step<string, (ActionOptions? Options, CancellationToken Token), bool>(
            new EngineStepOptions
            {
                Name = "screen.keyboard.press",
                Label = args =>
                    E2E.Internal.Keys.KeyLabel(args[0] as string ?? "")
                    + (
                        (((ActionOptions? Options, CancellationToken Token))args[1]!).Options
                            is ElectronPressOptions { Native: true }
                            ? " (native)"
                            : ""
                    ),
                Timeout = args =>
                    Budgeted(
                        (((ActionOptions? Options, CancellationToken Token))args[1]!).Options,
                        EngineStepBudget.Action
                    ),
            },
            (call, key, bound) => ElectronExtension.RunAsync(call, bound.Token, async operation =>
                {
                    _ = Actions.KeyChordOf(PlainText(key, "press"));
                    if (bound.Options is ElectronPressOptions { Native: true })
                    {
                        await surface.PressNativeKeyAsync(key, operation).ConfigureAwait(false);
                    }
                    else
                    {
                        await surface.PressKeyAsync(key, operation).ConfigureAwait(false);
                    }

                    return true;
                })
        );
        return (key, options, cancellationToken) =>
        {
            CheckOptions("keyboard.press", options);
            return run(key, (options, cancellationToken));
        };
    }

    private static Func<string, ActionOptions?, CancellationToken, Task> Typing(
        ElectronSurface surface,
        EngineStepFactory step
    )
    {
        var run = step.Step<string, (ActionOptions? Options, CancellationToken Token), bool>(
            new EngineStepOptions
            {
                Name = "screen.keyboard.type",
                Label = args => CharsLabel(args[0]),
                Timeout = args =>
                {
                    var options = (((ActionOptions? Options, CancellationToken Token))args[1]!).Options;
                    // A delay per character can outlast the action timeout: paced typing gets the test's, as upstream's `paced` decides.
                    return Budgeted(
                        options,
                        options is ElectronTypeOptions { Delay: { } delay } && delay > TimeSpan.Zero
                            ? EngineStepBudget.Test
                            : EngineStepBudget.Action
                    );
                },
            },
            (call, text, bound) => ElectronExtension.RunAsync(call, bound.Token, async operation =>
                {
                    var typed = PlainText(text, "type");
                    var delay = (bound.Options as ElectronTypeOptions)?.Delay ?? TimeSpan.Zero;
                    if (delay < TimeSpan.Zero)
                    {
                        throw new TestException(
                            "INVALID_ARGUMENT",
                            "screen.keyboard.type({ delay }) takes a number of milliseconds"
                        );
                    }

                    await surface
                        .InputAsync(
                            "keyboard.type",
                            (window, budget) => Actions.TypeKeysAsync(window, typed, delay, budget),
                            operation
                        )
                        .ConfigureAwait(false);
                    return true;
                })
        );
        return (text, options, cancellationToken) =>
        {
            CheckOptions("keyboard.type", options);
            return run(text, (options, cancellationToken));
        };
    }

    private static Func<string, CancellationToken, Task> Holding(
        ElectronSurface surface,
        EngineStepFactory step,
        string direction
    )
    {
        var run = step.Step<string, CancellationToken, bool>(
            new EngineStepOptions
            {
                Name = "screen.keyboard." + direction,
                Label = args => E2E.Internal.Keys.KeyLabel(args[0] as string ?? ""),
            },
            (call, key, token) => ElectronExtension.RunAsync(call, token, async operation =>
                {
                    var name = PlainText(key, direction);
                    if (!Input.HasKey(name))
                    {
                        throw ElectronErrors.Unsupported(
                            $"the keyboard has no key {System.Text.Json.JsonSerializer.Serialize(name)}: name a key such as \"Shift\" or \"Enter\", or a character of a US keyboard"
                        );
                    }

                    await surface
                        .InputAsync(
                            $"keyboard.{direction}",
                            (window, budget) =>
                                budget.SendAsync(() =>
                                    direction == "down"
                                        ? window.Page.Keyboard.DownAsync(name)
                                        : window.Page.Keyboard.UpAsync(name)
                                ),
                            operation
                        )
                        .ConfigureAwait(false);
                    return true;
                })
        );
        return (key, cancellationToken) => run(key, cancellationToken);
    }

    private static Func<string, CancellationToken, Task> Inserting(ElectronSurface surface, EngineStepFactory step)
    {
        var run = step.Step<string, CancellationToken, bool>(
            new EngineStepOptions { Name = "screen.keyboard.insertText", Label = args => CharsLabel(args[0]) },
            (call, text, token) => ElectronExtension.RunAsync(call, token, async operation =>
                {
                    var inserted = PlainText(text, "insertText");
                    await surface
                        .InputAsync(
                            "keyboard.insertText",
                            (window, budget) => budget.SendAsync(() => window.Page.Keyboard.InsertTextAsync(inserted)),
                            operation
                        )
                        .ConfigureAwait(false);
                    return true;
                })
        );
        return (text, cancellationToken) => run(text, cancellationToken);
    }
}

/// <summary>
/// Pointer input to one window of an Electron app, in viewport CSS pixels. Each call is a <c>screen.mouse.&lt;method&gt;</c> step. Upstream's
/// <c>ElectronMouse</c> (<c>fixtures.ts</c>), built by <c>createMouse</c> of <c>input-members.ts</c>.
/// </summary>
public sealed class ElectronMouse
{
    private readonly Func<double, double, CancellationToken, Task> _move;
    private readonly Func<MouseButton, CancellationToken, Task> _down;
    private readonly Func<MouseButton, CancellationToken, Task> _up;
    private readonly Func<double, double, CancellationToken, Task> _wheel;

    private ElectronMouse(ElectronSurface surface, EngineStepFactory step)
    {
        _move = Pointing(surface, step, "move", "move(x, y)", (window, budget, x, y) =>
            budget.SendAsync(() => window.Page.Mouse.MoveAsync(x, y))
        );
        _down = Pressing(surface, step, "down", (window, budget, button) =>
            budget.SendAsync(() => window.Page.Mouse.DownAsync(button))
        );
        _up = Pressing(surface, step, "up", (window, budget, button) =>
            budget.SendAsync(() => window.Page.Mouse.UpAsync(button))
        );
        _wheel = Pointing(surface, step, "wheel", "wheel(deltaX, deltaY)", (window, budget, x, y) =>
            Actions.SendWheelAsync(budget, window, x, y)
        );
    }

    /// <summary>The mouse of one screen. Upstream's <c>createMouse</c>.</summary>
    internal static ElectronMouse Create(ElectronSurface surface, EngineStepFactory step)
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(step);
        return new ElectronMouse(surface, step);
    }

    /// <summary>Moves the pointer to a point of the viewport. Upstream's <c>move</c>.</summary>
    public Task MoveAsync(double x, double y, CancellationToken cancellationToken = default) =>
        _move(x, y, cancellationToken);

    /// <summary>Presses a button where the pointer is; the left one by default. Upstream's <c>down</c>.</summary>
    public Task DownAsync(MouseButton button = MouseButton.Left, CancellationToken cancellationToken = default) =>
        _down(button, cancellationToken);

    /// <summary>Releases a button where the pointer is; the left one by default. Upstream's <c>up</c>.</summary>
    public Task UpAsync(MouseButton button = MouseButton.Left, CancellationToken cancellationToken = default) =>
        _up(button, cancellationToken);

    /// <summary>Scrolls by a wheel turn where the pointer is. Upstream's <c>wheel</c>.</summary>
    public Task WheelAsync(double deltaX, double deltaY, CancellationToken cancellationToken = default) =>
        _wheel(deltaX, deltaY, cancellationToken);

    private static Func<double, double, CancellationToken, Task> Pointing(
        ElectronSurface surface,
        EngineStepFactory step,
        string method,
        string call,
        Func<AppWindow, Budget, double, double, Task> send
    )
    {
        var run = step.Step<(double X, double Y), CancellationToken, bool>(
            new EngineStepOptions { Name = "screen.mouse." + method },
            (engine, point, token) => ElectronExtension.RunAsync(engine, token, async operation =>
                {
                    if (!double.IsFinite(point.X) || !double.IsFinite(point.Y))
                    {
                        throw new TestException("INVALID_ARGUMENT", $"screen.mouse.{call} takes two numbers");
                    }

                    await surface
                        .InputAsync(
                            $"mouse.{method}",
                            (window, budget) => send(window, budget, point.X, point.Y),
                            operation
                        )
                        .ConfigureAwait(false);
                    return true;
                })
        );
        return (x, y, cancellationToken) => run((x, y), cancellationToken);
    }

    private static Func<MouseButton, CancellationToken, Task> Pressing(
        ElectronSurface surface,
        EngineStepFactory step,
        string method,
        Func<AppWindow, Budget, MouseButton, Task> send
    )
    {
        var run = step.Step<MouseButton, CancellationToken, bool>(
            new EngineStepOptions { Name = "screen.mouse." + method },
            (engine, button, token) => ElectronExtension.RunAsync(engine, token, async operation =>
                {
                    if (!Enum.IsDefined(button))
                    {
                        throw new TestException(
                            "INVALID_ARGUMENT",
                            "screen.mouse takes { button: 'left' | 'right' | 'middle' }"
                        );
                    }

                    await surface
                        .InputAsync($"mouse.{method}", (window, budget) => send(window, budget, button), operation)
                        .ConfigureAwait(false);
                    return true;
                })
        );
        return (button, cancellationToken) => run(button, cancellationToken);
    }
}
