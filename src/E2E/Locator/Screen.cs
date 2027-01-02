// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// Semantic queries against the current screen. An action or a single-node
/// assertion fails when the query matches more than one node. Narrow it with
/// <see cref="Locator.Filter(TextMatch)"/>, <see cref="Locator.First"/>, <see cref="Locator.Last"/>, or <see cref="Locator.Nth"/>.
/// </summary>
public class Screen
{
    private readonly Action _verified;
    private readonly Func<LocatorAction.Swipe, OperationContext, CancellationToken, Task>? _swipe;
    private readonly Screen? _scopeOf;
    private readonly Func<LocatorExpression, LocatorExpression>? _wrap;
    private ScreenshotContext? _screenshots;
    private Action<Secret>? _rememberSecret;
    private Action<string, string>? _registerSecretValue;
    private Func<Observation, string>? _renderTree;
    private string? _projectRoot;
    private Action _failed = static () => { };
    private string? _artifactsDir;
    private Action<string, string> _attachArtifact = static (_, _) => { };
    private App? _lifecycle;

    internal Screen(
        Func<CancellationToken, Task<Observation>> observe,
        Func<SemanticNode, LocatorAction, CancellationToken, Task> perform,
        Func<CancellationToken> cancellation,
        Action verified,
        TimeSpan actionTimeout,
        TimeSpan assertionTimeout,
        SoftFailures? softFailures = null,
        TimeProvider? clock = null,
        Func<LocatorExpression, TimeSpan, CancellationToken, Task<IReadOnlyList<SemanticNode>>>? locate = null,
        Func<LocatorAction.Swipe, OperationContext, CancellationToken, Task>? swipe = null,
        Func<TimeSpan, CancellationToken, Task<Observation>>? observeWithin = null,
        Func<Point, PointerAction, CancellationToken, Task>? performAt = null,
        Func<string, bool, OperationContext, CancellationToken, Task>? typeText = null,
        Func<ScrollEdge, OperationContext, CancellationToken, Task>? scrollTo = null
    )
        : this(
            new LocatorEngine(
                new LocatorEngineOptions
                {
                    Observe = observe,
                    ObserveWithin = observeWithin,
                    Locate = locate
                        ?? (
                            async (expression, timeout, token) =>
                                LocatorResolver.Resolve(
                                    await (
                                        observeWithin is null ? observe(token) : observeWithin(timeout, token)
                                    ).ConfigureAwait(false),
                                    expression,
                                    expression.IncludeHidden
                                )
                        ),
                    Perform = (node, action, _, token) => perform(node, action, token),
                    PerformAt = performAt is null ? null : (point, action, _, token) => performAt(point, action, token),
                    TypeText = typeText,
                    ScrollTo = scrollTo is null ? null : scrollTo,
                    Cancellation = cancellation,
                    ActionTimeout = actionTimeout,
                    AssertionTimeout = assertionTimeout,
                    Clock = clock ?? TimeProvider.System,
                }
            ),
            verified,
            softFailures,
            swipe
        ) { }

    /// <summary>A screen over the locator engine of an attempt.</summary>
    internal Screen(
        LocatorEngine engine,
        Action verified,
        SoftFailures? softFailures = null,
        Func<LocatorAction.Swipe, OperationContext, CancellationToken, Task>? swipe = null
    )
    {
        Engine = engine;
        _verified = verified;
        _swipe = swipe;
        SoftFailures = softFailures ?? new SoftFailures();
    }

    /// <summary>
    /// A screen of <paramref name="screen"/>'s attempt over another locator <paramref name="engine"/>: one whose operations name a screen
    /// (<see cref="LocatorEngine.OnScreen(string)"/>). It shares the attempt's state with <paramref name="screen"/>, and is a screen of its own
    /// in every other way: its locators belong to it, and refuse another screen's.
    /// </summary>
    internal Screen(Screen screen, LocatorEngine engine)
    {
        var root = screen.Root;
        _scopeOf = root;
        Engine = engine;
        _verified = root._verified;
        _swipe = engine.Swipe;
        SoftFailures = root.SoftFailures;
    }

    /// <summary>
    /// A scope of <paramref name="screen"/> whose every query expression goes through <paramref name="wrap"/> first (upstream's
    /// <c>createScopedScreen</c>): the screen of a frame. It shares the attempt's state with <paramref name="screen"/>.
    /// </summary>
    internal Screen(Screen screen, Func<LocatorExpression, LocatorExpression> wrap)
    {
        var root = screen.Root;
        _scopeOf = root;
        _wrap = wrap;
        // The engine of the screen the scope is made of, as upstream's createScopedScreen wraps that screen's own queries: a popup's frame is
        // the popup's, not the first screen's.
        Engine = screen.Engine;
        _verified = root._verified;
        _swipe = screen._swipe;
        SoftFailures = root.SoftFailures;
    }

    /// <summary>
    /// Opens <paramref name="url"/> as written on this screen: the engine's navigate resolves it against the app it drives and enforces its scheme
    /// policy. After <c>App.CloseAsync</c> on the web it opens a fresh tab. Throws <c>APP_URL_REQUIRED</c> for a relative URL when the test declares no
    /// base URL, <c>POLICY_DENIED</c> for a malformed URL or a scheme other than <c>http:</c> or <c>https:</c> (the exact <c>about:blank</c> is
    /// admitted; when the app is a file, a <c>file:</c> URL for a file in the app file's directory or below it is admitted too), <c>APP_UNREACHABLE</c> when nothing answers there, and <c>ACTION_FAILED</c> when the response is <c>204 No Content</c> or starts a download. Throws <c>UNSUPPORTED_CAPABILITY</c> on an engine that opens no URL or link
    /// (Electron, desktop, or a device target with no <c>app.linkBase</c>): it launches the app and takes no path. Upstream's <c>screen.navigate</c>.
    /// </summary>
    /// <param name="url">The path or URL to open.</param>
    /// <param name="cancellationToken">Cancels the navigation.</param>
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    public Task NavigateAsync(string url, CancellationToken cancellationToken = default) =>
        NavigateAsync(url, null, cancellationToken);

    /// <summary>
    /// <see cref="NavigateAsync(string, CancellationToken)"/> with <paramref name="options"/>: <see cref="ActionOptions.Timeout"/> bounds the
    /// call, and any member of an engine's own options type (such as the mobile engine's <c>app</c>) goes to the engine, which refuses
    /// one it does not take with <c>INVALID_ARGUMENT</c>. Upstream's <c>screen.navigate(url, options)</c>.
    /// </summary>
    /// <param name="url">The path or URL to open.</param>
    /// <param name="options">The options of the call, or null.</param>
    /// <param name="cancellationToken">Cancels the navigation.</param>
    public Task NavigateAsync(string url, ActionOptions? options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(url);
        var lifecycle = LifecycleOf("screen.navigate");
        return lifecycle.NavigateAsync(lifecycle.PinnedScreen, url, cancellationToken, options);
    }

    /// <summary>The attempt's locator engine, which the screen and every locator of it share (upstream's <c>engine</c>).</summary>
    internal LocatorEngine Engine { get; }

    /// <summary>The screen this one scopes, or this screen when it is not a scope: the one an attempt's state lives on.</summary>
    internal Screen Root => _scopeOf ?? this;

    /// <summary>Whether this screen is a scope of part of the screen, such as a frame (upstream's <c>scoped</c>).</summary>
    internal bool IsScoped => _wrap is not null;

    /// <summary>Passes a query expression through the screen's wrap, as each of its own queries is. Upstream's <c>build</c> of the screen's internals.</summary>
    internal LocatorExpression Scoped(LocatorExpression expression) => _wrap is null ? expression : _wrap(expression);

    /// <summary>The app's base URL, which a relative screen URL expectation resolves against (upstream's <c>ScreenContext.appBase</c>); null when the target declares none.</summary>
    internal string? BaseUrl => Engine.BaseUrl;

    internal TimeSpan ActionTimeout => Engine.ActionTimeout;

    internal TimeSpan AssertionTimeout => Engine.AssertionTimeout;

    internal TimeProvider Clock => Engine.Clock;

    /// <summary>The end of the attempt's test timeout, which no read may outlast (upstream's <c>budget.deadline</c>); null outside a session or with no test timeout.</summary>
    internal Deadline? BudgetDeadline
    {
        get => Engine.BudgetDeadline;
        set => Engine.BudgetDeadline = value;
    }

    /// <summary>The reads of one wait on <paramref name="deadline"/>: the last may run past it, up to the test timeout (upstream's <c>reads</c>).</summary>
    internal ReadWindow Reads(Deadline deadline) => Engine.Reads(deadline);

    /// <summary>What the attempt's engine declares; none for a screen outside a session. The locator reads <see cref="EngineCapabilities.TapModifiers"/>, upstream's <c>session.tapModifiers</c>.</summary>
    internal EngineCapabilities Capabilities
    {
        get => Engine.Capabilities;
        set => Engine.Capabilities = value;
    }

    /// <summary>
    /// The locator action kinds the engine declared (upstream's <c>session.actions</c>). Null declares every kind, as a screen built over
    /// bare functions does; a session sets it from <see cref="IEngineSession.ActionKinds"/>.
    /// </summary>
    internal IReadOnlyCollection<string>? ActionKinds
    {
        get => Engine.ActionKinds;
        set => Engine.ActionKinds = value;
    }

    /// <summary>The pointer action kinds the engine declared (upstream's <c>session.pointerActions</c>). Null declares none.</summary>
    internal IReadOnlyCollection<string>? PointerActionKinds
    {
        get => Engine.PointerActionKinds;
        set => Engine.PointerActionKinds = value;
    }

    internal SoftFailures SoftFailures { get; }

    internal TimeSpan PollInterval => Engine.PollInterval;

    /// <summary>Where <c>ToHaveScreenshotAsync</c> keeps screenshots; null for a screen outside a session.</summary>
    internal ScreenshotContext? Screenshots
    {
        get => Root._screenshots;
        set => Root._screenshots = value;
    }

    internal void MarkSecretFilled(Secret secret) => RememberSecret?.Invoke(secret);

    /// <summary>Makes the attempt know a secret filled through this screen, so every message it redacts covers it.</summary>
    internal Action<Secret>? RememberSecret
    {
        get => Root._rememberSecret;
        set => Root._rememberSecret = value;
    }

    /// <summary>Makes the attempt redact one value a provider computed under the secret's name, without making it a secret the agent may fill.</summary>
    internal Action<string, string>? RegisterSecretValue
    {
        get => Root._registerSecretValue;
        set => Root._registerSecretValue = value;
    }

    /// <summary>Replaces the secrets the attempt knows in text a failure quotes from the screen; the text as it is for a screen outside a session.</summary>
    internal Func<string, string> Redact
    {
        get => Engine.Redact;
        set => Engine.Redact = value;
    }

    /// <summary>Creates a lazy role query. <c>img</c> is read as <c>image</c>. A role query never matches a hidden node.</summary>
    /// <remarks>
    /// A role query never matches a node hidden from the accessibility tree: one that does not render, or one under <c>aria-hidden</c>.
    /// On the web, inert content, such as the page behind a modal <c>&lt;dialog&gt;</c>, still matches, as in Playwright, though
    /// <see cref="TreeAsync"/> leaves it out (see Inert content in the web reference). On the other query kinds,
    /// <see cref="TextMatchOptions.Visible"/> keeps only nodes that render, the same check <c>ToBeVisibleAsync()</c> makes, so an
    /// <c>aria-hidden</c> node that still paints counts as visible. On a device or a desktop app a role query skips every node the engine
    /// marks hidden, which can include one scrolled out of view.
    /// </remarks>
    public Locator GetByRole(string role, TextMatch? name = null, bool exact = true)
    {
        return new Locator(this, Scoped(LocatorExpression.ForRole(role, name, new RoleOptions { Exact = exact })));
    }

    /// <summary>Creates a lazy role query narrowed by name, states, or heading level.</summary>
    public Locator GetByRole(string role, RoleOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new Locator(this, Scoped(LocatorExpression.ForRole(role, options.Name, options)));
    }

    /// <summary>Creates a lazy role query narrowed to an accessible name and the given options.</summary>
    public Locator GetByRole(string role, TextMatch name, RoleOptions options)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(options);
        if (options.Name is not null)
        {
            throw new TestException(
                "INVALID_LOCATOR",
                "getByRole takes the \"name\" as its second argument or in the options, not both."
            );
        }

        return new Locator(this, Scoped(LocatorExpression.ForRole(role, name, options)));
    }

    /// <summary>
    /// Creates a lazy visible-text query. It answers with the innermost match, such as a
    /// <c>&lt;strong&gt;</c> inside a paragraph. The text of a label answers with the label, not the control it names.
    /// </summary>
    public Locator GetByText(TextMatch text, bool exact = true) =>
        GetByText(text, new TextMatchOptions { Exact = exact });

    /// <summary>
    /// Creates a lazy visible-text query. It answers with the innermost match, such as a
    /// <c>&lt;strong&gt;</c> inside a paragraph. The text of a label answers with the label, not the control it names.
    /// </summary>
    public Locator GetByText(TextMatch text, TextMatchOptions options) =>
        new(this, Scoped(LocatorExpression.For("text", text, options, nameof(text))));

    /// <summary>Creates a lazy accessible-label query: any node whose accessible name matches. On a web page, a node whose <c>aria-label</c>, <c>aria-labelledby</c> target, or <c>&lt;label&gt;</c> text matches.</summary>
    public Locator GetByLabel(TextMatch label, bool exact = true) =>
        GetByLabel(label, new TextMatchOptions { Exact = exact });

    /// <summary>Creates a lazy accessible-label query: any node whose accessible name matches. On a web page, a node whose <c>aria-label</c>, <c>aria-labelledby</c> target, or <c>&lt;label&gt;</c> text matches.</summary>
    public Locator GetByLabel(TextMatch label, TextMatchOptions options) =>
        new(this, Scoped(LocatorExpression.For("label", label, options, nameof(label))));

    /// <summary>Creates a lazy test-id query. A string matches the whole id, case-sensitive.</summary>
    public Locator GetByTestId(TextMatch testId) => GetByTestId(testId, new TextMatchOptions());

    /// <summary>Creates a lazy test-id query. A string matches the whole id, case-sensitive; <see cref="TextMatchOptions.Exact"/> is ignored.</summary>
    public Locator GetByTestId(TextMatch testId, TextMatchOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new Locator(
            this,
            Scoped(
                LocatorExpression.For(
                    "testid",
                    testId,
                    new TextMatchOptions { Visible = options.Visible },
                    nameof(testId)
                )
            )
        );
    }

    /// <summary>Creates a lazy placeholder query.</summary>
    /// <remarks>
    /// On the web engine, a <see cref="System.Text.RegularExpressions.Regex"/> tests the raw <c>placeholder</c> attribute rather than its
    /// whitespace-normalized text, and <c>exact: false</c> folds case with Unicode rules rather than <c>ToLowerInvariant</c>.
    /// </remarks>
    public Locator GetByPlaceholder(TextMatch placeholder, bool exact = true) =>
        GetByPlaceholder(placeholder, new TextMatchOptions { Exact = exact });

    /// <summary>Creates a lazy placeholder query.</summary>
    /// <remarks>See <see cref="GetByPlaceholder(TextMatch, bool)"/> for how the web engine compares the attribute.</remarks>
    public Locator GetByPlaceholder(TextMatch placeholder, TextMatchOptions options) =>
        new(this, Scoped(LocatorExpression.For("placeholder", placeholder, options, nameof(placeholder))));

    /// <summary>Creates a lazy displayed-value query: the current value of an input, text area, or select. A checkbox or radio never shows its value, so it never matches.</summary>
    public Locator GetByDisplayValue(TextMatch value, bool exact = true) =>
        GetByDisplayValue(value, new TextMatchOptions { Exact = exact });

    /// <summary>Creates a lazy displayed-value query: the current value of an input, text area, or select. A checkbox or radio never shows its value, so it never matches.</summary>
    public Locator GetByDisplayValue(TextMatch value, TextMatchOptions options) =>
        new(this, Scoped(LocatorExpression.For("displayValue", value, options, nameof(value))));

    /// <summary>
    /// Reads the whole screen once, without waiting, as the agent reads it: one node per line, <c>#id role "name" text="…" [states]</c>,
    /// children indented, secrets redacted. The text has the format and size limit of the trace's screen at failure. A node the page does
    /// not show is left out. Use it to write a locator. Takes <see cref="ActionOptions.Timeout"/>, the configured action timeout by default.
    /// </summary>
    public Task<string> TreeAsync(ActionOptions? options = null, CancellationToken cancellationToken = default) =>
        ReadTreeAsync("screen.tree", options, cancellationToken);

    /// <summary>
    /// Pauses at this line, with the app open, until it is resumed. Without a hold (a program, an MCP session), it returns right
    /// away. Paused time doesn't count toward the test's timeout. Call it with <c>await</c> between steps in fixture setup, a
    /// <c>BeforeEach</c> hook, or the test body. Upstream's <c>screen.pause</c>.
    /// </summary>
    public Task PauseAsync(CancellationToken cancellationToken = default)
    {
        if (IsScoped)
        {
            // A frame refuses, since a pause stops the whole test.
            throw new TestException("INVALID_ARGUMENT", "screen.pause() pauses the whole test; call it on screen");
        }

        return Steps is null ? Task.CompletedTask : Steps.PauseAsync(cancellationToken);
    }

    /// <summary>Keys sent to this screen, to whatever holds focus on it. Upstream's <c>screen.keyboard</c>.</summary>
    public Keyboard Keyboard => _keyboard ??= KeyboardHook?.Invoke(new Keyboard(this)) ?? new Keyboard(this);

    private Keyboard? _keyboard;

    /// <summary>What the engine does to this screen's keyboard (<see cref="EngineExtension.Keyboard"/>), set by the context that made the screen.</summary>
    internal Func<Keyboard, Keyboard>? KeyboardHook { get; set; }

    /// <summary>What the engine adds to this screen, set by the context that made the screen.</summary>
    internal EngineMembers? EngineMembers
    {
        get;
        set
        {
            field = value;
            KeyboardHook = value?.KeyboardHook;
        }
    }

    /// <summary>
    /// What the engine adds to this screen (<see cref="EngineMembersSpec.Screen"/> or <see cref="EngineExtension.Screen"/>) as <typeparamref name="T"/>,
    /// the type it declares: the mobile engine's <c>viewport</c> and <c>locator</c>, the web and Electron engines' <c>url</c>, <c>locator</c>, and <c>evaluate</c>.
    /// Built on first read and kept. Throws <c>UNSUPPORTED_CAPABILITY</c> when the engine adds none. Upstream's <c>addMembers</c> copies them onto the
    /// screen; a C# object takes no members at run time.
    /// </summary>
    public T Members<T>()
        where T : class => (EngineMembers ?? E2E.EngineMembers.None("each screen")).Get<T>("screen.Members");

    /// <summary>
    /// Prints <see cref="TreeAsync"/> to <see cref="Console.Out"/>, which NUnit and xUnit v2 capture into the test's output.
    /// xUnit v3 shows it only when the test assembly has <c>[assembly: CaptureConsole]</c>.
    /// </summary>
    public async Task DebugAsync(ActionOptions? options = null, CancellationToken cancellationToken = default) =>
        Console.WriteLine(await ReadTreeAsync("screen.debug", options, cancellationToken).ConfigureAwait(false));

    /// <summary>
    /// Taps a viewport point, in CSS pixels or the device's points, with no node behind it. The engine has to declare the <c>tap</c> pointer
    /// action. On iOS it fails with <c>ACTION_FAILED</c> when the soft keyboard covers the point, is moving, or cannot be ruled out,
    /// and nothing is sent. Upstream's <c>screen.tapAt</c>.
    /// </summary>
    /// <exception cref="TestException"><c>INVALID_ARGUMENT</c> for a point that is not finite or is negative.</exception>
    public Task TapAtAsync(
        ScreenPoint point,
        ActionOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        var at = RequireScreenPoint(point, "tapAt");
        return RunStepAsync(StepKind.Screen, "screen.tapAt", DescribePoint(at), () =>
            Engine.PerformAtAsync(at, new PointerAction.Tap(), options?.Timeout, Token(cancellationToken))
        );
    }

    /// <summary>
    /// Double-taps a viewport point, in CSS pixels or the device's points, with no node behind it. The engine has to declare the
    /// <c>doubleTap</c> pointer action; the web engine sends a primary-button double click. On a device, this sends two presses
    /// at the point, as <c>DoubleTapAsync</c> does on a node; their timing on iOS is in the mobile guide's known device limitations. On iOS
    /// it refuses a point the soft keyboard covers or may cover, as <c>TapAtAsync</c> does. Upstream's <c>screen.doubleTapAt</c>.
    /// </summary>
    /// <exception cref="TestException"><c>INVALID_ARGUMENT</c> for a point that is not finite or is negative.</exception>
    public Task DoubleTapAtAsync(
        ScreenPoint point,
        ActionOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        var at = RequireScreenPoint(point, "doubleTapAt");
        return RunStepAsync(StepKind.Screen, "screen.doubleTapAt", DescribePoint(at), () =>
            Engine.PerformAtAsync(at, new PointerAction.DoubleTap(), options?.Timeout, Token(cancellationToken))
        );
    }

    /// <summary>
    /// Scrolls the viewport in a direction, <see cref="SwipeOptions.Distance"/> and <see cref="SwipeOptions.Duration"/> deciding how far and
    /// how fast. Upstream's <c>screen.swipe({ direction })</c>.
    /// </summary>
    /// <exception cref="TestException"><c>INVALID_ARGUMENT</c> when <see cref="ActionOptions.Timeout"/> is set: a viewport swipe has none, as upstream's options have no <c>timeout</c> key.</exception>
    public Task SwipeAsync(SwipeOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Timeout is not null)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "swipe options has no key \"timeout\"; a viewport swipe takes direction, distance and duration"
            );
        }

        var action = Swipe.Action(
            "swipe",
            options.Direction,
            options.Distance,
            options.Duration,
            Swipe.DefaultDistance,
            Swipe.DefaultDuration
        );
        var swipe = _swipe
            ?? throw new EngineException(
                EngineErrorCodes.UnsupportedCapability,
                "scroll is not supported by this engine."
            );
        if (ActionKinds is { } declared && !declared.Contains("swipe"))
        {
            throw new EngineException(
                EngineErrorCodes.UnsupportedCapability,
                "swipe gestures are not available on this target: its engine declares no \"swipe\" action"
            );
        }

        return RunStepAsync(StepKind.Screen, "screen.swipe", DirectionName(options.Direction), async () =>
        {
            var token = Token(cancellationToken);
            await AppNotOpen
                .GuardAsync(() => swipe(action, Engine.OperationWithin(Engine.DeadlineFor()), token))
                .ConfigureAwait(false);
        });
    }

    /// <summary>
    /// Scrolls a container to an edge, as far as it goes: on the screen the screen's main scrolling content, else the content under its center; on
    /// a locator the node, or its nearest ancestor that scrolls along that axis (on a device, whatever scrolls under a drag inside the node's box,
    /// so locate the list, not a row). Resolves at once when it is there already or nothing scrolls. <see cref="ActionOptions.Timeout"/> bounds the
    /// whole scroll. Upstream's <c>screen.scrollTo(edge)</c>.
    /// </summary>
    /// <exception cref="TestException"><c>INVALID_ARGUMENT</c> for an edge that is not one of the four, and on a frame's screen, whose root is the screen around the frame.</exception>
    public Task ScrollToAsync(
        ScrollEdge edge,
        ActionOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        RequireScrollEdge(edge);
        // A frame's screen has no root of its own: the engine's root is the top-level screen, so scrolling it would scroll the page around the frame.
        if (IsScoped)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "scrollTo() on a frame would scroll the screen around it; call it on a locator inside the frame, such as its scroll container"
            );
        }

        return RunStepAsync(StepKind.Screen, "screen.scrollTo", LocatorEngine.EdgeName(edge), () =>
            Engine.ScrollToAsync(null, edge, options?.Timeout, Token(cancellationToken))
        );
    }

    /// <summary>Refuses anything but one of the four scroll edges before a step starts. Upstream's <c>requireScrollEdge</c>.</summary>
    internal static void RequireScrollEdge(ScrollEdge edge)
    {
        if (!Enum.IsDefined(edge))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                $"scrollTo takes an edge: 'top', 'bottom', 'left', 'right'; got {(int)edge}"
            );
        }
    }

    /// <summary>
    /// Swipes along a path between two viewport points: a touch swipe on a device, a pointer drag on a document platform. The engine has
    /// to declare the <c>swipeTo</c> pointer action. Upstream's <c>screen.swipe({ from, to })</c>.
    /// </summary>
    /// <exception cref="TestException"><c>INVALID_ARGUMENT</c> for a point that is not finite or is negative, or a duration that is not a whole number of milliseconds from 16 through 10000.</exception>
    public Task SwipeAsync(SwipePathOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        var from = RequireScreenPoint(options.From, "swipe from");
        var to = RequireScreenPoint(options.To, "swipe to");
        var duration = Swipe.ValidateSwipeDuration("swipe", options.Duration);
        return RunStepAsync(StepKind.Screen, "screen.swipe", DescribePoint(from) + " → " + DescribePoint(to), () =>
            Engine.PerformAtAsync(
                from,
                new PointerAction.SwipeTo(default, duration),
                null,
                Token(cancellationToken),
                to
            )
        );
    }

    /// <summary>Validates a point a test names: finite, and never off the plane. Upstream's <c>requirePoint</c>.</summary>
    internal static Point RequirePoint(Point point, string what)
    {
        if (!double.IsFinite(point.X) || !double.IsFinite(point.Y))
        {
            throw new TestException("INVALID_ARGUMENT", $"{what} requires a point {{ x, y }} of finite numbers");
        }

        return point.X < 0 || point.Y < 0
            ? throw new TestException("INVALID_ARGUMENT", $"{what} requires a point {{ x, y }} of non-negative numbers")
            : point;
    }

    /// <summary>
    /// Validates a viewport point a test names: non-negative pixels or <c>'0%'</c> through <c>'100%'</c> per coordinate. Upstream's
    /// <c>requireScreenPoint</c>.
    /// </summary>
    internal static ScreenPoint RequireScreenPoint(ScreenPoint? point, string what)
    {
        ArgumentNullException.ThrowIfNull(point);
        return new ScreenPoint(RequireCoordinate(point.X, what), RequireCoordinate(point.Y, what));
    }

    /// <summary>One coordinate of <see cref="RequireScreenPoint"/>. Upstream's <c>requireCoordinate</c>.</summary>
    private static ScreenCoordinate RequireCoordinate(ScreenCoordinate value, string what)
    {
        if (value.Percentage is { } text)
        {
            return Geometry.IsPercentage(value)
                ? value
                : throw new TestException(
                    "INVALID_ARGUMENT",
                    $"{what} takes a percentage from '0%' through '100%', got {JsonQuote.Of(text)}"
                );
        }

        if (!double.IsFinite(value.Pixels))
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                $"{what} requires a point {{ x, y }} of finite numbers or percentages"
            );
        }

        return value.Pixels < 0
            ? throw new TestException("INVALID_ARGUMENT", $"{what} requires a point {{ x, y }} of non-negative numbers")
            : value;
    }

    /// <summary>A point as the report shows it, as written. Upstream's <c>describePoint</c>.</summary>
    internal static string DescribePoint(ScreenPoint point) => $"({point.X}, {point.Y})";

    private static string DirectionName(ScrollDirection direction) =>
        direction switch
        {
            ScrollDirection.Up => "up",
            ScrollDirection.Down => "down",
            ScrollDirection.Left => "left",
            _ => "right",
        };

    /// <summary>
    /// Scrolls until <paramref name="target"/> is visible: polls the target and swipes between polls, scrolling the container under the
    /// screen's center when this is a screen, else the node the scope resolves to. Once found, the engine brings the node into view when it
    /// supports <c>scrollIntoView</c>. Every swipe is bounded by the scroll's own deadline, not the action timeout. Upstream's
    /// <c>screen.scrollUntilVisible</c>.
    /// </summary>
    /// <exception cref="TestException"><c>LOCATOR_NOT_FOUND</c> when the target did not become visible in time; <c>INVALID_LOCATOR</c> when it belongs to another screen or attempt.</exception>
    public Task ScrollUntilVisibleAsync(
        Locator target,
        ScrollUntilVisibleOptions? options = null,
        CancellationToken cancellationToken = default
    ) => ScrollUntilVisibleAsync(target, options, null, cancellationToken);

    /// <summary>The scroll of <c>screen</c> or of a locator: on a locator (<paramref name="scope"/>) the node itself swipes, so a scroll container pages.</summary>
    internal async Task ScrollUntilVisibleAsync(
        Locator target,
        ScrollUntilVisibleOptions? options,
        Locator? scope,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(target);
        OwnLocator(target, "scrollUntilVisible");
        var timeout = options?.Timeout ?? ScrollUntilVisibleOptions.DefaultTimeout;
        ArgumentOutOfRangeException.ThrowIfLessThan(timeout, TimeSpan.Zero, "timeout");
        var step = Swipe.Action(
            "scrollUntilVisible",
            options?.Direction ?? ScrollDirection.Down,
            options?.Distance,
            options?.Duration,
            ScrollStep.Distance,
            ScrollStep.Duration
        );
        var token = Token(cancellationToken);
        var label = target.Query.Describe();
        await RunStepAsync(StepKind.Screen, "screen.scrollUntilVisible", label, async () =>
            {
                var deadline = Engine.DeadlineFor(timeout);
                var startedAt = Clock.GetTimestamp();
                TestException NotVisible(Exception? cause)
                {
                    var message = "target did not become visible while scrolling: " + label;
                    return new TestException("LOCATOR_NOT_FOUND", message, cause!)
                    {
                        Details = LocatorEngine.LocatorDetails(target.Query, Clock.GetElapsedTime(startedAt)),
                    };
                }

                var reads = Reads(deadline);
                var sampled = false;
                var swiped = false;
                var stale = 0;
                // When scrollIntoView gives up, run one more read to confirm the node is still visible. Give that read a fresh window even if
                // the deadline expired during scrollIntoView.
                Exception? gaveUp = null;
                var hasGaveUp = false;
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    var window = !hasGaveUp ? reads : reads.Confirming(Time.PollInterval);
                    SemanticNode? node;
                    try
                    {
                        node = await target.ResolveSingleAsync(token, window).ConfigureAwait(false);
                        sampled = true;
                    }
                    catch (Exception ex)
                    {
                        // If a confirmation read times out before the search deadline, the read itself hung, so surface its timeout instead of notVisible.
                        if (
                            sampled
                            && (
                                window.CutOff(ex)
                                || (hasGaveUp && deadline.Expired(Clock.GetUtcNow()) && Time.IsOperationTimeout(ex))
                            )
                        )
                        {
                            throw NotVisible(hasGaveUp ? gaveUp : ex);
                        }

                        throw;
                    }

                    if (LocatorEngine.IsNodeVisible(node))
                    {
                        // Bring the node into view even on the first read, since a visible row can still be clipped at a container edge or
                        // below the fold. Act on the ref we just read so a device skips an extra capture, skip if the deadline is already
                        // spent, and cap the scroll so a moving node can't consume the whole search timeout.
                        if (Engine.Supports("scrollIntoView") && !deadline.Expired(Clock.GetUtcNow()) && !hasGaveUp)
                        {
                            try
                            {
                                var remaining = deadline.Remaining(Clock.GetUtcNow());
                                await Engine
                                    .SessionPerformAsync(
                                        node!,
                                        new LocatorAction.ScrollIntoView(),
                                        new Deadline(
                                            remaining < Swipe.ScrollIntoViewLimit
                                                ? remaining
                                                : Swipe.ScrollIntoViewLimit,
                                            Clock
                                        ),
                                        token
                                    )
                                    .ConfigureAwait(false);
                            }
                            catch (Exception cause)
                            {
                                if (token.IsCancellationRequested)
                                {
                                    throw new TestException(ErrorSerializer.Cancelled, "operation cancelled", cause);
                                }

                                // If the node left the screen before scrollIntoView ran, re-read to confirm it is still visible.
                                if (cause is EngineException { Code: EngineErrorCodes.NodeStale, Retryable: true })
                                {
                                    if (
                                        deadline.Expired(Clock.GetUtcNow())
                                        || stale >= ErrorSerializer.MaxStaleRelocations
                                    )
                                    {
                                        throw NotVisible(cause);
                                    }

                                    stale += 1;
                                    continue;
                                }

                                // Don't fail the search if scrollIntoView times out or the engine rejects a moving node. Re-read once more
                                // because the node may have left the screen since the last read.
                                if (!Swipe.ScrollIntoViewGaveUp(cause))
                                {
                                    throw LocatorEngine.TranslateLocatorError(cause, target.Query);
                                }

                                gaveUp = cause;
                                hasGaveUp = true;
                                continue;
                            }
                        }

                        return;
                    }

                    if (deadline.Expired(Clock.GetUtcNow()))
                    {
                        throw NotVisible(gaveUp);
                    }

                    hasGaveUp = false;
                    gaveUp = null;

                    // Every swipe is bounded by the scroll's own deadline: it runs inside the scroll's operation budget.
                    try
                    {
                        await SwipeStepAsync(scope, step, deadline, swiped, token).ConfigureAwait(false);
                        swiped = true;
                    }
                    catch (Exception ex)
                        when (!token.IsCancellationRequested
                            && (
                                deadline.Expired(Clock.GetUtcNow())
                                || (
                                    Time.IsOperationTimeout(ex)
                                    && deadline.Remaining(Clock.GetUtcNow()) < Time.PollInterval
                                )
                                || Time.IsInputBudgetTimeout(ex)
                            )
                        )
                    {
                        // The engine's timer can wake a moment before this clock reads the deadline, so a swipe that ran out of its
                        // budget within a poll interval of the deadline is the deadline too, whichever timer fired first.
                        // Treat an early refusal for insufficient remaining time, such as a device swipe that can't fit its drags, as
                        // the search timing out.
                        throw NotVisible(ex);
                    }
                }
            })
            .ConfigureAwait(false);
    }

    private async Task SwipeStepAsync(
        Locator? scope,
        LocatorAction.Swipe step,
        Deadline deadline,
        bool continuation,
        CancellationToken token
    )
    {
        if (scope is not null)
        {
            await scope.PerformUntilAsync(step, deadline, token).ConfigureAwait(false);
            return;
        }

        var swipe = _swipe
            ?? throw new EngineException("UNSUPPORTED_CAPABILITY", "scroll is not supported by this engine.");
        try
        {
            await swipe(
                    continuation ? step with { Continuation = true } : step,
                    Engine.OperationWithin(deadline),
                    token
                )
                .ConfigureAwait(false);
        }
        catch (EngineException ex)
            when (ex.Code is EngineErrorCodes.NotActionable or EngineErrorCodes.ActionMayHaveCommitted
                && !Time.IsInputBudgetTimeout(ex)
            )
        {
            // A viewport swipe that failed for a reason other than the time left reaches the test as the action
            // failure it is, as a locator swipe's does (upstream's step boundary translation).
            throw (Exception)LocatorEngine.TranslateLocatorError(ex);
        }
    }

    /// <summary>
    /// Refuses a locator not made by this screen: one made elsewhere would be evaluated through this target's engine, so it is
    /// refused before any step. Upstream's <c>ownLocator</c>.
    /// </summary>
    internal void OwnLocator(Locator candidate, string api)
    {
        // A locator that names no screen (an engine fixture's, on the active one) goes with any screen of the session.
        var (given, own) = (candidate.Screen.Engine.Screen, Engine.Screen);
        if (!ReferenceEquals(candidate.Screen.Root, Root) || (given is not null && own is not null && given != own))
        {
            throw new TestException(
                "INVALID_LOCATOR",
                api
                    + " requires a locator made by this screen; the one given belongs to another screen, another target, or another engine session"
            );
        }
    }

    /// <summary>Renders an observation as <see cref="TreeAsync"/> returns it: redacted, one node per line. A session sets its own redactor and app origin; a screen outside one redacts the text with <see cref="Redact"/>.</summary>
    internal Func<Observation, string>? RenderTree
    {
        get => Root._renderTree;
        set => Root._renderTree = value;
    }

    internal static string TreeText(
        Observation observation,
        Redactor redactor,
        string? appOrigin,
        int maxObservationBytes
    ) => string.Join('\n', FailureEvidence.Listing(observation, redactor, appOrigin, maxObservationBytes).Lines);

    /// <summary>One observation of the whole screen, rendered, as a screen step.</summary>
    private async Task<string> ReadTreeAsync(string api, ActionOptions? options, CancellationToken cancellationToken)
    {
        if (IsScoped)
        {
            // A frame refuses, since the tree is not scoped.
            throw new TestException("INVALID_ARGUMENT", api + " reads the whole screen; call it on screen");
        }

        var timeout = options?.Timeout is null ? ActionTimeout : Engine.TimeoutOf(options.Timeout);

        var token = Token(cancellationToken);
        async Task<string> Read()
        {
            using var bounded = CancellationTokenSource.CreateLinkedTokenSource(token);
            bounded.CancelAfter(timeout); // an infinite timeout never fires
            try
            {
                // The wait ends with the timeout even when the engine ignores cancellation; the abandoned read's fault is observed.
                var read = ObserveAsync(timeout, bounded.Token);
                _ = read.ContinueWith(
                    static finished => _ = finished.Exception,
                    CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default
                );
                var observation = await read.WaitAsync(bounded.Token).ConfigureAwait(false);
                return RenderTree?.Invoke(observation)
                    ?? Redact(TreeText(observation, Redactor.None, null, E2EDefaults.MaxObservationBytes));
            }
            catch (Exception ex)
                when (bounded.IsCancellationRequested
                    && !token.IsCancellationRequested
                    && (ex is OperationCanceledException || ex is EngineException { Code: EngineErrorCodes.Cancelled })
                )
            {
                // The engine's own budget ends with the token, so it may report the cancel first.
                throw new EngineException(EngineErrorCodes.OperationTimeout, api + " timed out", retryable: false);
            }
        }

        return Steps is null
            ? await Read().ConfigureAwait(false)
            : await Steps.RunAsync(StepKind.Screen, api, "whole screen", Read).ConfigureAwait(false);
    }

    internal Task<Observation> ObserveAsync(CancellationToken cancellationToken) =>
        Engine.ObserveAsync(cancellationToken);

    /// <summary>The observation within <paramref name="timeout"/>, the budget the engine bounds its reads by (upstream's <c>operation.timeoutMs</c>).</summary>
    internal Task<Observation> ObserveAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        Engine.ObserveAsync(timeout, cancellationToken);

    internal CancellationToken Token(CancellationToken cancellationToken) => Engine.Token(cancellationToken);

    internal void NotifyVerified() => _verified();

    /// <summary>The project root that <see cref="Locator.SetInputFilesAsync(string, ActionOptions, CancellationToken)"/> resolves paths from (upstream's <c>context.projectRoot</c>); null outside a session, where a path stays as given.</summary>
    internal string? ProjectRoot
    {
        get => Root._projectRoot;
        set => Root._projectRoot = value;
    }

    /// <summary>The attempt's step timeline; null for a screen outside a session, whose calls then run unrecorded.</summary>
    internal StepRecorder? Steps
    {
        get => Engine.Steps;
        set => Engine.Steps = value;
    }

    /// <summary>Runs a read that leaves no step record, redacting its failure as a step's is. Upstream's <c>steps.unrecorded</c>.</summary>
    internal Task<T> UnrecordedAsync<T>(Func<Task<T>> read) => Steps is null ? read() : Steps.UnrecordedAsync(read);

    /// <summary>Runs one call that touches the app as a recorded step of the attempt, or as it is without a timeline.</summary>
    internal Task RunStepAsync(StepKind kind, string api, string label, Func<Task> body, bool verifies = false) =>
        Steps is null ? body() : Steps.RunAsync(kind, api, label, body, new StepRunOptions { Verifies = verifies });

    /// <summary>Runs one call that touches the app and returns a value as a recorded step of the attempt, or as it is without a timeline.</summary>
    internal Task<T> RunStepAsync<T>(
        StepKind kind,
        string api,
        string label,
        Func<Task<T>> body,
        bool verifies = false
    ) => Steps is null ? body() : Steps.RunAsync(kind, api, label, body, new StepRunOptions { Verifies = verifies });

    /// <summary>
    /// Runs a verifying core step's body as upstream's <c>engine.session.verify</c>: a failure the engine reported while it ran ends the body at once
    /// (when the body observes the token it is handed) and is thrown in place of its result, a success included, and one reported before it starts is
    /// thrown first. Without a pending-error queue the body runs with the step's token as it is.
    /// </summary>
    internal Task<T> VerifyAsync<T>(CancellationToken cancellationToken, Func<CancellationToken, Task<T>> body)
    {
        var given = Token(cancellationToken);
        return Engine.Pending is { } pending
            ? pending.StepAsync(
                OperationContext.Test with
                {
                    Signal = given,
                },
                watched => body(watched.Signal),
                verifies: true
            )
            : body(given);
    }

    /// <inheritdoc cref="VerifyAsync{T}(CancellationToken, Func{CancellationToken, Task{T}})"/>
    internal async Task VerifyAsync(CancellationToken cancellationToken, Func<CancellationToken, Task> body) =>
        await VerifyAsync(cancellationToken, async watched =>
            {
                await body(watched).ConfigureAwait(false);
                return true;
            })
            .ConfigureAwait(false);

    /// <summary>Records one child event under the running step; nothing outside a session listens.</summary>
    internal void RecordEvent(StepEvent stepEvent) => Steps?.RecordEvent(stepEvent);

    /// <summary>Tells the attempt that an assertion failed on the app. Nothing outside a session listens.</summary>
    internal Action Failed
    {
        get => Root._failed;
        set => Root._failed = value;
    }

    internal void NotifyFailed() => Failed();

    /// <summary>The attempt's artifact directory, where <c>ScreenshotAsync</c> of a locator keeps its file; null outside an attempt (upstream's <c>artifacts.dir</c>).</summary>
    internal string? ArtifactsDir
    {
        get => Root._artifactsDir;
        set => Root._artifactsDir = value;
    }

    /// <summary>Joins a file to the running step and the report (upstream's <c>artifacts.register</c>, <c>steps.attachArtifact</c>).</summary>
    internal Action<string, string> AttachArtifact
    {
        get => Root._attachArtifact;
        set => Root._attachArtifact = value;
    }

    /// <summary>The app lifecycle the attempt's first screen runs <see cref="BackAsync(ActionOptions, CancellationToken)"/>, <see cref="ScreenshotAsync(string?, AppScreenshotOptions?, CancellationToken)"/>, and the recording members on; null outside a session (upstream's <c>screenLifecycle</c> input).</summary>
    internal App? Lifecycle
    {
        get => Root._lifecycle;
        set => Root._lifecycle = value;
    }

    /// <summary>The lifecycle over this screen: the first screen's, or, on a window screen, the one that names it.</summary>
    internal virtual App LifecycleOf(string api) =>
        Lifecycle
        ?? throw new EngineException(
            EngineErrorCodes.InvalidState,
            $"{api} outside an attempt: the screen has no app lifecycle"
        );

    /// <summary>
    /// Goes back one entry in the history, using the action timeout. Throws <c>UNSUPPORTED_CAPABILITY</c> where the engine has
    /// no back, as the desktop does. Upstream's <c>screen.back</c>.
    /// </summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    public Task BackAsync(CancellationToken cancellationToken = default) => BackAsync(null, cancellationToken);

    /// <summary>
    /// Goes back one entry in the history. Throws <c>UNSUPPORTED_CAPABILITY</c> where the engine has no back, as the desktop
    /// does. Upstream's <c>screen.back(options)</c>.
    /// </summary>
    /// <param name="options">The options of the call: <see cref="ActionOptions.Timeout"/> bounds the call; upstream's options have no key beyond <c>timeout</c>.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    public Task BackAsync(ActionOptions? options = null, CancellationToken cancellationToken = default) =>
        LifecycleOf("screen.back").BackAsync(options, cancellationToken);

    /// <summary>
    /// Captures an evidence screenshot. The file is an attempt artifact under
    /// <c>screenshots/</c>, and the returned path is absolute (upstream's <c>screen.screenshot</c>). A screenshot taken while the page navigates
    /// captures the document showing. Throws <c>UNSUPPORTED_CAPABILITY</c> on an engine that keeps no screenshots.
    /// </summary>
    /// <param name="label">Names the step and joins the file name.</param>
    /// <param name="options">The part of the screen to keep: the whole page with <see cref="AppScreenshotOptions.FullPage"/>, or the rectangle <see cref="AppScreenshotOptions.Clip"/> names.</param>
    /// <param name="cancellationToken">Cancels the capture.</param>
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    public Task<string> ScreenshotAsync(
        string? label = null,
        AppScreenshotOptions? options = null,
        CancellationToken cancellationToken = default
    ) => LifecycleOf("screen.screenshot").ScreenshotAsync(label, options, cancellationToken);

    /// <inheritdoc cref="ScreenshotAsync(string?, AppScreenshotOptions?, CancellationToken)"/>
    public Task<string> ScreenshotAsync(AppScreenshotOptions options, CancellationToken cancellationToken = default) =>
        ScreenshotAsync(null, options, cancellationToken);

    /// <summary>Captures an evidence screenshot of the viewport, as <see cref="ScreenshotAsync(string?, AppScreenshotOptions?, CancellationToken)"/> does.</summary>
    /// <param name="label">Names the step and joins the file name.</param>
    /// <param name="cancellationToken">Cancels the capture.</param>
    [System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
    public Task<string> ScreenshotAsync(string? label, CancellationToken cancellationToken) =>
        ScreenshotAsync(label, null, cancellationToken);

    /// <summary>
    /// Starts recording the screen, until <see cref="StopRecordingAsync"/>. One recording at a time, and none while the test's
    /// <c>video</c> records, since the engine has one recorder: set the test's video to <c>off</c>. A recording still running when the
    /// test ends is stopped and kept. Like the test's video, a recording masks nothing. Upstream's <c>screen.startRecording</c>.
    /// Throws <c>UNSUPPORTED_CAPABILITY</c> while the test's video records or when the engine records no video, and
    /// <c>INVALID_ARGUMENT</c> when another recording is running or its stop is still finishing.
    /// </summary>
    /// <param name="options">Names the file: <c>recordings/001-&lt;name&gt;.&lt;ext&gt;</c>.</param>
    /// <param name="cancellationToken">Cancels the start.</param>
    public Task StartRecordingAsync(RecordingOptions? options = null, CancellationToken cancellationToken = default) =>
        LifecycleOf("screen.startRecording").StartRecordingAsync(options, cancellationToken);

    /// <summary>
    /// Stops the recording and returns its videos, in play order: a file (absolute <c>Path</c>) under the attempt's <c>recordings/</c>,
    /// named <c>001-&lt;name&gt;.&lt;ext&gt;</c>, or a link when a hosted browser or device keeps the recording. There is one video, except on
    /// the web when the page was replaced while it recorded: then one per page. The step links each video in the trace. Never empty.
    /// Upstream's <c>screen.stopRecording</c>. Throws <c>INVALID_ARGUMENT</c> when no recording is running and <c>ACTION_FAILED</c> when nothing
    /// was shown while recording.
    /// </summary>
    /// <param name="cancellationToken">Cancels the stop.</param>
    public Task<IReadOnlyList<RecordedVideo>> StopRecordingAsync(CancellationToken cancellationToken = default) =>
        LifecycleOf("screen.stopRecording").StopRecordingAsync(cancellationToken);
}

/// <summary>A query that resolves against a fresh observation every time it is used.</summary>
public sealed class Locator
{
    private readonly Screen _screen;

    internal Locator(Screen screen, LocatorExpression query)
    {
        _screen = screen;
        Query = query;
    }

    internal LocatorExpression Query { get; }

    /// <summary>Keeps the matches whose own or descendants' name, text, or value contains <paramref name="hasText"/>, ignoring case.</summary>
    public Locator Filter(TextMatch hasText)
    {
        ArgumentNullException.ThrowIfNull(hasText);
        hasText.ThrowIfBlank(nameof(hasText));
        return new Locator(
            _screen,
            new LocatorExpression
            {
                Kind = "filter",
                Source = Query,
                HasText = hasText,
            }
        );
    }

    /// <summary>Keeps the matches with a descendant that <paramref name="has"/> matches. <paramref name="has"/> resolves inside each match.</summary>
    public Locator Filter(Locator has)
    {
        ArgumentNullException.ThrowIfNull(has);
        _screen.OwnLocator(has, "filter({ has })");
        return new Locator(
            _screen,
            new LocatorExpression
            {
                Kind = "filter",
                Source = Query,
                Has = has.Query,
            }
        );
    }

    /// <summary>
    /// Adds deterministic filters, upstream's <c>locator.filter({ hasText, hasNotText, has, hasNot })</c>. Every filter given must hold
    /// for a match. <c>hasText</c> and <c>hasNotText</c> are case-insensitive substrings of the match's own or descendants' name, text, or
    /// value, or a <see cref="System.Text.RegularExpressions.Regex"/> as written. <c>has</c> keeps a match whose subtree resolves the inner
    /// locator, and <c>hasNot</c> drops it. Both resolve inside each match. .NET-only: the named-argument form of upstream's options
    /// object, beside <see cref="Filter(TextMatch)"/> and <see cref="Filter(Locator)"/>.
    /// </summary>
    /// <exception cref="TestException"><c>INVALID_LOCATOR</c>: no filter is given, or the <c>has</c> or <c>hasNot</c> locator belongs to another screen or attempt.</exception>
    public Locator Filter(
        TextMatch? hasText = null,
        TextMatch? hasNotText = null,
        Locator? has = null,
        Locator? hasNot = null
    )
    {
        if (hasText is null && hasNotText is null && has is null && hasNot is null)
        {
            throw new TestException("INVALID_LOCATOR", "filter() requires hasText, hasNotText, has, and/or hasNot");
        }

        hasText?.ThrowIfBlank(nameof(hasText));
        if (has is not null)
        {
            _screen.OwnLocator(has, "filter({ has })");
        }

        if (hasNot is not null)
        {
            _screen.OwnLocator(hasNot, "filter({ hasNot })");
        }

        return new Locator(
            _screen,
            new LocatorExpression
            {
                Kind = "filter",
                Source = Query,
                HasText = hasText,
                HasNotText = hasNotText,
                Has = has?.Query,
                HasNot = hasNot?.Query,
            }
        );
    }

    /// <summary>
    /// Matches either locator, preserving document order without duplicate nodes. <c>a.Or(b)</c> stays strict: when both match
    /// different nodes, an action fails with <c>LOCATOR_AMBIGUOUS</c>, so add <see cref="First"/> if either will do. Both locators must come
    /// from the same screen and attempt. Upstream's <c>locator.or</c>.
    /// </summary>
    /// <exception cref="TestException"><c>INVALID_LOCATOR</c>: <paramref name="other"/> belongs to another screen or attempt.</exception>
    public Locator Or(Locator other)
    {
        ArgumentNullException.ThrowIfNull(other);
        _screen.OwnLocator(other, "or");
        return new Locator(
            _screen,
            new LocatorExpression
            {
                Kind = "union",
                Left = Query,
                Right = other.Query,
            }
        );
    }

    public Locator First() => Nth(0);

    public Locator Last() =>
        new(
            _screen,
            new LocatorExpression
            {
                Kind = "index",
                Source = Query,
                Index = LocatorExpression.LastIndex,
            }
        );

    public Locator Nth(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        return new Locator(
            _screen,
            new LocatorExpression
            {
                Kind = "index",
                Source = Query,
                Index = index,
            }
        );
    }

    /// <summary>Creates a role query among this locator's descendants.</summary>
    public Locator GetByRole(string role, TextMatch? name = null, bool exact = true) =>
        Scope(_screen.Root.GetByRole(role, name, exact));

    /// <summary>Creates a role query among this locator's descendants.</summary>
    public Locator GetByRole(string role, RoleOptions options) => Scope(_screen.Root.GetByRole(role, options));

    /// <summary>Creates a role query among this locator's descendants.</summary>
    public Locator GetByRole(string role, TextMatch name, RoleOptions options) =>
        Scope(_screen.Root.GetByRole(role, name, options));

    /// <summary>Creates a visible-text query among this locator's descendants.</summary>
    public Locator GetByText(TextMatch text, bool exact = true) => Scope(_screen.Root.GetByText(text, exact));

    /// <summary>Creates a visible-text query among this locator's descendants.</summary>
    public Locator GetByText(TextMatch text, TextMatchOptions options) => Scope(_screen.Root.GetByText(text, options));

    /// <summary>Creates a label query among this locator's descendants.</summary>
    public Locator GetByLabel(TextMatch label, bool exact = true) => Scope(_screen.Root.GetByLabel(label, exact));

    /// <summary>Creates a label query among this locator's descendants.</summary>
    public Locator GetByLabel(TextMatch label, TextMatchOptions options) =>
        Scope(_screen.Root.GetByLabel(label, options));

    /// <summary>Creates a test-id query among this locator's descendants.</summary>
    public Locator GetByTestId(TextMatch testId) => Scope(_screen.Root.GetByTestId(testId));

    /// <summary>Creates a test-id query among this locator's descendants.</summary>
    public Locator GetByTestId(TextMatch testId, TextMatchOptions options) =>
        Scope(_screen.Root.GetByTestId(testId, options));

    /// <summary>Creates a placeholder query among this locator's descendants.</summary>
    public Locator GetByPlaceholder(TextMatch placeholder, bool exact = true) =>
        Scope(_screen.Root.GetByPlaceholder(placeholder, exact));

    /// <summary>Creates a placeholder query among this locator's descendants.</summary>
    public Locator GetByPlaceholder(TextMatch placeholder, TextMatchOptions options) =>
        Scope(_screen.Root.GetByPlaceholder(placeholder, options));

    /// <summary>Creates a displayed-value query among this locator's descendants.</summary>
    public Locator GetByDisplayValue(TextMatch value, bool exact = true) =>
        Scope(_screen.Root.GetByDisplayValue(value, exact));

    /// <summary>Creates a displayed-value query among this locator's descendants.</summary>
    public Locator GetByDisplayValue(TextMatch value, TextMatchOptions options) =>
        Scope(_screen.Root.GetByDisplayValue(value, options));

    /// <summary>Taps the node, waiting for exactly one enabled match.</summary>
    public Task TapAsync(ActionOptions? options = null, CancellationToken cancellationToken = default) =>
        TapAsync(AsClick(options), cancellationToken);

    /// <summary>
    /// Taps the node. <see cref="ClickOptions.Modifiers"/> are held for the tap, on an engine that declares
    /// <see cref="EngineCapabilities.TapModifiers"/>; any other engine refuses them with <c>UNSUPPORTED_CAPABILITY</c> before the node is resolved.
    /// </summary>
    public Task TapAsync(ClickOptions? options, CancellationToken cancellationToken = default) =>
        TapWithAsync("tap", options, cancellationToken);

    /// <summary>
    /// Taps the node, or, with <see cref="TapOptions.Position"/>, the point of its box at that offset from its top-left corner, inside its border on a document platform: the node is scrolled
    /// into view when the engine can, its box is read, and the pointer is dispatched there with no other actionability check, except that
    /// on iOS the engine still refuses a point the soft keyboard covers, or may cover, with <c>ACTION_FAILED</c>. That needs the
    /// engine's <c>tap</c> pointer action. A node that never has a box fails with <c>LOCATOR_NOT_FOUND</c>, as <c>WaitForAsync</c> does.
    /// </summary>
    public Task TapAsync(TapOptions? options, CancellationToken cancellationToken = default) =>
        TapAsync((ClickOptions?)options, cancellationToken);

    /// <summary>
    /// Alias of <see cref="TapAsync(ActionOptions, CancellationToken)"/>, marked with <see cref="TapPointer.Mouse"/> so an engine that
    /// emulates a touchscreen sends a mouse click for it. Upstream's <c>click()</c>.
    /// </summary>
    public Task ClickAsync(ActionOptions? options = null, CancellationToken cancellationToken = default) =>
        ClickAsync(AsClick(options), cancellationToken);

    /// <summary>
    /// Alias of <see cref="TapAsync(ClickOptions, CancellationToken)"/>, marked with <see cref="TapPointer.Mouse"/> so an engine that
    /// emulates a touchscreen sends a mouse click for it.
    /// </summary>
    public Task ClickAsync(ClickOptions? options, CancellationToken cancellationToken = default) =>
        TapWithAsync("click", options, cancellationToken);

    /// <summary>Alias of <see cref="TapAsync(TapOptions, CancellationToken)"/>.</summary>
    public Task ClickAsync(TapOptions? options, CancellationToken cancellationToken = default) =>
        ClickAsync((ClickOptions?)options, cancellationToken);

    /// <summary>Double taps the node, waiting for exactly one enabled match.</summary>
    public Task DoubleTapAsync(ActionOptions? options = null, CancellationToken cancellationToken = default) =>
        DoubleTapAsync(AsClick(options), cancellationToken);

    /// <summary>Double taps the node. <see cref="ClickOptions.Modifiers"/> are held for both taps, as for <see cref="TapAsync(ClickOptions, CancellationToken)"/>.</summary>
    public Task DoubleTapAsync(ClickOptions? options, CancellationToken cancellationToken = default) =>
        ClickWithAsync(
            "doubleTap",
            static modifiers => new LocatorAction.DoubleTap(modifiers),
            options,
            cancellationToken
        );

    /// <summary>
    /// Alias of <see cref="DoubleTapAsync(ActionOptions, CancellationToken)"/>, marked with <see cref="TapPointer.Mouse"/> so an engine that
    /// emulates a touchscreen sends a mouse double-click for it. Upstream's <c>dblclick()</c>.
    /// </summary>
    public Task DblClickAsync(ActionOptions? options = null, CancellationToken cancellationToken = default) =>
        DblClickAsync(AsClick(options), cancellationToken);

    /// <summary>
    /// Alias of <see cref="DoubleTapAsync(ClickOptions, CancellationToken)"/>, marked with <see cref="TapPointer.Mouse"/> so an engine that
    /// emulates a touchscreen sends a mouse double-click for it.
    /// </summary>
    public Task DblClickAsync(ClickOptions? options, CancellationToken cancellationToken = default) =>
        ClickWithAsync(
            "dblclick",
            static modifiers => new LocatorAction.DoubleTap(modifiers, TapPointer.Mouse),
            options,
            cancellationToken
        );

    private static ClickOptions? AsClick(ActionOptions? options) =>
        options as ClickOptions ?? (options is null ? null : new ClickOptions { Timeout = options.Timeout });

    /// <summary>
    /// A right click on the node, or the platform's equivalent. <see cref="ClickOptions.Modifiers"/> are held for it, as for <see cref="TapAsync(ClickOptions, CancellationToken)"/>.
    /// An engine with no secondary tap (a device, the document engine) fails with <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    public Task SecondaryTapAsync(ClickOptions? options = null, CancellationToken cancellationToken = default) =>
        ClickWithAsync(
            "secondaryTap",
            static modifiers => new LocatorAction.SecondaryTap(modifiers),
            options,
            cancellationToken
        );

    /// <summary>
    /// Holds a press on the node for <see cref="LongPressOptions.Duration"/>, from 100 ms through 10 s; without one the engine holds its default.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The duration is not a whole number of milliseconds from 100 through 10000 (upstream's <c>INVALID_ARGUMENT</c>).</exception>
    public Task LongPressAsync(LongPressOptions? options = null, CancellationToken cancellationToken = default)
    {
        var duration = ValidateLongPress(options?.Duration);
        return ActAsync(new LocatorAction.LongPress(duration), options, cancellationToken);
    }

    /// <summary>Moves the pointer over the node.</summary>
    public Task HoverAsync(ActionOptions? options = null, CancellationToken cancellationToken = default) =>
        ActAsync(new LocatorAction.Hover(), options, cancellationToken);

    /// <summary>
    /// Drags the node onto <paramref name="target"/>. The drop target resolves inside the retry, so a target that changes under the
    /// drag is resolved again along with the source. If the drop target is in the page but hidden until the source is pressed, locate it with
    /// <c>GetByTestId()</c> or a web selector: a role query skips hidden elements, so the drag fails with <c>LOCATOR_NOT_FOUND</c> before the
    /// press. A target that the press adds to the page can't be found either way.
    /// </summary>
    /// <exception cref="TestException"><paramref name="target"/> is a locator of another screen (<c>INVALID_LOCATOR</c>).</exception>
    public Task DragToAsync(
        Locator target,
        ActionOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(target);
        _screen.OwnLocator(target, "dragTo");
        return ActAsync(
            "locator.dragTo",
            async (deadline, token) =>
            {
                try
                {
                    var drop = await target.ResolveExactlyOneAsync(deadline, token).ConfigureAwait(false);
                    return new LocatorAction.DragTo(drop.Ref);
                }
                catch (TestException cause)
                {
                    throw target.HintHiddenDropTarget(cause);
                }
            },
            options,
            null,
            null,
            cancellationToken
        );
    }

    /// <summary>
    /// Scrolls the node, or its nearest ancestor that scrolls along the edge's axis, to <paramref name="edge"/>, as far as it goes. See
    /// <see cref="Screen.ScrollToAsync(ScrollEdge, ActionOptions, CancellationToken)"/>. Upstream's <c>locator.scrollTo(edge)</c>.
    /// </summary>
    public Task ScrollToAsync(
        ScrollEdge edge,
        ActionOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        Screen.RequireScrollEdge(edge);
        return _screen.RunStepAsync(
            StepKind.Locator,
            "locator.scrollTo",
            Query.Describe() + " → " + LocatorEngine.EdgeName(edge),
            () => _screen.Engine.ScrollToAsync(Query, edge, options?.Timeout, _screen.Token(cancellationToken))
        );
    }

    /// <summary>
    /// Scrolls the node <see cref="SwipeOptions.Distance"/> of its extent along <see cref="SwipeOptions.Direction"/>, over
    /// <see cref="SwipeOptions.Duration"/> on a touch device. The viewport swipe is the screen's.
    /// </summary>
    public Task SwipeAsync(SwipeOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        var action = Swipe.Action(
            "swipe",
            options.Direction,
            options.Distance,
            options.Duration,
            Swipe.DefaultDistance,
            Swipe.DefaultDuration
        );
        return ActAsync(action, options, cancellationToken);
    }

    /// <summary>
    /// Sets the value of a text field. On the web, calling it on a checkbox or entering nonnumeric text in a number input fails with
    /// <c>ACTION_FAILED</c>. A null value, such as an unset environment variable, fails with <c>INVALID_ARGUMENT</c> before any action.
    /// </summary>
    public Task FillAsync(string value, ActionOptions? options = null, CancellationToken cancellationToken = default)
    {
        // Such as Environment.GetEnvironmentVariable("PASSWORD")! with no variable.
        if (value is null)
        {
            throw new TestException("INVALID_ARGUMENT", "fill takes a string or a Secret, got null");
        }

        return ActAsync(new LocatorAction.Fill(value), options, cancellationToken);
    }

    /// <summary>
    /// Fills a secret. The engine marks the value sensitive and never reports it. A secret whose value a provider computes is asked
    /// for it inside the step, before the node is looked for, and the value joins redaction before it is filled. A provider that returns less than
    /// six code points fails the step with <c>AUTH_CREDENTIAL_UNAVAILABLE</c> (a password) or <c>SECRET_UNAVAILABLE</c>.
    /// </summary>
    public Task FillAsync(Secret value, ActionOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.IsReference)
        {
            // A Secrets.Get handle for a name the config lacks fails here, at the fill, not at the lookup.
            try
            {
                value = value.Referent();
            }
            catch (Exception ex) when (ex is TestException or ConfigurationException)
            {
                return Task.FromException(ex);
            }
        }

        if (value.Provider is null)
        {
            _screen.MarkSecretFilled(value);
            return ActAsync(new LocatorAction.Fill(value.Value, Sensitive: true), options, cancellationToken);
        }

        return _screen.RunStepAsync(StepKind.Locator, "locator.fill", Query.Describe(), async () =>
        {
            _screen.Engine.CheckAction(new LocatorAction.Fill(string.Empty, Sensitive: true));
            var token = _screen.Token(cancellationToken);
            var resolved = await value.ResolveAsync(token).ConfigureAwait(false);
            // The handle stays the secret the attempt knows; the fresh value is only redacted, so a later agent step still asks the provider.
            _screen.MarkSecretFilled(value);
            _screen.RegisterSecretValue?.Invoke(resolved.Name, resolved.Value);
            var action = new LocatorAction.Fill(resolved.Value, Sensitive: true);
            await _screen
                .Engine.PerformAsync(Query, (_, _) => Task.FromResult<LocatorAction>(action), options?.Timeout, token)
                .ConfigureAwait(false);
        });
    }

    /// <summary>
    /// Focuses the input and types <paramref name="text"/>, so the app receives key events. Core composes it from the engine's
    /// <c>focus</c> action and its keyboard: with no <see cref="PressSequentiallyOptions.Delay"/> the whole text is one keyboard call, and with one
    /// each code point is its own call, with the delay waited between them. The whole call shares one <see cref="ActionOptions.Timeout"/>: a
    /// pause is cut at the deadline, no character is sent past it, and the call fails with <c>ACTION_FAILED</c> naming how many it typed. A target
    /// whose engine declares no keyboard, or does not declare <c>focus</c>, is refused with <c>UNSUPPORTED_CAPABILITY</c> before any node
    /// resolves. A secret is not typed as keystrokes; pass it to <see cref="FillAsync(Secret, ActionOptions, CancellationToken)"/>. On the
    /// web, a field that already has focus takes the text at its caret. An <c>email</c> or <c>number</c> input has no caret position to set,
    /// so the browser decides where the text goes.
    /// </summary>
    public Task PressSequentiallyAsync(
        string text,
        PressSequentiallyOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(text);
        if (options?.Delay is TimeSpan wait)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(wait, TimeSpan.Zero, nameof(options));
        }

        var chunks =
            text.Length == 0 ? []
            : options?.Delay is null ? new[] { text }
            : CodePoints(text);
        return _screen.RunStepAsync(StepKind.Locator, "locator.pressSequentially", Query.Describe(), () =>
            _screen.Engine.PressSequentiallyAsync(
                Query,
                chunks,
                options?.Delay ?? TimeSpan.Zero,
                options?.Timeout,
                _screen.Token(cancellationToken)
            )
        );
    }

    /// <summary>The text split by code point, so a surrogate pair is one keystroke as it is in upstream's <c>[...text]</c>; a lone surrogate stands alone.</summary>
    private static string[] CodePoints(string text)
    {
        var points = new List<string>(text.Length);
        for (var index = 0; index < text.Length; index += points[^1].Length)
        {
            points.Add(char.IsSurrogatePair(text, index) ? text.Substring(index, 2) : text[index].ToString());
        }

        return [.. points];
    }

    /// <summary>
    /// Presses a key on the node: zero or more modifiers and one key, joined with <c>+</c>, as <see cref="KeyGrammar"/> lists them.
    /// <c>Shift++</c> presses <c>+</c>. On the web engine, a character that is not on a US keyboard (<c>é</c>, <c>中</c>) is pressed in
    /// Chromium only. The page gets the same <c>keydown</c>, <c>input</c>, and <c>keyup</c> as for any key, with an empty <c>code</c> and a
    /// <c>keyCode</c> of 0. In Firefox and WebKit it fails with <c>UNSUPPORTED_CAPABILITY</c>; enter it with <c>FillAsync</c> or
    /// <c>PressSequentiallyAsync</c>.
    /// </summary>
    public Task PressAsync(string key, ActionOptions? options = null, CancellationToken cancellationToken = default) =>
        ActAsync(new LocatorAction.Press(key), options, cancellationToken);

    /// <summary>
    /// Checks a checkbox, switch, or <c>role="radio"</c> with one click. On a device, give a toggle whose label or bounds change with its state
    /// a unique test id so its new state can be confirmed, and <c>TapAsync()</c> a toggle that asks for confirmation before it changes. It fails
    /// with <c>ACTION_FAILED</c> when the control's checked state did not change after the click or tap before the timeout. A device control that
    /// stood among lookalikes, or that the read after the tap cannot find, passes unconfirmed; only one found still in its old state fails, which
    /// includes a lookalike or a control with its test id that takes its place. On a device, a matched toggle that exposes no checked state fails
    /// with <c>UNSUPPORTED_CAPABILITY</c> before the tap, since it would flip blind.
    /// </summary>
    public Task CheckAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
    {
        return ActAsync(new LocatorAction.Check(), options, cancellationToken);
    }

    /// <summary>
    /// Unchecks a checkbox, switch, or <c>role="radio"</c> with one click. A checked radio button (on the web, a native one; on a device, any
    /// radio) fails with <c>ACTION_FAILED</c>: only another radio in its group clears it. It also fails with <c>ACTION_FAILED</c> when the
    /// control's checked state did not change after the click or tap before the timeout. A device control that stood among lookalikes, or that
    /// the read after the tap cannot find, passes unconfirmed; only one found still in its old state fails, which includes a lookalike or a
    /// control with its test id that takes its place. On a device, a matched toggle that exposes no checked state fails with
    /// <c>UNSUPPORTED_CAPABILITY</c> before the tap, since it would flip blind.
    /// </summary>
    public Task UncheckAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
    {
        return ActAsync(new LocatorAction.Uncheck(), options, cancellationToken);
    }

    /// <summary>Empties a text field. On the web, calling it on a checkbox fails with <c>ACTION_FAILED</c>.</summary>
    public Task ClearAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
    {
        return ActAsync(new LocatorAction.Clear(), options, cancellationToken);
    }

    /// <summary>Selects the option whose value or label is <paramref name="value"/>.</summary>
    public Task SelectOptionAsync(
        string value,
        ActionOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(value);
        return ActAsync(new LocatorAction.Select(value), options, cancellationToken);
    }

    /// <summary>
    /// Selects the option <paramref name="option"/> names by its label, its value, or its index. A select takes one option per call.
    /// </summary>
    /// <exception cref="TestException"><c>INVALID_ARGUMENT</c> when <paramref name="option"/> names none or more than one of the three, or an index below 0.</exception>
    public Task SelectOptionAsync(
        SelectOption option,
        ActionOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(option);
        option.Require();
        return ActAsync(new LocatorAction.Select(option), options, cancellationToken);
    }

    /// <summary>
    /// Sets the files of exactly one file input, or of a control that opens a file chooser; <paramref name="path"/> resolves from the project root.
    /// On the web it also takes a button that opens a file chooser. An empty list of paths clears the input and fires <c>input</c> and <c>change</c>. A button that opens none fails with <c>ACTION_FAILED</c>, caused by the engine's <c>NOT_ACTIONABLE</c>.
    /// </summary>
    /// <exception cref="TestException"><c>INVALID_ARGUMENT</c> on the web for a path that does not exist or sits under a directory the runner cannot search, before anything is clicked, or for several files given to an input without <c>multiple</c>.</exception>
    public Task SetInputFilesAsync(
        string path,
        ActionOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(path);
        return SetInputFilesAsync([path], options, cancellationToken);
    }

    /// <inheritdoc cref="SetInputFilesAsync(string, ActionOptions, CancellationToken)"/>
    /// <exception cref="ArgumentException"><paramref name="paths"/> has a blank entry (upstream's <c>INVALID_ARGUMENT</c>).</exception>
    /// <remarks>An empty collection expression binds here, not to the payload overload.</remarks>
    [OverloadResolutionPriority(1)]
    public Task SetInputFilesAsync(
        IEnumerable<string> paths,
        ActionOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(paths);
        var list = paths.ToList();
        if (list.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("setInputFiles paths must be non-empty strings", nameof(paths));
        }

        if (
            list.Count == 0
            && !_screen.Engine.Supports("setInputFiles")
            && _screen.Engine.Supports("setInputFilePayloads")
        )
        {
            return ActAsync(new LocatorAction.SetInputFilePayloads([]), options, cancellationToken);
        }

        var root = _screen.ProjectRoot;
        var resolved = list.Select(entry => root is null ? entry : Path.GetFullPath(entry, root)).ToList();
        return ActAsync(new LocatorAction.SetInputFiles(resolved), options, cancellationToken);
    }

    /// <summary>
    /// Sets the files of exactly one file input, or of a control that opens a file chooser, from memory: <paramref name="file"/> supplies its
    /// bytes. The combined size must be less than 50 MiB; pass a path for larger files. Web only: an engine that does not declare
    /// <c>setInputFilePayloads</c> fails with <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    /// <exception cref="TestException"><c>INVALID_ARGUMENT</c> for a blank name or a null MIME type or buffer, or payloads totaling 50 MiB or more.</exception>
    public Task SetInputFilesAsync(
        FilePayload file,
        ActionOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(file);
        return SetInputFilesAsync([file], options, cancellationToken);
    }

    /// <inheritdoc cref="SetInputFilesAsync(FilePayload, ActionOptions, CancellationToken)"/>
    /// <remarks>An empty list clears the input, as the paths overload does. Paths and payloads cannot be mixed: the types keep them apart.</remarks>
    public Task SetInputFilesAsync(
        IEnumerable<FilePayload> files,
        ActionOptions? options = null,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(files);
        var list = files.ToList();
        if (list.Count == 0)
        {
            // Upstream routes an empty list before payload handling: the paths overload picks the clearing action the engine declares.
            return SetInputFilesAsync(Array.Empty<string>(), options, cancellationToken);
        }

        foreach (var file in list)
        {
            if (file is null || string.IsNullOrWhiteSpace(file.Name) || file.MimeType is null || file.Buffer is null)
            {
                throw new TestException(
                    "INVALID_ARGUMENT",
                    "setInputFiles payloads require a non-empty name, a mimeType string, and a Buffer"
                );
            }
        }

        if (list.Sum(file => (long)file.Buffer.Length) >= 50 * 1024 * 1024)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                "Cannot set buffer larger than 50Mb, please write it to a file and pass its path instead."
            );
        }

        var snapshots = list.Select(file => file with { Buffer = (byte[])file.Buffer.Clone() }).ToList();
        return ActAsync(new LocatorAction.SetInputFilePayloads(snapshots), options, cancellationToken);
    }

    /// <summary>
    /// Focuses the node. On the web, a text field, textarea, or contenteditable element that did not have focus gets its caret at the end of
    /// its content. A focus handler on the page that selects the content still applies.
    /// </summary>
    public Task FocusAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
    {
        return ActAsync(new LocatorAction.Focus(), options, cancellationToken);
    }

    /// <summary>Removes focus from the matched node if it is focused.</summary>
    public Task BlurAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
    {
        return ActAsync(new LocatorAction.Blur(), options, cancellationToken);
    }

    public Task ScrollIntoViewAsync(ActionOptions? options = null, CancellationToken cancellationToken = default)
    {
        return ActAsync(new LocatorAction.ScrollIntoView(), options, cancellationToken);
    }

    /// <summary>
    /// Waits up to the action timeout for one match, then reads whitespace-normalized text once: the node's rendered text (<c>innerText</c> on the web), not its label. Null when the node has no text.
    /// Does not retry for a value and does not verify an earlier <c>act</c>. Fails with <c>POLICY_DENIED</c> on a secure field.
    /// </summary>
    public async Task<string?> TextContentAsync(CancellationToken cancellationToken = default)
    {
        var node = await ResolveReadableAsync(cancellationToken).ConfigureAwait(false);
        return node.Text is null ? null : TextRules.Normalize(node.Text);
    }

    /// <summary>
    /// Waits up to the action timeout for one match, then reads an input value once, the empty string for a field with none. Does not retry for a value and does not verify an earlier <c>act</c>. A checkbox or
    /// radio reads its value attribute, <c>on</c> when it has none, whatever its checked state. Fails with
    /// <c>POLICY_DENIED</c> on a secure field, and with <c>ACTION_FAILED</c> on a node with no value, such as a heading or a button.
    /// </summary>
    public async Task<string> InputValueAsync(CancellationToken cancellationToken = default)
    {
        var node = await ResolveReadableAsync(cancellationToken).ConfigureAwait(false);
        if (node.Value is not null)
        {
            return node.Value;
        }

        return Roles.IsValueControl(node)
            ? ""
            : throw new TestException(
                "ACTION_FAILED",
                $"Node is not an <input>, <textarea> or <select> element, or it labels a secure field whose value is withheld: {Query.Describe()}"
            );
    }

    /// <summary>Waits up to the action timeout for one match, then reads one platform attribute once, or null when the node does not have it. The name matches in any letter case, as an HTML attribute name does in a page: <c>GetAttributeAsync("tabIndex")</c> reads <c>tabindex</c>. A name the document keeps in mixed case, such as an SVG <c>viewBox</c>, has to be written that way. Reading <c>value</c> fails with <c>POLICY_DENIED</c> on a secure field.</summary>
    public async Task<string?> GetAttributeAsync(string name, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var node = LocatorEngine.ReadsFieldValue(name)
            ? await ResolveReadableAsync(cancellationToken).ConfigureAwait(false)
            : await _screen.Engine.ReadAsync(Query, _screen.Token(cancellationToken)).ConfigureAwait(false);
        return LocatorEngine.AttributeOf(node, name);
    }

    /// <summary>Reads current visibility: true when exactly one visible node matches. More than one match fails.</summary>
    public async Task<bool> IsVisibleAsync(CancellationToken cancellationToken = default)
    {
        return LocatorEngine.IsNodeVisible(
            await _screen.Engine.ReadNowAsync(Query, _screen.Token(cancellationToken)).ConfigureAwait(false)
        );
    }

    /// <summary>Reads current hidden or absent state, the negation of <see cref="IsVisibleAsync"/>.</summary>
    public async Task<bool> IsHiddenAsync(CancellationToken cancellationToken = default)
    {
        return !await IsVisibleAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Waits up to the action timeout for one match, then reads its enabled state once.</summary>
    public async Task<bool> IsEnabledAsync(CancellationToken cancellationToken = default)
    {
        var node = await _screen.Engine.ReadAsync(Query, _screen.Token(cancellationToken)).ConfigureAwait(false);
        return node.States?.Disabled is not true;
    }

    /// <summary>Waits up to the action timeout for one match, then reads its disabled state once, the negation of <see cref="IsEnabledAsync"/>.</summary>
    public async Task<bool> IsDisabledAsync(CancellationToken cancellationToken = default)
    {
        return !await IsEnabledAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Waits up to the action timeout for one match, then reads its checked state once. A checkable role with no state reported reads false. Fails with <c>ACTION_FAILED</c> on a node with no checked state, such as a button or a heading.</summary>
    public async Task<bool> IsCheckedAsync(CancellationToken cancellationToken = default)
    {
        var node = await _screen.Engine.ReadAsync(Query, _screen.Token(cancellationToken)).ConfigureAwait(false);
        return Roles.IsCheckable(node)
            ? node.States?.Checked is true
            : throw new TestException("ACTION_FAILED", $"Not a checkbox or radio button: {Query.Describe()}");
    }

    /// <summary>
    /// Waits up to the action timeout for one match, then reads its viewport-relative box once, or null when the node lays out no box
    /// (<c>display: none</c> on it or an ancestor, or any <c>display: contents</c> element) or the engine does not report one. On web, as
    /// in Playwright, the box of a stroked SVG shape includes its stroke, so a horizontal <c>&lt;line&gt;</c> with <c>stroke-width="12"</c> is 12
    /// pixels tall.
    /// </summary>
    public async Task<BoundingBox?> BoundingBoxAsync(CancellationToken cancellationToken = default)
    {
        var node = await _screen.Engine.ReadAsync(Query, _screen.Token(cancellationToken)).ConfigureAwait(false);
        return node.Rect;
    }

    /// <summary>
    /// Captures the one match as a PNG: the engine's screenshot of the screen, cut to the part of the match's box inside the viewport, at the
    /// screenshot's own pixel density. The match is scrolled into view when the engine can, and a capture taken while it or the viewport moved is
    /// taken again. The file is an attempt artifact under <c>screenshots/</c>, and the returned path is absolute. Upstream's <c>locator.screenshot</c>.
    /// Fails with <c>LOCATOR_NOT_FOUND</c> when the match never has pixels to capture, and <c>UNSUPPORTED_CAPABILITY</c> on an engine that keeps no screenshots.
    /// </summary>
    /// <param name="label">Names the step and joins the file name.</param>
    /// <param name="cancellationToken">Cancels the capture.</param>
    public async Task<string> ScreenshotAsync(string? label = null, CancellationToken cancellationToken = default)
    {
        var artifactsDir = _screen.ArtifactsDir
            ?? throw new EngineException(
                EngineErrorCodes.InvalidState,
                "screenshot outside an attempt: the locator has no artifact directory"
            );
        var path = "";
        await _screen
            .RunStepAsync(
                StepKind.Locator,
                "locator.screenshot",
                label is null ? Query.Describe() : Query.Describe() + " → " + _screen.Redact(label),
                async () =>
                {
                    // .NET-only hardening: the label joins the file name and the artifact path, so a secret spelled into it stops here.
                    var relative = await ElementScreenshots
                        .CaptureMatchAsync(
                            _screen.Engine,
                            artifactsDir,
                            Query,
                            label is null ? null : _screen.Redact(label),
                            _screen.Token(cancellationToken)
                        )
                        .ConfigureAwait(false);
                    _screen.AttachArtifact("screenshot", relative);
                    path = Path.GetFullPath(Path.Combine(artifactsDir, relative));
                }
            )
            .ConfigureAwait(false);
        return path;
    }

    /// <summary>Counts current matches without waiting.</summary>
    public async Task<int> CountAsync(CancellationToken cancellationToken = default)
    {
        var matches = await _screen
            .Engine.ReadAllNowAsync(Query, _screen.Token(cancellationToken))
            .ConfigureAwait(false);
        return matches.Count;
    }

    /// <summary>One <see cref="Nth"/> locator per current match, without waiting. Empty when nothing matches.</summary>
    public async Task<IReadOnlyList<Locator>> AllAsync(CancellationToken cancellationToken = default)
    {
        var count = await CountAsync(cancellationToken).ConfigureAwait(false);
        var locators = new List<Locator>(count);
        for (var i = 0; i < count; i++)
        {
            locators.Add(Nth(i));
        }

        return locators;
    }

    /// <summary>
    /// Reads the whitespace-normalized rendered text of every current match, without waiting. Empty when nothing matches.
    /// Fails with <c>POLICY_DENIED</c> when any match is a secure field.
    /// </summary>
    /// <remarks>
    /// Scope the read to the list or table you are checking: a single read covers the whole list only if all rows are present at once.
    /// Wait for the page to confirm that loading finished, such as <c>Screen.GetByText("Items loaded").WaitForAsync()</c>: this method does
    /// not wait, and a single read can miss rows in a paginated or virtualized list. Use list-form <c>ToHaveTextAsync([...])</c> when order
    /// matters; for a complete list of exact, normalized strings in any order, compare sorted copies with <see cref="ValueExpectation{T}.ToEqual(object?)"/>,
    /// so every occurrence counts.
    /// </remarks>
    public async Task<IReadOnlyList<string>> AllTextContentsAsync(CancellationToken cancellationToken = default)
    {
        var matches = await _screen
            .Engine.ReadAllNowAsync(Query, _screen.Token(cancellationToken))
            .ConfigureAwait(false);
        DenySecureRead(matches);
        return matches.Select(node => TextRules.Normalize(node.Text ?? "")).ToList();
    }

    /// <summary>
    /// Waits for <see cref="LocatorWaitForOptions.State"/>, <see cref="WaitForState.Visible"/> by default:
    /// <see cref="WaitForState.Attached"/> for one match, visible or not;
    /// <see cref="WaitForState.Detached"/> for none; <see cref="WaitForState.Hidden"/> for none
    /// or a hidden one. The timeout defaults to the action timeout and fails with <c>LOCATOR_NOT_FOUND</c>.
    /// More than one match fails at once. A pass verifies an earlier <c>act</c>.
    /// </summary>
    public Task WaitForAsync(LocatorWaitForOptions? options = null, CancellationToken cancellationToken = default) =>
        _screen.RunStepAsync(
            StepKind.Locator,
            "locator.waitFor",
            Query.Describe() + " → " + StateName(options?.State ?? WaitForState.Visible),
            () => WaitForCoreAsync(options, cancellationToken),
            verifies: true
        );

    private async Task WaitForCoreAsync(LocatorWaitForOptions? options, CancellationToken cancellationToken)
    {
        var state = options?.State ?? WaitForState.Visible;
        var token = _screen.Token(cancellationToken);
        var clock = _screen.Clock;
        var startedAt = clock.GetTimestamp();
        var deadline = _screen.Engine.DeadlineFor(options?.Timeout);
        var samples = new SampleHistory("waitFor", _screen.Redact);
        var absent = false;
        await samples
            .RecordAsync(_screen.Steps, token, () => Time.PollReadsAsync(
                    new PollReadsOptions
                    {
                        Deadline = deadline,
                        Reads = _screen.Reads(deadline),
                        Clock = clock,
                        Token = token,
                        Negated = false,
                        Interval = _screen.PollInterval,
                        Evaluate = async reads =>
                        {
                            // The states absence satisfies read a frame missing from the document as zero matches.
                            var matches = await ResolveAsync(
                                    token,
                                    includeHidden: true,
                                    reads,
                                    state is WaitForState.Detached or WaitForState.Hidden
                                        ? MissingFrame.Empty
                                        : MissingFrame.Wait
                                )
                                .ConfigureAwait(false);
                            if (matches.Count > 1)
                            {
                                throw await _screen
                                    .Engine.AmbiguousAsync(Query, matches.Count, token)
                                    .ConfigureAwait(false);
                            }

                            absent = matches.Count == 0;
                            samples.Add(
                                matches.Count == 0 ? "absent"
                                : LocatorEngine.IsNodeVisible(matches[0]) ? "visible"
                                : "hidden"
                            );
                            return state switch
                            {
                                WaitForState.Attached => matches.Count == 1,
                                WaitForState.Visible => matches.Count == 1 && LocatorEngine.IsNodeVisible(matches[0]),
                                WaitForState.Hidden => matches.Count == 0 || !LocatorEngine.IsNodeVisible(matches[0]),
                                _ => matches.Count == 0,
                            };
                        },
                        OnTimeoutAsync = async cause =>
                            ErrorRedaction.Failure(
                                "LOCATOR_NOT_FOUND",
                                TextRules.WithHint(
                                    "locator did not become " + StateName(state) + ": " + Query.Describe(),
                                    absent ? await _screen.Engine.MissHintAsync(token).ConfigureAwait(false) : ""
                                ),
                                cause,
                                _screen.Redact,
                                LocatorEngine.LocatorDetails(Query, clock.GetElapsedTime(startedAt))
                            ),
                    }
                ))
            .ConfigureAwait(false);
        _screen.NotifyVerified();
    }

    /// <summary>
    /// The nodes the locator matches now (upstream's <c>resolveOnce</c>, <see cref="LocatorEngine.ResolveOnceAsync"/>). A role query of an engine that
    /// resolves locators skips a hidden node unless <paramref name="includeHidden"/> asks for it. <paramref name="reads"/> bounds the retries and the budget
    /// of each read, and defaults to a window of the action timeout. <paramref name="missingFrame"/> says what a frame the engine reports missing means.
    /// </summary>
    internal Task<IReadOnlyList<SemanticNode>> ResolveAsync(
        CancellationToken cancellationToken,
        bool includeHidden = false,
        ReadWindow? reads = null,
        MissingFrame missingFrame = MissingFrame.Wait
    ) => _screen.Engine.ResolveOnceAsync(Query, cancellationToken, includeHidden, reads, missingFrame);

    internal Screen Screen => _screen;

    private Locator Scope(Locator query) => new(_screen, query.Query with { Parent = Query });

    /// <summary>
    /// Waits up to the action timeout for exactly one enabled match, then acts on it.
    /// More than one match fails at once.
    /// </summary>
    private Task ActAsync(LocatorAction action, ActionOptions? options, CancellationToken cancellationToken) =>
        ActAsync(
            "locator." + LocatorEngine.ApiName(action),
            (_, _) => Task.FromResult(action),
            options,
            null,
            () => _screen.Engine.CheckAction(action),
            cancellationToken
        );

    /// <summary>
    /// <see cref="ActAsync(LocatorAction, ActionOptions, CancellationToken)"/> for an action built once the node is found, with the step's
    /// label and a check that runs inside the step before the node is resolved.
    /// </summary>
    private Task ActAsync(
        string api,
        Func<Deadline, CancellationToken, Task<LocatorAction>> build,
        ActionOptions? options,
        string? label,
        Action? check,
        CancellationToken cancellationToken
    ) => _screen.RunStepAsync(StepKind.Locator, api, label ?? Query.Describe(), () =>
        {
            check?.Invoke();
            return _screen.Engine.PerformAsync(Query, build, options?.Timeout, _screen.Token(cancellationToken));
        });

    /// <summary>
    /// A tap, double tap, or secondary tap with the keys <see cref="ClickOptions.Modifiers"/> holds. The modifiers are validated at once; an
    /// engine that does not declare <see cref="EngineCapabilities.TapModifiers"/> refuses them inside the step, before the node is resolved.
    /// </summary>
    private Task ClickWithAsync(
        string api,
        Func<IReadOnlyList<KeyModifier>?, LocatorAction> make,
        ClickOptions? options,
        CancellationToken cancellationToken,
        long? times = null
    )
    {
        if (options is TapOptions { Position: not null })
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                api + " options has no key \"position\"; it takes timeout, modifiers"
            );
        }

        // Validation only: every capability is passed, so the engine's own check waits for the step (RequireClickModifiers below).
        var modifiers = ActionDispatcher.RequireClickModifiers(options, api, EngineCapabilities.TapModifiers);
        var label =
            times is null && modifiers is null
                ? null
                : Query.Describe()
                    + (times is null ? "" : " " + times.Value.ToString(CultureInfo.InvariantCulture) + " times")
                    + (modifiers is null ? "" : " with " + string.Join('+', modifiers));
        var action = make(modifiers);
        return ActAsync(
            "locator." + api,
            (_, _) => Task.FromResult(action),
            options,
            label,
            () =>
            {
                _screen.Engine.CheckAction(action);
                if (modifiers is not null)
                {
                    ActionDispatcher.RequireClickModifiers(options, api, _screen.Capabilities);
                }
            },
            cancellationToken
        );
    }

    /// <summary>
    /// One tap of the node: the platform's own, or, with a <see cref="TapOptions.Position"/>, the pointer dispatched at that offset of the node's box
    /// (upstream's <c>tapWith</c>). Modifiers are not held with a position yet.
    /// </summary>
    private Task TapWithAsync(string api, ClickOptions? options, CancellationToken cancellationToken)
    {
        // Validation only, as for the other taps: the capability check waits for the step.
        var held = ActionDispatcher.RequireClickModifiers(options, api, EngineCapabilities.TapModifiers);
        var count = RequireTapCount((options as TapOptions)?.Count, api);
        var pointer = api == "click" ? TapPointer.Mouse : (TapPointer?)null;
        if (options is not TapOptions { Position: { } position })
        {
            // Two taps are the doubleTap kind, so tap({ Count = 2 }) is DoubleTapAsync() on every engine; three or more are multiTap.
            return count switch
            {
                1 => ClickWithAsync(
                    api,
                    modifiers => new LocatorAction.Tap(modifiers, pointer),
                    options,
                    cancellationToken
                ),
                2 => ClickWithAsync(
                    api,
                    modifiers => new LocatorAction.DoubleTap(modifiers, pointer),
                    options,
                    cancellationToken,
                    count
                ),
                _ => ClickWithAsync(
                    api,
                    modifiers => new LocatorAction.MultiTap(count, modifiers, pointer),
                    options,
                    cancellationToken,
                    count
                ),
            };
        }

        if (count != 1)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                api + "() does not take count with a position yet; drop one of them"
            );
        }

        if (held is not null)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                api + "() does not take modifiers with a position yet; drop one of them"
            );
        }

        var offset = Screen.RequirePoint(position, api + " position");
        return _screen.RunStepAsync(
            StepKind.Locator,
            "locator." + api,
            Query.Describe() + " at " + Screen.DescribePoint(offset),
            () => PerformWithinAsync(offset, new PointerAction.Tap(pointer), options.Timeout, cancellationToken)
        );
    }

    /// <summary>A tap <c>count</c>: a positive integer, 1 when unset. Each engine keeps its own upper limit. Upstream's <c>requireTapCount</c>.</summary>
    private static long RequireTapCount(long? value, string api)
    {
        if (value is null)
        {
            return 1;
        }

        if (value < 1)
        {
            throw new TestException(
                "INVALID_ARGUMENT",
                api
                    + "() count must be a positive safe integer, got "
                    + value.Value.ToString(CultureInfo.InvariantCulture)
            );
        }

        return value.Value;
    }

    /// <summary>The hold of a long press: whole milliseconds from 100 through 10000, or null for the engine's default.</summary>
    private static TimeSpan? ValidateLongPress(TimeSpan? duration)
    {
        if (duration is not { } hold)
        {
            return null;
        }

        var milliseconds = hold.TotalMilliseconds;
        if (milliseconds != Math.Floor(milliseconds) || milliseconds < 100 || milliseconds > 10_000)
        {
            throw new ArgumentOutOfRangeException(
                nameof(duration),
                hold,
                "longPress duration must be an integer from 100 through 10000 milliseconds, got "
                    + milliseconds.ToString(System.Globalization.CultureInfo.InvariantCulture)
            );
        }

        return hold;
    }

    /// <summary>
    /// Scrolls this locator's node until <paramref name="target"/> is visible: the node itself swipes, so a scroll container pages
    /// without the pointer having to hover it first. Both locators must come from the same screen. Upstream's <c>locator.scrollUntilVisible</c>.
    /// </summary>
    public Task ScrollUntilVisibleAsync(
        Locator target,
        ScrollUntilVisibleOptions? options = null,
        CancellationToken cancellationToken = default
    ) => _screen.ScrollUntilVisibleAsync(target, options, this, cancellationToken);

    /// <summary>
    /// Performs one pointer action at an offset from the origin of exactly one match (<see cref="SemanticNode.Origin"/>, else its box's top-left corner): the node is scrolled into view when the engine
    /// can, then its box is read and the pointer dispatched at the point, with no node behind the gesture. The node has to be visible with a
    /// box within the deadline; one that never is fails as <c>LOCATOR_NOT_FOUND</c>, as <c>WaitForAsync</c> does. Upstream's <c>performWithin</c>.
    /// </summary>
    internal Task PerformWithinAsync(
        Point offset,
        PointerAction action,
        TimeSpan? timeout,
        CancellationToken cancellationToken
    ) => _screen.Engine.PerformWithinAsync(Query, offset, action, timeout, _screen.Token(cancellationToken));

    /// <summary>Performs one action on the one enabled match, waiting for it until <paramref name="deadline"/> (upstream's <c>performUntil</c>, <see cref="LocatorEngine.PerformUntilAsync"/>).</summary>
    internal Task PerformUntilAsync(LocatorAction action, Deadline deadline, CancellationToken token) =>
        _screen.Engine.PerformUntilAsync(Query, action, deadline, token);

    /// <summary>A secure field's text and value are withheld, so reading them is denied rather than read as empty.</summary>
    internal void DenySecureRead(IReadOnlyList<SemanticNode> nodes) =>
        LocatorEngine.DenySecureRead(nodes, Query.Describe());

    /// <summary>Returns the one match for a text or value read. A secure match fails with <c>POLICY_DENIED</c>.</summary>
    private async Task<SemanticNode> ResolveReadableAsync(CancellationToken cancellationToken)
    {
        var node = await _screen.Engine.ReadAsync(Query, _screen.Token(cancellationToken)).ConfigureAwait(false);
        DenySecureRead([node]);
        return node;
    }

    /// <summary>Returns the one match, or null when nothing matches. More than one match fails.</summary>
    internal Task<SemanticNode?> ResolveSingleAsync(
        CancellationToken token,
        ReadWindow? reads = null,
        MissingFrame missingFrame = MissingFrame.Wait
    ) => _screen.Engine.ResolveSingleAsync(Query, token, reads, missingFrame);

    /// <summary>
    /// Waits until <paramref name="deadline"/> for the one match. Upstream's <c>resolveExactlyOne</c>, which a drag uses for the node it drops on.
    /// </summary>
    internal Task<SemanticNode> ResolveExactlyOneAsync(Deadline deadline, CancellationToken token) =>
        _screen.Engine.ResolveExactlyOneAsync(Query, deadline, token);

    // A drop zone the press shows matches no role query before it: says how to locate one. Upstream's hintHiddenDropTarget.
    private E2EException HintHiddenDropTarget(TestException cause)
    {
        if (cause.Code != "LOCATOR_NOT_FOUND" || Query.ExpressionHints().Role is null)
        {
            return cause;
        }

        var message = TextRules.WithHint(
            cause.Message,
            "a role query never matches a hidden element, so locate a drop target that stays hidden until the source is pressed with getByTestId() or screen.locator()"
        );
        return cause.InnerException is { } inner
            ? new TestException(cause.Code, message, inner) { Details = cause.Details }
            : new TestException(cause.Code, message) { Details = cause.Details };
    }

    private static string StateName(WaitForState state) =>
        state switch
        {
            WaitForState.Attached => "attached",
            WaitForState.Detached => "detached",
            WaitForState.Hidden => "hidden",
            _ => "visible",
        };
}

/// <summary>Options for one locator action.</summary>
public class ActionOptions
{
    /// <summary>How long to wait for exactly one enabled match. Defaults to the configured action timeout. Zero sets no deadline of its own: the test timeout bounds it. A negative value is <c>INVALID_ARGUMENT</c>.</summary>
    public TimeSpan? Timeout { get; init; }
}

/// <summary>Options for <see cref="Locator.TapAsync(ClickOptions, CancellationToken)"/>, <see cref="Locator.DoubleTapAsync(ClickOptions, CancellationToken)"/>, and <see cref="Locator.SecondaryTapAsync"/>. Upstream's <c>ClickOptions</c>.</summary>
public class ClickOptions : ActionOptions
{
    /// <summary>
    /// Keys held for the click, as a Shift-click extends a selection. Distinct; an empty list holds nothing. Only an engine that declares
    /// <see cref="EngineCapabilities.TapModifiers"/> takes them.
    /// </summary>
    public IReadOnlyList<KeyModifier>? Modifiers { get; init; }
}

/// <summary>Options for <see cref="Locator.TapAsync(TapOptions, CancellationToken)"/> and <see cref="Locator.ClickAsync(TapOptions, CancellationToken)"/>. Upstream's <c>TapOptions</c>.</summary>
public class TapOptions : ClickOptions
{
    /// <summary>
    /// Where to tap, relative to the node's top-left corner, inside its border on a document platform. Without it the platform picks a point of the node, usually its center, behind
    /// its own actionability checks; with it the pointer is dispatched at that point once the node is in view and has a box, which needs
    /// the engine's <c>tap</c> pointer action. Not held with <see cref="ClickOptions.Modifiers"/> yet.
    /// </summary>
    public Point? Position { get; init; }

    /// <summary>
    /// How many taps in a row, a positive integer, default 1. <c>2</c> is the same as <c>DoubleTapAsync()</c>; 3 or more needs an engine that declares the
    /// <c>multiTap</c> action, <c>UNSUPPORTED_CAPABILITY</c> otherwise. A count above the engine's own limit (200 on the mobile engine) is also
    /// <c>UNSUPPORTED_CAPABILITY</c>. A count above 1 is not combined with <see cref="Position"/>.
    /// </summary>
    public long? Count { get; init; }
}

/// <summary>
/// Upstream's <c>ScreenCoordinate</c>: CSS pixels, or a percentage of the viewport's width (x) or height (y), <c>'0%'</c> through
/// <c>'100%'</c>. A <see cref="double"/> converts to pixels and a <see cref="string"/> such as <c>"50%"</c> to a percentage, which is checked
/// when the call runs, as upstream does.
/// </summary>
public readonly struct ScreenCoordinate : IEquatable<ScreenCoordinate>
{
    private ScreenCoordinate(double pixels, string? percentage)
    {
        Pixels = pixels;
        Percentage = percentage;
    }

    internal double Pixels { get; }

    internal string? Percentage { get; }

    /// <summary>CSS pixels.</summary>
    public static implicit operator ScreenCoordinate(double pixels) => new(pixels, null);

    /// <summary>A percentage of the viewport, <c>"50%"</c>.</summary>
    public static implicit operator ScreenCoordinate(string percentage)
    {
        ArgumentNullException.ThrowIfNull(percentage);
        return new(0, percentage);
    }

    /// <inheritdoc />
    public static bool operator ==(ScreenCoordinate left, ScreenCoordinate right) => left.Equals(right);

    /// <inheritdoc />
    public static bool operator !=(ScreenCoordinate left, ScreenCoordinate right) => !left.Equals(right);

    /// <inheritdoc />
    public bool Equals(ScreenCoordinate other) =>
        Pixels.Equals(other.Pixels) && string.Equals(Percentage, other.Percentage, StringComparison.Ordinal);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is ScreenCoordinate other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Pixels, Percentage);

    /// <summary>The coordinate as written: <c>12.5</c> or <c>50%</c>.</summary>
    public override string ToString() =>
        Percentage ?? Pixels.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// Upstream's <c>ScreenPoint</c>: a viewport point in pixels, percentages, or both, <c>new ScreenPoint("50%", 120)</c>. A <see cref="Point"/>
/// converts to one.
/// </summary>
public sealed record ScreenPoint(ScreenCoordinate X, ScreenCoordinate Y)
{
    /// <summary>A point in CSS pixels.</summary>
    public static implicit operator ScreenPoint(Point point) => new(point.X, point.Y);
}

/// <summary>Options for <see cref="Screen.SwipeAsync(SwipePathOptions, CancellationToken)"/>: a swipe along a path between two viewport points. Upstream's <c>SwipePathOptions</c>.</summary>
public sealed class SwipePathOptions
{
    /// <summary>Where the finger goes down.</summary>
    public required ScreenPoint From { get; init; }

    /// <summary>Where it lifts.</summary>
    public required ScreenPoint To { get; init; }

    /// <summary>How long the gesture takes: whole milliseconds from 16 through 10000. Without one the engine's default.</summary>
    public TimeSpan? Duration { get; init; }
}

/// <summary>Options for <see cref="Locator.LongPressAsync"/>.</summary>
public sealed class LongPressOptions : ActionOptions
{
    /// <summary>How long the press is held: whole milliseconds from 100 through 10000. Without one the engine holds its default.</summary>
    public TimeSpan? Duration { get; init; }
}

/// <summary>Options for <see cref="Locator.SwipeAsync"/> and <see cref="Screen.SwipeAsync(SwipeOptions, CancellationToken)"/>. Upstream's <c>SwipeOptions</c>.</summary>
public sealed class SwipeOptions : ActionOptions
{
    /// <summary>Which way the content moves into view, as for <see cref="ScrollDirection"/>.</summary>
    public required ScrollDirection Direction { get; init; }

    /// <summary>
    /// Fraction of the target box to scroll along <see cref="Direction"/>, above 0 and up to 1. On a locator the box is the node itself; on
    /// a screen the web and mobile engines target the scroll container under the screen's center. Defaults to 0.5.
    /// </summary>
    public double? Distance { get; init; }

    /// <summary>
    /// Duration of each touch drag: whole milliseconds from 16 through 10000. Wheel engines ignore it. Defaults to 400 ms.
    /// </summary>
    public TimeSpan? Duration { get; init; }
}

/// <summary>Options for <c>Screen.ScrollUntilVisibleAsync</c> and <c>Locator.ScrollUntilVisibleAsync</c>. Upstream's <c>ScrollUntilVisibleOptions</c>.</summary>
public sealed class ScrollUntilVisibleOptions
{
    internal static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Which way to scroll. Defaults to <see cref="ScrollDirection.Down"/>.</summary>
    public ScrollDirection? Direction { get; init; }

    /// <summary>Fraction of the scroll container to scroll per step, above 0 and up to 1. Defaults to 0.65.</summary>
    public double? Distance { get; init; }

    /// <summary>Duration of each touch drag: whole milliseconds from 16 through 10000. Wheel engines ignore it. Defaults to 800 ms.</summary>
    public TimeSpan? Duration { get; init; }

    /// <summary>How long to scroll before giving up, every swipe included. Defaults to 30 seconds.</summary>
    public TimeSpan? Timeout { get; init; }
}

/// <summary>Options for <see cref="Locator.PressSequentiallyAsync"/>.</summary>
public sealed class PressSequentiallyOptions : ActionOptions
{
    /// <summary>How long to wait between characters.</summary>
    public TimeSpan? Delay { get; init; }
}

/// <summary>The state <see cref="Locator.WaitForAsync"/> waits for.</summary>
public enum WaitForState
{
    /// <summary>Exactly one visible match.</summary>
    Visible,

    /// <summary>Exactly one match, visible or not.</summary>
    Attached,

    /// <summary>No match, visible or not.</summary>
    Detached,

    /// <summary>No visible match.</summary>
    Hidden,
}

/// <summary>Options for <see cref="Locator.WaitForAsync"/>.</summary>
public sealed class LocatorWaitForOptions
{
    public WaitForState State { get; init; } = WaitForState.Visible;

    /// <summary>How long to wait. Defaults to the configured action timeout. Zero sets no deadline of its own: the test timeout bounds it. A negative value is <c>INVALID_ARGUMENT</c>.</summary>
    public TimeSpan? Timeout { get; init; }
}

/// <summary>
/// The payload of a <c>custom</c> locator node (upstream's <c>CustomLocatorExpression.value</c>, a <c>JsonValue</c>): JSON that core never reads.
/// .NET-only wrapper: a <see cref="JsonNode"/> compares by reference, and a <see cref="LocatorExpression"/> compares by value, so this compares
/// the JSON it holds.
/// </summary>
public sealed class CustomLocatorValue : IEquatable<CustomLocatorValue>
{
    public CustomLocatorValue(JsonNode? json)
    {
        Json = json;
    }

    /// <summary>The JSON, or null for JSON <c>null</c>.</summary>
    public JsonNode? Json { get; }

    public static implicit operator CustomLocatorValue(string value) => new(JsonValue.Create(value));

    /// <summary>The value when it is a JSON string, else null.</summary>
    public string? AsString() => Json is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    public bool Equals(CustomLocatorValue? other) => other is not null && JsonNode.DeepEquals(Json, other.Json);

    public override bool Equals(object? obj) => obj is CustomLocatorValue other && Equals(other);

    public override int GetHashCode() => Json?.ToJsonString().GetHashCode(StringComparison.Ordinal) ?? 0;
}

/// <summary>
/// A locator expression. Query kinds (<c>role</c>, <c>text</c>, <c>label</c>,
/// <c>testid</c>, <c>placeholder</c>, <c>displayValue</c>) search the
/// descendants of <see cref="Parent"/> when it is set. <c>filter</c> and
/// <c>index</c> narrow <see cref="Source"/>. <c>union</c> matches either
/// <see cref="Left"/> or <see cref="Right"/>, each node once, in document order. <c>custom</c> is the open node an engine defines for what
/// the shared vocabulary has no word for: a platform selector, a query inside a nested document or a WebView. Core passes it to the
/// engine untouched and walks its <see cref="Source"/> and <see cref="Parent"/> (upstream's <c>scope</c>) for descriptions and absence checks.
/// </summary>
public sealed record LocatorExpression
{
    public const int LastIndex = -1;

    public LocatorExpression? Parent { get; init; }

    public LocatorExpression? Source { get; init; }

    public string Kind { get; init; } = "role";

    public string? Role { get; init; }

    /// <summary>The role query's name, or the value every other query kind matches.</summary>
    public TextMatch? Value { get; init; }

    public bool Exact { get; init; } = true;

    public bool Visible { get; init; }

    public bool? Checked { get; init; }

    public bool? Disabled { get; init; }

    public bool? Selected { get; init; }

    public bool? Expanded { get; init; }

    public bool? Pressed { get; init; }

    public int? Level { get; init; }

    public TextMatch? HasText { get; init; }

    /// <summary>
    /// Whether <see cref="HasText"/> must equal the text instead of being a case-insensitive substring of it, as upstream's text pattern
    /// carries its <c>exact</c>. <see cref="Locator.Filter(TextMatch)"/> builds a substring match (upstream's <c>{ exact: false }</c>), so
    /// it leaves this <c>false</c>. A <see cref="System.Text.RegularExpressions.Regex"/> ignores it. .NET-only: <see cref="TextMatch"/> holds no
    /// exactness of its own.
    /// </summary>
    public bool HasTextExact { get; init; }

    /// <summary>Upstream's <c>hasNotText</c>: drops a match whose subtree text matches. A case-insensitive substring unless <see cref="HasNotTextExact"/>.</summary>
    public TextMatch? HasNotText { get; init; }

    /// <summary>
    /// Whether <see cref="HasNotText"/> must equal the text instead of being a case-insensitive substring of it. .NET-only, as
    /// <see cref="HasTextExact"/> is: <see cref="TextMatch"/> holds no exactness of its own.
    /// </summary>
    public bool HasNotTextExact { get; init; }

    public LocatorExpression? Has { get; init; }

    /// <summary>Upstream's <c>hasNot</c>: drops a match whose subtree resolves the inner expression.</summary>
    public LocatorExpression? HasNot { get; init; }

    public int? Index { get; init; }

    public LocatorExpression? Left { get; init; }

    public LocatorExpression? Right { get; init; }

    /// <summary>The engine's name for a <c>custom</c> node's kind, such as <c>selector</c> or <c>frame</c>. Upstream's <c>CustomLocatorExpression.type</c>.</summary>
    public string? Type { get; init; }

    /// <summary>A <c>custom</c> node's payload, as JSON. Core never reads it. Upstream's <c>CustomLocatorExpression.value</c>.</summary>
    public CustomLocatorValue? CustomValue { get; init; }

    /// <summary>
    /// Asks an engine that resolves over its tree to match hidden nodes too, which a role query otherwise skips. .NET-only: upstream's
    /// engines resolve with Playwright, which has no such switch. <c>toBeAttached</c> and <c>waitFor</c> set it on the expression they hand
    /// the engine; an engine that does not read it leaves it off.
    /// </summary>
    internal bool IncludeHidden { get; init; }

    /// <summary>The vocabulary role behind a <c>GetByRole</c> or <c>ToHaveRole</c> argument; a role is its own.</summary>
    internal static string CanonicalRole(string role) =>
        string.Equals(role, "img", StringComparison.Ordinal) ? "image" : role;

    internal static LocatorExpression ForRole(string role, TextMatch? name, RoleOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(role);
        if (options.Level is int level && (level < 1 || level > 6))
        {
            throw new ArgumentOutOfRangeException(nameof(options), level, "Level must be 1 through 6.");
        }

        return new LocatorExpression
        {
            Kind = "role",
            Role = CanonicalRole(role),
            Value = name,
            Exact = options.Exact,
            Visible = options.Visible,
            Checked = options.Checked,
            Disabled = options.Disabled,
            Selected = options.Selected,
            Expanded = options.Expanded,
            Pressed = options.Pressed,
            Level = options.Level,
        };
    }

    internal static LocatorExpression For(string kind, TextMatch value, TextMatchOptions options, string paramName)
    {
        ArgumentNullException.ThrowIfNull(value, paramName);
        ArgumentNullException.ThrowIfNull(options);
        value.ThrowIfBlank(paramName);
        return new LocatorExpression
        {
            Kind = kind,
            Value = value,
            Exact = options.Exact,
            Visible = options.Visible,
        };
    }

    /// <summary>
    /// What the locator asked for, as an error reports it (upstream's <c>expressionHints</c>): the role and name of a role query, a
    /// test id given as a string, or the text another query kind looks for. A filter or an index answers for the query under it. A
    /// selector has no hint to give.
    /// </summary>
    internal ErrorDetails ExpressionHints()
    {
        static string? PatternText(TextMatch? match) =>
            match is null ? null
            : match.Pattern is null ? match.Text
            : match.Pattern.ToString();
        switch (Kind)
        {
            case "union":
                return new ErrorDetails();
            case "filter" or "index":
                return Source!.ExpressionHints();
            case "role":
                return new ErrorDetails { Role = Role, Name = PatternText(Value) };
            case "testid":
                return new ErrorDetails { TestId = Value?.Pattern is null ? Value?.Text : null };
            case "custom":
                return Source is null ? new ErrorDetails() : Source.ExpressionHints();
            default:
                return new ErrorDetails { Name = PatternText(Value) };
        }
    }

    /// <summary>
    /// The prefixes of a filtered locator's chain, innermost first: the base and every <c>filter</c> or <c>index</c> step applied over it
    /// (upstream's <c>filterSpine</c>). Empty when the chain has no filter step, since a plain query or a custom node has no step a
    /// candidate count can explain. A union at the base counts once like any other base; the walk stops there and never descends into its
    /// two sides.
    /// </summary>
    internal IReadOnlyList<LocatorExpression> FilterSpine()
    {
        List<LocatorExpression> steps = [];
        var current = this;
        var filtered = false;
        while (current.Kind is "filter" or "index")
        {
            filtered |= current.Kind == "filter";
            steps.Add(current);
            current = current.Source!;
        }

        if (!filtered)
        {
            return [];
        }

        steps.Reverse();
        return [current, .. steps];
    }

    public string Describe()
    {
        switch (Kind)
        {
            case "union":
                return Left!.Describe() + ".or(" + Right!.Describe() + ")";
            case "filter":
            {
                var parts = new List<string>();
                if (HasText is not null)
                {
                    parts.Add("hasText: " + HasText + (HasTextExact ? ", exact" : ""));
                }

                if (HasNotText is not null)
                {
                    parts.Add("hasNotText: " + HasNotText + (HasNotTextExact ? ", exact" : ""));
                }

                if (Has is not null)
                {
                    parts.Add("has: " + Has.Describe());
                }

                if (HasNot is not null)
                {
                    parts.Add("hasNot: " + HasNot.Describe());
                }

                return Source!.Describe() + ".filter(" + string.Join(", ", parts) + ")";
            }
            case "custom":
                return DescribeCustom();
            case "index":
                return Source!.Describe()
                    + (
                        Index == LastIndex
                            ? ".last()"
                            : ".nth(" + Index!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")"
                    );
        }

        var visible = Visible ? ", visible: true" : "";
        var exact = Value is { Pattern: null } && !Exact ? ", exact: false" : "";
        var core = Kind switch
        {
            "role" => "getByRole(\""
                + Role
                + "\""
                + (Value is null ? "" : ", " + Value)
                + exact
                + RoleOptions()
                + visible
                + ")",
            "text" => "getByText(" + Value + exact + visible + ")",
            "label" => "getByLabel(" + Value + exact + visible + ")",
            "testid" => "getByTestId(" + Value + exact + visible + ")",
            "placeholder" => "getByPlaceholder(" + Value + exact + visible + ")",
            "displayValue" => "getByDisplayValue(" + Value + exact + visible + ")",
            _ => Kind,
        };
        return Parent is null ? core : Parent.Describe() + "." + core;
    }

    /// <summary>Characters of a custom node's JSON value a description shows.</summary>
    private const int MaxCustomValueChars = 200;

    private string DescribeCustom()
    {
        var scope = Parent is null ? "" : Parent.Describe() + " >> ";
        var source = Source is null ? "" : Source.Describe();
        // Each string redacted before JSON escapes it, then the whole, then cut: a secret cut first would no longer match, and its head would show.
        var value = TextRules.Bound(ErrorRedaction.Redact(CustomValueJson(CustomValue?.Json)), MaxCustomValueChars);
        var tail = source == "" ? "" : " >> " + source;
        // The two a browser engine builds read as the calls that made them.
        if (Type == "selector" && CustomValue?.AsString() is not null)
        {
            return scope + "locator(" + value + ")" + tail;
        }

        if (Type == "frame" && CustomValue?.AsString() is not null && source != "")
        {
            return scope + "frameLocator(" + value + ") >> " + source;
        }

        return scope + "custom(" + System.Text.Json.JsonSerializer.Serialize(Type) + ", " + value + ")" + tail;
    }

    /// <summary>How deep a custom value is shown before the rest reads as a marker. Upstream's <c>MAX_CUSTOM_VALUE_DEPTH</c>.</summary>
    private const int MaxCustomValueDepth = 32;

    /// <summary>A custom value as JSON for a diagnostic, which never throws: a value JSON cannot hold reads as a marker.</summary>
    private static string CustomValueJson(JsonNode? value)
    {
        try
        {
            return RedactStrings(value, 0)?.ToJsonString() ?? "null";
        }
        catch (Exception ex)
            when (ex
                    is InvalidOperationException
                        or ArgumentException
                        or NotSupportedException
                        or System.Text.Json.JsonException
            )
        {
            return "\"[Unserializable]\"";
        }
    }

    /// <summary>
    /// A copy of <paramref name="value"/> with every string, keys included, passed through the diagnostic redactor. What is nested past
    /// <see cref="MaxCustomValueDepth"/> becomes a marker. Upstream's <c>redactStrings</c>.
    /// </summary>
    private static JsonNode? RedactStrings(JsonNode? value, int depth)
    {
        switch (value)
        {
            case null:
                return null;
            case JsonValue scalar when scalar.TryGetValue<string>(out var text):
                return JsonValue.Create(ErrorRedaction.Redact(text));
            case JsonObject or JsonArray when depth >= MaxCustomValueDepth:
                return JsonValue.Create("[Nested]");
            case JsonObject obj:
                var copy = new JsonObject();
                foreach (var property in obj)
                {
                    copy[ErrorRedaction.Redact(property.Key)] = RedactStrings(property.Value, depth + 1);
                }

                return copy;
            case JsonArray array:
                return new JsonArray(array.Select(item => RedactStrings(item, depth + 1)).ToArray());
            default:
                return value.DeepClone();
        }
    }

    private string RoleOptions()
    {
        var parts = new List<string>();
        void Add(string key, bool? state)
        {
            if (state is bool value)
            {
                parts.Add(key + ": " + (value ? "true" : "false"));
            }
        }

        Add("checked", Checked);
        Add("disabled", Disabled);
        Add("selected", Selected);
        Add("expanded", Expanded);
        Add("pressed", Pressed);
        if (Level is int level)
        {
            parts.Add("level: " + level.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return parts.Count == 0 ? "" : ", { " + string.Join(", ", parts) + " }";
    }
}

/// <summary>
/// The upstream reference locator semantics over a semantic tree. Role queries
/// never match a hidden node unless asked to; the other kinds keep hidden nodes
/// unless the query says <c>visible</c>, which always wins. Text and label queries answer with the innermost
/// match. A scope searches strict descendants of its matches.
/// </summary>
internal static class LocatorResolver
{
    /// <summary>
    /// Returns the nodes <paramref name="query"/> names. <paramref name="includeHidden"/>
    /// asks for every attached node, so role queries match hidden nodes too.
    /// A <c>visible</c> query never matches a hidden node.
    /// </summary>
    public static IReadOnlyList<SemanticNode> Resolve(
        Observation observation,
        LocatorExpression query,
        bool includeHidden = false
    )
    {
        if (IsSingleQuery(query))
        {
            return QueryTree(query, observation.Roots, includeHidden, false, null, null);
        }

        var tree = new TreeIndex(observation.Roots);
        return Resolve(query, tree.Whole, tree, includeHidden);
    }

    /// <summary>
    /// Resolves one expression over a bare tree, with <paramref name="custom"/> answering a <c>custom</c> node (upstream's
    /// <c>resolveExpression</c> with <c>options.custom</c>). Without it a custom node is <c>UNSUPPORTED_CAPABILITY</c>.
    /// </summary>
    internal static IReadOnlyList<SemanticNode> ResolveExpression(
        LocatorExpression query,
        IReadOnlyList<SemanticNode> nodes,
        CustomResolver? custom,
        bool textOnly = false,
        Func<SemanticNode, bool>? offTree = null,
        Func<SemanticNode, IReadOnlyList<string>?>? labels = null,
        Func<SemanticNode, bool>? mixed = null,
        Func<SemanticNode, bool>? roleHidden = null
    )
    {
        if (IsSingleQuery(query))
        {
            return QueryTree(query, nodes, query.IncludeHidden, textOnly, offTree, labels, mixed, roleHidden);
        }

        var tree = new TreeIndex(nodes, custom, textOnly, offTree, labels, mixed, roleHidden);
        return Resolve(query, tree.Whole, tree, query.IncludeHidden);
    }

    /// <summary>A query with no scope and no combinator: one walk answers it, with no index of every subtree for later lookups.</summary>
    private static bool IsSingleQuery(LocatorExpression query) =>
        query.Parent is null && query.Kind is not ("union" or "filter" or "index" or "custom");

    /// <summary>
    /// Resolves a single query in one walk. Upstream's <c>queryTree</c>. A text or label query keeps only the innermost matches, as
    /// <c>InnermostOnly</c> does: a match is dropped when a descendant in its own document also matched.
    /// </summary>
    private static List<SemanticNode> QueryTree(
        LocatorExpression query,
        IEnumerable<SemanticNode> roots,
        bool includeHidden,
        bool textOnly,
        Func<SemanticNode, bool>? offTree,
        Func<SemanticNode, IReadOnlyList<string>?>? labels,
        Func<SemanticNode, bool>? mixed = null,
        Func<SemanticNode, bool>? roleHidden = null
    )
    {
        var matchesQuery = CompileQueryMatcher(query, includeHidden, textOnly, offTree, labels, mixed, roleHidden);
        var matches = new List<SemanticNode>();
        void Collect(SemanticNode node)
        {
            if (matchesQuery(node))
            {
                matches.Add(node);
            }

            foreach (var child in node.Children ?? [])
            {
                Collect(child);
            }
        }

        foreach (var root in roots)
        {
            Collect(root);
        }

        var innermost = query.Kind == "text" || (query.Kind == "label" && labels is null);
        if (!innermost)
        {
            return matches;
        }

        if (query.Kind == "text")
        {
            matches = BoxedFirst(matches);
        }

        var matched = new HashSet<SemanticNode>(matches, ReferenceEqualityComparer.Instance);
        var contains = new Dictionary<SemanticNode, bool>(ReferenceEqualityComparer.Instance);

        // Whether a match sits below the node in its own document: a frame's children are another document's.
        bool HasMatchBelow(SemanticNode node)
        {
            if (contains.TryGetValue(node, out var known))
            {
                return known;
            }

            var found = false;
            foreach (var child in node.Children ?? [])
            {
                if (!EntersFrame(node, child) && (matched.Contains(child) || HasMatchBelow(child)))
                {
                    found = true;
                    break;
                }
            }

            contains[node] = found;
            return found;
        }

        return matches
            .Where(node => (node.Children ?? []).Any(child => EntersFrame(node, child)) || !HasMatchBelow(node))
            .ToList();
    }

    /// <summary>Every node of the trees, each before its children, in document order.</summary>
    public static IEnumerable<SemanticNode> Walk(IEnumerable<SemanticNode> roots)
    {
        foreach (var root in roots)
        {
            yield return root;
            foreach (var child in Walk(root.Children ?? []))
            {
                yield return child;
            }
        }
    }

    /// <summary>
    /// Resolves <paramref name="query"/> among the candidates <paramref name="within"/>. The candidates are always one contiguous span:
    /// the whole tree, or the descendants of one <c>filter</c> match (a subtree within a span is a span).
    /// </summary>
    private static List<SemanticNode> Resolve(LocatorExpression query, Span within, TreeIndex tree, bool includeHidden)
    {
        switch (query.Kind)
        {
            case "union":
            {
                var left = Resolve(query.Left!, within, tree, includeHidden);
                var right = Resolve(query.Right!, within, tree, includeHidden);
                if (left.Count == 0 && right.Count == 0)
                {
                    return [];
                }

                var matches = new HashSet<SemanticNode>(ReferenceEqualityComparer.Instance);
                matches.UnionWith(left);
                matches.UnionWith(right);
                return tree.Candidates(within).Where(matches.Contains).ToList();
            }

            case "filter":
            {
                if (
                    (query.Has is not null && UsesDisplayValue(query.Has))
                    || (query.HasNot is not null && UsesDisplayValue(query.HasNot))
                )
                {
                    throw UnsupportedDisplayValue();
                }

                var source = Resolve(query.Source!, within, tree, includeHidden);
                var includeValue = !UsesDisplayValue(query.Source!);
                var hasText = query.HasText is null ? null : query.HasText.Compile(query.HasTextExact);
                var hasNotText = query.HasNotText is null ? null : query.HasNotText.Compile(query.HasNotTextExact);
                return source
                    .Where(node =>
                    {
                        if (hasText is not null && !SubtreeHasText(node, hasText, includeValue))
                        {
                            return false;
                        }

                        if (hasNotText is not null && SubtreeHasText(node, hasNotText, includeValue))
                        {
                            return false;
                        }

                        if (query.Has is null && query.HasNot is null)
                        {
                            return true;
                        }

                        var inside = tree.DescendantSpan(node, within);
                        if (query.Has is not null && Resolve(query.Has, inside, tree, includeHidden).Count == 0)
                        {
                            return false;
                        }

                        return query.HasNot is null || Resolve(query.HasNot, inside, tree, includeHidden).Count == 0;
                    })
                    .ToList();
            }

            case "index":
            {
                var source = Resolve(query.Source!, within, tree, includeHidden);
                var position = query.Index == LocatorExpression.LastIndex ? source.Count - 1 : query.Index!.Value;
                return position >= 0 && position < source.Count ? [source[position]] : [];
            }

            case "custom" when tree.Custom is { } custom:
            {
                // With a scope, the hook gets the descendants of the scope's matches in one call, even none, so it still reads the node.
                var scopeMatches = query.Parent is null ? null : Resolve(query.Parent, within, tree, includeHidden);
                var ranges = scopeMatches is null ? [within] : tree.DescendantSpans(scopeMatches, within);

                // Over each scope match's own descendants, not `within` or merged ranges, so an inner index picks per scope match even when scopes nest.
                IReadOnlyList<SemanticNode> ResolveInner(LocatorExpression inner)
                {
                    if (scopeMatches is null)
                    {
                        return Resolve(inner, within, tree, includeHidden);
                    }

                    var perScope = scopeMatches
                        .Select(match => tree.DescendantSpan(match, within))
                        .Where(span => span.Start < span.End)
                        .ToList();

                    // Resolve against an empty range when no scope descendants exist so unsupported nested selectors still fail loudly.
                    if (perScope.Count == 0)
                    {
                        return Resolve(inner, new Span(within.Start, within.Start, within.Limit), tree, includeHidden);
                    }

                    if (perScope.Count == 1)
                    {
                        return Resolve(inner, perScope[0], tree, includeHidden);
                    }

                    var found = perScope.SelectMany(span => Resolve(inner, span, tree, includeHidden)).ToList();
                    return tree.OrderedUnique(found, within);
                }

                return custom(query, ranges.SelectMany(tree.Candidates).ToList(), ResolveInner).ToList();
            }

            case "custom":
                throw new EngineException(
                    "UNSUPPORTED_CAPABILITY",
                    $"a custom locator of type {System.Text.Json.JsonSerializer.Serialize(query.Type)} needs the engine that made it, and this surface resolves none",
                    retryable: false
                );

            default:
            {
                if (query.Parent is not null && UsesDisplayValue(query.Parent))
                {
                    throw UnsupportedDisplayValue();
                }

                var scope = query.Parent is null ? null : Resolve(query.Parent, within, tree, includeHidden);
                var pool = scope is null ? [within] : tree.DescendantSpans(scope, within);
                var matches = new List<SemanticNode>();
                var matchesQuery = CompileQueryMatcher(
                    query,
                    includeHidden,
                    tree.TextOnly,
                    tree.OffTree,
                    tree.Labels,
                    tree.Mixed,
                    tree.RoleHidden
                );
                foreach (var span in pool)
                {
                    foreach (var node in tree.Candidates(span))
                    {
                        if (matchesQuery(node))
                        {
                            matches.Add(node);
                        }
                    }
                }

                // An element whose text is its own content is what a browser's scoped text query answers with.
                if (tree.TextOnly && query.Kind == "text" && scope is not null)
                {
                    var own = scope.Where(matchesQuery).ToList();
                    if (own.Count > 0)
                    {
                        var wanted = new HashSet<SemanticNode>(own.Concat(matches), ReferenceEqualityComparer.Instance);
                        matches = tree.Candidates(within).Where(wanted.Contains).ToList();
                    }
                }

                return query.Kind switch
                {
                    "text" => tree.InnermostOnly(BoxedFirst(matches)),
                    // A label query over a tree that knows its nodes' labels answers every node it labels, not the innermost.
                    "label" => tree.Labels is null ? tree.InnermostOnly(matches) : matches,
                    _ => matches,
                };
            }
        }
    }

    /// <summary>
    /// The matches with a box when there are any (a node that reports no <c>Rect</c> counts as boxed). Upstream's web tree lists no node that has no box, so a zero-sized control inside a shown
    /// label never stands in for the label as its innermost match; this tree lists such a node, so it is left out here instead.
    /// </summary>
    private static List<SemanticNode> BoxedFirst(List<SemanticNode> matches)
    {
        static bool Boxed(SemanticNode node) => node.Rect is not { Width: <= 0 } and not { Height: <= 0 };
        return matches.Any(Boxed) ? matches.Where(Boxed).ToList() : matches;
    }

    private static bool UsesDisplayValue(LocatorExpression query) =>
        query.Kind == "displayValue"
        || (query.Source is not null && UsesDisplayValue(query.Source))
        || (query.Parent is not null && UsesDisplayValue(query.Parent));

    private static EngineException UnsupportedDisplayValue() =>
        new(
            "UNSUPPORTED_CAPABILITY",
            "displayValue queries cannot scope child queries or serve as a has or hasNot filter in this engine"
        );

    /// <summary>
    /// Compiles one query to a test of one node, its text pattern compiled once per pass over the candidates rather than once per node.
    /// Upstream's <c>compileQueryMatcher</c>.
    /// </summary>
    private static Func<SemanticNode, bool> CompileQueryMatcher(
        LocatorExpression query,
        bool includeHidden,
        bool textOnly,
        Func<SemanticNode, bool>? offTree = null,
        Func<SemanticNode, IReadOnlyList<string>?>? labels = null,
        Func<SemanticNode, bool>? mixed = null,
        Func<SemanticNode, bool>? roleHidden = null
    )
    {
        // With roleHidden, it answers for a role query's hidden nodes in place of the node's own hidden state.
        var matches = CompileKindMatcher(query, includeHidden || roleHidden is not null, textOnly, labels, mixed);
        // A role query leaves out an off-tree node, as it leaves out a hidden one; every other kind still answers with it.
        if (query.Kind == "role" && offTree is not null)
        {
            var kind = matches;
            matches = node => kind(node) && !offTree(node);
        }

        if (query.Kind == "role" && roleHidden is not null && !includeHidden)
        {
            var kind = matches;
            matches = node => kind(node) && !roleHidden(node);
        }

        return query.Visible ? node => LocatorEngine.IsNodeVisible(node) && matches(node) : matches;
    }

    private static Func<SemanticNode, bool> CompileKindMatcher(
        LocatorExpression query,
        bool includeHidden,
        bool textOnly,
        Func<SemanticNode, IReadOnlyList<string>?>? labels = null,
        Func<SemanticNode, bool>? mixed = null
    )
    {
        var value = query.Value;
        var matcher = value is null ? null : value.Compile(query.Exact);
        var exactMatcher = value is null ? null : value.Compile(exact: true);
        switch (query.Kind)
        {
            case "role":
                return node => RoleMatches(node, query, matcher, includeHidden, mixed);
            case "text":
                return node => textOnly ? matcher!(node.Text) : TextQueryMatches(node, matcher!);
            case "label":
                // With the labels the reader found, a node is labelled by one of them; without, by its name.
                return labels is null
                    ? node => matcher!(node.Name)
                    : node => labels(node)?.Any(label => matcher!(label)) == true;
            case "testid":
                return node => exactMatcher!(node.TestId);
            case "placeholder":
                return node => matcher!(node.Attributes?.GetValueOrDefault("placeholder"));
            // A checkbox or radio carries a value it never shows (`on` by default), so it is no candidate.
            case "displayValue":
                return node => !IsCheckable(node) && matcher!(node.Value);
            default:
                return static _ => false;
        }
    }

    // An input whose type is checkbox or radio, as upstream's `input:not([type="checkbox" i]):not([type="radio" i])`.
    internal static bool IsCheckable(SemanticNode node) =>
        node.Attributes?.TryGetValue("type", out var type) is true
        && type is not null
        && (
            type.Equals("checkbox", StringComparison.OrdinalIgnoreCase)
            || type.Equals("radio", StringComparison.OrdinalIgnoreCase)
        );

    private static bool RoleMatches(
        SemanticNode node,
        LocatorExpression query,
        Func<string?, bool>? name,
        bool includeHidden,
        Func<SemanticNode, bool>? mixed = null
    )
    {
        if (
            node.Role is null
            || !string.Equals(node.Role, query.Role, StringComparison.OrdinalIgnoreCase)
            || (node.States?.Hidden is true && !includeHidden)
        )
        {
            return false;
        }

        if (name is not null && !name(node.Name))
        {
            return false;
        }

        // A mixed node is neither checked nor unchecked, nor pressed nor unpressed, as a browser's role selector reads it.
        if ((query.Checked is not null || query.Pressed is not null) && mixed?.Invoke(node) == true)
        {
            return false;
        }

        var states = node.States;
        return StateIs(query.Checked, states?.Checked)
            && StateIs(query.Disabled, states?.Disabled)
            && StateIs(query.Selected, states?.Selected)
            && StateIs(query.Expanded, states?.Expanded, true)
            && StateIs(query.Pressed, states?.Pressed)
            && (query.Level is null || node.Level == query.Level);
    }

    // A text query answers to the text a node shows (ExpressionResolution.ShownText): its name only when it shows nothing. The web engine
    // resolves its own text and label queries in Locate, as Playwright's text engine does.
    private static bool TextQueryMatches(SemanticNode node, Func<string?, bool> matches) =>
        matches(ExpressionResolution.ShownText(node));

    // A node answers to its accessible name or its text, so a hasText filter keeps a node a text query skips.
    private static bool HasText(SemanticNode node, Func<string?, bool> matches) =>
        matches(node.Name) || matches(node.Text);

    /// <summary>
    /// A missing state counts as false, except <c>expanded</c> (<paramref name="absentIsUnset"/>): a node that cannot expand is neither expanded
    /// nor collapsed, as a browser's role query reads it. Upstream's <c>roleState</c>.
    /// </summary>
    private static bool StateIs(bool? wanted, bool? actual, bool absentIsUnset = false) =>
        wanted is null || (actual is null ? !absentIsUnset && !wanted.Value : wanted.Value == actual.Value);

    /// <summary>
    /// Whether <paramref name="child"/> belongs to a nested document under <paramref name="parent"/>: its enclosing frame chain is longer
    /// (<c>FramePath</c>). A frame node's children are the nested document's nodes.
    /// </summary>
    private static bool EntersFrame(SemanticNode parent, SemanticNode child) =>
        (child.FramePath?.Count ?? 0) > (parent.FramePath?.Count ?? 0);

    /// <summary>
    /// Whether the node's own name, text, or value, or a descendant's, contains the text, ignoring case.
    /// <paramref name="includeValue"/> false leaves values out, as the text content of a display-value match has none.
    /// </summary>
    private static bool SubtreeHasText(SemanticNode node, Func<string?, bool> matches, bool includeValue)
    {
        if (HasText(node, matches) || (includeValue && matches(node.Value)))
        {
            return true;
        }

        foreach (var child in node.Children ?? [])
        {
            // A frame node's children are another document's, which an element's text does not include.
            if (!EntersFrame(node, child) && SubtreeHasText(child, matches, includeValue))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// A contiguous range <c>[Start, End)</c> of <see cref="TreeIndex"/> nodes. A node in it is a candidate unless it sits in a nested
    /// frame's document: its nearest frame ancestor has to be at or above <paramref name="Limit"/> (the index of the node the span
    /// is the descendants of), as a candidate under a nested frame is no descendant of a node above that frame.
    /// </summary>
    private readonly record struct Span(int Start, int End, int Limit);

    /// <summary>
    /// Every node of an observation in document (pre-order) order, with the index range of each node's subtree, so containment is an
    /// interval test rather than a walk up the parents.
    /// </summary>
    private sealed class TreeIndex
    {
        private readonly List<SemanticNode> _all = [];
        private readonly List<int> _ends = [];

        // The index of each node's nearest frame ancestor, or -1.
        private readonly List<int> _frameOwners = [];
        private readonly Dictionary<SemanticNode, int> _enters = new(ReferenceEqualityComparer.Instance);

        public TreeIndex(
            IEnumerable<SemanticNode> roots,
            CustomResolver? custom = null,
            bool textOnly = false,
            Func<SemanticNode, bool>? offTree = null,
            Func<SemanticNode, IReadOnlyList<string>?>? labels = null,
            Func<SemanticNode, bool>? mixed = null,
            Func<SemanticNode, bool>? roleHidden = null
        )
        {
            Custom = custom;
            Mixed = mixed;
            RoleHidden = roleHidden;
            TextOnly = textOnly;
            OffTree = offTree;
            Labels = labels;
            foreach (var root in roots)
            {
                Add(root, -1);
            }
        }

        /// <summary>Whether a <c>text</c> query reads the text alone (<see cref="TextQuery.Text"/>).</summary>
        public bool TextOnly { get; }

        /// <summary>Whether a node is out of the accessibility tree though it may render; null when no caller brought one.</summary>
        public Func<SemanticNode, bool>? OffTree { get; }

        /// <summary>Whether a role query leaves a node out as hidden; null when the node's own state says.</summary>
        public Func<SemanticNode, bool>? RoleHidden { get; }

        /// <summary>The labels the reader found for a node, which a <c>label</c> query matches; null when no caller brought them.</summary>
        public Func<SemanticNode, IReadOnlyList<string>?>? Labels { get; }

        /// <summary>Whether a node's <c>checked</c> or <c>pressed</c> state is mixed; null when no caller brought one.</summary>
        public Func<SemanticNode, bool>? Mixed { get; }

        /// <summary>Every node of the tree.</summary>
        public Span Whole => new(0, _all.Count, int.MaxValue);

        /// <summary>Answers a <c>custom</c> node among the candidates, or null when the caller brought no engine of its own.</summary>
        public CustomResolver? Custom { get; }

        /// <summary>The candidates of a span, in document order.</summary>
        public IEnumerable<SemanticNode> Candidates(Span span)
        {
            for (var index = span.Start; index < span.End; index++)
            {
                if (_frameOwners[index] <= span.Limit)
                {
                    yield return _all[index];
                }
            }
        }

        /// <summary>
        /// The nodes in document order, then any outside the tree (from a nested custom hook), each once in encounter order. Upstream's
        /// <c>orderedUnique</c>.
        /// </summary>
        public List<SemanticNode> OrderedUnique(IReadOnlyList<SemanticNode> nodes, Span within)
        {
            var wanted = new HashSet<SemanticNode>(nodes, ReferenceEqualityComparer.Instance);
            var ordered = Candidates(within).Where(wanted.Contains).ToList();
            var seen = new HashSet<SemanticNode>(ordered, ReferenceEqualityComparer.Instance);
            foreach (var node in nodes)
            {
                if (seen.Add(node))
                {
                    ordered.Add(node);
                }
            }

            return ordered;
        }

        /// <summary>
        /// The candidates in <paramref name="within"/> that are strict descendants of <paramref name="ancestor"/>. A node from outside the
        /// tree (a custom hook may answer one) has none.
        /// </summary>
        public Span DescendantSpan(SemanticNode ancestor, Span within)
        {
            if (!_enters.TryGetValue(ancestor, out var enter))
            {
                return new Span(within.End, within.End, within.Limit);
            }

            var start = Math.Max(within.Start, enter + 1);
            return new Span(start, Math.Max(start, Math.Min(within.End, _ends[enter])), Math.Min(within.Limit, enter));
        }

        /// <summary>
        /// The candidates in <paramref name="within"/> that are strict descendants of any of <paramref name="ancestors"/>, as disjoint spans
        /// in document order: nested and repeated ancestors merge, so each candidate is in one span at most.
        /// </summary>
        public List<Span> DescendantSpans(IReadOnlyCollection<SemanticNode> ancestors, Span within)
        {
            var spans = ancestors
                .Select(ancestor => DescendantSpan(ancestor, within))
                .Where(span => span.Start < span.End)
                .OrderBy(span => span.Start)
                .ThenByDescending(span => span.End)
                .ToList();
            var merged = new List<Span>();
            var open = new Stack<Span>();
            var cursor = 0;

            // Subtrees nest or are disjoint. Where one sits in another, its own limit rules, since it admits whatever the outer admits.
            void CloseUntil(int position)
            {
                while (open.Count > 0 && open.Peek().End <= position)
                {
                    var top = open.Pop();
                    if (cursor < top.End)
                    {
                        merged.Add(new Span(cursor, top.End, top.Limit));
                        cursor = top.End;
                    }
                }
            }

            foreach (var span in spans)
            {
                CloseUntil(span.Start);
                if (open.Count > 0 && cursor < span.Start)
                {
                    merged.Add(new Span(cursor, span.Start, open.Peek().Limit));
                }

                cursor = Math.Max(cursor, span.Start);
                open.Push(span);
            }

            CloseUntil(int.MaxValue);
            return merged;
        }

        /// <summary>
        /// Drops every match that contains another match. A container that repeats its child's text is not a second match. The matches
        /// are in document order with no repeats, so a match contains another when the first one in its subtree sits in the same document.
        /// </summary>
        public List<SemanticNode> InnermostOnly(List<SemanticNode> matches)
        {
            var result = new List<SemanticNode>();
            for (var index = 0; index < matches.Count; index++)
            {
                var node = matches[index];
                var enter = _enters[node];
                var contains = false;
                if (!(node.Children ?? []).Any(child => EntersFrame(node, child)))
                {
                    for (var next = index + 1; next < matches.Count; next++)
                    {
                        var other = _enters[matches[next]];
                        if (other >= _ends[enter])
                        {
                            break;
                        }

                        // A frame node's children are its own document's, so no match below one is contained by a node above it.
                        if (_frameOwners[other] <= enter)
                        {
                            contains = true;
                            break;
                        }
                    }
                }

                if (!contains)
                {
                    result.Add(node);
                }
            }

            return result;
        }

        private void Add(SemanticNode node, int frameOwner)
        {
            var enter = _all.Count;
            _all.Add(node);
            _ends.Add(enter);
            _frameOwners.Add(frameOwner);
            _enters[node] = enter;
            foreach (var child in node.Children ?? [])
            {
                Add(child, EntersFrame(node, child) ? enter : frameOwner);
            }

            _ends[enter] = _all.Count;
        }
    }
}
