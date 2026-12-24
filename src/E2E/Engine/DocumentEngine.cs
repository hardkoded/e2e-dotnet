// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.Internal;

namespace E2E.Engine;

/// <summary>
/// In-memory page engine for samples and tests that do not need a browser: a handle factory
/// built by <see cref="EngineManifest.DefineEngine"/>, its hooks delegating to the session one
/// attempt at a time holds over a <see cref="DocumentWorld"/>. Each open builds a fresh page from
/// the route mapped on the world. Actions mutate that page until the next open.
/// <c>app.back</c> rebuilds the previous route, <c>app.restart</c> drops the history and
/// <c>context.storage.clear</c> blanks the document, which the next open builds again. The document engine
/// has no browser, so the <see cref="Browser"/> fixture is unsupported. .NET-only holder name:
/// C# has no free functions, and a method cannot take the name of its namespace.
/// </summary>
public static class DocumentEngine
{
    /// <summary>The engine's name and platform label. Upstream's <c>name</c> and <c>platform</c>.</summary>
    public const string Name = "document";

    public const string EngineVersion = "1.0.0";

    internal static readonly string[] DocumentActionKinds =
    [
        "tap",
        "doubleTap",
        "fill",
        "clear",
        "press",
        "check",
        "uncheck",
        "focus",
        "scrollIntoView",
        "selectOption",
        "swipe",
    ];

    /// <summary>
    /// Creates one document engine over <paramref name="world"/>. The handle serves one attempt at a time: <c>StartAttempt</c>
    /// opens the attempt's session over the world, and its hooks answer from that session until <c>EndAttempt</c> ends it.
    /// </summary>
    public static EngineHandle Create(DocumentWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        var gate = new object();
        DocumentSession? session = null;
        var busy = false;
        var refused = 0;

        DocumentSession Require()
        {
            lock (gate)
            {
                return session ?? throw new EngineException("ENGINE_FAILURE", "the engine has no attempt started.");
            }
        }

        return EngineManifest.DefineEngine(
            new EngineSpec
            {
                Name = Name,
                AppIdentity = (_, _) => Name,
                Version = EngineVersion,
                Platform = Name,
                StartAttempt = context =>
                {
                    ArgumentNullException.ThrowIfNull(context);
                    // Ownership first: a start this handle refuses is counted before it throws, so its failure-path
                    // EndAttempt spends the refusal instead of clearing the live attempt's session. A cancelled signal
                    // is only read once this start owns the handle; it then fails with no session taken, and that same
                    // EndAttempt releases the ownership (the handle stays held until its end, as the runner calls it).
                    lock (gate)
                    {
                        if (busy)
                        {
                            refused++;
                            throw new EngineException(
                                "ENGINE_FAILURE",
                                "the previous attempt of this engine has not ended; it cannot start another."
                            );
                        }

                        busy = true;
                    }

                    context.Signal.ThrowIfCancellationRequested();

                    var created = new DocumentSession(
                        world,
                        context.Screen is { } sink
                            ? observation => sink(EngineHandleAdapter.ToSnapshot(observation, node => node.Ref.Id))
                            : null
                    );
                    lock (gate)
                    {
                        session = created;
                    }

                    return Task.CompletedTask;
                },
                EndAttempt = async context =>
                {
                    ArgumentNullException.ThrowIfNull(context);
                    lock (gate)
                    {
                        // The end of a start this handle refused: the attempt that holds the handle is not this one's to close.
                        if (refused > 0)
                        {
                            refused--;
                            return;
                        }
                    }

                    DocumentSession? ending;
                    lock (gate)
                    {
                        ending = session;
                        session = null;
                    }

                    try
                    {
                        if (ending is not null)
                        {
                            await ending.DisposeAsync().ConfigureAwait(false);
                        }
                    }
                    finally
                    {
                        lock (gate)
                        {
                            busy = false;
                        }
                    }
                },
                Observe = async (context, _) =>
                    EngineHandleAdapter.ToSnapshot(
                        await Require().ObserveAsync(context.Signal).ConfigureAwait(false),
                        node => node.Ref.Id
                    ),
                Locate = (expression, context) =>
                    Require().LocateAsync(expression, context.Timeout ?? Time.Unbounded, context.Signal),
                Perform = (nodeRef, action, context) =>
                {
                    // The screen root is no node of the page: a swipe of the viewport reaches the session as it is.
                    if (nodeRef.Id == EngineHandleAdapter.RootId)
                    {
                        return action switch
                        {
                            LocatorAction.Swipe swipe => Require().SwipeAsync(swipe, context.Signal),
                            LocatorAction.ScrollTo => Task.FromException(
                                new EngineException(
                                    "UNSUPPORTED_CAPABILITY",
                                    "scrollTo is not supported by this engine."
                                )
                            ),
                            _ => throw new EngineException(
                                "NODE_STALE",
                                "the screen root takes only a swipe or a scrollTo."
                            ),
                        };
                    }

                    return Require().PerformAsync(new SemanticNode(nodeRef), action, context, context.Signal);
                },
                Actions = DocumentActionKinds,
                Keyboard = new EngineKeyboardSpec
                {
                    Type = (text, replace, context) => Require().TypeTextAsync(text, replace, context.Signal),
                    Press = (key, context) => Require().PressAsync(key, context.Signal),
                },
                Session = new EngineSessionSpec
                {
                    Open = (url, context) => Require().OpenAsync(url, context.Signal),
                    Back = context => Require().BackAsync(context.Signal),
                    Restart = context => Require().RestartAsync(context.Signal),
                    Reset = context => Require().ClearStateAsync(context.Signal),
                },
            }
        );
    }

    internal sealed class DocumentSession : IEngineSession
    {
        private readonly DocumentWorld _world;
        private DocumentPage? _page;
        private DocumentElement? _focused;
        private Dictionary<string, DocumentElement> _refs = new(StringComparer.Ordinal);

        // Ids are minted by place on the page and stay stable while the page stands (the feed's change detection and
        // a replayed action read them across looks), qualified by the page's generation from the second page on, so
        // a ref of a page since replaced cannot land on the node that took its place on the new page.
        private int _pageGeneration;
        private readonly List<string> _history = [];

        private readonly Action<Observation>? _screen;

        public DocumentSession(DocumentWorld world, Action<Observation>? screen = null)
        {
            _world = world;
            _screen = screen;
        }

        public string Route => _history.Count > 0 ? _history[^1] : "/";

        public Task OpenAsync(string url, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Navigate(Routes.LocationOf(url));
            return Task.CompletedTask;
        }

        public Task SwipeAsync(LocatorAction.Swipe swipe, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var page = RequirePage();
            page.OnScroll?.Invoke(swipe.Direction);
            page.OnSwipe?.Invoke(swipe);
            return Task.CompletedTask;
        }

        public Task BackAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_history.Count > 1)
            {
                _history.RemoveAt(_history.Count - 1);
                Show(_world.Create(_history[^1]));
            }

            return Task.CompletedTask;
        }

        public Task RestartAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _history.Clear();
            Show(null);
            return Task.CompletedTask;
        }

        public Task ClearStateAsync(CancellationToken cancellationToken) => RestartAsync(cancellationToken);

        public Task<Observation> ObserveAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var page = RequirePage();
            var next = 1;
            var refs = new Dictionary<string, DocumentElement>(StringComparer.Ordinal);
            var roots = new List<SemanticNode>();
            foreach (var element in page.Roots)
            {
                roots.Add(ToNode(element, _pageGeneration, ref next, refs));
            }

            _refs = refs;
            return Task.FromResult(
                new Observation
                {
                    Route = Route,
                    Location = Route,
                    Roots = roots,
                    Viewport = DocumentViewport,
                }
            );
        }

        /// <summary>The viewport every document is laid out in, which an element's <see cref="DocumentElement.Rect"/> is measured against: the web engine's default.</summary>
        private static readonly TraceViewport DocumentViewport = new(1280, 720);

        /// <summary>The kinds the document takes. It has no pointer, so a secondary tap, a long press, a hover, and a drag are refused before the node is resolved.</summary>
        public IReadOnlyCollection<string> ActionKinds => DocumentEngine.DocumentActionKinds;

        /// <summary>Resolves a locator against the document as it is now, over the observation it takes. Upstream's <c>locate</c>. <paramref name="timeout"/> is not used: the document answers at once.</summary>
        public async Task<IReadOnlyList<SemanticNode>> LocateAsync(
            LocatorExpression expression,
            TimeSpan timeout,
            CancellationToken cancellationToken
        )
        {
            ArgumentNullException.ThrowIfNull(expression);
            var observation = await ObserveAsync(cancellationToken).ConfigureAwait(false);
            TraceFeed.Show(_screen, observation);
            return [.. LocatorResolver.Resolve(observation, expression, expression.IncludeHidden)];
        }

        // Upstream's document engine waits for the element within the operation's time, as a real engine's actionability does; the
        // locator engine no longer filters a disabled match itself.
        public async Task PerformAsync(
            SemanticNode node,
            LocatorAction action,
            OperationContext context,
            CancellationToken cancellationToken
        )
        {
            ArgumentNullException.ThrowIfNull(node);
            ArgumentNullException.ThrowIfNull(context);
            var element = ElementFor(node.Ref.Id);
            var wait = Stopwatch.StartNew();
            while (element.Disabled && wait.Elapsed < (context.Timeout ?? TimeSpan.FromSeconds(5)))
            {
                await Task.Delay(10, cancellationToken).ConfigureAwait(false);
            }

            await PerformAsync(node, action, cancellationToken).ConfigureAwait(false);
        }

        public Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(node);
            ArgumentNullException.ThrowIfNull(action);
            var element = ElementFor(node.Ref.Id);

            if (element.Disabled)
            {
                throw new EngineException("NOT_ACTIONABLE", $"{Describe(element)} is disabled.");
            }

            switch (action)
            {
                case LocatorAction.Tap:
                    Tap(element);
                    return element.NavigateTo is null
                        ? Task.CompletedTask
                        : OpenAsync(element.NavigateTo, cancellationToken);
                case LocatorAction.DoubleTap:
                    // A browser fires two clicks before dblclick. A link navigates on the first.
                    Tap(element);
                    if (element.NavigateTo is not null)
                    {
                        Navigate(Routes.LocationOf(element.NavigateTo));
                    }

                    Tap(element);
                    break;
                case LocatorAction.Fill fill:
                    RequireText(element);
                    element.Value = fill.Value;
                    element.OnFill?.Invoke(fill.Value);
                    _focused = element;
                    break;
                case LocatorAction.Press press:
                    _focused = element;
                    Activate(element, press.Key);
                    break;
                case LocatorAction.Select select:
                    element.Value = select.Text
                        ?? select.Option?.Label
                        ?? select.Option?.Value
                        ?? throw new EngineException(
                            "NOT_ACTIONABLE",
                            $"{Describe(element)} lists no options to select by index."
                        );
                    break;
                case LocatorAction.Check:
                    element.Checked = true;
                    element.OnTap?.Invoke();
                    break;
                case LocatorAction.Uncheck:
                    element.Checked = false;
                    break;
                case LocatorAction.Clear:
                    element.Value = "";
                    _focused = element;
                    break;
                case LocatorAction.Focus:
                    _focused = element;
                    break;
                case LocatorAction.ScrollIntoView:
                    // The document engine has no viewport; every node is already in view.
                    break;
                case LocatorAction.Swipe swipe:
                    element.OnScroll?.Invoke(swipe.Direction);
                    element.OnSwipe?.Invoke(swipe);
                    break;
                default:
                    throw new EngineException(
                        "UNSUPPORTED_CAPABILITY",
                        $"Document engine cannot perform {action.GetType().Name}."
                    );
            }

            return Task.CompletedTask;
        }

        public Task PressAsync(string key, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_focused is null)
            {
                throw new EngineException("NOT_ACTIONABLE", "Nothing has focus.");
            }

            Activate(_focused, key);
            return Task.CompletedTask;
        }

        /// <summary>Types into the focused element, which must take text; <paramref name="replace"/> clears its value first. Upstream's <c>keyboard.type</c>.</summary>
        public Task TypeTextAsync(string text, bool replace, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(text);
            cancellationToken.ThrowIfCancellationRequested();
            if (_focused is null)
            {
                throw new EngineException(
                    EngineErrorCodes.NotActionable,
                    "nothing that takes keystrokes has focus: the typed text would reach no field. Tap the field first, or type into a listed input by id."
                );
            }

            RequireText(_focused);
            _focused.Value = (replace ? "" : _focused.Value ?? "") + text;
            _focused.OnFill?.Invoke(_focused.Value);
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private static void RequireText(DocumentElement element)
        {
            if (element.Role != "textbox" && element.Role != "combobox" && element.Role != "searchbox")
            {
                throw new EngineException("NOT_ACTIONABLE", $"{Describe(element)} does not accept text.");
            }
        }

        private void Tap(DocumentElement element)
        {
            if (element.Role == "checkbox" && element.OnTap is null)
            {
                element.Checked = !element.Checked;
            }

            element.OnTap?.Invoke();
            if (element.Role == "textbox")
            {
                _focused = element;
            }
        }

        private void Activate(DocumentElement element, string key)
        {
            if (string.Equals(key, "Enter", StringComparison.Ordinal) && element.Role == "button")
            {
                element.OnTap?.Invoke();
                if (element.NavigateTo is not null)
                {
                    Navigate(Routes.LocationOf(element.NavigateTo));
                }
            }
        }

        private void Navigate(string path)
        {
            var page = _world.Create(path);
            _history.Add(path);
            Show(page);
        }

        private void Show(DocumentPage? page)
        {
            _page = page;
            _focused = null;
            _refs = new Dictionary<string, DocumentElement>(StringComparer.Ordinal);
            if (page is not null)
            {
                _pageGeneration++;
            }
        }

        /// <summary>
        /// The element <paramref name="id"/> names in the newest look. A ref of a page since replaced carries that
        /// page's generation and no look of the page now shown mints it, so it is stale, never the node that took
        /// its place on the new page.
        /// </summary>
        private DocumentElement ElementFor(string id)
        {
            if (_refs.TryGetValue(id, out var current))
            {
                return current;
            }

            throw new EngineException(EngineErrorCodes.NodeStale, $"node {id} is stale; re-resolve", retryable: true);
        }

        private DocumentPage RequirePage()
        {
            if (_page is null)
            {
                throw new EngineException("NOT_FOUND", "Open a route before reading the screen.");
            }

            return _page;
        }

        private static SemanticNode ToNode(
            DocumentElement element,
            int generation,
            ref int next,
            Dictionary<string, DocumentElement> refs
        )
        {
            // The first page's ids are the plain places the session always minted; a later page's carry its
            // generation, so a saved ref of an earlier page cannot resolve on this one.
            var id =
                generation <= 1
                    ? "e" + next.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    : generation.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + ".e"
                        + next.ToString(System.Globalization.CultureInfo.InvariantCulture);
            next++;
            refs[id] = element;
            var children = new List<SemanticNode>();
            foreach (var child in element.Children)
            {
                children.Add(ToNode(child, generation, ref next, refs));
            }

            var secure = element.Secure || element.InputPurpose == "password";
            var attributes = AttributesOf(element, secure);
            if (element.Placeholder is not null && !attributes.ContainsKey("placeholder"))
            {
                attributes["placeholder"] = element.Placeholder;
            }

            return new SemanticNode(
                new NodeRef(id, ""),
                element.Role,
                Cut(element.Name, ObservationLimits.Name),
                children,
                new SemanticNodeStates(
                    Secure: secure ? true : null,
                    Hidden: element.Hidden ? true : null,
                    Checked: element.Checked ? true : null,
                    Disabled: element.Disabled ? true : null,
                    Selected: element.Selected ? true : null,
                    Expanded: element.Expanded,
                    Pressed: element.Pressed,
                    Focused: element.Focused ? true : null
                ),
                Cut(element.Text, ObservationLimits.Text),
                secure ? null : element.Value,
                null,
                element.TestId,
                element.InputPurpose,
                element.Level,
                attributes,
                element.Rect
            );
        }

        private static Dictionary<string, string> AttributesOf(DocumentElement element, bool secure)
        {
            var attributes = new Dictionary<string, string>(element.Attributes, StringComparer.Ordinal);
            if (secure)
            {
                attributes.Remove("value");
            }

            return attributes;
        }

        private static string? Cut(string? value, int limit)
        {
            if (value is null || value.Length <= limit)
            {
                return value;
            }

            return value[..limit];
        }

        private static string Describe(DocumentElement element)
        {
            var role = element.Role ?? "node";
            return element.Name is null ? role : role + " \"" + element.Name + "\"";
        }
    }
}

/// <summary>
/// .NET-only (#3089): the document engine as an <see cref="IEngine"/>, for the harness paths that still take one
/// (<see cref="Launch.LaunchAsync(IEngine, LaunchOptions?, CancellationToken)"/>, and the session-level contract fakes in the tests).
/// The document engine itself is the handle <see cref="DocumentEngine.Create"/> builds; this adapter starts the same session over the
/// same world, so a launch drives the document exactly as a handle does. Removed with <see cref="IEngine"/> (#2341).
/// </summary>
internal sealed class DocumentEngineAdapter(DocumentWorld world) : IEngine
{
    public string Platform => DocumentEngine.Name;

    public string Version => DocumentEngine.EngineVersion;

    /// <inheritdoc/>
    public IReadOnlyCollection<string> ActionKinds => DocumentEngine.DocumentActionKinds;

    /// <summary>The document engine drives no app of a target's: one name for every process.</summary>
    public string AppIdentity(EngineAppDeclaration app, string projectRoot) => DocumentEngine.Name;

    public EngineCapabilities Capabilities =>
        EngineCapabilities.Observation
        | EngineCapabilities.Actions
        | EngineCapabilities.Location
        | EngineCapabilities.Keyboard
        | EngineCapabilities.Scroll
        | EngineCapabilities.History;

    public Task<IEngineSession> StartAsync(EngineStartOptions options, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IEngineSession session = new DocumentEngine.DocumentSession(world, options.Screen);
        return Task.FromResult(session);
    }
}

/// <summary>Routes a <see cref="DocumentEngine"/> can open. Each open builds a new page from the mapped factory.</summary>
public sealed class DocumentWorld
{
    private readonly Dictionary<string, Func<DocumentPage>> _routes = new(StringComparer.Ordinal);

    public DocumentWorld Map(string route, Action<DocumentPage> build)
    {
        ArgumentNullException.ThrowIfNull(build);
        var path = Routes.PathOf(route);
        _routes[path] = () =>
        {
            var page = new DocumentPage(path);
            build(page);
            return page;
        };
        return this;
    }

    internal DocumentPage Create(string route)
    {
        var path = Routes.PathOf(route);
        if (!_routes.TryGetValue(path, out var factory))
        {
            throw new EngineException("NOT_FOUND", $"No document route is mapped for '{path}'.");
        }

        return factory();
    }
}

/// <summary>One in-memory screen. Builder methods append controls in reading order.</summary>
public sealed class DocumentPage
{
    internal DocumentPage(string path)
    {
        Path = path;
    }

    public string Path { get; }

    /// <summary>Runs when the viewport scrolls, for a page that loads more as it is scrolled. The page has no viewport of its own.</summary>
    public Action<ScrollDirection>? OnScroll { get; set; }

    /// <summary>Runs when the viewport scrolls with the action's distance and duration, beside <see cref="OnScroll"/>. .NET-only: reads the gesture.</summary>
    public Action<LocatorAction.Swipe>? OnSwipe { get; set; }

    internal List<DocumentElement> Roots { get; } = [];

    public DocumentElement Heading(string name, int level = 1)
    {
        return Add(
            new DocumentElement
            {
                Role = "heading",
                Name = name,
                Level = level,
            }
        );
    }

    public DocumentElement Button(string name, Action? onTap = null)
    {
        return Add(
            new DocumentElement
            {
                Role = "button",
                Name = name,
                OnTap = onTap,
            }
        );
    }

    public DocumentElement Status(string name, bool hidden = false)
    {
        return Add(
            new DocumentElement
            {
                Role = "status",
                Name = name,
                Text = name,
                Hidden = hidden,
            }
        );
    }

    public DocumentElement Textbox(string name, string? value = null, bool secure = false)
    {
        return Add(
            new DocumentElement
            {
                Role = "textbox",
                Name = name,
                Value = value,
                Secure = secure,
                InputPurpose = secure ? "password" : null,
            }
        );
    }

    public DocumentElement Paragraph(string text)
    {
        return Add(new DocumentElement { Text = text });
    }

    public DocumentElement Link(string name, string route)
    {
        return Add(
            new DocumentElement
            {
                Role = "link",
                Name = name,
                NavigateTo = route,
            }
        );
    }

    public DocumentElement Checkbox(string name, bool isChecked = false)
    {
        return Add(
            new DocumentElement
            {
                Role = "checkbox",
                Name = name,
                Checked = isChecked,
            }
        );
    }

    public DocumentElement TestId(string testId, string? role = null, string? name = null)
    {
        return Add(
            new DocumentElement
            {
                Role = role,
                Name = name,
                TestId = testId,
            }
        );
    }

    private DocumentElement Add(DocumentElement element)
    {
        Roots.Add(element);
        return element;
    }
}

/// <summary>A mutable control on a <see cref="DocumentPage"/>.</summary>
public sealed class DocumentElement
{
    public string? Role { get; init; }

    public string? Name { get; set; }

    public string? Text { get; set; }

    public string? Value { get; set; }

    public string? TestId { get; init; }

    public string? Placeholder { get; init; }

    public string? InputPurpose { get; init; }

    public int? Level { get; init; }

    public bool Disabled { get; set; }

    public bool Checked { get; set; }

    public bool Hidden { get; set; }

    public bool Selected { get; set; }

    public bool Expanded { get; set; }

    public bool Pressed { get; set; }

    public bool Secure { get; set; }

    public bool Focused { get; set; }

    public string? NavigateTo { get; init; }

    /// <summary>Attributes <c>getAttribute</c> and <c>toHaveAttribute</c> read, such as <c>href</c> or <c>aria-label</c>.</summary>
    public Dictionary<string, string> Attributes { get; } = new(StringComparer.Ordinal);

    /// <summary>The box <c>boundingBox</c> reports. Null when the page does not lay it out.</summary>
    public BoundingBox? Rect { get; set; }

    public Action? OnTap { get; init; }

    public Action<string>? OnFill { get; init; }

    /// <summary>Runs when this element is scrolled with <see cref="LocatorAction.Swipe"/>.</summary>
    public Action<ScrollDirection>? OnScroll { get; set; }

    /// <summary>Runs when this element is scrolled with the action's distance and duration, beside <see cref="OnScroll"/>. .NET-only: reads the gesture.</summary>
    public Action<LocatorAction.Swipe>? OnSwipe { get; set; }

    public List<DocumentElement> Children { get; } = [];
}
