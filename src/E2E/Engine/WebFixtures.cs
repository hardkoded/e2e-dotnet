// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;
using E2E.Internal;

namespace E2E.Engine;

/// <summary><c>App</c> on a web target. A <see cref="WebEngineAdapter"/> target always declares <c>app.url</c>, so <see cref="BaseUrl"/> is always set. Upstream's <c>WebApp</c> (<c>web/fixtures.ts</c>).</summary>
public sealed class WebApp : App
{
    internal WebApp(
        ITargetSession session,
        string baseUrl,
        Func<CancellationToken> token,
        StepRecorder? steps,
        bool pinnedApp,
        string target
    )
        : base(session, baseUrl, token, steps, pinnedApp, target) { }

    /// <summary>The target's <c>app.url</c> with the run's port and no trailing slash: <c>$"{app.BaseUrl}/api/users"</c>.</summary>
    public new string BaseUrl => base.BaseUrl!;
}

/// <summary>
/// What a context on a <see cref="WebEngineAdapter"/> holds beside <c>Screen</c>: <see cref="App"/> with its
/// <see cref="WebApp.BaseUrl"/> always set. Read it from <c>context.Members&lt;WebFixtures&gt;()</c> after a typed
/// <c>Launch.LaunchAsync&lt;WebFixtures&gt;</c>. Upstream's <c>WebFixtures</c> (<c>web/fixtures.ts</c>).
/// </summary>
public sealed class WebFixtures
{
    internal WebFixtures(WebApp app)
    {
        App = app;
    }

    /// <summary>The app, with its base URL always set.</summary>
    public WebApp App { get; }
}

/// <summary>
/// What <c>Screen.NavigateAsync(url, options)</c> takes on a web screen: the <see cref="ActionOptions.Timeout"/> and the event the
/// navigation waits for. Upstream's <c>ActionOptions &amp; { waitUntil?: NavigationEvent }</c> (<c>web/fixtures.ts</c>).
/// </summary>
public sealed class WebNavigateOptions : ActionOptions
{
    /// <summary>The event that ends the wait. Default: <see cref="GotoWaitUntil.DomContentLoaded"/>, so a stalled image does not hold the step.</summary>
    public GotoWaitUntil? WaitUntil { get; init; }
}

/// <summary>What <c>screen.Keyboard.TypeAsync</c> takes beside the text on a web screen. Upstream's <c>WebTypeOptions</c> (<c>web/fixtures.ts</c>).</summary>
public sealed class WebTypeOptions : ActionOptions
{
    /// <summary>Milliseconds between keys. Default: 0.</summary>
    public TimeSpan? Delay { get; init; }
}

/// <summary>
/// The keyboard of a web screen: core's keyboard whose <c>PressAsync</c> takes Playwright's key names and <c>TypeAsync</c> takes
/// <see cref="WebTypeOptions"/>, so a <see cref="WebTypeOptions.Delay"/> types plain text key by key, that many milliseconds apart; it adds
/// <see cref="DownAsync(string, CancellationToken)"/>, <see cref="UpAsync(string, CancellationToken)"/> and
/// <see cref="InsertTextAsync(string, CancellationToken)"/>. Keys go to one tab, for whatever holds focus there, whichever tab is active.
/// None takes a secret: fill one with <c>Locator.FillAsync</c>. On a web target <c>Screen.Keyboard</c> is a <c>WebKeyboard</c>: read it through
/// <c>((WebKeyboard)Screen.Keyboard)</c>. Upstream's <c>WebKeyboard</c> (<c>web/fixtures.ts</c>), built by <c>tabKeyboard</c> of
/// <c>web/page-members.ts</c>.
/// </summary>
public sealed class WebKeyboard : Keyboard
{
    private readonly WebTabKeyboard _inputs;
    private readonly Func<string, ActionOptions?, CancellationToken, Task> _press;
    private readonly Func<string, CancellationToken, Task> _down;
    private readonly Func<string, CancellationToken, Task> _up;
    private readonly Func<string, CancellationToken, Task> _insertText;
    private readonly Func<string, WebTypeOptions?, CancellationToken, Task> _type;

    private WebKeyboard(Keyboard core, WebTabKeyboard inputs, EngineStepFactory step)
        : base(core)
    {
        _inputs = inputs;
        _press = Pressing(step);
        _down = Plain(step, "down", KeyLabel, inputs.Down);
        _up = Plain(step, "up", KeyLabel, inputs.Up);
        _insertText = Plain(step, "insertText", CharsLabel, inputs.InsertText);
        _type = Typing(step);
    }

    /// <summary>
    /// Builds the web keyboard of one screen from <paramref name="core"/>: <paramref name="step"/> records each <c>screen.keyboard.*</c> step and
    /// resolves its budget, and <paramref name="inputs"/> sends the keys to a tab of the session.
    /// </summary>
    internal static WebKeyboard Create(Keyboard core, EngineStepFactory step, WebTabKeyboard inputs)
    {
        ArgumentNullException.ThrowIfNull(core);
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(inputs);
        return new WebKeyboard(core, inputs, step);
    }

    /// <summary>
    /// Sends one key or chord to whatever holds focus on this screen, by Playwright's names: <c>Enter</c>, <c>Digit5</c>, <c>NumpadEnter</c>,
    /// <c>Shift+Numpad1</c>, <c>ControlOrMeta+KeyA</c>, and a character off the US layout. An unknown key is <c>INVALID_ARGUMENT</c>. Upstream's
    /// <c>WebKeyboard.press</c>.
    /// </summary>
    public override Task PressAsync(
        string key,
        ActionOptions? options = null,
        CancellationToken cancellationToken = default
    ) => _press(key, options, cancellationToken);

    /// <summary>
    /// Types plain text into whatever holds focus on this screen, as keystrokes. Pass a <see cref="WebTypeOptions"/> with
    /// <see cref="WebTypeOptions.Delay"/> to wait between keys; a paced type runs on the test's timeout instead of the action timeout. A secret
    /// goes through <see cref="Locator.FillAsync(Secret, ActionOptions?, CancellationToken)"/>. Upstream's <c>WebKeyboard.type</c>.
    /// </summary>
    public override Task TypeAsync(
        string text,
        ActionOptions? options = null,
        CancellationToken cancellationToken = default
    ) => _type(text, options as WebTypeOptions, cancellationToken);

    /// <summary>Holds a key until <see cref="UpAsync(string, CancellationToken)"/> or a <see cref="PressAsync"/> that includes it; repeated calls send a repeat event. Upstream's <c>WebKeyboard.down</c>.</summary>
    public Task DownAsync(string key, CancellationToken cancellationToken = default) => _down(key, cancellationToken);

    /// <summary>Releases a held key. Upstream's <c>WebKeyboard.up</c>.</summary>
    public Task UpAsync(string key, CancellationToken cancellationToken = default) => _up(key, cancellationToken);

    /// <summary>Inserts text as an input method's commit would: an <c>input</c> event and no key events. Upstream's <c>WebKeyboard.insertText</c>.</summary>
    public Task InsertTextAsync(string text, CancellationToken cancellationToken = default) =>
        _insertText(text, cancellationToken);

    /// <summary>Refuses a <see cref="Secret"/> with <c>POLICY_DENIED</c>: a secret is filled into a field, never keyed.</summary>
    public Task DownAsync(Secret secret, CancellationToken cancellationToken = default) =>
        Task.FromException(Keys.KeyboardRefusesSecret("screen", "down"));

    /// <summary>Refuses a <see cref="Secret"/> with <c>POLICY_DENIED</c>, as <see cref="DownAsync(Secret, CancellationToken)"/> does.</summary>
    public Task UpAsync(Secret secret, CancellationToken cancellationToken = default) =>
        Task.FromException(Keys.KeyboardRefusesSecret("screen", "up"));

    /// <summary>Refuses a <see cref="Secret"/> with <c>POLICY_DENIED</c>, as <see cref="DownAsync(Secret, CancellationToken)"/> does.</summary>
    public Task InsertTextAsync(Secret secret, CancellationToken cancellationToken = default) =>
        Task.FromException(Keys.KeyboardRefusesSecret("screen", "insertText"));

    private static string KeyLabel(string? key) => Keys.KeyLabel(key ?? "");

    /// <summary>The label's count of characters, by code point so a surrogate pair is one, as upstream's <c>[...text].length</c>.</summary>
    private static string CharsLabel(string? text) =>
        (text is null ? 0 : text.EnumerateRunes().Count()).ToString(CultureInfo.InvariantCulture) + " chars";

    // The step factory ends its own budget through `call.Signal` too, as `call.TimeoutSignal`; WebSession reads a cancelled token as a cancel,
    // so only the phase and the caller reach it, and the step's timeout fails the step as an action timeout.
    private static async Task<bool> RunAsync(
        EngineCall call,
        CancellationToken cancellationToken,
        Func<OperationContext, CancellationToken, Task> work
    )
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var signal = call.Signal.Register(() =>
        {
            if (!call.TimeoutSignal.IsCancellationRequested)
            {
                linked.Cancel();
            }
        });
        await work(EngineHandleBridge.Operation(call), linked.Token).ConfigureAwait(false);
        return true;
    }

    private static Func<string, CancellationToken, Task> Plain(
        EngineStepFactory step,
        string method,
        Func<string?, string> label,
        Func<string, OperationContext, CancellationToken, Task> send
    )
    {
        var run = step.Step<string, CancellationToken, bool>(
            new EngineStepOptions
            {
                Name = "screen.keyboard." + method,
                Label = args => label(args[0] as string),
                Timeout = _ => EngineStepBudget.Action,
            },
            (call, value, cancellationToken) =>
                RunAsync(call, cancellationToken, (operation, token) => send(value, operation, token))
        );
        return (value, cancellationToken) =>
        {
            ArgumentNullException.ThrowIfNull(value);
            return run(value, cancellationToken);
        };
    }

    private Func<string, ActionOptions?, CancellationToken, Task> Pressing(EngineStepFactory step)
    {
        var run = step.Step<string, (ActionOptions? Options, CancellationToken Token), bool>(
            new EngineStepOptions
            {
                Name = "screen.keyboard.press",
                Label = args => Keys.KeyLabel((string)args[0]!),
                Timeout = args =>
                    ((ActionOptions? Options, CancellationToken Token))args[1]! is { Options.Timeout: { } timeout }
                        ? EngineStepBudget.Of(timeout)
                        : EngineStepBudget.Action,
            },
            (call, key, bound) =>
                RunAsync(call, bound.Token, (operation, token) => _inputs.Press(key, operation, token))
        );
        return (key, options, cancellationToken) =>
        {
            ArgumentNullException.ThrowIfNull(key);
            CheckOptions("keyboard.press", options);
            return run(key, (options, cancellationToken));
        };
    }

    private Func<string, WebTypeOptions?, CancellationToken, Task> Typing(EngineStepFactory step)
    {
        var run = step.Step<string, (WebTypeOptions? Options, CancellationToken Token), bool>(
            new EngineStepOptions
            {
                Name = "screen.keyboard.type",
                Label = args => CharsLabel(args[0] as string),
                Timeout = args =>
                {
                    var options = ((WebTypeOptions? Options, CancellationToken Token))args[1]!;
                    // A delay per character can outlast the action timeout: paced typing gets the test's, as upstream's `paced` decides.
                    return options.Options?.Timeout is { } timeout ? EngineStepBudget.Of(timeout)
                        : options.Options?.Delay > TimeSpan.Zero ? EngineStepBudget.Test
                        : EngineStepBudget.Action;
                },
            },
            (call, text, bound) =>
                RunAsync(call, bound.Token, (operation, token) =>
                    _inputs.Type(text, bound.Options?.Delay ?? TimeSpan.Zero, operation, token)
                )
        );
        return (text, options, cancellationToken) =>
        {
            ArgumentNullException.ThrowIfNull(text);
            CheckOptions("keyboard.type", options);
            if (options?.Delay < TimeSpan.Zero)
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    "screen.keyboard.type({ delay }) takes a number of milliseconds"
                );
            }

            return run(text, (options, cancellationToken));
        };
    }
}

/// <summary>
/// What a <see cref="WebKeyboard"/> sends keys through: one tab of the session, with no observation behind it. The web session's side of
/// upstream's <c>tabKeyboard</c> (<c>web/page-members.ts</c>). Internal: the engine builds it.
/// </summary>
internal sealed record WebTabKeyboard(
    Func<string, OperationContext, CancellationToken, Task> Press,
    Func<string, OperationContext, CancellationToken, Task> Down,
    Func<string, OperationContext, CancellationToken, Task> Up,
    Func<string, OperationContext, CancellationToken, Task> InsertText,
    Func<string, TimeSpan, OperationContext, CancellationToken, Task> Type
);
