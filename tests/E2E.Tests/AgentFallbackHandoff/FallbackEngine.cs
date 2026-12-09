// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E.Tests.AgentFallbackHandoff;

/// <summary>
/// The tests' <c>defineEngine</c> (upstream's <c>agent-fallback-handoff.test.ts</c>): an engine whose looks, actions, and keyboard are the
/// test's own functions, so a test scripts a screen that loses its tree, a point a tap lands on, or an action that throws. Every
/// function is optional. A look with no <see cref="Observe"/> lists the one Save button.
/// </summary>
internal sealed class FallbackEngine
{
    private readonly NodeTable _nodes = new();
    private EngineHandle? _handle;

    // Built on first use: every script below is set by an initializer, which runs after the constructor.
    public EngineHandle Handle =>
        _handle ??= EngineManifest.DefineEngine(
            new EngineSpec
            {
                Name = "fixture",
                Version = "1",
                SpiVersion = EngineManifest.SpiVersion,
                Platform = "fixture",
                Observe = async (context, options) =>
                {
                    var observation = await ObserveCoreAsync(
                            options,
                            context.Timeout ?? global::E2E.Internal.Time.Unbounded,
                            context.Signal
                        )
                        .ConfigureAwait(false);
                    var snapshot = EngineHandleWrap.SnapshotOf(observation);
                    _nodes.Remember(snapshot);
                    return snapshot;
                },
                Locate = async (expression, context) =>
                {
                    if (Locate is { } locate)
                    {
                        var nodes = locate(expression);
                        _nodes.RememberLocated(nodes);
                        return nodes;
                    }

                    var observation = await ObserveCoreAsync(null, TimeSpan.FromSeconds(5), context.Signal)
                        .ConfigureAwait(false);
                    var resolved = E2E.LocatorResolver.Resolve(observation, expression, expression.IncludeHidden);
                    _nodes.RememberLocated(resolved);
                    return resolved;
                },
                Perform =
                    FilteredKinds().Length == 0
                        ? null
                        : (nodeRef, action, context) =>
                        {
                            if (nodeRef.Id == _nodes.RootId)
                            {
                                switch (action)
                                {
                                    case LocatorAction.Swipe swipe:
                                        Swipe?.Invoke(swipe.Direction);
                                        return Task.CompletedTask;
                                    case LocatorAction.ScrollTo:
                                        throw new EngineException(
                                            "UNSUPPORTED_CAPABILITY",
                                            "scrollTo is not supported by this engine."
                                        );
                                    default:
                                        throw new EngineException(
                                            "NODE_STALE",
                                            "the screen root takes only a swipe or a scrollTo."
                                        );
                                }
                            }

                            Perform?.Invoke(_nodes.Find(nodeRef) ?? new SemanticNode(nodeRef), action);
                            return Task.CompletedTask;
                        },
                Actions = FilteredKinds().Length == 0 ? null : FilteredKinds(),
                PerformAt =
                    PointerKinds.Count == 0
                        ? null
                        : (point, action, context) =>
                        {
                            PerformAt?.Invoke(point, action);
                            return Task.CompletedTask;
                        },
                PointerActions = PointerKinds.Count == 0 ? null : [.. PointerKinds],
                Keyboard = new EngineKeyboardSpec
                {
                    Type = (text, replace, context) =>
                    {
                        TypeText?.Invoke(text, replace);
                        return Task.CompletedTask;
                    },
                    Press = (key, context) => Task.CompletedTask,
                },
                Session = new EngineSessionSpec
                {
                    Open = (url, context) => Task.CompletedTask,
                    Back = context => Task.CompletedTask,
                    Restart = context => Task.CompletedTask,
                    Reset = context => Task.CompletedTask,
                },
                ViewportIntersection = ViewportIntersection is null
                    ? null
                    : (nodeRef, context) =>
                        Task.FromResult(
                            ViewportIntersection(
                                _nodes.Find(nodeRef)
                                    ?? throw new EngineException(
                                        "NODE_STALE",
                                        $"node {nodeRef.Id} is not in the current observation."
                                    )
                            )
                        ),
                Artifacts = new EngineArtifactsSpec
                {
                    Screenshot = (label, context, _) =>
                        Task.FromException<string>(
                            new EngineException(
                                "UNSUPPORTED_CAPABILITY",
                                "screenshots is not supported by this engine."
                            )
                        ),
                },
                StartAttempt = context =>
                {
                    context.Signal.ThrowIfCancellationRequested();
                    StartAttempt?.Invoke();
                    return Task.CompletedTask;
                },
            }
        );

    private string[] FilteredKinds() => [.. LocatorKinds.Where(kind => kind is not "setInputFiles")];

    /// <summary>The session a test that drives the engine session adapter directly starts on this engine.</summary>
    internal IEngineSession StartSession()
    {
        StartAttempt?.Invoke();
        return new Session(this);
    }

    private sealed class Session(FallbackEngine engine) : IEngineSession
    {
        public string Route => engine.Route;

        public IReadOnlyCollection<string> ActionKinds => engine.LocatorKinds;

        public IReadOnlyCollection<string> PointerActionKinds => engine.PointerKinds;

        public Task OpenAsync(string url, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<Observation> ObserveAsync(CancellationToken cancellationToken) =>
            engine.ObserveCoreAsync(null, TimeSpan.FromSeconds(5), cancellationToken);

        public Task<Observation> ObserveAsync(
            ObserveOptions? options,
            TimeSpan timeout,
            CancellationToken cancellationToken
        ) => engine.ObserveCoreAsync(options, timeout, cancellationToken);

        public bool MeasuresViewport => engine.ViewportIntersection is not null;

        public Task<E2E.Engine.ViewportIntersection> ViewportIntersectionAsync(
            SemanticNode node,
            OperationContext context,
            CancellationToken cancellationToken
        ) =>
            engine.ViewportIntersection is { } measure
                ? Task.FromResult(measure(node))
                : Task.FromException<E2E.Engine.ViewportIntersection>(new InvalidOperationException("cannot measure"));

        public async Task<IReadOnlyList<SemanticNode>> LocateAsync(
            LocatorExpression expression,
            TimeSpan timeout,
            CancellationToken cancellationToken
        ) =>
            [
                .. (
                    engine.Locate is { } locate
                        ? locate(expression)
                        : E2E.LocatorResolver.Resolve(
                            await engine
                                .ObserveCoreAsync(null, TimeSpan.FromSeconds(5), cancellationToken)
                                .ConfigureAwait(false),
                            expression,
                            expression.IncludeHidden
                        )
                ),
            ];

        public Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken)
        {
            engine.Perform?.Invoke(node, action);
            return Task.CompletedTask;
        }

        public Task PerformAtAsync(Point point, PointerAction action, CancellationToken cancellationToken)
        {
            engine.PerformAt?.Invoke(point, action);
            return Task.CompletedTask;
        }

        public Task TypeTextAsync(string text, bool replace, CancellationToken cancellationToken)
        {
            engine.TypeText?.Invoke(text, replace);
            return Task.CompletedTask;
        }

        public Task PressAsync(string key, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SwipeAsync(ScrollDirection direction, CancellationToken cancellationToken)
        {
            engine.Swipe?.Invoke(direction);
            return Task.CompletedTask;
        }

        public Task BackAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task RestartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task ClearStateAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<EngineScreenshot> ScreenshotAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new EngineScreenshot(FallbackFixtures.Shot(1), 1, 0));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private async Task<Observation> ObserveCoreAsync(
        ObserveOptions? options,
        TimeSpan timeout,
        CancellationToken cancellationToken
    )
    {
        var observation = Observe is { } observe
            ? await observe(options, timeout, cancellationToken).ConfigureAwait(false)
            : FallbackFixtures.TreeOf(FallbackFixtures.Save);

        // An engine that takes pixels answers a look that asks for them with its screenshot, unless the test's own look says otherwise.
        return
            options?.Pixels == true && observation is { TreeUnavailable: false, Pixels: null, MaskedRegionCount: null }
            ? observation.WithPixels(FallbackFixtures.Screenshot(1), null)
            : observation;
    }

    /// <summary>The engine's look: the observe options the agent asked for, the timeout it has left, and the token of the call.</summary>
    public Func<ObserveOptions?, TimeSpan, CancellationToken, Task<Observation>>? Observe { get; init; }

    /// <summary>Runs for a locator action on a node; a throw is the action's failure.</summary>
    public Action<SemanticNode, LocatorAction>? Perform { get; init; }

    /// <summary>Runs for a pointer action at a point; a throw is the action's failure.</summary>
    public Action<Point, PointerAction>? PerformAt { get; init; }

    /// <summary>Runs for the keyboard's type, with the text and whether it replaces the field.</summary>
    public Action<string, bool>? TypeText { get; init; }

    /// <summary>Runs for a viewport swipe; a throw is the action's failure.</summary>
    public Action<ScrollDirection>? Swipe { get; init; }

    /// <summary>Runs when an attempt starts (upstream's <c>startAttempt</c>).</summary>
    public Action? StartAttempt { get; init; }

    /// <summary>Resolves a locator to the nodes it names, without a look (upstream's <c>locate</c>). Unset, the session resolves it in core.</summary>
    public Func<LocatorExpression, IReadOnlyList<SemanticNode>>? Locate { get; init; }

    /// <summary>How much of a node is inside the viewport (upstream's <c>viewportIntersection</c>). Unset, the engine cannot measure; a throw is the measure's failure.</summary>
    public Func<SemanticNode, E2E.Engine.ViewportIntersection>? ViewportIntersection { get; init; }

    /// <summary>The locator action kinds the engine declares (upstream's <c>actions</c>).</summary>
    public IReadOnlyCollection<string> LocatorKinds { get; init; } = EngineActionKinds.Locator;

    /// <summary>The pointer action kinds the engine declares (upstream's <c>pointerActions</c>).</summary>
    public IReadOnlyCollection<string> PointerKinds { get; init; } = [];

    /// <summary>The route the session reports as its current page.</summary>
    public string Route { get; init; } = "/";
}

/// <summary>Screens and pixels the fallback tests build, as upstream's <c>pixelSnapshot</c> and its tree screens do.</summary>
internal static class FallbackFixtures
{
    /// <summary>The viewport every screen here reports, 2 by 2 CSS pixels.</summary>
    public static TraceViewport Viewport { get; } = new(2, 2);

    /// <summary>One button named Save, the node most screens here list.</summary>
    public static SemanticNode Save { get; } = new SemanticNode(new NodeRef("save", ""), Role: "button", Name: "Save");

    /// <summary>A tree look over the given nodes on the test viewport.</summary>
    public static Observation TreeOf(params SemanticNode[] nodes) => TreeAt("/", null, null, nodes);

    /// <summary>A look at a route, with the location the engine reports when it differs from the route, the pixels it takes (if any), and the nodes it lists.</summary>
    public static Observation TreeAt(
        string route,
        string? location,
        EngineScreenshot? pixels,
        params SemanticNode[] nodes
    ) =>
        new()
        {
            Route = route,
            Location = location,
            Roots = [.. (nodes).Select(n => n)],
            Viewport = Viewport,
            Pixels = pixels,
        };

    /// <summary>The engine keeps a viewport reference while exposing no semantic nodes: a look with pixels and no tree.</summary>
    public static Observation PixelSnapshot(byte value = 1) =>
        new()
        {
            Route = "fixture:result",
            Roots = [],
            Viewport = Viewport,
            TreeUnavailable = true,
            Pixels = Screenshot(value),
        };

    /// <summary>The screenshot of <see cref="PixelSnapshot"/>, with its masked regions counted as none.</summary>
    public static EngineScreenshot Screenshot(byte value) => new(Shot(value), 1, 0);

    /// <summary>A 2 by 2 PNG whose first byte is <paramref name="value"/>, so each capture differs from the one before it.</summary>
    public static byte[] Shot(byte value)
    {
        var data = new byte[2 * 2 * 4];
        for (var at = 0; at < data.Length; at += 4)
        {
            data[at] = value;
            data[at + 1] = 2;
            data[at + 2] = 3;
            data[at + 3] = 255;
        }

        return ImageOps.EncodePng(new RgbaImage(2, 2, data));
    }
}
