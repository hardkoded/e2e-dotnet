// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.Engine;
using E2E.Reports;

namespace E2E.Tests;

/// <summary>
/// .NET-only test support for the agent's move onto <see cref="ITargetSession"/> (#2339 step b): the target session of a started engine session, and
/// an <see cref="Observation"/> a test built read as the <see cref="SessionObservation"/> the session would return for it.
/// </summary>
internal static class SessionObservationKit
{
    /// <summary>The attempt's target session over <paramref name="session"/>, the one <paramref name="engine"/> started, as <c>E2ESession</c> builds it.</summary>
    public static ITargetSession TargetOf(IEngine engine, IEngineSession session) =>
        EngineSessionFactory.CreateEngineSession(
            new EngineSessionOptions
            {
                Engine = EngineHandleBridge.ToSessionHandle(EngineHandleAdapter.ToHandle(engine, session)),
                TargetName = engine.Platform,
            }
        );

    /// <summary>The observation as the session returns it: the roots under a root node, a pixel-only look without a tree.</summary>
    public static SessionObservation ToSession(this Observation observation)
    {
        var pixelsOnly = observation.TreeUnavailable;
        var width = observation.Viewport?.Width ?? 0;
        var height = observation.Viewport?.Height ?? 0;
        return new SessionObservation
        {
            Kind = pixelsOnly ? "pixels" : "semantic",
            Root = new NodeRef("root", observation.Revision),
            Revision = observation.Revision,
            CapturedAt = "",
            // A test that gives a route and no location reads as an engine whose location is its route, as the shipped engines report both.
            Location = observation.Location ?? (observation.Route.Length == 0 ? null : observation.Route),
            Tabs = observation.Tabs,
            Viewport = new ViewportSize { Width = width, Height = height },
            Redaction = new ObservationRedaction(
                0,
                observation.Pixels?.MaskedRegionCount ?? observation.MaskedRegionCount ?? 0
            ),
            Tree = pixelsOnly
                ? null
                : new SemanticNode(
                    new NodeRef("root", observation.Revision),
                    Role: "root",
                    Children: [.. observation.Roots]
                )
                {
                    IsAddedRoot = true,
                },
            Truncated = observation.Truncated,
            KeyboardVisible = observation.KeyboardVisible,
            Pixels = observation.Pixels is { } pixels
                ? new ObservationPixels(
                    pixels.Png,
                    "image/png",
                    (int)Math.Round(width * pixels.Scale),
                    (int)Math.Round(height * pixels.Scale),
                    pixels.Scale
                )
                : null,
            PixelsWithheld = observation.PixelsWithheld,
        };
    }
}
