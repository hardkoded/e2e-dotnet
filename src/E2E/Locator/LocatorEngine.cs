// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// What a frame the engine reports missing means to a resolve (upstream's <c>MissingFrame</c>).
/// </summary>
internal enum MissingFrame
{
    /// <summary>Treated like a node that is not there yet: the resolve keeps polling for it.</summary>
    Wait,

    /// <summary>Answers zero matches.</summary>
    Empty,
}

/// <summary>
/// What a <see cref="LocatorEngine"/> runs over (upstream's <c>LocatorEngineOptions</c>). Upstream hands the engine a <c>TargetSession</c>;
/// the port hands it the session's calls (.NET-only): the attempt reads the screen through its scope, and a test builds an engine from
/// bare functions.
/// </summary>
internal sealed class LocatorEngineOptions
{
    /// <summary>One observation of the screen.</summary>
    public required Func<CancellationToken, Task<Observation>> Observe { get; init; }

    /// <summary>One observation within a budget the engine bounds its reads by (upstream's <c>operation.timeoutMs</c>); null answers with <see cref="Observe"/>.</summary>
    public Func<TimeSpan, CancellationToken, Task<Observation>>? ObserveWithin { get; init; }

    /// <summary>The engine's own resolve (upstream's <c>session.locate</c>).</summary>
    public required Func<
        LocatorExpression,
        TimeSpan,
        CancellationToken,
        Task<IReadOnlyList<SemanticNode>>
    > Locate { get; init; }

    /// <summary>
    /// <see cref="Locate"/> as a diagnostic call (upstream's <c>session.locateNodes(expression, diagnosticCall(operation))</c>): a pending <c>error</c>
    /// event stays for the next step or the settle. Null answers with <see cref="Locate"/> (.NET-only: the port's engines take the call as a function,
    /// so the flag rides on a second one instead of a parameter every function takes).
    /// </summary>
    public Func<
        LocatorExpression,
        TimeSpan,
        CancellationToken,
        Task<IReadOnlyList<SemanticNode>>
    >? LocateDiagnostic { get; init; }

    /// <summary>
    /// How much of a node is inside the viewport (upstream's <c>session.viewportIntersection</c>); null when the engine cannot measure
    /// (upstream's <c>session.measuresViewport</c> false).
    /// </summary>
    public Func<
        SemanticNode,
        OperationContext,
        CancellationToken,
        Task<ViewportIntersection>
    >? ViewportIntersection { get; init; }

    /// <summary>One action on a node (upstream's <c>session.perform</c>), with the context that says who acts.</summary>
    public required Func<SemanticNode, LocatorAction, OperationContext, CancellationToken, Task> Perform { get; init; }

    /// <summary>
    /// <see cref="LocatorAction.ScrollTo"/> on the screen: upstream's <c>session.perform(root, scrollTo)</c>, which the port's engines take as one call, after
    /// <see cref="LocatorEngine"/> observed for the root inside the step's budget (upstream's <c>session.rootRef</c>) (as <see cref="IEngineSession.SwipeAsync(LocatorAction.Swipe, OperationContext, CancellationToken)"/>
    /// does for the viewport swipe). Null when the engine has no such action.
    /// </summary>
    public Func<ScrollEdge, OperationContext, CancellationToken, Task>? ScrollTo { get; init; }

    /// <summary>One pointer action at a viewport point (upstream's <c>session.performAt</c>); null when the engine has none.</summary>
    public Func<Point, PointerAction, OperationContext, CancellationToken, Task>? PerformAt { get; init; }

    /// <summary>
    /// Types text into whatever holds focus, appending unless the flag asks to replace (upstream's <c>session.keyboard.type</c>); null when the
    /// engine has no keyboard.
    /// </summary>
    public Func<string, bool, OperationContext, CancellationToken, Task>? TypeText { get; init; }

    /// <summary>Sends one key or chord to whatever holds focus (upstream's <c>session.keyboard.press</c>); null when the engine has no keyboard.</summary>
    public Func<string, OperationContext, CancellationToken, Task>? PressKey { get; init; }

    /// <summary>Hides the on-screen keyboard (upstream's <c>session.keyboard.dismiss</c>); null where the engine has none.</summary>
    public Func<OperationContext, CancellationToken, Task>? DismissKeyboard { get; init; }

    /// <summary>The viewport swipe (upstream's <c>session.swipe</c>); null when a screen is given its own at construction.</summary>
    public Func<LocatorAction.Swipe, OperationContext, CancellationToken, Task>? Swipe { get; init; }

    /// <summary>The session's tabs or windows (upstream's <c>session.windows</c>); null for an engine built over bare functions.</summary>
    public ISessionWindows? Windows { get; init; }

    /// <summary>The app's base URL, which a relative screen URL expectation resolves against (upstream's <c>ScreenContext.appBase</c>); null when the target declares none.</summary>
    public string? BaseUrl { get; init; }

    /// <summary>The attempt's target session (upstream's <c>TargetSession</c>, which the engine holds), for the screen's own logs and errors; null for an engine built over bare functions.</summary>
    public ITargetSession? Session { get; init; }

    /// <summary>
    /// These options with every call naming a screen (<see cref="OperationContext.Screen"/>): what <see cref="LocatorEngine.OnScreen(string)"/>
    /// builds an engine from. .NET-only: upstream's engine holds the <c>TargetSession</c>, and names the screen on each operation it builds; the port's
    /// engine is a bag of functions bound to a session, so each screen gets its own bound to the same session.
    /// </summary>
    public Func<string, LocatorEngineOptions>? ForScreen { get; init; }

    /// <summary>One engine screenshot of the screen, named by a label, as the path the engine kept it at (upstream's <c>session.artifacts.screenshot</c>); null when the engine keeps no screenshots.</summary>
    public Func<string?, OperationContext, CancellationToken, Task<string>>? ScreenshotArtifact { get; init; }

    /// <summary>The running phase's token (upstream's <c>budget.signal</c>), read per operation.</summary>
    public required Func<CancellationToken> Cancellation { get; init; }

    /// <summary>How long an action waits for its node.</summary>
    public required TimeSpan ActionTimeout { get; init; }

    /// <summary>How long an assertion waits.</summary>
    public required TimeSpan AssertionTimeout { get; init; }

    /// <summary>
    /// How long an app open, restart, or link open may take, once a program has set a default timeout; null in a run, where the test's timeout
    /// bounds them (upstream's <c>lifecycleTimeout</c>).
    /// </summary>
    public TimeSpan? LifecycleTimeout { get; init; }

    /// <summary>The clock every deadline reads.</summary>
    public TimeProvider Clock { get; init; } = TimeProvider.System;
}

/// <summary>Per-attempt locator execution engine: runner-owned query polling, strictness, and action retry (upstream's <c>LocatorEngine</c>, <c>locator/engine.ts</c>).</summary>
internal sealed class LocatorEngine
{
    private readonly LocatorEngineOptions _options;
    private readonly SharedState _shared;

    /// <summary>Whether an observation has named the root yet, so a screen-wide action need not observe for it (upstream's session keeps the root).</summary>
    private bool _rootKnown;

    /// <summary>A locator engine over <paramref name="options"/>, whose operations name no screen: the engine of one attempt (upstream's <c>LocatorEngine.create</c>).</summary>
    internal LocatorEngine(LocatorEngineOptions options)
        : this(options, new SharedState(options), null) { }

    private LocatorEngine(LocatorEngineOptions options, SharedState shared, string? screen)
    {
        _options = options;
        _shared = shared;
        Screen = screen;
    }

    /// <summary>
    /// What every engine made from one attempt's engine (<see cref="OnScreen(string)"/>) reads and sets together, so a new default timeout reaches them all
    /// (upstream's <c>SharedOptions</c>, with the rest of the attempt's mutable state).
    /// </summary>
    private sealed class SharedState(LocatorEngineOptions options)
    {
        public TimeSpan ActionTimeout { get; set; } = options.ActionTimeout;

        public TimeSpan AssertionTimeout { get; set; } = options.AssertionTimeout;

        public TimeSpan? LifecycleTimeout { get; set; } = options.LifecycleTimeout;

        public Deadline? BudgetDeadline { get; set; }

        public EngineCapabilities Capabilities { get; set; }

        public IReadOnlyCollection<string>? ActionKinds { get; set; }

        public IReadOnlyCollection<string>? PointerActionKinds { get; set; }

        public StepRecorder? Steps { get; set; }

        public Func<string, string> Redact { get; set; } = static text => text;
    }

    /// <summary>The screen every operation of this engine names; null for the active one (upstream's <c>screen</c>).</summary>
    internal string? Screen { get; }

    /// <summary>The viewport swipe of this engine's screen; null when the engine was given none.</summary>
    internal Func<LocatorAction.Swipe, OperationContext, CancellationToken, Task>? Swipe => _options.Swipe;

    /// <summary>The session's tabs or windows; null when the engine has no session to list them from (a screen built over bare functions).</summary>
    internal ISessionWindows? Windows => _options.Windows;

    /// <summary>The app's base URL, which a relative screen URL expectation resolves against (upstream's <c>ScreenContext.appBase</c>); null when the target declares none.</summary>
    internal string? BaseUrl => _options.BaseUrl;

    /// <summary>The failures the attempt's engine reported as <c>error</c> events, which a verifying core step fails with when one is reported under it; null outside a session.</summary>
    internal PendingErrors? Pending => _options.Session?.Pending;

    /// <summary>The attempt's target session (upstream's <c>TargetSession</c>), for a window screen's <c>Logs</c> and <c>Errors</c>; null for an engine built over bare functions.</summary>
    internal ITargetSession? Session => _options.Session;

    /// <summary>
    /// This engine over the same session, budget, and timeouts, with every operation naming <paramref name="screen"/> (<see cref="OperationContext.Screen"/>).
    /// Only for a session whose engine addresses screens. Upstream's <c>onScreen</c>.
    /// </summary>
    internal LocatorEngine OnScreen(string screen) =>
        new(_options.ForScreen is { } forScreen ? forScreen(screen) : _options, _shared, screen);

    /// <summary>How long an action waits for its node.</summary>
    internal TimeSpan ActionTimeout => _shared.ActionTimeout;

    /// <summary>How long an assertion waits (upstream's <c>assertionTimeout</c>).</summary>
    internal TimeSpan AssertionTimeout => _shared.AssertionTimeout;

    /// <summary>The default timeout of an app open, restart, or link open, when a program set one (upstream's <c>lifecycleTimeout</c>).</summary>
    internal TimeSpan? LifecycleTimeout => _shared.LifecycleTimeout;

    /// <summary>
    /// Replaces the default timeouts of the operations that start from now on, for an <c>@e2e-dev/core</c> session's <c>setDefaultTimeout</c>. A
    /// running operation keeps the deadline it started with (upstream's <c>setDefaultTimeouts</c>).
    /// </summary>
    internal void SetDefaultTimeouts(TimeSpan action, TimeSpan assertion, TimeSpan lifecycle)
    {
        _shared.ActionTimeout = action;
        _shared.AssertionTimeout = assertion;
        _shared.LifecycleTimeout = lifecycle;
    }

    internal TimeProvider Clock => _options.Clock;

    internal TimeSpan PollInterval { get; } = Time.PollInterval;

    /// <summary>
    /// The budget the whole diagnostic failure walk shares: best effort, never a wait (upstream's <c>STEP_COUNT_BUDGET_MS</c>). One deadline
    /// bounds every prefix resolve, so a multi-step chain cannot cost more than one short budget; the real bound is the budget plus one read.
    /// </summary>
    private static readonly TimeSpan StepCountBudget = TimeSpan.FromMilliseconds(500);

    /// <summary>Quotes a suggested name as <c>JSON.stringify</c> does: non-ASCII text stays as written.</summary>
    private static readonly JsonSerializerOptions QuoteOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>The end of the attempt's test timeout, which no read may outlast (upstream's <c>budget.deadline</c>); null outside a session or with no test timeout.</summary>
    internal Deadline? BudgetDeadline
    {
        get => _shared.BudgetDeadline;
        set => _shared.BudgetDeadline = value;
    }

    /// <summary>What the attempt's engine declares; none outside a session. Upstream's <c>session.tapModifiers</c> is <see cref="EngineCapabilities.TapModifiers"/>.</summary>
    internal EngineCapabilities Capabilities
    {
        get => _shared.Capabilities;
        set => _shared.Capabilities = value;
    }

    /// <summary>
    /// The locator action kinds the engine declared (upstream's <c>session.actions</c>). Null declares every kind, as an engine built over
    /// bare functions does; a session sets it from <see cref="IEngineSession.ActionKinds"/>.
    /// </summary>
    internal IReadOnlyCollection<string>? ActionKinds
    {
        get => _shared.ActionKinds;
        set => _shared.ActionKinds = value;
    }

    /// <summary>The pointer action kinds the engine declared (upstream's <c>session.pointerActions</c>). Null declares none.</summary>
    internal IReadOnlyCollection<string>? PointerActionKinds
    {
        get => _shared.PointerActionKinds;
        set => _shared.PointerActionKinds = value;
    }

    /// <summary>Records what an action did under the running step (upstream's <c>recordEvent</c>); null where no step records.</summary>
    internal StepRecorder? Steps
    {
        get => _shared.Steps;
        set => _shared.Steps = value;
    }

    /// <summary>Replaces secret values in text an event quotes from the screen, before it is clipped (upstream's <c>redact</c>); identity outside a session.</summary>
    internal Func<string, string> Redact
    {
        get => _shared.Redact;
        set => _shared.Redact = value;
    }

    /// <summary>Canonical visibility predicate over a semantic node snapshot (upstream's <c>isNodeVisible</c>).</summary>
    internal static bool IsNodeVisible(SemanticNode? node) =>
        node is not null
        && node.States?.Hidden is not true
        // .NET-only: upstream's hidden state includes a box with no size, the port keeps that state to the render rules and reads the box here.
        // An option has none while its select is closed, and a checkbox or radio a label draws has none (the reader lists one with no size as hidden unless it is drawn).
        && !(
            node.Rect is { } box
            && (box.Width <= 0 || box.Height <= 0)
            && node.Role is not ("option" or "checkbox" or "radio")
        );

    /// <summary>
    /// Reads one attribute of a node by name. Only the node's own entries count. The name is tried as written, then with its ASCII letters in lower case: a platform that reads attribute names in any case reports them in lower case, so <c>tabIndex</c> finds <c>tabindex</c>, while a name it reports in mixed case answers to that spelling only. Maps to <c>attributeOf</c>.
    /// </summary>
    internal static string? AttributeOf(SemanticNode node, string name)
    {
        var attributes = node.Attributes;
        if (attributes is null)
        {
            return null;
        }

        if (attributes.TryGetValue(name, out var exact))
        {
            return exact;
        }

        var key = LowerAscii(name);
        return attributes.TryGetValue(key, out var lower) ? lower : null;
    }

    private static string LowerAscii(string name)
    {
        var chars = name.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (chars[i] is >= 'A' and <= 'Z')
            {
                chars[i] = (char)(chars[i] + 32);
            }
        }

        return new string(chars);
    }

    /// <summary>Whether reading <paramref name="attribute"/> reads a field's value, which a secure field withholds (upstream's <c>readsFieldValue</c>).</summary>
    internal static bool ReadsFieldValue(string attribute) =>
        attribute.Equals("value", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Denies reading a value or text when any node is a secure field: the engine withholds them there, so what reads as
    /// missing is redacted, not empty or absent (upstream's <c>denySecureRead</c>).
    /// </summary>
    internal static void DenySecureRead(IReadOnlyList<SemanticNode> nodes, string label)
    {
        if (nodes.Any(node => node.States?.Secure is true))
        {
            throw new TestException("POLICY_DENIED", "reading values from a secure field is denied: " + label);
        }
    }

    /// <summary>
    /// The facts of a locator failure an error keeps beside the message (upstream's <c>locatorDetails</c>): the locator as written,
    /// what it asked for, and how long it waited, when it waited.
    /// </summary>
    internal static ErrorDetails LocatorDetails(LocatorExpression expression, TimeSpan? waited = null) =>
        expression.ExpressionHints() with
        {
            Locator = expression.Describe(),
            WaitedMs = waited is { } elapsed ? (long)elapsed.TotalMilliseconds : null,
        };

    /// <summary>
    /// Translates an engine error into the runner-owned public taxonomy (upstream's <c>translateLocatorError</c>), naming
    /// <paramref name="expression"/> in the message when one is given. A missing or ambiguous frame also carries the locator's details.
    /// </summary>
    /// <param name="cause">What the engine threw.</param>
    /// <param name="expression">The locator as written, when the caller knows it.</param>
    /// <param name="waited">True when the wait ran out on the engine's last retry, so a stale node's message says why.</param>
    internal static Exception TranslateLocatorError(
        Exception cause,
        LocatorExpression? expression = null,
        bool waited = false
    )
    {
        var translated = ErrorSerializer.TranslateEngineError(
            cause,
            expression is null ? "" : ": " + expression.Describe(),
            waited
        );
        return
            expression is not null
            && translated is TestException { Code: "LOCATOR_NOT_FOUND" or "LOCATOR_AMBIGUOUS" } frame
            && cause is EngineException { Code: EngineErrorCodes.FrameNotFound or EngineErrorCodes.FrameAmbiguous }
            ? new TestException(frame.Code, frame.Message, frame.InnerException!)
            {
                Details = LocatorDetails(expression),
            }
            : translated;
    }

    /// <summary>The method a test called, as upstream names the action: tap, doubleTap, fill, selectOption.</summary>
    internal static string ApiName(LocatorAction action) =>
        action switch
        {
            LocatorAction.Tap => "tap",
            LocatorAction.DoubleTap => "doubleTap",
            LocatorAction.MultiTap => "multiTap",
            LocatorAction.Fill => "fill",
            LocatorAction.Press => "press",
            LocatorAction.Select => "selectOption",
            LocatorAction.SetInputFiles or LocatorAction.SetInputFilePayloads => "setInputFiles",
            LocatorAction.Check => "check",
            LocatorAction.Uncheck => "uncheck",
            LocatorAction.Clear => "clear",
            LocatorAction.Focus => "focus",
            LocatorAction.Blur => "blur",
            LocatorAction.ScrollIntoView => "scrollIntoView",
            LocatorAction.Swipe => "swipe",
            LocatorAction.ScrollTo => "scrollTo",
            LocatorAction.SecondaryTap => "secondaryTap",
            LocatorAction.LongPress => "longPress",
            LocatorAction.Hover => "hover",
            LocatorAction.DragTo => "dragTo",
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, "unknown locator action"),
        };

    /// <summary>
    /// The failure of an action whose deadline passed before it was sent. A read may finish past its deadline so its result is classed
    /// right; an action never starts past it (upstream's <c>lateAction</c>).
    /// </summary>
    internal static TestException LateAction(string kind, string target) =>
        new("ACTION_FAILED", "operation timed out before the " + kind + " was sent: " + target);

    /// <summary>The failure of an action that was not sent: its phase was cancelled, or its deadline passed first (upstream's <c>lateAction</c> method).</summary>
    private static TestException LateAction(string kind, string target, CancellationToken signal) =>
        signal.IsCancellationRequested
            ? new TestException(ErrorSerializer.Cancelled, "operation cancelled")
            : LateAction(kind, target);

    /// <summary>The token an operation runs under: the caller's, ending with the running phase's too (upstream's <c>signal</c>).</summary>
    internal CancellationToken Token(CancellationToken cancellationToken) =>
        Time.Link(cancellationToken, _options.Cancellation());

    /// <summary>The reads of one wait on <paramref name="deadline"/>: the last may run past it, up to the test timeout (upstream's <c>reads</c>).</summary>
    internal ReadWindow Reads(Deadline deadline) =>
        new(deadline, Clock, BudgetDeadline ?? new Deadline(DateTimeOffset.MaxValue));

    /// <summary>
    /// The timeout of one action-family operation: <paramref name="timeout"/> when given, the action timeout otherwise. Upstream's
    /// <c>deadline(timeoutMs)</c> builds the deadline itself; <see cref="Deadline"/> is also this type's name here (.NET-only name). A
    /// negative <paramref name="timeout"/> is <c>INVALID_ARGUMENT</c>. Zero sets no deadline of its own: the budget is what is left of the
    /// running phase's deadline.
    /// </summary>
    internal TimeSpan TimeoutOf(TimeSpan? timeout) =>
        Time.StepBudget(timeout, "the step", ActionTimeout, BudgetDeadline, Clock);

    /// <summary>
    /// Deadline for one action-family operation (upstream's <c>deadline</c>; .NET-only name, as <c>Deadline</c> is the type). Zero sets no
    /// deadline of its own, so the running phase's alone bounds it.
    /// </summary>
    internal Deadline DeadlineFor(TimeSpan? timeout = null) =>
        Time.StepDeadline(timeout, "the step", ActionTimeout, BudgetDeadline, Clock);

    /// <summary>Deadline for one assertion on a matcher's own <paramref name="timeout"/>, the assertion timeout by default; <paramref name="api"/> names the call in a refusal.</summary>
    internal Deadline AssertionDeadlineFor(TimeSpan? timeout, string api) =>
        Time.StepDeadline(timeout, api, AssertionTimeout, BudgetDeadline, Clock);

    /// <summary>One observation of the screen, an unopened app reported as <c>APP_NOT_OPEN</c>.</summary>
    internal async Task<Observation> ObserveAsync(CancellationToken cancellationToken)
    {
        var observation = await AppNotOpen
            .GuardAsync(() =>
                _options.Observe(cancellationToken == default ? _options.Cancellation() : cancellationToken)
            )
            .ConfigureAwait(false);
        _rootKnown = true;
        return observation;
    }

    /// <summary><see cref="ObserveAsync(CancellationToken)"/> within <paramref name="timeout"/>, the budget the engine bounds its reads by (upstream's <c>operation.timeoutMs</c>).</summary>
    internal async Task<Observation> ObserveAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        var token = cancellationToken == default ? _options.Cancellation() : cancellationToken;
        var observation = await AppNotOpen
            .GuardAsync(() => _options.ObserveWithin is { } within ? within(timeout, token) : _options.Observe(token))
            .ConfigureAwait(false);
        _rootKnown = true;
        return observation;
    }

    /// <summary>One immediate engine resolve: the nodes the query matches now, within <paramref name="timeout"/> of the engine's own work. Upstream's <c>session.locate</c>.</summary>
    private async Task<IReadOnlyList<SemanticNode>> SessionLocateAsync(
        LocatorExpression expression,
        TimeSpan timeout,
        CancellationToken cancellationToken,
        bool diagnostic = false
    )
    {
        var locate = diagnostic ? _options.LocateDiagnostic ?? _options.Locate : _options.Locate;
        return await AppNotOpen
            .GuardAsync(() =>
                locate(expression, timeout, cancellationToken == default ? _options.Cancellation() : cancellationToken)
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// The context of an engine call bounded by <paramref name="deadline"/>, marked with the test origin: the engine may act without settling.
    /// Upstream's <c>operationWithin</c>: the time left, never under 1 ms. Rounded up to whole milliseconds, which is what a timer waits: a fractional
    /// budget is cut down by the timer, so the engine's own timer could end the call more than a millisecond before the deadline, and the step would fail
    /// on its own timeout instead of being cut by the phase's (<c>TimeOutIfDue</c> only forgives a millisecond).
    /// </summary>
    internal OperationContext OperationWithin(Deadline deadline) =>
        OperationContext.Test with
        {
            Screen = Screen,
            Timeout = Time.Between(
                TimeSpan.FromMilliseconds(Math.Ceiling(deadline.Remaining(Clock.GetUtcNow()).TotalMilliseconds)),
                TimeSpan.FromMilliseconds(1),
                Time.Unbounded
            ),
        };

    /// <summary>
    /// What an error that found nothing on this engine's screen adds (<see cref="PinnedScreenHint"/>), read on the diagnostic budget; empty when nothing.
    /// Upstream's <c>missHint</c>.
    /// </summary>
    internal async Task<string> MissHintAsync(CancellationToken cancellationToken = default)
    {
        var token = Token(cancellationToken);
        var hint = await PinnedScreenHint
            .OfAsync(
                Windows,
                Screen,
                () =>
                {
                    var diagnostic = new Deadline(StepCountBudget, Clock);
                    return OperationWithin(
                        BudgetDeadline is { } budget ? Deadline.Min(diagnostic, budget) : diagnostic
                    );
                },
                token
            )
            .ConfigureAwait(false);
        // A phase that ended under the listing cut the wait: it ends cancelled, not on the miss.
        token.ThrowIfCancellationRequested();
        return hint;
    }

    /// <summary>Types <paramref name="text"/> into whatever holds focus on this engine's screen, for <c>screen.keyboard.type</c> (upstream's <c>typeText</c>).</summary>
    internal async Task TypeTextAsync(string text, TimeSpan? timeout, CancellationToken cancellationToken)
    {
        var typeText = RequireKeyboard("keyboard.type", _options.TypeText);
        var token = Token(cancellationToken);
        await AppNotOpen
            .GuardAsync(() => typeText(text, false, OperationWithin(DeadlineFor(timeout)), token))
            .ConfigureAwait(false);
    }

    /// <summary>Sends one key to whatever holds focus on this engine's screen, for <c>screen.keyboard.press</c> (upstream's <c>pressKey</c>).</summary>
    internal async Task PressKeyAsync(string key, TimeSpan? timeout, CancellationToken cancellationToken)
    {
        var pressKey = RequireKeyboard("keyboard.press", _options.PressKey);
        EngineSessionFactory.RequireKey(key);
        var token = Token(cancellationToken);
        await AppNotOpen
            .GuardAsync(() => pressKey(key, OperationWithin(DeadlineFor(timeout)), token))
            .ConfigureAwait(false);
    }

    /// <summary>Hides the on-screen keyboard, for <c>screen.keyboard.dismiss</c> on an engine that has one (upstream's <c>dismissKeyboard</c>).</summary>
    internal async Task DismissKeyboardAsync(TimeSpan? timeout, CancellationToken cancellationToken)
    {
        var dismiss = _options.DismissKeyboard
            ?? throw new EngineException(
                EngineErrorCodes.UnsupportedCapability,
                "keyboard.dismiss is not available on this target: its engine has no on-screen keyboard"
            );
        var token = Token(cancellationToken);
        await AppNotOpen.GuardAsync(() => dismiss(OperationWithin(DeadlineFor(timeout)), token)).ConfigureAwait(false);
    }

    /// <summary>Whether the engine can hide an on-screen keyboard, for the screen's <c>keyboard.dismiss</c> (upstream's <c>session.verbs.has('dismissKeyboard')</c>).</summary>
    internal bool CanDismissKeyboard => _options.DismissKeyboard is not null;

    private T RequireKeyboard<T>(string api, T? hook)
        where T : class =>
        hook is not null && (Capabilities & EngineCapabilities.Keyboard) != 0
            ? hook
            : throw new EngineException(
                EngineErrorCodes.UnsupportedCapability,
                api + " is not available on this target: its engine declares no keyboard"
            );

    /// <summary>One engine screenshot of the screen (upstream's <c>session.artifacts.screenshot</c>); <c>UNSUPPORTED_CAPABILITY</c> when the engine keeps none.</summary>
    internal Task<string> ScreenshotArtifactAsync(string? label, OperationContext operation, CancellationToken token) =>
        _options.ScreenshotArtifact is { } screenshot
            ? screenshot(label, operation, token)
            : throw new EngineException("UNSUPPORTED_CAPABILITY", "screenshots is not supported by this engine.");

    /// <summary>Carries out one action on a node within <paramref name="deadline"/> (upstream's <c>session.perform(ref, action, this.operationWithin(deadline))</c>).</summary>
    internal async Task SessionPerformAsync(
        SemanticNode node,
        LocatorAction action,
        Deadline deadline,
        CancellationToken cancellationToken
    )
    {
        // The session adapter's own guard (upstream's `session.ts`): an action built per attempt, such as a drag, is checked when it is sent.
        CheckAction(action);
        await AppNotOpen
            .GuardAsync(() =>
                _options.Perform(
                    node,
                    action,
                    OperationWithin(deadline),
                    cancellationToken == default ? _options.Cancellation() : cancellationToken
                )
            )
            .ConfigureAwait(false);
    }

    /// <summary>Carries out one pointer action at a viewport point, with no node behind it. Upstream's <c>session.performAt</c>.</summary>
    internal async Task SessionPerformAtAsync(
        Point point,
        PointerAction action,
        Deadline deadline,
        CancellationToken cancellationToken
    )
    {
        CheckPointerAction(action);
        var perform = _options.PerformAt
            ?? throw new EngineException(
                EngineErrorCodes.UnsupportedCapability,
                "the pointer actions are not supported by this engine."
            );
        await AppNotOpen
            .GuardAsync(() =>
                perform(
                    point,
                    action,
                    OperationWithin(deadline),
                    cancellationToken == default ? _options.Cancellation() : cancellationToken
                )
            )
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Refuses an action the engine did not declare, before the node is resolved: <c>UNSUPPORTED_CAPABILITY</c>. Upstream's
    /// <c>checkAction</c>; its modifiers check is the tap family's own (<c>ActionDispatcher.RequireClickModifiers</c>).
    /// </summary>
    internal void CheckAction(LocatorAction action)
    {
        var kind = EngineActionKinds.Of(action);
        if (ActionKinds is { } declared && !declared.Contains(kind))
        {
            if (action is LocatorAction.SetInputFilePayloads)
            {
                throw new ConfigurationException(
                    EngineErrorCodes.UnsupportedCapability,
                    "in-memory files for setInputFiles are not available on this target; update its engine"
                        + (declared.Contains("setInputFiles") ? " or pass a file path" : string.Empty)
                );
            }

            throw new ConfigurationException(
                EngineErrorCodes.UnsupportedCapability,
                $"the \"{kind}\" action is not available on this target: its engine declares {(declared.Count == 0 ? "no actions" : string.Join(", ", declared))}"
            );
        }

        if (action is LocatorAction.Press press)
        {
            Keys.RequireKey(press.Key);
        }
    }

    /// <summary>Reports whether the target engine declares this locator action kind (upstream's <c>supports</c>). An engine that declares none is taken to do them all.</summary>
    internal bool Supports(string kind) => ActionKinds is not { } declared || declared.Contains(kind);

    /// <summary>Refuses a pointer action the engine did not declare: <c>UNSUPPORTED_CAPABILITY</c>. Upstream's <c>checkPointerAction</c>.</summary>
    internal void CheckPointerAction(PointerAction action)
    {
        var kind = EngineActionKinds.Of(action);
        var declared = PointerActionKinds ?? [];
        if (!declared.Contains(kind))
        {
            throw new EngineException(
                EngineErrorCodes.UnsupportedCapability,
                $"the \"{kind}\" action at a point is not available on this target: its engine declares {(declared.Count == 0 ? "no pointer actions" : string.Join(", ", declared))}"
            );
        }
    }

    /// <summary>
    /// One immediate resolve, retrying a retryable engine error within the deadline (upstream's <c>resolveOnce</c>). The engine answers it,
    /// and a role query of its skips a hidden node unless <paramref name="includeHidden"/> asks for it. <paramref name="reads"/> bounds the retries and the budget of each read, and defaults
    /// to a window of the action timeout. With <see cref="MissingFrame.Empty"/> a retryable <c>FRAME_NOT_FOUND</c> is zero matches instead:
    /// nothing under a frame that is not in the document matches, and a read that promised not to wait must not wait for it.
    /// </summary>
    internal async Task<IReadOnlyList<SemanticNode>> ResolveOnceAsync(
        LocatorExpression expression,
        CancellationToken token,
        bool includeHidden = false,
        ReadWindow? reads = null,
        MissingFrame missingFrame = MissingFrame.Wait,
        bool diagnostic = false
    )
    {
        reads ??= Reads(new Deadline(ActionTimeout, Clock));
        var query = includeHidden ? expression with { IncludeHidden = true } : expression;
        EngineException? retried = null;
        var pollStarted = Clock.GetTimestamp();
        while (true)
        {
            try
            {
                var nodes = await reads
                    .ReadAsync(budget => SessionLocateAsync(query, budget, token, diagnostic))
                    .ConfigureAwait(false);

                // An engine answers `visible` inside scopes, filters, and indices, where only it can. A direct query is held to the same
                // predicate here, so it never resolves to a node its own state calls hidden.
                return expression.Visible && expression.Kind is not ("filter" or "index" or "selector")
                    ? nodes.Where(node => IsNodeVisible(node)).ToList()
                    : nodes;
            }
            catch (EngineException ex) when (retried is not null && !token.IsCancellationRequested && reads.CutOff(ex))
            {
                // A retry the deadline cut off saw nothing new: the wait ends on the failure it was retrying.
                throw TranslateLocatorError(retried, expression, waited: true);
            }
            catch (EngineException ex)
                when (missingFrame == MissingFrame.Empty
                    && ex is { Code: EngineErrorCodes.FrameNotFound, Retryable: true }
                )
            {
                return [];
            }
            catch (EngineException ex)
                when (ex.Retryable && !reads.Deadline.Expired(Clock.GetUtcNow()) && !token.IsCancellationRequested)
            {
                retried = ex;
                var now = Clock.GetUtcNow();
                var pause = Time.PollDelay(Clock.GetElapsedTime(pollStarted));
                var left = reads.Deadline.Remaining(now);
                var capped = left < pause ? left : pause;
                // Rounded up to whole milliseconds, which is what Task.Delay waits, so the capped pause never wakes before the deadline.
                await Task.Delay(TimeSpan.FromMilliseconds(Math.Ceiling(capped.TotalMilliseconds)), Clock, token)
                    .ConfigureAwait(false);
            }
            catch (EngineException ex) when (!token.IsCancellationRequested)
            {
                // A retryable error whose deadline expired was cut off while waiting for its retry, so it says why.
                var waited = ex.Retryable && reads.Deadline.Expired(Clock.GetUtcNow());
                var translated = TranslateLocatorError(ex, expression, waited);
                if (ReferenceEquals(translated, ex))
                {
                    throw;
                }

                throw translated;
            }
        }
    }

    /// <summary>
    /// Reads every current match in order. Retries stale resolutions and treats a missing frame as empty: nothing under it is in the
    /// document. A locate answers the nodes themselves under the refs it minted, so nothing is read back (upstream's <c>readAllNow</c>).
    /// </summary>
    internal Task<IReadOnlyList<SemanticNode>> ReadAllNowAsync(
        LocatorExpression expression,
        CancellationToken token,
        ReadWindow? reads = null,
        bool diagnostic = false
    ) => ResolveOnceAsync(expression, token, reads: reads, missingFrame: MissingFrame.Empty, diagnostic: diagnostic);

    /// <summary>One sample of <see cref="ReadViewportAsync"/>: the one match, how many there were, and what was measured of it.</summary>
    internal sealed record ViewportRead(SemanticNode? Node, int Count, bool Stale, ViewportIntersection? Intersection);

    /// <summary>The context of an engine read on <paramref name="budget"/>, marked with the test origin (upstream's <c>readOperation</c>).</summary>
    internal OperationContext ReadOperation(TimeSpan budget) =>
        OperationContext.Test with
        {
            Screen = Screen,
            Timeout = Time.Between(budget, TimeSpan.FromMilliseconds(1), Time.Unbounded),
        };

    /// <summary>
    /// Reads the one current match and measures how much of it is inside the viewport, for <c>ToBeInViewportAsync</c>: one resolve and one
    /// measure of the node it answered, all inside <paramref name="reads"/>, never a second observation. Zero matches or a missing frame read
    /// as no node. A node the engine reports stale, and retryable, at the measure is <see cref="ViewportRead.Stale"/>, so the poll samples again instead of
    /// reading the node as gone. An engine that cannot measure is refused before the resolve, so a missing match never hides it. Upstream's
    /// <c>readViewport</c>.
    /// </summary>
    internal async Task<ViewportRead> ReadViewportAsync(
        LocatorExpression expression,
        CancellationToken token,
        ReadWindow reads
    )
    {
        if (_options.ViewportIntersection is not { } measure)
        {
            throw new ConfigurationException(
                EngineErrorCodes.UnsupportedCapability,
                "toBeInViewport is not available on this target: its engine does not implement viewportIntersection"
            );
        }

        var (node, count) = await TryReadAsync(expression, token, reads, MissingFrame.Empty).ConfigureAwait(false);
        if (node is null)
        {
            return new ViewportRead(null, count, false, null);
        }

        try
        {
            var intersection = await reads
                .ReadAsync(budget =>
                    AppNotOpen.GuardAsync(() =>
                        measure(node, ReadOperation(budget), token == default ? _options.Cancellation() : token)
                    )
                )
                .ConfigureAwait(false);
            return new ViewportRead(node, 1, false, intersection);
        }
        catch (EngineException ex) when (ex is { Code: EngineErrorCodes.NodeStale, Retryable: true })
        {
            return new ViewportRead(node, 1, true, null);
        }
        catch (EngineException ex) when (!token.IsCancellationRequested)
        {
            var translated = TranslateLocatorError(ex, expression);
            if (ReferenceEquals(translated, ex))
            {
                throw;
            }

            throw translated;
        }
    }

    /// <summary>
    /// Reads the one current match at once, for <c>isVisible</c> and <c>isHidden</c>: null for zero matches or a missing frame; two matches
    /// are <c>LOCATOR_AMBIGUOUS</c>.
    /// </summary>
    internal async Task<SemanticNode?> ReadNowAsync(LocatorExpression expression, CancellationToken token)
    {
        var (node, _) = await TryReadAsync(expression, token, null, MissingFrame.Empty).ConfigureAwait(false);
        return node;
    }

    /// <summary>
    /// Reads one node for polling surfaces; no node while zero matches. A poll that waits for absence passes <see cref="MissingFrame.Empty"/>:
    /// nothing under a frame that is not in the document is attached, so the sample is zero matches rather than a wait for the frame.
    /// Upstream's <c>tryRead</c> (and its private <c>readOne</c>).
    /// </summary>
    internal async Task<(SemanticNode? Node, int Count)> TryReadAsync(
        LocatorExpression expression,
        CancellationToken token,
        ReadWindow? reads = null,
        MissingFrame missingFrame = MissingFrame.Wait
    )
    {
        var node = await ResolveSingleAsync(expression, token, reads, missingFrame).ConfigureAwait(false);
        return (node, node is null ? 0 : 1);
    }

    /// <summary>
    /// Resolves the one current match; null while zero matches. More than one match is <c>LOCATOR_AMBIGUOUS</c>. A poll that waits for
    /// absence passes <see cref="MissingFrame.Empty"/>.
    /// </summary>
    internal async Task<SemanticNode?> ResolveSingleAsync(
        LocatorExpression expression,
        CancellationToken token,
        ReadWindow? reads = null,
        MissingFrame missingFrame = MissingFrame.Wait
    )
    {
        var matches = await ResolveOnceAsync(expression, token, reads: reads, missingFrame: missingFrame)
            .ConfigureAwait(false);
        return matches.Count > 1 ? throw await AmbiguousAsync(expression, matches.Count, token).ConfigureAwait(false)
            : matches.Count == 1 ? matches[0]
            : null;
    }

    /// <summary>
    /// Waits up to the action timeout for the one match of a read. Zero matches poll until the action timeout, as an action's resolve
    /// does, so a read of a node the app is still rendering answers once it is there. More than one match fails at once. Upstream's <c>read</c>.
    /// </summary>
    internal async Task<SemanticNode> ReadAsync(LocatorExpression expression, CancellationToken token)
    {
        var started = Clock.GetUtcNow();
        var deadline = started + ActionTimeout;
        var reads = Reads(new Deadline(deadline));
        var stamp = Stopwatch.GetTimestamp();
        var sampled = false;
        var pollStarted = Clock.GetTimestamp();
        while (true)
        {
            var node = await ResolveCountedAsync(expression, token, reads, sampled, () =>
                    Stopwatch.GetElapsedTime(stamp)
                )
                .ConfigureAwait(false);
            sampled = true;
            if (node is not null)
            {
                return node;
            }

            if (Clock.GetUtcNow() >= deadline)
            {
                throw await NotFoundAsync(expression, Clock.GetUtcNow() - started, token).ConfigureAwait(false);
            }

            var now = Clock.GetUtcNow();
            var pause = Time.PollDelay(Clock.GetElapsedTime(pollStarted));
            var left = reads.Deadline.Remaining(now);
            var capped = left < pause ? left : pause;
            // Rounded up to whole milliseconds, which is what Task.Delay waits, so the capped pause never wakes before the deadline.
            await Task.Delay(TimeSpan.FromMilliseconds(Math.Ceiling(capped.TotalMilliseconds)), Clock, token)
                .ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Waits until <paramref name="deadline"/> for the one match. Zero matches poll until the deadline; more than one match fails at once.
    /// Upstream's <c>resolveExactlyOne</c>, which a drag uses for the node it drops on.
    /// </summary>
    internal async Task<SemanticNode> ResolveExactlyOneAsync(
        LocatorExpression expression,
        Deadline deadline,
        CancellationToken token
    )
    {
        var started = Clock.GetTimestamp();
        var reads = Reads(deadline);
        var sampled = false;
        var pollStarted = Clock.GetTimestamp();
        while (true)
        {
            var node = await ResolveCountedAsync(expression, token, reads, sampled, () => Clock.GetElapsedTime(started))
                .ConfigureAwait(false);
            sampled = true;
            if (node is not null)
            {
                return node;
            }

            if (deadline.Expired(Clock.GetUtcNow()))
            {
                throw await NotFoundAsync(expression, Clock.GetElapsedTime(started), token).ConfigureAwait(false);
            }

            var now = Clock.GetUtcNow();
            var pause = Time.PollDelay(Clock.GetElapsedTime(pollStarted));
            var left = reads.Deadline.Remaining(now);
            var capped = left < pause ? left : pause;
            // Rounded up to whole milliseconds, which is what Task.Delay waits, so the capped pause never wakes before the deadline.
            await Task.Delay(TimeSpan.FromMilliseconds(Math.Ceiling(capped.TotalMilliseconds)), Clock, token)
                .ConfigureAwait(false);
        }
    }

    /// <summary>
    /// <see cref="ResolveSingleAsync"/> for a wait: a resolve the deadline cut off, after one that matched nothing, is the wait running out
    /// (upstream's <c>resolveCounted</c>), reported as not found rather than as the timeout of the read.
    /// </summary>
    private async Task<SemanticNode?> ResolveCountedAsync(
        LocatorExpression expression,
        CancellationToken token,
        ReadWindow reads,
        bool sampled,
        Func<TimeSpan> elapsed
    )
    {
        try
        {
            return await ResolveSingleAsync(expression, token, reads).ConfigureAwait(false);
        }
        catch (Exception ex) when (sampled && !token.IsCancellationRequested && reads.CutOff(ex))
        {
            throw await NotFoundAsync(expression, elapsed(), token, ex).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Performs exactly one action against exactly one enabled match. Stale nodes are re-resolved while the deadline remains; a possibly
    /// committed action is never repeated. An action that itself names other nodes (dragTo) is built per attempt, so its nodes are
    /// re-resolved together with the source. A hidden or disabled match is acted on too: the engine refuses it, as upstream's resolve does not look at the state.
    /// </summary>
    internal async Task PerformAsync(
        LocatorExpression expression,
        Func<Deadline, CancellationToken, Task<LocatorAction>> build,
        TimeSpan? timeout,
        CancellationToken token
    )
    {
        var started = Clock.GetUtcNow();
        var window = DeadlineFor(timeout);
        var deadline = window.EndsAt;
        var startedAt = DateTimeOffset.UtcNow;
        var stamp = Stopwatch.GetTimestamp();
        // Each resolve counts its own rounds and wait, as upstream's resolveCounted does: a stale retry starts them over.
        var resolveStamp = stamp;
        var rounds = 0;
        var stale = 0;
        var reads = Reads(window);
        var pollStarted = Clock.GetTimestamp();
        while (true)
        {
            var node = await ResolveCountedAsync(expression, token, reads, sampled: rounds > 0, () =>
                    Stopwatch.GetElapsedTime(resolveStamp)
                )
                .ConfigureAwait(false);
            rounds++;
            if (node is not null)
            {
                var waitedMs = rounds > 1 ? (long)Stopwatch.GetElapsedTime(resolveStamp).TotalMilliseconds : 0;
                var action = await build(window, token).ConfigureAwait(false);
                if (window.Expired(Clock.GetUtcNow()))
                {
                    var late = LateAction(KindOf(action), expression.Describe(), token);
                    var status = token.IsCancellationRequested ? StepEventStatus.Cancelled : StepEventStatus.Failed;
                    RecordAction(node, action, startedAt, stamp, waitedMs, stale, status, late.Code);
                    throw late;
                }

                try
                {
                    await SessionPerformAsync(node, action, window, token).ConfigureAwait(false);
                }
                catch (EngineException ex)
                    when (ex is { Code: EngineErrorCodes.NodeStale, Retryable: true }
                        && !token.IsCancellationRequested
                        && !window.Expired(Clock.GetUtcNow())
                    )
                {
                    // The node went stale under the action: look again, within the deadline.
                    stale++;
                    rounds = 0;
                    resolveStamp = Stopwatch.GetTimestamp();
                    pollStarted = Clock.GetTimestamp();
                    continue;
                }
                catch (Exception ex)
                {
                    var failure = token.IsCancellationRequested ? ex : TranslateLocatorError(ex, expression);
                    RecordAction(
                        node,
                        action,
                        startedAt,
                        stamp,
                        waitedMs,
                        stale,
                        token.IsCancellationRequested ? StepEventStatus.Cancelled : StepEventStatus.Failed,
                        ErrorSerializer.Classify(failure).Code
                    );
                    if (ReferenceEquals(failure, ex))
                    {
                        throw;
                    }

                    throw failure;
                }

                RecordAction(node, action, startedAt, stamp, waitedMs, stale, StepEventStatus.Passed, null);
                return;
            }

            if (Clock.GetUtcNow() >= deadline)
            {
                throw await NotFoundAsync(expression, Clock.GetUtcNow() - started, token).ConfigureAwait(false);
            }

            var now = Clock.GetUtcNow();
            var pause = Time.PollDelay(Clock.GetElapsedTime(pollStarted));
            var left = reads.Deadline.Remaining(now);
            var capped = left < pause ? left : pause;
            // Rounded up to whole milliseconds, which is what Task.Delay waits, so the capped pause never wakes before the deadline.
            await Task.Delay(TimeSpan.FromMilliseconds(Math.Ceiling(capped.TotalMilliseconds)), Clock, token)
                .ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Types <paramref name="chunks"/> into the one match, composed from the engine's focus action and its keyboard (upstream's
    /// <c>pressSequentially</c>), so no engine contract carries a typing action. The whole of it shares one deadline of the action
    /// timeout: a pause is cut at the deadline and a keystroke is never sent past it, so a slow engine cannot stretch the action beyond its
    /// budget. The focus retries a stale node like any action; the typing never does, because a keystroke may already have landed. An
    /// engine that declares no <c>focus</c> action or no keyboard is refused with <c>UNSUPPORTED_CAPABILITY</c> before any node resolves.
    /// </summary>
    internal async Task PressSequentiallyAsync(
        LocatorExpression expression,
        IReadOnlyList<string> chunks,
        TimeSpan delay,
        TimeSpan? timeout,
        CancellationToken token
    )
    {
        CheckAction(new LocatorAction.Focus());
        if (_options.TypeText is not { } typeText || (Capabilities & EngineCapabilities.Keyboard) == 0)
        {
            throw new EngineException(
                EngineErrorCodes.UnsupportedCapability,
                "pressSequentially is not available on this target: its engine declares no keyboard"
            );
        }

        var deadline = DeadlineFor(timeout);
        await PerformUntilAsync(expression, new LocatorAction.Focus(), deadline, token).ConfigureAwait(false);
        TestException TimedOut(int typed) =>
            new(
                "ACTION_FAILED",
                $"operation timed out after typing {typed.ToString(CultureInfo.InvariantCulture)} of {chunks.Count.ToString(CultureInfo.InvariantCulture)} characters: {expression.Describe()}"
            );

        for (var index = 0; index < chunks.Count; index++)
        {
            if (index > 0)
            {
                // A pause the deadline cuts short ends the typing by itself. Reading the clock after the sleep would not: a timer may fire
                // a hair early, and one more character would go out past the budget.
                var remaining = deadline.Remaining(Clock.GetUtcNow());
                var cut = remaining < delay;
                await Task.Delay(cut ? remaining : delay, Clock, token).ConfigureAwait(false);
                if (cut)
                {
                    throw TimedOut(index);
                }
            }

            if (deadline.Expired(Clock.GetUtcNow()))
            {
                throw TimedOut(index);
            }

            try
            {
                await AppNotOpen
                    .GuardAsync(() => typeText(chunks[index], false, OperationWithin(deadline), token))
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                var translated = TranslateLocatorError(ex, expression);
                if (ReferenceEquals(translated, ex))
                {
                    throw;
                }

                throw translated;
            }
        }
    }

    /// <summary>
    /// Performs one action on the one enabled match, waiting for it until <paramref name="deadline"/> a caller shares across steps (upstream's
    /// <c>performUntil</c>). A hidden or disabled match is acted on too: the engine refuses it, as upstream's resolve does not look at the state.
    /// </summary>
    internal async Task PerformUntilAsync(
        LocatorExpression expression,
        LocatorAction action,
        Deadline deadline,
        CancellationToken token,
        Func<Exception, Exception?>? performFailure = null
    )
    {
        var started = Clock.GetTimestamp();
        var reads = Reads(deadline);
        var sampled = false;
        var pollStarted = Clock.GetTimestamp();
        while (true)
        {
            var node = await ResolveCountedAsync(expression, token, reads, sampled, () => Clock.GetElapsedTime(started))
                .ConfigureAwait(false);
            sampled = true;
            if (node is not null)
            {
                if (deadline.Expired(Clock.GetUtcNow()))
                {
                    throw LateAction(KindOf(action), expression.Describe());
                }

                try
                {
                    await SessionPerformAsync(node, action, deadline, token).ConfigureAwait(false);
                }
                catch (EngineException ex)
                    when (ex is { Code: EngineErrorCodes.NodeStale, Retryable: true }
                        && !token.IsCancellationRequested
                        && !deadline.Expired(Clock.GetUtcNow())
                    )
                {
                    // The node went stale under the action: look again, within the deadline.
                    pollStarted = Clock.GetTimestamp();
                    continue;
                }
                catch (Exception ex) when (!token.IsCancellationRequested)
                {
                    var translated = performFailure?.Invoke(ex) ?? TranslateLocatorError(ex, expression);
                    if (ReferenceEquals(translated, ex))
                    {
                        throw;
                    }

                    throw translated;
                }

                return;
            }

            if (deadline.Expired(Clock.GetUtcNow()))
            {
                throw await NotFoundAsync(expression, Clock.GetElapsedTime(started), token).ConfigureAwait(false);
            }

            var now = Clock.GetUtcNow();
            var pause = Time.PollDelay(Clock.GetElapsedTime(pollStarted));
            var left = reads.Deadline.Remaining(now);
            var capped = left < pause ? left : pause;
            // Rounded up to whole milliseconds, which is what Task.Delay waits, so the capped pause never wakes before the deadline.
            await Task.Delay(TimeSpan.FromMilliseconds(Math.Ceiling(capped.TotalMilliseconds)), Clock, token)
                .ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Scrolls a container to an edge within one deadline: the node <paramref name="expression"/> names, or the screen's container when there is
    /// none. A scroll that ran out of budget (an engine timeout, or input that may have landed) did not reach the edge; an engine stops a little
    /// before the deadline, so that is said whether or not it has passed, with the engine's reason, which tells a list still moving from a stuck
    /// read, and names the step's timeout rather than the time the engine took. Only the scroll's own failure is read that way: a locate or a first
    /// observation that ran out stays what it was. Upstream's <c>scrollTo</c>.
    /// </summary>
    internal async Task ScrollToAsync(
        LocatorExpression? expression,
        ScrollEdge edge,
        TimeSpan? timeout,
        CancellationToken token
    )
    {
        var action = new LocatorAction.ScrollTo(edge);
        CheckAction(action);
        var deadline = DeadlineFor(timeout);
        var budgetMs = (long)(timeout ?? ActionTimeout).TotalMilliseconds;
        var target = expression is null ? "" : ": " + expression.Describe();
        Exception? NotReached(Exception cause) =>
            cause
                is EngineException
                {
                    Code: EngineErrorCodes.OperationTimeout or EngineErrorCodes.ActionMayHaveCommitted
                } engine
                ? new TestException(
                    "ACTION_FAILED",
                    $"scrollTo('{EdgeName(edge)}') did not reach the edge within {budgetMs.ToString(CultureInfo.InvariantCulture)}ms ({engine.Message}){target}",
                    cause
                )
                : null;

        if (expression is null)
        {
            await ScrollScreenToAsync(action, deadline, NotReached, token).ConfigureAwait(false);
            return;
        }

        await PerformUntilAsync(expression, action, deadline, token, performFailure: NotReached).ConfigureAwait(false);
    }

    /// <summary>The name of an edge as a test spells it: <c>top</c>, <c>bottom</c>, <c>left</c>, <c>right</c>.</summary>
    internal static string EdgeName(ScrollEdge edge) =>
        edge switch
        {
            ScrollEdge.Top => "top",
            ScrollEdge.Bottom => "bottom",
            ScrollEdge.Left => "left",
            ScrollEdge.Right => "right",
            _ => throw new ArgumentOutOfRangeException(nameof(edge), edge, "unknown scroll edge"),
        };

    /// <summary>The screen's <c>scrollTo</c>, recorded as an engine event like a node action. Upstream's <c>scrollScreenTo</c>.</summary>
    private async Task ScrollScreenToAsync(
        LocatorAction.ScrollTo action,
        Deadline deadline,
        Func<Exception, Exception?> notReached,
        CancellationToken token
    )
    {
        var startedAt = DateTimeOffset.UtcNow;
        var stamp = Stopwatch.GetTimestamp();
        var detail = $"scrollTo {EdgeName(action.Edge)} on the screen";
        void Record(StepEventStatus status, string? code) =>
            Steps?.RecordEvent(
                new StepEvent
                {
                    Kind = StepEventKind.Engine,
                    Name = "scrollTo",
                    StartedAt = startedAt,
                    DurationMs = (long)Stopwatch.GetElapsedTime(stamp).TotalMilliseconds,
                    Status = status,
                    Code = code,
                    Detail = detail,
                }
            );

        var scroll = _options.ScrollTo
            ?? throw new EngineException(
                EngineErrorCodes.UnsupportedCapability,
                "scroll is not supported by this engine."
            );

        // Upstream's session.rootRef: observe first when no observation named the root, inside the step's budget, so a slow first observation
        // comes out of the scroll's. A failure of that observation stays what it was; it is not an edge not reached.
        if (!_rootKnown)
        {
            try
            {
                await ObserveAsync(OperationWithin(deadline).Timeout!.Value, token).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                var failure = TranslateLocatorError(ex);
                Record(
                    token.IsCancellationRequested ? StepEventStatus.Cancelled : StepEventStatus.Failed,
                    ErrorSerializer.Classify(failure).Code
                );
                if (ReferenceEquals(failure, ex))
                {
                    throw;
                }

                throw failure;
            }
        }

        for (; ; )
        {
            if (deadline.Expired(Clock.GetUtcNow()))
            {
                var late = LateAction("scrollTo", "the screen", token);
                Record(token.IsCancellationRequested ? StepEventStatus.Cancelled : StepEventStatus.Failed, late.Code);
                throw late;
            }

            try
            {
                await AppNotOpen
                    .GuardAsync(() =>
                        scroll(
                            action.Edge,
                            OperationWithin(deadline),
                            token == default ? _options.Cancellation() : token
                        )
                    )
                    .ConfigureAwait(false);
                break;
            }
            catch (Exception ex)
            {
                // A remembered root that went stale, as after a navigation, a reload, or a reconnect, is observed again to name the
                // current one; any other failure, or one after the deadline, fails as before.
                if (
                    ex is not EngineException { Code: EngineErrorCodes.NodeStale, Retryable: true }
                    || token.IsCancellationRequested
                    || deadline.Expired(Clock.GetUtcNow())
                )
                {
                    var failure = token.IsCancellationRequested ? ex : notReached(ex) ?? TranslateLocatorError(ex);
                    Record(
                        token.IsCancellationRequested ? StepEventStatus.Cancelled : StepEventStatus.Failed,
                        ErrorSerializer.Classify(failure).Code
                    );
                    if (ReferenceEquals(failure, ex))
                    {
                        throw;
                    }

                    throw failure;
                }
            }

            // The remembered root no longer binds, as after a navigation, a reload, or a reconnect: observe to name the current one.
            try
            {
                await ObserveAsync(OperationWithin(deadline).Timeout!.Value, token).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                var failure = token.IsCancellationRequested ? ex : TranslateLocatorError(ex);
                Record(
                    token.IsCancellationRequested ? StepEventStatus.Cancelled : StepEventStatus.Failed,
                    ErrorSerializer.Classify(failure).Code
                );
                if (ReferenceEquals(failure, ex))
                {
                    throw;
                }

                throw failure;
            }
        }

        Record(StepEventStatus.Passed, null);
    }

    /// <summary>
    /// Performs one pointer action at a viewport point, with no node behind it. Upstream's <c>performAt</c>. The point, and the
    /// <paramref name="target"/> of a swipe (which stands in for the <see cref="PointerAction.SwipeTo"/> action's own), may be percentages of the viewport:
    /// they cost one screen read inside the action's timeout.
    /// </summary>
    internal async Task PerformAtAsync(
        ScreenPoint point,
        PointerAction action,
        TimeSpan? timeout,
        CancellationToken token,
        ScreenPoint? target = null
    )
    {
        CheckPointerAction(action);
        var deadline = DeadlineFor(timeout);
        if (target is null)
        {
            var at = (await InPixelsAsync([point], deadline, token).ConfigureAwait(false))[0];
            await DispatchAtAsync(at, action, deadline, token).ConfigureAwait(false);
            return;
        }

        var resolved = await InPixelsAsync([point, target], deadline, token).ConfigureAwait(false);
        await DispatchAtAsync(
                resolved[0],
                action is PointerAction.SwipeTo swipe ? swipe with { Target = resolved[1] } : action,
                deadline,
                token
            )
            .ConfigureAwait(false);
    }

    /// <summary>The points in CSS pixels, with one viewport read if any of them is a percentage. Upstream's <c>inPixels</c>.</summary>
    private async Task<Point[]> InPixelsAsync(ScreenPoint[] points, Deadline deadline, CancellationToken token)
    {
        if (points.All(Geometry.IsPixelPoint))
        {
            return [.. points.Select(point => new Point(point.X.Pixels, point.Y.Pixels))];
        }

        var viewport = await ViewportAsync(deadline, token).ConfigureAwait(false);
        return [.. points.Select(point => Geometry.ResolveScreenPoint(point, viewport))];
    }

    /// <summary>The viewport size, read from one screen observation. Upstream's <c>viewport</c>.</summary>
    private async Task<TraceViewport> ViewportAsync(Deadline deadline, CancellationToken token) =>
        (await ObserveAsync(OperationWithin(deadline).Timeout!.Value, token).ConfigureAwait(false)).Viewport
        ?? throw new TestException(
            "ACTION_FAILED",
            "the engine did not report the viewport size, so a percentage point cannot be resolved"
        );

    /// <summary>
    /// Performs one pointer action at an offset from the origin of exactly one match (<see cref="SemanticNode.Origin"/>, else its box's top-left corner): the node is scrolled into view when the engine
    /// can, then its box is read and the pointer dispatched at the point, with no node behind the gesture. The node has to be visible with a
    /// box within the deadline; one that never is fails as <c>LOCATOR_NOT_FOUND</c>, as <c>WaitForAsync</c> does. Upstream's <c>performWithin</c>.
    /// </summary>
    internal async Task PerformWithinAsync(
        LocatorExpression expression,
        Point offset,
        PointerAction action,
        TimeSpan? timeout,
        CancellationToken token
    )
    {
        CheckPointerAction(action);
        var deadline = DeadlineFor(timeout);
        var started = Clock.GetTimestamp();
        if (ActionKinds is not { } declared || declared.Contains("scrollIntoView"))
        {
            await PerformUntilAsync(expression, new LocatorAction.ScrollIntoView(), deadline, token)
                .ConfigureAwait(false);
        }

        var origin = default(Point);
        await Time.PollReadsAsync(
                new PollReadsOptions
                {
                    Deadline = deadline,
                    Reads = Reads(deadline),
                    Clock = Clock,
                    Token = token,
                    Negated = false,
                    Evaluate = async reads =>
                    {
                        // A box read at the deadline could never be tapped: skip the read so the wait ends as LOCATOR_NOT_FOUND.
                        if (deadline.Expired(Clock.GetUtcNow()))
                        {
                            return false;
                        }

                        var node = await ResolveSingleAsync(expression, token, reads).ConfigureAwait(false);
                        if (node is not { Rect: { } rect } || node.States?.Hidden is true)
                        {
                            return false;
                        }

                        origin = node.Origin ?? new Point(rect.X, rect.Y);
                        return true;
                    },
                    OnTimeout = cause =>
                    {
                        var message =
                            "locator did not become visible with a box to act within: " + expression.Describe();
                        var details = LocatorDetails(expression, Clock.GetElapsedTime(started));
                        return cause is null
                            ? new TestException("LOCATOR_NOT_FOUND", message) { Details = details }
                            : new TestException("LOCATOR_NOT_FOUND", message, cause) { Details = details };
                    },
                }
            )
            .ConfigureAwait(false);
        await DispatchAtAsync(new Point(origin.X + offset.X, origin.Y + offset.Y), action, deadline, token)
            .ConfigureAwait(false);
    }

    /// <summary>One pointer dispatch within a deadline, its engine error translated to the public taxonomy. Upstream's <c>dispatchAt</c>.</summary>
    private async Task DispatchAtAsync(Point point, PointerAction action, Deadline deadline, CancellationToken token)
    {
        var startedAt = DateTimeOffset.UtcNow;
        var stamp = Stopwatch.GetTimestamp();
        var kind = EngineActionKinds.Of(action);
        var at = string.Create(
            CultureInfo.InvariantCulture,
            $"({Math.Round(point.X, MidpointRounding.AwayFromZero)}, {Math.Round(point.Y, MidpointRounding.AwayFromZero)})"
        );
        void Record(StepEventStatus status, string? code) =>
            Steps?.RecordEvent(
                new StepEvent
                {
                    Kind = StepEventKind.Engine,
                    Name = kind,
                    StartedAt = startedAt,
                    DurationMs = (long)Stopwatch.GetElapsedTime(stamp).TotalMilliseconds,
                    Status = status,
                    Code = code,
                    Detail = kind + " at " + at,
                }
            );

        if (deadline.Expired(Clock.GetUtcNow()))
        {
            var late = LateAction(kind, at, token);
            Record(token.IsCancellationRequested ? StepEventStatus.Cancelled : StepEventStatus.Failed, late.Code);
            throw late;
        }

        try
        {
            await SessionPerformAtAsync(point, action, deadline, token).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            var failure = token.IsCancellationRequested ? ex : TranslateLocatorError(ex);
            Record(
                token.IsCancellationRequested ? StepEventStatus.Cancelled : StepEventStatus.Failed,
                ErrorSerializer.Classify(failure).Code
            );
            if (ReferenceEquals(failure, ex))
            {
                throw;
            }

            throw failure;
        }

        Record(StepEventStatus.Passed, null);
    }

    /// <summary>The action kind an event names: the method's name but for <c>selectOption</c>, which the engine contract calls <c>select</c>.</summary>
    private static string KindOf(LocatorAction action) => action is LocatorAction.Select ? "select" : ApiName(action);

    /// <summary>
    /// Records one performed action as an <c>engine</c> event of the running step (upstream's <c>recordAction</c>): the node it landed on as
    /// the resolve read it, how long the node took to appear, and how many times it went stale under the action.
    /// </summary>
    private void RecordAction(
        SemanticNode node,
        LocatorAction action,
        DateTimeOffset startedAt,
        long started,
        long waitedMs,
        int stale,
        StepEventStatus status,
        string? code
    )
    {
        if (Steps is null)
        {
            return;
        }

        string? Field(string? value)
        {
            var text = value is null ? "" : Redact(TextRules.Normalize(value));
            return text.Length == 0 ? null : text;
        }

        var target = RecordedTarget.TargetLabel(
            new RecordedTarget
            {
                Role = node.Role,
                Name = Field(node.Name),
                Text = Field(node.Text),
                Placeholder = Field(node.Attributes?.GetValueOrDefault("placeholder")),
                TestId = Field(node.TestId),
            }
        );
        var kind = KindOf(action);
        List<string> notes = [];
        if (waitedMs > 0)
        {
            notes.Add("appeared after " + waitedMs.ToString(CultureInfo.InvariantCulture) + "ms");
        }

        if (stale > 0)
        {
            notes.Add("went stale " + stale.ToString(CultureInfo.InvariantCulture) + "x");
        }

        Steps.RecordEvent(
            new StepEvent
            {
                Kind = StepEventKind.Engine,
                Name = kind,
                StartedAt = startedAt,
                DurationMs = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                Status = status,
                Code = code,
                Detail = kind + " " + target + (notes.Count == 0 ? "" : " (" + string.Join(", ", notes) + ")"),
            }
        );
    }

    /// <summary>
    /// <c>LOCATOR_AMBIGUOUS</c> for a resolve of many nodes, with the per-step counts of a filtered locator (upstream's <c>singleOf</c>).
    /// </summary>
    internal async Task<TestException> AmbiguousAsync(LocatorExpression expression, int count, CancellationToken token)
    {
        var lines = await CandidateCountsAsync(expression, missing: false, token).ConfigureAwait(false);
        return new(
            "LOCATOR_AMBIGUOUS",
            "locator matched "
                + count.ToString(CultureInfo.InvariantCulture)
                + " nodes, expected exactly one: "
                + expression.Describe()
                + lines
        )
        {
            Details = LocatorDetails(expression) with { Matches = count },
        };
    }

    /// <summary>
    /// <c>LOCATOR_NOT_FOUND</c>, with the per-step counts of a filtered locator (upstream's <c>notFound</c> in <c>resolveCounted</c>).
    /// <paramref name="waited"/> is the wait as it happened, read before the diagnostic pass runs: the prefix resolves are not part of it.
    /// </summary>
    private async Task<TestException> NotFoundAsync(
        LocatorExpression expression,
        TimeSpan waited,
        CancellationToken token,
        Exception? cause = null
    )
    {
        var message = TextRules.WithHint(
            expression.Describe()
                + " matched 0 nodes."
                + await CandidateCountsAsync(expression, missing: true, token).ConfigureAwait(false),
            await MissHintAsync(token).ConfigureAwait(false)
        );
        var details = LocatorDetails(expression, waited);
        return cause is null
            ? new TestException("LOCATOR_NOT_FOUND", message) { Details = details }
            : new TestException("LOCATOR_NOT_FOUND", message, cause) { Details = details };
    }

    /// <summary>
    /// The diagnostic on a filtered locator's failure: one immediate resolve per prefix of its chain, innermost first, and how many
    /// candidates each left, as the message's per-step lines (upstream's <c>candidateCounts</c>). One deadline bounds the whole walk, so even
    /// on a session whose locate ignores its budget, a chain whose walk cannot finish lists only the prefixes it read and says so, or lists
    /// nothing when a read failed outright. The counts are read after the failure, so a page that changed since can disagree with the failing
    /// attempt, and the message says so.
    /// </summary>
    private async Task<string> CandidateCountsAsync(LocatorExpression expression, bool missing, CancellationToken token)
    {
        var spine = expression.FilterSpine();
        var baseExpression = spine.Count > 0 ? spine[0] : expression;
        var named = missing && baseExpression is { Kind: "role", Value.Text: not null } ? baseExpression : null;
        if (named is null && spine.Count == 0)
        {
            return "";
        }

        var baseMissing = spine.Count == 0;
        IReadOnlyList<SemanticNode> previous = [];
        var hint = "";

        var deadline = Deadline.Min(
            new Deadline(StepCountBudget, Clock),
            BudgetDeadline ?? new Deadline(DateTimeOffset.MaxValue)
        );
        var reads = new ReadWindow(deadline, Clock);
        List<string> lines = [];
        try
        {
            foreach (var prefix in spine)
            {
                if (deadline.Expired(Clock.GetUtcNow()))
                {
                    break;
                }

                // Diagnostic: a failure an engine reported stays for the step's next read or the settle, not swallowed with a count.
                var nodes = await ReadAllNowAsync(prefix, token, reads, diagnostic: true).ConfigureAwait(false);
                if (prefix == baseExpression)
                {
                    baseMissing = nodes.Count == 0;
                }

                lines.Add(prefix.Describe() + ": " + nodes.Count.ToString(CultureInfo.InvariantCulture));
                var droppedAll = previous.Count > 0 && nodes.Count == 0;
                if (
                    missing
                    && droppedAll
                    && prefix
                        is { Kind: "filter", HasText.Text: { } hasText, HasNotText: null, Has: null, HasNot: null }
                )
                {
                    // A combined filter's count can't tell us which predicate rejected the candidates.
                    hint = NearMisses(previous, hasText);
                }

                previous = nodes;
            }

            // A plain role query has no filter spine. Relax only its name, keeping scope and state.
            if (named is not null && baseMissing && !deadline.Expired(Clock.GetUtcNow()))
            {
                var relaxed = await ReadAllNowAsync(named with { Value = null }, token, reads, diagnostic: true)
                    .ConfigureAwait(false);
                hint = NearMisses(relaxed, named.Value!.Text!);
            }
        }
        catch (Exception)
        {
            // A diagnostic read failure must not fail the failure: partial counts must not read as a completed walk, so return nothing.
            token.ThrowIfCancellationRequested();
            if (lines.Count != spine.Count)
            {
                return "";
            }
        }

        if (lines.Count == 0)
        {
            return hint;
        }

        var stopped =
            lines.Count < spine.Count
                ? ", walk stopped after "
                    + lines.Count.ToString(CultureInfo.InvariantCulture)
                    + " of "
                    + spine.Count.ToString(CultureInfo.InvariantCulture)
                    + " steps"
                : "";
        return "\ncandidates left after each filter step"
            + stopped
            + ", counted after the failure:\n"
            + string.Join('\n', lines)
            + hint;
    }

    /// <summary>Up to three names close to <paramref name="requested"/>, as a message tail (upstream's <c>nearMisses</c>). Compares only safe names, before shortening them for the error.</summary>
    private string NearMisses(IReadOnlyList<SemanticNode> nodes, string requested)
    {
        var wanted = TextRules.Collapse(requested);
        var needle = wanted.ToLowerInvariant();
        if (needle.Length == 0)
        {
            return "";
        }

        string RedactDiagnostic(string text) => ErrorRedaction.Redact(Redact(text));
        HashSet<string> names = [];
        foreach (var node in nodes)
        {
            if (node.States?.Secure == true || string.IsNullOrEmpty(node.Name))
            {
                continue;
            }

            var name = RedactDiagnostic(TextRules.Collapse(RedactDiagnostic(node.Name)));
            if (
                name.Length == 0
                || name == wanted
                || (
                    !name.Contains(needle, StringComparison.OrdinalIgnoreCase)
                    && (needle.Length > 80 || !Suggestions.IsTypoOf(needle, name))
                )
            )
            {
                continue;
            }

            names.Add(JsonSerializer.Serialize(TextRules.Bound(name, 60), QuoteOptions));
            if (names.Count == 3)
            {
                break;
            }
        }

        return names.Count == 0 ? "" : "; did you mean " + string.Join(", ", names) + "?";
    }
}
