// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// Keyboard input to one screen: keys go to whatever holds focus on it, not to a locator's element (a locator has no keyboard; <see cref="Locator.PressAsync"/>
/// and <see cref="Locator.FillAsync(string, ActionOptions?, CancellationToken)"/> send keys to that element). Upstream's <c>Keyboard</c>
/// (<c>screen.keyboard</c>).
/// </summary>
public class Keyboard
{
    private readonly Screen _screen;

    internal Keyboard(Screen screen)
    {
        _screen = screen;
    }

    /// <summary>
    /// A keyboard over the same screen as <paramref name="core"/>: what an engine's <see cref="EngineExtension.Keyboard"/> derives to change or add a
    /// key (upstream spreads the core keyboard, <c>{ ...core, press }</c>).
    /// </summary>
    protected Keyboard(Keyboard core)
    {
        ArgumentNullException.ThrowIfNull(core);
        _screen = core._screen;
    }

    /// <summary>
    /// Types plain text into whatever holds focus, as keystrokes. A secret goes through <see cref="Locator.FillAsync(Secret, ActionOptions?, CancellationToken)"/>,
    /// which never types it. Throws <c>UNSUPPORTED_CAPABILITY</c> on an engine that declares no keyboard.
    /// </summary>
    public virtual Task TypeAsync(
        string text,
        ActionOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(text);
        CheckOptions("keyboard.type", options);
        return _screen.RunStepAsync(StepKind.Screen, "keyboard.type", $"{text.Length} chars", () =>
            _screen.Engine.TypeTextAsync(text, options?.Timeout, cancellationToken)
        );
    }

    /// <summary>
    /// Refuses a <see cref="Secret"/> with <c>POLICY_DENIED</c>: a secret is filled into a field with
    /// <see cref="Locator.FillAsync(Secret, ActionOptions?, CancellationToken)"/>, never typed. Upstream's <c>guardKeyboard</c> on
    /// <c>screen.keyboard.type</c>; the task faults, as an async function that throws does.
    /// </summary>
    public virtual Task TypeAsync(
        Secret secret,
        ActionOptions? options = null,
        CancellationToken cancellationToken = default
    ) => Task.FromException(Keys.KeyboardRefusesSecret("screen", "type"));

    /// <summary>
    /// Refuses a <see cref="Secret"/> with <c>POLICY_DENIED</c>, as <see cref="TypeAsync(Secret, ActionOptions?, CancellationToken)"/> does.
    /// Upstream's <c>guardKeyboard</c> on <c>screen.keyboard.press</c>.
    /// </summary>
    public virtual Task PressAsync(
        Secret secret,
        ActionOptions? options = null,
        CancellationToken cancellationToken = default
    ) => Task.FromException(Keys.KeyboardRefusesSecret("screen", "press"));

    /// <summary>
    /// Sends one key or chord: <c>Enter</c>, <c>Escape</c>, <c>Shift+Tab</c>, a character. Throws <c>UNSUPPORTED_CAPABILITY</c> on an engine that
    /// declares no keyboard.
    /// </summary>
    public virtual Task PressAsync(
        string key,
        ActionOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(key);
        CheckOptions("keyboard.press", options);
        return _screen.RunStepAsync(StepKind.Screen, "keyboard.press", Keys.KeyLabel(key), () =>
            _screen.Engine.PressKeyAsync(key, options?.Timeout, cancellationToken)
        );
    }

    /// <summary>
    /// Hides the on-screen keyboard. Upstream's <c>dismiss</c> exists only where the engine declares it; C# has no optional member, so
    /// <see cref="CanDismiss"/> says whether it does, and a call without it throws <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    public virtual Task DismissAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
    {
        CheckOptions("keyboard.dismiss", options);
        return _screen.RunStepAsync(StepKind.Screen, "keyboard.dismiss", "", () =>
            _screen.Engine.DismissKeyboardAsync(options?.Timeout, cancellationToken)
        );
    }

    /// <summary>Whether the engine has an on-screen keyboard <see cref="DismissAsync"/> hides. .NET-only: see <see cref="DismissAsync"/>.</summary>
    public virtual bool CanDismiss => _screen.Engine.CanDismissKeyboard;

    internal static void CheckOptions(string api, ActionOptions? options)
    {
        if (options is not null)
        {
            Time.CheckStepTimeout(options.Timeout, api + " option");
        }
    }
}
