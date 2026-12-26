// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Diagnostics;
using E2E.Internal;

namespace E2E.Engine;

/// <summary>
/// In-memory page engine for samples and tests that do not need a browser: an <see cref="Engine{TWorkerData}"/> whose
/// worker opens a handle over a <see cref="DocumentWorld"/> for each attempt. Each open builds a fresh page from the
/// route mapped on the world. Actions mutate that page until the next open. <c>app.back</c> rebuilds the previous
/// route, <c>app.restart</c> drops the history and <c>context.storage.clear</c> blanks the document, which the next
/// open builds again. The document engine has no browser, so the <see cref="Browser"/> fixture is unsupported.
/// .NET-only: upstream has no document engine, so it follows the engine contract v2. .NET-only holder name: C# has no
/// free functions, and a method cannot take the name of its namespace.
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
    /// Creates one document engine over <paramref name="world"/>. Each handle its worker opens drives a session of its
    /// own over the world, so attempts and contexts beside each other share nothing.
    /// </summary>
    public static Engine<object> Create(DocumentWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return new Engine<object>
        {
            Name = Name,
            Version = EngineVersion,
            Platform = Name,
            AppIdentity = (_, _) => Name,
            Start = _ =>
            {
                var gate = new object();
                var disposed = false;
                var open = new List<EngineSessionHandle>();
                return Task.FromResult(
                    new EngineWorker
                    {
                        Open = opening =>
                        {
                            ArgumentNullException.ThrowIfNull(opening);
                            opening.Signal.ThrowIfCancellationRequested();
                            lock (gate)
                            {
                                if (disposed)
                                {
                                    throw new EngineException(
                                        "INVALID_STATE",
                                        "this document worker is disposed, so it opens no more contexts",
                                        retryable: false
                                    );
                                }

                                var handle = OpenHandle(world, opening);
                                open.Add(handle);
                                return Task.FromResult(handle);
                            }
                        },
                        Dispose = async options =>
                        {
                            EngineSessionHandle[] ending;
                            lock (gate)
                            {
                                disposed = true;
                                ending = [.. open];
                                open.Clear();
                            }

                            foreach (var handle in ending)
                            {
                                if (handle.Dispose is { } dispose)
                                {
                                    await dispose(options).ConfigureAwait(false);
                                }
                            }
                        },
                    }
                );
            },
        };
    }

    /// <summary>The handle one attempt drives: a <see cref="DocumentSession"/> of its own over the world, with the contract's members.</summary>
    private static EngineSessionHandle OpenHandle(DocumentWorld world, EngineOpenOptions open)
    {
        var documentSession = new DocumentSession(
            world,
            open.Traced && open.OnEvent is { } onEvent
                ? observation =>
                    onEvent(new EngineEvent.Snapshot(EngineHandleAdapter.ToSnapshot(observation, node => node.Ref.Id)))
                : null
        );
        var handle = new RevocableHandle<DocumentSession>(
            documentSession,
            () => documentSession.DisposeAsync().AsTask(),
            "document handle",
            open.AttemptId
        );
        DocumentSession Session() => handle.Value;
        OperationContext Operation(EngineCall call) => EngineHandleBridge.Operation(call, null, open.AttemptId);
        return new EngineSessionHandle
        {
            Observe = async (options, call) =>
                EngineHandleAdapter.ToSnapshot(await Session().ObserveAsync(call.Signal).ConfigureAwait(false), node =>
                    node.Ref.Id
                ),
            Locate = (expression, call) => Session().LocateAsync(expression, call.Timeout, call.Signal),
            Perform = (nodeRef, action, call) =>
            {
                // The screen root is no node of the page: a swipe of the viewport reaches the session as it is.
                if (nodeRef.Id == EngineHandleAdapter.RootId)
                {
                    return action switch
                    {
                        LocatorAction.Swipe swipe => Session().SwipeAsync(swipe, call.Signal),
                        LocatorAction.ScrollTo => Task.FromException(
                            new EngineException("UNSUPPORTED_CAPABILITY", "scrollTo is not supported by this engine.")
                        ),
                        _ => throw new EngineException(
                            "NODE_STALE",
                            "the screen root takes only a swipe or a scrollTo."
                        ),
                    };
                }

                return Session().PerformAsync(new SemanticNode(nodeRef), action, Operation(call), call.Signal);
            },
            Actions = new EngineActions { Kinds = DocumentActionKinds },
            Keyboard = new EngineKeyboard
            {
                Type = (options, call) => Session().TypeTextAsync(options.Text, options.Replace, call.Signal),
                Press = (options, call) =>
                    Session()
                        .PressAsync(
                            options.Modifiers is { Count: > 0 } modifiers
                                ? string.Join(
                                    '+',
                                    modifiers.Select(modifier => modifier.ToString()).Append(options.Key)
                                )
                                : options.Key,
                            call.Signal
                        ),
            },
            Navigate = (options, call) =>
            {
                E2E.Internal.Options.RejectUnknownOptions("screen.navigate", options.Options);
                return Session().OpenAsync(options.Url, call.Signal);
            },
            Back = call => Session().BackAsync(call.Signal),
            Restart = call => Session().RestartAsync(call.Signal),
            Reset = call => Session().ClearStateAsync(call.Signal),
            Dispose = _ => handle.DisposeAsync(),
        };
    }

    internal sealed class DocumentSession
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
