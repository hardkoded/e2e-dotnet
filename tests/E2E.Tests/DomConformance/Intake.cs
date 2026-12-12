// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;
using E2E.Engine;

namespace E2E.Tests.DomConformance;

/// <summary>One read of a page (upstream's <c>Observation</c> of <c>intake.ts</c>).</summary>
/// <param name="Documents">
/// The raw node list of every document the read entered, before any host projection: the page's first, then each frame's in the order
/// the engine walked into it. Each engine types its own raw nodes; here they are data (upstream's <c>RawNode</c>).
/// </param>
/// <param name="Tree">The tree the engine's host projection built from those documents.</param>
public sealed record IntakeObservation(
    IReadOnlyList<IReadOnlyList<JsonObject>> Documents,
    IReadOnlyList<SemanticNode> Tree
);

/// <summary>One engine's open session on the fixture site (upstream's <c>IntakeSession</c>).</summary>
public interface IIntakeSession : IAsyncDisposable
{
    /// <summary>Loads <paramref name="url"/> and reads the page once it loaded.</summary>
    Task<IntakeObservation> ReadAsync(string url);

    /// <summary>Loads <paramref name="url"/> and resolves each expression the same way the engine's <c>locate</c> does for <c>screen.getBy...</c> locators.</summary>
    Task<IReadOnlyList<IReadOnlyList<SemanticNode>>> LocateAsync(
        string url,
        IReadOnlyList<LocatorExpression> expressions
    );
}

/// <summary>
/// An intake is one engine's way of reaching a page: it loads a URL in its own browser and reads it once through that engine's reader
/// and host projection (upstream's <c>Intake</c>). Adding an engine to the comparison is one more entry in <see cref="Intakes.All"/>.
/// </summary>
public interface IIntake
{
    string Name { get; }

    /// <summary><paramref name="site"/> is the origin the fixtures are served from.</summary>
    Task<IIntakeSession> OpenAsync(string site);
}

/// <summary>The constants every intake reads with (upstream's <c>VIEWPORT</c>, <c>TEST_ID_ATTRIBUTE</c>, <c>NODE_BUDGET</c>, <c>READ_TIMEOUT_MS</c>).</summary>
public static class IntakeSettings
{
    public const int ViewportWidth = 1280;

    public const int ViewportHeight = 720;

    public const string TestIdAttribute = "data-testid";

    /// <summary>The cap both engines read at (<c>MAX_OBSERVED_NODES</c> in each), so a page past it is cut the same way on every intake.</summary>
    public const int NodeBudget = 3_000;

    public static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(30);
}
