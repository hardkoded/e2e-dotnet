// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Internal;

namespace E2E.Engine;

/// <summary>
/// Upstream's <c>createEngineSession</c> (<c>engine/session.ts</c>): the engine-to-session adapter, the single seam every engine call
/// crosses. One adapter per attempt wraps the engine's session. It enforces the rules of that seam the port has here: anything an engine
/// throws that is not an <see cref="E2EException"/> is normalized to a non-retryable <c>ENGINE_FAILURE</c> (<c>${label} failed: ${message}</c>,
/// upstream's <c>normalize</c>), so a crashed engine is an infrastructure failure everywhere and never a retry-eligible test failure, and a
/// <c>press</c> key outside the contract grammar fails with <c>INVALID_ARGUMENT</c> before the engine sees it.
/// A caller's cancel stays a cancellation (.NET-only: upstream has no cancellation exception). The capability gate upstream puts in this seam
/// lives where the port already has it, in <see cref="IEngineSession.ActionKinds"/> and <see cref="IEngineSession.PointerActionKinds"/> read by the
/// screen and the dispatcher, and in the members' <c>UNSUPPORTED_CAPABILITY</c> defaults.
/// </summary>
internal sealed class EngineSession : IEngineSession, IEngineFixtureHost
{
    private readonly IEngineSession _engine;
    private readonly string _runId;
    private readonly string _attemptId;
    private readonly string _engineName;
    private readonly Lock _locatedLock = new();
    private readonly OrderedDictionary<string, SemanticNode> _located = new(StringComparer.Ordinal);
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<SemanticNode, object> _minted = new();

    private readonly string? _fullPageRefusal;

    private EngineSession(
        IEngineSession engine,
        string runId,
        string attemptId,
        string engineName,
        string? fullPageRefusal
    )
    {
        _fullPageRefusal = fullPageRefusal;
        _engine = engine;
        _runId = runId;
        _attemptId = attemptId;
        _engineName = engineName;
    }

    /// <summary>Wraps <paramref name="engine"/> in the adapter; a session that is wrapped already is returned as it is.</summary>
    /// <param name="engine">The engine's own session.</param>
    /// <param name="runId">The run the session belongs to.</param>
    /// <param name="attemptId">The attempt the session belongs to.</param>
    /// <param name="engineName">The engine's name.</param>
    /// <param name="fullPageRefusal">Why a full-page capture is refused (the engine does not declare <c>FullPageScreenshots</c>); null lets one through. Upstream's <c>requireFullPage</c>.</param>
    internal static IEngineSession Create(
        IEngineSession engine,
        string runId,
        string attemptId,
        string engineName = "",
        string? fullPageRefusal = null
    )
    {
        ArgumentNullException.ThrowIfNull(engine);
        return engine as EngineSession ?? new EngineSession(engine, runId, attemptId, engineName, fullPageRefusal);
    }

    /// <summary>
    /// The context an engine call carries: the caller's origin with the run and the attempt the session belongs to (upstream builds the whole
    /// <c>OperationContext</c> at the call; here the runtime's callers name the origin and the adapter adds the ids).
    /// </summary>
    private OperationContext Stamp(OperationContext context) =>
        context with
        {
            RunId = context.RunId.Length == 0 ? _runId : context.RunId,
            AttemptId = context.AttemptId.Length == 0 ? _attemptId : context.AttemptId,
        };

    /// <summary>
    /// The engine's own session behind the adapter. .NET-only: a caller that needs the engine's own type (the <see cref="Browser"/> fixture's
    /// <see cref="IBrowserSession"/>, the web engine's test hooks) reads it through the adapter's wrapper.
    /// </summary>
    internal static IEngineSession Unwrap(IEngineSession session) =>
        session is EngineSession adapter ? adapter._engine : session;

    /// <summary>
    /// Upstream's <c>guard</c> with its <c>normalize</c>: one declared member as a call whose throw is put onto the error contract. An e2e
    /// error (an engine error, or a runner error) passes through, and so does a cancellation (.NET-only); anything else is the engine failing
    /// outside its contract, reported as infrastructure. The message is the engine's own text, so it is redacted.
    /// </summary>
    private static async Task<T> Guard<T>(string label, CancellationToken cancellationToken, Func<Task<T>> call)
    {
        try
        {
            return await call().ConfigureAwait(false);
        }
        catch (Exception cause) when (cause is not (OperationCanceledException or E2EException))
        {
            // A caller's cancel surfaces as a cancellation, whatever the engine threw for it (a closed target, a disposed handle) (.NET-only).
            cancellationToken.ThrowIfCancellationRequested();
            throw new EngineException(
                EngineErrorCodes.EngineFailure,
                label + " failed: " + ErrorRedaction.Redact(cause.Message),
                retryable: false,
                cause
            );
        }
    }

    private static Task Guard(string label, CancellationToken cancellationToken, Func<Task> call) =>
        Guard(label, cancellationToken, async () =>
        {
            await call().ConfigureAwait(false);
            return true;
        });

    public string Route => _engine.Route;

    public IReadOnlyCollection<string> ActionKinds => _engine.ActionKinds;

    public IReadOnlyCollection<string> PointerActionKinds => _engine.PointerActionKinds;

    public bool CanDismissKeyboard => _engine.CanDismissKeyboard;

    public Task OpenAsync(string url, CancellationToken cancellationToken) =>
        Guard("navigation", cancellationToken, () => _engine.OpenAsync(url, cancellationToken));

    public Task OpenAsync(string url, OperationContext context, CancellationToken cancellationToken) =>
        Guard("navigation", cancellationToken, () => _engine.OpenAsync(url, Stamp(context), cancellationToken));

    public Task OpenLinkAsync(string url, OperationContext context, CancellationToken cancellationToken) =>
        Guard("app links", cancellationToken, () => _engine.OpenLinkAsync(url, Stamp(context), cancellationToken));

    public Task<Observation> ObserveAsync(CancellationToken cancellationToken) =>
        Guard("observation", cancellationToken, () => _engine.ObserveAsync(cancellationToken));

    public Task<Observation> ObserveAsync(OperationContext context, CancellationToken cancellationToken) =>
        Guard("observation", cancellationToken, () => _engine.ObserveAsync(Stamp(context), cancellationToken));

    public Task<Observation> ObserveAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        Guard("observation", cancellationToken, () => _engine.ObserveAsync(timeout, cancellationToken));

    public Task<Observation> ObserveAsync(
        TimeSpan timeout,
        OperationContext context,
        CancellationToken cancellationToken
    ) =>
        Guard("observation", cancellationToken, () => _engine.ObserveAsync(timeout, Stamp(context), cancellationToken));

    /// <summary>Why a full-page capture of <paramref name="target"/> is refused on an engine that does not declare <c>FullPageScreenshots</c>; the <c>fullPageRefusal</c> of <see cref="Create"/>.</summary>
    internal static string FullPageRefusal(string target, string engineName) =>
        $"target \"{target}\" cannot capture the whole page: engine {engineName} does not declare fullPageScreenshots; capture the viewport, or a clip of it";

    /// <summary>A full-page capture reaches only an engine that declared it, so one that predates the option never returns the viewport in its place. Upstream's <c>requireFullPage</c>.</summary>
    private void RequireFullPage()
    {
        if (_fullPageRefusal is not null)
        {
            throw new ConfigurationException("UNSUPPORTED_CAPABILITY", _fullPageRefusal);
        }
    }

    public Task<Observation> ObserveAsync(
        ObserveOptions? options,
        TimeSpan timeout,
        CancellationToken cancellationToken
    ) => Guard("observation", cancellationToken, async () =>
        {
            if (options?.FullPage == true)
            {
                RequireFullPage();
            }

            return DecidePixels(
                await _engine.ObserveAsync(options, timeout, cancellationToken).ConfigureAwait(false),
                options
            );
        });

    public Task<Observation> ObserveAsync(
        ObserveOptions? options,
        TimeSpan timeout,
        OperationContext context,
        CancellationToken cancellationToken
    ) => Guard("observation", cancellationToken, async () =>
        {
            if (options?.FullPage == true)
            {
                RequireFullPage();
            }

            return DecidePixels(
                await _engine.ObserveAsync(options, timeout, Stamp(context), cancellationToken).ConfigureAwait(false),
                options
            );
        });

    /// <summary>
    /// What upstream's <c>observe</c> decides about the pixels of a capture, once, so no reader of the observation checks it again. Pixels
    /// stay only when their masked regions cover every secure node (<see cref="Secrecy.PixelsProvenMasked"/>); pixels or a count the engine
    /// answered a pixels request with, short of that proof, are marked <see cref="PixelsWithheld.MaskingUnproven"/> instead, and the tree still
    /// goes out. A count with no pixels is the engine withholding them itself, even when the tree it read shows no secure node: a tree read
    /// only in part can leave one out. A screen with no tree has no secure node to count, so its fallback pixels rest on the engine's own proof. The secure nodes are the larger of the engine's count and the tree's (.NET-only:
    /// upstream counts the tree), so a reported count never weakens the proof.
    /// </summary>
    private static Observation DecidePixels(Observation observation, ObserveOptions? options)
    {
        var shot = observation.Pixels;
        if (
            options?.Pixels != true
            || observation.TreeUnavailable
            || (shot is null && observation.MaskedRegionCount is null)
        )
        {
            return observation;
        }

        var secure = Math.Max(
            observation.SecureNodeCount ?? 0,
            LocatorResolver.Walk(observation.Roots).Count(node => node.States?.Secure == true)
        );
        var masked = shot?.MaskedRegionCount ?? observation.MaskedRegionCount ?? 0;
        return shot is not null && Secrecy.PixelsProvenMasked(new ObservationRedaction(secure, masked))
            ? observation
            : observation.WithPixels(null, PixelsWithheld.MaskingUnproven);
    }

    public Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken) =>
        Guard("actions", cancellationToken, () =>
        {
            RequireKeyOf(action);
            RejectSuperseded(node);
            return _engine.PerformAsync(node, action, cancellationToken);
        });

    public Task PerformAsync(
        SemanticNode node,
        LocatorAction action,
        OperationContext context,
        CancellationToken cancellationToken
    ) => Guard("actions", cancellationToken, () =>
        {
            RequireKeyOf(action);
            RejectSuperseded(node);
            return _engine.PerformAsync(node, action, Stamp(context), cancellationToken);
        });

    public Task PerformAtAsync(Point point, PointerAction action, CancellationToken cancellationToken) =>
        Guard("point actions", cancellationToken, () => _engine.PerformAtAsync(point, action, cancellationToken));

    public Task PerformAtAsync(
        Point point,
        PointerAction action,
        OperationContext context,
        CancellationToken cancellationToken
    ) =>
        Guard("point actions", cancellationToken, () =>
            _engine.PerformAtAsync(point, action, Stamp(context), cancellationToken)
        );

    public Task<IReadOnlyDictionary<string, string>> ReadStyleAsync(
        SemanticNode node,
        IReadOnlyList<string> properties,
        OperationContext context,
        CancellationToken cancellationToken
    ) => Guard("computed styles", cancellationToken, () =>
        {
            RejectSuperseded(node);
            return _engine.ReadStyleAsync(node, properties, Stamp(context), cancellationToken);
        });

    public bool MeasuresViewport => _engine.MeasuresViewport;

    /// <summary>
    /// The engine's measure, held to the contract (upstream's <c>checkIntersection</c>): a matcher must never pass on a ratio outside 0 to 1, a
    /// missing verdict, or a ratio that contradicts the verdict (<c>{ intersects: false, ratio: 1 }</c>).
    /// </summary>
    public async Task<ViewportIntersection> ViewportIntersectionAsync(
        SemanticNode node,
        OperationContext context,
        CancellationToken cancellationToken
    ) =>
        CheckIntersection(
            await Guard("viewport geometry (toBeInViewport)", cancellationToken, () =>
                {
                    RejectSuperseded(node);
                    return _engine.ViewportIntersectionAsync(node, Stamp(context), cancellationToken);
                })
                .ConfigureAwait(false),
            _engineName
        );

    /// <summary>Upstream's <c>checkIntersection</c> (<c>engine/session.ts</c>).</summary>
    private static ViewportIntersection CheckIntersection(ViewportIntersection? value, string engineName)
    {
        var valid =
            value is not null
            && (
                value.Ratio is not { } ratio
                || (ratio >= 0 && ratio <= 1 && !double.IsNaN(ratio) && (ratio > 0) == value.Intersects)
            );
        return valid
            ? value!
            : throw new EngineException(
                EngineErrorCodes.EngineFailure,
                $"engine {engineName} returned an invalid viewport intersection: intersects must be a boolean, and ratio a number from 0 to 1 that is above 0 exactly when intersects is true",
                retryable: false
            );
    }

    public Task PressAsync(string key, CancellationToken cancellationToken) =>
        Guard("keyboard input", cancellationToken, () =>
        {
            Keys.RequireKey(key);
            return _engine.PressAsync(key, cancellationToken);
        });

    public Task PressAsync(string key, OperationContext context, CancellationToken cancellationToken) =>
        Guard("keyboard input", cancellationToken, () =>
        {
            Keys.RequireKey(key);
            return _engine.PressAsync(key, Stamp(context), cancellationToken);
        });

    public Task TypeTextAsync(string text, bool replace, CancellationToken cancellationToken) =>
        Guard("keyboard input", cancellationToken, () => _engine.TypeTextAsync(text, replace, cancellationToken));

    public Task TypeTextAsync(
        string text,
        bool replace,
        OperationContext context,
        CancellationToken cancellationToken
    ) =>
        Guard("keyboard input", cancellationToken, () =>
            _engine.TypeTextAsync(text, replace, Stamp(context), cancellationToken)
        );

    public Task DismissKeyboardAsync(CancellationToken cancellationToken) =>
        Guard("keyboard dismissal", cancellationToken, () => _engine.DismissKeyboardAsync(cancellationToken));

    public Task DismissKeyboardAsync(OperationContext context, CancellationToken cancellationToken) =>
        Guard("keyboard dismissal", cancellationToken, () =>
            _engine.DismissKeyboardAsync(Stamp(context), cancellationToken)
        );

    public Task<IReadOnlyList<SemanticNode>> LocateAsync(
        LocatorExpression expression,
        TimeSpan timeout,
        CancellationToken cancellationToken
    ) =>
        Guard("locators (screen)", cancellationToken, async () =>
            Mint(
                Visible(
                    expression,
                    await _engine.LocateAsync(expression, timeout, cancellationToken).ConfigureAwait(false)
                )
            )
        );

    public Task<IReadOnlyList<SemanticNode>> LocateAsync(
        LocatorExpression expression,
        TimeSpan timeout,
        OperationContext context,
        CancellationToken cancellationToken
    ) =>
        Guard("locators (screen)", cancellationToken, async () =>
            Mint(
                Visible(
                    expression,
                    await _engine
                        .LocateAsync(expression, timeout, Stamp(context), cancellationToken)
                        .ConfigureAwait(false)
                )
            )
        );

    /// <summary>
    /// Upstream's top-level <c>visible</c> filter of <c>locate</c>: an engine answers <c>visible</c> inside scopes, filters, and indices, where
    /// only it can; a top-level query is held to the same predicate so a direct query never resolves to a node its own state calls hidden.
    /// </summary>
    private static IReadOnlyList<SemanticNode> Visible(
        LocatorExpression expression,
        IReadOnlyList<SemanticNode> nodes
    ) => expression.Visible ? nodes.Where(node => node.States?.Hidden != true).ToArray() : nodes;

    /// <summary>
    /// Records the nodes one locate answered, newest last, as the resolution <see cref="ReadAsync"/> answers from (upstream's <c>located</c>
    /// map). A node's revision upstream is the instance here: a node of an older locate is no longer the one held under its id.
    /// </summary>
    private IReadOnlyList<SemanticNode> Mint(IReadOnlyList<SemanticNode> located)
    {
        lock (_locatedLock)
        {
            var nodes = located.ToArray();
            var thisLocate = new HashSet<string>(StringComparer.Ordinal);
            foreach (var node in nodes)
            {
                // A ref a locate names twice stays the first node, so the node the caller got first is not superseded by its own locate.
                if (!thisLocate.Add(node.Ref.Id))
                {
                    continue;
                }

                _located.Remove(node.Ref.Id);
                _located[node.Ref.Id] = node;
                _minted.AddOrUpdate(node, node);
            }

            var keep = Math.Max(EngineSessionFactory.MaxLocatedRefs, nodes.Length);
            while (_located.Count > keep)
            {
                _located.RemoveAt(0);
            }
        }

        return located;
    }

    /// <summary>Upstream's <c>rejectSupersededLocate</c>: a located node that a later locate replaced never reaches the engine.</summary>
    private void RejectSuperseded(SemanticNode node)
    {
        lock (_locatedLock)
        {
            if (
                _minted.TryGetValue(node, out _)
                && _located.TryGetValue(node.Ref.Id, out var known)
                && !ReferenceEquals(known, node)
            )
            {
                throw Stale(node);
            }
        }
    }

    private static EngineException Stale(SemanticNode node) =>
        new(EngineErrorCodes.NodeStale, $"node {node.Ref.Id} is stale; re-resolve", retryable: true);

    /// <summary>
    /// Reads one located node from the resolution that minted it (upstream's <c>session.read</c>), failing with <c>NODE_STALE</c> when a
    /// later locate superseded it, which the locator engine treats as retryable.
    /// </summary>
    internal Task<SemanticNode> ReadAsync(
        SemanticNode node,
        OperationContext context,
        CancellationToken cancellationToken
    )
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<SemanticNode>(cancellationToken);
        }

        lock (_locatedLock)
        {
            return _located.TryGetValue(node.Ref.Id, out var known) && ReferenceEquals(known, node)
                ? Task.FromResult(known)
                : Task.FromException<SemanticNode>(Stale(node));
        }
    }

    public Task SwipeAsync(ScrollDirection direction, CancellationToken cancellationToken) =>
        Guard("actions", cancellationToken, () => _engine.SwipeAsync(direction, cancellationToken));

    public Task SwipeAsync(ScrollDirection direction, Momentum? momentum, CancellationToken cancellationToken) =>
        Guard("actions", cancellationToken, () => _engine.SwipeAsync(direction, momentum, cancellationToken));

    public Task SwipeAsync(
        ScrollDirection direction,
        Momentum? momentum,
        OperationContext context,
        CancellationToken cancellationToken
    ) =>
        Guard("actions", cancellationToken, () =>
            _engine.SwipeAsync(direction, momentum, Stamp(context), cancellationToken)
        );

    public Task ScrollToAsync(ScrollEdge edge, OperationContext context, CancellationToken cancellationToken) =>
        Guard("actions", cancellationToken, () => _engine.ScrollToAsync(edge, Stamp(context), cancellationToken));

    public Task BackAsync(CancellationToken cancellationToken) =>
        Guard("back navigation", cancellationToken, () => _engine.BackAsync(cancellationToken));

    public Task BackAsync(OperationContext context, CancellationToken cancellationToken) =>
        Guard("back navigation", cancellationToken, () => _engine.BackAsync(Stamp(context), cancellationToken));

    public Task ResizeAsync(TraceViewport size, OperationContext context, CancellationToken cancellationToken) =>
        Guard("viewport resizing", cancellationToken, () =>
            _engine.ResizeAsync(size, Stamp(context), cancellationToken)
        );

    public Task SwitchTabAsync(int index, OperationContext context, CancellationToken cancellationToken) =>
        Guard("tab switching", cancellationToken, () =>
            _engine.SwitchTabAsync(index, Stamp(context), cancellationToken)
        );

    public Task CloseTabAsync(int index, OperationContext context, CancellationToken cancellationToken) =>
        Guard("tab closing", cancellationToken, () => _engine.CloseTabAsync(index, Stamp(context), cancellationToken));

    public Task<IReadOnlyList<EngineScreen>> ScreensAsync(
        OperationContext context,
        CancellationToken cancellationToken
    ) => Guard("screens", cancellationToken, () => _engine.ScreensAsync(Stamp(context), cancellationToken));

    public Task ActivateScreenAsync(string id, OperationContext context, CancellationToken cancellationToken) =>
        Guard("screens", cancellationToken, () => _engine.ActivateScreenAsync(id, Stamp(context), cancellationToken));

    public Task CloseScreenAsync(string id, OperationContext context, CancellationToken cancellationToken) =>
        Guard("screens", cancellationToken, () => _engine.CloseScreenAsync(id, Stamp(context), cancellationToken));

    public Task<EngineScreen> OpenScreenAsync(OperationContext context, CancellationToken cancellationToken) =>
        Guard("screens", cancellationToken, () => _engine.OpenScreenAsync(Stamp(context), cancellationToken));

    public Task RestartAsync(CancellationToken cancellationToken) =>
        Guard("app restart", cancellationToken, () => _engine.RestartAsync(cancellationToken));

    public Task RestartAsync(OperationContext context, CancellationToken cancellationToken) =>
        Guard("app restart", cancellationToken, () => _engine.RestartAsync(Stamp(context), cancellationToken));

    public Task ClearStateAsync(CancellationToken cancellationToken) =>
        Guard("app state reset", cancellationToken, () => _engine.ClearStateAsync(cancellationToken));

    public Task ClearStateAsync(OperationContext context, CancellationToken cancellationToken) =>
        Guard("app state reset", cancellationToken, () => _engine.ClearStateAsync(Stamp(context), cancellationToken));

    public Task<EngineScreenshot> ScreenshotAsync(CancellationToken cancellationToken) =>
        Guard("screenshots", cancellationToken, () => _engine.ScreenshotAsync(cancellationToken));

    public Task<EngineScreenshot> ScreenshotAsync(OperationContext context, CancellationToken cancellationToken) =>
        Guard("screenshots", cancellationToken, () => _engine.ScreenshotAsync(Stamp(context), cancellationToken));

    public Task<EngineScreenshot> ScreenshotAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        Guard("screenshots", cancellationToken, () => _engine.ScreenshotAsync(timeout, cancellationToken));

    public Task<EngineScreenshot> ScreenshotAsync(
        TimeSpan timeout,
        OperationContext context,
        CancellationToken cancellationToken
    ) =>
        Guard("screenshots", cancellationToken, () =>
            _engine.ScreenshotAsync(timeout, Stamp(context), cancellationToken)
        );

    public Task<string> ScreenshotArtifactAsync(string? label, CancellationToken cancellationToken) =>
        Guard("screenshots", cancellationToken, () => _engine.ScreenshotArtifactAsync(label, cancellationToken));

    public Task<string> ScreenshotArtifactAsync(
        string? label,
        OperationContext context,
        CancellationToken cancellationToken
    ) =>
        Guard("screenshots", cancellationToken, () =>
            _engine.ScreenshotArtifactAsync(label, Stamp(context), cancellationToken)
        );

    public Task<string> ScreenshotArtifactAsync(string? label, TimeSpan timeout, CancellationToken cancellationToken) =>
        Guard("screenshots", cancellationToken, () =>
            _engine.ScreenshotArtifactAsync(label, timeout, cancellationToken)
        );

    public Task<string> ScreenshotArtifactAsync(
        string? label,
        TimeSpan timeout,
        OperationContext context,
        CancellationToken cancellationToken
    ) =>
        Guard("screenshots", cancellationToken, () =>
            _engine.ScreenshotArtifactAsync(label, timeout, Stamp(context), cancellationToken)
        );

    public Task<string> ScreenshotArtifactAsync(
        string? label,
        EngineScreenshotOptions options,
        OperationContext context,
        CancellationToken cancellationToken
    ) => Guard("screenshots", cancellationToken, () =>
        {
            RequireFullPage();
            return _engine.ScreenshotArtifactAsync(label, options, Stamp(context), cancellationToken);
        });

    public Task<Blob?> ScreenshotBlobAsync(
        EngineScreenshotOptions? options,
        OperationContext context,
        CancellationToken cancellationToken
    ) => Guard("screenshots", cancellationToken, () =>
        {
            if (options is not null)
            {
                RequireFullPage();
            }

            return _engine.ScreenshotBlobAsync(options, Stamp(context), cancellationToken);
        });

    public Task StartVideoAsync(CancellationToken cancellationToken) =>
        Guard("video recording", cancellationToken, () => _engine.StartVideoAsync(cancellationToken));

    public Task StartVideoAsync(OperationContext context, CancellationToken cancellationToken) =>
        Guard("video recording", cancellationToken, () => _engine.StartVideoAsync(Stamp(context), cancellationToken));

    public Task<IReadOnlyList<VideoSegment>> StopVideoAsync(CancellationToken cancellationToken) =>
        Guard("video recording", cancellationToken, () => _engine.StopVideoAsync(cancellationToken));

    public Task<IReadOnlyList<VideoSegment>> StopVideoAsync(
        OperationContext context,
        CancellationToken cancellationToken
    ) => Guard("video recording", cancellationToken, () => _engine.StopVideoAsync(Stamp(context), cancellationToken));

    public Task<EngineStorageData> CaptureStateAsync(CancellationToken cancellationToken) =>
        Guard("state capture", cancellationToken, () => _engine.CaptureStateAsync(cancellationToken));

    public Task<EngineStorageData> CaptureStateAsync(OperationContext context, CancellationToken cancellationToken) =>
        Guard("state capture", cancellationToken, () => _engine.CaptureStateAsync(Stamp(context), cancellationToken));

    public Task RestoreStateAsync(EngineStorageData state, CancellationToken cancellationToken) =>
        Guard("state restore", cancellationToken, () => _engine.RestoreStateAsync(state, cancellationToken));

    public Task RestoreStateAsync(
        EngineStorageData state,
        OperationContext context,
        CancellationToken cancellationToken
    ) =>
        Guard("state restore", cancellationToken, () =>
            _engine.RestoreStateAsync(state, Stamp(context), cancellationToken)
        );

    public Task SettleAttemptAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        Guard("attempt settle", cancellationToken, () => _engine.SettleAttemptAsync(timeout, cancellationToken));

    public Task SettleAttemptAsync(TimeSpan timeout, OperationContext context, CancellationToken cancellationToken) =>
        Guard("attempt settle", cancellationToken, () =>
            _engine.SettleAttemptAsync(timeout, Stamp(context), cancellationToken)
        );

    /// <summary>Releasing the session belongs to the worker (upstream's <c>dispose()</c>), and is not normalized.</summary>
    public ValueTask DisposeAsync() => _engine.DisposeAsync();

    void IEngineFixtureHost.CreateFixtures(EngineFixtureContext context) =>
        (_engine as IEngineFixtureHost)?.CreateFixtures(context);

    private static void RequireKeyOf(LocatorAction action)
    {
        if (action is LocatorAction.Press press)
        {
            Keys.RequireKey(press.Key);
        }
    }
}
