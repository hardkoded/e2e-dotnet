// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E.Mobile;

/// <summary>
/// One attempt's session with the device, exposed to the runner as the contract's session. .NET-only view: upstream's engine hands the harness
/// the <c>AgentDeviceSurface</c>'s methods through <c>defineEngine</c> (<c>observe</c>, <c>locate</c>, <c>perform</c>, <c>keyboard</c>,
/// <c>session</c> hooks, <c>artifacts</c>), and the port's <see cref="IEngineSession"/> is that same set as one object. It holds no state of
/// its own beyond its <see cref="Device"/> fixture: every call goes to its <see cref="MobileSurface"/>, which owns the client, the device,
/// observation, locate, and input, as upstream's surface does.
/// </summary>
public sealed class DeviceSession : IEngineSession, IEngineFixtureHost
{
    private readonly MobileSurface _surface;

    internal DeviceSession(MobileSurface surface)
    {
        _surface = surface;
    }

    /// <summary>The surface this session drives: the seam the engine's own tests read.</summary>
    internal MobileSurface Surface => _surface;

    /// <summary>The device fixture of this session: deterministic device management for a test.</summary>
    internal Device Device => _surface.Device;

    /// <summary>What the harness hands the device fixture when the attempt starts: the locator <see cref="Device.Locator"/> mints with.</summary>
    void IEngineFixtureHost.CreateFixtures(EngineFixtureContext context) => _surface.SetFixtureContext(context);

    /// <inheritdoc />
    public string Route => _surface.Route;

    /// <inheritdoc />
    public IReadOnlyCollection<string> ActionKinds => _surface.ActionKinds;

    /// <inheritdoc />
    public IReadOnlyCollection<string> PointerActionKinds => _surface.PointerActionKinds;

    /// <inheritdoc />
    public bool CanDismissKeyboard => _surface.CanDismissKeyboard;

    /// <inheritdoc cref="MobileSurface.ActionTimeout" />
    public TimeSpan ActionTimeout => _surface.ActionTimeout;

    /// <inheritdoc cref="MobileSurface.Options" />
    public MobileOptions Options => _surface.Options;

    /// <inheritdoc cref="MobileSurface.Selection" />
    public DeviceSelection Selection => _surface.Selection;

    /// <inheritdoc cref="MobileSurface.InstalledApp" />
    public string? InstalledApp
    {
        get => _surface.InstalledApp;
        set => _surface.InstalledApp = value;
    }

    /// <inheritdoc cref="MobileSurface.PinnedApp" />
    public string? PinnedApp => _surface.PinnedApp;

    /// <inheritdoc cref="MobileSurface.BuildPath" />
    public string? BuildPath => _surface.BuildPath;

    /// <inheritdoc cref="MobileSurface.AppPath" />
    public string? AppPath => _surface.AppPath;

    /// <inheritdoc cref="MobileSurface.Origin" />
    [Obsolete(
        "Every action now carries an OperationContext: call the overload that takes one. Removed in the next release."
    )]
    public ActionOrigin Origin
    {
#pragma warning disable CS0618
        get => _surface.Origin;
        set => _surface.Origin = value;
#pragma warning restore CS0618
    }

    /// <inheritdoc />
    public Task OpenAsync(string url, CancellationToken cancellationToken) =>
        _surface.OpenAsync(url, cancellationToken);

    /// <inheritdoc />
    public Task OpenLinkAsync(string url, OperationContext context, CancellationToken cancellationToken) =>
        _surface.OpenLinkAsync(url, context, cancellationToken);

    /// <inheritdoc cref="MobileSurface.CloseAppAsync(CancellationToken)" />
    public Task CloseAppAsync(CancellationToken cancellationToken) => _surface.CloseAppAsync(cancellationToken);

    /// <inheritdoc cref="MobileSurface.CloseAppAsync(CancellationToken)" />
    public Task CloseAppAsync(OperationContext context, CancellationToken cancellationToken) =>
        _surface.CloseAppAsync(cancellationToken);

    /// <inheritdoc cref="MobileSurface.RestartAsync(CancellationToken, InputBudget)" />
    public Task RestartAsync(CancellationToken cancellationToken) => _surface.RestartAsync(cancellationToken);

    /// <inheritdoc cref="MobileSurface.RestartAsync(OperationContext, CancellationToken)" />
    public Task RestartAsync(OperationContext operation, CancellationToken cancellationToken) =>
        _surface.RestartAsync(operation, cancellationToken);

    /// <inheritdoc />
    public Task<EngineStorageData> CaptureStateAsync(OperationContext context, CancellationToken cancellationToken) =>
        _surface.CaptureStateAsync(context with { Signal = cancellationToken });

    /// <inheritdoc />
    public Task RestoreStateAsync(
        EngineStorageData state,
        OperationContext context,
        CancellationToken cancellationToken
    ) => _surface.RestoreStateAsync(state, context with { Signal = cancellationToken });

    /// <inheritdoc cref="MobileSurface.ClearStateAsync" />
    public Task ClearStateAsync(CancellationToken cancellationToken) => _surface.ClearStateAsync(cancellationToken);

    /// <inheritdoc cref="MobileSurface.BackAsync(CancellationToken)" />
    public Task BackAsync(CancellationToken cancellationToken) => _surface.BackAsync(cancellationToken);

    /// <inheritdoc cref="MobileSurface.BackAsync(OperationContext, CancellationToken)" />
    public Task BackAsync(OperationContext context, CancellationToken cancellationToken) =>
        _surface.BackAsync(context, cancellationToken);

    /// <inheritdoc />
    public Task<Observation> ObserveAsync(CancellationToken cancellationToken) =>
        _surface.ObserveAsync(cancellationToken);

    /// <inheritdoc />
    public Task<Observation> ObserveAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        _surface.ObserveAsync(timeout, cancellationToken);

    /// <inheritdoc />
    public Task<Observation> ObserveAsync(
        ObserveOptions? options,
        TimeSpan timeout,
        CancellationToken cancellationToken
    ) => _surface.ObserveAsync(options, timeout, cancellationToken);

    /// <inheritdoc cref="MobileSurface.ViewportAsync(CancellationToken)" />
    public Task<ViewportSize> ViewportAsync(CancellationToken cancellationToken) =>
        _surface.ViewportAsync(cancellationToken);

    /// <inheritdoc cref="MobileSurface.ViewportAsync(TimeSpan, CancellationToken)" />
    public Task<ViewportSize> ViewportAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        _surface.ViewportAsync(timeout, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyList<SemanticNode>> LocateAsync(
        LocatorExpression expression,
        TimeSpan timeout,
        CancellationToken cancellationToken
    ) => _surface.LocateAsync(expression, timeout, cancellationToken);

    /// <inheritdoc />
    public bool MeasuresViewport => _surface.MeasuresViewport;

    /// <inheritdoc />
    public Task<ViewportIntersection> ViewportIntersectionAsync(
        SemanticNode node,
        OperationContext context,
        CancellationToken cancellationToken
    ) => _surface.ViewportIntersectionAsync(node, context, cancellationToken);

    /// <inheritdoc />
    public Task PerformAsync(SemanticNode node, LocatorAction action, CancellationToken cancellationToken) =>
        _surface.PerformAsync(node, action, cancellationToken);

    /// <inheritdoc />
    public Task PerformAsync(
        SemanticNode node,
        LocatorAction action,
        OperationContext context,
        CancellationToken cancellationToken
    ) => _surface.PerformAsync(node, action, context, cancellationToken);

    /// <inheritdoc />
    public Task PerformAtAsync(Point point, PointerAction action, CancellationToken cancellationToken) =>
        _surface.PerformAtAsync(point, action, cancellationToken);

    /// <inheritdoc />
    public Task PerformAtAsync(
        Point point,
        PointerAction action,
        OperationContext context,
        CancellationToken cancellationToken
    ) => _surface.PerformAtAsync(point, action, context, cancellationToken);

    /// <inheritdoc />
    public Task PressAsync(string key, CancellationToken cancellationToken) =>
        _surface.PressAsync(key, cancellationToken);

    /// <inheritdoc />
    public Task TypeTextAsync(string text, bool replace, CancellationToken cancellationToken) =>
        _surface.TypeTextAsync(text, replace, cancellationToken);

    /// <inheritdoc />
    public Task SwipeAsync(LocatorAction.Swipe swipe, CancellationToken cancellationToken) =>
        _surface.SwipeAsync(swipe, cancellationToken);

    /// <inheritdoc cref="MobileSurface.SwipeAsync(LocatorAction.Swipe, OperationContext, CancellationToken)" />
    public Task SwipeAsync(LocatorAction.Swipe swipe, OperationContext context, CancellationToken cancellationToken) =>
        _surface.SwipeAsync(swipe, context, cancellationToken);

    /// <inheritdoc cref="MobileSurface.ScrollToAsync" />
    public Task ScrollToAsync(ScrollEdge edge, OperationContext context, CancellationToken cancellationToken) =>
        _surface.ScrollToAsync(edge, context, cancellationToken);

    /// <inheritdoc />
    public Task<bool> KeyboardShownAsync(CancellationToken cancellationToken) =>
        _surface.KeyboardShownAsync(cancellationToken);

    /// <summary>The engine's keyboard hook: the dismissal under the input budget the agent's keyboard inputs get (upstream's <c>'keyboard dismiss'</c>).</summary>
    Task IEngineSession.DismissKeyboardAsync(CancellationToken cancellationToken) =>
        _surface.DismissKeyboardAsync(cancellationToken, _surface.InputBudget("keyboard dismiss", cancellationToken));

    /// <inheritdoc cref="MobileSurface.DismissKeyboardAsync(CancellationToken)" />
    public Task DismissKeyboardAsync(CancellationToken cancellationToken) =>
        _surface.DismissKeyboardAsync(cancellationToken);

    /// <inheritdoc />
    public Task<EngineScreenshot> ScreenshotAsync(CancellationToken cancellationToken) =>
        _surface.ScreenshotAsync(cancellationToken);

    /// <inheritdoc />
    public Task<EngineScreenshot> ScreenshotAsync(TimeSpan timeout, CancellationToken cancellationToken) =>
        _surface.ScreenshotAsync(timeout, cancellationToken);

    /// <inheritdoc />
    public async Task<Blob?> ScreenshotBlobAsync(
        EngineScreenshotOptions? options,
        OperationContext context,
        CancellationToken cancellationToken
    )
    {
        if (options?.FullPage == true)
        {
            throw new EngineException(
                "UNSUPPORTED_CAPABILITY",
                "a device screenshot captures the screen; there is no page beyond it to capture"
            );
        }

        if (options?.Clip is not null)
        {
            throw new EngineException(
                "UNSUPPORTED_CAPABILITY",
                "a device screenshot captures the whole screen; it takes no clip"
            );
        }

        return await _surface
            .ScreenshotArtifactAsync(context.Timeout ?? E2E.Internal.Time.Unbounded, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task StartVideoAsync(CancellationToken cancellationToken) => _surface.StartVideoAsync(cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyList<VideoSegment>> StopVideoAsync(CancellationToken cancellationToken) =>
        _surface.StopVideoAsync(cancellationToken);

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _surface.DisposeAsync();
}
