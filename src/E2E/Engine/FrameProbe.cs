// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text.Json.Nodes;

namespace E2E.Engine;

/// <summary>An observed target's probe: the node id, the frame path the observation listed for it, and the query to run in its document (upstream's <c>frameProbe</c> result).</summary>
/// <param name="Id">The observed node's id.</param>
/// <param name="Path">The selectors of the iframes around it, outermost first.</param>
/// <param name="Selectors">The same selectors, kept in the light DOM (<c>css:light=</c>).</param>
/// <param name="Source">The semantic query to run inside the observed document.</param>
internal sealed record FrameProbeTarget(
    string Id,
    IReadOnlyList<string> Path,
    IReadOnlyList<string> Selectors,
    LocatorExpression Source
);

/// <summary>
/// The <c>observedTarget</c> locator node a recorder probes with: a query inside the document of a node an observation listed. A probe
/// returns all matches if they include the observed target, otherwise none. Upstream's <c>web/src/frame-probe.ts</c>.
/// </summary>
internal static class FrameProbe
{
    /// <summary>The <c>custom</c> node's type (upstream's <c>'observedTarget'</c>).</summary>
    public const string Type = "observedTarget";

    /// <summary>The probe an <c>observedTarget</c> expression asks for, or null for any other expression (upstream's <c>frameProbe</c>).</summary>
    public static FrameProbeTarget? Of(LocatorExpression expression)
    {
        if (expression.Kind != "custom" || expression.Type != Type)
        {
            return null;
        }

        var source = expression.Source;
        var parts = expression.CustomValue?.Json is JsonArray { Count: >= 2 } array
            ? array
                .Select(part => part is JsonValue value && value.TryGetValue<string>(out var text) ? text : null)
                .ToList()
            : null;
        if (
            parts is null
            || parts.Any(string.IsNullOrEmpty)
            || expression.Parent is not null
            || source is null
            || !ProbeQuery(source)
        )
        {
            throw new TestException(
                "INVALID_LOCATOR",
                "an observed target needs a node id, a frame path and a semantic query"
            );
        }

        var path = parts.Skip(1).Select(part => part!).ToList();
        // Observation selectors are unique only in the light DOM.
        return new FrameProbeTarget(parts[0]!, path, [.. path.Select(selector => "css:light=" + selector)], source);
    }

    /// <summary>Every branch must stay in the observed document, including filter predicates.</summary>
    private static bool ProbeQuery(LocatorExpression expression) =>
        expression.Kind switch
        {
            "index" => expression.Source is not null && ProbeQuery(expression.Source),
            "union" => expression.Left is not null
                && expression.Right is not null
                && ProbeQuery(expression.Left)
                && ProbeQuery(expression.Right),
            "filter" => expression.Source is not null
                && ProbeQuery(expression.Source)
                && (expression.Has is null || ProbeQuery(expression.Has))
                && (expression.HasNot is null || ProbeQuery(expression.HasNot)),
            "custom" => false,
            _ => expression.Parent is null || ProbeQuery(expression.Parent),
        };
}
