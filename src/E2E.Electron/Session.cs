// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Electron;

/// <summary>
/// One attempt's session with the Electron app, exposed to the runner as the contract's session. .NET-only adapter: upstream's engine hands the
/// harness the <c>ElectronSurface</c>'s methods through <c>defineEngine</c> (<c>observe</c>, <c>locate</c>, <c>perform</c>, <c>keyboard</c>,
/// <c>session.restart</c>, <c>artifacts.screenshot</c>), and the port's <see cref="IEngineSession"/> is that same set as one object. It holds no
/// state of its own: every call goes to its <see cref="ElectronSurface"/>.
/// </summary>
public sealed class ElectronSession : IEngineSession, IEngineFixtureHost
{
    private readonly ElectronEngineAdapter _engine;
    private readonly ElectronSurface _surface;
    private readonly TimeSpan _actionTimeout;
    private EngineFixtureContext? _fixtureContext;
    private Electron? _electron;
    private readonly List<CancellationTokenSource> _linked = [];
    private readonly string? _ownedArtifactsDir;
    private int _disposed;

    internal ElectronSession(
        ElectronEngineAdapter engine,
        ElectronSurface surface,
        TimeSpan actionTimeout,
        string? ownedArtifactsDir
    )
    {
        _engine = engine;
        _surface = surface;
        _actionTimeout = actionTimeout;
        _ownedArtifactsDir = ownedArtifactsDir;
    }

    /// <summary>The <c>electron</c> fixture of this session.</summary>
    internal Electron Electron => _electron ??= new Electron(_surface, () => _fixtureContext, _actionTimeout);

    /// <summary>The surface this session drives: the seam the engine's own tests read.</summary>
    internal ElectronSurface Surface => _surface;

    /// <summary>What the harness hands the electron fixture when the attempt starts: the context its steps record through.</summary>
    void IEngineFixtureHost.CreateFixtures(EngineFixtureContext context) => _fixtureContext = context;

    /// <inheritdoc />
    public string Route { get; private set; } = "";

    /// <inheritdoc />
    public IReadOnlyCollection<string> ActionKinds => _engine.ActionKinds;

    /// <inheritdoc />
    public IReadOnlyCollection<string> PointerActionKinds => _engine.PointerActionKinds;

    /// <inheritdoc />
    public bool MeasuresViewport => true;

    private OperationContext Operation(
        OperationContext context,
        TimeSpan? timeout,
        CancellationToken cancellationToken
    ) =>
        context with
        {
            Timeout = timeout ?? context.Timeout ?? _actionTimeout,
            Signal = Link(context.Signal, cancellationToken),
        };

    /// <summary>
    /// The signal of a call: the harness's and the caller's both end it. The source of a linked pair lives until the session ends, as the
    /// operation that carries its token outlives the call that built it.
    /// </summary>
    private CancellationToken Link(CancellationToken harness, CancellationToken caller)
    {
        if (!harness.CanBeCanceled || harness == caller)
        {
            return caller;
        }

        if (!caller.CanBeCanceled)
        {
            return harness;
        }

        var linked = CancellationTokenSource.CreateLinkedTokenSource(harness, caller);
        lock (_linked)
        {
            _linked.Add(linked);
        }

        return linked.Token;
    }

    private OperationContext Operation(OperationContext context, CancellationToken cancellationToken) =>
        Operation(context, null, cancellationToken);

    /// <summary>
    /// An Electron app has no URL: <c>app.open()</c> is the fresh launch of the target's app, which the runner serves with <c>restart</c>
    /// upstream and the port with <see cref="OpenAsync(string, CancellationToken)"/>.
    /// </summary>
    public Task OpenAsync(string url, CancellationToken cancellationToken) => RestartAsync(cancellationToken);

    /// <inheritdoc />
    public Task OpenAsync(string url, OperationContext context, CancellationToken cancellationToken) =>
        RestartAsync(context, cancellationToken);

    /// <inheritdoc />
    public Task RestartAsync(CancellationToken cancellationToken) =>
        RestartAsync(OperationContext.Agent, cancellationToken);

    /// <inheritdoc />
    public Task RestartAsync(OperationContext context, CancellationToken cancellationToken) =>
        _surface.RestartAsync(Operation(context, cancellationToken));

    /// <inheritdoc />
    public Task ClearStateAsync(CancellationToken cancellationToken) =>
        ClearStateAsync(OperationContext.Agent, cancellationToken);

    /// <inheritdoc />
    public Task ClearStateAsync(OperationContext context, CancellationToken cancellationToken) =>
        _surface.ResetAsync(Operation(context, cancellationToken));

    /// <inheritdoc />
    public Task<Observation> ObserveAsync(CancellationToken cancellationToken) =>
        ObserveAsync(null, _actionTimeout, OperationContext.Agent, cancellationToken);

    /// <inheritdoc />
    public Task<Observation> ObserveAsync(OperationContext context, CancellationToken cancellationToken) =>
        ObserveAsync(null, _actionTimeout, context, cancellationToken);

    /// <inheritdoc />
    public Task<Observation> ObserveAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        ObserveAsync(null, timeout, OperationContext.Agent, cancellationToken);

    /// <inheritdoc />
    public Task<Observation> ObserveAsync(
        TimeSpan timeout,
        OperationContext context,
        CancellationToken cancellationToken
    ) => ObserveAsync(null, timeout, context, cancellationToken);

    /// <inheritdoc />
    public Task<Observation> ObserveAsync(
        ObserveOptions? options,
        TimeSpan timeout,
        CancellationToken cancellationToken
    ) => ObserveAsync(options, timeout, OperationContext.Agent, cancellationToken);

    /// <inheritdoc />
    public async Task<Observation> ObserveAsync(
        ObserveOptions? options,
        TimeSpan timeout,
        OperationContext context,
        CancellationToken cancellationToken
    )
    {
        var snapshot = await _surface
            .ObserveAsync(Operation(context, timeout, cancellationToken), options)
            .ConfigureAwait(false);
        var observation = ToObservation(snapshot);
        Route = observation.Route;
        return observation;
    }

    /// <inheritdoc />
    public Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken) =>
        PerformAsync(node, action, OperationContext.Agent, cancellationToken);

    /// <inheritdoc />
    public Task PerformAsync(
        SemanticNode node,
        LocatorAction action,
        OperationContext context,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(node);
        return _surface.PerformAsync(node.Ref, action, Operation(context, cancellationToken));
    }

    /// <inheritdoc />
    public Task PerformAtAsync(Point point, PointerAction action, CancellationToken cancellationToken) =>
        PerformAtAsync(point, action, OperationContext.Agent, cancellationToken);

    /// <inheritdoc />
    public Task PerformAtAsync(
        Point point,
        PointerAction action,
        OperationContext context,
        CancellationToken cancellationToken
    ) => _surface.PerformAtAsync(point, action, Operation(context, cancellationToken));

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<string, string>> ReadStyleAsync(
        SemanticNode node,
        IReadOnlyList<string> properties,
        OperationContext context,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(node);
        return _surface.ReadStyleAsync(node.Ref, properties, Operation(context, cancellationToken));
    }

    /// <inheritdoc />
    public Task<ViewportIntersection> ViewportIntersectionAsync(
        SemanticNode node,
        OperationContext context,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(node);
        return _surface.ViewportIntersectionAsync(node.Ref, Operation(context, cancellationToken));
    }

    /// <inheritdoc />
    public Task PressAsync(string key, CancellationToken cancellationToken) =>
        PressAsync(key, OperationContext.Agent, cancellationToken);

    /// <inheritdoc />
    public Task PressAsync(string key, OperationContext context, CancellationToken cancellationToken) =>
        _surface.PressKeyAsync(key, Operation(context, cancellationToken));

    /// <inheritdoc />
    public Task TypeTextAsync(string text, bool replace, CancellationToken cancellationToken) =>
        TypeTextAsync(text, replace, OperationContext.Agent, cancellationToken);

    /// <inheritdoc />
    public Task TypeTextAsync(
        string text,
        bool replace,
        OperationContext context,
        CancellationToken cancellationToken
    ) => _surface.TypeTextAsync(text, replace, Operation(context, cancellationToken));

    /// <inheritdoc />
    public Task<IReadOnlyList<SemanticNode>> LocateAsync(
        LocatorExpression expression,
        TimeSpan timeout,
        CancellationToken cancellationToken
    ) => LocateAsync(expression, timeout, OperationContext.Test, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyList<SemanticNode>> LocateAsync(
        LocatorExpression expression,
        TimeSpan timeout,
        OperationContext context,
        CancellationToken cancellationToken
    ) => _surface.LocateAsync(expression, Operation(context, timeout, cancellationToken));

    /// <inheritdoc />
    public Task SwipeAsync(ScrollDirection direction, CancellationToken cancellationToken) =>
        SwipeAsync(direction, null, OperationContext.Agent, cancellationToken);

    /// <inheritdoc />
    public Task SwipeAsync(ScrollDirection direction, Momentum? momentum, CancellationToken cancellationToken) =>
        SwipeAsync(direction, momentum, OperationContext.Agent, cancellationToken);

    /// <summary>The window's swipe: upstream swipes the window root through <c>perform(root, swipe, operation)</c>.</summary>
    public Task SwipeAsync(
        ScrollDirection direction,
        Momentum? momentum,
        OperationContext context,
        CancellationToken cancellationToken
    ) =>
        _surface.PerformAsync(
            new NodeRef(Windows.RootId, ""),
            new LocatorAction.Swipe(direction, momentum),
            Operation(context, cancellationToken)
        );

    /// <inheritdoc />
    public Task BackAsync(CancellationToken cancellationToken) => BackAsync(OperationContext.Agent, cancellationToken);

    /// <inheritdoc />
    public Task BackAsync(OperationContext context, CancellationToken cancellationToken) =>
        _surface.BackAsync(Operation(context, cancellationToken));

    /// <inheritdoc />
    public Task<IReadOnlyList<EngineScreen>> ScreensAsync(
        OperationContext context,
        CancellationToken cancellationToken
    ) => _surface.ScreensAsync(Operation(context, cancellationToken));

    /// <inheritdoc />
    public Task ActivateScreenAsync(string id, OperationContext context, CancellationToken cancellationToken) =>
        _surface.ActivateWindowAsync(_surface.ScreenWindow(id), Operation(context, cancellationToken));

    /// <inheritdoc />
    public Task CloseScreenAsync(string id, OperationContext context, CancellationToken cancellationToken) =>
        _surface.CloseWindowAsync(_surface.ScreenWindow(id), Operation(context, cancellationToken));

    /// <inheritdoc />
    public Task SwitchTabAsync(int index, OperationContext context, CancellationToken cancellationToken) =>
        _surface.SwitchTabAsync(index, Operation(context, cancellationToken));

    /// <inheritdoc />
    public Task CloseTabAsync(int index, OperationContext context, CancellationToken cancellationToken) =>
        _surface.CloseTabAsync(index, Operation(context, cancellationToken));

    /// <inheritdoc />
    public Task<EngineScreenshot> ScreenshotAsync(CancellationToken cancellationToken) =>
        ScreenshotAsync(OperationContext.Test, cancellationToken);

    /// <inheritdoc />
    public Task<EngineScreenshot> ScreenshotAsync(OperationContext context, CancellationToken cancellationToken) =>
        PixelsAsync(Operation(context, cancellationToken));

    /// <inheritdoc />
    public Task<EngineScreenshot> ScreenshotAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        PixelsAsync(Operation(OperationContext.Test, timeout, cancellationToken));

    /// <inheritdoc />
    public Task<EngineScreenshot> ScreenshotAsync(
        TimeSpan timeout,
        OperationContext context,
        CancellationToken cancellationToken
    ) => PixelsAsync(Operation(context, timeout, cancellationToken));

    /// <summary>
    /// The window's pixels for <c>toHaveScreenshot</c>: an observation that asks for them, so the masks of secure fields are in them. .NET-only:
    /// upstream's engine has no separate capture, its harness reads <c>observe({ pixels: true })</c>.
    /// </summary>
    private async Task<EngineScreenshot> PixelsAsync(OperationContext operation)
    {
        var snapshot = await _surface
            .ObserveAsync(operation, new ObserveOptions { Pixels = true })
            .ConfigureAwait(false);
        return snapshot.Pixels is { } pixels
            ? new EngineScreenshot(pixels.Data, pixels.Scale, snapshot.MaskedRegionCount, pixels.Scroll)
            : throw new ConfigurationException(
                "POLICY_DENIED",
                "the window's pixels are withheld: its secure fields could not all be masked"
            );
    }

    /// <inheritdoc />
    public Task<string> ScreenshotArtifactAsync(string? label, CancellationToken cancellationToken) =>
        ScreenshotArtifactAsync(label, OperationContext.Test, cancellationToken);

    /// <inheritdoc />
    public Task<string> ScreenshotArtifactAsync(
        string? label,
        OperationContext context,
        CancellationToken cancellationToken
    ) => _surface.ScreenshotAsync(label, Operation(context, cancellationToken));

    /// <inheritdoc />
    public Task<string> ScreenshotArtifactAsync(string? label, TimeSpan timeout, CancellationToken cancellationToken) =>
        _surface.ScreenshotAsync(label, Operation(OperationContext.Test, timeout, cancellationToken));

    /// <inheritdoc />
    public Task<string> ScreenshotArtifactAsync(
        string? label,
        TimeSpan timeout,
        OperationContext context,
        CancellationToken cancellationToken
    ) => _surface.ScreenshotAsync(label, Operation(context, timeout, cancellationToken));

    /// <inheritdoc />
    public Task<string> ScreenshotArtifactAsync(
        string? label,
        EngineScreenshotOptions options,
        OperationContext context,
        CancellationToken cancellationToken
    ) => _surface.ScreenshotAsync(label, Operation(context, cancellationToken), options);

    /// <inheritdoc />
    public Task StartVideoAsync(CancellationToken cancellationToken) =>
        StartVideoAsync(OperationContext.Test, cancellationToken);

    /// <inheritdoc />
    public Task StartVideoAsync(OperationContext context, CancellationToken cancellationToken) =>
        _surface.StartVideoAsync(Operation(context, cancellationToken));

    /// <inheritdoc />
    public Task<IReadOnlyList<VideoSegment>> StopVideoAsync(CancellationToken cancellationToken) =>
        _surface.StopVideoAsync();

    /// <inheritdoc />
    public Task<IReadOnlyList<VideoSegment>> StopVideoAsync(
        OperationContext context,
        CancellationToken cancellationToken
    ) => _surface.StopVideoAsync();

    /// <inheritdoc />
    public Task SettleAttemptAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        _surface.SettleAttemptAsync(new EngineCleanupContext(cancellationToken, timeout));

    /// <inheritdoc />
    public Task SettleAttemptAsync(TimeSpan timeout, OperationContext context, CancellationToken cancellationToken) =>
        _surface.SettleAttemptAsync(new EngineCleanupContext(cancellationToken, timeout));

    /// <summary>Ends this attempt: the app the attempt launched is quit, and its data removed. Upstream's <c>endAttempt</c> then <c>dispose</c>.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _engine.Unregister(this);
        try
        {
            // Each step has a budget of its own: a quit that used all of its time must not leave the next with a token already cancelled.
            using var ending = new CancellationTokenSource(E2EDefaults.CleanupTimeout);
            try
            {
                await _surface
                    .EndAttemptAsync(new EngineCleanupContext(ending.Token, E2EDefaults.CleanupTimeout))
                    .ConfigureAwait(false);
            }
            finally
            {
                using var disposing = new CancellationTokenSource(E2EDefaults.CleanupTimeout);
                await _surface
                    .DisposeAsync(
                        new EngineDisposeContext
                        {
                            CleanupTimeout = E2EDefaults.CleanupTimeout,
                            Signal = disposing.Token,
                        }
                    )
                    .ConfigureAwait(false);
            }
        }
        finally
        {
            if (_ownedArtifactsDir is not null)
            {
                RemoveOwnedDirectory(_ownedArtifactsDir);
            }

            lock (_linked)
            {
                foreach (var linked in _linked)
                {
                    linked.Dispose();
                }

                _linked.Clear();
            }
        }
    }

    /// <summary>The observation the session returns for a snapshot: .NET-only adapter, the port's session speaks <see cref="Observation"/> where upstream's engine returns the snapshot.</summary>
    internal static Observation ToObservation(EngineSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return new Observation
        {
            Route = snapshot.Location ?? "",
            Location = snapshot.Location,
            Tabs = snapshot.Tabs,
            Roots = [snapshot.Root],
            Truncated = snapshot.Truncated,
            KeyboardVisible = snapshot.KeyboardVisible,
            Viewport = new TraceViewport(snapshot.Viewport.Width, snapshot.Viewport.Height),
            Pixels = snapshot.Pixels is { } pixels
                ? new EngineScreenshot(pixels.Data, pixels.Scale, snapshot.MaskedRegionCount, pixels.Scroll)
                : null,
            MaskedRegionCount = snapshot.Pixels is null ? snapshot.MaskedRegionCount : null,
        };
    }

    private static void RemoveOwnedDirectory(string directory)
    {
        try
        {
            Directory.Delete(directory, true);
        }
        catch (Exception cause) when (cause is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceInformation($"Electron artifacts directory not removed: {cause.Message}");
        }
    }
}
