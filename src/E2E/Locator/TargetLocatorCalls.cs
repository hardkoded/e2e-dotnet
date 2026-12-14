// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Internal;

namespace E2E;

/// <summary>
/// The calls a <see cref="LocatorEngineOptions"/> and a <see cref="Screen"/> take from an attempt's <see cref="ITargetSession"/>. Upstream's
/// <c>LocatorEngine</c> and <c>Screen</c> hold the <c>TargetSession</c> itself (<c>locator/engine.ts</c>, <c>run/fixtures.ts</c>); the port's
/// options are a bag of functions (.NET-only), so this holder binds each one to the session. A target that is a handle has no
/// <see cref="IEngineSession"/>, so nothing here reads one.
/// </summary>
internal static class TargetLocatorCalls
{
    /// <summary>The context of a test's own call bounded by <paramref name="timeout"/> and cancelled by <paramref name="token"/>.</summary>
    internal static OperationContext Operation(
        CancellationToken token,
        TimeSpan? timeout = null,
        string? screen = null
    ) =>
        OperationContext.Test with
        {
            Signal = token,
            TimeoutSignal = TimeoutSignals.For(token),
            Timeout = timeout,
            Screen = screen,
        };

    /// <summary><paramref name="operation"/> cancelled by <paramref name="token"/>.</summary>
    private static OperationContext Signalled(OperationContext operation, CancellationToken token) =>
        operation with
        {
            Signal = token,
            TimeoutSignal = TimeoutSignals.For(token),
        };

    /// <summary>Upstream's <c>session.observe</c>.</summary>
    internal static async Task<Observation> ObserveAsync(
        ITargetSession target,
        CancellationToken token,
        string? screen = null
    ) => (await target.ObserveAsync(Operation(token, screen: screen)).ConfigureAwait(false)).ToObservation();

    /// <summary>Upstream's <c>session.observe</c> within the operation budget <paramref name="timeout"/>.</summary>
    internal static async Task<Observation> ObserveAsync(
        ITargetSession target,
        TimeSpan timeout,
        CancellationToken token,
        string? screen = null
    ) => (await target.ObserveAsync(Operation(token, timeout, screen)).ConfigureAwait(false)).ToObservation();

    /// <summary>Upstream's <c>session.observe(operation, { pixels, comparable })</c> within <paramref name="budget"/>.</summary>
    internal static async Task<Observation> ObserveAsync(
        ITargetSession target,
        ObserveOptions options,
        TimeSpan budget,
        CancellationToken token,
        string? screen = null
    ) => (await target.ObserveAsync(Operation(token, budget, screen), options).ConfigureAwait(false)).ToObservation();

    /// <summary>Upstream's <c>session.locate</c>, with each ref read back as the node the resolution minted it for.</summary>
    internal static async Task<IReadOnlyList<SemanticNode>> LocateAsync(
        ITargetSession target,
        LocatorExpression expression,
        TimeSpan timeout,
        CancellationToken token,
        string? screen = null
    )
    {
        var operation = Operation(token, timeout, screen);
        var refs = await target.LocateAsync(expression, operation).ConfigureAwait(false);
        var nodes = new List<SemanticNode>(refs.Count);
        foreach (var reference in refs)
        {
            nodes.Add(await target.ReadAsync(reference, operation).ConfigureAwait(false));
        }

        return nodes;
    }

    /// <summary>Upstream's <c>session.read</c>.</summary>
    internal static Task<SemanticNode> ReadAsync(
        ITargetSession target,
        SemanticNode node,
        OperationContext operation,
        CancellationToken token
    ) => target.ReadAsync(node.Ref, Signalled(operation, token));

    /// <summary>Upstream's <c>session.viewportIntersection</c>.</summary>
    internal static Task<ViewportIntersection> ViewportIntersectionAsync(
        ITargetSession target,
        SemanticNode node,
        OperationContext operation,
        CancellationToken token
    ) => target.ViewportIntersectionAsync(node.Ref, Signalled(operation, token));

    /// <summary>Upstream's <c>session.perform</c>.</summary>
    internal static Task PerformAsync(
        ITargetSession target,
        SemanticNode node,
        LocatorAction action,
        OperationContext operation,
        CancellationToken token
    ) => target.PerformAsync(node.Ref, action, Signalled(operation, token));

    /// <summary>Upstream's <c>session.performAt</c>.</summary>
    internal static Task PerformAtAsync(
        ITargetSession target,
        Point point,
        PointerAction action,
        OperationContext operation,
        CancellationToken token
    ) => target.PerformAtAsync(point, action, Signalled(operation, token));

    /// <summary>Upstream's <c>session.perform(root, scrollTo)</c>, the root being <c>session.rootRef</c>.</summary>
    internal static async Task ScrollToAsync(
        ITargetSession target,
        ScrollEdge edge,
        OperationContext operation,
        CancellationToken token
    )
    {
        var signalled = Signalled(operation, token);
        var root = await target.RootRefAsync(signalled).ConfigureAwait(false);
        await target.PerformAsync(root, new LocatorAction.ScrollTo(edge), signalled).ConfigureAwait(false);
    }

    /// <summary>Upstream's <c>session.swipe</c>.</summary>
    internal static Task SwipeAsync(
        ITargetSession target,
        ScrollDirection direction,
        Momentum? momentum,
        CancellationToken token,
        string? screen = null,
        bool continuation = false
    ) => target.SwipeAsync(direction, momentum, Operation(token, screen: screen), continuation);

    /// <summary>Upstream's <c>session.keyboard.type</c>.</summary>
    internal static Task TypeTextAsync(
        ITargetSession target,
        string text,
        bool replace,
        OperationContext operation,
        CancellationToken token
    ) => target.Keyboard.TypeAsync(text, replace, Signalled(operation, token));

    /// <summary>Upstream's <c>session.keyboard.press</c>.</summary>
    internal static Task PressKeyAsync(
        ITargetSession target,
        string key,
        OperationContext operation,
        CancellationToken token
    ) => target.Keyboard.PressAsync(key, Signalled(operation, token));

    /// <summary>Upstream's <c>session.keyboard.dismiss</c>.</summary>
    internal static Task DismissKeyboardAsync(
        ITargetSession target,
        OperationContext operation,
        CancellationToken token
    ) => target.Keyboard.DismissAsync(Signalled(operation, token));

    /// <summary>Upstream's <c>session.artifacts.screenshot</c>.</summary>
    internal static Task<string> ScreenshotArtifactAsync(
        ITargetSession target,
        string? label,
        OperationContext operation,
        CancellationToken token
    ) => target.Artifacts.ScreenshotAsync(label, Signalled(operation, token));
}
