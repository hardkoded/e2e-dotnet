// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;

namespace E2E;

/// <summary>
/// What the agent reads off a <see cref="SessionObservation"/> that upstream reads as a field of <c>Observation</c> (<c>engine/surface.ts</c>).
/// .NET-only holder: C# has no property access on a record's union members, and upstream narrows on <c>kind</c> and <c>tree</c> inline.
/// </summary>
internal static class SessionObservations
{
    /// <summary>Upstream's <c>observation.kind === 'pixels'</c>: the engine read no semantic tree, and <see cref="SessionObservation.Pixels"/> are the only evidence.</summary>
    public static bool IsPixelsOnly(this SessionObservation observation) =>
        string.Equals(observation.Kind, "pixels", StringComparison.Ordinal);

    /// <summary>
    /// The top-level nodes of the tree: upstream's <c>tree</c> root itself, as an engine such as Electron's returns the titled document. A root
    /// that <see cref="EngineHandleAdapter.ToSnapshot"/> added around an observation's roots stands for no node of the screen, so its children
    /// take its place. Empty for a pixel-only capture.
    /// </summary>
    public static IReadOnlyList<SemanticNode> Roots(this SessionObservation observation) =>
        observation.Tree switch
        {
            null => [],
            var tree when EngineHandleAdapter.IsAddedRoot(tree) => tree.Children ?? [],
            var tree => [tree],
        };

    /// <summary>The capture's pixels as the port's agent handles them (<see cref="EngineScreenshot"/>), or null when there are none.</summary>
    public static EngineScreenshot? Screenshot(this SessionObservation observation) =>
        observation.Pixels is { } pixels
            ? new EngineScreenshot(pixels.Data, pixels.Scale, observation.Redaction.MaskedRegionCount, pixels.Scroll)
            : null;

    /// <summary>The viewport the capture was taken in.</summary>
    public static TraceViewport TraceViewport(this SessionObservation observation) =>
        new(observation.Viewport.Width, observation.Viewport.Height);

    /// <summary>
    /// The capture as the port's locator and screen code read an observation (<see cref="Observation"/>). .NET-only: upstream's locator code reads
    /// the <c>Observation</c> of <c>engine/surface.ts</c> itself, which is what <see cref="SessionObservation"/> is.
    /// </summary>
    public static Observation ToObservation(this SessionObservation observation) =>
        new()
        {
            Route = AgentObservation.RouteOf(observation),
            Location = observation.Location,
            Tabs = observation.Tabs,
            Roots = observation.Roots(),
            Truncated = observation.Truncated,
            KeyboardVisible = observation.KeyboardVisible,
            Viewport = observation.TraceViewport(),
            Revision = observation.Revision,
            Pixels = observation.Screenshot(),
            PixelsWithheld = observation.PixelsWithheld,
            TreeUnavailable = observation.IsPixelsOnly(),
            SecureNodeCount = observation.Redaction.SecureNodeCount,
        };
}
