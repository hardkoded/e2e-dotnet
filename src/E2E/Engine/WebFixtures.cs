// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Text;

namespace E2E.Engine;

/// <summary><c>App</c> on a web target. A <see cref="WebEngine"/> target always declares <c>app.url</c>, so <see cref="BaseUrl"/> is always set. Upstream's <c>WebApp</c> (<c>web/fixtures.ts</c>).</summary>
public sealed class WebApp : App
{
    internal WebApp(
        ITargetSession session,
        string baseUrl,
        Func<CancellationToken> token,
        StepRecorder? steps,
        bool pinnedApp,
        string target,
        bool hasAppIdentity = false
    )
        : base(session, baseUrl, token, steps, pinnedApp, target, hasAppIdentity) { }

    /// <summary>The target's <c>app.url</c> with the run's port and no trailing slash: <c>$"{app.BaseUrl}/api/users"</c>.</summary>
    public new string BaseUrl => base.BaseUrl!;
}

/// <summary>
/// What a context on a <see cref="WebEngine"/> holds beside <c>Screen</c>: <see cref="App"/> with its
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

/// <summary>What <c>screen.Keyboard.TypeAsync</c> takes beside the text on a web screen. Upstream's <c>WebTypeOptions</c> (<c>web/fixtures.ts</c>).</summary>
public sealed class WebTypeOptions : ActionOptions
{
    /// <summary>Milliseconds between keys. Default: 0.</summary>
    public TimeSpan? Delay { get; init; }
}

/// <summary>
/// The keyboard of a web screen: core's keyboard whose <c>TypeAsync</c> takes <see cref="WebTypeOptions"/>, so a <see cref="WebTypeOptions.Delay"/>
/// types plain text key by key, that many milliseconds apart. On a web target <c>Screen.Keyboard</c> is a <c>WebKeyboard</c>: read it through
/// <c>((WebKeyboard)Screen.Keyboard)</c>. Upstream's <c>WebKeyboard</c> (<c>web/fixtures.ts</c>), whose <c>type</c> is <c>tabKeyboard</c> of
/// <c>web/page-members.ts</c>.
/// </summary>
public sealed class WebKeyboard : Keyboard
{
    private readonly Func<string, WebTypeOptions?, CancellationToken, Task> _type;

    private WebKeyboard(Keyboard core, Func<string, WebTypeOptions?, CancellationToken, Task> type)
        : base(core) => _type = type;

    /// <summary>
    /// Builds the web keyboard of one screen from <paramref name="core"/>: <paramref name="step"/> records <c>screen.keyboard.type</c> and
    /// resolves its budget, and <paramref name="typeText"/> types on a tab of the session, carrying the delay between keys.
    /// </summary>
    internal static WebKeyboard Create(
        Keyboard core,
        EngineStepFactory step,
        Func<string, TimeSpan, OperationContext, CancellationToken, Task> typeText
    )
    {
        ArgumentNullException.ThrowIfNull(core);
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(typeText);

        Task TypingAsync(string text, WebTypeOptions? options, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(text);
            CheckOptions("keyboard.type", options);
            var delay = options?.Delay ?? TimeSpan.Zero;
            if (delay < TimeSpan.Zero)
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    "screen.keyboard.type({ delay }) takes a number of milliseconds"
                );
            }

            // A delay per character can outlast the action timeout: paced typing gets the test's, as upstream's `paced` decides.
            var budget =
                options?.Timeout is { } timeout ? EngineStepBudget.Of(timeout)
                : delay > TimeSpan.Zero ? EngineStepBudget.Test
                : EngineStepBudget.Action;
            var run = step.Step<string, WebTypeOptions?, bool>(
                new EngineStepOptions
                {
                    Name = "screen.keyboard.type",
                    Label = args => RuneCount(args[0] as string) + " chars",
                    Timeout = _ => budget,
                },
                async (call, typed, typedOptions) =>
                {
                    // The step factory ends its own budget through `call.Signal` too, as `call.TimeoutSignal`; WebSession reads a cancelled token
                    // as a cancel, so only the phase and the caller reach it, and the step's timeout fails the step as an action timeout.
                    using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    using var signal = call.Signal.Register(() =>
                    {
                        if (!call.TimeoutSignal.IsCancellationRequested)
                        {
                            linked.Cancel();
                        }
                    });
                    await typeText(
                            typed,
                            typedOptions?.Delay ?? TimeSpan.Zero,
                            EngineHandleBridge.Operation(call),
                            linked.Token
                        )
                        .ConfigureAwait(false);
                    return true;
                }
            );
            return run(text, options);
        }

        return new WebKeyboard(core, TypingAsync);
    }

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

    /// <summary>The label's count of characters, by code point so a surrogate pair is one, as upstream's <c>[...text].length</c>.</summary>
    private static string RuneCount(string? text) =>
        (text is null ? 0 : text.EnumerateRunes().Count()).ToString(CultureInfo.InvariantCulture);
}
